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
        Cocoa = Ink(0xA55430), Apricot = Ink(0xF4A55D), Gold = Ink(0xFFBA53),
        Slate = Ink(0x64596E), Smoke = Ink(0x816B7B), Sky = Ink(0x84E4FF);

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
        => Render(PetProfile.Catalog[(int)kind].Look, frame, tray);

    public static DrawingImage Render(PetLook pet, int frame, bool tray = false)
    {
        double cycle = frame * (4 * Math.PI / FrameCount);
        double swing = Math.Sin(cycle);
        var fur = Ink(pet.Fur);
        var shade = Ink(pet.Shade);
        var accent = Ink(pet.Accent);
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, 100, 100));
            double lift = pet.Gait switch { Gait.Hop => 10, Gait.Walk => 2, _ => tray ? 3 : 5 };
            dc.PushTransform(new TranslateTransform(0, -lift * swing * swing));
            dc.PushTransform(new RotateTransform(4 * swing, 50, 58));
            Tail(dc, pet, fur, shade, cycle, tray);
            if (tray) dc.PushTransform(new ScaleTransform(1.14, 1.19, 46, 64));
            double stride = pet.Gait == Gait.Walk ? 20 : 40;
            double length = pet.Body switch { Build.Short => 13, Build.Round => 16, _ => 20 };
            double offset = pet.Gait == Gait.Hop ? 0 : Math.PI;
            Leg(dc, 30, cycle - 0.2 * Math.PI + offset, shade, length, stride);
            Leg(dc, 60, cycle, shade, length, stride);
            dc.PushTransform(new ScaleTransform(1, pet.Body switch
            {
                Build.Round => 1.35, Build.Slim => 0.8, Build.Short => 1.1, _ => 1
            }, 47, 63));
            Body(dc, pet.Coat, fur, shade);
            dc.Pop();
            Leg(dc, 33, cycle - 0.2 * Math.PI, fur, length, stride);
            Leg(dc, 63, cycle + offset, fur, length, stride);
            if (tray)
            {
                dc.Pop();
                dc.PushTransform(new ScaleTransform(1.22, 1.22, 98, pet.Ears == Ears.Floppy ? 58 : 24));
            }
            if (pet.Accessory is Accessory.Collar or Accessory.Scarf or Accessory.Bell)
                Shape(dc, accent, "M50 44 Q51 63 75 65 L78 54 L56 39Z");
            if (pet.Accessory == Accessory.Scarf)
                Shape(dc, accent, "M64 58 Q42 44 25 56 L32 61 L26 68 Q46 59 64 66Z");
            dc.PushTransform(new RotateTransform(-3 * swing, 67, 44));
            Head(dc, pet, fur, shade, cycle);
            switch (pet.Accessory)
            {
                case Accessory.Bow:
                    Shape(dc, accent, "M62 22 Q38 2 44 29 L62 24 Q84 36 78 10Z");
                    Oval(dc, Cream, 61, 23, 4, 4);
                    break;
                case Accessory.Bell:
                    Oval(dc, Gold, 72, 67, 7, 7);
                    Oval(dc, Cocoa, 72, 69, 2, 2);
                    break;
                case Accessory.Hat:
                    Shape(dc, accent, "M49 23 L56 8 L79 8 L83 20 L94 21 L94 26 L48 27Z");
                    Shape(dc, Cream, "M52 17 L82 16 L83 20 L50 21Z");
                    break;
            }
            dc.Pop();
            if (tray) dc.Pop();
            dc.Pop();
            dc.Pop();
        }
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private static void Body(DrawingContext dc, Coat coat, Brush fur, Brush shade)
    {
        Shape(dc, coat is Coat.Saddle or Coat.Calico ? Slate : fur,
            "M18 64 Q18 48 37 48 L67 47 Q82 72 62 76 L38 78 Q18 79 18 64Z");
        switch (coat)
        {
            case Coat.Saddle:
                Shape(dc, fur, "M55 48 Q48 67 37 66 Q26 62 20 71 Q23 79 38 78 L62 76 Q82 72 67 47Z");
                break;
            case Coat.Calico:
                Shape(dc, fur, "M37 48 Q40 62 29 64 Q23 64 20 71 Q23 79 38 78 L62 76 Q82 72 67 47Z");
                Oval(dc, Apricot, 47, 57, 8, 8);
                break;
            case Coat.Stripes:
                Shape(dc, shade, "M30 49 Q34 69 38 48Z M42 48 Q45 63 49 48Z");
                break;
            case Coat.Spots:
                Oval(dc, shade, 32, 59, 10, 9);
                Oval(dc, shade, 49, 68, 6, 6);
                break;
            case Coat.Blaze:
                Shape(dc, Cream, "M21 68 Q45 77 63 57 L65 74 Q36 84 21 68Z");
                break;

        }
    }

    private static void Leg(DrawingContext dc, double x, double phase, Brush color, double length, double stride)
    {
        dc.PushTransform(new RotateTransform(stride * Math.Sin(phase), x, 67));
        double y = 67 + length - 4 * Math.Max(0, -Math.Cos(phase));
        var pen = new Pen(color, 12) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, new Point(x, 67), new Point(x, y));
        Oval(dc, color, x + 2, y, 8, 6);
        dc.Pop();
    }

    private static void Tail(DrawingContext dc, PetLook pet, Brush fur, Brush shade, double cycle, bool tray)
    {
        double inset = pet.Tail is TailStyle.Puff or TailStyle.Curl ? 0 : 4;
        dc.PushTransform(new TranslateTransform(inset, tray && pet.Tail == TailStyle.Puff ? -6 : 0));
        dc.PushTransform(new RotateTransform(12 * Math.Sin(1.5 * cycle), 26, 59));
        switch (pet.Tail)
        {
            case TailStyle.Puff:
                Oval(dc, shade, 21, 52, 6, 10);
                Shape(dc, fur, "M10 47 C2 40 9 31 15 33 C23 27 31 37 27 42 C31 52 17 57 10 47Z");
                break;
            case TailStyle.Curl:
                Shape(dc, Cream, "M28 63 C-7 62 5 25 24 34 C37 40 28 54 20 47 Q14 41 16 50 L31 55Z");
                break;
            case TailStyle.Tipped:
                Shape(dc, shade, "M31 53 Q14 50 13 34 L5 35 Q4 60 24 65Z");
                Shape(dc, Cream, "M5 38 Q3 22 11 28 L15 38Z");
                break;
            case TailStyle.Short:
                Oval(dc, shade, 19, 57, 9, 9);
                Oval(dc, fur, 17, 54, 7, 7);
                break;
            case TailStyle.Bushy:
                Shape(dc, fur, "M32 58 Q37 31 5 26 Q-4 64 32 65Z");
                Shape(dc, Cream, "M5 26 Q16 28 22 34 L12 35 L14 44 L4 40Z");
                break;
            default:
                Shape(dc, pet.Coat == Coat.Stripes ? fur : shade,
                    "M29 53 C5 54 26 18 10 19 C3 20 8 29 7 39 Q4 66 27 64Z");
                if (pet.Coat == Coat.Stripes)
                    Shape(dc, shade, "M7 39 L17 39 L17 33 L7 33Z M8 27 Q4 17 13 19 Q17 20 17 27Z");
                break;
        }
        dc.Pop();
        dc.Pop();
    }

    private static void Head(DrawingContext dc, PetLook pet, Brush fur, Brush shade, double cycle)
    {
        bool cat = pet.Species == Species.Cat;
        bool dog = pet.Species is Species.Dog or Species.Fox;
        switch (pet.Ears)
        {
            case Ears.Pointed:
                Shape(dc, shade, cat ? "M69 27 Q90 1 90 16 L90 38Z" : "M68 23 Q84 1 86 14 L88 32Z");
                break;
            case Ears.Round:
                Oval(dc, shade, 83, 23, 12, 12);
                Oval(dc, shade, 49, 24, 13, 13);
                Oval(dc, Pink, 49, 24, 7, 7);
                break;
            case Ears.Long:
                dc.PushTransform(new RotateTransform(6 * Math.Sin(cycle), 63, 30));
                Shape(dc, fur, "M58 32 C15 3 43 -6 63 23 C63 -6 82 0 75 30Z");
                Shape(dc, Pink, "M58 25 Q32 2 51 12Z M68 24 Q70 0 72 15Z");
                dc.Pop();
                break;
            case Ears.Folded:
                Shape(dc, shade, "M69 23 Q97 5 91 32Z");
                break;
        }
        if (pet.Ears == Ears.Fluffy)
            Shape(dc, fur, "M51 46 C40 41 41 26 50 23 C49 14 60 9 67 13 C74 6 86 12 86 19 C96 20 98 33 91 38 Q94 57 72 59 Q55 60 51 46Z");
        else if (cat)
            Shape(dc, fur, "M46 35 Q46 20 68 20 Q91 18 95 39 C102 64 44 69 44 44Z");
        else if (dog)
            Oval(dc, pet.Coat == Coat.Saddle ? Apricot : fur, 69, 39, 23, 21);
        else
            Oval(dc, fur, 70, 41, pet.Species == Species.Hamster ? 28 : 25, 23);

        switch (pet.Coat)
        {
            case Coat.Saddle:
                Shape(dc, Cream, "M77 19 Q89 24 92 40 L82 44Z");
                break;
            case Coat.Calico:
                Shape(dc, Apricot, "M71 20 Q90 19 95 39 Q78 41 71 20Z");
                Shape(dc, shade, "M44 44 Q45 20 68 20 Q69 41 44 44Z");
                break;
            case Coat.Mask when pet.Species == Species.Panda:
                foreach (int x in new[] { 64, 86 }) Oval(dc, shade, x, 40, 9, 11);
                break;
            case Coat.Mask:
                Shape(dc, cat && pet.Shade == 0x64596E ? Smoke : shade, "M60 39 Q62 25 77 32 Q90 24 95 39 Q98 54 79 56 Q61 55 60 39Z");
                break;
            case Coat.Stripes:
                Shape(dc, shade, "M66 20 Q70 38 74 20Z M78 21 Q80 33 84 24Z M44 38 L57 41 L44 45Z");
                break;
            case Coat.Spots:
                Oval(dc, shade, 61, 32, 13, 11);
                break;
            case Coat.Blaze:
                Shape(dc, shade, "M47 38 Q49 19 74 20 L65 38Z M82 22 Q92 28 93 40 L85 35Z");
                break;
        }
        switch (pet.Ears)
        {
            case Ears.Fluffy:
            case Ears.Floppy:
                dc.PushTransform(new RotateTransform((pet.Ears == Ears.Fluffy ? 13 : 17) * Math.Sin(cycle - 0.5), 54, 26));
                Shape(dc, shade, pet.Ears == Ears.Fluffy
                    ? "M60 27 Q53 17 44 25 C39 24 32 30 34 36 C26 45 36 55 44 52 C51 56 59 49 57 43 Q64 36 60 27Z"
                    : "M62 27 C52 15 42 30 32 37 C19 49 42 62 54 50 Q63 40 62 27Z");
                dc.Pop();
                break;
            case Ears.Pointed:
                if (dog)
                {
                    Shape(dc, fur, "M48 32 Q42 4 53 10 L72 24Z");
                    Shape(dc, pet.Shade == 0xD56A30 ? Cocoa : shade, "M52 29 L51 16 L64 25Z");
                    Oval(dc, Cream, 72, 30, 4, 2.4);
                    break;
                }
                Shape(dc, cat && pet.Coat != Coat.Stripes ? shade : fur, "M48 35 Q38 1 51 11 L68 25Z");
                Shape(dc, cat ? Pink : shade, "M51 30 L48 16 L61 25Z");
                break;
            case Ears.Folded:
                Shape(dc, shade, "M42 39 Q39 11 65 22Z");
                break;
        }

        if (dog)
        {
            Shape(dc, Cream, pet.Species == Species.Fox
                ? "M48 39 Q72 51 98 40 Q79 78 48 39Z"
                : "M58 48 Q63 39 75 41 Q85 34 96 41 Q98 54 81 59 Q65 62 58 48Z");
            if (pet.Eyes != Eyes.Sleepy) Oval(dc, Pink, 84, 56 + Math.Sin(cycle * 2), 4, 6);
            Shape(dc, Black, "M75 48 Q82 54 90 47 Q85 60 75 48Z");
            Oval(dc, Black, 93, 41, 5, 4.2);
            Eye(dc, pet, 73, 38);
            return;
        }
        if (pet.Species is Species.Rabbit or Species.Hamster)
        {
            Oval(dc, Pink, 55, 48, 6, 4);
            Oval(dc, Pink, 91, 48, 5, 4);
            Shape(dc, Cream, "M72 52 H80 V61 H72Z");
        }
        dc.PushTransform(new TranslateTransform(cat ? 0 : -6, cat ? 0 : 1));
        Oval(dc, Cream, 81, 49, 12, 8);
        Shape(dc, Black, "M77 45 Q81 43 85 45 L81 50Z M74 49 Q78 52 81 48 Q85 52 89 49 Q86 55 81 51 Q76 55 74 49Z");
        dc.Pop();
        Eye(dc, pet, cat ? 69 : 64, 39);
        Eye(dc, pet, cat ? 89 : 86, 39);
    }

    private static void Eye(DrawingContext dc, PetLook pet, int x, int y)
    {
        if (pet.Eyes is Eyes.Happy or Eyes.Sleepy)
        {
            dc.PushTransform(new TranslateTransform(x, y));
            Shape(dc, Black, pet.Eyes == Eyes.Happy ? "M-5 2 Q0 -10 5 2 Q0 -2 -5 2Z" : "M-5 0 Q0 7 5 0Z");
            dc.Pop();
            return;
        }
        if (pet.Coat == Coat.Mask || pet.Species == Species.Cat && pet.Fur < 0x555555)
            Oval(dc, pet.Species == Species.Cat ? Sky : Cream, x, y, 5.6, 6);
        if (pet.Eyes == Eyes.Dot) Oval(dc, Black, x, y, 3, 3);
        else
        {
            Oval(dc, Black, x, y, 4, 4.8);
            Oval(dc, Cream, x + 1, y - 1.6, 1.5, 1.5);
        }
    }
}
