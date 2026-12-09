using System.Reflection;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Plans.DomainModels;

namespace Backlog.Modules.Work.Plans.UnitTests;

/// <summary>
/// The plan's links outward — a Task Link and a Knowledge Ref — and the shape that keeps
/// them links: the plan holds what it was given, never reads through it, never checks it,
/// and changes its parts only through itself. Each claim is a type shape or a negative
/// (decision 31), so these are ordinary tests, not rule proofs.
/// </summary>
public sealed class PlanLinkTests
{
    private static PlannedWindow Window(int startDay, int endDay) =>
        Assert.IsType<Ok<PlannedWindow>>(PlannedWindow.Create(new DateOnly(2026, 1, startDay), new DateOnly(2026, 1, endDay)).Value).Value;

    private static RoadmapItem Item(Guid id, string title, int startDay, int endDay, Guid[] dependsOn, KnowledgeReferences? knowledgeRefs = null) =>
        new(id, title, Window(startDay, endDay), PlanningPriority.Medium, RepositoryScope.Unfiled, PlanningLane.Default,
            Dependencies.Of(dependsOn), taskId: null, notes: null, knowledgeRefs: knowledgeRefs);

    /// <summary>The plan's own types — the aggregate and the parts it holds.</summary>
    private static readonly Type[] PlanTypes = [typeof(RoadmapPlan), typeof(RoadmapItem), typeof(Milestone), typeof(Dependencies), typeof(KnowledgeReferences)];

    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>Every type a plan type holds or is handed: its fields, and the parameters
    /// of its constructors and methods.</summary>
    private static IEnumerable<(Type Owner, string Member, Type Type)> TypesReached(Type owner) =>
        owner.GetFields(Declared).Select(field => (owner, field.Name, field.FieldType))
            .Concat(owner.GetConstructors(Declared).SelectMany(constructor => constructor.GetParameters().Select(parameter => (owner, ".ctor", parameter.ParameterType))))
            .Concat(owner.GetMethods(Declared).SelectMany(method => method.GetParameters().Select(parameter => (owner, method.Name, parameter.ParameterType))));

