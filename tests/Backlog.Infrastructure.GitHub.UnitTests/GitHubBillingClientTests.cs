using Backlog.Infrastructure.GitHub;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// The AI-credit usage report, and the two-endpoint fallback that decides where a
/// person's Copilot spend is actually recorded.
/// </summary>
public class GitHubBillingClientTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-billing-tests");

    private const string OneModel = """
        {
          "usageItems": [
            {
              "product": "copilot",
              "sku": "copilot_ai_credit",
              "model": "gpt-5",
              "unitType": "credit",
              "pricePerUnit": 0.04,
              "grossQuantity": 300,
              "grossAmount": 12.0,
              "discountQuantity": 200,
              "discountAmount": 8.0,
              "netQuantity": 100,
              "netAmount": 4.0
            }
          ]
        }
        """;

    /// <summary>
    /// These endpoints do not exist on the version the rest of the app calls, and a
    /// wrong version answers 404 — which reads like a missing resource rather than a
    /// missing version, and is the failure this pins down.
    /// </summary>
    [Fact]
    public async Task Billing_is_read_on_the_version_the_billing_endpoints_live_on()
    {
        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);

        _ = await Client(transport).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("2026-03-10", transport.ApiVersions);
    }

    [Fact]
    public async Task Net_figures_are_read_rather_than_gross_ones()
    {
        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);

        var usage = await Client(transport).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        var item = Assert.Single(usage.Items);

        // Net is what was charged; gross is before the plan's included credits are
        // applied, so reporting gross would bill you for what the subscription paid.
        Assert.Equal(4.0m, usage.NetAmount);
        Assert.Equal(100m, usage.NetQuantity);
        Assert.Equal(12.0m, item.GrossAmount);
        Assert.Equal(8.0m, item.DiscountAmount);
        Assert.Equal("gpt-5", item.Model);
    }

    /// <summary>Billing payloads have been seen with amounts as strings as well as
    /// numbers, and a silent zero would be indistinguishable from a quiet month.</summary>
    [Fact]
    public async Task An_amount_reported_as_a_string_is_still_read_as_money()
    {
        var transport = new RoutingTransport().Returns("/ai_credit/usage", """
            { "usageItems": [ { "model": "gpt-5", "netAmount": "4.25", "netQuantity": "106" } ] }
            """);

        var usage = await Client(transport).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4.25m, usage.NetAmount);
        Assert.Equal(106m, usage.NetQuantity);
    }

    [Fact]
    public async Task A_personal_plan_is_read_from_the_user_endpoint_and_the_organization_is_never_asked()
    {
        var transport = new RoutingTransport().Returns("users/jsdotnet/settings/billing/ai_credit/usage", OneModel);

        var usage = await Client(transport).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(GitHubBillingScope.PersonalAccount, usage.Scope);
        Assert.Equal(0, transport.CallsTo("organizations/"));
    }

    /// <summary>
    /// A month with no usage on a personal plan is a real answer — you used nothing —
    /// and must not fall through to an organization's figures, which would report
    /// somebody else's spend as yours.
    /// </summary>
    [Fact]
    public async Task An_empty_personal_report_ends_the_search_rather_than_falling_through()
    {
        var transport = new RoutingTransport()
            .Returns("users/jsdotnet/settings/billing/ai_credit/usage", """{ "usageItems": [] }""")
            .Returns("organizations/", OneModel);

        var usage = await Client(transport).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(usage.Items);
        Assert.Equal(GitHubBillingScope.PersonalAccount, usage.Scope);
        Assert.Equal(0, transport.CallsTo("organizations/"));
    }

    /// <summary>
    /// A seat an organization pays for is billed to that organization and does not
    /// appear on the user endpoint at all, so a refusal there is what makes the
    /// organization endpoint worth asking.
    /// </summary>
    [Fact]
    public async Task An_organization_billed_seat_is_read_from_the_organization_endpoint_filtered_to_the_login()
    {
        var transport = new RoutingTransport()
            .Refuses("users/jsdotnet/settings/billing")
            .Returns("organizations/JSdotNet/settings/billing/ai_credit/usage", OneModel);

        var usage = await Client(transport).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(GitHubBillingScope.Organization, usage.Scope);
        Assert.Equal(4.0m, usage.NetAmount);
        Assert.Contains(transport.Paths, path => path.Contains("user=jsdotnet", StringComparison.Ordinal));
    }

    /// <summary>
    /// For an organization owned by an enterprise, GitHub refuses the per-user filter
    /// to organization admins and only answers it at enterprise level. A dashboard
    /// showing nothing spent would be making a claim, so the client says what
    /// happened instead.
    /// </summary>
    [Fact]
    public async Task Both_endpoints_refusing_says_so_rather_than_reporting_nothing_spent()
    {
        var transport = new RoutingTransport()
            .Refuses("users/")
            .Refuses("organizations/");

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => Client(transport).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("enterprise", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("admin", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task With_no_organization_configured_the_message_says_that_instead()
    {
        var transport = new RoutingTransport().Refuses("users/");

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => Client(transport, repositories: null).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("no organization is configured", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_day_is_asked_for_only_when_one_is_wanted()
    {
        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);

        _ = await Client(transport).GetAiCreditUsageAsync(2026, 8, day: 12, TestContext.Current.CancellationToken);

        Assert.Contains(transport.Paths, path => path.Contains("day=12", StringComparison.Ordinal));

        var monthOnly = new RoutingTransport().Returns("/ai_credit/usage", OneModel);
        _ = await Client(monthOnly).GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain(monthOnly.Paths, path => path.Contains("day=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_an_identity_there_is_no_account_to_read_billing_for()
    {
        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);
        var client = new GitHubBillingClient(transport, new StubIdentity(null), Settings("JSdotNet/Backlog"));

        var availability = await client.GetAvailabilityAsync(TestContext.Current.CancellationToken);

        Assert.False(availability.IsAvailable);
        Assert.Contains("who you are signed in as", availability.Reason, StringComparison.Ordinal);

        _ = await Assert.ThrowsAsync<GitHubNotConfiguredException>(() => client.GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_unreachable_transport_explains_itself_rather_than_throwing()
    {
        var availability = await Client(new RoutingTransport { Available = false }).GetAvailabilityAsync(TestContext.Current.CancellationToken);

        Assert.False(availability.IsAvailable);
        Assert.Contains("gh auth login", availability.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two GitHub accounts are two Copilot bills. Each configured login is read on
    /// its own user endpoint and the items are added up; the signed-in login is not
    /// read twice when it is also configured.
    /// </summary>
    [Fact]
    public async Task Every_configured_account_is_read_once_and_the_bills_are_added_up()
    {
        var transport = new RoutingTransport()
            .Returns("users/jsdotnet/settings/billing/ai_credit/usage", OneModel)
            .Returns("users/j-schepers_innobv/settings/billing/ai_credit/usage", """
                { "usageItems": [ { "model": "claude-sonnet-4", "netAmount": 2.5, "netQuantity": 50 } ] }
                """);

        var settings = Settings("JSdotNet/Backlog", accounts: ["JSdotNet", "j-schepers_innobv"]);
        var client = new GitHubBillingClient(transport, new StubIdentity("jsdotnet"), settings);

        var usage = await client.GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, usage.Items.Count);
        Assert.Equal(6.5m, usage.NetAmount);
        Assert.Equal(GitHubBillingScope.PersonalAccount, usage.Scope);
        Assert.Equal(1, transport.CallsTo("users/jsdotnet/"));
        Assert.Equal(1, transport.CallsTo("users/j-schepers_innobv/"));

        var availability = await client.GetAvailabilityAsync(TestContext.Current.CancellationToken);
        Assert.Contains("j-schepers_innobv", availability.Reason, StringComparison.Ordinal);
    }

    /// <summary>One account GitHub will not report is a gap in the sum, not a reason
    /// to blank the account it will.</summary>
    [Fact]
    public async Task An_account_github_refuses_leaves_the_others_figures_standing()
    {
        var transport = new RoutingTransport()
            .Returns("users/jsdotnet/settings/billing/ai_credit/usage", OneModel)
            .Refuses("users/j-schepers_innobv/")
            .Refuses("organizations/");

        var settings = Settings("JSdotNet/Backlog", accounts: ["j-schepers_innobv"]);
        var client = new GitHubBillingClient(transport, new StubIdentity("jsdotnet"), settings);

        var usage = await client.GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4.0m, usage.NetAmount);
    }

    /// <summary>A machine with no <c>gh</c> but a configured account still has a
    /// login to read billing for.</summary>
    [Fact]
    public async Task A_configured_account_is_read_even_when_nobody_is_signed_in()
    {
        var transport = new RoutingTransport().Returns("users/j-schepers_innobv/settings/billing/ai_credit/usage", OneModel);
        var settings = Settings("JSdotNet/Backlog", accounts: ["j-schepers_innobv"]);
        var client = new GitHubBillingClient(transport, new StubIdentity(null), settings);

        Assert.True((await client.GetAvailabilityAsync(TestContext.Current.CancellationToken)).IsAvailable);

        var usage = await client.GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4.0m, usage.NetAmount);
    }

    // --- The month cache ------------------------------------------------------

    /// <summary>Today, for these tests: the 20th of September. August ended more
    /// than three days ago and is settled; September is still running.</summary>
    private static readonly DateTimeOffset Today = new(2026, 9, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_settled_month_already_in_the_cache_is_not_fetched_again()
    {
        var months = new RememberingMonths();
        months.Write("jsdotnet", 2026, 8, new GitHubAiCreditUsage(
            [new GitHubAiCreditUsageItem("copilot", "sku", "gpt-5", "credit", 0.04m, 300, 12m, 200, 8m, 100, 4m)],
            GitHubBillingScope.PersonalAccount));

        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);

        var usage = await Client(transport, months: months, now: Today)
            .GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4.0m, usage.NetAmount);
        Assert.Equal(GitHubBillingScope.PersonalAccount, usage.Scope);
        Assert.Equal(0, transport.CallsTo("/ai_credit/usage"));
    }

    [Fact]
    public async Task A_settled_month_read_from_GitHub_is_remembered_for_next_time()
    {
        var months = new RememberingMonths();
        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);

        _ = await Client(transport, months: months, now: Today)
            .GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        var remembered = months.TryRead("jsdotnet", 2026, 8);
        Assert.NotNull(remembered);
        Assert.Equal(4.0m, remembered.NetAmount);
    }

    /// <summary>
    /// The month that is still running is asked for every time and never written,
    /// however many times it is read: a figure that moves every hour must not be
    /// frozen at whatever it had reached.
    /// </summary>
    [Fact]
    public async Task The_running_month_is_fetched_every_time_and_never_remembered()
    {
        var months = new RememberingMonths();
        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);
        var client = Client(transport, months: months, now: Today);

        _ = await client.GetAiCreditUsageAsync(2026, 9, cancellationToken: TestContext.Current.CancellationToken);
        _ = await client.GetAiCreditUsageAsync(2026, 9, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, transport.CallsTo("/ai_credit/usage"));
        Assert.Null(months.TryRead("jsdotnet", 2026, 9));
    }

    /// <summary>The month just ended is not settled until GitHub has had a few days
    /// to close it out: on the 2nd of September, August is still fetched.</summary>
    [Fact]
    public async Task The_month_just_ended_is_not_settled_until_the_grace_days_have_passed()
    {
        var months = new RememberingMonths();
        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);

        _ = await Client(transport, months: months, now: new DateTimeOffset(2026, 9, 2, 9, 0, 0, TimeSpan.Zero))
            .GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, transport.CallsTo("/ai_credit/usage"));
        Assert.Null(months.TryRead("jsdotnet", 2026, 8));
    }

    /// <summary>A single day of a settled month is a different report from the
    /// month, and goes to GitHub rather than being answered with the month.</summary>
    [Fact]
    public async Task A_single_day_bypasses_the_month_cache()
    {
        var months = new RememberingMonths();
        months.Write("jsdotnet", 2026, 8, GitHubAiCreditUsage.Empty);

        var transport = new RoutingTransport().Returns("/ai_credit/usage", OneModel);

        var usage = await Client(transport, months: months, now: Today)
            .GetAiCreditUsageAsync(2026, 8, day: 12, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4.0m, usage.NetAmount);
        Assert.Equal(1, transport.CallsTo("/ai_credit/usage"));
    }

    /// <summary>Per login: a second account's month is its own entry, and the
    /// signed-in login's remembered month does not answer for it.</summary>
    [Fact]
    public async Task Each_login_has_its_own_remembered_month()
    {
        var months = new RememberingMonths();
        months.Write("jsdotnet", 2026, 8, GitHubAiCreditUsage.Empty);

        var transport = new RoutingTransport().Returns("users/j-schepers_innobv/", OneModel);
        var settings = Settings("JSdotNet/Backlog", accounts: ["j-schepers_innobv"]);
        var client = new GitHubBillingClient(transport, new StubIdentity("jsdotnet"), settings, months, new FakeTimeProvider(Today));

        var usage = await client.GetAiCreditUsageAsync(2026, 8, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4.0m, usage.NetAmount);
        Assert.Equal(1, transport.CallsTo("/ai_credit/usage"));
        Assert.NotNull(months.TryRead("j-schepers_innobv", 2026, 8));
    }

    private GitHubBillingClient Client(RoutingTransport transport, IAiCreditUsageCache months, DateTimeOffset now) =>
        new(transport, new StubIdentity("jsdotnet"), Settings("JSdotNet/Backlog"), months, new FakeTimeProvider(now));

    /// <summary>The month cache, in memory: what is pinned here is the client's use
    /// of the port, and the disk is the file-system project's test.</summary>
    private sealed class RememberingMonths : IAiCreditUsageCache
    {
        private readonly Dictionary<string, GitHubAiCreditUsage> _entries = [];

        public GitHubAiCreditUsage? TryRead(string login, int year, int month) =>
            _entries.GetValueOrDefault($"{login.ToLowerInvariant()}/{year}-{month}");

        public void Write(string login, int year, int month, GitHubAiCreditUsage usage) =>
            _entries[$"{login.ToLowerInvariant()}/{year}-{month}"] = usage;

        public void Forget() => _entries.Clear();
    }

    public void Dispose()
    {
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }

    private GitHubBillingClient Client(RoutingTransport transport, string? repositories = "JSdotNet/Backlog") =>
        new(transport, new StubIdentity("jsdotnet"), Settings(repositories));

    private GitHubSettingsStore Settings(string? repositories, IReadOnlyList<string>? accounts = null)
    {
        var path = _temp.Combine(Guid.NewGuid().ToString("N"), "github.json");
        var store = new GitHubSettingsStore(path);

        if (accounts is { Count: > 0 })
        {
            Assert.IsType<Ok>(store.SetAccounts(accounts.Select(login => new GitHubAccount(login)
            {
                Credential = GitHubCredentialKind.PersonalAccessToken,
                Token = $"ghp_{login}"
            })).Value);
        }

        if (repositories is null) return store;

        var (parsed, errors) = GitHubSettings.ParseText(repositories);
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(parsed).Value);

        return store;
    }

    private sealed class StubIdentity(string? login) : IGitHubIdentityClient
    {
        public Task<string?> GetLoginAsync(CancellationToken cancellationToken = default) => Task.FromResult(login);
    }
}
