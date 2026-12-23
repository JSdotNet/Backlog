using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Repositories owns pull-request state, and every other reader reaches it
/// through the module's contract (local ADR 0102). These facts read the source of the
/// readers that used to reach the GitHub adapter on their own, so a pull-request read
/// that goes around the contract — and so around its one cache — fails here rather
/// than in a count of GitHub calls nobody looks at.
/// </summary>
public sealed class PullRequestStateBoundaryTests
{
    /// <summary>
    /// Every pull-request member of <c>GitHubIntegration</c>: the open, pinned and merged
    /// lists, the read by number, the merge, auto-merge on
    /// and off, update branch, ready for review and re-run. A module screen reads and
    /// acts on a pull request through its own module's port, which an adapter answers
    /// out of Repositories' contract, never through these (local ADR 0102 §11).
    /// </summary>
    private static readonly string[] PullRequestMembers =
    [
        "ListOpenPullRequestsAsync",
        "ListPinnedPullRequestsAsync",
        "ListMergedPullRequestsAsync",
        "ReadPullRequestAsync",
        "MergePullRequestAsync",
        "EnableAutoMergeAsync",
        "DisableAutoMergeAsync",
        "UpdateBranchAsync",
        "MarkReadyForReviewAsync",
        "RerunFailedChecksAsync"
    ];

    /// <summary>
    /// Every pull-request member of the adapter's public <c>IGitHubClient</c> whose name the
    /// list above does not already hold: the REST read by number, the read by
    /// number the pinned list sends, the rules a branch requires, and the re-run of a
    /// failed job. ADR 0102 V1 forbids "a pull-request member of
    /// <c>Backlog.Infrastructure.GitHub</c>", not only of <c>GitHubIntegration</c>.
    /// </summary>
    private static readonly string[] ClientPullRequestMembers =
    [
        "GetPullRequestAsync",
        "ListPullRequestsAsync",
        "ReadRequiredApprovalsAsync",
        "RerunFailedJobsAsync"
    ];

