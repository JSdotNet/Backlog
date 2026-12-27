using System.Diagnostics;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Validation;

namespace Backlog.SharedKernel.Handlers;

/// <summary>A step of the handler pipeline, and the handler or step it wraps.</summary>
public interface IHandlerDecorator
{
    /// <summary>The next step inward: another decorator, or the handler itself.</summary>
    object Inner { get; }
}

/// <summary>
/// An exception a handler's callers catch as part of its contract, such as a refused stale
/// write: the errors step lets it through instead of turning it into a <see cref="Failure"/>.
/// </summary>
public interface IExpectedHandlerException;

/// <summary>
/// An exception type the errors step lets through, for one that cannot implement
/// <see cref="IExpectedHandlerException"/>, such as a framework's. Registered with
/// <see cref="HandlerPipeline.ExpectHandlerException{TException}"/>.
/// </summary>
/// <param name="Type">The exception type; its subtypes pass too.</param>
public sealed record ExpectedHandlerException(Type Type);

/// <summary>What every step of a handler with a result shares: the next step, as either kind.</summary>
internal abstract class HandlerStep<TRequest, TResult>
    : ICommandHandler<TRequest, TResult>, IQueryHandler<TRequest, TResult>, IHandlerDecorator
{
    private readonly Func<TRequest, CancellationToken, Task<TResult>> _next;

    protected HandlerStep(object inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        Inner = inner;
        _next = inner switch
        {
            ICommandHandler<TRequest, TResult> command => command.Handle,
            IQueryHandler<TRequest, TResult> query => query.Handle,
            _ => throw new ArgumentException($"{inner.GetType().Name} handles no {typeof(TRequest).Name}.", nameof(inner)),
        };
    }

    public object Inner { get; }

    public abstract Task<TResult> Handle(TRequest request, CancellationToken cancellationToken = default);

    protected Task<TResult> Next(TRequest request, CancellationToken cancellationToken) => _next(request, cancellationToken);
}

/// <summary>What every step of a command that answers nothing shares.</summary>
internal abstract class HandlerStep<TCommand> : ICommandHandler<TCommand>, IHandlerDecorator
{
    private readonly ICommandHandler<TCommand> _next;

    protected HandlerStep(object inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        Inner = inner;
        _next = inner as ICommandHandler<TCommand>
            ?? throw new ArgumentException($"{inner.GetType().Name} handles no {typeof(TCommand).Name}.", nameof(inner));
    }

    public object Inner { get; }

    public abstract Task Handle(TCommand command, CancellationToken cancellationToken = default);

    // Answers a placeholder, so the steps share the code of a handler with a result.
    protected async Task<bool> Next(TCommand command, CancellationToken cancellationToken)
    {
        await _next.Handle(command, cancellationToken).ConfigureAwait(false);
        return true;
    }
}

/// <summary>
/// The outermost step: one activity and one log scope per call, named after the use case, with
/// the ids of a failure's errors — a refused rule by its rule id (local ADR 0082). Never the
/// request itself, which can hold personal data.
/// </summary>
internal sealed class TracingDecorator<TRequest, TResult>(object inner, IServiceProvider services)
    : HandlerStep<TRequest, TResult>(inner)
{
    private readonly ILogger _logger = HandlerTelemetry.LoggerFrom(services);

    public override Task<TResult> Handle(TRequest request, CancellationToken cancellationToken = default) =>
        HandlerTelemetry.TraceAsync<TRequest, TResult>(_logger, () => Next(request, cancellationToken));
}

/// <inheritdoc cref="TracingDecorator{TRequest, TResult}"/>
internal sealed class TracingDecorator<TCommand>(object inner, IServiceProvider services)
    : HandlerStep<TCommand>(inner)
{
    private readonly ILogger _logger = HandlerTelemetry.LoggerFrom(services);

    public override Task Handle(TCommand command, CancellationToken cancellationToken = default) =>
        HandlerTelemetry.TraceAsync<TCommand, bool>(_logger, () => Next(command, cancellationToken));
}

