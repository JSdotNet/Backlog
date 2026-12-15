using System.Collections.Immutable;

namespace JSdotNet.Domain.Results;

/// <summary>
/// The outcome of an operation that can fail for a reason the caller is
/// expected to handle: <see cref="Ok"/>, or a <see cref="Results.Failure"/>
/// carrying one <see cref="Results.Error"/> or more.
/// Exceptions stay for genuinely exceptional situations; everything a feature
/// slice can reasonably anticipate comes back as a result.
/// </summary>
/// <remarks>
/// A C# union (app-defaults ADR 0005): read it with an exhaustive
/// <c>switch</c> over its cases, so the compiler proves every outcome is
/// handled — CS8509 is an error.
/// <para>
/// An <see cref="Results.Error"/> is not a case: it converts to a
/// <see cref="Results.Failure"/> carrying it, as an
/// <see cref="ImmutableArray{T}"/> of errors converts to one carrying them all
/// (local ADR 0079 §2).
/// </para>
/// <code>
/// return result switch
/// {
///     Ok => ...,
///     Failure failure => ...,
/// };
/// </code>
/// </remarks>
public union Result(Ok, Failure)
{
    /// <summary>An error is the failure case holding it.</summary>
    /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
    public static implicit operator Result(Error error) => Results.Failure.Of(error);

    /// <summary>Errors are the failure case holding them.</summary>
    /// <exception cref="ArgumentException"><paramref name="errors"/> is empty or default, or holds <see cref="Error.None"/>.</exception>
    public static implicit operator Result(ImmutableArray<Error> errors) => Results.Failure.Of(errors);

    /// <summary>The operation did what it was asked.</summary>
    public static Result Success() => Ok.Instance;

    /// <summary>The operation failed for <paramref name="error"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
    public static Result Failure(Error error) => Results.Failure.Of(error);

    /// <summary>The operation produced <paramref name="value"/>.</summary>
    public static Result<TValue> Success<TValue>(TValue value) => new Ok<TValue>(value);

    /// <summary>The operation that would produce a value failed for <paramref name="error"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
    public static Result<TValue> Failure<TValue>(Error error) => Results.Failure.Of(error);
}

/// <summary>
/// A <see cref="Result"/> that carries a value when it succeeds:
/// <see cref="Ok{TValue}"/>, or a <see cref="Results.Failure"/>.
/// </summary>
/// <remarks>
/// <code>
/// return result switch
/// {
///     Ok&lt;Entry&gt; ok => ok.Value,
///     Failure failure => ...,
/// };
/// </code>
/// </remarks>
public union Result<TValue>(Ok<TValue>, Failure)
{
    /// <summary>A value is the success case holding it.</summary>
    public static implicit operator Result<TValue>(TValue value) => new Ok<TValue>(value);

    /// <summary>An error is the failure case holding it.</summary>
    /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
    public static implicit operator Result<TValue>(Error error) => Failure.Of(error);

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
