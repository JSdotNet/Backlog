using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;

namespace Backlog.Modules.Insights.Adapters.GitHub;

/// <summary>
/// Answers <see cref="ICopilotSpendSource"/> from GitHub's AI-credit usage report.
/// </summary>
/// <remarks>
/// Reads both the AI credits and the money, so no price is held; asks per month, dated to
/// its first day. <see cref="SpendReport.Allowance"/> is the discount GitHub applied. With
/// <paramref name="reads"/>, any month answering records a successful read.
/// </remarks>
internal sealed class CopilotSpendSource(IGitHubBillingClient billing, IUsageReadRecorder? reads = null) : ICopilotSpendSource
{
    /// <summary>The longest window this adapter will walk, in months. The trend asks
    /// for seven; anything past a couple of years is a caller mistake.</summary>
    private const int MaxMonths = 24;

    public async Task<InsightAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        var available = await billing.GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);

        return available.IsAvailable
            ? InsightAvailability.Available
            : InsightAvailability.Unavailable(available.Reason);
    }

    public async Task<SpendReport> GetSpendAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        string? lastRefusal = null;

        try
        {
            var report = await ReadAsync(from, to, refusal => lastRefusal = refusal, cancellationToken).ConfigureAwait(false);
            reads?.Succeeded(UsageSource.GitHub);
            return report;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Every month refused: the last refusal says why in GitHub's own words,
            // where the summary below only says that none answered.
            reads?.Failed(UsageSource.GitHub, lastRefusal ?? exception.Message);
            throw;
        }
    }

    private async Task<SpendReport> ReadAsync(
        DateOnly from,
        DateOnly to,
        Action<string> refused,
        CancellationToken cancellationToken)
    {
        var entries = new List<SpendEntry>();
        var covered = 0m;
        var read = false;

        foreach (var month in Months(from, to))
        {
            GitHubAiCreditUsage usage;
            try
            {
                usage = await billing
                    .GetAiCreditUsageAsync(month.Year, month.Month, day: null, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (GitHubException exception)
            {
                // A month GitHub will not report — before the account existed, or
                // before metered billing started — is a gap in the trend rather
                // than a failure of it. The first month that does answer proves the
                // source works.
                refused(exception.Message);
                continue;
            }
            catch (GitHubNotConfiguredException exception)
            {
                refused(exception.Message);
                continue;
            }

            read = true;

            entries.AddRange(usage.Items
                .Where(item => item.NetAmount != 0m || item.NetQuantity != 0m || item.GrossAmount != 0m)
                .Select(item => new SpendEntry(
                    month,
                    item.Model ?? item.Sku,
                    // Credits are the unit here, not tokens. Reporting them in the
                    // token column would put two different units under one heading,
                    // so the quantity is left unreported and the money speaks.
                    Tokens: null,
                    new InsightsMoney(item.NetAmount, GitHubBillingClient.Currency))));

            covered += usage.Items.Sum(item => item.DiscountAmount);
        }

        if (!read)
        {
            throw new GitHubException(
                "GitHub would not report AI-credit usage for any month in this window. A Copilot seat paid for by "
                + "an organization is billed to that organization, and reading one person's usage there needs "
                + "organization admin rights.");
        }

        return new SpendReport(
            entries,
            covered == 0m ? null : new InsightsMoney(covered, GitHubBillingClient.Currency),
            IsEstimate: false);
    }

    /// <summary>The first of each calendar month the window touches.</summary>
    private static IReadOnlyList<DateOnly> Months(DateOnly from, DateOnly to)
    {
        var months = new List<DateOnly>();
        var cursor = new DateOnly(from.Year, from.Month, 1);
        var last = new DateOnly(to.Year, to.Month, 1);

        while (cursor <= last && months.Count < MaxMonths)
        {
            months.Add(cursor);
            cursor = cursor.AddMonths(1);
        }

        return months;
    }
}