/// <summary>
/// Validates a <see cref="ValidatableTypeAttribute"/> request through
/// <see cref="CommandValidator"/> and returns its <see cref="Failure"/> before the handler runs,
/// each error coded by its rule id. A request without the attribute passes untouched.
/// </summary>
/// <remarks>
/// The metadata comes from the <c>AddValidation()</c> call of the request's own assembly, so the
/// module that declares a validatable command makes that call in its registration.
/// </remarks>
internal sealed class ValidationDecorator<TRequest, TResult>(object inner, IServiceProvider services)
    : HandlerStep<TRequest, TResult>(inner)
{
    public override async Task<TResult> Handle(TRequest request, CancellationToken cancellationToken = default) =>
        await HandlerValidation.ValidateAsync(request, services, cancellationToken).ConfigureAwait(false) is { } invalid
            ? ResultShape<TResult>.From(invalid)
            : await Next(request, cancellationToken).ConfigureAwait(false);
}

/// <inheritdoc cref="ValidationDecorator{TRequest, TResult}"/>
internal sealed class ValidationDecorator<TCommand>(object inner, IServiceProvider services)
    : HandlerStep<TCommand>(inner)
{
    public override async Task Handle(TCommand command, CancellationToken cancellationToken = default)
    {
        if (await HandlerValidation.ValidateAsync(command, services, cancellationToken).ConfigureAwait(false) is { } invalid)
        {
            throw new InvalidOperationException(
                $"{typeof(TCommand).Name} is validatable, but its handler answers nothing and cannot return the failure. Answer a Result.");
        }

        await Next(command, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Turns an unexpected exception into a failed <see cref="Result"/>, logged and without its
/// detail (local ADR 0082). A cancellation the caller asked for stays a cancellation, an
/// <see cref="IExpectedHandlerException"/> or a registered <see cref="ExpectedHandlerException"/>
/// reaches its caller, and so does every exception of a
/// handler whose result is no <see cref="Result"/>: it has no failure to carry it.
/// </summary>
internal sealed class ErrorsDecorator<TRequest, TResult>(object inner, IServiceProvider services)
    : HandlerStep<TRequest, TResult>(inner)
{
    private readonly ILogger _logger = HandlerTelemetry.LoggerFrom(services);
    private readonly Type[] _expected = [.. services.GetServices<ExpectedHandlerException>().Select(expected => expected.Type)];

    public override async Task<TResult> Handle(TRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            return await Next(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (ResultShape<TResult>.CarriesFailure
            && HandlerTelemetry.IsUnexpected(exception, cancellationToken)
            && !Array.Exists(_expected, type => type.IsInstanceOfType(exception)))
        {
            HandlerTelemetry.Threw(_logger, exception);
            return ResultShape<TResult>.From(Failure.Of(HandlerTelemetry.Unexpected));
        }
    }
}

/// <summary>
/// The errors step of a command that answers nothing: it has no failure to return, so every
/// exception reaches the caller as it did. The step holds the place the pipeline gives it.
/// </summary>
internal sealed class ErrorsDecorator<TCommand> : HandlerStep<TCommand>
{
    public ErrorsDecorator(object inner, IServiceProvider services)
        : base(inner) => ArgumentNullException.ThrowIfNull(services);

    public override Task Handle(TCommand command, CancellationToken cancellationToken = default) =>
        Next(command, cancellationToken);
}

/// <summary>
/// Runs an outermost command in one <see cref="UnitOfWork"/>: committed when the handler answers
/// anything but a <see cref="Failure"/>, rolled back on a failure or an exception. A command sent
/// inside another's joins that one, and its failure is the outer handler's to answer: its writes commit
/// with the outer command's unless that one fails too. One marked <see cref="OutsideUnitOfWorkAttribute"/>,
/// or handled in a host with no <see cref="IUnitOfWorkFactory"/>, begins none.
/// </summary>
/// <remarks>Decision: local ADR 0086 §5</remarks>
internal sealed class UnitOfWorkDecorator<TRequest, TResult>(object inner, IServiceProvider services)
    : HandlerStep<TRequest, TResult>(inner)
{
    private readonly IUnitOfWorkFactory? _factory = services.GetService<IUnitOfWorkFactory>();

    public override async Task<TResult> Handle(TRequest request, CancellationToken cancellationToken = default)
    {
        if (!HandlerUnitOfWork.Begins<TRequest>(_factory)) return await Next(request, cancellationToken).ConfigureAwait(false);

        await using var work = _factory!.Begin();
        var result = await Next(request, cancellationToken).ConfigureAwait(false);
        if (ResultShape<TResult>.FailureOf(result) is null) await work.CommitAsync(cancellationToken).ConfigureAwait(false);

        return result;
    }
}

/// <inheritdoc cref="UnitOfWorkDecorator{TRequest, TResult}"/>
internal sealed class UnitOfWorkDecorator<TCommand>(object inner, IServiceProvider services)
    : HandlerStep<TCommand>(inner)
{
    private readonly IUnitOfWorkFactory? _factory = services.GetService<IUnitOfWorkFactory>();

    public override async Task Handle(TCommand command, CancellationToken cancellationToken = default)
    {
        if (!HandlerUnitOfWork.Begins<TCommand>(_factory))
        {
            await Next(command, cancellationToken).ConfigureAwait(false);
            return;
        }

        await using var work = _factory!.Begin();
        await Next(command, cancellationToken).ConfigureAwait(false);
        await work.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// The innermost step: once the handler answers anything but a <see cref="Failure"/>, it drains the
/// events every aggregate the command tracked raised and hands each to its
/// <see cref="IDomainEventHandler{TEvent}"/>s, inside the command's unit of work, or queues it in the
/// outbox for a <see cref="DurableAttribute"/> one. A handler's refusal becomes the command's failure,
/// so the unit of work rolls back and the events go with it. A command that runs in no unit of work
/// still has its events handled, after its writes. A command sent inside another leaves the draining to
/// the outer command's step when it tracks into the outer's set, so each event is handed on once, when
/// the outer handler has answered; one that begins its own unit of work drains its own. A command in no
/// unit of work that fails or throws has its events handed on all the same, since its writes are stored
/// as it made them.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
internal sealed class EventsDecorator<TRequest, TResult>(object inner, IServiceProvider services)
    : HandlerStep<TRequest, TResult>(inner)
{
    private readonly IServiceScopeFactory _scopes = services.GetRequiredService<IServiceScopeFactory>();

    public override async Task<TResult> Handle(TRequest request, CancellationToken cancellationToken = default)
    {
        if (HandlerEvents.IsDraining) return await Next(request, cancellationToken).ConfigureAwait(false);

        var tracked = HandlerEvents.Begin();
        var committedAsItGoes = UnitOfWork.Current is null;
        TResult result;
        try
        {
            result = await Next(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (committedAsItGoes)
        {
            await HandlerEvents.HandOnCommittedAsync(tracked, _scopes).ConfigureAwait(false);
            throw;
        }

        if (ResultShape<TResult>.FailureOf(result) is not null)
        {
            if (committedAsItGoes) await HandlerEvents.HandOnCommittedAsync(tracked, _scopes).ConfigureAwait(false);
            return result;
        }

        if (await HandlerEvents.HandOnAsync(tracked, _scopes, cancellationToken).ConfigureAwait(false) is not { } refused)
        {
            return result;
        }

        return ResultShape<TResult>.CarriesFailure
            ? ResultShape<TResult>.From(refused)
            : throw new DomainEventRefusedException(typeof(TRequest), refused);
    }
}

/// <inheritdoc cref="EventsDecorator{TRequest, TResult}"/>
internal sealed class EventsDecorator<TCommand>(object inner, IServiceProvider services)
    : HandlerStep<TCommand>(inner)
{
    private readonly IServiceScopeFactory _scopes = services.GetRequiredService<IServiceScopeFactory>();

    public override async Task Handle(TCommand command, CancellationToken cancellationToken = default)
    {
        if (HandlerEvents.IsDraining)
        {
            await Next(command, cancellationToken).ConfigureAwait(false);
            return;
        }

        var tracked = HandlerEvents.Begin();
        var committedAsItGoes = UnitOfWork.Current is null;
        try
        {
            await Next(command, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (committedAsItGoes)
        {
            await HandlerEvents.HandOnCommittedAsync(tracked, _scopes).ConfigureAwait(false);
            throw;
        }

        if (await HandlerEvents.HandOnAsync(tracked, _scopes, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            throw new DomainEventRefusedException(typeof(TCommand), refused);
        }
    }
}

/// <summary>The events step's one question, shared by both kinds: whether an outer command's step
/// already drains the set this command tracks into. A command sent inside another that joins its unit
/// of work, or runs in none as the outer does, tracks into the outer's set and leaves the draining to
/// it; one that begins a unit of work of its own, under an outer command marked
/// <see cref="OutsideUnitOfWorkAttribute"/>, tracks into that unit of work's set, which no outer step
/// drains, so it drains its own before that unit of work commits.</summary>
internal static class HandlerEvents
{
    private static readonly AsyncLocal<TrackedAggregates?> s_draining = new();

    public static bool IsDraining =>
        s_draining.Value is { } draining && ReferenceEquals(draining, TrackedAggregates.Current);

    /// <summary>Marks the set this flow tracks into as the calling step's to drain, until its async
    /// method returns, and answers it.</summary>
    public static TrackedAggregates Begin()
    {
        var tracked = TrackedAggregates.Current ?? TrackedAggregates.BeginWithoutUnitOfWork();
        s_draining.Value = tracked;
        return tracked;
    }

    /// <summary>As <see cref="Begin"/>, over a set of its own whatever set is current: for a write no
    /// command makes.</summary>
    public static TrackedAggregates BeginOwn() => s_draining.Value = TrackedAggregates.BeginWithoutUnitOfWork();

    /// <summary>Hands the events on to handlers resolved from a scope of their own: a window's last edit is
    /// written while the window's scope, which the command came from, is being disposed.</summary>
    /// <returns>Null, or the first handler's refusal.</returns>
    public static async Task<Failure?> HandOnAsync(
        TrackedAggregates tracked,
        IServiceScopeFactory scopes,
        CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await DomainEventDispatcher.DispatchAsync(tracked, scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Hands on the events of a command that ran in no unit of work and ended in a failure or an
    /// exception: its writes are stored as it made them, so what they raised is still handed on, as a
    /// success's would be. Nothing here may change how the command ended, so a refusal or an exception
    /// of an event handler is dropped, and the caller's cancellation does not stop it.
    /// </summary>
    public static async Task HandOnCommittedAsync(TrackedAggregates tracked, IServiceScopeFactory scopes)
    {
        try
        {
            _ = await HandOnAsync(tracked, scopes, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The command's own ending is the one the caller reads; see the summary.
        }
    }
}

/// <summary>An event handler refused an event of a command whose handler answers no
/// <see cref="Result"/>, so the refusal has no failure to travel in; its unit of work rolls back.</summary>
public sealed class DomainEventRefusedException(Type command, Failure refusal)
    : InvalidOperationException($"An event handler refused an event {command.Name} raised: {refusal.Error.Code}.")
{
    /// <summary>The handler's refusal.</summary>
    public Failure Refusal { get; } = refusal;
}

/// <summary>The unit-of-work step's one question, shared by both kinds.</summary>
internal static class HandlerUnitOfWork
{
    /// <summary>Whether a <typeparamref name="TRequest"/> handled now begins a unit of work of its own.</summary>
    public static bool Begins<TRequest>(IUnitOfWorkFactory? factory) =>
        factory is not null && UnitOfWork.Current is null && !Outside<TRequest>.Is;

    private static class Outside<TRequest>
    {
        public static readonly bool Is = typeof(TRequest).IsDefined(typeof(OutsideUnitOfWorkAttribute), inherit: false);
    }
}

/// <summary>The validation step's one question, shared by both kinds.</summary>
internal static class HandlerValidation
{
    /// <summary>The <see cref="Failure"/> that refuses <paramref name="request"/>, or null when it passes or is not validatable.</summary>
    public static async Task<Failure?> ValidateAsync<TRequest>(TRequest request, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!Validatable<TRequest>.Is) return null;

        return await CommandValidator.ValidateAsync(request, services, cancellationToken).ConfigureAwait(false) is Failure invalid
            ? invalid
            : null;
    }

    private static class Validatable<TRequest>
    {
        public static readonly bool Is = typeof(TRequest).IsDefined(typeof(ValidatableTypeAttribute), inherit: false);
    }
}

/// <summary>The pipeline's activity source and log lines (local ADR 0082).</summary>
public static partial class HandlerTelemetry
{
    /// <summary>The name a host passes to <c>AddSource</c>.</summary>
    public const string Name = "Backlog.SharedKernel.Handlers";

    /// <summary>The span tag with the request's namespace: the module and area of the use case.</summary>
    public const string ModuleTag = "backlog.handler.module";

    /// <summary>The span tag with the codes of a failure's errors, joined by commas.</summary>
    public const string ErrorIdsTag = "backlog.handler.error_ids";

    /// <summary>The failure an unexpected exception becomes; it says nothing of the exception.</summary>
    public static readonly Error Unexpected = Error.Unexpected("app.unexpected", "Something went wrong. Try again later.");

    internal static readonly ActivitySource ActivitySource = new(Name);

    internal static ILogger LoggerFrom(IServiceProvider services) =>
        services.GetService<ILoggerFactory>()?.CreateLogger(Name) ?? NullLogger.Instance;

    internal static bool IsUnexpected(Exception exception, CancellationToken cancellationToken) =>
        exception is not IExpectedHandlerException
        && (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested);

    internal static async Task<TResult> TraceAsync<TRequest, TResult>(ILogger logger, Func<Task<TResult>> next)
    {
        using var activity = ActivitySource.StartActivity(UseCase<TRequest>.Name);
        activity?.SetTag(ModuleTag, UseCase<TRequest>.Module);
        using var scope = Scope(logger, UseCase<TRequest>.Module, UseCase<TRequest>.Name);

        TResult result;
        try
        {
            result = await next().ConfigureAwait(false);
        }
        catch (Exception exception) when (MarkFailed(activity, exception))
        {
            throw; // never reached: the filter only marks the span
        }

        if (ResultShape<TResult>.FailureOf(result) is { } failure)
        {
            var ids = string.Join(",", failure.Errors.Select(error => error.Code));
            activity?.SetTag(ErrorIdsTag, ids);
            if (failure.Error.Type is ErrorType.Unexpected or ErrorType.Failure)
            {
                activity?.SetStatus(ActivityStatusCode.Error, failure.Error.Code);
            }

            Refused(logger, UseCase<TRequest>.Name, ids);
        }

        return result;
    }

    // Marks the span for an exception that passes on, and lets it pass.
    private static bool MarkFailed(Activity? activity, Exception exception)
    {
        activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
        return false;
    }

    private static readonly Func<ILogger, string?, string, IDisposable?> Scope =
        LoggerMessage.DefineScope<string?, string>("{Module} {UseCase}");

    [LoggerMessage(Level = LogLevel.Information, Message = "{UseCase} failed with {ErrorIds}")]
    internal static partial void Refused(ILogger logger, string useCase, string errorIds);

    [LoggerMessage(Level = LogLevel.Error, Message = "The handler threw")]
    internal static partial void Threw(ILogger logger, Exception exception);

    private static class UseCase<TRequest>
    {
        public static readonly string Name = typeof(TRequest).DeclaringType?.Name ?? typeof(TRequest).Name;

        public static readonly string? Module = typeof(TRequest).Namespace;
    }
}
