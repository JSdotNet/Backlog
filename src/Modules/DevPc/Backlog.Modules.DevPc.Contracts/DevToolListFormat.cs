using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>The tool list's format number: which shape of list this build reads.</summary>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-list-newer-than-the-app-is-refused</remarks>
public static class DevToolListFormat
{
    /// <summary>The newest format this build reads and the one a list it creates carries:
    /// 2 adds <c>enabled</c> per host, herdr, <c>cliTools</c> and the setup fields of a row.</summary>
    public const int Current = 2;

    /// <summary>The top-level property a list states its format under.</summary>
    public const string PropertyName = "format";

    /// <summary>A list's format number; 1, today's lists, when it states none or not as a whole number.</summary>
    public static int Of(JsonNode? root)
    {
        if (root is not JsonObject list || list[PropertyName] is not JsonValue value)
        {
            return 1;
        }

        // A number written as 3.0 or "3" is still a number: reading it as 1 would let a newer list past the refusal.
        double number = value.TryGetValue<double>(out var parsed) ? parsed
            : value.TryGetValue<string>(out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var fromText) ? fromText
            : 0;

        return number >= 1 && number <= int.MaxValue ? (int)Math.Ceiling(number) : 1;
    }

    /// <summary>Stamps <paramref name="root"/> with the current format when it holds what only the
    /// current format can say and states an older one, so an older app refuses it rather than misreading it.</summary>
    public static void Raise(JsonObject root)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (Of(root) < Current)
        {
            root[PropertyName] = Current;
        }
    }

    /// <summary>Why this build cannot read <paramref name="root"/>, naming both numbers; <see langword="null"/> when it can.</summary>
    public static string? Refusal(JsonNode? root) =>
        Of(root) is var format && format > Current
            ? $"This tool list is format {format.ToString(CultureInfo.InvariantCulture)}, and this app reads up to format {Current.ToString(CultureInfo.InvariantCulture)}. Update the app to read it."
            : null;
}

