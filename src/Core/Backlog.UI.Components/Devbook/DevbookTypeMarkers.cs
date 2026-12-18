using Backlog.SharedKernel.Devbook;

namespace Backlog.UI.Components.Devbook;

/// <summary>
/// The vocabulary <see cref="DevbookTypeMarker"/> can draw, so a consumer decides its own
/// fallback without a second copy. Both sets are <see cref="DevbookSchema"/>'s, pinned
/// by <c>DevbookRuleTextContractTests</c>; <see cref="All"/> is their union, since a word
/// in both means the same at both levels. A <c>domain/</c> additional page is recognised
/// by <see cref="DevbookSchema.IsKnownType"/> and drawn as <see cref="AdditionalPage"/>;
/// an unrecognised value draws no glyph and the caller keeps the plain word.
/// </summary>
public static class DevbookTypeMarkers
{
    /// <summary>What a chapter of a <c>.domain</c> file describes — the
    /// schema's chapter-level set, in the rule's order.</summary>
    public static IReadOnlyList<string> ChapterTypes { get; } = DevbookSchema.ChapterTypes(DevbookFolder.Domain);

    /// <summary>What a <c>.domain</c> file is, as its <c>#</c> title's block
    /// states it — the schema's file-level set, in the rule's order. An additional
    /// page's own-filename type is not in it; see <see cref="AdditionalPage"/>.</summary>
    public static IReadOnlyList<string> FileTypes { get; } = DevbookSchema.FileTypes(DevbookFolder.Domain);

    /// <summary>Both sets, in the order they are introduced, with the two words
    /// that are in both — <c>requirements</c>, <c>invariants</c> — listed
    /// once.</summary>
    public static IReadOnlyList<string> All { get; } =
        [.. ChapterTypes.Concat(FileTypes).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The slug the generic mark of an additional page is drawn and
    /// styled under. Not a <c>type</c> anybody writes: the page's own <c>type</c> is
    /// its filename, and this is the one glyph every such filename shares.</summary>
    public const string AdditionalPage = "page";

    private static readonly HashSet<string> Known = new(All, StringComparer.OrdinalIgnoreCase);

    /// <summary>The scenario page's glyph: a journey from a start to a flag. Kept
    /// apart from <see cref="FileTypes"/>, which mirrors the vendored rule text —
    /// see <see cref="DevbookSchema.ScenarioFileType"/>.</summary>
    public const string Scenario = DevbookSchema.ScenarioFileType;

    /// <summary>Whether a file states <c>type: scenario</c>.</summary>
    public static bool IsScenario(string? value) =>
        !string.IsNullOrWhiteSpace(value) && string.Equals(value.Trim(), Scenario, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the marker has a glyph for this value as a value of the
    /// closed sets. Nothing in, false — a missing <c>type</c> is not a type nobody
    /// drew.</summary>
    public static bool IsRecognised(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Known.Contains(value.Trim());

    /// <summary>
    /// Whether this is a <c>domain/</c> additional page stating its own filename as
    /// its <c>type</c> — <c>regulatory-annex.md</c> saying
    /// <c>type: regulatory-annex</c>.
    ///
    /// <para>Asked of the schema rather than answered here, so the one place that
    /// decides a filename is a legal file type is the one place that says so. A
    /// value the closed set already holds is not an additional page even when a
    /// file happens to be named after it: <c>domain.md</c> is a domain file.</para>
    /// </summary>
    public static bool IsAdditionalPage(string? value, string? fileName) =>
        !IsRecognised(value)
        && !IsScenario(value)
        && DevbookSchema.IsKnownType(DevbookFolder.Domain, DevbookMetadataLevel.File, value, fileName);

    /// <summary>The value as the lookup and the class modifier spell it.</summary>
    public static string Normalise(string value) => value.Trim().ToLowerInvariant();

    /// <summary>
    /// The glyph a value draws, normalised — the value itself for the closed sets,
    /// <see cref="AdditionalPage"/> for an additional page's own-filename type, and
    /// nothing for anything else.
    /// </summary>
    /// <param name="fileName">The file the value was read from, or nothing for a
    /// chapter. Only a file can be an additional page.</param>
    public static string? GlyphFor(string? value, string? fileName = null) =>
        IsRecognised(value) ? Normalise(value!)
        : IsScenario(value) ? Scenario
        : IsAdditionalPage(value, fileName) ? AdditionalPage
        : null;

    /// <summary>
    /// Whether a <c>type</c> read from this folder is spelled in this vocabulary at all:
    /// <c>.domain</c> only. <c>.tech</c> and <c>ai/</c> write <c>type</c> words of their
    /// own that collide (<c>ai/</c>'s <c>model</c>), so a value-only test would draw a
    /// domain model's glyph on an AI model.
    /// </summary>
    public static bool MarksTypesIn(DevbookFolder folder) => folder is DevbookFolder.Domain;

    /// <summary>
    /// The value a surface reading this folder draws as a mark, normalised — or
    /// nothing, which is both "not this folder" and "not a value the set knows".
    ///
    /// <para>One question rather than two, because the two callers that ask it also
    /// have to suppress the plain <c>type</c> row on exactly the same terms. Asked
    /// twice, the mark and the row could disagree, and either way round is a
    /// defect: the value drawn twice, or not at all.</para>
    /// </summary>
    public static string? MarkedIn(DevbookFolder folder, string? value) =>
        MarksTypesIn(folder) && IsRecognised(value) ? Normalise(value!) : null;

    /// <summary>
    /// The same question for a file's own block, which is the one level an
    /// additional page can answer: its own-filename <c>type</c> is known here and
    /// nowhere else.
    ///
    /// <para>Returns the <c>type</c> value, not the glyph slug, so a caller hands it
    /// straight to <see cref="DevbookTypeMarker"/> with the same file name and the
    /// mark is named with what the file actually says —
    /// <c>type: regulatory-annex</c> rather than a <c>page</c> nobody wrote.</para>
    /// </summary>
    public static string? MarkedFileIn(DevbookFolder folder, string? value, string? fileName) =>
        MarksTypesIn(folder) && GlyphFor(value, fileName) is not null ? Normalise(value!) : null;
}
