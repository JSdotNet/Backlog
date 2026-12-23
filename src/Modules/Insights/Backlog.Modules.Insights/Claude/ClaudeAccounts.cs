using Backlog.Infrastructure.Claude;
using Backlog.Modules.Insights.Contracts.Services;

using TechnologyCheck = Backlog.Infrastructure.Claude.ClaudeAccountCheck;
using TechnologyOutcome = Backlog.Infrastructure.Claude.ClaudeCheckOutcome;

namespace Backlog.Modules.Insights.Claude;

/// <summary>
/// Insights' <see cref="IClaudeAccounts"/> over the Claude settings file and the account probe
/// (local ADR 0085 §5): the AI providers page edits the accounts the spend source reads.
/// </summary>
/// <param name="store">The Claude settings file.</param>
/// <param name="probe">The account check, or null in a host that composes none.</param>
public sealed class ClaudeAccounts(ClaudeSettingsStore store, IClaudeAccountProbe? probe = null) : IClaudeAccounts
{
    private readonly ClaudeSettingsStore _store = store ?? throw new ArgumentNullException(nameof(store));

    public IReadOnlyList<ClaudeAccountSettings> Accounts => [.. _store.Current.Accounts.Select(Settings)];

    public bool IsConfigured => _store.Current.IsConfigured;

    public string SettingsPath => _store.SettingsPath;

    public bool CanCheck => probe is not null;

    public event Action? Changed
    {
        add => _store.Changed += value;
        remove => _store.Changed -= value;
    }

    public ClaudeAccountSettings? Account(string? id) => _store.Current.Account(id) is { } account ? Settings(account) : null;

    public string? AddAccount() => _store.AddAccount();

    public string? RemoveAccount(string id) => _store.RemoveAccount(id);

    public string? SetDisplayName(string id, string? displayName) => _store.SetDisplayName(id, displayName);

    public string? SetAdminApiKey(string id, string? adminApiKey) => _store.SetAdminApiKey(id, adminApiKey);

    public string? ClearAdminApiKey(string id) => _store.ClearAdminApiKey(id);

    public string? SetWorkspaceId(string id, string? workspaceId) => _store.SetWorkspaceId(id, workspaceId);

    public string? SetActor(string id, string? actor) => _store.SetActor(id, actor);

    public string? SetApiEndpoint(string id, string? apiEndpoint) => _store.SetApiEndpoint(id, apiEndpoint);

    public async Task<Contracts.Services.ClaudeAccountCheck> CheckAsync(string id, CancellationToken cancellationToken = default)
    {
        if (probe is null || _store.Current.Account(id) is not { } account)
        {
            return new([new("Admin API key", ClaudeAccountCheckOutcome.Failed, "This host cannot test a Claude account.")]);
        }

        return Check(await probe.CheckAsync(account, cancellationToken));
    }

    private static ClaudeAccountSettings Settings(ClaudeAccount account) => new(
        account.Id,
        account.DisplayName,
        account.AdminApiKey,
        account.WorkspaceId,
        account.Actor,
        account.ApiEndpoint,
        account.Label,
        account.IsConfigured,
        account.IsBlank,
        account.LooksLikeAdminKey);

    private static Contracts.Services.ClaudeAccountCheck Check(TechnologyCheck check) =>
        new([.. check.Steps.Select(step => new Contracts.Services.ClaudeAccountCheckStep(step.Subject, Outcome(step.Outcome), step.Detail))]);

    private static ClaudeAccountCheckOutcome Outcome(TechnologyOutcome outcome) => outcome switch
    {
        TechnologyOutcome.Passed => ClaudeAccountCheckOutcome.Passed,
        TechnologyOutcome.Failed => ClaudeAccountCheckOutcome.Failed,
        _ => ClaudeAccountCheckOutcome.Skipped,
    };
}
