using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

using Backlog.Infrastructure.Sqlite;

namespace Backlog.Sync.Api.UnitTests;

/// <summary>
/// That a disposed pair has let go of the databases it wrote. Fails only on Windows, where
/// a pooled connection still open keeps the folder from being deleted.
/// </summary>
public sealed class PairedDesktopsTests
{
    [Fact]
    public async Task A_disposed_pair_leaves_no_folder_behind()
    {
        string folder;
        using (var desktops = new PairedDesktops())
        {
            folder = desktops.Folder;
            var (a, b) = await desktops.PairAsync();
            foreach (var desktop in new[] { a, b })
            {
                await desktop.Goals(goals => goals.CreateAsync(
                    new GoalFields("Customers get paid faster", "Invoices settle in a day", new DateOnly(2026, 10, 31)),
                    TestContext.Current.CancellationToken));
            }

            Assert.Equal(2, Directory.GetFiles(folder, SqliteDatabaseFile.FileName, SearchOption.AllDirectories).Length);
        }

        Assert.False(Directory.Exists(folder), $"{folder} is still there after the pair was disposed.");
    }
}
