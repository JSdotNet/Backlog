using System.Reflection;

using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.UnitTests;

/// <summary>
/// The shape of a use case (local ADR 0085 §6), in each of Work's three areas — Tasks, Plans and
/// Goals — and in the Inbox, Sync, Repositories, Capture, Calendar, Events, Notifications, Sessions, Brain, Devbook, DevPc, Insights and Factory, each one area in its module's own namespace: one <c>public static class</c>
/// in its area holding its request, its answer, at most
/// one handler and, when an agent reaches it, the MCP <c>Tool</c> that only maps its arguments to
/// the request — so a tool calls exactly one handler — and an aggregate behaviour that takes its
/// data as one argument. A use case another context sends is split at the assembly line (§7): its
/// request and its <c>Response</c> in the module's Contracts, its handler <c>&lt;UseCase&gt;Handler</c> in
/// the module, and no façade between them. A query reads through its area's read port.
/// </summary>
public sealed class UseCaseFileTests
{
    private static readonly Type[] HandlerKinds = [typeof(ICommandHandler<,>), typeof(ICommandHandler<>), typeof(IQueryHandler<,>)];

    private static Assembly Work => typeof(TransitionItem).Assembly;

    private static Assembly WorkContracts => typeof(Backlog.Modules.Work.Contracts.Tasks.ChangeTaskStatus).Assembly;

    private static Assembly Inbox => typeof(Backlog.Modules.Inbox.GetInboxHandler).Assembly;

    private static Assembly InboxContracts => typeof(Backlog.Modules.Inbox.Contracts.GetInbox).Assembly;

    private static Assembly Sync => typeof(Backlog.Modules.Sync.PullTasks).Assembly;

    private static Assembly SyncContracts => typeof(Backlog.Modules.Sync.Contracts.SyncRoutes).Assembly;

    private static Assembly Repositories => typeof(Backlog.Modules.Repositories.ListRepositories).Assembly;

    private static Assembly RepositoriesContracts => typeof(Backlog.Modules.Repositories.Contracts.PullRequestStacks).Assembly;

    private static Assembly Capture => typeof(Backlog.Modules.Capture.RunCaptureHandler).Assembly;

    private static Assembly CaptureContracts => typeof(Backlog.Modules.Capture.Contracts.RunCapture).Assembly;

    private static Assembly EventsModule => typeof(Backlog.Modules.Events.IKnowledgeEventReads).Assembly;

    private static Assembly NotificationsModule => typeof(Backlog.Modules.Notifications.INotificationReads).Assembly;

    private static Assembly NotificationsContracts => typeof(Backlog.Modules.Notifications.Contracts.PublishNotification).Assembly;

    private static Assembly EventsContracts => typeof(Backlog.Modules.Events.Contracts.SpotKnowledgeEvent).Assembly;

    private static Assembly CalendarModule => typeof(Backlog.Modules.Calendar.StartShelfPlanHandler).Assembly;

    private static Assembly CalendarContracts => typeof(Backlog.Modules.Calendar.Contracts.StartShelfPlan).Assembly;

    private static Assembly SessionsModule => typeof(Backlog.Modules.Sessions.ListSessions).Assembly;

    private static Assembly SessionsContracts => typeof(Backlog.Modules.Sessions.Contracts.SessionRow).Assembly;

    private static Assembly BrainModule => typeof(Backlog.Modules.Brain.WriteNoteHandler).Assembly;

    private static Assembly BrainContracts => typeof(Backlog.Modules.Brain.Contracts.WriteNote).Assembly;

    private static Assembly DevbookModule => typeof(Backlog.Modules.Devbook.ReadChapter).Assembly;

    private static Assembly DevbookContracts => typeof(Backlog.Modules.Devbook.Contracts.AddRemark).Assembly;

    private static Assembly DevPcModule => typeof(Backlog.Modules.DevPc.ListDevToolsHandler).Assembly;

    private static Assembly DevPcContracts => typeof(Backlog.Modules.DevPc.Contracts.ListDevTools).Assembly;

    private static Assembly FactoryModule => typeof(Backlog.Modules.Factory.ReadFactoryConfigurationHandler).Assembly;

    private static Assembly FactoryContracts => typeof(Backlog.Modules.Factory.Contracts.ReadFactoryConfiguration).Assembly;

    private static Assembly InsightsModule => typeof(Backlog.Modules.Insights.GetNeedsYouHandler).Assembly;

    private static Assembly InsightsContracts => typeof(Backlog.Modules.Insights.Contracts.GetNeedsYou).Assembly;

    /// <summary>One area of a module that follows the shape — Work's Tasks, Plans and Goals, and the
    /// Inbox and Sync, each one area in its module's own namespace — and the least of each kind the rules must find
    /// in it, so a rule that finds nothing fails rather than passes.</summary>
    private sealed record Area(
        string Name, Assembly Module, Assembly Contracts, string Namespace, string ContractsNamespace,
        int Tools, int CommandHandlers, int QueryHandlers);

    private static Area WorkArea(string name, int tools, int commandHandlers, int queryHandlers) =>
        new(name, Work, WorkContracts, $"Backlog.Modules.Work.{name}", $"Backlog.Modules.Work.Contracts.{name}", tools, commandHandlers, queryHandlers);

    private static readonly IReadOnlyDictionary<string, Area> Areas = new Dictionary<string, Area>(StringComparer.Ordinal)
    {
        ["Tasks"] = WorkArea("Tasks", tools: 13, commandHandlers: 20, queryHandlers: 11),
        ["Plans"] = WorkArea("Plans", tools: 2, commandHandlers: 18, queryHandlers: 3),
        ["Goals"] = WorkArea("Goals", tools: 11, commandHandlers: 10, queryHandlers: 5),
        ["Inbox"] = new("Inbox", Inbox, InboxContracts, "Backlog.Modules.Inbox", "Backlog.Modules.Inbox.Contracts",
            Tools: 4, CommandHandlers: 30, QueryHandlers: 9),
        // Sync's service module (local ADR 0085 §11): one area in its own namespace, whose callers
        // are its own hosts, so it publishes no use case and holds no tool (see SyncPublishesNoUseCase).
        ["Sync"] = new("Sync", Sync, SyncContracts, "Backlog.Modules.Sync", "Backlog.Modules.Sync.Contracts",
            Tools: 0, CommandHandlers: 28, QueryHandlers: 15),
        // Repositories: one area in its own namespace, whose pull-request use cases the one
        // PullRequests builds over its cache (see RepositoriesPublishesNoUseCase).
        ["Repositories"] = new("Repositories", Repositories, RepositoriesContracts, "Backlog.Modules.Repositories", "Backlog.Modules.Repositories.Contracts",
            Tools: 1, CommandHandlers: 5, QueryHandlers: 4),
        // Capture: one area, one use case, RunCapture, published in its Contracts.
        ["Capture"] = new("Capture", Capture, CaptureContracts, "Backlog.Modules.Capture", "Backlog.Modules.Capture.Contracts",
            Tools: 0, CommandHandlers: 1, QueryHandlers: 0),
        // Calendar: one area, which owns no data (local ADR 0099 §3). Its three writes are
        // published in its Contracts and sent as the owning context's commands; its three layer
        // reads project through its read ports, answered by the joins in FileSystem/.
        ["Calendar"] = new("Calendar", CalendarModule, CalendarContracts, "Backlog.Modules.Calendar", "Backlog.Modules.Calendar.Contracts",
            Tools: 0, CommandHandlers: 3, QueryHandlers: 3),
        // Events: one area. The pane's reads and writes, the To Event route's spot and the Calendar's
        // decided events are published in its Contracts; the phone's attachment request, the Desktop
        // clock's harvest filing and the agent's add_knowledge_event are the module's own.
        ["Events"] = new("Events", EventsModule, EventsContracts, "Backlog.Modules.Events", "Backlog.Modules.Events.Contracts",
            Tools: 1, CommandHandlers: 26, QueryHandlers: 7),
        // Notifications: one area. Every write and read a caller sends is published in its Contracts; the nine
        // MCP tools are the module's own, each answering the payload tools/list publishes.
        ["Notifications"] = new("Notifications", NotificationsModule, NotificationsContracts, "Backlog.Modules.Notifications", "Backlog.Modules.Notifications.Contracts",
            Tools: 9, CommandHandlers: 15, QueryHandlers: 7),
        // Sessions: one area. Its use cases are its 24 MCP tools, which no other code sends (see
        // SessionsPublishesNoUseCase); three of them answer nothing (record_prompt, set_run_context,
        // finish_run), so they are not counted as command handlers with a result.
        ["Sessions"] = new("Sessions", SessionsModule, SessionsContracts, "Backlog.Modules.Sessions", "Backlog.Modules.Sessions.Contracts",
            Tools: 24, CommandHandlers: 13, QueryHandlers: 8),
        // Brain: one area. Every write the pane, the Inbox's To Brain and a harvested Talk note send is
        // published in its Contracts; capture_note and list_brain_reviews are the module's own tools.
        ["Brain"] = new("Brain", BrainModule, BrainContracts, "Backlog.Modules.Brain", "Backlog.Modules.Brain.Contracts",
            Tools: 2, CommandHandlers: 17, QueryHandlers: 1),
        // Devbook: one area. The remark, subject-state and sync-direction writes its panes and the
        // Brain's pane send are published in its Contracts; its twelve MCP tools are the module's own.
        ["Devbook"] = new("Devbook", DevbookModule, DevbookContracts, "Backlog.Modules.Devbook", "Backlog.Modules.Devbook.Contracts",
            Tools: 12, CommandHandlers: 12, QueryHandlers: 7),
        // DevPc: one area. Every read and write the tools pane sends is published in its Contracts,
        // each handled over IDevToolService; it has no MCP tool.
        ["DevPc"] = new("DevPc", DevPcModule, DevPcContracts, "Backlog.Modules.DevPc", "Backlog.Modules.DevPc.Contracts",
            Tools: 0, CommandHandlers: 12, QueryHandlers: 2),
        // Insights: one area. Every read and refresh the surface's parts send is published in its
        // Contracts, each handled over the derivation that computes it; it has no MCP tool. Its four
        // refreshes answer nothing, so no command handler with a result is counted.
        ["Insights"] = new("Insights", InsightsModule, InsightsContracts, "Backlog.Modules.Insights", "Backlog.Modules.Insights.Contracts",
            Tools: 0, CommandHandlers: 0, QueryHandlers: 14),
        // Factory: one area. The Factory tab's reads and writes are published in its Contracts, each
        // handled over the module's configurations, autonomy or pauses; its six sequencer tools are
        // the module's own.
        ["Factory"] = new("Factory", FactoryModule, FactoryContracts, "Backlog.Modules.Factory", "Backlog.Modules.Factory.Contracts",
            Tools: 6, CommandHandlers: 11, QueryHandlers: 7),
    };

