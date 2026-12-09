using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// One reading of herdr's agents, looked up by the transcript id every Claude reader keys
/// a session on.
/// </summary>
internal sealed class HerdrAgents
{
    private readonly Dictionary<string, HerdrAgent> _byTranscript;

    private HerdrAgents(Dictionary<string, HerdrAgent> byTranscript) => _byTranscript = byTranscript;

    /// <summary>No herdr on this machine, or no reader composed: every lookup answers null.</summary>
    internal static HerdrAgents None { get; } = new(new Dictionary<string, HerdrAgent>(StringComparer.OrdinalIgnoreCase));

    /// <summary>How many agents the reading found.</summary>
    internal int Count => _byTranscript.Count;

    /// <summary>The agent running this transcript, or null where no herdr terminal runs it.</summary>
    internal HerdrAgent? For(string transcriptId) =>
        _byTranscript.TryGetValue(transcriptId, out var agent) ? agent : null;

    /// <summary>The lookup over the agents given; the first terminal named for a transcript
    /// wins, so a reading in herdr's own order answers the same on every refresh.</summary>
    internal static HerdrAgents Of(IEnumerable<(string TranscriptId, HerdrAgent Agent)> agents)
    {
        var byTranscript = new Dictionary<string, HerdrAgent>(StringComparer.OrdinalIgnoreCase);

        foreach (var (transcriptId, agent) in agents)
        {
            byTranscript.TryAdd(transcriptId, agent);
        }

        return new(byTranscript);
    }
}

/// <summary>
/// How the herdr reader asks herdr-core something: one <c>hc</c> command, answered with what
/// it printed, or null where <c>hc</c> is not on this machine or refused — no server, no
/// such terminal. A seam, so a test can answer with recorded output.
/// </summary>
internal interface IHcCommand
{
    Task<string?> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>
/// The <see cref="IHcCommand"/> a host composes: <c>hc</c> off the PATH as a child process
/// with no console, held to a deadline.
/// </summary>
internal sealed class HcProcess : IHcCommand
{
    /// <summary>Long enough for <c>hc</c> to reach its server, short enough that a hung one
    /// never holds up the session list.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);

    private readonly string _fileName;

    internal static HcProcess Instance { get; } = new("hc");

    /// <param name="fileName">What to start; a test names a program no machine has.</param>
    internal HcProcess(string fileName) => _fileName = fileName;

    public async Task<string?> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(_fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            // The desktop head has no console, so without this every refresh would open one.
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        try
        {
            process.Start();
        }
        catch (Exception error) when (error is Win32Exception or PlatformNotSupportedException or InvalidOperationException)
        {
            // hc is not on this machine, or this head starts no processes: no herdr, which
            // is ordinary.
            return null;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Deadline);

        try
        {
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var error = process.StandardError.ReadToEndAsync(deadline.Token);

            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            await error.ConfigureAwait(false);

            return process.ExitCode == 0 ? await output.ConfigureAwait(false) : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Stop(process);

            return null;
        }
        catch (OperationCanceledException)
        {
            Stop(process);

            throw;
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException or AggregateException)
        {
        }
    }
}

/// <summary>
/// The Claude Code sessions herdr runs on this machine, and what herdr says each is doing.
/// <para>
/// herdr's agents come from <c>hc ls --json</c>: a live terminal whose program reported
/// itself as <c>claude-code</c> and a status word. <c>working</c> reads
/// <see cref="HerdrAgentState.Working"/>, <c>blocked</c>
/// <see cref="HerdrAgentState.Waiting"/>, and <c>idle</c> or <c>done</c>
/// <see cref="HerdrAgentState.Idle"/>; any other word — <c>error</c>, or none yet — is no
/// state, and the terminal is left out.
/// </para>
/// <para>
/// <b>Keyed by transcript id, which herdr does not know.</b> No row of <c>hc ls</c> names
/// the Claude session (<c>plugins/backlog-herdr/docs/rehearsal.md</c>, "Terminal to
/// transcript"). <c>hc get</c> names the program in the terminal's foreground and its
/// process id, and Claude Code's live marker for that process,
/// <c>~/.claude/sessions/&lt;pid&gt;.json</c>, names its session — or the same marker under the
/// config folder of the Claude account herdr started it under (<see cref="HerdrClaudeFolders"/>),
/// each folder a reading is given asked in turn. That process id is
/// remembered per terminal while the process runs and its marker is still there, so a
/// steady reading costs one <c>hc ls</c>; a terminal whose Claude restarted has a new
/// process and is asked again. One reading spends at most five seconds on <c>hc get</c>.
/// </para>
/// <para>
/// A machine without herdr — no <c>hc</c>, or no herdr-core server — answers no agents and
/// no error. Only output that is not the JSON herdr writes is let out, for the source to
/// name the reader unreadable.
/// </para>
/// </summary>
internal sealed class HerdrSessionReader
{
    private const string ClaudeCode = "claude-code";

