using Microsoft.Extensions.Logging;

namespace Backlog.Desktop.Mcp;

/// <summary>
/// The MCP listener's one logging provider: it hands each entry to the head's log, the head's
/// logger factory under the entry's own category where the head composes one, else the
/// worker's own logger. The listener clears its providers because it is no second application
/// with a second log; without this the SDK's own error for a tool that throws, and the audit's
/// failure to write, went nowhere. <see cref="McpServerWorker"/> filters which categories reach
/// it; it adds no message of its own.
/// </summary>
internal sealed class HeadLogForwarder(ILoggerFactory? head, ILogger fallback) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => head?.CreateLogger(categoryName) ?? fallback;

    // The head's factory and logger are the head's to dispose, never the listener's.
    public void Dispose()
    {
    }
}
