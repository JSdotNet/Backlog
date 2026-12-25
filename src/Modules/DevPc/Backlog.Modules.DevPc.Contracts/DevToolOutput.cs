using System.Text.Json;
using System.Text.RegularExpressions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>
/// The text the Copilot CLI, the dotnet CLI and a plugin manifest print, read
/// back as the versions this context talks in.
/// </summary>
/// <remarks>Here rather than beside the process launching: it is the language the CLIs and
/// this context agree on, and a fixture of real output tests it directly.</remarks>
public static partial class DevToolOutput
{
    /// <summary>A published version an extension's row may offer is not a pre-release. The value is
    /// whether it is one.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/domain.invariants.md#invariant-an-extensions-available-version-is-never-a-pre-release</remarks>
    public static readonly Guard<bool> AnExtensionsAvailableVersionIsNeverAPreRelease = Rule.Guard<bool>(
        "dev-pc-management.machine-registry.an-extensions-available-version-is-never-a-pre-release",
        preRelease => !preRelease,
        "The version is a pre-release, which the extension's install does not take.");

    /// <summary>What a version reads as when the tool is absent, when no lookup
    /// answered, and when the tool is present but said nothing about which
    /// version it is. Spelled once because three files compare against them and
    /// a fourth renders them.</summary>
    public const string NotInstalled = "not installed";

    /// <inheritdoc cref="NotInstalled" />
    public const string Unknown = "unknown";

    /// <inheritdoc cref="NotInstalled" />
    public const string Installed = "installed";

    /// <summary>What a version column reads when the thing in that row has no
    /// version at all.
    ///
    /// <para>A Claude marketplace is the case: it is added or it is not, and there
    /// is nothing published to compare it against. It has to be a value the version
    /// comparison refuses rather than an empty cell — an empty cell reads as a
    /// lookup that failed, and a dash compared against "configured" would report an
    /// update on every check forever.</para></summary>
    public const string NoVersion = "—";

    /// <summary>A plugin's published version lives in its manifest, at this path
    /// relative to the plugin's own folder in the source repository.</summary>
    private const string ManifestFileName = ".claude-plugin/plugin.json";

    /// <summary>How much of a commit sha is a version. Seven because that is what
    /// <c>git rev-parse --short</c> gives by default; the width matters less than
    /// both ends using the same one — see <see cref="ShortCommit" />.</summary>
    private const int ShortCommitLength = 7;

    /// <summary><c>APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND</c>, winget's way
    /// of saying it has no such package.
    ///
    /// <para>Written as the unsigned code winget documents rather than as the
    /// signed integer a process reports, because <c>-1978335212</c> on its own is
    /// unreadable and one digit away from meaning something else
    /// entirely.</para></summary>
    private const int WingetNoApplicationsFound = unchecked((int)0x8A150014);

    /// <summary>The headers winget prints, which are also the names the columns
    /// under them are addressed by. <c>Available</c> is absent from the header
    /// whenever nothing on the machine can be upgraded.</summary>
    private const string WingetNameColumn = "Name";

    /// <inheritdoc cref="WingetNameColumn" />
    private const string WingetIdColumn = "Id";

    /// <inheritdoc cref="WingetNameColumn" />
    private const string WingetVersionColumn = "Version";

    /// <inheritdoc cref="WingetNameColumn" />
    private const string WingetAvailableColumn = "Available";

    /// <inheritdoc cref="WingetNameColumn" />
    private const string WingetSourceColumn = "Source";

    /// <summary>The manifest property by which a published extension version
    /// declares itself a pre-release.</summary>
    private const string PreReleaseProperty = "Microsoft.VisualStudio.Code.PreRelease";

    /// <summary>What <c>copilot plugin list</c> says is on this machine, by
    /// plugin name.
    ///
    /// <para>A plugin the CLI marks <c>[disabled]</c> is still installed. Whether
    /// this machine should have it is the catalog's <c>enabled</c> flag to
    /// answer; the CLI is only reporting what is on disk, and treating its marker
    /// as the verdict would let the tool override the config it is configured
    /// by.</para></summary>
    public static IReadOnlyDictionary<string, string> ParsePluginList(string output)
    {
        var plugins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in SplitLines(output))
        {
            var match = PluginListLineRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }

            var version = match.Groups["version"].Value;
            plugins[match.Groups["name"].Value] = string.IsNullOrWhiteSpace(version) ? Installed : version;
        }

        return plugins;
    }

    /// <summary>Whether Copilot's own config says every install of <paramref name="name"/> came straight from
    /// <paramref name="source"/>: the same owner and folder, since a repository can be renamed. False for an
    /// install from a marketplace, and for a config that does not say.</summary>
    /// <param name="config">Copilot's <c>config.json</c>, which holds an origin per installed plugin.</param>
    /// <param name="name">The plugin's name.</param>
    /// <param name="source">Where the list takes the plugin from, as <c>owner/repository:folder</c>.</param>
    public static bool IsCopilotPluginFrom(string? config, string name, string? source)
    {
        if (string.IsNullOrWhiteSpace(config) || OwnerAndFolder(source) is not { } wanted)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(config, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (document.RootElement.ValueKind is not JsonValueKind.Object
                || !document.RootElement.TryGetProperty("installedPlugins", out var plugins)
                || plugins.ValueKind is not JsonValueKind.Array)
            {
                return false;
            }

            var installs = plugins.EnumerateArray()
                .Where(plugin => plugin.ValueKind is JsonValueKind.Object && ReadString(plugin, "name").Equals(name, StringComparison.OrdinalIgnoreCase))
                .ToList();

            return installs.Count > 0 && installs.All(plugin =>
                ReadString(plugin, "marketplace").Length == 0
                && plugin.TryGetProperty("source", out var from)
                && from.ValueKind is JsonValueKind.Object
                && OwnerAndFolder($"{ReadString(from, "repo")}:{ReadString(from, "path")}") == wanted);
        }
        catch (JsonException)
        {
            return false;
        }

        static (string Owner, string Folder)? OwnerAndFolder(string? source) =>
            source?.Trim().Split(':', 2) is [var repository, var folder] && repository.Split('/') is [{ Length: > 0 } owner, { Length: > 0 }]
                ? (owner.ToUpperInvariant(), folder.Trim('/').ToUpperInvariant())
                : null;
    }

    /// <summary>What <c>dotnet tool list --global</c> says is on this machine, by
    /// package id. The ids come back lowercased and the catalog spells them in
    /// mixed case, so the lookup is case-insensitive rather than the ids being
    /// normalised on the way in.</summary>
    public static IReadOnlyDictionary<string, string> ParseDotNetToolList(string output)
    {
        var tools = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in SplitLines(output))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("Package Id", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith('-'))
            {
                continue;
            }

            var parts = ColumnGapRegex().Split(trimmed);
            if (parts.Length >= 2)
            {
                tools[parts[0]] = parts[1];
            }
        }

        return tools;
    }

    /// <summary>The latest published version of one package in what
    /// <c>dotnet tool search</c> returned.
    ///
    /// <para>The search is a substring search, so its answer routinely contains
    /// ids that merely start the same way — <c>jsdotnet.project.guidelines.mcpserver</c>
    /// sits two rows from <c>jsdotnet.mcp.guidelines</c>. Matching the whole first
    /// column is what keeps one package's version from being reported as
    /// another's.</para></summary>
    public static string ParseDotNetToolSearchVersion(string output, string packageId)
    {
        foreach (var line in SplitLines(output))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('-'))
            {
                continue;
            }

            var parts = ColumnGapRegex().Split(trimmed);
            if (parts.Length >= 2 && parts[0].Equals(packageId, StringComparison.OrdinalIgnoreCase))
            {
                return parts[1];
            }
        }

        return Unknown;
    }

    /// <summary>Where a catalog <c>source</c> points, or <see langword="null" />
    /// when it points somewhere this cannot read.
    ///
    /// <para>Catalog entries are written in the Copilot CLI's own
    /// <c>owner/repo:path</c> shorthand rather than as URLs, so a resolver that
    /// only understood absolute GitHub URLs recognised none of them.</para></summary>
    public static PluginSource? ParsePluginSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        var trimmed = source.Trim();

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? FromUrl(uri)
            : FromShorthand(trimmed);
    }

    /// <summary>The version a plugin manifest declares, or <see langword="null" />
    /// when the body is not one.
    ///
    /// <para>The manifest is the authority rather than a GitHub release, because
    /// the repository the plugins ship from publishes no releases at all — asking
    /// for one answered "release not found" for every plugin, which is how every
    /// available version came back unknown. Bodies that are not manifests arrive
    /// routinely for the same reason, so this reports nothing rather than
    /// throwing.</para></summary>
    public static string? ParsePluginManifestVersion(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind is not JsonValueKind.Object
                || !document.RootElement.TryGetProperty("version", out var version)
                || version.ValueKind is not JsonValueKind.String)
            {
                return null;
            }

            var value = version.GetString();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// What <c>claude plugin list --json</c> says is installed, keyed by the
    /// <c>&lt;name&gt;@&lt;marketplace&gt;</c> id Claude addresses a plugin by; an entry with no
    /// version reads as <see cref="Installed"/>, not absent.
    /// </summary>
    /// <remarks>Takes a bare array, an object holding the array, or an empty body. Never throws:
    /// a CLI warning ahead of the JSON should cost a row, not the tools tab.</remarks>
    public static IReadOnlyDictionary<string, ClaudePluginState> ParseClaudePluginList(string json)
    {
        var plugins = new Dictionary<string, ClaudePluginState>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in EnumerateJsonArray(json))
        {
            if (entry.ValueKind is not JsonValueKind.Object
                || ReadString(entry, "id") is not { Length: > 0 } id)
            {
                continue;
            }

            // Claude reports a disabled plugin in the same list as an enabled one.
            // Whether it is disabled decides whether an update has to be followed
            // by an enable, so it travels with the version rather than being
            // filtered out here.
            var enabled = !entry.TryGetProperty("enabled", out var enabledValue) || enabledValue.ValueKind is not JsonValueKind.False;
            var version = ReadString(entry, "version");

            var scope = ReadString(entry, "scope");
            var userScope = scope.Length == 0
                || scope.Equals("user", StringComparison.OrdinalIgnoreCase)
                || plugins.GetValueOrDefault(id) is { UserScope: true };

            plugins[id] = new ClaudePluginState(enabled, string.IsNullOrWhiteSpace(version) ? Installed : version) { UserScope = userScope };
        }

        return plugins;
    }

    /// <summary>
    /// Every cache folder an install in the same listing points at, with how many
    /// installs share it, keyed by <see cref="DevToolCache.NormalizePath" />.
    /// </summary>
    /// <remarks>Not folded into <see cref="ParseClaudePluginList" />, which keeps one scope per id:
    /// this counts every scope, so a project-scoped install keeps its folder from deletion.</remarks>
    public static IReadOnlyDictionary<string, int> ParseClaudePluginInstallPaths(string json)
    {
        var paths = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in EnumerateJsonArray(json))
        {
            if (entry.ValueKind is not JsonValueKind.Object
                || ReadString(entry, "installPath") is not { Length: > 0 } installPath)
            {
                continue;
            }

            var key = DevToolCache.NormalizePath(installPath);
            paths[key] = paths.GetValueOrDefault(key) + 1;
        }

        return paths;
    }

    /// <summary>The plugins <c>claude plugin list --json</c> reports as switched on for every project, each
    /// with the folder Claude loads it from.</summary>
    public static IReadOnlyList<(string Id, string Folder)> ParseClaudePluginFolders(string json) =>
    [
        .. EnumerateJsonArray(json)
            .Where(entry => entry.ValueKind is JsonValueKind.Object
                && !(entry.TryGetProperty("enabled", out var enabled) && enabled.ValueKind is JsonValueKind.False)
                && ReadString(entry, "scope") is "" or "user")
            .Select(entry => (Id: ReadString(entry, "id"), Folder: ReadString(entry, "installPath")))
            .Where(plugin => plugin.Id.Length > 0 && plugin.Folder.Length > 0)
    ];

    /// <summary>The packages <c>npm ls --global --json</c> lists with their versions, or
    /// <see langword="null"/> when the body is not that listing.</summary>
    public static IReadOnlyDictionary<string, string>? ParseNpmGlobalList(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind is not JsonValueKind.Object)
            {
                return null;
            }

            // npm answers a failure as a JSON object too; one that still lists packages is a listing.
            if (document.RootElement.TryGetProperty("error", out _) && !document.RootElement.TryGetProperty("dependencies", out _))
            {
                return null;
            }

            var packages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (document.RootElement.TryGetProperty("dependencies", out var dependencies) && dependencies.ValueKind is JsonValueKind.Object)
            {
                foreach (var package in dependencies.EnumerateObject().Where(package => package.Value.ValueKind is JsonValueKind.Object))
                {
                    packages[package.Name] = ReadString(package.Value, "version") is { Length: > 0 } version ? version : Installed;
                }
            }

            return packages;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The version <c>npm view</c> printed: its first line that starts with a digit, or
    /// <see cref="Unknown"/> when it printed none.</summary>
    public static string ParseNpmViewVersion(string output) =>
        SplitLines(output).Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0 && char.IsAsciiDigit(line[0])) ?? Unknown;

    /// <summary>The source of each marketplace <c>claude plugin marketplace list --json</c>
    /// reports, by name, read with the same tolerance and for the same reason as
    /// <see cref="ParseClaudePluginList" />. Empty for one that names neither a repository nor a URL.</summary>
    public static IReadOnlyDictionary<string, string> ParseClaudeMarketplaceList(string json)
    {
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in EnumerateJsonArray(json))
        {
            if (entry.ValueKind is JsonValueKind.String && entry.GetString() is { Length: > 0 } bare)
            {
                sources[bare] = string.Empty;
                continue;
            }

            if (entry.ValueKind is JsonValueKind.Object && ReadString(entry, "name") is { Length: > 0 } name)
            {
                sources[name] = ReadString(entry, "repo") is { Length: > 0 } repository ? repository : ReadString(entry, "url");
            }
        }

        return sources;
    }

    /// <summary>Whether a marketplace <paramref name="registered"/> with Claude comes from another source than
    /// the list's; false when either is blank. The shorthand and the URL of one repository are two sources,
    /// since Claude refreshes a shorthand over SSH; a last <c>/</c> or <c>.git</c> makes no difference.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-moved-marketplace-is-followed-with-its-plugins</remarks>
    public static bool IsMarketplaceMoved(string? registered, string? listed) =>
        !string.IsNullOrWhiteSpace(registered)
        && !string.IsNullOrWhiteSpace(listed)
        && !SourceEndingRegex().Replace(registered.Trim(), string.Empty)
            .Equals(SourceEndingRegex().Replace(WithoutReference(listed), string.Empty), StringComparison.OrdinalIgnoreCase);

    /// <summary>What git reaches a marketplace's <paramref name="source"/> by: the URL of a GitHub shorthand,
    /// which git would read as a folder, else the source itself.</summary>
    public static string MarketplaceRemote(string source) =>
        WithoutReference(source) is var remote && GitHubShorthandRegex().IsMatch(remote) ? $"https://github.com/{remote}.git" : remote;

    /// <summary>Claude reports a source without the <c>#ref</c> it was added with.</summary>
    private static string WithoutReference(string? source) => (source ?? string.Empty).Split('#')[0].Trim();

    [GeneratedRegex(@"^[\w-]+/[\w.-]+$")]
    private static partial Regex GitHubShorthandRegex();

    [GeneratedRegex(@"/*(\.git)?/*$", RegexOptions.IgnoreCase)]
    private static partial Regex SourceEndingRegex();

    /// <summary>The plugins <c>claude plugin list --json</c> reports as installed for every project, by id, and
    /// whether each is on.</summary>
    /// <remarks>Not <see cref="ParseClaudePluginList" />, which answers one state per id: a project's own install
    /// of the same plugin may be on where this one is off.</remarks>
    public static IReadOnlyDictionary<string, bool> ParseClaudeUserPlugins(string json)
    {
        var plugins = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in EnumerateJsonArray(json).Where(entry => entry.ValueKind is JsonValueKind.Object && ReadString(entry, "scope") is "" or "user"))
        {
            if (ReadString(entry, "id") is { Length: > 0 } id)
            {
                plugins[id] = !entry.TryGetProperty("enabled", out var enabled) || enabled.ValueKind is not JsonValueKind.False;
            }
        }

        return plugins;
    }

    /// <summary>
    /// The scope, transport and target <c>claude mcp get &lt;name&gt;</c> reports about one
    /// registration, or <see langword="null" /> when there is none — a normal answer, not a failure.
    /// </summary>
    /// <remarks>The <c>Headers:</c> block is not read: it carries a bearer token that would reach the
    /// row's status and the log. So a rotated token does not read as drift.</remarks>
    public static ClaudeMcpServerDetails? ParseClaudeMcpServer(string output)
    {
        if (string.IsNullOrWhiteSpace(output) || NoSuchMcpServerRegex().IsMatch(output))
        {
            return null;
        }

        var scope = McpServerScopeRegex().Match(output);
        var command = McpServerCommandRegex().Match(output);
        var type = McpServerTypeRegex().Match(output);
        var url = McpServerUrlRegex().Match(output);

        return new ClaudeMcpServerDetails(
            scope.Success ? scope.Groups["value"].Value.Trim() : string.Empty,
            command.Success ? command.Groups["value"].Value.Trim() : string.Empty)
        {
            Type = type.Success ? type.Groups["value"].Value.Trim() : string.Empty,
            Url = url.Success ? url.Groups["value"].Value.Trim() : string.Empty
        };
    }

    /// <summary>What is left of a command line, or of what it printed, once the secrets in it are masked.</summary>
    /// <param name="text">What would otherwise be logged or shown.</param>
    /// <param name="secrets">The values known to be secret — a token this app minted, most often.</param>
    /// <remarks>
    /// By value, which survives the CLI respelling a flag; a <c>Bearer</c> sweep also catches a
    /// credential nobody passed in. A blank secret is skipped, as it would match everywhere.
    /// </remarks>
    public static string Redact(string? text, IEnumerable<string?> secrets)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        var redacted = text;

        foreach (var secret in secrets)
        {
            if (!string.IsNullOrWhiteSpace(secret))
            {
                redacted = redacted.Replace(secret, RedactedValue, StringComparison.Ordinal);
            }
        }

        return BearerTokenRegex().Replace(redacted, $"Bearer {RedactedValue}");
    }

    /// <summary>
    /// A run's transcript as it may be kept on disk: <see cref="Redact"/>, and then
    /// every secret shape a CLI is known to print, masked whoever passed it in.
    /// </summary>
    /// <param name="text">The transcript, as the command log drew it.</param>
    /// <param name="secrets">The values known to be secret — this machine's MCP
    /// token, read without minting one.</param>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/domain.md#last-tool-run. A second pass beside
    /// the command log's, which masks only what an action seeded before it ran.</remarks>
    public static string RedactTranscript(string? text, IEnumerable<string?> secrets)
    {
        var redacted = Redact(text, secrets);

        if (redacted.Length == 0)
        {
            return redacted;
        }

        foreach (var shape in SecretShapes)
        {
            redacted = shape.Replace(redacted, MaskValue);
        }

        return redacted;
    }

    private static readonly Regex[] SecretShapes =
    [
        SecretAssignmentRegex(),
        AuthorizationHeaderRegex(),
        ApiKeyHeaderRegex(),
        SecretQueryValueRegex(),
        IssuedTokenRegex()
    ];

    /// <summary>The match with its <c>value</c> group masked, or the whole match
    /// when the pattern has none.</summary>
    private static string MaskValue(Match match)
    {
        var value = match.Groups["value"];

        if (!value.Success)
        {
            return RedactedValue;
        }

        var start = value.Index - match.Index;

        return string.Concat(match.Value.AsSpan(0, start), RedactedValue, match.Value.AsSpan(start + value.Length));
    }

    /// <summary>What a masked value reads as. Recognisable rather than a run of
    /// asterisks, so that somebody reading a log can tell a redaction from a
    /// password that happens to look like one.</summary>
    public const string RedactedValue = "[redacted]";

    /// <summary>
    /// The id Claude addresses a catalog plugin by, or <see langword="null" /> when
    /// no marketplace can be resolved for it.
    ///
    /// <para>Null rather than a throw. A catalog with no marketplaces at all is a
    /// real state — it is what every catalog looked like before this — and the row
    /// for such a plugin has to be able to say so beside the plugins that resolved
    /// fine, instead of taking the listing down with it.</para>
    /// </summary>
    public static string? ClaudePluginId(string name, string? claudeName, string? claudeMarketplace, string? defaultMarketplace)
    {
        var pluginName = FirstNonBlank(claudeName, name);
        var marketplace = FirstNonBlank(claudeMarketplace, defaultMarketplace);

        return pluginName is null || marketplace is null ? null : $"{pluginName}@{marketplace}";
    }

    /// <summary>
    /// Which hosts a <c>hosts</c> array names. Nothing, an empty array or all blanks mean
    /// <see cref="DevToolHosts.Default" /> (<see cref="DevToolConfiguration.ParseHosts" />), which
    /// leaves out <c>claude-desktop</c> and <c>herdr</c>; an unknown name is ignored, not rejected.
    /// </summary>
    public static DevToolHosts ParseHosts(IEnumerable<string?>? values)
    {
        if (values is null)
        {
            return DevToolHosts.Default;
        }

        var named = values.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
        return named.Length == 0 ? DevToolHosts.Default : ParseHostNames(named);
    }

    /// <summary>
    /// The version Claude's <c>installed_plugins.json</c> records for one plugin id, the first install
    /// listed; <see langword="null"/> when the text is missing or unreadable or does not name the id.
    /// <c>unknown</c> for an install that records no version.
    /// </summary>
    public static string? InstalledPluginVersion(string? installedPluginsJson, string pluginId)
    {
        if (string.IsNullOrWhiteSpace(installedPluginsJson))
        {
            return null;
        }

        JsonElement plugins;
        try
        {
            using var document = JsonDocument.Parse(installedPluginsJson, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document.RootElement.ValueKind is not JsonValueKind.Object || !document.RootElement.TryGetProperty("plugins", out var found) || found.ValueKind is not JsonValueKind.Object)
            {
                return null;
            }

            plugins = found.Clone();
        }
        catch (JsonException)
        {
            return null;
        }

        foreach (var plugin in plugins.EnumerateObject())
        {
            if (!plugin.Name.Equals(pluginId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Version 2 of the file lists one install per scope; version 1 held one object.
            var install = plugin.Value.ValueKind switch
            {
                JsonValueKind.Array when plugin.Value.GetArrayLength() > 0 => plugin.Value[0],
                JsonValueKind.Object => plugin.Value,
                _ => default
            };

            return install.ValueKind is JsonValueKind.Object && install.TryGetProperty("version", out var version) && version.ValueKind is JsonValueKind.String
                ? version.GetString()
                : install.ValueKind is JsonValueKind.Object ? Unknown : null;
        }

        return null;
    }

    /// <summary>The hosts a list of names names, and <see cref="DevToolHosts.None" /> when it names
    /// none: how an <c>enabled</c> list is read, where naming no host means on for none.</summary>
    public static DevToolHosts ParseHostNames(IEnumerable<string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var hosts = DevToolHosts.None;

        foreach (var value in values)
        {
            // Matched whole: claude-desktop starts with claude, and a prefix match would
            // register a server with the host that was not asked for.
            hosts |= value?.Trim().ToLowerInvariant() switch
            {
                "copilot" => DevToolHosts.Copilot,
                "claude-desktop" => DevToolHosts.ClaudeDesktop,
                "claude" => DevToolHosts.Claude,
                "herdr" => DevToolHosts.Herdr,
                _ => DevToolHosts.None
            };
        }

        return hosts;
    }

    /// <summary>A commit sha cut to the width everything else uses.
    ///
    /// <para>Both sides of a repository-backed comparison go through this. A
    /// local HEAD can be asked for short and a remote one cannot, so leaving the
    /// remote at full length would make every repository tool differ from itself
    /// forever — and truncating neither made them equal by construction, which is
    /// how a real pending update stayed invisible.</para></summary>
    public static string ShortCommit(string sha)
    {
        var trimmed = sha.Trim();

        return trimmed.Length <= ShortCommitLength ? trimmed : trimmed[..ShortCommitLength];
    }

    /// <summary>
    /// What <c>winget list</c> says is on this machine, by package id, every row returned
    /// unfiltered, as which ids matter is the catalog's question.
    /// </summary>
    /// <remarks>Read by column offset, not whitespace: ids carry spaces
    /// (<c>ARP\Machine\X64\Steam App 1086940</c>).</remarks>
    public static IReadOnlyDictionary<string, WingetPackage> ParseWingetList(string output)
    {
        var packages = new Dictionary<string, WingetPackage>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in ReadWingetTable(output))
        {
            var id = row[WingetIdColumn];
            var available = row[WingetAvailableColumn];

            // The same package is registered twice on a real machine —
            // PowerShell appears as both the app and its versioned entry, and
            // both rows carry Microsoft.PowerShell. Adding rather than assigning
            // would throw and take the whole listing with it. The first row wins,
            // except that a later one may still be the only row carrying the
            // upgrade.
            if (packages.TryGetValue(id, out var existing))
            {
                if (existing.AvailableVersion is null && available.Length > 0)
                {
                    packages[id] = existing with { AvailableVersion = available };
                }

                continue;
            }

            packages[id] = new WingetPackage(
                id,
                row[WingetNameColumn],
                row[WingetVersionColumn],
                available.Length == 0 ? null : available,
                row[WingetSourceColumn]);
        }

        return packages;
    }

    /// <summary>What <c>winget upgrade</c> says can be upgraded, as id to the version it would
    /// move to, exactly as winget printed it. The trailing count line falls out by being too
    /// short to reach the Id column, whatever its wording.</summary>
    public static IReadOnlyDictionary<string, string> ParseWingetUpgrade(string output)
    {
        var upgrades = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in ReadWingetTable(output))
        {
            var available = row[WingetAvailableColumn];
            if (available.Length > 0)
            {
                upgrades[row[WingetIdColumn]] = available;
            }
        }

        return upgrades;
    }

    /// <summary>The version <c>winget show</c> reports for a package, or <see langword="null" />
    /// when it reported none, the ordinary answer for an unknown package (<see cref="IsWingetNotFound" />).
    /// Anchored to the line start, so the indented installer block cannot be mistaken for it.</summary>
    public static string? ParseWingetShowVersion(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var match = WingetShowVersionRegex().Match(output);
        if (!match.Success)
        {
            return null;
        }

        var value = match.Groups["value"].Value.Trim();

        return value.Length == 0 ? null : value;
    }

    /// <summary>Whether an exit code is winget saying it has no such package.
    ///
    /// <para>Not installed is an exit code and nothing else: the sentence goes to
    /// stdout, stderr stays empty, and <c>winget list</c> and <c>winget show</c>
    /// both answer this way. Reading a non-zero exit as a failure would turn "this
    /// machine needs it" — the case the pane exists for — into a broken
    /// row.</para></summary>
    public static bool IsWingetNotFound(int exitCode) => exitCode == WingetNoApplicationsFound;

    /// <summary>What <c>code --list-extensions --show-versions</c> says is installed, by extension
    /// id, case-insensitively, as the CLI lowercases what the catalog spells
    /// <c>ms-vscode.PowerShell</c>. A line with no <c>@</c> reads as <see cref="Installed" />.</summary>
    public static IReadOnlyDictionary<string, string> ParseVsCodeExtensionList(string output)
    {
        var extensions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in SplitLines(output))
        {
            var trimmed = line.Trim();

            // An extension id has no spaces in it, so anything with one is a
            // sentence the CLI decided to print rather than a row.
            if (trimmed.Length == 0 || trimmed.Any(char.IsWhiteSpace))
            {
                continue;
            }

            var separator = trimmed.IndexOf('@');
            if (separator == 0)
            {
                continue;
            }

            var id = separator < 0 ? trimmed : trimmed[..separator];
            var version = separator < 0 ? string.Empty : trimmed[(separator + 1)..];

            extensions[id] = version.Length == 0 ? Installed : version;
        }

        return extensions;
    }

    /// <summary>
    /// The latest stable version of each extension in a marketplace <c>extensionquery</c>
    /// response, by <c>publisher.name</c> id, case-insensitively; an extension with no stable
    /// version is left out. Never throws: an error page costs the column, not the pane.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/domain.invariants.md#invariant-an-extensions-available-version-is-never-a-pre-release</remarks>
    public static IReadOnlyDictionary<string, string> ParseMarketplaceExtensionVersions(string json)
    {
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var result in EnumerateJsonArray(json))
        {
            if (result.ValueKind is not JsonValueKind.Object
                || !result.TryGetProperty("extensions", out var extensions)
                || extensions.ValueKind is not JsonValueKind.Array)
            {
                continue;
            }

            foreach (var extension in extensions.EnumerateArray())
            {
                if (extension.ValueKind is not JsonValueKind.Object
                    || !extension.TryGetProperty("publisher", out var publisher)
                    || publisher.ValueKind is not JsonValueKind.Object
                    || ReadString(publisher, "publisherName") is not { Length: > 0 } publisherName
                    || ReadString(extension, "extensionName") is not { Length: > 0 } extensionName
                    || LatestStableVersion(extension) is not { } version)
                {
                    continue;
                }

                versions[$"{publisherName}.{extensionName}"] = version;
            }
        }

        return versions;
    }

    /// <summary>
    /// The first dotted number on the first non-empty line a tool printed when asked for its
    /// version, as a token rather than a <see cref="Version" /> (<c>2.54.0.windows.1</c> stays whole),
    /// or <see langword="null" /> when it printed none. Decoding (UTF-16 <c>wsl.exe</c>) is the caller's.
    /// </summary>
    public static string? ParseVersionProbe(string output)
    {
        foreach (var line in SplitLines(output))
        {
            var match = VersionTokenRegex().Match(line);

            return match.Success ? match.Value : null;
        }

        return null;
    }

    /// <summary>
    /// The first non-blank line a probe printed, as printed, or <see langword="null" /> when it
    /// printed none: for an entry declaring its own <see cref="DevToolApplication.Available"/>,
    /// whose two sides compare by equality and need not be versions (<c>8315afc</c>).
    /// </summary>
    public static string? ParseVerbatimProbe(string output)
    {
        foreach (var line in SplitLines(output))
        {
            var trimmed = line.Trim();

            if (trimmed.Length > 0)
            {
                return trimmed;
            }
        }

        return null;
    }

    /// <summary>The newest version of one marketplace extension that is not a
    /// pre-release, or <see langword="null" /> when the response carries
    /// none.</summary>
    private static string? LatestStableVersion(JsonElement extension)
    {
        if (!extension.TryGetProperty("versions", out var versions) || versions.ValueKind is not JsonValueKind.Array)
        {
            return null;
        }

        foreach (var version in versions.EnumerateArray())
        {
            if (version.ValueKind is JsonValueKind.Object
                && AnExtensionsAvailableVersionIsNeverAPreRelease.Check(IsPreRelease(version))
                && ReadString(version, "version") is { Length: > 0 } value)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Whether one published version is a pre-release, as the extension's
    /// own manifest properties declare it.</summary>
    private static bool IsPreRelease(JsonElement version)
    {
        if (!version.TryGetProperty("properties", out var properties) || properties.ValueKind is not JsonValueKind.Array)
        {
            return false;
        }

        foreach (var property in properties.EnumerateArray())
        {
            if (property.ValueKind is JsonValueKind.Object
                && ReadString(property, "key").Equals(PreReleaseProperty, StringComparison.OrdinalIgnoreCase)
                && ReadString(property, "value").Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The rows of whichever table winget printed, each addressable by the name of the column
    /// above it. Offsets come from this invocation's header, as winget sizes each column to its
    /// widest cell; prose is kept out by shape, and a second header re-reads the offsets.
    /// </summary>
    private static IEnumerable<WingetRow> ReadWingetTable(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            yield break;
        }

        string[]? headers = null;
        int[]? offsets = null;

        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Trim().Length == 0 || IsRuleLine(line))
            {
                continue;
            }

            var tokens = ReadColumns(line);
            if (tokens.Names.Contains(WingetIdColumn) && tokens.Names.Contains(WingetVersionColumn))
            {
                headers = tokens.Names;
                offsets = tokens.Offsets;
                continue;
            }

            if (headers is null || offsets is null)
            {
                continue;
            }

            var cells = SliceRow(line, offsets);
            if (cells is null)
            {
                continue;
            }

            var row = new WingetRow(headers, cells);
            if (row[WingetIdColumn].Length > 0 && row[WingetVersionColumn].Length > 0)
            {
                yield return row;
            }
        }
    }

    /// <summary>Where each header word starts, which is where the column under it
    /// starts too — winget left-aligns every cell to its header.</summary>
    private static (string[] Names, int[] Offsets) ReadColumns(string header)
    {
        var names = new List<string>();
        var offsets = new List<int>();

        for (var index = 0; index < header.Length;)
        {
            if (char.IsWhiteSpace(header[index]))
            {
                index++;
                continue;
            }

            var start = index;
            while (index < header.Length && !char.IsWhiteSpace(header[index]))
            {
                index++;
            }

            names.Add(header[start..index]);
            offsets.Add(start);
        }

        return ([.. names], [.. offsets]);
    }

    /// <summary>One line cut at the column offsets, or <see langword="null" /> when
    /// it is not a row at all.
    ///
    /// <para>Every cell is padded to at least one space wider than its widest
    /// value, so a column always has whitespace immediately before it. A line that
    /// has a letter there is prose long enough to reach into the table — which is
    /// exactly what winget prints between its two tables.</para></summary>
    private static string[]? SliceRow(string line, int[] offsets)
    {
        var cells = new string[offsets.Length];

        for (var column = 0; column < offsets.Length; column++)
        {
            var start = offsets[column];
            if (start >= line.Length)
            {
                cells[column] = string.Empty;
                continue;
            }

            if (start > 0 && !char.IsWhiteSpace(line[start - 1]))
            {
                return null;
            }

            var end = column + 1 < offsets.Length ? Math.Min(offsets[column + 1], line.Length) : line.Length;
            cells[column] = line[start..end].Trim();
        }

        return cells;
    }

    /// <summary>The rule of dashes winget draws under every header.</summary>
    private static bool IsRuleLine(string line)
    {
        var trimmed = line.Trim();

        return trimmed.Length > 0 && trimmed.All(character => character == '-');
    }

    private static PluginSource? FromUrl(Uri uri)
    {
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
        {
            return null;
        }

        // A browsable URL names a ref before it names a folder, and the ref is
        // not part of the path the API wants.
        var path = segments.Length > 4 && (segments[2].Equals("tree", StringComparison.OrdinalIgnoreCase) || segments[2].Equals("blob", StringComparison.OrdinalIgnoreCase))
            ? string.Join('/', segments[4..])
            : null;

        return new PluginSource(segments[0], TrimGitSuffix(segments[1]), path);
    }

    private static PluginSource? FromShorthand(string source)
    {
        var separator = source.IndexOf(':');
        var repository = separator < 0 ? source : source[..separator];
        var path = separator < 0 ? null : source[(separator + 1)..].Trim('/');
        var segments = repository.Split('/', StringSplitOptions.RemoveEmptyEntries);

        return segments.Length == 2
            ? new PluginSource(segments[0], TrimGitSuffix(segments[1]), string.IsNullOrWhiteSpace(path) ? null : path)
            : null;
    }

    private static string TrimGitSuffix(string repository) =>
        repository.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? repository[..^4] : repository;

    private static string? FirstNonBlank(params string?[] candidates) =>
        candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate))?.Trim();

    /// <summary>
    /// The entries of whatever array a JSON body carries, bare or inside an object; a body that
    /// is not JSON at all yields nothing, as the CLI prints warnings to the same stream.
    /// </summary>
    private static IEnumerable<JsonElement> EnumerateJsonArray(string json) => ParseJsonArray(json) ?? [];

    /// <summary>
    /// <see cref="ParseClaudePluginInstallPaths" /> for a caller that is about
    /// to delete on the strength of the answer: <see langword="false" /> when the
    /// body was not a JSON listing at all, rather than an empty map that reads as
    /// "nothing installed anywhere" and would let the delete take every folder.
    /// </summary>
    public static bool TryParseClaudePluginInstallPaths(string json, out IReadOnlyDictionary<string, int> installPaths)
    {
        if (ParseJsonArray(json) is null)
        {
            installPaths = new Dictionary<string, int>(StringComparer.Ordinal);
            return false;
        }

        installPaths = ParseClaudePluginInstallPaths(json);
        return true;
    }

    /// <summary>The entries of the array a body carries, or <see langword="null" />
    /// when the body is not JSON, or is JSON with no array anywhere in it —
    /// the distinction <see cref="TryParseClaudePluginInstallPaths" /> exists
    /// for. Every other reader takes the null as an empty listing.</summary>
    private static IReadOnlyList<JsonElement>? ParseJsonArray(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.ValueKind is JsonValueKind.Array)
            {
                return document.RootElement.EnumerateArray().Select(element => element.Clone()).ToArray();
            }

            if (document.RootElement.ValueKind is JsonValueKind.Object)
            {
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind is JsonValueKind.Array)
                    {
                        return property.Value.EnumerateArray().Select(element => element.Clone()).ToArray();
                    }
                }
            }

            return null;
        }
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String
            ? value.GetString()?.Trim() ?? string.Empty
            : string.Empty;

    private static IEnumerable<string> SplitLines(string value) =>
        string.IsNullOrEmpty(value) ? [] : value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex ColumnGapRegex();

    /// <summary>How the Claude CLI says a registration is not there. Matched
    /// loosely on whitespace because the sentence continues with the name and a
    /// list of the servers that <em>are</em> configured.</summary>
    [GeneratedRegex(@"No\s+MCP\s+server\s+named", RegexOptions.IgnoreCase)]
    private static partial Regex NoSuchMcpServerRegex();

    [GeneratedRegex(@"^\s*Scope:\s*(?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex McpServerScopeRegex();

    [GeneratedRegex(@"^\s*Command:\s*(?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex McpServerCommandRegex();

    /// <summary>Which transport the registration was made with — the line that
    /// says a server the catalog reaches over HTTP was registered as stdio by an
    /// older build.</summary>
    [GeneratedRegex(@"^\s*Type:\s*(?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex McpServerTypeRegex();

    /// <summary>Where an HTTP registration points, which is the one thing a
    /// registration made over that transport can be compared against.</summary>
    [GeneratedRegex(@"^\s*URL:\s*(?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex McpServerUrlRegex();

    /// <summary>Anything a <c>Bearer</c> introduces. The sweep behind the
    /// by-value masking in <see cref="Redact" />: a credential nobody thought to
    /// pass in is still a credential, and this is the shape every one of them
    /// arrives in.
    ///
    /// <para>Everything up to whitespace or a quote, rather than <c>\S+</c>. The
    /// header reaches the paste-ready command line inside quotes —
    /// <c>"Authorization: Bearer …"</c> — and a greedy run of non-space took the
    /// closing one with it, leaving a line nobody could paste. A token has no
    /// quote in it, so nothing is left unmasked by stopping at one.</para></summary>
    [GeneratedRegex("Bearer\\s+[^\\s\"']+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerTokenRegex();

    /// <summary>An environment-style assignment to a name that says it holds a
    /// secret — <c>BACKLOG_MCP_TOKEN=…</c>, <c>GITHUB_TOKEN: …</c>,
    /// <c>FOO_API_KEY=…</c>. Upper case only and case-sensitive, so a sentence
    /// such as "invalid token: expired" is prose and not a match; a value that
    /// opens with <c>$</c> is a reference to the variable rather than its value.
    /// See <see cref="RedactTranscript"/>.</summary>
    [GeneratedRegex("\\b[A-Z][A-Z0-9_]*_(?:TOKEN|SECRET|API_KEY|APIKEY|PASSWORD|PAT)\\s*[=:]\\s*[\"']?(?<value>(?!\\[redacted\\])[^\\s\"'$][^\\s\"']*)")]
    private static partial Regex SecretAssignmentRegex();

    /// <summary>An <c>Authorization:</c> header in any scheme but <c>Bearer</c>,
    /// which <see cref="BearerTokenRegex"/> has already masked — <c>Basic …</c>,
    /// <c>token …</c>, or a bare credential.</summary>
    [GeneratedRegex("\\b(?:Proxy-)?Authorization\\s*:\\s*(?!Bearer\\b)(?:[A-Za-z]+\\s+)?(?<value>(?!\\$\\{|\\[redacted\\])[^\\s\"']+)", RegexOptions.IgnoreCase)]
    private static partial Regex AuthorizationHeaderRegex();

    /// <summary>A header whose name says it carries a key or a token —
    /// <c>X-Api-Key</c>, <c>Api-Key</c>, <c>X-Auth-Token</c>,
    /// <c>X-Access-Token</c> — as <c>claude mcp get</c> prints its
    /// <c>Headers:</c> block and as a <c>--header</c> argument spells it.</summary>
    [GeneratedRegex("\\b(?:X-)?(?:Api-Key|Auth-Token|Access-Token)\\s*:\\s*(?<value>(?!\\$\\{|\\[redacted\\])[^\\s\"']+)", RegexOptions.IgnoreCase)]
    private static partial Regex ApiKeyHeaderRegex();

    /// <summary>A query value whose name says it is a credential —
    /// <c>?token=</c>, <c>&amp;access_token=</c>, <c>?api_key=</c> — the
    /// other place a URL carries one.</summary>
    [GeneratedRegex("[?&](?:access_token|token|api_key|apikey|secret|sig)=(?<value>(?!\\$\\{|\\[redacted\\])[^&\\s\"'#]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SecretQueryValueRegex();

    /// <summary>A credential an issuer marks by its prefix: GitHub's personal,
    /// OAuth, user, server and refresh tokens and its fine-grained PATs, OpenAI
    /// and Anthropic <c>sk-</c> keys, Slack tokens, AWS access key ids, and a
    /// signed JWT. Masked whole, wherever it stands.</summary>
    [GeneratedRegex("\\b(?:gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{22,}|sk-[A-Za-z0-9_-]{20,}|xox[abprs]-[A-Za-z0-9-]{10,}|AKIA[0-9A-Z]{16}|eyJ[A-Za-z0-9_-]{8,}\\.eyJ[A-Za-z0-9_-]{8,}\\.[A-Za-z0-9_-]+)")]
    private static partial Regex IssuedTokenRegex();

    /// <summary>The version <c>winget show</c> leads with. Anchored hard at the
    /// start of a line — no leading whitespace allowed — because the installer
    /// block below indents everything it says about the same version, and this has
    /// to be the manifest's version rather than the installer's.</summary>
    [GeneratedRegex(@"^Version:\s*(?<value>.+)$", RegexOptions.Multiline)]
    private static partial Regex WingetShowVersionRegex();

    /// <summary>A version as a tool prints it: a number, then at least one more dot-separated
    /// part. Letters and hyphens belong to a component (<c>2.54.0.windows.1</c> stays whole); a
    /// <c>+</c>, comma or space ends the match, and a leading <c>v</c> is left out.</summary>
    [GeneratedRegex(@"\d+(?:\.[0-9A-Za-z-]+)+")]
    private static partial Regex VersionTokenRegex();

    /// <summary>One installed Claude plugin, as far as this needs to know it.
    ///
    /// <para><see cref="Enabled" /> is Claude's own switch and not the catalog's:
    /// a plugin can be installed and switched off in Claude while the catalog says
    /// this machine wants it, and an update then has to be followed by an enable or
    /// it stays as invisible as it was.</para></summary>
    public sealed record ClaudePluginState(bool Enabled, string Version)
    {
        /// <summary>Whether an install at user scope is among those listed; false when only projects have it.</summary>
        public bool UserScope { get; init; } = true;
    }

    /// <summary>One Claude MCP registration, as far as this needs to know it.
    ///
    /// <para>A registration whose <see cref="Scope" /> is not <c>user</c> belongs
    /// to a project or to a local override somebody made deliberately, and the
    /// right move on it is to report it and change nothing.</para></summary>
    public sealed record ClaudeMcpServerDetails(string Scope, string Command)
    {
        public bool IsUserScope => Scope.Contains("user", StringComparison.OrdinalIgnoreCase);

        /// <summary>The transport the registration was made with — <c>http</c>,
        /// <c>stdio</c>, or empty when the output named none.</summary>
        public string Type { get; init; } = string.Empty;

        /// <inheritdoc cref="Type" />
        /// <summary>Where an HTTP registration points, exactly as the CLI printed
        /// it — placeholders included, because the CLI prints back the string it
        /// was given.</summary>
        public string Url { get; init; } = string.Empty;
    }

    /// <summary>One entry of <c>copilot plugin list</c>: an indented bullet, the
    /// plugin name, the marketplace it came from, its version and its enabled
    /// marker — the last four all optional, the first three all discarded.
    ///
    /// <para>Anchored at both ends, and a name has to carry a letter or a digit,
    /// so the section header and a rule of dashes fail to match rather than being
    /// filtered out by name afterwards. The regex it replaces matched the first
    /// word of any line at all, which is how "Installed" and "•" became plugins
    /// and every real one went missing.</para></summary>
    [GeneratedRegex(@"^\s*(?:[•\-\*]\s+)?(?<name>[^\s@]*[A-Za-z0-9][^\s@]*)(?:@\S+)?(?:\s+\(v?(?<version>[^)\s]+)\))?(?:\s+\[[^\]]*\])?\s*$")]
    private static partial Regex PluginListLineRegex();

    /// <summary>One row of a winget listing. <see cref="AvailableVersion" /> is
    /// <see langword="null" /> when winget printed no <c>Available</c> column, meaning no newer
    /// version; <see cref="InstalledVersion" /> is as printed, the literal <c>Unknown</c> included.</summary>
    public sealed record WingetPackage(string Id, string Name, string InstalledVersion, string? AvailableVersion, string Source);

    /// <summary>One sliced row, addressed by the header above each cell. A column
    /// the header did not carry reads as empty rather than throwing, because
    /// <c>Available</c> genuinely is not always there.</summary>
    private sealed class WingetRow(string[] headers, string[] cells)
    {
        public string this[string column]
        {
            get
            {
                var index = Array.IndexOf(headers, column);

                return index < 0 || index >= cells.Length ? string.Empty : cells[index];
            }
        }
    }

    /// <summary>A plugin's home in GitHub: which repository, and where in it.
    ///
    /// <para><see cref="PluginPath" /> is null for a repository that is itself one
    /// plugin, which is why the manifest path is derived here instead of being
    /// stitched together at each call site.</para></summary>
    public sealed record PluginSource(string Owner, string Repository, string? PluginPath)
    {
        /// <summary>Forward slashes throughout: this addresses a GitHub API
        /// resource, not a file on the machine reading it.</summary>
        public string ManifestPath => string.IsNullOrWhiteSpace(PluginPath)
            ? ManifestFileName
            : $"{PluginPath.Trim('/')}/{ManifestFileName}";
    }
}
