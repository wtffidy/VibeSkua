using System.Runtime.InteropServices;

namespace Skua.Core.Utils;

/// <summary>Machine-wide CPU and physical-memory use, expressed as percentages.</summary>
public readonly record struct SystemResourceSample(int CpuPercent, int MemoryPercent);

/// <summary>
/// Samples machine-wide CPU and memory use without a package dependency. The first sample establishes a CPU baseline;
/// later samples are spaced out so every client does not poll the operating system on every UI timer tick.
/// </summary>
public sealed class SystemResourceMonitor
{
    private const long SampleIntervalMilliseconds = 2000;

    private long _nextSampleAt;
    private bool _hasPreviousSample;
    private ulong _previousIdle;
    private ulong _previousKernel;
    private ulong _previousUser;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

    /// <summary>Gets a new sample when the two-second sampling interval has elapsed.</summary>
    /// <param name="sample">Machine-wide CPU and memory use, when available.</param>
    /// <returns>True when a complete sample is available.</returns>
    public bool TrySample(out SystemResourceSample sample)
    {
        sample = default;
        if (!OperatingSystem.IsWindows())
            return false;

        long now = Environment.TickCount64;
        if (now < _nextSampleAt)
            return false;

        if (!GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime))
            return false;

        ulong idle = ToUInt64(idleTime);
        ulong kernel = ToUInt64(kernelTime);
        ulong user = ToUInt64(userTime);
        _nextSampleAt = now + SampleIntervalMilliseconds;

        if (!_hasPreviousSample || idle < _previousIdle || kernel < _previousKernel || user < _previousUser)
        {
            Remember(idle, kernel, user);
            return false;
        }

        ulong idleDelta = idle - _previousIdle;
        ulong totalDelta = (kernel - _previousKernel) + (user - _previousUser);
        Remember(idle, kernel, user);
        if (totalDelta == 0 || idleDelta > totalDelta)
            return false;

        int cpuPercent = (int)Math.Clamp(Math.Round((totalDelta - idleDelta) * 100d / totalDelta), 0, 100);
        int memoryPercent = MemoryUtils.SystemMemoryLoad();
        if (memoryPercent is < 0 or > 100)
            return false;

        sample = new SystemResourceSample(cpuPercent, memoryPercent);
        return true;
    }

    private void Remember(ulong idle, ulong kernel, ulong user)
    {
        _previousIdle = idle;
        _previousKernel = kernel;
        _previousUser = user;
        _hasPreviousSample = true;
    }

    private static ulong ToUInt64(FileTime value) => ((ulong)value.HighDateTime << 32) | value.LowDateTime;
}
