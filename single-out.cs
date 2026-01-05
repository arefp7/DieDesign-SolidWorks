using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using System.Windows;
using System.IO;
using System.Runtime.InteropServices;
using DieDesignApp03.Core;
using netDxf.Entities;
using DieDesignApp03.sub;
using System.Windows.Controls;
using System.Windows.Media;
using static DieDesignApp03.MainWindow;
using netDxf;
using netDxf.Entities;
using System.Collections.Generic;
using System.Linq;
using ClipperLib;
using netDxf.Tables;
using DxfLayer = netDxf.Tables.Layer;
using System.Globalization;
// alias برای خوانایی
using Path = System.Collections.Generic.List<ClipperLib.IntPoint>;
using Paths = System.Collections.Generic.List<System.Collections.Generic.List<ClipperLib.IntPoint>>;
using System.Diagnostics;

namespace DieDesignApp03.sub
{
    class single_out
    {
        private SolidWorks.Interop.sldworks.SldWorks swApp;
        private CreatStrip createstripModule;
        private ComputeForces computeforcesModule;
        private PlanStationsModule planstationsModule;
        private DieSetBuilder DieSetBuilderModule;
        private ModelDoc2 swModel;

        public single_out(
        SolidWorks.Interop.sldworks.SldWorks app,
        CreatStrip createStrip,
        ComputeForces computeForces,
        PlanStationsModule planStations,
        DieSetBuilder DieSetBuilder
            )
        {
            this.swApp = app;
            this.createstripModule = createStrip;
            this.computeforcesModule = computeForces;
            this.planstationsModule = planStations;
            this.DieSetBuilderModule = DieSetBuilder;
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

        public void create_strip(
            SolidWorks.Interop.sldworks.SldWorks swApp,
            double pitch,
            double stripWidth,
            double edgeScrap,
            double carrierwidth,
            double stripLength,
            double stripThickness,
            double partlength,
            List<string> result_,
            List<SketchLabel> holeList // همون newHoleList
            )
        {


            int errors = 0, warnings = 0;

            ModelDoc2 swModel = (ModelDoc2)swApp.NewDocument(
                swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart),
                0, 0, 0);
            swApp.ActivateDoc2(swModel.GetTitle(), false, ref errors);

            double b = edgeScrap + partlength + 5 * pitch;
            // ورق خام وب کریر
            swModel.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);

            swModel.SketchManager.InsertSketch(true);

            swModel.SketchManager.CreateCornerRectangle(
                0, (stripWidth + carrierwidth) / 1000, 0,
                b / 1000.0, stripWidth / 1000.0, 0);

            swModel.SketchManager.InsertSketch(true);

            FeatureManager featMgr = swModel.FeatureManager;
            Feature baseFeature1 = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, stripThickness / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            swModel.Extension.SelectByID2(baseFeature1.Name, "BODYFEATURE", 0, 0, 0, false, 0, null, 0);

            double a = edgeScrap + partlength + 3 * pitch;

            // ورق خام برای قطعه
            swModel.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            swModel.SketchManager.InsertSketch(true);

            swModel.SketchManager.CreateCornerRectangle(
                0, 0, 0,
                a / 1000.0, stripWidth / 1000.0, 0);

            swModel.SketchManager.InsertSketch(true);


            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, stripThickness / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            swModel.Extension.SelectByID2(baseFeature.Name, "BODYFEATURE", 0, 0, 0, false, 0, null, 0);



