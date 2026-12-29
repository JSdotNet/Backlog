using Microsoft.Playwright;

namespace Backlog.EndToEndTests;

/// <summary>
/// The phone, as <c>mobile-web-harness</c> serves it: <c>Backlog.Mobile.UI</c> at
/// 390 × 844. Every hook here is a <c>data-testid</c> the screen already carries.
///
/// <para>Three tabs — Today (<c>/</c>), Inbox (<c>/inbox</c>) and Notes
/// (<c>/notes</c>) — with the capture sheet (<c>/capture</c>) opened over Today
/// by its round button, a task's own page (<c>/tasks/{id}</c>) and the note
/// editor (<c>/notes/new</c>, <c>/notes/{id}</c>).</para>
/// </summary>
internal sealed class PhoneHarness
{
    public const string Resource = "mobile-web-harness";

    private readonly Uri _baseUrl;

    private PhoneHarness(IPage page, Uri baseUrl)
    {
        Page = page;
        _baseUrl = baseUrl;
    }

    public IPage Page { get; }

    /// <summary>
    /// Makes the harness a phone that has never been paired.
    ///
    /// <para>"Forget this device" lets the credential go but keeps the outbox, so
    /// this runs the harness's <c>forget-pairing</c> resource command instead: it
    /// stops the harness, removes its device credential, its outbox database
    /// (which also holds the cached Inbox, the task view and the notes) and its
    /// staged talk notes, and starts it again. They live in the harness's own
    /// <c>obj/local-development</c>, so no other worktree is touched.</para>
    /// </summary>
    public static Task ResetAsync(AspireAppHost appHost, CancellationToken cancellationToken) =>
        appHost.CommandAsync(Resource, "forget-pairing", "healthy", cancellationToken);

