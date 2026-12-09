using System.Text.Json;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// The Claude Code folders a session on this machine may be filed under: <c>~/.claude</c>, then
/// the config folder of each Claude account herdr launches sessions under.
/// <para>
/// herdr's Backlog settings keep the accounts in <c>&lt;herdr app home&gt;/backlog/agent-settings.json</c>
/// under <c>accounts</c> — <c>{ id, name, provider, configDir }</c> — and start a session under one
/// with <c>CLAUDE_CONFIG_DIR</c> set to its <c>configDir</c>, so that session's live marker and
/// transcript land there and never under <c>~/.claude</c>. herdr's app home is
/// <c>$HERDR_APP_HOME</c>, else <c>~/.config/herdr-app</c>. An account is kept by the rules
/// <c>plugins/backlog-herdr/mods/backlog-agents/agent-settings.js</c> keeps it by
/// (<c>settingsFrom</c>, <c>claudeFolders</c>): a kebab-case id other than <c>default</c>, a name, a
/// <c>claude</c> provider and an absolute folder other than <c>~/.claude</c>; anything else is left out.
/// </para>
/// <para>
/// No settings file, one that cannot be read, or one with no accounts answers <c>~/.claude</c> alone —
/// the reading before accounts existed. The file is read on every call: it is small, and the person
/// may add an account while the app runs.
/// </para>
/// </summary>
internal sealed partial class HerdrClaudeFolders
{
    private const string SettingsFile = "backlog/agent-settings.json";

    private readonly string _claudeHome;
    private readonly string _settingsPath;

    /// <param name="claudeHome">The Default account's folder, <c>~/.claude</c>.</param>
    /// <param name="herdrAppHome">herdr's app home, which holds the settings file.</param>
    internal HerdrClaudeFolders(string claudeHome, string herdrAppHome)
    {
        _claudeHome = claudeHome;
        _settingsPath = Path.Combine(herdrAppHome, SettingsFile);
    }

    /// <summary>herdr's app home as herdr resolves it: <c>$HERDR_APP_HOME</c> when set, else
    /// <c>~/.config/herdr-app</c>.</summary>
    internal static string AppHome(string? herdrAppHome, string userProfile) =>
        string.IsNullOrWhiteSpace(herdrAppHome) ? Path.Combine(userProfile, ".config", "herdr-app") : herdrAppHome;

    /// <summary>What a host composes: the signed-in profile's <c>~/.claude</c> and herdr's app home
    /// from the environment.</summary>
    internal static HerdrClaudeFolders ForThisMachine(string claudeHome) =>
        new(claudeHome, AppHome(
            Environment.GetEnvironmentVariable("HERDR_APP_HOME"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

    /// <summary><c>~/.claude</c> first, then each account's folder, each once.</summary>
    internal IReadOnlyList<string> Current()
    {
        string? text;

        try
        {
            text = File.Exists(_settingsPath) ? File.ReadAllText(_settingsPath) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            text = null;
        }

        return Of(_claudeHome, text);
    }

    /// <summary>The folders the settings text names, after <paramref name="claudeHome"/>; the
    /// text may be null or not JSON, which names none.</summary>
    internal static IReadOnlyList<string> Of(string claudeHome, string? settingsText)
    {
        var folders = new List<string> { claudeHome };

        if (string.IsNullOrWhiteSpace(settingsText)) return folders;

        try
        {
            using var document = JsonDocument.Parse(settingsText);

            if (document.RootElement.ValueKind is not JsonValueKind.Object
                || !document.RootElement.TryGetProperty("accounts", out var accounts)
                || accounts.ValueKind is not JsonValueKind.Array)
            {
                return folders;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);

            foreach (var account in accounts.EnumerateArray())
            {
                // An account on ~/.claude is no account, so it claims no id; one whose folder an
                // earlier account holds is kept by herdr but adds no folder.
                if (FolderOf(account) is not { } folder || Same(folder, claudeHome) || !ids.Add(Text(account, "id")!)) continue;
                if (folders.Any(known => Same(known, folder))) continue;

                folders.Add(folder);
            }
        }
        catch (JsonException)
        {
            // Not herdr's settings: no account.
        }

        return folders;
    }

    /// <summary>An account's config folder, or null where it is not an account herdr launches.</summary>
    private static string? FolderOf(JsonElement account)
    {
        if (account.ValueKind is not JsonValueKind.Object) return null;
        if (Text(account, "id") is not { } id || !Kebab().IsMatch(id) || id == "default") return null;
        if (string.IsNullOrWhiteSpace(Text(account, "name"))) return null;

        if (account.TryGetProperty("provider", out var provider)
            && provider.ValueKind is not JsonValueKind.Null
            && (provider.ValueKind is not JsonValueKind.String || provider.GetString() != "claude"))
        {
            return null;
        }

        var folder = Slashed(Text(account, "configDir"));

        return folder.Length > 0 && Absolute().IsMatch(folder) ? folder : null;
    }

    /// <summary>Forward slashes and no trailing one, except a drive root's — <c>agent-settings.js</c>'
    /// own spelling.</summary>
    private static string Slashed(string? folder)
    {
        var s = (folder ?? string.Empty).Replace('\\', '/').TrimEnd('/');

        return DriveOnly().IsMatch(s) ? s + "/" : s;
    }

    private static bool Same(string a, string b) =>
        string.Equals(Slashed(a), Slashed(b), StringComparison.OrdinalIgnoreCase);

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex Kebab();

    [GeneratedRegex("^([A-Za-z]:(/|$)|/)")]
    private static partial Regex Absolute();

    [GeneratedRegex("^[A-Za-z]:$")]
    private static partial Regex DriveOnly();
}