            // انتخاب فیس بالای قطعه برای ایجاد صفحه  مرجع
            swModel.Extension.SelectByID2("", "FACE",
                        a / 2000.0, stripThickness / 1000.0, -stripWidth / 2000.0,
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
            //double pilotPinDia = 5.00;          // قطر سنجاق پایلوت (قابل تنظیم)
            //double pilotHoleDia = pilotPinDia + 0.02; // سوراخ قطعه (کلیرنس کم)
            //int pilotStartStation = 1;       // از استیشن 1 یا 2 شروع کن
            //int pilotCount = 2;              // چند پایلوت می‌خوای
            //double centerY = stripWidth / 2.0;  // وسط نوار



            // -------- حلقه ایجاد پایلوت‌ها --------
            int stationCount = result_.Count;
            for (int q = 0; q < 6; q++)
            {

                double realX = (q * pitch) + leadIn;
                double realY = stripWidth + carrierwidth / 2;

                bool selPlane = swModel.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
                if (!selPlane) { continue; }

                swModel.SketchManager.InsertSketch(true);

                //swModel.ViewZoomin(); // ارور مسخره

                swModel.SketchManager.CreateCircleByRadius(
                    realX / 1000.0, realY / 1000.0, 0, 0.005
                );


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
                    cutFeat.Name = $"Cut_Pilot{q + 1}";


            }

            //swModel.ViewZoomtofit2();


            // -------- حلقه اصلی ایجاد سوراخ‌ها --------

            for (int i = 0; i < stationCount + 1; i++)
            {
                for (int j = 0; j <= i; j++)
                {
                    if (j == stationCount)
                        break;

                    foreach (var lab in ParseLabels(result_[j]))
                    {
                        var item = holeList.FirstOrDefault(h => string.Equals(h.Label, lab, StringComparison.OrdinalIgnoreCase));
                        if (item == null)
                        {
                            continue;
                        }

                        double offsetX = edgeScrap + ((i + 1) * pitch);
                        double realX = item.X + offsetX;
                        double realY = item.Y + edgeScrap;

                        bool selPlane = swModel.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
                        if (!selPlane) { continue; }

                        swModel.SketchManager.InsertSketch(true);

                        //swModel.ViewZoomin(); // ارور مسخره

                        if (item.Radius > 0)
                        {
                            swModel.SketchManager.CreateCircleByRadius(
                                realX / 1000.0, realY / 1000.0, 0,
                                item.Radius / 1000.0
                            );
                        }
                        else if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                        {
                            if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                            {
                                var endsThisPoly = new List<SketchPoint>();

                                for (int k = 0; k < item.ShapePoints.Count; k++)
                                {
                                    var p1 = item.ShapePoints[k];
                                    var p2 = item.ShapePoints[(k + 1) % item.ShapePoints.Count];

                                    double ax = (p1.X + offsetX) / 1000.0;
                                    double ay = (p1.Y + edgeScrap) / 1000.0;
                                    double bx = (p2.X + offsetX) / 1000.0;
                                    double by = (p2.Y + edgeScrap) / 1000.0;

                                    var seg = (SketchSegment)swModel.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);

                                    // فقط اگر Line بود، Start/End بگیر
                                    var ln = seg as SketchLine;
                                    if (ln != null)
                                    {
                                        var sp = ln.GetStartPoint2() as SketchPoint;
                                        var ep = ln.GetEndPoint2() as SketchPoint;
                                        if (sp != null) endsThisPoly.Add(sp);
                                        if (ep != null) endsThisPoly.Add(ep);
                                    }
                                }

                                // ✅ نقاط نزدیک این چندضلعی را Merge کن (مثل قسمت اول)
                                MergeClosePoints_SW2018(swModel, endsThisPoly, 1e-5); // ~0.01mm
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


            //swModel.ViewZoomtofit2();
            swModel.EditRebuild3();

            string dxfpath = @"D:\Education\Project Finaaaaaaaaaaaaal\Back Up Files\between_preview.dxf";

            var dxflist = new List<SketchLabel>();

            dxflist = getdimension(dxfpath);

            var normalized = BuildNormalizedHoleList(dxflist, stripWidth + carrierwidth);
            var newdxflist = normalized.NewList;

            foreach (var item in newdxflist)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"Label: {item.Label}");

                foreach (var pt in item.ShapePoints)
                {
                    sb.AppendLine($"X = {pt.X}, Y = {pt.Y}");
                }

                //MessageBox.Show(sb.ToString());
            }

            // -------- حلقه ایجاد بین‌ها --------
            if (newdxflist == null || newdxflist.Count == 0 || stationCount <= 0) return;

            // هر ایستیشن: انتقال به اندازه‌ی pitch در X + leadIn
            for (int q = 0; q < 4; q++)
            {
                double stationX = leadIn + (q + 2) * pitch + 7;
                var segs = new List<SketchSegment>();
                var ends = new List<SketchPoint>();
                SketchPoint firstPt = null;
                SketchPoint lastPt = null;

                foreach (var item in newdxflist)
                {
                    bool selPlane = swModel.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
                    if (!selPlane) { continue; }


                    swModel.SketchManager.InsertSketch(true);



                    if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                    {
                        var pts = item.ShapePoints;
                        var endsThisPoly = new List<SketchPoint>();

                        for (int i = 0; i < pts.Count; i++)
                        {
                            var p = pts[i];
                            var w = pts[(i + 1) % pts.Count];

                            double ax = (stationX + p.X) / 1000.0;
                            double ay = p.Y / 1000.0;
                            double bx = (stationX + w.X) / 1000.0;
                            double by = w.Y / 1000.0;

                            var seg = (SketchSegment)swModel.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);

                            // فقط اگر Line بود، Start/End بگیر
                            var ln = seg as SketchLine;
                            if (ln != null)
                            {
                                var sp = ln.GetStartPoint2() as SketchPoint;
                                var ep = ln.GetEndPoint2() as SketchPoint;
                                if (sp != null) endsThisPoly.Add(sp);
                                if (ep != null) endsThisPoly.Add(ep);
                            }
                        }

                        // ✅ مثل دکمه OK در عکس: نقاط نزدیک این چندضلعی را Merge کن
                        MergeClosePoints_SW2018(swModel, endsThisPoly, 1e-5); // ~0.01mm
                    }


                    else
                    {
                        swModel.ViewZoomin(); // ارور مسخره
                        // ---- دایره/نقطه ----
                        // item.X,item.Y مرکز، item.Radius شعاع (mm)
                        double cx = (stationX + item.X) / 1000.0;
                        double cy = (item.Y) / 1000.0;

                        double r = item.Radius;
                        if (r > 0)
                        {

                            swModel.SketchManager.CreateCircleByRadius(cx, cy, 0, r);
                        }
                        else
                        {
                            // اگر شعاع 0 است، یک دایره‌ی کوچک یا نقطه‌ی کمکی (اختیاری)
                            // swModel.SketchManager.CreateCircleByRadius(cx, cy, 0, 0.5 / MM);
                        }
                    }

                    // پایان اسکچ و Cut
                    swModel.ClearSelection2(true);
                    swModel.SketchManager.InsertSketch(true);

                    // 1) قید دادن مستقیم بین نقطه‌ی اول و آخر (برای حلقه‌ی اصلی)
                    if (firstPt != null && lastPt != null)
                    {
                        swModel.ClearSelection2(true);
                        firstPt.Select4(false, null);
                        lastPt.Select4(true, null);
                        swModel.SketchAddConstraints("sgMERGEPOINTS");
                        swModel.ClearSelection2(true);
                    }

                    /*// (اختیاری) چسباندن همه‌ی انتهاهای خیلی نزدیک به‌هم
                    double tol = 1e-6; // متر
                    for (int i = 0; i < ends.Count; i++)
                    {
                        for (int j = i + 1; j < ends.Count; j++)
                        {
                            var r = ends[i]; var s = ends[j];
                            double dx = r.X - s.X, dy = r.Y - s.Y, dz = r.Z - s.Z;
                            if (dx * dx + dy * dy + dz * dz <= tol * tol)
                            {
                                swModel.ClearSelection2(true);
                                r.Select4(false, null);
                                s.Select4(true, null);
                                swModel.SketchAddConstraints("sgMERGEPOINTS");
                            }
                        }
                    }*/

                    Feature cutFeat = swModel.FeatureManager.FeatureCut3(
                        true,   // Flip side در صورت نیاز
                        false,  // ❌ Thin feature خاموش
                        false,  // Draft
                        (int)swEndConditions_e.swEndCondThroughAll,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        0.0, 0.0,
                        false, false, false, false,
                        0.0, 0.0,
                        false, false, false, false, false, false,
                        false, false, false, false,
                        (int)swStartConditions_e.swStartSketchPlane,
                        0.0,   // FlipStartOffset (لازم در 2018)
                        false
                    );

                    swModel.EditRebuild3();

                    if (cutFeat != null)
                    {
                        // نام‌گذاری بر اساس ایستیشن و لیبل (اگر هست)
                        string lbl = string.IsNullOrWhiteSpace(item.Label) ? "Feat" : item.Label;
                        cutFeat.Name = $"Cut_{lbl}_S{q + 1}";
                    }
                }

                //swModel.ViewZoomtofit2();

           }

            string filePath = @"D:\Education\Project Finaaaaaaaaaaaaal\Test\Assem5.SLDPRT";
            //string filePath1 = @"D:\Education\Project Finaaaaaaaaaaaaal\test02\assem03.SLDASM";

            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
                                MessageBox.Show("چیدمان استریپ انجام شد");
            }
            else
            {
                MessageBox.Show("خطا!");
            }
            // ساخت کفشک بالا و پایین
            string mat = MaterialManager.GetMaterial();  // یکی از 6 رشته‌ی ثابت
            double sideM, endM, thkLower, thkUpper; string note;
            double pressTonnage = ComputeForces.ComputePressTonnage(
                material: mat,
                sheetThicknessMm: stripThickness,
                perimeterMm: stripLength + stripWidth // یا هر مقدار واقعی برای طول برش
            );

            // NEW: ورودی تناژ پرس را از همان جایی که داری بگیر (مثلاً userPressTon)
            /*double userPressTon =  مقدار تناژ پرس از UI/تنظیمات ; */

            // به‌جای CalcDieShoeParamsSimple از نسخه‌ی پرو استفاده کن:

            string shoeMat;   // NEW
            string bush;      // NEW
            double gpDia;     // NEW
            string path = @"D:\Education\Project Finaaaaaaaaaaaaal\Back Up Files";
            double sf = 100;
            double u = edgeScrap + partlength + 3 * pitch;

            CalcDieShoeParamsPro(
                sheetThicknessMm: stripThickness,
                partWidthMm: stripWidth ,
                partLengthMm: stripLength,
                material: mat,
                pressTonnage: pressTonnage,   // ← به‌جای tau
                sideMarginMm: out sideM,
                endMarginMm: out endM,
                lowerThkMm: out thkLower,
                upperThkMm: out thkUpper,
                note: out note,
                shoeMatRec: out shoeMat,    // ← متغیرهای از قبل تعریف‌شده
                bushing: out bush,
                gpDia: out gpDia
            );

            DieSetBuilderModule.BuildDieSet(
                leadIn: leadIn,
                stripWidth: stripWidth,
                result_:result_,
                holeList : holeList,
                newdxflist : newdxflist,
                edgeScrap : edgeScrap,
                carrierwidth : carrierwidth,
                u:u,
                stripWidthMm: stripWidth + sf,
                pitchMm: pitch,
                stationCount: stationCount,
                sideMarginMm: sideM,
                endMarginMm: endM,
                lowerThkMm: thkLower,
                upperThkMm: thkUpper,
                outDir: path,
                gpDiaMm: 25.0,           // 25 یا 32 یا 40
                bushingType: "BallBearing",  // یا "Plain"
                edgeOffsetMm: 30.0
            );


            /*
            // کنترل سریع
            System.Windows.MessageBox.Show(
                "Mat=" + mat +
                "\nSide=" + sideM + "  End=" + endM +
                "\nLower=" + thkLower + "  Upper=" + thkUpper +
                "\nStripW≈" + stripWidth +
                "\n" + note
            );
            */

            //ساخت ماتریس
            
            double height = 30;

            DieSetBuilderModule.Puch_Builder(u, stripWidth + carrierwidth, stripThickness, stationCount, result_, holeList, pitch, edgeScrap, leadIn, newdxflist, stripWidth, carrierwidth, path);

            DieSetBuilderModule.BendingPunch_Builder(height, stripWidth + carrierwidth , carrierwidth ,pitch , partlength , edgeScrap , path);

            DieSetBuilderModule.PiercingMatris_Builder(u ,stripWidth + carrierwidth , stripThickness, stationCount, result_,  holeList,  pitch,  edgeScrap, leadIn, newdxflist, stripWidth, carrierwidth, path );

            
            DieSetBuilderModule.BendingMatris_Builder(height, stripWidth + carrierwidth, carrierwidth,pitch,partlength , path);
            
            //ساخت استریپ گاید روی ماتریس
            double a_G = 40;
            double b_G = 10;
            double c_G = 5;

            DieSetBuilderModule.GuideOnMatris_Builder(a_G, b_G, c_G, path);

            
        }


