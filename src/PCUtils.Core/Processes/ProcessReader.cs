using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace PCUtils.Core.Processes;

/// <summary>Читает список процессов через Win32 API. Не потокобезопасен.</summary>
public sealed class ProcessReader
{
    private const uint SnapshotProcesses = 0x2;
    private const uint QueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x8;
    private const int MaxPathLength = 32767;

    private readonly int _ownSessionId;
    private readonly SecurityIdentifier? _ownUser;
    private readonly char[] _pathBuffer = new char[MaxPathLength];
    private Dictionary<(int Id, DateTime Start), ProcessIdentity> _identities = [];

    public ProcessReader()
    {
        using var process = Process.GetCurrentProcess();
        _ownSessionId = process.SessionId;
        using var identity = WindowsIdentity.GetCurrent();
        _ownUser = identity.User;
    }

    public ProcessSample Read()
    {
        var timestamp = Stopwatch.GetElapsedTime(0);
        // Путь и владелец не меняются, поэтому читаются один раз за жизнь процесса.
        var identities = new Dictionary<(int, DateTime), ProcessIdentity>();
        var processes = new List<ProcessSnapshot>();
        foreach (var entry in EnumerateEntries())
        {
            processes.Add(ReadProcess(entry, identities));
        }

        _identities = identities;
        return new ProcessSample(timestamp, processes);
    }

    private ProcessSnapshot ReadProcess(ProcessEntry entry, Dictionary<(int, DateTime), ProcessIdentity> identities)
    {
        var id = (int)entry.ProcessId;
        var name = System.IO.Path.GetFileNameWithoutExtension(entry.ExeFile);
        using var handle = OpenProcess(QueryLimitedInformation, false, entry.ProcessId);
        if (handle.IsInvalid || !GetProcessTimes(handle, out var creation, out _, out var kernel, out var user))
        {
            return new ProcessSnapshot(id, (int)entry.ParentProcessId, name, null, DateTime.MinValue, TimeSpan.Zero, 0, false);
        }

        var startTime = DateTime.FromFileTimeUtc(creation);
        if (!_identities.TryGetValue((id, startTime), out var identity))
        {
            identity = ReadIdentity(handle, entry.ProcessId);
        }

        identities[(id, startTime)] = identity;
        var counters = new MemoryCounters { Size = (uint)Marshal.SizeOf<MemoryCounters>() };
        var memory = K32GetProcessMemoryInfo(handle, ref counters, counters.Size) ? (long)counters.WorkingSetSize : 0;

        return new ProcessSnapshot(
            id, (int)entry.ParentProcessId, name, identity.Path, startTime,
            TimeSpan.FromTicks(kernel + user), memory, identity.IsUserProcess);
    }

    private ProcessIdentity ReadIdentity(SafeProcessHandle handle, uint processId)
    {
        var length = (uint)_pathBuffer.Length;
        var path = QueryFullProcessImageName(handle, 0, _pathBuffer, ref length) ? new string(_pathBuffer, 0, (int)length) : null;
        var isOwnSession = ProcessIdToSessionId(processId, out var sessionId) && sessionId == _ownSessionId;
        return new ProcessIdentity(path, isOwnSession && IsOwnedByCurrentUser(handle));
    }

    private bool IsOwnedByCurrentUser(SafeProcessHandle handle)
    {
        if (!OpenProcessToken(handle, TokenQuery, out var token))
        {
            token.Dispose();
            return false;
        }

        using (token)
        using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
        {
            return identity.User is not null && identity.User == _ownUser;
        }
    }

    private static List<ProcessEntry> EnumerateEntries()
    {
        using var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);
        if (snapshot.IsInvalid)
        {
            throw new Win32Exception();
        }

        var entries = new List<ProcessEntry>();
        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        for (var hasEntry = Process32First(snapshot, ref entry); hasEntry; hasEntry = Process32Next(snapshot, ref entry))
        {
            entries.Add(entry);
        }

        return entries;
    }

    private sealed record ProcessIdentity(string? Path, bool IsUserProcess);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32First(SafeFileHandle snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32Next(SafeFileHandle snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32GetProcessMemoryInfo(SafeProcessHandle process, ref MemoryCounters counters, uint size);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, [Out] char[] path, ref uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ProcessIdToSessionId(uint processId, out int sessionId);

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
}
