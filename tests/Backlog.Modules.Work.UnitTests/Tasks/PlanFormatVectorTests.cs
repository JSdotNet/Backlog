using System.Text.Json;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.UnitTests.Plans;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// Backlog's reading of <c>devbook.plan@1</c> against devbook's shared cases,
/// <c>plan.vector.json</c>, from the copy <c>devbook:init</c> keeps in this repository: each
/// case through <see cref="EntryTextParser"/>, and its document rules through Import and the
/// roadmap behind it.
/// <para>
/// A case devbook's checker reports is read too, since a reader stays tolerant. Backlog reports
/// none of the vector's problem codes; <see cref="Refusals"/> names the three cases Import turns
/// away. The vector's <c>line</c>, <c>number</c> and <c>readFirst</c> have no field here: the
/// number stays in the title and the line in the body, both of which are compared whole.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0096 §2</remarks>
public sealed class PlanFormatVectorTests
{
    private static readonly JsonElement Vector = LoadVector();

    /// <summary>The cases Import refuses whole, by the error it answers.</summary>
    private static readonly Dictionary<string, string> Refusals = new(StringComparer.Ordinal)
    {
        ["an empty document"] = "import.empty_plan",
        ["two steps with one id: are reported"] = "import.duplicate_item_id",
        ["values the format cannot read leave the field unstated and the rest is read"] = "import.invalid_devbook_reference",
    };

