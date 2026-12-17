using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Backlog.Tests;

/// <summary>
/// A folder this process cannot list, made by denying the current user
/// <see cref="FileSystemRights.ListDirectory"/> — the one way to make a folder unreadable to its
/// own owner deliberately. Disposing the answer removes the rule again.
///
/// <para>A deny rule alone does not hold everywhere. An elevated administrator's token carries
/// <c>SeBackupPrivilege</c>, and .NET opens a directory with backup semantics, so once that
/// privilege is enabled the listing reads straight past the rule. Git Bash enables it in every
/// process it starts (the MSYS runtime turns backup and restore on at startup), which is how a
/// CI step with <c>shell: bash</c> on an elevated runner read the "unreadable" folder while the
/// same tests under <c>pwsh</c> passed. So the process's backup privilege is switched off first
/// — the product never runs with it on — and the denial is then proved by a listing that must
/// fail, or the test skips saying why rather than asserting on a folder that was readable.</para>
///
/// <para>Linked by the test projects that use it. Windows only.</para>
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ListingDenial
{
    /// <summary>Denies this process a listing of <paramref name="folder"/> until the answer is
    /// disposed, or skips the test where the environment will not let it be denied: there an
    /// unreadable-folder test would prove nothing.</summary>
    public static IDisposable Deny(DirectoryInfo folder)
    {
        DisableBackupPrivilege();

        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = folder.GetAccessControl();
        security.AddAccessRule(rule);
        folder.SetAccessControl(security);

        var denial = new Denial(folder, rule);
        bool listed;
        try
        {
            listed = CanList(folder.FullName);
        }
        catch
        {
            // Any other failure of the probe still lifts the rule, or the folder's cleanup fails.
            denial.Dispose();
            throw;
        }

        if (listed)
        {
            denial.Dispose();
            Assert.Skip(
                $"Denying the current user ListDirectory on '{folder.FullName}' did not stop this process listing it, " +
                "so the test cannot make an unreadable folder here. The process reads past the folder's rules, " +
                "as one with a backup privilege that could not be switched off does.");
        }

        return denial;
    }

    private static bool CanList(string folder)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator();
            entries.MoveNext();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Switches <c>SeBackupPrivilege</c> off in this process's token. A token that does
    /// not hold the privilege is left as it is; the probe in <see cref="Deny"/> is what decides.</summary>
    private static void DisableBackupPrivilege()
    {
        if (!LookupPrivilegeValueW(null, "SeBackupPrivilege", out var luid)) return;
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out var token)) return;

        try
        {
            // Attributes 0: present but disabled, as Windows ships it to every process but this one.
            var state = new TokenPrivileges { Count = 1, Luid = luid, Attributes = 0 };
            AdjustTokenPrivileges(token, false, ref state, (uint)Marshal.SizeOf<TokenPrivileges>(), IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    private sealed class Denial(DirectoryInfo folder, FileSystemAccessRule rule) : IDisposable
    {
        public void Dispose()
        {
            var security = folder.GetAccessControl();
            security.RemoveAccessRule(rule);
            folder.SetAccessControl(security);
        }
    }

    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    /// <summary>TOKEN_PRIVILEGES holding exactly one LUID_AND_ATTRIBUTES.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint Count;
        public Luid Luid;
        public uint Attributes;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValueW(string? system, string name, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr token,
        [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref TokenPrivileges newState,
        uint bufferLength,
        IntPtr previousState,
        IntPtr returnLength);
}
