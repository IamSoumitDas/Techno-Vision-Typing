using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Techno_Vision
{
    /// <summary>
    /// The application window. This hosts a Frame that displays pages. Add your
    /// UI and logic to MainPage.xaml / MainPage.xaml.cs instead of here so you
    /// can use Page features such as navigation events and the Loaded lifecycle.
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);

            AppWindow.SetIcon("Assets/AppIcon.ico");

            ApplyTheme(SettingsService.Load().Theme);

            // Allow F11 anywhere in the app to toggle full screen.
            RootFrame.KeyDown += (_, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.F11)
                {
                    ToggleFullScreen();
                    e.Handled = true;
                }
            };

            // Navigate the root frame to the main page on startup.
            RootFrame.Navigate(typeof(MainPage));
        }

        public bool IsFullScreen =>
            AppWindow.Presenter.Kind == Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen;

        public void SetFullScreen(bool fullScreen)
        {
            var nextKind = fullScreen
                ? Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen
                : Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped;
            AppWindow.SetPresenter(nextKind);
        }

        public void ToggleFullScreen() => SetFullScreen(!IsFullScreen);

        public void ApplyTheme(string? theme)
        {
            if (Content is FrameworkElement root)
            {
                root.RequestedTheme = SettingsService.ToElementTheme(theme);
            }
        }

        public void SetTitleBarVisible(bool visible)
        {
            AppTitleBar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
