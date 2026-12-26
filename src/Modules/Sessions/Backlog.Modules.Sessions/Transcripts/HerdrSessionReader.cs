using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.Transcripts;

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
/// The Claude Code sessions herdr runs on this machine, keyed by transcript id, and what herdr
/// says each is doing. A terminal whose status word names no <see cref="HerdrAgentState"/> is
/// left out. A machine without herdr answers no agents and no error; output that is not herdr's
/// JSON throws, for the source to name the reader unreadable. The process id is remembered per
/// terminal while its marker stands, so a steady reading costs one <c>hc ls</c>.
/// </summary>
/// <remarks>Adapter: .devbook/architecture/05-building-block-view.md#sessions-adapters</remarks>
internal sealed class HerdrSessionReader
{
    private const string ClaudeCode = "claude-code";

    /// <summary>How many processes deep under a terminal's foreground Claude is looked for: a
    /// launcher script and a shell or two between.</summary>
    private const int LauncherDepth = 4;

    /// <summary>How long one reading may spend asking <c>hc get</c>.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    private readonly IHcCommand _hc;
    private readonly string _claudeHome;
    private readonly Func<int, long?> _startOf;
    private readonly Func<IProcessTree> _processes;

    /// <summary>The Claude process found for each terminal, by address.</summary>
    private readonly ConcurrentDictionary<string, int> _pids = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="hc">How <c>hc</c> is asked.</param>
    /// <param name="claudeHome">Claude Code's folder, <c>~/.claude</c>, whose
    /// <c>sessions</c> folder holds a live marker per running process.</param>
    /// <param name="startOf">When a process started, as a Windows file time, or null where it no
    /// longer runs. A test's seam; a host leaves it to the process table.</param>
    /// <param name="processes">Takes this machine's process tree, at most once per reading. A test's seam.</param>
    internal HerdrSessionReader(IHcCommand hc, string claudeHome, Func<int, long?>? startOf = null, Func<IProcessTree>? processes = null)
    {
        _processes = processes ?? ProcessTree.Take;
        _hc = hc;
        _claudeHome = claudeHome;
        _startOf = startOf ?? ProcessTree.StartOf;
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
        var processes = new Lazy<IProcessTree>(_processes);

        foreach (var (address, state) in terminals)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // One budget for the whole reading, so a slow hc costs one deadline and not one
            // per terminal; a terminal left unasked is asked on the next reading.
            var transcriptId = await TranscriptOfAsync(address, claudeFolders, processes, mayAsk: asking.Elapsed < Budget, cancellationToken).ConfigureAwait(false);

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

    /// <summary>The Claude session in the terminal's foreground, or under it where a launcher
    /// started Claude; null where it cannot be told: <c>hc get</c> refused, the foreground names
    /// no process, or no such Claude has a live marker.</summary>
    private async Task<string?> TranscriptOfAsync(string address, IReadOnlyList<string> folders, Lazy<IProcessTree> processes, bool mayAsk, CancellationToken cancellationToken)
    {
        if (_pids.TryGetValue(address, out var known) && SessionOf(known, folders) is { } remembered) return remembered;

        if (!mayAsk) return null;

        var facts = await _hc.RunAsync(["get", address, "--json"], cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(facts)
            || Foreground(facts) is not { } foreground
            || ClaudeAtOrUnder(foreground, folders, processes) is not { } claude)
        {
            _pids.TryRemove(address, out _);
            return null;
        }

        _pids[address] = claude.Pid;

        return claude.Session;
    }

    /// <summary>
    /// The process with a live marker nearest to <paramref name="foreground"/>, itself first, and
    /// its session. The search ends at the first Claude, marker or not: one that has none yet is
    /// still the terminal's, and any other marked Claude is another session.
    /// </summary>
    private (int Pid, string Session)? ClaudeAtOrUnder(RunningProcess foreground, IReadOnlyList<string> folders, Lazy<IProcessTree> processes)
    {
        List<RunningProcess> level = [foreground];

        for (var depth = 0; depth <= LauncherDepth && level.Count > 0; depth++)
        {
            (int, string)? found = null;

            foreach (var process in level)
            {
                if (SessionOf(process.Id, folders) is { } session) found ??= (process.Id, session);
                else if (IsClaude(process)) return null;
            }

            if (found is not null || depth == LauncherDepth) return found;

            level = [.. level.SelectMany(process => processes.Value.ChildrenOf(process.Id))];
        }

        return null;
    }

    private static bool IsClaude(RunningProcess process) =>
        string.Equals(Path.GetFileNameWithoutExtension(process.Name), "claude", StringComparison.OrdinalIgnoreCase);

    /// <summary>The <c>foreground</c> process of <c>hc get</c>'s answer, or null. A process it
    /// gives no name reads with an empty one.</summary>
    internal static RunningProcess? Foreground(string facts)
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
                ? new RunningProcess(value, Text(foreground, "name") ?? "")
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
    private string? SessionOf(int pid, IReadOnlyList<string> folders)
    {
        var started = new Lazy<long?>(() => _startOf(pid));

        return folders
            .Select(folder => new FileInfo(Path.Combine(folder, "sessions", $"{pid}.json")))
            .Where(marker => marker.Exists)
            .OrderByDescending(marker => marker.LastWriteTimeUtc)
            .Select(marker => SessionOf(marker, started))
            .FirstOrDefault(id => id is not null);
    }

    /// <summary>The <c>sessionId</c> of one live marker, or null where there is none, it cannot be
    /// read now, or an earlier process with the same id left it.</summary>
    private static string? SessionOf(FileInfo marker, Lazy<long?> started)
    {
        try
        {
            using var stream = TranscriptTail.OpenShared(marker.FullName);
            using var document = JsonDocument.Parse(stream);

            return document.RootElement.ValueKind is JsonValueKind.Object
                   && document.RootElement.TryGetProperty("sessionId", out var id)
                   && id.ValueKind is JsonValueKind.String
                   && id.GetString() is { } text
                   && !string.IsNullOrWhiteSpace(text)
                   && started.Value is { } start
                   && IsOfProcess(document.RootElement, marker, start)
                ? text
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether the process started at <paramref name="start"/> wrote the marker: Claude
    /// Code records its own start as <c>procStart</c>. One without it was written after its
    /// process started.</summary>
    private static bool IsOfProcess(JsonElement marker, FileInfo file, long start) =>
        long.TryParse(Text(marker, "procStart"), CultureInfo.InvariantCulture, out var recorded)
            ? recorded == start
            : file.LastWriteTimeUtc.ToFileTimeUtc() >= start;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;
}
