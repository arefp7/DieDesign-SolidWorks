using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using netDxf;
using netDxf.Entities;
using netDxf.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DieDesignApp03.sub
{
    class Calculate
            {
        private readonly SolidWorks.Interop.sldworks.SldWorks swApp;
        private ComputeForces computeforcesModule;
        private double edgeScrap;
        private double offset;
        private double ST;
        private double stripWidth;

        public Calculate(
        SolidWorks.Interop.sldworks.SldWorks app,
        ComputeForces computeForces
            )
        {
            this.swApp = app;
            this.computeforcesModule = computeForces;

        }

        public Tuple<double, double ,double ,double , double> calculate(string dxfPath, ModelDoc2 model,string material)
        {
            var dxf = netDxf.DxfDocument.Load(dxfPath);
            
            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;

            // 1) LWPOLYLINE ها
            foreach (var lw in dxf.LwPolylines)
            {
                if (!lw.IsClosed) continue;
                foreach (var v in lw.Vertexes)
                {
                    minX = Math.Min(minX, v.Position.X);
                    maxX = Math.Max(maxX, v.Position.X);
                    minY = Math.Min(minY, v.Position.Y);
                    maxY = Math.Max(maxY, v.Position.Y);
                }
            }

            // 2) POLYLINE ها
            foreach (var pl in dxf.Polylines)
            {
                if (!pl.IsClosed) continue;
                foreach (var v in pl.Vertexes)
                {
                    minX = Math.Min(minX, v.Position.X);
                    maxX = Math.Max(maxX, v.Position.X);
                    minY = Math.Min(minY, v.Position.Y);
                    maxY = Math.Max(maxY, v.Position.Y);
                }
            }

            // 3) LINE ها
            foreach (var ln in dxf.Lines)
            {
                minX = Math.Min(minX, ln.StartPoint.X);
                maxX = Math.Max(maxX, ln.StartPoint.X);
                minY = Math.Min(minY, ln.StartPoint.Y);
                maxY = Math.Max(maxY, ln.StartPoint.Y);

                minX = Math.Min(minX, ln.EndPoint.X);
                maxX = Math.Max(maxX, ln.EndPoint.X);
                minY = Math.Min(minY, ln.EndPoint.Y);
                maxY = Math.Max(maxY, ln.EndPoint.Y);
            }

            // 4) ARC ها
            foreach (var a in dxf.Arcs)
            {
                var cx = a.Center.X;
                var cy = a.Center.Y;
                var r = a.Radius;

                minX = Math.Min(minX, cx - r);
                maxX = Math.Max(maxX, cx + r);
                minY = Math.Min(minY, cy - r);
                maxY = Math.Max(maxY, cy + r);
            }

            // 5) CIRCLE ها
            foreach (var c in dxf.Circles)
            {
                minX = Math.Min(minX, c.Center.X - c.Radius);
                maxX = Math.Max(maxX, c.Center.X + c.Radius);
                minY = Math.Min(minY, c.Center.Y - c.Radius);
                maxY = Math.Max(maxY, c.Center.Y + c.Radius);
            }

            // 6) ELLIPSE ها
            foreach (var e in dxf.Ellipses)
            {
                double rx = e.MajorAxis / 2.0;
                double ry = e.MinorAxis / 2.0;

                minX = Math.Min(minX, e.Center.X - rx);
                maxX = Math.Max(maxX, e.Center.X + rx);
                minY = Math.Min(minY, e.Center.Y - ry);
                maxY = Math.Max(maxY, e.Center.Y + ry);
            }

            // خروجی
            double length = maxX - minX;
            double width = maxY - minY;

            stripWidth = width; 

            offset = length; 


            //---------------------------------------------------------------
            
            // 1) محاسبه فاصله پایه از هندسه
            double partLength = offset;


            // 2) گرفتن حداقل مقادیر وب/بریج بر اساس جنس و ضخامت
            var rules = CalculateBridgeAndTolerance(material, Sheet_Thickness(model));

            double minHoleToHole = rules.Item1; // وب بین سوراخ‌ها
            double minHoleToEdge = rules.Item2; // فاصله سوراخ تا لبه

            
            edgeScrap = Math.Max(1.8 * Sheet_Thickness(model), minHoleToEdge);
            
            double scrapAllowance = Math.Max(1.2 * Sheet_Thickness(model), minHoleToEdge);
            double pitch = Math.Max(offset + scrapAllowance + 2.0 * Sheet_Thickness(model),
                                    minHoleToHole + scrapAllowance);

            double CarrierWidth = 0;
            CarrierWidth = Math.Max(1.8 * Sheet_Thickness(model), 0.25 * pitch);

            edgeScrap = 1.8 * Sheet_Thickness(model);
            stripWidth += edgeScrap ;


            /*MessageBox.Show($"offset {offset}"
                + $"\n edgeScrap {edgeScrap}"
                + $"\n sheetThickness {Sheet_Thickness(model)}"
                + $"\n scrapAllowance {scrapAllowance}"
                + $"\n minHoleToEdge {minHoleToEdge}"
                + $"\n minHoleToHole {minHoleToHole}"
                + $"\n CarrierWidth {CarrierWidth}"
                + $"\n stripWidth {stripWidth}"
                + $"\n pitch {pitch}"
                );*/

            return Tuple.Create(pitch, stripWidth ,CarrierWidth ,partLength ,edgeScrap);

           

        }
        
        private Tuple<double, double> CalculateBridgeAndTolerance(string material, double thickness)
        {
            double minHoleToHole; // وب یا بریج بین دو سوراخ
            double minHoleToEdge; // فاصله سوراخ تا لبه

            switch (material.ToLower())
            {
                case "steel":
                    minHoleToHole = thickness * 2.0;
                    minHoleToEdge = thickness * 1.5;
                    break;
                case "stainlesssteel":
                    minHoleToHole = thickness * 2.2;
                    minHoleToEdge = thickness * 1.7;
                    break;
                case "aluminum":
                case "brass":
                case "copper":
                    minHoleToHole = thickness * 1.2;
                    minHoleToEdge = thickness * 1.0;
                    break;
                case "galvanized":
                    minHoleToHole = thickness * 1.5;
                    minHoleToEdge = thickness * 1.2;
                    break;
                default:
                    minHoleToHole = thickness * 2.0;
                    minHoleToEdge = thickness * 1.5;
                    break;
            }

            return Tuple.Create(minHoleToHole, minHoleToEdge);
        }


        public double Sheet_Thickness(ModelDoc2 model)
        {
            // گرفتن ضخامت شیت متال

            Feature feat = model.FirstFeature();

            while (feat != null)
            {
                if (feat.GetTypeName2() == "SheetMetal")
                {
                    var sheetData = feat.GetDefinition() as ISheetMetalFeatureData;
                    if (sheetData != null)
                        ST = sheetData.Thickness * 1000.0; // میلی متر
                    break;
                }
                feat = feat.GetNextFeature();
            }

            return ST;
        }
    }
}
