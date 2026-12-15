using System.Collections.Immutable;

namespace JSdotNet.Domain.Results;

/// <summary>
/// The outcome of an operation that can fail for a reason the caller is
/// expected to handle: <see cref="Ok"/>, an <see cref="Results.Error"/>, or a
/// <see cref="Results.Failure"/> carrying one error or more.
/// Exceptions stay for genuinely exceptional situations; everything a feature
/// slice can reasonably anticipate comes back as a result.
/// </summary>
/// <remarks>
/// A C# union (app-defaults ADR 0005): read it with an exhaustive
/// <c>switch</c> over its cases, so the compiler proves every outcome is
/// handled — CS8509 is an error.
/// <para>
/// The <see cref="Results.Failure"/> case is step 1 of local ADR 0079 §8: it
/// stands beside <see cref="Results.Error"/>, an <see cref="Results.Error"/>
/// still converts to the <see cref="Results.Error"/> case, so no existing
/// producer returns a failure; a <see cref="Results.Failure"/> or an
/// <see cref="ImmutableArray{T}"/> of errors converts to one. Until the
/// <see cref="Results.Error"/> case is removed, a switch without a
/// <see cref="Results.Failure"/> arm compiles (CS8509 is suppressed).
/// </para>
/// <code>
/// return result switch
/// {
///     Ok => ...,
///     Error error => ...,
///     Failure failure => ...,
/// };
/// </code>
/// </remarks>
public union Result(Ok, Error, Failure)
{
    /// <summary>Errors are the failure case holding them.</summary>
    /// <exception cref="ArgumentException"><paramref name="errors"/> is empty or default, or holds <see cref="Error.None"/>.</exception>
    public static implicit operator Result(ImmutableArray<Error> errors) => Results.Failure.Of(errors);

    /// <summary>The operation did what it was asked.</summary>
    public static Result Success() => Ok.Instance;

    /// <summary>The operation failed for <paramref name="error"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
    public static Result Failure(Error error) => Failed(error);

    /// <summary>The operation produced <paramref name="value"/>.</summary>
    public static Result<TValue> Success<TValue>(TValue value) => new Ok<TValue>(value);

    /// <summary>The operation that would produce a value failed for <paramref name="error"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
    public static Result<TValue> Failure<TValue>(Error error) => Failed(error);

    private static Error Failed(Error error) => error == Error.None
        ? throw new ArgumentException("A failed result must carry an error.", nameof(error))
        : error;
}

/// <summary>
/// A <see cref="Result"/> that carries a value when it succeeds:
/// <see cref="Ok{TValue}"/>, an <see cref="Results.Error"/>, or a <see cref="Results.Failure"/>.
/// </summary>
/// <remarks>
/// <code>
/// return result switch
/// {
///     Ok&lt;Entry&gt; ok => ok.Value,
///     Error error => ...,
///     Failure failure => ...,
/// };
/// </code>
/// </remarks>
public union Result<TValue>(Ok<TValue>, Error, Failure)
{
    /// <summary>A value is the success case holding it.</summary>
    public static implicit operator Result<TValue>(TValue value) => new Ok<TValue>(value);

    /// <summary>Errors are the failure case holding them.</summary>
    /// <exception cref="ArgumentException"><paramref name="errors"/> is empty or default, or holds <see cref="Error.None"/>.</exception>
    public static implicit operator Result<TValue>(ImmutableArray<Error> errors) => Failure.Of(errors);
}

/// <summary>The success case of a <see cref="Result"/>: the operation did what it was asked.</summary>
public sealed record Ok
{
    private Ok()
    {
    }

    /// <summary>The one success; it carries nothing.</summary>
    public static Ok Instance { get; } = new();
}

/// <summary>The success case of a <see cref="Result{TValue}"/>, holding the value produced.</summary>
public sealed record Ok<TValue>(TValue Value);
