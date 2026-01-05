using System;
using System.IO;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Environment = System.Environment;
using System.Collections.Generic;
using static DieDesignApp03.MainWindow;
using System.Linq;

namespace DieDesignApp03.Core
{
    public class DieSetBuilder
    {
        private SolidWorks.Interop.sldworks.SldWorks swApp;
        private ModelDoc2 swModel;
        public DieSetBuilder(SolidWorks.Interop.sldworks.SldWorks app)
        {
            swApp = new SolidWorks.Interop.sldworks.SldWorks();
            swModel = (ModelDoc2)swApp.ActiveDoc;
        }
        public double L_mm = 0;
        public double W_mm = 0;

        /// <summary>
        /// ساخت دو پلیت کفشک در دو Part جدا + ایجاد سوراخ‌های میل‌راهنما و جیب بوش
        /// سازگار با SolidWorks 2018
        /// </summary>
        public void BuildDieSet(
            double leadIn,
            double stripWidth,
            List<string> result_,
            List<SketchLabel> holeList,
            List<SketchLabel> newdxflist,
            double edgeScrap,
            double carrierwidth,
            double u,
            double stripWidthMm,
            double pitchMm,
            int stationCount,
            double sideMarginMm = 40,
            double endMarginMm = 60,
            double lowerThkMm = 40,
            double upperThkMm = 35,
            string outDir = null,

            // سوراخ/بوش
            double gpDiaMm = 25.0,
            string bushingType = "Plain",
            double edgeOffsetMm = 30.0,

            //  تعیین دستی/خودکار تعداد میل‌راهنما
            int guidePinCount = 0,          // 0=Auto, یا 2/4/6
                                            // برای تصمیم‌گیری خودکار:
            double pressTonnage = 80,         // تناژ پرس (تن)
            string accuracyClass = "Precision"// "Commercial" | "Precision" | "Ultra"
        )

        {
            if (swApp == null) throw new InvalidOperationException("swApp is null");

            // 0) ابعاد کلی
            if (sideMarginMm <= 0) sideMarginMm = 40;
            if (endMarginMm <= 0) endMarginMm = 60;

            double L_mm = endMarginMm * 2 + pitchMm * Math.Max(1, stationCount);
            double W_mm = stripWidthMm + 2 * sideMarginMm;

            // 1) مسیرها
            if (string.IsNullOrWhiteSpace(outDir))
                outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DieSet");
            Directory.CreateDirectory(outDir);

            string lowerPath = Path.Combine(outDir, "LowerShoe.SLDPRT");
            string upperPath = Path.Combine(outDir, "UpperShoe.SLDPRT");

            // 2) قالب Part
            string partTpl = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            if (string.IsNullOrEmpty(partTpl)) throw new Exception("Default Part template is not set.");

            // 3) ساخت صفحات خام
            ModelDoc2 lowerPart = MakePlatePart_SW2018(partTpl, lowerPath, L_mm, W_mm, lowerThkMm);
            ModelDoc2 upperPart = MakePlatePart_SW2018(partTpl, upperPath, L_mm, W_mm, upperThkMm);

            // 4) قطر سوراخ میل و جیب بوش
            double clr = Math.Max(0.15, 0.008 * gpDiaMm); // کلیرانس
            double gpHoleDia_mm = gpDiaMm + clr;

            double bushOD_mm, bushDepth_mm;
            GetBushingPocket(gpDiaMm, bushingType, out bushOD_mm, out bushDepth_mm);

            // 5) انتخاب تعداد میل‌راهنما (Auto/Manual)
            int resolvedGP = ResolveGuidePinCount(guidePinCount, L_mm, W_mm, pressTonnage, accuracyClass);

            // 5) محاسبه مراکز 4 سوراخ گوشه
            double hx = L_mm * 0.5;
            double hy = W_mm * 0.5;
            
            GetBushingPocket(gpDiaMm, bushingType, out bushOD_mm, out bushDepth_mm);
            
            // 6) تولید نقاط سوراخ‌ها برای 2/4/6 (مرجع مرکز پلیت)
            double[,] holePts = BuildGuidePinPattern(L_mm, W_mm, edgeOffsetMm, resolvedGP);

            // 7) LOWER: سوراخ میل راهنما
            for (int i = 0; i < holePts.GetLength(0); i++)
            {
                double x_mm = holePts[i, 0];
                double y_mm = holePts[i, 1];
                Create_GuidePocket(lowerPart, x_mm, y_mm,35 ,gpHoleDia_mm ,lowerThkMm);
            }

            // 8) UPPER: میل راهنما
            for (int i = 0; i < holePts.GetLength(0); i++)
            {
                double x_mm = holePts[i, 0];
                double y_mm = holePts[i, 1];
                
                Create_Guide(upperPart, x_mm, y_mm, gpHoleDia_mm ,upperThkMm);
            }
            
            // 8) Custom Properties
            SetOrCreateCustomProp(lowerPart, "Role", "LowerShoe");
            SetOrCreateCustomProp(lowerPart, "L_mm", L_mm.ToString("0.###"));
            SetOrCreateCustomProp(lowerPart, "W_mm", W_mm.ToString("0.###"));
            SetOrCreateCustomProp(lowerPart, "Thk_mm", lowerThkMm.ToString("0.###"));
            SetOrCreateCustomProp(lowerPart, "GuidePost_Dia_mm", gpDiaMm.ToString("0.#"));
            SetOrCreateCustomProp(lowerPart, "Hole_Clearance_mm", clr.ToString("0.###"));

            SetOrCreateCustomProp(upperPart, "Role", "UpperShoe");
            SetOrCreateCustomProp(upperPart, "L_mm", L_mm.ToString("0.###"));
            SetOrCreateCustomProp(upperPart, "W_mm", W_mm.ToString("0.###"));
            SetOrCreateCustomProp(upperPart, "Thk_mm", upperThkMm.ToString("0.###"));
            SetOrCreateCustomProp(upperPart, "Bushing_Type", bushingType);
            SetOrCreateCustomProp(upperPart, "Bushing_OD_mm", bushOD_mm.ToString("0.#"));
            SetOrCreateCustomProp(upperPart, "Bushing_Depth_mm", bushDepth_mm.ToString("0.#"));
            SetOrCreateCustomProp(upperPart, "GuidePost_ClearHole_mm", gpHoleDia_mm.ToString("0.#"));

            // 9) ذخیره
            SafeSaveAs(lowerPart, lowerPath);
            SafeSaveAs(upperPart, upperPath);
            
            //ساخت ورق گیر 

            string path = @"D:\Education\Project Finaaaaaaaaaaaaal\Back Up Files";
            
            ModelDoc2 blank = Blank_holder(L_mm ,W_mm , u,pitchMm ,leadIn ,stripWidth ,carrierwidth , stationCount ,edgeScrap , result_ , holeList , newdxflist, path);

            for (int i = 0; i < holePts.GetLength(0); i++)
            {
                double x_mm = holePts[i, 0];
                double y_mm = holePts[i, 1];
                Create_GuidePocket2(blank, x_mm, y_mm, 35, gpHoleDia_mm, lowerThkMm);
            }

        }

        // ====== Helpers ======

        /// <summary> ساخت پلیت مستطیلی با اکسترود (Top Plane) — SW2018 </summary>
        private ModelDoc2 MakePlatePart_SW2018(string partTemplate, string filePath, double L_mm, double W_mm, double Thk_mm)
        {
            ModelDoc2 part = (ModelDoc2)swApp.NewDocument(partTemplate, 0, 0, 0);
            if (part == null) throw new Exception("Cannot create Part.");

            SelectTopPlane(part);
            part.SketchManager.InsertSketch(true);

            // مستطیل مرکز-مبنا (واحد: متر)
            double hx = (L_mm * 0.5) / 1000.0;
            double hy = (W_mm * 0.5) / 1000.0;
            part.SketchManager.CreateCenterRectangle(0, 0, 0, hx, hy, 0);

            part.SketchManager.InsertSketch(true);

            double depth = Thk_mm / 1000.0;
            Feature feat = part.FeatureManager.FeatureExtrusion3(
                true, false, false,
                (int)swEndConditions_e.swEndCondBlind,
                (int)swEndConditions_e.swEndCondBlind,
                depth, 0.0,
                false, false,
                false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,
                true,
                false,                                  // UseAutoSelect (2018)
                (int)swStartConditions_e.swStartSketchPlane,
                0.0,
                false
            );
            if (feat == null) throw new Exception("Failed to extrude plate.");

            part.EditRebuild3();
            part.SetTitle2(Path.GetFileNameWithoutExtension(filePath));
            return part;
        }

        // میل راهنما
        private void Create_Guide(ModelDoc2 part, double x_mm, double y_mm, double dia_mm, double ThK)
        {
            // تبدیل به متر
            double x = x_mm / 1000.0;
            double y = y_mm / 1000.0;
            double r = (dia_mm * 0.5) / 1000.0;

            part.Extension.SelectByID2("", "FACE",
                        0, ThK / 1000.0,0 ,
                        false, 0, null, 0);

            part.SketchManager.InsertSketch(true);
            part.SketchManager.CreateCircleByRadius(x ,y ,0 ,r);
            part.SketchManager.InsertSketch(true);

            FeatureManager featMgr = part.FeatureManager;
            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, 0.140, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            part.Extension.SelectByID2(baseFeature.Name, "BODYFEATURE", 0, 0, 0, false, 0, null, 0);

            part.EditRebuild3();
        }

