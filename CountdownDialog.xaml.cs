using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopClock.Models;

namespace DesktopClock
{
    public partial class CountdownDialog : Window
    {
        private readonly ObservableCollection<CountdownTarget> _items = new ObservableCollection<CountdownTarget>();

        public CountdownDialog(List<CountdownTarget> targets)
        {
            InitializeComponent();
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    _items.Add(targets[i]);
                }
            }
            TargetsListBox.ItemsSource = _items;
            TitleBox.Text = "下班";
            SpecBox.Text = "18:00";
        }

        public List<CountdownTarget> GetUpdatedTargets()
        {
            return new List<CountdownTarget>(_items);
        }

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is Border && e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            string title = (TitleBox.Text ?? "").Trim();
            string spec = (SpecBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(spec)) return;

            DateTime dt;
            bool isDaily = false;
            if (DateTime.TryParseExact(spec, new[] { "HH:mm", "H:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                isDaily = true;
                spec = dt.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            else if (DateTime.TryParseExact(spec, new[] { "yyyy-MM-dd", "yyyy/M/d" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                isDaily = false;
                spec = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            else
            {
                MessageBox.Show("时间格式支持 HH:mm（如 18:00）或 yyyy-MM-dd（如 2027-02-06）", "格式提示");
                return;
            }

            _items.Add(new CountdownTarget
            {
                Title = title,
                TargetSpec = spec,
                IsDailyTime = isDaily,
                Enabled = true
            });
            TitleBox.Text = "";
            SpecBox.Text = "";
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            if (btn == null) return;
            var item = btn.Tag as CountdownTarget;
            if (item != null)
            {
                _items.Remove(item);
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}
