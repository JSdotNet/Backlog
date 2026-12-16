using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.SharedKernel;

namespace Backlog.Modules.Factory.Autonomy;

/// <summary>
/// A repository's autonomy record and its level change (local ADR 0081 §1 and §3).
/// <list type="bullet">
/// <item>A repository with no saved record reads <see cref="AutonomyRecord.Default"/>:
/// Assisted, the default limits, every switch on.</item>
/// <item>Raising goes one level at a time. It is refused, before anything is asked, while a
/// precondition of the next level is missing — the committed ceiling for every level, and a
/// daily budget, required pull request checks, branch protection and protected paths for
/// Factory and Dark. Then Windows Hello is asked every time
/// (<see cref="IUserConsent.VerifyEveryTimeAsync"/>, as ADR 0058 §6 asks for allowing an agent),
/// and only a confirmation writes.</item>
/// <item>Lowering goes to any lower level at once, with no confirmation.</item>
/// </list>
/// Who changed the record is the caller's label; when is this class's clock. A raise and a lower
/// stamp <see cref="AutonomyRecord.LevelSetAt"/> as well, which a replica's lower is weighed
/// against (<see cref="AutonomyReplicas"/>); a settings save does not.
/// <para>
/// The policy — limits, switches, reviewer and auto-merge — is the repository's committed
/// <c>.devbook/factory.json</c> once one was read (devbook ADR 0099 as amended): every record this
/// class answers carries the policy of the last file read, so a raise, the ship flow and the
/// merge queue all go by what the repository commits. The level and the protected paths are
/// always the record's own.
/// </para>
/// </summary>
public sealed class FactoryAutonomy : IFactoryAutonomy, IAutonomyLevelChanges
{
    /// <summary>The longest budget text a record keeps.</summary>
    public const int MaxBudgetLength = 64;

    /// <summary>The most protected paths a record keeps.</summary>
    public const int MaxProtectedPaths = 100;

    /// <summary>The longest protected path a record keeps.</summary>
    public const int MaxProtectedPathLength = 260;

    private readonly IFactoryAutonomyStore _store;
    private readonly IAutonomyRepositoryFactsSource _facts;
    private readonly IUserConsent _consent;
    private readonly TimeProvider _time;
    private readonly IFactoryLocalStore? _files;

    /// <param name="store">The autonomy records.</param>
    /// <param name="facts">What a raise reads from the default branch.</param>
    /// <param name="consent">Windows Hello.</param>
    /// <param name="time">The clock.</param>
    /// <param name="files">Where the last <c>.devbook/factory.json</c> read is kept, whose policy
    /// every answered record carries; null keeps the record's own.</param>
    public FactoryAutonomy(
        IFactoryAutonomyStore store,
        IAutonomyRepositoryFactsSource facts,
        IUserConsent consent,
        TimeProvider? time = null,
        IFactoryLocalStore? files = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(consent);

        _store = store;
        _facts = facts;
        _consent = consent;
        _time = time ?? TimeProvider.System;
        _files = files;
    }

    /// <inheritdoc />
    public AutonomyRecord Get(string repositoryAlias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        return Overlaid(_store.Read(repositoryAlias) ?? AutonomyRecord.Default(repositoryAlias));
    }

    /// <summary>
    /// <paramref name="record"/> with the policy of the repository's last <c>.devbook/factory.json</c>
    /// read — its defaults where the file leaves a field out — or as it is when no file was read,
    /// the repository commits none, or the file is not JSON.
    /// </summary>
    private AutonomyRecord Overlaid(AutonomyRecord record)
    {
        if (_files?.Read(record.RepositoryAlias)?.LastRead is not { Text: { } text, Source: FactoryConfigurationSource.Clone or FactoryConfigurationSource.DefaultBranch })
        {
            return record;
        }

        try
        {
            return JsonNode.Parse(text) is JsonObject file ? AutonomyPolicy.From(file).ApplyTo(record) : record;
        }
        catch (JsonException)
        {
            return record;
        }
    }

    /// <inheritdoc />
    public async Task<AutonomyPreconditions> CheckAsync(string repositoryAlias, AutonomyLevel target, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        var facts = await _facts.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        return Preconditions(Get(repositoryAlias), facts, target);
    }

