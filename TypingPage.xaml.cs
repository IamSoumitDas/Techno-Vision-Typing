using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Techno_Vision
{
    public sealed partial class TypingPage : Page
    {
        public TypingPage()
        {
            InitializeComponent();
        }

        private void GamesGrid_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is FrameworkElement element && element.Tag?.ToString() == "keyboard-jump")
            {
                Frame?.Navigate(typeof(KeyboardJumpPage));
            }
        }
    }
}

