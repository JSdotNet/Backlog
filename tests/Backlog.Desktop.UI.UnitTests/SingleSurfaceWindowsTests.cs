namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Which open window shows a surface that has one (local ADR 0098 §6), and how a request
/// reaches the page in it.
/// </summary>
public sealed class SingleSurfaceWindowsTests
{
    private readonly SingleSurfaceWindows _windows = new();
    private readonly List<string?> _shown = [];

    [Fact]
    public void A_window_is_found_by_the_surface_it_shows()
    {
        Assert.Null(_windows.KeyOf("brain"));

        _windows.Showing("devbook-window", "devbook");
        _windows.Showing("brain-window", "brain");

        Assert.Equal("brain-window", _windows.KeyOf("brain"));
    }

    [Fact]
    public void A_window_that_turned_into_another_surface_is_no_longer_the_brains()
    {
        _windows.Showing("window", "brain");

        _windows.Showing("window", "tasks");

        Assert.Null(_windows.KeyOf("brain"));
    }

    /// <summary>Scenario: The Brain window opens, and The Brain window closes — the change behind the
    /// tooltip. What the surface is found by is current when the change is announced.</summary>
    [Fact]
    public void A_window_that_opens_turns_or_closes_is_announced_once()
    {
        var brain = new List<string?>();
        _windows.Changed += () => brain.Add(_windows.KeyOf("brain"));

        _windows.Showing("window", "brain");
        _windows.Showing("window", "brain");
        Assert.Equal(["window"], brain);

        _windows.Showing("window", "tasks");
        Assert.Equal(["window", null], brain);

        _windows.Forget("window");
        _windows.Forget("window");
        _windows.Forget("never-opened");
        Assert.Equal(["window", null, null], brain);
    }

    [Fact]
    public async Task A_request_reaches_the_page_in_the_window_the_same_one_twice_included()
    {
        using var page = _windows.Attach("window", Show);

        await _windows.AskAsync("window", Note("a.md"));
        await _windows.AskAsync("window", Note("a.md"));
        await _windows.AskAsync("another-window", Note("b.md"));

        Assert.Equal(["a.md", "a.md"], _shown);
    }

    [Fact]
    public async Task A_request_made_before_the_page_is_there_waits_for_it_and_only_the_newest_is_shown()
    {
        await _windows.AskAsync("window", Note("a.md"));
        await _windows.AskAsync("window", Note("b.md"));

        using (_windows.Attach("window", Show))
        {
        }

        using var again = _windows.Attach("window", Show);

        Assert.Equal(["b.md"], _shown);
    }

    [Fact]
    public async Task A_page_that_went_is_not_asked_and_its_successor_is()
    {
        var first = _windows.Attach("window", _ => throw new InvalidOperationException("The page went."));
        using var second = _windows.Attach("window", Show);

        first.Dispose();
        await _windows.AskAsync("window", Note("a.md"));

        Assert.Equal(["a.md"], _shown);
    }

    /// <summary>The page before is still attached while its window loads again.</summary>
    [Fact]
    public async Task A_request_made_while_the_window_loads_again_waits_for_the_next_page()
    {
        var before = new List<string?>();
        var first = _windows.Attach("window", request =>
        {
            before.Add(request.Value("chapter"));
            return Task.CompletedTask;
        });
        _windows.Showing("window", "brain");

        _windows.PageWent("window");
        await _windows.AskAsync("window", Note("a.md"));
        using var second = _windows.Attach("window", Show);
        first.Dispose();
        await _windows.AskAsync("window", Note("b.md"));

        Assert.Empty(before);
        Assert.Equal(["a.md", "b.md"], _shown);
        Assert.Equal("window", _windows.KeyOf("brain"));
    }

    [Fact]
    public async Task A_page_that_goes_while_it_is_asked_fails_nothing()
    {
        using var page = _windows.Attach("window", _ => throw new ObjectDisposedException("page"));

        var failure = await Record.ExceptionAsync(() => _windows.AskAsync("window", Note("a.md")));

        Assert.Null(failure);
    }

    [Fact]
    public async Task A_closed_window_is_forgotten_with_what_waited_for_it()
    {
        _windows.Showing("window", "brain");
        await _windows.AskAsync("window", Note("a.md"));

        _windows.Forget("window");
        using var page = _windows.Attach("window", Show);

        Assert.Null(_windows.KeyOf("brain"));
        Assert.Empty(_shown);
    }

    private Task Show(SurfaceRequest request)
    {
        _shown.Add(request.Value("chapter"));
        return Task.CompletedTask;
    }

    private static SurfaceRequest Note(string chapter) => new("brain", new Dictionary<string, string> { ["chapter"] = chapter });
}