/// <summary>
/// What a row says about its place in a setup run: the rows it needs first, whether it needs an
/// administrator or a restart, its script, its check and its heading in the setup guide. Read and
/// shown; nothing here is run yet.
/// </summary>
/// <param name="Needs">The keys or ids of the rows to run first, as the list spells them; empty when it names none.</param>
/// <param name="NeedsAdmin">Whether the step runs as an administrator.</param>
/// <param name="NeedsRestart">Whether the PC restarts after the step.</param>
/// <param name="Script">The step's PowerShell script, relative to the list's scripts folder; <see langword="null"/> for none.</param>
/// <param name="Check">The command that says whether the step is already done; <see langword="null"/> for none.</param>
/// <param name="GuideHeading">The heading in the setup guide that explains the step; <see langword="null"/> for none.</param>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public sealed record DevToolSetupStep(
    IReadOnlyList<string> Needs,
    bool NeedsAdmin,
    bool NeedsRestart,
    string? Script,
    DevToolCommandSpec? Check,
    string? GuideHeading)
{
    /// <summary>The property names a row carries them under.</summary>
    public const string NeedsName = "needs", NeedsAdminName = "needsAdmin", NeedsRestartName = "needsRestart",
        ScriptName = "script", CheckName = "check", GuideHeadingName = "guideHeading";

    /// <summary>The script that installs and updates every plugin, marketplace, MCP server and command-line
    /// tool in one go. While an enabled row runs it as a step, the app leaves the plugin rows to it.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#script-steps</remarks>
    public const string AiToolsScript = "install-or-update-my-ai-tools.ps1";

    /// <summary>Whether the row says nothing about a setup run.</summary>
    public bool IsEmpty => Needs.Count == 0 && !NeedsAdmin && !NeedsRestart && Script is null && Check is null && GuideHeading is null;

    /// <summary>The scripts of the list's scripts folder <paramref name="check"/> runs: each argument that
    /// names a relative <c>.ps1</c> file, as the list spells it.</summary>
    public static IReadOnlyList<string> ScriptsOf(DevToolCommandSpec? check) =>
        check is null
            ? []
            : [.. check.Args.Where(IsScriptArgument).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether <paramref name="argument"/> names a script of the scripts folder rather than a flag or a value.</summary>
    public static bool IsScriptArgument(string argument) =>
        argument.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)
        && !argument.StartsWith('-')
        && !Path.IsPathRooted(argument);

    /// <summary>Whether <paramref name="tools"/> holds an enabled application row that runs
    /// <see cref="AiToolsScript"/> as its step.</summary>
    public static bool RunsAiToolsScript(IEnumerable<DevToolInfo> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);

        return tools.Any(tool => tool.Kind is DevToolKind.Application
            && tool.ConfiguredEnabled
            && string.Equals(tool.Setup?.Script?.Replace('\\', '/'), AiToolsScript, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Claude's permission rules a plugin row brings: the <c>allow</c> and <c>deny</c> lists
/// of Claude's settings, in the list's order. The app shows them; a script step adds them to Claude.</summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#claude-steps</remarks>
public sealed record DevToolClaudePermissions(IReadOnlyList<string> Allow, IReadOnlyList<string> Deny)
{
    /// <summary>The property a plugin row carries them under.</summary>
    public const string PropertyName = "claudePermissions";
}

/// <summary>One entry of the list's <c>cliTools</c> array: a command-line tool installed through
/// npm, as a .NET tool or by its own script.</summary>
/// <param name="Name">What identifies the entry and the row.</param>
/// <param name="Enabled">Whether the list wants it on this machine.</param>
public sealed record DevToolCliTool(string Name, bool Enabled)
{
    /// <summary>How the row is addressed.</summary>
    public string Key => DevToolConfiguration.KeyFor(DevToolKind.CliTool, Name);

    /// <summary>The npm package that installs it, or <see langword="null"/>.</summary>
    public string? NpmPackage { get; init; }

    /// <summary>The .NET tool package that installs it, or <see langword="null"/>.</summary>
    public string? DotNetTool { get; init; }

    /// <summary>The command it answers to, or <see langword="null"/> when the list names none.</summary>
    public string? Command { get; init; }

    /// <summary>The arguments that update it in place; empty for none.</summary>
    public IReadOnlyList<string> UpdateArgs { get; init; } = [];

    /// <summary>The script that installs it, as the list spells it, or <see langword="null"/>.</summary>
    public string? InstallScript { get; init; }

    /// <summary>Whether the entry says how to install it.</summary>
    public bool Installable => NpmPackage is not null || DotNetTool is not null || this is { Command: not null, InstallScript: not null };

    /// <summary>Whether its own command updates it, to a version nothing here looks up.</summary>
    public bool UpdatesItself => this is { NpmPackage: null, DotNetTool: null, Command: not null, UpdateArgs.Count: > 0 };

    /// <summary>Where it comes from: the npm package, the .NET tool, the install script, then the command.</summary>
    public string Source => NpmPackage ?? DotNetTool ?? InstallScript ?? Command ?? string.Empty;
}

/// <summary>
/// Finds what looks like a secret in a tool list: a credential written out in a header, an
/// environment value, an argument or a URL, or a value shaped like a token anywhere. A
/// <c>${NAME}</c> or <c>%NAME%</c> reference is never one.
/// </summary>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-no-list-the-app-reads-or-writes-holds-a-secret</remarks>
public static partial class DevToolListSecrets
{
    /// <summary>Words that make a header, variable, flag or query name a credential, matched against whole
    /// words of the name, so <c>GIT_AUTHOR_NAME</c> and <c>--keyvault-name</c> are not credentials.</summary>
    public static readonly IReadOnlyList<string> CredentialWords =
        ["key", "token", "secret", "password", "passwd", "pwd", "auth", "authorization", "bearer", "cookie", "credential", "credentials"];

    /// <summary>Endings that make a run-together word a credential: <c>apikey</c>, <c>accesstoken</c>.</summary>
    private static readonly string[] CredentialEndings = ["key", "token", "secret", "password"];

    /// <summary>How tokens of the services a list names begin.</summary>
    public static readonly IReadOnlyList<string> TokenPrefixes = ["sk-", "ghp_", "gho_", "ghu_", "ghs_", "github_pat_", "xoxb-", "xoxp-", "glpat-"];

    /// <summary>Where <paramref name="root"/> holds a secret, as a path such as
    /// <c>mcpServers[2].headers.Authorization</c> counting entries from one; empty when it holds none.
    /// Never the value itself.</summary>
    public static IReadOnlyList<string> Find(JsonNode? root)
    {
        var found = new List<string>();
        Walk(root, string.Empty, parentName: null, found);
        return found;
    }

    /// <summary>The sentence a refused read or write says; <see langword="null"/> when there is nothing to refuse.</summary>
    public static string? Refusal(JsonNode? root, string verb) =>
        Find(root) is { Count: > 0 } found
            ? $"The tool list cannot be {verb}: it holds what looks like a secret at {string.Join(", ", found)}. A list never holds one; name a ${{VARIABLE}} instead."
            : null;

    /// <summary>Whether a name makes its value a credential.</summary>
    public static bool IsCredentialName(string name) =>
        Words(name).Any(word =>
            CredentialWords.Contains(word, StringComparer.OrdinalIgnoreCase)
            || (word.Length > 3 && CredentialEndings.Any(ending => word.EndsWith(ending, StringComparison.OrdinalIgnoreCase) && !word.StartsWith(ending, StringComparison.OrdinalIgnoreCase))));

    /// <summary>A name's words: split on separators and where a lower-case letter meets an upper-case one.</summary>
    private static IEnumerable<string> Words(string name) =>
        WordBreak().Split(name).Where(word => word.Length > 0);

    [GeneratedRegex(@"[^A-Za-z0-9]+|(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex WordBreak();

    private static void Walk(JsonNode? node, string path, string? parentName, List<string> found)
    {
        switch (node)
        {
            case JsonObject entry:
                foreach (var (name, value) in entry)
                {
                    var childPath = path.Length == 0 ? name : $"{path}.{name}";
                    if (value is JsonValue text && text.TryGetValue<string>(out var literal))
                    {
                        if (IsSecret(name, parentName, literal))
                        {
                            found.Add(childPath);
                        }
                    }
                    else if (name is "args" or "updateArgs" && value is JsonArray args)
                    {
                        WalkArgs(args, childPath, found);
                    }
                    else
                    {
                        Walk(value, childPath, name, found);
                    }
                }

                break;

            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    var itemPath = $"{path}[{(index + 1).ToString(CultureInfo.InvariantCulture)}]";
                    if (array[index] is JsonValue item && item.TryGetValue<string>(out var literal))
                    {
                        if (LooksLikeAToken(literal))
                        {
                            found.Add(itemPath);
                        }
                    }
                    else
                    {
                        Walk(array[index], itemPath, parentName, found);
                    }
                }

                break;
        }
    }

    /// <summary>An argument list: a token or a URL with a credential anywhere, and the literal value a
    /// credential flag, a header argument or an environment argument carries.</summary>
    private static void WalkArgs(JsonArray args, string path, List<string> found)
    {
        var previous = string.Empty;
        for (var index = 0; index < args.Count; index++)
        {
            var before = previous;
            previous = string.Empty;
            if (args[index] is not JsonValue value || !value.TryGetValue<string>(out var arg))
            {
                continue;
            }

            var itemPath = $"{path}[{(index + 1).ToString(CultureInfo.InvariantCulture)}]";
            previous = arg;
            if (LooksLikeAToken(arg)
                || UrlCarriesACredential(arg)
                || HeaderCarriesACredential(before, arg)
                || EnvironmentCarriesACredential(before, arg))
            {
                found.Add(itemPath);
                continue;
            }

            if (!arg.StartsWith('-'))
            {
                continue;
            }

            var equals = arg.IndexOf('=', StringComparison.Ordinal);
            var flag = (equals >= 0 ? arg[..equals] : arg).TrimStart('-');
            if (!IsCredentialName(flag))
            {
                continue;
            }

            var carried = equals >= 0
                ? arg[(equals + 1)..]
                : index + 1 < args.Count && args[index + 1] is JsonValue next && next.TryGetValue<string>(out var nextArg) && !nextArg.StartsWith('-')
                    ? nextArg
                    : string.Empty;

            if (IsLiteral(carried))
            {
                found.Add(itemPath);
            }
        }
    }

    /// <summary>A <c>Name: value</c> header after <c>--header</c> or <c>-H</c>, or joined to it.
    /// <c>-H</c> is matched by case, because <c>-h</c> is a host or help.</summary>
    private static bool HeaderCarriesACredential(string flag, string arg) =>
        (flag is "--header" or "-H" ? arg : Joined(arg, "--header=", "-H")) is { } header
        && NamesACredential(header, ':');

    /// <summary>A <c>NAME=value</c> after <c>-e</c> or <c>--env</c>, or joined to it.</summary>
    private static bool EnvironmentCarriesACredential(string flag, string arg) =>
        (flag is "--env" or "-e" ? arg : Joined(arg, "--env=", "-e")) is { } variable
        && NamesACredential(variable, '=');

    /// <summary>What <paramref name="arg"/> carries behind the first of <paramref name="flags"/> it starts
    /// with, or <see langword="null"/>.</summary>
    private static string? Joined(string arg, params ReadOnlySpan<string> flags)
    {
        foreach (var flag in flags)
        {
            if (arg.StartsWith(flag, StringComparison.Ordinal))
            {
                return arg[flag.Length..].TrimStart('=');
            }
        }

        return null;
    }

    /// <summary>Whether a name and value parted by <paramref name="separator"/> is a credential written out.
    /// Text whose first part is no name, such as the code after <c>node -e</c>, is not.</summary>
    private static bool NamesACredential(string pair, char separator) =>
        pair.IndexOf(separator, StringComparison.Ordinal) is var at and > 0
        && pair[..at].Trim() is var name
        && PlainName().IsMatch(name)
        && IsCredentialName(name)
        && IsLiteral(pair[(at + 1)..]);

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+$")]
    private static partial Regex PlainName();

    private static bool IsSecret(string name, string? parentName, string value)
    {
        if (LooksLikeAToken(value))
        {
            return true;
        }

        // A header or environment value is a credential by its name; anywhere else a name such as
        // "headersHelper" or "installScript" says what the value runs, not what it is.
        if (parentName is "headers" or "env" && IsCredentialName(name) && IsLiteral(value))
        {
            return true;
        }

        return name is "url" or "source" && UrlCarriesACredential(value);
    }

    /// <summary>A URL with a credential before its host, or a query parameter named for a credential with a literal value.</summary>
    private static bool UrlCarriesACredential(string url)
    {
        var scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0)
        {
            return false;
        }

        var rest = url[(scheme + 3)..];
        var authority = rest.Split('/', '?', '#')[0];
        if (authority.LastIndexOf('@') is var at and >= 0 && UserInformationIsACredential(url[..scheme], authority[..at]))
        {
            return true;
        }

        var query = rest.IndexOf('?', StringComparison.Ordinal) is var mark and >= 0 ? rest[(mark + 1)..].Split('#')[0] : string.Empty;
        return query.Split('&').Any(pair =>
            pair.IndexOf('=', StringComparison.Ordinal) is var equals and > 0
            && IsCredentialName(pair[..equals])
            && IsLiteral(pair[(equals + 1)..]));
    }

    /// <summary>Whether what stands before a URL's host is a credential: the password, or the user name
    /// when there is none, because a token is written there too. Over ssh a user name alone is an account.</summary>
    private static bool UserInformationIsACredential(string scheme, string user)
    {
        var colon = user.IndexOf(':', StringComparison.Ordinal);
        var password = colon >= 0 ? user[(colon + 1)..] : string.Empty;
        if (password.Length > 0)
        {
            return IsLiteral(password) || LooksLikeAToken(user[..colon]);
        }

        var name = colon >= 0 ? user[..colon] : user;
        return LooksLikeAToken(name) || (IsLiteral(name) && !scheme.EndsWith("ssh", StringComparison.OrdinalIgnoreCase));
    }

    private static bool LooksLikeAToken(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return IsLiteral(trimmed[6..]);
        }

        return TokenPrefixes.Any(prefix => trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && trimmed.Length > prefix.Length + 7);
    }

    /// <summary>Whether a value says something once every <c>${NAME}</c> and <c>%NAME%</c> reference, and an
    /// authorization scheme in front of one, is taken out.</summary>
    private static bool IsLiteral(string value) =>
        Scheme().Replace(Reference().Replace(value, string.Empty), string.Empty).Trim().Length > 0;

    [GeneratedRegex(@"^\s*(Bearer|Basic)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Scheme();

    [GeneratedRegex(@"\$\{[^}]*\}|%[A-Za-z_][A-Za-z0-9_]*%")]
    private static partial Regex Reference();
}

public static partial class DevToolConfiguration
{
    /// <summary>Where the command-line tools live in the list.</summary>
    public const string CliToolsArrayName = "cliTools";

    /// <summary>The bytes a UTF-8 file may open with, which a byte parse does not skip.</summary>
    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>The folder beside the list that a row's <c>script</c> is relative to.</summary>
    public const string ScriptsFolderName = "scripts";

    /// <summary>Which hosts a row is on for: every host in <paramref name="hosts"/> when <c>enabled</c>
    /// is true, the named ones among them when it is a list of hosts, and none when it is false,
    /// absent or anything else.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-row-is-on-for-the-hosts-its-list-names</remarks>
    public static DevToolHosts EnabledHosts(JsonNode? entry, DevToolHosts hosts) =>
        (entry as JsonObject)?["enabled"] switch
        {
            JsonValue value when value.TryGetValue<bool>(out var flag) => flag ? hosts : DevToolHosts.None,
            JsonArray named => DevToolOutput.ParseHostNames(named.Select(node => node is JsonValue text && text.TryGetValue<string>(out var name) ? name : null)) & hosts,
            _ => DevToolHosts.None
        };

    /// <summary>Whether a row is on at all: <c>enabled</c> true, or a list naming at least one host.
    /// A host list names hosts by name, so a row with no <c>hosts</c> that is on for <c>claude</c> is on.</summary>
    public static bool IsEnabled(JsonNode? entry) =>
        (entry as JsonObject)?["enabled"] switch
        {
            JsonValue value => value.TryGetValue<bool>(out var flag) && flag,
            JsonArray named => (DevToolOutput.ParseHostNames(named.Select(node => node is JsonValue text && text.TryGetValue<string>(out var name) ? name : null)) & ParseHosts(entry)) is not DevToolHosts.None,
            _ => false
        };

    /// <summary>What a row says about its setup step, or <see langword="null"/> when it says nothing.
    /// <c>check</c> is a command object, or a string read as a command with no arguments.</summary>
    public static DevToolSetupStep? ReadSetupStep(JsonNode? node)
    {
        if (node is not JsonObject entry)
        {
            return null;
        }

        var check = entry[DevToolSetupStep.CheckName] is JsonValue text && text.TryGetValue<string>(out var command) && command.Trim().Length > 0
            ? new DevToolCommandSpec(command.Trim(), [])
            : ReadCommandSpec(entry[DevToolSetupStep.CheckName]);

        var step = new DevToolSetupStep(
            ReadArgs(entry[DevToolSetupStep.NeedsName]).Select(need => need.Trim()).Where(need => need.Length > 0).ToArray(),
            GetBool(entry, DevToolSetupStep.NeedsAdminName),
            GetBool(entry, DevToolSetupStep.NeedsRestartName),
            GetOptionalString(entry, DevToolSetupStep.ScriptName),
            check,
            GetOptionalString(entry, DevToolSetupStep.GuideHeadingName));

        return step.IsEmpty ? null : step;
    }

    /// <summary>A plugin row's Claude permission rules, or <see langword="null"/> when it brings none.</summary>
    public static DevToolClaudePermissions? ReadClaudePermissions(JsonNode? node) =>
        node is JsonObject entry && entry[DevToolClaudePermissions.PropertyName] is JsonObject permissions
            && new DevToolClaudePermissions(ReadArgs(permissions["allow"]), ReadArgs(permissions["deny"])) is { } read
            && (read.Allow.Count > 0 || read.Deny.Count > 0)
            ? read
            : null;

    /// <summary>The names a marketplace was known by before, in the list's order; empty for none.</summary>
    public static IReadOnlyList<string> ReadPreviousNames(JsonNode? marketplace) =>
        ReadStrings(marketplace, "previousNames").Select(name => name.Trim()).Where(name => name.Length > 0).ToArray();

    /// <summary>The command-line tools a list declares, in its order, skipping an entry with no name.</summary>
    public static IReadOnlyList<DevToolCliTool> ReadCliTools(JsonNode? root)
    {
        if (FindArray(root, CliToolsArrayName) is not { } array)
        {
            return [];
        }

        var tools = new List<DevToolCliTool>();
        foreach (var node in array)
        {
            if (node is not JsonObject entry || GetString(entry, "name").Trim() is not { Length: > 0 } name)
            {
                continue;
            }

            tools.Add(new DevToolCliTool(name, IsEnabled(entry))
            {
                NpmPackage = GetOptionalString(entry, "npmPackage"),
                DotNetTool = GetOptionalString(entry, "dotnetTool"),
                Command = GetOptionalString(entry, "command"),
                UpdateArgs = ReadArgs(entry["updateArgs"]),
                InstallScript = GetOptionalString(entry, "installScript")
            });
        }

        return tools;
    }

    /// <summary>The full path of a row's script inside the list's scripts folder, or <see langword="null"/>
    /// when the path is rooted or leaves that folder.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-rows-script-stays-in-the-lists-scripts-folder</remarks>
    public static string? ResolveScript(DevToolConfigurationPaths paths, string script)
    {
        ArgumentNullException.ThrowIfNull(paths);

        return ResolveScript(paths.ScriptsFolder, script);
    }

    private static string? ResolveScript(string scriptsFolder, string script)
    {
        if (string.IsNullOrWhiteSpace(script) || Path.IsPathRooted(script) || script.Contains(':', StringComparison.Ordinal))
        {
            return null;
        }

        var folder = Path.GetFullPath(scriptsFolder);
        var full = Path.GetFullPath(Path.Combine(folder, script));

        return full.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? full
            : null;
    }

    /// <summary>The first row of <paramref name="root"/> whose <c>script</c> is rooted or leaves the
    /// scripts folder, as the sentence that refuses the list; <see langword="null"/> when none does.</summary>
    private static string? ScriptRefusal(JsonNode? root)
    {
        foreach (var arrayName in new[] { "plugins", McpServersArrayName, MarketplacesPath, ApplicationsArrayName, CliToolsArrayName })
        {
            if (FindArray(root, arrayName) is not { } array)
            {
                continue;
            }

            for (var index = 0; index < array.Count; index++)
            {
                if (array[index] is JsonObject entry && GetOptionalString(entry, DevToolSetupStep.ScriptName) is { } script
                    && ResolveScript(Path.Combine(Path.GetTempPath(), ScriptsFolderName), script) is null)
                {
                    return $"{DescribeEntry(entry, index)} in \"{arrayName}\" names the script \"{script}\", which is not inside the list's {ScriptsFolderName} folder.";
                }
            }
        }

        return null;
    }

    /// <summary>Everything a list is refused for, read or written: a newer format, a secret or a
    /// script outside its folder; <see langword="null"/> when there is nothing.</summary>
    /// <param name="verb">What was being done, as in "cannot be read".</param>
    public static string? ListRefusal(JsonNode? root, string verb) =>
        DevToolListFormat.Refusal(root) ?? DevToolListSecrets.Refusal(root, verb) ?? ScriptRefusal(root);

    /// <summary>A stamp of a list's bytes on disk, which changes whenever the file does;
    /// empty when there is no file.</summary>
    public static string StampOf(string catalogPath)
    {
        if (!File.Exists(catalogPath))
        {
            return string.Empty;
        }

        using var stream = File.OpenRead(catalogPath);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    /// <summary>Stops a write when the list on disk is no longer the one it was read as.</summary>
    /// <param name="expectedStamp">The <see cref="StampOf"/> from when the list was loaded; <see langword="null"/> skips the check.</param>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-write-stops-when-the-list-changed-since-it-was-read</remarks>
    private static void EnsureUnchanged(string catalogPath, string? expectedStamp)
    {
        if (expectedStamp is not null && !string.Equals(StampOf(catalogPath), expectedStamp, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The tool list at {catalogPath} changed since it was loaded. Check again to load it, then make the change again.");
        }
    }

    /// <summary>The herdr account folders this machine names, from its per-PC file; empty when it names none.
    /// A list's own <c>herdr.accounts</c> is never read.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-herdr-reads-the-account-folders-this-machine-names</remarks>
    public static async Task<IReadOnlyList<string>> ReadHerdrAccountsAsync(DevToolConfigurationPaths paths, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var root = await ReadPcConfigOrEmptyAsync(paths.PcConfigPath, ct).ConfigureAwait(false);
        return HerdrAccountsOf(root);
    }

    /// <summary>Sets this machine's herdr account folders in its per-PC file, keeping everything else there.</summary>
    public static async Task WriteHerdrAccountsAsync(DevToolConfigurationPaths paths, IReadOnlyList<string> accounts, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(accounts);

        var root = await ReadPcConfigOrEmptyAsync(paths.PcConfigPath, ct).ConfigureAwait(false);
        if (root[HerdrName] is not JsonObject herdr)
        {
            herdr = [];
            root[HerdrName] = herdr;
        }

        herdr["accounts"] = new JsonArray(accounts.Where(account => !string.IsNullOrWhiteSpace(account)).Select(account => (JsonNode?)account.Trim()).ToArray());

        Directory.CreateDirectory(Path.GetDirectoryName(paths.PcConfigPath) ?? Environment.CurrentDirectory);
        await using var stream = File.Create(paths.PcConfigPath);
        await JsonSerializer.SerializeAsync(stream, root, JsonOptions, ct).ConfigureAwait(false);
    }

    private const string HerdrName = "herdr";

    private static IReadOnlyList<string> HerdrAccountsOf(JsonNode? pcRoot) =>
        ReadStrings((pcRoot as JsonObject)?[HerdrName], "accounts")
            .Select(account => Environment.ExpandEnvironmentVariables(account.Trim()))
            .Where(account => account.Length > 0)
            .ToArray();
}
