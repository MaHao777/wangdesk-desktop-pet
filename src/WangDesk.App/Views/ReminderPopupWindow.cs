using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace WangDesk.App.Views;

/// <summary>
/// 番茄钟到时提醒弹窗
/// </summary>
public class ReminderPopupWindow : IDisposable
{
    private readonly Popup _popup;
    private readonly Action? _onAcknowledge;
    private readonly string _title;
    private readonly string _hint;
    private readonly string _buttonText;
    private DispatcherTimer? _autoCloseTimer;
    private DispatcherTimer? _closeTimer;
    private Border? _rootBorder;
    private bool _isClosing;
    private bool _mouseHasEntered;

    private const int VkLButton = 0x01;
    private const int VkRButton = 0x02;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public bool IsOpen => _popup.IsOpen && !_isClosing;

    public ReminderPopupWindow(
        string title = "时间到啦！",
        string hint = "休息一下吧~",
        string buttonText = "知道了",
        Action? onAcknowledge = null)
    {
        _title = title;
        _hint = hint;
        _buttonText = buttonText;
        _onAcknowledge = onAcknowledge;

        _popup = new Popup
        {
            AllowsTransparency = true,
            Placement = PlacementMode.AbsolutePoint,
            StaysOpen = true
        };

        InitializeComponent();
        StartCloseTimer();
        StartAutoCloseTimer();

        _popup.Closed += OnPopupClosed;
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        _autoCloseTimer?.Stop();
        _closeTimer?.Stop();
    }

    public void ShowNearScreenPoint(System.Drawing.Point screenPoint)
    {
        _mouseHasEntered = false;
        _isClosing = false;
        ResetOutsideClickState();
        _popup.PlacementRectangle = new Rect(
            screenPoint.X - 120,
            screenPoint.Y - 10,
            240, 0);
        _popup.IsOpen = true;
        _closeTimer?.Start();
        _autoCloseTimer?.Start();
        PlayOpenAnimation();
    }

    public void ShowAtBottomRight(double rightMargin = 16, double bottomMargin = 16)
    {
        _mouseHasEntered = false;
        _isClosing = false;
        ResetOutsideClickState();

        // Use DIP coordinates and absolute offsets for stable bottom-right placement.
        var workArea = SystemParameters.WorkArea;
        _rootBorder?.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));

        var popupWidth = _rootBorder?.DesiredSize.Width > 0 ? _rootBorder.DesiredSize.Width : (_rootBorder?.Width ?? 240);
        var popupHeight = _rootBorder?.DesiredSize.Height > 0 ? _rootBorder.DesiredSize.Height : 140;

        var x = Math.Max(workArea.Left, workArea.Right - popupWidth - rightMargin);
        var y = Math.Max(workArea.Top, workArea.Bottom - popupHeight - bottomMargin);

        _popup.Placement = PlacementMode.Absolute;
        _popup.HorizontalOffset = x;
        _popup.VerticalOffset = y;
        _popup.IsOpen = true;

        _closeTimer?.Start();
        _autoCloseTimer?.Start();
        PlayOpenAnimation();
    }

    public void Close()
    {
        if (_isClosing || !_popup.IsOpen) return;
        _isClosing = true;
        PlayCloseAnimation();
    }

    private void PlayOpenAnimation()
    {
        if (_rootBorder == null) return;

        _rootBorder.Opacity = 0;
        _rootBorder.RenderTransform = new TranslateTransform(0, 15);

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        var slideUp = new DoubleAnimation(15, 0, TimeSpan.FromMilliseconds(300))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        _rootBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        ((TranslateTransform)_rootBorder.RenderTransform).BeginAnimation(TranslateTransform.YProperty, slideUp);
    }

    private void PlayCloseAnimation()
    {
        if (_rootBorder == null)
        {
            _popup.IsOpen = false;
            return;
        }

        _rootBorder.RenderTransform ??= new TranslateTransform(0, 0);

        var fadeOut = new DoubleAnimation(_rootBorder.Opacity, 0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };

        var slideDown = new DoubleAnimation(0, 10, TimeSpan.FromMilliseconds(200))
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

    private void StartAutoCloseTimer()
    {
        _autoCloseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(8)
        };
        _autoCloseTimer.Tick += (s, e) =>
        {
            _autoCloseTimer.Stop();
            Close();
        };
    }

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
            // 鼠标在内部时重置自动关闭
            _autoCloseTimer?.Stop();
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
        var message = new DockPanel { Margin = new Thickness(0, 2, 0, 18) };
        message.Children.Add(PopupTheme.AppIcon(48));
        var copy = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        copy.Children.Add(new TextBlock
        {
            Text = _title, Foreground = PopupTheme.Text, FontSize = 17,
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
        });
        copy.Children.Add(new TextBlock
        {
            Text = _hint, Foreground = PopupTheme.Secondary, FontSize = 13,
            Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap
        });
        message.Children.Add(copy);
        stack.Children.Add(message);

        var acknowledge = PopupTheme.ActionButton(_buttonText, 282, primary: true);
        acknowledge.Click += (_, _) =>
        {
            _onAcknowledge?.Invoke();
            Close();
        };
        stack.Children.Add(acknowledge);
        _rootBorder.Child = stack;
        _popup.Child = _rootBorder;
    }

    public void Dispose()
    {
        _autoCloseTimer?.Stop();
        _closeTimer?.Stop();
        _popup.IsOpen = false;
    }
}
