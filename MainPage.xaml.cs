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
        public static MainPage? Current { get; private set; }

        public MainPage()
        {
            InitializeComponent();
            Current = this;

            // TODO: Add your initialization logic here.
        }

        public void SetPaneToggleVisible(bool visible)
        {
            NavView.IsPaneToggleButtonVisible = visible;
            NavView.PaneDisplayMode = visible ? NavigationViewPaneDisplayMode.Left : NavigationViewPaneDisplayMode.LeftMinimal;
            if (!visible)
            {
                NavView.IsPaneOpen = false;
            }
        }
        private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (ContentFrame is null)
            {
                return;
            }

            if (args.IsSettingsSelected)
            {
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            }

            if (args.SelectedItem is NavigationViewItem item)
            {
                switch (item.Tag?.ToString())
                {
                    case "typing":
                        ContentFrame.Navigate(typeof(TypingPage));
                        break;
                    case "scores":
                        ContentFrame.Navigate(typeof(ScoresPage));
                        break;
                }
            }
        }
    }
}
