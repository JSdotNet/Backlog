namespace Backlog.ArchitectureTests;

/// <summary>
/// <c>AddTaskSyncClient</c> (see <c>SyncClientRegistration</c> in
/// <c>Backlog.Modules.Sync.Adapters</c>) registers <c>TaskFeedMerge</c> and
/// <c>TaskSyncSession</c>, and both of those need Work's <c>ITaskReplication</c>
/// (<c>AddWorkSync</c>, local ADR 0074 §2) over an <c>ITaskRepository</c> — which also carries
/// Work's goals, impediments, roadmap and settings documents and answers the roadmap's
/// catch-up over the loop (local ADR 0078); the captures,
/// notes and attachment requests on the same feed go to the Inbox's and Events' halves
/// (<c>AddInboxSync</c>, <c>AddEventsSync</c>, local ADR 0078) — a host
/// that calls it without registering one builds cleanly and only dies later, inside
/// <c>IServiceProvider</c> validation, the moment something asks for the session
/// rather than at the call itself.
///
/// <para>
/// That already happened once: the missing registration shipped past a 5075-test
/// suite and was only caught by starting the app. The two web harnesses are now
/// covered for real — <c>Backlog.HostComposition.UnitTests</c> starts each one and
/// would fail the same way a user's launch would. It cannot do that for
/// <c>src/App/Backlog.Desktop/MauiProgram.cs</c> or
/// <c>src/App/Backlog.Mobile/MauiProgram.cs</c>: a MAUI head cannot be composed in a
/// test process at all.
/// </para>
///
/// <para>
/// This rule is a text scan over source rather than a real host start, which is the
/// only guard available for those two heads. It is deliberately narrow: it checks
/// that a composition root naming <c>AddTaskSyncClient</c> also names
/// <c>ITaskRepository</c> and calls <c>AddWorkSync</c>, <c>AddInboxSync</c> and <c>AddEventsSync</c>
/// somewhere in the same file, not that the registration it
/// builds is reachable, well-formed, or ever resolved. The Inbox's and Events' halves are
/// optional to the merge, so a head without them builds and starts; it then leaves every
/// capture, note and attachment request on the replica without a word, which only this scan
/// sees.
/// </para>
/// </summary>
public class TaskSyncClientRegistrationTests
{
    private static readonly string[] Roots = ["src/App", "src/Harness"];

    /// <summary>The owners' halves of the task feed (local ADR 0074 §2, local ADR 0078), each by
    /// its open paren, so a comment naming one is not read as the call.</summary>
    private static readonly string[] OwnerHalves = ["AddWorkSync(", "AddInboxSync(", "AddEventsSync("];

    [Fact]
    public void Every_composition_root_that_adds_task_sync_also_registers_a_task_repository_and_every_owner_half()
    {
        var files = CompositionRoots().ToList();

        Assert.NotEmpty(files);

        var offenders = files
            // The open paren, not a bare "AddTaskSyncClient": every head that skips the
            // call explains why in a comment naming the method, and a bare substring
            // match would read that explanation as the call it is explaining the
            // absence of.
            .Where(file => file.Text.Contains("AddTaskSyncClient(", StringComparison.Ordinal))
            // The same reasoning for the interface: the angle brackets rather than a
            // bare "ITaskRepository", because the comment on the other side names the
            // interface too.
            .Where(file => !file.Text.Contains("<ITaskRepository>", StringComparison.Ordinal)
                || OwnerHalves.Any(half => !file.Text.Contains(half, StringComparison.Ordinal)))
            .Select(file => file.RelativePath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These composition roots call AddTaskSyncClient without registering an ITaskRepository and "
            + "every owner's half of the feed (" + string.Join(", ", OwnerHalves) + "), so "
            + "the host builds and only dies inside provider validation the moment something asks for "
            + "TaskFeedMerge or TaskSyncSession, or leaves the Inbox's and Events' documents on the "
            + "replica unread. Register them beside the call, or drop "
            + "the call if this head has none to give it:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// <c>AddTaskSyncClient</c> also registers <c>TaskSyncWorker</c>, which is the
    /// background loop that makes replication happen without anybody opening
    /// Settings. It is a singleton with a timer inside it rather than an
    /// <c>IHostedService</c> — there is no hosted service anywhere in this
    /// repository, because the MAUI head has no generic host to start one — so
    /// nothing starts it except the first resolve.
    ///
    /// <para>
    /// That makes the failure completely silent: a head that registers the worker
    /// and never asks for it builds, starts, opens every screen and syncs only
    /// while somebody stands on the Devices panel pressing the button. No test
    /// that composes a service collection can see it, because the registration is
    /// there and correct; what is missing is the ask.
    /// </para>
    ///
    /// <para>
    /// Same shape and same limits as the rule above: a text scan, deliberately
    /// narrow, checking that the file which opts in also names the resolve
    /// somewhere. It cannot tell whether the line runs.
    /// </para>
    /// </summary>
    [Fact]
    public void Every_composition_root_that_adds_task_sync_also_resolves_the_worker()
    {
        var files = CompositionRoots().ToList();

        Assert.NotEmpty(files);

        var offenders = files
            .Where(file => file.Text.Contains("AddTaskSyncClient(", StringComparison.Ordinal))
            .Where(file => !file.Text.Contains("GetRequiredService<TaskSyncWorker>()", StringComparison.Ordinal))
            .Select(file => file.RelativePath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These composition roots add task replication and never resolve TaskSyncWorker, so the "
            + "background loop is registered and never constructed - the head syncs only while somebody "
            + "has the Devices settings panel open. Ask for it once after Build():\n"
            + string.Join('\n', offenders));
    }

    /// <summary>Every <c>MauiProgram.cs</c> or <c>Program.cs</c> under the app heads
    /// and the harnesses — the files that assemble a service collection for a
    /// runnable host, as opposed to a library or a module.</summary>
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
