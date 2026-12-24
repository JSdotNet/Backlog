using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Tests;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// The plan usage a dispatcher's check-in is answered (local ADR 0094 §13): the weekly
/// percentage Claude reports for its account, on a machine whose telemetry estimates 163 %.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-the-app-measures-capacity-for-a-loop</remarks>
public sealed class PlanUsageCheckInTests : IDisposable
{
    private const string Manager = "2ac0de0c-58a4-4e61-853c-20c7cc1161b5";

    private static readonly DateTimeOffset Noon = new(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-plan-usage");
    private readonly InMemoryLoopRegister _register;
    private readonly ServiceProvider _host;
    private readonly LoopToolsUnderTest _tools;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Home => _temp.Combine(".claude");

    private string Work => _temp.Combine("work");

    public PlanUsageCheckInTests()
    {
        var clock = new FakeTimeProvider(Noon);
        var requests = new InMemorySessionRequestStore(clock);
        _register = new InMemoryLoopRegister(clock);

        var services = new ServiceCollection();
        services.AddAgentSessionSource();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IAgentSessionSource>(new StubSessionSource());
        services.AddSingleton<ISessionRequestStore>(requests);
        services.AddSingleton<IClaudeApiRequestStore>(new Telemetry());
        services.AddSingleton<IAgentSessionRecordStore>(new Refusals());
        services.AddSingleton<IPlanUsageReader>(new ClaudePlanUsageReader(() => [Home, Work]));
        _host = services.BuildServiceProvider();
        _tools = new LoopToolsUnderTest(_register, clock, requests, capacity: _host.GetRequiredService<ICapacityReader>());
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task The_estimate_is_over_the_limit()
    {
        GivenClaudeReports(Work, 14, Noon.AddDays(4));

        var capacity = await CheckInAsync(Work);

        Assert.Equal(14, capacity.PlanUsagePercent);
        Assert.True(capacity.HasRoom);
    }

    [Fact]
    public async Task Claude_reports_no_percentage()
    {
        var capacity = await CheckInAsync(Work);

        Assert.Null(capacity.PlanUsagePercent);
        Assert.True(capacity.HasRoom);
    }

    [Fact]
    public async Task The_reset_has_passed()
    {
        GivenClaudeReports(Work, 95, Noon);

        var capacity = await CheckInAsync(Work);

        Assert.Null(capacity.PlanUsagePercent);
        Assert.True(capacity.HasRoom);
    }

    [Fact]
    public async Task A_percentage_from_Claude_at_the_limit_holds()
    {
        GivenClaudeReports(Work, 80, Noon.AddMinutes(1));

        var capacity = await CheckInAsync(Work);

        Assert.False(capacity.HasRoom);
        Assert.Equal(["usage"], capacity.HeldBy);
    }

    [Fact]
    public async Task Without_a_named_folder_the_account_of_the_checking_in_session_counts()
    {
        GivenClaudeReports(Home, 95, Noon.AddDays(4));
        GivenClaudeReports(Work, 14, Noon.AddDays(4));
        Write(Path.Combine(Work, "projects", "D--a", $"{Manager}.jsonl"), "{}");

        Assert.Equal(14, (await CheckInAsync(null)).PlanUsagePercent);
    }

    [Fact]
    public async Task The_named_folder_counts_over_the_sessions_own_and_is_kept_with_the_check_in()
    {
        GivenClaudeReports(Home, 95, Noon.AddDays(4));
        GivenClaudeReports(Work, 14, Noon.AddDays(4));
        Write(Path.Combine(Home, "projects", "D--a", $"{Manager}.jsonl"), "{}");

        Assert.Equal(14, (await CheckInAsync(Work.Replace('\\', '/') + "/")).PlanUsagePercent);
        Assert.StartsWith(Work.Replace('\\', '/'), (await _register.GetAsync(Manager, Ct))!.CheckIn.AccountFolder, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_that_is_no_Claude_account_here_is_never_read()
    {
        var elsewhere = _temp.Combine("elsewhere");
        GivenClaudeReports(elsewhere, 95, Noon.AddDays(4));

        Assert.Null((await CheckInAsync(elsewhere)).PlanUsagePercent);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"fiveHour":95,"fiveHourResets":99999999999999}""")]
    [InlineData("""{"sevenDay":95}""")]
    [InlineData("""{"sevenDay":95,"sevenDayResets":null}""")]
    [InlineData("""{"sevenDay":"95","sevenDayResets":99999999999999}""")]
    [InlineData("""{"sevenDay":95,"sevenDayResets":1e300}""")]
    public async Task A_cache_without_a_readable_weekly_percentage_and_reset_reads_unavailable(string cache)
    {
        Write(CacheOf(Work), cache);

        var capacity = await CheckInAsync(Work);

        Assert.Null(capacity.PlanUsagePercent);
        Assert.True(capacity.HasRoom);
    }

    private async Task<Backlog.Modules.Sessions.Mcp.LoopCapacityPayload> CheckInAsync(string? accountFolder) =>
        (await _tools.CheckIn.CheckInAsync("dispatcher", Manager, "listening", 5, accountFolder: accountFolder, cancellationToken: Ct)).Capacity!;

    private static string CacheOf(string folder) => Path.Combine(folder, "statusline", ".usage-cache.json");

    private static void GivenClaudeReports(string folder, int percent, DateTimeOffset resetsAt) =>
        Write(CacheOf(folder), $$"""{"sevenDay":{{percent}},"sevenDayResets":{{resetsAt.ToUnixTimeMilliseconds()}}}""");

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>$10 before the refusal that sizes the limit, $16.30 this week: 163 %.</summary>
    private sealed class Telemetry : IClaudeApiRequestStore
    {
        public Task<int> AddAsync(IReadOnlyList<ClaudeApiRequest> requests, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ClaudeApiRequest>> ListAsync(string? sessionId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ClaudeApiRequest>>([Spent("before-the-refusal", Noon.AddDays(-20), 10_000_000), Spent("this-week", Noon.AddHours(-1), 16_300_000)]);

        private static ClaudeApiRequest Spent(string id, DateTimeOffset at, long micros) =>
            new(id, "s", at, "claude-opus-5-5", "high", micros, 10, 100, 1000, 100, 500, "repl_main_thread", null, null, null);
    }

    private sealed class Refusals : IAgentSessionRecordStore
    {
        public IReadOnlyList<AgentSessionRecord> All() =>
        [
            new(
                StubSessionSource.Claude("refused", null),
                new AgentSessionActivity("refused", AgentSessionKind.Claude, "env-1", "PC", [], [])
                {
                    LimitHits = [new AgentLimitHit(Noon.AddDays(-19), AgentLimitKind.Weekly, null) { ResetsAt = Noon.AddDays(-18) }]
                },
                Noon.AddDays(-19))
        ];

        public SessionRecordUpdate Save(IReadOnlyList<AgentSessionRecord> readings) => throw new NotSupportedException();
    }
}
