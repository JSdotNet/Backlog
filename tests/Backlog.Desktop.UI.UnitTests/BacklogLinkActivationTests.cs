using System.Diagnostics.CodeAnalysis;

using Backlog.Desktop.UI.Shell;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What activating a <c>backlog://</c> link does in the desktop app (local ADR 0098
/// §7): a window on the surface it names once the app has started, and nothing but a
/// warning for a link that names no surface on offer, <c>proposals</c> included.
/// </summary>
public sealed class BacklogLinkActivationTests
{
    private sealed class Component;

    private readonly RecordingShellWindows _windows = new();
    private readonly RecordingLogger<BacklogLinkActivation> _logger = new();

    private BacklogLinkActivation Activation(params string[] offered) =>
        new(_windows, new Catalog(offered), _logger);

    [Fact]
    public void A_link_activated_after_start_opens_a_window_on_its_surface_with_its_query()
    {
        var activation = Activation("tasks");
        activation.Started();

        activation.Activate("backlog://window/tasks?plan=shell-pop-out-windows&entry=6742b6bf");

        var opened = Assert.Single(_windows.Opened);
        Assert.Equal("tasks", opened.SurfaceId);
        Assert.Equal("shell-pop-out-windows", opened.Query["plan"]);
        Assert.Equal("6742b6bf", opened.Query["entry"]);
        Assert.Empty(_logger.Warnings);
    }

    [Fact]
    public void An_older_brain_link_opens_the_brain_on_its_note()
    {
        var activation = new BacklogLinkActivation(_windows, DevbookAndBrainCatalog.With(factoryOn: false), _logger);
        activation.Started();

        activation.Activate("backlog://window/devbook?chapter=work%2Fplan.md&scope=brain");

        var opened = Assert.Single(_windows.Opened);
        Assert.Equal("brain", opened.SurfaceId);
        Assert.Equal(new Dictionary<string, string> { ["chapter"] = "work/plan.md" }, opened.Query);
        Assert.Empty(_logger.Warnings);
    }

    [Fact]
    public void A_link_brings_a_hidden_main_window_back_before_it_opens_its_window()
    {
        // A link redirected to an app whose main window is hidden to the tray
        // re-shows it, as a plain second launch does (local ADR 0098 §8); the pop-out
        // opens after it, so it is the window in front.
        var activation = Activation("goals");
        activation.Started();

        activation.Activate("backlog://window/goals");

        Assert.Equal(["main", "goals"], _windows.Calls);
    }

    [Fact]
    public void A_waiting_link_brings_the_main_window_back_once_the_app_has_started()
    {
        var activation = Activation("goals");
        activation.Activate("backlog://window/goals");
        Assert.Empty(_windows.Calls);

        activation.Started();

        Assert.Equal(["main", "goals"], _windows.Calls);
    }

    [Fact]
    public void The_open_link_brings_the_main_window_forward_and_opens_no_other()
    {
        var activation = Activation("goals");
        activation.Started();

        activation.Activate("backlog://open");

        Assert.Equal(["main"], _windows.Calls);
        Assert.Empty(_logger.Warnings);
    }

    [Fact]
    public void The_open_link_waits_until_the_app_has_started()
    {
        var activation = Activation("goals");
        activation.Activate("backlog://open/");
        Assert.Empty(_windows.Calls);

        activation.Started();

        Assert.Equal(["main"], _windows.Calls);
    }

    [Theory]
    [InlineData("backlog://window/no-such-surface")]
    [InlineData("https://example.com/")]
    public void A_link_that_opens_nothing_leaves_the_main_window_where_it_is(string link)
    {
        var activation = Activation("goals");
        activation.Started();

        activation.Activate(link);

        Assert.Empty(_windows.Calls);
    }

