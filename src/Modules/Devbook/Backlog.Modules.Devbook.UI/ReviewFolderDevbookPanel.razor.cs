using Microsoft.Extensions.Logging;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>The log line a folder change that failed to re-read writes. Here rather
/// than in the markup because the logging source generator does not see the code
/// the Razor generator emits.</summary>
public partial class ReviewFolderDevbookPanel
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Re-reading review folder {Folder} of {Repository} after a folder change failed; the last read stays on screen.")]
    private static partial void LogRereadFailed(ILogger logger, Exception exception, string? folder, string? repository);
}
