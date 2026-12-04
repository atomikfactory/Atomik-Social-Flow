using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AtomikSocialFlow.Infrastructure.Adb.Execution;

/// <summary>
/// A Windows job object whose processes are killed when its handle closes: on <see cref="Dispose" />, and by the OS
/// when the owning process exits or crashes. Used for adb processes that run for the app's whole lifetime
/// (<c>adb track-devices</c>), which otherwise outlived every window close as orphans (2026-09-23). The job allows
/// silent breakaway, so processes the assigned ones start (the shared adb server a client may launch) are never in
/// it. Every call is a no-op off Windows or if the job cannot be created.
/// </summary>
internal sealed partial class KillOnCloseJob : IDisposable
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitSilentBreakawayOk = 0x1000;
    private const uint JobObjectLimitKillOnJobClose = 0x2000;

    private readonly SafeFileHandle? _handle;

    /// <summary>Creates the job (no-op off Windows).</summary>
    public KillOnCloseJob()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var handle = CreateJobObjectW(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return;
        }

        var limits = new JobObjectExtendedLimitInformationData
        {
            BasicLimitInformation = new JobObjectBasicLimitInformation
            {
                LimitFlags = JobObjectLimitKillOnJobClose | JobObjectLimitSilentBreakawayOk,
            },
        };
        if (!SetInformationJobObject(handle, JobObjectExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<JobObjectExtendedLimitInformationData>()))
        {
            handle.Dispose();
            return;
        }

        _handle = handle;
    }

    /// <summary>The job adb processes that live as long as the app join; never disposed, so the OS closes it (and
    /// kills them) when the app exits.</summary>
    public static KillOnCloseJob ForAppLifetime { get; } = new();

    /// <summary>Adds <paramref name="process" /> (already started) to the job. False when that is not possible.</summary>
    public bool TryAssign(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        return _handle is { IsInvalid: false } && OperatingSystem.IsWindows() && AssignProcessToJobObject(_handle, process.SafeHandle);
    }

    /// <inheritdoc />
    public void Dispose() => _handle?.Dispose();

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateJobObjectW(IntPtr jobAttributes, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref JobObjectExtendedLimitInformationData info, uint length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformationData
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }
}
