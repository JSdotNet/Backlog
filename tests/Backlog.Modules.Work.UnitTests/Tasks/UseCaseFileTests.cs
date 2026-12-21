using System.Reflection;

using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// The shape of a Tasks use case (local ADR 0085 §6): one <c>public static class</c> in its area
/// holding its request, its answer, at most one handler and, when an agent reaches it, the MCP
/// <c>Tool</c> that only maps its arguments to the request — so a tool calls exactly one handler —
/// and an aggregate behaviour that takes its data as one argument. A use case another context
/// sends is split at the assembly line (§7): its request and its <c>Response</c> in Work.Contracts,
/// its handler <c>&lt;UseCase&gt;Handler</c> in the module, and no façade between them.
/// </summary>
public sealed class UseCaseFileTests
{
    private const string TasksNamespace = "Backlog.Modules.Work.Tasks";

    private const string ContractsNamespace = "Backlog.Modules.Work.Contracts.Tasks";

    private static readonly Type[] HandlerKinds = [typeof(ICommandHandler<,>), typeof(ICommandHandler<>), typeof(IQueryHandler<,>)];

    private static Assembly Work => typeof(TransitionItem).Assembly;

    private static Assembly Contracts => typeof(Backlog.Modules.Work.Contracts.Tasks.ChangeTaskStatus).Assembly;

    /// <summary>The use-case classes: the public static classes directly in the Tasks namespace.</summary>
    private static List<Type> UseCases() => StaticClassesIn(Work, TasksNamespace);

    /// <summary>The published use-case classes: the public static classes directly in Work.Contracts' Tasks namespace.</summary>
    private static List<Type> PublishedUseCases() =>
    [
        .. StaticClassesIn(Contracts, ContractsNamespace)
            .Where(type => type.GetNestedType("Command") is not null || type.GetNestedType("Query") is not null)
    ];

    private static List<Type> StaticClassesIn(Assembly assembly, string @namespace) =>
    [
        .. assembly.GetTypes().Where(type =>
            type is { IsClass: true, IsAbstract: true, IsSealed: true, IsNested: false, IsPublic: true }
            && type.Namespace == @namespace)
    ];

    /// <summary>Every Tasks handler in the module: a use case's nested handler, or the
    /// <c>&lt;UseCase&gt;Handler</c> of a published one.</summary>
    private static List<Type> Handlers() =>
    [
        .. Work.GetTypes().Where(type =>
            type is { IsClass: true, IsAbstract: false }
            && type.Namespace == TasksNamespace
            && HandlerInterfaces(type).Any())
    ];

    private static IEnumerable<Type> HandlerInterfaces(Type type) =>
        type.GetInterfaces().Where(contract => contract.IsGenericType && HandlerKinds.Contains(contract.GetGenericTypeDefinition()));

