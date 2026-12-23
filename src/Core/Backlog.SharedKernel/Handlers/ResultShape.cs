using System.Reflection;

namespace Backlog.SharedKernel.Handlers;

/// <summary>
/// Whether a handler's result can carry a <see cref="Failure"/> — <see cref="Result"/> or
/// <see cref="Result{TValue}"/> — and the two ways across, worked out once per result type.
/// The pipeline needs it because Backlog's handlers answer any type, not only a result.
/// </summary>
internal static class ResultShape<TResult>
{
    private static readonly Func<TResult, Failure?> _failureOf;
    private static readonly Func<Failure, TResult>? _from;

    static ResultShape()
    {
        var type = typeof(TResult);
        if (type == typeof(Result))
        {
            _failureOf = result => (Result)(object)result! is Failure failure ? failure : null;
            _from = failure => (TResult)(object)(Result)failure;
        }
        else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Result<>))
        {
            var value = type.GenericTypeArguments[0];
            _failureOf = Generic(nameof(FailureOfValue), value).CreateDelegate<Func<TResult, Failure?>>();
            _from = Generic(nameof(FromValue), value).CreateDelegate<Func<Failure, TResult>>();
        }
        else
        {
            _failureOf = static _ => null;
        }
    }

    /// <summary>True when <typeparamref name="TResult"/> is a result, so a failure can be returned in it.</summary>
    public static bool CarriesFailure => _from is not null;

    /// <summary>The failure <paramref name="result"/> holds, or null when it succeeded or is no result.</summary>
    public static Failure? FailureOf(TResult result) => _failureOf(result);

    /// <summary><paramref name="failure"/> as a <typeparamref name="TResult"/>.</summary>
    /// <exception cref="InvalidOperationException"><typeparamref name="TResult"/> is no result.</exception>
    public static TResult From(Failure failure) =>
        _from is { } from
            ? from(failure)
            : throw new InvalidOperationException(
                $"A handler answering {typeof(TResult).Name} cannot return the failure {failure.Error.Code}: "
                + "a validatable request needs a handler that answers a Result.");

    private static MethodInfo Generic(string name, Type value) =>
        typeof(ResultShape<TResult>).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(value);

    private static Failure? FailureOfValue<TValue>(Result<TValue> result) => result is Failure failure ? failure : null;

    private static Result<TValue> FromValue<TValue>(Failure failure) => failure;
}
