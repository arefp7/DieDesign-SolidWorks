using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static DieDesignApp03.MainWindow;

namespace DieDesignApp03.sub
{
    public class ComputeForces
    {
        private readonly SolidWorks.Interop.sldworks.SldWorks swApp;

        // ===== Bend planning state =====
        private List<string> _lastBendLabels = new List<string>();
        private List<List<string>> _lastBendPlan = new List<List<string>>();
        // ——— Helper: Median ———
        public double Median(List<double> data)
        {
            var arr = data.OrderBy(v => v).ToArray();
            int n = arr.Length;
            if (n == 0) return 0;
            if (n % 2 == 1) return arr[n / 2];
            return 0.5 * (arr[n / 2 - 1] + arr[n / 2]);
        }

        public void DumpHoleList(string title, List<SketchLabel> list)
        {
            Debug.WriteLine($"================= {title} (count={list?.Count ?? 0}) =================");
            if (list == null || list.Count == 0) return;

            int idx = 0;
            foreach (var h in list)
            {
                if (h.ShapePoints != null && h.ShapePoints.Count > 0)
                {
                    double minX = h.ShapePoints.Min(p => p.X);
                    double maxX = h.ShapePoints.Max(p => p.X);
                    double minY = h.ShapePoints.Min(p => p.Y);
                    double maxY = h.ShapePoints.Max(p => p.Y);
                    Debug.WriteLine($"{idx:000}  {h.Label,-6} SHAPE  C=({h.X:F3},{h.Y:F3})  N={h.ShapePoints.Count}  X=[{minX:F3},{maxX:F3}]  Y=[{minY:F3},{maxY:F3}]");
                }
                else
                {
                    double leftX = (h.Radius > 0) ? h.X - h.Radius : h.X;
                    double rightX = (h.Radius > 0) ? h.X + h.Radius : h.X;
                    double lowY = (h.Radius > 0) ? h.Y - h.Radius : h.Y;
                    double highY = (h.Radius > 0) ? h.Y + h.Radius : h.Y;
                    Debug.WriteLine($"{idx:000}  {h.Label,-6} CIRCLE C=({h.X:F3},{h.Y:F3})  R={h.Radius:F3}  X=[{leftX:F3},{rightX:F3}]  Y=[{lowY:F3},{highY:F3}]");
                }
                idx++;
            }

            // خلاصه بازه Y کل لیست
            double listMinY = list.Min(h => (h.ShapePoints != null && h.ShapePoints.Count > 0) ? h.ShapePoints.Min(p => p.Y) : (h.Radius > 0 ? h.Y - h.Radius : h.Y));
            double listMaxY = list.Max(h => (h.ShapePoints != null && h.ShapePoints.Count > 0) ? h.ShapePoints.Max(p => p.Y) : (h.Radius > 0 ? h.Y + h.Radius : h.Y));
            double centerY = (listMinY + listMaxY) / 2.0;
            Debug.WriteLine($"Y-span: [{listMinY:F3}, {listMaxY:F3}]  center={centerY:F3}  height={listMaxY - listMinY:F3}");
        }

        // --- مقاومت برشی تقریبی (MPa = N/mm^2)
        public double GetShearStrengthMPa(string material)
        {
            switch (material?.ToLower())
            {
                case "steel": return 300; // نمونه‌ی معمول ST37/low carbon
                case "stainlesssteel": return 450;
                case "aluminum": return 180;
                case "brass": return 200;
                case "copper": return 210;
                case "galvanized": return 300; // مشابه steel
                default: return 300;
            }
        }

        // --- محاسبه نیرو برای هر لیبل: F = Perimeter * t(mm) * tau(MPa)
        public Dictionary<string, double> ComputeFeatureForcesN(List<FeatureItem> feats, double t_mm, double tau_MPa)
        {
            var dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in feats)
            {
                double F = f.Perimeter * t_mm * tau_MPa; // نتیجۀ N چون MPa=N/mm^2 × mm × mm
                dict[f.Label] = F;
            }
            return dict;
        }

        // --- محاسبۀ نیرو تجمعی و COP برای هر ایستگاه
        // --- محاسبۀ نیرو و COP برای هر ایستگاه به‌صورت غیرتجمعی ---
        public class StationsSummary
        {
            public List<StationResult> Stations { get; set; } = new List<StationResult>();

            // بیشترین ایستگاه (برای قالب تک‌مرحله‌ای یا سناریوی worst-case تک ایستگاه)
            public double MaxStationForceN => (Stations.Count == 0) ? 0.0 : Stations.Max(s => s.ForceN);

