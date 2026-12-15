using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AgentDeck;

// One Windows Job Object for the helpers AgentDeck starts (agent CLIs, ollama serve, llama-server, voice servers, qmd).
// KILL_ON_JOB_CLOSE ties them to this process: when AgentDeck exits for any reason (crash, Task Manager, sign-out) Windows
// closes the job handle and ends them, so nothing is left running in the background. AgentDeck itself is never in the job,
// and only processes passed to Add join it, so apps the user opens (Explorer, files, Obsidian) are never ended with it.
// The terminal's shell is left out on purpose, so apps a user starts from it outlive AgentDeck.
// Known gap: a child joins after Process.Start returns, so anything it spawns in that first moment escapes the job.
internal static class ProcessJob
{
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;

    private static readonly Lazy<nint> Job = new(Create);

    /// <summary>Creates the job at startup, so the first child joins it without delay. Safe to call more than once.</summary>
    internal static void Start() => _ = Job.Value;

    /// <summary>True when the job exists (Windows only).</summary>
    internal static bool Ready => Job.Value != 0;

    /// <summary>Puts a started child in the job. Never throws; a child that already exited or a missing job is skipped.</summary>
    internal static void Add(Process? process)
    {
        if (process is null || Job.Value == 0) return;
        try
        {
            // A failed join leaves the child alive after AgentDeck exits; leave a trace so that is findable.
            if (!process.HasExited && !AssignProcessToJobObject(Job.Value, process.Handle))
                Trace.WriteLine($"ProcessJob: could not add process {process.Id} to the job (Win32 error {Marshal.GetLastWin32Error()}).");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
    }

    private static nint Create()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        try
        {
            var job = CreateJobObject(0, null);
            if (job == 0) return 0;
            var limits = new ExtendedLimit { Basic = new BasicLimit { LimitFlags = KillOnJobClose } };
            var size = Marshal.SizeOf<ExtendedLimit>();
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(limits, buffer, false);
                if (SetInformationJobObject(job, ExtendedLimitInformation, buffer, (uint)size)) return job; // the handle stays open for the life of the app on purpose
            }
            finally { Marshal.FreeHGlobal(buffer); }
            CloseHandle(job);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException) { }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimit
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimit
    {
        public BasicLimit Basic;
        public IoCounters Io;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateJobObject(nint attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetInformationJobObject(nint job, int infoClass, nint info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AssignProcessToJobObject(nint job, nint process);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(nint handle);
}
