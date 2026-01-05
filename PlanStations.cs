using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using static DieDesignApp03.MainWindow;

namespace DieDesignApp03.sub
{
    class PlanStationsModule
    {
        // ===== Bend planning state =====
        public List<string> _lastBendLabels = new List<string>();
        public List<List<string>> _lastBendPlan = new List<List<string>>();
        public List<string> PlanStations(List<SketchLabel> holes, List<string> bendLabels = null)
        {
            var allLabels = holes?.Select(h => h.Label)
                                  .Where(s => !string.IsNullOrWhiteSpace(s))
                                  .Distinct(StringComparer.OrdinalIgnoreCase)
                                  .OrderBy(s => s)
                                  .ToList()
                          ?? new List<string>();

            // لیست پویا برای خم‌ها
            var bendAll = (bendLabels ?? new List<string>()).ToList();

            var win = new System.Windows.Window
            {
                Title = "برنامه‌ریزی ایستگاه‌ها (سوراخ‌زنی + خم)",
                Width = 620,
                Height = 560,
                WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen
            };

            var grid = new System.Windows.Controls.Grid();
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(30) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(40) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(40) });

            var header = new System.Windows.Controls.TextBlock
            {
                Text = "آیتم‌ها را از لیست‌ها انتخاب کن و «➕ افزودن ایستگاه» را بزن.",
                Margin = new Thickness(6, 4, 6, 4),
                FontWeight = FontWeights.Bold
            };
            System.Windows.Controls.Grid.SetRow(header, 0);
            grid.Children.Add(header);

            // لیست سوراخ‌ها
            var holeList = new System.Windows.Controls.ListBox
            {
                SelectionMode = System.Windows.Controls.SelectionMode.Multiple,
                ItemsSource = allLabels
            };

            // لیست خم‌ها (با bendAll)
            var bendList = new System.Windows.Controls.ListBox
            {
                SelectionMode = System.Windows.Controls.SelectionMode.Multiple,
                ItemsSource = bendAll
            };

