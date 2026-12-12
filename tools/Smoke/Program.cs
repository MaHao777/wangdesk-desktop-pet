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
        foreach (var pet in Enum.GetValues<PetKind>())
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
        Console.WriteLine("All tray frames match");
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

    static async Task Run()
    {
        var settings = new Smoke();
        using var monitor = new SystemMonitorService();
        using var timer = new ReminderService(2, 5);
        using var tray = new TrayIconManager(monitor, settings, timer, settings);
        tray.Initialize();
        if (Environment.GetCommandLineArgs().Contains("--measure"))
        {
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
            Check(Field<PetKind>(tray, "_activePet") == pet, "Pet switch failed");
        }
        using var panel = new SettingsPopupWindow(settings, settings, monitor, () => {});
        panel.ShowAtBottomRight();
        Field<DispatcherTimer>(panel, "_closeTimer").Stop();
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
