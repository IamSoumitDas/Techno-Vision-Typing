using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace Techno_Vision
{
    public sealed partial class KeySlicePage : Page
    {
        private const string HighScoreFile = "key_slice_highscores.json";
        private const int StartingLives = 3;
        private const int FruitsPerWave = 15;
        private const int MaxActiveParticles = 8;
        private const int ParallaxItemCount = 6;
        private const double LeftHudSafeMargin = 225;
        private const double RightSafeMargin = 90;
        private const double ComboWindowSeconds = 0.95;
        private const double TargetWidth = 136;
        private const double TargetHeight = 162;
        private const double BombTelegraphDuration = 0.30;

        private enum TargetKind { Fruit, Golden, Freeze, Heart, Bomb }

        private static readonly (string Emoji, Color Splash)[] FruitCatalog =
        {
            ("🍉", Color.FromArgb(255, 239, 68, 68)),
            ("🍊", Color.FromArgb(255, 249, 115, 22)),
            ("🍎", Color.FromArgb(255, 220, 38, 38)),
            ("🍓", Color.FromArgb(255, 244, 63, 94)),
            ("🍍", Color.FromArgb(255, 250, 204, 21)),
            ("🥝", Color.FromArgb(255, 132, 204, 22)),
            ("🍇", Color.FromArgb(255, 168, 85, 247))
        };

        private static readonly SolidColorBrush WhiteBrush = new(Colors.White);
        private static readonly SolidColorBrush AmberBrush = new(Color.FromArgb(255, 251, 191, 36));
        private static readonly SolidColorBrush BombBgBrush = new(Color.FromArgb(235, 28, 25, 23));
        private static readonly SolidColorBrush BombBorderBrush = new(Color.FromArgb(255, 239, 68, 68));
        private static readonly SolidColorBrush BadgeBgBrush = new(Color.FromArgb(230, 15, 23, 42));
        private static readonly SolidColorBrush GoldenBorderBrush = new(Color.FromArgb(255, 250, 204, 21));
        private static readonly SolidColorBrush FreezeBorderBrush = new(Color.FromArgb(255, 56, 189, 248));
        private static readonly SolidColorBrush HeartBorderBrush = new(Color.FromArgb(255, 244, 63, 94));
        private static readonly SolidColorBrush SlashBrush = new(Color.FromArgb(230, 255, 255, 255));

        private readonly Random _random = new();
        private readonly List<SliceTarget> _targets = new();
        private readonly List<PendingBomb> _pendingBombs = new();
        private readonly List<SlicedHalf> _halves = new();
        private readonly List<Particle> _particles = new();
        private readonly List<SlashEffect> _slashes = new();
        private readonly List<ImpactRing> _rings = new();
        private readonly List<FloatingPopup> _popups = new();
        private readonly List<ParallaxItem> _parallaxItems = new();
        private bool _slashFlip;

        private readonly Stopwatch _clock = new();
        private TimeSpan _lastFrameTime;
        private bool _isLoopRunning;

        private bool _initialized;
        private bool _isPlaying;
        private bool _isPaused;
        private bool _isGameOver;
        private bool _isSettingsInitializing = true;

        private string _keySetTag = "all";
        private string _difficultyTag = "medium";

        private int _score;
        private int _bestScore;
        private int _lives;
        private int _wave = 1;
        private int _slicedCount;
        private int _waveSliced;
        private int _combo;
        private int _bestCombo;
        private int _totalKeystrokes;
        private int _correctKeystrokes;
        private double _lastSliceTime = -10;
        private double _elapsedTime;
        private double _spawnTimer;
        private double _freezeTimer;
        private double _damageFlashOpacity;
        private double _shakeTimer;
        private double _shakeIntensity;
        private double _hitstopTimer;
        private double _levelUpBannerTimer;

        private DateTime _startTime;

        public KeySlicePage()
        {
            InitializeComponent();
            KeySetComboBox.SelectedIndex = 0;
            DifficultyComboBox.SelectedIndex = 1;
            _isSettingsInitializing = false;
            Unloaded += Page_Unloaded;
        }

        private char[] GetActiveKeyPool() => _keySetTag switch
        {
            "caps" => "ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray(),
            "mixed" => "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".ToCharArray(),
            "home" => "ASDFGHJKL;".ToCharArray(),
            "top" => "QWERTYUIOP".ToCharArray(),
            "bottom" => "ZXCVBNM".ToCharArray(),
            "numbers" => "0123456789".ToCharArray(),
            _ => "ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray()
        };

        private string GetKeySetLabel() => _keySetTag switch
        {
            "caps" => "Capital (Shift)",
            "mixed" => "Mixed",
            "home" => "Home Row",
            "top" => "Top Row",
            "bottom" => "Bottom Row",
            "numbers" => "Numbers",
            _ => "All Letters"
        };

        private string GetDifficultyLabel() => _difficultyTag switch
        {
            "easy" => "Easy",
            "hard" => "Hard",
            _ => "Medium"
        };

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (App.MainWindow is MainWindow mainWindow)
            {
                mainWindow.SetTitleBarVisible(false);
                mainWindow.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen);
            }
            MainPage.Current?.SetPaneToggleVisible(false);
            Focus(FocusState.Programmatic);
        }

        private void Page_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            Focus(FocusState.Programmatic);
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            StopLoop();
            MainPage.Current?.SetPaneToggleVisible(true);
            if (App.MainWindow is MainWindow mainWindow)
            {
                mainWindow.SetTitleBarVisible(true);
                mainWindow.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
            }
        }

        private void StartLoop()
        {
            if (_isLoopRunning) return;
            _isLoopRunning = true;
            _clock.Restart();
            _lastFrameTime = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRendering;
        }

        private void StopLoop()
        {
            if (!_isLoopRunning) return;
            _isLoopRunning = false;
            CompositionTarget.Rendering -= OnRendering;
        }

        private void GameCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_initialized && e.NewSize.Width > 0 && e.NewSize.Height > 0)
            {
                _initialized = true;
                InitGame();
                Focus(FocusState.Programmatic);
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

        private void SettingsOption_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_isSettingsInitializing) return;

            if (KeySetComboBox.SelectedItem is ComboBoxItem keyItem && keyItem.Tag is string kTag)
            {
                _keySetTag = kTag;
            }
            if (DifficultyComboBox.SelectedItem is ComboBoxItem diffItem && diffItem.Tag is string dTag)
            {
                _difficultyTag = dTag;
            }

            if (_initialized)
            {
                UpdateHud();
                InitGame();
            }
        }

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            SettingsOverlay.Visibility = Visibility.Collapsed;
            GameOverOverlay.Visibility = Visibility.Collapsed;
            _isPaused = false;
            InitGame();
            Focus(FocusState.Programmatic);
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            StopLoop();
            if (Frame?.CanGoBack == true)
            {
                Frame.GoBack();
            }
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            if (App.MainWindow?.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter overlapped)
            {
                overlapped.Minimize();
            }
            else if (App.MainWindow?.AppWindow is { } appWindow)
            {
                appWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
                if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter ov)
                {
                    ov.Minimize();
                }
            }
        }

        private void ToggleFullScreenButton_Click(object sender, RoutedEventArgs e)
        {
            if (App.MainWindow?.AppWindow is not { } appWindow) return;
            var nextKind = appWindow.Presenter.Kind == Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen
                ? Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped
                : Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen;
            appWindow.SetPresenter(nextKind);
            Focus(FocusState.Programmatic);
        }

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
            App.MainWindow?.Close();
        }

        private void InitGame()
        {
            StopLoop();
            GameCanvas.Children.Clear();
            _targets.Clear();
            _pendingBombs.Clear();
            _halves.Clear();
            _particles.Clear();
            _slashes.Clear();
            _rings.Clear();
            _popups.Clear();

            var scores = HighScoreService.Load(HighScoreFile);
            _bestScore = scores.Count > 0 ? scores.Max(s => s.Score) : 0;

            _score = 0;
            _lives = StartingLives;
            _wave = 1;
            _slicedCount = 0;
            _waveSliced = 0;
            _combo = 0;
            _bestCombo = 0;
            _totalKeystrokes = 0;
            _correctKeystrokes = 0;
            _lastSliceTime = -10;
            _elapsedTime = 0;
            _spawnTimer = 0.5;
            _freezeTimer = 0;
            _damageFlashOpacity = 0;
            _shakeTimer = 0;
            _hitstopTimer = 0;
            _levelUpBannerTimer = 0;
            DamageFlash.Opacity = 0;
            ShakeTransform.X = 0;
            ShakeTransform.Y = 0;
            LevelUpBanner.Visibility = Visibility.Collapsed;

            _isPlaying = true;
            _isGameOver = false;
            _startTime = DateTime.UtcNow;

            ApplyWaveTheme(_wave);
            RebuildParallax();
            UpdateHud();
            StartLoop();
        }

        private void ApplyWaveTheme(int wave)
        {
            var (top, mid, bot) = ((wave - 1) % 5) switch
            {
                0 => (Color.FromArgb(255, 31, 18, 40), Color.FromArgb(255, 59, 29, 46), Color.FromArgb(255, 92, 42, 36)), // Sakura dusk
                1 => (Color.FromArgb(255, 15, 23, 42), Color.FromArgb(255, 30, 41, 59), Color.FromArgb(255, 76, 29, 44)), // Midnight dojo
                2 => (Color.FromArgb(255, 20, 36, 30), Color.FromArgb(255, 22, 78, 59), Color.FromArgb(255, 69, 40, 26)), // Bamboo
                3 => (Color.FromArgb(255, 45, 18, 18), Color.FromArgb(255, 95, 28, 28), Color.FromArgb(255, 146, 64, 14)), // Crimson sunset
                _ => (Color.FromArgb(255, 24, 16, 48), Color.FromArgb(255, 67, 26, 78), Color.FromArgb(255, 131, 24, 67))  // Imperial twilight
            };

            BgTopStop.Color = top;
            BgMidStop.Color = mid;
            BgBotStop.Color = bot;
        }

        private void RebuildParallax()
        {
            ParallaxCanvas.Children.Clear();
            _parallaxItems.Clear();

            double width = GameCanvas.ActualWidth > 0 ? GameCanvas.ActualWidth : 1000;
            double height = GameCanvas.ActualHeight > 0 ? GameCanvas.ActualHeight : 650;

            for (int i = 0; i < ParallaxItemCount; i++)
            {
                var t = new TranslateTransform();
                string glyph = i % 4 == 0 ? "🏮" : (i % 2 == 0 ? "🌸" : "🍃");
                var visual = new TextBlock
                {
                    Text = glyph,
                    FontSize = glyph == "🏮" ? 28 : (16 + _random.Next(12)),
                    Opacity = glyph == "🏮" ? 0.35 : 0.28,
                    RenderTransform = t
                };
                ParallaxCanvas.Children.Add(visual);
                _parallaxItems.Add(new ParallaxItem(
                    visual, t,
                    _random.NextDouble() * width,
                    _random.NextDouble() * height,
                    18 + (_random.NextDouble() * 24),
                    _random.NextDouble() * Math.PI * 2));
            }
        }

        private void OnRendering(object? sender, object e)
        {
            if (!_isPlaying || _isPaused) return;

            var now = _clock.Elapsed;
            double dt = (now - _lastFrameTime).TotalSeconds;
            _lastFrameTime = now;
            if (dt <= 0) return;
            if (dt > 0.05) dt = 0.05;

            if (_hitstopTimer > 0)
            {
                _hitstopTimer = Math.Max(0, _hitstopTimer - dt);
                return;
            }

            _elapsedTime += dt;

            // Update freeze effect
            double timeScale = 1.0;
            if (_freezeTimer > 0)
            {
                _freezeTimer = Math.Max(0, _freezeTimer - dt);
                timeScale = 0.45;
                FreezeStatusText.Text = $"❄ Slow-Mo: {_freezeTimer:0.0}s";
            }
            else if (FreezeStatusText.Text.Length > 0)
            {
                FreezeStatusText.Text = "";
            }

            // Spawn waves of items
            _spawnTimer -= dt * timeScale;
            if (_spawnTimer <= 0)
            {
                SpawnBurst();
                double baseInterval = _difficultyTag switch
                {
                    "easy" => 1.85,
                    "hard" => 1.15,
                    _ => 1.45
                };
                _spawnTimer = Math.Max(0.68, baseInterval - ((_wave - 1) * 0.09));
            }

            double width = GameCanvas.ActualWidth;
            double height = GameCanvas.ActualHeight;
            double gravity = _difficultyTag switch
            {
                "easy" => 520,
                "hard" => 760,
                _ => 640
            };

            // Update pending bomb telegraphs
            for (int i = _pendingBombs.Count - 1; i >= 0; i--)
            {
                var pb = _pendingBombs[i];
                pb.Remaining -= dt * timeScale;
                pb.Indicator.Opacity = 0.5 + 0.5 * Math.Abs(Math.Sin(_elapsedTime * 22));
                if (pb.Remaining <= 0)
                {
                    GameCanvas.Children.Remove(pb.Indicator);
                    _pendingBombs.RemoveAt(i);
                    LaunchTarget(TargetKind.Bomb, pb.Key, pb.StartX);
                }
            }

            // Update targets (no per-frame emoji rotation for smooth 60fps on low-end PCs)
            for (int i = _targets.Count - 1; i >= 0; i--)
            {
                var target = _targets[i];
                double simDt = dt * timeScale;
                target.Vy += gravity * simDt;
                target.X += target.Vx * simDt;
                target.Y += target.Vy * simDt;

                target.Transform.TranslateX = target.X;
                target.Transform.TranslateY = target.Y;

                // Missed target fallen past bottom
                if (target.Vy > 0 && target.Y > height + 80)
                {
                    double missX = Math.Clamp(target.X + (TargetWidth * 0.5) - 16, LeftHudSafeMargin, Math.Max(LeftHudSafeMargin, width - RightSafeMargin));
                    GameCanvas.Children.Remove(target.Visual);
                    _targets.RemoveAt(i);

                    if (target.Kind == TargetKind.Fruit || target.Kind == TargetKind.Golden)
                    {
                        HandleMiss(missX, height - 64);
                        if (_isGameOver) return;
                    }
                }
            }

            // Update sliced halves
            for (int i = _halves.Count - 1; i >= 0; i--)
            {
                var h = _halves[i];
                h.Age += dt;
                h.Vy += 900 * dt;
                h.X += h.Vx * dt;
                h.Y += h.Vy * dt;
                h.Rotation += h.RotSpeed * dt;

                h.Transform.TranslateX = h.X;
                h.Transform.TranslateY = h.Y;
                h.Transform.Rotation = h.Rotation;
                h.Visual.Opacity = Math.Max(0, 1.0 - (h.Age / 0.65));

                if (h.Age >= 0.65 || h.Y > height + 100)
                {
                    GameCanvas.Children.Remove(h.Visual);
                    _halves.RemoveAt(i);
                }
            }

            // Update sweeping katana slash lines
            for (int i = _slashes.Count - 1; i >= 0; i--)
            {
                var s = _slashes[i];
                s.Age += dt;
                double t = Math.Min(1.0, s.Age / 0.18);
                double sweep = Math.Min(1.0, s.Age / 0.05);
                s.Line.X2 = s.StartX + ((s.EndX - s.StartX) * sweep);
                s.Line.Y2 = s.StartY + ((s.EndY - s.StartY) * sweep);
                s.Line.StrokeThickness = Math.Max(0.5, 7.0 * (1.0 - t));
                s.Line.Opacity = Math.Max(0, 1.0 - t);
                if (s.Age >= 0.18)
                {
                    GameCanvas.Children.Remove(s.Line);
                    _slashes.RemoveAt(i);
                }
            }

            // Update expanding impact rings
            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var r = _rings[i];
                r.Age += dt;
                double t = Math.Min(1.0, r.Age / 0.16);
                double scale = 0.4 + (t * 1.1);
                r.Scale.ScaleX = scale;
                r.Scale.ScaleY = scale;
                r.Visual.Opacity = Math.Max(0, 1.0 - t);
                if (r.Age >= 0.16)
                {
                    GameCanvas.Children.Remove(r.Visual);
                    _rings.RemoveAt(i);
                }
            }

            // Update particles
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Age += dt;
                p.Vy += 520 * dt;
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Transform.X = p.X;
                p.Transform.Y = p.Y;
                p.Visual.Opacity = Math.Max(0, 1.0 - (p.Age / p.Lifetime));
                if (p.Age >= p.Lifetime)
                {
                    GameCanvas.Children.Remove(p.Visual);
                    _particles.RemoveAt(i);
                }
            }

            // Update popups
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var pop = _popups[i];
                pop.Age += dt;
                pop.Y -= 55 * dt;
                pop.Transform.Y = pop.Y;
                pop.Visual.Opacity = Math.Max(0, 1.0 - (pop.Age / 0.75));
                if (pop.Age >= 0.75)
                {
                    GameCanvas.Children.Remove(pop.Visual);
                    _popups.RemoveAt(i);
                }
            }

            // Update damage vignette flash
            if (_damageFlashOpacity > 0)
            {
                _damageFlashOpacity = Math.Max(0, _damageFlashOpacity - dt * 2.2);
                DamageFlash.Opacity = _damageFlashOpacity;
            }

            // Update screen shake
            if (_shakeTimer > 0)
            {
                _shakeTimer = Math.Max(0, _shakeTimer - dt);
                double mag = _shakeIntensity * (_shakeTimer / 0.25);
                ShakeTransform.X = (_random.NextDouble() * 2 - 1) * mag;
                ShakeTransform.Y = (_random.NextDouble() * 2 - 1) * mag;
                if (_shakeTimer == 0)
                {
                    ShakeTransform.X = 0;
                    ShakeTransform.Y = 0;
                }
            }

            // Update parallax background drift
            foreach (var item in _parallaxItems)
            {
                double nextY = (item.BaseY + (_elapsedTime * item.Speed)) % (height + 80) - 40;
                double driftX = item.BaseX + (Math.Sin((_elapsedTime * 0.6) + item.Phase) * 20);
                item.Transform.X = driftX;
                item.Transform.Y = nextY;
            }

            // Update Wave Up banner
            if (_levelUpBannerTimer > 0)
            {
                _levelUpBannerTimer -= dt;
                if (_levelUpBannerTimer <= 0)
                {
                    LevelUpBanner.Visibility = Visibility.Collapsed;
                }
                else
                {
                    double progress = 1.0 - (_levelUpBannerTimer / 1.15);
                    LevelUpBanner.Opacity = progress < 0.2 ? progress / 0.2 : (progress > 0.75 ? (1.0 - progress) / 0.25 : 1.0);
                    double scale = 0.85 + Math.Sin(Math.Min(1.0, progress * 1.6) * Math.PI * 0.5) * 0.15;
                    LevelUpScale.ScaleX = scale;
                    LevelUpScale.ScaleY = scale;
                }
            }
        }

        private void SpawnBurst()
        {
            int maxBurst = _difficultyTag switch
            {
                "easy" => Math.Min(2, 1 + (_wave / 4)),
                "hard" => Math.Min(4, 2 + (_wave / 2)),
                _ => Math.Min(3, 1 + (_wave / 3))
            };
            int count = _random.Next(1, maxBurst + 1);

            for (int i = 0; i < count; i++)
            {
                if (_targets.Count >= 6) break;

                double bombChance = _difficultyTag switch
                {
                    "easy" => 0.10,
                    "hard" => Math.Min(0.32, 0.20 + (_wave * 0.015)),
                    _ => Math.Min(0.24, 0.14 + (_wave * 0.012))
                };

                TargetKind kind;
                double roll = _random.NextDouble();
                if (roll < bombChance && _targets.Count(t => t.Kind == TargetKind.Bomb) < 2)
                {
                    kind = TargetKind.Bomb;
                }
                else if (roll > 0.96 && _lives < StartingLives)
                {
                    kind = TargetKind.Heart;
                }
                else if (roll > 0.92)
                {
                    kind = TargetKind.Freeze;
                }
                else if (roll > 0.85)
                {
                    kind = TargetKind.Golden;
                }
                else
                {
                    kind = TargetKind.Fruit;
                }

                SpawnTarget(kind);
            }
        }

        private char? PickUniqueKey()
        {
            var pool = GetActiveKeyPool();
            var used = _targets.Select(t => t.Key)
                .Concat(_pendingBombs.Select(b => b.Key))
                .ToHashSet();
            var available = pool.Where(c => !used.Contains(c)).ToList();
            if (available.Count == 0) return null;
            return available[_random.Next(available.Count)];
        }

        private double PickSafeStartX(double width, bool isBomb)
        {
            double minX = LeftHudSafeMargin;
            double maxX = Math.Max(minX + 140, width - RightSafeMargin - TargetWidth);
            double minSpacing = isBomb ? 150 : 95;

            for (int attempt = 0; attempt < 12; attempt++)
            {
                double candidate = minX + (_random.NextDouble() * (maxX - minX));
                bool tooClose = _targets.Any(t => Math.Abs(t.X - candidate) < minSpacing)
                    || _pendingBombs.Any(b => Math.Abs(b.StartX - candidate) < minSpacing);
                if (!tooClose) return candidate;
            }

            return minX + (_random.NextDouble() * (maxX - minX));
        }

        private void SpawnTarget(TargetKind kind)
        {
            char? keyOpt = PickUniqueKey();
            if (keyOpt is null) return;
            char key = keyOpt.Value;

            double width = GameCanvas.ActualWidth > 0 ? GameCanvas.ActualWidth : 1000;
            double height = GameCanvas.ActualHeight > 0 ? GameCanvas.ActualHeight : 650;
            double startX = PickSafeStartX(width, kind == TargetKind.Bomb);

            if (kind == TargetKind.Bomb)
            {
                var indicator = new TextBlock
                {
                    Text = "⚠️",
                    FontSize = 48,
                    IsHitTestVisible = false,
                    RenderTransform = new TranslateTransform { X = startX + 42, Y = height - 66 }
                };
                GameCanvas.Children.Add(indicator);
                _pendingBombs.Add(new PendingBomb(indicator, key, startX, BombTelegraphDuration));
                return;
            }

            LaunchTarget(kind, key, startX);
        }

        private void LaunchTarget(TargetKind kind, char key, double startX)
        {
            double width = GameCanvas.ActualWidth > 0 ? GameCanvas.ActualWidth : 1000;
            double height = GameCanvas.ActualHeight > 0 ? GameCanvas.ActualHeight : 650;

            double minX = LeftHudSafeMargin;
            double maxX = Math.Max(minX + 140, width - RightSafeMargin - TargetWidth);
            double startY = height + 40;

            double gravity = _difficultyTag switch
            {
                "easy" => 520,
                "hard" => 760,
                _ => 640
            };

            // Compute upward velocity so apex reaches 55%..80% up the screen
            double desiredApexHeight = height * (0.58 + (_random.NextDouble() * 0.24));
            double vy = -Math.Sqrt(2 * gravity * desiredApexHeight);

            double centerX = (minX + maxX) * 0.5;
            double vx = ((centerX - startX) * (0.28 + _random.NextDouble() * 0.25)) + (_random.Next(-35, 36));
            double rotSpeed = _random.Next(-90, 91);

            string emoji;
            Color splashColor;
            Brush badgeBorder;

            switch (kind)
            {
                case TargetKind.Bomb:
                    emoji = "💣";
                    splashColor = Color.FromArgb(255, 239, 68, 68);
                    badgeBorder = BombBorderBrush;
                    break;
                case TargetKind.Golden:
                    emoji = "⭐";
                    splashColor = Color.FromArgb(255, 250, 204, 21);
                    badgeBorder = GoldenBorderBrush;
                    break;
                case TargetKind.Freeze:
                    emoji = "❄️";
                    splashColor = Color.FromArgb(255, 56, 189, 248);
                    badgeBorder = FreezeBorderBrush;
                    break;
                case TargetKind.Heart:
                    emoji = "❤️";
                    splashColor = Color.FromArgb(255, 244, 63, 94);
                    badgeBorder = HeartBorderBrush;
                    break;
                default:
                    var pick = FruitCatalog[_random.Next(FruitCatalog.Length)];
                    emoji = pick.Emoji;
                    splashColor = pick.Splash;
                    badgeBorder = WhiteBrush;
                    break;
            }

            var emojiTransform = new RotateTransform();
            var container = new Grid { Width = TargetWidth, Height = TargetHeight };
            container.Children.Add(new TextBlock
            {
                Text = emoji,
                FontSize = 104,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = emojiTransform
            });

            var badge = new Border
            {
                MinWidth = 56,
                Height = 52,
                Padding = new Thickness(12, 0, 12, 0),
                CornerRadius = new CornerRadius(14),
                Background = kind == TargetKind.Bomb ? BombBgBrush : BadgeBgBrush,
                BorderBrush = badgeBorder,
                BorderThickness = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock
                {
                    Text = key.ToString().ToUpperInvariant(),
                    FontSize = 32,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = kind == TargetKind.Bomb ? BombBorderBrush : WhiteBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            container.Children.Add(badge);

            var transform = new CompositeTransform { TranslateX = startX, TranslateY = startY };
            container.RenderTransform = transform;
            GameCanvas.Children.Add(container);

            _targets.Add(new SliceTarget(
                container, transform, emojiTransform,
                key, kind, emoji, splashColor,
                startX, startY, vx, vy, rotSpeed));
        }

        private void Page_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (_isGameOver && (e.Key == VirtualKey.Enter || e.Key == VirtualKey.Space))
            {
                StartButton_Click(this, new RoutedEventArgs());
                return;
            }

            if (e.Key == VirtualKey.Escape || (e.Key == VirtualKey.P && _isPaused))
            {
                if (!_isGameOver && _isPlaying)
                {
                    if (_isPaused) CloseSettingsButton_Click(this, new RoutedEventArgs());
                    else SettingsButton_Click(this, new RoutedEventArgs());
                }
                return;
            }

            if (!_isPlaying || _isPaused || _isGameOver) return;

            bool shiftDown = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (_keySetTag == "caps" && !shiftDown)
            {
                return;
            }
            char? typed = MapVirtualKey(e.Key, shiftDown);
            if (typed is null) return;

            _totalKeystrokes++;
            char c = typed.Value;

            var match = _targets.FirstOrDefault(t => t.Key == c);
            if (match is null)
            {
                TriggerShake(3.5, 0.10);
                return;
            }

            _correctKeystrokes++;
            SliceTarget(match);
        }

        private static char? MapVirtualKey(VirtualKey key, bool shiftDown)
        {
            if (key >= VirtualKey.A && key <= VirtualKey.Z)
            {
                return (char)('A' + (key - VirtualKey.A));
            }
            if (key >= VirtualKey.Number0 && key <= VirtualKey.Number9)
            {
                return (char)('0' + (key - VirtualKey.Number0));
            }
            if (key == (VirtualKey)186) // VK_OEM_1 (;)
            {
                return ';';
            }
            return null;
        }

        private void SliceTarget(SliceTarget target)
        {
            GameCanvas.Children.Remove(target.Visual);
            _targets.Remove(target);

            double cx = target.X + (TargetWidth * 0.5);
            double cy = target.Y + (TargetHeight * 0.4);

            double slashAngle = _slashFlip ? 0.61 : -0.61; // ±35 deg
            _slashFlip = !_slashFlip;

            if (target.Kind == TargetKind.Bomb)
            {
                _hitstopTimer = 0.045;
                SpawnSlash(cx, cy, slashAngle);
                SpawnImpactRing(cx, cy, target.SplashColor);
                SpawnParticles(cx, cy, target.SplashColor, 8, slashAngle);
                _damageFlashOpacity = 0.95;
                DamageFlash.Opacity = _damageFlashOpacity;
                TriggerShake(14, 0.25);
                EndGame("You sliced a bomb!");
                return;
            }

            if (target.Kind == TargetKind.Golden)
            {
                _hitstopTimer = 0.035;
            }

            // Combo calculation
            if (_elapsedTime - _lastSliceTime <= ComboWindowSeconds)
            {
                _combo++;
            }
            else
            {
                _combo = 1;
            }
            _lastSliceTime = _elapsedTime;
            if (_combo > _bestCombo) _bestCombo = _combo;

            int basePoints = target.Kind == TargetKind.Golden ? 30 : 10;
            int multiplier = Math.Min(4, 1 + (_combo / 3));
            int gained = basePoints * multiplier;
            _score += gained;
            _slicedCount++;
            _waveSliced++;

            string popupText = _combo >= 2 ? $"+{gained} ({_combo}×)" : $"+{gained}";
            if (target.Kind == TargetKind.Freeze)
            {
                _freezeTimer = 4.0;
                popupText = "❄ Slow-Mo!";
            }
            else if (target.Kind == TargetKind.Heart)
            {
                _lives = Math.Min(StartingLives, _lives + 1);
                popupText = "+1 ❤️";
            }

            SpawnSlash(cx, cy, slashAngle);
            SpawnImpactRing(cx, cy, target.SplashColor);
            SpawnVectorHalves(cx, cy, target.SplashColor, slashAngle);
            SpawnParticles(cx, cy, target.SplashColor, 5, slashAngle);
            SpawnPopup(popupText, cx - 22, cy - 30, target.Kind == TargetKind.Golden ? AmberBrush : WhiteBrush);

            if (_waveSliced >= FruitsPerWave)
            {
                _waveSliced = 0;
                _wave++;
                ApplyWaveTheme(_wave);
                ShowWaveUpBanner(_wave);
            }

            UpdateHud();
        }

        private void HandleMiss(double x, double y)
        {
            _lives--;
            _combo = 0;
            _damageFlashOpacity = 0.65;
            DamageFlash.Opacity = _damageFlashOpacity;
            TriggerShake(7, 0.18);
            SpawnPopup("✕", x, y, BombBorderBrush);
            UpdateHud();

            if (_lives <= 0)
            {
                EndGame("3 fruits missed");
            }
        }

        private void TriggerShake(double intensity, double duration)
        {
            _shakeIntensity = intensity;
            _shakeTimer = duration;
        }

        private void ShowWaveUpBanner(int wave)
        {
            LevelUpText.Text = $"Wave {wave}";
            LevelUpBanner.Opacity = 0;
            LevelUpBanner.Visibility = Visibility.Visible;
            _levelUpBannerTimer = 1.15;
        }

        private void SpawnSlash(double cx, double cy, double angle)
        {
            double len = 96;
            double dx = Math.Cos(angle) * len;
            double dy = Math.Sin(angle) * len;
            double sx = cx - dx;
            double sy = cy - dy;
            double ex = cx + dx;
            double ey = cy + dy;

            var line = new Line
            {
                X1 = sx,
                Y1 = sy,
                X2 = sx,
                Y2 = sy,
                Stroke = SlashBrush,
                StrokeThickness = 7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                IsHitTestVisible = false
            };
            GameCanvas.Children.Add(line);
            _slashes.Add(new SlashEffect(line, sx, sy, ex, ey));
        }

        private void SpawnImpactRing(double cx, double cy, Color color)
        {
            const double size = 84;
            var scale = new ScaleTransform { ScaleX = 0.4, ScaleY = 0.4 };
            var ring = new Ellipse
            {
                Width = size,
                Height = size,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 4,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale
            };
            Canvas.SetLeft(ring, cx - (size / 2));
            Canvas.SetTop(ring, cy - (size / 2));
            GameCanvas.Children.Add(ring);
            _rings.Add(new ImpactRing(ring, scale));
        }

        private void SpawnVectorHalves(double cx, double cy, Color color, double slashAngle)
        {
            var brush = new SolidColorBrush(color);
            double perpX = -Math.Sin(slashAngle);
            double perpY = Math.Cos(slashAngle);

            for (int side = -1; side <= 1; side += 2)
            {
                var transform = new CompositeTransform { TranslateX = cx - 22, TranslateY = cy - 12 };
                var half = new Border
                {
                    Width = 44,
                    Height = 24,
                    Background = brush,
                    BorderBrush = WhiteBrush,
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = side < 0 ? new CornerRadius(22, 22, 4, 4) : new CornerRadius(4, 4, 22, 22),
                    IsHitTestVisible = false,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = transform
                };
                GameCanvas.Children.Add(half);
                _halves.Add(new SlicedHalf(
                    half, transform,
                    cx - 22, cy - 12,
                    side * (perpX * 140 + 70),
                    side * perpY * 60 - 150,
                    side * 220));
            }
        }

        private void SpawnParticles(double cx, double cy, Color color, int count, double slashAngle = 0)
        {
            var brush = new SolidColorBrush(color);
            for (int i = 0; i < count; i++)
            {
                if (_particles.Count >= MaxActiveParticles) break;
                double size = 6 + (_random.NextDouble() * 6);
                var transform = new TranslateTransform { X = cx, Y = cy };
                var dot = new Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = brush,
                    IsHitTestVisible = false,
                    RenderTransform = transform
                };
                // Bias droplets along the slash direction for momentum
                double angle = slashAngle + ((_random.NextDouble() - 0.5) * 1.1);
                double speed = 130 + (_random.NextDouble() * 210);
                GameCanvas.Children.Add(dot);
                _particles.Add(new Particle(dot, transform, cx, cy, Math.Cos(angle) * speed, Math.Sin(angle) * speed - 40, 0.42 + _random.NextDouble() * 0.18));
            }
        }

        private void SpawnPopup(string text, double x, double y, Brush foreground)
        {
            var transform = new TranslateTransform { X = x, Y = y };
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 28,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = foreground,
                IsHitTestVisible = false,
                RenderTransform = transform
            };
            GameCanvas.Children.Add(tb);
            _popups.Add(new FloatingPopup(tb, transform, y));
        }

        private void UpdateHud()
        {
            ScoreText.Text = $"Score: {_score}";
            BestScoreText.Text = $"Best: {Math.Max(_bestScore, _score)}";
            LivesText.Text = _lives > 0 ? string.Concat(Enumerable.Repeat("❤️", _lives)) : "💔";
            WaveText.Text = $"Wave {_wave}";
            ProgressText.Text = $"{_waveSliced}/{FruitsPerWave}";
            WaveProgressBar.Value = _waveSliced;
            ModeBadgeText.Text = $"{GetKeySetLabel()} · {GetDifficultyLabel()}";
            ComboText.Text = _combo >= 2 ? $"🔥 {_combo}× Combo!" : "";
        }

        private void EndGame(string reason)
        {
            _isPlaying = false;
            _isGameOver = true;
            StopLoop();

            double minutes = Math.Max(0.05, (DateTime.UtcNow - _startTime).TotalMinutes);
            int kpm = (int)Math.Round(_slicedCount / minutes);
            int accuracy = _totalKeystrokes > 0 ? (int)Math.Round((double)_correctKeystrokes * 100 / _totalKeystrokes) : 100;

            bool isNewRecord = HighScoreService.Save(
                new ScoreEntry(_score, _slicedCount, accuracy, kpm, GetDifficultyLabel(), DateTime.UtcNow),
                HighScoreFile);

            var scores = HighScoreService.Load(HighScoreFile);
            _bestScore = scores.Count > 0 ? scores.Max(s => s.Score) : _score;

            GameOverTitleText.Text = reason.Contains("bomb", StringComparison.OrdinalIgnoreCase) ? "Boom! Game Over" : "Game Over";
            GameOverReasonText.Text = reason;
            NewRecordBadge.Visibility = isNewRecord ? Visibility.Visible : Visibility.Collapsed;
            FinalScoreText.Text = _score.ToString();
            FinalSlicedText.Text = _slicedCount.ToString();
            FinalWaveText.Text = _wave.ToString();
            FinalKpmText.Text = kpm.ToString();
            FinalAccuracyText.Text = $"{accuracy}%";
            FinalBestComboText.Text = _bestCombo.ToString();
            LeaderboardText.Text = scores.Count > 0
                ? string.Join("\n", scores.Take(5).Select((s, i) => $"{i + 1}. {s.Score} pts · {s.WordsTyped} sliced ({s.Difficulty})"))
                : "No scores yet";

            GameOverOverlay.Visibility = Visibility.Visible;
            UpdateHud();
        }

        private sealed class SliceTarget
        {
            public SliceTarget(
                UIElement visual, CompositeTransform transform, RotateTransform emojiTransform,
                char key, TargetKind kind, string emoji, Color splashColor,
                double x, double y, double vx, double vy, double rotSpeed)
            {
                Visual = visual;
                Transform = transform;
                EmojiTransform = emojiTransform;
                Key = key;
                Kind = kind;
                Emoji = emoji;
                SplashColor = splashColor;
                X = x;
                Y = y;
                Vx = vx;
                Vy = vy;
                RotSpeed = rotSpeed;
            }

            public UIElement Visual { get; }
            public CompositeTransform Transform { get; }
            public RotateTransform EmojiTransform { get; }
            public char Key { get; }
            public TargetKind Kind { get; }
            public string Emoji { get; }
            public Color SplashColor { get; }
            public double X { get; set; }
            public double Y { get; set; }
            public double Vx { get; }
            public double Vy { get; set; }
            public double Rotation { get; set; }
            public double RotSpeed { get; }
        }

        private sealed class PendingBomb
        {
            public PendingBomb(UIElement indicator, char key, double startX, double remaining)
            {
                Indicator = indicator; Key = key; StartX = startX; Remaining = remaining;
            }
            public UIElement Indicator { get; }
            public char Key { get; }
            public double StartX { get; }
            public double Remaining { get; set; }
        }

        private sealed class SlicedHalf
        {
            public SlicedHalf(UIElement visual, CompositeTransform transform, double x, double y, double vx, double vy, double rotSpeed)
            {
                Visual = visual; Transform = transform; X = x; Y = y; Vx = vx; Vy = vy; RotSpeed = rotSpeed;
            }
            public UIElement Visual { get; }
            public CompositeTransform Transform { get; }
            public double X { get; set; }
            public double Y { get; set; }
            public double Vx { get; }
            public double Vy { get; set; }
            public double Rotation { get; set; }
            public double RotSpeed { get; }
            public double Age { get; set; }
        }

        private sealed class SlashEffect
        {
            public SlashEffect(Line line, double startX, double startY, double endX, double endY)
            {
                Line = line; StartX = startX; StartY = startY; EndX = endX; EndY = endY;
            }
            public Line Line { get; }
            public double StartX { get; }
            public double StartY { get; }
            public double EndX { get; }
            public double EndY { get; }
            public double Age { get; set; }
        }

        private sealed class ImpactRing
        {
            public ImpactRing(Ellipse visual, ScaleTransform scale)
            {
                Visual = visual; Scale = scale;
            }
            public Ellipse Visual { get; }
            public ScaleTransform Scale { get; }
            public double Age { get; set; }
        }

        private sealed class Particle
        {
            public Particle(UIElement visual, TranslateTransform transform, double x, double y, double vx, double vy, double lifetime)
            {
                Visual = visual; Transform = transform; X = x; Y = y; Vx = vx; Vy = vy; Lifetime = lifetime;
            }
            public UIElement Visual { get; }
            public TranslateTransform Transform { get; }
            public double X { get; set; }
            public double Y { get; set; }
            public double Vx { get; }
            public double Vy { get; set; }
            public double Lifetime { get; }
            public double Age { get; set; }
        }

        private sealed class FloatingPopup
        {
            public FloatingPopup(UIElement visual, TranslateTransform transform, double y)
            {
                Visual = visual; Transform = transform; Y = y;
            }
            public UIElement Visual { get; }
            public TranslateTransform Transform { get; }
            public double Y { get; set; }
            public double Age { get; set; }
        }

        private sealed class ParallaxItem
        {
            public ParallaxItem(UIElement visual, TranslateTransform transform, double baseX, double baseY, double speed, double phase)
            {
                Visual = visual; Transform = transform; BaseX = baseX; BaseY = baseY; Speed = speed; Phase = phase;
            }
            public UIElement Visual { get; }
            public TranslateTransform Transform { get; }
            public double BaseX { get; }
            public double BaseY { get; }
            public double Speed { get; }
            public double Phase { get; }
        }
    }
}