            // مجموع همهٔ ایستگاه‌ها (برای progressive die)
            public double TotalForceN => (Stations.Count == 0) ? 0.0 : Stations.Sum(s => s.ForceN);

            // پیشنهاد ظرفیت پرس: حالت progressive
            public double SuggestedPressTonnage(double safetyFactor = 1.1)
            {
                // تبدیل N → تن (kgf / 1000 / 9.81)
                double forceWithFactor = TotalForceN * safetyFactor;
                return forceWithFactor / 1000.0 / 9.81;
            }
        }

        public StationsSummary ComputeStationsForcesAndCOP(
            List<FeatureItem> feats,
            List<string> resultOrder,
            Dictionary<string, double> forceByLabelN
        )
        {
            feats = feats ?? new List<FeatureItem>();
            forceByLabelN = forceByLabelN ?? new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            var map = feats.ToDictionary(ff => ff.Label ?? string.Empty, ff => ff, StringComparer.OrdinalIgnoreCase);
            var summary = new StationsSummary();

            int stationCount =
                (resultOrder != null && resultOrder.Count > 0) ? resultOrder.Count :
                (_lastBendPlan != null && _lastBendPlan.Count > 0) ? _lastBendPlan.Count : 1;

            for (int i = 0; i < stationCount; i++)
            {
                IEnumerable<string> labels = new string [0];
                if (resultOrder != null && i < resultOrder.Count)
                {
                    labels = ParseLabels(resultOrder[i]);
                }
                else if (_lastBendPlan != null && i < _lastBendPlan.Count)
                {
                    var tmp = new List<string>();
                    foreach (var s in _lastBendPlan[i] ?? new List<string>())
                        foreach (var lab in ParseLabels(s)) tmp.Add(lab);
                    labels = tmp;
                }

                double sumF = 0.0, sumFx = 0.0, sumFy = 0.0;
                var seenLocal = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var lab in labels)
                {
                    if (string.IsNullOrWhiteSpace(lab)) continue;
                    if (!seenLocal.Add(lab)) continue;

                    double Fi = 0.0;
                    forceByLabelN.TryGetValue(lab, out Fi);
                    sumF += Fi;

                    FeatureItem fItem;
                    if (Fi != 0.0 && map.TryGetValue(lab, out fItem) && fItem != null)
                    {
                        sumFx += Fi * fItem.X;
                        sumFy += Fi * fItem.Y;
                    }
                }


                summary.Stations.Add(new StationResult
                {
                    StationIndex = i + 1,
                    ForceN = sumF,
                    CopX = (sumF > 0) ? (sumFx / sumF) : 0.0,
                    CopY = (sumF > 0) ? (sumFy / sumF) : 0.0
                });
            }

