
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// What the sync loops share when the service refuses a token: an exchange that failed
/// while a token was refused during it runs once more, at once.
/// <para>
/// <see cref="SyncAuthenticationHandler"/> has already dropped that token, so the
/// rerun starts from the credential and recovers a 401 such as a new signing key
/// gives. Once only, and never for a refused credential (inherited ADR 0004).
/// </para>
/// </summary>
internal static partial class RefusedTokenRerun
{
    /// <param name="services">Where the loop resolves its session; a host that
    /// registered no <see cref="SyncTokenProvider"/> has no token to refuse, and
    /// the exchange runs exactly once.</param>
    /// <param name="exchange">One whole exchange, run once or twice.</param>
    /// <param name="log">The loop's own log.</param>
    /// <param name="loop">The loop's name as its log lines use it - "task",
    /// "session", "annotation".</param>
    public static async Task<Result<T>> RunAsync<T>(
        IServiceProvider services,
        Func<Task<Result<T>>> exchange,
        ILogger log,
        string loop)
    {
        var tokens = services.GetService<SyncTokenProvider>();
        var refusedBefore = tokens?.TokensRefused;

        var result = await exchange().ConfigureAwait(false);

        if (result is Failure { Error: var error }
            && tokens is not null
            && tokens.TokensRefused != refusedBefore
            && !tokens.CredentialRejected)
        {
            LogRefusedTokenRerun(log, loop, error.Code);
            result = await exchange().ConfigureAwait(false);
        }

        return result;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "A {Loop} sync cycle met a refused token; running it once more with a fresh one: {Code}")]
    private static partial void LogRefusedTokenRerun(ILogger logger, string loop, string code);
}
