using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.ToolList;

/// <summary>
/// Answers <see cref="ISetupGuideSource"/> from the guide file beside the list the app has open: in
/// <c>.tools</c> of the checkout, or in the copy the app keeps of what it read from GitHub. Read again on
/// every call, so a screen opened after an edit in the checkout shows it.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app</remarks>
public sealed class SetupGuideFile : ISetupGuideSource
{
    private readonly IDevPcsToolList _list;

    /// <param name="list">The list the app has open; the guide is the file beside it.</param>
    public SetupGuideFile(IDevPcsToolList list)
    {
        ArgumentNullException.ThrowIfNull(list);

        _list = list;
    }

    public async Task<SetupGuide?> ReadAsync(CancellationToken ct = default)
    {
        // The list is read first when no screen has yet, as every tools call does; a list that cannot be
        // read leaves the screens without the guide rather than without the run.
        ToolListReading reading;
        try
        {
            reading = _list.Current ?? await _list.ReloadAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException)
        {
            return null;
        }

        if (reading.CatalogPath is not { } catalog || Path.GetDirectoryName(catalog) is not { } folder)
        {
            return null;
        }

        var path = Path.Combine(folder, SetupGuide.FileName);

        try
        {
            return File.Exists(path)
                ? SetupGuide.Parse(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false))
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A guide that cannot be read is a guide the app does not have: the screens show the output alone.
            return null;
        }
    }
}