            return summary;
        }



        public string ShowMaterialDialog()
        {
            var win = new Window
            {
                Title = "انتخاب جنس ورق",
                Width = 300,
                Height = 160,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };

            var stack = new StackPanel { Margin = new Thickness(10) };

            var materialCombo = new ComboBox { Width = 200, Margin = new Thickness(0, 0, 0, 10) };
            materialCombo.Items.Add("Steel");
            materialCombo.Items.Add("StainlessSteel");
            materialCombo.Items.Add("Aluminum");
            materialCombo.Items.Add("Brass");
            materialCombo.Items.Add("Copper");
            materialCombo.Items.Add("Galvanized");
            materialCombo.SelectedIndex = 0;

            var okBtn = new Button { Content = "تایید", Width = 80, Height = 30, HorizontalAlignment = HorizontalAlignment.Center };

            stack.Children.Add(new TextBlock { Text = "جنس ورق:", FontWeight = FontWeights.Bold });
            stack.Children.Add(materialCombo);
            stack.Children.Add(okBtn);

            win.Content = stack;

            string selectedMaterial = null;
            okBtn.Click += (s, e) =>
            {
                selectedMaterial = materialCombo.SelectedItem.ToString();
                win.DialogResult = true;
                win.Close();
            };

            win.ShowDialog();

            return selectedMaterial;
        }
        public IEnumerable<string> ParseLabels(string entry)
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

        // ساخت FeatureItem از داده‌های DXF/اسکچ شما (برای سوراخ دایره‌ای)
        public List<FeatureItem> BuildFeatureItemsFromCircles(
            List<DieDesignApp03.MainWindow.SketchLabel> circles)
        {
            var list = new List<FeatureItem>();
            if (circles == null) return list;

            for (int i = 0; i < circles.Count; i++)
            {
                var c = circles[i];
                if (c.Radius <= 0) continue;
                var fi = new FeatureItem();
                fi.Label = string.IsNullOrEmpty(c.Label) ? ("H" + (i + 1)) : c.Label;
                fi.X = c.X;
                fi.Y = c.Y;
                fi.Perimeter = 2.0 * Math.PI * c.Radius;
                list.Add(fi);
            }
            return list;
        }

        public static double ComputePressTonnage(
            string material,
            double sheetThicknessMm,
            double perimeterMm,   // مجموع طول برش (مجموع طول پانچ/قیچی) 
            double clearanceFactor = 1.1   // ضریب اطمینان (۱۰٪ اضافه)
        )
        {   ComputeForces cf = new ComputeForces();

            string mat = string.IsNullOrWhiteSpace(material) ? "Steel" : material;

            double tau = cf.GetShearStrengthMPa(mat);
            
            // نیرو بر حسب نیوتن
            // فرمول ساده: F = τ * t * L
            double forceN = tau * 1e6 * (sheetThicknessMm / 1000.0) * (perimeterMm / 1000.0);

            // ضریب اطمینان
            forceN *= clearanceFactor;

            // برگرداندن به تن
            double tonnage = forceN / 1000.0 / 9.81;

            return tonnage;
        }
        // --- Helper: polygon perimeter & area (shoelace) ---
        private static double PolygonPerimeterMm(IReadOnlyList<netDxf.Vector2> pts)
        {
            if (pts == null || pts.Count < 2) return 0.0;
            double L = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % pts.Count];
                double dx = q.X - p.X;
                double dy = q.Y - p.Y;
                L += Math.Sqrt(dx * dx + dy * dy);
            }
            return L; // mm
        }

        private static double PolygonAreaAbsMm2(IReadOnlyList<netDxf.Vector2> pts)
        {
            if (pts == null || pts.Count < 3) return 0.0;
            double A2 = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % pts.Count];
                A2 += (p.X * q.Y - q.X * p.Y);
            }
            return Math.Abs(0.5 * A2); // mm^2
        }

        // --- NEW: سازندهٔ جامع FeatureItems برای دایره و چندضلعی ---
        public List<FeatureItem> BuildFeatureItemsFromShapes(List<SketchLabel> items)
        {
            var list = new List<FeatureItem>();
            if (items == null) return list;

            for (int i = 0; i < items.Count; i++)
            {
                var s = items[i];
                // اگر دایره است
                if (s.Radius > 0 && (s.ShapePoints == null || s.ShapePoints.Count == 0))
                {
                    list.Add(new FeatureItem
                    {
                        Label = string.IsNullOrEmpty(s.Label) ? ("H" + (i + 1)) : s.Label,
                        X = s.X,
                        Y = s.Y,
                        IsCircle = true,
                        Radius = s.Radius,
                        ShapePoints = null,
                        Perimeter = 2.0 * Math.PI * s.Radius,
                        Area = Math.PI * s.Radius * s.Radius
                    });
                    continue;
                }

                // اگر شکل بستهٔ چندضلعی داریم
                if (s.ShapePoints != null && s.ShapePoints.Count >= 2)
                {
                    // اطمینان از بسته بودن مسیر (در صورت نیاز، آخر را به اول وصل می‌کنیم؛
                    // الگوریتم محیط/مساحت ما خودش مودولو می‌زند، پس نیاز به افزودن نقطهٔ تکراری نیست)
                    double perim = PolygonPerimeterMm(s.ShapePoints);
                    double area = PolygonAreaAbsMm2(s.ShapePoints);

                    // مرکز (centroid) برای نمایش/محور نیرو – اگر X,Y در SketchLabel از قبل هست همان را حفظ می‌کنیم
                    // (در صورت تمایل می‌توان centroid دقیق چندضلعی را محاسبه و اینجا جایگزین کرد)

                    list.Add(new FeatureItem
                    {
                        Label = string.IsNullOrEmpty(s.Label) ? ("H" + (i + 1)) : s.Label,
                        X = s.X,
                        Y = s.Y,
                        IsCircle = false,
                        Radius = 0,
                        ShapePoints = s.ShapePoints,
                        Perimeter = perim,
                        Area = area
                    });
                    continue;
                }

                // fallback: نقطه بدون شعاع (محیط صفر)
                list.Add(new FeatureItem
                {
                    Label = string.IsNullOrEmpty(s.Label) ? ("H" + (i + 1)) : s.Label,
                    X = s.X,
                    Y = s.Y,
                    IsCircle = false,
                    Radius = 0,
                    ShapePoints = null,
                    Perimeter = 0.0,
                    Area = 0.0
                });
            }

            return list;
        }

    }
}
