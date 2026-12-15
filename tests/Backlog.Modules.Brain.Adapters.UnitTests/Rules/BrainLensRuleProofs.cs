using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Brain.Adapters.UnitTests.Rules;

/// <summary>
/// The proving tests for the Brain invariants about lens and area folders
/// (<c>.devbook/domain/brain/domain.invariants.md</c>, local ADR 0079): each runs with its rule
/// on and again knocked out, and passes only when the knockout turns it red.
/// </summary>
public sealed class BrainLensRuleProofs
{
    [ProofFact("brain.knowledge-note.lens-folder-gives-its-notes-its-life")]
    public void A_lens_folder_by_any_name_gives_its_notes_its_life()
    {
        IReadOnlyList<BrainLensFolder> lens = [new BrainLensFolder("Werk", BrainLife.Work), new BrainLensFolder("Thuis", BrainLife.Personal)];

        Assert.Equal(BrainLife.Work, BrainLife.Of(field: null, "werk/projects/launch.md", lens));
        Assert.Equal(BrainLife.Personal, BrainLife.Of(field: null, "Thuis/idea.md", lens));
    }

    [ProofFact("brain.knowledge-note.one-area-folder-is-one-tab")]
    public void A_declared_area_takes_its_underscored_folder_rather_than_becoming_a_second_tab()
    {
        var areas = BrainConventions.Resolve([], [], ["_archive", "people"], _ => true);

        var archive = Assert.Single(areas, area => BrainConventions.SameArea(area.Folder, "archive"));
        Assert.Equal("_archive", archive.Folder);
        Assert.Equal("Archive", archive.Name);
    }
}
