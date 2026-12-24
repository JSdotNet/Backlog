using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Sessions.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.Storage;

/// <summary>The Sessions context's stores in <c>backlog.db</c>: this machine's api
/// requests, model prices, session requests, waiting questions, schedules and
/// loops.</summary>
public static class SessionsSqliteRegistration
{
    /// <summary>Where Sessions' tables are set up among the others: last, as its stores
    /// were the last registered.</summary>
    public const int BootstrapOrder = 600;

    /// <summary>Registers the Sessions context's stores, each a singleton rooted at
    /// <paramref name="rootDirectory"/>, and their tables' bootstrap.</summary>
    public static IServiceCollection AddSessionsSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap(
            "sessions",
            BootstrapOrder,
            [
                SqliteClaudeApiRequestStore.Schema,
                SqliteModelPriceStore.Schema,
                SqliteSessionRequestStore.Schema,
                SqliteWaitingQuestionStore.Schema,
                SqliteScheduleRegister.Schema,
                SqliteLoopRegister.Schema,
                SqliteAgentLimitStore.Schema,
                SqliteProjectManagerDigest.Schema,
            ]));

        // The Claude Code api_request events the /v1/logs endpoint keeps (local ADR 0093 §9).
        services.AddSingleton<IClaudeApiRequestStore>(sp =>
            new RootedSqliteClaudeApiRequestStore(() => rootDirectory(sp), sp.GetService<TimeProvider>()));

        // The rates the person entered in Settings, which price a run Claude Code
        // reported no cost for.
        services.AddSingleton<IModelPriceStore>(sp =>
            new RootedSqliteModelPriceStore(() => rootDirectory(sp)));

        // The session requests a click in the app queues for a dispatcher (local ADR 0094 §1).
        services.AddSingleton<ISessionRequestStore>(sp =>
            new RootedSqliteSessionRequestStore(() => rootDirectory(sp)));

        // The questions sessions are waiting on (local ADR 0094 §8).
        services.AddSingleton<IWaitingQuestionStore>(sp =>
            new RootedSqliteWaitingQuestionStore(() => rootDirectory(sp)));

        // The schedules and runs their reports describe (local ADR 0094 §11).
        services.AddSingleton<IScheduleRegister>(sp =>
            new RootedSqliteScheduleRegister(() => rootDirectory(sp)));

        // The loop sessions' latest check-ins and the command the person set on each
        // (local ADR 0094 §12).
        services.AddSingleton<ILoopRegister>(sp =>
            new RootedSqliteLoopRegister(() => rootDirectory(sp)));

        // What the person set for the orchestrating agents: the daily budget, the per-item
        // cap, the kill switch and the repositories they resumed (local ADR 0094 §18–§20).
        services.AddSingleton<IAgentLimitStore>(sp =>
            new RootedSqliteAgentLimitStore(() => rootDirectory(sp), sp.GetService<TimeProvider>()));

        // Every answer and delegated gate decision a project manager gave, per repository and
        // day, for the person to read (local ADR 0094 §16 and §17).
        services.AddSingleton<IProjectManagerDigest>(sp =>
            new RootedSqliteProjectManagerDigest(() => rootDirectory(sp)));

        // Whether a project manager is checked in for a repository, read from the loops'
        // check-ins: what holds a question or a gate for it first (local ADR 0094 §17).
        services.AddSingleton<IProjectManagerPresence>(sp =>
            new LoopRegisterProjectManagerPresence(sp.GetRequiredService<ILoopRegister>(), sp.GetService<TimeProvider>()));

        // And what a screen reads the loops through and sets the person's pause, resume or
        // stop with: the register read against the session list, where the host composed one.
        services.AddSingleton(sp =>
            new LoopSessionMonitor(sp.GetRequiredService<ILoopRegister>(), sp.GetService<IAgentSessionSource>()));

        return services;
    }
}
