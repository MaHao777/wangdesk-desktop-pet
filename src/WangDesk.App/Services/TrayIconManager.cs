using System.Drawing;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;
using WangDesk.App.Animations;
using WangDesk.App.Models;
using WangDesk.App.Views;

namespace WangDesk.App.Services;

/// <summary>
/// 托盘图标管理服务
/// </summary>
public class TrayIconManager : IDisposable
{
    private NotifyIcon? _notifyIcon;
    private readonly PetAnimationGenerator _animationGenerator;
    private System.Windows.Forms.Timer? _animationTimer;
    private readonly System.Windows.Forms.Timer _hoverTimer = new() { Interval = 100 };
    private TrayPreview? _preview;
    private System.Drawing.Point _hoverPoint;
    private long _hoverStart, _lastMove, _lastRefresh;
    private System.Windows.Forms.Timer? _alertFlashTimer;
    private readonly ISystemMonitorService _systemMonitor;
    private readonly ISettingsService _settingsService;
    private readonly IReminderService _reminderService;
    private readonly IAutoStartService _autoStartService;
    private SettingsWindow? _settingsWindow;
    private SettingsPopupWindow? _settingsPopupWindow;
    private PomodoroPopupWindow? _pomodoroPopupWindow;
    private ReminderPopupWindow? _reminderPopupWindow;
    private bool _isFlashing;
    private bool _showRedIcon;
    private readonly Dictionary<int, Icon> _frames = new();
    private readonly Stopwatch _frameClock = new();
    private PetLook? _activePet;
    private Icon? _normalIcon;
    private Icon? _redIcon;
    private volatile SystemMetrics _latestMetrics = new();

    public TrayIconManager(
        ISystemMonitorService systemMonitor,
        ISettingsService settingsService,
        IReminderService reminderService,
        IAutoStartService autoStartService)
    {
        _systemMonitor = systemMonitor;
        _settingsService = settingsService;
        _reminderService = reminderService;
        _autoStartService = autoStartService;
        _animationGenerator = new PetAnimationGenerator();
    }

    /// <summary>
    /// 初始化托盘图标
    /// </summary>
    public void Initialize()
    {
        _notifyIcon = new NotifyIcon
        {
            Text = string.Empty,
            Visible = true
        };

        _animationTimer = new System.Windows.Forms.Timer();
        _animationTimer.Interval = 30;
        UpdateAnimation();
        _animationTimer.Tick += (s, e) => UpdateAnimation();
        _animationTimer.Enabled = PopupMotion.Enabled;
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;

        _notifyIcon.MouseMove += OnTrayHover;
        _notifyIcon.MouseDown += (_, _) => HidePreview();
        _hoverTimer.Tick += (_, _) => CheckHover();

        _alertFlashTimer = new System.Windows.Forms.Timer();
        _alertFlashTimer.Interval = 500;
        _alertFlashTimer.Tick += (s, e) => FlashAlertIcon();

        _systemMonitor.MetricsUpdated += OnMetricsUpdated;
        _systemMonitor.StartMonitoring();

        _notifyIcon.MouseClick += OnTrayIconClick;
        _notifyIcon.BalloonTipClicked += OnBalloonTipClicked;

        _settingsService.SettingsChanged += OnSettingsChanged;
        _reminderService.ReminderTriggered += OnReminderTriggered;
        _reminderService.SessionEnded += OnSessionEnded;
    }