    /// <summary>The case whose plan entries wait on each other, which the roadmap refuses.</summary>
    private const string RoadmapCycle = "entries that wait on each other are a cycle on either level";

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var item in Vector.GetProperty("cases").EnumerateArray()) data.Add(item.GetProperty("name").GetString()!);
        return data;
    }

    /// <summary>A raised version means an existing plan reads differently, so it needs a
    /// decision here and not only a refreshed copy.</summary>
    [Fact]
    public void The_cases_are_version_1_of_the_format() =>
        Assert.Equal(1, Vector.GetProperty("version").GetInt32());

    [Fact]
    public void Every_exception_names_a_case_of_the_vector()
    {
        var names = Vector.GetProperty("cases").EnumerateArray().Select(item => item.GetProperty("name").GetString()!).ToHashSet(StringComparer.Ordinal);

        Assert.All([.. Refusals.Keys, RoadmapCycle], name => Assert.Contains(name, names));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Every_case_parses_to_the_entries_the_vector_says(string name)
    {
        var item = Case(name);
        var expected = item.GetProperty("entries").EnumerateArray().ToList();

        var parsed = EntryTextParser.SplitSegments(item.GetProperty("text").GetString()!)
            .Select(EntryTextParser.Parse)
            .Where(entry => entry.Title.Length > 0)
            .ToList();

        Assert.Equal(expected.Select(entry => Text(entry, "title")), parsed.Select(entry => entry.Title));
        foreach (var (entry, read) in expected.Zip(parsed)) AssertReads(entry, read);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Every_case_imports_by_the_document_rules_the_vector_says(string name)
    {
        var item = Case(name);
        var entries = item.GetProperty("entries").EnumerateArray().ToList();
        var tasks = new InMemoryTaskRepository();
        var plans = new SavedPlan();

        var result = await new ImportPlanHandler(tasks, new FakeRepositoryDirectory(), Roadmap(plans))
            .Handle(new ImportPlan.Command(item.GetProperty("text").GetString()!), TestContext.Current.CancellationToken);

        if (Refusals.TryGetValue(name, out var code))
        {
            Assert.Equal(code, Assert.IsType<Failure>(result.Value).Error.Code);
            Assert.Equal(0, tasks.Writes);
            Assert.Empty(plans.Stored.Items);
            return;
        }

        var response = Assert.IsType<Ok<ImportPlan.Response>>(result.Value).Value;

        AssertSteps(item, entries, response);

        if (name == RoadmapCycle)
        {
            Assert.NotNull(response.Roadmap!.Refusal);
            Assert.Empty(plans.Stored.Items);
            return;
        }

        AssertPlanEntries(item, entries, response, plans.Stored);
    }

    private static void AssertReads(JsonElement expected, EntryTextParser.ParsedEntry read)
    {
        var isPlan = IsPlan(expected);
        Assert.Equal(isPlan ? EntryKind.Plan : EntryKind.Task, read.Kind);
        Assert.Equal(TextOrNull(expected, "priority"), read.Priority is { } priority ? EntryTextParser.PriorityToken(priority) : null);
        Assert.Equal(Texts(expected, "tags"), read.Tags.Where(tag => tag.StartsWith('+')));
        Assert.Equal(Texts(expected, "after"), read.DependsOn);
        Assert.Equal(Texts(expected, "repo"), read.RepoIds);
        Assert.Equal(Texts(expected, "devbook"), RepositoryChapters(read));
        Assert.Equal(Text(expected, "body"), read.Body);

        if (isPlan)
        {
            // Import defaults a plan entry's id, reports its effort and has no use for its status.
            if (read.ImportItemId is { } id) Assert.Equal(Text(expected, "id"), id);
            return;
        }

        Assert.Equal(TextOrNull(expected, "id"), read.ImportItemId);
        Assert.Equal(TextOrNull(expected, "type"), read.Type is { } type ? EntryTextParser.TypeToken(type) : null);
        Assert.Equal(TextOrNull(expected, "status"), StatusOf(read.Status));
        Assert.Equal(expected.GetProperty("effort") is { ValueKind: JsonValueKind.Number } effort ? effort.GetInt32() : null, read.Effort);
        Assert.Equal(
            expected.GetProperty("items").EnumerateArray().Select(SubItem),
            read.SubItems.Select(sub => new SubItemReading(sub.Title, sub.Done, StatusOf(sub.Status), sub.Notes ?? string.Empty, sub.Level)));
    }

    /// <summary>One task per step, filed under the plan it belongs to, and waiting on the steps
    /// its <c>after:</c> resolved to. A value naming a plan entry is reported and waits on
    /// nothing; one naming nothing in the document is kept as written.</summary>
    private static void AssertSteps(JsonElement item, List<JsonElement> entries, ImportPlan.Response response)
    {
        var steps = entries.Where(entry => !IsPlan(entry)).ToList();
        Assert.Equal(steps.Select(step => Text(step, "title")), response.Entries.Select(task => task.Title));

        var byPosition = steps.Zip(response.Entries).ToDictionary(pair => entries.IndexOf(pair.First), pair => pair.Second);
        var ids = byPosition.Values.Select(task => task.Id.ToString()).ToHashSet(StringComparer.Ordinal);

        foreach (var (position, task) in byPosition)
        {
            var step = entries[position];
            Assert.Equal(TextOrNull(step, "plan"), task.ImportPlanId);
            Assert.Equal(TextOrNull(step, "status") ?? "ready", EntryTextParser.StatusToken(task.Status));

            var dependsOn = task.DependsOn ?? [];
            Assert.Equal(Positions(step).Select(on => byPosition[on].Id.ToString()), dependsOn.Where(ids.Contains));
            Assert.Equal(Texts(step, "after").Where(value => !entries.Any(entry => IsNamed(entry, value))), dependsOn.Where(id => !ids.Contains(id)));
        }

        Assert.Equal(
            steps.Count(step => Reports(item, step, "after-other-level")),
            response.UnresolvedTaskDependencies?.Count ?? 0);
    }

    /// <summary>One roadmap item per plan tag, the later of two entries sharing one, waiting on
    /// the items its <c>after:</c> resolved to. An entry without exactly one tag is skipped by
    /// name.</summary>
    private static void AssertPlanEntries(JsonElement item, List<JsonElement> entries, ImportPlan.Response response, RoadmapPlan stored)
    {
        var plans = entries.Where(IsPlan).ToList();
        var laidOut = plans.Where(plan => TextOrNull(plan, "plan") is not null)
            .GroupBy(plan => Text(plan, "plan"))
            .Select(group => group.Last())
            .ToList();
        var byTag = stored.Items.ToDictionary(roadmapItem => "+" + roadmapItem.Tag.Value);

        Assert.Equal(laidOut.Select(plan => Text(plan, "plan")).Order(), byTag.Keys.Order());
        Assert.Equal(plans.Where(plan => TextOrNull(plan, "plan") is null).Select(plan => Text(plan, "title")), response.Roadmap?.Skipped ?? []);

        var writesEffort = item.GetProperty("text").GetString()!.Contains("`effort:", StringComparison.Ordinal);
        Assert.Equal(
            plans.Where(plan => writesEffort && Reports(item, plan, "plan-entry-field")).Select(plan => Text(plan, "title")),
            response.Roadmap?.EffortIgnored ?? []);

        foreach (var plan in laidOut)
        {
            var roadmapItem = byTag[Text(plan, "plan")];
            Assert.Equal(Text(plan, "title"), roadmapItem.Title);
            Assert.Equal(Text(plan, "body"), roadmapItem.Notes ?? string.Empty);
            Assert.Equal(Texts(plan, "devbook"), roadmapItem.KnowledgeRefs.Refs);
            Assert.Equal(Positions(plan).Select(on => byTag[Text(entries[on], "plan")].Id).Order(), roadmapItem.Dependencies.All.Order());

            // What waits on nothing is said, whether it names the other level or nothing at all.
            string[] names = [Text(plan, "id"), Text(plan, "plan"), Text(plan, "plan")[1..]];
            var reported = response.Roadmap!.UnresolvedDependencies.Count(unresolved => names.Contains(unresolved.Entry));
            Assert.Equal(Texts(plan, "after").Count() - Positions(plan).Count(), reported);
        }
    }

    /// <summary>The <c>devbook:</c> values the format reads. The parser keeps every value as
    /// written: another application's address and one naming no page are Import's to judge.</summary>
    private static IEnumerable<string> RepositoryChapters(EntryTextParser.ParsedEntry read) =>
        (read.DevbookReferences ?? []).Where(reference => !reference.StartsWith('#') && TaskDevbookReference.TryParse(reference, out _));

    private sealed record SubItemReading(string Title, bool Done, string? Status, string Notes, int Level);

    /// <summary>A check line has no level, status or notes in the format; Backlog holds it at
    /// level 2 with neither.</summary>
    private static SubItemReading SubItem(JsonElement item) => Text(item, "kind") == "check"
        ? new(Text(item, "title"), item.GetProperty("done").GetBoolean(), null, string.Empty, 2)
        : new(Text(item, "title"), item.GetProperty("done").GetBoolean(), TextOrNull(item, "status"), Text(item, "notes"), item.GetProperty("level").GetInt32());

    private static RoadmapPlanIntake Roadmap(SavedPlan plans) =>
        new(new ImportPlanItemsHandler(new PlanWrites(plans, new RoadmapPlanGate()), new FixedVelocity(7), new NoGatheredWork(), TimeProvider.System));

    /// <summary>Whether an <c>after:</c> value names the entry: by its id exactly, or a plan entry
    /// by its tag in any case, with or without the sigil.</summary>
    private static bool IsNamed(JsonElement entry, string value) =>
        TextOrNull(entry, "id") == value
        || (IsPlan(entry) && string.Equals(TextOrNull(entry, "plan")?.TrimStart('+'), value.TrimStart('+'), StringComparison.OrdinalIgnoreCase));

    private static bool IsPlan(JsonElement entry) => Text(entry, "level") == "plan";

    private static bool Reports(JsonElement item, JsonElement entry, string code) =>
        item.GetProperty("problems").EnumerateArray().Any(problem =>
            problem.GetProperty("line").GetInt32() == entry.GetProperty("line").GetInt32() && Text(problem, "code") == code);

    private static string? StatusOf(EntryStatus? status) => status is { } stated ? EntryTextParser.StatusToken(stated) : null;

    private static string Text(JsonElement element, string property) => element.GetProperty(property).GetString()!;

    private static string? TextOrNull(JsonElement element, string property) => element.GetProperty(property).GetString();

    private static IEnumerable<string> Texts(JsonElement element, string property) =>
        element.GetProperty(property).EnumerateArray().Select(value => value.GetString()!);

    private static IEnumerable<int> Positions(JsonElement entry) =>
        entry.GetProperty("waitsOn").EnumerateArray().Select(value => value.GetInt32());

    private static JsonElement Case(string name) =>
        Vector.GetProperty("cases").EnumerateArray().Single(item => item.GetProperty("name").GetString() == name);

    private static JsonElement LoadVector()
    {
        var path = Path.Combine(RepositoryRoot.Root.FullName, ".devbook", "_tools", "devbook-meta", "plan.vector.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    /// <summary>The roadmap as last saved; a refused import never reaches it.</summary>
    private sealed class SavedPlan : IRoadmapPlanRepository
    {
        public RoadmapPlan Stored { get; private set; } = RoadmapPlan.Empty();

        public Task<RoadmapPlan> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(RoadmapPlan.Empty());

        public Task SaveAsync(RoadmapPlan plan, CancellationToken cancellationToken = default)
        {
            Stored = plan;
            return Task.CompletedTask;
        }
    }

    private sealed class NoGatheredWork : IRoadmapItemRollup
    {
        public Task<RoadmapItemRollupDto> GatherAsync(RoadmapItemDto item, CancellationToken cancellationToken = default) =>
            Task.FromResult(RoadmapItemRollupDto.Empty);

        public Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherPlanAsync(RoadmapPlanDto plan, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>>(new Dictionary<Guid, RoadmapItemRollupDto>());
    }
}
