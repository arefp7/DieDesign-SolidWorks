using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using System;
using System.Text;
using System.Windows;
using System.IO;
using netDxf;
using netDxf.Entities;
using netDxf.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Media;
using System.Runtime.InteropServices; 
using System.Diagnostics;
using DieDesignApp03.Geometry;
using DieDesignApp03.sub;
using DieDesignApp03.Core;

namespace DieDesignApp03
{
    public partial class MainWindow : Window
    {
        private GeometryModule geometryModule;
        private CreatStrip createstripModule;
        private StripBuilderV2 stripbiulderModule;
        private ComputeForces computeforcesModule;
        private PlanStationsModule planstationsModule;
        private Calculate calculateModule;
        private DieSetBuilder DieSetBuilderModule;

        private SolidWorks.Interop.sldworks.SldWorks swApp;
        private ModelDoc2 swModel;

        
        public MainWindow()
        {
            InitializeComponent();
            try
            {
                object swObj = Marshal.GetActiveObject("SldWorks.Application");
                swApp = (SolidWorks.Interop.sldworks.SldWorks)swObj;
                MessageBox.Show("✅ باز موفقیت‌آمیز بود SolidWorks اتصال به");
            }
            catch (COMException comEx)
            {
                MessageBox.Show("❌: GetActiveObject در COMException\n" + comEx.Message);

                this.swApp = new SolidWorks.Interop.sldworks.SldWorks();

                swApp.Visible = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("❌ : GetActiveObject خطای عمومی در\n" + ex.Message);

                this.swApp = new SolidWorks.Interop.sldworks.SldWorks();

                swApp.Visible = true;
            }

            
            createstripModule = new CreatStrip(swApp);
            computeforcesModule = new ComputeForces();
            planstationsModule = new PlanStationsModule();
            DieSetBuilderModule = new DieSetBuilder(swApp);
            geometryModule = new GeometryModule(swApp, createstripModule, computeforcesModule, planstationsModule , DieSetBuilderModule);

            stripbiulderModule = new StripBuilderV2(swApp);
            calculateModule = new Calculate(swApp, computeforcesModule);
        }
        
        public class SketchLabel
        {
            public double X { get; set; }
            public double Y { get; set; }
            public string Label { get; set; }
            public double Radius { get; set; }
            public List<netDxf.Vector2> ShapePoints { get; set; }

            public SketchLabel() { } 
            public SketchLabel(double x, double y, string label, double radius, List<netDxf.Vector2> shapePoints = null)
            {
                X = x;
                Y = y;
                Label = label;
                Radius = radius;
                ShapePoints = shapePoints;
            }
        }
        public class StationResult
        {
            public int StationIndex { get; set; }
            public double ForceN { get; set; }         // N
            public double Force_kN => ForceN / 1000.0; // kN
            public double Force_tonf => ForceN / 9810.0;
            public double CopX { get; set; }           // mm
            public double CopY { get; set; }           // mm
            public double TotalForceN { get { return ForceN; } }
        }
        public class FeatureItem
        {
            public string Label { get; set; }
            public double X { get; set; }          // مرکز هندسی (برای دایره = مرکز، برای شکل = centroid)
            public double Y { get; set; }
            public bool IsCircle { get; set; }
            public double Radius { get; set; }     // اگر دایره باشد
            public List<netDxf.Vector2> ShapePoints { get; set; } // اگر شکل بسته باشد
            public double Perimeter { get; set; }  // mm
            public double Area { get; set; }       // mm^2
        }
        public class NormalizedResult
        {
            public List<SketchLabel> NewList { get; set; }
        }

        // ===== Bend planning state =====
        public List<string> _lastBendLabels = new List<string>();
        public List<List<string>> _lastBendPlan = new List<List<string>>();
        public double sheetThickness = 0;
        public double stripWidth = 0;
        private double offset = 0;
        private double edgeScrap = 0;

        
        //  دکمه لود فایل 
        private void LoadPartButton_Click(object sender, RoutedEventArgs e)
        {
            string dxfPath = @"D:\Education\Project Finaaaaaaaaaaaaal\Back Up Files\Part1_Flat.dxf";

            Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog();
            openFileDialog.Filter = "STEP/SLDPRT Files|*.step;*.stp;*.sldprt";
            if (openFileDialog.ShowDialog() == true)
            {
                string filePath = openFileDialog.FileName;
                swModel = OpenPartFile(filePath);
                if (swModel != null)
                {
                    int errors = 0;
                    swApp.ActivateDoc2(swModel.GetTitle(), false, ref errors);

                    if (geometryModule.IsSheetMetal(swModel))
                    {
                        geometryModule.ShowFlatPattern(swModel);

                        geometryModule.ExportFlatPatternToDXF(swModel);

                        geometryModule.ExtractBendAngles(swModel);

                        geometryModule.ShowBendLinesInfo(swModel);

                        geometryModule.ExtractBendLinesFromFlatPattern(swApp, false);

                        geometryModule.GetPieceDimensions(dxfPath , swModel);
                    }
                    else
                    {
                        MessageBox.Show("مدل شیت‌متال نیست یا فلت‌پترن ندارد.");
                    }
                }
            }
        }
        
        private ModelDoc2 OpenPartFile(string path)
        {
            string ext = Path.GetExtension(path).ToLower();
            int errors = 0, warnings = 0;

            if (ext == ".sldprt")
            {
                return (ModelDoc2)swApp.OpenDoc6(path, (int)swDocumentTypes_e.swDocPART,
                    (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref errors, ref warnings);
            }
            else if (ext == ".step" || ext == ".stp")
            {
                ImportStepData importData = (ImportStepData)swApp.GetImportFileData(path);
                importData.MapConfigurationData = true;
                return (ModelDoc2)swApp.LoadFile4(path, "", importData, ref errors);
            }
            else
            {
                MessageBox.Show("فرمت فایل پشتیبانی نمی‌شود.");
                return null;
            }
        }
      
        

    }

}