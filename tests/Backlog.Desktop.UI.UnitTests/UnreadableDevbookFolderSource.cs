using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A folder source that can be made to fail the way a folder moving under a git
/// pull fails: every read through it throws <see cref="DirectoryNotFoundException"/>
/// until it is made readable again.
/// <para>
/// The failure is raised at the port rather than arranged on disk, because the
/// stores behind the panels check a folder exists before they read it — a
/// deleted folder answers "unavailable" there, and it is only the window between
/// that check and the read that throws. Throwing from the port is that window
/// held open, with none of the race that would make it flaky.
/// </para>
/// <para>
/// The announcement itself is never guarded: a pull raises it after the folder
/// has already moved, and the handler under test is the thing that has to cope
/// with what it finds.
/// </para>
/// </summary>
// Differs from StubFolderSource: wraps another source and can make every read, or one repository's content reads, throw.
internal sealed class UnreadableDevbookFolderSource(IDevbookFolderSource inner) : IDevbookFolderSource
{
    private bool _unreadable;
    private string? _contentUnreadableOf;
    private Task _contentFailsAfter = Task.CompletedTask;

    /// <summary>Wraps the folder source the harness registered and registers the
    /// wrapper in its place, so every store the panel resolves afterwards reads
    /// through it. Called before the first render, while the container can still
    /// be added to.</summary>
    internal static UnreadableDevbookFolderSource Install(BunitContext context)
    {
        var registered = context.Services.Last(descriptor => descriptor.ServiceType == typeof(IDevbookFolderSource));
        var source = new UnreadableDevbookFolderSource((IDevbookFolderSource)registered.ImplementationInstance!);
        context.Services.AddSingleton<IDevbookFolderSource>(source);
        return source;
    }

    internal void MakeUnreadable() => _unreadable = true;

    /// <summary>Fails only the content reads of one repository. Where the folder is stays
    /// answered, which is what a write asks, so a write lands and the read after it fails.</summary>
    /// <param name="repositoryAlias">The repository whose content cannot be read.</param>
    /// <param name="after">Keeps each of those reads out until it completes; they fail at once when omitted.</param>
    internal void MakeContentUnreadable(string repositoryAlias, Task? after = null)
    {
        _contentUnreadableOf = repositoryAlias;
        _contentFailsAfter = after ?? Task.CompletedTask;
    }

    public event Action? Changed
    {
        add => inner.Changed += value;
        remove => inner.Changed -= value;
    }

    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias)
    {
        ThrowIfUnreadable();
        return inner.Folders(repositoryAlias);
    }

    public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
    {
        ThrowIfUnreadable();
        return inner.Resolve(key, repositoryAlias);
    }

    public Task<DevbookFolderLocation> PrepareListingAsync(string key, string? repositoryAlias = null, CancellationToken cancellationToken = default)
    {
        ThrowIfUnreadable();
        return inner.PrepareListingAsync(key, repositoryAlias, cancellationToken);
    }

    public async Task<DevbookFolderLocation> PrepareContentAsync(
        string key,
        string? repositoryAlias = null,
        IReadOnlyCollection<string>? relativePaths = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfUnreadable();
        if (_contentUnreadableOf is { } unreadable && string.Equals(unreadable, repositoryAlias, StringComparison.Ordinal))
        {
            await _contentFailsAfter;
            throw Moved();
        }

        return await inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);
    }

    public IDevbookFileTree FileTree(DevbookFolderLocation location) => inner.FileTree(location);

    public void NotifyContentChanged() => inner.NotifyContentChanged();

    private void ThrowIfUnreadable()
    {
        if (_unreadable) throw Moved();
    }

    private static DirectoryNotFoundException Moved() => new("The devbook folder moved while it was being read.");
}
