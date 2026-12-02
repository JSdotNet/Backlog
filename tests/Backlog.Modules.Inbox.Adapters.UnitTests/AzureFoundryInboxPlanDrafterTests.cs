using Backlog.Infrastructure.AzureFoundry;
using Backlog.Modules.Inbox.Adapters.AzureFoundry;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Inbox.Adapters.UnitTests;

/// <summary>
/// The adapter between the Inbox's plan-drafter port and the Foundry client.
/// Two translations and one property: the DTO becomes the client's request,
/// a thrown <see cref="AzureFoundryException"/> becomes the Inbox's
/// <c>inbox.plan.failed</c>, and availability is read off the settings store
/// so "Create plan" can be disabled with a reason rather than fail on click.
/// </summary>
public sealed class AzureFoundryInboxPlanDrafterTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-foundry-drafter");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Unconfigured_settings_read_as_unavailable_with_a_reason_that_points_at_settings()
    {
        var drafter = new AzureFoundryInboxPlanDrafter(new StubChatClient(), new AzureFoundrySettingsStore(NewSettingsPath()));

        Assert.False(drafter.IsAvailable);
        Assert.Equal("Configure Azure Foundry in Settings to create plans.", drafter.UnavailableReason);
    }

    /// <summary>Read live, not captured at construction: a key entered in
    /// Settings enables the control without a restart.</summary>
    [Fact]
    public void Configuring_settings_makes_the_drafter_available_without_a_new_instance()
    {
        var settings = new AzureFoundrySettingsStore(NewSettingsPath());
        var drafter = new AzureFoundryInboxPlanDrafter(new StubChatClient(), settings);
        Assert.False(drafter.IsAvailable);

        settings.SetConnection("https://foundry.example.com", "chat", "secret", "2024-10-21");

        Assert.True(drafter.IsAvailable);
        Assert.Null(drafter.UnavailableReason);
    }

    [Fact]
    public async Task The_item_is_handed_to_the_client_fact_for_fact_and_the_plan_comes_back()
    {
        var chat = new StubChatClient { Plan = "# Step one\n`prompt` `!ready` `#fix-login` `id:step-1` `effort:2`\n\nDo it." };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());
        var itemId = Guid.NewGuid();

        var result = await drafter.DraftAsync(
            new InboxPlanDraftRequestDto(itemId, "Fix the login page", "The login page 500s.", "https://example.com/bug", "article", ["auth"], ["acme/web"], "fix-login"),
            TestContext.Current.CancellationToken);

        var ok = Assert.IsType<Ok<InboxPlanDraftDto>>(result.Value);
        Assert.Equal(chat.Plan, ok.Value.PlanMarkdown);

        var request = Assert.Single(chat.Requests);
        Assert.Equal("Fix the login page", request.ItemTitle);
        Assert.Equal("The login page 500s.", request.ItemContent);
        Assert.Equal("https://example.com/bug", request.SourceUrl);
        Assert.Equal("article", request.KindSlug);
        Assert.Equal(["auth"], request.Tags);
        Assert.Equal(["acme/web"], request.Repositories);
        Assert.Equal("fix-login", request.PlanTag);
    }

    [Fact]
    public async Task A_batch_is_handed_to_the_client_item_for_item_under_its_id()
    {
        var chat = new StubChatClient { Plan = "# A\n`prompt`" };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());
        var first = Guid.NewGuid();

        await drafter.DraftAsync(
            new InboxPlanDraftRequestDto(Guid.Empty, "inbox-batch-1a2b3c4d", "", null, "batch", [], ["acme/web"], "inbox-batch-1a2b3c4d",
                [new InboxPlanDraftBatchItemDto(first, "Set up the pipeline", "Build it.", "https://example.com", "article", ["acme/web"])]),
            TestContext.Current.CancellationToken);

        var item = Assert.Single(Assert.Single(chat.Requests).Batch!);
        Assert.Equal(new AzureFoundryPlanBatchItem(first.ToString("D"), "Set up the pipeline", "Build it.", "https://example.com", "article", item.Repositories), item);
        Assert.Equal(["acme/web"], item.Repositories);
    }

    [Fact]
    public async Task A_single_item_request_carries_no_batch()
    {
        var chat = new StubChatClient { Plan = "# A\n`prompt`" };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());

        await drafter.DraftAsync(
            new InboxPlanDraftRequestDto(Guid.NewGuid(), "Fix the login page", "", null, "text", [], [], "fix-login"),
            TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single(chat.Requests).Batch);
    }

    [Fact]
    public async Task A_client_failure_comes_back_as_a_failed_result_carrying_the_clients_words()
    {
        var chat = new StubChatClient { Failure = new AzureFoundryException("Azure Foundry returned 503: busy") };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());

        var result = await drafter.DraftAsync(
            new InboxPlanDraftRequestDto(Guid.NewGuid(), "Fix the login page", "", null, "text", [], [], "fix-login"),
            TestContext.Current.CancellationToken);

        var error = Assert.IsType<Error>(result.Value);
        Assert.Equal("inbox.plan.failed", error.Code);
        Assert.Equal("Azure Foundry returned 503: busy", error.Message);
        Assert.Equal(ErrorType.Failure, error.Type);
    }

    /// <summary>A refused or unresolved endpoint is what HttpClient throws
    /// rather than answers; the pane shows it like any other failed plan
    /// instead of losing the circuit.</summary>
    [Fact]
    public async Task An_unreachable_endpoint_comes_back_as_a_failed_result_naming_the_transport_error()
    {
        var chat = new StubChatClient { Failure = new HttpRequestException("No connection could be made because the target machine actively refused it.") };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());

        var result = await drafter.DraftAsync(
            new InboxPlanDraftRequestDto(Guid.NewGuid(), "Fix the login page", "", null, "text", [], [], "fix-login"),
            TestContext.Current.CancellationToken);

        var error = Assert.IsType<Error>(result.Value);
        Assert.Equal("inbox.plan.failed", error.Code);
        Assert.Equal("Could not reach Azure Foundry: No connection could be made because the target machine actively refused it.", error.Message);
        Assert.Equal(ErrorType.Failure, error.Type);
    }

    /// <summary>HttpClient reports its own timeout as a cancellation on a
    /// token the caller never cancelled. That is a bad answer, not a request
    /// to stop.</summary>
    [Fact]
    public async Task A_timeout_comes_back_as_a_failed_result_when_the_caller_did_not_cancel()
    {
        var chat = new StubChatClient { Failure = new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.") };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());
        using var callerCancellation = new CancellationTokenSource();

        var result = await drafter.DraftAsync(
            new InboxPlanDraftRequestDto(Guid.NewGuid(), "Fix the login page", "", null, "text", [], [], "fix-login"),
            callerCancellation.Token);

        var error = Assert.IsType<Error>(result.Value);
        Assert.Equal("inbox.plan.failed", error.Code);
        Assert.Equal("Azure Foundry did not answer before the request timed out.", error.Message);
        Assert.Equal(ErrorType.Failure, error.Type);
    }

    /// <summary>The caller's own cancellation is not dressed up as a failed
    /// plan: it propagates so whoever asked can tell they stopped it.</summary>
    [Fact]
    public async Task The_callers_cancellation_propagates()
    {
        using var callerCancellation = new CancellationTokenSource();
        await callerCancellation.CancelAsync();
        var chat = new StubChatClient { Failure = new OperationCanceledException(callerCancellation.Token) };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());

        await Assert.ThrowsAsync<OperationCanceledException>(() => drafter.DraftAsync(
            new InboxPlanDraftRequestDto(Guid.NewGuid(), "Fix the login page", "", null, "text", [], [], "fix-login"),
            callerCancellation.Token));
    }

    /// <summary>Only the client's own exception and the transport's are bad
    /// answers. Anything else is a bug and is not dressed up as one.</summary>
    [Fact]
    public async Task Any_other_exception_is_left_to_surface()
    {
        var chat = new StubChatClient { Failure = new InvalidOperationException("boom") };
        var drafter = new AzureFoundryInboxPlanDrafter(chat, ConfiguredSettings());

        await Assert.ThrowsAsync<InvalidOperationException>(() => drafter.DraftAsync(
            new InboxPlanDraftRequestDto(Guid.NewGuid(), "Fix the login page", "", null, "text", [], [], "fix-login"),
            TestContext.Current.CancellationToken));
    }

    private AzureFoundrySettingsStore ConfiguredSettings()
    {
        var settings = new AzureFoundrySettingsStore(NewSettingsPath());
        settings.SetConnection("https://foundry.example.com", "chat", "secret", "2024-10-21");
        return settings;
    }

    private string NewSettingsPath() => _temp.Combine(Guid.NewGuid().ToString("n"), "azure-foundry.json");

    // Differs from StubAzureFoundryChatClient: answers plan drafts, or the failure it was given.
    private sealed class StubChatClient : IAzureFoundryChatClient
    {
        public string Plan { get; init; } = "# Step one\n`prompt` `!ready` `#plan` `id:step-1` `effort:2`\n\nDo it.";

        public Exception? Failure { get; init; }

        public List<AzureFoundryPlanRequest> Requests { get; } = [];

        public Task<AzureFoundryChatResponse> AskAsync(AzureFoundryChatRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The drafter never asks a question.");

        public Task<AzureFoundryPlanResponse> DraftPlanAsync(AzureFoundryPlanRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            if (Failure is not null) throw Failure;
            return Task.FromResult(new AzureFoundryPlanResponse(Plan));
        }
    }
}
