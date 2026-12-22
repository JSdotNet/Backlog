using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.Disk;

/// <summary>
/// Docker through its own command, <c>docker</c>: <c>system df</c> and the dangling images to read, and
/// <c>container prune</c>, <c>image prune</c> and <c>builder prune</c> to clean up, each with
/// <c>--force</c> since the app's confirmation is the one asked, and never <c>--all</c> or a volume.
/// Every call has a deadline: a Docker Desktop that does not answer leaves <c>docker</c> waiting.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
public sealed partial class DockerCli : IDockerEngine
{
    /// <summary>How long a read may take before Docker counts as not answering.</summary>
    public static readonly TimeSpan ReadDeadline = TimeSpan.FromSeconds(20);

    /// <summary>How long one clean-up step may take before it is stopped.</summary>
    public static readonly TimeSpan CleanUpDeadline = TimeSpan.FromMinutes(5);

    private const string Command = "docker";

    private readonly IDevToolProcessRunner _processes;
    private readonly TimeProvider _time;

    public DockerCli()
        : this(DevToolProcessRunner.Instance)
    {
    }

    internal DockerCli(IDevToolProcessRunner processes, TimeProvider? time = null)
    {
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The arguments of each clean-up step, as passed.</summary>
    internal static IReadOnlyList<string> ArgumentsOf(DockerCleanupTarget target) => target switch
    {
        DockerCleanupTarget.StoppedContainers => ["container", "prune", "--force"],
        DockerCleanupTarget.DanglingImages => ["image", "prune", "--force"],
        DockerCleanupTarget.BuildCache => ["builder", "prune", "--force"],
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null)
    };

    public async Task<DockerUsage> ReadAsync(CancellationToken ct = default)
    {
        var df = await RunAsync(["system", "df", "--format", "{{json .}}"], ReadDeadline, "Docker did not answer", ct).ConfigureAwait(false);
        if (df.Usage is { } failed) return failed;

        var rows = Lines(df.Output).Select(Row).OfType<DockerDataRow>().ToList();

        var dangling = await RunAsync(["image", "ls", "--filter", "dangling=true", "--format", "{{.Size}}"], ReadDeadline, "Docker did not answer", ct).ConfigureAwait(false);
        if (dangling.Usage is { } stopped) return stopped;

        var sizes = Lines(dangling.Output).Select(ParseSize).ToList();

        return new DockerUsage(DockerState.Ready, rows, sizes.Count, sizes.Sum());
    }

    public async Task<DockerCleanupStep> CleanUpAsync(DockerCleanupTarget target, CancellationToken ct = default)
    {
        var run = await RunAsync(ArgumentsOf(target), CleanUpDeadline, "Docker refused", ct).ConfigureAwait(false);

        return run.Usage is { } failed
            ? new DockerCleanupStep(target, false, failed.Problem)
            : new DockerCleanupStep(target, true);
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
        using var timer = new CancellationTokenSource(deadline, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);

        DevToolProcessResult result;
        try
        {
            result = await _processes.RunAsync(new DevToolProcessLaunch(Command, arguments, Encoding.UTF8, null), linked.Token).ConfigureAwait(false);
        }
        catch (Win32Exception)
        {
            return (string.Empty, new DockerUsage(DockerState.NotInstalled, [], Problem: "Docker is not installed on this PC."));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (string.Empty, NotResponding($"Docker did not answer within {Duration(deadline)} and was stopped. Is Docker Desktop running?"));
        }

        if (result.ExitCode != 0)
        {
            var said = Lines(result.Error).FirstOrDefault();
            return (string.Empty, NotResponding(said is null ? $"{failed}." : $"{failed}: {said}"));
        }

        return (result.Output, null);
    }

    private static DockerUsage NotResponding(string problem) => new(DockerState.NotResponding, [], Problem: problem);

    private static string Duration(TimeSpan span) => span.TotalMinutes >= 1
        ? string.Create(CultureInfo.InvariantCulture, $"{span.TotalMinutes:0} minutes")
        : string.Create(CultureInfo.InvariantCulture, $"{span.TotalSeconds:0} seconds");

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0);

    private static DockerDataRow? Row(string line)
    {
        JsonObject? row;
        try
        {
            row = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }

        if (row is null) return null;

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
}
