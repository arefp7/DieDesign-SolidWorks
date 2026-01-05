using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

// NOTE: سازگار با VS2015 (C# 6). از tuple استفاده نشده.

namespace DieDesignApp03.Core
{
    public struct Pt2
    {
        public double X;
        public double Y;
        public Pt2(double x, double y) { X = x; Y = y; }
    }

    public class TrimStep
    {
        public int StationIndex;                 // در کدام ایستیشن
        public List<List<Pt2>> Polygons;         // هر پلی‌گون لیستی از نقاط (بسته)
        public TrimStep()
        {
            Polygons = new List<List<Pt2>>();
        }
    }

    public class BendDef
    {
        public int StationIndex;
        public double XLocalMm;                  // محل خط خم نسبت به مبدا قطعه در همان ایستیشن (mm)
        public string Note;                      // توضیحی مثل "90deg up"
    }

    public class StripBuildOptions
    {
        public double StripWidthMm;
        public double StripLengthMm;
        public double ThicknessMm;
        public double PitchMm;
        public double LeadInMm;

        public List<DieDesignApp03.MainWindow.SketchLabel> Holes; // از پروژه‌ی شما
        public List<string> Plan;                                  // برچسب‌ها به صورت "A,B,C"

        // پایلوت‌ها
        public List<int> PilotStations;          // فهرست ایندکس ایستیشن‌هایی که پایلوت دارند
        public double PilotYmm;
        public double PilotHoleDiaMm;

        // Trim/Notchهای مرحله‌ای (نسبت به مختصات قطعه)
        public List<TrimStep> TrimSteps;

        // Final Blank (پروفایل نهایی قطعه) - لازم اگر می‌خواهید در یک استیشن جدا کات اف شود
        public int FinalBlankStation;            // اگر <0 نباشد، در این استیشن پروفایل نهایی کات می‌شود
        public List<Pt2> FinalBlankProfile;      // پلی‌لاین بسته نسبت به مبدا قطعه

        // Bend markers (فقط نمایش خط خم)
        public List<BendDef> BendLines;

        public StripBuildOptions()
        {
            Holes = new List<DieDesignApp03.MainWindow.SketchLabel>();
            Plan = new List<string>();
            PilotStations = new List<int>();
            TrimSteps = new List<TrimStep>();
            BendLines = new List<BendDef>();
            FinalBlankStation = -1;
            FinalBlankProfile = new List<Pt2>();
        }
    }

    public class StripBuilderV2
    {
        private readonly SolidWorks.Interop.sldworks.SldWorks swApp;

        public StripBuilderV2(SolidWorks.Interop.sldworks.SldWorks app)
        {
            swApp = app;
        }

