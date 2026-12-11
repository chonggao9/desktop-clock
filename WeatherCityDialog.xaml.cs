using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using DesktopClock.Services;

namespace DesktopClock
{
    public partial class WeatherCityDialog : Window
    {
        public WeatherCityOption SelectedCity { get; private set; }

        public WeatherCityDialog()
        {
            InitializeComponent();
            CityListBox.ItemsSource = WeatherService.GetPresetCities();
            Loaded += delegate { SearchBox.Focus(); };
        }

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is System.Windows.Controls.Border && e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                DoSearchAsync();
            }
            else if (e.Key == Key.Escape)
            {
                DialogResult = false;
            }
        }

        private void BtnSearch_Click(object sender, RoutedEventArgs e)
        {
            DoSearchAsync();
        }

        private async void DoSearchAsync()
        {
            string query = SearchBox.Text;
            if (string.IsNullOrWhiteSpace(query))
            {
                CityListBox.ItemsSource = WeatherService.GetPresetCities();
                return;
            }

            BtnSearch.IsEnabled = false;
            BtnSearch.Content = "...";
            try
            {
                List<WeatherCityOption> results = await WeatherService.SearchCitiesAsync(query);
                CityListBox.ItemsSource = results;
                if (results.Count > 0)
                {
                    CityListBox.SelectedIndex = 0;
                }
            }
            finally
            {
                BtnSearch.IsEnabled = true;
                BtnSearch.Content = "搜索";
            }
        }

        private void CityListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ConfirmSelection();
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            ConfirmSelection();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void ConfirmSelection()
        {
            var city = CityListBox.SelectedItem as WeatherCityOption;
            if (city == null) return;
            SelectedCity = city;
            DialogResult = true;
        }
    }
}
