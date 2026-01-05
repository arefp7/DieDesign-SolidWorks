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
using static DieDesignApp03.MainWindow;
using DieDesignApp03.Core;
using netDxf.Entities;
using DieDesignApp03.sub;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;

namespace DieDesignApp03.Geometry
{
    class GeometryModule
    {
        private readonly SolidWorks.Interop.sldworks.SldWorks swApp;
        public double sheetThickness;

        private CreatStrip createstripModule;
        private ComputeForces computeforcesModule;
        private PlanStationsModule planstationsModule;
        private Calculate calculateModule;
        private single_out singleoutModule;
        private DieSetBuilder DiesetBuilderModule;
        public string exportFolder = @"D:\Education\Project Finaaaaaaaaaaaaal\Back Up Files";

        public GeometryModule(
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
            this.DiesetBuilderModule = DieSetBuilder;
            calculateModule = new Calculate(swApp, computeforcesModule);
            singleoutModule = new single_out(swApp, createStrip, computeForces, planStations , DieSetBuilder);

        }
        
        // ===== Bend planning state =====
        private List<string> _lastBendLabels = new List<string>();
        private List<List<string>> _lastBendPlan = new List<List<string>>();
        
        private static double PolyAreaAbs(IReadOnlyList<netDxf.Vector2> pts)
        {
            if (pts == null || pts.Count < 3) return 0;
            double A = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % pts.Count];
                A += p.X * q.Y - q.X * p.Y;
            }
            return Math.Abs(0.5 * A);
        }

        
        NormalizedResult BuildNormalizedHoleList(List<SketchLabel> rawList, double stripWidth)
        {
            var empty = new NormalizedResult { NewList = new List<SketchLabel>() };
            if (rawList == null || rawList.Count == 0) return empty;

            // ---- 1) بازه‌ی X و Y کل (برای همه‌ی شکل‌ها و دایره‌ها) ----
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
                    // دایره: لبه‌های چپ/راست و بالا/پایین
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
            
            // ---- 2) شیفت‌ها: X از لبهٔ چپ = 0 ، Y به وسط استریپ ----
            double dx = -minX;                              // لبهٔ چپ قطعه → X=0
            double centerAllY = 0.5 * (minY + maxY);
            double dy = (stripWidth / 2.0) - centerAllY;    // وسط‌چین نسبت به عرض نوار

            // ---- 3) ساخت لیست جدید با همین شیفت‌ها برای همه ----
            var newList = new List<SketchLabel>(rawList.Count);

            foreach (var h in rawList)
            {
                if (h.ShapePoints != null && h.ShapePoints.Count > 2)
                {
                    // انتقال تمام رأس‌ها
                    var shifted = h.ShapePoints.Select(pt => new netDxf.Vector2(pt.X + dx, pt.Y + dy)).ToList();

                    // مرکز هندسی برای نمایش/برچسب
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
                    // دایره/نقطه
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
        
        private Tuple<netDxf.Vector2, netDxf.Vector2> GetEnds(EntityObject ent)
        {
            if (ent is Line)
            {
                var l = ent as Line;
                return Tuple.Create(
                    new netDxf.Vector2(l.StartPoint.X, l.StartPoint.Y),
                    new netDxf.Vector2(l.EndPoint.X, l.EndPoint.Y)
                );
            }
            else if (ent is Arc)
            {
                var a = ent as Arc;
                double startRad = a.StartAngle * Math.PI / 180.0;
                double endRad = a.EndAngle * Math.PI / 180.0;
                var start = new netDxf.Vector2(
                    a.Center.X + a.Radius * Math.Cos(startRad),
                    a.Center.Y + a.Radius * Math.Sin(startRad)
                );
                var end = new netDxf.Vector2(
                    a.Center.X + a.Radius * Math.Cos(endRad),
                    a.Center.Y + a.Radius * Math.Sin(endRad)
                );
                return Tuple.Create(start, end);
            }
            return null;
        }

        // تابع مقایسه نقطه‌ها
        private bool AlmostEqual(netDxf.Vector2 a, netDxf.Vector2 b, double tol = 1e-4)
        {
            return Math.Abs(a.X - b.X) < tol && Math.Abs(a.Y - b.Y) < tol;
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

        public void ShowFlatPattern(ModelDoc2 model)
        {
            Feature feat = model.FirstFeature();
            while (feat != null)
            {
                if (feat.GetTypeName2().ToLower().Contains("flatpattern"))
                {
                    feat.Select2(false, -1);
                    feat.SetSuppression2((int)1, 2, null);
                    model.EditRebuild3();
                    MessageBox.Show("فعال شد Flat-Pattern ");
                    return;
                }
                feat = feat.GetNextFeature();
            }
            MessageBox.Show("یافت نشد Flat-Pattern ویژگی");
        }
        
        private double[] BuildAlignment(double angleDeg, double ox = 0, double oy = 0, double oz = 0)
        {
            double th = angleDeg * Math.PI / 180.0;
            double c = Math.Cos(th), s = Math.Sin(th);

            // Xdir = (cosθ, sinθ, 0)
            // Ydir = (-sinθ, cosθ, 0)   ← راست‌دست (Z = X × Y = +Z)
            return new double[12] {
        ox, oy, oz,    // Origin
        c,  s,  0,     // X direction
       -s,  c,  0,     // Y direction
        0,  0,  1      // Z (normal)
    };
        }

        public void ExportFlatPatternToDXF(ModelDoc2 model)
        {
            if (model == null) return;
            PartDoc part = model as PartDoc;
            if (part == null) return;

            Feature feat = model.FirstFeature();
            bool flatFound = false;

            while (feat != null)
            {
                if (feat.GetTypeName2().ToLower().Contains("flatpattern"))
                {
                    feat.Select2(false, -1);
                    feat.SetSuppression2((int)1, 2, null);
                    model.EditRebuild3();
                    flatFound = true;
                    break;
                }
                feat = feat.GetNextFeature();
            }

            if (!flatFound)
            {
                MessageBox.Show("فلت پترن پیدا نشد");
                return;
            }

            string modelName = Path.GetFileNameWithoutExtension(model.GetPathName());
            
            string exportPath = Path.Combine(exportFolder, modelName + "_Flat.dxf");

            if (!Directory.Exists(exportFolder))
                Directory.CreateDirectory(exportFolder);
            //مشکل خروجی بر عکس با دادن زاویه کوچک به تابع BuildAlignment
            double[] align = BuildAlignment(0.000001);

            // فقط هندسه‌ی فلت‌پترن 
            int sheetMetalOptions = 1;
            
            bool success = part.ExportToDWG2(
                exportPath,
                model.GetPathName(),
                (int)swExportToDWG_e.swExportToDWG_ExportSheetMetal,
                true,          
                align,           // دیگه نال نیست چون میخوایم اون مشکل بر عکس شدن مخور ها رو درست کنیم
                false,          
                false,           
                sheetMetalOptions,
                null
            );


            MessageBox.Show(success ? $"ذخیره شد dxf فایل\n" : " DXFخطا در ذخیره فایل.");
        }

        public void ExtractBendAngles(ModelDoc2 swModel)
        {
            if (swModel == null) return;

            Feature feat = swModel.FirstFeature();
            while (feat != null)
            {
                if (feat.GetTypeName2() == "SM3dBend")
                {
                    IOneBendFeatureData bendData = feat.GetDefinition() as IOneBendFeatureData;
                    if (bendData != null)
                    {
                        feat.Select2(false, -1);
                        bendData.AccessSelections(swModel, null);

                        double angleDeg = bendData.BendAngle * (180.0 / Math.PI);
                        double radius = bendData.BendRadius;
                        string direction = bendData.BendDown ? "Down" : "Up";

                        MessageBox.Show($"Feature: {feat.Name}\nزاویه خم: {angleDeg:F2}°\nشعاع: {radius:F3} m\nجهت: {direction}");
                    }
                }
                feat = feat.GetNextFeature();
            }
        }

        public void ShowBendLinesInfo(ModelDoc2 swModel)
        {
            if (swModel == null || swModel.GetType() != (int)swDocumentTypes_e.swDocPART)
            {
                MessageBox.Show("مدل فعال وجود ندارد یا قطعه نیست.");
                return;
            }

            PartDoc swPart = (PartDoc)swModel;
            StringBuilder resultInfo = new StringBuilder();

            // گرفتن ضخامت شیت متال


            Feature feat = swModel.FirstFeature();
            while (feat != null)
            {
                if (feat.GetTypeName2() == "SheetMetal")
                {
                    var sheetData = feat.GetDefinition() as ISheetMetalFeatureData;
                    if (sheetData != null)
                        sheetThickness = sheetData.Thickness * 1000.0; // میلی متر
                    break;
                }
                feat = feat.GetNextFeature();
            }
            resultInfo.AppendLine($"mm {sheetThickness:F2} : ضخامت شیت متال\n");

            Feature swFeat = swPart.FirstFeature();
            while (swFeat != null)
            {
                if (swFeat.GetTypeName2() == "EdgeFlange")
                {
                    EdgeFlangeFeatureData flangeData = swFeat.GetDefinition() as EdgeFlangeFeatureData;
                    if (flangeData != null)
                    {
                        flangeData.AccessSelections(swModel, null);
                        double angleDeg = flangeData.BendAngle * 180.0 / Math.PI;
                        double bendRadius = flangeData.BendRadius * 1000.0;
                        flangeData.ReleaseSelectionAccess();

                        resultInfo.AppendLine($"فیچر: {swFeat.Name}");
                        resultInfo.AppendLine($"زاویه خم: {angleDeg:F2} درجه");
                        resultInfo.AppendLine($"شعاع خم: {bendRadius:F2} میلی‌متر\n");
                    }
                }
                swFeat = swFeat.GetNextFeature();
            }

            string result = resultInfo.ToString();
            //MessageBox.Show(string.IsNullOrWhiteSpace(result) ? "هیچ اطلاعات خمی یافت نشد." : result, "اطلاعات خم‌ها و شیت متال");
        }

        public Feature FindFeatureByName(ModelDoc2 swModel, string name)
        {
            Feature feat = swModel.FirstFeature();
            while (feat != null)
            {
                if (feat.Name == name)
                    return feat;
                feat = feat.GetNextFeature();
            }
            return null;
        }

        public bool IsSheetMetal(ModelDoc2 model)
        {
            Feature feat = model.FirstFeature();
            while (feat != null)
            {
                if (feat.GetTypeName2() == "SheetMetal")
                    return true;
                feat = feat.GetNextFeature();
            }
            return false;
        }

        public void InsertSketchTextsOnFlatFace(List<SketchLabel> listLabels , ModelDoc2 model)
        {


            Feature feat = model.FirstFeature();
            while (feat != null)
            {
                if (feat.GetTypeName2().ToLower().Contains("flatpattern"))
                {
                    feat.Select2(false, -1);
                    break;
                }
                feat = feat.GetNextFeature();
            }
            model.Extension.SelectByID2("Top Plane", "PLANE", 0, 0, 0, false, 0, null, 0);

            model.SketchManager.InsertSketch(true);


            foreach (var item in listLabels)
            {
                double x = item.X / 1000.0;
                double y = item.Y / 1000.0;
                double z = 0;
                model.InsertSketchText(x, y, z, item.Label, 0, 0, 0, 100, 100);
            }


            model.SketchManager.InsertSketch(true);

            MessageBox.Show("!درج شدند Flat Pattern تمام لیبل ها‌ روی");


        }

        public void DisableMergeFacesFromFlatPattern(ModelDoc2 model)
        {
            Feature feat = model.FirstFeature();
            while (feat != null)
            {
                if (feat.GetTypeName2().ToLower().Contains("flatpattern"))
                {
                    feat.Select2(false, -1);
                    model.EditUnsuppress();
                    model.EditRebuild3();

                    if (feat.GetTypeName2() == "FlatPattern")
                    {
                        IFlatPatternFeatureData flatData = feat.GetDefinition() as IFlatPatternFeatureData;
                        if (flatData != null)
                        {
                            flatData.MergeFace = false;
                            bool result = feat.ModifyDefinition(flatData, model, null);
                            MessageBox.Show(result ? "مرج فیسز غیر فعال شد." : "خطا در غیرفعال‌سازی مرج فیسز.");
                        }
                        else
                        {
                            MessageBox.Show("یافت نشد FlatPatternFeatureData ");
                        }
                    }
                    return;
                }
                feat = feat.GetNextFeature();
            }
            MessageBox.Show("یافت نشد Flat-Pattern فیچر");
        }

        public void ExtractBendLinesFromFlatPattern(SolidWorks.Interop.sldworks.SldWorks swApp, bool promptSelection = false)
        {
            var sketchTextList = new List<SketchLabel>();
            var labels = new List<string>();
            var sb = new StringBuilder();

            ModelDoc2 swModel = swApp.IActiveDoc2;
            if (swModel == null || swModel.GetType() != (int)swDocumentTypes_e.swDocPART)
            {
                System.Windows.Forms.MessageBox.Show("!یک قطعه شیت‌متال باز کن");
                return;
            }

            // پیدا کردن فلت پترن
            Feature flatPatternFeat = FindFeatureByName(swModel, "Flat-Pattern2");
            if (flatPatternFeat == null)
            {
                System.Windows.Forms.MessageBox.Show("پیدا نشد Flat-Pattern");
                return;
            }

            // فعال کردن فلت پترن
            flatPatternFeat.SetSuppression2(
                1, // Unsuppress
                (int)swInConfigurationOpts_e.swThisConfiguration, null
            );

            Feature subFeat = flatPatternFeat.GetFirstSubFeature();
            Sketch bendLineSketch = null;
            while (subFeat != null)
            {
                if (subFeat.GetTypeName2() == "ProfileFeature" && subFeat.Name.Contains("Bend-Lines"))
                {
                    bendLineSketch = subFeat.GetSpecificFeature2() as Sketch;
                    break;
                }
                subFeat = subFeat.GetNextSubFeature();
            }

            if (bendLineSketch == null)
            {
                System.Windows.Forms.MessageBox.Show(" بندلاین پیدا نشد Sketch");
                return;
            }

            object[] segments = bendLineSketch.GetSketchSegments();
            int bendIdx = 1;
            foreach (object segObj in segments)
            {
                SketchSegment seg = segObj as SketchSegment;
                if (seg != null && seg.GetType() == (int)swSketchSegments_e.swSketchLINE)
                {
                    SketchLine line = (SketchLine)seg;
                    var ptStart = (SketchPoint)line.GetStartPoint2();
                    var ptEnd = (SketchPoint)line.GetEndPoint2();

                    double midX = ((ptStart.X + ptEnd.X) / 2.0) * 1000.0;
                    double midY = ((ptStart.Y + ptEnd.Y) / 2.0) * 1000.0;

                    var label = $"B{bendIdx}";
                    sketchTextList.Add(new SketchLabel(midX, midY, label, 0));

                    // افزودن اطلاعات به لیبل ها
                    labels.Add($"{label}: از ({ptStart.X * 1000:F2}, {ptStart.Y * 1000:F2}) تا ({ptEnd.X * 1000:F2}, {ptEnd.Y * 1000:F2})");

                    bendIdx++;
                }
            }

            _lastBendLabels = new List<string>(labels);
            // لیبل زدن روی شکل
            InsertSketchTextsOnFlatFace(sketchTextList, swModel);


            // ذخیرهٔ لیبل‌ها برای فرم اصلی
            _lastBendLabels = new List<string>(labels);
        }
        
        public void GetPieceDimensions(string dxfPath , ModelDoc2 model)
        {
            var dxf = netDxf.DxfDocument.Load(dxfPath);

            var sketchTextList = new List<SketchLabel>();

            var sb = new StringBuilder();

            // دایره‌ها
            var circles = dxf.Circles.ToList();
            List<string> labels = new List<string>();
            int hIdx = 1;

            foreach (var circle in circles)
            {
                var label = $"C{hIdx}";
                dxf.AddEntity(new netDxf.Entities.Text(label, circle.Center, 5));
                labels.Add($"{label}: سوراخ دایره‌ای ({circle.Center.X:F2}, {circle.Center.Y:F2}) - شعاع {circle.Radius:F2}");
                sb.AppendLine($"{label}: مرکز ({circle.Center.X:F2}, {circle.Center.Y:F2}) - شعاع: {circle.Radius:F2}");
                hIdx++;
            }

            // اسپلاین‌های بسته
            foreach (var pl in dxf.Polylines)
            {
                if (pl.IsClosed)
                {
                    sb.AppendLine($"Polyline بسته (احتمالاً سوراخ بیضوی/فانتزی): تعداد نقاط: {pl.Vertexes.Count}");
                    foreach (var v in pl.Vertexes)
                        sb.AppendLine($"   - ({v.Position.X:F2}, {v.Position.Y:F2})");
                }
            }
            foreach (var lw in dxf.LwPolylines)
            {
                if (lw.IsClosed)
                {
                    sb.AppendLine($"LwPolyline بسته (احتمالاً سوراخ بیضوی/فانتزی): تعداد نقاط: {lw.Vertexes.Count}");
                    foreach (var v in lw.Vertexes)
                        sb.AppendLine($"   - ({v.Position.X:F2}, {v.Position.Y:F2})");
                }
            }

            // خطوط و آرک‌

            var lines = dxf.Lines.ToList<EntityObject>();
            var arcs = dxf.Arcs.ToList<EntityObject>();
            var used = new HashSet<EntityObject>();
            int polyIndex = 1;
            int shapeIdx = 1;
            List<SketchLabel> holeList = new List<SketchLabel>();
            while (true)
            {
                EntityObject startEntity = lines.Concat(arcs).FirstOrDefault(e => !used.Contains(e));
                if (startEntity == null)
                    break;

                var contour = new List<netDxf.Vector2>();
                bool closed = false;

                var ends = GetEnds(startEntity);
                contour.Add(ends.Item1);
                contour.Add(ends.Item2);
                used.Add(startEntity);

                bool progress = true;
                while (progress && !closed)
                {
                    progress = false;
                    var last = contour.Last();

                    var availableEntities = lines.Concat(arcs).Where(e => !used.Contains(e)).ToList();

                    foreach (var ent in availableEntities)
                    {
                        var eEnds = GetEnds(ent);
                        if (AlmostEqual(eEnds.Item1, last))
                        {
                            contour.Add(eEnds.Item2);
                            used.Add(ent);
                            progress = true;
                            break;
                        }
                        else if (AlmostEqual(eEnds.Item2, last))
                        {
                            contour.Add(eEnds.Item1);
                            used.Add(ent);
                            progress = true;
                            break;
                        }
                    }
                    if (contour.Count > 2 && AlmostEqual(contour.First(), contour.Last()))
                        closed = true;
                }

                if (closed && contour.Count > 2)
                {
                    // حذف نقطه تکراری انتهایی
                    if (contour.Count > 1 && AlmostEqual(contour.First(), contour.Last()))
                        contour.RemoveAt(contour.Count - 1);

                    // انتخاب اولین نقطه به عوان معرف 
                    var repPt = contour[0];
                    var label = $"S{shapeIdx}";

                    // تو همون نقطه معرف DXF اضافه کردن متن لیبل به فایل
                    dxf.AddEntity(new netDxf.Entities.Text(label, repPt, 5));

                    //    داده میشه ListBox  اضافه کردن به لیست انتخابی کاربر این لیست پایین به
                    labels.Add($"{label}: مسیر بسته (نماینده: {repPt.X:F2},{repPt.Y:F2}) - نقاط: {contour.Count}");

                    //StringBuilder نوشتن اطلاعات نقاط مسیر در 
                    sb.AppendLine($"{label}: مسیر بسته (Line/Arc):");

                    foreach (var pt in contour)
                        sb.AppendLine($"   - ({pt.X:F2}, {pt.Y:F2})");

                    var centroid = GetPolygonCentroid(contour);
                    var shapeLabel = new SketchLabel
                    {
                        X = centroid.Item1,
                        Y = centroid.Item2,
                        Label = label,
                        Radius = 0,
                        ShapePoints = new List<netDxf.Vector2>(contour)
                    };
                    sketchTextList.Add(shapeLabel);
                    holeList.Add(shapeLabel);


                    System.Diagnostics.Debug.WriteLine($"{label}: Contour points:");
                    foreach (var pt in contour)
                        System.Diagnostics.Debug.WriteLine($"   ({pt.X}, {pt.Y})");


                    shapeIdx++;
                }


            }

            // حلقه دایره‌ها
            int circleIdx = 1;
            foreach (var circle in dxf.Circles)
            {
                var label = $"C{circleIdx}";

                var circleLabel = new SketchLabel
                {
                    X = circle.Center.X,
                    Y = circle.Center.Y,
                    Label = label,
                    Radius = circle.Radius,
                    ShapePoints = null
                };
                sketchTextList.Add(circleLabel);
                holeList.Add(circleLabel);

                circleIdx++;
            }
            

            InsertSketchTextsOnFlatFace(sketchTextList, model);
        

            string outputDxfPath = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(dxfPath),
                System.IO.Path.GetFileNameWithoutExtension(dxfPath) + "_labeled.dxf"
            );
            dxf.Save(outputDxfPath);
            // نمایش جزئیات
            //MessageBox.Show(sb.ToString(), "اطلاعات مسیرهای بسته لیبل‌گذاری شده");



            //----------------------------------------------------------------------------------------

            // گرفتن جنس ورق از کاربر
            string material = MaterialManager.GetMaterial();

            List<string> result_ = null;

            var a = calculateModule.calculate(dxfPath, model, material);

            double p = a.Item1;
            double sw = a.Item2;
            double cr = a.Item3;
            double partlength = a.Item4;
            double edgescrap = a.Item5;

            computeforcesModule.DumpHoleList("RAW holeList", holeList);          
                

            double stripLength = 2000;    // میلی‌متر
            var normalized = BuildNormalizedHoleList(holeList, sw - edgescrap);
            var newHoleList = normalized.NewList;
            /*// --- حذف بزرگ‌ترین کانتور بسته (خود قطعه) از holeList ---
            var biggest = newHoleList
                .Where(h => h.ShapePoints != null && h.ShapePoints.Count > 2)
                .OrderByDescending(h => PolyAreaAbs(h.ShapePoints))
                .FirstOrDefault();
            if (biggest != null)
            {
                holeList.Remove(biggest);
                // (اختیاری) اگر در DXF هم لیبل زده‌ای، می‌تونی متنش را هم حذف کنی
                // یا یک لاگ بگیری که چه لیبلی حذف شد.
            }
            */



            // مقدار دهی متد برنامه ریزی ایستگاه ها و صدا زدن آن
            List<string> userPlan = planstationsModule.PlanStations(newHoleList, _lastBendLabels);
            if (userPlan != null && userPlan.Count > 0)
                result_ = userPlan;


            double t_mm = sheetThickness;
            double tau = computeforcesModule.GetShearStrengthMPa(material);

            var feats = computeforcesModule.BuildFeatureItemsFromShapes(newHoleList);
            var forceByLabelN = computeforcesModule.ComputeFeatureForcesN(feats, t_mm, tau);
            
            // حالا می‌تونیم از result برای محاسبات استفاده کنیم
            var summary = computeforcesModule.ComputeStationsForcesAndCOP(feats, result_, forceByLabelN);


            // گزارش
            var sbForce = new StringBuilder();
            sbForce.AppendLine($"Material={material}, t={t_mm:F3} mm, tau≈{tau} MPa");

            // ---- Feature Forces ----
            sbForce.AppendLine("---- Feature forces (N / kN / tonf) ----");
            foreach (var f in feats)
            {
                double FN;
                forceByLabelN.TryGetValue(f.Label, out FN);
                sbForce.AppendLine($"{f.Label,-4}  P={f.Perimeter:F2} mm  F={FN:F0} N  ({FN / 1000.0:F1} kN, {FN / 9810.0:F2} tonf)");
            }
            sbForce.AppendLine();

            // ---- Station Forces ----
            sbForce.AppendLine("---- Station forces (per station) ----");
            foreach (var st in summary.Stations)
            {
                double FN = st.ForceN;
                sbForce.AppendLine(
                    $"St#{st.StationIndex:00}: F={FN / 1000.0:F1} kN ({FN / 9810.0:F2} tonf)   COP=({st.CopX:F2},{st.CopY:F2}) mm");
            }
            sbForce.AppendLine();

            // ---- Press Recommendation ----
            double peakN = 0.0;
            int peakIndex = -1;

            // پیدا کردن بیشترین نیروی ایستگاه
            for (int si = 0; si < summary.Stations.Count; si++)
            {
                if (summary.Stations[si].ForceN > peakN)
                {
                    peakN = summary.Stations[si].ForceN;
                    peakIndex = summary.Stations[si].StationIndex;
                }
            }

            // اگر داده‌ای بود
            if (peakIndex >= 0)
            {
                double sf = 1.2;  // ضریب اطمینان 

                // توصیه برای Single/Compound (بر اساس بیشترین ایستگاه)
                double reqN_single = peakN * sf;
                sbForce.AppendLine("--- Press Recommendation (Single/Compound) ---");
                sbForce.AppendLine($"Peak @ St#{peakIndex:00}: {peakN:F0} N ({peakN / 1000.0:F1} kN)");
                sbForce.AppendLine(
                    $"With SF {sf:F2}: {reqN_single:F0} N ({reqN_single / 1000.0:F1} kN, {reqN_single / 9810.0:F2} tonf)");

                // توصیه برای Progressive (جمع نیروها)
                double totalN = summary.Stations.Sum(s => s.ForceN);
                double reqN_prog = totalN * sf;
                sbForce.AppendLine();
                sbForce.AppendLine("--- Press Recommendation (Progressive) ---");
                sbForce.AppendLine($"Total (all stations): {totalN:F0} N ({totalN / 1000.0:F1} kN)");
                sbForce.AppendLine(
                    $"With SF {sf:F2}: {reqN_prog:F0} N ({reqN_prog / 1000.0:F1} kN, {reqN_prog / 9810.0:F2} tonf)");

                sbForce.AppendLine();
                sbForce.AppendLine("Choose press capacity ≥ required tonnage (depending on die type).");
            }

            System.Windows.MessageBox.Show(sbForce.ToString(), "Punch/Blank Forces & COP");


            singleoutModule.BuildBetweenWeb_ClipperLib(dxfPath, p, sw, exportFolder , edgescrap, partlength ,cr);

            singleoutModule.create_strip(swApp ,p , sw, edgescrap ,cr ,stripLength ,sheetThickness ,partlength ,result_, newHoleList);

            
            
            string filePath = @"D:\Education\Project Finaaaaaaaaaaaaal\Test\Assem1.SLDASM";
            //string filePath = @"D:\Education\Project Finaaaaaaaaaaaaal\test02\Asem02.SLDASM";

            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });

                MessageBox.Show("طراحی اجزا قالب انجام شد");
            }
            else
            {
                MessageBox.Show("خطا!");
            }
        }
      }

}
