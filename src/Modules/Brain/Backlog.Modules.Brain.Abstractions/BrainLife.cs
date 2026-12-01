namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// A Brain note's life (local ADR 0076 §1, <c>.devbook/domain/brain/domain.md#life</c>):
/// <c>work</c> or <c>personal</c>, from its top <c>meta</c> block's <c>life</c>
/// field, else from a folder named <c>work</c> or <c>personal</c>, in any case,
/// anywhere in its path. The field wins over the folder; a note with neither has
/// no life. <c>applyBrainFields</c> in <c>tools/devbook/brain.mjs</c> is the twin
/// the database build holds this to.
/// </summary>
public static class BrainLife
{
    /// <summary>The meta field a note names its life in, and the
    /// <c>node_attribute</c> the Brain's database keeps it under.</summary>
    public const string Field = "life";

    /// <summary>The work life, as written and as stored.</summary>
    public const string Work = "work";

    /// <summary>The personal life, as written and as stored.</summary>
    public const string Personal = "personal";

    /// <summary>
    /// The life of the note at <paramref name="notePath"/> (from the Brain's root,
    /// either separator) whose top block names <paramref name="field"/> — null when
    /// it names none. A field that is neither value is no life of its own, so the
    /// folder still decides. Null when neither says.
    /// </summary>
    public static string? Of(string? field, string? notePath) =>
        Parse(field) ?? FromPath(notePath);

    /// <summary><paramref name="value"/> as a life, trimmed and in any case; null
    /// for anything else.</summary>
    public static string? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Work => Work,
        Personal => Personal,
        _ => null,
    };

    /// <summary>The life the folders of <paramref name="notePath"/> give it: the
    /// first folder, from the root, named <c>work</c> or <c>personal</c>. The
    /// file's own name is no folder.</summary>
    public static string? FromPath(string? notePath)
    {
        if (string.IsNullOrEmpty(notePath)) return null;

        var segments = notePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < segments.Length - 1; index++)
        {
            if (Parse(segments[index]) is { } life) return life;
        }

        return null;
    }
}

/// <summary>
/// The All / Work / Personal lens over the Brain mode of the Devbook pane (local
/// ADR 0076 §1): All shows every note, those with no life too; Work and Personal
/// show only the notes of that life.
/// </summary>
public enum BrainLifeLens
{
    /// <summary>Every note. The default.</summary>
    All,

    /// <summary>Only the notes whose life is work.</summary>
    Work,

    /// <summary>Only the notes whose life is personal.</summary>
    Personal,
}

/// <summary>What a <see cref="BrainLifeLens"/> lets through.</summary>
public static class BrainLifeLenses
{
    /// <summary>The life <paramref name="lens"/> shows, or null for All, which
    /// shows every note.</summary>
    public static string? Life(this BrainLifeLens lens) => lens switch
    {
        BrainLifeLens.Work => BrainLife.Work,
        BrainLifeLens.Personal => BrainLife.Personal,
        _ => null,
    };

    /// <summary>Whether <paramref name="lens"/> shows a note of
    /// <paramref name="life"/> (null for none): All shows every note, Work and
    /// Personal only their own.</summary>
    public static bool Shows(this BrainLifeLens lens, string? life) =>
        lens.Life() is not { } wanted || string.Equals(wanted, life, StringComparison.Ordinal);

    /// <summary>The lens a stored name reads as; All for anything else, so a
    /// stored value from a later version falls back to the default.</summary>
    public static BrainLifeLens Parse(string? stored) => BrainLife.Parse(stored) switch
    {
        BrainLife.Work => BrainLifeLens.Work,
        BrainLife.Personal => BrainLifeLens.Personal,
        _ => BrainLifeLens.All,
    };
}

/// <summary>
/// The lens's choice, kept on this device and never synced (local ADR 0076 §1, on
/// the footing of Show hidden, <see cref="IBrainShowHidden"/>): not in the Brain
/// folder, which another machine reads, and not on <see cref="IBrainSettings"/>,
/// whose change reloads the Brain. A host that composes none leaves the pane on
/// All.
/// </summary>
public interface IBrainLifeLensChoice
{
    /// <summary>The lens chosen on this device: All until another is chosen.</summary>
    BrainLifeLens Lens { get; }

    /// <summary>Remembers the lens on this device. Raises <see cref="Changed"/>
    /// only when it is a change.</summary>
    void SetLens(BrainLifeLens lens);

    /// <summary>Raised after <see cref="Lens"/> changed, and only then.</summary>
    event Action? Changed;
}

/// <summary>
/// Every Brain note's life as the Brain's database carries it (local ADR 0076 §1):
/// what the lens filters the tree and the search by.
/// </summary>
public interface IBrainLives
{
    /// <summary>The life of the note at <paramref name="notePath"/>, from the
    /// Brain's root: the database's when it holds the note, else what the note's
    /// folders say, so a note written since the last build is not lost to the
    /// lens.</summary>
    string? LifeOf(string notePath);

    /// <summary>Raised after the lives were read again — the Brain's database was
    /// rebuilt or its folder moved.</summary>
    event Action? Changed;
}
