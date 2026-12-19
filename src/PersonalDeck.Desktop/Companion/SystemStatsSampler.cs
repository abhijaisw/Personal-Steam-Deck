using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using PersonalDeck.Contracts.Messages;

namespace PersonalDeck.Desktop.Companion;

/// <summary>
/// CPU, memory, GPU, disk, network and top-process figures. CPU, network and process figures are rates, so each
/// sample is measured against the previous one; samples are reused for 500 ms so several phones polling cost one.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class SystemStatsSampler : IDisposable
{
    private const int TopProcessCount = 5;
    private static readonly TimeSpan ReuseWindow = TimeSpan.FromMilliseconds(500);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, PerformanceCounter> _gpuCounters = new(StringComparer.Ordinal);
    private Dictionary<int, TimeSpan> _lastProcessCpu = [];
    private long _lastIdle, _lastKernel, _lastUser, _lastNetDown, _lastNetUp;
    private long _lastSampleTs;
    private SystemStatsDto? _last;
    private bool _gpuUnavailable;

    public SystemStatsDto Sample()
    {
        lock (_gate)
        {
            if (_last is not null && Stopwatch.GetElapsedTime(_lastSampleTs) < ReuseWindow)
                return _last;

            var elapsed = _lastSampleTs == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(_lastSampleTs);
            _lastSampleTs = Stopwatch.GetTimestamp();

            var (usedGb, totalGb) = Memory();
            var (down, up) = Network(elapsed);
            _last = new SystemStatsDto(Cpu(), usedGb, totalGb, Gpu(), Disks(), down, up, TopProcesses(elapsed));
            return _last;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var counter in _gpuCounters.Values)
                counter.Dispose();
            _gpuCounters.Clear();
        }
    }

    private double Cpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
            return 0;

        long dIdle = idle - _lastIdle, dTotal = kernel - _lastKernel + (user - _lastUser); // kernel time includes idle
        (_lastIdle, _lastKernel, _lastUser) = (idle, kernel, user);
        return dTotal <= 0 ? 0 : Math.Round(Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100), 1);
    }

    private static (double UsedGb, double TotalGb) Memory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
            return (0, 0);
        const double Gb = 1024d * 1024 * 1024;
        return (Math.Round((status.TotalPhys - status.AvailPhys) / Gb, 1), Math.Round(status.TotalPhys / Gb, 1));
    }

    /// <summary>Sum of the 3D engine load across processes, as Task Manager shows it. Null if the PC has no GPU counters.</summary>
    private double? Gpu()
    {
        if (_gpuUnavailable)
            return null;

        try
        {
            var names = new PerformanceCounterCategory("GPU Engine").GetInstanceNames()
                .Where(n => n.EndsWith("engtype_3D", StringComparison.Ordinal))
                .ToHashSet(StringComparer.Ordinal);

            foreach (var gone in _gpuCounters.Keys.Where(k => !names.Contains(k)).ToArray())
            {
                _gpuCounters[gone].Dispose();
                _gpuCounters.Remove(gone);
            }

            double total = 0;
            foreach (var name in names)
            {
                if (!_gpuCounters.TryGetValue(name, out var counter))
                    _gpuCounters[name] = counter = new PerformanceCounter("GPU Engine", "Utilization Percentage", name, readOnly: true);
                try { total += counter.NextValue(); } catch (InvalidOperationException) { /* process just exited */ }
            }

            return Math.Round(Math.Clamp(total, 0, 100), 1);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or Win32Exception)
        {
            _gpuUnavailable = true;
            return null;
        }
    }

    private static DiskStatDto[] Disks()
    {
        const double Gb = 1024d * 1024 * 1024;
        return DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => new DiskStatDto(
                d.Name.TrimEnd('\\'),
                Math.Round((d.TotalSize - d.TotalFreeSpace) / Gb, 1),
                Math.Round(d.TotalSize / Gb, 1)))
            .ToArray();
    }

    private (double DownKbps, double UpKbps) Network(TimeSpan elapsed)
    {
        long down = 0, up = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;
            var stats = nic.GetIPStatistics();
            down += stats.BytesReceived;
            up += stats.BytesSent;
        }

        var first = _lastNetDown == 0 && _lastNetUp == 0;
        var result = first || elapsed <= TimeSpan.Zero
            ? (0d, 0d)
            : (Math.Round(Math.Max(0, down - _lastNetDown) * 8 / 1000d / elapsed.TotalSeconds, 1),
               Math.Round(Math.Max(0, up - _lastNetUp) * 8 / 1000d / elapsed.TotalSeconds, 1));
        (_lastNetDown, _lastNetUp) = (down, up);
        return result;
    }

    /// <summary>Busiest apps by CPU, with processes of the same name added together (e.g. all browser processes).</summary>
    private ProcessStatDto[] TopProcesses(TimeSpan elapsed)
    {
        var current = new Dictionary<int, TimeSpan>();
        var byName = new Dictionary<string, (double Cpu, double MemMb)>(StringComparer.OrdinalIgnoreCase);
        var budget = elapsed.TotalMilliseconds * Environment.ProcessorCount;

        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id == 0)
                    continue; // System Idle Process
                try
                {
                    var cpu = p.TotalProcessorTime;
                    current[p.Id] = cpu;
                    var cpuPct = budget > 0 && _lastProcessCpu.TryGetValue(p.Id, out var before)
                        ? (cpu - before).TotalMilliseconds / budget * 100
                        : 0;
                    var entry = byName.GetValueOrDefault(p.ProcessName);
                    byName[p.ProcessName] = (entry.Cpu + cpuPct, entry.MemMb + p.WorkingSet64 / (1024d * 1024));
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                {
                    // protected or already-exited process
                }
            }
        }

        _lastProcessCpu = current;
        return byName
            .OrderByDescending(kv => kv.Value.Cpu).ThenByDescending(kv => kv.Value.MemMb)
            .Take(TopProcessCount)
            .Select(kv => new ProcessStatDto(kv.Key, Math.Round(Math.Clamp(kv.Value.Cpu, 0, 100), 1), Math.Round(kv.Value.MemMb)))
            .ToArray();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }
}