    /// <summary>How long one reading may spend asking <c>hc get</c>.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    private readonly IHcCommand _hc;
    private readonly string _claudeHome;
    private readonly Func<int, bool> _isRunning;

    /// <summary>The foreground process found for each terminal, by address.</summary>
    private readonly ConcurrentDictionary<string, int> _pids = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="hc">How <c>hc</c> is asked.</param>
    /// <param name="claudeHome">Claude Code's folder, <c>~/.claude</c>, whose
    /// <c>sessions</c> folder holds a live marker per running process.</param>
    /// <param name="isRunning">Whether a remembered process still runs; a crashed Claude
    /// can leave its marker behind. A test's seam; a host leaves it to the process table.</param>
    internal HerdrSessionReader(IHcCommand hc, string claudeHome, Func<int, bool>? isRunning = null)
    {
        _hc = hc;
        _claudeHome = claudeHome;
        _isRunning = isRunning ?? IsRunning;
    }

    private static bool IsRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);

            return !process.HasExited;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>What this reader is called when herdr's answer cannot be read.</summary>
    internal static string Name => "herdr";

    /// <summary>herdr's status word as the Backlog app reads it, or null for a word it
    /// does not map.</summary>
    internal static HerdrAgentState? StateOf(string? word) => word switch
    {
        "working" => HerdrAgentState.Working,
        "blocked" => HerdrAgentState.Waiting,
        "idle" or "done" => HerdrAgentState.Idle,
        _ => null
    };

    /// <summary>Every Claude Code agent herdr runs, by transcript id, its marker looked for
    /// under <c>~/.claude</c> alone.</summary>
    /// <exception cref="JsonException"><c>hc</c> answered with something that is not its JSON.</exception>
    internal Task<HerdrAgents> ReadAsync(CancellationToken cancellationToken) =>
        ReadAsync([_claudeHome], cancellationToken);

    /// <summary>Every Claude Code agent herdr runs, by transcript id, its marker looked for
    /// under each of <paramref name="claudeFolders"/> in turn.</summary>
    /// <exception cref="JsonException"><c>hc</c> answered with something that is not its JSON.</exception>
    internal async Task<HerdrAgents> ReadAsync(IReadOnlyList<string> claudeFolders, CancellationToken cancellationToken)
    {
        var listing = await _hc.RunAsync(["ls", "--json"], cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(listing)) return HerdrAgents.None;

        var terminals = Terminals(listing);
        var agents = new List<(string, HerdrAgent)>(terminals.Count);
        var asking = Stopwatch.StartNew();

        foreach (var (address, state) in terminals)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // One budget for the whole reading, so a slow hc costs one deadline and not one
            // per terminal; a terminal left unasked is asked on the next reading.
            var transcriptId = await TranscriptOfAsync(address, claudeFolders, mayAsk: asking.Elapsed < Budget, cancellationToken).ConfigureAwait(false);

            if (transcriptId is not null) agents.Add((transcriptId, new HerdrAgent(address, state)));
        }

