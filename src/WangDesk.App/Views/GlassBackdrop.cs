using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;

namespace WangDesk.App.Views;

// Draw the backdrop and the rim in the same rounded geometry. A layered HWND's
// native accent blur also blurs the transparent pixels outside that geometry.
internal sealed class GlassBackdrop : Border
{
    private ImageSource? _frost;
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

    public GlassBackdrop()
    {
        Loaded += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (IsLoaded && PresentationSource.FromVisual(this) is HwndSource source &&
                !SystemParameters.HighContrast &&
                Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "EnableTransparency", 1) is not 0)
            {
                var origin = source.RootVisual.PointToScreen(new Point());
                var dpi = VisualTreeHelper.GetDpi(this);
                _frost = Sample((int)origin.X, (int)origin.Y, (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX),
                    (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));
                InvalidateVisual();
            }
        }, System.Windows.Threading.DispatcherPriority.Render);
        Unloaded += (_, _) => _frost = null;
    }

    // Sample once before the first frame. Only a heavily downsampled colour map
    // lives for the duration of the popup. No desktop image is saved.
    private static ImageSource? Sample(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0) return null;
        try
        {
            using var frame = new Drawing.Bitmap(width, height, Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var g = Drawing.Graphics.FromImage(frame))
                g.CopyFromScreen(x, y, 0, 0, frame.Size);
            const int columns = 12;
            int rows = Math.Max(1, height * columns / width);
            using var small = new Drawing.Bitmap(columns, rows);
            using (var g = Drawing.Graphics.FromImage(small))
            {
                g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(frame, 0, 0, columns, rows);
            }
            var pixels = new int[columns * rows];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < columns; i++)
                    pixels[j * columns + i] = small.GetPixel(i, j).ToArgb();
            var image = BitmapSource.Create(columns, rows, 96, 96, PixelFormats.Bgr32, null, pixels, columns * 4);
            image.Freeze();
            return image;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
        catch (System.Runtime.InteropServices.ExternalException) { return null; }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double r = CornerRadius.TopLeft;
        var bounds = new Rect(RenderSize);
        if (_frost != null)
        {
            dc.DrawRoundedRectangle(new ImageBrush(_frost) { Opacity = 0.96 }, null, bounds, r, r);
            dc.PushOpacity(0.56);
        }
        dc.DrawRoundedRectangle(Background, null, bounds, r, r);
        if (_frost != null) dc.Pop();
        foreach (var pen in new[] { Glow, Rim })
        {
            double inset = pen.Thickness / 2;
            dc.DrawRoundedRectangle(null, pen, Rect.Inflate(bounds, -inset, -inset), r - inset, r - inset);
        }
    }
}
