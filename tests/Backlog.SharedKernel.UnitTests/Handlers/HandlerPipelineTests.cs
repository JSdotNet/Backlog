using System.Diagnostics;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.SharedKernel.UnitTests.Handlers;

/// <summary>
/// The handler pipeline (local ADR 0085 §12): what each step does, in which order the steps
/// wrap a handler, and that a registration keeps its lifetime and its way of being built.
/// </summary>
public sealed class HandlerPipelineTests
{
    private static readonly Error Refused = Error.Validation("test.refused", "Refused.");

    public sealed record Ping(string Text);

    private sealed class Answers(Func<Ping, Result<string>> answer) : ICommandHandler<Ping, Result<string>>
    {
        public Task<Result<string>> Handle(Ping command, CancellationToken cancellationToken = default) =>
            Task.FromResult(answer(command));
    }

    private sealed class Throws(Exception exception)
        : ICommandHandler<Ping, Result<string>>, ICommandHandler<Ping, Result>, IQueryHandler<Ping, int>, ICommandHandler<Ping>
    {
        Task<Result<string>> ICommandHandler<Ping, Result<string>>.Handle(Ping command, CancellationToken cancellationToken) => throw exception;

        Task<Result> ICommandHandler<Ping, Result>.Handle(Ping command, CancellationToken cancellationToken) => throw exception;

        Task<int> IQueryHandler<Ping, int>.Handle(Ping query, CancellationToken cancellationToken) => throw exception;

        Task ICommandHandler<Ping>.Handle(Ping command, CancellationToken cancellationToken) => throw exception;
    }

    private sealed class Contract : Exception, IExpectedHandlerException;

    private static ServiceProvider Compose(Action<IServiceCollection> register) =>
        new ServiceCollection().AddHandlers(register).BuildServiceProvider();

    private static IEnumerable<Type> Chain(object handler)
    {
        for (var step = handler; step is not null; step = (step as IHandlerDecorator)?.Inner)
        {
            yield return step.GetType().IsGenericType ? step.GetType().GetGenericTypeDefinition() : step.GetType();
        }
    }

    [Fact]
    public void A_command_handler_resolves_inside_tracing_validation_errors_and_unit_of_work_in_that_order()
    {
        using var services = Compose(handlers => handlers.AddScoped<ICommandHandler<Ping, Result<string>>>(_ => new Answers(ping => ping.Text)));
        using var scope = services.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<Ping, Result<string>>>();

        Assert.Equal(
            [typeof(TracingDecorator<,>), typeof(ValidationDecorator<,>), typeof(ErrorsDecorator<,>), typeof(UnitOfWorkDecorator<,>), typeof(EventsDecorator<,>), typeof(Answers)],
            Chain(handler));
    }

    [Fact]
    public void A_query_and_a_command_without_a_result_resolve_inside_their_own_pipelines()
    {
        var thrower = new Throws(new InvalidOperationException());
        using var services = Compose(handlers => handlers
            .AddSingleton<IQueryHandler<Ping, int>>(thrower)
            .AddSingleton<ICommandHandler<Ping>>(thrower));

        Assert.Equal(
            [typeof(TracingDecorator<,>), typeof(ValidationDecorator<,>), typeof(ErrorsDecorator<,>), typeof(Throws)],
            Chain(services.GetRequiredService<IQueryHandler<Ping, int>>()));
        Assert.Equal(
            [typeof(TracingDecorator<>), typeof(ValidationDecorator<>), typeof(ErrorsDecorator<>), typeof(UnitOfWorkDecorator<>), typeof(EventsDecorator<>), typeof(Throws)],
            Chain(services.GetRequiredService<ICommandHandler<Ping>>()));
    }

    [Fact]
    public void A_wrapped_registration_keeps_its_lifetime_and_only_the_module_s_handlers_are_wrapped()
    {
        var services = new ServiceCollection();
        services.AddScoped<ICommandHandler<Ping, Result>>(_ => new Throws(new InvalidOperationException()));
        services.AddHandlers(handlers => handlers.AddTransient<ICommandHandler<Ping, Result<string>>>(_ => new Answers(ping => ping.Text)));

        Assert.Equal(ServiceLifetime.Transient, services.Single(d => d.ServiceType == typeof(ICommandHandler<Ping, Result<string>>)).Lifetime);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<Throws>(scope.ServiceProvider.GetRequiredService<ICommandHandler<Ping, Result>>());
    }

