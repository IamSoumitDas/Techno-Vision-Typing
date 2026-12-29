using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Techno_Vision
{
    public sealed record ScoreEntry(
        int Score,
        int WordsTyped,
        int Accuracy,
        int Wpm,
        string Difficulty,
        DateTime Date);

    public static class HighScoreService
    {
        private const int MaxScores = 10;

        private static string GetFilePath(string fileName = "highscores.json")
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TechnoVision");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, fileName);
        }

        public static List<ScoreEntry> Load(string fileName = "highscores.json")
        {
            try
            {
                string path = GetFilePath(fileName);
                if (!File.Exists(path))
                {
                    return new List<ScoreEntry>();
                }

                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<List<ScoreEntry>>(json) ?? new List<ScoreEntry>();
            }
            catch
            {
                return new List<ScoreEntry>();
            }
        }

        public static bool Save(ScoreEntry entry, string fileName = "highscores.json")
        {
            var scores = Load(fileName);
            int previousBest = scores.Count > 0 ? scores.Max(s => s.Score) : 0;

            scores.Add(entry);
            scores = scores
                .OrderByDescending(s => s.Score)
                .ThenByDescending(s => s.Wpm)
                .Take(MaxScores)
                .ToList();

            try
            {
                string json = JsonSerializer.Serialize(scores, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(GetFilePath(fileName), json);
            }
            catch
            {
                // Ignore disk errors gracefully.
            }

            return entry.Score > previousBest && entry.Score > 0;
        }
    }
}

