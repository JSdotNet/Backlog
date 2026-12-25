using Backlog.Modules.Devbook.Chapters;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>A decision's rows as its history file holds them: one table, with no
/// <c>## History</c> heading over it.</summary>
public sealed class DevbookHistoryRowsTests
{
    [Fact]
    public void A_history_files_table_is_read_without_a_heading_newest_first()
    {
        var rows = DevbookHistoryRows.OfFile(
            """
            # ADR 0001: Desktop History

            ```meta
            related: [.devbook/arc42/adr/0001-desktop.md]
            ```

            | Date | Change | Why |
            | --- | --- | --- |
            | 2026-08-05 | MAUI replaces `WinUI 3`. | Aspire must start it. |
            | 2026-08-03 | Plain WinUI 3. | The first strategy preferred it. |
            """);

        Assert.Equal(
            [
                new DevbookHistoryRow("2026-08-05", "MAUI replaces `WinUI 3`.", "Aspire must start it."),
                new DevbookHistoryRow("2026-08-03", "Plain WinUI 3.", "The first strategy preferred it.")
            ],
            rows);
    }

    [Fact]
    public void An_escaped_pipe_stays_inside_its_cell() =>
        Assert.Equal(
            "`a | b` replaces c.",
            Assert.Single(DevbookHistoryRows.OfFile("# A History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-01-01 | `a \\| b` replaces c. | Because. |\n")).Change);

    [Theory]
    [InlineData("")]
    [InlineData("# A History\n\nNothing yet.\n")]
    [InlineData("# A History\n\n| When | What |\n| --- | --- |\n| 2026 | x |\n")]
    public void A_file_with_no_table_or_another_header_has_no_rows(string markdown) =>
        Assert.Empty(DevbookHistoryRows.OfFile(markdown));
}
