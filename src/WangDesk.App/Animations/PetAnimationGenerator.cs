using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using WangDesk.App.Models;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace WangDesk.App.Animations;

public class PetAnimationGenerator
{
    // Two strides per loop so the tail completes three full swings.
    public const int TraySize = 64;
    public const int FrameCount = 144;
    private double _cycle;
    public double CpuUsage { get; set; }

    public int Advance(double elapsedSeconds)
    {
        // Preserve the old 0.2 .. 2.4 radians per 100 ms at any refresh rate.
        _cycle = (_cycle + elapsedSeconds * (2 + 0.22 * Math.Clamp(CpuUsage, 0, 100))) % (4 * Math.PI);
        return (int)Math.Round(_cycle * FrameCount / (4 * Math.PI)) % FrameCount;
    }

    private static SolidColorBrush Ink(int rgb)
    {
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }

    private static readonly Brush Cream = Ink(0xFFF3DB), Black = Ink(0x29202B), Pink = Ink(0xFF9392),
        Cocoa = Ink(0xA55430), Apricot = Ink(0xF4A55D), Gold = Ink(0xFFBA53), Rust = Ink(0xD56A30),
        Slate = Ink(0x64596E), Smoke = Ink(0x816B7B), Tan = Ink(0xDEBBA0), Sky = Ink(0x84E4FF),
        Coral = Ink(0xFA5260), Mint = Ink(0x28BBAA);

    private static readonly ConcurrentDictionary<string, Geometry> Paths = new();

    private static void Shape(DrawingContext dc, Brush color, string path)
    {
        if (!Paths.TryGetValue(path, out var geometry))
        {
            geometry = Geometry.Parse(path);
            geometry.Freeze();
            Paths.TryAdd(path, geometry);
        }
        dc.DrawGeometry(color, null, geometry);
    }

    private static void Oval(DrawingContext dc, Brush color, double x, double y, double rx, double ry)
        => dc.DrawEllipse(color, null, new Point(x, y), rx, ry);

