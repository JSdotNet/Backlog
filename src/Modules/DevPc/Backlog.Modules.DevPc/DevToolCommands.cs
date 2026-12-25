using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc;

/// <summary>
/// The commands the automated providers run, spelled once.
///
/// <para>Its own type rather than private to the adapter that launches them, for
/// the same reason the stdout parsers are: an argument list is the half of a command
/// surface that can be checked without a machine to run it on, and every trap
/// these carry — <c>--silent</c> is <c>-h</c> while <c>-s</c> is <c>--source</c>,
/// the msstore copy of a package needs a signed-in Store account — is a trap that
/// shows up in a diff and never in a suite that mocked the process away.</para>
/// </summary>
public static class DevToolCommands
{
    /// <summary>Which source a package is taken from, always named.
    ///
    /// <para>Left unsaid, winget may resolve an id to its <c>msstore</c> twin,
    /// which needs a signed-in Store account and fails <c>0x8A150044</c> on a
    /// machine that has none — an install that reads as broken tooling rather than
    /// as the account it is really about.</para></summary>
    private const string WingetSource = "winget";

    /// <summary>What every winget call carries: no prompts, and the source
    /// agreement accepted up front. Without them a first run on a fresh machine
    /// blocks on a y/n nobody can see, behind a redirected pipe, until the
    /// timeout.</summary>
    private static readonly string[] WingetQuiet = ["--disable-interactivity", "--accept-source-agreements"];

    public static DevToolCommandSpec WingetVersion() => new("winget", ["--version"]);

    /// <summary>Everything installed, in one call.
    ///
    /// <para>Unfiltered on purpose. A <c>--id</c> per catalog row would be one
    /// process launch per row and thirty of them per refresh; the whole table is
    /// read once and the rows are matched against it in memory.</para></summary>
    public static DevToolCommandSpec WingetList() => new("winget", ["list", .. WingetQuiet]);

    /// <summary>Everything with a newer version, in one call.
    ///
    /// <para><c>--include-unknown</c> because a package whose installed version
    /// winget cannot read drops out of this listing entirely without it — and
    /// those are exactly the MSIX and click-to-run entries that most often have
    /// one.</para></summary>
    public static DevToolCommandSpec WingetUpgrade() => new("winget", ["upgrade", "--include-unknown", .. WingetQuiet]);

    /// <summary>What one package's manifest publishes. The per-row fallback, for a
    /// package the two batched listings could not answer for — which is a package
    /// this machine does not have.</summary>
    public static DevToolCommandSpec WingetShow(string id) =>
        new("winget", ["show", "--id", id, "--exact", "--source", WingetSource, .. WingetQuiet]);

    /// <summary>An unattended install of one package. <c>--silent</c> is spelled out because its
    /// short form is <c>-h</c>, while <c>-s</c> is <c>--source</c>. <paramref name="installerType"/>
    /// is emitted only when the catalog pinned one, passed through unread
    /// (<see cref="DevToolApplication.InstallerType"/>).</summary>
    public static DevToolCommandSpec WingetInstall(string id, string? installerType = null)
    {
        // Two argv elements or none. A blank pin is treated as no pin rather than
        // spelled out with an empty value behind it, which winget rejects.
        string[] installer = string.IsNullOrWhiteSpace(installerType)
            ? []
            : ["--installer-type", installerType.Trim()];

        return new("winget", [
            "install",
            "--id", id,
            "--exact",
            "--source", WingetSource,
            .. installer,
            "--silent",
            "--accept-source-agreements",
            "--accept-package-agreements",
            "--disable-interactivity",
            "--nowarn"
        ]);
    }

    /// <summary>
    /// The local source index, pulled before either listing reads it, since both answer out of
    /// it; a stale index reads a behind package as current. Named to the one source the other calls use.
    /// </summary>
    /// <remarks>Not spread from <see cref="WingetQuiet"/>: <c>source update</c> rejects
    /// <c>--accept-source-agreements</c> before it pulls anything.</remarks>
    public static DevToolCommandSpec WingetSourceUpdate() =>
        new("winget", ["source", "update", "--name", WingetSource, "--disable-interactivity"]);

    /// <summary>Every global npm package and its version in one call.</summary>
    public static DevToolCommandSpec NpmGlobalList() =>
        new("npm", ["ls", "--global", "--depth=0", "--json"], Shell: true);

