
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// A Brain note's life (<c>.devbook/domain/brain/domain.md#life</c>):
/// <c>work</c> or <c>personal</c>, from its top <c>meta</c> block's <c>life</c>
/// field, else from the lens folder it is filed in — a top folder
/// <c>CONVENTIONS.md</c> lists under <c>## Lens</c>, whatever its name (<c>.devbook/domain/brain/domain.md#lens-folder</c>) — else from a folder named <c>work</c> or <c>personal</c>, in any case,
/// anywhere in its path. The field wins over the folder; a note with none of them
/// has no life. <c>noteLife</c> in <c>tools/devbook/brain.mjs</c> is the twin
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

    /// <summary>What a view calls <paramref name="life"/>: <c>Personal</c> for
    /// personal, <c>Work</c> for anything else.</summary>
    public static string Label(string? life) => Parse(life) == Personal ? "Personal" : "Work";

    /// <summary>
    /// The life of the note at <paramref name="notePath"/> (from the Brain's root,
    /// either separator) whose top block names <paramref name="field"/> — null when
    /// it names none. A field that is neither value is no life of its own, so the
    /// folder still decides. Null when neither says.
    /// </summary>
    public static string? Of(string? field, string? notePath) =>
        FromField(field) ?? FromPath(notePath);

    /// <summary>
    /// The life of the note at <paramref name="notePath"/> in a Brain whose
    /// <c>CONVENTIONS.md</c> lists <paramref name="lens"/>: its field, else its
    /// lens folder's, else its folders' (<see cref="FromPath(string, IReadOnlyList{BrainLensFolder})"/>).
    /// </summary>
    public static string? Of(string? field, string? notePath, IReadOnlyList<BrainLensFolder>? lens) =>
        FromField(field) ?? FromPath(notePath, lens);

    /// <summary>
    /// A note's life is its top block's <c>life</c> field when that reads <c>work</c> or
    /// <c>personal</c> in any case, else what its folders give it
    /// (<c>.devbook/domain/brain/domain.invariants.md</c>, local ADR 0079). The effect is
    /// the field winning over the folder, in both <see cref="Of(string, string)"/> overloads.
    /// </summary>
    public static readonly Effect LifeIsItsFieldElseItsFolder =
        Rule.Effect("brain.knowledge-note.life-is-its-field-else-its-folder");

    /// <summary>
    /// A note under a folder <c>CONVENTIONS.md</c> lists under <c>## Lens</c> has that lens
    /// folder's life, whatever the folder is called and in any case
    /// (<c>.devbook/domain/brain/domain.invariants.md</c>, local ADR 0079). The effect is the
    /// lens folder's life taking the place of the folder-name reading, in
    /// <see cref="FromPath(string, IReadOnlyList{BrainLensFolder})"/>.
    /// </summary>
    public static readonly Effect LensFolderGivesItsNotesItsLife =
        Rule.Effect("brain.knowledge-note.lens-folder-gives-its-notes-its-life");

    /// <summary>The life the field names, while the rule lets the field win; null leaves it to the folders.</summary>
    private static string? FromField(string? field)
    {
        return LifeIsItsFieldElseItsFolder.Apply<string?, string?>(null, field, static (_, named) => Parse(named));
    }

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

    /// <summary>
    /// The life the folders of <paramref name="notePath"/> give it in a Brain whose
    /// <c>CONVENTIONS.md</c> lists <paramref name="lens"/>: the lens folder's life
    /// when its top folder is one — by name, in any case, so <c>Werk</c> listed
    /// with <c>work</c> gives its notes work — else <see cref="FromPath(string)"/>.
    /// A file at the root is in no folder.
    /// </summary>
    public static string? FromPath(string? notePath, IReadOnlyList<BrainLensFolder>? lens)
    {
        if (string.IsNullOrEmpty(notePath)) return null;

        return (lens is { Count: > 0 } ? FromLensFolder(notePath, lens) : null) ?? FromPath(notePath);
    }

    /// <summary>The life the lens folder <paramref name="notePath"/>'s top folder is, while the
    /// rule lets a lens folder give it; null leaves it to the folder names.</summary>
    private static string? FromLensFolder(string notePath, IReadOnlyList<BrainLensFolder> lens)
    {
        return LensFolderGivesItsNotesItsLife.Apply<string?, (string Path, IReadOnlyList<BrainLensFolder> Lens)>(
            null, (notePath, lens), static (_, note) =>
            {
                var segments = note.Path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
                return segments.Length > 1
                    && note.Lens.FirstOrDefault(folder => string.Equals(folder.Folder, segments[0], StringComparison.OrdinalIgnoreCase)) is { } listed
                    ? Parse(listed.Life)
                    : null;
            });
    }
}

/// <summary>
/// The All / Work / Personal lens over the Brain mode of the Devbook pane (<c>.devbook/domain/brain/features.md#life-lens</c>): All shows every note, those with no life too; Work and Personal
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
/// The lens's choice, kept on this device and never synced (<c>.devbook/domain/brain/requirements.md#requirement-the-lens-is-kept-per-device</c>, on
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
/// Every Brain note's life as the Brain's database carries it (<c>.devbook/domain/brain/features.md#life-lens</c>):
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
