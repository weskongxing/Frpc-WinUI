using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FrpcWinUI;

// Only the client owns this non-inheritable handle. Windows closes it even on forced exit.
internal static class CoreJob
{
    const uint KillOnJobClose = 0x2000;
    const int ExtendedLimitInformation = 9;
    static readonly Lazy<SafeFileHandle> Job = new(Create);

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeFileHandle CreateJobObjectW(nint attributes, nint name);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref ExtendedLimits limits, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    static SafeFileHandle Create()
    {
        var handle = CreateJobObjectW(0, 0);
        if (handle.IsInvalid) throw new Win32Exception();
        var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = KillOnJobClose } };
        if (SetInformationJobObject(handle, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()))
            return handle;

        var error = new Win32Exception();
        handle.Dispose();
        throw error;
    }

    internal static void Start(Process process)
    {
        var job = Job.Value;
        if (!process.Start()) throw new IOException("内核启动失败");
        try
        {
            if (AssignProcessToJobObject(job, process.SafeHandle)) return;
            var error = new Win32Exception();
            if (!process.HasExited) throw new IOException("无法托管内核进程 · " + error.Message, error);
        }
        catch
        {
            if (!process.HasExited) process.Kill(true);
            throw;
        }
    }
}