    [Fact]
    public void A_link_activated_before_start_waits_and_opens_once_the_app_has_started()
    {
        var activation = Activation("devbook", "roadmap");

        activation.Activate("backlog://window/devbook?chapter=a.md");
        activation.Activate("backlog://window/roadmap");
        Assert.Empty(_windows.Opened);

        activation.Started();

        Assert.Equal(["devbook", "roadmap"], _windows.Opened.Select(opened => opened.SurfaceId));
    }

    [Fact]
    public void Starting_twice_opens_a_waiting_link_once()
    {
        var activation = Activation("tasks");
        activation.Activate("backlog://window/tasks");

        activation.Started();
        activation.Started();

        Assert.Single(_windows.Opened);
    }

    [Fact]
    public void Every_activation_opens_another_window()
    {
        var activation = Activation("tasks");
        activation.Started();

        activation.Activate("backlog://window/tasks?plan=a");
        activation.Activate("backlog://window/tasks?plan=a");

        Assert.Equal(2, _windows.Opened.Count);
    }

    [Theory]
    [InlineData("backlog://window/no-such-surface")]
    [InlineData("backlog://window/proposals")]
    [InlineData("backlog://window/Tasks")]
    public void A_surface_the_catalog_does_not_offer_opens_nothing_and_logs_a_warning(string link)
    {
        var activation = Activation("tasks");
        activation.Started();

        activation.Activate(link);

        Assert.Empty(_windows.Opened);
        var warning = Assert.Single(_logger.Warnings);
        Assert.Contains(SurfaceLink.Parse(link)!.SurfaceId, warning, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("backlog://devbook/JSdotNet-Backlog/a.md")]
    [InlineData("https://example.com/")]
    [InlineData("")]
    public void Text_that_is_no_window_link_opens_nothing_and_logs_a_warning(string link)
    {
        var activation = Activation("tasks");
        activation.Started();

        activation.Activate(link);

        Assert.Empty(_windows.Opened);
        Assert.Single(_logger.Warnings);
    }

    [Fact]
    public void A_waiting_link_whose_surface_is_not_offered_warns_at_start_and_the_rest_still_open()
    {
        var activation = Activation("tasks");
        activation.Activate("backlog://window/proposals");
        activation.Activate("backlog://window/tasks");

        activation.Started();

        Assert.Equal("tasks", Assert.Single(_windows.Opened).SurfaceId);
        Assert.Single(_logger.Warnings);
    }

    /// <summary>local ADR 0098 §4</summary>
    [Fact]
    public void An_older_factory_link_opens_the_devbook_tab()
    {
        var activation = new BacklogLinkActivation(_windows, DevbookAndBrainCatalog.With(factoryOn: true), _logger);
        activation.Started();

        activation.Activate("backlog://window/factory?scope=JSdotNet%2FBacklog");

        var opened = Assert.Single(_windows.Opened);
        Assert.Equal("devbook", opened.SurfaceId);
        Assert.Equal(new Dictionary<string, string> { ["scope"] = "JSdotNet/Backlog", ["tab"] = "factory" }, opened.Query);
        Assert.Empty(_logger.Warnings);
    }

    [Fact]
    public void An_older_factory_link_opens_nothing_and_warns_while_its_flag_is_off()
    {
        var activation = new BacklogLinkActivation(_windows, DevbookAndBrainCatalog.With(factoryOn: false), _logger);
        activation.Started();

        activation.Activate("backlog://window/factory");

        Assert.Empty(_windows.Calls);
        Assert.Contains("'factory'", Assert.Single(_logger.Warnings), StringComparison.Ordinal);
    }

    private sealed class Catalog(string[] offered) : ISurfaceCatalog
    {
        public IReadOnlyList<ShellSurface> Surfaces =>
            [.. offered.Select((id, index) => new ShellSurface(id, id, ShellSurfaceGroup.View, index, typeof(Component)))];

        public bool TryGet(string surfaceId, [NotNullWhen(true)] out ShellSurface? surface)
        {
            surface = Surfaces.FirstOrDefault(candidate => string.Equals(candidate.Id, surfaceId, StringComparison.Ordinal));
            return surface is not null;
        }
    }
}
