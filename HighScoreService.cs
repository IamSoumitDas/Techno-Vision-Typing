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

        private static string GetFilePath()
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TechnoVision");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "highscores.json");
        }

        public static List<ScoreEntry> Load()
        {
            try
            {
                string path = GetFilePath();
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

        public static bool Save(ScoreEntry entry)
        {
            var scores = Load();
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
                File.WriteAllText(GetFilePath(), json);
            }
            catch
            {
                // Ignore disk errors gracefully.
            }

            return entry.Score > previousBest && entry.Score > 0;
        }
    }
}

