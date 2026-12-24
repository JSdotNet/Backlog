using Backlog.SharedKernel.Mcp;

namespace Backlog.Tests;

/// <summary>The desktop head's MCP server, as the Settings page and the registrar read it. Retry clears
/// the sentence the way the worker does when it queues the bind; minting is
/// counted, because drawing a page must never be what writes a secret.</summary>
internal sealed class FakeMcpServer : IMcpEndpointSource
{
    private Action? _changed;

    public int Port { get; private set; } = 5757;

    public string? Unavailable { get; set; }

    public bool IsListening { get; set; }

    public Uri? Endpoint => IsListening ? new Uri($"http://127.0.0.1:{Port}/mcp") : null;

    public string? CurrentToken { get; set; }

    /// <summary>The command a registration's <c>headersHelper</c> is written with; null
    /// while the app has made no delivery grant.</summary>
    public string? HeadersHelper { get; set; }

    public int TokensMinted { get; private set; }

    public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

    /// <summary>The sentence the store answers with when it moved the port
    /// but could not write it down; null for a store that saves.</summary>
    public string? SaveFailure { get; set; }

    /// <summary>Like the store: refuses a port out of range without a word to
    /// anyone, and announces a port it took synchronously, on the caller's
    /// thread, before it answers.</summary>
    public string? SetPort(int port)
    {
        if (port is < 1024 or > 65535) return "Choose a port between 1024 and 65535.";
        if (port == Port) return null;

        Port = port;
        IsListening = false;
        Raise();
        return SaveFailure;
    }

    /// <summary>Like the worker: clears the sentence as it queues the bind and
    /// says so synchronously, before it returns.</summary>
    public void Retry()
    {
        if (IsListening || Unavailable is null) return;

        Unavailable = null;
        Raise();
    }

    public string EnsureToken()
    {
        if (CurrentToken is { } existing) return existing;

        TokensMinted++;
        return CurrentToken = "minted-token";
    }

    public event Action? Changed
    {
        add => _changed += value;
        remove => _changed -= value;
    }

    public void Raise() => _changed?.Invoke();
}
