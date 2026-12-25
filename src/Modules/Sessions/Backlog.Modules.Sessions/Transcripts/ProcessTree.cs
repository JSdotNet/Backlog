using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>One running process, by id and program file name.</summary>
internal sealed record RunningProcess(int Id, string Name);

/// <summary>Which process started which, as of one moment.</summary>
internal interface IProcessTree
{
    /// <summary>The processes <paramref name="pid"/> started that still run.</summary>
    IReadOnlyList<RunningProcess> ChildrenOf(int pid);
}

/// <summary>
/// This machine's process tree. Empty off Windows, where herdr does not run, and where the
/// process list cannot be taken.
/// </summary>
internal sealed class ProcessTree : IProcessTree
{
    private const uint SnapshotProcesses = 0x00000002;
    private static readonly nint InvalidHandle = -1;

    private readonly ILookup<int, RunningProcess> _byParent;

    private readonly Func<int, long?> _startOf;

    /// <param name="processes">Each process and the id it records as its parent's.</param>
    /// <param name="startOf">When a process started, as <see cref="StartOf"/> answers it. A test's seam.</param>
    internal ProcessTree(IEnumerable<(int Parent, RunningProcess Process)> processes, Func<int, long?>? startOf = null)
    {
        _byParent = processes.ToLookup(entry => entry.Parent, entry => entry.Process);
        _startOf = startOf ?? StartOf;
    }

    internal static IProcessTree Take() => new ProcessTree(OperatingSystem.IsWindows() ? Listed() : []);

    public IReadOnlyList<RunningProcess> ChildrenOf(int pid)
    {
        if (!_byParent.Contains(pid) || _startOf(pid) is not { } started) return [];

        // Windows keeps the parent id after the parent ends and hands the id out again, so a
        // process older than its parent is some earlier process's child.
        return [.. _byParent[pid].Where(child => _startOf(child.Id) >= started)];
    }

    /// <summary>When a process started, as a Windows file time, or null where it no longer runs or
    /// may not be asked.</summary>
    internal static long? StartOf(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);

            return process.HasExited ? null : process.StartTime.ToFileTimeUtc();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static List<(int Parent, RunningProcess Process)> Listed()
    {
        var found = new List<(int, RunningProcess)>();
        var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);

        if (snapshot == InvalidHandle) return found;

        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };

            for (var more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry))
            {
                found.Add(((int)entry.ParentProcessId, new RunningProcess((int)entry.ProcessId, entry.ExeFile)));
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return found;
    }

    /// <summary>Win32's <c>PROCESSENTRY32W</c>.</summary>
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
        public int PriorityClassBase;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32First(nint snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32Next(nint snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);
}
