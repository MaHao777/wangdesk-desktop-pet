using System.Drawing;
using System.Runtime.InteropServices;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WangDesk.App.Animations;
using WangDesk.App.Models;
using WangDesk.App.Views;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;

namespace WangDesk.App.Services;

/// <summary>
/// 托盘图标管理服务
/// </summary>
public class TrayIconManager : IDisposable
{
    private sealed class MetricsSnapshot
    {
        public double CpuUsage { get; init; }
        public double MemoryUsagePercent { get; init; }
        public double MemoryTotalGB { get; init; }
        public double MemoryUsedGB { get; init; }
        public string NetworkSent { get; init; } = "0 B/s";
        public string NetworkReceived { get; init; } = "0 B/s";

        public static MetricsSnapshot Empty { get; } = new();
    }

    private NotifyIcon? _notifyIcon;
    private readonly PetAnimationGenerator _animationGenerator;
    private System.Windows.Forms.Timer? _animationTimer;
    private System.Windows.Forms.Timer? _tooltipUpdateTimer;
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
    private PetKind _activePet;
    private Icon? _normalIcon;
    private Icon? _redIcon;
    private readonly object _metricsLock = new();
    private MetricsSnapshot _latestMetrics = MetricsSnapshot.Empty;

    private long _animationPerfCount;
    private double _animationPerfTotalMs;
    private double _animationPerfMaxMs;
    private long _iconConvertPerfCount;
    private double _iconConvertPerfTotalMs;
    private double _iconConvertPerfMaxMs;
    private long _tooltipPerfCount;
    private double _tooltipPerfTotalMs;
    private double _tooltipPerfMaxMs;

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
            Text = "旺旺桌宠 - CPU: 0%",
            Visible = true
        };

        _animationTimer = new System.Windows.Forms.Timer();
        _animationTimer.Interval = 30;
        UpdateAnimation();
        _animationTimer.Tick += (s, e) => UpdateAnimation();
        _animationTimer.Start();

        _tooltipUpdateTimer = new System.Windows.Forms.Timer();
        _tooltipUpdateTimer.Interval = 1000;
        _tooltipUpdateTimer.Tick += (s, e) => UpdateTooltip();
        _tooltipUpdateTimer.Start();

        _alertFlashTimer = new System.Windows.Forms.Timer();
        _alertFlashTimer.Interval = 500;
        _alertFlashTimer.Tick += (s, e) => FlashAlertIcon();

        _systemMonitor.MetricsUpdated += OnMetricsUpdated;
        _systemMonitor.StartMonitoring();

        _notifyIcon.MouseClick += OnTrayIconClick;
        _notifyIcon.MouseMove += OnTrayIconMouseMove;
        _notifyIcon.BalloonTipClicked += OnBalloonTipClicked;

        _settingsService.SettingsChanged += OnSettingsChanged;
        _reminderService.ReminderTriggered += OnReminderTriggered;
        _reminderService.SessionEnded += OnSessionEnded;
    }

    /// <summary>
    /// 更新动画
    /// </summary>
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

        var updateSw = Stopwatch.StartNew();
        _animationGenerator.CpuUsage = GetLatestMetricsSnapshot().CpuUsage;

        var elapsed = Math.Min(_frameClock.Elapsed.TotalSeconds, 0.1);
        _frameClock.Restart();
        int frame = PopupMotion.Enabled ? _animationGenerator.Advance(elapsed) : 16;
        var pet = _settingsService.CurrentSettings.Pet;
        if (pet != _activePet)
        {
            _activePet = pet;
            ClearFrames();
        }

        if (!_frames.TryGetValue(frame, out var icon))
        {
            var convertSw = Stopwatch.StartNew();
            icon = ConvertDrawingImageToIcon(PetAnimationGenerator.Render(pet, frame, tray: true));
            _frames.Add(frame, icon);
            TrackPerf("ConvertDrawingImageToIcon", convertSw.Elapsed.TotalMilliseconds,
                ref _iconConvertPerfCount, ref _iconConvertPerfTotalMs, ref _iconConvertPerfMaxMs,
                interval: 120, slowThresholdMs: 8);
        }
        if (_notifyIcon!.Icon != icon)
        {
            _notifyIcon.Icon = icon;
            _normalIcon = icon;
        }

        updateSw.Stop();
        TrackPerf(
            "UpdateAnimation",
            updateSw.Elapsed.TotalMilliseconds,
            ref _animationPerfCount,
            ref _animationPerfTotalMs,
            ref _animationPerfMaxMs,
            interval: 120,
            slowThresholdMs: 16);
    }

    /// <summary>
    /// 更新托盘提示
    /// </summary>
    private void UpdateTooltip()
    {
        var tooltipSw = Stopwatch.StartNew();
        var metrics = GetLatestMetricsSnapshot();
        var remaining = _reminderService.GetRemainingTime();
        var modeLabel = _reminderService.CurrentMode == PomodoroMode.Break ? "休息" : "专注";

        var tooltip = $"旺旺桌宠\n" +
                      $"CPU: {metrics.CpuUsage}%\n" +
                      $"内存: {metrics.MemoryUsagePercent}% ({metrics.MemoryUsedGB:F1}/{metrics.MemoryTotalGB:F1} GB)\n" +
                      $"上传: {metrics.NetworkSent}\n" +
                      $"下载: {metrics.NetworkReceived}\n" +
                      $"{modeLabel}剩余: {(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}min";

        _notifyIcon!.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip;

        tooltipSw.Stop();
        TrackPerf(
            "UpdateTooltip",
            tooltipSw.Elapsed.TotalMilliseconds,
            ref _tooltipPerfCount,
            ref _tooltipPerfTotalMs,
            ref _tooltipPerfMaxMs,
            interval: 30,
            slowThresholdMs: 4);
    }

    /// <summary>
    /// 系统监控数据更新事件
    /// </summary>
    private void OnMetricsUpdated(object? sender, SystemMetrics metrics)
    {
        var snapshot = new MetricsSnapshot
        {
            CpuUsage = metrics.CpuUsage,
            MemoryUsagePercent = metrics.MemoryUsagePercent,
            MemoryTotalGB = metrics.MemoryTotalGB,
            MemoryUsedGB = metrics.MemoryUsedGB,
            NetworkSent = metrics.NetworkSent,
            NetworkReceived = metrics.NetworkReceived
        };

        lock (_metricsLock)
        {
            _latestMetrics = snapshot;
        }
    }

    /// <summary>
    /// 托盘图标点击事件
    /// </summary>
    private void OnTrayIconClick(object? sender, MouseEventArgs e)
    {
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
    /// 托盘图标鼠标移动事件
    /// </summary>
    private void OnTrayIconMouseMove(object? sender, MouseEventArgs e)
    {
        // 鼠标悬停时显示系统状态提示（由UpdateTooltip处理）
    }

    /// <summary>
    /// 显示设置弹窗（切换显示/隐藏）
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

    private MetricsSnapshot GetLatestMetricsSnapshot()
    {
        lock (_metricsLock)
        {
            return _latestMetrics;
        }
    }

    private static void TrackPerf(
        string name,
        double elapsedMs,
        ref long count,
        ref double totalMs,
        ref double maxMs,
        int interval,
        double slowThresholdMs)
    {
        count++;
        totalMs += elapsedMs;
        maxMs = Math.Max(maxMs, elapsedMs);

        if (elapsedMs >= slowThresholdMs)
        {
            Debug.WriteLine($"[Perf][{name}] slow {elapsedMs:F2}ms");
        }

        if (count % interval == 0)
        {
            var avgMs = totalMs / count;
            Debug.WriteLine($"[Perf][{name}] samples={count} avg={avgMs:F2}ms max={maxMs:F2}ms");
        }
    }

    /// <summary>
    /// 将DrawingImage转换为Icon
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private Icon ConvertDrawingImageToIcon(DrawingImage drawingImage)
    {
        // 使用适中分辨率渲染，减少 GDI+ 负担
        int size = 64;
        var drawingVisual = new DrawingVisual();
        using (var drawingContext = drawingVisual.RenderOpen())
        {
            drawingContext.DrawImage(drawingImage, new Rect(0, 0, size, size));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawingVisual);

        // 转换为Icon
        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(stream);
        stream.Position = 0;

        using var bmp = new Bitmap(stream);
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
        _systemMonitor.MetricsUpdated -= OnMetricsUpdated;
        _settingsService.SettingsChanged -= OnSettingsChanged;
        _reminderService.ReminderTriggered -= OnReminderTriggered;
        _reminderService.SessionEnded -= OnSessionEnded;

        _animationTimer?.Stop();
        _animationTimer?.Dispose();
        _tooltipUpdateTimer?.Stop();
        _tooltipUpdateTimer?.Dispose();
        _alertFlashTimer?.Stop();
        _alertFlashTimer?.Dispose();
        _redIcon?.Dispose();
        _notifyIcon?.Dispose();
        ClearFrames();
        _settingsWindow?.Close();
        _settingsPopupWindow?.Close();
        _pomodoroPopupWindow?.Close();
        _reminderPopupWindow?.Close();
    }
}