            // قرار دادن دو لیست کنار هم
            var availablePanel = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            var col1 = new System.Windows.Controls.StackPanel { Width = 260 };
            col1.Children.Add(new System.Windows.Controls.TextBlock { Text = "سوراخ‌ها (Pierce)", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            col1.Children.Add(holeList);
            var col2 = new System.Windows.Controls.StackPanel { Width = 260, Margin = new Thickness(8, 0, 0, 0) };
            col2.Children.Add(new System.Windows.Controls.TextBlock { Text = "خم‌ها (Bend)", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            col2.Children.Add(bendList);
            availablePanel.Children.Add(col1);
            availablePanel.Children.Add(col2);
            System.Windows.Controls.Grid.SetRow(availablePanel, 1);
            grid.Children.Add(availablePanel);

            // دکمه‌ها
            var btnPanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 6)
            };
            var btnAdd = new System.Windows.Controls.Button { Content = "➕افزودن ایستگاه", Margin = new Thickness(6, 0, 6, 0), MinWidth = 150 };
            var btnRemove = new System.Windows.Controls.Button { Content = " حذف آخرین مورد", Margin = new Thickness(6, 0, 6, 0), MinWidth = 120 };
            var btnClear = new System.Windows.Controls.Button { Content = "پاک‌سازی", Margin = new Thickness(6, 0, 6, 0), MinWidth = 100 };
            btnPanel.Children.Add(btnAdd);
            btnPanel.Children.Add(btnRemove);
            btnPanel.Children.Add(btnClear);
            System.Windows.Controls.Grid.SetRow(btnPanel, 2);
            grid.Children.Add(btnPanel);

            var planned = new System.Windows.Controls.ListBox { SelectionMode = System.Windows.Controls.SelectionMode.Single };
            System.Windows.Controls.Grid.SetRow(planned, 3);
            grid.Children.Add(planned);

            var bottomPanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            var btnDone = new System.Windows.Controls.Button { Content = "تأیید ✅", Margin = new Thickness(6, 0, 6, 0), MinWidth = 90 };
            var btnCancel = new System.Windows.Controls.Button { Content = "انصراف", Margin = new Thickness(6, 0, 6, 0), MinWidth = 90 };
            bottomPanel.Children.Add(btnDone);
            bottomPanel.Children.Add(btnCancel);
            System.Windows.Controls.Grid.SetRow(bottomPanel, 4);
            grid.Children.Add(bottomPanel);

            win.Content = grid;

            // خروجی سوراخ‌ها 
            var plan = new System.Collections.ObjectModel.ObservableCollection<string>();
            var planDisplay = new System.Collections.ObjectModel.ObservableCollection<string>();
            planned.ItemsSource = planDisplay;

            btnAdd.Click += (s, e) =>
            {
                var selH = holeList.SelectedItems.Cast<string>().Select(x => x.Trim())
                            .Where(x => !string.IsNullOrEmpty(x))
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

                var selB = bendList.SelectedItems.Cast<string>().Select(x => x.Trim())
                            .Where(x => !string.IsNullOrEmpty(x))
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

                if (selH.Count == 0 && selB.Count == 0) return;

                // فقط سوراخ‌ها به plan (واقعی) اضافه می‌شوند
                if (selH.Count > 0)
                {
                    string holeEntry = string.Join(",", selH);
                    plan.Add(holeEntry);
                }

                // سوراخ‌ها + خم‌ها فقط برای نمایش
                string entryDisplay = "";
                if (selH.Count > 0) entryDisplay += "Pierce: " + string.Join(",", selH);
                if (selB.Count > 0) entryDisplay += (entryDisplay == "" ? "" : "  |  ") + "Bend: " + string.Join(",", selB);

                planDisplay.Add(entryDisplay);

                // حذف سوراخ‌های انتخاب‌شده از لیست
                foreach (var lbl in selH.ToList())
                    allLabels.Remove(lbl);
                holeList.ItemsSource = null;
                allLabels = allLabels.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                holeList.ItemsSource = allLabels;
                holeList.SelectedItems.Clear();

                // حذف خم‌های انتخاب‌شده از bendAll
                foreach (var b in selB.ToList())
                    bendAll.Remove(b);
                bendList.ItemsSource = null;
                bendList.ItemsSource = bendAll;
                bendList.SelectedItems.Clear();
            };

            btnRemove.Click += (s, e) =>
            {
                if (planDisplay.Count == 0) return;

                var lastDisplay = planDisplay[planDisplay.Count - 1];

                // فقط سوراخ‌ها از plan کم می‌شن
                if (lastDisplay.Contains("Pierce:"))
                {
                    var holePart = lastDisplay.Split('|')[0].Replace("Pierce:", "").Trim();
                    var holeLabels = holePart.Split(new[] { ',', '،' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();

                    if (holeLabels.Count > 0)
                    {
                        plan.RemoveAt(plan.Count - 1); // فقط سوراخ‌ها در plan ذخیره شده بودن
                        foreach (var lbl in holeLabels)
                            if (!allLabels.Contains(lbl)) allLabels.Add(lbl);

                        holeList.ItemsSource = null;
                        allLabels = allLabels.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                        holeList.ItemsSource = allLabels;
                    }
                }

                // خم‌ها از نمایش برمی‌گردن به bendAll
                if (lastDisplay.Contains("Bend:"))
                {
                    var bendPart = lastDisplay.Split('|').Last().Replace("Bend:", "").Trim();
                    var bendsInLast = bendPart.Split(new[] { ',', '،' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();

                    foreach (var b in bendsInLast)
                        if (!bendAll.Contains(b)) bendAll.Add(b);

                    bendAll = bendAll.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                    bendList.ItemsSource = null;
                    bendList.ItemsSource = bendAll;
                }

                planDisplay.RemoveAt(planDisplay.Count - 1);
            };

            btnClear.Click += (s, e) =>
            {
                // بازگرداندن همه سوراخ‌ها
                foreach (var entry in plan.ToList())
                    foreach (var lbl in (entry ?? "").Split(new[] { ',', '،' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
                        if (!allLabels.Contains(lbl)) allLabels.Add(lbl);
                plan.Clear();
                holeList.ItemsSource = null;
                allLabels = allLabels.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                holeList.ItemsSource = allLabels;

                // بازگرداندن همه خم‌ها
                bendAll = (bendLabels ?? new List<string>()).ToList();
                bendList.ItemsSource = bendAll;

                planDisplay.Clear();
            };

            List<string> result = null;
            btnDone.Click += (s, e) => { result = plan.ToList(); win.Close(); };
            btnCancel.Click += (s, e) => { result = null; win.Close(); };

            win.ShowDialog();
            return result ?? new List<string>();
        }

    }
}
