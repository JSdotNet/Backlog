using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// Talks to GitHub through the <c>gh</c> CLI the person is already signed in to,
/// one <c>gh api</c> process per call. <c>gh</c> keeps the credential, refreshes it,
/// and revokes it.
/// <para>
/// Narrowed to the <b>default path only</b>. <c>gh api</c> has no per-call account
/// selector, so this can speak as one identity — whoever <c>gh</c> is currently
/// switched to — and that is exactly right for a repository nobody has bound to an
/// account, which is today's behaviour and the great majority of calls. A bound
/// repository goes over HTTP instead, through <see cref="TokenTransport"/>, because
/// there is no way to ask this to be somebody else for one call and asking the
/// machine to switch would change state the app does not own.
/// </para>
/// <para>
/// No longer the default path's first route. A process per call costs 100 to 300 ms
/// on Windows, so <see cref="ResolvingGitHubTransport"/> now borrows the token
/// <c>gh</c> holds on github.com for its signed-in login — in memory only, for
/// <see cref="GhCliAccountSource.TokenLifetime"/>, forgotten on a 401 or on "Check
/// the connection" — and sends over HTTP. This stays as the fallback: when no
/// github.com token can be had, and when <c>gh</c> or the install is pointed at a
/// host other than github.com. A 401 on a borrowed token is not resent through
/// here; it surfaces, and the next call re-probes this CLI.
/// </para>
/// </summary>
public sealed partial class GhCliTransport : IGitHubTransport
{
    private readonly string _executable;
    private bool? _available;

    public GhCliTransport(string executable = "gh") => _executable = executable;

    public string Description => "GitHub CLI";

    /// <summary>The executable this starts, so a credential source can be built
    /// over the same <c>gh</c>.</summary>
    internal string Executable => _executable;

    /// <summary>Who <c>gh</c> is signed in as, once availability has been
    /// checked. Null when it isn't signed in, and when it is signed in with an app
    /// installation's token, which has no login.</summary>
    public string? Account { get; private set; }

    /// <summary>Forgets the cached availability result, so a fresh
    /// <c>gh auth login</c> is noticed without restarting the app.</summary>
    public void Invalidate()
    {
        _available = null;
        Account = null;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        if (_available is { } cached) return cached;

        try
        {
            // `gh api user` proves both halves at once: the CLI exists, and its
            // stored credential is actually good. `gh auth status` can pass with
            // a token that no longer works.
            var result = await RunAsync(["api", "user"], input: null, cancellationToken).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                // An installation token — a workflow's GITHUB_TOKEN in GH_TOKEN —
                // authenticates as an app, which GitHub refuses `GET /user` by naming
                // the integration. The credential works; it has no login, so no token
                // is borrowed for it and every call goes through `gh api`.
                _available = IsInstallationToken(result.StandardError);
                return _available.Value;
            }

            using var document = JsonDocument.Parse(result.StandardOutput);
            Account = document.RootElement.TryGetProperty("login", out var login) ? login.GetString() : null;
            _available = true;
        }
        catch (Exception)
        {
            // No gh on PATH, or it produced something that wasn't JSON.
            _available = false;
        }

        return _available.Value;
    }

    public async Task<JsonElement> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        string? apiVersion = null,
        CancellationToken cancellationToken = default)
    {
        // A GraphQL path's routing hint names a repository for the credential
        // resolver and is not a resource: `gh api` recognises the literal
        // "graphql" and sends it to the host's GraphQL endpoint, and would read
        // anything longer as a REST path. See GitHubGraphQl.
        var arguments = new List<string> { "api", "--method", method.Method, GitHubGraphQl.ResourceOf(path).TrimStart('/') };

        // `gh api` sends its own X-GitHub-Api-Version, so the version has to be
        // overridden per call rather than left to the CLI's default — otherwise the
        // billing endpoints answer 404 through the CLI while working through a
        // token, which is the sort of difference between two transports that takes
        // a long afternoon to find.
        arguments.AddRange(
        [
            "--header",
            "X-GitHub-Api-Version: "
                + (string.IsNullOrWhiteSpace(apiVersion) ? IGitHubTransport.DefaultApiVersion : apiVersion.Trim())
        ]);

        if (GitHubGraphQl.IsGraphQl(path))
        {
            // The merge-info preview the token transport asks for too, so both read
            // mergeStateStatus from the same schema. Named alongside the ordinary
            // media type, because -H replaces the CLI's own Accept rather than
            // adding to it. REST calls leave the CLI's Accept alone.
            arguments.AddRange(["--header", $"Accept: {GitHubGraphQl.AcceptMediaTypes}"]);
        }

        string? input = null;
        if (body is not null)
        {
            input = JsonSerializer.Serialize(body, GitHubJson.Options);
            arguments.AddRange(["--input", "-"]);
        }

        var result = await RunAsync(arguments, input, cancellationToken).ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            var message = result.StandardError.Trim();
            throw new GitHubException(message.Length == 0
                ? $"The GitHub CLI failed on {method.Method} {path}."
                : message)
            {
                Status = StatusFrom(message)
            };
        }

        try
        {
            return JsonElement.Parse(result.StandardOutput.Length == 0 ? "null" : result.StandardOutput);
        }
        catch (JsonException ex)
        {
            throw new GitHubException("The GitHub CLI returned something that wasn't JSON.", ex);
        }
    }

    /// <summary>The status <c>gh api</c> reports on its own error line —
    /// <c>gh: Not Found (HTTP 404)</c>, or <c>gh: HTTP 504</c> alone when GitHub's
    /// answer had no message, as its gateway's timeout answer has none — or null when
    /// the line has none, which is what a CLI that could not run at all writes.</summary>
    private static HttpStatusCode? StatusFrom(string standardError)
    {
        var match = HttpStatusLine().Match(standardError);
        if (!match.Success) return null;

        var status = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        return Enum.IsDefined(typeof(HttpStatusCode), status) ? (HttpStatusCode)status : null;
    }

    /// <summary>Whether <c>gh api user</c> failed the way an app installation's token
    /// does: a 403 whose message names the integration. Any other 403 — a rate limit,
    /// an SSO the token was not authorised for — is a credential that cannot be used.</summary>
    private static bool IsInstallationToken(string standardError) =>
        StatusFrom(standardError) == HttpStatusCode.Forbidden
        && standardError.Contains("Resource not accessible by integration", StringComparison.Ordinal);

    [GeneratedRegex(@"(?:\(|^gh: )HTTP (\d{3})", RegexOptions.Multiline)]
    private static partial Regex HttpStatusLine();

    private async Task<ProcessResult> RunAsync(
        IReadOnlyList<string> arguments,
        string? input,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _executable,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = input is not null,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new GitHubException("The GitHub CLI could not be started.");

        try
        {
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken).ConfigureAwait(false);
                process.StandardInput.Close();
            }

            var standardOutput = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var standardError = process.StandardError.ReadToEndAsync(cancellationToken);

            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

            return new ProcessResult(process.ExitCode, await standardOutput.ConfigureAwait(false), await standardError.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Cancelling the wait does not stop what is being waited for; left
            // alone, gh would run on with nobody reading its answer.
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
}
