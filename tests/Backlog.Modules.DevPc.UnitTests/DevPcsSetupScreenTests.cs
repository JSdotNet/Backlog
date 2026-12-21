using Backlog.Modules.DevPc.Adapters;
using Backlog.Modules.DevPc.Adapters.FileSystem;
using Backlog.Modules.DevPc.Adapters.Setup;
using Backlog.Modules.DevPc.Setup;
using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The setup run's screens (.devbook/domain/dev-pc-management/features.md#setup-run) over the run the
/// harness composes, with its steps simulated: the Review groups and the winget check, and a run that
/// ends on what is done, what failed and the checklist by hand.
/// </summary>
public sealed class DevPcsSetupScreenTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-setup-screen");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_review_groups_the_steps_and_counts_what_the_app_can_do()
    {
        using var context = Context(wingetAvailable: true);
        var screen = context.Render<DevPcsSetupScreen>();

        screen.WaitForAssertion(() =>
            Assert.Equal("Dev PCs can do 3 of the 4 steps", screen.Find("[data-testid=devpcs-setup-review-heading]").TextContent.Trim()));
        Assert.Contains("Installs by itself: 2", screen.Markup, StringComparison.Ordinal);
        Assert.Contains("Needs an administrator: 1", screen.Markup, StringComparison.Ordinal);
        Assert.Contains("You do this yourself: 1", screen.Markup, StringComparison.Ordinal);
        Assert.Contains("After Windows features for WSL 2", screen.Find("[data-testid='devpcs-setup-pick-app:wsl']").TextContent, StringComparison.Ordinal);
        Assert.Empty(screen.FindAll("[data-testid=devpcs-setup-winget]"));
    }

    [Fact]
    public void Without_winget_the_review_links_to_it_and_starts_nothing()
    {
        using var context = Context(wingetAvailable: false);
        var screen = context.Render<DevPcsSetupScreen>();

        screen.WaitForElement("[data-testid=devpcs-setup-winget]");
        Assert.Equal(SetupReview.WingetDownload, screen.Find("[data-testid=devpcs-setup-winget] a").GetAttribute("href"));
        Assert.True(screen.Find("[data-testid=devpcs-setup-start]").HasAttribute("disabled"));
    }

    [Fact]
    public void A_run_with_a_failure_ends_on_what_is_done_what_failed_and_the_checklist()
    {
        using var context = Context(wingetAvailable: true, failing: ["features"]);
        var screen = context.Render<DevPcsSetupScreen>();
        screen.WaitForElement("[data-testid=devpcs-setup-start]").Click();

        screen.WaitForElement("[data-testid=devpcs-setup-done-heading]", TimeSpan.FromSeconds(10));

        Assert.Equal("One thing is left for you", screen.Find("[data-testid=devpcs-setup-done-heading]").TextContent.Trim());
        Assert.Contains("Waits for Windows features for WSL 2, which failed.", screen.Find("[data-testid=devpcs-setup-held]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(screen.Find("[data-testid='devpcs-setup-retry-app:features']"));
        Assert.Contains("Git", screen.Find("[data-testid=devpcs-setup-done-list]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(screen.Find("[data-testid='devpcs-setup-hand-app:dev-drive']"));
    }

    private BunitContext Context(bool wingetAvailable, IReadOnlyList<string>? failing = null)
    {
        var tools = ToolsPaneTests.FakeDevToolService.With(
            Row("Git.Git", "Git"),
            Row("features", "Windows features for WSL 2", admin: true),
            Row("wsl", "Windows Subsystem for Linux", needs: ["features"]),
            Row("dev-drive", "Create the Dev Drive") with { ConfirmedByHand = true, Installable = false });

        var simulated = new SimulatedSetupSteps(TimeProvider.System, TimeSpan.Zero, failing, wingetAvailable);
        var run = new SetupRunCoordinator(tools, new SetupRunStore(_temp.Combine("setup-run.json")), simulated, simulated, simulated, TimeProvider.System);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<ISetupRun>(run);
        return context;
    }

    private static DevToolInfo Row(string id, string name, bool admin = false, IReadOnlyList<string>? needs = null) =>
        new($"app:{id}", DevToolKind.Application, name, "winget", ConfiguredEnabled: true, Installed: false, "not installed", "1.0", "Not installed")
        {
            Hosts = DevToolHosts.None,
            Setup = new DevToolSetupStep(needs ?? [], admin, NeedsRestart: false, null, null, null)
        };
}
