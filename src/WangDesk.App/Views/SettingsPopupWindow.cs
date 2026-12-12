using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using WangDesk.App.Models;
using WangDesk.App.Services;

using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace WangDesk.App.Views;

/// <summary>
/// 右键设置弹窗 - 点击外部区域时渐渐向下消失
/// </summary>
public class SettingsPopupWindow : IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IAutoStartService _autoStartService;
    private readonly ISystemMonitorService _systemMonitor;
    private readonly Action _shutdownAction;
    private readonly Popup _popup;
    private DispatcherTimer? _closeTimer;
    private DispatcherTimer? _refreshTimer;
    private Border? _rootBorder;
    private bool _isClosing;
    private bool _mouseHasEntered;
    private System.Windows.Controls.CheckBox? _autoStartCheckBox;

    // 系统状态 UI 元素
    private TextBlock? _cpuValueText;
    private Border? _cpuBar;
    private TextBlock? _memValueText;
    private Border? _memBar;
    private TextBlock? _gpuValueText;
    private Border? _gpuBar;
    private TextBlock? _netUpText;
    private TextBlock? _netDownText;
    private StackPanel? _drivePanel;
    private static List<StorageInfo> _lastStorageSnapshot = new();

    private static readonly SolidColorBrush AccentColor = PopupTheme.Brush(0xFF8986);
    private static readonly SolidColorBrush TextColor = PopupTheme.Text;
    private static readonly SolidColorBrush SubTextColor = PopupTheme.Secondary;
    private const int VkLButton = 0x01;
    private const int VkRButton = 0x02;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public bool IsOpen => _popup.IsOpen && !_isClosing;

    public SettingsPopupWindow(
        ISettingsService settingsService,
        IAutoStartService autoStartService,
        ISystemMonitorService systemMonitor,
        Action shutdownAction)
    {
        _settingsService = settingsService;
        _autoStartService = autoStartService;
        _systemMonitor = systemMonitor;
        _shutdownAction = shutdownAction;

        _popup = new Popup
        {
            AllowsTransparency = true,
            Placement = PlacementMode.AbsolutePoint,
            StaysOpen = true
        };

        InitializeComponent();
        LoadSettings();
        StartCloseTimer();
        StartRefreshTimer();

        _popup.Closed += OnPopupClosed;
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        _closeTimer?.Stop();
        _refreshTimer?.Stop();
    }

    public void ShowNearScreenPoint(System.Drawing.Point screenPoint)
    {
        _mouseHasEntered = false;
        _isClosing = false;
        ResetOutsideClickState();
        _popup.Placement = PlacementMode.AbsolutePoint;
        _popup.PlacementRectangle = new Rect(
            screenPoint.X - 110,
            screenPoint.Y - 10,
            220, 0);
        _popup.IsOpen = true;
        _closeTimer?.Start();
        _refreshTimer?.Start();
        LoadSettings();
        RefreshSystemStatus();
        PlayOpenAnimation();
    }

    public void ShowAtBottomRight(double rightMargin = 16, double bottomMargin = 16)
    {
        _mouseHasEntered = false;
        _isClosing = false;
        ResetOutsideClickState();

        LoadSettings();
        RefreshSystemStatus(forceWhenClosed: true);

        var workArea = SystemParameters.WorkArea;
        _rootBorder?.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));

        var popupWidth = _rootBorder?.DesiredSize.Width > 0 ? _rootBorder.DesiredSize.Width : (_rootBorder?.Width ?? 320);
        var popupHeight = _rootBorder?.DesiredSize.Height > 0 ? _rootBorder.DesiredSize.Height : 480;

        var x = Math.Max(workArea.Left, workArea.Right - popupWidth - rightMargin);
        var y = Math.Max(workArea.Top, workArea.Bottom - popupHeight - bottomMargin);

        _popup.Placement = PlacementMode.Absolute;
        _popup.HorizontalOffset = x;
        _popup.VerticalOffset = y;
        _popup.IsOpen = true;

        _closeTimer?.Start();
        _refreshTimer?.Start();
        PlayOpenAnimation();
    }

    private void PlayOpenAnimation()
    {
        if (_rootBorder == null) return;

        _rootBorder.Opacity = 0;
        _rootBorder.RenderTransform = new TranslateTransform(0, 12);

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        var slideUp = new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        _rootBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        ((TranslateTransform)_rootBorder.RenderTransform).BeginAnimation(TranslateTransform.YProperty, slideUp);
    }

    public void Close()
    {
        if (_isClosing || !_popup.IsOpen) return;
        _isClosing = true;
        PlayCloseAnimation();
    }

    /// <summary>
    /// 关闭动画 - 渐渐向下消失
    /// </summary>
    private void PlayCloseAnimation()
    {
        if (_rootBorder == null)
        {
            _popup.IsOpen = false;
            return;
        }

        _rootBorder.RenderTransform ??= new TranslateTransform(0, 0);

        // 透明度渐隐
        var fadeOut = new DoubleAnimation(_rootBorder.Opacity, 0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };

        // 向下滑出
        var slideDown = new DoubleAnimation(0, 15, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };

        fadeOut.Completed += (s, e) =>
        {
            _popup.IsOpen = false;
            _isClosing = false;
        };

        _rootBorder.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        ((TranslateTransform)_rootBorder.RenderTransform).BeginAnimation(TranslateTransform.YProperty, slideDown);
    }

    private void StartCloseTimer()
    {
        _closeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
        _closeTimer.Tick += (s, e) => CheckMousePosition();
    }

    /// <summary>
    /// 检测鼠标是否在弹窗外部，如果鼠标曾进入过弹窗后移出则关闭
    /// </summary>
    private void CheckMousePosition()
    {
        if (!_popup.IsOpen || _rootBorder == null) return;

        var mousePos = Mouse.GetPosition(_rootBorder);
        var width = _rootBorder.ActualWidth;
        var height = _rootBorder.ActualHeight;

        var isInside = mousePos.X >= -5 && mousePos.X <= width + 5 &&
                       mousePos.Y >= -5 && mousePos.Y <= height + 5;

        if (isInside)
        {
            _mouseHasEntered = true;
        }
        else if (HasOutsideClick() || _mouseHasEntered)
        {
            Close();
        }
    }

    private static bool HasOutsideClick()
    {
        return (GetAsyncKeyState(VkLButton) & 0x0001) != 0 ||
               (GetAsyncKeyState(VkRButton) & 0x0001) != 0;
    }

    private static void ResetOutsideClickState()
    {
        _ = GetAsyncKeyState(VkLButton);
        _ = GetAsyncKeyState(VkRButton);
    }

    private void InitializeComponent()
    {
        _rootBorder = PopupTheme.Panel();
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        header.Children.Add(PopupTheme.AppIcon(32));
        header.Children.Add(new TextBlock
        {
            Text = "系统状态", FontSize = 18, FontWeight = FontWeights.SemiBold,
            Foreground = TextColor, Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);

        var metrics = new StackPanel();
        metrics.Children.Add(CreateMetricRow("CPU", out _cpuValueText, out _cpuBar, PopupTheme.Cyan));
        metrics.Children.Add(CreateMetricRow("内存", out _memValueText, out _memBar, PopupTheme.Mint));
        metrics.Children.Add(CreateMetricRow("GPU", out _gpuValueText, out _gpuBar, PopupTheme.Brush(0xB59BFF)));
        stack.Children.Add(Group(metrics));

        var details = new StackPanel();
        details.Children.Add(SectionTitle("网络"));
        var network = new Grid();
        _netUpText = new TextBlock { Foreground = PopupTheme.Mint, FontSize = 13 };
        _netDownText = new TextBlock
        {
            Foreground = PopupTheme.Cyan, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right
        };
        network.Children.Add(_netUpText);
        network.Children.Add(_netDownText);
        details.Children.Add(network);
        details.Children.Add(new Border { Height = 1, Background = PopupTheme.Track, Margin = new Thickness(0, 12, 0, 10) });
        _drivePanel = new StackPanel();
        _drivePanel.Children.Add(SectionTitle("磁盘"));
        details.Children.Add(new ScrollViewer
        {
            Content = _drivePanel, MaxHeight = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        stack.Children.Add(Group(details));

        _autoStartCheckBox = new System.Windows.Controls.CheckBox
        {
            Content = "开机自启", Foreground = TextColor, FontSize = 14, Cursor = Cursors.Hand,
            Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
                <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
                    <Grid Background="Transparent">
                        <ContentPresenter VerticalAlignment="Center"/>
                        <Border x:Name="Track" Width="40" Height="24" HorizontalAlignment="Right"
                                CornerRadius="12" Background="#596173">
                            <Ellipse x:Name="Knob" Width="20" Height="20" Fill="White"
                                     Margin="2" HorizontalAlignment="Left"/>
                        </Border>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsChecked" Value="True">
                            <Setter TargetName="Track" Property="Background" Value="#30B967"/>
                            <Setter TargetName="Knob" Property="HorizontalAlignment" Value="Right"/>
                        </Trigger>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter TargetName="Track" Property="Opacity" Value="0.85"/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
                """)
        };
        _autoStartCheckBox.Checked += OnAutoStartChanged;
        _autoStartCheckBox.Unchecked += OnAutoStartChanged;
        stack.Children.Add(Group(_autoStartCheckBox));

        var exit = PopupTheme.ActionButton("退出 WangDesk", 282);
        exit.Foreground = AccentColor;
        exit.Background = Brushes.Transparent;
        exit.Height = 32;
        exit.Click += (_, _) =>
        {
            Close();
            _shutdownAction();
        };
        stack.Children.Add(exit);
        _rootBorder.Child = stack;
        _rootBorder.Loaded += (_, _) => RefreshSystemStatus();
        _popup.Child = _rootBorder;
    }

    private static Border Group(UIElement content) => new()
    {
        Background = PopupTheme.Surface, CornerRadius = new CornerRadius(16),
        Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 0, 0, 10),
        Child = content
    };

    private static TextBlock SectionTitle(string title) => new()
    {
        Text = title, Foreground = TextColor, FontWeight = FontWeights.Medium,
        FontSize = 13, Margin = new Thickness(0, 0, 0, 4)
    };

    private static StackPanel CreateMetricRow(string label, out TextBlock valueText, out Border progressBar, SolidColorBrush barColor)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 5, 0, 6) };

        var headerRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labelText = new TextBlock
        {
            Text = label,
            Foreground = SubTextColor,
            FontSize = 13
        };
        Grid.SetColumn(labelText, 0);
        headerRow.Children.Add(labelText);

        valueText = new TextBlock
        {
            Text = "0%",
            Foreground = TextColor,
            FontSize = 13,
            FontWeight = FontWeights.Medium
        };
        Grid.SetColumn(valueText, 1);
        headerRow.Children.Add(valueText);
        panel.Children.Add(headerRow);

        // 进度条背景
        var barBg = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Background = PopupTheme.Track
        };

        // 进度条填充
        progressBar = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Background = barColor,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };

        var barGrid = new Grid();
        barGrid.Children.Add(barBg);
        barGrid.Children.Add(progressBar);
        panel.Children.Add(barGrid);

        return panel;
    }

    /// <summary>
    /// 创建磁盘信息行
    /// </summary>
    private static Grid CreateDriveRow(StorageInfo drive)
    {
        var row = new Grid { Margin = new Thickness(2, 2, 2, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var driveLabel = new TextBlock
        {
            Text = drive.DriveLetter,
            Foreground = SubTextColor,
            FontSize = 13,
            Width = 22
        };
        Grid.SetColumn(driveLabel, 0);
        row.Children.Add(driveLabel);

        // 迷你进度条
        var miniBarBg = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = PopupTheme.Track,
            VerticalAlignment = VerticalAlignment.Center
        };
        var miniBar = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = drive.UsagePercent > 85
                ? AccentColor
                : PopupTheme.Brush(0xFFBF68),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var miniBarGrid = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0)
        };
        miniBarGrid.Children.Add(miniBarBg);
        miniBarGrid.Children.Add(miniBar);
        Grid.SetColumn(miniBarGrid, 1);
        row.Children.Add(miniBarGrid);

        // 布局完成后设置进度条宽度
        miniBarGrid.SizeChanged += (s, e) =>
        {
            miniBar.Width = miniBarGrid.ActualWidth * Math.Min(drive.UsagePercent, 100) / 100.0;
        };

        var infoText = new TextBlock
        {
            Text = $"{drive.UsagePercent:F0}%  {drive.AvailableGB:F0} GB 可用",
            Foreground = SubTextColor,
            FontSize = 12
        };
        Grid.SetColumn(infoText, 2);
        row.Children.Add(infoText);

        return row;
    }

    private void StartRefreshTimer()
    {
        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _refreshTimer.Tick += (s, e) => RefreshSystemStatus();
    }

    /// <summary>
    /// 刷新系统状态显示
    /// </summary>
    private void RefreshSystemStatus(bool forceWhenClosed = false)
    {
        if (!forceWhenClosed && !_popup.IsOpen) return;

        var metrics = _systemMonitor.GetMetrics();
        var storage = _systemMonitor.GetStorageInfo();
        var storageToRender = storage;

        if (storageToRender.Count == 0 && _lastStorageSnapshot.Count > 0)
        {
            storageToRender = _lastStorageSnapshot;
        }
        else if (storageToRender.Count > 0)
        {
            _lastStorageSnapshot = storageToRender
                .Select(static drive => new StorageInfo
                {
                    DriveLetter = drive.DriveLetter,
                    DriveName = drive.DriveName,
                    UsagePercent = drive.UsagePercent,
                    UsedGB = drive.UsedGB,
                    AvailableGB = drive.AvailableGB,
                    TotalGB = drive.TotalGB
                })
                .ToList();
        }

        // CPU
        if (_cpuValueText != null && _cpuBar != null)
        {
            _cpuValueText.Text = $"{metrics.CpuUsage:F0}%";
            // 进度条宽度 = 父容器可用宽度 * 百分比
            var parent = _cpuBar.Parent as Grid;
            if (parent != null && parent.ActualWidth > 0)
            {
                _cpuBar.Width = parent.ActualWidth * Math.Min(metrics.CpuUsage, 100) / 100.0;
            }
        }

        // 内存
        if (_memValueText != null && _memBar != null)
        {
            _memValueText.Text = $"{metrics.MemoryUsagePercent:F0}%  ·  {metrics.MemoryUsedGB:F1} / {metrics.MemoryTotalGB:F1} GB";
            var parent = _memBar.Parent as Grid;
            if (parent != null && parent.ActualWidth > 0)
            {
                _memBar.Width = parent.ActualWidth * Math.Min(metrics.MemoryUsagePercent, 100) / 100.0;
            }
        }

        // GPU
        if (_gpuValueText != null && _gpuBar != null)
        {
            _gpuValueText.Text = $"{metrics.GpuUsage:F0}%";
            var parent = _gpuBar.Parent as Grid;
            if (parent != null && parent.ActualWidth > 0)
            {
                _gpuBar.Width = parent.ActualWidth * Math.Min(metrics.GpuUsage, 100) / 100.0;
            }
        }

        // 网络
        if (_netUpText != null) _netUpText.Text = $"↑  {metrics.NetworkSent}";
        if (_netDownText != null) _netDownText.Text = $"↓  {metrics.NetworkReceived}";

        // 磁盘（保留第一个子元素标签，更新后面的）
        RenderDriveRows(storageToRender);
    }

    private void RenderDriveRows(List<StorageInfo> storage)
    {
        if (_drivePanel == null || storage.Count == 0)
        {
            return;
        }

        while (_drivePanel.Children.Count > 1)
        {
            _drivePanel.Children.RemoveAt(_drivePanel.Children.Count - 1);
        }

        foreach (var drive in storage)
        {
            _drivePanel.Children.Add(CreateDriveRow(drive));
        }
    }

    private void LoadSettings()
    {
        if (_autoStartCheckBox == null) return;
        var settings = _settingsService.CurrentSettings;
        // 临时取消事件避免触发保存
        _autoStartCheckBox.Checked -= OnAutoStartChanged;
        _autoStartCheckBox.Unchecked -= OnAutoStartChanged;
        _autoStartCheckBox.IsChecked = settings.AutoStartEnabled;
        _autoStartCheckBox.Checked += OnAutoStartChanged;
        _autoStartCheckBox.Unchecked += OnAutoStartChanged;
    }

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        var settings = _settingsService.CurrentSettings;
        settings.AutoStartEnabled = _autoStartCheckBox?.IsChecked ?? false;
        _settingsService.SaveSettings();
        _autoStartService.SetAutoStart(settings.AutoStartEnabled);
    }

    public void Dispose()
    {
        _closeTimer?.Stop();
        _refreshTimer?.Stop();
        _popup.IsOpen = false;
    }
}
