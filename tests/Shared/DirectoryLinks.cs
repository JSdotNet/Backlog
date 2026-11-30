using System.Diagnostics;

namespace Backlog.Tests;

/// <summary>
/// A folder link a test can make without elevation: a directory junction on Windows, where a
/// symbolic link needs a privilege the machine may not grant, and a symbolic link elsewhere. A
/// test about where a link leads then runs on every machine rather than skipping.
///
/// <para>Linked into every test project by <c>tests/Directory.Build.props</c>; it depends on
/// nothing but the base class library. <see cref="TemporaryDirectory"/> deletes a link it holds
/// without following it.</para>
/// </summary>
internal static class DirectoryLinks
{
    /// <summary>Makes <paramref name="link"/> a folder that leads to <paramref name="target"/>, a
    /// fully qualified folder path that need not exist yet.</summary>
    public static void Create(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        var start = new ProcessStartInfo("cmd.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in new[] { "/c", "mklink", "/J", link, target }) start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new IOException("cmd.exe did not start.");
        process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0) throw new IOException($"mklink /J {link} {target} failed: {error}");
    }

    /// <summary>Makes <paramref name="link"/> a symbolic link to the file <paramref name="target"/>,
    /// or skips the test where this machine will not make one without elevation.</summary>
    public static void CreateFileLinkOrSkip(string link, string target) =>
        SymbolicLinkOrSkip(() => File.CreateSymbolicLink(link, target));

    /// <summary>Makes <paramref name="link"/> a symbolic link to the folder <paramref name="target"/>
    /// — relative, or a network path, which a junction cannot be — or skips the test where this
    /// machine will not make one without elevation.</summary>
    public static void CreateSymbolicLinkOrSkip(string link, string target) =>
        SymbolicLinkOrSkip(() => Directory.CreateSymbolicLink(link, target));

    private static void SymbolicLinkOrSkip(Action create)
    {
        try
        {
            create();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip($"This machine cannot create a symbolic link without elevation: {ex.Message}");
        }
    }
}
