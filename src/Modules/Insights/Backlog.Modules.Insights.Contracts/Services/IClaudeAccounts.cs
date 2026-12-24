namespace Backlog.Modules.Insights.Contracts.Services;

/// <summary>One Claude account as the AI providers settings page edits it: the Admin API key that
/// reads its spend, and who and which workspace it reports for.</summary>
/// <param name="Id">The account's own id, stable across edits.</param>
/// <param name="DisplayName">The name the person gave it, or null.</param>
/// <param name="AdminApiKey">The Admin API key, or null while none is set.</param>
/// <param name="WorkspaceId">The workspace it reports for, or null for all.</param>
/// <param name="Actor">The Claude account it reports spend as, or null.</param>
/// <param name="ApiEndpoint">The API it calls.</param>
/// <param name="Label">What the page calls it: its name, else its actor, else its host.</param>
/// <param name="IsConfigured">Whether a key is set.</param>
/// <param name="IsBlank">Whether nothing about it has been filled in.</param>
/// <param name="LooksLikeAdminKey">Whether the key reads as an Admin API key.</param>
public sealed record ClaudeAccountSettings(
    string Id,
    string? DisplayName,
    string? AdminApiKey,
    string? WorkspaceId,
    string? Actor,
    string ApiEndpoint,
    string Label,
    bool IsConfigured,
    bool IsBlank,
    bool LooksLikeAdminKey)
{
    /// <summary>Whether two account ids name the same account.</summary>
    public static bool IsSameId(string? left, string? right) =>
        !string.IsNullOrWhiteSpace(left)
        && !string.IsNullOrWhiteSpace(right)
        && string.Equals(left.Trim(), right.Trim(), StringComparison.Ordinal);
}

/// <summary>How one step of a Claude account check came out.</summary>
public enum ClaudeAccountCheckOutcome
{
    /// <summary>Anthropic agreed.</summary>
    Passed,

    /// <summary>Anthropic refused, or could not be asked.</summary>
    Failed,

    /// <summary>Not asked: the field behind it is blank, or an earlier step failed.</summary>
    Skipped
}

/// <summary>One line of a Claude account check: what was asked, and what Anthropic said.</summary>
public sealed record ClaudeAccountCheckStep(string Subject, ClaudeAccountCheckOutcome Outcome, string Detail);

/// <summary>What "Test this account" found, one line per question; passed when nothing failed.</summary>
public sealed record ClaudeAccountCheck(IReadOnlyList<ClaudeAccountCheckStep> Steps)
{
    /// <summary>Whether no step failed.</summary>
    public bool Passed => Steps.All(step => step.Outcome != ClaudeAccountCheckOutcome.Failed);
}

/// <summary>
/// The Claude accounts Insights reads spend through, as the AI providers settings page and the
/// settings menu's badge read and write them (local ADR 0085 §5). Insights answers it over the
/// Claude settings file and the account probe in <c>Backlog.Infrastructure.Claude</c>, so the
/// page reads and writes no file of its own. Every write answers null when it was saved, else the
/// message to show.
/// </summary>
public interface IClaudeAccounts
{
    /// <summary>The accounts, at least one, in the order they were added.</summary>
    IReadOnlyList<ClaudeAccountSettings> Accounts { get; }

    /// <summary>Whether any account has a key.</summary>
    bool IsConfigured { get; }

    /// <summary>The file the accounts are kept in.</summary>
    string SettingsPath { get; }

    /// <summary>Whether the host can test an account against Anthropic.</summary>
    bool CanCheck { get; }

    /// <summary>Raised after every save.</summary>
    event Action? Changed;

    /// <summary>The account with <paramref name="id"/>, or null.</summary>
    ClaudeAccountSettings? Account(string? id);

    /// <summary>Adds a blank account.</summary>
    string? AddAccount();

    /// <summary>Forgets an account.</summary>
    string? RemoveAccount(string id);

    /// <summary>Names an account.</summary>
    string? SetDisplayName(string id, string? displayName);

    /// <summary>Sets an account's Admin API key.</summary>
    string? SetAdminApiKey(string id, string? adminApiKey);

    /// <summary>Clears an account's Admin API key.</summary>
    string? ClearAdminApiKey(string id);

    /// <summary>Sets the workspace an account reports for.</summary>
    string? SetWorkspaceId(string id, string? workspaceId);

    /// <summary>Sets the Claude account an account reports spend as.</summary>
    string? SetActor(string id, string? actor);

    /// <summary>Sets the API an account calls.</summary>
    string? SetApiEndpoint(string id, string? apiEndpoint);

    /// <summary>Asks Anthropic whether the account is set up to report anything.</summary>
    Task<ClaudeAccountCheck> CheckAsync(string id, CancellationToken cancellationToken = default);
}