    /// <summary>
    /// Why Sync's area has no published use case and no tool, its written exception to the
    /// published-use-case and tool rules (local ADR 0085 §13). Its one caller is its own cloud host,
    /// <c>Backlog.Sync.Api</c>, which maps the HTTP routes to the handlers; every request takes
    /// a domain type such as the <c>OwnerScope</c> a verified token names, which <c>.Contracts</c> cannot carry; and
    /// the remote connector's <c>capture_to_inbox</c> is that host's tool, read off the access token,
    /// not an agent tool of the desktop's surface.
    /// </summary>
    private const string SyncPublishesNoUseCase =
        "Sync's handlers are sent by its own cloud host only, which maps its HTTP routes to them; the remote capture tool is that host's.";

    /// <summary>
    /// Why Repositories' area publishes no use case, its written exception to the published-use-case
    /// rule (local ADR 0085 §13). Its pull-request use cases are built by the one <c>PullRequests</c>
    /// over its one cache (local ADR 0102 §10), and every reader — the pane, the session card, a
    /// task's row, Goals and the Factory — reads and acts through <c>IPullRequests</c>, which also
    /// answers the kept statuses and the change every reader redraws on; <c>list_repositories</c> is
    /// its tool's own.
    /// </summary>
    private const string RepositoriesPublishesNoUseCase =
        "Repositories' pull-request use cases are built by the one PullRequests over its cache, which every reader reaches through IPullRequests; list_repositories is its tool's.";

    /// <summary>
    /// Why Sessions' area publishes no use case, its written exception to the published-use-case rule
    /// (local ADR 0085 §13). Its use cases are its MCP tools', which only an agent sends. The callers
    /// beside the tools reach Sessions through the ports its Contracts publish and keep: the delivery
    /// surface's <c>IDeliverySurfaceLifecycle</c> — the <c>delivery.surface.lifecycle@1</c> capability,
    /// sent by Factory's run records and gates and by the validation answers — the
    /// <c>IQuestionRelay</c>, which holds a session's open waits in memory for Notifications and Factory,
    /// the <c>ISessionRequestStore</c> Work queues, moves, cancels and links requests through, and the
    /// read ports Work and Insights read sessions and waiting questions through.
    /// </summary>
    private const string SessionsPublishesNoUseCase =
        "Sessions' use cases are its MCP tools, which only an agent sends; the other contexts reach it through the ports its Contracts publish: IDeliverySurfaceLifecycle, IQuestionRelay, the ISessionRequestStore Work writes the queue through, and the session and question read ports.";

