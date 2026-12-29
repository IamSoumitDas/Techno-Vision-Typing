using Microsoft.UI.Xaml.Controls;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Techno_Vision
{
    /// <summary>
    /// The main content page displayed inside the application window.
    /// Add your UI logic, event handlers, and data binding here.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        public MainPage()
        {
            InitializeComponent();

            // TODO: Add your initialization logic here.
        }
        private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (ContentFrame is null || ContentTitle is null)
            {
                return;
            }

            if (args.IsSettingsSelected)
            {
                ContentFrame.Content = null;
                ContentTitle.Text = "Settings";
                ContentTitle.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
                return;
            }

            if (args.SelectedItem is NavigationViewItem item)
            {
                switch (item.Tag?.ToString())
                {
                    case "typing":
                        ContentTitle.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                        ContentFrame.Navigate(typeof(TypingPage));
                        break;
                    case "scores":
                        ContentTitle.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                        ContentFrame.Navigate(typeof(ScoresPage));
                        break;
                    default:
                        ContentFrame.Content = null;
                        ContentTitle.Text = "Techno Vision";
                        ContentTitle.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
                        break;
                }
            }
        }
    }
}