    [Fact]
    public void A_use_case_class_holds_at_most_one_handler()
    {
        var useCases = UseCases();
        Assert.Contains(typeof(SyncLinkedTasks), useCases);
        Assert.Contains(typeof(TransitionItem), useCases);

        var offenders = useCases
            .Select(useCase => (useCase, Handlers: useCase.GetNestedTypes().Where(nested => HandlerInterfaces(nested).Any()).ToList()))
            .Where(row => row.Handlers.Count > 1)
            .Select(row => $"{row.useCase.Name}: {string.Join(", ", row.Handlers.Select(handler => handler.Name))}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A use case is one handler; split these into a use case each:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// No Tasks code outside a use case holds a tool: <c>TrackerTools</c>, <c>WorkTools</c> and
    /// <c>EntrySessionTools</c> dissolved into the use-case files, and a tool class of many tools
    /// cannot come back.
    /// </summary>
    [Fact]
    public void Every_tasks_tool_is_the_nested_tool_of_a_use_case()
    {
        var tools = Work.GetTypes()
            .Where(type => type.IsDefined(typeof(McpServerToolTypeAttribute), inherit: false))
            .Where(type => type.Namespace?.StartsWith(TasksNamespace, StringComparison.Ordinal) == true)
            .ToList();

        Assert.True(tools.Count >= 13, $"Only {tools.Count} Tasks tools found.");

        var misplaced = tools
            .Where(tool => tool.Name != "Tool" || tool.DeclaringType is not { } useCase || !UseCases().Contains(useCase))
            .Select(tool => tool.FullName)
            .ToList();

        Assert.True(
            misplaced.Count == 0,
            "A Tasks tool is the nested Tool of its use case's static class:\n" + string.Join('\n', misplaced));
    }

    /// <summary>
    /// A tool takes one constructor argument, the handler of its own use case's request, and
    /// publishes one tool method: with no other dependency it can only map its arguments and call
    /// that handler.
    /// </summary>
    [Fact]
    public void A_tool_calls_exactly_one_handler_its_own_use_cases()
    {
        var tools = UseCases()
            .Select(useCase => useCase.GetNestedType("Tool"))
            .OfType<Type>()
            .ToList();

        Assert.NotEmpty(tools);

        var offenders = new List<string>();
        foreach (var tool in tools)
        {
            var constructors = tool.GetConstructors();
            var parameters = constructors is [var constructor] ? constructor.GetParameters() : [];
            var handler = parameters is [var only] ? only.ParameterType : null;

            if (handler is not { IsInterface: true, IsGenericType: true } || !HandlerKinds.Contains(handler.GetGenericTypeDefinition()))
                offenders.Add($"{tool.DeclaringType!.Name}.Tool takes ({string.Join(", ", parameters.Select(p => p.ParameterType.Name))}), not one handler");
            else if (handler.GenericTypeArguments[0].DeclaringType != tool.DeclaringType)
                offenders.Add($"{tool.DeclaringType!.Name}.Tool calls the handler of {handler.GenericTypeArguments[0].FullName}, not its own use case's");

            var methods = tool.GetMethods().Where(method => method.IsDefined(typeof(McpServerToolAttribute), inherit: false)).ToList();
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
    [Fact]
    public void A_published_use_case_has_its_one_handler_in_the_module()
    {
        var published = PublishedUseCases();
        Assert.Contains(typeof(Backlog.Modules.Work.Contracts.Tasks.ChangeTaskStatus), published);
        Assert.Contains(typeof(Backlog.Modules.Work.Contracts.Tasks.ListTasks), published);

        var offenders = new List<string>();
        foreach (var useCase in published)
        {
            var request = useCase.GetNestedType("Command") ?? useCase.GetNestedType("Query")!;
            var handlers = Handlers()
                .Where(handler => HandlerInterfaces(handler).Any(contract => contract.GenericTypeArguments[0] == request))
                .ToList();

            if (handlers is not [var only])
                offenders.Add($"{useCase.Name}: {handlers.Count} handlers in the module, not one");
            else if (only.Name != useCase.Name + "Handler" || only.IsNested)
                offenders.Add($"{useCase.Name}: handled by {only.FullName}, not {TasksNamespace}.{useCase.Name}Handler");
        }

        Assert.True(offenders.Count == 0, string.Join('\n', offenders));
    }

    /// <summary>
    /// The command handlers whose answer is a wire record of the MCP surface rather than a type of
    /// their own use case, each with its written reason (local ADR 0085 §13).
    /// </summary>
    private static readonly IReadOnlyDictionary<Type, string> SharedAnswers = new Dictionary<Type, string>
    {
        [typeof(CreateItem.Handler)] = "create_item answers the EntryRefPayload find_item answers too: one wire shape for an entry reference across the tool surface.",
        [typeof(SetItemDevbookReferences.Handler)] = "set_devbook_references answers the DevbookReferencesPayload list_devbook_references answers: the write and the read describe the same references.",
    };

    /// <summary>
    /// A command handler's result type is its own (local ADR 0085 §6): nested in its use-case
    /// class, in the module or in Work.Contracts, or a Sync contract - unwrapped from
    /// <c>Result&lt;T&gt;</c> - or it answers a bare <c>Result</c> or nothing. No shared DTO.
    /// </summary>
    [Fact]
    public void A_command_handlers_result_type_is_declared_in_its_use_case()
    {
        var commandHandlers = Handlers()
            .SelectMany(handler => HandlerInterfaces(handler)
                .Where(contract => contract.GetGenericTypeDefinition() == typeof(ICommandHandler<,>))
                .Select(contract => (Handler: handler, Command: contract.GenericTypeArguments[0], Result: contract.GenericTypeArguments[1])))
            .ToList();

        Assert.True(commandHandlers.Count >= 20, $"Only {commandHandlers.Count} Tasks command handlers found.");

        var offenders = new List<string>();
        foreach (var (handler, command, result) in commandHandlers)
        {
            if (result == typeof(Result)) continue;

            var answer = Answer(result);
            var useCase = command.DeclaringType;

            var own = useCase is not null && answer.DeclaringType == useCase;
            var sync = answer.Namespace?.StartsWith("Backlog.Modules.Sync.", StringComparison.Ordinal) == true;

            if (!own && !sync && !SharedAnswers.ContainsKey(handler))
                offenders.Add($"{handler.Name} answers {answer.FullName}, not a type of {useCase?.FullName}");
        }

        Assert.True(
            offenders.Count == 0,
            "A command handler answers a type its use case declares - its Response - or a Sync contract. "
            + "Nest the type in the use case, or list the handler with its reason:\n" + string.Join('\n', offenders));

        // An exception stays honest: it names a handler that still answers a shared type.
        var stale = SharedAnswers.Keys
            .Where(handler => !commandHandlers.Any(row => row.Handler == handler && Answer(row.Result).DeclaringType != row.Command.DeclaringType))
            .Select(handler => handler.FullName)
            .ToList();
        Assert.True(stale.Count == 0, "These exceptions no longer apply; remove them:\n" + string.Join('\n', stale));
    }

    /// <summary>
    /// A query projects into its response (local ADR 0085 §6): every Tasks query handler reads
    /// through <see cref="ITaskReads"/>, and none takes a write repository — an interface named
    /// <c>…Repository</c>, such as <see cref="ITaskRepository"/> — or another query's handler, so
    /// none can load a <see cref="TaskItem"/>.
    /// </summary>
    [Fact]
    public void No_query_handler_depends_on_a_write_repository()
    {
        var queryHandlers = Handlers()
            .Where(handler => HandlerInterfaces(handler).Any(contract => contract.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)))
            .ToList();

        Assert.Contains(typeof(ListTasksHandler), queryHandlers);
        Assert.Contains(typeof(ListDisconnectedSources.Handler), queryHandlers);
        Assert.True(queryHandlers.Count >= 11, $"Only {queryHandlers.Count} Tasks query handlers found.");

        var offenders = new List<string>();
        foreach (var handler in queryHandlers)
        {
            var parameters = handler.GetConstructors().SelectMany(constructor => constructor.GetParameters()).Select(parameter => parameter.ParameterType).ToList();

            foreach (var parameter in parameters.Where(IsWriteRepository))
                offenders.Add($"{handler.FullName} takes the write repository {parameter.Name}");

            foreach (var parameter in parameters.Where(type => type.IsGenericType
                && (type.GetGenericTypeDefinition() == typeof(IQueryHandler<,>) || type.GetGenericTypeDefinition() == typeof(ICommandHandler<,>))))
                offenders.Add($"{handler.FullName} reads through another use case's handler, {parameter.GenericTypeArguments[0].FullName}");

            if (!parameters.Contains(typeof(ITaskReads)))
                offenders.Add($"{handler.FullName} does not read through ITaskReads");
        }

        Assert.True(
            offenders.Count == 0,
            "A Tasks query reads the columns it answers through ITaskReads and loads no task:\n" + string.Join('\n', offenders));
    }

    [Theory]
    [InlineData(typeof(ITaskRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Tasks.Storage.SqliteTaskRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Tasks.Storage.RootedSqliteTaskRepository), true)]
    [InlineData(typeof(Backlog.Modules.Work.Plans.IRoadmapPlanRepository), true)]
    [InlineData(typeof(ITaskReads), false)]
    [InlineData(typeof(Backlog.Modules.Work.Contracts.Tasks.Services.IRepositoryDirectory), false)]
    public void A_write_repository_is_an_interface_named_for_one(Type type, bool repository) =>
        Assert.Equal(repository, IsWriteRepository(type));

    private static bool IsWriteRepository(Type type) =>
        typeof(ITaskRepository).IsAssignableFrom(type)
        || (type.IsInterface && type.Name.EndsWith("Repository", StringComparison.Ordinal));

    /// <summary>What a handler answers, unwrapped from <c>Result&lt;T&gt;</c>.</summary>
    private static Type Answer(Type result) =>
        result.IsGenericType && result.GetGenericTypeDefinition() == typeof(Result<>) ? result.GenericTypeArguments[0] : result;

    /// <summary>
    /// The public behaviours of the Tasks aggregate that take more than one data argument, each with
    /// its written reason (local ADR 0085 §13). Clocks, ids, services and the cancellation token are
    /// not data; a rehydration method (<c>Load…</c>, <c>…ForLoad</c>) is the store's, not a behaviour.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> SeveralDataArguments = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(TaskItem.AddSubItem)] = "A sub-item's title and its optional notes; no spec yet - the sub-item rules are not commands.",
        [nameof(TaskItem.UpdateSubItem)] = "As AddSubItem, for the sub-item the id names.",
        [nameof(TaskItem.RemoveProjectionRef)] = "The projection and a match-any-repository switch the unlink reads; folds into a spec with the unlink's response.",
        [nameof(TaskItem.Supersede)] = "The two stamps a pulled replica holds the task at, read together from one row.",
        [nameof(TaskItem.RenameRepository)] = "The repository's old and new owner/name, one rename; folds into a spec with the rename's response.",
    };

    [Fact]
    public void A_public_aggregate_behaviour_takes_at_most_one_data_argument()
    {
        var behaviours = typeof(TaskItem)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Where(method => !method.Name.StartsWith("Load", StringComparison.Ordinal) && !method.Name.EndsWith("ForLoad", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(behaviours);

        var offenders = behaviours
            .Where(method => method.GetParameters().Count(IsData) > 1)
            .Select(method => method.Name)
            .Distinct(StringComparer.Ordinal)
            .Where(name => !SeveralDataArguments.ContainsKey(name))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These TaskItem behaviours take more than one data argument. Take one - a value object or an "
            + "I…Spec from Work.Contracts - or list the behaviour with its reason:\n" + string.Join('\n', offenders));

        // An exception stays honest: it names a behaviour that still exists and still needs it.
        var stale = SeveralDataArguments.Keys
            .Where(name => !behaviours.Any(method => method.Name == name && method.GetParameters().Count(IsData) > 1))
            .ToList();
        Assert.True(stale.Count == 0, "These exceptions no longer apply; remove them:\n" + string.Join('\n', stale));
    }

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
