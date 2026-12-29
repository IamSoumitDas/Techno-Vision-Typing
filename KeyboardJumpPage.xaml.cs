using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace Techno_Vision
{
    public sealed partial class KeyboardJumpPage : Page
    {
        private static readonly string[] FallbackWords =
        {
            "jump", "code", "type", "fast", "keys", "word", "play", "star",
            "blue", "wind", "fire", "rock", "tree", "moon", "cloud", "spark",
            "shift", "enter", "space", "craft", "planet", "rocket", "bridge"
        };

        private const double StepY = 95;
        private const double PlatformWidth = 160;
        private const double PlatformHeight = 42;
        private const double PlayerWidth = 42;
        private const double PlayerHeight = 44;
        private const double JumpDuration = 0.24;
        private const double JumpArcHeight = 68;
        private const int StartingLives = 3;
        private const int WordsPerLevel = 30;

        // Cached brushes
        private static readonly SolidColorBrush WhiteBrush = new(Colors.White);
        private static readonly SolidColorBrush TypedGreenBrush = new(Color.FromArgb(255, 74, 222, 128));
        private static readonly SolidColorBrush ErrorRedBrush = new(Color.FromArgb(255, 248, 113, 113));
        private static readonly SolidColorBrush TargetBorderBrush = new(Color.FromArgb(255, 56, 189, 248));
        private static readonly SolidColorBrush TargetBgBrush = new(Color.FromArgb(225, 30, 64, 175));
        private static readonly SolidColorBrush DefaultBorderBrush = new(Color.FromArgb(160, 148, 163, 184));
        private static readonly SolidColorBrush DefaultBgBrush = new(Color.FromArgb(200, 30, 41, 59));
        private static readonly SolidColorBrush StartBgBrush = new(Color.FromArgb(210, 37, 99, 235));

        private readonly Random _random = new();
        private readonly List<string> _allWords = new();
        private readonly Queue<string> _wordDeck = new();
        private readonly List<Platform> _platforms = new();
        private readonly Queue<Platform> _jumpQueue = new();

        private readonly CompositeTransform _playerTransform = new();
        private readonly TextBlock _player;

        private readonly Stopwatch _clock = new();
        private TimeSpan _lastFrameTime;
        private bool _isLoopRunning;
        private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(160) };
        private readonly DispatcherTimer _bannerTimer = new() { Interval = TimeSpan.FromSeconds(1.6) };

        private bool _initialized;
        private bool _isPlaying;
        private bool _isPaused;
        private bool _timerEnabled;
        private bool _syncingToggles;

        private int _score;
        private int _wordsTyped;
        private int _level = 1;
        private int _streak;
        private int _lives;
        private int _typedLength;
        private int _totalKeystrokes;
        private int _correctKeystrokes;
        private DateTime _startTime;

        // Optional word countdown timer
        private double _wordTimeRemaining;
        private double _wordTimeLimit = 6.0;

        // World/camera state
        private int _nextPlatformIndex;
        private int _activeTargetIndex = 1;
        private double _cameraY;
        private double _targetCameraY;

        // Player physics state (world space)
        private double _playerWorldX;
        private double _playerWorldY;
        private bool _isJumping;
        private double _jumpElapsed;
        private double _jumpStartX;
        private double _jumpStartY;
        private Platform? _jumpTarget;

        // Squash-and-stretch / tilt
        private double _playerScaleX = 1.0;
        private double _playerScaleY = 1.0;
        private double _playerRotation;
        private double _landSquashTimer;

        // Floating score popup
        private TextBlock? _popupText;
        private readonly CompositeTransform _popupTransform = new();
        private double _popupElapsed;
        private double _popupWorldX;
        private double _popupWorldY;

        public KeyboardJumpPage()
        {
            InitializeComponent();
            LoadWordList();

            _player = new TextBlock
            {
                Text = "🦘",
                FontSize = 36,
                Width = PlayerWidth,
                Height = PlayerHeight,
                TextAlignment = TextAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = _playerTransform
            };

            _flashTimer.Tick += FlashTimer_Tick;
            _bannerTimer.Tick += (_, _) =>
            {
                _bannerTimer.Stop();
                LevelUpBanner.Visibility = Visibility.Collapsed;
            };
            Unloaded += Page_Unloaded;
        }

        private void LoadWordList()
        {
            _allWords.Clear();
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Assets", "words.txt");
                if (File.Exists(path))
                {
                    var loaded = File.ReadAllLines(path)
                        .Select(w => w.Trim().ToLowerInvariant())
                        .Where(w => w.Length >= 2 && w.All(char.IsLetter))
                        .Distinct()
                        .ToList();
                    if (loaded.Count > 0)
                    {
                        _allWords.AddRange(loaded);
                        return;
                    }
                }
            }
            catch
            {
                // Fall back to built-in list.
            }

            _allWords.AddRange(FallbackWords);
        }

        private void RefillDeck()
        {
            var shuffled = _allWords.OrderBy(_ => _random.Next()).ToList();
            foreach (var word in shuffled)
            {
                _wordDeck.Enqueue(word);
            }
        }

        private string PickWord()
        {
            if (_wordDeck.Count == 0)
            {
                RefillDeck();
            }
            return _wordDeck.Dequeue();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            Focus(FocusState.Programmatic);
        }

        private void Page_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            Focus(FocusState.Programmatic);
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            StopLoop();
            _flashTimer.Stop();
            _bannerTimer.Stop();
        }

        private void StartLoop()
        {
            if (_isLoopRunning)
            {
                return;
            }
            _isLoopRunning = true;
            _clock.Restart();
            _lastFrameTime = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRendering;
        }

        private void StopLoop()
        {
            if (!_isLoopRunning)
            {
                return;
            }
            _isLoopRunning = false;
            CompositionTarget.Rendering -= OnRendering;
        }

        private void TimerToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_syncingToggles || sender is not ToggleSwitch toggle)
            {
                return;
            }

            _timerEnabled = toggle.IsOn;
            _syncingToggles = true;
            StartTimerToggle.IsOn = _timerEnabled;
            InGameTimerToggle.IsOn = _timerEnabled;
            _syncingToggles = false;

            WordTimerBar.Visibility = _timerEnabled && _isPlaying ? Visibility.Visible : Visibility.Collapsed;
            if (_timerEnabled)
            {
                ResetWordTimer();
            }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            _isPaused = true;
            SettingsOverlay.Visibility = Visibility.Visible;
        }

        private void CloseSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            SettingsOverlay.Visibility = Visibility.Collapsed;
            _isPaused = false;
            _lastFrameTime = _clock.Elapsed;
            Focus(FocusState.Programmatic);
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            StopLoop();
            _flashTimer.Stop();
            _bannerTimer.Stop();

            if (Frame?.CanGoBack == true)
            {
                Frame.GoBack();
            }
        }

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            StartOverlay.Visibility = Visibility.Collapsed;
            SettingsOverlay.Visibility = Visibility.Collapsed;
            GameOverOverlay.Visibility = Visibility.Collapsed;
            _isPaused = false;
            InitGame();
            Focus(FocusState.Programmatic);
        }

        private void GameCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_initialized && e.NewSize.Width > 0 && e.NewSize.Height > 0)
            {
                _initialized = true;
                ResetWorld();
                ApplySkyTheme(1);
                RenderScene();
            }
            else if (_initialized)
            {
                RenderScene();
            }
        }

        private void ResetWorld()
        {
            GameCanvas.Children.Clear();
            _platforms.Clear();
            _jumpQueue.Clear();
            _wordDeck.Clear();
            _popupText = null;

            _nextPlatformIndex = 0;
            _activeTargetIndex = 1;
            _cameraY = 0;
            _targetCameraY = 0;
            _isJumping = false;
            _jumpTarget = null;
            _playerScaleX = 1.0;
            _playerScaleY = 1.0;
            _playerRotation = 0;
            _landSquashTimer = 0;

            for (int i = 0; i < 7; i++)
            {
                SpawnNextPlatform();
            }

            var start = _platforms[0];
            _playerWorldX = start.OffsetX;
            _playerWorldY = start.WorldY;

            GameCanvas.Children.Add(_player);
        }

        private void InitGame()
        {
            StopLoop();
            _flashTimer.Stop();
            _bannerTimer.Stop();
            LevelUpBanner.Visibility = Visibility.Collapsed;

            ResetWorld();

            _score = 0;
            _wordsTyped = 0;
            _level = 1;
            _streak = 0;
            _lives = StartingLives;
            _typedLength = 0;
            _totalKeystrokes = 0;
            _correctKeystrokes = 0;
            _isPlaying = true;
            _startTime = DateTime.UtcNow;

            ApplySkyTheme(_level);
            WordTimerBar.Visibility = _timerEnabled ? Visibility.Visible : Visibility.Collapsed;
            ResetWordTimer();

            UpdateHud();
            UpdateTargetHighlight();
            RenderScene();

            StartLoop();
        }

        private void ResetWordTimer()
        {
            _wordTimeLimit = Math.Max(2.8, 6.0 - ((_level - 1) * 0.5));
            _wordTimeRemaining = _wordTimeLimit;
            WordTimerBar.Value = 100;
        }

        private void ApplySkyTheme(int level)
        {
            // Day -> Sunset -> Night -> Space (cycles cleanly)
            switch ((level - 1) % 4)
            {
                case 0: // Day
                    SkyTopStop.Color = Color.FromArgb(255, 56, 189, 248);
                    SkyMidStop.Color = Color.FromArgb(255, 125, 211, 252);
                    SkyBotStop.Color = Color.FromArgb(255, 186, 230, 253);
                    break;
                case 1: // Sunset
                    SkyTopStop.Color = Color.FromArgb(255, 124, 58, 237);
                    SkyMidStop.Color = Color.FromArgb(255, 249, 115, 22);
                    SkyBotStop.Color = Color.FromArgb(255, 253, 224, 71);
                    break;
                case 2: // Night
                    SkyTopStop.Color = Color.FromArgb(255, 15, 23, 42);
                    SkyMidStop.Color = Color.FromArgb(255, 30, 41, 59);
                    SkyBotStop.Color = Color.FromArgb(255, 51, 65, 85);
                    break;
                case 3: // Space
                    SkyTopStop.Color = Color.FromArgb(255, 5, 5, 20);
                    SkyMidStop.Color = Color.FromArgb(255, 24, 16, 48);
                    SkyBotStop.Color = Color.FromArgb(255, 49, 46, 129);
                    break;
            }
        }

        private void SpawnNextPlatform()
        {
            int index = _nextPlatformIndex++;
            bool isStart = index == 0;
            string word = isStart ? "START" : PickWord();
            double offsetX = isStart ? 0 : (index % 2 == 0 ? -110 : 110);
            double worldY = -index * StepY;

            var label = new TextBlock
            {
                Text = word,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 18,
                Foreground = WhiteBrush,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };

            var transform = new CompositeTransform();
            var box = new Border
            {
                Width = PlatformWidth,
                Height = PlatformHeight,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(2),
                BorderBrush = DefaultBorderBrush,
                Background = isStart ? StartBgBrush : DefaultBgBrush,
                RenderTransform = transform,
                Child = label
            };

            GameCanvas.Children.Add(box);
            _platforms.Add(new Platform(index, word, offsetX, worldY, box, label, transform));
        }

        private Platform? GetPlatformByIndex(int index)
        {
            for (int i = 0; i < _platforms.Count; i++)
            {
                if (_platforms[i].Index == index)
                {
                    return _platforms[i];
                }
            }
            return null;
        }

        private void RenderScene()
        {
            double width = GameCanvas.ActualWidth;
            double height = GameCanvas.ActualHeight;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            double centerX = width / 2.0;
            double baseScreenY = height - 85;

            foreach (var p in _platforms)
            {
                p.Transform.TranslateX = centerX + p.OffsetX - (PlatformWidth / 2.0);
                p.Transform.TranslateY = baseScreenY + (p.WorldY - _cameraY) + p.DipOffset;
            }

            _playerTransform.TranslateX = centerX + _playerWorldX - (PlayerWidth / 2.0);
            _playerTransform.TranslateY = baseScreenY + (_playerWorldY - _cameraY) - PlayerHeight;
            _playerTransform.ScaleX = _playerScaleX;
            _playerTransform.ScaleY = _playerScaleY;
            _playerTransform.Rotation = _playerRotation;

            if (_popupText is not null)
            {
                _popupTransform.TranslateX = centerX + _popupWorldX - 10;
                _popupTransform.TranslateY = baseScreenY + (_popupWorldY - _cameraY) - PlayerHeight - 16 - (_popupElapsed * 70);
            }
        }

        private void UpdateHud()
        {
            ScoreText.Text = $"Score: {_score}";
            LevelText.Text = $"Level {_level}";
            LivesText.Text = string.Concat(new string('❤', Math.Max(0, _lives)));
            StreakText.Text = _streak >= 3 ? $"🔥 x{_streak}" : string.Empty;
        }

        private void UpdateTargetHighlight()
        {
            var target = GetPlatformByIndex(_activeTargetIndex);
            if (target is null)
            {
                return;
            }

            target.Box.BorderBrush = TargetBorderBrush;
            target.Box.Background = TargetBgBrush;

            target.Label.Inlines.Clear();
            string typed = target.Word.Substring(0, _typedLength);
            string remaining = target.Word.Substring(_typedLength);

            if (typed.Length > 0)
            {
                target.Label.Inlines.Add(new Run
                {
                    Text = typed,
                    Foreground = TypedGreenBrush
                });
            }

            if (remaining.Length > 0)
            {
                target.Label.Inlines.Add(new Run
                {
                    Text = remaining,
                    Foreground = WhiteBrush
                });
            }

            TypedText.Text = _typedLength == 0
                ? $"Next word: {target.Word}"
                : $"Typing: {typed}{remaining}";
        }

        private void Page_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (!_isPlaying || _isPaused)
            {
                return;
            }

            if (e.Key >= VirtualKey.A && e.Key <= VirtualKey.Z)
            {
                char ch = (char)('a' + (e.Key - VirtualKey.A));
                HandleTypedChar(ch);
                e.Handled = true;
            }
        }

        private void HandleTypedChar(char ch)
        {
            var target = GetPlatformByIndex(_activeTargetIndex);
            if (target is null)
            {
                return;
            }

            _totalKeystrokes++;

            if (ch == target.Word[_typedLength])
            {
                _correctKeystrokes++;
                _typedLength++;

                if (_typedLength == target.Word.Length)
                {
                    CompleteCurrentWord(target);
                }
                else
                {
                    UpdateTargetHighlight();
                }
            }
            else
            {
                LoseLife(target);
            }
        }

        private void LoseLife(Platform? target)
        {
            _streak = 0;
            _lives--;
            UpdateHud();

            if (target is not null)
            {
                target.Box.BorderBrush = ErrorRedBrush;
                _flashTimer.Stop();
                _flashTimer.Start();
            }

            if (_lives <= 0)
            {
                EndGame();
            }
        }

        private void FlashTimer_Tick(object? sender, object e)
        {
            _flashTimer.Stop();
            var target = GetPlatformByIndex(_activeTargetIndex);
            if (_isPlaying && target is not null)
            {
                target.Box.BorderBrush = TargetBorderBrush;
            }
        }

        private void CompleteCurrentWord(Platform completed)
        {
            completed.Box.BorderBrush = DefaultBorderBrush;
            completed.Box.Background = DefaultBgBrush;
            completed.Label.Inlines.Clear();
            completed.Label.Text = completed.Word;

            _wordsTyped++;
            _streak++;
            int points = _streak >= 5 ? 3 : (_streak >= 3 ? 2 : 1);
            _score += points;
            _typedLength = 0;

            int newLevel = (_wordsTyped / WordsPerLevel) + 1;
            if (newLevel > _level)
            {
                _level = newLevel;
                ApplySkyTheme(_level);
                LevelUpText.Text = $"Level {_level}!";
                LevelUpBanner.Visibility = Visibility.Visible;
                _bannerTimer.Stop();
                _bannerTimer.Start();
            }

            _jumpQueue.Enqueue(completed);
            _targetCameraY = completed.WorldY;
            _activeTargetIndex++;

            SpawnNextPlatform();
            CleanupOldPlatforms();
            ResetWordTimer();

            UpdateHud();
            UpdateTargetHighlight();
            ShowScorePopup($"+{points}", completed.OffsetX, completed.WorldY);
        }

        private void CleanupOldPlatforms()
        {
            while (_platforms.Count > 10 && _platforms[0].Index < _activeTargetIndex - 4)
            {
                GameCanvas.Children.Remove(_platforms[0].Box);
                _platforms.RemoveAt(0);
            }
        }

        private void OnRendering(object? sender, object e)
        {
            TimeSpan now = _clock.Elapsed;
            double dt = Math.Clamp((now - _lastFrameTime).TotalSeconds, 0.0, 0.05);
            _lastFrameTime = now;

            if (_isPaused)
            {
                return;
            }

            // Optional countdown timer
            if (_isPlaying && _timerEnabled)
            {
                _wordTimeRemaining -= dt;
                WordTimerBar.Value = Math.Clamp((_wordTimeRemaining / _wordTimeLimit) * 100.0, 0, 100);
                if (_wordTimeRemaining <= 0)
                {
                    LoseLife(GetPlatformByIndex(_activeTargetIndex));
                    if (_isPlaying)
                    {
                        ResetWordTimer();
                    }
                }
            }

            if (!_isJumping && _jumpQueue.Count > 0)
            {
                _jumpTarget = _jumpQueue.Dequeue();
                _isJumping = true;
                _jumpElapsed = 0;
                _jumpStartX = _playerWorldX;
                _jumpStartY = _playerWorldY;
            }

            if (_isJumping && _jumpTarget is not null)
            {
                double speed = _jumpQueue.Count > 0 ? 1.55 : 1.0;
                _jumpElapsed += dt * speed;

                double t = Math.Clamp(_jumpElapsed / JumpDuration, 0.0, 1.0);
                double arc = Math.Sin(t * Math.PI) * JumpArcHeight;

                _playerWorldX = _jumpStartX + ((_jumpTarget.OffsetX - _jumpStartX) * t);
                _playerWorldY = _jumpStartY + ((_jumpTarget.WorldY - _jumpStartY) * t) - arc;

                double dir = Math.Sign(_jumpTarget.OffsetX - _jumpStartX);
                _playerScaleX = 0.86;
                _playerScaleY = 1.18;
                _playerRotation = dir * 10.0 * Math.Sin(t * Math.PI);

                if (t >= 1.0)
                {
                    _playerWorldX = _jumpTarget.OffsetX;
                    _playerWorldY = _jumpTarget.WorldY;
                    _jumpTarget.DipOffset = 7.0;
                    _landSquashTimer = 0.14;
                    _playerRotation = 0;
                    _isJumping = false;
                    _jumpTarget = null;
                }
            }
            else if (_landSquashTimer > 0)
            {
                _landSquashTimer = Math.Max(0, _landSquashTimer - dt);
                double s = _landSquashTimer / 0.14;
                _playerScaleX = 1.0 + (0.24 * s);
                _playerScaleY = 1.0 - (0.22 * s);
            }
            else
            {
                _playerScaleX = 1.0;
                _playerScaleY = 1.0;
                _playerRotation = 0;
            }

            double camLerp = 1.0 - Math.Exp(-7.5 * dt);
            _cameraY += (_targetCameraY - _cameraY) * camLerp;

            double dipLerp = 1.0 - Math.Exp(-14.0 * dt);
            foreach (var p in _platforms)
            {
                if (p.DipOffset > 0.05)
                {
                    p.DipOffset *= (1.0 - dipLerp);
                }
                else
                {
                    p.DipOffset = 0;
                }
            }

            if (_popupText is not null)
            {
                _popupElapsed += dt;
                if (_popupElapsed >= 0.7)
                {
                    GameCanvas.Children.Remove(_popupText);
                    _popupText = null;
                }
                else
                {
                    _popupText.Opacity = 1.0 - (_popupElapsed / 0.7);
                }
            }

            RenderScene();
        }

        private void ShowScorePopup(string text, double worldX, double worldY)
        {
            if (_popupText is not null)
            {
                GameCanvas.Children.Remove(_popupText);
            }

            _popupText = new TextBlock
            {
                Text = text,
                FontSize = 20,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = TypedGreenBrush,
                RenderTransform = _popupTransform
            };

            _popupWorldX = worldX;
            _popupWorldY = worldY;
            _popupElapsed = 0;
            GameCanvas.Children.Add(_popupText);
        }

        private void EndGame()
        {
            _isPlaying = false;
            WordTimerBar.Visibility = Visibility.Collapsed;

            double minutes = Math.Max((DateTime.UtcNow - _startTime).TotalMinutes, 1.0 / 60.0);
            int wpm = (int)Math.Round((_correctKeystrokes / 5.0) / minutes);
            int accuracy = _totalKeystrokes > 0
                ? (int)Math.Round((_correctKeystrokes * 100.0) / _totalKeystrokes)
                : 100;

            bool isNewRecord = HighScoreService.Save(new ScoreEntry(
                _score,
                _wordsTyped,
                accuracy,
                wpm,
                $"Level {_level}",
                DateTime.UtcNow));

            FinalScoreText.Text = _score.ToString();
            FinalWordsText.Text = _wordsTyped.ToString();
            FinalWpmText.Text = wpm.ToString();
            FinalAccuracyText.Text = $"{accuracy}%";
            NewRecordBadge.Visibility = isNewRecord ? Visibility.Visible : Visibility.Collapsed;
            GameOverOverlay.Visibility = Visibility.Visible;
            TypedText.Text = "Press Play Again to beat your score!";
        }

        private sealed class Platform
        {
            public Platform(int index, string word, double offsetX, double worldY, Border box, TextBlock label, CompositeTransform transform)
            {
                Index = index;
                Word = word;
                OffsetX = offsetX;
                WorldY = worldY;
                Box = box;
                Label = label;
                Transform = transform;
            }

            public int Index { get; }
            public string Word { get; }
            public double OffsetX { get; }
            public double WorldY { get; }
            public double DipOffset { get; set; }
            public Border Box { get; }
            public TextBlock Label { get; }
            public CompositeTransform Transform { get; }
        }
    }
}
