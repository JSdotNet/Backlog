using Backlog.UI.Components.Selects;

namespace Backlog.UI.Components.Metadata;

/// <summary>
/// The status words a surface allows, and how each of them is drawn, so
/// <see cref="MetadataView"/> judges a status without knowing what a devbook folder is.
/// <para>Four questions: which options may be offered, whether the one in hand is among
/// them, whether a select may be shown for it, and which status badge it wears.</para>
/// <para>Hold instances rather than building them per render: a fresh object is a changed
/// parameter to Blazor (see <c>DevbookStatus.Vocabulary</c>).</para>
/// </summary>
public sealed class MetadataStatusVocabulary
{
    /// <summary>No vocabulary at all: the status is shown and not judged.
    ///
    /// <para>The counterpart of <c>DevbookFolder.Unknown</c>, and the default
    /// every component takes. Nothing is unrecognised against it — there is
    /// nothing to recognise against — so a status drawn through it gets the plain
    /// badge, which is exactly the "no opinion" it means.</para></summary>
    public static readonly MetadataStatusVocabulary None = new([]);

    private readonly Func<string, string>? _slugFor;

    /// <param name="values">The words this surface allows, in the order a select offers
    /// them, which is the caller's to choose.</param>
    /// <param name="slugFor">Which <c>badge--status-*</c> modifier a value in
    /// <paramref name="values"/> or <paramref name="recognisedOnly"/> wears; never asked
    /// about another word. Null draws every value as the plain badge.</param>
    /// <param name="allowsNone">Whether stating no status is legitimate here. See
    /// <see cref="AllowsNone"/>.</param>
    /// <param name="recognisedOnly">Words recognised and never offered. See <see cref="RecognisedOnly"/>.</param>
    /// <param name="restingValue">The word that stating no status means here, if any (see
    /// <see cref="RestingValue"/>); giving one implies <paramref name="allowsNone"/>.</param>
    public MetadataStatusVocabulary(
        IReadOnlyList<string> values,
        Func<string, string>? slugFor = null,
        bool allowsNone = false,
        IReadOnlyList<string>? recognisedOnly = null,
        string? restingValue = null)
    {
        Values = values;
        _slugFor = slugFor;
        RecognisedOnly = recognisedOnly ?? [];
        RestingValue = string.IsNullOrWhiteSpace(restingValue) ? null : restingValue.Trim();
        AllowsNone = allowsNone || RestingValue is not null;
    }

    /// <summary>The words this surface allows, in the order it lists them.</summary>
    public IReadOnlyList<string> Values { get; }

    /// <summary>
    /// Words the surface recognises but never offers: read from a file they wear their
    /// tone and are not flagged, but no select lets a click claim them — the domain area's
    /// decision steps (.devbook/domain/devbook/model.md#chapter-metadata-the-panels-read).
    /// </summary>
    public IReadOnlyList<string> RecognisedOnly { get; }

    /// <summary>
    /// The value an absent status stands for, or null where absence stands for
    /// nothing in particular (.devbook/domain/devbook/model.md#chapter-metadata-the-panels-read).
    /// The options carry it once, as the empty option; the word written out is recognised
    /// but not <see cref="Offers">offered</see>.
    /// </summary>
    public string? RestingValue { get; }

    /// <summary>
    /// Whether "no status" is a state this surface allows, and therefore one a reader may
    /// pick. A property of the surface, not the control: where a status is a rating on a
    /// ladder, an absent one could not be told from the bottom rung.
    /// </summary>
    public bool AllowsNone { get; }

    /// <summary>Whether there is a vocabulary here to judge anything against.
    /// Empty is not "nothing is allowed" — it is "nobody said", which is why an
    /// empty one flags nothing.</summary>
    public bool IsEmpty => Values.Count == 0;

    /// <summary>
    /// Whether a select may offer this status: the value has to be one of the options
    /// <em>exactly</em>, ordinal and untrimmed unlike <see cref="Recognises"/>, since a
    /// browser matches a select's value literally; the pill takes any other spelling.
    /// Never the <see cref="RestingValue"/> by its word, nor anything in <see cref="RecognisedOnly"/>.
    /// </summary>
    public bool Offers(string? status) =>
        status is not null
        && Values.Contains(status, StringComparer.Ordinal)
        && !IsRestingWord(status);

