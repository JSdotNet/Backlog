using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// A task row off the screen costs no layout and no paint. Asserted against the
/// stylesheet because bUnit brings no layout engine.
/// </summary>
public class TaskRowContainmentStylesheetTests
{
    /// <summary>The placeholder is what keeps the scrollbar honest: without it a row
    /// not drawn yet is only its padding tall.</summary>
    [Fact]
    public void A_row_off_the_screen_is_skipped_and_keeps_its_height()
    {
        var rule = Rule(@"^\.task-item \{");

        Assert.Equal("auto", Declaration(rule, "content-visibility"));
        Assert.Equal("auto 2.75rem", Declaration(rule, "contain-intrinsic-block-size"));
    }

    /// <summary>The list of Brain notes opens below its row, and a contained row would
    /// clip it.</summary>
    [Fact]
    public void A_row_with_its_brain_notes_open_does_not_clip_them()
    {
        var rule = Rule(@"^\.task-item:has\(\.brain-notes-badge__list\) \{");

        Assert.Equal("visible", Declaration(rule, "content-visibility"));
    }

    private static string? Declaration(string rule, string property)
    {
        var match = Regex.Match(rule, $@"(?:^|[{{;/])\s*{Regex.Escape(property)}\s*:\s*(?<value>[^;}}]+)");

        return match.Success ? match.Groups["value"].Value.Trim() : null;
    }

    private static string Rule(string pattern)
    {
        var css = File.ReadAllText(Path.Combine(
            Repository.Root.FullName, "src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")).ReplaceLineEndings("\n");
        var opening = Regex.Match(css, pattern, RegexOptions.Multiline);

        Assert.True(opening.Success, $"components.css has no rule matching {pattern}.");

        return css[opening.Index..(css.IndexOf('}', opening.Index) + 1)];
    }
}
