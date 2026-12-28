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

    [Fact]
    public void Reloads_before_the_page_reported_leave_the_load_under_way()
    {
        _listener.IsListening = true;
        _loads.Look();

        Assert.Equal(ServedWindowStep.Keep, _loads.LoadAgain());
        Assert.Equal(ServedWindowStep.Keep, _loads.LoadAgain());
        Assert.Equal(ServedWindowStep.Keep, _loads.LoadAgain());

        _loads.Reported();
        Assert.Equal(ServedWindowStep.Load, _loads.LoadAgain());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Loads_that_reloads_broke_off_start_again_at_once_and_none_counts_as_failed(bool connectionLost)
    {
        _listener.IsListening = true;
        _loads.Look();

        foreach (var _ in Enumerable.Range(0, 3)) Assert.Equal(ServedWindowStep.Load, BreakOff(connectionLost));

        Assert.Equal(ServedWindowStep.Load, _loads.Failed());
    }

    [Fact]
    public void After_ten_loads_broken_off_in_a_row_the_window_waits_for_the_report()
    {
        _listener.IsListening = true;
        _loads.Look();
        foreach (var _ in Enumerable.Range(0, 10)) Assert.Equal(ServedWindowStep.Load, BreakOff());

        Assert.Equal(ServedWindowStep.Keep, BreakOff());
        Assert.Equal(TimeSpan.FromSeconds(10), _loads.ReportLeft);

        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(ServedWindowStep.Load, _loads.CheckReport());
    }

    [Fact]
    public void A_report_starts_the_count_of_loads_broken_off_again()
    {
        _listener.IsListening = true;
        _loads.Look();
        foreach (var _ in Enumerable.Range(0, 10)) BreakOff();
        _loads.Reported();
        _loads.LoadAgain();

        Assert.Equal(ServedWindowStep.Load, BreakOff());
    }

    [Fact]
    public void A_load_whose_connection_is_lost_with_no_reload_held_back_has_failed()
    {
        _listener.IsListening = true;
        _loads.Look();
        BreakOff();

        Assert.Equal(ServedWindowStep.Load, _loads.BrokenOff(connectionLost: true));
        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.BrokenOff(connectionLost: true));
    }

    [Fact]
    public void A_load_cancelled_with_no_reload_held_back_waits_for_the_report()
    {
        _listener.IsListening = true;
        _loads.Look();

        Assert.Equal(ServedWindowStep.Keep, _loads.BrokenOff(connectionLost: false));
        Assert.Equal(TimeSpan.FromSeconds(10), _loads.ReportLeft);
    }

    /// <summary>The page may be drawn already when its load is broken off.</summary>
    [Fact]
    public void A_page_that_reported_stays_when_a_reload_held_back_broke_its_load_off()
    {
        _listener.IsListening = true;
        _loads.Look();
        _loads.LoadAgain();
        _loads.Reported();

        Assert.Equal(ServedWindowStep.Keep, _loads.BrokenOff(connectionLost: true));
    }

    /// <summary>A reload while the page loads, which the web view then breaks off.</summary>
    private ServedWindowStep BreakOff(bool connectionLost = true)
    {
        _loads.LoadAgain();
        return _loads.BrokenOff(connectionLost);
    }

    [Fact]
    public void A_page_that_loads_and_reports_nothing_for_ten_seconds_has_failed()
    {
        _listener.IsListening = true;
        _loads.Look();
        _loads.Loaded();
        Assert.Equal(TimeSpan.FromSeconds(10), _loads.ReportLeft);

        _clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(ServedWindowStep.Keep, _loads.CheckReport());
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(ServedWindowStep.Load, _loads.CheckReport());

        _loads.Loaded();
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.CheckReport());
    }

    /// <summary>Its reloads are held back, so the limit is what ends it.</summary>
    [Fact]
    public void A_page_that_only_reloads_itself_ends_in_process()
    {
        _listener.IsListening = true;
        _loads.Look();

        _loads.Loaded();
        _loads.LoadAgain();
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(ServedWindowStep.Load, _loads.CheckReport());

        _loads.Loaded();
        _loads.LoadAgain();
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.CheckReport());
    }

    /// <summary>The circuit may report before the document's last file is there.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_page_that_reported_has_no_limit(bool reportsFirst)
    {
        _listener.IsListening = true;
        _loads.Look();
        Action[] steps = reportsFirst ? [_loads.Reported, _loads.Loaded] : [_loads.Loaded, _loads.Reported];
        Array.ForEach(steps, step => step());

        _clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Null(_loads.ReportLeft);
        Assert.Equal(ServedWindowStep.Keep, _loads.CheckReport());
    }

    [Fact]
    public void A_new_load_starts_without_the_limit_of_the_one_before()
    {
        _listener.IsListening = true;
        _loads.Look();
        _loads.Loaded();
        Assert.NotNull(_loads.ReportLeft);

        _loads.Failed();

        Assert.Null(_loads.ReportLeft);
    }

    [Fact]
    public void A_window_that_waits_for_the_listener_has_no_report_limit()
    {
        _listener.IsListening = true;
        _loads.Look();
        _loads.Loaded();
        Assert.NotNull(_loads.ReportLeft);

        _listener.SetPort(6001);
        _loads.Look();

        Assert.Null(_loads.ReportLeft);
    }

    [Theory]
    [InlineData(60, ServedWindowStep.ShowInProcess)]
    [InlineData(61, ServedWindowStep.Load)]
    public void Two_process_ends_within_a_minute_show_the_surface_in_process_though_the_page_reported(int secondsApart, ServedWindowStep second)
    {
        _listener.IsListening = true;
        _loads.Look();
        _loads.Reported();
        Assert.Equal(ServedWindowStep.Load, _loads.ProcessEnded());

        _loads.Reported();
        _clock.Advance(TimeSpan.FromSeconds(secondsApart));

        Assert.Equal(second, _loads.ProcessEnded());
    }

    [Fact]
    public void A_process_that_ends_after_a_load_that_failed_shows_the_surface_in_process()
    {
        _listener.IsListening = true;
        _loads.Look();
        _loads.Failed();

        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.ProcessEnded());
    }

    [Fact]
    public void Another_address_before_the_page_reported_loads_once_and_then_shows_the_surface_in_process()
    {
        _listener.IsListening = true;
        _loads.Look();

        Assert.Equal(ServedWindowStep.Load, _loads.LoadLink());
        Assert.Equal(ServedWindowStep.ShowInProcess, _loads.LoadLink());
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
