using Backlog.SharedKernel.Devbook;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>Which paths are a decision's history file, and the pairing of a record with it.</summary>
public sealed class DevbookDecisionHistoryTests
{
    [Theory]
    [InlineData(".devbook/arc42/adr/0088-tasks.md", ".devbook/arc42/adr/history/0088-tasks.md")]
    [InlineData(".arc42/adr/0088-tasks.md", ".arc42/adr/history/0088-tasks.md")]
    [InlineData(".devbook/arc42/adr/guidelines/0001-build.md", ".devbook/arc42/adr/history/guidelines/0001-build.md")]
    [InlineData(@".devbook\arc42\adr\guidelines\0001-build.md", @".devbook\arc42\adr\history\guidelines\0001-build.md")]
    public void A_record_and_its_history_file_name_each_other(string record, string history)
    {
        Assert.Equal(history, DevbookDecisionHistory.HistoryPathOf(record));
        Assert.Equal(record, DevbookDecisionHistory.RecordPathOf(history));
    }

    [Theory]
    [InlineData(".devbook/arc42/adr/history/0088-tasks.md")]
    [InlineData(".arc42/adr/history/guidelines/0001-build.md")]
    [InlineData(@".arc42\adr\history\0088-tasks.md")]
    public void A_markdown_file_under_adr_history_is_a_history_file_and_no_decision_record(string path)
    {
        Assert.True(DevbookDecisionHistory.IsHistoryPath(path));
        Assert.False(DevbookDocument.IsArchitectureDecisionPath(path));
        Assert.Null(DevbookDecisionHistory.HistoryPathOf(path));
    }

    [Theory]
    [InlineData(".devbook/arc42/adr/0088-tasks.md", true)]
    [InlineData(".arc42/adr/guidelines/0001-build.md", true)]
    [InlineData(".arc42/adr/guidelines/history/0001-build.md", true)]
    [InlineData(".devbook/arc42/adr/history/README.md", false)]
    [InlineData(".devbook/architecture/adr/README.md", false)]
    [InlineData(".devbook/arc42/tdr/history/0001-debt.md", false)]
    [InlineData(".devbook/arc42/tdr/0001-debt.md", false)]
    [InlineData(".devbook/arc42/history/0001-x.md", false)]
    [InlineData("docs/arch/adr/history/0001-x.md", false)]
    public void Any_other_path_is_no_history_file(string path, bool isRecord)
    {
        Assert.False(DevbookDecisionHistory.IsHistoryPath(path));
        Assert.Null(DevbookDecisionHistory.RecordPathOf(path));
        Assert.Equal(isRecord, DevbookDocument.IsArchitectureDecisionPath(path));
    }

    [Theory]
    [InlineData(".devbook/architecture/adr/README.md")]
    [InlineData(".devbook/arc42/tdr/0001-debt.md")]
    [InlineData(".devbook/arc42/adr/diagram.png")]
    public void A_file_that_is_no_decision_record_has_no_history_file(string path) =>
        Assert.Null(DevbookDecisionHistory.HistoryPathOf(path));
}
