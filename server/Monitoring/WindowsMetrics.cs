using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Sd2MetricsTray;

internal sealed class WindowsMetrics
{
    private long _lastTotal;
    private long _lastIdle;

    public Metrics Read()
    {
        Metrics result = default;
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            // The kernel counter already includes idle time.
            long total = kernel + user;
            long elapsed = total - _lastTotal;
            if (_lastTotal > 0 && elapsed > 0)
                result.cpu_usage = Math.Clamp(100.0 * (elapsed - (idle - _lastIdle)) / elapsed, 0, 100);
            _lastIdle = idle;
            _lastTotal = total;
        }
        else
        {
            AppLog.Error("GetSystemTimes", new Win32Exception(Marshal.GetLastWin32Error()));
        }

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref memory))
            result.mem_used_gb = (memory.TotalPhysical - memory.AvailablePhysical) / 1073741824.0;
        else
            AppLog.Error("GlobalMemoryStatusEx", new Win32Exception(Marshal.GetLastWin32Error()));
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical;
        public ulong TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
