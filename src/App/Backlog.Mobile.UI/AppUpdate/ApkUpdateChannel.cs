namespace Backlog.Mobile.UI.AppUpdate;

/// <summary>
/// Where this build looks for a newer APK: the GitHub repository whose releases
/// it was published to, as <c>owner/repository</c>.
/// </summary>
/// <remarks>
/// <c>null</c> or empty is the one sign of a build that cannot update itself; never the
/// version number. The value is not validated here: the build target in
/// <c>Backlog.Mobile.csproj</c> already fails on anything that is not <c>owner/repository</c>.
/// Decision: .devbook/architecture/07-deployment-view.md#installation-and-updates-mobile
/// </remarks>
public sealed class ApkUpdateChannel(string? repository)
{
    /// <summary>What a build without a channel says when asked to check or install.</summary>
    public const string DevelopmentBuildMessage =
        "This build was installed from a development machine (build/Install-AndroidApp.ps1), so it cannot update itself. " +
        "Reinstall it with the script, or install a signed release from GitHub Releases to get updates here.";

    /// <summary>The channel of a build that cannot update itself.</summary>
    public static ApkUpdateChannel None { get; } = new(null);

    /// <summary><c>owner/repository</c>, or null when this build has no channel.</summary>
    public string? Repository { get; } = string.IsNullOrWhiteSpace(repository) ? null : repository.Trim();

    public bool IsConfigured => Repository is not null;

    /// <summary>
    /// GitHub's "list releases" for the channel, newest first, at the page size's
    /// maximum. The desktop publishes about as many releases in six weeks as a smaller
    /// page holds, so a stretch of skipped nightlies could otherwise push the newest APK
    /// off the page.
    /// </summary>
    public Uri ReleasesUri => IsConfigured
        ? new Uri($"https://api.github.com/repos/{Repository}/releases?per_page=100")
        : throw new InvalidOperationException("A build without an update channel has no releases to list.");
}