        public bool Build(StripBuildOptions opt, out string message)
        {
            message = "OK";
            if (swApp == null) { message = "swApp تهی است."; return false; }
            if (opt == null) { message = "opt تهی است."; return false; }
            if (opt.StripWidthMm <= 0 || opt.StripLengthMm <= 0 || opt.PitchMm <= 0 || opt.ThicknessMm <= 0)
            { message = "ابعاد/گام نامعتبر."; return false; }
            if (opt.Plan == null || opt.Plan.Count == 0) { message = "Plan خالی است."; return false; }

            int errors = 0, warnings = 0;
            string tpl = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            ModelDoc2 model = (ModelDoc2)swApp.NewDocument(tpl, 0, 0, 0);
            if (model == null) { message = "ساخت سند جدید نشد."; return false; }
            swApp.ActivateDoc2(model.GetTitle(), false, ref errors);

            // 1) نوار (اسکچ روی Top Plane)
            SelectTopPlane(model);
            model.SketchManager.InsertSketch(true);
            model.SketchManager.CreateCornerRectangle(0, 0, 0, opt.StripLengthMm / 1000.0, opt.StripWidthMm / 1000.0, 0);
            model.SketchManager.InsertSketch(true);
            model.FeatureManager.FeatureExtrusion2(true, false, false, 0, 0,
                opt.ThicknessMm / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, true, true, 0, 0, false);

            // 2) خطوط ایستیشن
            DrawStationLines(model, opt);

            // 3) حلقه‌ی ایستیشن‌ها
            for (int i = 0; i < opt.Plan.Count; i++)
            {
                double stationX = opt.LeadInMm + i * opt.PitchMm;

                // 3-1) سوراخ‌ها/شکل‌ها طبق Plan
                var labels = SplitLabels(opt.Plan[i]);
                for (int li = 0; li < labels.Count; li++)
                {
                    var item = FindLabel(opt.Holes, labels[li]);
                    if (item == null) continue;

                    if (item.Radius > 0)
                    {
                        model.ViewZoomin();
                        // دایره
                        double cx = (stationX + item.X) / 1000.0;
                        double cy = (item.Y) / 1000.0;
                        double r = (item.Radius) / 1000.0;
                        StartSketch(model);
                        model.SketchManager.CreateCircleByRadius(cx, cy, 0, r);
                        EndSketchAndCut(model);
                    }
                    else if (item.ShapePoints != null && item.ShapePoints.Count >= 3)
                    {
                        // پلی‌گون
                        StartSketch(model);
                        for (int k = 0; k < item.ShapePoints.Count; k++)
                        {
                            var a = item.ShapePoints[k];
                            var b = item.ShapePoints[(k + 1) % item.ShapePoints.Count];
                            model.SketchManager.CreateLine(
                                (stationX + a.X) / 1000.0, a.Y / 1000.0, 0,
                                (stationX + b.X) / 1000.0, b.Y / 1000.0, 0);
                        }
                        EndSketchAndCut(model);
                    }
                }

                // 3-2) پایلوت (اگر این استیشن پایلوت دارد)
                if (opt.PilotStations != null && opt.PilotStations.Contains(i))
                {
                    StartSketch(model);
                    model.SketchManager.CreateCircleByRadius(stationX / 1000.0, opt.PilotYmm / 1000.0, 0, (opt.PilotHoleDiaMm / 2.0) / 1000.0);
                    EndSketchAndCut(model);
                }

                // 3-3) Trim/Notch مرحله‌ای
                if (opt.TrimSteps != null && opt.TrimSteps.Count > 0)
                {
                    for (int ts = 0; ts < opt.TrimSteps.Count; ts++)
                    {
                        model.ViewZoomin();
                        var step = opt.TrimSteps[ts];
                        if (step.StationIndex != i || step.Polygons == null) continue;

                        for (int pg = 0; pg < step.Polygons.Count; pg++)
                        {
                            var poly = step.Polygons[pg];
                            if (poly == null || poly.Count < 3) continue;

                            StartSketch(model);
                            for (int k = 0; k < poly.Count; k++)
                            {
                                Pt2 a = poly[k];
                                Pt2 b = poly[(k + 1) % poly.Count];
                                model.SketchManager.CreateLine(
                                    (stationX + a.X) / 1000.0, a.Y / 1000.0, 0,
                                    (stationX + b.X) / 1000.0, b.Y / 1000.0, 0);
                            }
                            EndSketchAndCut(model);
                        }
                    }
                }

                // 3-4) Bend line markers (فقط خط مرکز خم)
                if (opt.BendLines != null && opt.BendLines.Count > 0)
                {
                    for (int bi = 0; bi < opt.BendLines.Count; bi++)
                    {
                        model.ViewZoomin();
                        var bd = opt.BendLines[bi];
                        if (bd.StationIndex != i) continue;
                        StartSketch(model);
                        // خط خم ساده در عرض نوار
                        double x = (stationX + bd.XLocalMm) / 1000.0;
                        model.SketchManager.CreateCenterLine(x, 0, 0, x, opt.StripWidthMm / 1000.0, 0);
                        model.SketchManager.InsertSketch(true);
                    }
                }

                // 3-5) Final Blank (کات‌اف نهایی قطعه)
                if (opt.FinalBlankStation == i && opt.FinalBlankProfile != null && opt.FinalBlankProfile.Count >= 3)
                {
                    StartSketch(model);
                    for (int k = 0; k < opt.FinalBlankProfile.Count; k++)
                    {
                        model.ViewZoomin();
                        Pt2 a = opt.FinalBlankProfile[k];
                        Pt2 b = opt.FinalBlankProfile[(k + 1) % opt.FinalBlankProfile.Count];
                        model.SketchManager.CreateLine(
                            (stationX + a.X) / 1000.0, a.Y / 1000.0, 0,
                            (stationX + b.X) / 1000.0, b.Y / 1000.0, 0);
                    }
                    EndSketchAndCut(model);
                }
            }

            model.ViewZoomtofit2();
            return true;
        }

        // ==== Helpers ====

        private static void SelectTopPlane(ModelDoc2 model)
        {
            model.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
        }

        private static void StartSketch(ModelDoc2 model)
        {
            SelectTopPlane(model);
            model.SketchManager.InsertSketch(true);
        }

        private static void EndSketchAndCut(ModelDoc2 model)
        {
            model.SketchManager.InsertSketch(true);
            model.EditRebuild3();
            model.FeatureManager.FeatureCut3(
                            true, false, false,
                            (int)swEndConditions_e.swEndCondThroughAll,
                            (int)swEndConditions_e.swEndCondThroughAll,
                            0, 0, false, false, false, false, 0, 0,
                            false, false, false, false, false, false,
                            false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                        );
        }

        private static List<string> SplitLabels(string csv)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(csv)) return list;
            string[] parts = csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
                list.Add(parts[i].Trim());
            return list;
        }

        private static DieDesignApp03.MainWindow.SketchLabel FindLabel(List<DieDesignApp03.MainWindow.SketchLabel> set, string lab)
        {
            if (set == null) return null;
            for (int i = 0; i < set.Count; i++)
            {
                if (string.Equals(set[i].Label, lab, StringComparison.OrdinalIgnoreCase))
                    return set[i];
            }
            return null;
        }

        private static void DrawStationLines(ModelDoc2 model, StripBuildOptions opt)
        {
            // خط‌چین عمودی برای فهم استیشن‌ها (نمایشی)
            StartSketch(model);
            for (int i = 0; i < opt.Plan.Count; i++)
            {
                double x = (opt.LeadInMm + i * opt.PitchMm) / 1000.0;
                model.SketchManager.CreateCenterLine(x, 0, 0, x, opt.StripWidthMm / 1000.0, 0);
            }
            model.SketchManager.InsertSketch(true);
        }
    }
}
