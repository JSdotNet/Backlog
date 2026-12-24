using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.Disk;

namespace Backlog.Modules.DevPc.Cli.Disk;

/// <summary>
/// Docker through its own command, <c>docker</c>: the stopped containers, the dangling images and
/// <c>system df</c> to read; <c>image prune</c> and <c>builder prune</c> to clean up, each with <c>--force</c>
/// since the app's confirmation is the one asked, and never <c>--all</c>; and <c>container rm</c> by id, never
/// with <c>--force</c>, so Docker itself refuses one that runs. Every call has a deadline: a Docker Desktop
/// that does not answer leaves <c>docker</c> waiting.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed partial class DockerCli : IDockerEngine
{
    /// <summary>How long a read may take before Docker counts as not answering.</summary>
    public static readonly TimeSpan ReadDeadline = TimeSpan.FromSeconds(20);

    /// <summary>How long Docker may take to add up sizes, once it answered: with hundreds of containers that takes long.</summary>
    public static readonly TimeSpan SizeDeadline = TimeSpan.FromSeconds(60);

    /// <summary>How long one clean-up step may take before it is stopped.</summary>
    public static readonly TimeSpan CleanUpDeadline = TimeSpan.FromMinutes(5);

    /// <summary>How many containers one command removes, so each has the whole <see cref="CleanUpDeadline"/> for few.</summary>
    internal const int RemovalBatch = 25;

    /// <summary>How many containers one command inspects: their full ids stay well inside a command line.</summary>
    internal const int InspectBatch = 100;

    private const string Command = "docker";

    private const string NoAnswer = "Docker did not answer";

    private const string InspectFormat =
        """{"Id":{{json .Id}},"Name":{{json .Name}},"State":{{json .State}},"Labels":{{json .Config.Labels}},"Networks":{{json .NetworkSettings.Networks}},"Mounts":{{json .Mounts}}}""";

    /// <summary>The states in which a container is stopped; a paused or restarting one is not.</summary>
    private static readonly string[] StoppedStates = ["exited", "created", "dead"];

    /// <summary><c>docker ps</c> narrowed to the stopped containers.</summary>
    private static readonly string[] ListStopped = ["ps", "--all", "--no-trunc", .. StoppedStates.SelectMany(state => new[] { "--filter", $"status={state}" })];

    private readonly IDevToolProcessRunner _processes;
    private readonly TimeProvider _time;
    private readonly Func<string, string?> _repositoryOf;

    public DockerCli()
        : this(DevToolProcessRunner.Instance)
    {
    }

    /// <param name="processes">What starts <c>docker</c>.</param>
    /// <param name="time">The clock the deadlines run on.</param>
    /// <param name="repositoryOf">The main folder of the repository a path is in; null when it is in none.</param>
    internal DockerCli(IDevToolProcessRunner processes, TimeProvider? time = null, Func<string, string?>? repositoryOf = null)
    {
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _time = time ?? TimeProvider.System;
        _repositoryOf = repositoryOf ?? GitFolder.RepositoryOf;
    }

    /// <summary>The arguments of each clean-up step, as passed.</summary>
    internal static IReadOnlyList<string> ArgumentsOf(DockerCleanupTarget target) => target switch
    {
        DockerCleanupTarget.DanglingImages => ["image", "prune", "--force"],
        DockerCleanupTarget.BuildCache => ["builder", "prune", "--force"],
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null)
    };

    /// <summary>Reads what Docker answers at once first, so one that is missing or silent is told soon, and the
    /// sizes after; without those the stopped containers can still be cleaned up.</summary>
    public async Task<DockerUsage> ReadAsync(CancellationToken ct = default)
    {
        var listed = await RunAsync([.. ListStopped, "--format", "{{.ID}}"], ReadDeadline, NoAnswer, ct).ConfigureAwait(false);
        if (listed.Usage is { } failed) return failed;

        var inspected = new List<InspectedContainer>();
        foreach (var ids in Lines(listed.Output).Chunk(InspectBatch))
        {
            var (batch, silent) = await InspectAsync(ids, ct).ConfigureAwait(false);
            if (silent is not null) return silent;
            inspected.AddRange(batch.Where(container => container.IsStopped));
        }

        var dangling = await RunAsync(["image", "ls", "--filter", "dangling=true", "--format", "{{.Size}}"], ReadDeadline, NoAnswer, ct).ConfigureAwait(false);
        if (dangling.Usage is { } stopped) return stopped;

        var totals = RunAsync(["system", "df", "--format", "{{json .}}"], SizeDeadline, "Docker could not add up its sizes", ct);
        var written = inspected.Count == 0
            ? Task.FromResult<(string Output, DockerUsage? Usage)>((string.Empty, null))
            : RunAsync([.. ListStopped, "--size", "--format", "{{.ID}} {{.Size}}"], SizeDeadline, "Docker could not add up its sizes", ct);
        await Task.WhenAll(totals, written).ConfigureAwait(false);

        var df = await totals.ConfigureAwait(false);
        var sizes = Lines(dangling.Output).Select(ParseSize).ToList();

        return new DockerUsage(DockerState.Ready, [.. Lines(df.Output).Select(Row).OfType<DockerDataRow>()], sizes.Count, sizes.Sum(), SizeProblem: df.Usage?.Problem)
        {
            StoppedContainers = Traced(inspected, SizesById((await written.ConfigureAwait(false)).Output))
        };
    }

    public async Task<DockerCleanupStep> CleanUpAsync(DockerCleanupTarget target, CancellationToken ct = default)
    {
        var run = await RunAsync(ArgumentsOf(target), CleanUpDeadline, "Docker refused", ct).ConfigureAwait(false);

        return run.Usage is { } failed
            ? new DockerCleanupStep(target, false, failed.Problem)
            : new DockerCleanupStep(target, true);
    }

    public async Task<ContainerConditions> ConditionsAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(containerIds);

        var conditions = new List<ContainerCondition>();
        foreach (var ids in containerIds.Chunk(InspectBatch))
        {
            var (batch, silent) = await InspectAsync(ids, ct).ConfigureAwait(false);
            if (silent is not null) return new ContainerConditions([], silent.Problem);
            conditions.AddRange(batch.Select(container => new ContainerCondition(container.Evidence.Id, container.IsStopped, container.StoppedAt)));
        }

        return new ContainerConditions(conditions);
    }

    public async Task<DockerRemoval> RemoveAsync(IReadOnlyCollection<string> containerIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(containerIds);

        var removed = 0;
        string? problem = null;
        foreach (var ids in containerIds.Chunk(RemovalBatch))
        {
            var (result, failed) = await StartAsync(["container", "rm", "--volumes", .. ids], CleanUpDeadline, ct).ConfigureAwait(false);

            // A Docker that is gone or hangs would only do so again.
            if (result is null) return new DockerRemoval(removed, failed?.Problem);

            removed += Lines(result.Output).Count(ids.Contains);
            if (result.ExitCode != 0) problem ??= Refusal(result, "Docker refused");
        }

        return new DockerRemoval(removed, problem);
    }

    /// <summary>What <c>docker inspect</c> says of the containers with <paramref name="ids"/>. One removed since they were
    /// listed makes it fail, but it still prints the others.</summary>
    private async Task<(IReadOnlyList<InspectedContainer> Containers, DockerUsage? Usage)> InspectAsync(string[] ids, CancellationToken ct)
    {
        var (result, failed) = await StartAsync(["container", "inspect", "--format", InspectFormat, .. ids], ReadDeadline, ct).ConfigureAwait(false);
        if (result is null) return ([], failed);

        if (result.ExitCode != 0 && Lines(result.Error).Any(line => !line.Contains("No such container", StringComparison.OrdinalIgnoreCase)))
        {
            return ([], NotResponding(Refusal(result, NoAnswer)));
        }

        return ([.. Lines(result.Output).Select(Inspected).OfType<InspectedContainer>()], null);
    }

    private List<StoppedContainer> Traced(List<InspectedContainer> inspected, Dictionary<string, long> sizes)
    {
        var origins = ContainerOrigins.Trace([.. inspected.Select(container => container.Evidence)], _repositoryOf);

        return
        [
            .. inspected.Select(container => new StoppedContainer(
                container.Evidence.Id,
                container.Name,
                origins[container.Evidence.Id],
                container.StoppedAt,
                sizes.TryGetValue(container.Evidence.Id, out var size) ? size : null,
                container.AnonymousVolumes))
        ];
    }

    /// <summary>The size each line "id 111kB (virtual 323MB)" gives.</summary>
    private static Dictionary<string, long> SizesById(string output)
    {
        var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var line in Lines(output))
        {
            if (line.Split(' ', 2) is [var id, var size]) sizes[id] = ParseSize(size);
        }

        return sizes;
    }

    /// <summary>A size as Docker writes it, in decimal units: "1.2GB", "512kB", "0B"; anything after the
    /// unit, such as Reclaimable's "(45%)", is ignored, and a size it cannot read is 0.</summary>
    internal static long ParseSize(string? text)
    {
        if (text is null || SizePattern().Match(text) is not { Success: true } match) return 0;

        var factor = match.Groups["unit"].Value.ToUpperInvariant() switch
        {
            "KB" => 1e3,
            "MB" => 1e6,
            "GB" => 1e9,
            "TB" => 1e12,
            "PB" => 1e15,
            _ => 1d
        };

        return double.TryParse(match.Groups["number"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? (long)Math.Round(number * factor)
            : 0;
    }

    /// <summary>Runs <c>docker</c> with <paramref name="arguments"/>; <c>Usage</c> is set when Docker is missing, did not answer
    /// or exited with an error, which <paramref name="failed"/> opens the problem of.</summary>
    private async Task<(string Output, DockerUsage? Usage)> RunAsync(IReadOnlyList<string> arguments, TimeSpan deadline, string failed, CancellationToken ct)
    {
        var (result, usage) = await StartAsync(arguments, deadline, ct).ConfigureAwait(false);
        if (result is null) return (string.Empty, usage);

        return result.ExitCode == 0 ? (result.Output, null) : (string.Empty, NotResponding(Refusal(result, failed)));
    }

    /// <summary>Runs <c>docker</c>, whatever its exit code; <c>Result</c> is null, and <c>Usage</c> says why, when Docker is
    /// missing or did not answer within <paramref name="deadline"/>.</summary>
    private async Task<(DevToolProcessResult? Result, DockerUsage? Usage)> StartAsync(IReadOnlyList<string> arguments, TimeSpan deadline, CancellationToken ct)
    {
        using var timer = new CancellationTokenSource(deadline, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);

        try
        {
            return (await _processes.RunAsync(new DevToolProcessLaunch(Command, arguments, Encoding.UTF8, null), linked.Token).ConfigureAwait(false), null);
        }
        catch (Win32Exception)
        {
            return (null, new DockerUsage(DockerState.NotInstalled, [], Problem: "Docker is not installed on this PC."));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, NotResponding($"Docker did not answer within {Duration(deadline)} and was stopped. Is Docker Desktop running?"));
        }
    }

    /// <summary><paramref name="failed"/>, with the first line Docker gave as its reason.</summary>
    private static string Refusal(DevToolProcessResult result, string failed) =>
        Lines(result.Error).FirstOrDefault() is { } said ? $"{failed}: {said}" : $"{failed}.";

    private static DockerUsage NotResponding(string problem) => new(DockerState.NotResponding, [], Problem: problem);

    private static string Duration(TimeSpan span) => span.TotalMinutes >= 2
        ? string.Create(CultureInfo.InvariantCulture, $"{span.TotalMinutes:0} minutes")
        : string.Create(CultureInfo.InvariantCulture, $"{span.TotalSeconds:0} seconds");

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0);

    private static JsonObject? Parse(string line)
    {
        try
        {
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One line of <see cref="InspectFormat"/>; null when it cannot be read.</summary>
    private static InspectedContainer? Inspected(string line)
    {
        if (Parse(line) is not { } container
            || Text(container, "Id") is not { Length: > 0 } id
            || container["State"] is not JsonObject state) return null;

        var mounts = (container["Mounts"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];

        return new InspectedContainer(
            new ContainerEvidence(
                id,
                (container["Labels"] as JsonObject)?.ToDictionary(label => label.Key, label => label.Value?.ToString() ?? string.Empty, StringComparer.Ordinal) ?? [],
                [.. (container["Networks"] as JsonObject)?.Select(network => network.Key) ?? []],
                [.. mounts.Where(mount => Text(mount, "Type") == "bind").Select(mount => Text(mount, "Source")).OfType<string>()]),
            Text(container, "Name")?.TrimStart('/') ?? id,
            StoppedStates.Contains(Text(state, "Status")),
            StoppedAt(Text(state, "FinishedAt")),
            mounts.Count(mount => Text(mount, "Type") == "volume" && AnonymousVolume().IsMatch(Text(mount, "Name") ?? string.Empty)));
    }

    /// <summary>When a container stopped; null for the year 1 Docker gives one that never ran.</summary>
    private static DateTimeOffset? StoppedAt(string? finished) =>
        DateTimeOffset.TryParse(finished, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) && at.Year > 1 ? at : null;

    private static DockerDataRow? Row(string line)
    {
        if (Parse(line) is not { } row) return null;

        DockerDataKind? kind = Text(row, "Type") switch
        {
            "Images" => DockerDataKind.Images,
            "Containers" => DockerDataKind.Containers,
            "Local Volumes" => DockerDataKind.Volumes,
            "Build Cache" => DockerDataKind.BuildCache,
            _ => null
        };

        return kind is { } known
            ? new DockerDataRow(known, Count(row, "TotalCount"), Count(row, "Active"), ParseSize(Text(row, "Size")), ParseSize(Text(row, "Reclaimable")))
            : null;
    }

    private static int Count(JsonObject row, string name) =>
        int.TryParse(Text(row, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : 0;

    private static string? Text(JsonObject row, string name) => row[name] switch
    {
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        JsonValue value when value.TryGetValue<long>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        _ => null
    };

    [GeneratedRegex(@"^\s*(?<number>\d+(?:\.\d+)?)\s*(?<unit>[kKMGTP]?B)\b")]
    private static partial Regex SizePattern();

    /// <summary>The name Docker makes up for a volume nobody named.</summary>
    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex AnonymousVolume();

    private sealed record InspectedContainer(ContainerEvidence Evidence, string Name, bool IsStopped, DateTimeOffset? StoppedAt, int AnonymousVolumes);
}
