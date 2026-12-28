using System.Reflection;

using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Brain.UI;
using Backlog.Modules.Devbook.Contracts;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>The Brain's mode of the pane, shared by every window's panes, each on a thread of its
/// own.</summary>
public sealed class BrainPaneModeTests
{
    private const int Panes = 20_000;

    private readonly CountingLives _lives = new();
    private readonly BrainPaneMode _mode;

    public BrainPaneModeTests()
    {
        var services = new ServiceCollection()
            .AddSingleton<IBrainLives>(_lives)
            .AddSingleton<IBrainLifeLensChoice>(new WorkLens())
            .BuildServiceProvider();
        _mode = new BrainPaneMode(services, DispatchProxy.Create<IDevbookPersonalSource, NeverAsked>());
    }

    [Fact]
    public void Panes_that_come_and_go_at_once_leave_nothing_listening()
    {
        Parallel.For(0, Panes, _ => OpenAndClose());

        Assert.Equal(0, _lives.Listeners);
    }

    [Fact]
    public void A_pane_hears_the_lives_read_again_and_reads_a_new_filter_after_others_came_and_went_at_once()
    {
        var heard = 0;
        Parallel.For(0, Panes, _ => OpenAndClose());
        _mode.NoteFilterChanged += () => heard++;
        var before = _mode.NoteFilter;

        _lives.ReadAgain();

        Assert.Equal(1, heard);
        Assert.NotSame(before, _mode.NoteFilter);
    }

    private void OpenAndClose()
    {
        Action pane = () => { };
        _mode.NoteFilterChanged += pane;
        _mode.NoteFilterChanged -= pane;
    }

    /// <summary>Lives that count who listens to them.</summary>
    private sealed class CountingLives : IBrainLives
    {
        private Action? _changed;

        public int Listeners => _changed?.GetInvocationList().Length ?? 0;

        public event Action? Changed
        {
            add
            {
                lock (this) _changed += value;
            }
            remove
            {
                lock (this) _changed -= value;
            }
        }

        public string? LifeOf(string notePath) => null;

        public void ReadAgain() => _changed?.Invoke();
    }

    private sealed class WorkLens : IBrainLifeLensChoice
    {
        public BrainLifeLens Lens => BrainLifeLens.Work;

        public void SetLens(BrainLifeLens lens) => throw new NotSupportedException();

        public event Action? Changed
        {
            add { }
            remove { }
        }
    }

    public class NeverAsked : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException();
    }
}
