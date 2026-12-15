using System.Collections.Immutable;

namespace JSdotNet.Domain.Results;

/// <summary>
/// The failure case of a <see cref="Result"/>: one <see cref="Results.Error"/>
/// or more, so a command's validation can report every field that fails rather
/// than the first (local ADR 0079 §2).
/// </summary>
/// <remarks>
/// Added beside the <see cref="Results.Error"/> case as step 1 of local ADR 0079 §8:
/// an <see cref="Results.Error"/> still converts to the <see cref="Results.Error"/>
/// case, so no existing producer returns a failure yet.
/// </remarks>
public sealed record Failure
{
    /// <summary>A failure carrying <paramref name="errors"/>, in order.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="errors"/> is empty or default, or holds <see cref="Error.None"/>.
    /// </exception>
    public Failure(ImmutableArray<Error> errors)
    {
        if (errors.IsDefaultOrEmpty)
        {
            throw new ArgumentException("A failure must carry at least one error.", nameof(errors));
        }

        if (errors.Contains(Error.None))
        {
            throw new ArgumentException("A failure must carry real errors, never Error.None.", nameof(errors));
        }

        Errors = errors;
    }

    /// <summary>Every error, in the order they were found; never empty.</summary>
    public ImmutableArray<Error> Errors { get; }

    /// <summary>The first error, for a caller that shows one.</summary>
    public Error Error => Errors[0];

    /// <summary>A failure carrying the one <paramref name="error"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="error"/> is <see cref="Error.None"/>.</exception>
    public static Failure Of(Error error) => new([error]);

    /// <summary>A failure carrying <paramref name="errors"/>, in order.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="errors"/> is empty or default, or holds <see cref="Error.None"/>.
    /// </exception>
    public static Failure Of(ImmutableArray<Error> errors) => new(errors);

    /// <summary>Two failures are equal when they carry the same errors in the same order.</summary>
    public bool Equals(Failure? other) =>
        other is not null && Errors.SequenceEqual(other.Errors);

    /// <summary>The errors, as <c>Failure { code: message, ... }</c>.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.AppendJoin(", ", Errors);
        return true;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var error in Errors)
        {
            hash.Add(error);
        }

        return hash.ToHashCode();
    }
}