    [Fact]
    public async Task An_unexpected_exception_becomes_the_unexpected_failure()
    {
        using var services = Compose(handlers => handlers
            .AddSingleton<ICommandHandler<Ping, Result<string>>>(new Throws(new InvalidOperationException("detail")))
            .AddSingleton<ICommandHandler<Ping, Result>>(new Throws(new InvalidOperationException("detail"))));

        var withValue = await services.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("x"), TestContext.Current.CancellationToken);
        var withoutValue = await services.GetRequiredService<ICommandHandler<Ping, Result>>().Handle(new Ping("x"), TestContext.Current.CancellationToken);

        Assert.Equal(HandlerTelemetry.Unexpected, ResultShape<Result<string>>.FailureOf(withValue)?.Error);
        Assert.Equal(HandlerTelemetry.Unexpected, ResultShape<Result>.FailureOf(withoutValue)?.Error);
    }

    [Fact]
    public async Task An_expected_exception_a_cancellation_and_the_exception_of_a_handler_without_a_result_reach_the_caller()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var services = Compose(handlers => handlers
            .AddSingleton<ICommandHandler<Ping, Result<string>>>(new Throws(new Contract()))
            .AddSingleton<ICommandHandler<Ping, Result>>(new Throws(new OperationCanceledException(cancelled.Token)))
            .AddSingleton<IQueryHandler<Ping, int>>(new Throws(new InvalidOperationException()))
            .AddSingleton<ICommandHandler<Ping>>(new Throws(new InvalidOperationException())));

        await Assert.ThrowsAsync<Contract>(() => services.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("x"), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<OperationCanceledException>(() => services.GetRequiredService<ICommandHandler<Ping, Result>>().Handle(new Ping("x"), cancelled.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => services.GetRequiredService<IQueryHandler<Ping, int>>().Handle(new Ping("x"), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => services.GetRequiredService<ICommandHandler<Ping>>().Handle(new Ping("x"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_exception_type_the_host_expects_reaches_the_caller_with_its_subtypes()
    {
        var services = new ServiceCollection()
            .ExpectHandlerException<IOException>()
            .AddHandlers(handlers => handlers
                .AddSingleton<ICommandHandler<Ping, Result<string>>>(new Throws(new FileNotFoundException()))
                .AddSingleton<ICommandHandler<Ping, Result>>(new Throws(new InvalidOperationException())));
        using var provider = services.BuildServiceProvider();

        await Assert.ThrowsAsync<FileNotFoundException>(() => provider.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("x"), TestContext.Current.CancellationToken));
        var other = await provider.GetRequiredService<ICommandHandler<Ping, Result>>().Handle(new Ping("x"), TestContext.Current.CancellationToken);
        Assert.Equal(HandlerTelemetry.Unexpected, ResultShape<Result>.FailureOf(other)?.Error);
    }

    [Fact]
    public async Task Tracing_names_the_span_after_the_use_case_and_tags_a_failure_with_its_error_ids()
    {
        // Locked: the listener hears every test's handlers, and the other pipeline tests run beside this one.
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == HandlerTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (stopped) stopped.Add(activity);
            },
        };
        ActivitySource.AddActivityListener(listener);
        using var services = Compose(handlers => handlers.AddSingleton<ICommandHandler<Ping, Result<string>>>(new Answers(_ => Refused)));

        var result = await services.GetRequiredService<ICommandHandler<Ping, Result<string>>>().Handle(new Ping("secret"), TestContext.Current.CancellationToken);

        Assert.NotNull(ResultShape<Result<string>>.FailureOf(result));
        Activity[] heard;
        lock (stopped) heard = [.. stopped];
        var span = Assert.Single(heard, activity => activity.OperationName == nameof(HandlerPipelineTests));
        Assert.Equal("test.refused", span.GetTagItem(HandlerTelemetry.ErrorIdsTag));
        Assert.Equal(typeof(Ping).Namespace, span.GetTagItem(HandlerTelemetry.ModuleTag));
        Assert.DoesNotContain(span.TagObjects, tag => tag.Value is string text && text.Contains("secret", StringComparison.Ordinal));
        Assert.Equal(ActivityStatusCode.Unset, span.Status); // a refusal is an expected outcome
    }

    [Fact]
    public void A_failure_cannot_be_returned_by_a_handler_that_answers_no_result()
    {
        Assert.False(ResultShape<int>.CarriesFailure);
        Assert.Throws<InvalidOperationException>(() => ResultShape<int>.From(Failure.Of(Refused)));
        Assert.Equal(Refused, ResultShape<Result<string>>.FailureOf(ResultShape<Result<string>>.From(Failure.Of(Refused)))?.Error);
        Assert.Null(ResultShape<Result>.FailureOf(Result.Success()));
    }
}
