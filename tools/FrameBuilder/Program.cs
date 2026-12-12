using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WangDesk.App.Animations;
using WangDesk.App.Models;

internal static class FrameBuilder
{
    // Index by persisted pet number and pose. Compress each frame separately
    // so the tray never has to unpack a complete sprite sheet.
    [STAThread]
    static void Main(string[] args)
    {
        const int size = PetAnimationGenerator.TraySize;
        var pixels = new byte[size * size * 4];
        var target = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        var pets = Enum.GetValues<PetKind>().Where(p => p <= PetKind.Siamese).ToArray();
        using var output = File.Create(args[0]);
        using var writer = new BinaryWriter(output);
        output.Position = pets.Length * PetAnimationGenerator.FrameCount * sizeof(int);
        foreach (var pet in pets)
        for (int frame = 0; frame < PetAnimationGenerator.FrameCount; frame++)
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawImage(PetAnimationGenerator.Render(pet, frame, tray: true), new Rect(0, 0, size, size));
            target.Clear();
            target.Render(visual);
            target.CopyPixels(pixels, size * 4, 0);

            int offset = checked((int)output.Position);
            output.Position = ((int)pet * PetAnimationGenerator.FrameCount + frame) * sizeof(int);
            writer.Write(offset);
            output.Position = offset;
            using var compressed = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true);
            compressed.Write(pixels);
        }
    }
}