    public static DrawingImage Render(PetKind kind, int frame, bool tray = false)
    {
        double cycle = frame * (4 * Math.PI / FrameCount);
        double swing = Math.Sin(cycle);
        var (fur, shade) = kind switch
        {
            PetKind.Shiba => (Apricot, Rust),
            PetKind.Beagle => (Cream, Cocoa),
            PetKind.Tabby => (Gold, Rust),
            PetKind.Calico => (Cream, Slate),
            PetKind.Siamese => (Tan, Slate),
            _ => (Apricot, Cocoa)
        };
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            // Fixed bounds keep WPF from rescaling each pose to its own silhouette.
            dc.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, 100, 100));
            // At tray size the nose and tail already span almost the full width.
            // Enlarge the mass between them while keeping the stride and pivots stable.
            dc.PushTransform(new TranslateTransform(0, -(tray ? 3 : 5) * swing * swing));
            dc.PushTransform(new RotateTransform(4 * swing, 50, 58));
            Tail(dc, kind, fur, shade, cycle, tray);
            if (tray) dc.PushTransform(new ScaleTransform(1.14, 1.19, 46, 64));
            Leg(dc, 30, cycle + 0.8 * Math.PI, shade);
            Leg(dc, 60, cycle, shade);

            var saddle = kind is PetKind.Beagle or PetKind.Calico;
            Shape(dc, saddle ? Slate : fur, "M18 64 Q18 48 37 48 L67 47 Q82 72 62 76 L38 78 Q18 79 18 64Z");
            if (kind == PetKind.Beagle)
                Shape(dc, fur, "M55 48 Q48 67 37 66 Q26 62 20 71 Q23 79 38 78 L62 76 Q82 72 67 47Z");
            if (kind == PetKind.Calico)
            {
                Shape(dc, fur, "M37 48 Q40 62 29 64 Q23 64 20 71 Q23 79 38 78 L62 76 Q82 72 67 47Z");
                Oval(dc, Apricot, 47, 57, 8, 8);
            }
            if (kind == PetKind.Tabby)
                Shape(dc, Rust, "M30 49 Q34 69 38 48Z M42 48 Q45 63 49 48Z");
            Leg(dc, 33, cycle - 0.2 * Math.PI, fur);
            Leg(dc, 63, cycle + Math.PI, fur);
            if (tray)
            {
                dc.Pop();
                double anchorY = kind == PetKind.Beagle ? 58 : 24;
                dc.PushTransform(new ScaleTransform(1.22, 1.22, 98, anchorY));
            }
            Shape(dc, kind is PetKind.Beagle or PetKind.Calico ? Mint : Coral,
                "M50 44 Q51 63 75 65 L78 54 L56 39Z");
            dc.PushTransform(new RotateTransform(-3 * swing, 67, 44));
            if (kind is PetKind.Tabby or PetKind.Calico or PetKind.Siamese)
                Cat(dc, kind, fur, shade);
            else
                Dog(dc, kind, fur, shade, cycle);
            dc.Pop();
            if (tray) dc.Pop();
            dc.Pop();
            dc.Pop();
        }
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private static void Leg(DrawingContext dc, double x, double phase, Brush color)
    {
        dc.PushTransform(new RotateTransform(40 * Math.Sin(phase), x, 67));
        double y = 87 - 4 * Math.Max(0, -Math.Cos(phase));
        var pen = new Pen(color, 12) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, new Point(x, 67), new Point(x, y));
        Oval(dc, color, x + 2, y, 8, 6);
        dc.Pop();
    }

    private static void Tail(DrawingContext dc, PetKind kind, Brush fur, Brush shade, double cycle, bool tray)
    {
        double inset = kind is PetKind.Teddy or PetKind.Shiba ? 0 : 4;
        dc.PushTransform(new TranslateTransform(inset, tray && kind == PetKind.Teddy ? -6 : 0));
        dc.PushTransform(new RotateTransform(12 * Math.Sin(1.5 * cycle), 26, 59));
        switch (kind)
        {
            case PetKind.Teddy:
                Oval(dc, Cocoa, 21, 52, 6, 10);
                Shape(dc, fur, "M10 47 C2 40 9 31 15 33 C23 27 31 37 27 42 C31 52 17 57 10 47Z");
                break;
            case PetKind.Shiba:
                Shape(dc, Cream, "M28 63 C-7 62 5 25 24 34 C37 40 28 54 20 47 Q14 41 16 50 L31 55Z");
                break;
            case PetKind.Beagle:
                Shape(dc, Cocoa, "M31 53 Q14 50 13 34 L5 35 Q4 60 24 65Z");
                Shape(dc, Cream, "M5 38 Q3 22 11 28 L15 38Z");
                break;
            default:
                Shape(dc, kind == PetKind.Tabby ? fur : shade,
                    "M29 53 C5 54 26 18 10 19 C3 20 8 29 7 39 Q4 66 27 64Z");
                if (kind == PetKind.Tabby)
                    Shape(dc, Rust, "M7 39 L17 39 L17 33 L7 33Z M8 27 Q4 17 13 19 Q17 20 17 27Z");
                break;
        }
        dc.Pop();
        dc.Pop();
    }

    private static void Dog(DrawingContext dc, PetKind kind, Brush fur, Brush shade, double cycle)
    {
        if (kind == PetKind.Teddy)
        {
            Shape(dc, fur, "M51 46 C40 41 41 26 50 23 C49 14 60 9 67 13 C74 6 86 12 86 19 C96 20 98 33 91 38 Q94 57 72 59 Q55 60 51 46Z");
            dc.PushTransform(new RotateTransform(13 * Math.Sin(cycle - 0.5), 54, 26));
            Shape(dc, shade, "M60 27 Q53 17 44 25 C39 24 32 30 34 36 C26 45 36 55 44 52 C51 56 59 49 57 43 Q64 36 60 27Z");
            dc.Pop();
        }
        else
        {
            if (kind == PetKind.Shiba)
            {
                Shape(dc, shade, "M68 23 Q84 1 86 14 L88 32Z");
                Shape(dc, fur, "M48 32 Q42 4 53 10 L72 24Z");
                Shape(dc, Cocoa, "M52 29 L51 16 L64 25Z");
            }
            Oval(dc, kind == PetKind.Beagle ? Apricot : fur, 69, 39, 23, 21);
            if (kind == PetKind.Beagle)
            {
                Shape(dc, Cream, "M77 19 Q89 24 92 40 L82 44Z");
                dc.PushTransform(new RotateTransform(17 * Math.Sin(cycle - 0.5), 55, 27));
                Shape(dc, shade, "M62 27 C52 15 42 30 32 37 C19 49 42 62 54 50 Q63 40 62 27Z");
                dc.Pop();
            }
            else
                Oval(dc, Cream, 72, 30, 4, 2.4);
        }
        Shape(dc, Cream, "M58 48 Q63 39 75 41 Q85 34 96 41 Q98 54 81 59 Q65 62 58 48Z");
        Oval(dc, Pink, 84, 56 + Math.Sin(cycle * 2), 4, 6);
        Shape(dc, Black, "M75 48 Q82 54 90 47 Q85 60 75 48Z");
        Oval(dc, Black, 93, 41, 5, 4.2);
        Eye(dc, 73, 38);
    }

    private static void Cat(DrawingContext dc, PetKind kind, Brush fur, Brush shade)
    {
        Shape(dc, shade, "M69 27 Q90 1 90 16 L90 38Z");
        Shape(dc, fur, "M46 35 Q46 20 68 20 Q91 18 95 39 C102 64 44 69 44 44Z");
        if (kind == PetKind.Calico)
        {
            Shape(dc, Apricot, "M71 20 Q90 19 95 39 Q78 41 71 20Z");
            Shape(dc, Slate, "M44 44 Q45 20 68 20 Q69 41 44 44Z");
        }
        if (kind == PetKind.Siamese)
            Shape(dc, Smoke, "M60 39 Q62 25 77 32 Q90 24 95 39 Q98 54 79 56 Q61 55 60 39Z");
        if (kind == PetKind.Tabby)
            Shape(dc, Rust, "M66 20 Q70 38 74 20Z M78 21 Q80 33 84 24Z M44 38 L57 41 L44 45Z");
        Shape(dc, kind == PetKind.Tabby ? fur : shade, "M48 35 Q38 1 51 11 L68 25Z");
        Shape(dc, Pink, "M51 30 L48 16 L61 25Z");
        Oval(dc, Cream, 81, 49, 12, 8);
        Shape(dc, Black, "M77 45 Q81 43 85 45 L81 50Z M74 49 Q78 52 81 48 Q85 52 89 49 Q86 55 81 51 Q76 55 74 49Z");
        foreach (int x in new[] { 69, 89 })
        {
            if (kind == PetKind.Siamese) Oval(dc, Sky, x, 39, 5.6, 6);
            Eye(dc, x, 39);
        }
    }

    private static void Eye(DrawingContext dc, int x, int y)
    {
        Oval(dc, Black, x, y, 4, 4.8);
        Oval(dc, Cream, x + 1, y - 1.6, 1.5, 1.5);
    }
}
