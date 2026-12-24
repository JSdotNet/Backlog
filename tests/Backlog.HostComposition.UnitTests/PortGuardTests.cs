using System.Reflection;
using Backlog.HostComposition.UnitTests.PortGuard;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// A screen or a module saves by sending a use case, and nothing stands in front of a handler
/// (local ADR 0085 §6, "No façade"). <see cref="AcceptedPorts"/> holds the ports a decision lets
/// them call; <see cref="PortBaseline"/> holds today's offenders, a list that only shrinks.
/// <para>What the guard cannot see:</para>
/// <list type="bullet">
/// <item>A write through a concrete class, unless <see cref="PortRules"/> lists that class. Sync's client
/// adapters are concrete by decision (local ADR 0085 §11) and are not listed, so its screens pass. Nor is the Brain's
/// <c>BrainDatabaseLocation</c>, which <c>BrainLobesSource</c> registers a folder with.</item>
/// <item>An interface of <c>Backlog.Infrastructure.*</c>, such as the local Git service a settings page injects.</item>
/// <item>A port declared in a <c>.UI</c> or module project rather than in a contracts project or the kernel.</item>
/// <item>A port that saves although its member is named as a read.</item>
/// <item>A module type that calls a writing member no command handler and no screen calls.</item>
/// <item>One more call from a type to a member it is already listed or accepted for.</item>
/// <item>A forwarder that takes no handler in its constructor, but asks a service provider for it.</item>
/// <item>The MAUI heads and the sync service's host, which this project cannot reference or does not load.</item>
/// </list>
/// </summary>
public sealed class PortGuardTests
{
    private static readonly IReadOnlyList<Assembly> Product = [.. Directory
        .EnumerateFiles(AppContext.BaseDirectory, "Backlog.*.dll")
        .Where(path => !Path.GetFileNameWithoutExtension(path).EndsWith("Tests", StringComparison.Ordinal))
        .Select(Assembly.LoadFrom)];

    private static readonly IReadOnlyList<Assembly> Modules = [.. Product.Where(assembly =>
        NameOf(assembly) is "Backlog.Channel.Mcp" or "Backlog.Desktop.Composition"
        || NameOf(assembly).StartsWith("Backlog.Modules.", StringComparison.Ordinal) && !IsScreens(assembly))];

    private static readonly IReadOnlyList<Type> ScreenTypes = [.. Product.Where(IsScreens).SelectMany(assembly => assembly.GetTypes())];

    private static readonly IReadOnlyList<PortCall> ScreenWrites = PortRules.ScreenWrites(ScreenTypes);

    private static readonly IReadOnlyList<PortCall> ModuleWrites =
        PortRules.ModuleWrites(Modules.SelectMany(assembly => assembly.GetTypes()), ScreenTypes);

    private static readonly IReadOnlyList<Type> Forwarders =
        [.. Modules.SelectMany(assembly => PortRules.Forwarders(ModuleOf(assembly), assembly.GetTypes()))];

    [Fact]
    public void A_screen_saves_by_sending_a_use_case() => AssertNoNewWrites(ScreenWrites, PortBaseline.ScreenWrites);

    [Fact]
    public void A_module_type_that_is_no_handler_saves_by_sending_a_use_case() => AssertNoNewWrites(ModuleWrites, PortBaseline.ModuleWrites);

    [Fact]
    public void Nothing_stands_in_front_of_its_own_modules_handlers()
    {
        var found = Forwarders.Where(type => !PortBaseline.Forwarders.Contains(type.FullName)).ToList();

        Assert.True(
            found.Count == 0,
            $"""
            {string.Join('\n', found.Select(type => $"{type.FullName} (implements {Ports(type)}) stands in front of its own module's use case."))}

            Delete the type and let its callers inject the ICommandHandler<,> or IQueryHandler<,> it forwards to.
            For a nested Handler: declare the Command or Query it handles and implement the handler interface.
            Why: local ADR 0085 §6, "No façade". Do not add it to {nameof(PortBaseline)}: that list only shrinks, and only a rename changes a line.
            """);
    }

    [Fact]
    public void The_baseline_names_only_what_still_offends()
    {
        List<string> stale =
        [
            .. Stale(nameof(PortBaseline.ScreenWrites), PortBaseline.ScreenWrites, ScreenWrites.Where(IsNotAccepted)),
            .. Stale(nameof(PortBaseline.ModuleWrites), PortBaseline.ModuleWrites, ModuleWrites.Where(IsNotAccepted)),
            .. Stale(nameof(PortBaseline.Forwarders), PortBaseline.Forwarders, Forwarders.Select(type => type.FullName!)),
        ];

        Assert.True(stale.Count == 0, "These no longer offend. Delete each line from PortBaseline.cs, or correct its name if the type or member was only renamed:\n" + string.Join('\n', stale));
    }