        // =====================[ Drop-in: CalcDieShoeParamsPro ]====================
        private static void CalcDieShoeParamsPro(
            double sheetThicknessMm,
            double partWidthMm,
            double partLengthMm,
            string material,        // "Steel", "StainlessSteel", "Aluminum", "Brass", "Copper", "Galvanized"
            double pressTonnage,    // تناژ پرس (تن)
            out double sideMarginMm,
            out double endMarginMm,
            out double lowerThkMm,
            out double upperThkMm,
            out string note,
            // --- خروجی‌های جدید ---
            out string shoeMatRec,  // "SemiSteelCastIron" | "Combo" | "AllSteel"
            out string bushing,     // "Plain" | "BallBearing"
            out double gpDia        // mm
        )
        {
            if (sheetThicknessMm <= 0) throw new ArgumentOutOfRangeException("sheetThicknessMm");
            if (partWidthMm <= 0) throw new ArgumentOutOfRangeException("partWidthMm");
            if (partLengthMm <= 0) throw new ArgumentOutOfRangeException("partLengthMm");
            if (string.IsNullOrEmpty(material)) material = "Steel";

            // 1) مارجین پایه (وب‌کریر)
            double sideBase = Math.Max(30.0, 0.10 * partWidthMm);
            double endBase = Math.Max(50.0, 0.18 * partLengthMm);

            // 2) ضخامت‌های پایه از ضخامت ورق
            double lowerBase = Math.Max(35.0, 25.0 + 2.00 * sheetThicknessMm);
            double upperBase = Math.Max(28.0, 20.0 + 1.50 * sheetThicknessMm);

            // 3) ضرایب جنس
            double marginFactor = 1.00;
            double addLower = 0.0, addUpper = 0.0;
            if (material == "StainlessSteel") { marginFactor = 1.10; addLower = 6.0; addUpper = 4.0; }
            else if (material == "Galvanized") { marginFactor = 1.08; addLower = 4.0; addUpper = 3.0; }
            else if (material == "Aluminum") { marginFactor = 0.95; addLower = -2.0; addUpper = -2.0; }
            else if (material == "Brass") { marginFactor = 0.97; addLower = -1.0; addUpper = -1.0; }
            else if (material == "Copper") { marginFactor = 0.97; addLower = -1.0; addUpper = -1.0; }
            // Steel: پایه

            sideMarginMm = Math.Max(25.0, sideBase * marginFactor);
            endMarginMm = Math.Max(45.0, endBase * marginFactor);

            // 4) تناژ پرس ⇒ ضخامت‌ها + جنس پیشنهادی کفشک
            if (pressTonnage <= 80)
            {
                lowerThkMm = Math.Max(40.0, lowerBase + addLower);
                upperThkMm = Math.Max(30.0, upperBase + addUpper);
                shoeMatRec = (Math.Max(partWidthMm, partLengthMm) > 250.0) ? "Combo" : "SemiSteelCastIron";
            }
            else if (pressTonnage <= 160)
            {
                lowerThkMm = Math.Max(55.0, lowerBase + 5.0 + addLower);
                upperThkMm = Math.Max(38.0, upperBase + 3.0 + addUpper);
                shoeMatRec = "Combo";
            }
            else
            {
                lowerThkMm = Math.Max(70.0, lowerBase + 10.0 + addLower);
                upperThkMm = Math.Max(45.0, upperBase + 6.0 + addUpper);
                shoeMatRec = "AllSteel";
            }

            // 5) محافظه‌کاری
            if (sheetThicknessMm >= 2.0) { lowerThkMm += 2.0; upperThkMm += 1.0; }
            if (partWidthMm >= 150.0 || partLengthMm >= 200.0)
            {
                sideMarginMm = Math.Max(sideMarginMm, 0.12 * partWidthMm);
                endMarginMm = Math.Max(endMarginMm, 0.18 * partLengthMm);
            }

            // 6) بوش و قطر میل‌راهنما
            bushing = (sheetThicknessMm > 0.38) ? "BallBearing" : "Plain";
            gpDia = (Math.Max(partWidthMm, partLengthMm) <= 350) ? 25.0 :
                    (Math.Max(partWidthMm, partLengthMm) <= 550) ? 32.0 : 40.0;

            // 7) گرد کردن + Note
            sideMarginMm = Math.Round(sideMarginMm, 1, MidpointRounding.AwayFromZero);
            endMarginMm = Math.Round(endMarginMm, 1, MidpointRounding.AwayFromZero);
            lowerThkMm = Math.Round(lowerThkMm, 1, MidpointRounding.AwayFromZero);
            upperThkMm = Math.Round(upperThkMm, 1, MidpointRounding.AwayFromZero);

            note = $"Press={pressTonnage:0.##}t | ShoeMat={shoeMatRec} | Bushing={bushing} | GPφ={gpDia:0.#}mm";
        }