    public static async Task<PhoneHarness> OpenAsync(IBrowser browser, AspireAppHost appHost, CancellationToken cancellationToken)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
            HasTouch = true,
        });
        var phone = new PhoneHarness(await context.NewPageAsync(), await appHost.UrlAsync(Resource, cancellationToken));
        await phone.Page.GotoAsync(phone._baseUrl.ToString());
        return phone;
    }

    public ILocator SyncStatus => Page.GetByTestId("sync-status");

    public Task<string?> SyncStateAsync() => SyncStatus.GetAttributeAsync("data-sync-state");

    public async Task PairAsync(string code)
    {
        var submit = Page.GetByTestId("pairing-submit");
        await Interactive.FillAsync(Page.GetByTestId("pairing-code-field").Locator("input"), code, () => submit.IsEnabledAsync());
        await submit.ClickAsync();
        await Page.GetByTestId("tab-bar").WaitForAsync(new LocatorWaitForOptions { Timeout = 60_000 });
    }

    private ILocator Heading(string name) =>
        Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = name, Level = 1, Exact = true });

    /// <summary>Opens one of the three tabs by its label — <c>Today</c>,
    /// <c>Inbox</c> or <c>Notes</c> — and waits for its heading. The tab bar
    /// names each tab <c>tab-bar-{label}</c>.</summary>
    public Task GoToAsync(string tab) =>
        Interactive.ClickAsync(Page.GetByTestId($"tab-bar-{tab.ToLowerInvariant()}"), Heading(tab));

    /// <summary>Loads a tab again from its address, which runs the pull the tab
    /// makes when it opens — the way the app does when it comes back.</summary>
    public async Task ReloadAsync(string route, string heading)
    {
        await Page.GotoAsync(new Uri(_baseUrl, route).ToString());
        await Heading(heading).WaitForAsync();
    }

    /// <summary>Waits until the page answers a press, by opening and closing the app bar's update
    /// sheet. The page answers in order, so it shows every earlier press by then too.</summary>
    public async Task WaitUntilInteractiveAsync()
    {
        // In the page while closed too, so its state is read rather than its visibility.
        var sheet = Page.GetByTestId("app-update-sheet");
        await Interactive.RepeatAsync(
            async () =>
            {
                // Dispatched, since a sheet that has just opened covers the button and would hold a
                // click up. Opening twice opens once.
                if (await sheet.GetAttributeAsync("data-open") != "true") await Page.GetByTestId("app-version").DispatchEventAsync("click");
            },
            async () => await sheet.GetAttributeAsync("data-open") == "true",
            "opening the update sheet");
        await sheet.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close update window" }).ClickAsync();
        await Assertions.Expect(sheet).ToHaveAttributeAsync("data-open", "false");
    }

    // ---- Capture sheet ----

    public ILocator CaptureSheet => Page.GetByTestId("capture-sheet");

    /// <summary>Opens the capture sheet at its own address, the way the launcher's
    /// Capture shortcut does, over Today. Today has no capture button any more.</summary>
    public async Task OpenCaptureAsync()
    {
        await Page.GotoAsync(new Uri(_baseUrl, "capture").ToString());
        await CaptureSheet.WaitForAsync();
    }

    /// <summary>
    /// Saves one thought from the open sheet as <paramref name="target"/> —
    /// <c>inbox</c>, <c>note</c> or <c>today</c> — with any pictures set on the
    /// harness's hidden picture input, and waits for the sheet's line saying
    /// where it went. The sheet stays open and keeps the choice.
    /// </summary>
    public async Task CaptureAsync(string target, string text, params string[] pictures)
    {
        var choice = Page.GetByTestId($"capture-sheet-target-{target}");
        await Interactive.RepeatAsync(
            () => choice.ClickAsync(),
            async () => await choice.GetAttributeAsync("aria-pressed") == "true",
            $"choosing {target} on the capture sheet");

        await Interactive.FillAsync(Page.GetByTestId("capture-sheet-text").Locator("textarea"), text);

        if (pictures.Length > 0)
        {
            // The hidden input WebAttachmentPicker reads: files set on it with no
            // pick waiting arrive exactly as a picked photo would.
            await Page.GetByTestId("note-input-pictures").SetInputFilesAsync(pictures);
            await Interactive.EventuallyAsync(
                async () => await CaptureSheet.GetByTestId("attachment-tile").CountAsync() == pictures.Length,
                TimeSpan.FromSeconds(30),
                $"{pictures.Length} attachment tiles on the capture sheet");
        }

        var saved = target switch
        {
            "note" => "Note saved",
            "today" => "Added to today",
            _ => "Added to inbox"
        };
        await Interactive.ClickAsync(
            Page.GetByTestId("capture-sheet-save"),
            Page.GetByTestId("capture-sheet-status").Filter(new LocatorFilterOptions { HasText = saved }));
    }

    /// <summary>Closes the sheet; it goes back to Today, which it was opened over.</summary>
    public Task CloseCaptureAsync() =>
        Interactive.ClickAsync(Page.GetByTestId("capture-sheet-cancel"), Heading("Today"));

    // ---- Inbox ----

    public ILocator InboxRow(string title) => Page.GetByTestId("inbox-row").Filter(new LocatorFilterOptions { HasText = title });

    public Task RefreshInboxAsync() => Page.GetByTestId("inbox-refresh").ClickAsync();

    // ---- Today ----

    /// <summary>Today's one open list: the plans, then timed tasks by start, then the rest.</summary>
    public ILocator OpenToday => Page.GetByTestId("today-open");

    public ILocator DoneToday => Page.GetByTestId("today-done");

    /// <summary>A task row on Today, open or done.</summary>
    public ILocator TaskRow(string title) => Page.GetByTestId("task-row").Filter(new LocatorFilterOptions { HasText = title });

    public Task RefreshTodayAsync() => Page.GetByTestId("tasks-refresh").ClickAsync();

    /// <summary>Ticks a row off on Today with its circle. Repeating is safe: a ticked row moves to
    /// another list, so its old circle can only mark it done again.</summary>
    public Task TickAsync(string title)
    {
        var row = TaskRow(title);
        return Interactive.RepeatAsync(
            async () =>
            {
                if (await row.GetAttributeAsync("data-done") != "true") await row.GetByTestId("task-row-tick").ClickAsync();
            },
            async () => await row.GetAttributeAsync("data-done") == "true",
            $"ticking off {title}");
    }

    /// <summary>Opens a task's own page from its row on Today.</summary>
    public Task OpenTaskAsync(string title) =>
        Interactive.ClickAsync(
            Page.GetByTestId("task-row-open").Filter(new LocatorFilterOptions { HasText = title }).First,
            Page.GetByTestId("task-detail-title").Filter(new LocatorFilterOptions { HasText = title }));

    public ILocator Step(string title) =>
        Page.GetByTestId("task-detail-step").Filter(new LocatorFilterOptions { HasText = title });

    /// <summary>Ticks a step on the open task's page.</summary>
    public async Task TickStepAsync(string title)
    {
        await WaitUntilInteractiveAsync();
        // The step's row says it is done; the browser ticks the box before the page answers.
        var step = Step(title);
        await Interactive.SetStateAsync(step.GetByTestId("task-detail-step-box"), step, "data-done", "true");
    }

    /// <summary>Moves the open task to tomorrow; the page goes back to Today.</summary>
    public Task MoveToTomorrowAsync() =>
        Interactive.ClickAsync(Page.GetByTestId("task-detail-tomorrow"), Heading("Today"));

    // ---- Notes ----

    public ILocator NoteRow(string title) => Page.GetByTestId("note-row").Filter(new LocatorFilterOptions { HasText = title });

    /// <summary>The editor's save line: its text says Saved once the phone has
    /// kept the note, and <c>data-waiting</c> says whether sync has it yet.</summary>
    public ILocator NoteSave => Page.GetByTestId("note-editor-save");

    /// <summary>Starts a note from the Inbox journal field's expand control, turns the new
    /// entry to Note on the type switch, and types it. The editor saves on its own after a
    /// pause; the caller waits for that on <see cref="NoteSave"/>.</summary>
    public async Task WriteNoteAsync(string title, string body)
    {
        await GoToAsync("Inbox");
        await Interactive.ClickAsync(Page.GetByTestId("inbox-journal-expand"), Page.GetByTestId("note-editor"));
        await Interactive.ClickAsync(Page.GetByTestId("note-type-note"), Page.GetByTestId("note-editor-title"));
        await Interactive.FillAsync(Page.GetByTestId("note-editor-title").Locator("input"), title);
        await Interactive.FillAsync(Page.GetByTestId("note-editor-body").Locator("textarea"), body);
    }

    /// <summary>
    /// What the phone does when the network comes back or the app returns to the
    /// foreground: it clears the outbox's backoff and flushes. The harness's
    /// outbox runs server-side, so a browser offline switch cannot take the
    /// service away from it — the scenario stops the <c>sync</c> resource instead,
    /// and raises the page's own <c>online</c> event when it is back.
    /// </summary>
    public Task ComeBackOnlineAsync() => Page.EvaluateAsync("() => window.dispatchEvent(new Event('online'))");
}
