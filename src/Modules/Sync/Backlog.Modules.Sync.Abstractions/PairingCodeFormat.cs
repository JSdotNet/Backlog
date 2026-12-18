namespace Backlog.Modules.Sync.Abstractions;

/// <summary>
/// The shape of a pairing code, which a person reads off one screen and types into another.
/// <para>
/// Published so the service that mints a code and the client that normalizes a typed one
/// share one alphabet rather than two copies to keep in step.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#pairing-code</remarks>
public static class PairingCodeFormat
{
    /// <summary>The symbols a code is drawn from.</summary>
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <summary>How many symbols a code has.</summary>
    public const int Length = 8;

    /// <summary>
    /// What somebody typed, reduced to what the service stores: upper-cased, with everything
    /// outside <see cref="Alphabet"/> dropped, such as a pasted hyphen or spaces read aloud.
    /// <para>
    /// Not a spell-corrector: a typed <c>O</c> is dropped rather than folded to <c>0</c>, because
    /// folding would make two codes normalize alike and redemption looks up by hash.
    /// </para>
    /// </summary>
    public static string Normalize(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var kept = new char[input.Length];
        var count = 0;

        foreach (var character in input)
        {
            var upper = char.ToUpperInvariant(character);
            if (Alphabet.Contains(upper, StringComparison.Ordinal))
            {
                kept[count++] = upper;
            }
        }

        return new string(kept, 0, count);
    }

    /// <summary>
    /// Whether an already-<see cref="Normalize">normalized</see> string could be
    /// a code. It says nothing about whether that code was ever issued — that
    /// question costs a lookup, and this one exists so a typo does not.
    /// </summary>
    public static bool IsWellFormed(string normalized) =>
        normalized is { Length: Length } && normalized.All(c => Alphabet.Contains(c, StringComparison.Ordinal));

    /// <summary>
    /// The code as it is shown to a person: two groups of four. Chunking is for
    /// reading it out loud and keeping your place; the hyphen is not part of the
    /// code and <see cref="Normalize"/> takes it straight back out.
    /// </summary>
    public static string Display(string normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);

        return normalized.Length == Length
            ? string.Concat(normalized[..4], "-", normalized[4..])
            : normalized;
    }
}
