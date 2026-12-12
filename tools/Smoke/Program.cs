using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Windows.Threading;
using System.IO;
using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WangDesk.App.Animations;
using WangDesk.App.Models;
using WangDesk.App.Services;
using WangDesk.App.Views;

internal class Smoke : ISettingsService, IAutoStartService
{
    public AppSettings CurrentSettings { get; } = new() { ReminderIntervalMinutes = 2 };
    public event EventHandler<AppSettings>? SettingsChanged;
    public void SaveSettings() => SettingsChanged?.Invoke(this, CurrentSettings);
    public void LoadSettings() { }
    private bool _startup;
    public bool IsAutoStartEnabled() => _startup;
    public void SetAutoStart(bool enabled) => _startup = enabled;

    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private)!.GetValue(owner)!;
    static void Call(object owner, string name) => owner.GetType().GetMethod(name, Private)!.Invoke(owner, null);
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    [STAThread]
    static int Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try { await Run(); Console.WriteLine("PASS"); app.Shutdown(0); }
            catch (Exception e) { Console.Error.WriteLine(e); app.Shutdown(1); }
        };
        return app.Run();
    }

    static void VerifyFrames()
    {
        const int size = PetAnimationGenerator.TraySize;
        using var stream = typeof(TrayIconManager).Assembly.GetManifestResourceStream("tray.frames")!;
        using var reader = new BinaryReader(stream);
        var expected = new byte[size * size * 4];
        var actual = new byte[expected.Length];
        foreach (var pet in Enum.GetValues<PetKind>().Where(p => p <= PetKind.Siamese))
        for (int frame = 0; frame < PetAnimationGenerator.FrameCount; frame++)
        {
            stream.Position = ((int)pet * PetAnimationGenerator.FrameCount + frame) * sizeof(int);
            stream.Position = reader.ReadInt32();
            using var compressed = new DeflateStream(stream, CompressionMode.Decompress, true);
            compressed.ReadExactly(actual);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawImage(PetAnimationGenerator.Render(pet, frame, true), new Rect(0, 0, size, size));
            var target = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            target.CopyPixels(expected, size * 4, 0);
            Check(expected.AsSpan().SequenceEqual(actual), $"Pixel mismatch {pet} {frame}");
        }
        foreach (var pet in PetProfile.Catalog.Skip((int)PetKind.Siamese + 1))
        for (int frame = 0; frame < PetAnimationGenerator.FrameCount; frame++)
        {
            var image = PetAnimationGenerator.Render(pet.Look, frame, true);
            Check(image.IsFrozen && image.Width >= 100 && image.Height >= 100, "Dynamic frame " + pet.Name);
        }
        Console.WriteLine("Embedded tray frames match and dynamic frames render");
    }

    static async Task Measure(string name)
    {
        await Task.Delay(4000);
        using var p = Process.GetCurrentProcess();
        var cpu = p.TotalProcessorTime;
        var watch = Stopwatch.StartNew();
        await Task.Delay(15000);
        p.Refresh();
        Console.WriteLine($"{name}: {(p.TotalProcessorTime - cpu).TotalMilliseconds / watch.Elapsed.TotalSeconds:F2} CPU ms/s, {p.WorkingSet64 / 1048576.0:F2} MiB WS");
    }

    static void VerifyProfiles()
    {
        Check(PetProfile.Catalog.Length == Enum.GetValues<PetKind>().Length, "Catalog IDs");
        foreach (var pet in PetProfile.Catalog)
        {
            string code = PetCode.Encode(pet);
            Check(PetCode.Decode(code) == pet, "Share code " + pet.Name);
            Check(PetCode.Decode(code[..6] + (code[6] == 'x' ? 'y' : 'x') + code[7..]) == null, "Checksum");
        }
        var context = (System.Text.Json.Serialization.JsonSerializerContext)typeof(SettingsService).Assembly
            .GetType("WangDesk.App.Services.SettingsJsonContext")!.GetProperty("Default")!.GetValue(null)!;
        var type = context.GetTypeInfo(typeof(AppSettings))!;
        var legacy = (AppSettings)System.Text.Json.JsonSerializer.Deserialize("{\"Pet\":4}", type)!;
        Check(legacy.CurrentPet == PetProfile.Catalog[4], "Legacy settings");
        legacy.CustomPet = PetProfile.Catalog[15] with { Name = "小狐狸" };
        legacy.SavedPets.Add(legacy.CustomPet);
        var json = System.Text.Json.JsonSerializer.Serialize(legacy, type);
        var loaded = (AppSettings)System.Text.Json.JsonSerializer.Deserialize(json, type)!;
        Check(loaded.CurrentPet == legacy.CustomPet && loaded.SavedPets.Single() == loaded.CustomPet, "Saved pets");
    }

    static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        if (parent is Button b) yield return b;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Buttons(VisualTreeHelper.GetChild(parent, i))) yield return child;
    }

    static void Click(DependencyObject parent, string label) =>
        Buttons(parent).First(b => b.Content as string == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    static void Snapshot(FrameworkElement element, string name)
    {
        if (!Environment.GetCommandLineArgs().Contains("--snapshots")) return;
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(Path.GetTempPath(), "WangDesk-" + name + ".png"));
        png.Save(file);
        Console.WriteLine(file.Name);
    }

    static async Task Run()
    {
        VerifyProfiles();
        var settings = new Smoke();
        using var monitor = new SystemMonitorService();
        using var timer = new ReminderService(2, 5);
        if (Environment.GetCommandLineArgs().Contains("--glass"))
        {
            var area = SystemParameters.WorkArea;
            var pattern = new Window { WindowStyle = WindowStyle.None, Topmost = true,
                Width = 400, Height = 450, Left = area.Right - 400, Top = area.Bottom - 450,
                Background = new LinearGradientBrush(Colors.Coral, Colors.MidnightBlue, 65) };
            var canvas = new Canvas();
            pattern.Content = canvas;
            for (int i = 0; i < 400; i += 8)
            {
                var stripe = new Border { Background = Brushes.White, Width = 2, Height = 450 };
                Canvas.SetLeft(stripe, i);
                canvas.Children.Add(stripe);
            }
            pattern.Show();
            await Task.Delay(250);
            using var demo = new PomodoroPopupWindow(settings, timer);
            demo.ShowAtBottomRight(36, 36);
            Field<DispatcherTimer>(demo, "_closeTimer").Stop();
            await Task.Delay(650);
            var root = Field<Border>(demo, "_rootBorder");
            var pos = root.PointToScreen(new Point());
            var end = root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight));
            using var bmp = new System.Drawing.Bitmap((int)(end.X-pos.X)+24, (int)(end.Y-pos.Y)+24);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen((int)pos.X-12, (int)pos.Y-12, 0, 0, bmp.Size);
            bmp.Save(Path.Combine(Path.GetTempPath(), "WangDesk-glass.png"), System.Drawing.Imaging.ImageFormat.Png);
            // The stripes must continue unchanged outside the four quarter circles.
            for (int dx = 0; dx < 4; dx++)
                foreach (int x in new[] { 12 + dx, bmp.Width - 13 - dx })
                    foreach (int y in new[] { 13, bmp.Height - 14 })
                        Check(Math.Abs(bmp.GetPixel(x, y).R - bmp.GetPixel(x, y < 20 ? 9 : bmp.Height - 10).R) < 10,
                            "Glass escaped corner");
            var before = bmp.GetPixel(50, 110);
            pattern.Background = Brushes.Lime;
            await Task.Delay(400);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen((int)pos.X-12, (int)pos.Y-12, 0, 0, bmp.Size);
            var after = bmp.GetPixel(50, 110);
            Check(after.G - before.G > 25, $"Backdrop did not update: {before} -> {after}");
            Console.WriteLine($"Live background: {before} -> {after}");
            demo.Close();
            await Task.Delay(350);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen((int)pos.X-12, (int)pos.Y-12, 0, 0, bmp.Size);
            Check(bmp.GetPixel(50, 110).G > 245 && bmp.GetPixel(50,110).R is 0 or 255, "Glass layer left behind");
            pattern.Close();
            return;
        }
        using var tray = new TrayIconManager(monitor, settings, timer, settings);
        tray.Initialize();
        if (Environment.GetCommandLineArgs().Contains("--preview"))
        {
            bool measure = Environment.GetCommandLineArgs().Contains("--measure");
            if (measure) await Measure("Idle");
            var hover = typeof(TrayIconManager).GetMethod("OnTrayHover", Private)!;
            void SimulateHover() => hover.Invoke(tray, new object?[] { null, null });
            // Simulate the tray continuing to report pointer motion during measurement.
            var motion = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            motion.Tick += (_, _) => SimulateHover();
            motion.Start();
            SimulateHover();
            // Wait for the first composition frame even on a cold WPF startup.
            for (int i = 0; i < 60; i++)
            {
                await Task.Delay(50);
                var card = Field<object?>(tray, "_preview");
                if (card != null && Field<System.Windows.Controls.Primitives.Popup>(card, "_popup")
                    is { IsOpen: true }) break;
            }
            void PausePointerChecks()
            {
                var timer = Field<object>(tray, "_hoverTimer");
                timer.GetType().GetMethod("Stop")!.Invoke(timer, null);
                motion.Stop();
            }
            if (!measure) PausePointerChecks();
            await Task.Delay(500);
            var preview = Field<object>(tray, "_preview");
            var popup = Field<System.Windows.Controls.Primitives.Popup>(preview, "_popup");
            Check(popup.IsOpen, "Preview did not open");
            Snapshot((Border)popup.Child, "preview");
            if (measure)
            {
                await Measure("Preview");
                Check(popup.IsOpen, "Preview closed during measurement");
            }
            Check(popup.Child.Opacity == 1, "Preview did not finish opening");
            motion.Stop();
            Call(tray, "HidePreview");
            if (SystemParameters.ClientAreaAnimation)
            {
                Check(popup.IsOpen, "Preview skipped exit animation");
                await Task.Delay(50);
                Check(popup.Child.Opacity is > 0 and < 1, "Preview did not fade");
                var sprite = Field<Windows.UI.Composition.SpriteVisual?>(popup.Child, "_sprite");
                if (sprite != null)
                {
                    var scale = ((ScaleTransform)popup.Child.RenderTransform).ScaleX;
                    Check(Math.Abs(sprite.Scale.X - scale) < 0.0001 &&
                        Math.Abs(sprite.Opacity - popup.Child.Opacity) < 0.0001, "Backdrop motion out of sync");
                }
                SimulateHover();
                PausePointerChecks();
                await Task.Delay(350);
                Check(popup.IsOpen && popup.Child.Opacity == 1, "Preview did not reverse close");
                Call(tray, "HidePreview");
                await Task.Delay(220);
            }
            Check(!popup.IsOpen, "Preview did not close");
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--measure"))
        {
            await Measure("Idle");
            using var status = new SettingsPopupWindow(settings, settings, monitor, () => {});
            status.ShowAtBottomRight();
            Field<DispatcherTimer>(status, "_closeTimer").Stop();
            await Measure("Status");
            Check(status.IsOpen, "Status panel closed during measurement");
            status.Close();
            await Task.Delay(500);
            using var focus = new PomodoroPopupWindow(settings, timer);
            focus.ShowAtBottomRight();
            Field<DispatcherTimer>(focus, "_closeTimer").Stop();
            Call(focus, "OnStartFocusClick");
            await Measure("Focus");
            Check(focus.IsOpen && timer.IsRunning, "Focus panel closed during measurement");
            Call(focus, "OnStopCurrentClick");
            return;
        }
        foreach (var pet in Enum.GetValues<PetKind>())
        {
            settings.CurrentSettings.Pet = pet;
            settings.SaveSettings();
            Check(Field<PetLook>(tray, "_activePet") == settings.CurrentSettings.CurrentPet.Look, "Pet switch failed");
        }
        var current = settings.CurrentSettings.CurrentPet;
        var custom = current with { Look = current.Look with { Fur = 0xEE7733 } };
        settings.CurrentSettings.CustomPet = custom;
        settings.SaveSettings();
        Check(Field<PetLook>(tray, "_activePet") == custom.Look, "Same species color refresh");
        settings.CurrentSettings.CustomPet = null;
        settings.CurrentSettings.Pet = PetKind.Teddy;
        settings.SaveSettings();
        using (var picker = new PomodoroPopupWindow(settings, timer))
        {
            picker.ShowAtBottomRight();
            Field<DispatcherTimer>(picker, "_closeTimer").Stop();
            await Task.Delay(320);
            var root = Field<Border>(picker, "_rootBorder");
            Field<Button>(picker, "_openSettingsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(240);
            Click(root, "更换桌宠");
            await Task.Delay(320);
            Snapshot(root, "gallery");
            Field<Button>(picker, "_backButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(260);
            Check(Field<Grid>(picker, "_settingsPanel").IsVisible, "Return to settings");
            Snapshot(root, "settings");
            Click(root, "更换桌宠");
            await Task.Delay(260);
            Click(root, "其他");
            root.UpdateLayout();
            Buttons(root).First(b => b.ToolTip as string == "兔子").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(settings.CurrentSettings.Pet == PetKind.Rabbit, "Gallery selection");
            Click(root, "打开宠物工坊");
            await Task.Delay(350);
            var workshop = Application.Current.Windows.OfType<Window>().Single(w => w.Title.Contains("宠物工坊"));
            Snapshot((Border)workshop.Content, "editor");
            Click(workshop, "随机");
            Click(workshop, "重置");
            Click(workshop, "毛色");
            workshop.UpdateLayout();
            Click(workshop, "›");
            Click(workshop, "保存到收藏并使用");
            Check(settings.CurrentSettings.CustomPet?.Look.Coat == Coat.Saddle &&
                settings.CurrentSettings.SavedPets.Count == 1, "Workshop save");
        }
        using (var saved = new PomodoroPopupWindow(settings, timer))
        {
            saved.ShowAtBottomRight();
            Field<DispatcherTimer>(saved, "_closeTimer").Stop();
            await Task.Delay(280);
            var root = Field<Border>(saved, "_rootBorder");
            Field<Button>(saved, "_openSettingsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(240);
            Click(root, "更换桌宠");
            await Task.Delay(260);
            Check(Buttons(root).Count(b => b.ToolTip as string == "兔子") == 1, "Saved gallery");
            Click(root, "打开宠物工坊");
            await Task.Delay(280);
            var editor = Application.Current.Windows.OfType<Window>().Single(w => w.Title.Contains("宠物工坊"));
            Click(editor, "神态与配饰");
            editor.UpdateLayout();
            Click(editor, "›");
            Click(editor, "更新原收藏");
            Check(settings.CurrentSettings.SavedPets.Single().Look.Eyes == Eyes.Dot, "Update original");
        }
        using var panel = new SettingsPopupWindow(settings, settings, monitor, () => {});
        panel.ShowAtBottomRight();
        Field<DispatcherTimer>(panel, "_closeTimer").Stop();
        Check(!Buttons(Field<Border>(panel, "_rootBorder")).Any(b => b.Content as string == "更换桌宠"),
            "Status has no pet picker");
        var toggle = Field<CheckBox>(panel, "_autoStartCheckBox");
        toggle.IsChecked = true;
        Check(settings.IsAutoStartEnabled(), "Toggle on");
        toggle.IsChecked = false;
        Check(!settings.IsAutoStartEnabled(), "Toggle off");
        for (int i = 0; i < 5; i++)
        {
            var before = monitor.GetMetrics();
            await Task.Delay(1150);
            var m = monitor.GetMetrics();
            Console.WriteLine($"CPU {m.CpuUsage}% RAM {m.MemoryTotalGB} GPU {m.GpuUsage}% up {m.NetworkSent} down {m.NetworkReceived}");
            Check(before != m && m.MemoryTotalGB > 0 && m.CpuUsage is >= 0 and <= 100 &&
                m.GpuUsage is >= 0 and <= 100, "Metric refresh");
        }
        panel.Close();
        await Task.Delay(1300);
        Check(!Field<bool>(monitor, "_showGpu") && Field<IntPtr>(Field<object>(monitor, "_gpu"), "_query") == IntPtr.Zero, "GPU release");
        using var clock = new PomodoroPopupWindow(settings, timer);
        for (int i = 0; i < 2; i++)
        {
            clock.ShowAtBottomRight();
            Field<DispatcherTimer>(clock, "_closeTimer").Stop();
            foreach (string name in new[] { "_openSettingsButton", "_backButton" })
                Field<Button>(clock, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(250);
            Check(!Field<bool>(clock, "_isSettingsView"), "Back");
            Call(clock, "OnStartFocusClick");
            Check(timer.IsRunning && timer.CurrentMode == PomodoroMode.Focus, "Start focus");
            typeof(ReminderService).GetField("_startTime", Private)!.SetValue(timer, DateTime.Now.AddSeconds(-59.5));
            clock.RefreshDisplay();
            Check(Field<string>(clock, "_displayedTimeText") == "01:00", "Minute");
            await Task.Delay(900);
            Check(Field<string>(clock, "_displayedTimeText") == "00:59", "Rollover");
            Call(clock, "OnStopCurrentClick");
            Call(clock, "OnStartBreakClick");
            Check(timer.IsRunning && timer.CurrentMode == PomodoroMode.Break, "Break");
            Call(clock, "OnStopCurrentClick");
            clock.Close();
            await Task.Delay(300);
            Check(!clock.IsOpen && !timer.IsRunning, "Close");
        }
        monitor.StopMonitoring();
        monitor.StartMonitoring();
        await Task.Delay(1200);
        VerifyFrames();
    }
}
