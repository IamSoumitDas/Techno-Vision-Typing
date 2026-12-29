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
    public sealed partial class KeyHopPage : Page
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
        private const int StartingLives = 2;
        private const int WordsPerLevel = 20;
        private const int ParallaxItemCount = 8;
        private const int MaxActiveParticles = 12;
        private const double SkyCrossfadeDuration = 1.1;
        private const double MistakeCooldown = 0.35;

        // Cached brushes
        private static readonly SolidColorBrush WhiteBrush = new(Colors.White);
        private static readonly SolidColorBrush TypedGreenBrush = new(Color.FromArgb(255, 74, 222, 128));
        private static readonly SolidColorBrush ErrorRedBrush = new(Color.FromArgb(255, 248, 113, 113));
        private static readonly SolidColorBrush TargetBorderBrush = new(Color.FromArgb(255, 56, 189, 248));
        private static readonly SolidColorBrush TargetBgBrush = new(Color.FromArgb(225, 30, 64, 175));
        private static readonly SolidColorBrush DefaultBorderBrush = new(Color.FromArgb(160, 148, 163, 184));
        private static readonly SolidColorBrush DefaultBgBrush = new(Color.FromArgb(200, 30, 41, 59));
        private static readonly SolidColorBrush StartBgBrush = new(Color.FromArgb(210, 37, 99, 235));
        private static readonly SolidColorBrush AmberBrush = new(Color.FromArgb(255, 251, 191, 36));
        private static readonly SolidColorBrush[] ProgressBarBrushes =
        {
            new(Color.FromArgb(255, 16, 185, 129)),  // Forest
            new(Color.FromArgb(255, 249, 115, 22)),  // Sunset
            new(Color.FromArgb(255, 199, 210, 254)), // Arctic
            new(Color.FromArgb(255, 30, 41, 59)),    // Night
            new(Color.FromArgb(255, 14, 116, 144)),  // Ocean
            new(Color.FromArgb(255, 232, 121, 249)), // Candy
            new(Color.FromArgb(255, 220, 38, 38)),   // Volcano
            new(Color.FromArgb(255, 125, 211, 252))  // Day
        };

        private readonly Random _random = new();
        private readonly List<string> _allWords = new();
        private readonly Queue<string> _wordDeck = new();
        private readonly List<Platform> _platforms = new();
        private readonly Queue<Platform> _jumpQueue = new();
        private readonly List<ParallaxItem> _parallaxItems = new();
        private readonly List<Particle> _particles = new();

        private readonly CompositeTransform _playerTransform = new();
        private readonly Grid _player;
        private Microsoft.UI.Xaml.Shapes.Ellipse? _playerEye;
        private double _playerFacing = 1.0;
        private double _perLetterHop;
        private double _cameraBumpOffset;
        private double _blinkTimer = 3.2;

        private readonly TextBlock _targetArrow;
        private readonly CompositeTransform _arrowTransform = new();
        private readonly ProgressBar _timerBar;
        private readonly CompositeTransform _timerBarTransform = new();

        private readonly Stopwatch _clock = new();
        private TimeSpan _lastFrameTime;
        private bool _isLoopRunning;
        private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(160) };

        private bool _initialized;
        private bool _isPlaying;
        private bool _isPaused;
        private bool _isDying;
        private double _deathDelayTimer;
        private double _gameOverFadeElapsed;
        private bool _isGameOver;
        private bool _showErrorLetter;
        private bool _errorLockedForCurrentLetter;
        private double _errorShakeTimer;
        private double _animTime;

        // Level-up banner / sky transition state
        private bool _isSkyTransitioning;
        private double _skyTransitionElapsed;

        private int _score;
        private int _bestScore;
        private int _wordsTyped;
        private int _level = 1;
        private int _streak;
        private int _bestStreak;
        private int _mistakes;
        private int _lives;
        private bool _hasShield;
        private double _freezeTimer;
        private int _doubleScoreWordsLeft;
        private int _typedLength;
        private int _totalKeystrokes;
        private int _correctKeystrokes;
        private bool _timerStarted;
        private DateTime _startTime;
        private DateTime _wordStartTime;
        private double _mistakeCooldownTimer;
        private double _damageFlashOpacity;
        private bool _hardModeEnabled;
        private double _wordTimer;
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

        // Floating score popups
        private readonly List<FloatingPopup> _popups = new();

        public KeyHopPage()
        {
            InitializeComponent();
            LoadWordList();

            _player = CreatePlayerSprite(out _playerEye);
            _player.RenderTransformOrigin = new Point(0.5, 1.0);
            _player.RenderTransform = _playerTransform;

            _targetArrow = new TextBlock
            {
                Text = "▼",
                FontSize = 18,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 250, 204, 21)),
                IsHitTestVisible = false,
                RenderTransform = _arrowTransform
            };

            _timerBar = new ProgressBar
            {
                Width = 100,
                Height = 6,
                Maximum = 1.0,
                Value = 1.0,
                Foreground = TypedGreenBrush,
                Background = new SolidColorBrush(Color.FromArgb(140, 15, 23, 42)),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                RenderTransform = _timerBarTransform
            };

            _flashTimer.Tick += FlashTimer_Tick;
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
            // Scale word length by level: Level 1 focuses on short words, higher levels unlock longer ones.
            int minLen = _hardModeEnabled ? 5 : (_level switch
            {
                1 => 2,
                _ => 3
            });
            int maxLen = _hardModeEnabled ? int.MaxValue : (_level switch
            {
                1 => 5,
                2 => 7,
                _ => int.MaxValue
            });

            var pool = _allWords.Where(w => w.Length >= minLen && w.Length <= maxLen).ToList();
            if (pool.Count < 10)
            {
                pool = _allWords.ToList();
            }

            var shuffled = pool.OrderBy(_ => _random.Next()).ToList();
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
            _flashTimer.Stop();
            MainPage.Current?.SetPaneToggleVisible(true);
            if (App.MainWindow is MainWindow mainWindow)
            {
                mainWindow.SetTitleBarVisible(true);
                mainWindow.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
            }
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
            if (App.MainWindow?.AppWindow is not { } appWindow)
            {
                return;
            }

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

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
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
                InitGame();
                Focus(FocusState.Programmatic);
            }
            else if (_initialized)
            {
                RenderScene();
            }
        }

        private void HardModeToggle_Toggled(object sender, RoutedEventArgs e)
        {
            _hardModeEnabled = HardModeToggle.IsOn;
            _timerBar.Visibility = _hardModeEnabled ? Visibility.Visible : Visibility.Collapsed;
            if (_initialized)
            {
                InitGame();
            }
        }

        private void ResetWordTimer()
        {
            _wordTimeLimit = Math.Max(2.5, 6.0 - ((_level - 1) * 0.45));
            _wordTimer = _wordTimeLimit;
        }

        private void ResetWorld()
        {
            GameCanvas.Children.Clear();
            _platforms.Clear();
            _jumpQueue.Clear();
            _particles.Clear();
            _wordDeck.Clear();
            _popups.Clear();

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
            _showErrorLetter = false;
            _errorLockedForCurrentLetter = false;
            _errorShakeTimer = 0;

            for (int i = 0; i < 7; i++)
            {
                SpawnNextPlatform();
            }

            var start = _platforms[0];
            _playerWorldX = start.OffsetX;
            _playerWorldY = start.WorldY;

            GameCanvas.Children.Add(_targetArrow);
            GameCanvas.Children.Add(_timerBar);
            GameCanvas.Children.Add(_player);
            RebuildParallax(_level, fadeIn: false);
        }

        private static Grid CreatePlayerSprite(out Microsoft.UI.Xaml.Shapes.Ellipse eye)
        {
            var body = new Grid { Width = PlayerWidth, Height = PlayerHeight };

            // Legs
            body.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Width = 8, Height = 10, RadiusX = 3, RadiusY = 3,
                Fill = new SolidColorBrush(Color.FromArgb(255, 30, 64, 175)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(9, 0, 0, 0)
            });
            body.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Width = 8, Height = 10, RadiusX = 3, RadiusY = 3,
                Fill = new SolidColorBrush(Color.FromArgb(255, 30, 64, 175)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 9, 0)
            });

            // Torso
            body.Children.Add(new Border
            {
                Width = 30, Height = 26, CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(255, 56, 189, 248)),
                BorderBrush = WhiteBrush,
                BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 8)
            });

            // Visor + Eye (offset right to show facing direction)
            body.Children.Add(new Border
            {
                Width = 18, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromArgb(255, 15, 23, 42)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 14, 7, 0)
            });
            eye = new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 5, Height = 5,
                Fill = TypedGreenBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 16, 10, 0)
            };
            body.Children.Add(eye);

            // Antenna
            body.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Width = 3, Height = 8,
                Fill = WhiteBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 0, 0)
            });
            body.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 7, Height = 7,
                Fill = new SolidColorBrush(Color.FromArgb(255, 251, 191, 36)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            });

            return body;
        }

        private void InitGame()
        {
            StopLoop();
            _flashTimer.Stop();
            LevelUpBanner.Visibility = Visibility.Collapsed;

            ResetWorld();

            var scores = HighScoreService.Load();
            _bestScore = scores.Count > 0 ? scores.Max(s => s.Score) : 0;

            _score = 0;
            _wordsTyped = 0;
            _level = 1;
            _streak = 0;
            _bestStreak = 0;
            _mistakes = 0;
            _lives = _hardModeEnabled ? 1 : StartingLives;
            _hasShield = false;
            _freezeTimer = 0;
            _doubleScoreWordsLeft = 0;
            _typedLength = 0;
            _totalKeystrokes = 0;
            _correctKeystrokes = 0;
            _timerStarted = false;
            _mistakeCooldownTimer = 0;
            _damageFlashOpacity = 0;
            DamageFlash.Opacity = 0;
            ResetWordTimer();
            _cameraBumpOffset = 0;
            _timerBar.Visibility = _hardModeEnabled ? Visibility.Visible : Visibility.Collapsed;
            _isPlaying = true;
            _isDying = false;
            _deathDelayTimer = 0;
            _gameOverFadeElapsed = 0;
            _isGameOver = false;
            _startTime = DateTime.UtcNow;

            ApplySkyTheme(_level, instant: true);

            UpdateHud();
            UpdateTargetHighlight();
            RenderScene();

            StartLoop();
        }

        private static string GetWorldName(int level) => ((level - 1) % 8) switch
        {
            0 => "Day",
            1 => "Forest",
            2 => "Sunset",
            3 => "Arctic",
            4 => "Night",
            5 => "Ocean",
            6 => "Candy",
            _ => "Volcano"
        };

        private static (Color Bg, Color Border) GetPlatformTheme(int level) => ((level - 1) % 8) switch
        {
            0 => (Color.FromArgb(225, 2, 132, 199), Color.FromArgb(255, 186, 230, 253)),   // Day: bright sky
            1 => (Color.FromArgb(215, 20, 83, 45), Color.FromArgb(255, 52, 211, 153)),     // Forest: mossy wood
            2 => (Color.FromArgb(215, 124, 45, 18), Color.FromArgb(255, 253, 186, 116)),   // Sunset: warm stone
            3 => (Color.FromArgb(215, 51, 65, 85), Color.FromArgb(255, 224, 242, 254)),    // Arctic: frosted ice
            4 => (Color.FromArgb(215, 30, 41, 59), Color.FromArgb(255, 56, 189, 248)),     // Night: glowing steel
            5 => (Color.FromArgb(215, 8, 145, 178), Color.FromArgb(255, 103, 232, 249)),   // Ocean: coral/aqua
            6 => (Color.FromArgb(215, 157, 23, 77), Color.FromArgb(255, 249, 168, 212)),   // Candy: berry/frosting
            _ => (Color.FromArgb(215, 69, 10, 10), Color.FromArgb(255, 248, 113, 113))     // Volcano: obsidian/lava
        };

        private static (Color Top, Color Mid, Color Bot) GetSkyColors(int level)
        {
            // Cycles cleanly through 8 visually distinct themes
            return ((level - 1) % 8) switch
            {
                0 => ( // Day
                    Color.FromArgb(255, 56, 189, 248),
                    Color.FromArgb(255, 125, 211, 252),
                    Color.FromArgb(255, 186, 230, 253)),
                1 => ( // Forest
                    Color.FromArgb(255, 6, 78, 59),
                    Color.FromArgb(255, 16, 185, 129),
                    Color.FromArgb(255, 110, 231, 183)),
                2 => ( // Sunset
                    Color.FromArgb(255, 124, 58, 237),
                    Color.FromArgb(255, 249, 115, 22),
                    Color.FromArgb(255, 253, 224, 71)),
                3 => ( // Arctic
                    Color.FromArgb(255, 148, 163, 184),
                    Color.FromArgb(255, 199, 210, 254),
                    Color.FromArgb(255, 248, 250, 252)),
                4 => ( // Night
                    Color.FromArgb(255, 15, 23, 42),
                    Color.FromArgb(255, 30, 41, 59),
                    Color.FromArgb(255, 51, 65, 85)),
                5 => ( // Ocean (deep underwater teal)
                    Color.FromArgb(255, 4, 47, 46),
                    Color.FromArgb(255, 14, 116, 144),
                    Color.FromArgb(255, 21, 94, 117)),
                6 => ( // Candy
                    Color.FromArgb(255, 244, 114, 182),
                    Color.FromArgb(255, 232, 121, 249),
                    Color.FromArgb(255, 253, 230, 138)),
                _ => ( // Volcano
                    Color.FromArgb(255, 24, 6, 6),
                    Color.FromArgb(255, 127, 29, 29),
                    Color.FromArgb(255, 220, 38, 38))
            };
        }

        private void ApplySkyTheme(int level, bool instant = false)
        {
            var (top, mid, bot) = GetSkyColors(level);
            SkyTopStop.Color = top;
            SkyMidStop.Color = mid;
            SkyBotStop.Color = bot;

            if (instant)
            {
                _isSkyTransitioning = false;
            }
            else
            {
                _skyTransitionElapsed = 0;
                _isSkyTransitioning = true;
            }

            RebuildParallax(level, fadeIn: !instant);
        }

        private void RebuildParallax(int level, bool fadeIn)
        {
            ParallaxCanvas.Children.Clear();
            _parallaxItems.Clear();

            double width = GameCanvas.ActualWidth > 0 ? GameCanvas.ActualWidth : 900;
            double height = GameCanvas.ActualHeight > 0 ? GameCanvas.ActualHeight : 600;
            int theme = (level - 1) % 8;

            for (int i = 0; i < ParallaxItemCount; i++)
            {
                var transform = new CompositeTransform();
                double baseX = _random.NextDouble() * width;
                double baseY = _random.NextDouble() * height;
                double factor = 0.12 + (_random.NextDouble() * 0.25);
                double baseOpacity;
                string glyph;
                double fontSize;

                switch (theme)
                {
                    case 1: // Forest
                        baseOpacity = 0.45 + (_random.NextDouble() * 0.35);
                        glyph = i % 3 == 0 ? "🌿" : "🍃";
                        fontSize = 22 + _random.Next(18);
                        break;
                    case 3: // Arctic
                        baseOpacity = 0.55 + (_random.NextDouble() * 0.35);
                        glyph = i == 0 ? "⛄" : "❄";
                        fontSize = i == 0 ? 40 : (14 + _random.Next(16));
                        break;
                    case 4: // Night
                        bool isStar = i < ParallaxItemCount - 1;
                        baseOpacity = isStar ? (0.35 + _random.NextDouble() * 0.5) : 0.78;
                        glyph = isStar ? "✦" : "🌙";
                        fontSize = isStar ? (10 + _random.Next(12)) : 40;
                        break;
                    case 5: // Ocean
                        baseOpacity = 0.35 + (_random.NextDouble() * 0.4);
                        glyph = i % 5 == 0 ? "🐟" : "🫧";
                        fontSize = 18 + _random.Next(18);
                        break;
                    case 6: // Candy
                        baseOpacity = 0.55 + (_random.NextDouble() * 0.35);
                        glyph = i % 2 == 0 ? "🍬" : "💖";
                        fontSize = 20 + _random.Next(16);
                        break;
                    case 7: // Volcano
                        bool isFlame = i % 3 == 0;
                        baseOpacity = isFlame ? 0.65 : 0.45;
                        glyph = isFlame ? "🔥" : "✦";
                        fontSize = isFlame ? (20 + _random.Next(16)) : (10 + _random.Next(10));
                        break;
                    default: // Day (0), Sunset (2)
                        baseOpacity = theme == 0 ? 0.55 : 0.38;
                        glyph = "☁";
                        fontSize = 36 + _random.Next(28);
                        break;
                }

                var visual = new TextBlock
                {
                    Text = glyph,
                    FontSize = fontSize,
                    Opacity = fadeIn ? 0 : baseOpacity,
                    Foreground = WhiteBrush,
                    RenderTransform = transform
                };

                ParallaxCanvas.Children.Add(visual);
                _parallaxItems.Add(new ParallaxItem(visual, transform, baseX, baseY, factor, _random.NextDouble() * Math.PI * 2, baseOpacity));
            }
        }

        private void SpawnNextPlatform()
        {
            int index = _nextPlatformIndex++;
            bool isStart = index == 0;
            string word = isStart ? "START" : PickWord();
            double offsetX = isStart
                ? 0
                : (index % 5 == 0
                    ? _random.Next(-20, 21)
                    : (index % 2 == 0 ? -_random.Next(88, 134) : _random.Next(88, 134)));
            double worldY = -index * StepY;

            var (themeBg, themeBorder) = GetPlatformTheme(_level);
            var bgBrush = isStart ? StartBgBrush : new SolidColorBrush(themeBg);
            var borderBrush = new SolidColorBrush(themeBorder);
            var label = new TextBlock
            {
                Text = word,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Comic Sans MS"),
                FontSize = 19,
                CharacterSpacing = 40,
                Foreground = WhiteBrush,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold
            };

            double width = Math.Max(98, (word.Length * 13.5) + 48.0);
            var transform = new CompositeTransform();
            var box = new Border
            {
                Width = width,
                Height = PlatformHeight + 4,
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(2, 2, 2, 6),
                BorderBrush = borderBrush,
                Background = bgBrush,
                Opacity = isStart ? 0 : 1,
                RenderTransform = transform,
                Child = label
            };

            int levelOfPlatform = isStart ? 0 : ((index - 1) / WordsPerLevel) + 1;
            int posInLevel = isStart ? -1 : (index - 1) % WordsPerLevel;
            bool isMidPickup = !isStart && posInLevel == (WordsPerLevel / 2);
            bool hasHeart = isMidPickup && levelOfPlatform % 2 == 1;
            bool hasShield = isMidPickup && levelOfPlatform % 2 == 0;
            bool hasFreeze = !isStart && posInLevel == 5 && _hardModeEnabled;
            bool hasDouble = !isStart && ((posInLevel == 15) || (posInLevel == 5 && !_hardModeEnabled));
            TextBlock? heartBadge = null;
            CompositeTransform? badgeTransform = null;
            GameCanvas.Children.Add(box);

            if (hasHeart || hasShield || hasFreeze || hasDouble)
            {
                badgeTransform = new CompositeTransform();
                heartBadge = new TextBlock
                {
                    Text = hasHeart ? "❤️" : (hasShield ? "🛡️" : (hasFreeze ? "❄️" : "✨")),
                    FontSize = 20,
                    IsHitTestVisible = false,
                    RenderTransform = badgeTransform
                };
                GameCanvas.Children.Add(heartBadge);
            }

            _platforms.Add(new Platform(index, word, offsetX, worldY, width, box, label, transform, borderBrush, bgBrush, hasHeart, hasShield, hasFreeze, hasDouble, heartBadge, badgeTransform));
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
            // Base two-platform span is 380px (left -110-80 to right +110+80); scale it to 50% of screen width.
            double scale = Math.Clamp((width * 0.50) / 380.0, 1.0, 2.4);
            double baseScreenY = height - (42 * scale) + (_cameraBumpOffset * scale);

            // Parallax background wrapping smoothly with camera + gentle horizontal drift
            foreach (var item in _parallaxItems)
            {
                double driftX = Math.Sin((_animTime * 0.4) + item.Phase) * 18.0;
                double wrappedY = ((item.BaseY - (_cameraY * item.Factor * scale)) % height + height) % height;
                item.Transform.TranslateX = (item.BaseX + driftX) % width;
                item.Transform.TranslateY = wrappedY;
            }

            double shakeX = _errorShakeTimer > 0
                ? Math.Sin(_errorShakeTimer * 65.0) * 6.0 * scale * (_errorShakeTimer / 0.2)
                : 0;

            foreach (var p in _platforms)
            {
                double px = centerX + (p.OffsetX * scale) - ((p.Width * scale) / 2.0);
                if (p.Index == _activeTargetIndex)
                {
                    px += shakeX;
                    _arrowTransform.ScaleX = scale;
                    _arrowTransform.ScaleY = scale;
                    _arrowTransform.TranslateX = centerX + (p.OffsetX * scale) - (6 * scale);
                    _arrowTransform.TranslateY = baseScreenY + ((p.WorldY - _cameraY) - 24 - (Math.Sin(_animTime * 6.0) * 5.0)) * scale;

                    if (_hardModeEnabled)
                    {
                        double barWidth = Math.Max(70, p.Width - 20);
                        _timerBar.Width = barWidth;
                        _timerBarTransform.ScaleX = scale;
                        _timerBarTransform.ScaleY = scale;
                        _timerBarTransform.TranslateX = centerX + (p.OffsetX * scale) - ((barWidth * scale) / 2.0);
                        _timerBarTransform.TranslateY = baseScreenY + ((p.WorldY - _cameraY) - 10) * scale;
                    }
                }
                if (p.HeartBadge is not null && p.BadgeTransform is not null && p.HeartBadge.Visibility == Visibility.Visible)
                {
                    double bob = Math.Sin((_animTime * 4.5) + p.Index) * 4.0;
                    p.BadgeTransform.ScaleX = scale;
                    p.BadgeTransform.ScaleY = scale;
                    p.BadgeTransform.TranslateX = centerX + (p.OffsetX * scale) - (10 * scale);
                    p.BadgeTransform.TranslateY = baseScreenY + ((p.WorldY - _cameraY) - 28 + bob) * scale;
                }
                p.Transform.ScaleX = scale;
                p.Transform.ScaleY = scale;
                p.Transform.TranslateX = px;
                p.Transform.TranslateY = baseScreenY + ((p.WorldY - _cameraY) + p.DipOffset) * scale;
            }

            // Render dust/spark particles
            foreach (var pt in _particles)
            {
                pt.Transform.ScaleX = scale;
                pt.Transform.ScaleY = scale;
                pt.Transform.TranslateX = centerX + (pt.WorldX * scale) - (4 * scale);
                pt.Transform.TranslateY = baseScreenY + ((pt.WorldY - _cameraY) * scale) - (4 * scale);
                pt.Visual.Opacity = Math.Clamp(1.0 - (pt.Elapsed / pt.Life), 0, 1);
            }

            double breath = _isJumping ? 0 : Math.Sin(_animTime * 3.5) * 0.03;
            double hopOffset = _perLetterHop * 8.0;
            _playerTransform.TranslateX = centerX + (_playerWorldX * scale) - ((PlayerWidth * scale) / 2.0);
            _playerTransform.TranslateY = baseScreenY + (((_playerWorldY - hopOffset) - _cameraY) * scale) - PlayerHeight;
            _playerTransform.ScaleX = _playerScaleX * scale * _playerFacing;
            _playerTransform.ScaleY = (_playerScaleY + breath) * scale;
            _playerTransform.Rotation = _playerRotation;

            foreach (var popup in _popups)
            {
                popup.Transform.ScaleX = scale;
                popup.Transform.ScaleY = scale;
                popup.Transform.TranslateX = centerX + (popup.WorldX * scale) - (10 * scale);
                popup.Transform.TranslateY = baseScreenY + ((popup.WorldY - _cameraY) * scale) - (PlayerHeight * scale) - (16 * scale) - (popup.Elapsed * 70 * scale);
            }
        }

        private void UpdateHud()
        {
            ScoreText.Text = $"Score: {_score}";
            BestScoreText.Text = $"Best: {Math.Max(_bestScore, _score)}";
            LevelText.Text = $"Level {_level} · {GetWorldName(_level)}";
            int wordsInLevel = _wordsTyped % WordsPerLevel;
            ProgressText.Text = $"{wordsInLevel}/{WordsPerLevel}";
            LevelProgressBar.Value = wordsInLevel;
            LevelProgressBar.Foreground = ProgressBarBrushes[_level % ProgressBarBrushes.Length];
            LivesText.Text = string.Concat(new string('❤', Math.Max(0, _lives))) + (_hasShield ? " 🛡️" : string.Empty);
            string doubleTag = _doubleScoreWordsLeft > 0 ? $" · ✨2×({_doubleScoreWordsLeft})" : string.Empty;
            StreakText.Text = (_streak >= 10 ? $"🌟 FEVER x{_streak}" : (_streak >= 3 ? $"🔥 x{_streak}" : string.Empty)) + doubleTag;

            if (_isPlaying && _timerStarted)
            {
                double minutes = Math.Max((DateTime.UtcNow - _startTime).TotalMinutes, 1.0 / 60.0);
                int wpm = (int)Math.Round((_correctKeystrokes / 5.0) / minutes);
                LiveWpmText.Text = $"{wpm} WPM";
            }
            else
            {
                LiveWpmText.Text = "0 WPM";
            }
        }

        private void UpdateTargetHighlight()
        {
            var target = GetPlatformByIndex(_activeTargetIndex);
            if (target is null)
            {
                return;
            }

            target.Box.BorderBrush = target.ThemeBorder;
            target.Box.Background = target.ThemeBg;
            target.Box.Opacity = 1.0;

            target.Label.Inlines.Clear();
            string typed = target.Word.Substring(0, _typedLength);

            if (typed.Length > 0)
            {
                target.Label.Inlines.Add(new Run
                {
                    Text = typed,
                    Foreground = _streak >= 10 ? AmberBrush : TypedGreenBrush
                });
            }

            if (_showErrorLetter && _typedLength < target.Word.Length)
            {
                target.Label.Inlines.Add(new Run
                {
                    Text = target.Word[_typedLength].ToString(),
                    Foreground = ErrorRedBrush
                });

                string rest = target.Word.Substring(_typedLength + 1);
                if (rest.Length > 0)
                {
                    target.Label.Inlines.Add(new Run
                    {
                        Text = rest,
                        Foreground = WhiteBrush
                    });
                }
            }
            else
            {
                string remaining = target.Word.Substring(_typedLength);
                if (remaining.Length > 0)
                {
                    target.Label.Inlines.Add(new Run
                    {
                        Text = remaining,
                        Foreground = WhiteBrush
                    });
                }
            }
        }

        private void Page_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Escape && _isPlaying)
            {
                if (_isPaused)
                {
                    CloseSettingsButton_Click(sender, e);
                }
                else
                {
                    SettingsButton_Click(sender, e);
                }
                e.Handled = true;
                return;
            }

            if (e.Key == VirtualKey.Enter && _isGameOver)
            {
                StartButton_Click(sender, e);
                e.Handled = true;
                return;
            }

            if (e.Key == VirtualKey.R && _isPaused)
            {
                StartButton_Click(sender, e);
                e.Handled = true;
                return;
            }

            if (!_isPlaying || _isPaused)
            {
                return;
            }

            if (e.Key >= VirtualKey.A && e.Key <= VirtualKey.Z)
            {
                // Note: checks Shift for future mixed-case support; for symbols, switch to CoreWindow/CharacterReceived.
                bool shiftDown = Microsoft.UI.Input.InputKeyboardSource
                    .GetKeyStateForCurrentThread(VirtualKey.Shift)
                    .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                char ch = (char)((shiftDown ? 'A' : 'a') + (e.Key - VirtualKey.A));
                HandleTypedChar(char.ToLowerInvariant(ch));
                e.Handled = true;
            }
            else if (e.Key >= VirtualKey.Number0 && e.Key <= VirtualKey.Number9)
            {
                char ch = (char)('0' + (e.Key - VirtualKey.Number0));
                HandleTypedChar(ch);
                e.Handled = true;
            }
            else if (e.Key >= VirtualKey.NumberPad0 && e.Key <= VirtualKey.NumberPad9)
            {
                char ch = (char)('0' + (e.Key - VirtualKey.NumberPad0));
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

            if (!_timerStarted)
            {
                _timerStarted = true;
                _startTime = DateTime.UtcNow;
                _wordStartTime = _startTime;
            }

            _totalKeystrokes++;

            if (ch == target.Word[_typedLength])
            {
                _showErrorLetter = false;
                _errorLockedForCurrentLetter = false;
                _correctKeystrokes++;
                _typedLength++;
                _perLetterHop = 1.0;

                if (_typedLength == target.Word.Length)
                {
                    CompleteCurrentWord(target);
                }
                else
                {
                    UpdateHud();
                    UpdateTargetHighlight();
                }
            }
            else if (!_errorLockedForCurrentLetter)
            {
                _errorLockedForCurrentLetter = true;
                LoseLife(target);
            }
        }

        private void LoseLife(Platform? target, string reason = "✕ Mistake!")
        {
            if (_mistakeCooldownTimer > 0)
            {
                return;
            }

            _mistakes++;
            _mistakeCooldownTimer = MistakeCooldown;
            _damageFlashOpacity = 0.85;

            if (_hasShield)
            {
                _hasShield = false;
                ShowScorePopup("Shield!", _playerWorldX, _playerWorldY);
            }
            else
            {
                _streak = 0;
                _lives--;
                ShowScorePopup("-1 ❤️", _playerWorldX, _playerWorldY);
            }

            UpdateHud();

            if (target is not null)
            {
                _showErrorLetter = true;
                _errorShakeTimer = 0.2;
                target.Box.BorderBrush = ErrorRedBrush;
                UpdateTargetHighlight();
                _flashTimer.Stop();
                _flashTimer.Start();
            }

            if (_lives <= 0)
            {
                _isPlaying = false;
                _isDying = true;
                _deathDelayTimer = 0.7;
                _errorShakeTimer = 0.35;
                _damageFlashOpacity = 0.9;
                _cameraBumpOffset = 10.0;
                LevelUpText.Text = reason;
                LevelUpText.Foreground = ErrorRedBrush;
                LevelUpCard.BorderBrush = ErrorRedBrush;
                LevelUpScale.ScaleX = 1.0;
                LevelUpScale.ScaleY = 1.0;
                LevelUpBanner.Opacity = 1.0;
                LevelUpBanner.Visibility = Visibility.Visible;
            }
        }

        private void FlashTimer_Tick(object? sender, object e)
        {
            _flashTimer.Stop();
            _showErrorLetter = false;
            var target = GetPlatformByIndex(_activeTargetIndex);
            if (_isPlaying && target is not null)
            {
                target.Box.BorderBrush = target.ThemeBorder;
                UpdateTargetHighlight();
            }
        }

        private void CompleteCurrentWord(Platform completed)
        {
            completed.Box.BorderBrush = completed.ThemeBorder;
            completed.Box.Background = completed.ThemeBg;
            completed.Box.Opacity = 0.72;
            completed.Label.Inlines.Clear();
            completed.Label.Text = "✓";
            completed.Label.Foreground = WhiteBrush;
            completed.Label.Opacity = 0.85;
            completed.Label.FontSize = 18;

            _wordsTyped++;
            _streak++;
            if (_streak > _bestStreak)
            {
                _bestStreak = _streak;
            }

            int multiplier = _streak >= 20 ? 4 : (_streak >= 10 ? 3 : (_streak >= 5 ? 2 : 1));
            int basePoints = (completed.Word.Length * 10) + ((_level - 1) * 5);
            double wordSeconds = (DateTime.UtcNow - _wordStartTime).TotalSeconds;
            int speedBonus = wordSeconds <= 1.2 ? 15 : (wordSeconds <= 2.0 ? 5 : 0);
            int points = (basePoints + speedBonus) * multiplier * (_hardModeEnabled ? 2 : 1) * (_doubleScoreWordsLeft > 0 ? 2 : 1);
            if (_doubleScoreWordsLeft > 0)
            {
                _doubleScoreWordsLeft--;
            }
            _wordStartTime = DateTime.UtcNow;

            string suffix = multiplier >= 3 ? " 🌟" : (speedBonus >= 15 ? " ⚡" : string.Empty);
            string popupText = $"+{points}{suffix}";

            if (completed.HasHeart)
            {
                completed.HasHeart = false;
                if (completed.HeartBadge is not null)
                {
                    completed.HeartBadge.Visibility = Visibility.Collapsed;
                }

                SpawnParticles(completed.OffsetX, completed.WorldY - 12, 10, ErrorRedBrush);
                if (_lives < StartingLives)
                {
                    _lives++;
                    popupText = $"+{points} ❤️";
                }
                else
                {
                    points += 20;
                    popupText = $"+{points}";
                }
            }
            else if (completed.HasShield)
            {
                completed.HasShield = false;
                if (completed.HeartBadge is not null)
                {
                    completed.HeartBadge.Visibility = Visibility.Collapsed;
                }

                _hasShield = true;
                _cameraBumpOffset = 6.0;
                SpawnParticles(completed.OffsetX, completed.WorldY - 12, 10, TargetBorderBrush);
                popupText = $"+{points} 🛡️";
            }
            else if (completed.HasFreeze)
            {
                completed.HasFreeze = false;
                if (completed.HeartBadge is not null)
                {
                    completed.HeartBadge.Visibility = Visibility.Collapsed;
                }

                _freezeTimer = 5.0;
                _cameraBumpOffset = 6.0;
                SpawnParticles(completed.OffsetX, completed.WorldY - 12, 10, TargetBorderBrush);
                popupText = $"+{points} ❄️ Freeze!";
            }
            else if (completed.HasDouble)
            {
                completed.HasDouble = false;
                if (completed.HeartBadge is not null)
                {
                    completed.HeartBadge.Visibility = Visibility.Collapsed;
                }

                _doubleScoreWordsLeft = 5;
                _cameraBumpOffset = 6.0;
                SpawnParticles(completed.OffsetX, completed.WorldY - 12, 10, AmberBrush);
                popupText = $"+{points} ✨ 2×!";
            }

            _score += points;
            _typedLength = 0;
            _showErrorLetter = false;
            _errorLockedForCurrentLetter = false;

            int newLevel = (_wordsTyped / WordsPerLevel) + 1;
            if (newLevel > _level)
            {
                _level = newLevel;
                _cameraBumpOffset = 8.0;
                ApplySkyTheme(_level, instant: true);
                var (newBg, newBorder) = GetPlatformTheme(_level);
                var newBgBrush = new SolidColorBrush(newBg);
                var newBorderBrush = new SolidColorBrush(newBorder);
                foreach (var p in _platforms)
                {
                    if (p.Index > completed.Index)
                    {
                        p.ThemeBg = newBgBrush;
                        p.ThemeBorder = newBorderBrush;
                        p.Box.Background = newBgBrush;
                        p.Box.BorderBrush = newBorderBrush;
                    }
                }
                LevelUpText.Text = $"Level {_level} · {GetWorldName(_level)}";
                LevelUpText.Foreground = AmberBrush;
                LevelUpCard.BorderBrush = AmberBrush;
                LevelUpBanner.Opacity = 0;
                LevelUpScale.ScaleX = 0.85;
                LevelUpScale.ScaleY = 0.85;
                LevelUpBanner.Visibility = Visibility.Visible;
                _skyTransitionElapsed = 0;
                _isSkyTransitioning = true;
            }

            _jumpQueue.Enqueue(completed);
            _targetCameraY = completed.WorldY;
            _activeTargetIndex++;
            ResetWordTimer();

            SpawnNextPlatform();
            CleanupOldPlatforms();

            UpdateHud();
            UpdateTargetHighlight();
            ShowScorePopup(popupText, completed.OffsetX, completed.WorldY);
        }

        private void CleanupOldPlatforms()
        {
            while (_platforms.Count > 10 && _platforms[0].Index < _activeTargetIndex - 4)
            {
                GameCanvas.Children.Remove(_platforms[0].Box);
                if (_platforms[0].HeartBadge is not null)
                {
                    GameCanvas.Children.Remove(_platforms[0].HeartBadge);
                }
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

            _animTime += dt;
            if (_errorShakeTimer > 0)
            {
                _errorShakeTimer = Math.Max(0, _errorShakeTimer - dt);
            }
            if (_mistakeCooldownTimer > 0)
            {
                _mistakeCooldownTimer = Math.Max(0, _mistakeCooldownTimer - dt);
            }
            if (_damageFlashOpacity > 0)
            {
                _damageFlashOpacity = Math.Max(0, _damageFlashOpacity - (dt * 2.5));
                DamageFlash.Opacity = _damageFlashOpacity;
            }
            if (_perLetterHop > 0)
            {
                _perLetterHop = Math.Max(0, _perLetterHop - (dt * 7.5));
            }

            if (_hardModeEnabled && _isPlaying && _timerStarted && !_isSkyTransitioning && !_isGameOver)
            {
                if (_freezeTimer > 0)
                {
                    _freezeTimer = Math.Max(0, _freezeTimer - dt);
                    _timerBar.Foreground = TargetBorderBrush;
                }
                else
                {
                    _wordTimer -= dt;
                    double ratio = Math.Clamp(_wordTimer / Math.Max(0.1, _wordTimeLimit), 0, 1);
                    var timerBrush = ratio > 0.5 ? TypedGreenBrush : (ratio > 0.25 ? AmberBrush : ErrorRedBrush);
                    _timerBar.Value = ratio;
                    _timerBar.Foreground = timerBrush;

                    if (_wordTimer <= 0)
                    {
                        var target = GetPlatformByIndex(_activeTargetIndex);
                        LoseLife(target, "⏰ Time's Up!");
                        ResetWordTimer();
                    }
                }
            }

            if (_isDying)
            {
                _deathDelayTimer -= dt;
                double t = Math.Clamp(1.0 - (_deathDelayTimer / 0.7), 0, 1);
                _playerRotation = _playerFacing * 28.0 * t;
                if (_playerEye is not null)
                {
                    _playerEye.Fill = ErrorRedBrush;
                }
                if (_deathDelayTimer <= 0)
                {
                    _isDying = false;
                    EndGame();
                }
            }
            else if (_isGameOver && _gameOverFadeElapsed < 0.2)
            {
                _gameOverFadeElapsed += dt;
                GameOverOverlay.Opacity = Math.Clamp(_gameOverFadeElapsed / 0.2, 0, 1);
            }

            if (_isSkyTransitioning)
            {
                _skyTransitionElapsed += dt;
                double t = Math.Clamp(_skyTransitionElapsed / SkyCrossfadeDuration, 0.0, 1.0);

                // Smooth entry (0–20%) and exit (75–100%) for the compact Level Up card only
                double bannerOpacity;
                double bannerScale;
                if (t < 0.20)
                {
                    double p = t / 0.20;
                    bannerOpacity = p;
                    bannerScale = 0.85 + (0.15 * p);
                }
                else if (t > 0.75)
                {
                    double p = (t - 0.75) / 0.25;
                    bannerOpacity = 1.0 - p;
                    bannerScale = 1.0 + (0.05 * p);
                }
                else
                {
                    bannerOpacity = 1.0;
                    bannerScale = 1.0;
                }
                LevelUpBanner.Opacity = bannerOpacity;
                LevelUpScale.ScaleX = bannerScale;
                LevelUpScale.ScaleY = bannerScale;

                if (t >= 1.0)
                {
                    _isSkyTransitioning = false;
                    LevelUpBanner.Opacity = 0;
                    LevelUpBanner.Visibility = Visibility.Collapsed;
                }
            }

            if (!_isJumping && _jumpQueue.Count > 0)
            {
                _jumpTarget = _jumpQueue.Dequeue();
                _isJumping = true;
                _jumpElapsed = 0;
                _jumpStartX = _playerWorldX;
                _jumpStartY = _playerWorldY;
                double jumpDir = Math.Sign(_jumpTarget.OffsetX - _jumpStartX);
                if (jumpDir != 0)
                {
                    _playerFacing = jumpDir;
                }
                SpawnParticles(_playerWorldX, _playerWorldY, 6, WhiteBrush);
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
                    _cameraBumpOffset = 4.0;
                    _landSquashTimer = 0.14;
                    _playerRotation = 0;
                    _isJumping = false;
                    _jumpTarget.Box.Opacity = 1.0;
                    SpawnParticles(_playerWorldX, _playerWorldY, 7, TypedGreenBrush);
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
            if (_cameraBumpOffset > 0.05)
            {
                _cameraBumpOffset *= (1.0 - Math.Clamp(dt * 12.0, 0, 1));
            }
            else
            {
                _cameraBumpOffset = 0;
            }

            if (_playerEye is not null)
            {
                _blinkTimer -= dt;
                bool isBlinking = _blinkTimer <= 0.12;
                if (_blinkTimer <= 0)
                {
                    _blinkTimer = 2.8 + (_random.NextDouble() * 2.5);
                }
                _playerEye.Height = isBlinking ? 1.5 : 5;
                _playerEye.Fill = _errorShakeTimer > 0
                    ? ErrorRedBrush
                    : (_streak >= 10 ? AmberBrush : TypedGreenBrush);
            }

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

            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var popup = _popups[i];
                popup.Elapsed += dt;
                if (popup.Elapsed >= 0.7)
                {
                    GameCanvas.Children.Remove(popup.Visual);
                    _popups.RemoveAt(i);
                }
                else
                {
                    popup.Visual.Opacity = 1.0 - (popup.Elapsed / 0.7);
                }
            }

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var pt = _particles[i];
                pt.Elapsed += dt;
                if (pt.Elapsed >= pt.Life)
                {
                    GameCanvas.Children.Remove(pt.Visual);
                    _particles.RemoveAt(i);
                }
                else
                {
                    pt.WorldX += pt.Vx * dt;
                    pt.WorldY += pt.Vy * dt;
                    pt.Vy += 180 * dt;
                }
            }

            RenderScene();
        }

        private void SpawnParticles(double worldX, double worldY, int count, Brush brush)
        {
            int allowed = Math.Min(count, Math.Max(0, MaxActiveParticles - _particles.Count));
            for (int i = 0; i < allowed; i++)
            {
                var transform = new CompositeTransform();
                var dot = new Microsoft.UI.Xaml.Shapes.Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = brush,
                    IsHitTestVisible = false,
                    RenderTransform = transform
                };

                double angle = -Math.PI * _random.NextDouble();
                double speed = 55 + (_random.NextDouble() * 85);
                GameCanvas.Children.Add(dot);
                _particles.Add(new Particle(
                    dot,
                    transform,
                    worldX,
                    worldY,
                    Math.Cos(angle) * speed,
                    Math.Sin(angle) * speed - 20,
                    0.35 + (_random.NextDouble() * 0.2)));
            }
        }

        private void ShowScorePopup(string text, double worldX, double worldY)
        {
            var transform = new CompositeTransform();
            var visual = new TextBlock
            {
                Text = text,
                FontSize = 20,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = TypedGreenBrush,
                IsHitTestVisible = false,
                RenderTransform = transform
            };

            GameCanvas.Children.Add(visual);
            _popups.Add(new FloatingPopup(visual, transform, worldX, worldY));
        }

        private void EndGame()
        {
            _isPlaying = false;
            _isGameOver = true;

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
                _hardModeEnabled ? $"Level {_level} (Hard)" : $"Level {_level}",
                DateTime.UtcNow));

            FinalScoreText.Text = _score.ToString();
            FinalWordsText.Text = _wordsTyped.ToString();
            FinalLevelText.Text = _level.ToString();
            FinalWpmText.Text = wpm.ToString();
            FinalAccuracyText.Text = $"{accuracy}%";
            FinalBestStreakText.Text = _bestStreak.ToString();
            FinalMistakesText.Text = $"Mistakes: {_mistakes}";
            FinalModeText.Text = _hardModeEnabled ? "Mode: Hard (2×)" : "Mode: Normal";
            var topScores = HighScoreService.Load().Take(5).ToList();
            LeaderboardText.Text = topScores.Count > 0
                ? string.Join("\n", topScores.Select((s, i) => $"{i + 1}. {s.Score} pts · {s.Wpm} WPM ({s.Difficulty})"))
                : "No scores yet";
            NewRecordBadge.Visibility = isNewRecord ? Visibility.Visible : Visibility.Collapsed;
            LevelUpBanner.Visibility = Visibility.Collapsed;
            LevelUpBanner.Opacity = 0;
            _gameOverFadeElapsed = 0;
            GameOverOverlay.Opacity = 0;
            GameOverOverlay.Visibility = Visibility.Visible;
        }

        private sealed class Platform
        {
            public Platform(int index, string word, double offsetX, double worldY, double width, Border box, TextBlock label, CompositeTransform transform, Brush themeBorder, Brush themeBg, bool hasHeart = false, bool hasShield = false, bool hasFreeze = false, bool hasDouble = false, TextBlock? heartBadge = null, CompositeTransform? badgeTransform = null)
            {
                Index = index;
                Word = word;
                OffsetX = offsetX;
                WorldY = worldY;
                Width = width;
                Box = box;
                Label = label;
                Transform = transform;
                ThemeBorder = themeBorder;
                ThemeBg = themeBg;
                HasHeart = hasHeart;
                HasShield = hasShield;
                HasFreeze = hasFreeze;
                HasDouble = hasDouble;
                HeartBadge = heartBadge;
                BadgeTransform = badgeTransform;
            }

            public int Index { get; }
            public string Word { get; }
            public double OffsetX { get; }
            public double WorldY { get; }
            public double Width { get; }
            public double DipOffset { get; set; }
            public Border Box { get; }
            public TextBlock Label { get; }
            public CompositeTransform Transform { get; }
            public Brush ThemeBorder { get; set; }
            public Brush ThemeBg { get; set; }
            public bool HasHeart { get; set; }
            public bool HasShield { get; set; }
            public bool HasFreeze { get; set; }
            public bool HasDouble { get; set; }
            public TextBlock? HeartBadge { get; }
            public CompositeTransform? BadgeTransform { get; }
        }

        private sealed class ParallaxItem
        {
            public ParallaxItem(FrameworkElement visual, CompositeTransform transform, double baseX, double baseY, double factor, double phase, double baseOpacity)
            {
                Visual = visual;
                Transform = transform;
                BaseX = baseX;
                BaseY = baseY;
                Factor = factor;
                Phase = phase;
                BaseOpacity = baseOpacity;
            }

            public FrameworkElement Visual { get; }
            public CompositeTransform Transform { get; }
            public double BaseX { get; }
            public double BaseY { get; }
            public double Factor { get; }
            public double Phase { get; }
            public double BaseOpacity { get; }
        }

        private sealed class Particle
        {
            public Particle(FrameworkElement visual, CompositeTransform transform, double worldX, double worldY, double vx, double vy, double life)
            {
                Visual = visual;
                Transform = transform;
                WorldX = worldX;
                WorldY = worldY;
                Vx = vx;
                Vy = vy;
                Life = life;
            }

            public FrameworkElement Visual { get; }
            public CompositeTransform Transform { get; }
            public double WorldX { get; set; }
            public double WorldY { get; set; }
            public double Vx { get; set; }
            public double Vy { get; set; }
            public double Life { get; }
            public double Elapsed { get; set; }
        }

        private sealed class FloatingPopup
        {
            public FloatingPopup(TextBlock visual, CompositeTransform transform, double worldX, double worldY)
            {
                Visual = visual;
                Transform = transform;
                WorldX = worldX;
                WorldY = worldY;
            }

            public TextBlock Visual { get; }
            public CompositeTransform Transform { get; }
            public double WorldX { get; }
            public double WorldY { get; }
            public double Elapsed { get; set; }
        }
    }
}
