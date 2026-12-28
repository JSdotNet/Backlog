using Backlog.Desktop.UI.Shell;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>Where a served page in one of the head's windows may go (local ADR 0098 §10).</summary>
public sealed class ServedWindowNavigationTests
{
    private const string Asked = "http://localhost:5757/window/devbook?chapter=a%2Fb.md&window=key-1&t=token-1";
    private const string Own = "http://localhost:5757/window/devbook?chapter=a%2Fb.md&window=key-1";

    private readonly ServedWindowNavigation _navigation = new(link => link.SurfaceId == "brain");

    [Fact]
    public void An_address_the_head_asked_for_and_its_redirect_load()
    {
        _navigation.Ask(new Uri(Asked));

        Assert.Equal(ServedNavigationStep.Follow, _navigation.GoTo(Asked, redirected: false, reload: false).Step);
        Assert.Equal(ServedNavigationStep.Follow, _navigation.GoTo(Own, redirected: true, reload: false).Step);
    }

    [Theory]
    [InlineData(Own)]
    [InlineData(Own + "#section")]
    public void The_windows_own_address_the_head_did_not_ask_for_loads_again_on_what_it_shows(string address)
    {
        Load();

        Assert.Equal(new ServedNavigation(ServedNavigationStep.LoadAgain), _navigation.GoTo(address, redirected: false, reload: false));
    }

    /// <summary>A refused load redirects nowhere, so the page stands on the address with the spent token.</summary>
    [Fact]
    public void An_address_the_head_asked_for_loads_once()
    {
        _navigation.Ask(new Uri(Asked));
        _navigation.GoTo(Asked, redirected: false, reload: false);

        Assert.Equal(ServedNavigationStep.LoadAgain, _navigation.GoTo(Asked, redirected: false, reload: false).Step);
    }

    [Theory]
    [InlineData("http://localhost:5757/window/tasks?chapter=n.md")]
    [InlineData("http://127.0.0.1:5757/window/tasks?chapter=n.md")]
    [InlineData("http://localhost:5757/window/tasks?chapter=n.md&window=another")]
    public void Another_window_address_on_the_listener_loads_in_this_window(string address)
    {
        Load();

        var answer = _navigation.GoTo(address, redirected: false, reload: false);

        Assert.Equal(ServedNavigationStep.LoadLink, answer.Step);
        Assert.Equal("tasks", answer.Link!.SurfaceId);
        Assert.Equal([new("chapter", "n.md")], answer.Link.Query);
    }

    [Fact]
    public void A_link_to_a_surface_with_one_window_opens_that_window_and_leaves_this_one()
    {
        Load();

        var answer = _navigation.GoTo("http://localhost:5757/window/brain?chapter=n.md", redirected: false, reload: false);

        Assert.Equal(ServedNavigationStep.OpenLink, answer.Step);
        Assert.Equal("brain", answer.Link!.SurfaceId);
    }

    /// <summary>A link to a place in the page leaves the document on <c>/#…</c>, and the head sees none of it.</summary>
    [Theory]
    [InlineData("http://localhost:5757/#fn-1")]
    [InlineData("http://localhost:5757/")]
    [InlineData(Own)]
    [InlineData("http://localhost:5757/window/tasks")]
    public void A_reload_loads_again_on_what_the_window_shows_whatever_address_it_stands_on(string address)
    {
        Load();

        Assert.Equal(new ServedNavigation(ServedNavigationStep.LoadAgain), _navigation.GoTo(address, redirected: false, reload: true));
    }

    [Fact]
    public void A_link_to_the_listeners_root_is_no_reload_and_goes_nowhere()
    {
        Load();

        Assert.Equal(new ServedNavigation(ServedNavigationStep.Stop), _navigation.GoTo("http://localhost:5757/#fn-1", redirected: false, reload: false));
    }

    [Theory]
    [InlineData("http://localhost:5757/")]
    [InlineData("http://localhost:5757/settings/storage")]
    [InlineData("http://127.0.0.1:5757/mcp")]
    [InlineData("http://localhost:5757/window/")]
    [InlineData("about:blank")]
    [InlineData("data:text/html,hello")]
    [InlineData("not an address")]
    public void Any_other_address_on_the_listener_or_inside_the_web_view_goes_nowhere(string address)
    {
        Load();

        Assert.Equal(new ServedNavigation(ServedNavigationStep.Stop), _navigation.GoTo(address, redirected: false, reload: false));
        Assert.Equal(new ServedNavigation(ServedNavigationStep.Stop), _navigation.NewWindow(address));
    }

    [Theory]
    [InlineData("https://github.com/JSdotNet/Backlog")]
    [InlineData("http://localhost:6001/window/devbook")]
    [InlineData("https://localhost:5757/window/devbook")]
    [InlineData("http://localhost.example.com:5757/window/devbook")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("vscode://file/c:/a.md")]
    public void Another_origin_or_an_app_link_goes_to_the_system(string address)
    {
        Load();

        Assert.Equal(new ServedNavigation(ServedNavigationStep.HandToSystem), _navigation.GoTo(address, redirected: false, reload: false));
        Assert.Equal(new ServedNavigation(ServedNavigationStep.HandToSystem), _navigation.NewWindow(address));
    }

    [Theory]
    [InlineData("http://localhost:5757/window/devbook?chapter=c.md")]
    [InlineData("http://127.0.0.1:5757/window/devbook?chapter=c.md&window=key-1")]
    public void A_new_window_on_a_window_address_is_one_of_the_heads(string address)
    {
        Load();

        var answer = _navigation.NewWindow(address);

        Assert.Equal(ServedNavigationStep.OpenLink, answer.Step);
        Assert.Equal("devbook", answer.Link!.SurfaceId);
        Assert.Equal([new("chapter", "c.md")], answer.Link.Query);
    }

    private void Load()
    {
        _navigation.Ask(new Uri(Asked));
        _navigation.GoTo(Asked, redirected: false, reload: false);
        _navigation.GoTo(Own, redirected: true, reload: false);
    }
}