        var listed = terminals.Select(terminal => terminal.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var address in _pids.Keys.Where(address => !listed.Contains(address)))
        {
            _pids.TryRemove(address, out _);
        }

        return HerdrAgents.Of(agents);
    }

    /// <summary>The live Claude Code terminals with a state, in herdr's order.</summary>
    internal static IReadOnlyList<(string Address, HerdrAgentState State)> Terminals(string listing)
    {
        using var document = JsonDocument.Parse(listing);

        if (document.RootElement.ValueKind is not JsonValueKind.Object
            || !document.RootElement.TryGetProperty("terminals", out var terminals)
            || terminals.ValueKind is not JsonValueKind.Array)
        {
            throw new JsonException("hc ls answered without a terminals list.");
        }

        var found = new List<(string, HerdrAgentState)>();

        foreach (var terminal in terminals.EnumerateArray())
        {
            if (terminal.ValueKind is not JsonValueKind.Object) continue;
            if (Text(terminal, "state") != "live") continue;
            if (Text(terminal, "agent") != ClaudeCode) continue;
            if (Text(terminal, "address") is not { } address) continue;
            if (StateOf(Text(terminal, "status")) is not { } state) continue;

            found.Add((address, state));
        }

        return found;
    }

    /// <summary>The Claude session in the terminal's foreground, or null where it cannot be
    /// told: <c>hc get</c> refused, the foreground names no process, or that process has
    /// no live marker.</summary>
    private async Task<string?> TranscriptOfAsync(string address, IReadOnlyList<string> folders, bool mayAsk, CancellationToken cancellationToken)
    {
        if (_pids.TryGetValue(address, out var known) && _isRunning(known) && SessionOf(known, folders) is { } remembered) return remembered;

        if (!mayAsk) return null;

        var facts = await _hc.RunAsync(["get", address, "--json"], cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(facts) || ForegroundPid(facts) is not { } pid)
        {
            _pids.TryRemove(address, out _);
            return null;
        }

        var session = SessionOf(pid, folders);

        if (session is null) _pids.TryRemove(address, out _);
        else _pids[address] = pid;

        return session;
    }

    /// <summary>The <c>foreground.pid</c> of <c>hc get</c>'s answer, or null.</summary>
    internal static int? ForegroundPid(string facts)
    {
        try
        {
            using var document = JsonDocument.Parse(facts);

            return document.RootElement.ValueKind is JsonValueKind.Object
                   && document.RootElement.TryGetProperty("foreground", out var foreground)
                   && foreground.ValueKind is JsonValueKind.Object
                   && foreground.TryGetProperty("pid", out var pid)
                   && pid.ValueKind is JsonValueKind.Number
                   && pid.TryGetInt32(out var value)
                ? value
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The <c>sessionId</c> of Claude Code's live marker for a process, or null where no
    /// folder has one. Where several do — a crashed Claude's marker left in one folder and the
    /// process id reused by a Claude in another — the most recently written speaks, the rule the
    /// Claude reader keeps for live files; the earlier folder wins a tie.</summary>
    private static string? SessionOf(int pid, IReadOnlyList<string> folders) =>
        folders
            .Select(folder => new FileInfo(Path.Combine(folder, "sessions", $"{pid}.json")))
            .Where(marker => marker.Exists)
            .OrderByDescending(marker => marker.LastWriteTimeUtc)
            .Select(marker => SessionOf(marker.FullName))
            .FirstOrDefault(id => id is not null);

    /// <summary>The <c>sessionId</c> of one live marker, or null where there is none or it
    /// cannot be read now.</summary>
    private static string? SessionOf(string path)
    {

        try
        {
            if (!File.Exists(path)) return null;

            using var stream = TranscriptTail.OpenShared(path);
            using var document = JsonDocument.Parse(stream);

            return document.RootElement.ValueKind is JsonValueKind.Object
                   && document.RootElement.TryGetProperty("sessionId", out var id)
                   && id.ValueKind is JsonValueKind.String
                   && id.GetString() is { } text
                   && !string.IsNullOrWhiteSpace(text)
                ? text
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;
}