        // (اختیاری) محاسبه سریع عرض نوار/کفشک از عرض قطعه و مارجین‌ها
        private static double CalcStripWidthQuick(double partWidthMm, double sideMarginMm)
        {
            return partWidthMm + 2.0 * sideMarginMm;
        }
        // ==============================================================================================


        // مقاوم در برابر RPC_E_DISCONNECTED برای SW2018
        private void MergeClosePoints_SW2018(IModelDoc2 md, List<SketchPoint> pts, double tolMeters = 1e-5)
        {
            if (md == null || pts == null || pts.Count < 2) return;

            // 1) مختصات را یک‌بار Cache می‌کنیم تا وسط کار سراغ COM نرویم
            var alive = new bool[pts.Count];
            var xs = new double[pts.Count];
            var ys = new double[pts.Count];
            var zs = new double[pts.Count];

            for (int i = 0; i < pts.Count; i++)
            {
                try
                {
                    if (pts[i] == null) { alive[i] = false; continue; }
                    xs[i] = pts[i].X;    // ممکن است اینجا استثناء بیاید
                    ys[i] = pts[i].Y;
                    zs[i] = pts[i].Z;
                    alive[i] = true;
                }
                catch
                {
                    alive[i] = false;
                }
            }

            double tol2 = tolMeters * tolMeters;

            var skMgr = md.SketchManager;
            bool oldAddToDB = skMgr.AddToDB;
            bool oldDisp = skMgr.DisplayWhenAdded;
            skMgr.AddToDB = true;
            skMgr.DisplayWhenAdded = false;

            // 2) فقط با مختصات Cache شده فاصله را چک می‌کنیم
            for (int i = 0; i < pts.Count; i++)
            {
                if (!alive[i]) continue;

                for (int j = i + 1; j < pts.Count; j++)
                {
                    if (!alive[j]) continue;

                    double dx = xs[i] - xs[j];
                    double dy = ys[i] - ys[j];
                    double dz = zs[i] - zs[j];
                    if (dx * dx + dy * dy + dz * dz > tol2) continue;

                    // 3) تلاش برای انتخاب و Merge روی آبجکت‌های «فعلی»
                    try
                    {
                        md.ClearSelection2(true);
                        // ممکن است یکی از این دو نقطه بعد از Merge قبلی مرده باشد؛ try/catch کفایت می‌کند
                        pts[i]?.Select4(false, null);
                        pts[j]?.Select4(true, null);

                        // مثل OK در دیالوگ: اول MERGEPOINTS؛ اگر در محیط جواب نداد، COINCIDENT
                        md.SketchAddConstraints("sgMERGEPOINTS");
                        // md.SketchAddConstraints("sgCOINCIDENT"); // در صورت نیاز باز کنید

                        // بعد از یکی کردن، j دیگر معتبر نیست
                        alive[j] = false;
                    }
                    catch
                    {
                        // اگر انتخاب/قیدگذاری شکست خورد، می‌گذریم
                        continue;
                    }

                    // برای هر i یک ادغام کافی است (مثل رفتار دیالوگ)
                    break;
                }
            }

            skMgr.AddToDB = oldAddToDB;
            skMgr.DisplayWhenAdded = oldDisp;
            
        }


