using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using WangDesk.App.Models;

namespace WangDesk.App.Services;

/// <summary>
/// 系统监控服务实现
/// </summary>
public class SystemMonitorService : ISystemMonitorService, IDisposable
{
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _monitoringTask;
    private long _idle, _kernel, _user;
    private volatile SystemMetrics _latest = new();
    private readonly GpuSampler _gpu = new();
    private volatile bool _showGpu;

    public bool ShowGpu { set => _showGpu = value; }

    private long _lastBytesSent;
    private long _lastBytesReceived;
    private long _lastNetworkCheck;
    public event EventHandler<SystemMetrics>? MetricsUpdated;

    public SystemMonitorService()
    {
        GetSystemTimes(out _idle, out _kernel, out _user);
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    private void SampleCpu(SystemMetrics metrics)
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return;
        // Windows includes idle time in kernel time.
        long userDelta = user - _user;
        long busyKernel = kernel - _kernel - (idle - _idle);
        long total = kernel - _kernel + userDelta;
        (_idle, _kernel, _user) = (idle, kernel, user);
        if (total <= 0) return;

        double Percent(long ticks) => Math.Round(Math.Clamp(100.0 * ticks / total, 0, 100), 1);
        metrics.CpuUsage = Percent(userDelta + busyKernel);
        metrics.CpuUserUsage = Percent(userDelta);
        metrics.CpuKernelUsage = Percent(busyKernel);
        metrics.CpuAvailable = Math.Round(100 - metrics.CpuUsage, 1);
    }