        //سوراخ میل راهنما
        private void Create_GuidePocket(ModelDoc2 part, double x_mm, double y_mm, double outdia_mm, double india_mm, double ThK)
        {
            // تبدیل به متر
            double x = x_mm / 1000.0;
            double y = y_mm / 1000.0;
            double R_in = (india_mm * 0.5) / 1000.0;
            double R_out = (outdia_mm * 0.5) / 1000.0;

            part.Extension.SelectByID2("", "FACE",
                        0, ThK / 1000.0, 0,
                        false, 0, null, 0);

            part.SketchManager.InsertSketch(true);
            // ساخت دایره داخلی استوانه
            part.SketchManager.CreateCircleByRadius(x, y, 0, R_in);
            // ساخت دایره خارجی استوانه
            part.SketchManager.CreateCircleByRadius(x, y, 0, R_out);

            part.SketchManager.InsertSketch(true);

            FeatureManager featMgr = part.FeatureManager;
            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, 0.060, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            part.Extension.SelectByID2(baseFeature.Name, "BODYFEATURE", 0, 0, 0, false, 0, null, 0);

            part.EditRebuild3();
        }
        //کات اکسترود سوراخ های میل راهنما روی قطعات دیگر 
        private void Create_GuidePocket2(ModelDoc2 part, double x_mm, double y_mm, double outdia_mm, double india_mm, double ThK)
        {
            // تبدیل به متر
            double x = x_mm / 1000.0;
            double y = y_mm / 1000.0;
            double R_in = (india_mm * 0.5) / 1000.0;
            double R_out = (outdia_mm * 0.5) / 1000.0;
            double offsetx = 468.72;
            double offsety = 154.67;

            SelectTopPlane(part);

            part.SketchManager.InsertSketch(true);
            // ساخت دایره داخلی استوانه
            part.SketchManager.CreateCircleByRadius(x + offsetx / 1000.0, y + offsety / 1000.0, 0, R_in);
           
            part.SketchManager.InsertSketch(true);

            FeatureManager featMgr = part.FeatureManager;


            Feature cutFeat = featMgr.FeatureCut3(
                true, false, true,
                (int)swEndConditions_e.swEndCondThroughAll,
                (int)swEndConditions_e.swEndCondThroughAll,
                0, 0, false, false, false, false, 0, 0,
                false, false, false, false, false, false,
                false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
            );

            
            part.EditRebuild3();
        }

        /// <summary>
        /// جدول ساده ابعاد جیب بوش بر اساس قطر میل و نوع بوش
        /// (در صورت داشتن استاندارد برند خاص، این اعداد را تنظیم کن)
        /// </summary>
        private void GetBushingPocket(double gpDia, string bushingType, out double od_mm, out double depth_mm)
        {
            if (gpDia <= 25.0)
            {
                od_mm = (bushingType == "BallBearing") ? 40.0 : 36.0;
                depth_mm = (bushingType == "BallBearing") ? 18.0 : 14.0;
            }
            else if (gpDia <= 32.0)
            {
                od_mm = (bushingType == "BallBearing") ? 50.0 : 46.0;
                depth_mm = (bushingType == "BallBearing") ? 20.0 : 16.0;
            }
            else // ≈40
            {
                od_mm = (bushingType == "BallBearing") ? 60.0 : 56.0;
                depth_mm = (bushingType == "BallBearing") ? 22.0 : 18.0;
            }
        }