    /// <summary>
    /// Whether a select may be shown at all for this status: <see cref="Offers"/>, plus a
    /// blank status on a surface that <see cref="AllowsNone"/>, which keeps clearing a status
    /// reversible. <see cref="Offers"/> stays strict, so an unrecognised word still falls
    /// through to the pill that flags it.
    /// </summary>
    public bool Selectable(string? status) =>
        Offers(status) || (AllowsNone && string.IsNullOrWhiteSpace(status));

    /// <summary>
    /// The options a select offers for this status: the vocabulary's words, led by
    /// an explicit "no status" entry where <see cref="AllowsNone"/>, whose value is the
    /// empty string a browser hands back. With a <see cref="RestingValue"/> that entry is
    /// labelled with it and the word is not offered again; it stays first, where a browser
    /// lands a select with no value. Nothing in <see cref="RecognisedOnly"/> is here.
    /// </summary>
    /// <remarks>The blank lives here rather than in the control because the status select is
    /// shared with surfaces that are no devbook folder, a task's status among them.</remarks>
    public IReadOnlyList<SelectorOption> Options()
    {
        var options = new List<SelectorOption>(Values.Count + 1);
        if (AllowsNone) options.Add(new SelectorOption(string.Empty, RestingValue ?? "No status"));
        options.AddRange(Values.Where(value => !IsRestingWord(value)).Select(value => new SelectorOption(value, value)));

        return options;
    }

    /// <summary>Whether the word is one this surface knows — offered or only
    /// recognised. Trimmed and case-insensitive: a stray capital is not a
    /// different status.</summary>
    public bool Recognises(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return false;

        var value = status.Trim();

        foreach (var known in Values.Concat(RecognisedOnly))
        {
            if (known.Equals(value, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    /// <summary>Whether the word is the <see cref="RestingValue"/> spelled out —
    /// trimmed and case-insensitive, like <see cref="Recognises"/>.</summary>
    private bool IsRestingWord(string? status) =>
        RestingValue is not null
        && status is not null
        && string.Equals(status.Trim(), RestingValue, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether there is a vocabulary and this value is not in it — which
    /// is nearly always a typo, and worth saying so. False for every value while
    /// <see cref="IsEmpty"/>, and for a blank: stating no status is a legitimate answer
    /// or the index generator's complaint, never a misspelling.</summary>
    public bool IsUnrecognised(string? status) =>
        !IsEmpty && !string.IsNullOrWhiteSpace(status) && !Recognises(status);

    /// <summary>The modifier a value nobody recognises wears: <c>archived</c>, the one
    /// <c>badge--status-*</c> modifier that spends no colour, so it never reads as a
    /// legitimate <c>blocked</c>. The urgency is carried by <see cref="Expectation"/>.</summary>
    private const string UnrecognisedSlug = "archived";

    /// <summary>
    /// The <c>badge--status-*</c> modifier this status wears, or the empty string
    /// for one this vocabulary has no opinion about, leaving the plain badge rather than
    /// claiming a state nobody reached. A blank on a surface with a <see cref="RestingValue"/>
    /// wears that value's modifier, since it states that value.
    /// </summary>
    public string SlugFor(string? status)
    {
        if (IsUnrecognised(status)) return UnrecognisedSlug;

        if (string.IsNullOrWhiteSpace(status))
        {
            return RestingValue is not null ? _slugFor?.Invoke(RestingValue) ?? string.Empty : string.Empty;
        }

        return _slugFor?.Invoke(status) ?? string.Empty;
    }

    /// <summary>Naming the values that were expected is the whole point of knowing
    /// the vocabulary: a status nobody recognises is nearly always a typo, and a
    /// typo is only useful once it is visible. Null for a status there is nothing
    /// to say about, which leaves the badge with no title at all.
    ///
    /// <para>One recognised word has something to say about it too: the
    /// <see cref="RestingValue"/> written out. It is the right state in the wrong
    /// spelling — the convention reports it — so it keeps its tone and is not
    /// flagged as a typo, and the title says how it is meant to be
    /// written.</para></summary>
    public string? Expectation(string? status)
    {
        if (IsUnrecognised(status))
        {
            return $"Unexpected status. Expected one of: {string.Join(", ", Values.Concat(RecognisedOnly))}.";
        }

        return IsRestingWord(status)
            ? $"'{RestingValue}' is written by omitting the status field. Stated explicitly, it is reported."
            : null;
    }
}
