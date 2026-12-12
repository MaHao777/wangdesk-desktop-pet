using System.Windows.Documents;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WangDesk.App.Models;
using Cursor = System.Windows.Forms.Cursor;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace WangDesk.App.Views;

internal sealed class TrayPreview
{
    private readonly Popup _popup;
    private readonly TextBlock _cpu, _memory, _up, _down, _mode, _remaining;

    public bool IsClosing { get; private set; }
    public bool IsOpen => _popup.IsOpen && !IsClosing;

    public TrayPreview()
    {
        var frame = PopupTheme.Panel();
        frame.Width = 236;
        frame.CornerRadius = new CornerRadius(18);
        frame.Padding = new Thickness(16, 13, 16, 13);
        var stack = new StackPanel();
        frame.Child = stack;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        header.Children.Add(PopupTheme.AppIcon(22));
        header.Children.Add(new TextBlock
        {
            Text = "旺旺桌宠", Foreground = PopupTheme.Text, FontSize = 14,
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);
        (_cpu, _) = Row("CPU");
        (_memory, _) = Row("内存");
        (_up, _) = Row("上传");
        (_down, _) = Row("下载");
        stack.Children.Add(new Border { Background = PopupTheme.Track, Height = 1, Margin = new Thickness(0, 7, 0, 6) });
        (_remaining, _mode) = Row("");

        (TextBlock, TextBlock) Row(string label)
        {
            var row = new Grid { Height = 22 };
            var title = new TextBlock { Text = label, Foreground = PopupTheme.Secondary, FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center };
            var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Foreground = PopupTheme.Text };
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            row.Children.Add(title);
            row.Children.Add(value);
            stack.Children.Add(row);
            return (value, title);
        }

        _popup = new Popup { Child = frame, AllowsTransparency = true, StaysOpen = true,
            Placement = PlacementMode.Absolute, IsHitTestVisible = false };
    }

    public void Show()
    {
        if (IsOpen) return;
        if (IsClosing && _popup.IsOpen)
        {
            IsClosing = false;
            PopupMotion.Open((Border)_popup.Child, resume: true);
            return;
        }
        IsClosing = false;
        var cursor = Cursor.Position;
        var area = Screen.FromPoint(cursor).WorkingArea;
        var frame = (Border)_popup.Child;
        frame.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        using var screen = System.Drawing.Graphics.FromHwnd(0);
        double scale = screen.DpiX / 96.0;
        double width = frame.DesiredSize.Width, height = frame.DesiredSize.Height;
        double y = cursor.Y / scale - height - 26;
        if (y < area.Top / scale) y = cursor.Y / scale + 26;
        _popup.HorizontalOffset = Math.Max(area.Left / scale + 6,
            Math.Min(cursor.X / scale - width / 2, area.Right / scale - width - 6));
        _popup.VerticalOffset = Math.Min(y, area.Bottom / scale - height - 8);
        _popup.IsOpen = true;
        PopupMotion.Open(frame);
    }

    public void Update(SystemMetrics metrics, TimeSpan remaining, bool resting)
    {
        _cpu.Text = $"{metrics.CpuUsage:0.#}%";
        _memory.Text = $"{metrics.MemoryUsagePercent:0.#}%  ({metrics.MemoryUsedGB:F1}/{metrics.MemoryTotalGB:F1} GB)";
        _up.Text = metrics.NetworkSent;
        _down.Text = metrics.NetworkReceived;
        _mode.Text = resting ? "休息剩余" : "专注剩余";
        _remaining.Text = $"{(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}";
        _remaining.Foreground = _mode.Foreground = resting ? PopupTheme.Mint : PopupTheme.Cyan;
    }

    public void Hide()
    {
        if (!IsOpen) return;
        IsClosing = true;
        PopupMotion.Close((Border)_popup.Child, () =>
        {
            if (IsClosing) Dismiss();
        });
    }

    public void Dismiss()
    {
        IsClosing = false;
        _popup.IsOpen = false;
    }
}
