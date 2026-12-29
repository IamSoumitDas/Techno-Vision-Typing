using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Linq;

namespace Techno_Vision
{
    public sealed partial class ScoresPage : Page
    {
        private bool _showKeySlice;

        public ScoresPage()
        {
            InitializeComponent();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            LoadScores();
        }

        private void KeyHopTabButton_Click(object sender, RoutedEventArgs e)
        {
            _showKeySlice = false;
            KeyHopTabButton.IsChecked = true;
            KeySliceTabButton.IsChecked = false;
            LoadScores();
        }

        private void KeySliceTabButton_Click(object sender, RoutedEventArgs e)
        {
            _showKeySlice = true;
            KeyHopTabButton.IsChecked = false;
            KeySliceTabButton.IsChecked = true;
            LoadScores();
        }

        private void LoadScores()
        {
            string file = _showKeySlice ? "key_slice_highscores.json" : "highscores.json";
            string unit = _showKeySlice ? "sliced" : "words";
            string rateUnit = _showKeySlice ? "KPM" : "WPM";
            string gameName = _showKeySlice ? "KeySlice" : "KeyHop";

            var scores = HighScoreService.Load(file);
            if (scores.Count == 0)
            {
                EmptyText.Text = $"No scores yet. Play {gameName} to set your first record!";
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
                    DetailsText = $"{s.WordsTyped} {unit}  •  {s.Wpm} {rateUnit}  •  {s.Accuracy}% accuracy",
                    DateText = s.Date.ToLocalTime().ToString("MMM d, yyyy"),
                })
                .ToList();
        }
    }
}