    /// <summary>The areas whose use cases no other code sends, each with its reason.</summary>
    private static readonly IReadOnlyDictionary<string, string> PublishesNoUseCase = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Sync"] = SyncPublishesNoUseCase,
        ["Repositories"] = RepositoriesPublishesNoUseCase,
        ["Sessions"] = SessionsPublishesNoUseCase,
    };

    public static TheoryData<string> AreaNames => [.. Areas.Keys];

    /// <summary>The use-case classes: the static classes directly in the area's namespace, public or not,
    /// that hold a request, a handler or a tool.</summary>
    private static List<Type> UseCases(Area area) =>
    [
        .. StaticClassesIn(area.Module, area.Namespace)
            .Where(type => RequestOf(type) is not null || ToolOf(type) is not null || HandlersNestedIn(type).Count > 0)
    ];

    /// <summary>The published use-case classes: the public static classes directly in Work.Contracts' namespace for the area.</summary>
    private static List<Type> PublishedUseCases(Area area) =>
    [
        .. StaticClassesIn(area.Contracts, area.ContractsNamespace)
            .Where(type => type.IsPublic && RequestOf(type) is not null)
    ];

    private static List<Type> StaticClassesIn(Assembly assembly, string @namespace) =>
    [
        .. assembly.GetTypes().Where(type =>
            type is { IsClass: true, IsAbstract: true, IsSealed: true, IsNested: false }
            && type.Namespace == @namespace)
    ];

    /// <summary>Every handler of the area in the module: a use case's nested handler, or the
    /// <c>&lt;UseCase&gt;Handler</c> of a published one.</summary>
    private static List<Type> Handlers(Area area) =>
    [
        .. area.Module.GetTypes().Where(type =>
            type is { IsClass: true, IsAbstract: false }
            && type.Namespace == area.Namespace
            && HandlerInterfaces(type).Any())
    ];

    private static IEnumerable<Type> HandlerInterfaces(Type type) =>
        type.GetInterfaces().Where(contract => contract.IsGenericType && HandlerKinds.Contains(contract.GetGenericTypeDefinition()));

    /// <summary>Public or not: a part a rule cannot see passes it.</summary>
    private const BindingFlags AnyAccess = BindingFlags.Public | BindingFlags.NonPublic;

    private static List<Type> HandlersNestedIn(Type useCase) =>
        [.. useCase.GetNestedTypes(AnyAccess).Where(nested => HandlerInterfaces(nested).Any())];

    private static Type? RequestOf(Type useCase) =>
        useCase.GetNestedType("Command", AnyAccess) ?? useCase.GetNestedType("Query", AnyAccess);

    private static Type? ToolOf(Type useCase) => useCase.GetNestedType("Tool", AnyAccess);

    private static ConstructorInfo[] ConstructorsOf(Type type) => type.GetConstructors(AnyAccess | BindingFlags.Instance);

    private static List<MethodInfo> ToolMethodsOf(Type tool) =>
        [.. tool.GetMethods(AnyAccess | BindingFlags.Instance | BindingFlags.Static).Where(method => method.IsDefined(typeof(McpServerToolAttribute), inherit: false))];

    [Fact]
    public void The_scan_sees_a_non_public_use_case()
    {
        var sample = typeof(HiddenUseCase);

        Assert.Contains(sample, UseCases(new Area("Sample", sample.Assembly, sample.Assembly, sample.Namespace!, sample.Namespace!, 0, 0, 0)));
    }

    [Fact]
    public void The_scan_sees_the_non_public_types_of_a_use_case()
    {
        Assert.Equal(["Handler", "SecondHandler"], HandlersNestedIn(typeof(HiddenUseCase)).Select(handler => handler.Name).Order(StringComparer.Ordinal));
        Assert.Equal(typeof(HiddenUseCase.Command), RequestOf(typeof(HiddenUseCase)));
        Assert.Equal(typeof(HiddenUseCase.Tool), ToolOf(typeof(HiddenUseCase)));
    }

    [Fact]
    public void The_scan_sees_the_non_public_members_of_a_tool()
    {
        Assert.Equal(typeof(ICommandHandler<HiddenUseCase.Command>), Assert.Single(Assert.Single(ConstructorsOf(typeof(HiddenUseCase.Tool))).GetParameters()).ParameterType);
        Assert.Equal(["First", "Second"], ToolMethodsOf(typeof(HiddenUseCase.Tool)).Select(method => method.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// No handler of the area sits anywhere but directly in its namespace: a <c>Features/</c> slice
    /// folder, which put a use case in a namespace of its own, cannot come back.
    /// </summary>
    [Theory]
    [MemberData(nameof(AreaNames))]
    public void Every_handler_sits_in_its_areas_namespace(string name)
    {
        var area = Areas[name];

        var misplaced = area.Module.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && HandlerInterfaces(type).Any())
            .Where(type => type.Namespace?.StartsWith(area.Namespace + ".", StringComparison.Ordinal) == true)
            .Select(type => type.FullName)
            .ToList();

        Assert.True(
            misplaced.Count == 0,
            $"A {name} handler sits in its use case's file, directly in {area.Namespace}:\n" + string.Join('\n', misplaced));
    }

    [Theory]
    [MemberData(nameof(AreaNames))]
    public void A_use_case_class_holds_at_most_one_handler(string name)
    {
        var useCases = UseCases(Areas[name]);
        // Capture's one use case is published, so its module holds a handler and no use-case class.
        Assert.NotEmpty(useCases.Concat(PublishedUseCases(Areas[name])));
        if (name == "Tasks")
        {
            Assert.Contains(typeof(SyncLinkedTasks), useCases);
            Assert.Contains(typeof(TransitionItem), useCases);
        }

        var offenders = useCases
            .Select(useCase => (useCase, Handlers: HandlersNestedIn(useCase)))
            .Where(row => row.Handlers.Count > 1)
            .Select(row => $"{row.useCase.Name}: {string.Join(", ", row.Handlers.Select(handler => handler.Name))}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A use case is one handler; split these into a use case each:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// No code of the area outside a use case holds a tool: a tool class of many tools — Tasks'
    /// <c>TrackerTools</c>, Goals' <c>GoalTools</c> and <c>ImpedimentTools</c>, Plans'
    /// <c>RoadmapTools</c> — dissolved into the use-case files and cannot come back.
    /// </summary>
    [Theory]
    [MemberData(nameof(AreaNames))]
    public void Every_tool_is_the_nested_tool_of_a_use_case(string name)
    {
        var area = Areas[name];
        var tools = area.Module.GetTypes()
            .Where(type => type.IsDefined(typeof(McpServerToolTypeAttribute), inherit: false))
            .Where(type => type.Namespace?.StartsWith(area.Namespace, StringComparison.Ordinal) == true)
            .ToList();

        Assert.True(tools.Count >= area.Tools, $"Only {tools.Count} {name} tools found.");

        var misplaced = tools
            .Where(tool => !ToolsOfAnotherAppsServer.ContainsKey(tool))
            .Where(tool => tool.Name != "Tool" || tool.DeclaringType is not { } useCase || !UseCases(area).Contains(useCase))
            .Select(tool => tool.FullName)
            .ToList();

        Assert.True(
            misplaced.Count == 0,
            $"A {name} tool is the nested Tool of its use case's static class:\n" + string.Join('\n', misplaced));
    }

    /// <summary>The tool classes another app's MCP server serves, off Backlog's one tool list, and why
    /// each is not a <c>Tool</c> per use case: a written exception to local ADR 0085 §6.</summary>
    private static readonly IReadOnlyDictionary<Type, string> ToolsOfAnotherAppsServer = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.DevPc.Mcp.DevPcsMcpTools)] =
            "Dev PCs' own server (local ADR 0103 §6) reads the list the app has open, which Backlog's hosts do not compose, so its handlers could not join AddDevPcUseCases."
    };

    /// <summary>
    /// A tool takes one constructor argument, the handler of its own use case's request, and
    /// publishes one tool method: with no other dependency it can only map its arguments and call
    /// that handler.
    /// </summary>
    [Theory]
    [MemberData(nameof(AreaNames))]
    public void A_tool_calls_exactly_one_handler_its_own_use_cases(string name)
    {
        var tools = UseCases(Areas[name])
            .Select(ToolOf)
            .OfType<Type>()
            .ToList();

        if (Areas[name].Tools == 0)
        {
            Assert.True(tools.Count == 0, $"{name} holds no tool.");
            return;
        }

        Assert.NotEmpty(tools);

        var offenders = new List<string>();
        foreach (var tool in tools)
        {
            var constructors = ConstructorsOf(tool);
            var parameters = constructors is [var constructor] ? constructor.GetParameters() : [];
            var handler = parameters is [var only] ? only.ParameterType : null;

            if (handler is not { IsInterface: true, IsGenericType: true } || !HandlerKinds.Contains(handler.GetGenericTypeDefinition()))
                offenders.Add($"{tool.DeclaringType!.Name}.Tool takes ({string.Join(", ", parameters.Select(p => p.ParameterType.Name))}), not one handler");
            else if (handler.GenericTypeArguments[0].DeclaringType != tool.DeclaringType)
                offenders.Add($"{tool.DeclaringType!.Name}.Tool calls the handler of {handler.GenericTypeArguments[0].FullName}, not its own use case's");

            var methods = ToolMethodsOf(tool);
            if (methods.Count != 1)
                offenders.Add($"{tool.DeclaringType!.Name}.Tool publishes {methods.Count} tools, not one");
            else if (methods[0].GetCustomAttribute<McpServerToolAttribute>()!.Name != (string?)tool.GetField("Name")?.GetRawConstantValue())
                offenders.Add($"{tool.DeclaringType!.Name}.Tool publishes a tool not named by its Name constant");
        }

        Assert.True(offenders.Count == 0, string.Join('\n', offenders));
    }

    /// <summary>
    /// A use case another context sends keeps its request and its answer in Work.Contracts and
    /// its one handler in the module, named for it, and handling that request - so a caller
    /// injects <c>ICommandHandler&lt;…&gt;</c> or <c>IQueryHandler&lt;…&gt;</c> and nothing else.
    /// </summary>
    [Theory]
    [MemberData(nameof(AreaNames))]
    public void A_published_use_case_has_its_one_handler_in_the_module(string name)
    {
        var area = Areas[name];
        var published = PublishedUseCases(area);
        if (name == "Tasks")
        {
            Assert.Contains(typeof(Backlog.Modules.Work.Contracts.Tasks.ChangeTaskStatus), published);
            Assert.Contains(typeof(Backlog.Modules.Work.Contracts.Tasks.ListTasks), published);
        }
        else if (PublishesNoUseCase.TryGetValue(name, out var reason))
        {
            Assert.True(published.Count == 0, reason);
        }
        else
        {
            Assert.NotEmpty(published);
        }

        var offenders = new List<string>();
        foreach (var useCase in published)
        {
            var request = RequestOf(useCase)!;
            var handlers = Handlers(area)
                .Where(handler => HandlerInterfaces(handler).Any(contract => contract.GenericTypeArguments[0] == request))
                .ToList();

            if (handlers is not [var only])
                offenders.Add($"{useCase.Name}: {handlers.Count} handlers in the module, not one");
            else if (only.Name != useCase.Name + "Handler" || only.IsNested)
                offenders.Add($"{useCase.Name}: handled by {only.FullName}, not {area.Namespace}.{useCase.Name}Handler");
        }

        Assert.True(offenders.Count == 0, string.Join('\n', offenders));
    }

    /// <summary>
    /// The Tasks command handlers whose answer is a wire record of the MCP surface rather than a
    /// type of their own use case, each with its written reason (local ADR 0085 §13).
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> TasksSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(CreateItem.Handler)] = "create_item answers the EntryRefPayload find_item answers too: one wire shape for an entry reference across the tool surface.",
        [typeof(SetItemDevbookReferences.Handler)] = "set_devbook_references answers the DevbookReferencesPayload list_devbook_references answers: the write and the read describe the same references.",
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for Plans.</summary>
    private static readonly IReadOnlyDictionary<Type, string> PlansSharedAnswers = new Dictionary<Type, string>
    {
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for Goals.</summary>
    private static readonly IReadOnlyDictionary<Type, string> GoalsSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Work.Goals.CreateGoalForAgent.Handler)] = "create_goal answers the GoalPayload every goal tool answers: one wire shape for a goal across the tool surface.",
        [typeof(Backlog.Modules.Work.Goals.UpdateGoal.Handler)] = "update_goal answers the GoalPayload, as create_goal does.",
        [typeof(Backlog.Modules.Work.Goals.AttachToGoalForAgent.Handler)] = "attach_to_goal answers the GoalPayload, as create_goal does.",
        [typeof(Backlog.Modules.Work.Goals.DetachFromGoalForAgent.Handler)] = "detach_from_goal answers the GoalPayload, as create_goal does.",
        [typeof(Backlog.Modules.Work.Goals.RaiseImpedimentForAgent.Handler)] = "raise_impediment answers the ImpedimentPayload every impediment tool answers: one wire shape for an impediment across the tool surface.",
        [typeof(Backlog.Modules.Work.Goals.SetImpedimentState.Handler)] = "set_impediment_state answers the ImpedimentPayload, as raise_impediment does.",
        [typeof(Backlog.Modules.Work.Goals.LinkToImpediment.Handler)] = "link_to_impediment answers the ImpedimentPayload, as raise_impediment does.",
        [typeof(Backlog.Modules.Work.Goals.UnlinkFromImpediment.Handler)] = "unlink_from_impediment answers the ImpedimentPayload, as raise_impediment does.",
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for the Inbox.</summary>
    private static readonly IReadOnlyDictionary<Type, string> InboxSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Inbox.CaptureItemHandler)] = "A capture answers the InboxItemDto the snapshot lists: the pane shows the new row as every other.",
        [typeof(Backlog.Modules.Inbox.CreateListHandler)] = "A new list answers the InboxListDto the snapshot lists, as a capture answers its row.",
        [typeof(Backlog.Modules.Inbox.CreateGroupHandler)] = "A new group answers the InboxGroupDto the snapshot lists, as a capture answers its row.",
        [typeof(Backlog.Modules.Inbox.RouteToBacklogHandler)] = "A routing answers the InboxRoutedDto the backlog target writes and a batch answers per item: one shape for what routing made.",
        [typeof(Backlog.Modules.Inbox.ReceiveCapture.Handler)] = "The intake's outcome, InboxIntakeOutcome, is the sync port's answer, shared by a capture and a note.",
        [typeof(Backlog.Modules.Inbox.ReceiveNote.Handler)] = "As ReceiveCapture: the intake port answers one outcome for a capture and a note.",
        [typeof(Backlog.Modules.Inbox.ArchiveInboxItem.Handler)] = "archive_inbox_item answers the InboxItemSummaryPayload capture_to_inbox answers too: one wire shape for an item across the write tools.",
        [typeof(Backlog.Modules.Inbox.CaptureToInbox.Handler)] = "capture_to_inbox answers the InboxItemSummaryPayload, as archive_inbox_item does.",
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for Events: every edit of an event answers it as the
    /// editor reads it, and the agent's add answers the wire record it always published.</summary>
    private const string NotificationToolPayload =
        "The tool's payload, which tools/list publishes as its output schema: an answer of its own would change the published tool list.";

    private const string TheAcceptedAnswer =
        "The accepted answer as every channel reads it back - the phone's reply, the shell's centre, a Windows notification, an agent - so each caller reads the one shape the exchange carries.";

    private static readonly IReadOnlyDictionary<Type, string> NotificationsSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Notifications.AcceptNotificationReplyHandler)] = TheAcceptedAnswer,
        [typeof(Backlog.Modules.Notifications.AnswerNotificationHandler)] = TheAcceptedAnswer,
        [typeof(Backlog.Modules.Notifications.NotifyPerson.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Notifications.AskPerson.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Notifications.GetAgentAnswer.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Notifications.CloseForAgent.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Notifications.AnswerQuestion.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Notifications.ClearNotifications.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Notifications.ProposeRestore.Handler)] = NotificationToolPayload,
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for Sessions: every write tool answers the payload
    /// tools/list publishes as its output schema, as Notifications' do.</summary>
    private static readonly IReadOnlyDictionary<Type, string> SessionsSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Sessions.OpenDashboard.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.StartRun.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.UpdateStage.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.ReportScheduleRun.Handler)] = "report_schedule_run answers the ScheduleRunReportPayload the hook's POST /schedule-runs route answers too: one shape for a report however it arrives.",
        [typeof(Backlog.Modules.Sessions.ClaimSessionRequest.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.MarkSessionRequest.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.ClaimDelivery.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.MarkDelivery.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.SetDispatchPaused.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.SetKillSwitch.Handler)] = "set_kill_switch answers the AgentLimitsPayload get_agent_limits answers: the limits read back after the write.",
        [typeof(Backlog.Modules.Sessions.ResumeRepository.Handler)] = "resume_repository answers the AgentLimitsPayload, as set_kill_switch does.",
        [typeof(Backlog.Modules.Sessions.CheckIn.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Sessions.RecordDigest.Handler)] = "record_digest answers the DigestEntryPayload each line of list_digest is: one wire shape for a digest line.",
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for the Brain: a write answers the outcome record its
    /// store answered before the use case was cut, which the pane reads, and capture_note its tool's payload.</summary>
    private const string BrainAnswersTheStoresOutcome =
        "The outcome record the Brain's store answers and the pane reads - where the note went or why it was refused - shared by the writes of one kind, so each screen reads one shape whichever write it sent.";

    private static readonly IReadOnlyDictionary<Type, string> BrainSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Brain.WriteNoteHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.FileInboxNoteHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.JournalInboxNoteHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.ProcessInboxNoteHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.RateBookHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.SetBookNoteHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.MarkBookReadHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.AddBookHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.AddMeetingHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.AddPersonHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.CreateTaskFromNoteHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.CreateTasksFromNoteHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.AppendJournalEntryHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.SendJournalTasksToInboxHandler)] = BrainAnswersTheStoresOutcome,
        [typeof(Backlog.Modules.Brain.CaptureNote.Handler)] = NotificationToolPayload,
    };

    private static readonly IReadOnlyDictionary<Type, string> EventsSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Events.AddKnowledgeEventHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.AddDetailedKnowledgeEventHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.RenameKnowledgeEventHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.MoveKnowledgeEventHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SkipKnowledgeEventHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventDatesHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventPlaceHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventLinkHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventWhatToLearnHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventKeyDatesHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventTicketHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventCostHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventVerdictHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.SetEventSeriesHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.LinkBrainNoteHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.RelinkBrainNoteHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.UnlinkEventNoteHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.AddPrepTaskHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.LinkExistingTaskHandler)] = EventsAnswerTheEvent,
        [typeof(Backlog.Modules.Events.StartEventSeriesHandler)] = "A new series answers the EventSeriesDto the series list and an event's series both read.",
        [typeof(Backlog.Modules.Events.AddKnowledgeEventForAgent.Handler)] = "add_knowledge_event answers the KnowledgeEventPayload wire record it has always published; changing it would change tools/list.",
    };

    private const string EventsAnswerTheEvent =
        "An edit answers the KnowledgeEventDto the editor reads, as Get does, so the pane shows the event as saved in one shape whichever field changed.";

    /// <summary>As <see cref="TasksSharedAnswers"/>, for Sync: the three steps of a browser sign-in
    /// that answer the address the browser is sent on to, which the host answers as a redirect.</summary>
    private static readonly IReadOnlyDictionary<Type, string> SyncSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Sync.CompleteOwnerSignIn.Handler)] = "The owner's sign-in answers the address the browser is redirected to, which the host answers as a 302; a Response would wrap that one Uri.",
        [typeof(Backlog.Modules.Sync.StartConnectorAuthorization.Handler)] = "As CompleteOwnerSignIn: the authorization step answers where the browser goes next.",
        [typeof(Backlog.Modules.Sync.DecideConnectorConsent.Handler)] = "As CompleteOwnerSignIn: the consent decision answers the client's redirect with its code or its error.",
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for Repositories, Capture and Calendar: none, since their
    /// commands answer a bare <c>Result</c> or their own <c>Response</c>.</summary>
    private static readonly IReadOnlyDictionary<Type, string> NoSharedAnswers = new Dictionary<Type, string>();

    private static IReadOnlyDictionary<Type, string> SharedAnswers(string name) => name switch
    {
        "Tasks" => TasksSharedAnswers,
        "Plans" => PlansSharedAnswers,
        "Inbox" => InboxSharedAnswers,
        "Sync" => SyncSharedAnswers,
        "Goals" => GoalsSharedAnswers,
        "Events" => EventsSharedAnswers,
        "Notifications" => NotificationsSharedAnswers,
        "Sessions" => SessionsSharedAnswers,
        "Brain" => BrainSharedAnswers,
        "Devbook" => DevbookSharedAnswers,
        "DevPc" => DevPcSharedAnswers,
        "Factory" => FactorySharedAnswers,
        _ => NoSharedAnswers,
    };

    /// <summary>
    /// The query handlers that reason over the aggregate rather than project its columns, each with
    /// its written reason (local ADR 0085 §13): the Inbox's classifier, relation finder and batch
    /// proposal read the item's rules, not a row.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> QueriesOverTheAggregate = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Notifications.ListNeedsYou.Handler)] = "Reads no row of its own: it lists through ListNotifications, then places each question with the host's repository reader and the questions held for a project manager, which no notification row holds.",
        [typeof(Backlog.Modules.Notifications.ListChangeSets.Handler)] = "Reads the change journal, a SharedKernel port the host answers, not a notification row.",
        [typeof(Backlog.Modules.Inbox.SuggestHandler)] = "The suggestions are the classifier's reading of the item - its kind, its tags, its dismissed keys - which the aggregate holds.",
        [typeof(Backlog.Modules.Inbox.SuggestManyHandler)] = "As SuggestHandler, for many items in one read.",
        [typeof(Backlog.Modules.Inbox.RelatedHandler)] = "The relation finder compares items by their words and routing, which the aggregate holds.",
        [typeof(Backlog.Modules.Events.GetKnowledgeEventHandler)] = "The editor's read answers the same KnowledgeEventDto every pane write answers, through the one KnowledgeEventViews mapping, so a read and a write's answer cannot drift; it reads RemoveOffered, a rule of the aggregate, and joins the Brain's notes and Tasks' facts, which no event row holds.",
        [typeof(Backlog.Modules.Events.ListPendingAddressLookupsHandler)] = "The addresses Not looked up yet are the aggregate's own lookup state, read as the pass is about to change it.",
        [typeof(Backlog.Modules.Events.GeocodeEventAddressHandler)] = "Reads the one event's address to send it, and asks the aggregate whether a lookup is still due; it writes nothing, so the geocoder runs outside any transaction.",
        [typeof(Backlog.Modules.Events.ListBrainNoteCandidatesHandler)] = "The note picker's candidates are the Brain's, read through Events' IEventBrainNotes port; Events stores none.",
        [typeof(Backlog.Modules.Inbox.ProposeBatchHandler)] = "The dependency proposal reads the items' routing rules and order, which the aggregate holds.",
    };

    /// <summary>
    /// The Sync query handlers that read their own store rather than an <c>I…Reads</c> port, each with
    /// its written reason (local ADR 0085 §13). They are still held to the rest of the rule: no write
    /// repository and no other use case's handler.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> SyncQueriesWithoutAReadPort = new Dictionary<Type, string>
    {
        // Sync's stores are the exchange's document stores, answered by in-memory adapters here and by
        // Cosmos DB, Blob Storage and Web PubSub in the cloud host (local ADR 0085 §11). A replica's
        // document is the wire record itself, so a pull or a list builds no aggregate to project from,
        // and a separate read port would be a second interface on each store, implemented again in both
        // hosts' adapters, for no column it leaves out. The device and connector reads load the few
        // small records an owner has.
        [typeof(Backlog.Modules.Sync.PullTasks.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.PullSessions.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.PullAnnotations.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.PullDevbookSubjects.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.PullFactoryConfigurations.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.PullKnowledgeEvents.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.PullNotifications.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.ListInbox.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.ListNotificationReplies.Handler)] = SyncReadsItsStore,
        [typeof(Backlog.Modules.Sync.ReadAttachment.Handler)] = "An attachment's bytes stream from the attachment store; there are no columns to select.",
        [typeof(Backlog.Modules.Sync.NegotiateNotificationNudge.Handler)] = "The nudge negotiation asks the Web PubSub channel for a client address; it reads no store.",
        [typeof(Backlog.Modules.Sync.ListDevices.Handler)] = SyncReadsItsRegistry,
        [typeof(Backlog.Modules.Sync.DescribeOwner.Handler)] = SyncReadsItsRegistry,
        [typeof(Backlog.Modules.Sync.DescribeConnector.Handler)] = SyncReadsItsRegistry,
        [typeof(Backlog.Modules.Sync.DescribeConnectorConsent.Handler)] = SyncReadsItsRegistry,
    };

    /// <summary>
    /// The Sessions query handlers, which read the ports its Contracts publish rather than an
    /// <c>I…Reads</c> port, each with its written reason (local ADR 0085 §13). Sessions keeps no
    /// aggregate: every port answers records the Sessions pane reads too, and the queries project
    /// those into the tool's payload. A read port beside each would be a second interface over the
    /// same files and tables for no column it leaves out.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> SessionsQueriesWithoutAReadPort = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Sessions.ListSessions.Handler)] = SessionsReadsItsPorts,
        [typeof(Backlog.Modules.Sessions.ListRuns.Handler)] = SessionsReadsItsPorts,
        [typeof(Backlog.Modules.Sessions.GetRun.Handler)] = SessionsReadsItsPorts,
        [typeof(Backlog.Modules.Sessions.ListRunUsage.Handler)] = SessionsReadsItsPorts,
        [typeof(Backlog.Modules.Sessions.ListSessionRequests.Handler)] = SessionsReadsItsPorts,
        [typeof(Backlog.Modules.Sessions.ListDeliveries.Handler)] = SessionsReadsItsPorts,
        [typeof(Backlog.Modules.Sessions.GetAgentLimits.Handler)] = SessionsReadsItsPorts,
        [typeof(Backlog.Modules.Sessions.ListDigest.Handler)] = SessionsReadsItsPorts,
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for the Devbook: a pane write answers the record its
    /// store answers, which the panes and the replication already read, and a tool the payload
    /// tools/list publishes.</summary>
    private const string DevbookAnswersTheStoresRecord =
        "The record the Devbook's store answers - the remark as stored, the subject's outcome, the statement in the direction map, the removed ids - which the panes and the replication read, so each screen reads one shape whichever write it sent.";

    private static readonly IReadOnlyDictionary<Type, string> DevbookSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Devbook.AddRemarkHandler)] = DevbookAnswersTheStoresRecord,
        [typeof(Backlog.Modules.Devbook.ReplyToRemarkHandler)] = DevbookAnswersTheStoresRecord,
        [typeof(Backlog.Modules.Devbook.RemoveResolvedRemarksHandler)] = DevbookAnswersTheStoresRecord,
        [typeof(Backlog.Modules.Devbook.SetSubjectStateHandler)] = DevbookAnswersTheStoresRecord,
        [typeof(Backlog.Modules.Devbook.ApproveSubjectHandler)] = DevbookAnswersTheStoresRecord,
        [typeof(Backlog.Modules.Devbook.AcceptSubjectHandler)] = DevbookAnswersTheStoresRecord,
        [typeof(Backlog.Modules.Devbook.SetSyncDirectionHandler)] = DevbookAnswersTheStoresRecord,
        [typeof(Backlog.Modules.Devbook.ResolveAnnotation.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Devbook.SetDecisionState.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Devbook.PostNote.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Devbook.ResolveNote.Handler)] = NotificationToolPayload,
        [typeof(Backlog.Modules.Devbook.RemoveResolvedNotes.Handler)] = NotificationToolPayload,
    };

    /// <summary>As <see cref="TasksSharedAnswers"/>, for Dev PC Management: every tools-pane write answers
    /// the <c>DevToolActionResult</c> the port answers - whether it worked and the sentence the pane shows.</summary>
    private const string DevPcAnswersThePortsResult =
        "The DevToolActionResult the tools port answers - whether the step worked and the sentence the pane shows - shared by every write, since the pane reports each the same way and re-reads the catalog when one worked.";

    private static readonly IReadOnlyDictionary<Type, string> DevPcSharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.DevPc.UpdateDevToolHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.UpdateAllDevToolsHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.UpdateDevToolPluginsHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.EnableDevToolHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.DisableDevToolHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.FollowDevToolListHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.AcknowledgeDevToolHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.CreateDevToolCatalogHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.CreateDevToolCatalogFromMachineHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.AddDevToolHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.RemoveDevToolHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.ImportDevToolsHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.RemoveCachedDevToolVersionHandler)] = DevPcAnswersThePortsResult,
        [typeof(Backlog.Modules.DevPc.RemoveStaleDevToolCacheHandler)] = DevPcAnswersThePortsResult,
    };

    private const string FactorySequencerAnswer =
        "The JSON object delivery.sequencer@1 answers - the step a run stands at, a gate's answer - shared by every sequencer write, since the wire shape is devbook's contract, not a type of the module's.";

    private const string FactoryAnswersThePortsResult =
        "The result the Factory's configurations, autonomy or pauses port answers - the save's outcome and the read it leaves, the settings or level change and the record, whether a pause lifted - which the tab draws as it stands and the port's other callers share.";

    /// <summary>As <see cref="TasksSharedAnswers"/>, for the Factory: a sequencer write answers the
    /// protocol's JSON, and a tab write the result its port answers.</summary>
    private static readonly IReadOnlyDictionary<Type, string> FactorySharedAnswers = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Factory.CompleteStep.Handler)] = FactorySequencerAnswer,
        [typeof(Backlog.Modules.Factory.WaitGate.Handler)] = FactorySequencerAnswer,
        [typeof(Backlog.Modules.Factory.DecideGate.Handler)] = FactorySequencerAnswer,
        [typeof(Backlog.Modules.Factory.SaveFactoryConfigurationHandler)] = FactoryAnswersThePortsResult,
        [typeof(Backlog.Modules.Factory.ExportFactoryConfigurationHandler)] = FactoryAnswersThePortsResult,
        [typeof(Backlog.Modules.Factory.DiscardFactoryDraftHandler)] = FactoryAnswersThePortsResult,
        [typeof(Backlog.Modules.Factory.ProposeAutonomyPolicyHandler)] = FactoryAnswersThePortsResult,
        [typeof(Backlog.Modules.Factory.SaveProtectedPathsHandler)] = FactoryAnswersThePortsResult,
        [typeof(Backlog.Modules.Factory.RaiseAutonomyHandler)] = FactoryAnswersThePortsResult,
        [typeof(Backlog.Modules.Factory.LowerAutonomyHandler)] = FactoryAnswersThePortsResult,
        [typeof(Backlog.Modules.Factory.ResumeFactoryHandler)] = FactoryAnswersThePortsResult,
    };

    private const string FactoryReadsItsPorts =
        "Reads the Factory's own files and ports - the committed .devbook/factory.json through the clone or GitHub, this device's run, draft and autonomy files, the sequencer over them - and answers what they hold; the Factory keeps no table, so there is no I...Reads port.";

    /// <summary>
    /// The Factory's query handlers, which read its configurations, autonomy, pauses or sequencer
    /// rather than an <c>I…Reads</c> port (local ADR 0085 §13): what they answer is a committed file
    /// and this device's JSON files beside it, which no table holds.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> FactoryQueriesWithoutAReadPort = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Factory.GetConfiguration.Handler)] = FactoryReadsItsPorts,
        [typeof(Backlog.Modules.Factory.NextStep.Handler)] = FactoryReadsItsPorts,
        [typeof(Backlog.Modules.Factory.ListHeldGates.Handler)] = FactoryReadsItsPorts,
        [typeof(Backlog.Modules.Factory.ReadFactoryConfigurationHandler)] = FactoryReadsItsPorts,
        [typeof(Backlog.Modules.Factory.ReadEditedAutonomyHandler)] = FactoryReadsItsPorts,
        [typeof(Backlog.Modules.Factory.CheckAutonomyRaiseHandler)] = FactoryReadsItsPorts,
        [typeof(Backlog.Modules.Factory.FindFactoryPauseHandler)] = FactoryReadsItsPorts,
    };

    private const string DevPcReadsItsPort =
        "Reads IDevToolService, the one port over this PC's catalog file, its CLIs and its last-run record, and answers the record the tools pane renders; Dev PC Management builds no aggregate to load and keeps no I...Reads port.";

    /// <summary>
    /// Dev PC Management's two query handlers, which read the tools port rather than an <c>I…Reads</c>
    /// port (local ADR 0085 §13): the catalog is a file on this PC overlaid by its own config, read with
    /// the CLIs' answers, and no table holds it.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> DevPcQueriesWithoutAReadPort = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.DevPc.ListDevToolsHandler)] = DevPcReadsItsPort,
        [typeof(Backlog.Modules.DevPc.ReadDevToolLastRunHandler)] = DevPcReadsItsPort,
    };

    private const string InsightsDerivesWhatItAnswers =
        "Reads the Insights derivation that computes the figure - over GitHub, the AI providers' spend and the other contexts' published surfaces - and answers what it derived; Insights owns no data, so there is no table to project and no I...Reads port.";

    /// <summary>
    /// The Insights query handlers, which read the module's derivations rather than an <c>I…Reads</c>
    /// port (local ADR 0085 §13): every figure is computed from what a provider or another context
    /// already holds, and no table of the module's holds it.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> InsightsQueriesWithoutAReadPort = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Insights.GetProductivityHeadlineHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetProductivityScoreHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetReworkHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetAssistantSessionsHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetTaskThroughputHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetPlanOutlookHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetHoursWorkedHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetDriftHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetSpendThisMonthHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetSpendByModelHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetSpendProjectionHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetSpendByDayHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetSpendByWeekHandler)] = InsightsDerivesWhatItAnswers,
        [typeof(Backlog.Modules.Insights.GetNeedsYouHandler)] = InsightsDerivesWhatItAnswers,
    };

    private const string DevbookReadsItsFilesAndStores =
        "Reads the devbook folders, the chapter files and the Devbook's own JSON stores the panes read - remarks, subject states, the direction map - and projects them into the tool's payload; the Devbook builds no aggregate to load and keeps no I...Reads port.";

    /// <summary>
    /// The Devbook's query handlers, the seven read tools, which read the folder source, the chapter
    /// files and the Devbook's own stores rather than an <c>I…Reads</c> port (local ADR 0085 §13).
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> DevbookQueriesWithoutAReadPort = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Devbook.ListContexts.Handler)] = DevbookReadsItsFilesAndStores,
        [typeof(Backlog.Modules.Devbook.ListChapters.Handler)] = DevbookReadsItsFilesAndStores,
        [typeof(Backlog.Modules.Devbook.ReadChapter.Handler)] = DevbookReadsItsFilesAndStores,
        [typeof(Backlog.Modules.Devbook.ListAnnotations.Handler)] = DevbookReadsItsFilesAndStores,
        [typeof(Backlog.Modules.Devbook.GetDecisionState.Handler)] = DevbookReadsItsFilesAndStores,
        [typeof(Backlog.Modules.Devbook.ListNotes.Handler)] = DevbookReadsItsFilesAndStores,
        [typeof(Backlog.Modules.Devbook.ListSyncDirections.Handler)] = DevbookReadsItsFilesAndStores,
    };

    /// <summary>
    /// The Brain's query handler, which reads the review dates over the Brain's database and the
    /// finished plans' project notes rather than an <c>I…Reads</c> port (local ADR 0085 §13). The Brain
    /// keeps no aggregate: its notes are files, and the review dates are a read of Devbook's index.
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> BrainQueriesWithoutAReadPort = new Dictionary<Type, string>
    {
        [typeof(Backlog.Modules.Brain.ListBrainReviews.Handler)] =
            "Reads IBrainReviewDates over the Brain's database and the roadmap's project-note archive, the ports the Brain pane reads too; the Brain builds no aggregate to load.",
    };

    private const string SessionsReadsItsPorts =
        "Reads the Contracts port the Sessions pane reads - transcripts, run files, the queue, the waits, the limits or the digest - and projects its records; Sessions builds no aggregate to load.";

    private const string SyncReadsItsStore =
        "Reads a replica whose documents are the wire records the answer carries; no aggregate is built, and the store is the cloud's Cosmos container.";

    private const string SyncReadsItsRegistry =
        "Reads the owner's few device or connector records and maps them field by field; no read port is declared yet beside the registry the in-memory and Cosmos adapters answer, so this stays an exception until one is.";

    /// <summary>
    /// A command handler's result type is its own (local ADR 0085 §6): nested in its use-case
    /// class, in the module or in Work.Contracts, or a Sync contract - unwrapped from
    /// <c>Result&lt;T&gt;</c> - or it answers a bare <c>Result</c> or nothing. No shared DTO.
    /// </summary>
    [Theory]
    [MemberData(nameof(AreaNames))]
    public void A_command_handlers_result_type_is_declared_in_its_use_case(string name)
    {
        var area = Areas[name];
        var shared = SharedAnswers(name);
        var commandHandlers = Handlers(area)
            .SelectMany(handler => HandlerInterfaces(handler)
                .Where(contract => contract.GetGenericTypeDefinition() == typeof(ICommandHandler<,>))
                .Select(contract => (Handler: handler, Command: contract.GenericTypeArguments[0], Result: contract.GenericTypeArguments[1])))
            .ToList();

        Assert.True(commandHandlers.Count >= area.CommandHandlers, $"Only {commandHandlers.Count} {name} command handlers found.");

        var offenders = new List<string>();
        foreach (var (handler, command, result) in commandHandlers)
        {
            if (result == typeof(Result)) continue;

            var answer = Answer(result);
            var useCase = command.DeclaringType;

            var own = useCase is not null && answer.DeclaringType == useCase;
            var sync = answer.Namespace?.StartsWith("Backlog.Modules.Sync.Contracts", StringComparison.Ordinal) == true;

            if (!own && !sync && !shared.ContainsKey(handler))
                offenders.Add($"{handler.Name} answers {answer.FullName}, not a type of {useCase?.FullName}");
        }

        Assert.True(
            offenders.Count == 0,
            "A command handler answers a type its use case declares - its Response - or a Sync contract. "
            + "Nest the type in the use case, or list the handler with its reason:\n" + string.Join('\n', offenders));

        // An exception stays honest: it names a handler that still answers a shared type.
        var stale = shared.Keys
            .Where(handler => !commandHandlers.Any(row => row.Handler == handler && Answer(row.Result).DeclaringType != row.Command.DeclaringType))
            .Select(handler => handler.FullName)
            .ToList();
        Assert.True(stale.Count == 0, "These exceptions no longer apply; remove them:\n" + string.Join('\n', stale));
    }

    /// <summary>
    /// A query projects into its response (local ADR 0085 §6): every query handler of the area reads
    /// through a read port of its area — an interface named <c>I…Reads</c> declared directly in the
    /// area's namespace, as <see cref="ITaskReads"/> — and none takes a write repository — an
    /// interface named <c>…Repository</c>, such as <see cref="ITaskRepository"/>, or a type that
    /// implements one — or another use case's handler, so none can load an aggregate.
    /// </summary>
    [Theory]
    [MemberData(nameof(AreaNames))]
    public void No_query_handler_depends_on_a_write_repository(string name)
    {
        var area = Areas[name];
        var queryHandlers = Handlers(area)
            .Where(handler => HandlerInterfaces(handler).Any(contract => contract.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)))
            .ToList();

        if (name == "Tasks")
        {
            Assert.Contains(typeof(ListTasksHandler), queryHandlers);
            Assert.Contains(typeof(ListDisconnectedSources.Handler), queryHandlers);
        }

        Assert.True(queryHandlers.Count >= area.QueryHandlers, $"Only {queryHandlers.Count} {name} query handlers found.");

        var offenders = new List<string>();
        foreach (var handler in queryHandlers.Where(handler => !QueriesOverTheAggregate.ContainsKey(handler)))
        {
            var parameters = ConstructorsOf(handler).SelectMany(constructor => constructor.GetParameters()).Select(parameter => parameter.ParameterType).ToList();

            foreach (var parameter in parameters.Where(IsWriteRepository))
                offenders.Add($"{handler.FullName} takes the write repository {parameter.Name}");

            foreach (var parameter in parameters.Where(type => type.IsGenericType
                && (type.GetGenericTypeDefinition() == typeof(IQueryHandler<,>) || type.GetGenericTypeDefinition() == typeof(ICommandHandler<,>))))
                offenders.Add($"{handler.FullName} reads through another use case's handler, {parameter.GenericTypeArguments[0].FullName}");

            if (!SyncQueriesWithoutAReadPort.ContainsKey(handler) && !SessionsQueriesWithoutAReadPort.ContainsKey(handler)
                && !BrainQueriesWithoutAReadPort.ContainsKey(handler) && !DevbookQueriesWithoutAReadPort.ContainsKey(handler)
                && !DevPcQueriesWithoutAReadPort.ContainsKey(handler) && !InsightsQueriesWithoutAReadPort.ContainsKey(handler)
                && !FactoryQueriesWithoutAReadPort.ContainsKey(handler)
                && !parameters.Any(parameter => IsReadPortOf(area, parameter)))
                offenders.Add($"{handler.FullName} does not read through a read port of {name} (an I…Reads in {area.Namespace})");
        }

        Assert.True(
            offenders.Count == 0,
            $"A {name} query reads the columns it answers through its area's read port and loads no aggregate:\n" + string.Join('\n', offenders));
    }

    [Theory]
    [InlineData(typeof(ITaskRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Tasks.Storage.SqliteTaskRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Tasks.Storage.RootedSqliteTaskRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Plans.IRoadmapPlanRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Goals.IGoalRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Goals.Storage.SqliteGoalRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Goals.IImpedimentRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Goals.IGoalReads), false)]
    [InlineData(typeof(ITaskReads), false)]
    [InlineData(typeof(Backlog.Modules.Work.Contracts.Tasks.Services.IRepositoryDirectory), false)]
    public void A_write_repository_is_an_interface_named_for_one(Type type, bool repository) =>
        Assert.Equal(repository, IsWriteRepository(type));

    private static bool IsWriteRepository(Type type) =>
        IsRepositoryInterface(type) || type.GetInterfaces().Any(IsRepositoryInterface);

    private static bool IsRepositoryInterface(Type type) =>
        type.IsInterface && type.Name.EndsWith("Repository", StringComparison.Ordinal);

    private static bool IsReadPortOf(Area area, Type type) =>
        type.IsInterface && type.Namespace == area.Namespace && type.Name.StartsWith('I') && type.Name.EndsWith("Reads", StringComparison.Ordinal);

    /// <summary>What a handler answers, unwrapped from <c>Result&lt;T&gt;</c>.</summary>
    private static Type Answer(Type result) =>
        result.IsGenericType && result.GetGenericTypeDefinition() == typeof(Result<>) ? result.GenericTypeArguments[0] : result;

    /// <summary>
    /// The public behaviours of the task that take more than one data argument, each with its
    /// written reason (local ADR 0085 §13). Clocks, ids, services and the cancellation token are
    /// not data; a rehydration method (<c>Load…</c>, <c>…ForLoad</c>) is the store's, not a behaviour.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> TaskItemSeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(TaskItem.AddSubItem)] = "A sub-item's title and its optional notes; no spec yet - the sub-item rules are not commands.",
        [nameof(TaskItem.UpdateSubItem)] = "As AddSubItem, for the sub-item the id names.",
        [nameof(TaskItem.RemoveProjectionRef)] = "The projection and a match-any-repository switch the unlink reads; folds into a spec with the unlink's response.",
        [nameof(TaskItem.Supersede)] = "The two stamps a pulled replica holds the task at, read together from one row.",
        [nameof(TaskItem.RenameRepository)] = "The repository's old and new owner/name, one rename; folds into a spec with the rename's response.",
    };

    /// <summary>As <see cref="TaskItemSeveralDataArguments"/>, for the plan.</summary>
    private static readonly IReadOnlyDictionary<string, string> RoadmapPlanSeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(RoadmapPlan.AddImportedItem)] = "An import entry laid out as an item: its title, tag, window and placement worked out by the importer from one document entry, never a person's request; folds into a spec with the import entry.",
        [nameof(RoadmapPlan.ReviseFromImport)] = "The fields a re-import refreshes on an item it found by tag, read from one document entry; folds into a spec with AddImportedItem's.",
        [nameof(RoadmapPlan.PlaceByImport)] = "The window the importer or the keep-up projection worked out and the placement it is held under, one decision of the placing rule.",
    };

    /// <summary>As <see cref="TaskItemSeveralDataArguments"/>, for the goal.</summary>
    private static readonly IReadOnlyDictionary<string, string> GoalSeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal)
    {
    };

    /// <summary>As <see cref="TaskItemSeveralDataArguments"/>, for the impediment.</summary>
    private static readonly IReadOnlyDictionary<string, string> ImpedimentSeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal)
    {
    };

    /// <summary>As <see cref="TaskItemSeveralDataArguments"/>, for the knowledge event.</summary>
    private static readonly IReadOnlyDictionary<string, string> KnowledgeEventSeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(Backlog.Modules.Events.Domain.KnowledgeEvent.RecordLookup)] = "The address sent, the geocoder's answer and its point: the geocoder's one answer read back onto the event.",
        [nameof(Backlog.Modules.Events.Domain.KnowledgeEvent.ReplaceNoteLink)] = "The link held and its replacement, one relink: a missing note linked again in one save.",
    };

    /// <summary>As <see cref="TaskItemSeveralDataArguments"/>, for the Inbox item.</summary>
    private static readonly IReadOnlyDictionary<string, string> InboxItemSeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(Backlog.Modules.Inbox.Domain.InboxItem.SetKind)] = "The kind and the word the sender used for it, one reading of the capture: the word is kept when the kind is unknown.",
        [nameof(Backlog.Modules.Inbox.Domain.InboxItem.RenameRepository)] = "The repository's old and new owner/name, one rename, as TaskItem.RenameRepository.",
        [nameof(Backlog.Modules.Inbox.Domain.InboxItem.MarkAttachmentDownloaded)] = "The file's local path and the moment it landed, one download the sync worker reports; never a person's request.",
        [nameof(Backlog.Modules.Inbox.Domain.InboxItem.MarkAttachmentFailed)] = "The download's error and its moment, one failure the sync worker reports, as MarkAttachmentDownloaded.",
        [nameof(Backlog.Modules.Inbox.Domain.InboxItem.RouteToBacklog)] = "The tasks the backlog target made and their repositories, the target's one answer, read back onto the item.",
        [nameof(Backlog.Modules.Inbox.Domain.InboxItem.ApplyNote)] = "A pulled note's title, body and edit stamp, read together from one replica row.",
        [nameof(Backlog.Modules.Inbox.Domain.InboxItem.ApplyCaptureEdit)] = "As ApplyNote, for a capture edited on the phone.",
    };

    /// <summary>Every module's aggregates that have a public behaviour. Sync's <c>Device</c> and
    /// <c>ConnectorClient</c> have none but their records' own members and a factory, so they are left out.</summary>
    public static TheoryData<Type> Aggregates =>
    [
        typeof(TaskItem), typeof(RoadmapPlan), typeof(Goal), typeof(Impediment), typeof(Backlog.Modules.Inbox.Domain.InboxItem),
        typeof(Backlog.Modules.Sync.Domain.PairingCode), typeof(Backlog.Modules.Sync.Domain.EnrolmentTicket),
        typeof(Backlog.Modules.Sync.Domain.ConnectorAuthorization), typeof(Backlog.Modules.Sync.Domain.ConnectorRefreshToken),
        typeof(Backlog.Modules.Events.Domain.KnowledgeEvent), typeof(Backlog.Modules.Events.Domain.EventSeries),
        typeof(Backlog.Modules.Notifications.Domain.Notification),
    ];

    private static IReadOnlyDictionary<string, string> SeveralDataArguments(Type aggregate) =>
        aggregate == typeof(TaskItem) ? TaskItemSeveralDataArguments
        : aggregate == typeof(RoadmapPlan) ? RoadmapPlanSeveralDataArguments
        : aggregate == typeof(Goal) ? GoalSeveralDataArguments
        : aggregate == typeof(Backlog.Modules.Inbox.Domain.InboxItem) ? InboxItemSeveralDataArguments
        : aggregate == typeof(Impediment) ? ImpedimentSeveralDataArguments
        : aggregate == typeof(Backlog.Modules.Events.Domain.KnowledgeEvent) ? KnowledgeEventSeveralDataArguments
        : NoSeveralDataArguments;

    /// <summary>The exceptions of an aggregate whose every behaviour takes one data argument or none.</summary>
    private static readonly IReadOnlyDictionary<string, string> NoSeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal);

    [Theory]
    [MemberData(nameof(Aggregates))]
    public void A_public_aggregate_behaviour_takes_at_most_one_data_argument(Type aggregate)
    {
        var exceptions = SeveralDataArguments(aggregate);
        var behaviours = aggregate
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Where(method => !method.Name.StartsWith("Load", StringComparison.Ordinal) && !method.Name.EndsWith("ForLoad", StringComparison.Ordinal))
            .Where(method => method.DeclaringType == aggregate && !IsRecordMember(method))
            .ToList();

        Assert.NotEmpty(behaviours);

        var offenders = behaviours
            .Where(method => method.GetParameters().Count(IsData) > 1)
            .Select(method => method.Name)
            .Distinct(StringComparer.Ordinal)
            .Where(name => !exceptions.ContainsKey(name))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"These {aggregate.Name} behaviours take more than one data argument. Take one - a value object or an "
            + "I…Spec from the module's Contracts - or list the behaviour with its reason:\n" + string.Join('\n', offenders));

        // An exception stays honest: it names a behaviour that still exists and still needs it.
        var stale = exceptions.Keys
            .Where(name => !behaviours.Any(method => method.Name == name && method.GetParameters().Count(IsData) > 1))
            .ToList();
        Assert.True(stale.Count == 0, "These exceptions no longer apply; remove them:\n" + string.Join('\n', stale));
    }

    /// <summary>The members a record writes for itself — equality, printing, deconstruction — which are
    /// not behaviours.</summary>
    private static bool IsRecordMember(MethodInfo method) =>
        method.Name is "Equals" or "GetHashCode" or "ToString" or "PrintMembers" or "Deconstruct" or "<Clone>$";

    /// <summary>The name endings of a service interface; any other interface, a collection or a spec, is data.</summary>
    private static readonly string[] Services = ["Provider", "Service", "Repository", "Source", "Signal"];

    /// <summary>Whether a parameter carries the caller's data, rather than a clock, an id, a service
    /// or the cancellation token.</summary>
    private static bool IsData(ParameterInfo parameter)
    {
        var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
        var name = parameter.Name ?? string.Empty;

        if (type == typeof(CancellationToken) || type == typeof(TimeProvider)) return false;
        if (type == typeof(Guid)) return false;
        if ((type == typeof(DateOnly) || type == typeof(DateTimeOffset)) && name is "today" or "now") return false;
        if (type.IsInterface && Services.Any(suffix => type.Name.EndsWith(suffix, StringComparison.Ordinal))) return false;

        return true;
    }

    [Theory]
    [InlineData(nameof(TaskItem.ChangeStatus), 1)]
    [InlineData(nameof(TaskItem.RenameRepository), 2)]
    [InlineData(nameof(TaskItem.SetTags), 1)]
    [InlineData(nameof(TaskItem.UpdateSubItem), 2)]
    public void The_data_count_leaves_out_clocks_ids_and_services(string behaviour, int most)
    {
        var counts = typeof(TaskItem).GetMethods().Where(method => method.Name == behaviour)
            .Select(method => method.GetParameters().Count(IsData));

        Assert.Equal(most, counts.Max());
    }
}

/// <summary>A use case that is non-public, as is its every part, and which breaks the one-handler and the
/// one-tool rule.</summary>
internal static class HiddenUseCase
{
    internal sealed record Command;

    internal sealed class Handler : ICommandHandler<Command>
    {
        public Task Handle(Command command, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class SecondHandler : ICommandHandler<Command>
    {
        public Task Handle(Command command, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    internal sealed class Tool
    {
        internal Tool(ICommandHandler<Command> handler) => _ = handler;

        [McpServerTool(Name = "first")]
        internal static void First() { }

        [McpServerTool(Name = "second")]
        private static void Second() { }
    }
}
