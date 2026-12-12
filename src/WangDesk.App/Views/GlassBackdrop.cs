using System.Runtime.InteropServices;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;

namespace WangDesk.App.Views;

internal sealed class GlassBackdrop : Border
{
    private static Compositor? _compositor;
    private static Windows.System.DispatcherQueueController? _queue;
    private DesktopWindowTarget? _target;
    private SpriteVisual? _sprite;
    // The WPF HWND draws the controls. Its companion HWND has no redirection
    // bitmap and draws only a clipped, compositor-managed live backdrop.
    private bool IsLive => _target != null;
    private const int PopupStyle = unchecked((int)0x80000000);
    private const int NoActivateToolWindow = 0x08000080;
    private const int NoRedirectionBitmap = 0x00200000;
    private const int Transparent = 0x20;
    private const int UseHostBackdropBrush = 17;

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositorDesktopInterop
    {
        void CreateDesktopWindowTarget(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out nint target);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Options { public int Size, ThreadType, Apartment; }
    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(Options options, out nint controller);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    private HwndSource? _layer;
    private HwndSource? _host;
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == 0x47 && _layer != null) Position(); // WM_WINDOWPOSCHANGED
        return 0;
    }

    private void Position()
    {
        if (_host?.RootVisual == null || _layer == null || _sprite == null) return;
        var pos = _host.RootVisual.PointToScreen(new System.Windows.Point());
        SetWindowPos(_layer.Handle, _host.Handle, (int)pos.X, (int)pos.Y,
            (int)Math.Ceiling(_sprite.Size.X), (int)Math.Ceiling(_sprite.Size.Y), 0x50);
    }

    private void Release()
    {
        if (_host is { IsDisposed: false }) _host.RemoveHook(OnMessage);
        _host = null;
        if (_target != null) _target.Root = null;
        _target?.Dispose();
        _target = null;
        _sprite?.Brush?.Dispose();
        _sprite?.Dispose();
        _sprite = null;
        _layer?.Dispose();
        _layer = null;
    }

    public GlassBackdrop()
    {
        Loaded += (_, _) => Dispatcher.InvokeAsync(Apply);
        SizeChanged += (_, _) => Resize();
        Unloaded += (_, _) => Release();
    }

    // The compositor layer is a separate HWND. Mirror the animated WPF values
    // only when they change, without a frame timer while the popup is idle.
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == OpacityProperty || e.Property == RenderTransformProperty ||
            e.Property == RenderTransformOriginProperty)
            SyncMotion();
    }

    private void SyncMotion()
    {
        if (_sprite == null) return;
        var origin = RenderTransformOrigin;
        var matrix = RenderTransform.Value;
        _sprite.CenterPoint = new Vector3(_sprite.Size.X * (float)origin.X, _sprite.Size.Y * (float)origin.Y, 0);
        _sprite.Scale = new Vector3((float)matrix.M11, (float)matrix.M22, 1);
        _sprite.Opacity = (float)Opacity;
    }

    private void Resize()
    {
        if (_sprite == null) return;
        float scale = (float)VisualTreeHelper.GetDpi(this).DpiScaleX;
        var size = new Vector2((float)ActualWidth, (float)ActualHeight) * scale;
        _sprite.Size = size;
        SyncMotion();
        var geometry = _compositor!.CreateRoundedRectangleGeometry();
        geometry.Size = size;
        geometry.CornerRadius = new Vector2((float)CornerRadius.TopLeft * scale);
        _sprite.Clip = _compositor.CreateGeometricClip(geometry);
        if (_target?.Root != null) Position();
    }

    private void Apply()
    {
        if (IsLive || !IsLoaded || PresentationSource.FromVisual(this) is not HwndSource source ||
            SystemParameters.HighContrast ||
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "EnableTransparency", 1) is 0) return;
        try
        {
            Attach(source);
        }
        catch (Exception ex) when (ex is COMException or NotSupportedException or InvalidCastException
            or EntryPointNotFoundException or UnauthorizedAccessException or ArgumentException)
        {
            System.Diagnostics.Debug.WriteLine($"Glass unavailable: {ex.Message}");
            Release();
        }
        InvalidateVisual();
    }

    private void Attach(HwndSource source)
    {
        if (Windows.System.DispatcherQueue.GetForCurrentThread() == null)
        {
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Options { Size = Marshal.SizeOf<Options>(), ThreadType = 2, Apartment = 2 }, out var controller));
            try { _queue = Windows.System.DispatcherQueueController.FromAbi(controller); }
            finally { Marshal.Release(controller); }
        }
        _compositor ??= new Compositor();
        _host = source;
        _layer = new HwndSource(new HwndSourceParameters("WangDesk Glass", 1, 1)
        {
            WindowStyle = PopupStyle,
            ExtendedWindowStyle = NoActivateToolWindow | NoRedirectionBitmap | Transparent
        });
        int enable = 1;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(_layer.Handle, UseHostBackdropBrush, ref enable, sizeof(int)));
        _compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(_layer.Handle, false, out var ptr);
        try { _target = DesktopWindowTarget.FromAbi(ptr); }
        finally { Marshal.Release(ptr); }
        _sprite = _compositor.CreateSpriteVisual();
        _sprite.Brush = _compositor.CreateHostBackdropBrush();
        Resize();
        _target.Root = _sprite;
        _host.AddHook(OnMessage);
        Position();
    }

    private static readonly Pen Rim = Edge(1.15, 165, 25, 86);
    private static readonly Pen Glow = Edge(3.5, 48, 4, 25);

    private static Pen Edge(double width, byte top, byte middle, byte bottom)
    {
        var pen = new Pen(new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(top, 255, 252, 240), 0),
            new(Color.FromArgb(middle, 255, 255, 255), 0.24),
            new(Color.FromArgb(middle, 255, 255, 255), 0.78),
            new(Color.FromArgb(bottom, 255, 247, 236), 1)
        }, 71), width);
        pen.Freeze();
        return pen;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double r = CornerRadius.TopLeft;
        var bounds = new Rect(RenderSize);
        if (IsLive) dc.PushOpacity(0.59);
        dc.DrawRoundedRectangle(Background, null, bounds, r, r);
        if (IsLive) dc.Pop();
        foreach (var pen in new[] { Glow, Rim })
        {
            double inset = pen.Thickness / 2;
            dc.DrawRoundedRectangle(null, pen, Rect.Inflate(bounds, -inset, -inset), r - inset, r - inset);
        }
    }
}
