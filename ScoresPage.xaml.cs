using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Linq;

namespace Techno_Vision
{
    public sealed partial class ScoresPage : Page
    {
        public ScoresPage()
        {
            InitializeComponent();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            var scores = HighScoreService.Load();
            if (scores.Count == 0)
            {
                EmptyText.Visibility = Visibility.Visible;
                ScoresList.Visibility = Visibility.Collapsed;
                return;
            }

            EmptyText.Visibility = Visibility.Collapsed;
            ScoresList.Visibility = Visibility.Visible;
            ScoresList.ItemsSource = scores
                .Select((s, index) => new
                {
                    RankText = $"#{index + 1}",
                    ScoreText = $"{s.Score} pts  •  {s.Difficulty}",
                    DetailsText = $"{s.WordsTyped} words  •  {s.Wpm} WPM  •  {s.Accuracy}% accuracy",
                    DateText = s.Date.ToLocalTime().ToString("MMM d, yyyy"),
                })
                .ToList();
        }
    }
}

