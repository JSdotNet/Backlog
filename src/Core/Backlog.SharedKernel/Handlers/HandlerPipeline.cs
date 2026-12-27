using System.Collections.Concurrent;
using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.SharedKernel.Handlers;

/// <summary>
/// Wraps every handler a module registers through <see cref="AddHandlers"/> in the pipeline,
/// whoever resolves it: a screen, an MCP tool, a sync loop or another module. No mediator and no
/// scanning library: <see cref="Decorate"/> rewrites the module's own registrations.
/// </summary>
/// <remarks>
/// The same shape as app-defaults' <c>JSdotNet.Handlers</c> package, over Backlog's own
/// <see cref="ICommandHandler{TCommand, TResult}"/>, <see cref="ICommandHandler{TCommand}"/> and
/// <see cref="IQueryHandler{TQuery, TResult}"/>, whose results are not all a <see cref="Result"/>.
/// Decision: .devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#12-the-handler-pipeline
/// </remarks>
public static class HandlerPipeline
{
    /// <summary>
    /// The command pipeline, outer to inner: the events step runs inside the unit of work.
    /// </summary>
    public static IReadOnlyList<Type> Commands { get; } =
        [typeof(TracingDecorator<,>), typeof(ValidationDecorator<,>), typeof(ErrorsDecorator<,>), typeof(UnitOfWorkDecorator<,>), typeof(EventsDecorator<,>)];

    /// <summary>The pipeline of a command that answers nothing, outer to inner; the same steps as <see cref="Commands"/>.</summary>
    public static IReadOnlyList<Type> CommandsWithoutResult { get; } =
        [typeof(TracingDecorator<>), typeof(ValidationDecorator<>), typeof(ErrorsDecorator<>), typeof(UnitOfWorkDecorator<>), typeof(EventsDecorator<>)];

    /// <summary>The query pipeline, outer to inner. A query takes no unit of work and raises no events.</summary>
    public static IReadOnlyList<Type> Queries { get; } =
        [typeof(TracingDecorator<,>), typeof(ValidationDecorator<,>), typeof(ErrorsDecorator<,>)];

    /// <summary>
    /// Registers the handlers <paramref name="register"/> adds, each wrapped in its kind's
    /// pipeline. Only these registrations are wrapped, so a handler is never wrapped twice.
    /// </summary>
    /// <param name="services">The host's services.</param>
    /// <param name="register">Adds this module's handlers, each under its handler interface.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddHandlers(this IServiceCollection services, Action<IServiceCollection> register)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(register);

        var handlers = new ServiceCollection();
        register(handlers);

        Wrap(handlers, typeof(ICommandHandler<,>), Commands);
        Wrap(handlers, typeof(ICommandHandler<>), CommandsWithoutResult);
        Wrap(handlers, typeof(IQueryHandler<,>), Queries);

        foreach (var handler in handlers)
        {
            services.Add(handler);
        }

        return services;
    }

    /// <summary>
    /// Lets <typeparamref name="TException"/> through the errors step to the caller that catches
    /// it, for an exception type that cannot implement <see cref="IExpectedHandlerException"/>.
    /// </summary>
    /// <typeparam name="TException">The exception type; its subtypes pass too.</typeparam>
    /// <param name="services">The host's services.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection ExpectHandlerException<TException>(this IServiceCollection services)
        where TException : Exception
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton(new ExpectedHandlerException(typeof(TException)));
    }

    /// <summary>
    /// Replaces every registration of the open generic <paramref name="kind"/> in
    /// <paramref name="services"/> with one that builds the handler as it was registered — by
    /// type, factory or instance — and hands it to <paramref name="decorator"/>, at the same
    /// lifetime. The decorator added last runs first.
    /// </summary>
    /// <remarks>
    /// A handler registered by type is built here, so the container tracks only the outermost
    /// step and never disposes the handler; no handler holds anything to dispose.
    /// </remarks>
    /// <param name="services">The registrations to rewrite.</param>
    /// <param name="kind">The open handler interface, such as <c>typeof(ICommandHandler&lt;,&gt;)</c>.</param>
    /// <param name="decorator">The open decorator, closed over the same type arguments as the interface.</param>
    public static void Decorate(this IServiceCollection services, Type kind, Type decorator)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(decorator);

        for (var i = 0; i < services.Count; i++)
        {
            var inner = services[i];
            if (inner.IsKeyedService
                || !inner.ServiceType.IsConstructedGenericType
                || inner.ServiceType.GetGenericTypeDefinition() != kind)
            {
                continue;
            }

            var wrap = Steps.GetOrAdd(decorator.MakeGenericType(inner.ServiceType.GenericTypeArguments), Compile);
            var build = Builder(inner);
            services[i] = ServiceDescriptor.Describe(
                inner.ServiceType,
                provider => wrap(build(provider), provider),
                inner.Lifetime);
        }
    }

    // Inner to outer, so the first in the list ends up outermost.
    private static void Wrap(IServiceCollection handlers, Type kind, IReadOnlyList<Type> pipeline)
    {
        for (var i = pipeline.Count - 1; i >= 0; i--)
        {
            handlers.Decorate(kind, pipeline[i]);
        }
    }

    // One compiled constructor call per closed step, so a resolve reflects over nothing.
    private static readonly ConcurrentDictionary<Type, Func<object, IServiceProvider, object>> Steps = new();

    private static Func<object, IServiceProvider, object> Compile(Type step)
    {
        var inner = Expression.Parameter(typeof(object), "inner");
        var services = Expression.Parameter(typeof(IServiceProvider), "services");
        var constructor = step.GetConstructor([typeof(object), typeof(IServiceProvider)])
            ?? throw new ArgumentException($"{step.Name} takes no (object inner, IServiceProvider services).", nameof(step));
        return Expression.Lambda<Func<object, IServiceProvider, object>>(
            Expression.New(constructor, inner, services), inner, services).Compile();
    }

    private static Func<IServiceProvider, object> Builder(ServiceDescriptor handler)
    {
        if (handler.ImplementationInstance is { } instance) return _ => instance;
        if (handler.ImplementationFactory is { } factory) return factory;

        var create = ActivatorUtilities.CreateFactory(handler.ImplementationType!, Type.EmptyTypes);
        return provider => create(provider, null);
    }
}