    /// <summary>The newest version npm publishes of one package.</summary>
    public static DevToolCommandSpec NpmView(string package) =>
        new("npm", ["view", package, "version"], Shell: true);

    /// <summary>Installs one global npm package at its newest version, or updates it to that.</summary>
    public static DevToolCommandSpec NpmInstall(string package) =>
        new("npm", ["install", "--global", $"{package}@latest"], Shell: true);

    /// <summary>Removes one global npm package.</summary>
    public static DevToolCommandSpec NpmUninstall(string package) =>
        new("npm", ["uninstall", "--global", package], Shell: true);

    /// <summary>Downloads an install script and runs it, or <see langword="null"/> when
    /// <paramref name="url"/> is not an absolute https address that escapes to ASCII.</summary>
    /// <remarks>PowerShell ends a string at a typographic quote too. Escaping takes one out of the path
    /// but not out of the host, so an address that is not all ASCII once escaped is refused.</remarks>
    public static DevToolCommandSpec? InstallScript(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps && System.Text.Ascii.IsValid(address.AbsoluteUri)
            ? new("powershell.exe",
                [
                    "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
                    $"$script = Invoke-RestMethod -Uri '{address.AbsoluteUri.Replace("'", "''", StringComparison.Ordinal)}' -ErrorAction Stop; & ([scriptblock]::Create($script))"
                ])
            : null;

    /// <inheritdoc cref="DevToolCommandSpec.FileName" />
    public static DevToolCommandSpec VsCodeVersion() => new("code", ["--version"], Shell: true);

    /// <summary>Every installed extension and its version in one call — the whole
    /// inventory for every extension row in the catalog.</summary>
    public static DevToolCommandSpec VsCodeExtensionList() =>
        new("code", ["--list-extensions", "--show-versions"], Shell: true);

    /// <summary>Installs or updates one extension. An extension that is already
    /// there exits 0 with a sentence saying so, which is why the caller does not
    /// have to know which of the two it is doing.</summary>
    public static DevToolCommandSpec VsCodeInstallExtension(string id) =>
        new("code", ["--install-extension", id], Shell: true);

    /// <summary>Which marketplaces Claude knows, which is what names the ones a
    /// refresh has anything to pull.</summary>
    public static DevToolCommandSpec ClaudeMarketplaceList(string cli) =>
        new(cli, ["plugin", "marketplace", "list", "--json"]);

    /// <summary>
    /// One marketplace pulled to its remote tip. Claude answers <see cref="ClaudePluginList"/>
    /// and installs out of its own clone, so an unpulled clone offers updates it cannot deliver.
    /// </summary>
    public static DevToolCommandSpec ClaudeMarketplaceUpdate(string cli, string name) =>
        new(cli, ["plugin", "marketplace", "update", name]);

    /// <summary>Whether a marketplace's source is within reach, which fetches nothing.</summary>
    public static DevToolCommandSpec GitRemoteHead(string source) =>
        new("git", ["ls-remote", DevToolOutput.MarketplaceRemote(source), "HEAD"]);

    /// <summary>What Claude has installed, at any scope, read after every
    /// marketplace behind it has been pulled.</summary>
    public static DevToolCommandSpec ClaudePluginList(string cli) =>
        new(cli, ["plugin", "list", "--json"]);

    /// <summary>
    /// Registering a server that is reached over HTTP rather than started.
    /// </summary>
    /// <remarks>
    /// No <c>--</c> here: before a URL the CLI reads the URL as a command to start, and registers a
    /// server that never answers. Long flags spelled out; user scope, as a catalog is about the
    /// machine. <paramref name="headers"/> pass through unread and in order, already expanded.
    /// </remarks>
    public static DevToolCommandSpec ClaudeMcpAddHttp(
        string cli,
        string name,
        string url,
        IReadOnlyList<KeyValuePair<string, string>> headers)
    {
        // Two argv elements per header, never one joined string: the value
        // carries a space after the colon, and every hand-quoted form of that
        // loses either the space or the quoting.
        var flags = new List<string>();
        foreach (var (header, value) in headers)
        {
            flags.Add("--header");
            flags.Add($"{header}: {value}");
        }

        return new(cli, ["mcp", "add", "--transport", HttpTransportName, "--scope", UserScopeName, name, url, .. flags]);
    }

    /// <summary>
    /// The registration of an HTTP server whose headers a command fetches — Backlog's own, whose
    /// headers helper asks the app's token broker for a grant's token (local ADR 0093 §10).
    /// <c>claude mcp add</c> has no flag for a <c>headersHelper</c>, so this is
    /// <c>claude mcp add-json</c> with the server written out whole, as one argv element: the
    /// launcher passes it through <c>ArgumentList</c>, which quotes it intact.
    /// </summary>
    public static DevToolCommandSpec ClaudeMcpAddJsonHttp(
        string cli,
        string name,
        string url,
        IReadOnlyList<KeyValuePair<string, string>> headers,
        string headersHelper)
    {
        var server = new System.Text.Json.Nodes.JsonObject
        {
            ["type"] = HttpTransportName,
            ["url"] = url,
        };

        if (headers.Count > 0)
        {
            var declared = new System.Text.Json.Nodes.JsonObject();
            foreach (var (header, value) in headers)
            {
                declared[header] = value;
            }

            server["headers"] = declared;
        }

        server["headersHelper"] = headersHelper;

        return new(cli, ["mcp", "add-json", "--scope", UserScopeName, name, server.ToJsonString()]);
    }

    /// <summary>The transport <c>claude mcp add</c> is told to use, which is the
    /// same word the catalog's <c>type</c> uses for it.</summary>
    private const string HttpTransportName = "http";

    /// <summary>The scope every registration this app makes is made at: the
    /// machine's, because a catalog is about a machine.</summary>
    private const string UserScopeName = "user";

    /// <summary>
    /// One mirror brought up to date with its remote, without touching the
    /// working tree.
    ///
    /// <para>A fetch and not a pull: this runs inside a listing, and a listing
    /// that moved the checkout would be changing the machine while reporting on
    /// it. What the fetch leaves behind is <c>FETCH_HEAD</c>, which is the ref
    /// <see cref="GitCommit"/> reads the available side out of.</para>
    /// </summary>
    public static DevToolCommandSpec GitFetch(string repoPath) =>
        new("git", ["-C", repoPath, "fetch", "origin", "--quiet"]);

    /// <summary>
    /// The newest commit of one revision, optionally scoped to the one subtree a repository-backed
    /// row installs, so a change elsewhere in the repository is no update for it.
    /// <paramref name="artifactPath"/> is in git's forward-slash form (<see cref="DevToolRefresh.ArtifactPath"/>).
    /// </summary>
    public static DevToolCommandSpec GitCommit(string repoPath, string revision, string? artifactPath) =>
        new("git", string.IsNullOrWhiteSpace(artifactPath)
            ? ["-C", repoPath, "log", "-1", "--format=%H", revision]
            : ["-C", repoPath, "log", "-1", "--format=%H", revision, "--", artifactPath]);

    /// <summary>Where the marketplace answers what the CLI cannot: an extension's
    /// latest published version. There is no <c>code --list-outdated</c>, no
    /// <c>--check-updates</c> and no JSON output of any kind.</summary>
    public const string MarketplaceQueryUrl = "https://marketplace.visualstudio.com/_apis/public/gallery/extensionquery";

    /// <summary>The Accept header the gallery answers JSON to. Without the
    /// <c>api-version</c> in it the endpoint replies with a page rather than a
    /// document.</summary>
    public const string MarketplaceQueryAccept = "application/json;api-version=7.2-preview.1";

    /// <summary>
    /// One query for every extension in the catalog: <c>filterType 7</c> is an exact
    /// <c>publisher.name</c> match, so the whole Available column costs one HTTP call.
    /// </summary>
    /// <remarks><c>flags</c> is 402, not 914: 914 adds <c>IncludeLatestVersionOnly</c>, which answers
    /// a pre-release the stable <c>code --install-extension</c> can never deliver.</remarks>
    public static string MarketplaceExtensionQuery(IEnumerable<string> ids)
    {
        var criteria = new JsonArray();
        var count = 0;

        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            criteria.Add(new JsonObject { ["filterType"] = 7, ["value"] = id.Trim() });
            count++;
        }

        var query = new JsonObject
        {
            ["filters"] = new JsonArray
            {
                new JsonObject
                {
                    ["criteria"] = criteria,
                    ["pageNumber"] = 1,
                    ["pageSize"] = Math.Max(count, 1)
                }
            },
            ["flags"] = 402
        };

        return query.ToJsonString();
    }
}
