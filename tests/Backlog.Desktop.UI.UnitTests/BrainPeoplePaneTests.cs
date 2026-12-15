using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;

using Bunit;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The People collection tab as a view of its own
/// (<c>.devbook/domain/brain/features.md#people</c>, the canvas's People artboard
/// without its agenda): the search, the cards grouped by organisation, each card's
/// initials, role, life and last met date, the selected person's Met and Mentioned
/// in, the life lens, Show hidden and Add person — over a real Brain folder and,
/// where links or notes filed outside the people folder matter, its real database.
/// </summary>
// Builds and opens Brain databases: clearing the Sqlite pools is process-wide.
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class BrainPeoplePaneTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-brain-people-tests");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private static string Person(string name, string? role = null, string? organisation = null, string? life = null, string? related = null) =>
        $"# {name}\n\n```meta\ntype: person\n"
        + (role is null ? string.Empty : $"role: {role}\n")
        + (organisation is null ? string.Empty : $"organisation: {organisation}\n")
        + (life is null ? string.Empty : $"life: {life}\n")
        + (related is null ? string.Empty : $"related: [{related}]\n")
        + "```\n";

    private static string Meeting(string title, string date, string attendees, string? life = null) =>
        $"# {title}\n\n```meta\ntype: meeting-note\ndate: {date}\nattendees: [{attendees}]\n"
        + (life is null ? string.Empty : $"life: {life}\n")
        + "```\n\nWhat was said at " + title + ".\n";

    /// <summary>A Brain with the People store composed over this test's database.</summary>
    private DevbookPaneBrainHarness Brain()
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.Context.Services.AddSingleton<IBrainPeople>(new BrainPeopleStore(harness.Brain, BrainMeetingStore.OverDatabase(harness.Brain, DatabaseFor), DatabaseFor));
        return harness;
    }

    private string? DatabaseFor(string brainRoot) =>
        DevbookDatabaseLocation.PathFor(_temp.Combine("devbook-cache", DevbookDatabaseLocation.DatabasesFolderName), brainRoot);

    private void BuildDatabase(DevbookPaneBrainHarness harness)
    {
        var target = DatabaseFor(harness.BrainFolder)!;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Assert.True(DevbookDatabaseBuilder.Build(harness.BrainFolder, target, BrainCorpusProfile.Instance, TestContext.Current.CancellationToken));
    }

    private static IRenderedComponent<DevbookPane> OpenPeople(DevbookPaneBrainHarness harness)
    {
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("People", DevbookPaneBrainHarness.Tabs(component)));
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "People").Click();
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='brain-people']"));
            Assert.Empty(component.FindAll("[data-testid='brain-people-reading']"));
        });
        return component;
    }

    private static string Text(IRenderedComponent<DevbookPane> component, string testId) =>
        Squash(component.Find($"[data-testid='{testId}']").TextContent);

    private static IReadOnlyList<string> Texts(IRenderedComponent<DevbookPane> component, string testId) =>
        [.. component.FindAll($"[data-testid='{testId}']").Select(element => Squash(element.TextContent))];

    private static string Squash(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IReadOnlyList<string> Groups(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='brain-people-group']").Select(group =>
            $"{Squash(group.QuerySelector("[data-testid='brain-people-group-name']")!.TextContent)} {Squash(group.QuerySelector("[data-testid='brain-people-group-count']")!.TextContent)}")];

    [Fact]
    public async Task The_people_tab_opens_on_the_first_card_with_a_card_for_each_person_note_alone()
    {
        await using var harness = Brain();
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries"));
        harness.WriteNote("projects/bo-li.md", Person("Bo Li"));
        harness.WriteNote("projects/kick-off.md", Meeting("Kick-off", "2026-12-03", "Anna de Vries, Carl Smit"));
        BuildDatabase(harness);

        var component = OpenPeople(harness);

        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));
        Assert.Equal("People", Text(component, "brain-people-title"));
        Assert.Equal("Add person", Text(component, "brain-people-add"));
        component.WaitForAssertion(() => Assert.Equal(["Anna de Vries", "Bo Li"], Texts(component, "brain-people-card-name")));
        var cards = component.FindAll("[data-testid='brain-people-card']");
        Assert.Equal(["true", "false"], cards.Select(card => card.GetAttribute("aria-pressed")));
        Assert.Equal("Anna de Vries", Text(component, "brain-people-detail-name"));
    }

    [Fact]
    public async Task The_search_matches_name_organisation_or_role_and_says_when_nobody_does()
    {
        await using var harness = Brain();
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries", "Architect"));
        harness.WriteNote("people/bo-li.md", Person("Bo Li", "Product owner"));

        var component = OpenPeople(harness);
        component.WaitForAssertion(() => Assert.Equal(2, Texts(component, "brain-people-card-name").Count));

        await component.InputAsync("[data-testid='brain-people-search'] input", "architect");
        component.WaitForAssertion(() => Assert.Equal(["Anna de Vries"], Texts(component, "brain-people-card-name")));

        await component.InputAsync("[data-testid='brain-people-search'] input", "zz");
        component.WaitForAssertion(() => Assert.Equal("No people match", Text(component, "brain-people-none")));
        Assert.Empty(component.FindAll("[data-testid='brain-people-card']"));
    }

    [Fact]
    public async Task The_cards_are_grouped_by_organisation_alphabetically_with_no_organisation_last()
    {
        await using var harness = Brain();
        harness.WriteNote("people/bo-li.md", Person("Bo Li", organisation: "Gemeente Amsterdam"));
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries", organisation: "gemeente  amsterdam"));
        harness.WriteNote("people/carl-smit.md", Person("Carl Smit", organisation: "ACME"));
        harness.WriteNote("people/dirk-jansen.md", Person("Dirk Jansen"));

        var component = OpenPeople(harness);

        component.WaitForAssertion(() => Assert.Equal(["ACME 1", "Gemeente Amsterdam 2", "No organisation 1"], Groups(component)));
        Assert.Equal(["Carl Smit", "Anna de Vries", "Bo Li", "Dirk Jansen"], Texts(component, "brain-people-card-name"));
    }

    [Fact]
    public async Task A_card_shows_initials_role_life_and_when_the_person_was_last_met()
    {
        await using var harness = Brain();
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries", "Architect", life: "work"));
        harness.WriteNote("people/dirk-jansen.md", Person("Dirk Jansen"));
        harness.WriteNote("_inbox/meeting 2026-11-20.md", Meeting("Intake", "2026-11-20", "Anna de Vries"));
        harness.WriteNote("_inbox/meeting 2026-12-03.md", Meeting("Kick-off", "2026-12-03", "Anna de Vries"));

        var component = OpenPeople(harness);

        component.WaitForAssertion(() => Assert.Equal(["met 3 Dec"], Texts(component, "brain-people-card-met")));
        var anna = component.Find("[data-testid='brain-people-card'][data-path='people/anna-de-vries.md']");
        Assert.Equal("AV", Squash(anna.QuerySelector("[data-testid='brain-people-card-initials']")!.TextContent));
        Assert.Equal("Architect", Squash(anna.QuerySelector("[data-testid='brain-people-card-role']")!.TextContent));
        Assert.Equal("Work", Squash(anna.QuerySelector("[data-testid='brain-people-card-life']")!.TextContent));

        var dirk = component.Find("[data-testid='brain-people-card'][data-path='people/dirk-jansen.md']");
        Assert.Null(dirk.QuerySelector("[data-testid='brain-people-card-life']"));
        Assert.Null(dirk.QuerySelector("[data-testid='brain-people-card-met']"));
    }

    [Fact]
    public async Task Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_opens_one()
    {
        await using var harness = Brain();
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries"));
        harness.WriteNote("areas/intake.md", Meeting("Intake", "2026-11-20", "Anna de Vries"));
        harness.WriteNote("areas/kick-off.md", Meeting("Kick-off", "2026-12-03", "anna  de vries"));
        harness.WriteNote("areas/other.md", Meeting("Other", "2026-12-05", "Bo Li"));
        BuildDatabase(harness);

        var component = OpenPeople(harness);

        component.WaitForAssertion(() => Assert.Equal("Met · 2", Text(component, "brain-people-met-heading")));
        Assert.Equal(["Kick-off", "Intake"], Texts(component, "brain-people-met-title"));
        Assert.Equal(["Thursday 3 December 2026", "Friday 20 November 2026"], Texts(component, "brain-people-met-date"));

        await component.ClickAsync("[data-testid='brain-people-met-row'][data-path='areas/kick-off.md']");

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='brain-people']"));
            Assert.Contains("What was said at Kick-off.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>A Met row opens its note where the reader finds it: a lens folder's
    /// meeting on the area tab it merges into, and a meeting only the clarify queue
    /// lists, or no tab lists, as the note itself outside every tab.</summary>
    [Fact]
    public async Task A_met_row_opens_on_the_tab_that_lists_the_note_else_outside_every_tab()
    {
        await using var harness = Brain();
        harness.WriteNote("CONVENTIONS.md", "## Lens\n\n| Folder | Life |\n|---|---|\n| Work | work |\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries"));
        harness.WriteNote("projects/home.md", "# Home\n");
        harness.WriteNote("Work/projects/kick-off.md", Meeting("Kick-off", "2026-12-03", "Anna de Vries"));
        harness.WriteNote("_inbox/meeting 2026-12-02.md", Meeting("Inbox sync", "2026-12-02", "Anna de Vries"));
        harness.WriteNote("archive/processed/meeting 2026-12-01.md", Meeting("Old intake", "2026-12-01", "Anna de Vries"));
        BuildDatabase(harness);
        harness.ShowHidden.SetShown(true);

        var component = OpenPeople(harness);
        component.WaitForAssertion(() => Assert.Equal("Met · 3", Text(component, "brain-people-met-heading")));

        await component.ClickAsync("[data-testid='brain-people-met-row'][data-path='Work/projects/kick-off.md']");
        component.WaitForAssertion(() =>
        {
            Assert.Equal("Projects", component.Find(".devbook-stack__nav-item--active").TextContent.Trim());
            Assert.Contains("What was said at Kick-off.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal);
        });

        foreach (var (path, said) in new[] { ("_inbox/meeting 2026-12-02.md", "Inbox sync"), ("archive/processed/meeting 2026-12-01.md", "Old intake") })
        {
            component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "People").Click();
            component.WaitForAssertion(() => Assert.Equal("Met · 3", Text(component, "brain-people-met-heading")));

            await component.ClickAsync($"[data-testid='brain-people-met-row'][data-path='{path}']");
            component.WaitForAssertion(() =>
            {
                Assert.Contains($"What was said at {said}.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal);
                Assert.Empty(component.FindAll("[data-testid='brain-inbox-row']"));
            });
        }
    }

    [Fact]
    public async Task Mentioned_in_lists_the_notes_linking_to_the_person_then_the_path()
    {
        await using var harness = Brain();
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries"));
        harness.WriteNote("projects/portal.md", "# Portal\n\n```meta\nrelated: [people/anna-de-vries.md]\n```\n\nThe portal.\n");
        harness.WriteNote("projects/other.md", "# Other\n\nNo link.\n");
        BuildDatabase(harness);

        var component = OpenPeople(harness);

        component.WaitForAssertion(() => Assert.Equal("Mentioned in · 1", Text(component, "brain-people-mentions-heading")));
        Assert.Equal(["Portal"], Texts(component, "brain-people-mention-title"));
        Assert.Equal("people/anna-de-vries.md", Text(component, "brain-people-path"));
    }

    /// <summary>Mentioned in leaves hidden notes out: the processed original of a
    /// note stays out of Mentioned in even with Show hidden on, beside a note that
    /// does count.</summary>
    [Fact]
    public async Task A_processed_original_links_to_her()
    {
        // Given a person mentioned by a note and by its processed original, with Show hidden on
        await using var harness = Brain();
        harness.WriteNote("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries"));
        harness.WriteNote("projects/portal.md", "# Portal\n\n```meta\nrelated: [people/anna-de-vries.md]\n```\n\nThe portal.\n");
        harness.WriteNote("archive/processed/portal-original.md", "# Portal original\n\n```meta\nrelated: [people/anna-de-vries.md]\n```\n\nAs captured.\n");
        BuildDatabase(harness);
        harness.ShowHidden.SetShown(true);

        // When the person opens her in People
        var component = OpenPeople(harness);

        // Then Mentioned in counts the note and leaves the processed original out
        component.WaitForAssertion(() => Assert.Equal("people/anna-de-vries.md", Text(component, "brain-people-path")));
        component.WaitForAssertion(() => Assert.Equal("Mentioned in · 1", Text(component, "brain-people-mentions-heading")));
        Assert.Equal(["Portal"], Texts(component, "brain-people-mention-title"));
    }

    [Fact]
    public async Task The_life_lens_narrows_the_cards_their_counts_and_met()
    {
        await using var harness = Brain();
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries", life: "work"));
        harness.WriteNote("people/eva-bakker.md", Person("Eva Bakker", life: "personal"));
        harness.WriteNote("_inbox/meeting 2026-12-01.md", Meeting("Standup", "2026-12-01", "Eva Bakker", life: "work"));
        harness.WriteNote("_inbox/meeting 2026-12-02.md", Meeting("Dinner", "2026-12-02", "Eva Bakker", life: "personal"));

        var component = OpenPeople(harness);
        component.WaitForAssertion(() => Assert.Equal(2, Texts(component, "brain-people-card-name").Count));

        harness.LifeLens.SetLens(BrainLifeLens.Personal);

        component.WaitForAssertion(() => Assert.Equal(["Eva Bakker"], Texts(component, "brain-people-card-name")));
        Assert.Equal(["No organisation 1"], Groups(component));
        Assert.Equal("Met · 1", Text(component, "brain-people-met-heading"));
        Assert.Equal(["Dinner"], Texts(component, "brain-people-met-title"));
    }

    [Fact]
    public async Task Add_person_writes_the_next_free_name_into_the_people_area_and_selects_it()
    {
        await using var harness = Brain();
        var first = Person("Anna de Vries", organisation: "Gemeente Amsterdam");
        harness.WriteNote("people/anna-de-vries.md", first);

        var component = OpenPeople(harness);
        await component.ClickAsync("[data-testid='brain-people-add']");
        Assert.Equal("true", component.Find("[data-testid='brain-people-add-work']").GetAttribute("aria-checked"));

        await component.InputAsync("[data-testid='brain-people-add-name'] input", "Anna de Vries");
        await component.InputAsync("[data-testid='brain-people-add-role'] input", "Architect");
        await component.InputAsync("[data-testid='brain-people-add-organisation'] input", "Gemeente Amsterdam");
        await component.ClickAsync("[data-testid='brain-people-add-save']");

        var written = Path.Combine(harness.BrainFolder, "people", "anna-de-vries-2.md");
        component.WaitForAssertion(() => Assert.True(File.Exists(written)));
        var text = File.ReadAllText(written);
        Assert.StartsWith("# Anna de Vries\n", text, StringComparison.Ordinal);
        Assert.Contains("life: work\n", text, StringComparison.Ordinal);
        Assert.Equal(first, File.ReadAllText(Path.Combine(harness.BrainFolder, "people", "anna-de-vries.md")));

        component.WaitForAssertion(() => Assert.Equal("people/anna-de-vries-2.md", Text(component, "brain-people-path")));
    }

    [Fact]
    public async Task A_hidden_person_outside_the_people_area_comes_back_with_show_hidden()
    {
        await using var harness = Brain();
        harness.WriteNote("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries"));
        harness.WriteNote("archive/processed/eva-bakker.md", Person("Eva Bakker"));

        var component = OpenPeople(harness);
        component.WaitForAssertion(() => Assert.Equal(["Anna de Vries"], Texts(component, "brain-people-card-name")));

        harness.ShowHidden.SetShown(true);

        component.WaitForAssertion(() => Assert.Equal(["Anna de Vries", "Eva Bakker"], Texts(component, "brain-people-card-name")));
    }

    [Fact]
    public async Task A_hidden_meeting_counts_under_met_only_with_show_hidden()
    {
        await using var harness = Brain();
        harness.WriteNote("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        harness.WriteNote("people/anna-de-vries.md", Person("Anna de Vries"));
        harness.WriteNote("areas/kick-off.md", Meeting("Kick-off", "2026-12-01", "Anna de Vries"));
        harness.WriteNote("archive/processed/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Anna de Vries"));
        BuildDatabase(harness);

        var component = OpenPeople(harness);
        component.WaitForAssertion(() => Assert.Equal("Met · 1", Text(component, "brain-people-met-heading")));

        harness.ShowHidden.SetShown(true);

        component.WaitForAssertion(() => Assert.Equal("Met · 2", Text(component, "brain-people-met-heading")));
    }
}
