namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// The People collection over the Brain folder
/// (<c>.devbook/domain/brain/features.md#people</c>, local ADR 0076 §3): every
/// <c>person</c> note wherever it is filed, the meeting notes that name them, the
/// notes that link to them, and the one note <b>Add person</b> writes. It changes
/// no other file.
/// <para>
/// A Brain that is not set up, or a file that cannot be written, is answered as a
/// refusal in words, never thrown.
/// </para>
/// </summary>
public interface IBrainPeople
{
    /// <summary>Every person note in the Brain and every meeting note, the hidden
    /// ones — under a deeper ignored folder such as <c>archive/processed</c> —
    /// marked so, none from a top folder <c>CONVENTIONS.md</c> ignores; and every
    /// link from a Brain note to a person note, as the Brain's database holds it.
    /// Empty while the Brain is not set up.</summary>
    Task<BrainPeopleRead> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes a new person note <c>&lt;slug&gt;.md</c> into the people
    /// area — the inbox area when the Brain has none — from the Brain's
    /// <c>_templates/person.md</c>, else the shipped fields. Never overwrites: a
    /// name that is taken gets the next free one, <c>&lt;slug&gt;-2.md</c>.</summary>
    Task<BrainNoteWrite> AddAsync(BrainPersonDraft draft, CancellationToken cancellationToken = default);
}