    public void StartMonitoring()
    {
        if (_monitoringTask != null) return;

        _cancellationTokenSource = new CancellationTokenSource();
        var token = _cancellationTokenSource.Token;
        _monitoringTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            try
            {
                do
                {
                    var metrics = Sample();
                    _latest = metrics;
                    MetricsUpdated?.Invoke(this, metrics);
                } while (await timer.WaitForNextTickAsync(token));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally { _gpu.Dispose(); }
        });
    }

    public void StopMonitoring()
    {
        _cancellationTokenSource?.Cancel();
        _monitoringTask?.GetAwaiter().GetResult();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;
        _monitoringTask = null;
    }

    public SystemMetrics GetMetrics() => _latest;

    private SystemMetrics Sample()
    {
        var metrics = new SystemMetrics();

        // CPU 信息
        SampleCpu(metrics);

        // 内存信息
        var memoryStatus = GetMemoryStatus();
        metrics.MemoryTotalGB = Math.Round(memoryStatus.TotalPhysicalBytes / (1024.0 * 1024.0 * 1024.0), 2);
        metrics.MemoryAvailableGB = Math.Round(memoryStatus.AvailablePhysical / (1024.0 * 1024.0 * 1024.0), 2);
        metrics.MemoryUsedGB = Math.Round(metrics.MemoryTotalGB - metrics.MemoryAvailableGB, 2);
        metrics.MemoryUsagePercent = metrics.MemoryTotalGB > 0
            ? Math.Round((metrics.MemoryUsedGB / metrics.MemoryTotalGB) * 100, 1) : 0;

        // 网络信息
        (metrics.NetworkSent, metrics.NetworkReceived) = GetNetworkSpeed();

        if (_showGpu) metrics.GpuUsage = _gpu.Sample();
        else _gpu.Dispose();

        return metrics;
    }

    public List<StorageInfo> GetStorageInfo()
    {
        var storageList = new List<StorageInfo>();

        try
        {
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
            {
                var info = new StorageInfo
                {
                    DriveLetter = drive.Name.Substring(0, 1),
                    DriveName = drive.VolumeLabel ?? $"{drive.Name.Substring(0, 1)} Drive",
                    TotalGB = Math.Round(drive.TotalSize / (1024.0 * 1024.0 * 1024.0), 2),
                    AvailableGB = Math.Round(drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 2),
                    UsedGB = Math.Round((drive.TotalSize - drive.AvailableFreeSpace) / (1024.0 * 1024.0 * 1024.0), 2)
                };
                info.UsagePercent = Math.Round((info.UsedGB / info.TotalGB) * 100, 1);
                storageList.Add(info);
            }
        }
        catch (Exception)
        {
            // 记录日志或处理异常
        }

        return storageList;
    }

    private (long TotalPhysicalBytes, long AvailablePhysical) GetMemoryStatus()
    {
        var status = new MEMORYSTATUSEX();
        status.dwLength = (uint)Marshal.SizeOf(status);
        GlobalMemoryStatusEx(ref status);

        return (TotalPhysicalBytes: (long)status.ullTotalPhys,
                AvailablePhysical: (long)status.ullAvailPhys);
    }

    // Layout from netioapi.h (MIB_IF_ROW2). Skip strings and addresses without
    // allocating managed adapter objects or querying each adapter separately.
    [StructLayout(LayoutKind.Sequential, Size = 257 * 2)]
    private struct InterfaceName { }

    [StructLayout(LayoutKind.Sequential, Size = 32)]
    private struct PhysicalAddressBytes { }

    [StructLayout(LayoutKind.Sequential)]
    private struct InterfaceRow
    {
        public ulong Luid;
        public uint Index;
        public Guid Id;
        public InterfaceName Alias, Description;
        public uint AddressLength;
        public PhysicalAddressBytes Address, PermanentAddress;
        public uint Mtu;
        public NetworkInterfaceType Type;
        public uint Tunnel, Media, PhysicalMedium, Access, Direction;
        public byte Flags;
        public OperationalStatus Status;
        public uint AdminStatus, MediaConnectState;
        public Guid NetworkId;
        public uint Connection;
        public ulong TransmitSpeed, ReceiveSpeed;
        public ulong InOctets, InUnicast, InOther, InDiscards, InErrors, InUnknown,
            InUnicastBytes, InMulticastBytes, InBroadcastBytes;
        public ulong OutOctets, OutUnicast, OutOther, OutDiscards, OutErrors,
            OutUnicastBytes, OutMulticastBytes, OutBroadcastBytes, QueueLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InterfaceTable { public uint Count; public InterfaceRow First; }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetIfTable2(out IntPtr table);

    [DllImport("iphlpapi.dll")]
    private static extern void FreeMibTable(IntPtr table);

    private (string SentSpeed, string ReceivedSpeed) GetNetworkSpeed()
    {
        if (GetIfTable2(out var table) != 0) return ("0 B/s", "0 B/s");
        long currentBytesSent = 0;
        long currentBytesReceived = 0;
        try
        {
            int count = Marshal.ReadInt32(table);
            int stride = Marshal.SizeOf<InterfaceRow>();
            var first = table + (int)Marshal.OffsetOf<InterfaceTable>(nameof(InterfaceTable.First));
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<InterfaceRow>(first + i * stride);
                if (row.Status != OperationalStatus.Up || row.Type == NetworkInterfaceType.Loopback) continue;
                currentBytesSent += (long)row.OutOctets;
                currentBytesReceived += (long)row.InOctets;
            }
        }
        finally { FreeMibTable(table); }

        var now = Stopwatch.GetTimestamp();
        var seconds = Stopwatch.GetElapsedTime(_lastNetworkCheck, now).TotalSeconds;
        var sent = currentBytesSent - _lastBytesSent;
        var received = currentBytesReceived - _lastBytesReceived;
        bool firstSample = _lastNetworkCheck == 0;
        _lastBytesSent = currentBytesSent;
        _lastBytesReceived = currentBytesReceived;
        _lastNetworkCheck = now;
        if (firstSample || seconds <= 0) return ("0 B/s", "0 B/s");

        return (FormatBytesSpeed(Math.Max(0, sent / seconds)), FormatBytesSpeed(Math.Max(0, received / seconds)));
    }

    private static string FormatBytesSpeed(double bytesPerSecond)
    {
        const double KB = 1024;
        const double MB = KB * 1024;
        const double GB = MB * 1024;

        if (bytesPerSecond >= GB)
            return $"{bytesPerSecond / GB:F2} GB/s";
        if (bytesPerSecond >= MB)
            return $"{bytesPerSecond / MB:F2} MB/s";
        if (bytesPerSecond >= KB)
            return $"{bytesPerSecond / KB:F2} KB/s";
        return $"{bytesPerSecond:F0} B/s";
    }

    public void Dispose() => StopMonitoring();

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
