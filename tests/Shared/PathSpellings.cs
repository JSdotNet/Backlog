using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Backlog.Tests;

/// <summary>
/// Other spellings Windows gives one file with no link involved: its short (8.3) name, as a CI
/// runner's temp folder is spelled (<c>C:\Users\RUNNER~1\…</c>), and a <c>subst</c> drive over a
/// folder. A test uses them to tell a comparison by spelling from one by where a file really is —
/// a <c>subst</c> drive passes every check of a path's text and links, while the file system
/// answers the folder behind it for an opened handle.
///
/// <para>Linked by the test projects that use it. Each skips where this is not Windows or the
/// machine will not give the spelling.</para>
/// </summary>
internal static class PathSpellings
{
    /// <summary>The short spelling of the existing <paramref name="path"/>, or skips the test where
    /// the volume keeps no short name that differs from it.</summary>
    public static string ShortNameOrSkip(string path)
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A short (8.3) name is a Windows spelling.");

        var buffer = new char[1024];
        var length = GetShortPathNameW(path, buffer, (uint)buffer.Length);
        var shortened = length is > 0 and < 1024 ? new string(buffer, 0, (int)length) : null;

        if (shortened is null || string.Equals(shortened, path, StringComparison.OrdinalIgnoreCase))
            Assert.Skip("This volume keeps no short (8.3) name for the path.");

        return shortened;
    }

    /// <summary>A free drive letter <c>subst</c> points at <paramref name="folder"/> until the
    /// answer is disposed, or skips the test where no letter is free or <c>subst</c> refuses.</summary>
    public static SubstDrive SubstOrSkip(string folder)
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("subst is a Windows command.");

        var taken = DriveInfo.GetDrives().Select(drive => char.ToUpperInvariant(drive.Name[0])).ToHashSet();
        var free = Enumerable.Range('M', 'Z' - 'M' + 1).Select(letter => (char)letter).Where(letter => !taken.Contains(letter)).ToList();
        if (free.Count == 0) Assert.Skip("No drive letter is free.");

        // A random free letter, so two runs at once rarely reach for the same one.
        var letter = free[Random.Shared.Next(free.Count)];
        if (SubstDrive.Run(letter + ":", folder) != 0) Assert.Skip("subst refused the drive.");

        return new SubstDrive(letter);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathNameW(string longPath, [Out] char[] shortPath, uint length);

    /// <summary>A drive letter <c>subst</c> points at a folder, dropped again on
    /// <see cref="Dispose"/>.</summary>
    internal sealed class SubstDrive(char letter) : IDisposable
    {
        public char Letter { get; } = letter;

        /// <summary>The drive's root, as <c>X:\</c>.</summary>
        public string Root => Letter + @":\";

        public void Dispose() => Run(Letter + ":", "/d");

        internal static int Run(params string[] arguments)
        {
            var start = new ProcessStartInfo("subst.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);

            using var process = Process.Start(start) ?? throw new IOException("subst.exe did not start.");
            process.StandardOutput.ReadToEnd();
            process.StandardError.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode;
        }
    }
}