    /// <summary>
    /// Work's goal pull-request reader asks the contract, not the GitHub adapter (local
    /// ADR 0102 §11, V6): no adapter in <c>Backlog.Modules.Work/Goals/FileSystem</c> that
    /// answers goal pull requests names <c>GitHubIntegration</c> or the GitHub adapter's
    /// namespace.
    /// </summary>
    [Fact]
    public void Progress_reads_pull_requests_through_the_contract()
    {
        var readers = System.IO.Directory
            .EnumerateFiles(RepositoryRoot.Directory("src", "Modules", "Work", "Backlog.Modules.Work", "Goals", "FileSystem"), "*GoalPullRequests*.cs")
            .ToList();

        Assert.NotEmpty(readers);
        Assert.All(readers, reader =>
        {
            var source = File.ReadAllText(reader);
            Assert.DoesNotContain("GitHubIntegration", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Backlog.Infrastructure.GitHub", source, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// No module screen calls a pull-request member of the GitHub adapter (local ADR 0102
    /// §4, V1): every <c>.cs</c> and <c>.razor</c> file of every <c>src/Modules/*/*.UI</c>
    /// project is read for a call to one of <see cref="PullRequestMembers"/> or
    /// <see cref="ClientPullRequestMembers"/>, or a method group naming one. The task
    /// list reads and merges its pull requests through Tasks' own
    /// <c>ILinkedPullRequestStates</c>, so its one cache is the contract's. Repositories'
    /// own pane calls <c>IPullRequests</c>, two of whose members share the adapter's names,
    /// so <see cref="IsRepositoriesOwnPane"/> leaves it to
    /// <see cref="Repositories_own_pane_names_nothing_of_the_GitHub_adapter"/>.
    /// </summary>
    [Fact]
    public void No_module_screen_calls_a_pull_request_member_of_the_GitHub_adapter()
    {
        var screens = Repository.ProjectsUnder("src", "Modules")
            .Where(Repository.IsUserInterface)
            .SelectMany(project => Repository.SourceFilesUnder(project.Directory!, ".cs", ".razor"))
            .Where(screen => !IsRepositoriesOwnPane(screen))
            .ToList();

        Assert.NotEmpty(screens);

        var call = PullRequestMemberCall();
        var offenders = screens
            .SelectMany(screen => File.ReadAllLines(screen.FullName)
                .Select((line, index) => (Line: line, Number: index + 1))
                .Where(line => call.IsMatch(line.Line))
                .Select(line => $"{Repository.RelativePath(screen)}:{line.Number}: {line.Line.Trim()}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A module screen calls a pull-request member of the GitHub adapter. Read and act through the module's own port, "
            + "answered out of Repositories' contract (local ADR 0102 §11):\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// Repositories' pull requests pane reads and acts through <c>IPullRequests</c> alone: no
    /// file of its folder names the GitHub adapter's integration, its client, or the settings
    /// state that hands the integration out, so a call there can only be the contract's
    /// (local ADR 0102 §11).
    /// </summary>
    [Fact]
    public void Repositories_own_pane_names_nothing_of_the_GitHub_adapter()
    {
        var pane = Repository.ProjectsUnder("src", "Modules")
            .Where(Repository.IsUserInterface)
            .SelectMany(project => Repository.SourceFilesUnder(project.Directory!, ".cs", ".razor"))
            .Where(IsRepositoriesOwnPane)
            .ToList();

        Assert.Contains(pane, file => file.Name == "PullRequestsPane.razor");
        Assert.All(pane, file => Assert.DoesNotMatch(
            new Regex(@"\b(GitHubIntegration|IGitHubClient|GitHubSettingsState|Backlog\.Infrastructure\.GitHub)\b", RegexOptions.None, TimeSpan.FromSeconds(1)),
            File.ReadAllText(file.FullName)));
    }

    /// <summary>A file of the folder Repositories' pull requests pane lives in.</summary>
    private static bool IsRepositoriesOwnPane(FileInfo screen) =>
        Repository.RelativePath(screen).StartsWith(
            "src/Modules/Repositories/Backlog.Modules.Repositories.UI/PullRequests/", StringComparison.Ordinal);

    /// <summary>
    /// The guard on the rule above: each member it looks for is still a public member of
    /// <c>GitHubIntegration</c>, so renaming one cannot hollow the rule out while it keeps
    /// passing.
    /// </summary>
    [Fact]
    public void Every_pull_request_member_the_screen_rule_looks_for_is_still_on_the_GitHub_adapter()
    {
        var adapter = File.ReadAllText(RepositoryRoot.File("src", "Infrastructure", "Backlog.Infrastructure.GitHub", "GitHubIntegration.cs"));

        Assert.All(PullRequestMembers, member =>
            Assert.Matches(new Regex($@"\bpublic\s+(async\s+)?Task\b[^\n(]*\s{member}\(", RegexOptions.None, TimeSpan.FromSeconds(1)), adapter));
    }

    /// <summary>
    /// The same guard for the client: each client member the rule looks for is still a
    /// member of <c>IGitHubClient</c> in <c>GitHubClient.cs</c>.
    /// </summary>
    [Fact]
    public void Every_client_member_the_screen_rule_looks_for_is_still_on_the_GitHub_client()
    {
        var source = File.ReadAllText(RepositoryRoot.File("src", "Infrastructure", "Backlog.Infrastructure.GitHub", "GitHubClient.cs"));
        var start = source.IndexOf("public interface IGitHubClient", StringComparison.Ordinal);
        Assert.True(start >= 0, "GitHubClient.cs no longer declares IGitHubClient.");
        var client = source[start..];

        Assert.All(ClientPullRequestMembers, member =>
            Assert.Matches(new Regex($@"\n\s+Task\b[^\n(]*\s{member}\(", RegexOptions.None, TimeSpan.FromSeconds(1)), client));
    }

    /// <summary>
    /// The shapes the screen rule must see: a call, and a method group handed on without
    /// one — on the adapter or on its client — whatever the receiver is called; and the
    /// ones it must let through: the module's own port, and a longer name that only
    /// starts like a member.
    /// </summary>
    [Theory]
    [InlineData("ActOnPullRequestAsync(row, pr, _gitHub.MergePullRequestAsync, \"Couldn't merge.\");", true)]
    [InlineData("Func<GitHubPullRequestStatus, Task> merge = gitHub.EnableAutoMergeAsync;", true)]
    [InlineData("return await _gitHub.ReadPullRequestAsync(pr.Repository, pr.Number);", true)]
    [InlineData("var pinned = await client.ListPullRequestsAsync(repository, numbers);", true)]
    [InlineData("acts.Add(client.RerunFailedJobsAsync);", true)]
    [InlineData("<button @onclick=\"() => GitHub.UpdateBranchAsync(pull)\">", true)]
    [InlineData("await _pullRequestStates.MergeNowAsync(key);", false)]
    [InlineData("var x = helper.ReadPullRequestAsyncs;", false)]
    public void The_screen_rule_sees_a_call_and_a_method_group(string line, bool flagged)
    {
        Assert.Equal(flagged, PullRequestMemberCall().IsMatch(line));
    }

    /// <summary>
    /// The shell asks Tasks which task a session or a pull request belongs to, through
    /// Tasks' own <c>ITaskLookup</c> (local ADR 0102 §11, V8): the bodies of
    /// <c>SessionTaskFor</c> and <c>PullRequestTaskFor</c> in <c>ShellTaskReferences.cs</c>
    /// — where they moved out of <c>Home</c> when the lists became surfaces a window of
    /// their own can show (local ADR 0098) — read no task rows. The rule covers those two
    /// reverse lookups only, from a session and from a pull request to its task. The
    /// class's other read of the rows opens a task by its id, which is the shell hosting
    /// the Tasks pane, not another screen asking Tasks.
    /// </summary>
    [Theory]
    [InlineData("SessionTaskFor", "TaskForSession")]
    [InlineData("PullRequestTaskFor", "TaskForPullRequest")]
    public void The_shell_asks_Tasks_for_a_session_or_pull_requests_task(string method, string lookupMember)
    {
        var references = File.ReadAllText(RepositoryRoot.File("src", "App", "Backlog.Desktop.UI", "Shell", "ShellTaskReferences.cs"));

        var body = MethodBody(references, method);

        Assert.DoesNotContain("Rows", body, StringComparison.Ordinal);
        Assert.DoesNotContain("TasksDesktopState", body, StringComparison.Ordinal);
        // Asked of the port, not of a matcher the shell builds over the rows elsewhere.
        Assert.Contains($".{lookupMember}(", body, StringComparison.Ordinal);
        Assert.Contains("ITaskLookup", references, StringComparison.Ordinal);
    }

    /// <summary>
    /// The side panel's reader lists the pull requests tasks link through Tasks'
    /// <c>ITaskLookup</c>, not by walking the window's task rows (local ADR 0102, V8):
    /// <c>WorkInProgressReader.cs</c> names neither the Tasks state nor its rows.
    /// </summary>
    [Fact]
    public void The_side_panels_reader_lists_the_linked_pull_requests_through_Tasks()
    {
        var reader = File.ReadAllText(RepositoryRoot.File("src", "App", "Backlog.Desktop.UI", "ShellGoals", "WorkInProgressReader.cs"));

        Assert.DoesNotContain("TasksDesktopState", reader, StringComparison.Ordinal);
        Assert.DoesNotContain("EntryRow", reader, StringComparison.Ordinal);
        Assert.Contains("ITaskLookup", reader, StringComparison.Ordinal);
    }

    /// <summary>The body of the one method <paramref name="name"/> declares in
    /// <paramref name="source"/>: from its signature to the end of its block, or of its
    /// expression body.</summary>
    private static string MethodBody(string source, string name)
    {
        var declarations = Regex.Matches(source, $@"\n\s*(private|public|internal|protected)\b[^\n;=]*\s{name}\(", RegexOptions.None, TimeSpan.FromSeconds(1));
        var declaration = Assert.Single(declarations);

        // Past the parameter list.
        var at = declaration.Index + declaration.Length;
        for (var depth = 1; depth > 0; at++)
        {
            depth += source[at] switch { '(' => 1, ')' => -1, _ => 0 };
        }

        var start = at;
        while (char.IsWhiteSpace(source[at])) at++;

        if (source[at] == '{')
        {
            for (var depth = 0; ; at++)
            {
                depth += source[at] switch { '{' => 1, '}' => -1, _ => 0 };
                if (depth == 0) return source[start..(at + 1)];
            }
        }

        Assert.True(source.AsSpan(at).StartsWith("=>"), $"{name} has neither a block nor an expression body.");
        for (var depth = 0; ; at++)
        {
            depth += source[at] switch { '(' or '{' or '[' => 1, ')' or '}' or ']' => -1, _ => 0 };
            if (depth == 0 && source[at] == ';') return source[start..(at + 1)];
        }
    }

    private static Regex PullRequestMemberCall() =>
        new($@"\.({string.Join('|', PullRequestMembers.Concat(ClientPullRequestMembers))})\b", RegexOptions.None, TimeSpan.FromSeconds(1));
}
