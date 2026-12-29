using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Reflection;
using Windows.ApplicationModel;

namespace Techno_Vision
{
    public sealed partial class SettingsPage : Page
    {
        private bool _isInitializing = true;

        public SettingsPage()
        {
            InitializeComponent();
            LoadCurrentSettings();
            _isInitializing = false;
        }

        private void LoadCurrentSettings()
        {
            var settings = SettingsService.Load();

            foreach (var obj in ThemeComboBox.Items)
            {
                if (obj is ComboBoxItem item && string.Equals(item.Tag?.ToString(), settings.Theme, System.StringComparison.OrdinalIgnoreCase))
                {
                    ThemeComboBox.SelectedItem = item;
                    break;
                }
            }

            if (ThemeComboBox.SelectedItem is null && ThemeComboBox.Items.Count > 0)
            {
                ThemeComboBox.SelectedIndex = 0;
            }

            if (App.MainWindow is MainWindow mainWindow)
            {
                FullScreenToggle.IsOn = mainWindow.IsFullScreen;
            }

            VersionText.Text = $"Version {GetAppVersion()}";
        }

        private static string GetAppVersion()
        {
            try
            {
                var v = Package.Current.Id.Version;
                return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
            }
            catch
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v is not null ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";
            }
        }

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            if (ThemeComboBox.SelectedItem is ComboBoxItem item && item.Tag is string theme)
            {
                var settings = SettingsService.Load() with { Theme = theme };
                SettingsService.Save(settings);

                if (App.MainWindow is MainWindow mainWindow)
                {
                    mainWindow.ApplyTheme(theme);
                }
            }
        }

        private void FullScreenToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            if (App.MainWindow is MainWindow mainWindow)
            {
                mainWindow.SetFullScreen(FullScreenToggle.IsOn);
            }
        }
    }
}

