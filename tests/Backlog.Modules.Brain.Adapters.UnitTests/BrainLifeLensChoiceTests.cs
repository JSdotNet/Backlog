using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The Brain's life lens kept on this device (<c>.devbook/domain/brain/requirements.md#requirement-the-lens-is-kept-per-device</c>): the shell
/// navigation file holds it under <c>brainLifeLens</c>, written only while not All,
/// never in the Brain folder, and the port reads it from there and says when it
/// moves. The key is a stored name.
/// </summary>
public sealed class BrainLifeLensChoiceTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-brain-life-lens-tests");

    private string ShellPath => Path.Combine(_temp.Combine("data"), "shell-navigation.json");

    [Fact]
    public void The_lens_is_all_until_chosen_and_survives_a_restart()
    {
        var store = new ShellNavigationStore(ShellPath);
        using var port = new BrainLifeLensChoice(store);
        Assert.Equal(BrainLifeLens.All, port.Lens);

        port.SetLens(BrainLifeLens.Personal);
        store.Flush();

        Assert.Contains("\"brainLifeLens\": \"personal\"", File.ReadAllText(ShellPath), StringComparison.Ordinal);
        using var restarted = new BrainLifeLensChoice(new ShellNavigationStore(ShellPath));
        Assert.Equal(BrainLifeLens.Personal, restarted.Lens);
    }

    [Fact]
    public void All_writes_no_key()
    {
        var store = new ShellNavigationStore(ShellPath);
        using var port = new BrainLifeLensChoice(store);
        port.SetLens(BrainLifeLens.Work);

        port.SetLens(BrainLifeLens.All);
        store.Flush();

        Assert.DoesNotContain("brainLifeLens", File.ReadAllText(ShellPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Changed_fires_only_when_the_lens_moves()
    {
        var store = new ShellNavigationStore(ShellPath);
        using var port = new BrainLifeLensChoice(store);
        var changes = 0;
        port.Changed += () => changes++;

        port.SetLens(BrainLifeLens.Work);
        port.SetLens(BrainLifeLens.Work);
        store.SetBrainHiddenShown(true);

        Assert.Equal(1, changes);
    }

    [Fact]
    public void Without_a_store_the_lens_is_held_in_memory()
    {
        using var port = new BrainLifeLensChoice(store: null);
        var changes = 0;
        port.Changed += () => changes++;

        port.SetLens(BrainLifeLens.Personal);

        Assert.Equal(BrainLifeLens.Personal, port.Lens);
        Assert.Equal(1, changes);
    }

    public void Dispose() => _temp.Dispose();
}