    private static bool IsATaskType(Type type)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? (type.IsArray ? type.GetElementType()! : type);
        return bare.Namespace is { } name
               && (name.StartsWith("Backlog.Modules.Work.Tasks", StringComparison.Ordinal)
                   || name.StartsWith("Backlog.Modules.Work.Abstractions.Tasks", StringComparison.Ordinal))
               || (bare.IsGenericType && bare.GetGenericArguments().Any(IsATaskType));
    }

    [Fact]
    public void ATaskLink_IsABareId_KeptAsGiven_EvenWhenItNamesNoTask()
    {
        Assert.Equal(typeof(Guid?), typeof(RoadmapItem).GetProperty(nameof(RoadmapItem.TaskId))!.PropertyType);

        // No task of this id exists anywhere: the plan has no task reader to ask, and
        // every operation keeps the id exactly as it was handed in.
        var nobody = Guid.NewGuid();
        var plan = RoadmapPlan.Empty();
        var item = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem("Refine the backlog", Window(5, 9), taskId: nobody).Value).Value;

        Assert.IsType<Ok<RoadmapItem>>(plan.Prioritise(item.Id, PlanningPriority.Critical).Value);
        Assert.IsType<Ok<RoadmapItem>>(plan.Reschedule(item.Id, Window(12, 16)).Value);
        Assert.IsType<Ok<RoadmapItem>>(plan.CompleteItem(item.Id, new DateOnly(2026, 1, 16)).Value);

        Assert.Equal(nobody, item.TaskId);
    }

    [Fact]
    public void TheTaskPriority_HasNoWayIntoThePlan()
    {
        // The plan's priority moves only through its own internal Prioritise(), which
        // takes a planning priority; nothing the plan holds or is handed is a task type.
        var prioritise = typeof(RoadmapItem).GetMethod("Prioritise", Declared)!;
        Assert.False(prioritise.IsPublic);
        Assert.Equal(typeof(PlanningPriority), Assert.Single(prioritise.GetParameters()).ParameterType);

        Assert.DoesNotContain(PlanTypes.SelectMany(TypesReached), reached => IsATaskType(reached.Type));
    }

    [Fact]
    public void AKnowledgeRef_DecidesNothingAboutThePlan()
    {
        Assert.Equal(typeof(IReadOnlyList<string>), typeof(KnowledgeReferences).GetProperty(nameof(KnowledgeReferences.Refs))!.PropertyType);

        // Two plans alike but for what their items reference — one pointing at a chapter
        // and a Brain note, one at nothing — answer every question about themselves alike.
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var referenced = KnowledgeReferences.Of([".devbook/domain/work/domain.md#plan", "#brain:projects/sync.md"]);

        RoadmapPlan Plan(KnowledgeReferences refs) => RoadmapPlan.Rehydrate(
            [Item(first, "Draft", 5, 9, [], refs), Item(second, "Review", 8, 12, [first], refs)],
            []);

        var withRefs = Plan(referenced);
        var without = Plan(KnowledgeReferences.Empty);

        Assert.Equal(Shape(without), Shape(withRefs));
        Assert.Equal(without.Contradictions(), withRefs.Contradictions());
        Assert.NotEmpty(withRefs.Contradictions());
        Assert.Equal(without.TagsInUse(), withRefs.TagsInUse());

        static IEnumerable<string> Shape(RoadmapPlan plan) =>
            plan.Nodes().Select(node => $"{node.Id} {node.Title} {node.Opens} {node.Closes} {string.Join(',', node.DependsOn)}");
    }

    [Fact]
    public void ADanglingTaskLinkAndAMissingKnowledgeRef_AreKeptAsWritten()
    {
        var nobody = Guid.NewGuid();
        string[] missing = ["docs/removed.md#gone", "#brain:archive/deleted.md"];
        var plan = RoadmapPlan.Empty();

        var item = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem("Work", Window(5, 9), taskId: nobody, knowledgeRefs: KnowledgeReferences.Of(missing)).Value).Value;
        Assert.Equal(nobody, item.TaskId);
        Assert.Equal(missing, item.KnowledgeRefs.Refs);

        Assert.IsType<Ok<RoadmapItem>>(plan.UpdateItem(item.Id, "Work", Window(5, 9), PlanningPriority.High, taskId: nobody, knowledgeRefs: KnowledgeReferences.Of(missing)).Value);
        Assert.Equal(nobody, item.TaskId);
        Assert.Equal(missing, item.KnowledgeRefs.Refs);

        var loaded = Assert.Single(RoadmapPlan.Rehydrate(plan.Items, plan.Milestones).Items);
        Assert.Equal(nobody, loaded.TaskId);
        Assert.Equal(missing, loaded.KnowledgeRefs.Refs);
    }

    [Theory]
    [InlineData(typeof(RoadmapItem))]
    [InlineData(typeof(Milestone))]
    [InlineData(typeof(Dependencies))]
    public void APartOfThePlan_ChangesOnlyThroughThePlan(Type part)
    {
        // Public: queries and the rehydrating constructor only. Every property is read-only
        // from outside, and every method that is not a getter or an object override is a
        // query — the mutators are internal, for RoadmapPlan alone.
        Assert.DoesNotContain(part.GetProperties(BindingFlags.Public | BindingFlags.Instance), property => property.SetMethod is { IsPublic: true });

        string[] objectMembers = [nameof(Equals), nameof(GetHashCode), nameof(ToString)];
        var publicMethods = part.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName && !objectMembers.Contains(method.Name))
            .Select(method => method.Name);
        string[] queries = part == typeof(Dependencies) ? [nameof(Dependencies.Contains)] : [];

        Assert.Equal(queries, publicMethods);
    }
}
