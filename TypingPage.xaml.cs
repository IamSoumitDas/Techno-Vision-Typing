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
            if (e.ClickedItem is FrameworkElement element)
            {
                switch (element.Tag?.ToString())
                {
                    case "key-hop":
                        Frame?.Navigate(typeof(KeyHopPage));
                        break;
                    case "key-slice":
                        Frame?.Navigate(typeof(KeySlicePage));
                        break;
                }
            }
        }
    }
}

