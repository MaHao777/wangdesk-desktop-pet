using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using WangDesk.App.Animations;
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

    internal event EventHandler? Closed;

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        _systemMonitor.ShowGpu = false;
        _closeTimer?.Stop();
        _refreshTimer?.Stop();
        Closed?.Invoke(this, EventArgs.Empty);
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
        _systemMonitor.ShowGpu = true;
        _popup.IsOpen = true;
        _closeTimer?.Start();
        _refreshTimer?.Start();
        LoadSettings();
        RefreshSystemStatus();
        PopupMotion.Open(_rootBorder!);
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
        _systemMonitor.ShowGpu = true;
        _popup.IsOpen = true;

        _closeTimer?.Start();
        _refreshTimer?.Start();
        PopupMotion.Open(_rootBorder!);
    }

    public void Close()
    {
        if (_isClosing || !_popup.IsOpen) return;
        _isClosing = true;
        PopupMotion.Close(_rootBorder!, () =>
        {
            if (!_isClosing) return;
            _popup.IsOpen = false;
            _isClosing = false;
        });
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
        var change = PopupTheme.ActionButton("更换桌宠", 88);
        change.Height = 32;
        DockPanel.SetDock(change, Dock.Right);
        header.Children.Add(change);
        var title = new TextBlock
        {
            Text = "系统状态", FontSize = 18, FontWeight = FontWeights.SemiBold,
            Foreground = TextColor, Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(title);
        stack.Children.Add(header);

        var pages = new Grid { ClipToBounds = true };
        stack.Children.Add(pages);
        var status = new StackPanel();
        pages.Children.Add(status);
        FrameworkElement? pets = null;
        bool picking = false;
        change.Click += (_, _) =>
        {
            pages.Height = pages.ActualHeight;
            if (pets == null)
            {
                pets = BuildPetPicker();
                pets.Visibility = Visibility.Collapsed;
                pages.Children.Add(pets);
            }
            picking = !picking;
            _systemMonitor.ShowGpu = !picking;
            if (picking) _refreshTimer?.Stop();
            else
            {
                RefreshSystemStatus();
                _refreshTimer?.Start();
            }
            title.Text = picking ? "托盘桌宠" : "系统状态";
            change.Content = picking ? "返回" : "更换桌宠";
            PopupMotion.Reveal(status, !picking, -18);
            PopupMotion.Reveal(pets, picking, 18);
        };

        var metrics = new StackPanel();
        metrics.Children.Add(CreateMetricRow("CPU", out _cpuValueText, out _cpuBar, PopupTheme.Cyan));
        metrics.Children.Add(CreateMetricRow("内存", out _memValueText, out _memBar, PopupTheme.Mint));
        metrics.Children.Add(CreateMetricRow("GPU", out _gpuValueText, out _gpuBar, PopupTheme.Brush(0xB59BFF)));
        status.Children.Add(Group(metrics));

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
        status.Children.Add(Group(details));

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
                            <Setter TargetName="Knob" Property="Margin" Value="18,2,2,2"/>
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
        status.Children.Add(Group(_autoStartCheckBox));

        var exit = PopupTheme.ActionButton("退出 WangDesk", 282);
        exit.Foreground = AccentColor;
        exit.Background = Brushes.Transparent;
        exit.Height = 32;
        exit.Click += (_, _) =>
        {
            Close();
            _shutdownAction();
        };
        status.Children.Add(exit);
        _rootBorder.Child = stack;
        _popup.Child = _rootBorder;
    }

    private FrameworkElement BuildPetPicker()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var grid = new UniformGrid { Columns = 3, Rows = 2 };
        panel.Children.Add(grid);
        var buttons = new Dictionary<PetKind, System.Windows.Controls.Button>();
        var caption = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center, Foreground = PopupTheme.Secondary,
            FontSize = 13, Margin = new Thickness(0, 16, 0, 0)
        };
        panel.Children.Add(caption);
        void Refresh()
        {
            foreach (var (pet, button) in buttons)
            {
                bool selected = pet == _settingsService.CurrentSettings.Pet;
                button.Background = selected ? PopupTheme.Blue : PopupTheme.Surface;
                if (selected) caption.Text = $"当前桌宠 · {button.ToolTip}";
            }
        }

        foreach (var (pet, name) in new[]
        {
            (PetKind.Teddy, "泰迪"), (PetKind.Shiba, "柴犬"), (PetKind.Beagle, "比格犬"),
            (PetKind.Tabby, "橘猫"), (PetKind.Calico, "三花猫"), (PetKind.Siamese, "暹罗猫")
        })
        {
            var button = PopupTheme.ActionButton(name, 86);
            button.Height = 108;
            button.Margin = new Thickness(4);
            button.ToolTip = name;
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            var content = new StackPanel();
            content.Children.Add(new System.Windows.Controls.Image
            {
                Width = 68, Height = 68, Source = PetAnimationGenerator.Render(pet, 16)
            });
            content.Children.Add(new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center });
            button.Content = content;
            button.Click += (_, _) =>
            {
                var settings = _settingsService.CurrentSettings;
                if (settings.Pet == pet) return;
                settings.Pet = pet;
                Refresh();
                _settingsService.SaveSettings();
            };
            buttons.Add(pet, button);
            grid.Children.Add(button);
        }
        Refresh();
        return panel;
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
            RenderTransform = new ScaleTransform(0, 1)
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
        if (storage.Count == 0) storage = _lastStorageSnapshot;
        else _lastStorageSnapshot = storage;

        // CPU
        if (_cpuValueText != null && _cpuBar != null)
        {
            _cpuValueText.Text = $"{metrics.CpuUsage:F0}%";
            UpdateBar(_cpuBar, metrics.CpuUsage);
        }

        // 内存
        if (_memValueText != null && _memBar != null)
        {
            _memValueText.Text = $"{metrics.MemoryUsagePercent:F0}%  ·  {metrics.MemoryUsedGB:F1} / {metrics.MemoryTotalGB:F1} GB";
            UpdateBar(_memBar, metrics.MemoryUsagePercent);
        }

        // GPU
        if (_gpuValueText != null && _gpuBar != null)
        {
            _gpuValueText.Text = $"{metrics.GpuUsage:F0}%";
            UpdateBar(_gpuBar, metrics.GpuUsage);
        }

        // 网络
        if (_netUpText != null) _netUpText.Text = $"↑  {metrics.NetworkSent}";
        if (_netDownText != null) _netDownText.Text = $"↓  {metrics.NetworkReceived}";

        // 磁盘（保留第一个子元素标签，更新后面的）
        RenderDriveRows(storage);
    }

    private static void UpdateBar(Border bar, double percent)
    {
        var scale = (ScaleTransform)bar.RenderTransform;
        var fraction = Math.Clamp(percent / 100, 0, 1);
        if (bar.IsVisible)
            PopupMotion.Tween(scale, ScaleTransform.ScaleXProperty, fraction, 320, frameRate: 30);
        else
            scale.ScaleX = fraction;
    }

    private List<StorageInfo> _renderedDrives = new();

    private void RenderDriveRows(List<StorageInfo> storage)
    {
        if (_drivePanel == null || storage.Count == 0)
        {
            return;
        }

        if (storage.Count == _renderedDrives.Count && storage.Zip(_renderedDrives).All(pair =>
            pair.First.DriveLetter == pair.Second.DriveLetter &&
            pair.First.AvailableGB == pair.Second.AvailableGB && pair.First.UsagePercent == pair.Second.UsagePercent))
            return;

        _renderedDrives = storage;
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
        var enabled = _autoStartCheckBox?.IsChecked ?? false;
        if (PopupMotion.Enabled && _autoStartCheckBox is { IsLoaded: true } toggle &&
            toggle.Template.FindName("Knob", toggle) is FrameworkElement knob)
        {
            // The template has already moved the knob. Preserve its previous screen position.
            var move = knob.RenderTransform as TranslateTransform ?? new TranslateTransform();
            knob.RenderTransform = move;
            PopupMotion.Tween(move, TranslateTransform.XProperty, 0, 185, move.X + (enabled ? -16 : 16));
        }
        settings.AutoStartEnabled = enabled;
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