        /// <summary>
        /// همه‌ی Snapهای اسکچ را با نسخه 2018 شبیه "کلید مادر" روشن/خاموش می‌کند.
        /// </summary>
        public void SetAllSketchSnaps(bool enable)
        {
            if (swApp == null) return;

            int[] snaps =
            {
                (int)swUserPreferenceToggle_e.swSketchSnapsPoints,
                (int)swUserPreferenceToggle_e.swSketchSnapsIntersections,
                (int)swUserPreferenceToggle_e.swSketchSnapsGrid
            };

            foreach (var s in snaps)
                swApp.SetUserPreferenceToggle(s, enable);

            (swApp.ActiveDoc as IModelDoc2)?.GraphicsRedraw2();
        }
        // اگر آخرین نقطه تکرارِ اولی است، حذفش کن
        static void NormalizeClosed(List<netDxf.Vector2> pts)
        {
            if (pts.Count > 1)
            {
                var a = pts[0]; var b = pts[pts.Count - 1];
                if (Math.Abs(a.X - b.X) < 1e-9 && Math.Abs(a.Y - b.Y) < 1e-9)
                    pts.RemoveAt(pts.Count - 1);
            }
        }

        // جهت: مساحت امضادار >0 یعنی CCW
        static double SignedArea(IReadOnlyList<netDxf.Vector2> pts)
        {
            double A = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % pts.Count];
                A += p.X * q.Y - q.X * p.Y;
            }
            return 0.5 * A;
        }

        // روتیت: شروع از اندیس start
        static List<netDxf.Vector2> Rotate(List<netDxf.Vector2> pts, int start)
        {
            int n = pts.Count;
            var outPts = new List<netDxf.Vector2>(n);
            for (int k = 0; k < n; k++)
                outPts.Add(pts[(start + k) % n]);
            return outPts;
        }

        // پیدا کردن راسی که می‌خوای از آن شروع کنی
        // گزینه 1: پایین‌ترین Y سپس کمترین X (گوشه‌ی پایین-چپ)
        static int StartIndex_MinY_MinX(List<netDxf.Vector2> pts)
        {
            int idx = 0;
            double bestY = pts[0].Y, bestX = pts[0].X;
            for (int i = 1; i < pts.Count; i++)
            {
                var p = pts[i];
                if (p.Y < bestY - 1e-9 || (Math.Abs(p.Y - bestY) < 1e-9 && p.X < bestX))
                { bestY = p.Y; bestX = p.X; idx = i; }
            }
            return idx;
        }

        // گزینه 2: نزدیک‌ترین رأس به یک نقطهٔ مرجع (مثلاً (0,0) یا هرجایی)
        static int StartIndex_ClosestTo(List<netDxf.Vector2> pts, double refX, double refY)
        {
            int idx = 0; double best = double.PositiveInfinity;
            for (int i = 0; i < pts.Count; i++)
            {
                double dx = pts[i].X - refX, dy = pts[i].Y - refY;
                double d2 = dx * dx + dy * dy;
                if (d2 < best) { best = d2; idx = i; }
            }
            return idx;
        }


        // ========= بولی «وب بین دو قطعه» با ClipperLib =========

        public void BuildBetweenWeb_ClipperLib(
            string dxfPath,
            double pitch,
            double stripWidth,
            string previewOut,
            double edgescrap,
            double partlength,
            double carrierwidth,
            double yMin = 0.0)
        {
            // ============== تنظیمات دقیق ==============
            const double SCALE = 1000000.0;   // مقیاس بزرگ برای Clipper (دقت بالا)
            const double EPS = 1e-6;          // تلرانس هندسی کوچک

            // ----- لاگ خیلی جمع‌وجور -----
            System.Action<string> LG;
            #if DEBUG
                        LG = s => Debug.WriteLine($"[Between] {DateTime.Now:HH:mm:ss.fff}  {s}");
            #else
                        LG = s => { };
            #endif


            // --- کمکی‌ها ---
            List<List<netDxf.Vector2>> contours = BuildClosedContours_FromDoc(dxfPath, EPS);
            if (contours == null || contours.Count == 0) throw new Exception("هیچ کانتور بسته‌ای پیدا نشد.");

            var outer = PickOuter(contours);
            if (outer == null || outer.Count < 3) throw new Exception("کانتور بیرونی پیدا نشد.");

            // ابعاد خام قطعه (قبل از هر تغییری)
            double srcW = outer.Max(p => p.X) - outer.Min(p => p.X);
            double srcH = outer.Max(p => p.Y) - outer.Min(p => p.Y);
            LG($"SRC bbox (as read): W={srcW:F6} , H={srcH:F6}");
            LG($"Inputs: pitch={pitch:F6}, stripWidth={stripWidth:F6}, edgescrap={edgescrap:F6}, partlength={partlength:F6}, carrierwidth={carrierwidth:F6}");

            // به مبدا انداختن (0,0)
            double UNIT = 1.0;

            double minX = outer.Min(p => p.X);
            double minY = outer.Min(p => p.Y);
            for (int i = 0; i < outer.Count; i++)
                outer[i] = new netDxf.Vector2((outer[i].X - minX) * UNIT, (outer[i].Y - minY + edgescrap) * UNIT);

            double partLen = outer.Max(p => p.X); // طول قطعه بعد از نرمال‌سازی
            double partHeight = outer.Max(p => p.Y);
            LG($"NORM bbox: W={partLen:F6} , H={partHeight:F6}");

            if (pitch <= partLen)
            {
                LG($"WARN: pitch({pitch:F3}) <= partLen({partLen:F3}) → اصلاح شد.");
                pitch = partLen + 0.1;
            }

            // پنجرهٔ یک گام
            double y0 = 0.0;
            double y1 = UNIT * (stripWidth + carrierwidth / 2);




            var P = ToPathRounded(outer, SCALE);

            // Clean خیلی کوچک تا چیزی حذف نشود (بر حسب integer)
            double CLEAN = 0.0;
            var Pclean = Clipper.CleanPolygon(P, CLEAN);

            // ساده‌سازی خودشکستگی‌ها
            Paths Psimple = Clipper.SimplifyPolygon(Pclean, PolyFillType.pftNonZero);
            if (Psimple.Count == 0) throw new Exception("کانتور معتبر بعد از Clean/Simplify به دست نیامد.");
            Path P0 = Psimple[0];
            if (!Clipper.Orientation(P0)) P0.Reverse();

            // قطعه‌ی بعدی (جابجایی به اندازه pitch)
            var Pnext = TranslatePath(P0, UNIT * pitch, 0.0, SCALE);

            // پنجره W (طبق فرمول شما)
            double x0 = UNIT * (partlength / 2.0 + 7.0);
            double x1 = UNIT * (pitch + partlength / 2.0 - 7.0);
            var W = RectWindow(x0, x1, y0, y1, SCALE);
            LG($"W rect: x0={x0:F6}, x1={x1:F6} → width={x1 - x0:F6} , y0={y0:F6}, y1={y1:F6} → height={y1 - y0:F6}");

            // union(P0, Pnext)
            var c1 = new Clipper();
            c1.AddPath(P0, PolyType.ptSubject, true);
            c1.AddPath(Pnext, PolyType.ptSubject, true);
            Paths unionPP = new Paths();
            c1.Execute(ClipType.ctUnion, unionPP, PolyFillType.pftNonZero, PolyFillType.pftNonZero);
            LG($"unionPP.Count={unionPP.Count}");

            // Between = W - union
            var c2 = new Clipper();
            c2.AddPath(W, PolyType.ptSubject, true);
            c2.AddPaths(unionPP, PolyType.ptClip, true);
            Paths between = new Paths();
            c2.Execute(ClipType.ctDifference, between, PolyFillType.pftNonZero, PolyFillType.pftNonZero);
            LG($"between.Count={between.Count}");

            // ===== خروجی DXF =====
            var outDxf = new DxfDocument();
            //var layerPart = new DxfLayer("Part") { Color = AciColor.Red };
            var layerBetween = new DxfLayer("BetweenWeb") { Color = AciColor.Green };
            //var layerWindow = new DxfLayer("Window") { Color = AciColor.Cyan };

            // قطعه اول/دوم فقط از روی P0 (تمیز و یک‌دست)
            //var outerDxf = PathToPoly(P0, SCALE);
            //outDxf.AddEntity(ToLwPolyline(outerDxf, true, layerPart));
            //var outer2Dxf = outerDxf.Select(v => new netDxf.Vector2(UNIT * (v.X + pitch), UNIT * v.Y)).ToList();
            //outDxf.AddEntity(ToLwPolyline(outer2Dxf, true, layerPart));

            // W
            //outDxf.AddEntity(ToLwPolyline(PathToPoly(W, SCALE), true, layerWindow));

            // بین‌وب (فقط سبز)
            foreach (var poly in between)
                outDxf.AddEntity(ToLwPolyline(PathToPoly(poly, SCALE), true, layerBetween));

            // ذخیره
            string outDir = previewOut;
            string outFile = previewOut;
            if (System.IO.Path.HasExtension(previewOut))
                outDir = System.IO.Path.GetDirectoryName(previewOut);
            else
            {
                outDir = previewOut;
                outFile = System.IO.Path.Combine(outDir, "between_preview.dxf");
            }
            if (string.IsNullOrWhiteSpace(outDir))
            {
                outDir = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
                outFile = System.IO.Path.Combine(outDir, "between_preview.dxf");
            }
            System.IO.Directory.CreateDirectory(outDir);
            if (System.IO.File.Exists(outFile))
            {
                try { System.IO.File.Delete(outFile); }
                catch
                {
                    var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    outFile = System.IO.Path.Combine(outDir, $"between_preview_{stamp}.dxf");
                }
            }
            try
            {
                outDxf.Save(outFile);
            }
            catch (UnauthorizedAccessException)
            {
                var fallbackDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DieDesignApp03");
                System.IO.Directory.CreateDirectory(fallbackDir);
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var fallbackFile = System.IO.Path.Combine(fallbackDir, $"between_preview_{stamp}.dxf");
                outDxf.Save(fallbackFile);
                MessageBox.Show("اجازه‌ی نوشتن در مسیر انتخابی نبود. فایل در مسیر زیر ذخیره شد:\n" + fallbackFile);
            }


            // لاگ تطابق ابعاد ورودی/خروجی (برای آرامش خاطر)
            var outPoly = PathToPoly(P0, SCALE);
            double outW = outPoly.Max(p => p.X) - outPoly.Min(p => p.X);
            double outH = outPoly.Max(p => p.Y) - outPoly.Min(p => p.Y);
            LG($"CHECK size: SRC {srcW:F6}x{srcH:F6}  →  OUT {outW:F6}x{outH:F6}");
        }

        // ------------- helpers (همه سازگار با ClipperLib) -------------
        NormalizedResult BuildNormalizedHoleList(List<SketchLabel> rawList, double stripWidth)
        {
            var empty = new NormalizedResult { NewList = new List<SketchLabel>() };
            if (rawList == null || rawList.Count == 0) return empty;

            // 1) بازه‌ی X و Y کل (شکل‌های چندضلعی + دایره‌ها با Y±R)
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;

            foreach (var h in rawList)
            {
                if (h.ShapePoints != null && h.ShapePoints.Count > 2)
                {
                    double sxMin = h.ShapePoints.Min(p => p.X);
                    double sxMax = h.ShapePoints.Max(p => p.X);
                    double syMin = h.ShapePoints.Min(p => p.Y);
                    double syMax = h.ShapePoints.Max(p => p.Y);

                    if (sxMin < minX) minX = sxMin;
                    if (sxMax > maxX) maxX = sxMax;
                    if (syMin < minY) minY = syMin;
                    if (syMax > maxY) maxY = syMax;
                }
                else
                {
                    double cxMin = (h.Radius > 0) ? h.X - h.Radius : h.X;
                    double cxMax = (h.Radius > 0) ? h.X + h.Radius : h.X;
                    double cyMin = (h.Radius > 0) ? h.Y - h.Radius : h.Y;
                    double cyMax = (h.Radius > 0) ? h.Y + h.Radius : h.Y;

                    if (cxMin < minX) minX = cxMin;
                    if (cxMax > maxX) maxX = cxMax;
                    if (cyMin < minY) minY = cyMin;
                    if (cyMax > maxY) maxY = cyMax;
                }
            }

            
            // 2) شیفت‌ها:
            //    X: لبه‌ی چپ = 0  → dx = -minX
            //    Y: لبه‌ی پایین = 0 → dy = -minY   (نه وسط‌چین)
            double dx = -minX;
            double dy = -minY;

            // اگر بخواهی از کف نوار یک offset ثابت هم بدهی (مثلاً edgeScrap)، این را اضافه کن:
            // dy += edgeScrap;   // اختیاری

            // 3) اعمال شیفت‌ها و ساخت خروجی
            var newList = new List<SketchLabel>(rawList.Count);

            foreach (var h in rawList)
            {
                if (h.ShapePoints != null && h.ShapePoints.Count > 2)
                {
                    var shifted = h.ShapePoints.Select(pt => new netDxf.Vector2(pt.X + dx, pt.Y + dy)).ToList();

                    // مرکز هندسی برای X,Y لیبل
                    double A = 0, cx = 0, cy = 0;
                    for (int i = 0; i < shifted.Count; i++)
                    {
                        var p = shifted[i];
                        var q = shifted[(i + 1) % shifted.Count];
                        double a = p.X * q.Y - q.X * p.Y;
                        A += a; cx += (p.X + q.X) * a; cy += (p.Y + q.Y) * a;
                    }
                    if (Math.Abs(A) > 1e-12) { A *= 0.5; cx /= (6 * A); cy /= (6 * A); }
                    else { cx = shifted.Average(v => v.X); cy = shifted.Average(v => v.Y); }

                    newList.Add(new SketchLabel
                    {
                        X = cx,
                        Y = cy,
                        Label = h.Label,
                        Radius = 0,
                        ShapePoints = shifted
                    });
                }
                else
                {
                    newList.Add(new SketchLabel
                    {
                        X = h.X + dx,
                        Y = h.Y + dy,
                        Label = h.Label,
                        Radius = h.Radius,
                        ShapePoints = null
                    });
                }
            }

            return new NormalizedResult { NewList = newList };
        }

        private List<List<netDxf.Vector2>> BuildClosedContours_FromDoc(string dxfPath, double eps)
        {
            var dxf = DxfDocument.Load(dxfPath);
            var contours = new List<List<netDxf.Vector2>>();

            // 1) پلی‌لاین‌های بسته آماده
            foreach (var lw in dxf.LwPolylines.Where(p => p.IsClosed))
                contours.Add(lw.Vertexes.Select(v => v.Position).ToList());

            foreach (var pl in dxf.Polylines.Where(p => p.IsClosed))
                contours.Add(pl.Vertexes.Select(v => new netDxf.Vector2(v.Position.X, v.Position.Y)).ToList());

            // 2) بازسازی از Line + Arc
            var lines = dxf.Lines.Cast<EntityObject>().ToList();
            var arcs = dxf.Arcs.Cast<EntityObject>().ToList();
            var used = new HashSet<EntityObject>();

            while (true)
            {
                var start = lines.Concat(arcs).FirstOrDefault(e => !used.Contains(e));
                if (start == null) break;

                var contour = new List<netDxf.Vector2>();
                bool closed = false;

                var ends = GetEnds(start);
                contour.Add(ends.Item1);
                contour.Add(ends.Item2);
                used.Add(start);

                bool progress = true;
                while (progress && !closed)
                {
                    progress = false;
                    var last = contour.Last();
                    var avail = lines.Concat(arcs).Where(e => !used.Contains(e)).ToList();

                    foreach (var ent in avail)
                    {
                        var eEnds = GetEnds(ent);
                        if (AlmostEqual(eEnds.Item1, last, eps))
                        {
                            contour.Add(eEnds.Item2);
                            used.Add(ent);
                            progress = true;
                            break;
                        }
                        else if (AlmostEqual(eEnds.Item2, last, eps))
                        {
                            contour.Add(eEnds.Item1);
                            used.Add(ent);
                            progress = true;
                            break;
                        }
                    }

                    if (contour.Count > 2 && AlmostEqual(contour.First(), contour.Last(), eps))
                        closed = true;
                }

                if (closed)
                {
                    if (contour.Count > 0 && AlmostEqual(contour[0], contour[contour.Count - 1], eps))
                        contour.RemoveAt(contour.Count - 1);
                    contours.Add(contour);
                }
            }

            return contours;
        }

        private Tuple<netDxf.Vector2, netDxf.Vector2> GetEnds(EntityObject ent)
        {
            if (ent is Line)
            {
                var ln = (Line)ent;
                return Tuple.Create(
                    new netDxf.Vector2(ln.StartPoint.X, ln.StartPoint.Y),
                    new netDxf.Vector2(ln.EndPoint.X, ln.EndPoint.Y));
            }
            else if (ent is Arc)
            {
                var a = (Arc)ent;
                var c = new netDxf.Vector2(a.Center.X, a.Center.Y);
                double r = a.Radius;
                double a0 = a.StartAngle * Math.PI / 180.0;
                double a1 = a.EndAngle * Math.PI / 180.0;
                var p0 = new netDxf.Vector2(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0));
                var p1 = new netDxf.Vector2(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1));
                return Tuple.Create(p0, p1);
            }
            else
            {
                return Tuple.Create(new netDxf.Vector2(0, 0), new netDxf.Vector2(0, 0));
            }
        }

        // تابع مقایسه نقطه‌ها
        private bool AlmostEqual(netDxf.Vector2 a, netDxf.Vector2 b, double tol = 1e-4)
        {
            return Math.Abs(a.X - b.X) < tol && Math.Abs(a.Y - b.Y) < tol;
        }

        private double PolyArea(IReadOnlyList<netDxf.Vector2> pts)
        {
            double A = 0; int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                var p = pts[i]; var q = pts[(i + 1) % n];
                A += p.X * q.Y - q.X * p.Y;
            }
            return 0.5 * A;
        }

        private List<netDxf.Vector2> PickOuter(List<List<netDxf.Vector2>> all)
        {
            return all.OrderByDescending(c => Math.Abs(PolyArea(c))).First();
        }

        // تبدیل Vector2 → IntPoint با ROUND (نه truncate)
        private static Path ToPathRounded(List<netDxf.Vector2> pts, double scale)
        {
            var p = new Path(pts.Count);
            foreach (var v in pts)
            {
                long ix = (long)Math.Round(v.X * scale, MidpointRounding.AwayFromZero);
                long iy = (long)Math.Round(v.Y * scale, MidpointRounding.AwayFromZero);
                p.Add(new IntPoint(ix, iy));
            }
            return p;
        }

        private Path TranslatePath(Path path, double dx, double dy, double scale)
        {
            long DX = (long)(dx * scale), DY = (long)(dy * scale);
            var r = new Path(path.Count);
            foreach (var pt in path) r.Add(new IntPoint(pt.X + DX, pt.Y + DY));
            return r;
        }

        private Path RectWindow(double x0, double x1, double y0, double y1, double scale)
        {
            return new Path {
        new IntPoint((long)(x0*scale),(long)(y0*scale)),
        new IntPoint((long)(x1*scale),(long)(y0*scale)),
        new IntPoint((long)(x1*scale),(long)(y1*scale)),
        new IntPoint((long)(x0*scale),(long)(y1*scale))
    };
        }

        private List<netDxf.Vector2> PathToPoly(Path p, double scale)
        {
            var list = new List<netDxf.Vector2>(p.Count);
            foreach (var ip in p)
            {
                double x = Math.Round(ip.X / scale, 6, MidpointRounding.AwayFromZero);
                double y = Math.Round(ip.Y / scale, 6, MidpointRounding.AwayFromZero);
                list.Add(new netDxf.Vector2(x, y));
            }
            return list;
        }

        private LwPolyline ToLwPolyline(List<netDxf.Vector2> pts, bool closed, DxfLayer layer)
        {
            var verts = pts.Select(v => new LwPolylineVertex(v)).ToList();
            var lw = new LwPolyline(verts, closed) { Layer = layer };
            return lw;
        }
        
        private Tuple<double, double> GetPolygonCentroid(List<netDxf.Vector2> pts)
        {
            double signedArea = 0;
            double cx = 0;
            double cy = 0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                var p0 = pts[i];
                var p1 = pts[(i + 1) % n];
                double a = p0.X * p1.Y - p1.X * p0.Y;
                signedArea += a;
                cx += (p0.X + p1.X) * a;
                cy += (p0.Y + p1.Y) * a;
            }
            signedArea *= 0.5;
            cx /= (6 * signedArea);
            cy /= (6 * signedArea);
            return Tuple.Create(cx, cy);
        }

        private List<SketchLabel> getdimension(string dxfPath )
        {
            var dxf = netDxf.DxfDocument.Load(dxfPath);

            var dxflist = new List<SketchLabel>();
            var sb = new StringBuilder();

            const double EPS = 1e-3; // تلرانس وصل کردن سر/ته

            int shapeIdx = 1;

            // 0) LwPolyline و Polyline های بسته را مستقیم اضافه کن
            foreach (var lw in dxf.LwPolylines.Where(p => p.IsClosed))
            {
                var contour = lw.Vertexes.Select(v => new netDxf.Vector2(v.Position.X, v.Position.Y)).ToList();
                if (contour.Count >= 3)
                {
                    var label = $"S{shapeIdx++}";
                    sb.AppendLine($"{label}: LwPolyline بسته:");
                    foreach (var pt in contour) sb.AppendLine($"   - ({pt.X:F3}, {pt.Y:F3})");

                    var c = GetPolygonCentroid(contour);
                    dxflist.Add(new SketchLabel { X = c.Item1, Y = c.Item2, Label = label, Radius = 0, ShapePoints = contour });
                }
            }

            foreach (var pl in dxf.Polylines.Where(p => p.IsClosed))
            {
                var contour = pl.Vertexes.Select(v => new netDxf.Vector2(v.Position.X, v.Position.Y)).ToList();
                if (contour.Count >= 3)
                {
                    var label = $"S{shapeIdx++}";
                    sb.AppendLine($"{label}: Polyline بسته:");
                    foreach (var pt in contour) sb.AppendLine($"   - ({pt.X:F3}, {pt.Y:F3})");

                    var c = GetPolygonCentroid(contour);
                    dxflist.Add(new SketchLabel { X = c.Item1, Y = c.Item2, Label = label, Radius = 0, ShapePoints = contour });
                }
            }

            // 1) بازسازی از Line + Arc
            var lines = dxf.Lines.Cast<EntityObject>().ToList();
            var arcs = dxf.Arcs.Cast<EntityObject>().ToList();
            var used = new HashSet<EntityObject>();

            while (true)
            {
                var start = lines.Concat(arcs).FirstOrDefault(e => !used.Contains(e));
                if (start == null) break;

                var contour = new List<netDxf.Vector2>();
                bool closed = false;

                var ends = GetEnds(start);       // همون تابع خودت
                contour.Add(ends.Item1);
                contour.Add(ends.Item2);
                used.Add(start);

                bool progress = true;
                while (progress && !closed)
                {
                    progress = false;
                    var last = contour.Last();

                    var avail = lines.Concat(arcs).Where(e => !used.Contains(e)).ToList();
                    foreach (var ent in avail)
                    {
                        var eEnds = GetEnds(ent);
                        if (AlmostEqual(eEnds.Item1, last, EPS))
                        {
                            contour.Add(eEnds.Item2); used.Add(ent); progress = true; break;
                        }
                        else if (AlmostEqual(eEnds.Item2, last, EPS))
                        {
                            contour.Add(eEnds.Item1); used.Add(ent); progress = true; break;
                        }
                    }

                    if (contour.Count > 2 && AlmostEqual(contour.First(), contour.Last(), EPS))
                        closed = true;
                }

                if (closed && contour.Count > 2)
                {
                    // حذف تکراری انتها اگر عملاً به اول چسبیده
                    //if (AlmostEqual(contour.First(), contour.Last(), EPS))
                        //contour.RemoveAt(contour.Count - 1);

                    var label = $"S{shapeIdx++}";
                    sb.AppendLine($"{label}: مسیر بسته (Line/Arc):");
                    foreach (var pt in contour) sb.AppendLine($"   - ({pt.X:F3}, {pt.Y:F3})");

                    var c = GetPolygonCentroid(contour);
                    dxflist.Add(new SketchLabel { X = c.Item1, Y = c.Item2, Label = label, Radius = 0, ShapePoints = contour });
                }
            }

            /*// نمایش نتیجه
            if (sb.Length == 0)
                MessageBox.Show("هیچ مسیر بسته‌ای پیدا نشد.", "DXF");
            else
                MessageBox.Show(sb.ToString(), "اطلاعات مسیرهای بسته لیبل‌گذاری شده");
                */
            // خروجی
            return dxflist;

        }
        static void SleepMs(int ms)
        {
            System.Threading.Thread.Sleep(ms);
        }

    }
}


    
