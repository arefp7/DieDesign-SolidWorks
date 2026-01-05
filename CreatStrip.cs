using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using System.Windows;
using System.IO;
using static DieDesignApp03.MainWindow;

namespace DieDesignApp03.sub
{
    class CreatStrip
    {
        private SolidWorks.Interop.sldworks.SldWorks swApp;
        private ModelDoc2 swModel;

        public CreatStrip(SolidWorks.Interop.sldworks.SldWorks swApp)
        {
            swApp = new SolidWorks.Interop.sldworks.SldWorks();
            swModel = (ModelDoc2)swApp.ActiveDoc;
        }
        

        IEnumerable<string> ParseLabels(string entry)
        {
            if (string.IsNullOrWhiteSpace(entry)) yield break;
            string left = entry.Split(':')[0]; // اگر بعد از ":" توضیح داشته باشی
            string[] parts = System.Text.RegularExpressions.Regex.Split(left, @"[,،]+");
            for (int i = 0; i < parts.Length; i++)
            {
                string lab = parts[i].Trim();
                if (!string.IsNullOrEmpty(lab))
                    yield return lab;
            }
        }

        public double HalfExtentX(SketchLabel s)
                => (s.Radius > 0) ? s.Radius
                : 0.5 * (s.ShapePoints.Max(p => p.X) - s.ShapePoints.Min(p => p.X));

        public void DrawPilotAtStation(ModelDoc2 swModel, int stationIndex, double xLeadIn, double pitch, double yCenter, double diaMm)
        {
            bool sel = swModel.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!sel) return;

            swModel.SketchManager.InsertSketch(true);

            double cx = (xLeadIn + stationIndex * pitch) / 1000.0; // m
            double cy = (yCenter) / 1000.0;                        // m
            swModel.SketchManager.CreateCircleByRadius(cx, cy, 0, (diaMm / 2.0) / 1000.0);

            swModel.SketchManager.InsertSketch(true);
            swModel.EditRebuild3();
        }

        public void CreateStripStepByStepByOrderWithTopFace(
            SolidWorks.Interop.sldworks.SldWorks swApp,
            double stripWidth, double stripLength, double stripThickness,
            List<SketchLabel> holeList, // همون newHoleList
            List<string> result_,
            double pitch)
        {
            
            

            int errors = 0, warnings = 0;

            ModelDoc2 swModel = (ModelDoc2)swApp.NewDocument(
                swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart),
                0, 0, 0);
            swApp.ActivateDoc2(swModel.GetTitle(), false, ref errors);

            // ورق خام
            swModel.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            swModel.SketchManager.InsertSketch(true);
            swModel.SketchManager.CreateCornerRectangle(
                0, 0, 0,
                stripLength / 1000.0, stripWidth / 1000.0, 0);
            swModel.SketchManager.InsertSketch(true);

            FeatureManager featMgr = swModel.FeatureManager;
            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, stripThickness / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            swModel.Extension.SelectByID2(baseFeature.Name, "BODYFEATURE", 0, 0, 0, false, 0, null, 0);
            
            double edgeScrap = 1.8 * stripThickness;
            
            // انتخاب فیس بالای قطعه برای ایجاد صفحه  مرجع
            swModel.Extension.SelectByID2("", "FACE",
                        stripLength / 2000.0, stripThickness / 1000.0, -stripWidth / 2000.0,
                        false, 0, null, 0);

            // ایجاد صفحه مرجع منطبق (coincident) بر فیس
            Feature planeFeat = swModel.FeatureManager.InsertRefPlane(
                (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_Coincident,
                0, 0, 0, 0, 0) as Feature;
            // نام‌گذاری صفحه برای دسترسی آسان
            planeFeat.Name = "Top";

            double maxHalfExtentX = holeList.Select(HalfExtentX).DefaultIfEmpty(0).Max();
            double leadIn = edgeScrap + maxHalfExtentX;

            // اطلاعات پیلوت گذاری
            double pilotPinDia = 5.00;          // قطر سنجاق پایلوت (قابل تنظیم)
            double pilotHoleDia = pilotPinDia + 0.02; // سوراخ قطعه (کلیرنس کم)
            int pilotStartStation = 1;       // از استیشن 1 یا 2 شروع کن
            int pilotCount = 2;              // چند پایلوت می‌خوای
            double centerY = stripWidth / 2.0;  // وسط نوار

            // -------- حلقه اصلی ایجاد سوراخ‌ها --------
            int stationCount = result_.Count;
            for (int i = 0; i < stationCount; i++)
            {
                int st = pilotStartStation + i;
                DrawPilotAtStation(swModel, st, leadIn, pitch, centerY, pilotHoleDia);
                for (int j = 0; j <= i; j++)
                {
                    foreach (var lab in ParseLabels(result_[j]))
                    {
                        var item = holeList.FirstOrDefault(h => string.Equals(h.Label, lab, StringComparison.OrdinalIgnoreCase));
                        if (item == null)
                        {
                            continue;
                        }

                        double offsetX = leadIn + i * pitch;
                        double realX = item.X + offsetX;
                        double realY = item.Y;

                        bool selPlane = swModel.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
                        if (!selPlane) { continue; }

                        swModel.SketchManager.InsertSketch(true);

                        swModel.ViewZoomin(); // ارور مسخره

                        if (item.Radius > 0)
                        {
                            swModel.SketchManager.CreateCircleByRadius(
                                realX / 1000.0, realY / 1000.0, 0,
                                item.Radius / 1000.0
                            );
                        }
                        else if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                        {
                            for (int k = 0; k < item.ShapePoints.Count; k++)
                            {
                                var p1 = item.ShapePoints[k];
                                var p2 = item.ShapePoints[(k + 1) % item.ShapePoints.Count];
                                swModel.SketchManager.CreateLine(
                                    (p1.X + offsetX) / 1000.0, (p1.Y) / 1000.0, 0,
                                    (p2.X + offsetX) / 1000.0, (p2.Y) / 1000.0, 0
                                );
                                
                            }
                        }

                        swModel.ClearSelection2(true);
                        swModel.SketchManager.InsertSketch(true);

                        Feature cutFeat = swModel.FeatureManager.FeatureCut3(
                            true, false, false,
                            (int)swEndConditions_e.swEndCondThroughAll,
                            (int)swEndConditions_e.swEndCondThroughAll,
                            0, 0, false, false, false, false, 0, 0,
                            false, false, false, false, false, false,
                            false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                        );
                        swModel.EditRebuild3();

                        if (cutFeat != null)
                          cutFeat.Name = $"Cut_{item.Label}_Stage_{i + 1}";
                  }
              }
          }
          swModel.ViewZoomtofit2();
       }
    }
}
