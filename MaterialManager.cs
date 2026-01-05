using System;
using System.Windows;
using System.Windows.Controls;

namespace DieDesignApp03.sub
{
    public static class MaterialManager
    {
        private static string _selectedMaterial;

        // متد عمومی برای گرفتن جنس ورق
        public static string GetMaterial()
        {
            if (string.IsNullOrEmpty(_selectedMaterial))
            {
                _selectedMaterial = ShowMaterialDialog();
            }
            return _selectedMaterial;
        }

        // ریست کردن انتخاب (اگر بخوای دوباره پرسیده بشه)
        public static void ResetMaterial()
        {
            _selectedMaterial = null;
        }

        // تابعی که فقط یک بار دیالوگ رو نشون میده
        private static string ShowMaterialDialog()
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

            var okBtn = new Button
            {
                Content = "تایید",
                Width = 80,
                Height = 30,
                HorizontalAlignment = HorizontalAlignment.Center
            };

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
    }
}
