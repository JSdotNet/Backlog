namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Opening Dev PCs from Backlog (local ADR 0103 §8): the app through its <c>devpcs://</c> link when
/// this PC has it, else its install page. The desktop head answers it with Windows' launcher; a host
/// with none — the browser harness — composes none, and the header's link opens
/// <see cref="DevPcsLinks.InstallPage"/> itself.
/// </summary>
public interface IDevPcsLauncher
{
    /// <summary>Opens Dev PCs, or its install page when it is not installed, and answers which.</summary>
    Task<DevPcsLaunch> OpenAsync(CancellationToken cancellationToken = default);
}

/// <summary>What <see cref="IDevPcsLauncher.OpenAsync"/> opened.</summary>
public enum DevPcsLaunch
{
    /// <summary>Dev PCs itself, through its link.</summary>
    App,

    /// <summary>Its install page, because this PC has no app for the link.</summary>
    InstallPage,

    /// <summary>Neither: Windows refused both.</summary>
    Failed
}

/// <summary>The two addresses Backlog's Dev PCs link uses.</summary>
public static class DevPcsLinks
{
    /// <summary>The link Dev PCs registers in its package manifest; it carries nothing more.</summary>
    public const string App = "devpcs://open";

    /// <summary>Where Dev PCs is installed from: the latest release, which carries its
    /// <c>DevPCs.appinstaller</c>, MSIX and signing certificate.</summary>
    public const string InstallPage = "https://github.com/JSdotNet/Backlog/releases/latest";
}
