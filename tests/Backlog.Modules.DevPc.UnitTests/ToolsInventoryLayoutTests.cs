namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The tools inventory is the shared <c>DataTable</c> wearing this pane's names,
/// and what this fixture holds is the half of it the library does not: where a row's
/// controls land, and the width below which the row stops being columns and stacks.
/// <para>
/// A container query, for the reason <c>FilterBarLayoutTests</c> gives: the
/// pane is not the window. It can be narrow in a wide window, and a viewport
/// threshold would answer a question about the window while the clipping is
/// happening in the pane.
/// </para>
/// <para>
/// The library's own table scrolls sideways rather than restacking, which is right
/// for a grid of figures and wrong for this pane: the reader is looking down a list
/// for one tool and then acting on it, and an action they have to scroll sideways
/// to find is barely better than one that was clipped. So the restack is written
/// here, over the library's element classes, rather than taken from it.
/// </para>
/// </summary>
public sealed class ToolsInventoryLayoutTests
{
    /// <summary>The width of the pane at which a row stacks.</summary>
    private const string RestackStep = "@container tools-inventory (max-width: 46rem) {";

    [Fact]
    public void The_pane_is_what_the_tools_inventory_measures_itself_against()
    {
        var table = Block(Css(), ".tools-inventory {");

        Assert.Contains("container-type: inline-size;", table, StringComparison.Ordinal);
        Assert.Contains("container-name: tools-inventory;", table, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whatever still outgrows its column — an unbreakable version string, an action
    /// whose label is wider than the track — is reachable rather than deleted. The
    /// library's scroll box is what keeps it so, and it is the one half of the
    /// library's choice this pane does take.
    /// </summary>
    [Fact]
    public void Nothing_that_outgrows_the_inventory_is_clipped_out_of_reach()
    {
        var scroll = Block(Components(), ".data-table__scroll {");

        Assert.Contains("overflow-x: auto;", scroll, StringComparison.Ordinal);

        // The rule that hid the overflow outright is what made the clipping silent.
        Assert.DoesNotContain("overflow: hidden;", scroll, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pane_too_narrow_for_the_columns_stacks_the_row_instead()
    {
        var restack = Block(Css(), RestackStep);

        // Every part of a table that makes a row a row of cells, turned back into
        // blocks.
        Assert.Contains("display: block;", restack, StringComparison.Ordinal);
        Assert.Contains(".tools-inventory .data-table__row", restack, StringComparison.Ordinal);

        // The heading row is the one part of a stack that cannot mean anything: it
        // names columns that are not beside each other there.
        Assert.Contains(".tools-inventory thead", restack, StringComparison.Ordinal);
    }

    /// <summary>
    /// The cells this pane writes hold several lines of text — a name, its host
    /// chips, the list's fields and the catalog's own note — and the library's cells
    /// do not wrap, because a table of paths and branch names is unreadable when
    /// they do. So the pane says so for its own cells rather than leaving the note
    /// to run the row off the side of the table.
    /// </summary>
    [Fact]
    public void The_cells_this_pane_writes_are_allowed_to_wrap()
    {
        Assert.Contains("white-space: nowrap;", Block(Components(), ".data-table__table th,"), StringComparison.Ordinal);
        Assert.Contains("white-space: normal;", Block(Css(), ".tools-inventory .data-table__table td {"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The switch and Remove land in the same two places in every row of the group.
    /// <para>Two reserved tracks are what align them: every cell is its own grid, so
    /// nothing synchronises a content-sized track across rows, and a marketplace row,
    /// which has no switch, would collapse that track and move Remove with it.</para>
    /// </summary>
    [Fact]
    public void The_row_actions_land_in_the_same_places_in_every_row()
    {
        var css = Css();
        var actions = Block(css, ".tools-inventory__actions {");

        Assert.Contains("display: grid;", actions, StringComparison.Ordinal);

        // Reserved, not auto: an auto track is measured per row, and a row with no
        // toggle in it would collapse that track and take the alignment with it.
        Assert.Contains("grid-template-columns: 6rem 4rem;", actions, StringComparison.Ordinal);

        Assert.DoesNotContain("flex-wrap", actions, StringComparison.Ordinal);

        // A column each, stated rather than inherited from the order they arrive
        // in: a marketplace row has no toggle and a read-only host no Remove, and
        // under auto-placement the survivors would slide into the empty track.
        Assert.Contains("grid-column: 1;", Block(css, ".tools-inventory__toggle {"), StringComparison.Ordinal);

        var remove = Block(css, ".tools-inventory__remove {");
        Assert.Contains("grid-column: 2;", remove, StringComparison.Ordinal);
        Assert.Contains("justify-self: end;", remove, StringComparison.Ordinal);
    }

    /// <summary>The clipping was a fact about the pane's width, and a media query
    /// cannot see it. One that fired on the window would restack a wide pane in a
    /// narrow window and leave a narrow pane in a wide one exactly as it was.</summary>
    [Fact]
    public void No_viewport_query_governs_the_tools_inventory()
    {
        var offenders = MediaBlocks(Css())
            .Where(block => block.Contains(".tools-inventory", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A viewport query is still styling the tools inventory, which sizes itself off the pane it is in:\n"
            + string.Join("\n\n", offenders));
    }

    /// <summary>
    /// A folded group is hidden by the attribute the disclosure sets, and the
    /// library's own <c>display: grid</c> on that same element outranks the
    /// browser's rule for <c>hidden</c> — an author declaration beats the user
    /// agent's whatever their specificity. So the block says it itself, beside the
    /// display that would otherwise leave a closed group on screen.
    /// </summary>
    [Fact]
    public void A_folded_group_is_actually_hidden()
    {
        Assert.Contains("display: none;", Block(Components(), ".data-table[hidden] {"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The hand-rolled grid is retired rather than left behind: a stylesheet keeps
    /// working with dead rules in it, and the next reader cannot tell which of the
    /// two tables in the sheet the pane is actually drawing.
    /// </summary>
    [Fact]
    public void The_grid_the_library_replaced_is_gone_from_the_repository()
    {
        var offenders = Directory
            .EnumerateFiles(RepositoryRoot.Directory("src"), "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            // Source only. Build output holds copies of the sheet this walks, so a
            // stale bin/ or obj/ would fail the fixture naming a path no edit fixes.
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment is "bin" or "obj"))
            .Where(file => File.ReadAllText(file).Contains("tools-table", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These files still name the retired tools grid:\n" + string.Join('\n', offenders));
    }

    /// <summary>The row's enable switch keeps the library's smaller track and
    /// takes a press over 44px each way, centred on it.</summary>
    [Fact]
    public void The_row_switch_takes_a_press_over_a_44px_target()
    {
        var hitArea = Block(Css(), ".tools-inventory__switch .toggle__track::before {");

        Assert.Contains("width: 2.75rem;", hitArea, StringComparison.Ordinal);
        Assert.Contains("height: 2.75rem;", hitArea, StringComparison.Ordinal);
        Assert.Contains("position: absolute;", hitArea, StringComparison.Ordinal);
    }

    private static string Css() => File.ReadAllText(
        RepositoryRoot.File("src", "Modules", "DevPc", "Backlog.Modules.DevPc.UI", "wwwroot", "devpc.css")).Replace("\r\n", "\n");

    private static string Components() => File.ReadAllText(
        RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")).Replace("\r\n", "\n");

    /// <summary>Every <c>@media</c> block in the sheet, braces matched so a nested
    /// rule cannot end the block early.</summary>
    private static IEnumerable<string> MediaBlocks(string css)
    {
        for (var at = css.IndexOf("@media", StringComparison.Ordinal); at >= 0;
             at = css.IndexOf("@media", at + 1, StringComparison.Ordinal))
        {
            yield return BlockAt(css, at);
        }
    }

    private static string Block(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{opening} should exist.");

        return BlockAt(css, start);
    }

    private static string BlockAt(string css, int start)
    {
        var depth = 0;

        for (var index = css.IndexOf('{', start); index < css.Length && index >= 0; index++)
        {
            if (css[index] == '{')
            {
                depth++;
            }
            else if (css[index] == '}' && --depth == 0)
            {
                return css[start..(index + 1)];
            }
        }

        return css[start..];
    }
}