    private void OnReminderTriggered(object? sender, ReminderTriggeredEventArgs e)
    {
        try
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
            {
                PlayReminderSound();
                ShowReminderPopup(e.CompletedMode);
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ReminderPopup] Failed to show popup: {ex}");
        }
    }

    private void OnSessionEnded(object? sender, PomodoroSessionEndedEventArgs e)
    {
        if (e.Mode != PomodoroMode.Focus)
        {
            return;
        }

        try
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
            {
                var settings = _settingsService.CurrentSettings;
                var today = DateOnly.FromDateTime(DateTime.Now);
                var hasChanges = false;

                if (settings.FocusTodayDate != today)
                {
                    settings.FocusTodayDate = today;
                    settings.FocusTodayCompletedSeconds = 0;
                    hasChanges = true;
                }

                var todayStart = today.ToDateTime(TimeOnly.MinValue);
                var tomorrowStart = todayStart.AddDays(1);
                var overlapStart = e.StartedAtLocal > todayStart ? e.StartedAtLocal : todayStart;
                var overlapEnd = e.EndedAtLocal < tomorrowStart ? e.EndedAtLocal : tomorrowStart;
                var overlapSeconds = (int)Math.Floor(Math.Max(0, (overlapEnd - overlapStart).TotalSeconds));
                if (overlapSeconds > 0)
                {
                    settings.FocusTodayCompletedSeconds = Math.Max(0, settings.FocusTodayCompletedSeconds + overlapSeconds);
                    hasChanges = true;
                }

                if (hasChanges)
                {
                    _settingsService.SaveSettings();
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PomodoroStats] Failed to update daily focus stats: {ex}");
        }
    }

    private void PlayReminderSound()
    {
        ReminderSoundPlayer.Play(_settingsService.CurrentSettings);
    }

    private void ShowReminderPopup(PomodoroMode completedMode)
    {
        _reminderPopupWindow?.Close();
        _reminderPopupWindow = completedMode == PomodoroMode.Focus
            ? new ReminderPopupWindow(
                "专注完成",
                "放松一下，让眼睛歇一会儿。",
                "开始休息",
                () =>
                {
                    ReminderSoundPlayer.Stop();
                    _reminderService.StartBreak();
                    _pomodoroPopupWindow?.RefreshDisplay();
                })
            : new ReminderPopupWindow(
                "休息结束",
                "该开始下一轮专注了",
                "开始专注",
                () =>
                {
                    ReminderSoundPlayer.Stop();
                    _reminderService.StartFocus();
                    _pomodoroPopupWindow?.RefreshDisplay();
                });
        _reminderPopupWindow.Closed += (sender, _) =>
        {
            if (ReferenceEquals(sender, _reminderPopupWindow)) _reminderPopupWindow = null;
        };
        _reminderPopupWindow.ShowAtBottomRight();
    }

    private void StartFlashing()
    {
        if (_isFlashing) return;
        
        _isFlashing = true;
        _showRedIcon = true;
        
        _redIcon ??= CreateRedIcon();
        _alertFlashTimer?.Start();
    }

    public void StopFlashing()
    {
        _isFlashing = false;
        _alertFlashTimer?.Stop();
        if (_notifyIcon != null && _settingsService.CurrentSettings.CurrentPet.Look != _activePet)
            UpdateAnimation();
        if (_normalIcon != null && _notifyIcon != null)
        {
            _notifyIcon.Icon = _normalIcon;
        }
    }

    private void FlashAlertIcon()
    {
        if (!_isFlashing || _notifyIcon == null) return;
        
        _showRedIcon = !_showRedIcon;
        _notifyIcon.Icon = _showRedIcon ? _redIcon : _normalIcon;
    }

    private Icon CreateRedIcon()
    {
        var size = 256;
        using var bitmap = new System.Drawing.Bitmap(size, size);
        using var g = System.Drawing.Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(System.Drawing.Color.Transparent);
        
        using var brush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(239, 89, 80));
        g.FillEllipse(brush, 20, 20, size - 40, size - 40);
        
        using var whiteBrush = new System.Drawing.SolidBrush(System.Drawing.Color.White);
        var fontSize = size / 3;
        using var font = new System.Drawing.Font("Segoe UI", fontSize, System.Drawing.FontStyle.Bold);
        var text = "!";
        var textSize = g.MeasureString(text, font);
        var x = (size - textSize.Width) / 2;
        var y = (size - textSize.Height) / 2;
        g.DrawString(text, font, whiteBrush, x, y);
        
        var hIcon = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
        finally { DestroyIcon(hIcon); }
    }

    private void OnBalloonTipClicked(object? sender, EventArgs e)
    {
        StopFlashing();
    }

    private void UpdateAnimation()
    {
        if (_isFlashing) return;

        _animationGenerator.CpuUsage = _latestMetrics.CpuUsage;

        var elapsed = Math.Min(_frameClock.Elapsed.TotalSeconds, 0.1);
        _frameClock.Restart();
        int frame = PopupMotion.Enabled ? _animationGenerator.Advance(elapsed) : 16;
        var pet = _settingsService.CurrentSettings.CurrentPet.Look;
        if (pet != _activePet)
        {
            _activePet = pet;
            ClearFrames();
        }

        if (!_frames.TryGetValue(frame, out var icon))
        {
            icon = LoadIcon(pet, frame);
            _frames.Add(frame, icon);
        }
        if (_notifyIcon!.Icon != icon)
        {
            _notifyIcon.Icon = icon;
            _normalIcon = icon;
        }
    }

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.ClientAreaAnimation)) return;
        _animationTimer!.Enabled = PopupMotion.Enabled;
        _frameClock.Reset();
        UpdateAnimation();
    }

    private bool HasPopup => _pomodoroPopupWindow?.IsOpen == true ||
        _settingsPopupWindow?.IsOpen == true || _reminderPopupWindow?.IsOpen == true;

    private void OnTrayHover(object? sender, MouseEventArgs e)
    {
        if (HasPopup || Control.MouseButtons != MouseButtons.None) return;
        _hoverPoint = Cursor.Position;
        _lastMove = Environment.TickCount64;
        if (_hoverTimer.Enabled) return;
        if (_preview?.IsClosing == true) _preview.Show();
        _hoverStart = Environment.TickCount64;
        _hoverTimer.Start();
    }

    private void CheckHover()
    {
        // NotifyIcon has no MouseLeave. Only check while the pointer is over the icon.
        // Allow queued mouse events to catch up during movement inside the icon.
        long now = Environment.TickCount64;
        if (HasPopup || (Cursor.Position != _hoverPoint && now - _lastMove >= 150))
        {
            HidePreview();
            return;
        }
        if (now - _hoverStart < 350 || (_preview?.IsOpen == true && now - _lastRefresh < 1000)) return;
        _preview ??= new TrayPreview();
        _preview.Update(_latestMetrics, _reminderService.GetRemainingTime(),
            _reminderService.CurrentMode == PomodoroMode.Break);
        if (!_preview.IsOpen) _preview.Show();
        _lastRefresh = now;
    }

    private void HidePreview()
    {
        _hoverTimer.Stop();
        _preview?.Hide();
    }

    private void OnMetricsUpdated(object? sender, SystemMetrics metrics) => _latestMetrics = metrics;

    private void OnTrayIconClick(object? sender, MouseEventArgs e)
    {
        HidePreview();
        StopFlashing();
        
        if (e.Button == MouseButtons.Left)
        {
            ShowPomodoroPopup(e.Location);
        }
        else if (e.Button == MouseButtons.Right)
        {
            ShowSettingsPopup(e.Location);
        }
    }

    /// <summary>
    /// 切换系统状态弹窗
    /// </summary>
    private void ShowSettingsPopup(System.Drawing.Point point)
    {
        // 如果设置弹窗已经显示，则关闭它
        if (_settingsPopupWindow != null && _settingsPopupWindow.IsOpen)
        {
            _settingsPopupWindow.Close();
            return;
        }

        if (_pomodoroPopupWindow != null && _pomodoroPopupWindow.IsOpen)
        {
            _pomodoroPopupWindow.Close();
        }

        _settingsPopupWindow?.Dispose();
        _settingsPopupWindow = new SettingsPopupWindow(
            _settingsService,
            _autoStartService,
            _systemMonitor,
            ShutdownApplication);
        _settingsPopupWindow.Closed += (sender, _) =>
        {
            if (ReferenceEquals(sender, _settingsPopupWindow)) _settingsPopupWindow = null;
        };
        _settingsPopupWindow.ShowAtBottomRight(bottomMargin: 20);
    }

    /// <summary>
    /// 显示番茄钟弹窗（切换显示/隐藏）
    /// </summary>
    private void ShowPomodoroPopup(System.Drawing.Point point)
    {
        // 如果番茄钟弹窗已经显示，则关闭它
        if (_pomodoroPopupWindow != null && _pomodoroPopupWindow.IsOpen)
        {
            _pomodoroPopupWindow.Close();
            return;
        }

        if (_settingsPopupWindow != null && _settingsPopupWindow.IsOpen)
        {
            _settingsPopupWindow.Close();
        }

        _pomodoroPopupWindow?.Dispose();
        _pomodoroPopupWindow = new PomodoroPopupWindow(_settingsService, _reminderService);
        _pomodoroPopupWindow.Closed += (sender, _) =>
        {
            if (ReferenceEquals(sender, _pomodoroPopupWindow)) _pomodoroPopupWindow = null;
        };
        _pomodoroPopupWindow.ShowAtBottomRight(bottomMargin: 20);
    }

    /// <summary>
    /// 显示设置窗口
    /// </summary>
    private void ShowSettingsWindow()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(
                _settingsService,
                _autoStartService);
            _settingsWindow.Closed += (s, e) => _settingsWindow = null;
        }

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        if (settings.CurrentPet.Look != _activePet) UpdateAnimation();

        // Setting an interval restarts a running session.
        if (_reminderService.FocusIntervalMinutes != settings.ReminderIntervalMinutes)
            _reminderService.SetInterval(settings.ReminderIntervalMinutes);
        if (_reminderService.BreakIntervalMinutes != settings.BreakIntervalMinutes)
            _reminderService.SetBreakInterval(settings.BreakIntervalMinutes);
    }

    private void ShutdownApplication()
    {
        System.Windows.Application.Current.Shutdown();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static void ReadFrame(PetLook look, int frame, byte[] pixels)
    {
        const int size = PetAnimationGenerator.TraySize;
        int pet = Array.FindIndex(PetProfile.Catalog, 0, (int)PetKind.Siamese + 1, p => p.Look == look);
        if (pet < 0)
        {
            var visual = new System.Windows.Media.DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawImage(PetAnimationGenerator.Render(look, frame, true), new Rect(0, 0, size, size));
            var target = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96,
                System.Windows.Media.PixelFormats.Pbgra32);
            target.Render(visual);
            target.CopyPixels(pixels, size * 4, 0);
            return;
        }
        using var stream = typeof(TrayIconManager).Assembly.GetManifestResourceStream("tray.frames")!;
        using var reader = new BinaryReader(stream);
        stream.Position = (pet * PetAnimationGenerator.FrameCount + frame) * sizeof(int);
        stream.Position = reader.ReadInt32();
        using var compressed = new DeflateStream(stream, CompressionMode.Decompress);
        compressed.ReadExactly(pixels, 0, size * size * 4);
    }

    private static Icon LoadIcon(PetLook pet, int frame)
    {
        const int size = PetAnimationGenerator.TraySize;
        var pixels = System.Buffers.ArrayPool<byte>.Shared.Rent(size * size * 4);
        using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            ReadFrame(pet, frame, pixels);
            var data = bmp.LockBits(new Rectangle(0, 0, size, size),
                System.Drawing.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
            try { Marshal.Copy(pixels, 0, data.Scan0, size * size * 4); }
            finally { bmp.UnlockBits(data); }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(pixels); }
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            // 用 Icon 构造函数克隆一份，然后立即释放原生 GDI 句柄
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private void ClearFrames()
    {
        _normalIcon = null;
        foreach (var icon in _frames.Values) icon.Dispose();
        _frames.Clear();
    }

    public void Dispose()
    {
        SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
        _systemMonitor.MetricsUpdated -= OnMetricsUpdated;
        _settingsService.SettingsChanged -= OnSettingsChanged;
        _reminderService.ReminderTriggered -= OnReminderTriggered;
        _reminderService.SessionEnded -= OnSessionEnded;

        _animationTimer?.Stop();
        _animationTimer?.Dispose();
        _hoverTimer.Stop();
        _preview?.Dismiss();
        _hoverTimer.Dispose();
        _alertFlashTimer?.Stop();
        _alertFlashTimer?.Dispose();
        _redIcon?.Dispose();
        _notifyIcon?.Dispose();
        ClearFrames();
        _settingsWindow?.Close();
        _settingsPopupWindow?.Dispose();
        _pomodoroPopupWindow?.Dispose();
        _reminderPopupWindow?.Dispose();
    }
}