        /// <summary> انتخاب Top Plane با fallback به "Top" </summary>
        private void SelectTopPlane(ModelDoc2 part)
        {
            ModelDocExtension ext = (ModelDocExtension)part.Extension;
            bool sel = ext.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0)
                        || ext.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!sel) throw new Exception("Cannot select Top Plane.");
        }

        /// <summary> ایجاد/ست کردن Custom Property ساده </summary>
        private void SetOrCreateCustomProp(ModelDoc2 doc, string name, string value)
        {
            CustomPropertyManager mgr = (CustomPropertyManager)doc.Extension.get_CustomPropertyManager("");
            string v1, v2; bool wasRes;
            int ret = mgr.Get5(name, false, out v1, out v2, out wasRes);
            if (ret == (int)swCustomInfoGetResult_e.swCustomInfoGetResult_NotPresent)
                mgr.Add3(name, (int)swCustomInfoType_e.swCustomInfoText, value, (int)swCustomPropertyAddOption_e.swCustomPropertyDeleteAndAdd);
            else
                mgr.Set2(name, value);
        }

        /// <summary> ذخیره امن (پوشش تفاوت امضاهای Save) </summary>
        private void SafeSaveAs(ModelDoc2 doc, string path)
        {
            int err = 0, warn = 0;
            try
            {
                doc.Extension.SaveAs(
                    path,
                    (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                    (int)swSaveAsOptions_e.swSaveAsOptions_Silent,
                    null,
                    ref err, ref warn
                );
                return;
            }
            catch { }

            try
            {
                doc.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref err, ref warn);
                if (err == 0) return;
            }
            catch { }

            try { doc.SaveAs(path); } catch { }
        }
        /// <summary>
        /// انتخاب خودکار تعداد میل‌راهنما بر اساس ابعاد، تناژ و دقت.
        /// اگر requested=2/4/6 باشد همان را برمی‌گرداند؛ اگر 0 یا غیرمعتبر بود Auto.
        /// </summary>
        private int ResolveGuidePinCount(int requested, double L_mm, double W_mm, double pressTonnage, string accuracyClass)
        {
            if (requested == 2 || requested == 4 || requested == 6)
                return requested;

            // محدوده‌ها/منطق ساده و محافظه‌کار:
            double maxDim = Math.Max(L_mm, W_mm);
            bool highTonnage = pressTonnage > 160.0;
            bool ultra = string.Equals(accuracyClass, "Ultra", StringComparison.OrdinalIgnoreCase);
            bool precision = string.Equals(accuracyClass, "Precision", StringComparison.OrdinalIgnoreCase);

            // خیلی بزرگ یا Ultra یا تناژ خیلی بالا → 6
            if (maxDim >= 700.0 || highTonnage || ultra)
                return 6;

            // متوسط/بزرگ یا Precision → 4
            if (maxDim >= 300.0 || precision)
                return 4;

            // کوچک و Commercial → 2
            return 2;
        }

        /// <summary>
        /// تولید آرایهٔ نقاط سوراخ‌ها برای 2/4/6.
        /// مبدأ در مرکز پلیت؛ edgeOffset فاصلهٔ مرکز سوراخ تا لبهٔ نزدیک.
        /// برای 6: چهار گوشه + دو تا وسط لبهٔ بزرگ‌تر.
        /// خروجی: double[ N , 2 ]  (x_mm, y_mm)
        /// </summary>
        /// تولید نقاط سوراخ‌ها برای 2/4/6
        /// مبدأ مرکز پلیت است. edgeOffset فاصله‌ی مرکز سوراخ تا لبه‌ی نزدیک.
        /// برای 6: 4 گوشه + 2 تا روی X=0 و Y=±(hy - edgeOffset)
        private double[,] BuildGuidePinPattern(double L_mm, double W_mm, double edgeOffsetMm, int guidePinCount)
        {
            double minOff = 15.0;
            if (edgeOffsetMm < minOff) edgeOffsetMm = minOff;

            double hx = L_mm * 0.5;
            double hy = W_mm * 0.5;

            if (guidePinCount <= 2)
            {
                // دو سوراخ روی خط مرکزی X=0 (بالا/پایین)
                double yTop = +hy - edgeOffsetMm;
                double yBot = -hy + edgeOffsetMm;
                return new double[,]
                {
            { 0.0, yTop },
            { 0.0, yBot }
                };
            }
            else if (guidePinCount == 4)
            {
                // چهار گوشه‌ی کلاسیک
                return new double[,]
                {
            { +hx - edgeOffsetMm, +hy - edgeOffsetMm },
            { -hx + edgeOffsetMm, +hy - edgeOffsetMm },
            { -hx + edgeOffsetMm, -hy + edgeOffsetMm },
            { +hx - edgeOffsetMm, -hy + edgeOffsetMm }
                };
            }
            else // 6
            {
                // 4 گوشه + 2 تا وسط محور عمودی روی خط X=0
                double yTop = +hy - edgeOffsetMm;
                double yBot = -hy + edgeOffsetMm;
                return new double[,]
                {
            // چهار گوشه
            { +hx - edgeOffsetMm, +hy - edgeOffsetMm },
            { -hx + edgeOffsetMm, +hy - edgeOffsetMm },
            { -hx + edgeOffsetMm, -hy + edgeOffsetMm },
            { +hx - edgeOffsetMm, -hy + edgeOffsetMm },

            // دو سوراخ مرکزی روی X=0
            { 0.0, yTop },
            { 0.0, yBot }
                };
            }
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

        private static bool NearPts(SketchPoint a, SketchPoint b, double tol)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;
            return (dx * dx + dy * dy + dz * dz) <= tol * tol;
        }

        // تبدیل مختصات به SketchPoint
        private static SketchPoint CreateSketchPoint(ModelDoc2 part, double x, double y)
        {
            return part.SketchManager.CreatePoint(x, y, 0); // به صورت مستقیم ایجاد SketchPoint
        }

        // تابع برای فیلت در گوشه‌های دلخواه
        private static bool FilletAtSelectedCorners(ModelDoc2 part, List<SketchSegment> segs, double[] corner1, double[] corner2, double radius_m, double tol_m)
        {
            // تبدیل مختصات ورودی به SketchPoint
            SketchPoint p1 = CreateSketchPoint(part, corner1[0], corner1[1]);  // ایجاد SketchPoint از مختصات corner1
            SketchPoint p2 = CreateSketchPoint(part, corner2[0], corner2[1]);  // ایجاد SketchPoint از مختصات corner2

            // پیدا کردن دو خط که به این نقاط وصل‌اند
            SketchSegment s1 = null, s2 = null;

            foreach (var seg in segs)
            {
                SketchLine ln = seg as SketchLine;
                if (ln == null) continue;

                // گرفتن نقاط شروع و پایان خط
                SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                SketchPoint ep = ln.GetEndPoint2() as SketchPoint;

                // بررسی نزدیکی نقاط شروع و پایان به گوشه اول
                if ((sp != null && NearPts(sp, p1, tol_m)) || (ep != null && NearPts(ep, p1, tol_m)))
                {
                    if (s1 == null) s1 = seg; // اولین خط
                    else s2 = seg; // دومین خط
                }

                // بررسی نزدیکی نقاط شروع و پایان به گوشه دوم
                if ((sp != null && NearPts(sp, p2, tol_m)) || (ep != null && NearPts(ep, p2, tol_m)))
                {
                    if (s1 == null) s1 = seg; // اولین خط
                    else s2 = seg; // دومین خط
                }
            }

            // اگر دو خط پیدا شد، فیلت اعمال کن
            if (s1 != null && s2 != null)
            {
                part.ClearSelection2(true);
                s1.Select4(false, null);
                s2.Select4(true, null);
                part.SketchManager.CreateFillet(radius_m, 1); // فیلت 5 میلی‌متر
                return true;
            }

            return false;
        }
        // این تابع لیستی از تمامی سگمنت‌ها (مثل خط، قوس و غیره) را از اسکچ فعال می‌گیرد
        private static List<SketchSegment> GetSegments(ModelDoc2 part)
        {
            List<SketchSegment> segs = new List<SketchSegment>();

            // گرفتن اسکچ فعال از مدل
            Sketch sk = part.SketchManager.ActiveSketch as Sketch;
            if (sk == null) return segs;  // اگر اسکچ فعالی وجود نداشت، لیست خالی برمی‌گردونه

            // گرفتن تمامی سگمنت‌ها از اسکچ
            object[] arr = sk.GetSketchSegments() as object[];
            if (arr == null) return segs;  // اگر هیچ سگمنتی نبود، لیست خالی برمی‌گردونه

            // اضافه کردن سگمنت‌ها به لیست
            foreach (object o in arr)
            {
                SketchSegment s = o as SketchSegment;
                if (s != null) segs.Add(s);  // اگر سگمنت بود، به لیست اضافه می‌کنه
            }

            return segs;  // برگرداندن لیست سگمنت‌ها
        }


        //--------------------ورق گیر---------------

        public ModelDoc2 Blank_holder(
            double x_mm, 
            double y_mm,
            double u,
            double pitch , 
            double leadIn,
            double stripWidth,
            double carrierwidth,
            int stationCount,
            double edgeScrap,
            List<string> result_,
            List<SketchLabel> holeList,
            List<SketchLabel> newdxflist,
            string outDir = null)
                {
                    string partTemplate = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
                    string filePath = Path.Combine(outDir, "Blank_holder.SLDPRT");

                    ModelDoc2 part = (ModelDoc2)swApp.NewDocument(partTemplate, 0, 0, 0);
                    if (part == null) throw new Exception("Cannot create Part.");

                    
                    //-------------------------------------------------------------------

                    double a = 30;
                    
                    // تبدیل به متر
                    double x = x_mm / 1000.0;
                    double y = y_mm  / 1000.0;

                    SelectTopPlane(part);

                    part.SketchManager.InsertSketch(true);

                    // ساخت اسکچ 
                    part.SketchManager.CreateCornerRectangle(0, 0, 0, x, y, 0);

                    part.SketchManager.InsertSketch(true);

                    FeatureManager featMgr = part.FeatureManager;
                    Feature baseFeature = featMgr.FeatureExtrusion2(
                        true, false, false, 0, 0, 0.030, 0, false, false, false, false,
                        0, 0, false, false, false, false, true, false, false, 0, 0, false);



                    // پارامترها و واحد
                              
                    double length = 36.87; // mm
                    double width = 10; // mm
                    double delta = 51.41 + 15;
                    double mm2m = 1.0 / 1000.0; // تبدیل میلی‌متر به متر

                    // انتخاب Front Plane و ورود به اسکچ
                    SelectTopPlane(part);

                    part.SketchManager.InsertSketch(true);

                    // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
                    double[,] pts = new double[,]
                    {
                        { u + 39.42 + 86.39 - 43.92,                38 + delta             },
                        { u + 39.42 + length + 86.39 - 43.92,            38 + delta                },
                        { u + 39.42 + length + 86.39 - 43.92,            38 + delta + width          },
                        { u + 39.42 + 86.39 - 43.92,38 + delta + width           }
                    };


                    // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
                    List<SketchPoint> endsThisPoly = new List<SketchPoint>();

                    List<SketchSegment> allSegs = new List<SketchSegment>();

                    int n = pts.GetLength(0);
                    for (int i = 0; i < n - 1; i++)
                    {
                        double ax = pts[i, 0] * mm2m;
                        double ay = pts[i, 1] * mm2m;
                        double bx = pts[i + 1, 0] * mm2m;
                        double by = pts[i + 1, 1] * mm2m;

                        SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                        if (seg != null)
                        {
                            allSegs.Add(seg);

                            SketchLine ln = seg as SketchLine;
                            if (ln != null)
                            {
                                SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                                SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                                if (sp != null) endsThisPoly.Add(sp);
                                if (ep != null) endsThisPoly.Add(ep);
                            }
                        }
                    }

                    // بستن آخر → اول
                    double axLast = pts[n - 1, 0] * mm2m;
                    double ayLast = pts[n - 1, 1] * mm2m;
                    double bxFirst = pts[0, 0] * mm2m;
                    double byFirst = pts[0, 1] * mm2m;

                    SketchSegment segClose = part.SketchManager.CreateLine(axLast, ayLast, 0, bxFirst, byFirst, 0) as SketchSegment;
                    SketchLine lnClose = segClose as SketchLine;
                    if (lnClose != null)
                    {
                        SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly.Add(sp);
                        if (ep != null) endsThisPoly.Add(ep);
                    }

                    // Merge نقاط نزدیک (0.01mm)
                    MergeClosePoints_SW2018(part, endsThisPoly, 1e-5);
            
                    // خروج از اسکچ
                    part.SketchManager.InsertSketch(true);

                    // Extrude 30mm (به متر)
                    Feature cutFeat = featMgr.FeatureCut3(
                        true, false, true,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        0, 0, false, false, false, false, 0, 0,
                        false, false, false, false, false, false,
                        false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                    );
                    if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");
                    
                    //------------------------------------------------------------
                    
                      
                    double length1 = 36.87; // mm
                    double width1 = 33; // mm

                    // انتخاب Front Plane و ورود به اسکچ
                    SelectTopPlane(part);

                    part.SketchManager.InsertSketch(true);

                    // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
                    double[,] pts1 = new double[,]
                    {
                        { u + 148.14 + 86.39 - 43.92,                      40.45 + delta                },
                        { u + 148.14 + length1 + 86.39 - 43.92,            40.45 + delta                 },
                        { u + 148.14 + length1 + 86.39 - 43.92,            40.45 + delta + width1       },
                        { u + 148.14 + 86.39 - 43.92,                      40.45 + delta + width1       }
                    };


                    // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
                    List<SketchPoint> endsThisPoly1 = new List<SketchPoint>();

                    List<SketchSegment> allSegs1 = new List<SketchSegment>();

                    int m = pts1.GetLength(0);
                    for (int i = 0; i < m - 1; i++)
                    {
                        double ax = pts1[i, 0] * mm2m;
                        double ay = pts1[i, 1] * mm2m;
                        double bx = pts1[i + 1, 0] * mm2m;
                        double by = pts1[i + 1, 1] * mm2m;

                        SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                        if (seg != null)
                        {
                            allSegs1.Add(seg);

                            SketchLine ln = seg as SketchLine;
                            if (ln != null)
                            {
                                SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                                SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                                if (sp != null) endsThisPoly1.Add(sp);
                                if (ep != null) endsThisPoly1.Add(ep);
                            }
                        }
                    }

                    // بستن آخر → اول
                    double axLast1 = pts1[m - 1, 0] * mm2m;
                    double ayLast1 = pts1[m - 1, 1] * mm2m;
                    double bxFirst1 = pts1[0, 0] * mm2m;
                    double byFirst1 = pts1[0, 1] * mm2m;

                    SketchSegment segClose1 = part.SketchManager.CreateLine(axLast1, ayLast1, 0, bxFirst1, byFirst1, 0) as SketchSegment;
                    SketchLine lnClose1 = segClose as SketchLine;
                    if (lnClose != null)
                    {
                        SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly1.Add(sp);
                        if (ep != null) endsThisPoly1.Add(ep);
                    }

                    // Merge نقاط نزدیک (0.01mm)
                    MergeClosePoints_SW2018(part, endsThisPoly1, 1e-5);
            
                    // خروج از اسکچ
                    part.SketchManager.InsertSketch(true);

                    // Extrude 30mm (به متر)
                    Feature cutFeat1 = featMgr.FeatureCut3(
                        true, false, true,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        0, 0, false, false, false, false, 0, 0,
                        false, false, false, false, false, false,
                        false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                    );
                    if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");
                    
                    //------------------------------------------------------------
                    
                      
                    double length2 = 5; // mm
                    double width2 = 33; // mm

                    // انتخاب Front Plane و ورود به اسکچ
                    SelectTopPlane(part);

                    part.SketchManager.InsertSketch(true);

                    // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
                    double[,] pts2 = new double[,]
                    {
                        { u + 251.86 + 86.39 - 43.92,                      78.45 + delta                },
                        { u + 251.86 + length2 + 86.39 - 43.92,            78.45 + delta                 },
                        { u + 251.86 + length2 + 86.39 - 43.92,            78.45 + delta + width2        },
                        { u + 251.86 + 86.39 - 43.92,                      78.45 + delta + width2     }
                    };


                    // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
                    List<SketchPoint> endsThisPoly2 = new List<SketchPoint>();

                    List<SketchSegment> allSegs2 = new List<SketchSegment>();

                    int o = pts2.GetLength(0);
                    for (int i = 0; i < o - 1; i++)
                    {
                        double ax = pts2[i, 0] * mm2m;
                        double ay = pts2[i, 1] * mm2m;
                        double bx = pts2[i + 1, 0] * mm2m;
                        double by = pts2[i + 1, 1] * mm2m;

                        SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                        if (seg != null)
                        {
                            allSegs2.Add(seg);

                            SketchLine ln = seg as SketchLine;
                            if (ln != null)
                            {
                                SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                                SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                                if (sp != null) endsThisPoly2.Add(sp);
                                if (ep != null) endsThisPoly2.Add(ep);
                            }
                        }
                    }

                    // بستن آخر → اول
                    double axLast2 = pts2[o - 1, 0] * mm2m;
                    double ayLast2 = pts2[o - 1, 1] * mm2m;
                    double bxFirst2 = pts2[0, 0] * mm2m;
                    double byFirst2 = pts2[0, 1] * mm2m;

                    SketchSegment segClose2 = part.SketchManager.CreateLine(axLast2, ayLast2, 0, bxFirst2, byFirst2, 0) as SketchSegment;
                    SketchLine lnClose2 = segClose as SketchLine;
                    if (lnClose != null)
                    {
                        SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly2.Add(sp);
                        if (ep != null) endsThisPoly2.Add(ep);
                    }

                    // Merge نقاط نزدیک (0.01mm)
                    MergeClosePoints_SW2018(part, endsThisPoly2, 1e-5);
            
                    // خروج از اسکچ
                    part.SketchManager.InsertSketch(true);

                    // Extrude 30mm (به متر)
                    Feature cutFeat2 = featMgr.FeatureCut3(
                        true, false, true,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        0, 0, false, false, false, false, 0, 0,
                        false, false, false, false, false, false,
                        false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                    );
                    if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");
                    
                    //------------------------------------------------------------
                    
                      
                    double length3 = 5; // mm
                    double width3 = 33; // mm

                    // انتخاب Front Plane و ورود به اسکچ
                    SelectTopPlane(part);

                    part.SketchManager.InsertSketch(true);

                    // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
                    double[,] pts3 = new double[,]
                    {
                        { u + 307.73 + 86.39 - 43.92,                      78.45 + delta               },
                        { u + 307.73 + length3 + 86.39 - 43.92,            78.45 + delta                },
                        { u + 307.73 + length3 + 86.39 - 43.92,            78.45 + delta + width3         },
                        { u + 307.73 + 86.39 - 43.92,                      78.45 + delta + width3       }
                    };


                    // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
                    List<SketchPoint> endsThisPoly3 = new List<SketchPoint>();

                    List<SketchSegment> allSegs3 = new List<SketchSegment>();

                    int s = pts2.GetLength(0);
                    for (int i = 0; i < s - 1; i++)
                    {
                        double ax = pts3[i, 0] * mm2m;
                        double ay = pts3[i, 1] * mm2m;
                        double bx = pts3[i + 1, 0] * mm2m;
                        double by = pts3[i + 1, 1] * mm2m;

                        SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                        if (seg != null)
                        {
                            allSegs3.Add(seg);

                            SketchLine ln = seg as SketchLine;
                            if (ln != null)
                            {
                                SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                                SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                                if (sp != null) endsThisPoly3.Add(sp);
                                if (ep != null) endsThisPoly3.Add(ep);
                            }
                        }
                    }

                    // بستن آخر → اول
                    double axLast3 = pts3[s - 1, 0] * mm2m;
                    double ayLast3 = pts3[s - 1, 1] * mm2m;
                    double bxFirst3 = pts3[0, 0] * mm2m;
                    double byFirst3 = pts3[0, 1] * mm2m;

                    SketchSegment segClose3 = part.SketchManager.CreateLine(axLast3, ayLast3, 0, bxFirst3, byFirst3, 0) as SketchSegment;
                    SketchLine lnClose3 = segClose as SketchLine;
                    if (lnClose != null)
                    {
                        SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly3.Add(sp);
                        if (ep != null) endsThisPoly3.Add(ep);
                    }

                    // Merge نقاط نزدیک (0.01mm)
                    MergeClosePoints_SW2018(part, endsThisPoly3, 1e-5);
            
                    // خروج از اسکچ
                    part.SketchManager.InsertSketch(true);

                    // Extrude 30mm (به متر)
                    Feature cutFeat3 = featMgr.FeatureCut3(
                        true, false, true,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        0, 0, false, false, false, false, 0, 0,
                        false, false, false, false, false, false,
                        false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                    );
                    if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");

                    //---------------------------------------------------------------------

                    
                    //--------------------------------------------------------
                    double offset = 30;
                    double Thickness = 30;

                    double height1 = 40;

                    
                    // -------- ایجاد پایلوت‌ --------

                    for (int q = 0; q < 1; q++)
                    {

                        double realX = (q * pitch) + leadIn + 86.39 - 43.92;
                        double realY = delta + stripWidth + carrierwidth / 2 ;

                        bool selPlane = part.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
                        if (!selPlane) { continue; }


                        part.SketchManager.InsertSketch(true);

                        //swModel.ViewZoomin(); // ارور مسخره

                        part.SketchManager.CreateCircleByRadius(
                            realX / 1000.0, realY / 1000.0, 0, 0.005
                        );


                        part.ClearSelection2(true);
                        part.SketchManager.InsertSketch(true);

                        Feature cutFeat4 = part.FeatureManager.FeatureCut3(
                                true, false, true,
                                (int)swEndConditions_e.swEndCondThroughAll,
                                (int)swEndConditions_e.swEndCondThroughAll,
                                0, 0, false, false, false, false, 0, 0,
                                false, false, false, false, false, false,
                                false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                            );
                part.EditRebuild3();
                        
                        if (cutFeat4 != null)
                            cutFeat4.Name = $"Cut_Pilot{q + 1}";
                
                    }
                    

                    // -------- حلقه اصلی ایجاد سوراخ‌ها --------

                    for (int i = 0; i < stationCount + 1; i++)
                    {
                        if (i == stationCount)
                            break;

                        foreach (var lab in ParseLabels(result_[i]))
                        {
                            var item = holeList.FirstOrDefault(h => string.Equals(h.Label, lab, StringComparison.OrdinalIgnoreCase));
                            if (item == null)
                            {
                                continue;
                            }

                            double offsetX = edgeScrap + ((i + 1) * pitch) + 86.39 - 43.92;
                            double realX = item.X + offsetX;
                            double realY = item.Y + edgeScrap + delta;

                            bool selPlane = part.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
                            if (!selPlane) { continue; }

                            part.SketchManager.InsertSketch(true);
                    
                            if (item.Radius > 0)
                            {
                                part.SketchManager.CreateCircleByRadius(
                                    realX / 1000.0, realY / 1000.0, 0,
                                    item.Radius / 1000.0
                                );
                            }
                            else if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                            {
                        if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                        {
                            var endsThisPoly4 = new List<SketchPoint>();

                            for (int k = 0; k < item.ShapePoints.Count; k++)
                            {
                                var p1 = item.ShapePoints[k];
                                var p2 = item.ShapePoints[(k + 1) % item.ShapePoints.Count];

                                double ax = (p1.X + offsetX) / 1000.0;
                                double ay = (p1.Y + edgeScrap + delta) / 1000.0;
                                double bx = (p2.X + offsetX) / 1000.0;
                                double by = (p2.Y + edgeScrap + delta) / 1000.0;

                                var seg = (SketchSegment)part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);

                                // فقط اگر Line بود، Start/End بگیر
                                var ln = seg as SketchLine;
                                if (ln != null)
                                {
                                    var sp = ln.GetStartPoint2() as SketchPoint;
                                    var ep = ln.GetEndPoint2() as SketchPoint;
                                    if (sp != null) endsThisPoly4.Add(sp);
                                    if (ep != null) endsThisPoly4.Add(ep);
                                }
                            }

                            // ✅ نقاط نزدیک این چندضلعی را Merge کن (مثل قسمت اول)
                            MergeClosePoints_SW2018(part, endsThisPoly4, 1e-5); // ~0.01mm
                        }
                    }


                            part.ClearSelection2(true);
                            part.SketchManager.InsertSketch(true);

                            Feature cutFeat5 = part.FeatureManager.FeatureCut3(
                                true, false, true,
                                (int)swEndConditions_e.swEndCondThroughAll,
                                (int)swEndConditions_e.swEndCondThroughAll,
                                0, 0, false, false, false, false, 0, 0,
                                false, false, false, false, false, false,
                                false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                            );

                            if (cutFeat5 != null)
                                cutFeat5.Name = $"Cut_{item.Label}_Stage_{i + 1}";

                        }
                    }

                    // -------- حلقه ایجاد بین‌ها --------

                    // هر ایستیشن: انتقال به اندازه‌ی pitch در X + leadIn

                    double stationX = leadIn + (2) * pitch + 7 + 86.39 - 43.92;
                    var segs = new List<SketchSegment>();
                    var ends = new List<SketchPoint>();
                    SketchPoint firstPt = null;
                    SketchPoint lastPt = null;

                    foreach (var item in newdxflist)
                    {
                        bool selPlane = part.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
                        if (!selPlane) { continue; }


                        part.SketchManager.InsertSketch(true);
                

                        if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                        {
                            var pts5 = item.ShapePoints;
                            var endsThisPoly5 = new List<SketchPoint>();

                            for (int i = 0; i < pts5.Count; i++)
                            {
                                var p = pts5[i];
                                var w = pts5[(i + 1) % pts5.Count];

                                double ax = (stationX + p.X) / 1000.0;
                                double ay = (p.Y + delta ) / 1000.0;
                                double bx = (stationX + w.X) / 1000.0;
                                double by = (w.Y + delta ) / 1000.0;

                                var seg = (SketchSegment)part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);

                                // فقط اگر Line بود، Start/End بگیر
                                var ln = seg as SketchLine;
                                if (ln != null)
                                {
                                    var sp = ln.GetStartPoint2() as SketchPoint;
                                    var ep = ln.GetEndPoint2() as SketchPoint;
                                    if (sp != null) endsThisPoly5.Add(sp);
                                    if (ep != null) endsThisPoly5.Add(ep);
                                }
                            }

                            // ✅ مثل دکمه OK در عکس: نقاط نزدیک این چندضلعی را Merge کن
                            MergeClosePoints_SW2018(part, endsThisPoly5, 1e-5); // ~0.01mm
                        }
                
                        else
                        {
                            part.ViewZoomin(); // ارور مسخره

                            // ---- دایره/نقطه ----
                            // item.X,item.Y مرکز، item.Radius شعاع (mm)
                            double cx = (stationX + item.X) / 1000.0;
                            double cy = (item.Y + delta ) / 1000.0;

                            double r = item.Radius;
                            if (r > 0)
                            {

                                part.SketchManager.CreateCircleByRadius(cx, cy, 0, r);
                            }
                            else
                            {
                                // اگر شعاع 0 است، یک دایره‌ی کوچک یا نقطه‌ی کمکی (اختیاری)
                                // swModel.SketchManager.CreateCircleByRadius(cx, cy, 0, 0.5 / MM);
                            }
                        }

                        // پایان اسکچ و Cut
                        part.ClearSelection2(true);
                        part.SketchManager.InsertSketch(true);

                        // 1) قید دادن مستقیم بین نقطه‌ی اول و آخر (برای حلقه‌ی اصلی)
                        if (firstPt != null && lastPt != null)
                        {
                            part.ClearSelection2(true);
                            firstPt.Select4(false, null);
                            lastPt.Select4(true, null);
                            part.SketchAddConstraints("sgMERGEPOINTS");
                            part.ClearSelection2(true);
                        }
                
                        Feature cutFeat6 = part.FeatureManager.FeatureCut3(
                        true, false, true,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        0, 0, false, false, false, false, 0, 0,
                        false, false, false, false, false, false,
                        false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                    );

                part.EditRebuild3();

                        if (cutFeat6 != null)
                        {
                            // نام‌گذاری بر اساس ایستیشن و لیبل (اگر هست)
                            string lbl = string.IsNullOrWhiteSpace(item.Label) ? "Feat" : item.Label;
                            cutFeat6.Name = $"Cut_{lbl}_S";
                        }
                    }


                    part.EditRebuild3();
                    part.SetTitle2(Path.GetFileNameWithoutExtension(filePath));


                    return part;
                }

        //-------------------- ماتریس سوراخکاری-------------------------------

        public ModelDoc2 PiercingMatris_Builder(
            double x_mm,
            double y_mm, 
            double ThK,
            int stationCount , 
            List<string> result_ , 
            List<SketchLabel> holeList ,
            double pitch ,
            double edgeScrap, 
            double leadIn, 
            List<SketchLabel> newdxflist,  
            double stripWidth, 
            double carrierwidth,
            string outDir = null )
        {
            string partTemplate = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            string filePath = Path.Combine(outDir, "PiercingMatris.SLDPRT");

            ModelDoc2 part = (ModelDoc2)swApp.NewDocument(partTemplate, 0, 0, 0);
            if (part == null) throw new Exception("Cannot create Part.");

            double offset = 30;
            double Thickness = 30;

            // تبدیل به متر
            double x = x_mm / 1000.0;
            double y = (y_mm + offset) / 1000.0;

            SelectTopPlane(part);

            part.SketchManager.InsertSketch(true);

            // ساخت اسکچ ماتریس
            part.SketchManager.CreateCornerRectangle(0, 0, 0, x, y, 0);

            part.SketchManager.InsertSketch(true);

            FeatureManager featMgr = part.FeatureManager;
            
            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, Thickness / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            
            // انتخاب فیس بالای قطعه برای ایجاد صفحه  مرجع
            part.Extension.SelectByID2("", "FACE",
                        x_mm / 2000.0, 30 / 1000.0, -y_mm / 2000.0,
                        false, 0, null, 0);
            
            // ایجاد صفحه مرجع 
            Feature planeFeat = part.FeatureManager.InsertRefPlane(
                (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_Coincident,
                0, 0, 0, 0, 0) as Feature;

            // نام‌گذاری صفحه برای دسترسی آسان
            planeFeat.Name = "Top";

            // -------- حلقه ایجاد ماتریس پایلوت‌ --------
            
            for (int q = 0; q < 4; q++)
            {
                double realX = (q * pitch) + leadIn;
                double realY = offset / 2 + stripWidth + carrierwidth / 2;

                bool selPlane = part.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
                if (!selPlane) { continue; }

                part.SketchManager.InsertSketch(true);
                
                part.SketchManager.CreateCircleByRadius(
                    realX / 1000.0, realY / 1000.0, 0, 0.005
                );
                
                part.ClearSelection2(true);
                part.SketchManager.InsertSketch(true);

                Feature cutFeat = part.FeatureManager.FeatureCut3(
                    true, false, false,
                    (int)swEndConditions_e.swEndCondThroughAll,
                    (int)swEndConditions_e.swEndCondThroughAll,
                    0, 0, false, false, false, false, 0, 0,
                    false, false, false, false, false, false,
                    false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                );
                part.EditRebuild3();

                if (cutFeat != null)
                    cutFeat.Name = $"Cut_Pilot{q + 1}";

            }

            // -------- حلقه ایجاد ماتریس سوراخ‌ها --------

            for (int i = 0; i < stationCount + 1; i++)
            {
                    if (i == stationCount)
                        break;

                    foreach (var lab in ParseLabels(result_[i]))
                    {
                        var item = holeList.FirstOrDefault(h => string.Equals(h.Label, lab, StringComparison.OrdinalIgnoreCase));
                        if (item == null)
                        {
                            continue;
                        }

                        double offsetX = edgeScrap + ((i + 1) * pitch);
                        double realX = item.X + offsetX;
                        double realY = item.Y + edgeScrap + offset / 2;

                        bool selPlane = part.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
                        if (!selPlane) { continue; }

                        part.SketchManager.InsertSketch(true);
                    
                        if (item.Radius > 0)
                        {
                            part.SketchManager.CreateCircleByRadius(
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
                                double ay = (p1.Y + edgeScrap + offset / 2) / 1000.0;
                                double bx = (p2.X + offsetX) / 1000.0;
                                double by = (p2.Y + edgeScrap + offset / 2) / 1000.0;

                                var seg = (SketchSegment)part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);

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
                            MergeClosePoints_SW2018(part, endsThisPoly, 1e-5); // ~0.01mm
                        }
                    }
                        
                        part.ClearSelection2(true);
                        part.SketchManager.InsertSketch(true);

                        Feature cutFeat = part.FeatureManager.FeatureCut3(
                            true, false, false,
                            (int)swEndConditions_e.swEndCondThroughAll,
                            (int)swEndConditions_e.swEndCondThroughAll,
                            0, 0, false, false, false, false, 0, 0,
                            false, false, false, false, false, false,
                            false, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false
                        );
                        part.EditRebuild3();

                        if (cutFeat != null)
                            cutFeat.Name = $"Cut_{item.Label}_Stage_{i + 1}";
                }
            }

            // -------- حلقه ایجاد ماتریس بین‌ها --------
            
                double stationX = leadIn + (2) * pitch + 7;
                var segs = new List<SketchSegment>();
                var ends = new List<SketchPoint>();
                SketchPoint firstPt = null;
                SketchPoint lastPt = null;

                foreach (var item in newdxflist)
                {
                    bool selPlane = part.Extension.SelectByID2("Top", "PLANE", 0, 0, 0, false, 0, null, 0);
                    if (!selPlane) { continue; }
                    
                    part.SketchManager.InsertSketch(true);
                
                    if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                    {
                        var pts = item.ShapePoints;
                        var endsThisPoly = new List<SketchPoint>();

                        for (int i = 0; i < pts.Count; i++)
                        {
                            var p = pts[i];
                            var w = pts[(i + 1) % pts.Count];

                            double ax = (stationX + p.X) / 1000.0;
                            double ay = (p.Y + offset / 2) / 1000.0;
                            double bx = (stationX + w.X) / 1000.0;
                            double by = (w.Y + offset / 2) / 1000.0;

                            var seg = (SketchSegment)part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);
                        
                            var ln = seg as SketchLine;
                            if (ln != null)
                            {
                                var sp = ln.GetStartPoint2() as SketchPoint;
                                var ep = ln.GetEndPoint2() as SketchPoint;
                                if (sp != null) endsThisPoly.Add(sp);
                                if (ep != null) endsThisPoly.Add(ep);
                            }
                        }
                        
                        MergeClosePoints_SW2018(part, endsThisPoly, 1e-5); 
                    }
                    
                    else
                    {
                        part.ViewZoomin(); 
                    
                        double cx = (stationX + item.X) / 1000.0;
                        double cy = (item.Y + offset / 2)/ 1000.0;

                        double r = item.Radius;
                        if (r > 0)
                        {

                            part.SketchManager.CreateCircleByRadius(cx, cy, 0, r);
                        }
                        else
                        {
                            // swModel.SketchManager.CreateCircleByRadius(cx, cy, 0, 0.5 / MM);
                        }
                    }

                    // پایان اسکچ و Cut
                    part.ClearSelection2(true);
                    part.SketchManager.InsertSketch(true);
                
                    if (firstPt != null && lastPt != null)
                    {
                        part.ClearSelection2(true);
                        firstPt.Select4(false, null);
                        lastPt.Select4(true, null);
                        part.SketchAddConstraints("sgMERGEPOINTS");
                        part.ClearSelection2(true);
                    }
                    
                    Feature cutFeat = part.FeatureManager.FeatureCut3(
                        true,  
                        false,  
                        false,  
                        (int)swEndConditions_e.swEndCondThroughAll,
                        (int)swEndConditions_e.swEndCondThroughAll,
                        0.0, 0.0,
                        false, false, false, false,
                        0.0, 0.0,
                        false, false, false, false, false, false,
                        false, false, false, false,
                        (int)swStartConditions_e.swStartSketchPlane,
                        0.0,   
                        false
                    );

                    part.EditRebuild3();

                    if (cutFeat != null)
                    {
                        string lbl = string.IsNullOrWhiteSpace(item.Label) ? "Feat" : item.Label;
                        cutFeat.Name = $"Cut_{lbl}_S";
                    }
                
            }
                
            part.EditRebuild3();
            part.SetTitle2(Path.GetFileNameWithoutExtension(filePath));

            return part;
        }

        //--------------------ماتریس خمکاری---------------

        public ModelDoc2 BendingMatris_Builder(double x_mm, double y_mm,double carrierwidth,double pitch, double partlenght, string outDir = null)
        {

            // الگوی پارت
            string partTemplate = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            string filePath = (outDir == null) ? "BendingMatris_Builder.SLDPRT" : Path.Combine(outDir, "BendingMatris_Builder.SLDPRT");

            // ساخت پارت
            ModelDoc2 part = (ModelDoc2)swApp.NewDocument(partTemplate, 0, 0, 0);
            if (part == null) throw new Exception("Cannot create Part.");

            // پارامترها و واحد
            double a = 30.0;            // mm
            double height = x_mm;       // mm
            double width = y_mm + a;   // mm
            double bend_dis1 = 35.0;    // mm
            double mm2m = 1.0 / 1000.0; // تبدیل میلی‌متر به متر

            // انتخاب Front Plane و ورود به اسکچ
            bool planeSel = part.Extension.SelectByID2("Front Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel) throw new Exception("Front Plane not found/selected.");
            part.SketchManager.InsertSketch(true);

            // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
            double[,] pts = new double[,]
            {
                { 0,                0               },
                { width,            0               },
                { width,            height          },
                { width - bend_dis1,height          },
                { width - bend_dis1,height - 7      },
                { width - bend_dis1,height - 10     },
                { carrierwidth,     height - 10     },
                { carrierwidth,     height          },
                { 0,                height          }
            };

            
            // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
            List<SketchPoint> endsThisPoly = new List<SketchPoint>();

            List<SketchSegment> allSegs = new List<SketchSegment>();

            int n = pts.GetLength(0);
            for (int i = 0; i < n - 1; i++)
            {
                double ax = pts[i, 0] * mm2m;
                double ay = pts[i, 1] * mm2m;
                double bx = pts[i + 1, 0] * mm2m;
                double by = pts[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly.Add(sp);
                        if (ep != null) endsThisPoly.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast = pts[n - 1, 0] * mm2m;
            double ayLast = pts[n - 1, 1] * mm2m;
            double bxFirst = pts[0, 0] * mm2m;
            double byFirst = pts[0, 1] * mm2m;

            SketchSegment segClose = part.SketchManager.CreateLine(axLast, ayLast, 0, bxFirst, byFirst, 0) as SketchSegment;
            SketchLine lnClose = segClose as SketchLine;
            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly.Add(sp);
                if (ep != null) endsThisPoly.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly, 1e-5);

            if (allSegs.Count >= 2)
            {
                // انتخاب دو خطِ گوشه (به‌ترتیب: اولی، دومی)
                allSegs[2].Select4(false, null); // append = false
                allSegs[3].Select4(true, null); // append = true

                // فیلت 5 میلی‌متر با constrained corners = 1
               
                part.SketchManager.CreateFillet(5.0 * mm2m, 1);
            }

            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);

            double length = pitch + (pitch - partlenght) / 2;
            // Extrude 30mm (به متر)
            Feature baseFeature = part.FeatureManager.FeatureExtrusion2(
                true, false, true, 0, 0, length / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);
            if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");


            // -----------------------------------------------------------------

            // انتخاب Front Plane و ورود به اسکچ
            bool planeSel2 = part.Extension.SelectByID2("Front Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel2) throw new Exception("Front Plane not found/selected.");
            part.SketchManager.InsertSketch(true);

            double bend_dis2 = 73.45;
            double min_height = 10;
            double[,] pts2 = new double[,]
            {
                { 0,                0               },
                { width,0               },
                { width,min_height          },
                { width - bend_dis2,min_height          },
                { width - bend_dis2,height          },
                { 0,height          }
            };
           
            List<SketchSegment> allSegs2 = new List<SketchSegment>();

            int m = pts2.GetLength(0);
            for (int i = 0; i < m - 1; i++)
            {
                double ax = pts2[i, 0] * mm2m;
                double ay = pts2[i, 1] * mm2m;
                double bx = pts2[i + 1, 0] * mm2m;
                double by = pts2[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs2.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly.Add(sp);
                        if (ep != null) endsThisPoly.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast2 = pts2[m - 1, 0] * mm2m;
            double ayLast2 = pts2[m - 1, 1] * mm2m;
            double bxFirst2 = pts2[0, 0] * mm2m;
            double byFirst2 = pts2[0, 1] * mm2m;

            SketchSegment segClose2 = part.SketchManager.CreateLine(axLast2, ayLast2, 0, bxFirst2, byFirst2, 0) as SketchSegment;
            SketchLine lnClose2 = segClose as SketchLine;
            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly.Add(sp);
                if (ep != null) endsThisPoly.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly, 1e-5);

            if (allSegs2.Count >= 2)
            {
                // انتخاب دو خطِ گوشه (به‌ترتیب: اولی، دومی)
                allSegs2[3].Select4(false, null); // append = false
                allSegs2[4].Select4(true, null); // append = true

                // فیلت 5 میلی‌متر با constrained corners = 1

                part.SketchManager.CreateFillet(5.0 * mm2m, 1);
            }

            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);

            double length2 = pitch;


            // Extrude 30mm (به متر)
            Feature baseFeature2 = part.FeatureManager.FeatureExtrusion2(
                true,   // Sd = یک‌طرفه
                false,  // Flip
                true,   // Dir
                (int)swEndConditions_e.swEndCondBlind, // T1 = Blind
                0,      // T2 (بی‌استفاده چون یک‌طرفه است)
                length2 * mm2m, // D1 = عمق اکسترود = 50mm
                0.0,    // D2
                false, false, false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,   // Merge
                true,   // UseFeatScope
                true,   // UseAutoSelect
                (int)swStartConditions_e.swStartOffset, // 👈 شروع با آفست
                length * mm2m,  // 👈 فاصله آفست = 20mm
                true   // FlipStartOffset
            );

            if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");

            //--------------------------------------------------------------------


            // انتخاب Front Plane و ورود به اسکچ
            bool planeSel3 = part.Extension.SelectByID2("Front Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel3) throw new Exception("Front Plane not found/selected.");

            part.SketchManager.InsertSketch(true);

            double bend_dis3 = 73.45;

            double[,] pts3 = new double[,]
            {
                { 0,    0               },
                { width,0               },
                { width,min_height          },
                { carrierwidth               ,min_height          },
                { carrierwidth                ,height          },
                { 0                ,height          }
            };

            List<SketchSegment> allSegs3 = new List<SketchSegment>();

            int k = pts3.GetLength(0);
            for (int i = 0; i < k - 1; i++)
            {
                double ax = pts3[i, 0] * mm2m;
                double ay = pts3[i, 1] * mm2m;
                double bx = pts3[i + 1, 0] * mm2m;
                double by = pts3[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs2.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly.Add(sp);
                        if (ep != null) endsThisPoly.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast3 = pts3[k - 1, 0] * mm2m;
            double ayLast3 = pts3[k - 1, 1] * mm2m;
            double bxFirst3 = pts3[0, 0] * mm2m;
            double byFirst3 = pts3[0, 1] * mm2m;

            SketchSegment segClose3 = part.SketchManager.CreateLine(axLast3, ayLast3, 0, bxFirst3, byFirst3, 0) as SketchSegment;
            SketchLine lnClose3 = segClose as SketchLine;

            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly.Add(sp);
                if (ep != null) endsThisPoly.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly, 1e-5);

            
            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);

            double length3 = pitch + (pitch - partlenght) / 2;


            // Extrude 30mm (به متر)
            Feature baseFeature3 = part.FeatureManager.FeatureExtrusion2(
                true,   // Sd = یک‌طرفه
                false,  // Flip
                true,   // Dir
                (int)swEndConditions_e.swEndCondBlind, // T1 = Blind
                0,      // T2 (بی‌استفاده چون یک‌طرفه است)
                length3 * mm2m, // D1 = عمق اکسترود = 50mm
                0.0,    // D2
                false, false, false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,   // Merge
                true,   // UseFeatScope
                true,   // UseAutoSelect
                (int)swStartConditions_e.swStartOffset, // 👈 شروع با آفست
                (length + length2) * mm2m,  // 👈 فاصله آفست = 20mm
                true   // FlipStartOffset
            );

            if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");


            //--------------------------------------------------------------------


            // انتخاب Front Plane و ورود به اسکچ
            bool planeSel4 = part.Extension.SelectByID2("Right Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel4) throw new Exception("Right Plane not found/selected.");

            part.SketchManager.InsertSketch(true);

            double bend_dis4 = 46.87;
            double offset4 = 270;

            double[,] pts4 = new double[,]
            {
                { offset4,    min_height               },
                { offset4 + bend_dis4,min_height               },
                { offset4 + bend_dis4,height         },
                { offset4      ,height           }
            }; 

            List<SketchSegment> allSegs4 = new List<SketchSegment>();

            int w = pts4.GetLength(0);
            for (int i = 0; i < w - 1; i++)
            {
                double ax = pts4[i, 0] * mm2m;
                double ay = pts4[i, 1] * mm2m;
                double bx = pts4[i + 1, 0] * mm2m;
                double by = pts4[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs4.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly.Add(sp);
                        if (ep != null) endsThisPoly.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast4 = pts4[w - 1, 0] * mm2m;
            double ayLast4 = pts4[w - 1, 1] * mm2m;
            double bxFirst4 = pts4[0, 0] * mm2m;
            double byFirst4 = pts4[0, 1] * mm2m;

            SketchSegment segClose4 = part.SketchManager.CreateLine(axLast4, ayLast4, 0, bxFirst4, byFirst4, 0) as SketchSegment;
            SketchLine lnClose4 = segClose as SketchLine;

            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly.Add(sp);
                if (ep != null) endsThisPoly.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly, 1e-5);
            
            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);

            double length4 = pitch + (pitch - partlenght) / 2;

            double bend_length = 70.88;

            // Extrude 30mm (به متر)
            Feature baseFeature4 = part.FeatureManager.FeatureExtrusion2(
                true,   // Sd = یک‌طرفه
                false,  // Flip
                false,   // Dir
                (int)swEndConditions_e.swEndCondBlind, // T1 = Blind
                0,      // T2 (بی‌استفاده چون یک‌طرفه است)
                bend_length * mm2m, // D1 = عمق اکسترود = 50mm
                0.0,    // D2
                false, false, false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,   // Merge
                true,   // UseFeatScope
                true,   // UseAutoSelect
                (int)swStartConditions_e.swStartOffset, // 👈 شروع با آفست
                carrierwidth * mm2m,  // 👈 فاصله آفست = 20mm
                false   // FlipStartOffset
            );

            if (baseFeature == null) throw new Exception("FeatureExtrusion2 failed (sketch may be open).");

            // ریبیلد و نام‌گذاری
            part.EditRebuild3();
            part.SetTitle2(Path.GetFileNameWithoutExtension(filePath));
            return part;
        }
        
        //--------------------اسریپ گاید روی ماتریس---------------

        public ModelDoc2 GuideOnMatris_Builder(double x_mm, double y_mm, double ThK, string outDir = null)
        {
            string partTemplate = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            string filePath = Path.Combine(outDir, "GuideOnMatris.SLDPRT");

            ModelDoc2 part = (ModelDoc2)swApp.NewDocument(partTemplate, 0, 0, 0);
            if (part == null) throw new Exception("Cannot create Part.");
            

            // تبدیل به متر
            double x = x_mm / 2000.0;
            double y = y_mm / 2000.0;
            double z = ThK / 1000;
            SelectTopPlane(part);

            part.SketchManager.InsertSketch(true);

            // ساخت اسکچ ماتریس
            part.SketchManager.CreateCenterRectangle(0, 0, 0, x, y, 0);

            part.SketchManager.InsertSketch(true);

            FeatureManager featMgr = part.FeatureManager;
            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, z, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            part.EditRebuild3();
            part.SetTitle2(Path.GetFileNameWithoutExtension(filePath));
            return part;
        }

        //-------------------سنبه سوراخکاری---------------

        public ModelDoc2 Puch_Builder(
            double x_mm,
            double y_mm,
            double ThK,
            int stationCount,
            List<string> result_,
            List<SketchLabel> holeList,
            double pitch,
            double edgeScrap,
            double leadIn,
            List<SketchLabel> newdxflist,
            double stripWidth,
            double carrierwidth,
            string outDir = null)
        {
            string partTemplate = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            string filePath = Path.Combine(outDir, "Puch_Builder.SLDPRT");

            ModelDoc2 part = (ModelDoc2)swApp.NewDocument(partTemplate, 0, 0, 0);
            if (part == null) throw new Exception("Cannot create Part.");

            double offset = 30;
            double Thickness = 30;

            // تبدیل به متر
            double x = x_mm / 1000.0;
            double y = (y_mm + offset) / 1000.0;

            SelectTopPlane(part);

            part.SketchManager.InsertSketch(true);

            // ساخت اسکچ سنبه گیر
            part.SketchManager.CreateCornerRectangle(0, 0, 0, x, y, 0);

            part.SketchManager.InsertSketch(true);

            FeatureManager featMgr = part.FeatureManager;

            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, Thickness / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

            
            double height1 = 40;
            // -------- سنبه پایلوت‌ --------

            for (int q = 0; q < 1; q++)
            {

                double realX = (q * pitch) + leadIn;
                double realY = offset / 2 + stripWidth + carrierwidth / 2;

                bool selPlane = part.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
                if (!selPlane) { continue; }


                part.SketchManager.InsertSketch(true);
                
                part.SketchManager.CreateCircleByRadius(
                    realX / 1000.0, realY / 1000.0, 0, 0.005
                );


                part.ClearSelection2(true);
                part.SketchManager.InsertSketch(true);

                Feature cutFeat = part.FeatureManager.FeatureExtrusion2(
                true, false, true, 0, 0, height1 / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);
                part.EditRebuild3();

                if (cutFeat != null)
                    cutFeat.Name = $"Puch{q + 1}";
                
            }

            // -------- سنبه سوراخ‌ها --------

            for (int i = 0; i < stationCount + 1; i++)
            {
                if (i == stationCount)
                    break;

                foreach (var lab in ParseLabels(result_[i]))
                {
                    var item = holeList.FirstOrDefault(h => string.Equals(h.Label, lab, StringComparison.OrdinalIgnoreCase));
                    if (item == null)
                    {
                        continue;
                    }

                    double offsetX = edgeScrap + ((i + 1) * pitch);
                    double realX = item.X + offsetX;
                    double realY = item.Y + edgeScrap + offset / 2;

                    bool selPlane = part.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
                    if (!selPlane) { continue; }

                    part.SketchManager.InsertSketch(true);
                    
                    if (item.Radius > 0)
                    {
                        part.SketchManager.CreateCircleByRadius(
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
                                double ay = (p1.Y + edgeScrap + offset / 2) / 1000.0;
                                double bx = (p2.X + offsetX) / 1000.0;
                                double by = (p2.Y + edgeScrap + offset / 2) / 1000.0;

                                var seg = (SketchSegment)part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);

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
                            MergeClosePoints_SW2018(part, endsThisPoly, 1e-5); // ~0.01mm
                        }
                    }
                    
                    part.ClearSelection2(true);
                    part.SketchManager.InsertSketch(true);

                    Feature cutFeat = part.FeatureManager.FeatureExtrusion2(
                true, false, true, 0, 0, height1 / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);
                    part.EditRebuild3();

                    if (cutFeat != null)
                        cutFeat.Name = $"{item.Label}_Stage_{i + 1}";

                }
            }

            // -------- سنبه بین‌ها --------
            
            double stationX = leadIn + (2) * pitch + 7;
            var segs = new List<SketchSegment>();
            var ends = new List<SketchPoint>();
            SketchPoint firstPt = null;
            SketchPoint lastPt = null;

            foreach (var item in newdxflist)
            {
                bool selPlane = part.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
                if (!selPlane) { continue; }


                part.SketchManager.InsertSketch(true);
                

                if (item.ShapePoints != null && item.ShapePoints.Count > 2)
                {
                    var pts = item.ShapePoints;
                    var endsThisPoly = new List<SketchPoint>();

                    for (int i = 0; i < pts.Count; i++)
                    {
                        var p = pts[i];
                        var w = pts[(i + 1) % pts.Count];

                        double ax = (stationX + p.X) / 1000.0;
                        double ay = (p.Y + offset / 2) / 1000.0;
                        double bx = (stationX + w.X) / 1000.0;
                        double by = (w.Y + offset / 2) / 1000.0;

                        var seg = (SketchSegment)part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0);
                        
                        var ln = seg as SketchLine;
                        if (ln != null)
                        {
                            var sp = ln.GetStartPoint2() as SketchPoint;
                            var ep = ln.GetEndPoint2() as SketchPoint;
                            if (sp != null) endsThisPoly.Add(sp);
                            if (ep != null) endsThisPoly.Add(ep);
                        }
                    }
                    
                    MergeClosePoints_SW2018(part, endsThisPoly, 1e-5);
                }
                
                else
                {
                    part.ViewZoomin();
                    
                    double cx = (stationX + item.X) / 1000.0;
                    double cy = (item.Y + offset / 2) / 1000.0;

                    double r = item.Radius;
                    if (r > 0)
                    {

                        part.SketchManager.CreateCircleByRadius(cx, cy, 0, r);
                    }
                    else
                    {
                       
                        // swModel.SketchManager.CreateCircleByRadius(cx, cy, 0, 0.5 / MM);
                    }
                }
                
                part.ClearSelection2(true);
                part.SketchManager.InsertSketch(true);

               
                if (firstPt != null && lastPt != null)
                {
                    part.ClearSelection2(true);
                    firstPt.Select4(false, null);
                    lastPt.Select4(true, null);
                    part.SketchAddConstraints("sgMERGEPOINTS");
                    part.ClearSelection2(true);
                }
                
                Feature cutFeat = part.FeatureManager.FeatureExtrusion2(
                true, false, true, 0, 0, height1 / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);

                part.EditRebuild3();

                if (cutFeat != null)
                {
                    
                    string lbl = string.IsNullOrWhiteSpace(item.Label) ? "Feat" : item.Label;
                    cutFeat.Name = $"{lbl}_S";
                }
            }
            


            part.EditRebuild3();
            part.SetTitle2(Path.GetFileNameWithoutExtension(filePath));

            return part;
        }
        
        //-------------------سنبه خمکاری---------------

        public ModelDoc2 BendingPunch_Builder(double x_mm, double y_mm, double carrierwidth, double pitch, double partlength,double edgeScrap, string outDir = null)
        {

            string partTemplate = swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            string filePath = Path.Combine(outDir, "BendingPunch_Builder.SLDPRT");

            ModelDoc2 part = (ModelDoc2)swApp.NewDocument(partTemplate, 0, 0, 0);
            if (part == null) throw new Exception("Cannot create Part.");

            double offset = 30;
            double Thickness = 3 * pitch + edgeScrap;

            // تبدیل به متر
            double x = x_mm / 1000.0;
            double y = (y_mm + offset) / 1000.0;

            // پارامترها و واحد
            double a = 30.0;            // mm
            double height = x_mm;       // mm
            double width = y_mm + a;   // mm
            double bend_dis1 = 35.0;    // mm
            double mm2m = 1.0 / 1000.0; // تبدیل میلی‌متر به متر

            // انتخاب Front Plane و ورود به اسکچ
            bool planeSel = part.Extension.SelectByID2("Right Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel) throw new Exception("Right Plane not found/selected.");
            
            part.SketchManager.InsertSketch(true);

            part.SketchManager.CreateCornerRectangle(0, 0, 0, y, a * mm2m, 0);

            part.SketchManager.InsertSketch(true);

            FeatureManager featMgr = part.FeatureManager;

            Feature baseFeature = featMgr.FeatureExtrusion2(
                true, false, false, 0, 0, Thickness / 1000.0, 0, false, false, false, false,
                0, 0, false, false, false, false, true, false, false, 0, 0, false);
            
            double dis3 = 48;
            double radius = 5;

            bool planeSel1 = part.Extension.SelectByID2("Right Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel1) throw new Exception("Right Plane not found/selected.");

            part.SketchManager.InsertSketch(true);

            // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
            double[,] pts = new double[,]
            {
                { dis3 - 2*radius,     0       },
                { dis3 - 2*radius,    -a       },
                { dis3,               -a       },
                { dis3,                0       }
            };

            // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
            List<SketchPoint> endsThisPoly = new List<SketchPoint>();

            List<SketchSegment> allSegs = new List<SketchSegment>();

            int n = pts.GetLength(0);
            for (int i = 0; i < n - 1; i++)
            {
                double ax = pts[i, 0] * mm2m;
                double ay = pts[i, 1] * mm2m;
                double bx = pts[i + 1, 0] * mm2m;
                double by = pts[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly.Add(sp);
                        if (ep != null) endsThisPoly.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast = pts[n - 1, 0] * mm2m;
            double ayLast = pts[n - 1, 1] * mm2m;
            double bxFirst = pts[0, 0] * mm2m;
            double byFirst = pts[0, 1] * mm2m;

            SketchSegment segClose = part.SketchManager.CreateLine(axLast, ayLast, 0, bxFirst, byFirst, 0) as SketchSegment;
            SketchLine lnClose = segClose as SketchLine;
            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly.Add(sp);
                if (ep != null) endsThisPoly.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly, 1e-5);
           
            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);
            
            // Extrude 30mm (به متر)
            double dis1 = 32.42;
            double dis2 = pitch - partlength;

            Feature baseFeature1 = featMgr.FeatureExtrusion2(
                true,   // Sd = یک‌طرفه
                false,  // Flip
                false,   // Dir
                (int)swEndConditions_e.swEndCondBlind, // T1 = Blind
                0,      // T2 (بی‌استفاده چون یک‌طرفه است)
                36.87 * mm2m, // D1 = عمق اکسترود = 50mm
                0.0,    // D2
                false, false, false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,   // Merge
                true,   // UseFeatScope
                true,   // UseAutoSelect
                (int)swStartConditions_e.swStartOffset, // 👈 شروع با آفست
                (dis2 + dis1) * mm2m,  // 👈 فاصله آفست = 20mm
                false   // FlipStartOffset
                );

            //----------------------------------------------------------------


            double dis4 = 78.45;
            double dis7 = 28;

            bool planeSel2 = part.Extension.SelectByID2("Right Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel2) throw new Exception("Right Plane not found/selected.");

            part.SketchManager.InsertSketch(true);

            // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
            double[,] pts1 = new double[,]
            {
                { dis4 - radius,     0       },
                { dis4 - radius,    -a       },
                { dis4 - dis7 - 2*radius,      -a       },
                { dis4 - dis7 - 2*radius,       0       }
            };

            // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
            List<SketchPoint> endsThisPoly1 = new List<SketchPoint>();

            List<SketchSegment> allSegs1 = new List<SketchSegment>();

            int m = pts1.GetLength(0);
            for (int i = 0; i < m - 1; i++)
            {
                double ax = pts1[i, 0] * mm2m;
                double ay = pts1[i, 1] * mm2m;
                double bx = pts1[i + 1, 0] * mm2m;
                double by = pts1[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs1.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly1.Add(sp);
                        if (ep != null) endsThisPoly1.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast1 = pts1[m - 1, 0] * mm2m;
            double ayLast1 = pts1[m - 1, 1] * mm2m;
            double bxFirst1 = pts1[0, 0] * mm2m;
            double byFirst1 = pts1[0, 1] * mm2m;

            SketchSegment segClose1 = part.SketchManager.CreateLine(axLast1, ayLast1, 0, bxFirst1, byFirst1, 0) as SketchSegment;
            SketchLine lnClose1 = segClose as SketchLine;
            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly1.Add(sp);
                if (ep != null) endsThisPoly1.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly1, 1e-5);

            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);

            // Extrude 30mm (به متر)
            double dis5 = 32.42;
            double dis6 = 2 * pitch - partlength;

            Feature baseFeature2 = featMgr.FeatureExtrusion2(
                true,   // Sd = یک‌طرفه
                false,  // Flip
                false,   // Dir
                (int)swEndConditions_e.swEndCondBlind, // T1 = Blind
                0,      // T2 (بی‌استفاده چون یک‌طرفه است)
                36.87 * mm2m, // D1 = عمق اکسترود = 50mm
                0.0,    // D2
                false, false, false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,   // Merge
                true,   // UseFeatScope
                true,   // UseAutoSelect
                (int)swStartConditions_e.swStartOffset, // 👈 شروع با آفست
                (dis6 + dis5) * mm2m,  // 👈 فاصله آفست = 20mm
                false   // FlipStartOffset
                );

            //----------------------------------------------------------------

            
            double dis8 = (2 * pitch) + (pitch - partlength) + dis5;

            bool planeSel3 = part.Extension.SelectByID2("Front Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel3) throw new Exception("Right Plane not found/selected.");

            part.SketchManager.InsertSketch(true);

            // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
            double[,] pts2 = new double[,]
            {
                { dis8 - radius,     0       },
                { dis8 - radius,    -a       },
                { dis8         ,    -a       },
                { dis8         ,     0       }
            };

            // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
            List<SketchPoint> endsThisPoly2 = new List<SketchPoint>();

            List<SketchSegment> allSegs2 = new List<SketchSegment>();

            int k = pts1.GetLength(0);
            for (int i = 0; i < k - 1; i++)
            {
                double ax = pts2[i, 0] * mm2m;
                double ay = pts2[i, 1] * mm2m;
                double bx = pts2[i + 1, 0] * mm2m;
                double by = pts2[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs2.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly2.Add(sp);
                        if (ep != null) endsThisPoly2.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast2 = pts2[k - 1, 0] * mm2m;
            double ayLast2 = pts2[k - 1, 1] * mm2m;
            double bxFirst2 = pts2[0, 0] * mm2m;
            double byFirst2 = pts2[0, 1] * mm2m;

            SketchSegment segClose2 = part.SketchManager.CreateLine(axLast2, ayLast2, 0, bxFirst2, byFirst2, 0) as SketchSegment;
            SketchLine lnClose2 = segClose as SketchLine;
            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly2.Add(sp);
                if (ep != null) endsThisPoly2.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly2, 1e-5);

            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);

            // Extrude 30mm (به متر)
            double dis9 = 78.45;

            Feature baseFeature3 = featMgr.FeatureExtrusion2(
                true,   // Sd = یک‌طرفه
                true,  // Flip
                true,   // Dir
                (int)swEndConditions_e.swEndCondBlind, // T1 = Blind
                0,      // T2 (بی‌استفاده چون یک‌طرفه است)
                70.88 * mm2m, // D1 = عمق اکسترود = 50mm
                0.0,    // D2
                false, false, false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,   // Merge
                true,   // UseFeatScope
                true,   // UseAutoSelect
                (int)swStartConditions_e.swStartOffset, // 👈 شروع با آفست
                dis9 * mm2m,  // 👈 فاصله آفست = 20mm
                true   // FlipStartOffset
                );


            //----------------------------------------------------------------


            double dis10 = 50.87;

            bool planeSel4 = part.Extension.SelectByID2("Front Plane", "PLANE", 0, 0, 0, false, 0, null, 0);
            if (!planeSel4) throw new Exception("Right Plane not found/selected.");

            part.SketchManager.InsertSketch(true);

            // نقاط (به میلی‌متر) — نقطهٔ انتهایی تکراری نمی‌ذاریم؛ بستن را جدا انجام می‌دهیم
            double[,] pts3 = new double[,]
            {
                { dis8 + dis10,     0       },
                { dis8 + dis10,    -a       },
                { dis8 + dis10 + radius,    -a       },
                { dis8 + dis10 + radius,     0       }
            };

            // کشیدن خطوط و جمع‌آوری SketchPoint ها برای Merge
            List<SketchPoint> endsThisPoly3 = new List<SketchPoint>();

            List<SketchSegment> allSegs3 = new List<SketchSegment>();

            int w = pts3.GetLength(0);
            for (int i = 0; i < w - 1; i++)
            {
                double ax = pts3[i, 0] * mm2m;
                double ay = pts3[i, 1] * mm2m;
                double bx = pts3[i + 1, 0] * mm2m;
                double by = pts3[i + 1, 1] * mm2m;

                SketchSegment seg = part.SketchManager.CreateLine(ax, ay, 0, bx, by, 0) as SketchSegment;

                if (seg != null)
                {
                    allSegs3.Add(seg);

                    SketchLine ln = seg as SketchLine;
                    if (ln != null)
                    {
                        SketchPoint sp = ln.GetStartPoint2() as SketchPoint;
                        SketchPoint ep = ln.GetEndPoint2() as SketchPoint;
                        if (sp != null) endsThisPoly3.Add(sp);
                        if (ep != null) endsThisPoly3.Add(ep);
                    }
                }
            }

            // بستن آخر → اول
            double axLast3 = pts3[w - 1, 0] * mm2m;
            double ayLast3 = pts3[w - 1, 1] * mm2m;
            double bxFirst3 = pts3[0, 0] * mm2m;
            double byFirst3 = pts3[0, 1] * mm2m;

            SketchSegment segClose3 = part.SketchManager.CreateLine(axLast3, ayLast3, 0, bxFirst3, byFirst3, 0) as SketchSegment;
            SketchLine lnClose3 = segClose as SketchLine;
            if (lnClose != null)
            {
                SketchPoint sp = lnClose.GetStartPoint2() as SketchPoint;
                SketchPoint ep = lnClose.GetEndPoint2() as SketchPoint;
                if (sp != null) endsThisPoly3.Add(sp);
                if (ep != null) endsThisPoly3.Add(ep);
            }

            // Merge نقاط نزدیک (0.01mm)
            MergeClosePoints_SW2018(part, endsThisPoly3, 1e-5);

            // خروج از اسکچ
            part.SketchManager.InsertSketch(true);

            // Extrude 30mm (به متر)
            
            Feature baseFeature4 = featMgr.FeatureExtrusion2(
                true,   // Sd = یک‌طرفه
                true,  // Flip
                true,   // Dir
                (int)swEndConditions_e.swEndCondBlind, // T1 = Blind
                0,      // T2 (بی‌استفاده چون یک‌طرفه است)
                70.88 * mm2m, // D1 = عمق اکسترود = 50mm
                0.0,    // D2
                false, false, false, false,
                0.0, 0.0,
                false, false,
                false, false,
                true,   // Merge
                true,   // UseFeatScope
                true,   // UseAutoSelect
                (int)swStartConditions_e.swStartOffset, // 👈 شروع با آفست
                dis9 * mm2m,  // 👈 فاصله آفست = 20mm
                true   // FlipStartOffset
                );


            // ریبیلد و نام‌گذاری
            part.EditRebuild3();
            part.SetTitle2(Path.GetFileNameWithoutExtension(filePath));
            return part;
        }
    }
}
