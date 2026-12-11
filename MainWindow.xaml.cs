using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Media;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DesktopClock.Models;
using DesktopClock.Services;
using Forms = System.Windows.Forms;

namespace DesktopClock
{
    public class CityDisplayItem : INotifyPropertyChanged
    {
        private string _cityName;
        private string _timeText;
        private string _dayDiff;

        public string TimeZoneId { get; set; }

        public string CityName
        {
            get { return _cityName; }
            set { _cityName = value; OnPropertyChanged("CityName"); }
        }

        public string TimeText
        {
            get { return _timeText; }
            set { _timeText = value; OnPropertyChanged("TimeText"); }
        }

        public string DayDiff
        {
            get { return _dayDiff; }
            set { _dayDiff = value; OnPropertyChanged("DayDiff"); }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public class TodoDisplayItem : INotifyPropertyChanged
    {
        private string _text;
        private bool _isDone;

        public string Text
        {
            get { return _text; }
            set { _text = value; OnPropertyChanged("Text"); }
        }

        public bool IsDone
        {
            get { return _isDone; }
            set
            {
                _isDone = value;
                OnPropertyChanged("IsDone");
                OnPropertyChanged("TextBrush");
                OnPropertyChanged("TextDecoration");
            }
        }

        public System.Windows.Media.Brush TextBrush
        {
            get
            {
                return _isDone
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(224, 242, 254));
            }
        }

        public TextDecorationCollection TextDecoration
        {
            get { return _isDone ? TextDecorations.Strikethrough : null; }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public class StickyDisplayItem
    {
        public string Content { get; set; }
        public string UpdatedText { get; set; }
        public System.Windows.Media.Brush AccentBrush { get; set; }
    }

    public class CountdownDisplayItem : INotifyPropertyChanged
    {
        private string _title;
        private string _remainingText;

        public string Title
        {
            get { return _title; }
            set { _title = value; OnPropertyChanged("Title"); }
        }

        public string RemainingText
        {
            get { return _remainingText; }
            set { _remainingText = value; OnPropertyChanged("RemainingText"); }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public partial class MainWindow : Window
    {
        private static readonly CultureInfo ZhCn = new CultureInfo("zh-CN");

        private AppConfig _config;
        private TimeSpan _ntpOffset = TimeSpan.Zero;
        private bool _hasNtpSynced = false;

        private DispatcherTimer _clockTimer;
        private DispatcherTimer _ntpTimer;
        private DispatcherTimer _monitorTimer;
        private DispatcherTimer _weatherTimer;
        private DispatcherTimer _edgeTimer;
        private DispatcherTimer _noteSaveTimer;
        private DispatcherTimer _stickyDebounceTimer;
        private DispatcherTimer _reminderTimer;
        private DispatcherTimer _flashTimer;
        private FileSystemWatcher _stickyWatcher;

        private readonly SystemMonitorService _monitorService = new SystemMonitorService();
        private bool _tempUnlockedForQuickNote = false;

        // Active countdown / Pomodoro state
        private bool _timerRunning = false;
        private DateTime _timerEndUtc;
        private double _timerTotalSeconds = 1;
        private int _timerPlannedMinutes = 0;

        // Inline HH:mm reminder & undo state
        private static readonly Regex InlineTimeRegex = new Regex(@"\b([01]?\d|2[0-3]):([0-5]\d)\b", RegexOptions.Compiled);
        private readonly HashSet<string> _triggeredRemindersToday = new HashSet<string>();
        private string _lastReminderDateKey = "";
        private int _flashTicksLeft = 0;

        private List<TodoItem> _undoSnapshot = null;
        private DispatcherTimer _undoExpireTimer;
        private bool _bannerIsUndo = false;

        // UI change-detection caches to avoid redundant layout/text updates
        private string _lastMainTimeStr = "";
        private string _lastMsStr = "";
        private string _lastDateStr = "";
        private DateTime? _lastNtpSyncLocal = null;
        private bool _highNtpOffset = false;

        private enum DockEdge { None, Left, Right, Top }
        private DockEdge _dockEdge = DockEdge.None;
        private bool _isEdgeHidden = false;
        private bool _isContextMenuOpen = false;
        private DateTime _mouseLeftWindowAt = DateTime.MinValue;
        private const double EdgeSnapThreshold = 16.0;
        private const double EdgePeekPixels = 6.0;

        private Forms.NotifyIcon _trayIcon;
        private System.Drawing.Icon _generatedIcon;
        private HwndSource _hwndSource;
        private bool _isExiting = false;
        private bool _isLoadingUi = false;

        private readonly ObservableCollection<CityDisplayItem> _cityItems = new ObservableCollection<CityDisplayItem>();
        private readonly ObservableCollection<TodoDisplayItem> _todoItems = new ObservableCollection<TodoDisplayItem>();
        private readonly ObservableCollection<StickyDisplayItem> _stickyItems = new ObservableCollection<StickyDisplayItem>();
        private readonly ObservableCollection<CountdownDisplayItem> _countdownItems = new ObservableCollection<CountdownDisplayItem>();

        public MainWindow()
        {
            InitializeComponent();
            CitiesItemsControl.ItemsSource = _cityItems;
            TodoItemsControl.ItemsSource = _todoItems;
            StickyItemsControl.ItemsSource = _stickyItems;
            CountdownsItemsControl.ItemsSource = _countdownItems;

            _config = ConfigService.Load();
            ApplyConfigToUi();
            InitTimers();
            InitStickyWatcher();
            InitTrayIcon();

            SourceInitialized += MainWindow_SourceInitialized;
            Closing += MainWindow_Closing;
            Loaded += MainWindow_Loaded;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshClockDisplay();
            TriggerNtpSyncAsync();
            if (_config.ShowWeather)
            {
                TriggerWeatherSyncAsync();
            }
            if (_config.ShowSystemMonitor)
            {
                RefreshSystemMonitor();
            }
            RefreshStickyNotesAsync();
            UpdateDockEdgeFromPosition();
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }

            Win32Helper.RegisterHotKey(hwnd, Win32Helper.HOTKEY_ID_TOGGLE_LOCK,
                Win32Helper.MOD_CONTROL | Win32Helper.MOD_ALT, Win32Helper.VK_L);
            Win32Helper.RegisterHotKey(hwnd, Win32Helper.HOTKEY_ID_QUICK_NOTE,
                Win32Helper.MOD_CONTROL | Win32Helper.MOD_ALT, Win32Helper.VK_N);

            ApplyWindowStyles();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Win32Helper.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == Win32Helper.HOTKEY_ID_TOGGLE_LOCK)
                {
                    _tempUnlockedForQuickNote = false;
                    ToggleClickThrough();
                    handled = true;
                }
                else if (id == Win32Helper.HOTKEY_ID_QUICK_NOTE)
                {
                    ActivateQuickNote();
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void ApplyConfigToUi()
        {
            _isLoadingUi = true;
            try
            {
                if (_config.Left >= 0 && _config.Top >= 0)
                {
                    Left = _config.Left;
                    Top = _config.Top;
                }
                else
                {
                    Left = SystemParameters.WorkArea.Right - Width - 24;
                    Top = 24;
                }

                Topmost = _config.Topmost;
                ApplyOpacityVisual(_config.Opacity);
                MillisecondText.Visibility = _config.ShowMilliseconds ? Visibility.Visible : Visibility.Collapsed;
                SystemMonitorBar.Visibility = _config.ShowSystemMonitor ? Visibility.Visible : Visibility.Collapsed;
                WeatherCapsule.Visibility = _config.ShowWeather ? Visibility.Visible : Visibility.Collapsed;

                NoteTextBox.Text = _config.NoteText ?? "";
                UpdateNotePlaceholder();
                RebuildTodoItems();
                ApplyNoteTabAndCollapseState();
                RebuildCityItems();
                RebuildCountdownItems();
                ApplyViewMode();
                ApplyTheme();
                UpdateLockVisual();
            }
            finally
            {
                _isLoadingUi = false;
            }
        }

        private void ApplyOpacityVisual(double opacity)
        {
            byte alpha = (byte)Math.Round(Math.Max(0.2, Math.Min(1.0, opacity)) * 255);
            string theme = _config.ThemeName ?? "TechBlue";
            var brush = new LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(1, 1);

            if (theme == "DarkMinimal")
            {
                brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(alpha, 18, 20, 26), 0.0));
                brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(alpha, 26, 29, 38), 1.0));
            }
            else if (theme == "PaperLight")
            {
                brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(alpha, 241, 245, 249), 0.0));
                brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(alpha, 226, 232, 240), 1.0));
            }
            else
            {
                brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(alpha, 7, 23, 46), 0.0));
                brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(alpha, 13, 40, 77), 0.55));
                brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(alpha, 8, 30, 59), 1.0));
            }
            RootBorder.Background = brush;
        }

        private void ApplyTheme()
        {
            ApplyOpacityVisual(_config.Opacity);
            string theme = _config.ThemeName ?? "TechBlue";
            bool isLight = theme == "PaperLight";

            MainTimeText.Foreground = isLight
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 249, 255));
            DateText.Foreground = isLight
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 65, 85))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(186, 230, 253));
            MillisecondText.Foreground = isLight
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(2, 132, 199))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 229, 255));
            NoteTextBox.Foreground = isLight
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 41, 59))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(224, 242, 254));
            UpdateLockVisual();
        }

        private void ApplyViewMode()
        {
            string mode = _config.ViewMode ?? "Full";
            if (mode == "Compact")
            {
                ExtraInfoContainer.Visibility = Visibility.Collapsed;
                NotesSectionPanel.Visibility = Visibility.Collapsed;
            }
            else if (mode == "Standard")
            {
                ExtraInfoContainer.Visibility = Visibility.Visible;
                NotesSectionPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                ExtraInfoContainer.Visibility = Visibility.Visible;
                NotesSectionPanel.Visibility = Visibility.Visible;
            }
        }

        private void ApplyWindowStyles()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            Win32Helper.SetWindowExStyle(hwnd, _config.ClickThrough, true);
        }

        private void UpdateLockVisual()
        {
            if (_config.ClickThrough)
            {
                BtnLock.Content = "🔒";
                RootBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(170, 0, 229, 255));
                NoteTextBox.IsReadOnly = true;
                NoteTextBox.IsHitTestVisible = false;
                TodoInputBox.IsReadOnly = true;
                TodoInputBox.IsHitTestVisible = false;
            }
            else
            {
                BtnLock.Content = "🔓";
                RootBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 56, 189, 248));
                NoteTextBox.IsReadOnly = false;
                NoteTextBox.IsHitTestVisible = true;
                TodoInputBox.IsReadOnly = false;
                TodoInputBox.IsHitTestVisible = true;
            }
            UpdateNtpLabel(_hasNtpSynced ? null : "● 本地时间");
        }

        private void RebuildCityItems()
        {
            _cityItems.Clear();
            if (_config.Cities == null) return;

            int limit = _config.MaxDisplayCities;
            for (int i = 0; i < _config.Cities.Count; i++)
            {
                CityTimeZone c = _config.Cities[i];
                if (c.Enabled)
                {
                    if (limit > 0 && _cityItems.Count >= limit)
                    {
                        break;
                    }
                    _cityItems.Add(new CityDisplayItem
                    {
                        CityName = c.DisplayName,
                        TimeZoneId = c.TimeZoneId,
                        TimeText = "--:--",
                        DayDiff = ""
                    });
                }
            }
            CitiesItemsControl.Visibility = _cityItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void InitTimers()
        {
            _clockTimer = new DispatcherTimer(DispatcherPriority.Render);
            _clockTimer.Interval = TimeSpan.FromMilliseconds(_config.ShowMilliseconds ? 33 : 250);
            _clockTimer.Tick += delegate { RefreshClockDisplay(); };
            _clockTimer.Start();

            _ntpTimer = new DispatcherTimer();
            _ntpTimer.Interval = TimeSpan.FromMinutes(10);
            _ntpTimer.Tick += delegate { TriggerNtpSyncAsync(); };
            _ntpTimer.Start();

            _monitorTimer = new DispatcherTimer();
            _monitorTimer.Interval = TimeSpan.FromSeconds(1);
            _monitorTimer.Tick += delegate { RefreshSystemMonitor(); };
            _monitorTimer.Start();

            _weatherTimer = new DispatcherTimer();
            _weatherTimer.Interval = TimeSpan.FromMinutes(30);
            _weatherTimer.Tick += delegate
            {
                if (_config.ShowWeather) TriggerWeatherSyncAsync();
            };
            _weatherTimer.Start();

            _edgeTimer = new DispatcherTimer();
            _edgeTimer.Interval = TimeSpan.FromMilliseconds(120);
            _edgeTimer.Tick += delegate { CheckEdgeAutoHide(); };
            _edgeTimer.Start();

            _noteSaveTimer = new DispatcherTimer();
            _noteSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
            _noteSaveTimer.Tick += delegate
            {
                _noteSaveTimer.Stop();
                SaveCurrentConfig();
            };

            _stickyDebounceTimer = new DispatcherTimer();
            _stickyDebounceTimer.Interval = TimeSpan.FromMilliseconds(600);
            _stickyDebounceTimer.Tick += delegate
            {
                _stickyDebounceTimer.Stop();
                RefreshStickyNotesAsync();
            };

            _reminderTimer = new DispatcherTimer();
            _reminderTimer.Interval = TimeSpan.FromSeconds(10);
            _reminderTimer.Tick += delegate { CheckInlineReminders(); };
            _reminderTimer.Start();

            _flashTimer = new DispatcherTimer();
            _flashTimer.Interval = TimeSpan.FromMilliseconds(400);
            _flashTimer.Tick += delegate { StepAlertFlash(); };

            _undoExpireTimer = new DispatcherTimer();
            _undoExpireTimer.Interval = TimeSpan.FromSeconds(5);
            _undoExpireTimer.Tick += delegate
            {
                _undoExpireTimer.Stop();
                _undoSnapshot = null;
                if (_bannerIsUndo)
                {
                    _bannerIsUndo = false;
                    AlertBanner.Visibility = Visibility.Collapsed;
                }
            };
        }

        private void InitStickyWatcher()
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Packages\Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe\LocalState");
                if (!Directory.Exists(dir)) return;

                _stickyWatcher = new FileSystemWatcher(dir, "plum.sqlite*");
                _stickyWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                _stickyWatcher.Changed += delegate { Dispatcher.BeginInvoke(new Action(ScheduleStickyRefresh)); };
                _stickyWatcher.Created += delegate { Dispatcher.BeginInvoke(new Action(ScheduleStickyRefresh)); };
                _stickyWatcher.EnableRaisingEvents = true;
            }
            catch
            {
                // Ignore if Sticky Notes folder is inaccessible.
            }
        }

        private void ScheduleStickyRefresh()
        {
            if (_stickyDebounceTimer == null) return;
            _stickyDebounceTimer.Stop();
            _stickyDebounceTimer.Start();
        }

        private void RefreshClockDisplay()
        {
            DateTime accurateUtc = DateTime.UtcNow.Add(_ntpOffset);
            DateTime primaryNow = accurateUtc.ToLocalTime();
            string primaryCityLabel = string.IsNullOrEmpty(_config.PrimaryCityName) ? "本地时间" : _config.PrimaryCityName;

            if (!string.IsNullOrEmpty(_config.PrimaryTimeZoneId))
            {
                try
                {
                    TimeZoneInfo primaryTz = TimeZoneInfo.FindSystemTimeZoneById(_config.PrimaryTimeZoneId);
                    primaryNow = TimeZoneInfo.ConvertTimeFromUtc(accurateUtc, primaryTz);
                }
                catch
                {
                    primaryCityLabel = "本地时间";
                }
            }

            string timeStr = primaryNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (timeStr != _lastMainTimeStr)
            {
                _lastMainTimeStr = timeStr;
                MainTimeText.Text = timeStr;
            }

            if (_config.ShowMilliseconds)
            {
                string msStr = "." + primaryNow.ToString("fff", CultureInfo.InvariantCulture);
                if (msStr != _lastMsStr)
                {
                    _lastMsStr = msStr;
                    MillisecondText.Text = msStr;
                }
            }

            string lunarPart = _config.ShowLunar ? (" · " + LunarService.GetLunarDateText(primaryNow)) : "";
            string dateStr = primaryNow.ToString("yyyy年M月d日 dddd", ZhCn) + lunarPart + " · " + primaryCityLabel;
            if (dateStr != _lastDateStr)
            {
                _lastDateStr = dateStr;
                DateText.Text = dateStr;
            }

            UpdateActiveTimerDisplay(accurateUtc);
            UpdateCountdownsDisplay(accurateUtc.ToLocalTime());

            for (int i = 0; i < _cityItems.Count; i++)
            {
                CityDisplayItem item = _cityItems[i];
                try
                {
                    TimeZoneInfo tz = TimeZoneInfo.FindSystemTimeZoneById(item.TimeZoneId);
                    DateTime cityNow = TimeZoneInfo.ConvertTimeFromUtc(accurateUtc, tz);
                    item.TimeText = cityNow.ToString("HH:mm", CultureInfo.InvariantCulture);

                    int dayDelta = (cityNow.Date - primaryNow.Date).Days;
                    if (dayDelta > 0) item.DayDiff = "+" + dayDelta + "天";
                    else if (dayDelta < 0) item.DayDiff = dayDelta + "天";
                    else item.DayDiff = "";
                }
                catch
                {
                    item.TimeText = "N/A";
                    item.DayDiff = "";
                }
            }
        }

        private async void TriggerNtpSyncAsync()
        {
            NtpStatusText.Text = "● 正在 NTP 校时...";
            NtpStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));

            NtpSyncResult result = await NtpService.SyncAsync();
            if (result.Success)
            {
                _ntpOffset = result.Offset;
                _hasNtpSynced = true;
                _lastNtpSyncLocal = DateTime.Now;
                _highNtpOffset = Math.Abs(result.Offset.TotalMilliseconds) > 1000.0;

                string sign = result.Offset.TotalMilliseconds >= 0 ? "+" : "";
                string msg = _highNtpOffset
                    ? string.Format(CultureInfo.InvariantCulture, "● 偏差较大 ({0}{1:0}ms)", sign, result.Offset.TotalMilliseconds)
                    : string.Format(CultureInfo.InvariantCulture, "● NTP 已校时 ({0}{1:0}ms)", sign, result.Offset.TotalMilliseconds);

                NtpStatusText.ToolTip = _highNtpOffset
                    ? string.Format("上次校时：{0:HH:mm:ss}（{1}）\n本机系统时间偏差超过 1 秒，建议检查 Windows 时间同步\n点击立即重新校时", _lastNtpSyncLocal, result.Server)
                    : string.Format("上次校时：{0:HH:mm:ss}（{1}，延迟 {2:0}ms）\n点击立即重新校时", _lastNtpSyncLocal, result.Server, result.RoundTripMs);

                UpdateNtpLabel(msg);
                RefreshClockDisplay();
            }
            else
            {
                _hasNtpSynced = false;
                _highNtpOffset = false;
                NtpStatusText.ToolTip = "NTP 校时失败，当前使用本地系统时间（点击重试）";
                UpdateNtpLabel("● 离线 (使用本地时间)");
            }
        }

        private string _lastNtpSummary = "● 正在 NTP 校时...";

        private void UpdateNtpLabel(string newSummary)
        {
            if (!string.IsNullOrEmpty(newSummary))
            {
                _lastNtpSummary = newSummary;
            }

            if (_config.ClickThrough)
            {
                NtpStatusText.Text = _lastNtpSummary + " · 已锁定(Ctrl+Alt+L)";
                NtpStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
            }
            else
            {
                NtpStatusText.Text = _lastNtpSummary;
                if (_highNtpOffset)
                {
                    NtpStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 204, 21));
                }
                else
                {
                    NtpStatusText.Foreground = _hasNtpSynced
                        ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 222, 128))
                        : new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
                }
            }
        }

        private void InitTrayIcon()
        {
            _generatedIcon = CreateClockIcon();
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Icon = _generatedIcon;
            _trayIcon.Text = "桌面时钟 (DesktopClock)";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate
            {
                Show();
                Activate();
                if (_config.ClickThrough)
                {
                    ToggleClickThrough();
                }
            };
            RebuildTrayMenu();
        }

        private System.Drawing.Icon CreateClockIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);
                using (var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(20, 24, 36)))
                {
                    g.FillEllipse(bgBrush, 2, 2, 28, 28);
                }
                using (var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(56, 189, 248), 2.5f))
                {
                    g.DrawEllipse(pen, 3, 3, 26, 26);
                }
                using (var handPen = new System.Drawing.Pen(System.Drawing.Color.White, 2.2f))
                {
                    g.DrawLine(handPen, 16, 16, 16, 8);
                    g.DrawLine(handPen, 16, 16, 22, 18);
                }
                return System.Drawing.Icon.FromHandle(bmp.GetHicon());
            }
        }

        private void RebuildTrayMenu()
        {
            if (_trayIcon == null) return;
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();

            // --- Quick top-level actions ---
            Forms.ToolStripMenuItem lockItem = new Forms.ToolStripMenuItem("鼠标穿透锁定 (Ctrl+Alt+L)");
            lockItem.Checked = _config.ClickThrough;
            lockItem.Click += delegate { ToggleClickThrough(); };
            menu.Items.Add(lockItem);

            Forms.ToolStripMenuItem topmostItem = new Forms.ToolStripMenuItem("始终置顶");
            topmostItem.Checked = _config.Topmost;
            topmostItem.Click += delegate
            {
                _config.Topmost = !_config.Topmost;
                Topmost = _config.Topmost;
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            menu.Items.Add(topmostItem);

            Forms.ToolStripMenuItem viewModeMenu = new Forms.ToolStripMenuItem("视图模式");
            string[] modeKeys = new[] { "Compact", "Standard", "Full" };
            string[] modeLabels = new[] { "简洁 (仅时间与倒计时)", "标准 (+城市与监控)", "完整 (含备注区)" };
            for (int i = 0; i < modeKeys.Length; i++)
            {
                string mk = modeKeys[i];
                Forms.ToolStripMenuItem vmItem = new Forms.ToolStripMenuItem(modeLabels[i]);
                vmItem.Checked = (_config.ViewMode ?? "Full") == mk;
                vmItem.Click += delegate
                {
                    _config.ViewMode = mk;
                    ApplyViewMode();
                    SaveCurrentConfig();
                    RebuildTrayMenu();
                };
                viewModeMenu.DropDownItems.Add(vmItem);
            }
            menu.Items.Add(viewModeMenu);

            Forms.ToolStripMenuItem opacityMenu = new Forms.ToolStripMenuItem("背景透明度");
            double[] levels = new[] { 0.95, 0.88, 0.70, 0.50, 0.30 };
            for (int i = 0; i < levels.Length; i++)
            {
                double lv = levels[i];
                Forms.ToolStripMenuItem lvItem = new Forms.ToolStripMenuItem(((int)Math.Round(lv * 100)) + "%");
                lvItem.Checked = Math.Abs(_config.Opacity - lv) < 0.05;
                lvItem.Click += delegate
                {
                    _config.Opacity = lv;
                    ApplyOpacityVisual(lv);
                    SaveCurrentConfig();
                    RebuildTrayMenu();
                };
                opacityMenu.DropDownItems.Add(lvItem);
            }
            menu.Items.Add(opacityMenu);

            Forms.ToolStripMenuItem themeMenu = new Forms.ToolStripMenuItem("主题配色");
            string[] themeKeys = new[] { "TechBlue", "DarkMinimal", "PaperLight" };
            string[] themeLabels = new[] { "科技蓝", "暗黑极简", "浅色纸质" };
            for (int i = 0; i < themeKeys.Length; i++)
            {
                string tk = themeKeys[i];
                Forms.ToolStripMenuItem thItem = new Forms.ToolStripMenuItem(themeLabels[i]);
                thItem.Checked = (_config.ThemeName ?? "TechBlue") == tk;
                thItem.Click += delegate
                {
                    _config.ThemeName = tk;
                    ApplyTheme();
                    SaveCurrentConfig();
                    RebuildTrayMenu();
                };
                themeMenu.DropDownItems.Add(thItem);
            }
            menu.Items.Add(themeMenu);

            menu.Items.Add(new Forms.ToolStripSeparator());

            // --- Group 1: Display ---
            Forms.ToolStripMenuItem displayGroup = new Forms.ToolStripMenuItem("显示设置");
            Forms.ToolStripMenuItem showItem = new Forms.ToolStripMenuItem(IsVisible ? "隐藏窗口" : "显示窗口");
            showItem.Click += delegate
            {
                if (IsVisible) Hide();
                else { Show(); Activate(); }
                RebuildTrayMenu();
            };
            displayGroup.DropDownItems.Add(showItem);

            Forms.ToolStripMenuItem msItem = new Forms.ToolStripMenuItem("显示毫秒");
            msItem.Checked = _config.ShowMilliseconds;
            msItem.Click += delegate
            {
                _config.ShowMilliseconds = !_config.ShowMilliseconds;
                MillisecondText.Visibility = _config.ShowMilliseconds ? Visibility.Visible : Visibility.Collapsed;
                _clockTimer.Interval = TimeSpan.FromMilliseconds(_config.ShowMilliseconds ? 33 : 250);
                RefreshClockDisplay();
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            displayGroup.DropDownItems.Add(msItem);

            Forms.ToolStripMenuItem lunarItem = new Forms.ToolStripMenuItem("显示农历");
            lunarItem.Checked = _config.ShowLunar;
            lunarItem.Click += delegate
            {
                _config.ShowLunar = !_config.ShowLunar;
                RefreshClockDisplay();
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            displayGroup.DropDownItems.Add(lunarItem);

            Forms.ToolStripMenuItem weatherItem = new Forms.ToolStripMenuItem("显示天气胶囊");
            weatherItem.Checked = _config.ShowWeather;
            weatherItem.Click += delegate
            {
                _config.ShowWeather = !_config.ShowWeather;
                WeatherCapsule.Visibility = _config.ShowWeather ? Visibility.Visible : Visibility.Collapsed;
                if (_config.ShowWeather) TriggerWeatherSyncAsync();
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            displayGroup.DropDownItems.Add(weatherItem);

            Forms.ToolStripMenuItem monitorItem = new Forms.ToolStripMenuItem("显示 CPU/网速监控条");
            monitorItem.Checked = _config.ShowSystemMonitor;
            monitorItem.Click += delegate
            {
                _config.ShowSystemMonitor = !_config.ShowSystemMonitor;
                SystemMonitorBar.Visibility = _config.ShowSystemMonitor ? Visibility.Visible : Visibility.Collapsed;
                if (_config.ShowSystemMonitor) RefreshSystemMonitor();
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            displayGroup.DropDownItems.Add(monitorItem);
            menu.Items.Add(displayGroup);

            // --- Group 2: Timezone & Weather ---
            Forms.ToolStripMenuItem tzWeatherGroup = new Forms.ToolStripMenuItem("时区与天气");
            Forms.ToolStripMenuItem primaryCityMenu = new Forms.ToolStripMenuItem("主时钟显示城市");
            Forms.ToolStripMenuItem localPrimaryItem = new Forms.ToolStripMenuItem("跟随本地时间");
            localPrimaryItem.Checked = string.IsNullOrEmpty(_config.PrimaryTimeZoneId);
            localPrimaryItem.Click += delegate
            {
                _config.PrimaryCityName = "本地时间";
                _config.PrimaryTimeZoneId = "";
                RefreshClockDisplay();
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            primaryCityMenu.DropDownItems.Add(localPrimaryItem);
            primaryCityMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
            if (_config.Cities != null)
            {
                for (int i = 0; i < _config.Cities.Count; i++)
                {
                    CityTimeZone c = _config.Cities[i];
                    Forms.ToolStripMenuItem pItem = new Forms.ToolStripMenuItem(c.DisplayName);
                    pItem.Checked = _config.PrimaryTimeZoneId == c.TimeZoneId;
                    pItem.Click += delegate
                    {
                        _config.PrimaryCityName = c.DisplayName;
                        _config.PrimaryTimeZoneId = c.TimeZoneId;
                        RefreshClockDisplay();
                        SaveCurrentConfig();
                        RebuildTrayMenu();
                    };
                    primaryCityMenu.DropDownItems.Add(pItem);
                }
            }
            tzWeatherGroup.DropDownItems.Add(primaryCityMenu);

            Forms.ToolStripMenuItem citiesMenu = new Forms.ToolStripMenuItem("多城市时区");
            if (_config.Cities != null)
            {
                for (int i = 0; i < _config.Cities.Count; i++)
                {
                    CityTimeZone city = _config.Cities[i];
                    Forms.ToolStripMenuItem cityItem = new Forms.ToolStripMenuItem(city.DisplayName);
                    cityItem.Checked = city.Enabled;
                    cityItem.Click += delegate
                    {
                        city.Enabled = !city.Enabled;
                        RebuildCityItems();
                        RefreshClockDisplay();
                        SaveCurrentConfig();
                        RebuildTrayMenu();
                    };
                    citiesMenu.DropDownItems.Add(cityItem);
                }
            }
            tzWeatherGroup.DropDownItems.Add(citiesMenu);

            Forms.ToolStripMenuItem maxCitiesMenu = new Forms.ToolStripMenuItem("最多显示城市数");
            int[] maxOptions = new[] { 0, 2, 3, 4, 6 };
            for (int i = 0; i < maxOptions.Length; i++)
            {
                int opt = maxOptions[i];
                string label = opt == 0 ? "不限制" : (opt + " 个");
                Forms.ToolStripMenuItem mItem = new Forms.ToolStripMenuItem(label);
                mItem.Checked = _config.MaxDisplayCities == opt;
                mItem.Click += delegate
                {
                    _config.MaxDisplayCities = opt;
                    RebuildCityItems();
                    RefreshClockDisplay();
                    SaveCurrentConfig();
                    RebuildTrayMenu();
                };
                maxCitiesMenu.DropDownItems.Add(mItem);
            }
            tzWeatherGroup.DropDownItems.Add(maxCitiesMenu);

            Forms.ToolStripMenuItem weatherCityMenu = new Forms.ToolStripMenuItem("选择天气城市");
            List<WeatherCityOption> presets = WeatherService.GetPresetCities();
            for (int i = 0; i < presets.Count; i++)
            {
                WeatherCityOption preset = presets[i];
                Forms.ToolStripMenuItem pCityItem = new Forms.ToolStripMenuItem(preset.Name);
                pCityItem.Checked = _config.WeatherCityName == preset.Name;
                pCityItem.Click += delegate { SelectWeatherCity(preset); };
                weatherCityMenu.DropDownItems.Add(pCityItem);
            }
            weatherCityMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem customCityItem = new Forms.ToolStripMenuItem("搜索其他城市...");
            customCityItem.Click += delegate { OpenWeatherCityDialog(); };
            weatherCityMenu.DropDownItems.Add(customCityItem);
            tzWeatherGroup.DropDownItems.Add(weatherCityMenu);
            menu.Items.Add(tzWeatherGroup);

            // --- Group 3: Efficiency ---
            Forms.ToolStripMenuItem effGroup = new Forms.ToolStripMenuItem("效率工具");
            Forms.ToolStripMenuItem timerMenu = new Forms.ToolStripMenuItem("快捷倒计时 / 番茄钟");
            int[] mins = new[] { 1, 3, 5, 10, 15, 25, 45, 60 };
            for (int i = 0; i < mins.Length; i++)
            {
                int m = mins[i];
                string tLabel = m == 25 ? "25 分钟 (番茄钟)" : (m + " 分钟");
                Forms.ToolStripMenuItem tItem = new Forms.ToolStripMenuItem(tLabel);
                tItem.Click += delegate { StartCountdownTimer(m); };
                timerMenu.DropDownItems.Add(tItem);
            }
            if (_timerRunning)
            {
                timerMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
                Forms.ToolStripMenuItem cancelTItem = new Forms.ToolStripMenuItem("取消当前倒计时");
                cancelTItem.Click += delegate { StopCountdownTimer(); };
                timerMenu.DropDownItems.Add(cancelTItem);
            }
            effGroup.DropDownItems.Add(timerMenu);

            EnsureTodayPomodoroReset();
            Forms.ToolStripMenuItem statsItem = new Forms.ToolStripMenuItem(
                string.Format("今日专注：{0} 次 ({1} 分钟)", _config.PomodoroCountToday, _config.PomodoroMinutesToday));
            statsItem.Enabled = false;
            effGroup.DropDownItems.Add(statsItem);

            Forms.ToolStripMenuItem manageCountdownsItem = new Forms.ToolStripMenuItem("管理倒数目标 (下班/重要日)...");
            manageCountdownsItem.Click += delegate { OpenCountdownDialog(); };
            effGroup.DropDownItems.Add(manageCountdownsItem);

            Forms.ToolStripMenuItem soundItem = new Forms.ToolStripMenuItem("到点提醒音效");
            soundItem.Checked = _config.EnableReminderSound;
            soundItem.Click += delegate
            {
                _config.EnableReminderSound = !_config.EnableReminderSound;
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            effGroup.DropDownItems.Add(soundItem);
            menu.Items.Add(effGroup);

            // --- Group 4: System ---
            Forms.ToolStripMenuItem sysGroup = new Forms.ToolStripMenuItem("系统选项");
            Forms.ToolStripMenuItem edgeItem = new Forms.ToolStripMenuItem("贴边自动隐藏");
            edgeItem.Checked = _config.EnableEdgeAutoHide;
            edgeItem.Click += delegate
            {
                _config.EnableEdgeAutoHide = !_config.EnableEdgeAutoHide;
                if (!_config.EnableEdgeAutoHide && _isEdgeHidden) AnimateEdgeShow();
                UpdateDockEdgeFromPosition();
                SaveCurrentConfig();
                RebuildTrayMenu();
            };
            sysGroup.DropDownItems.Add(edgeItem);

            Forms.ToolStripMenuItem syncItem = new Forms.ToolStripMenuItem("立即 NTP 校时");
            syncItem.Click += delegate { TriggerNtpSyncAsync(); };
            sysGroup.DropDownItems.Add(syncItem);

            Forms.ToolStripMenuItem resetPosItem = new Forms.ToolStripMenuItem("重置窗口位置");
            resetPosItem.Click += delegate
            {
                Left = SystemParameters.WorkArea.Right - Width - 24;
                Top = 24;
                UpdateDockEdgeFromPosition();
                SaveCurrentConfig();
            };
            sysGroup.DropDownItems.Add(resetPosItem);

            Forms.ToolStripMenuItem autoStartItem = new Forms.ToolStripMenuItem("开机自动启动");
            autoStartItem.Checked = ConfigService.IsAutoStartEnabled();
            autoStartItem.Click += delegate
            {
                bool next = !ConfigService.IsAutoStartEnabled();
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                ConfigService.SetAutoStart(next, exePath);
                RebuildTrayMenu();
            };
            sysGroup.DropDownItems.Add(autoStartItem);
            menu.Items.Add(sysGroup);

            menu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("退出");
            exitItem.Click += delegate
            {
                _isExiting = true;
                SaveCurrentConfig();
                Application.Current.Shutdown();
            };
            menu.Items.Add(exitItem);

            menu.Opened += delegate { _isContextMenuOpen = true; };
            menu.Closed += delegate { _isContextMenuOpen = false; };
            _trayIcon.ContextMenuStrip = menu;
        }

        private void RefreshSystemMonitor()
        {
            if (!_config.ShowSystemMonitor) return;
            SystemStats stats = _monitorService.Sample();
            SystemMonitorText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "CPU {0}%  ·  MEM {1}%  ·  ↓ {2}  ↑ {3}",
                stats.CpuPercent,
                stats.MemoryPercent,
                stats.DownloadSpeed,
                stats.UploadSpeed);

            if (stats.CpuPercent >= 80)
            {
                SystemMonitorText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 113, 113));
            }
            else
            {
                SystemMonitorText.Foreground = (_config.ThemeName == "PaperLight")
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 65, 85))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(125, 211, 252));
            }
        }

        private void SystemMonitorBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "taskmgr.exe", UseShellExecute = true });
            }
            catch { }
        }

        private void RebuildCountdownItems()
        {
            _countdownItems.Clear();
            if (_config.Countdowns == null) return;
            for (int i = 0; i < _config.Countdowns.Count; i++)
            {
                if (_config.Countdowns[i].Enabled)
                {
                    _countdownItems.Add(new CountdownDisplayItem
                    {
                        Title = _config.Countdowns[i].Title,
                        RemainingText = "--"
                    });
                }
            }
            CountdownsItemsControl.Visibility = _countdownItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateCountdownsDisplay(DateTime localNow)
        {
            if (_config.Countdowns == null || _countdownItems.Count == 0) return;
            int idx = 0;
            for (int i = 0; i < _config.Countdowns.Count && idx < _countdownItems.Count; i++)
            {
                CountdownTarget t = _config.Countdowns[i];
                if (!t.Enabled) continue;

                CountdownDisplayItem item = _countdownItems[idx++];
                DateTime parsed;
                if (t.IsDailyTime && DateTime.TryParseExact(t.TargetSpec, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                {
                    DateTime targetToday = localNow.Date.Add(parsed.TimeOfDay);
                    if (targetToday <= localNow)
                    {
                        item.RemainingText = "已到";
                    }
                    else
                    {
                        TimeSpan diff = targetToday - localNow;
                        item.RemainingText = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0:00}:{1:00}:{2:00}",
                            (int)diff.TotalHours, diff.Minutes, diff.Seconds);
                    }
                }
                else if (!t.IsDailyTime && DateTime.TryParseExact(t.TargetSpec, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                {
                    int days = (parsed.Date - localNow.Date).Days;
                    if (days > 0) item.RemainingText = days + "天";
                    else if (days == 0) item.RemainingText = "就是今天";
                    else item.RemainingText = "已过" + (-days) + "天";
                }
                else
                {
                    item.RemainingText = "--";
                }
            }
        }

        private void EnsureTodayPomodoroReset()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (_config.PomodoroDate != today)
            {
                _config.PomodoroDate = today;
                _config.PomodoroCountToday = 0;
                _config.PomodoroMinutesToday = 0;
            }
        }

        private void StartCountdownTimer(int minutes)
        {
            if (minutes <= 0) return;
            _timerPlannedMinutes = minutes;
            _timerTotalSeconds = minutes * 60.0;
            _timerEndUtc = DateTime.UtcNow.AddMinutes(minutes);
            _timerRunning = true;
            TimerBarPanel.Visibility = Visibility.Visible;
            UpdateActiveTimerDisplay(DateTime.UtcNow.Add(_ntpOffset));
            RebuildTrayMenu();
        }

        private void StopCountdownTimer()
        {
            _timerRunning = false;
            TimerBarPanel.Visibility = Visibility.Collapsed;
            if (_trayIcon != null) _trayIcon.Text = "桌面时钟 (DesktopClock)";
            RebuildTrayMenu();
        }

        private void UpdateActiveTimerDisplay(DateTime accurateUtc)
        {
            if (!_timerRunning) return;
            TimeSpan rem = _timerEndUtc - DateTime.UtcNow;
            if (rem.TotalSeconds <= 0)
            {
                _timerRunning = false;
                TimerBarPanel.Visibility = Visibility.Collapsed;
                if (_trayIcon != null) _trayIcon.Text = "桌面时钟 (DesktopClock)";

                EnsureTodayPomodoroReset();
                _config.PomodoroCountToday += 1;
                _config.PomodoroMinutesToday += _timerPlannedMinutes;
                SaveCurrentConfig();
                RebuildTrayMenu();

                TriggerAlert(
                    string.Format("⏳ {0} 分钟倒计时结束！(今日专注 {1} 次)", _timerPlannedMinutes, _config.PomodoroCountToday),
                    true);
                return;
            }

            double pct = Math.Max(0, Math.Min(100, (rem.TotalSeconds / _timerTotalSeconds) * 100.0));
            TimerProgressBar.Value = pct;
            string remText = rem.TotalHours >= 1
                ? string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", (int)rem.TotalHours, rem.Minutes, rem.Seconds)
                : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", rem.Minutes, rem.Seconds);
            TimerRemainingText.Text = "⏳ " + remText;
            if (_trayIcon != null)
            {
                _trayIcon.Text = "DesktopClock · 剩余 " + remText;
            }
        }

        private void CheckInlineReminders()
        {
            DateTime now = DateTime.UtcNow.Add(_ntpOffset).ToLocalTime();
            string todayKey = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (_lastReminderDateKey != todayKey)
            {
                _lastReminderDateKey = todayKey;
                _triggeredRemindersToday.Clear();
            }

            var lines = new List<string>();
            for (int i = 0; i < _todoItems.Count; i++)
            {
                if (!_todoItems[i].IsDone && !string.IsNullOrWhiteSpace(_todoItems[i].Text))
                {
                    lines.Add(_todoItems[i].Text);
                }
            }
            if (!string.IsNullOrWhiteSpace(NoteTextBox.Text))
            {
                string[] draftLines = NoteTextBox.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < draftLines.Length; i++)
                {
                    lines.Add(draftLines[i]);
                }
            }

            string upcomingMessage = null;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                Match m = InlineTimeRegex.Match(line);
                if (!m.Success) continue;

                int hh = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                int mm = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                DateTime target = now.Date.AddHours(hh).AddMinutes(mm);
                double diffSec = (target - now).TotalSeconds;
                string key = todayKey + "|" + m.Value + "|" + line;

                if (diffSec <= 15 && diffSec >= -45 && !_triggeredRemindersToday.Contains(key))
                {
                    _triggeredRemindersToday.Add(key);
                    TriggerAlert("🔔 到点提醒：" + line, true);
                    return;
                }
                if (diffSec > 15 && diffSec <= 300 && upcomingMessage == null)
                {
                    int minsLeft = (int)Math.Ceiling(diffSec / 60.0);
                    upcomingMessage = "⏰ " + minsLeft + " 分钟后：" + line;
                }
            }

            if (upcomingMessage != null)
            {
                AlertBannerText.Text = upcomingMessage;
                AlertBanner.Visibility = Visibility.Visible;
            }
        }

        private void TriggerAlert(string message, bool flashAndSound)
        {
            if (!IsVisible) Show();
            if (_isEdgeHidden) AnimateEdgeShow();

            _bannerIsUndo = false;
            AlertBannerText.Text = message;
            AlertBanner.Visibility = Visibility.Visible;

            if (flashAndSound)
            {
                _flashTicksLeft = 14;
                _flashTimer.Start();
                if (_trayIcon != null)
                {
                    try { _trayIcon.ShowBalloonTip(5000, "DesktopClock 提醒", message, Forms.ToolTipIcon.Info); } catch { }
                }
                if (_config.EnableReminderSound)
                {
                    try { SystemSounds.Asterisk.Play(); } catch { }
                }
            }
        }

        private void StepAlertFlash()
        {
            if (_flashTicksLeft <= 0)
            {
                _flashTimer.Stop();
                ApplyViewMode();
                ApplyTheme();
                UpdateLockVisual();
                return;
            }

            bool bright = (_flashTicksLeft % 2) == 0;
            RootBorder.BorderBrush = bright
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 229, 255))
                : new SolidColorBrush(System.Windows.Media.Color.FromArgb(80, 56, 189, 248));
            _flashTicksLeft--;
        }

        private void OpenCountdownDialog()
        {
            _isContextMenuOpen = true;
            try
            {
                var dlg = new CountdownDialog(_config.Countdowns);
                dlg.Owner = this;
                if (dlg.ShowDialog() == true)
                {
                    _config.Countdowns = dlg.GetUpdatedTargets();
                    RebuildCountdownItems();
                    RefreshClockDisplay();
                    SaveCurrentConfig();
                }
            }
            finally
            {
                _isContextMenuOpen = false;
            }
        }

        private void AlertBanner_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_bannerIsUndo && _undoSnapshot != null)
            {
                _undoExpireTimer.Stop();
                _todoItems.Clear();
                for (int i = 0; i < _undoSnapshot.Count; i++)
                {
                    _todoItems.Add(new TodoDisplayItem
                    {
                        Text = _undoSnapshot[i].Text,
                        IsDone = _undoSnapshot[i].IsDone
                    });
                }
                _undoSnapshot = null;
                _bannerIsUndo = false;
                UpdateClearDoneButton();
                SaveCurrentConfig();
            }
            AlertBanner.Visibility = Visibility.Collapsed;
        }

        private void BtnCancelTimer_Click(object sender, RoutedEventArgs e)
        {
            StopCountdownTimer();
        }

        private void BtnQuickTimer_Click(object sender, RoutedEventArgs e)
        {
            OpenQuickTimerMenu();
        }

        private void MainClock_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_config.ClickThrough) return;
            OpenQuickTimerMenu();
        }

        private void OpenQuickTimerMenu()
        {
            var quickMenu = new ContextMenu();
            int[] mins = new[] { 5, 15, 25, 45 };
            for (int i = 0; i < mins.Length; i++)
            {
                int m = mins[i];
                var mi = new MenuItem();
                mi.Header = m == 25 ? "⏳ 25 分钟 (番茄钟)" : ("⏳ " + m + " 分钟倒计时");
                mi.Click += delegate { StartCountdownTimer(m); };
                quickMenu.Items.Add(mi);
            }
            if (_timerRunning)
            {
                quickMenu.Items.Add(new Separator());
                var cancelMi = new MenuItem { Header = "✕ 取消当前倒计时" };
                cancelMi.Click += delegate { StopCountdownTimer(); };
                quickMenu.Items.Add(cancelMi);
            }
            quickMenu.IsOpen = true;
        }

        private void MainClock_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control) return;
            double delta = e.Delta > 0 ? 0.05 : -0.05;
            _config.Opacity = Math.Max(0.25, Math.Min(1.0, _config.Opacity + delta));
            ApplyOpacityVisual(_config.Opacity);
            SaveCurrentConfig();
            RebuildTrayMenu();
            e.Handled = true;
        }

        private void SelectWeatherCity(WeatherCityOption city)
        {
            if (city == null) return;
            _config.WeatherCityName = city.Name;
            _config.WeatherLatitude = city.Latitude;
            _config.WeatherLongitude = city.Longitude;
            _config.ShowWeather = true;
            WeatherCapsule.Visibility = Visibility.Visible;
            SaveCurrentConfig();
            RebuildTrayMenu();
            TriggerWeatherSyncAsync();
        }

        private void OpenWeatherCityDialog()
        {
            _isContextMenuOpen = true;
            try
            {
                var dlg = new WeatherCityDialog();
                dlg.Owner = this;
                if (dlg.ShowDialog() == true && dlg.SelectedCity != null)
                {
                    SelectWeatherCity(dlg.SelectedCity);
                }
            }
            finally
            {
                _isContextMenuOpen = false;
            }
        }

        private async void TriggerWeatherSyncAsync()
        {
            if (string.IsNullOrEmpty(_config.WeatherCityName))
            {
                WeatherText.Text = "📍 点击选城市";
                WeatherCapsule.ToolTip = "点击选择你的天气城市";
                return;
            }

            WeatherText.Text = _config.WeatherCityName + " ☁️...";
            WeatherInfo info = await WeatherService.FetchAsync(_config.WeatherCityName, _config.WeatherLatitude, _config.WeatherLongitude);
            WeatherText.Text = info.DisplayText;
            WeatherCapsule.ToolTip = !string.IsNullOrEmpty(info.DetailTooltip)
                ? info.DetailTooltip
                : (info.City + "（点击刷新，右键菜单可换城市）");
        }

        private void WeatherCapsule_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (string.IsNullOrEmpty(_config.WeatherCityName))
            {
                OpenWeatherCityDialog();
            }
            else
            {
                TriggerWeatherSyncAsync();
            }
        }

        private Rect GetCurrentScreenWorkAreaDip()
        {
            System.Drawing.Point centerDevice = GetWindowCenterDevicePoint();
            Forms.Screen screen = Forms.Screen.FromPoint(centerDevice);
            System.Drawing.Rectangle wa = screen.WorkingArea;
            return DeviceRectToDip(wa);
        }

        private System.Drawing.Point GetWindowCenterDevicePoint()
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : 320;
            System.Windows.Point centerDip = new System.Windows.Point(Left + w / 2.0, Top + h / 2.0);
            if (src != null && src.CompositionTarget != null)
            {
                System.Windows.Point dev = src.CompositionTarget.TransformToDevice.Transform(centerDip);
                return new System.Drawing.Point((int)Math.Round(dev.X), (int)Math.Round(dev.Y));
            }
            return new System.Drawing.Point((int)Math.Round(centerDip.X), (int)Math.Round(centerDip.Y));
        }

        private Rect DeviceRectToDip(System.Drawing.Rectangle r)
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                System.Windows.Point tl = src.CompositionTarget.TransformFromDevice.Transform(new System.Windows.Point(r.Left, r.Top));
                System.Windows.Point br = src.CompositionTarget.TransformFromDevice.Transform(new System.Windows.Point(r.Right, r.Bottom));
                return new Rect(tl, br);
            }
            return new Rect(r.Left, r.Top, r.Width, r.Height);
        }

        private bool HasAdjacentScreenOnEdge(DockEdge edge)
        {
            System.Drawing.Point centerDevice = GetWindowCenterDevicePoint();
            Forms.Screen current = Forms.Screen.FromPoint(centerDevice);
            System.Drawing.Rectangle curB = current.Bounds;

            Forms.Screen[] all = Forms.Screen.AllScreens;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].DeviceName == current.DeviceName) continue;
                System.Drawing.Rectangle other = all[i].Bounds;
                bool verticalOverlap = other.Top < curB.Bottom && other.Bottom > curB.Top;
                bool horizontalOverlap = other.Left < curB.Right && other.Right > curB.Left;

                if (edge == DockEdge.Left && verticalOverlap && Math.Abs(other.Right - curB.Left) <= 4) return true;
                if (edge == DockEdge.Right && verticalOverlap && Math.Abs(other.Left - curB.Right) <= 4) return true;
                if (edge == DockEdge.Top && horizontalOverlap && Math.Abs(other.Bottom - curB.Top) <= 4) return true;
            }
            return false;
        }

        private void UpdateDockEdgeFromPosition()
        {
            if (!_config.EnableEdgeAutoHide)
            {
                _dockEdge = DockEdge.None;
                return;
            }

            Rect work = GetCurrentScreenWorkAreaDip();
            if (Top <= work.Top + EdgeSnapThreshold && !HasAdjacentScreenOnEdge(DockEdge.Top))
            {
                _dockEdge = DockEdge.Top;
                if (!_isEdgeHidden) Top = work.Top;
            }
            else if (Left <= work.Left + EdgeSnapThreshold && !HasAdjacentScreenOnEdge(DockEdge.Left))
            {
                _dockEdge = DockEdge.Left;
                if (!_isEdgeHidden) Left = work.Left;
            }
            else if (Left + ActualWidth >= work.Right - EdgeSnapThreshold && !HasAdjacentScreenOnEdge(DockEdge.Right))
            {
                _dockEdge = DockEdge.Right;
                if (!_isEdgeHidden) Left = work.Right - ActualWidth;
            }
            else
            {
                _dockEdge = DockEdge.None;
                _isEdgeHidden = false;
            }
        }

        private System.Windows.Point GetCursorDipPosition()
        {
            System.Drawing.Point pt = Forms.Control.MousePosition;
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                return src.CompositionTarget.TransformFromDevice.Transform(new System.Windows.Point(pt.X, pt.Y));
            }
            return new System.Windows.Point(pt.X, pt.Y);
        }

        private void CheckEdgeAutoHide()
        {
            if (!IsVisible || !_config.EnableEdgeAutoHide || _dockEdge == DockEdge.None) return;
            if (_isContextMenuOpen || NoteTextBox.IsKeyboardFocusWithin || TodoInputBox.IsKeyboardFocusWithin) return;
            if (Mouse.LeftButton == MouseButtonState.Pressed && !_config.ClickThrough) return;

            System.Windows.Point cursor = GetCursorDipPosition();
            Rect winRect = new Rect(Left, Top, ActualWidth, ActualHeight);
            bool isInside = winRect.Contains(cursor);

            if (isInside)
            {
                _mouseLeftWindowAt = DateTime.MinValue;
                if (_isEdgeHidden)
                {
                    AnimateEdgeShow();
                }
            }
            else if (!_isEdgeHidden)
            {
                if (_mouseLeftWindowAt == DateTime.MinValue)
                {
                    _mouseLeftWindowAt = DateTime.UtcNow;
                }
                else if ((DateTime.UtcNow - _mouseLeftWindowAt).TotalMilliseconds >= 350)
                {
                    AnimateEdgeHide();
                }
            }
        }

        private void AnimateEdgeHide()
        {
            if (_isEdgeHidden || _dockEdge == DockEdge.None) return;
            _isEdgeHidden = true;
            Rect work = GetCurrentScreenWorkAreaDip();

            if (_dockEdge == DockEdge.Top)
            {
                AnimateWindowProperty(TopProperty, work.Top - ActualHeight + EdgePeekPixels + 10);
            }
            else if (_dockEdge == DockEdge.Left)
            {
                AnimateWindowProperty(LeftProperty, work.Left - ActualWidth + EdgePeekPixels + 10);
            }
            else if (_dockEdge == DockEdge.Right)
            {
                AnimateWindowProperty(LeftProperty, work.Right - EdgePeekPixels - 10);
            }
        }

        private void AnimateEdgeShow()
        {
            if (!_isEdgeHidden) return;
            _isEdgeHidden = false;
            Rect work = GetCurrentScreenWorkAreaDip();

            if (_dockEdge == DockEdge.Top)
            {
                AnimateWindowProperty(TopProperty, work.Top);
            }
            else if (_dockEdge == DockEdge.Left)
            {
                AnimateWindowProperty(LeftProperty, work.Left);
            }
            else if (_dockEdge == DockEdge.Right)
            {
                AnimateWindowProperty(LeftProperty, work.Right - ActualWidth);
            }
        }

        private void AnimateWindowProperty(DependencyProperty prop, double toValue)
        {
            DoubleAnimation anim = new DoubleAnimation();
            anim.To = toValue;
            anim.Duration = TimeSpan.FromMilliseconds(160);
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            anim.FillBehavior = FillBehavior.Stop;
            double current = (double)GetValue(prop);
            anim.From = current;
            anim.Completed += delegate
            {
                BeginAnimation(prop, null);
                SetValue(prop, toValue);
            };
            BeginAnimation(prop, anim);
        }

        private void ToggleClickThrough()
        {
            _config.ClickThrough = !_config.ClickThrough;
            ApplyWindowStyles();
            UpdateLockVisual();
            SaveCurrentConfig();
            RebuildTrayMenu();
        }

        private void SaveCurrentConfig()
        {
            if (_config == null) return;
            if (!_isEdgeHidden)
            {
                _config.Left = Left;
                _config.Top = Top;
            }
            _config.NoteText = NoteTextBox.Text;
            _config.TodoItems = new List<TodoItem>();
            for (int i = 0; i < _todoItems.Count; i++)
            {
                _config.TodoItems.Add(new TodoItem
                {
                    Text = _todoItems[i].Text,
                    IsDone = _todoItems[i].IsDone
                });
            }
            ConfigService.Save(_config);
        }

        private void RebuildTodoItems()
        {
            _todoItems.Clear();
            if (_config.TodoItems == null) return;
            for (int i = 0; i < _config.TodoItems.Count; i++)
            {
                _todoItems.Add(new TodoDisplayItem
                {
                    Text = _config.TodoItems[i].Text,
                    IsDone = _config.TodoItems[i].IsDone
                });
            }
            UpdateClearDoneButton();
        }

        private void UpdateClearDoneButton()
        {
            bool hasDone = false;
            for (int i = 0; i < _todoItems.Count; i++)
            {
                if (_todoItems[i].IsDone)
                {
                    hasDone = true;
                    break;
                }
            }
            BtnClearDone.Visibility = (_config.ActiveNoteTab == "Todo" && !_config.IsNoteCollapsed && hasDone)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void ApplyNoteTabAndCollapseState()
        {
            string tab = _config.ActiveNoteTab ?? "Draft";
            NoteContentContainer.Visibility = _config.IsNoteCollapsed ? Visibility.Collapsed : Visibility.Visible;
            BtnCollapseNote.Content = _config.IsNoteCollapsed ? "▴" : "▾";

            TodoPanel.Visibility = tab == "Todo" ? Visibility.Visible : Visibility.Collapsed;
            DraftPanel.Visibility = tab == "Draft" ? Visibility.Visible : Visibility.Collapsed;
            StickyPanel.Visibility = tab == "Sticky" ? Visibility.Visible : Visibility.Collapsed;

            StyleTabButton(TabTodoBtn, tab == "Todo");
            StyleTabButton(TabDraftBtn, tab == "Draft");
            StyleTabButton(TabStickyBtn, tab == "Sticky");

            BtnRefreshSticky.Visibility = (tab == "Sticky" && !_config.IsNoteCollapsed) ? Visibility.Visible : Visibility.Collapsed;
            BtnOpenSticky.Visibility = (tab == "Sticky" && !_config.IsNoteCollapsed) ? Visibility.Visible : Visibility.Collapsed;
            UpdateClearDoneButton();
        }

        private void StyleTabButton(Button btn, bool active)
        {
            if (active)
            {
                btn.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(55, 14, 165, 233));
                btn.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 249, 255));
            }
            else
            {
                btn.Background = System.Windows.Media.Brushes.Transparent;
                btn.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(125, 211, 252));
            }
        }

        private async void RefreshStickyNotesAsync()
        {
            List<StickyNoteItem> notes = await Task.Run(() => StickyNotesService.LoadNotes());
            _stickyItems.Clear();
            for (int i = 0; i < notes.Count; i++)
            {
                StickyNoteItem n = notes[i];
                System.Windows.Media.Color c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(n.ThemeColorHex);
                _stickyItems.Add(new StickyDisplayItem
                {
                    Content = n.Content,
                    UpdatedText = n.UpdatedText,
                    AccentBrush = new SolidColorBrush(c)
                });
            }
            StickyEmptyText.Visibility = _stickyItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ActivateQuickNote()
        {
            if (!IsVisible) Show();
            if (_isEdgeHidden) AnimateEdgeShow();
            if (_config.IsNoteCollapsed)
            {
                _config.IsNoteCollapsed = false;
            }
            if (_config.ActiveNoteTab == "Sticky")
            {
                _config.ActiveNoteTab = "Draft";
            }
            ApplyNoteTabAndCollapseState();

            if (_config.ClickThrough)
            {
                _tempUnlockedForQuickNote = true;
                ToggleClickThrough();
            }

            Activate();
            if (_config.ActiveNoteTab == "Todo")
            {
                TodoInputBox.Focus();
            }
            else
            {
                NoteTextBox.Focus();
                NoteTextBox.CaretIndex = NoteTextBox.Text.Length;
            }
        }

        private void RestoreLockAfterQuickNote()
        {
            SaveCurrentConfig();
            Keyboard.ClearFocus();
            if (_tempUnlockedForQuickNote && !_config.ClickThrough)
            {
                _tempUnlockedForQuickNote = false;
                ToggleClickThrough();
            }
        }

        private void TabTodoBtn_Click(object sender, RoutedEventArgs e)
        {
            _config.ActiveNoteTab = "Todo";
            _config.IsNoteCollapsed = false;
            ApplyNoteTabAndCollapseState();
            SaveCurrentConfig();
        }

        private void TabDraftBtn_Click(object sender, RoutedEventArgs e)
        {
            _config.ActiveNoteTab = "Draft";
            _config.IsNoteCollapsed = false;
            ApplyNoteTabAndCollapseState();
            SaveCurrentConfig();
        }

        private void TabStickyBtn_Click(object sender, RoutedEventArgs e)
        {
            _config.ActiveNoteTab = "Sticky";
            _config.IsNoteCollapsed = false;
            ApplyNoteTabAndCollapseState();
            RefreshStickyNotesAsync();
            SaveCurrentConfig();
        }

        private void BtnCollapseNote_Click(object sender, RoutedEventArgs e)
        {
            _config.IsNoteCollapsed = !_config.IsNoteCollapsed;
            ApplyNoteTabAndCollapseState();
            SaveCurrentConfig();
        }

        private void BtnRefreshSticky_Click(object sender, RoutedEventArgs e)
        {
            RefreshStickyNotesAsync();
        }

        private void BtnOpenSticky_Click(object sender, RoutedEventArgs e)
        {
            StickyNotesService.OpenMicrosoftStickyNotes();
        }

        private void TodoInputBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            TodoInputPlaceholder.Visibility = string.IsNullOrEmpty(TodoInputBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void TodoInputBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                string txt = TodoInputBox.Text.Trim();
                if (!string.IsNullOrEmpty(txt))
                {
                    _todoItems.Insert(0, new TodoDisplayItem { Text = txt, IsDone = false });
                    TodoInputBox.Text = "";
                    UpdateClearDoneButton();
                    SaveCurrentConfig();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                RestoreLockAfterQuickNote();
                e.Handled = true;
            }
        }

        private void TodoCheckBox_Click(object sender, RoutedEventArgs e)
        {
            UpdateClearDoneButton();
            SaveCurrentConfig();
        }

        private void SaveUndoSnapshot(string tip)
        {
            _undoSnapshot = new List<TodoItem>();
            for (int i = 0; i < _todoItems.Count; i++)
            {
                _undoSnapshot.Add(new TodoItem { Text = _todoItems[i].Text, IsDone = _todoItems[i].IsDone });
            }
            _bannerIsUndo = true;
            AlertBannerText.Text = tip + " · 点击此处撤销 (5秒内)";
            AlertBanner.Visibility = Visibility.Visible;
            _undoExpireTimer.Stop();
            _undoExpireTimer.Start();
        }

        private void BtnDeleteTodo_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            if (btn == null) return;
            var item = btn.Tag as TodoDisplayItem;
            if (item != null)
            {
                SaveUndoSnapshot("已删除「" + item.Text + "」");
                _todoItems.Remove(item);
                UpdateClearDoneButton();
                SaveCurrentConfig();
            }
        }

        private void BtnClearDone_Click(object sender, RoutedEventArgs e)
        {
            SaveUndoSnapshot("已清理完成项");
            for (int i = _todoItems.Count - 1; i >= 0; i--)
            {
                if (_todoItems[i].IsDone)
                {
                    _todoItems.RemoveAt(i);
                }
            }
            UpdateClearDoneButton();
            SaveCurrentConfig();
        }

        private void NoteTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                RestoreLockAfterQuickNote();
                e.Handled = true;
            }
        }

        private void UpdateNotePlaceholder()
        {
            NotePlaceholder.Visibility = string.IsNullOrEmpty(NoteTextBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_config.ClickThrough) return;
            if (e.OriginalSource is TextBox || e.OriginalSource is ScrollViewer) return;

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
                UpdateDockEdgeFromPosition();
                SaveCurrentConfig();
            }
        }

        private void RootBorder_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_trayIcon != null && _trayIcon.ContextMenuStrip != null)
            {
                System.Drawing.Point pos = Forms.Control.MousePosition;
                _trayIcon.ContextMenuStrip.Show(pos);
            }
        }

        private void NtpStatusText_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            TriggerNtpSyncAsync();
        }

        private void BtnLock_Click(object sender, RoutedEventArgs e)
        {
            ToggleClickThrough();
        }

        private void BtnMenu_Click(object sender, RoutedEventArgs e)
        {
            if (_trayIcon != null && _trayIcon.ContextMenuStrip != null)
            {
                System.Drawing.Point pos = Forms.Control.MousePosition;
                _trayIcon.ContextMenuStrip.Show(pos);
            }
        }

        private void BtnHide_Click(object sender, RoutedEventArgs e)
        {
            Hide();
            RebuildTrayMenu();
        }

        private void NoteTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateNotePlaceholder();
            if (_isLoadingUi || _noteSaveTimer == null) return;
            _noteSaveTimer.Stop();
            _noteSaveTimer.Start();
        }

        private void NoteTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUi) return;
            if (_noteSaveTimer != null) _noteSaveTimer.Stop();
            SaveCurrentConfig();
        }

        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            if (!_isExiting)
            {
                e.Cancel = true;
                Hide();
                RebuildTrayMenu();
                return;
            }

            if (_clockTimer != null) _clockTimer.Stop();
            if (_ntpTimer != null) _ntpTimer.Stop();
            if (_monitorTimer != null) _monitorTimer.Stop();
            if (_weatherTimer != null) _weatherTimer.Stop();
            if (_edgeTimer != null) _edgeTimer.Stop();
            if (_noteSaveTimer != null) _noteSaveTimer.Stop();
            if (_stickyDebounceTimer != null) _stickyDebounceTimer.Stop();
            if (_reminderTimer != null) _reminderTimer.Stop();
            if (_flashTimer != null) _flashTimer.Stop();
            if (_undoExpireTimer != null) _undoExpireTimer.Stop();
            if (_stickyWatcher != null)
            {
                _stickyWatcher.EnableRaisingEvents = false;
                _stickyWatcher.Dispose();
            }

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                Win32Helper.UnregisterHotKey(hwnd, Win32Helper.HOTKEY_ID_TOGGLE_LOCK);
                Win32Helper.UnregisterHotKey(hwnd, Win32Helper.HOTKEY_ID_QUICK_NOTE);
            }
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_generatedIcon != null)
            {
                _generatedIcon.Dispose();
            }
        }
    }
}
