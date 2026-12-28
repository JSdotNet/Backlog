using Backlog.Desktop.UI.Shell;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>What a native window of a served surface shows (local ADR 0098 §10): the page the
/// listener serves, a wait for the listener, or the surface in process.</summary>
public sealed class ServedWindowLoadsTests
{
    private readonly FakeMcpServer _listener = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly ServedWindowLoads _loads;

    public ServedWindowLoadsTests() => _loads = new ServedWindowLoads(_listener, _clock);

    [Fact]
    public void A_window_loads_the_served_page_while_the_listener_listens()
    {
        _listener.IsListening = true;

        Assert.Equal(ServedWindowStep.Load, _loads.Look());
        Assert.Equal(5757, _loads.Port);
    }

    [Fact]
    public void A_window_waits_for_a_listener_that_is_still_starting_and_then_loads_from_it()
    {
        Assert.Equal(ServedWindowStep.Wait, _loads.Look());
        Assert.Equal(TimeSpan.FromSeconds(10), _loads.WaitLeft);

        _clock.Advance(TimeSpan.FromSeconds(4));
        _listener.IsListening = true;

        Assert.Equal(ServedWindowStep.Load, _loads.Look());
    }

    [Fact]
    public void A_window_waits_ten_seconds_at_most_and_then_shows_its_surface_in_process()
    {
        _loads.Look();
        _clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(ServedWindowStep.Wait, _loads.Look());
        Assert.Equal(TimeSpan.FromSeconds(1), _loads.WaitLeft);

        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.Look());
    }

    [Fact]
    public void A_window_shows_its_surface_in_process_when_the_listener_says_why_it_is_not_listening()
    {
        _listener.Unavailable = "Port 5757 is taken.";

        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.Look());
    }

    [Fact]
    public void A_window_loads_the_page_again_from_the_port_the_listener_moved_to()
    {
        _listener.IsListening = true;
        _loads.Look();

        _listener.SetPort(6001);
        Assert.Equal(ServedWindowStep.Wait, _loads.Look());
        _listener.IsListening = true;

        Assert.Equal(ServedWindowStep.Load, _loads.Look());
        Assert.Equal(6001, _loads.Port);
    }

    [Fact]
    public void A_served_window_shows_its_surface_in_process_when_the_listener_stops_with_a_reason()
    {
        _listener.IsListening = true;
        _loads.Look();

        _listener.IsListening = false;
        _listener.Unavailable = "Port 5757 is taken.";

        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.Look());
    }

    [Fact]
    public void A_window_in_process_stays_so_when_the_listener_comes_back()
    {
        _listener.Unavailable = "Port 5757 is taken.";
        _loads.Look();

        _listener.Unavailable = null;
        _listener.IsListening = true;

        Assert.Equal(ServedWindowStep.Keep, _loads.Look());
        Assert.Equal(ServedWindowStep.Keep, _loads.Failed());
        Assert.Equal(ServedWindowStep.Keep, _loads.LoadAgain());
    }

    [Fact]
    public void A_served_window_keeps_its_page_when_the_listener_changed_nothing_it_uses()
    {
        _listener.IsListening = true;
        _loads.Look();

        Assert.Equal(ServedWindowStep.Keep, _loads.Look());
    }

    [Fact]
    public void Two_loads_in_a_row_that_fail_show_the_surface_in_process()
    {
        _listener.IsListening = true;
        _loads.Look();

        Assert.Equal(ServedWindowStep.Load, _loads.Failed());
        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.Failed());
    }

    [Fact]
    public void A_page_that_reported_what_it_shows_starts_the_count_again()
    {
        _listener.IsListening = true;
        _loads.Look();
        _loads.Failed();
        _loads.Reported();

        Assert.Equal(ServedWindowStep.Load, _loads.Failed());
    }

    [Fact]
    public void A_page_that_reported_loads_again_as_often_as_it_asks()
    {
        _listener.IsListening = true;
        _loads.Look();

        foreach (var _ in Enumerable.Range(0, 3))
        {
            _loads.Reported();
            Assert.Equal(ServedWindowStep.Load, _loads.LoadAgain());
        }
    }

    /// <summary>A page that reloads itself as it starts would otherwise go round for ever.</summary>
    [Fact]
    public void A_page_that_asks_to_load_again_before_it_reported_counts_as_failed()
    {
        _listener.IsListening = true;
        _loads.Look();

        Assert.Equal(ServedWindowStep.Load, _loads.LoadAgain());
        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.LoadAgain());
    }

    [Fact]
    public void A_page_that_fails_because_the_listener_moves_waits_for_it()
    {
        _listener.IsListening = true;
        _loads.Look();
        _listener.SetPort(6001);

        Assert.Equal(ServedWindowStep.Wait, _loads.Failed());
        Assert.Equal(ServedWindowStep.Wait, _loads.Failed());
    }
}
