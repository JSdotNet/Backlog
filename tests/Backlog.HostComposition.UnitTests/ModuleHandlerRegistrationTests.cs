using System.Reflection;
using System.Text.RegularExpressions;
using Backlog.Modules.Calendar.Extensions;
using Backlog.Modules.Capture.Extensions;
using Backlog.Modules.Events;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Extensions;
using Backlog.Modules.Notifications;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Repositories.Extensions;
using Backlog.Modules.Sync;
using Backlog.Modules.Sync.Extensions;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Plans.Extensions;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Validation;
using ModelContextProtocol;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// Every handler a module implements resolves, under each handler interface it implements, from
/// that module's own <c>Add*Module()</c> (local ADR 0085 §6, "One registration"), wrapped in its
/// kind's pipeline in the order <see cref="HandlerPipeline"/> lists (§12).
/// <para>
/// Each module is composed alone. Every interface the container lacks gets a do-nothing stand-in,
/// so a port the module forgot to register itself reads as a host's port: this proves the handler
/// is registered under its interface, not that the module registers everything it needs.
/// </para>
/// </summary>
public sealed partial class ModuleHandlerRegistrationTests
{
    /// <summary>
    /// The modules with handlers, by the namespace their handlers sit under, and the calls that
    /// register them. Work's three areas each have a registration of their own.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, (Assembly Assembly, Action<IServiceCollection> Register)> Modules =
        new Dictionary<string, (Assembly, Action<IServiceCollection>)>(StringComparer.Ordinal)
        {
            ["Backlog.Modules.Brain"] = (typeof(BrainUseCaseRegistration).Assembly, services => services.AddBrainUseCases()),
            ["Backlog.Modules.Calendar"] = (typeof(CalendarModuleRegistration).Assembly, services => services.AddCalendarModule()),
            ["Backlog.Modules.Capture"] = (typeof(CaptureModuleRegistration).Assembly, services => services.AddCaptureModule()),
            ["Backlog.Modules.Devbook"] = (typeof(Backlog.Modules.Devbook.Extensions.DevbookUseCaseRegistration).Assembly, services =>
                Backlog.Modules.Devbook.Extensions.DevbookUseCaseRegistration.AddDevbookUseCases(services)),
            ["Backlog.Modules.DevPc"] = (typeof(Backlog.Modules.DevPc.Extensions.DevPcModuleRegistration).Assembly, services =>
                Backlog.Modules.DevPc.Extensions.DevPcModuleRegistration.AddDevPcUseCases(services)),
            ["Backlog.Modules.Events"] = (typeof(Backlog.Modules.Events.Extensions.EventsModuleRegistration).Assembly, services => services.AddEventsModule()),
            ["Backlog.Modules.Insights"] = (typeof(Backlog.Modules.Insights.Extensions.InsightsModuleRegistration).Assembly, services =>
                Backlog.Modules.Insights.Extensions.InsightsModuleRegistration.AddInsightsModule(services)),
            // The Factory composed whole, adapters and all: the sequencer tools' handlers take its
            // sequencer and ship flow, which its adapters build over this device's files.
            ["Backlog.Modules.Factory"] = (typeof(Backlog.Modules.Factory.Extensions.FactoryModuleRegistration).Assembly, services =>
                Backlog.Modules.Factory.Extensions.FactoryAdaptersRegistration.AddFactory(
                    services, _ => () => Path.Combine(Path.GetTempPath(), "backlog-module-handler-registration"))),
            ["Backlog.Modules.Inbox"] = (typeof(InboxModuleRegistration).Assembly, services => services.AddInboxModule()),
            ["Backlog.Modules.Notifications"] = (typeof(Backlog.Modules.Notifications.Extensions.NotificationsModuleRegistration).Assembly, services =>
            {
                // The owner's read port is the host store's other face, which a stand-in store cannot be.
                services.AddSingleton(typeof(Backlog.Modules.Notifications.INotificationReads), StandIn.For(typeof(Backlog.Modules.Notifications.INotificationReads)));
                Backlog.Modules.Notifications.Extensions.NotificationsModuleRegistration.AddNotificationsModule(services);
            }),
            ["Backlog.Modules.Repositories"] = (typeof(RepositoriesModuleRegistration).Assembly, services => services.AddRepositoriesModule()),
            ["Backlog.Modules.Sessions"] = (typeof(Backlog.Modules.Sessions.Extensions.SessionsModuleRegistration).Assembly, services =>
                Backlog.Modules.Sessions.Extensions.SessionsModuleRegistration.AddSessionsModule(services)),
            ["Backlog.Modules.Sync"] = (typeof(SyncModuleRegistration).Assembly, services => services.AddSyncModule()),
            ["Backlog.Modules.Work.Goals"] = (typeof(GoalsModuleRegistration).Assembly, services => services.AddGoalsModule()),
            ["Backlog.Modules.Work.Plans"] = (typeof(RoadmapModuleRegistration).Assembly, services => services.AddRoadmapModule()),
            ["Backlog.Modules.Work.Tasks"] = (typeof(TasksModuleRegistration).Assembly, services => services.AddTasksModule().AddLinkedTaskSync()),
        };

