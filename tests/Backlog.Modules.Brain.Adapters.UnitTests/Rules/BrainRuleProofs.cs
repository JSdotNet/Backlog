using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Brain.Adapters.UnitTests.Rules;

/// <summary>
/// One proving test per Brain invariant a rule enforces
/// (<c>.devbook/domain/brain/domain.invariants.md</c>, local ADR 0079): each runs with its
/// rule on and again knocked out, and passes only when the knockout turns it red. The Brain
/// has no aggregate class — a Knowledge Note is a file — so each rule sits on the type its
/// <c>Enforced at:</c> line names: <see cref="BrainConventions"/>, <see cref="BrainLife"/>,
/// <see cref="BrainNoteLinks"/> and <see cref="BrainCorpusProfile"/>.
/// </summary>
public sealed class BrainRuleProofs
{
    private const string Note = "# Idea\n\n```meta\ntype: note\ntasks: [a1]\n```\n\nBody\n";

    [ProofFact("brain.knowledge-note.note-sits-in-one-area")]
    public void A_note_sits_in_the_area_its_block_names_instead_of_its_folder()
    {
        var named = new Node { Scalars = { ["para"] = "projects" } };
        var bare = new Node();

        BrainCorpusProfile.Instance.ApplyNodeFields(named, "_inbox");
        BrainCorpusProfile.Instance.ApplyNodeFields(bare, "_inbox");

        Assert.Equal(["projects"], named.Added["para"]);
        Assert.Equal(["_inbox"], bare.Added["para"]);
    }

    [ProofFact("brain.knowledge-note.area-is-one-plain-folder-declared-once")]
    public void A_path_a_dot_folder_and_a_second_spelling_are_skipped()
    {
        var declared = BrainConventions.Declared(
            "# Conventions\n\n## Areas\n\n- `projects`\n- `../outside`\n- `.hidden`\n- `a/b`\n- `Projects`\n- `people`\n");

        Assert.Equal(["projects", "people"], declared.Select(area => area.Folder));
    }

    [ProofFact("brain.knowledge-note.declared-areas-keep-their-order")]
    public void A_tables_order_column_puts_the_numbered_rows_first_by_number()
    {
        var declared = BrainConventions.Declared(
            "# Conventions\n\n## Areas\n\n| Area | Folder | Order |\n|---|---|---|\n| Someday | someday | |\n| Projects | projects | 2 |\n| Inbox | _inbox | 1 |\n");

        Assert.Equal(["_inbox", "projects", "someday"], declared.Select(area => area.Folder));
    }

    [ProofFact("brain.knowledge-note.discovered-areas-follow-the-declared-ones")]
    public void An_undeclared_folder_holding_a_note_is_an_area_after_the_declared_ones()
    {
        var declared = BrainConventions.Declared("# Conventions\n\n## Areas\n\n- `projects`\n");

        var areas = BrainConventions.Resolve(declared, [], ["recipes", "projects", "Books"], holdsNote: _ => true);

        Assert.Equal(["projects", "Books", "recipes"], areas.Select(area => area.Folder));
        Assert.Equal([1, 2, 3], areas.Select(area => area.Order));
    }

    [ProofFact("brain.knowledge-note.ignored-folder-is-never-an-area")]
    public void An_ignored_folder_is_no_area_even_when_declared()
    {
        var declared = BrainConventions.Declared("# Conventions\n\n## Areas\n\n- `projects`\n- `_templates`\n");

        var areas = BrainConventions.Resolve(declared, ["_Templates", "attachments"], ["projects", "_templates", "attachments"], holdsNote: _ => true);

        Assert.Equal(["projects"], areas.Select(area => area.Folder));
    }

    [ProofFact("brain.knowledge-note.life-is-its-field-else-its-folder")]
    public void The_life_field_wins_over_the_folder()
    {
        Assert.Equal(BrainLife.Personal, BrainLife.Of("Personal", "work/projects/idea.md"));
        Assert.Equal(BrainLife.Work, BrainLife.Of(field: null, "work/projects/idea.md"));
        Assert.Equal(BrainLife.Personal, BrainLife.Of(" personal ", "Werk/idea.md", [new BrainLensFolder("Werk", BrainLife.Work)]));
    }

    [ProofFact("brain.cross-linking.only-the-two-lists-change")]
    public void An_append_keeps_every_other_line_ending_as_it_was()
    {
        const string text = "# Idea\r\n\n```meta\r\ntasks: [a1]\nstatus: draft\r\n```\nBody\r\n";

        var edit = BrainNoteLinks.Append(text, BrainLinkField.Tasks, "c3");

        Assert.Equal(BrainLinkOutcome.Appended, edit.Outcome);
        Assert.Equal(text.Replace("[a1]", "[a1, c3]", StringComparison.Ordinal), edit.Text);
    }

    [ProofFact("brain.cross-linking.present-value-is-not-added-again")]
    public void A_present_value_leaves_the_text_unchanged()
    {
        var flow = BrainNoteLinks.Append(Note, BrainLinkField.Tasks, "A1");
        var block = BrainNoteLinks.Append(
            "# Idea\n\n```meta\nroadmap:\n  - +sync\n```\n", BrainLinkField.Roadmap, "+sync");

        Assert.Equal(BrainLinkOutcome.AlreadyPresent, flow.Outcome);
        Assert.Equal(Note, flow.Text);
        Assert.Equal(BrainLinkOutcome.AlreadyPresent, block.Outcome);
    }

    [ProofFact("brain.cross-linking.unparsable-block-is-not-written")]
    public void A_block_with_a_line_it_cannot_read_is_refused_with_the_reason()
    {
        var edit = BrainNoteLinks.Append("# Idea\n\n```meta\ntype: note\nnot a field\n```\n", BrainLinkField.Tasks, "c3");

        Assert.Equal(BrainLinkOutcome.Refused, edit.Outcome);
        Assert.Null(edit.Text);
        Assert.Equal("Line 5 of the note's meta block is neither a field nor a list item.", edit.Error);
    }

    /// <summary>A node whose block names the scalars a test sets, recording the attributes added to it.</summary>
    private sealed class Node : IDevbookNodeFields
    {
        public bool IsFile => true;

        public string? Path => "projects/idea.md";

        public string? Root => null;

        public Dictionary<string, string> Scalars { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, IReadOnlyList<string>> Added { get; } = new(StringComparer.Ordinal);

        public bool Has(string field) => Scalars.ContainsKey(field);

        public string? Scalar(string field) => Scalars.GetValueOrDefault(field);

        public IReadOnlyList<string> List(string field) => [];

        public void AddAttribute(string name, IReadOnlyList<string> values) => Added.Add(name, values);
    }
}
