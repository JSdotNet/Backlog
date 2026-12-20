using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Brain.UI;

// The logging source generator cannot see Razor-generated code, so this component's
// [LoggerMessage] methods live here rather than in its @code block (.devbook/arc42/adr/guidelines/0004-observability-and-resilience.md).
public partial class BrainBookShelfView
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the Books shelf's covers failed; the books it did not reach draw without them.")]
    private static partial void LogCoverPassFailed(ILogger logger, Exception exception);
}
