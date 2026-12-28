namespace Backlog.SharedKernel.Storage;

/// <summary>
/// Where a per-user file lives under <see cref="Environment.SpecialFolder.LocalApplicationData"/>:
/// <see cref="Shared"/> for every build, <see cref="Head"/> for what a Debug head must never share.
/// </summary>
/// <remarks>
/// Rule: .devbook/architecture/08-crosscutting-concepts.md#storage-and-sync. The folder names are
/// persisted locations: renaming either strands every file written under it.
/// </remarks>
public static class AppDataPaths
{
    /// <summary>The folder every build shares.</summary>
    public const string SharedFolderName = "Backlog";

    /// <summary>The folder of this build's own head: <c>Backlog.Debug</c> for a Debug
    /// build, <c>Backlog</c> for a Release one.</summary>
#if DEBUG
    public const string HeadFolderName = "Backlog.Debug";
#else
    public const string HeadFolderName = "Backlog";
#endif

    /// <summary>The per-user local application data folder itself.</summary>
    public static string LocalApplicationData =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>A path under the folder every build shares —
    /// <c>%LOCALAPPDATA%\Backlog\…</c>. With no parts, the folder itself.</summary>
    public static string Shared(params string[] parts) =>
        Path.Combine([LocalApplicationData, SharedFolderName, .. parts]);

    /// <summary>A path under this build's own folder —
    /// <c>%LOCALAPPDATA%\Backlog.Debug\…</c> for a Debug build. With no parts, the
    /// folder itself.</summary>
    public static string Head(params string[] parts) =>
        Path.Combine([LocalApplicationData, HeadFolderName, .. parts]);
}
