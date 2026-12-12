using System.Runtime.InteropServices;

namespace WangDesk.App.Services;

// One wildcard query tracks new and exiting processes without opening a counter per process.
internal sealed class GpuSampler : IDisposable
{
    private const uint MoreData = 0x800007D2;
    private const uint DoubleFormat = 0x200;
    private IntPtr _query, _counter, _buffer;
    private uint _capacity;

    public double Sample()
    {
        if (_query == IntPtr.Zero)
        {
            if (PdhOpenQueryW(null, 0, out _query) != 0 ||
                PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _counter) != 0)
                return Reset();
        }

        if (PdhCollectQueryData(_query) != 0) return Reset();
        uint size = _capacity;
        uint result = PdhGetFormattedCounterArrayW(_counter, DoubleFormat, ref size, out uint count, _buffer);
        if (result == MoreData)
        {
            int bytes = checked((int)size);
            _buffer = _buffer == IntPtr.Zero ? Marshal.AllocHGlobal(bytes) : Marshal.ReAllocHGlobal(_buffer, bytes);
            _capacity = size;
            result = PdhGetFormattedCounterArrayW(_counter, DoubleFormat, ref size, out count, _buffer);
        }
        // Rate counters need two samples. Keep the query alive during warm-up.
        if (result != 0) return 0;

        double total = 0;
        int stride = Marshal.SizeOf<Item>();
        for (int i = 0; i < count; i++)
        {
            var item = Marshal.PtrToStructure<Item>(_buffer + i * stride);
            if (item.Value.Status <= 1 && item.Value.Percent > 0 &&
                Marshal.PtrToStringUni(item.Name)?.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase) == true)
                total += item.Value.Percent;
        }
        return Math.Round(Math.Min(100, total), 1);
    }

    private double Reset()
    {
        Dispose();
        return 0;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
        _query = _counter = _buffer = IntPtr.Zero;
        _capacity = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue { public uint Status; public double Percent; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Item { public IntPtr Name; public CounterValue Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(string? source, nuint data, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, nuint data, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size,
        out uint count, IntPtr buffer);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}
