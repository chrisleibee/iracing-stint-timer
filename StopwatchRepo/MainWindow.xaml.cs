using IRSDKSharper;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Interop;

namespace DBASEnduranceStintTimer
{
    public partial class MainWindow : Window
    {
        private readonly IRacingSdk _irsdk = new IRacingSdk();

        private readonly Stopwatch _stopwatch = new Stopwatch();
        private readonly DispatcherTimer _uiTimer = new DispatcherTimer();

        private bool _lastOnPitRoad = true;
        private bool _isRunning = false;

        private int _stintCount = 0;

        // Stop only once per pit visit when you actually stop (speed == 0)
        private bool _stoppedThisPitVisit = false;

        // ============================
        // LOCK / UNLOCK (CLICK-THROUGH)
        // ============================
        private bool _isLocked = true; // start locked (click-through)

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TOOLWINDOW = 0x80;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        // ============================
        // GLOBAL HOTKEY (Ctrl+Shift+Alt+U)
        // ============================
        private const int WM_HOTKEY = 0x0312;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const int HOTKEY_ID_LOCKTOGGLE = 9001;

        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;

        private const uint VK_U = 0x55;

        private HwndSource? _hwndSource;

        // ============================
        // RESIZE HIT-TEST (bottom only, when unlocked)
        // ============================
        private const int WM_NCHITTEST = 0x0084;
        private const int HTCLIENT = 1;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        private const int ResizeGrip = 10; // px

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        public MainWindow()
        {
            InitializeComponent();

            // --- UI refresh timer (smooth clock) ---
            _uiTimer.Interval = TimeSpan.FromMilliseconds(16);
            _uiTimer.Tick += (_, __) => UpdateTimeText();
            _uiTimer.Start();

            // --- IRSDK events ---
            _irsdk.OnConnected += () => Debug.WriteLine("iRacing connected");
            _irsdk.OnDisconnected += () => Debug.WriteLine("iRacing disconnected");
            _irsdk.OnException += ex => Debug.WriteLine("IRSDK Exception: " + ex);
            _irsdk.OnTelemetryData += OnTelemetryData;

            _irsdk.Start();

            StatusText.Text = "Waiting for iRacing…";

            // Optional focused hotkeys
            KeyDown += MainWindow_KeyDown;

            // Set initial lock UI
            UpdateLockUi();
        }

        // ============================
        // Telemetry
        // ============================
        private void OnTelemetryData()
        {
            try
            {
                bool onPitRoad = _irsdk.Data.GetBool("OnPitRoad");
                float speed = _irsdk.Data.GetFloat("Speed");

                // Pit OUT → START
                if (_lastOnPitRoad && !onPitRoad && !_isRunning)
                {
                    StartStint();
                }

                // Reset "stopped" gate when you leave pit road
                if (_lastOnPitRoad && !onPitRoad)
                {
                    _stoppedThisPitVisit = false;
                }

                // Pit IN → STOP only when actually stopped (speed ~ 0) and only once per pit visit
                if (onPitRoad && _isRunning && !_stoppedThisPitVisit && speed <= 0.05f)
                {
                    _stoppedThisPitVisit = true;
                    StopStint();
                }

                _lastOnPitRoad = onPitRoad;

                Dispatcher.BeginInvoke(() =>
                {
                    StatusText.Text = _isRunning
                        ? "RUNNING"
                        : onPitRoad ? "IN PITS" : "READY";
                });
            }
            catch { }
        }

        // ============================
        // Stopwatch / Stints
        // ============================
        private void StartStint()
        {
            _stopwatch.Restart();
            _isRunning = true;
            Debug.WriteLine("AUTO: START");
        }

        private void StopStint()
        {
            _stopwatch.Stop();
            _isRunning = false;

            _stintCount++;

            var t = _stopwatch.Elapsed;
            string text = $"Stint {_stintCount} — {(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds:000}";

            Dispatcher.BeginInvoke(() =>
            {
                StintsPanel.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = text,
                    Foreground = System.Windows.Media.Brushes.White,
                    FontSize = 14,
                    Margin = new Thickness(2)
                });
            });

            Debug.WriteLine(text);
        }

        private void UpdateTimeText()
        {
            var t = _stopwatch.Elapsed;
            TimeText.Text = $"{(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds:000}";
        }

        // ============================
        // Optional focused hotkeys
        // ============================
        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space)
            {
                if (_isRunning) StopStint();
                else StartStint();
            }
            else if (e.Key == Key.R)
            {
                _stopwatch.Reset();
                _isRunning = false;
                StintsPanel.Children.Clear();
                _stintCount = 0;
                _stoppedThisPitVisit = false;
            }
            else if (e.Key == Key.Escape)
            {
                Close();
            }
        }

        // ============================
        // Close button (ONLY when unlocked)
        // ============================
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        // ============================
        // Lock / Unlock behavior
        // ============================
        private void ToggleLock()
        {
            _isLocked = !_isLocked;
            ApplyClickThroughState();
            UpdateLockUi();
        }

        private void UpdateLockUi()
        {
            if (LockStateText != null)
                LockStateText.Text = _isLocked ? "🔒" : "🔓";
            if (LockHotkeyText != null)
                LockHotkeyText.Text = "Ctrl + Shift + Alt + U";

            if (CloseButton != null)
            {
                CloseButton.Visibility = _isLocked ? Visibility.Collapsed : Visibility.Visible;
                CloseButton.IsHitTestVisible = !_isLocked;
            }
        }

        private void ApplyClickThroughState()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);

            // Always keep these
            exStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW;

            if (_isLocked)
                exStyle |= WS_EX_TRANSPARENT;     // click-through
            else
                exStyle &= ~WS_EX_TRANSPARENT;    // clickable

            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Only allow dragging when unlocked
            if (!_isLocked && e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        // ============================
        // Source init: apply styles + register global hotkey + hook WndProc
        // ============================
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            ApplyClickThroughState();

            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);

                var hwnd = new WindowInteropHelper(this).Handle;

                // Ctrl + Shift + Alt + U
                RegisterHotKey(hwnd, HOTKEY_ID_LOCKTOGGLE, MOD_CONTROL | MOD_SHIFT | MOD_ALT, VK_U);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_ID_LOCKTOGGLE)
                {
                    ToggleLock();
                    handled = true;
                    return IntPtr.Zero;
                }
            }

            // Enable resize ONLY when unlocked. Bottom edge + bottom corners only.
            if (msg == WM_NCHITTEST && !_isLocked)
            {
                if (GetCursorPos(out POINT p))
                {
                    var screenPoint = new Point(p.X, p.Y);
                    var clientPoint = PointFromScreen(screenPoint);

                    double w = ActualWidth;
                    double h = ActualHeight;

                    if (w > 0 && h > 0)
                    {
                        bool onBottom = clientPoint.Y >= h - ResizeGrip;

                        if (onBottom)
                        {
                            if (clientPoint.X <= ResizeGrip)
                            {
                                handled = true;
                                return (IntPtr)HTBOTTOMLEFT;
                            }
                            if (clientPoint.X >= w - ResizeGrip)
                            {
                                handled = true;
                                return (IntPtr)HTBOTTOMRIGHT;
                            }

                            handled = true;
                            return (IntPtr)HTBOTTOM;
                        }
                    }
                }

                // Let WPF handle everything else (buttons, text, etc.)
                handled = false;
                return (IntPtr)HTCLIENT;
            }

            return IntPtr.Zero;
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);

            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                UnregisterHotKey(hwnd, HOTKEY_ID_LOCKTOGGLE);
            }
            catch { }

            try { _irsdk.Stop(); } catch { }
        }
    }
}
