namespace Backlog.ArchitectureTests;

/// <summary>
/// <c>AddNotificationSyncClient</c> (see <c>SyncClientRegistration</c> in
/// <c>Backlog.Modules.Sync.Adapters</c>) registers <c>NotificationSyncSession</c>, which needs
/// Sync's <c>INotificationReplication</c> — answered by the Notifications context's
/// <c>AddNotificationsSync</c> (local ADR 0085 §11) together with the pairing notices and the image
/// files. A head that calls the first without the second builds cleanly and dies inside provider
/// validation the moment the exchange is asked for; with no pairing notices it also asks nothing
/// about a redeemed pairing code. The MAUI heads cannot be composed in a test process, so this is
/// a text scan, as narrow as <see cref="TaskSyncClientRegistrationTests"/>.
/// </summary>
public class NotificationSyncClientRegistrationTests
{
    private static readonly string[] Roots = ["src/App", "src/Harness"];

    [Fact]
    public void Every_composition_root_that_adds_notification_sync_also_registers_the_notifications_half()
    {
        var files = CompositionRoots().ToList();

        Assert.NotEmpty(files);

        var offenders = files
            // The open paren, so a comment naming a method is not read as the call.
            .Where(file => file.Text.Contains("AddNotificationSyncClient(", StringComparison.Ordinal))
            .Where(file => !file.Text.Contains("AddNotificationsSync(", StringComparison.Ordinal))
            .Select(file => file.RelativePath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These composition roots add notification replication without the Notifications half of it, so "
            + "the exchange is registered and unconstructable and no pairing question is ever asked. Call "
            + "AddNotificationsSync beside AddNotificationSyncClient:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>Every <c>MauiProgram.cs</c> or <c>Program.cs</c> under the app heads and the
    /// harnesses, with the shared composition it calls read in.</summary>
    private static IEnumerable<(string RelativePath, string Text)> CompositionRoots()
    {
        foreach (var root in Roots)
        {
            var folder = new DirectoryInfo(Path.Combine([Repository.Root.FullName, .. root.Split('/')]));
            if (!folder.Exists) continue;

            foreach (var file in folder.EnumerateFiles("*.cs", SearchOption.AllDirectories))
            {
                if (file.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                    || file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                    continue;

                if (file.Name is not ("MauiProgram.cs" or "Program.cs")) continue;

                yield return (
                    Path.GetRelativePath(Repository.Root.FullName, file.FullName).Replace('\\', '/'),
                    Repository.ComposedText(File.ReadAllText(file.FullName)));
            }
        }
    }
}