    /// <summary>
    /// Handlers no container composes, each with its reason (local ADR 0085 §13: an exception
    /// carries a written reason). Repositories' are the parts of the one <c>PullRequests</c> the
    /// process keeps (local ADR 0102 §10): it builds them over its own cache, so every reader
    /// shares one, and a scoped handler would need that cache published to the container first.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> ComposedPrivately = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Backlog.Modules.Repositories.ListMergedPullRequests+Handler"] = PullRequestsCache,
        ["Backlog.Modules.Repositories.ListOpenPullRequests+Handler"] = PullRequestsCache,
        ["Backlog.Modules.Repositories.MarkReady+Handler"] = PullRequestsCache,
        ["Backlog.Modules.Repositories.Merge+Handler"] = PullRequestsCache,
        ["Backlog.Modules.Repositories.ReadPullRequests+Handler"] = PullRequestsCache,
        ["Backlog.Modules.Repositories.RerunFailed+Handler"] = PullRequestsCache,
        ["Backlog.Modules.Repositories.SetAutoMerge+Handler"] = PullRequestsCache,
        ["Backlog.Modules.Repositories.UpdateBranch+Handler"] = PullRequestsCache,
    };

    private const string PullRequestsCache = "Built by the PullRequests singleton over its one cache (local ADR 0102 §10).";

    /// <summary>The modules with at least one handler the container composes: a module whose every
    /// handler is composed privately would make its row pass while checking nothing.</summary>
    public static TheoryData<string> ModuleNames() =>
    [
        .. Modules.Keys
            .Where(module => RegisteredHandlersOf(module).Any())
            .Order(StringComparer.Ordinal)
    ];

    private static IEnumerable<Type> RegisteredHandlersOf(string module) =>
        ModuleAssemblies()
            .SelectMany(Handlers)
            .Where(handler => ModuleOf(handler) == module && !ComposedPrivately.ContainsKey(handler.FullName!));

    [Fact]
    public void Every_handler_in_a_module_belongs_to_a_module_this_test_composes()
    {
        var orphans = ModuleAssemblies()
            .SelectMany(Handlers)
            .Where(handler => ModuleOf(handler) is null)
            .Select(handler => handler.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            orphans.Count == 0,
            "These handlers sit in no module this test composes. Add the module and its Add*Module() call "
            + "to Modules:\n" + string.Join('\n', orphans));
    }

    [Fact]
    public void Every_listed_module_has_handlers_and_every_private_composition_names_one()
    {
        var found = ModuleAssemblies().SelectMany(Handlers).ToList();
        var handlers = found.Select(handler => handler.FullName).ToHashSet(StringComparer.Ordinal);

        // A module listed with no handler would make its theory pass for the wrong reason.
        Assert.All(Modules.Keys, module => Assert.Contains(found, handler => ModuleOf(handler) == module));

        var stale = ComposedPrivately.Keys.Where(name => !handlers.Contains(name)).ToList();
        Assert.True(stale.Count == 0, "ComposedPrivately names handlers that no longer exist:\n" + string.Join('\n', stale));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Every_handler_resolves_wrapped_in_its_pipeline_under_each_of_its_interfaces_from_its_modules_registration(string module)
    {
        var register = Modules[module].Register;
        var handlers = RegisteredHandlersOf(module).ToList();
        Assert.NotEmpty(handlers);

        var services = new ServiceCollection();
        services.AddLogging();
        register(services);

        // No handler is registered by its own class: a caller asks for the interface.
        var concrete = handlers
            .Where(handler => services.Any(descriptor => descriptor.ServiceType == handler))
            .Select(handler => handler.FullName)
            .ToList();
        Assert.True(
            concrete.Count == 0,
            $"{module} registers these handlers by their own class. Register each under its "
            + "ICommandHandler<,> or IQueryHandler<,> instead:\n" + string.Join('\n', concrete));

        var failures = new List<string>();
        foreach (var handler in handlers)
        {
            foreach (var contract in HandlerInterfaces(handler))
            {
                var resolved = Resolve(services, contract, out var problem);
                if (problem is not null)
                {
                    failures.Add($"{Display(contract)}: {problem}");
                    continue;
                }

                // Wrapped in its kind's pipeline, outer to inner, with the handler innermost (local ADR 0085 §12).
                var chain = Chain(resolved).ToList();
                List<string> expected = [.. PipelineOf(contract), handler.FullName!];
                if (!chain.SequenceEqual(expected))
                    failures.Add($"{Display(contract)} resolves as {string.Join(" > ", chain)}, "
                        + $"not {string.Join(" > ", expected)}");
            }
        }

        Assert.True(
            failures.Count == 0,
            $"{module}'s registration does not give every handler under its interface:\n" + string.Join('\n', failures));
    }

    /// <summary>
    /// A request marked <c>[ValidatableType]</c> is handled by a handler that answers a
    /// <see cref="Result"/>: the pipeline's validation step returns its failure in that result,
    /// and a handler answering anything else has no way to carry it (local ADR 0085 §12).
    /// </summary>
    [Fact]
    public void Every_validatable_request_is_handled_by_a_handler_that_answers_a_result()
    {
        var wrong = ModuleAssemblies()
            .SelectMany(Handlers)
            .SelectMany(HandlerInterfaces)
            .Where(contract => contract.GenericTypeArguments[0].IsDefined(typeof(ValidatableTypeAttribute), inherit: false))
            .Where(contract => contract.GenericTypeArguments is not [_, var result]
                || !(result == typeof(Result) || result.IsGenericType && result.GetGenericTypeDefinition() == typeof(Result<>)))
            .Select(Display)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            wrong.Count == 0,
            "These handlers take a [ValidatableType] request but answer no Result, so a refused "
            + "validation could not reach their caller:\n" + string.Join('\n', wrong));
    }

    /// <summary>
    /// A module's own registration brings the validation metadata of every <c>[ValidatableType]</c>
    /// request it handles: the pipeline passes a request it has no metadata for without a word, so a
    /// module composed without the call would refuse nothing (local ADR 0085 §12).
    /// </summary>
    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Every_validatable_request_has_its_metadata_from_its_modules_registration(string module)
    {
        var requests = RegisteredHandlersOf(module)
            .SelectMany(HandlerInterfaces)
            .Select(contract => contract.GenericTypeArguments[0])
            .Where(request => request.IsDefined(typeof(ValidatableTypeAttribute), inherit: false))
            .ToList();

        var services = new ServiceCollection();
        services.AddLogging();
        Modules[module].Register(services);
        using var provider = services.BuildServiceProvider();
        var known = provider.GetService<IOptions<ValidationOptions>>()?.Value ?? new ValidationOptions();

        var silent = requests.Where(request => !known.TryGetValidatableTypeInfo(request, out _)).Select(request => request.FullName).ToList();

        Assert.True(
            silent.Count == 0,
            $"{module}'s registration brings no validation metadata for these requests. Call the "
            + "registration method of the assembly that declares them:\n" + string.Join('\n', silent));
    }

    /// <summary>
    /// A command that breaks a rule of its own is refused by the pipeline each module registers, with
    /// the id and the message of the aggregate's guard and before any port is asked — here every port
    /// fails the test when it is called.
    /// </summary>
    [Theory]
    [MemberData(nameof(BrokenCommands))]
    public async Task A_command_that_breaks_its_own_rule_is_refused_before_any_port_is_asked(string module, object command, string code, string message)
    {
        var refused = await RefusalAsync(module, command);

        Assert.Equal((code, message), (refused.Code, refused.Message));
    }

    public static TheoryData<string, object, string, string> BrokenCommands() => new()
    {
        { "Backlog.Modules.Work.Goals", new CreateGoal.Command(" ", null, null), "work.goal.has-a-title", "A goal needs a title." },
        { "Backlog.Modules.Work.Plans", new AddDependency.Command(Guid.Empty, Guid.Empty), "work.plan.nothing-waits-for-itself", "Something cannot wait for itself." },
        { "Backlog.Modules.Events", new SetEventCost.Command(Guid.NewGuid(), new CostDto(-1m, "EUR")), "events.knowledge-event.cost-not-negative-with-currency", "A cost is zero or more." },
        { "Backlog.Modules.Inbox", new CreateList.Command(" "), "inbox.list.named", "A list needs a name." },
        { "Backlog.Modules.Notifications", new PublishNotification.Command(Draft(new string('t', 81))), "notifications.notification.content-stays-within-bounds", "The title holds at most 80 characters." },
        { "Backlog.Modules.Sync", new RedeemPairingCode.Command("ABCD", " "), "sync.device.has-a-name", "A device needs a name so it can be told apart from the others." },
    };

    /// <summary>
    /// The same refusals through the MCP tool that sends such a command: the client reads the rule's
    /// id, or the code Notifications publishes it under, and the guard's words.
    /// </summary>
    [Theory]
    [MemberData(nameof(BrokenToolCalls))]
    public async Task An_mcp_tool_answers_the_refusal_with_the_rules_code_and_words(string module, object command, string answer)
    {
        var thrown = await Assert.ThrowsAsync<McpException>(() => SendAsync(module, command));

        Assert.Equal(answer, thrown.Message);
    }

    public static TheoryData<string, object, string> BrokenToolCalls() => new()
    {
        { "Backlog.Modules.Work.Goals", new CreateGoalForAgent.Command("Launch", Outcome: "One\nTwo"), "work.goal.outcome-is-one-line: A goal's outcome is one line." },
        { "Backlog.Modules.Events", new AddKnowledgeEventForAgent.Command(" "), "events.knowledge-event.has-a-title: A knowledge event needs a title." },
        { "Backlog.Modules.Notifications", new NotifyPerson.Command(new string('t', 81)), "notification.content_too_long: The title holds at most 80 characters." },
    };

    private static NotificationDraft Draft(string title) =>
        new(new NotificationSource("sessions", "run-58"), null, NotificationKind.Alert, NotificationSeverity.Info, title, string.Empty, string.Empty);

    private static async Task<Error> RefusalAsync(string module, object command) =>
        (await SendAsync(module, command)) switch
        {
            Result { Value: Failure { Error: var error } } => error,
            { } result when result.GetType().GetProperty(nameof(Result.Value))?.GetValue(result) is Failure { Error: var error } => error,
            var other => throw new InvalidOperationException($"{command.GetType()} was not refused: {other}."),
        };

    /// <summary>Sends <paramref name="command"/> through the handler <paramref name="module"/> registers
    /// for it, over ports that fail when they are called.</summary>
    private static async Task<object?> SendAsync(string module, object command)
    {
        var contract = RegisteredHandlersOf(module).SelectMany(HandlerInterfaces).Single(handled => handled.GenericTypeArguments[0] == command.GetType());
        var services = new ServiceCollection();
        services.AddLogging();
        Modules[module].Register(services);
        Resolve(services, contract, out var problem, NeverCalled.For);
        Assert.Null(problem);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService(contract);
        var handled = (Task)contract.GetMethod("Handle")!.Invoke(handler, [command, TestContext.Current.CancellationToken])!;
        await handled;
        return handled.GetType().GetProperty("Result")!.GetValue(handled);
    }

    /// <summary>
    /// The steps a handler of <paramref name="contract"/>'s kind is wrapped in, outer to inner, as the
    /// decision lists them: written out, because <see cref="HandlerPipeline"/> is what is tested, and by
    /// name, because the steps are internal to the kernel.
    /// </summary>
    /// <remarks>Decision: local ADR 0085 §12</remarks>
    private static IReadOnlyList<string> PipelineOf(Type contract) =>
        contract.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)
            ? ["TracingDecorator", "ValidationDecorator", "ErrorsDecorator"]
            : ["TracingDecorator", "ValidationDecorator", "ErrorsDecorator", "UnitOfWorkDecorator", "EventsDecorator"];

    /// <summary>Each step's name from <paramref name="resolved"/> inward, the handler's full name last.</summary>
    private static IEnumerable<string> Chain(object? resolved)
    {
        for (var step = resolved; step is not null; step = (step as IHandlerDecorator)?.Inner)
        {
            var type = step.GetType();
            yield return step is IHandlerDecorator ? type.Name.Split('`')[0] : type.FullName!;
        }
    }

    /// <summary>
    /// Resolves <paramref name="contract"/> in a fresh scope, answering each port the container
    /// says it lacks with a stand-in, until it resolves or asks for something no stand-in can be.
    /// </summary>
    private static object? Resolve(ServiceCollection services, Type contract, out string? problem, Func<Type, object>? standIn = null)
    {
        for (var attempt = 0; attempt < 64; attempt++)
        {
            // Scopes validated, so a singleton that captures a scoped service fails here too.
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            using var scope = provider.CreateScope();
            try
            {
                problem = null;
                return scope.ServiceProvider.GetService(contract);
            }
            catch (InvalidOperationException ex) when (MissingService().Match(ex.Message) is { Success: true } match)
            {
                var port = TypeNamed(match.Groups["type"].Value);
                if (port is null || !port.IsInterface || port.ContainsGenericParameters)
                {
                    problem = ex.Message;
                    return null;
                }

                services.AddSingleton(port, (standIn ?? StandIn.For)(port));
            }
            catch (Exception ex)
            {
                problem = $"{ex.GetType().Name}: {ex.Message}";
                return null;
            }
        }

        problem = "still missing services after 64 stand-ins";
        return null;
    }

    private static string? ModuleOf(Type handler) =>
        Modules.Keys
            .Where(name => handler.Namespace is { } ns && (ns == name || ns.StartsWith(name + ".", StringComparison.Ordinal)))
            .OrderByDescending(name => name.Length)
            .FirstOrDefault();

    private static IEnumerable<Assembly> ModuleAssemblies() =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "Backlog.Modules.*.dll")
            .Select(path => Assembly.LoadFrom(path))
            .Concat(Modules.Values.Select(module => module.Assembly))
            .Distinct();

    private static IEnumerable<Type> Handlers(Assembly assembly) =>
        LoadableTypes(assembly).Where(type => type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } && HandlerInterfaces(type).Any());

    private static IEnumerable<Type> HandlerInterfaces(Type type) =>
        type.GetInterfaces().Where(contract =>
            contract.IsGenericType
            && contract.GetGenericTypeDefinition() is var definition
            && (definition == typeof(ICommandHandler<,>) || definition == typeof(IQueryHandler<,>) || definition == typeof(ICommandHandler<>)));

    /// <summary>The type a container message names, by its display name (namespace and name, a
    /// nested type's parent joined with a dot).</summary>
    private static Type? TypeNamed(string displayName) =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => !assembly.IsDynamic)
            .SelectMany(LoadableTypes)
            .FirstOrDefault(type => !type.IsGenericType
                && (type.FullName == displayName || type.FullName?.Replace('+', '.') == displayName));

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }

    private static string Display(Type type) =>
        type.IsGenericType
            ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Display))}>"
            : type.Name;

    /// <summary>Both of the container's messages for a service it cannot find: "No service for
    /// type 'X' has been registered." and "Unable to resolve service for type 'X' while
    /// attempting to activate 'Y'."</summary>
    [GeneratedRegex("service for type '(?<type>[^']+)'")]
    private static partial Regex MissingService();

    /// <summary>A port that fails the test when it is called.</summary>
    public class NeverCalled : DispatchProxy
    {
        public static object For(Type port) => Create(port, typeof(NeverCalled));

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException($"{targetMethod?.DeclaringType?.Name}.{targetMethod?.Name} was called.");
    }

    /// <summary>A port that answers every call with its return type's default: enough for a
    /// constructor to take it, and never called by this test.</summary>
    public class StandIn : DispatchProxy
    {
        public static object For(Type port) => Create(port, typeof(StandIn));

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.ReturnType is { IsValueType: true } valueType && valueType != typeof(void)
                ? Activator.CreateInstance(valueType)
                : null;
    }
}
