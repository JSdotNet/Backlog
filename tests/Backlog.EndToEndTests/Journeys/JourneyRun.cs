using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// One walk of a journey: each part's outcome, the step a failed part stopped on,
/// one screenshot per <c>shot:</c> label and a failure screenshot per failed part —
/// then <c>tools/devbook/journey-run.mjs</c>, which writes them as the journey's
/// <c>run.json</c> beside its scenarios file through devbook's <c>writeRun</c>
/// (<c>.agents/skills/journey-run.md</c>).
///
/// <para>A part that fails is recorded and the walk goes on to the next, so one run
/// says which parts hold; <see cref="FinishAsync"/> then fails the test naming every
/// failed part. A part never reached is <c>not-run</c>.</para>
/// </summary>
internal sealed class JourneyRun
{
    private readonly JourneyAttribute _journey;
    private IPage _page;
    private readonly JsonObject _parts = [];
    private readonly JsonObject _captured = [];
    private readonly JsonObject _failures = [];
    private readonly List<string> _failed = [];
    private readonly DateTimeOffset _ranAt = DateTimeOffset.UtcNow;
    private string? _part;
    private int _step;

    private JourneyRun(JourneyAttribute journey, IPage page, string folder)
    {
        _journey = journey;
        _page = page;
        Folder = folder;
    }

    /// <summary>Where this walk's screenshots and <c>result.json</c> go, under the
    /// e2e evidence folder; <c>journey-run.mjs</c> copies the pictures into the run.</summary>
    public string Folder { get; }

    /// <summary>The journey's anchor, its run folder's name.</summary>
    public string Anchor => _journey.Address[(_journey.Address.IndexOf('#', StringComparison.Ordinal) + 1)..];

    /// <summary>Points the shots, and the failure shots, at another page from here on:
    /// a journey that walks two devices shoots the one the part ends on.</summary>
    public void Watch(IPage page) => _page = page;

    public static JourneyRun Start<TSpec>(IPage page)
    {
        var journey = typeof(TSpec).GetCustomAttribute<JourneyAttribute>()
                      ?? throw new InvalidOperationException($"{typeof(TSpec).Name} carries no [Journey] attribute.");
        var root = Environment.GetEnvironmentVariable("BACKLOG_E2E_EVIDENCE") is { Length: > 0 } configured
            ? configured
            : Path.Combine(RepositoryRoot.Root.FullName, ".qa-workspace", "e2e");
        var anchor = journey.Address[(journey.Address.IndexOf('#', StringComparison.Ordinal) + 1)..];
        var folder = Path.Combine(root, "journeys", anchor, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        return new JourneyRun(journey, page, folder);
    }

    /// <summary>Walks one part, titled by its anchor in the scenarios file. Its
    /// steps are numbered from 1 by <see cref="StepAsync"/>.</summary>
    public async Task PartAsync(string anchor, Func<Task> walk)
    {
        _part = anchor;
        _step = 0;
        var clock = Stopwatch.StartNew();
        try
        {
            await walk();
            _parts[anchor] = new JsonObject { ["outcome"] = "passed", ["durationMs"] = clock.ElapsedMilliseconds };
            TestContext.Current.SendDiagnosticMessage($"part {anchor}: passed");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _failed.Add(anchor);
            _parts[anchor] = new JsonObject
            {
                ["outcome"] = "failed",
                ["durationMs"] = clock.ElapsedMilliseconds,
                ["failure"] = new JsonObject { ["step"] = _step == 0 ? null : _step, ["message"] = exception.Message }
            };
            TestContext.Current.SendDiagnosticMessage($"part {anchor}: failed on step {_step}: {exception.Message}");
            var shot = Path.Combine(Folder, $"fail.{anchor}.png");
            try
            {
                await _page.ScreenshotAsync(new PageScreenshotOptions { Path = shot, FullPage = false });
                _failures[anchor] = shot;
            }
            catch (PlaywrightException screenshot)
            {
                TestContext.Current.SendDiagnosticMessage($"no failure screenshot for {anchor}: {screenshot.Message}");
            }
        }
        finally
        {
            _part = null;
        }
    }

    /// <summary>One journey step, counted so a failure names the step it stopped on.</summary>
    public async Task StepAsync(string step, Func<Task> act)
    {
        _step++;
        TestContext.Current.SendDiagnosticMessage($"  {_part} step {_step}: {step}");
        await act();
    }

    /// <summary>The screenshot a <c>shot:</c> label takes: the viewport, never the
    /// full page (<see cref="Evidence"/> says why). It shows <paramref name="page"/>, or the
    /// journey's own page when none is named.</summary>
#pragma warning disable VSTHRD200 // devbook's check reads the label from a Shot("…") call.
    public async Task Shot(string label, IPage? page = null)
#pragma warning restore VSTHRD200
    {
        var path = Path.Combine(Folder, $"{label}.png");
        await (page ?? _page).ScreenshotAsync(new PageScreenshotOptions { Path = path, FullPage = false });
        _captured[label] = path;
        TestContext.Current.SendDiagnosticMessage($"shot {label}: {path}");
    }

    /// <summary>Writes <c>result.json</c>, has <c>journey-run.mjs</c> turn it into
    /// the journey's run, and fails the test when a part failed.</summary>
    public async Task FinishAsync(CancellationToken cancellationToken)
    {
        var result = new JsonObject
        {
            ["journey"] = _journey.Address,
            ["signature"] = _journey.Signature,
            ["ranAt"] = _ranAt.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
            ["parts"] = _parts.DeepClone(),
            ["captured"] = _captured.DeepClone(),
            ["failures"] = _failures.DeepClone()
        };
        var file = Path.Combine(Folder, "result.json");
        await File.WriteAllTextAsync(file, result.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

        var (exit, output) = await RunAsync("node", [Path.Combine("tools", "devbook", "journey-run.mjs"), file], cancellationToken);
        TestContext.Current.SendDiagnosticMessage($"journey-run.mjs: {output}");
        Assert.True(exit == 0, $"journey-run.mjs failed (exit {exit}): {output}");

        Assert.True(_failed.Count == 0, $"{_journey.Address}: {string.Join(", ", _failed)} failed; see {Folder}.");
    }

    /// <summary>Runs a command in the repository root and answers its exit code and
    /// its output, both streams.</summary>
    public static async Task<(int Exit, string Output)> RunAsync(string command, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(command)
        {
            WorkingDirectory = RepositoryRoot.Root.FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{command} did not start.");
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return (process.ExitCode, ((await stdout) + (await stderr)).Trim());
    }
}
