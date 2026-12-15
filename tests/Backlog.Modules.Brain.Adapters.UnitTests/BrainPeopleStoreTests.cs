using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The People collection against a real Brain folder and its database
/// (<c>.devbook/domain/brain/features.md#people</c>): every person note wherever it
/// is filed, a hidden one marked so, the meetings beside them, the notes that link
/// to them as the database holds the links, and Add person writing one new file
/// into the people area and nothing else.
/// </summary>
// Beside the other suites that build and open Brain databases: clearing the Sqlite
// pools on dispose is process-wide, so these do not run alongside them.
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainPeopleStoreTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-people-store-tests");

    private string Brain => _temp.Combine("Brain");

    public BrainPeopleStoreTests() => Directory.CreateDirectory(Brain);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrainPeopleStore Store() => Store(DatabaseFor);

    private BrainPeopleStore Store(Func<string, string?> databaseFor)
    {
        var brain = new BrainFolderSource(() => Brain);
        return new BrainPeopleStore(brain, BrainMeetingStore.OverDatabase(brain, databaseFor), databaseFor);
    }

    private string? DatabaseFor(string root) =>
        DevbookDatabaseLocation.PathFor(_temp.Combine("devbook-cache", DevbookDatabaseLocation.DatabasesFolderName), root);

    private void Build()
    {
        var target = DatabaseFor(Brain)!;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Assert.True(DevbookDatabaseBuilder.Build(Brain, target, BrainCorpusProfile.Instance, Ct));
    }

    private void Write(string relativePath, string text)
    {
        var path = Path.Combine(Brain, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string Read(string relativePath) => File.ReadAllText(Path.Combine(Brain, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    private static string Person(string name, string? organisation = null, string? life = null) =>
        $"# {name}\n\n```meta\ntype: person\n"
        + (organisation is null ? string.Empty : $"organisation: {organisation}\n")
        + (life is null ? string.Empty : $"life: {life}\n")
        + "```\n";

    [Fact]
    public async Task Only_person_notes_are_people_wherever_they_are_filed()
    {
        Write("people/anna-de-vries.md", Person("Anna de Vries", "Gemeente Amsterdam"));
        Write("projects/bo-li.md", Person("Bo Li"));
        Write("projects/kick-off.md", "# Kick-off\n\n```meta\ntype: meeting-note\ndate: 2026-12-03\nattendees: [Anna de Vries, Carl Smit]\n```\n");
        Write("_templates/person.md", Person("Name"));
        Write("people/.draft/eva.md", Person("Eva Bakker"));
        Build();

        var read = await Store().ReadAsync(Ct);

        Assert.Equal(["people/anna-de-vries.md", "projects/bo-li.md"], read.People.Select(person => person.Path).Order(StringComparer.Ordinal));
        Assert.All(read.People, person => Assert.False(person.Hidden));
        Assert.Equal("projects/kick-off.md", Assert.Single(read.Meetings).Path);
    }

    [Fact]
    public async Task A_person_under_an_ignored_folder_is_marked_hidden()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        Write("people/anna-de-vries.md", Person("Anna de Vries"));
        Write("archive/processed/anna.md", Person("Anna de Vries"));
        Build();

        var read = await Store().ReadAsync(Ct);

        Assert.Equal(2, read.People.Count);
        Assert.True(read.People.Single(person => person.Path.StartsWith("archive/", StringComparison.Ordinal)).Hidden);
    }

    /// <summary>The deeper ignored folders are walked as well as asked of the
    /// database, so a hidden person outside the people area is found with no
    /// database at all — and a hidden meeting with them.</summary>
    [Fact]
    public async Task A_hidden_person_or_meeting_outside_the_people_area_is_found_without_the_database()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        Write("people/anna-de-vries.md", Person("Anna de Vries"));
        Write("archive/processed/eva-bakker.md", Person("Eva Bakker"));
        Write("archive/processed/meeting 2026-12-01.md", "# Kick-off\n\n```meta\ntype: meeting-note\ndate: 2026-12-01\nattendees: [Eva Bakker]\n```\n");

        var read = await Store(_ => null).ReadAsync(Ct);

        Assert.Equal(["archive/processed/eva-bakker.md:True", "people/anna-de-vries.md:False"], read.People.Select(person => $"{person.Path}:{person.Hidden}").Order(StringComparer.Ordinal));
        Assert.True(Assert.Single(read.Meetings).Hidden);
    }

    [Fact]
    public async Task Mentioned_in_is_every_other_note_linking_to_the_person_in_the_database()
    {
        Write("people/anna-de-vries.md", "# Anna de Vries\n\n```meta\ntype: person\nrelated: [projects/portal.md]\n```\n");
        Write("projects/portal.md", "# Portal\n\n```meta\nlife: work\nrelated: [people/anna-de-vries.md]\n```\n\nThe portal.\n");
        Write("areas/garden.md", "# Garden\n\n```meta\nlife: personal\n```\n\n## Plan\n\n```meta\nrelated: [people/anna-de-vries.md]\n```\n\nAsk Anna.\n");
        Write("projects/other.md", "# Other\n\nNo link.\n");
        Build();

        var read = await Store().ReadAsync(Ct);

        var anna = Assert.Single(read.People);
        Assert.Equal(
            ["areas/garden.md Garden personal", "projects/portal.md Portal work"],
            BrainPeople.MentionsOf(anna, read.Mentions).Select(mention => $"{mention.NotePath} {mention.Title} {mention.Life}"));
    }

    [Fact]
    public async Task Without_a_database_nobody_is_mentioned()
    {
        Write("people/anna-de-vries.md", Person("Anna de Vries"));
        Write("projects/portal.md", "# Portal\n\n```meta\nrelated: [people/anna-de-vries.md]\n```\n");

        var read = await Store().ReadAsync(Ct);

        Assert.Single(read.People);
        Assert.Empty(read.Mentions);
    }

    [Fact]
    public async Task A_brain_that_is_not_set_up_has_no_people_and_refuses_add_person()
    {
        var brain = new BrainFolderSource(() => null);
        var store = new BrainPeopleStore(brain, BrainMeetingStore.OverDatabase(brain, _ => null), _ => null);

        Assert.Same(BrainPeopleRead.Empty, await store.ReadAsync(Ct));
        Assert.False((await store.AddAsync(new BrainPersonDraft("Anna de Vries", null, null, null), Ct)).Written);
    }

    [Fact]
    public async Task Add_person_takes_the_next_free_name_in_the_people_area_and_overwrites_nothing()
    {
        var first = Person("Anna de Vries", "Gemeente Amsterdam");
        Write("people/anna-de-vries.md", first);
        var store = Store();

        var added = await store.AddAsync(new BrainPersonDraft("Anna de Vries", "Architect", "Gemeente Amsterdam", null), Ct);

        Assert.True(added.Written, added.Error);
        Assert.Equal("people/anna-de-vries-2.md", added.RelativePath);
        Assert.Equal(first, Read("people/anna-de-vries.md"));
        Assert.Equal(
            "# Anna de Vries\n\n```meta\ntype: person\nrole: Architect\norganisation: Gemeente Amsterdam\nlife: work\n```\n",
            Read("people/anna-de-vries-2.md"));
        Assert.Contains(await store.ReadAsync(Ct) is { } read ? read.People : [], person => person.Path == "people/anna-de-vries-2.md");
    }

    [Fact]
    public async Task Without_a_people_area_add_person_writes_into_the_inbox()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Areas\n\n| Area | Folder |\n|---|---|\n| Inbox | _inbox |\n| Projects | projects |\n");

        var added = await Store().AddAsync(new BrainPersonDraft("Bo Li", null, null, BrainLife.Personal), Ct);

        Assert.Equal("_inbox/bo-li.md", added.RelativePath);
        var text = Read("_inbox/bo-li.md");
        Assert.Contains("type: person\n", text, StringComparison.Ordinal);
        Assert.Contains("life: personal\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Add_person_writes_from_the_brains_own_template()
    {
        Write("people/carl-smit.md", Person("Carl Smit"));
        Write("_templates/person.md", "# Name\n\n```meta\ntype: person\nlife: work\nrole:\norganisation:\n```\n\n## Notes\n");

        var added = await Store().AddAsync(new BrainPersonDraft("Dirk Jansen", "Engineer", null, null), Ct);

        Assert.Equal(
            "# Dirk Jansen\n\n```meta\ntype: person\nlife: work\nrole: Engineer\norganisation:\n```\n\n## Notes\n",
            Read(added.RelativePath!));
    }
}