    /// <summary>
    /// What <paramref name="target"/> needs of <paramref name="record"/> and
    /// <paramref name="facts"/>. An unread ceiling allows no more than
    /// <see cref="AutonomyLevels.DefaultCeiling"/>, and an unread fact is not met.
    /// </summary>
    public static AutonomyPreconditions Preconditions(AutonomyRecord record, AutonomyRepositoryFacts facts, AutonomyLevel target)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(facts);

        var checks = new List<AutonomyPreconditionCheck>
        {
            new(AutonomyPrecondition.Ceiling, target <= (facts.Ceiling ?? AutonomyLevels.DefaultCeiling)),
        };

        if (target >= AutonomyLevel.Factory)
        {
            checks.Add(new(AutonomyPrecondition.DailyBudget, !string.IsNullOrWhiteSpace(record.Limits.DailyBudget)));
            checks.Add(new(AutonomyPrecondition.RequiredPullRequestChecks, facts.RequiredPullRequestChecks == true));
            checks.Add(new(AutonomyPrecondition.BranchProtection, facts.BranchProtection == true));
            checks.Add(new(AutonomyPrecondition.ProtectedPaths, record.ProtectedPaths.Count > 0));
        }

        return new AutonomyPreconditions(target, facts.Ceiling, checks);
    }

    /// <inheritdoc />
    public AutonomySettingsResult SaveSettings(
        string repositoryAlias,
        AutonomyLimits limits,
        AutonomySwitches switches,
        AutonomyReviewer reviewer,
        bool autoMerge,
        IReadOnlyList<string> protectedPaths,
        string by)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(switches);
        ArgumentNullException.ThrowIfNull(reviewer);
        ArgumentNullException.ThrowIfNull(protectedPaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);

        limits = limits with { DailyBudget = Trimmed(limits.DailyBudget), ItemCap = Trimmed(limits.ItemCap) };
        string[] paths = [.. protectedPaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Trim())
            .Distinct(StringComparer.Ordinal)];

        var problems = Problems(limits, switches, reviewer, paths);
        if (problems.Count > 0) return new AutonomySettingsResult(false, Get(repositoryAlias), problems);

        var record = _store.Update(repositoryAlias, held =>
        {
            var current = held ?? AutonomyRecord.Default(repositoryAlias);
            var next = current with
            {
                Limits = limits,
                Switches = switches,
                Reviewer = reviewer,
                AutoMerge = autoMerge,
                ProtectedPaths = paths,
            };

            return held is not null && SameSettings(held, next)
                ? null
                : next with { By = by, UpdatedAt = Stamp(current) };
        });

        return new AutonomySettingsResult(true, record is null ? Get(repositoryAlias) : Overlaid(record), []);
    }

    /// <inheritdoc />
    public async Task<AutonomyChangeResult> RaiseAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);

        var held = Get(repositoryAlias);
        if (held.Level == AutonomyLevel.Dark) return new AutonomyChangeResult(AutonomyChangeOutcome.AtTop, held);

        var from = held.Level;
        var target = from + 1;
        var facts = await _facts.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        var preconditions = Preconditions(held, facts, target);
        if (preconditions.Missing.Count > 0)
        {
            return new AutonomyChangeResult(AutonomyChangeOutcome.PreconditionMissing, held, preconditions);
        }

        var consent = await _consent.VerifyEveryTimeAsync(
            $"Raise the autonomy of {repositoryAlias} from {AutonomyLevels.Name(from)} to {AutonomyLevels.Name(target)}.",
            cancellationToken).ConfigureAwait(false);

        if (consent != UserConsentOutcome.Verified)
        {
            return new AutonomyChangeResult(
                consent == UserConsentOutcome.NotAvailable ? AutonomyChangeOutcome.ConsentUnavailable : AutonomyChangeOutcome.ConsentDeclined,
                Get(repositoryAlias),
                preconditions);
        }

        var outcome = AutonomyChangeOutcome.Raised;
        var record = _store.Update(repositoryAlias, current =>
        {
            current ??= AutonomyRecord.Default(repositoryAlias);

            // The person confirmed a raise from one level to the next on a record that met every
            // precondition. A lower, another raise, or a settings save that cleared the budget or
            // the protected paths while Windows Hello was asking changes what that was for.
            if (current.Level != from || Preconditions(Overlaid(current), facts, target).Missing.Count > 0)
            {
                outcome = AutonomyChangeOutcome.ChangedMeanwhile;
                return null;
            }

            var stamp = Stamp(current);
            return current with { Level = target, LevelSetAt = stamp, By = by, UpdatedAt = stamp };
        });

        return new AutonomyChangeResult(outcome, record is null ? Get(repositoryAlias) : Overlaid(record), preconditions);
    }

    /// <inheritdoc />
    public AutonomyChangeResult Lower(string repositoryAlias, AutonomyLevel target, string by)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        if (!Enum.IsDefined(target)) throw new ArgumentOutOfRangeException(nameof(target), target, null);

        var outcome = AutonomyChangeOutcome.Lowered;
        var record = _store.Update(repositoryAlias, held =>
        {
            var current = held ?? AutonomyRecord.Default(repositoryAlias);
            if (target >= current.Level)
            {
                outcome = AutonomyChangeOutcome.NotLower;
                return null;
            }

            // A lower travels to the other devices and applies there, being set after their
            // levels, so a higher level shown as another device's no longer stands.
            var stamp = Stamp(current);
            var elsewhere = current.OtherDeviceLevelSetAt < stamp
                ? (Level: (AutonomyLevel?)null, SetAt: (DateTimeOffset?)null)
                : (Level: current.OtherDeviceLevel, SetAt: current.OtherDeviceLevelSetAt);
            return current with
            {
                Level = target,
                LevelSetAt = stamp,
                By = by,
                UpdatedAt = stamp,
                OtherDeviceLevel = elsewhere.Level,
                OtherDeviceLevelSetAt = elsewhere.SetAt,
            };
        });

        return new AutonomyChangeResult(outcome, record is null ? Get(repositoryAlias) : Overlaid(record));
    }

    /// <summary>Now, or one tick past the record's last change when the clock has not moved, so
    /// two changes always order.</summary>
    private DateTimeOffset Stamp(AutonomyRecord current)
    {
        var now = _time.GetUtcNow();
        return now <= current.UpdatedAt ? current.UpdatedAt.AddTicks(1) : now;
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static bool SameSettings(AutonomyRecord a, AutonomyRecord b) =>
        a.Limits == b.Limits
        && a.Switches == b.Switches
        && a.Reviewer == b.Reviewer
        && a.AutoMerge == b.AutoMerge
        && a.ProtectedPaths.SequenceEqual(b.ProtectedPaths, StringComparer.Ordinal);

    /// <summary>Every setting of <paramref name="record"/> outside what devbook's factory
    /// contract's autonomy shape allows — what a record another device sent is held to before it
    /// is taken.</summary>
    public static IReadOnlyList<string> Problems(AutonomyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return Problems(record.Limits, record.Switches, record.Reviewer, record.ProtectedPaths);
    }

    /// <summary>Every value outside what devbook's factory contract's autonomy shape
    /// allows.</summary>
    private static List<string> Problems(AutonomyLimits limits, AutonomySwitches switches, AutonomyReviewer reviewer, IReadOnlyList<string> paths)
    {
        var problems = new List<string>();

        if (limits.DailyBudget?.Length > MaxBudgetLength) problems.Add($"The daily budget is longer than {MaxBudgetLength} characters.");
        if (limits.ItemCap?.Length > MaxBudgetLength) problems.Add($"The per-item cap is longer than {MaxBudgetLength} characters.");
        if (limits.AgentsAtOnce < 1) problems.Add("Agents at once must be at least 1.");
        if (limits.OpenPullRequests < 1) problems.Add("Pull requests in flight must be at least 1.");
        if (limits.MergesPerDay < 0) problems.Add("Merges per day cannot be negative.");
        if (limits.PauseAfterFailures < 1) problems.Add("Pause after failures must be at least 1.");
        if (switches.SpotCheckShare is < 0 or > 100) problems.Add("The spot-check share must be between 0% and 100%.");
        if (reviewer.Provider != AutonomyReviewer.OtherThanBuilder) problems.Add($"The reviewer's provider must be {AutonomyReviewer.OtherThanBuilder}.");
        if (reviewer.IfUnavailable != AutonomyReviewer.Wait) problems.Add($"Without a reviewer a run must {AutonomyReviewer.Wait}.");
        if (paths.Count > MaxProtectedPaths) problems.Add($"At most {MaxProtectedPaths} protected paths.");
        if (paths.Any(path => path.Length > MaxProtectedPathLength)) problems.Add($"A protected path is longer than {MaxProtectedPathLength} characters.");

        return problems;
    }
}
