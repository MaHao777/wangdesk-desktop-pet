using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Button = System.Windows.Controls.Button;

namespace WangDesk.App.Views;

internal static class PopupMotion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    // Commit the final value first. Reversing an animation starts at its visible value,
    // and a completed clock never masks a later property change.
    public static void Tween(DependencyObject target, DependencyProperty property, double to,
        int milliseconds, double? from = null, Action? completed = null, bool exiting = false,
        int? frameRate = null)
    {
        double start = from ?? (double)target.GetValue(property);
        target.SetValue(property, to);
        var animated = (IAnimatable)target;
        if (!Enabled || Math.Abs(start - to) < 0.0001)
        {
            animated.BeginAnimation(property, null);
            completed?.Invoke();
            return;
        }

        var animation = new DoubleAnimation(start, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = exiting ? EasingMode.EaseIn : EasingMode.EaseOut }
        };
        if (frameRate.HasValue) Timeline.SetDesiredFrameRate(animation, frameRate);
        if (completed != null) animation.Completed += (_, _) => completed();
        animated.BeginAnimation(property, animation);
    }

    public static void Open(Border panel, bool resume = false)
    {
        panel.IsHitTestVisible = true;
        var scale = resume && panel.RenderTransform is ScaleTransform current ? current : new ScaleTransform();
        panel.RenderTransformOrigin = new System.Windows.Point(0.75, 1);
        panel.RenderTransform = scale;
        Tween(scale, ScaleTransform.ScaleXProperty, 1, 210, resume ? null : 0.965);
        Tween(scale, ScaleTransform.ScaleYProperty, 1, 210, resume ? null : 0.965);
        Tween(panel, UIElement.OpacityProperty, 1, 155, resume ? null : 0);
    }

    public static void Close(Border panel, Action closed)
    {
        panel.IsHitTestVisible = false;
        if (panel.RenderTransform is ScaleTransform scale)
        {
            Tween(scale, ScaleTransform.ScaleXProperty, 0.975, 130, exiting: true);
            Tween(scale, ScaleTransform.ScaleYProperty, 0.975, 130, exiting: true);
        }
        Tween(panel, UIElement.OpacityProperty, 0, 130, completed: closed, exiting: true);
    }

    public static void Reveal(UIElement element, bool show, double offset, bool vertical = false)
    {
        bool hidden = element.Visibility != Visibility.Visible;
        element.IsHitTestVisible = show;
        if (!Enabled || VisualTreeHelper.GetParent(element) is not UIElement { IsVisible: true })
        {
            element.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            element.RenderTransform = Transform.Identity;
            return;
        }

        var move = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = move;
        element.Visibility = Visibility.Visible;
        var axis = vertical ? TranslateTransform.YProperty : TranslateTransform.XProperty;
        Tween(move, axis, show ? 0 : offset, show ? 205 : 115, hidden ? offset : null);
        Tween(element, UIElement.OpacityProperty, show ? 1 : 0, show ? 175 : 95,
            hidden ? 0 : null, completed: () =>
            {
                if (!element.IsHitTestVisible) element.Visibility = Visibility.Collapsed;
            });
    }
}

// Keep the outer hit area stationary while the template responds to pointer and keyboard input.
internal sealed class MotionButton : Button
{
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != IsPressedProperty && e.Property != IsMouseOverProperty && e.Property != IsEnabledProperty)
            return;
        if (!IsLoaded || Template?.FindName("Face", this) is not Grid face) return;
        var scale = face.RenderTransform as ScaleTransform ?? new ScaleTransform();
        face.RenderTransform = scale;
        var pressed = IsEnabled && IsPressed;
        var hover = IsEnabled && IsMouseOver;
        var size = pressed ? 0.95 : hover ? 1.018 : 1;
        int duration = pressed ? 75 : 165;
        PopupMotion.Tween(scale, ScaleTransform.ScaleXProperty, size, duration);
        PopupMotion.Tween(scale, ScaleTransform.ScaleYProperty, size, duration);
        if (Template.FindName("Highlight", this) is Border highlight)
            PopupMotion.Tween(highlight, OpacityProperty, hover && !pressed ? 0.11 : 0, duration);
        if (Template.FindName("Shade", this) is Border shade)
            PopupMotion.Tween(shade, OpacityProperty, pressed ? 0.19 : 0, duration);
    }
}