    [Fact]
    public void Every_accepted_port_is_still_called_by_each_caller_it_names()
    {
        var called = ScreenWrites.Concat(ModuleWrites).Select(call => (call.Port, Caller: NameOf(call.Caller.Assembly))).ToHashSet();
        var unused = AcceptedPorts.All
            .SelectMany(accepted => accepted.Value.Callers.Length == 0
                ? called.Any(call => call.Port == accepted.Key) ? [] : [accepted.Key.Name]
                : accepted.Value.Callers.Where(caller => !called.Contains((accepted.Key, caller))).Select(caller => $"{accepted.Key.Name} from {caller}"))
            .ToList();

        Assert.True(unused.Count == 0, "Nothing writes through these any more. Delete each from AcceptedPorts.cs:\n" + string.Join('\n', unused));
    }

    /// <summary>An assembly that is missing from this project's output is one the guard silently passes.</summary>
    [Fact]
    public void The_guard_reads_every_module_project_and_screen_project()
    {
        var read = Product.Select(NameOf).ToHashSet(StringComparer.Ordinal);
        var projects = Directory
            .EnumerateFiles(RepositoryRoot.Combine("src", "Modules"), "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .Concat(["Backlog.Desktop.UI", "Backlog.Mobile.UI", "Backlog.Channel.Mcp", "Backlog.Desktop.Composition"]);

        Assert.DoesNotContain(projects, project => !read.Contains(project!));
    }

    [Fact]
    public void A_write_is_found_in_a_method_an_async_method_and_a_lambda()
    {
        Assert.Equal(
            [
                "SavesAfterAnAwait -> IUsageResetSettings.Remove",
                "SavesFromALambda -> IMyDayPreferences.SetClearsOvernight",
                "SavesInAMethod -> IMyDayPreferences.SetClearsOvernight",
                "SavesThroughAConcreteWriter -> LoopSessionMonitor.SetCommandAsync",
            ],
            Texts(PortRules.ScreenWrites(SampleTypes)));
    }

    [Fact]
    public void A_member_that_counts_and_saves_is_a_write()
    {
        Assert.Equal(["CountsAFailure -> IInboxTranscriptionRecords.CountFailureAsync"], Texts(PortRules.ScreenWrites(Sample(typeof(CountsAFailure)))));
    }

    [Fact]
    public void An_accepted_port_is_accepted_only_for_the_callers_its_decision_covers()
    {
        var call = new PortCall(typeof(SavesInAMethod), typeof(ISessionRequestStore), nameof(ISessionRequestStore.CancelAsync));

        Assert.False(AcceptedPorts.Allow(call));
        Assert.True(AcceptedPorts.Allow(call with { Caller = typeof(Backlog.Modules.Work.Tasks.Extensions.TasksModuleRegistration) }));
    }

    [Fact]
    public void A_module_write_is_found_only_where_a_screen_or_a_command_handler_makes_it_too()
    {
        var saves = Sample(typeof(SavesInAMethod));
        var handler = Sample(typeof(SavesInItsHandler));

        Assert.Empty(PortRules.ModuleWrites(saves, screens: []));
        Assert.Equal(["SavesInAMethod -> IMyDayPreferences.SetClearsOvernight"], Texts(PortRules.ModuleWrites(saves, screens: saves)));
        Assert.Equal(["SavesInAMethod -> IMyDayPreferences.SetClearsOvernight"], Texts(PortRules.ModuleWrites([.. saves, .. handler], screens: [])));
    }

    [Fact]
    public void A_type_in_front_of_its_own_modules_handler_is_a_forwarder_and_one_answering_another_context_is_not()
    {
        Type[] forwarders = [typeof(ForwardsToTheInbox), typeof(ForwardsLazily), typeof(ForwardsThroughAParameterObject)];

        Assert.Equal(forwarders, PortRules.Forwarders("Backlog.Modules.Inbox", forwarders));
        Assert.Empty(PortRules.Forwarders("Backlog.Modules.Brain", forwarders));
    }

    [Fact]
    public void A_nested_handler_without_a_handler_interface_is_a_forwarder()
    {
        Assert.Equal([typeof(NoUseCase.Handler)], PortRules.Forwarders("Backlog.Modules.Inbox", [typeof(NoUseCase.Handler), typeof(SavesInItsHandler)]));
    }

    private static void AssertNoNewWrites(IEnumerable<PortCall> calls, IReadOnlyCollection<string> baseline)
    {
        var found = calls.Where(IsNotAccepted).Where(call => !baseline.Contains(call.ToString())).ToList();

        Assert.True(
            found.Count == 0,
            $"""
            {string.Join('\n', found.Select(call => $"{call.Caller.FullName} calls {call.Port.Name}.{call.Member} ({NameOf(call.Port.Assembly)}), a write that goes past the use cases."))}

            Send a use case instead: inject the ICommandHandler<,> of a command whose handler calls the port. Write the command if there is none.
            - The member only reads: add it to {nameof(ReadShape)}.cs.
            - A decision record or chapter lets this caller use the port: add it to {nameof(AcceptedPorts)}.cs with that reason, for {NamesOf(found)} only.
            Why: local ADR 0085 §6, "No façade". Do not add it to {nameof(PortBaseline)}: that list only shrinks, and only a rename changes a line.
            """);
    }

    private static string NamesOf(IEnumerable<PortCall> calls) => string.Join(", ", calls.Select(call => NameOf(call.Caller.Assembly)).Distinct());

    private static bool IsNotAccepted(PortCall call) => !AcceptedPorts.Allow(call);

    private static IEnumerable<string> Stale(string list, IEnumerable<string> baseline, IEnumerable<object> found) =>
        baseline.Except(found.Select(offender => offender.ToString()!), StringComparer.Ordinal).Select(line => $"{list}: {line}");

    private static string Ports(Type type) => type.GetInterfaces() is { Length: > 0 } ports ? string.Join(", ", ports.Select(port => port.Name)) : "no handler interface";

    private static bool IsScreens(Assembly assembly) => NameOf(assembly).EndsWith(".UI", StringComparison.Ordinal);

    private static string NameOf(Assembly assembly) => assembly.GetName().Name!;

    /// <summary>The module an assembly belongs to: <c>Backlog.Modules.Work</c> for its <c>.Contracts</c> too.</summary>
    private static string ModuleOf(Assembly assembly) => string.Join('.', NameOf(assembly).Split('.').Take(3));

    private static IReadOnlyList<Type> SampleTypes =>
        [.. new[] { typeof(SavesInAMethod), typeof(SavesAfterAnAwait), typeof(SavesFromALambda), typeof(SavesThroughAConcreteWriter), typeof(OnlyReads) }.SelectMany(Sample)];

    /// <summary><paramref name="sample"/> with what the compiler nested in it: its lambdas and async methods.</summary>
    private static IReadOnlyList<Type> Sample(Type sample) => [sample, .. sample.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(Sample)];

    private static IEnumerable<string> Texts(IEnumerable<PortCall> calls) =>
        calls.Select(call => call.ToString().Replace($"{typeof(PortGuardTests).FullName}+", string.Empty, StringComparison.Ordinal)).Order(StringComparer.Ordinal);

    private sealed class SavesInAMethod(IMyDayPreferences preferences)
    {
        public void Save() => preferences.SetClearsOvernight(true);
    }

    private sealed class SavesAfterAnAwait(IUsageResetSettings resets)
    {
        public async Task SaveAsync()
        {
            await Task.Yield();
            resets.Remove("weekly");
        }
    }

    private sealed class SavesFromALambda
    {
        public Action Save(IMyDayPreferences preferences) => () => preferences.SetClearsOvernight(true);
    }

    private sealed class SavesThroughAConcreteWriter(LoopSessionMonitor monitor)
    {
        public Task SaveAsync() => monitor.SetCommandAsync("session", default);
    }

    private sealed class CountsAFailure(IInboxTranscriptionRecords records)
    {
        public Task SaveAsync() => records.CountFailureAsync("sha", "reason", default);
    }

    private sealed class OnlyReads(IUsageResetSettings resets, ISurfaceCatalog surfaces, ISessionRequestStore requests)
    {
        public async Task ReadAsync()
        {
            resets.Changed += () => { };
            _ = resets.Selected;
            surfaces.TryGet("tasks", out _);
            await requests.ListAsync();
        }
    }

    private sealed class SavesInItsHandler(IMyDayPreferences preferences) : ICommandHandler<string>
    {
        public Task Handle(string command, CancellationToken cancellationToken)
        {
            preferences.SetClearsOvernight(true);
            return Task.CompletedTask;
        }
    }

    private sealed class ForwardsToTheInbox(ICommandHandler<CreateList.Command, Result<InboxListDto>> create) : IInboxJournalSink
    {
        public Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default) => create.Handle(new CreateList.Command("Journal"), cancellationToken);
    }

    private sealed class ForwardsLazily(Func<ICommandHandler<CreateList.Command, Result<InboxListDto>>> create) : IInboxJournalSink
    {
        public Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default) => create().Handle(new CreateList.Command("Journal"), cancellationToken);
    }

    private sealed record InboxHandlers(ICommandHandler<CreateList.Command, Result<InboxListDto>> Create);

    private sealed class ForwardsThroughAParameterObject(InboxHandlers handlers) : IInboxJournalSink
    {
        public Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default) => handlers.Create.Handle(new CreateList.Command("Journal"), cancellationToken);
    }

    private static class NoUseCase
    {
        public sealed class Handler;
    }
}
