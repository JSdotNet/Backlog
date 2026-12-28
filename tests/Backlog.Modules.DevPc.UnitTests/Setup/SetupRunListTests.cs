using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Extensions;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Setup;
using Backlog.Modules.DevPc.ToolList;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// A saved setup run continued by an app that has no tool list open yet
/// (.devbook/domain/dev-pc-management/requirements.md#requirement-a-run-continues-after-the-restart).
/// </summary>
public sealed class SetupRunListTests : IDisposable
{
    private readonly SavedRunOnThisPc _pc = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _pc.Dispose();

    [Fact]
    public async Task A_continued_run_opens_the_list_before_its_first_script_step()
    {
        _pc.WriteList();
        var run = _pc.OpenApp().Run;

        Assert.True(await run.ResumeAsync(Ct));
        await run.Completion;

        Assert.Equal(("Done", SetupStepStatus.Done), (_pc.Step(run).Message, _pc.Step(run).Status));
    }

    [Fact]
    public async Task Without_a_list_no_step_fails_and_the_run_continues_once_the_list_can_be_read()
    {
        var run = _pc.OpenApp().Run;

        await run.ResumeAsync(Ct);
        await run.Completion;

        Assert.False(run.IsRunning);
        Assert.Equal(SetupStepStatus.Waiting, _pc.Step(run).Status);
        Assert.Equal(SetupStepStatus.Waiting, Assert.Single(_pc.Saved.Steps).Status);

        _pc.WriteList();
        await run.ResumeAsync(Ct);
        await run.Completion;

        Assert.Equal(SetupStepStatus.Done, _pc.Step(run).Status);
    }

    [Fact]
    public async Task The_kept_copy_of_the_list_is_enough_to_continue()
    {
        _pc.WriteList();
        await _pc.OpenApp().List.ReloadAsync(Ct);
        _pc.RemoveCheckout();
        var run = _pc.OpenApp().Run;

        await run.ResumeAsync(Ct);
        await run.Completion;

        Assert.Equal(SetupStepStatus.Done, _pc.Step(run).Status);
    }

    [Fact]
    public async Task A_list_whose_read_breaks_off_fails_no_step()
    {
        var run = _pc.OpenApp(_ => throw new IOException("The drive went away."));

        await run.ResumeAsync(Ct);
        await run.Completion;

        Assert.False(run.IsRunning);
        Assert.Equal(SetupStepStatus.Waiting, _pc.Step(run).Status);
    }

    [Fact]
    public async Task Two_that_need_the_list_at_once_read_it_once()
    {
        var reader = new HeldReader();
        using var service = new DevPcsToolService(_pc.Settings, reader, _ => throw new NotSupportedException());

        var both = Task.WhenAll(service.ListAsync(Ct), service.ListAsync(Ct));
        reader.Answer.SetResult(new ToolListReading(null, ToolListOrigin.None, false, null, 0, "No list."));
        await both;

        Assert.Equal(1, reader.Reads);
    }

    /// <summary>A reader that answers once the test says so.</summary>
    private sealed class HeldReader : IToolListReader
    {
        public TaskCompletionSource<ToolListReading> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Reads { get; private set; }

        public Task<ToolListReading> ReadAsync(DevPcsSettings settings, CancellationToken ct = default)
        {
            Reads++;
            return Answer.Task;
        }
    }
}

/// <summary>
/// This PC, as a temporary folder, with a setup run saved before its one script step ran. The list comes
/// from a checkout that is not there until <see cref="WriteList"/>, and the steps are simulated.
/// </summary>
internal sealed class SavedRunOnThisPc : IDisposable
{
    private const string Script = "set-folders.ps1";
    private const string ScriptText = "# folders";

    private readonly TemporaryDirectory _temp = new("devpcs-saved-run");

    public SavedRunOnThisPc()
    {
        Settings = new DevPcsSettingsStore(Folders.SettingsPath);
        Assert.True(Settings.Save(new DevPcsSettings { Source = ToolListSource.Checkout, CheckoutPath = Checkout, FirstStartDone = true }));

        var step = new SetupStepRecord("app:folders", "Worktree folders", SetupStepGroup.Installs, [], Script, "command");
        Assert.True(new SetupRunStore(Folders.SetupRunPath).Save(new SetupRunState(DateTimeOffset.UnixEpoch, [step], [], [])));

        // The person read the script when they started the run, from a list that was there then.
        WriteList();
        var scripts = new SetupScripts(() => ListPath, Folders.ScriptsReadPath);
        scripts.MarkRead([scripts.Read(Script)!]);
        RemoveCheckout();
    }

    public DevPcsSettingsStore Settings { get; }

    public SetupRunState Saved => new SetupRunStore(Folders.SetupRunPath).Load()!;

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    private string Checkout => _temp.Combine("checkout");

    private string ListPath => Path.Combine(Checkout, ".tools", "ai-tools.json");

    public void WriteList()
    {
        var scripts = Path.Combine(Checkout, ".tools", "scripts");
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(scripts, Script), ScriptText);
        File.WriteAllText(ListPath, $$"""
            { "format": 2, "applications": [ { "id": "folders", "name": "Worktree folders", "provider": "command", "script": "{{Script}}", "enabled": true } ] }
            """);
    }

    public void RemoveCheckout() => Directory.Delete(Checkout, recursive: true);

    /// <summary>The app as a new process composes it: nothing read yet.</summary>
    public (SetupRunCoordinator Run, DevPcsToolService List) OpenApp()
    {
        var composition = DevPcsComposition.Create(
            Folders,
            new HttpClient(),
            paths => DevToolService.CatalogOnly(paths.CatalogPath, TestMachine.DevPc, paths.PcConfigPath));
        var steps = new SimulatedSetupSteps(TimeProvider.System, TimeSpan.Zero);

        return (composition.SetupRun(steps, steps, steps, TimeProvider.System), composition.ToolService);
    }

    /// <summary>The same run over a list that <paramref name="openList"/> opens.</summary>
    public SetupRunCoordinator OpenApp(Func<CancellationToken, Task<ToolListReading>> openList)
    {
        var steps = new SimulatedSetupSteps(TimeProvider.System, TimeSpan.Zero);

        return new SetupRunCoordinator(
            ToolsPaneTests.FakeDevToolService.With(),
            new SetupRunStore(Folders.SetupRunPath),
            steps,
            steps,
            steps,
            new SetupScripts(() => ListPath, Folders.ScriptsReadPath),
            TimeProvider.System,
            openList);
    }

    public SetupStepRecord Step(SetupRunCoordinator run) => Assert.Single(run.Current!.Steps);

    public void Dispose() => _temp.Dispose();
}
