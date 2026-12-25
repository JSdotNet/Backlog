using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Extensions;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.UI;
using Backlog.SharedKernel;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory's page left and opened again while the edit made on it is still being proposed
/// on GitHub, over the real configuration use case.
/// </summary>
public sealed class FactorySurfaceReturnTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";

    private readonly BunitContext _context = new();
    private readonly InMemoryFactoryLocalStore _store = new();
    private readonly SlowProposals _proposals = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    public FactorySurfaceReturnTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddFactoryUseCases();
        _context.Services.AddSingleton<IFactoryConfigurations>(new FactoryConfigurations(_store, new FakeConfigurationFiles(), _time, _proposals));
        _context.Services.AddSingleton<TimeProvider>(_time);
        _context.Services.AddSingleton(new FactorySurfaceWiring { Author = () => "Tester" });
    }

    public void Dispose()
    {
        _proposals.Answer();
        _context.Dispose();
    }

    [Fact]
    public async Task The_page_opened_during_a_save_shows_the_edit_being_saved()
    {
        await LeaveWhileSavingAsync(OpenPage());

        var back = OpenPage();

        Assert.Contains("csharp-coding:coding", back.WaitForElement("[data-testid='factory-step-bug-implement']").TextContent, StringComparison.Ordinal);
        Assert.Contains("Saving", back.Find("[data-testid='factory-save']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_opened_during_a_save_shows_its_pull_request_once_it_is_open()
    {
        await LeaveWhileSavingAsync(OpenPage());
        var back = OpenPage();
        Assert.Empty(back.FindAll("[data-testid='factory-pending']"));

        _proposals.Answer();

        Assert.Contains("Pull request #41", back.WaitForElement("[data-testid='factory-pending']").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Saving", back.Find("[data-testid='factory-save']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_edit_made_on_return_keeps_the_edit_still_being_saved()
    {
        await LeaveWhileSavingAsync(OpenPage());
        var back = OpenPage();

        TypeAgent(back, "bug-review", "csharp-coding:reviewer");
        back.Find("[data-testid='factory-field-agent'] input").FocusOut();
        _proposals.Answer();

        back.WaitForAssertion(() => Assert.Equal("csharp-coding:reviewer", ProposedAgent("review")));
        Assert.Equal("csharp-coding:coding", ProposedAgent("implement"));
    }

    [Fact]
    public async Task An_edit_still_being_typed_when_the_page_was_left_is_shown_on_return()
    {
        var page = OpenPage();
        TypeAgent(page, "bug-implement", "csharp-coding:coding");
        await _context.DisposeComponentsAsync();

        var back = OpenPage();

        Assert.Contains("csharp-coding:coding", back.WaitForElement("[data-testid='factory-step-bug-implement']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_save_that_fails_once_the_page_is_back_keeps_the_edit_and_says_so()
    {
        await LeaveWhileSavingAsync(OpenPage());
        var back = OpenPage();

        _proposals.Fail("The disk is full.");

        AssertNotSaved(back, "Could not save the configuration: The disk is full.");
        AssertImplementAgent(back, "csharp-coding:coding");
    }

    [Fact]
    public async Task A_save_that_failed_while_the_page_was_away_keeps_the_edit_and_says_so()
    {
        await LeaveWhileSavingAsync(OpenPage());
        _proposals.Fail("The disk is full.");

        var back = OpenPage();

        AssertNotSaved(back, "Could not save the configuration: The disk is full.");
        AssertImplementAgent(back, "csharp-coding:coding");
    }

    /// <summary>The larger edit is typed while the first is saved, and still waits when the page
    /// is left.</summary>
    [Fact]
    public async Task An_edit_too_large_to_save_is_kept_on_return_and_said()
    {
        var tooLarge = new string('x', FactoryConfigurations.MaxConfigurationLength);
        var page = OpenPage();
        TypeAgent(page, "bug-implement", "csharp-coding:coding");
        await _proposals.Asked.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        TypeAgent(page, "bug-implement", tooLarge);
        await _context.DisposeComponentsAsync();
        var back = OpenPage();

        _proposals.Answer();

        AssertNotSaved(back, "larger than a draft may hold");
        AssertImplementAgent(back, tooLarge);
    }

    [Fact]
    public async Task The_next_edit_after_a_failed_save_writes_the_failed_one_too()
    {
        await LeaveWhileSavingAsync(OpenPage());
        _proposals.Fail("The disk is full.");
        var back = OpenPage();
        AssertNotSaved(back, "The disk is full.");
        _proposals.Recover();

        TypeAgent(back, "bug-review", "csharp-coding:reviewer");
        back.Find("[data-testid='factory-field-agent'] input").FocusOut();

        back.WaitForAssertion(() => Assert.Equal("csharp-coding:reviewer", ProposedAgent("review")));
        Assert.Equal("csharp-coding:coding", ProposedAgent("implement"));
        back.WaitForAssertion(() => Assert.Empty(back.FindAll(Failure)));
    }

    [Fact]
    public async Task A_left_save_that_takes_long_is_said_until_it_ends()
    {
        await LeaveWhileSavingAsync(OpenPage());
        var back = OpenPage();

        _time.Advance(TimeSpan.FromSeconds(5));

        AssertNotSaved(back, "Saving is taking longer than it should.");
        AssertImplementAgent(back, "csharp-coding:coding");

        _proposals.Answer();

        Assert.Contains("Pull request #41", back.WaitForElement("[data-testid='factory-pending']").TextContent, StringComparison.Ordinal);
        Assert.Empty(back.FindAll(Failure));
    }

    [Fact]
    public async Task A_slow_save_on_the_open_page_says_so_until_it_ends()
    {
        var page = OpenPage();
        TypeAgent(page, "bug-implement", "csharp-coding:coding");
        await _proposals.Asked.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        page.WaitForAssertion(() => Assert.Contains("Saving", page.Find("[data-testid='factory-save']").TextContent, StringComparison.Ordinal));

        _time.Advance(TimeSpan.FromSeconds(5));
        AssertNotSaved(page, "Saving is taking longer than it should.");
        Assert.Empty(page.FindAll(Discard));

        _proposals.Answer();
        Assert.Contains("Pull request #41", page.WaitForElement("[data-testid='factory-pending']").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(Failure));
    }

    [Fact]
    public async Task An_edit_that_failed_to_save_can_be_discarded_without_a_draft()
    {
        await LeaveWhileSavingAsync(OpenPage());
        var back = OpenPage();
        _proposals.Fail("The disk is full.");
        AssertNotSaved(back, "The disk is full.");

        back.WaitForElement(Discard).Click();
        back.WaitForElement(ConfirmDiscard).Click();

        back.WaitForAssertion(() => Assert.Empty(back.FindAll(Failure)));
        AssertImplementAgent(back, "default agent");
        Assert.Empty(back.FindAll(Discard));
        AssertImplementAgent(OpenPage(), "default agent");
    }

    /// <summary>The page opened while the discard still waits for the running save.</summary>
    [Fact]
    public async Task A_discarded_edit_that_was_waiting_is_not_shown_on_return()
    {
        _store.Update(Repository, _ => new FactoryLocalState(
            Repository, new FactoryConfigurationDraft(FactoryContractResources.DefaultLanes, [], "Tester", _time.GetUtcNow()), null, null, null));
        var page = OpenPage();
        TypeAgent(page, "bug-implement", "csharp-coding:coding");
        await _proposals.Asked.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        TypeAgent(page, "bug-implement", "csharp-coding:waiting");
        page.Find("[data-testid='factory-field-agent'] input").FocusOut();
        page.WaitForElement(Discard).Click();
        page.WaitForElement(ConfirmDiscard).Click();
        await _context.DisposeComponentsAsync();

        var back = OpenPage();

        AssertImplementAgent(back, "csharp-coding:coding");
    }

    private const string Discard = "[data-testid='factory-discard-draft']";
    private const string ConfirmDiscard = "[data-testid='factory-discard-draft-confirm']";
    private const string Failure = "[data-testid='factory-save-failed']";

    private static void AssertNotSaved(IRenderedComponent<FactorySurface> page, string because)
    {
        Assert.Contains(because, page.WaitForElement(Failure).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Saved", page.Find("[data-testid='factory-save']").TextContent, StringComparison.Ordinal);
    }

    private static void AssertImplementAgent(IRenderedComponent<FactorySurface> page, string agent) =>
        Assert.Contains(agent, page.Find("[data-testid='factory-step-bug-implement']").TextContent, StringComparison.Ordinal);

    private IRenderedComponent<FactorySurface> OpenPage()
    {
        var page = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));
        page.WaitForElement("[data-testid='factory-map']");
        return page;
    }

    private static void TypeAgent(IRenderedComponent<FactorySurface> page, string laneAndStep, string agent)
    {
        var step = $"[data-testid='factory-pick-{laneAndStep}']";
        page.WaitForElement(step).Click();
        page.WaitForAssertion(() => Assert.Equal("true", page.Find(step).GetAttribute("aria-pressed")));
        page.WaitForElement("[data-testid='factory-field-agent'] input").Input(agent);
    }

    /// <summary>Names an agent for the bug lane's Implement and leaves the page once GitHub is
    /// asked for the pull request.</summary>
    private async Task LeaveWhileSavingAsync(IRenderedComponent<FactorySurface> page)
    {
        TypeAgent(page, "bug-implement", "csharp-coding:coding");
        await _proposals.Asked.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await _context.DisposeComponentsAsync();
    }

    private string? ProposedAgent(string step) =>
        _store.Read(Repository)?.Pending is { Configuration: { } proposed } ? FactoryMap.TryParse(proposed)?.Lane("bug")?.Step(step)?.Agent : null;

    /// <summary>GitHub, opening no pull request until <see cref="Answer"/>, and none at all
    /// between <see cref="Fail"/> and <see cref="Recover"/>.</summary>
    private sealed class SlowProposals : IFactoryProposals
    {
        private readonly FakeProposals _inner = new();
        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Asked => _asked.Task;

        public void Answer() => _answer.TrySetResult();

        public void Fail(string because) => _answer.TrySetException(new IOException(because));

        public void Recover()
        {
            _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Answer();
        }

        public async Task<Result<FactoryProposal>> OpenAsync(string repositoryAlias, string branch, string configuration, string commitMessage, string title, string body, CancellationToken cancellationToken = default)
        {
            _asked.TrySetResult();
            await _answer.Task.WaitAsync(cancellationToken);
            return await _inner.OpenAsync(repositoryAlias, branch, configuration, commitMessage, title, body, cancellationToken);
        }

        public Task<Result<string>> CommitAsync(FactoryPendingPullRequest pending, string configuration, string commitMessage, CancellationToken cancellationToken = default) =>
            _inner.CommitAsync(pending, configuration, commitMessage, cancellationToken);

        public Task<FactoryPendingState> ReadStateAsync(FactoryPendingPullRequest pending, CancellationToken cancellationToken = default) =>
            _inner.ReadStateAsync(pending, cancellationToken);
    }
}
