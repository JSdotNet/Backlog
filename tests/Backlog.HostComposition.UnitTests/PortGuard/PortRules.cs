using System.Reflection;
using System.Runtime.CompilerServices;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem.Chapters;
using Backlog.Modules.Devbook.FileSystem.Documents;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.HostComposition.UnitTests.PortGuard;

/// <summary>One type that calls one member of a port. Its text is the form <see cref="PortBaseline"/> lists.</summary>
/// <param name="Caller">The type as written: a lambda or an async method counts under the type that declares it.</param>
internal sealed record PortCall(Type Caller, Type Port, string Member)
{
    public override string ToString() => $"{Caller.FullName} -> {Port.Name}.{Member}";
}

/// <summary>What <see cref="PortGuardTests"/> asks of compiled types. Each rule takes the types it reads, so
/// the samples run through the same code as the product.</summary>
internal static class PortRules
{
    /// <summary>Concrete classes that write what a use case should, and that no interface announces.</summary>
    private static readonly HashSet<Type> ConcreteWriters =
    [
        typeof(DevbookChapterWriter),
        typeof(DocumentDevbookProvider),
        typeof(LoopSessionMonitor),
        // Contracts helpers that save through the store their caller hands them.
        typeof(DevbookRemarkReplies),
        typeof(DevbookResolvedRemarks),
        // Internal to the module, so by name; a rename throws here.
        typeof(DevbookChapterWriter).Assembly.GetType("Backlog.Modules.Devbook.FileSystem.Chapters.DevbookMarkdownRatingWriter", throwOnError: true)!,
    ];

    /// <summary>Rule 1: a screen calls a port's writing member.</summary>
    public static IReadOnlyList<PortCall> ScreenWrites(IEnumerable<Type> screens) =>
        [.. Writes(screens).Distinct()];

    /// <summary>
    /// Rule 2: a module type that is no handler, and does not answer the port itself, calls a writing
    /// member that a command handler or a screen calls too.
    /// </summary>
    public static IReadOnlyList<PortCall> ModuleWrites(IEnumerable<Type> modules, IEnumerable<Type> screens)
    {
        var calls = Writes(modules).ToList();
        var shared = calls.Where(call => Implements(call.Caller, typeof(ICommandHandler<>), typeof(ICommandHandler<,>)))
            .Concat(ScreenWrites(screens))
            .Select(call => (call.Port, call.Member))
            .ToHashSet();

        return
        [
            .. calls
                .Where(call => !IsHandler(call.Caller) && !call.Port.IsAssignableFrom(call.Caller) && shared.Contains((call.Port, call.Member)))
                .Distinct(),
        ];
    }

    /// <summary>
    /// Rule 3: a type that stands in front of a handler. Either it answers a port of
    /// <paramref name="module"/>'s own contracts and takes that module's handlers, or it is a use
    /// case's nested <c>Handler</c> with no handler interface.
    /// </summary>
    /// <param name="module">Such as <c>Backlog.Modules.Work</c>.</param>
    public static IReadOnlyList<Type> Forwarders(string module, IEnumerable<Type> types) =>
        [.. types.Where(type => type is { IsClass: true, IsAbstract: false } && !IsHandler(type) && (type is { IsNested: true, Name: "Handler" } || FrontsAHandler(module, type)))];

    private static bool FrontsAHandler(string module, Type type) =>
        type.GetInterfaces().Any(port => AssemblyName(port) == module + ".Contracts")
        && ConstructorTypes(type)
            .SelectMany(taken => IsHandlerBundle(taken) ? ConstructorTypes(taken) : [taken])
            .Any(taken => IsHandlerInterface(taken) && AssemblyName(taken.GenericTypeArguments[0]) is var owner && (owner == module || owner == module + ".Contracts"));

    /// <summary>A parameter object that carries handlers and nothing else, such as a screen's (local ADR 0085 §6).</summary>
    private static bool IsHandlerBundle(Type type) =>
        type is { IsClass: true, IsGenericType: false } && Parameters(type).ToList() is { Count: > 0 } taken && taken.All(IsHandlerInterface);

    private static IEnumerable<Type> ConstructorTypes(Type type) => Parameters(type).SelectMany(WithTypeArguments);

    /// <summary>What <paramref name="type"/>'s constructors take. A record's copy constructor is left out.</summary>
    private static IEnumerable<Type> Parameters(Type type) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .Where(taken => taken != type);

    /// <summary><paramref name="type"/> and what it wraps, so a <c>Func</c> of a handler counts as the handler.</summary>
    private static IEnumerable<Type> WithTypeArguments(Type type) =>
        type.GenericTypeArguments.SelectMany(WithTypeArguments).Prepend(type);

    private static IEnumerable<PortCall> Writes(IEnumerable<Type> types) =>
        from type in types
        let caller = AsWritten(type)
        from called in MethodCalls.In(type)
        where called.DeclaringType is { } port && (IsPort(port) || ConcreteWriters.Contains(port)) && port != caller && ReadShape.IsWrite(called)
        select new PortCall(caller, called.DeclaringType!, called.Name);

    /// <summary>An interface a module's contracts or the kernel publishes. The kernel's handler
    /// interfaces are the use cases themselves, not a way past them.</summary>
    private static bool IsPort(Type type) =>
        type.IsInterface
        && (AssemblyName(type) is var assembly
            && (assembly.StartsWith("Backlog.Modules.", StringComparison.Ordinal) && assembly.EndsWith(".Contracts", StringComparison.Ordinal)
                || assembly == "Backlog.SharedKernel" && type.Namespace != typeof(ICommandHandler<>).Namespace));

    private static Type AsWritten(Type type)
    {
        while (type.DeclaringType is { } declaring && (type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false) || type.Name.Contains('<')))
            type = declaring;
        return type;
    }

    private static bool IsHandler(Type type) => type.GetInterfaces().Any(IsHandlerInterface);

    private static bool IsHandlerInterface(Type type) =>
        IsOneOf(type, typeof(ICommandHandler<>), typeof(ICommandHandler<,>), typeof(IQueryHandler<,>), typeof(IDomainEventHandler<>));

    private static bool Implements(Type type, params Type[] definitions) => type.GetInterfaces().Any(contract => IsOneOf(contract, definitions));

    private static bool IsOneOf(Type type, params Type[] definitions) => type.IsGenericType && definitions.Contains(type.GetGenericTypeDefinition());

    private static string AssemblyName(Type type) => type.Assembly.GetName().Name!;
}
