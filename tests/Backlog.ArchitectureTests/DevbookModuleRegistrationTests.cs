using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The Devbook module's registration, its path helper and its file IO, each pinned
/// where it lives.
///
/// <para>
/// <c>AddDevbookModule</c> in the Devbook UI project is the one copy of the Devbook
/// registrations, because a copy per head drifts. It is called from
/// <c>AddDesktopComposition</c> with what each head does differently
/// as parameters. Whether every service still resolves in each head is
/// <c>Backlog.HostComposition.UnitTests</c>' to prove; this is the text rule that keeps
/// the heads from growing a copy again, the same shape and the same limits as
/// <see cref="DesktopCompositionTests"/>.
/// </para>
/// </summary>
public sealed partial class DevbookModuleRegistrationTests
{
    private const string DevbookUi = "src/Modules/Devbook/Backlog.Modules.Devbook.UI";
    private const string DevbookModule = "src/Modules/Devbook/Backlog.Modules.Devbook";

    private static readonly string[] Heads =
    [
        "src/App/Backlog.Desktop/MauiProgram.cs",
        "src/Harness/Backlog.Desktop.WebHarness/Program.cs"
    ];

    /// <summary>Every service type the heads' inline Devbook blocks registered before
    /// <c>AddDevbookModule</c>, the ports and the classes alike.</summary>
    public static TheoryData<string> DevbookServices() =>
    [
        "IDevbookSnapshotCache",
        "DevbookSnapshotCache",
        "DevbookDatabaseRefresher",
        "IDevbookFolderSource",
        "DevbookFolderSource",
        "DesignDevbookProvider",
        "AiDevbookProvider",
        "TechnologyDevbookService",
        "DevbookAtlasService",
        "IDevbookGraphDocuments",
        "DevbookGraphDocuments",
        "IDevbookSearch",
        "InstructionSourceDiscovery",
        "DevbookMenu",
        "DevbookCopilotCli",
        "DevbookScope",
        "DevbookUpdateService",
        "DevbookSourceSelection",
        "DevbookBranchReview",
        "DevbookBranchComparisons",
        "DevbookBranchOverview",
        "DevbookFolderOpenService",
        "IDevbookFolderFinder",
        "DevbookFolderFinder",
        "Arc42DevbookStore",
        "C4DevbookStore",
        "DevbookChapterWriter",
        "DomainDevbookStore",
        "IDevbookAnnotationStore",
        "DevbookAnnotationStore",
        "IDevbookSubjectStateStore",
        "DevbookSubjectStateStore",
        "IDevbookSyncDirectionStore",
        "IDevbookImportLedger",
        "DevbookImportLedger",
        "DevbookImportWorker"
    ];

    [Fact]
    public void AddDevbookModule_is_defined_once_in_the_devbook_ui_extensions_folder()
    {
        var definitions = SourceFiles("src", "*.cs")
            .Where(file => ModuleDefinition().IsMatch(file.Text))
            .ToList();

        var definition = Assert.Single(definitions);

        Assert.Equal($"{DevbookUi}/Extensions/DevbookModuleRegistration.cs", definition.RelativePath);

        // The two things the heads do differently arrive as parameters rather than
        // as a branch inside: which Copilot launcher this host may start, and how
        // long one reader's domain store lives.
        var signature = ModuleDefinition().Match(definition.Text).Value;
        Assert.Contains("ICopilotCliLauncher", signature, StringComparison.Ordinal);
        Assert.Contains("ServiceLifetime", signature, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(DevbookServices))]
    public void No_desktop_head_registers_a_devbook_service_of_its_own(string service)
    {
        var registration = new Regex(
            @"\.(Add|AddSingleton|AddScoped|AddTransient|TryAdd\w*)\b[^;]*\b" + Regex.Escape(service) + @"\b");

        var offenders = Heads
            .Where(head => registration.IsMatch(File.ReadAllText(Path.Combine([Repository.Root.FullName, .. head.Split('/')]))))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"{service} is registered by AddDevbookModule through AddDesktopComposition. A head that "
            + "registers it as well is the line-by-line copy issue #738 removed:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// The panels used to carry a private <c>PathMatches</c> and <c>NormalizePath</c>
    /// each, five copies of which one had diverged. One helper now, in the module's
    /// published surface beside <c>DevbookLayout</c>.
    /// </summary>
    [Fact]
    public void The_devbook_panels_share_one_path_helper()
    {
        var copies = SourceFiles(DevbookUi, "*.razor")
            .Concat(SourceFiles(DevbookUi, "*.cs"))
            .Where(file => PrivatePathHelper().IsMatch(file.Text))
            .Select(file => file.RelativePath)
            .ToList();

        Assert.True(
            copies.Count == 0,
            "A Devbook panel has a path helper of its own again; use DevbookPath instead:\n" + string.Join('\n', copies));

        var helper = Path.Combine(
            Repository.Root.FullName, "src", "Modules", "Devbook", "Backlog.Modules.Devbook.Contracts", "DevbookPath.cs");

        Assert.True(File.Exists(helper), $"{helper} is not where the shared path helper lives.");
        Assert.Matches(@"public\s+static\s+class\s+DevbookPath\b", File.ReadAllText(helper));
    }

    /// <summary>
    /// Where each Devbook piece outside the UI project lives (local ADR 0085 §10).
    /// The chapter format is Devbook's language, so its parser,
    /// heading helpers, chapter reference, sync reading and write guard sit in the
    /// module's <c>Chapters/</c>, with the remark alert rules in <c>Remarks/</c>. What reads
    /// or writes a technology sits in the adapters, in a folder named for it: the
    /// database and its builder in <c>Sqlite/</c>, the code index in <c>Roslyn/</c>,
    /// and the chapter readers and writers, the document provider, the instruction
    /// readers, fingerprints, scenarios and the parse cache in <c>FileSystem/</c>. The
    /// decorator that carries the remark rules to Notifications is a cross-context join, in
    /// the adapters' <c>Remarks/</c>.
    /// <para>
    /// That the screen project does no <em>new</em> file IO is
    /// <see cref="ModuleUiIoTests.AllowedUiIo"/>'s to hold, for every module's UI
    /// project (issue #741).
    /// </para>
    /// </summary>
    [Theory]
    [InlineData(DevbookModule, "Chapters/DevbookMarkdown.cs")]
    [InlineData(DevbookModule, "Chapters/DevbookChapterRef.cs")]
    [InlineData(DevbookModule, "Chapters/DevbookHeadingDocument.cs")]
    [InlineData(DevbookModule, "Chapters/DevbookChapterHeadings.cs")]
    [InlineData(DevbookModule, "Chapters/DevbookMarkdownBlocks.cs")]
    [InlineData(DevbookModule, "Chapters/DevbookSyncReading.cs")]
    [InlineData(DevbookModule, "Chapters/DevbookSyncMarkdownImport.cs")]
    [InlineData(DevbookModule, "Chapters/DevbookWriteGuard.cs")]
    [InlineData(DevbookModule, "Remarks/RemarkAlertRules.cs")]
    [InlineData(DevbookModule, "Remarks/RemarkNotificationStore.cs")]
    [InlineData(DevbookModule, "Remarks/RemarkSubjectProbe.cs")]
    [InlineData(DevbookModule, "Storage/DevbookDatabaseBuilder.cs")]
    [InlineData(DevbookModule, "Storage/DevbookDatabaseRefresher.cs")]
    [InlineData(DevbookModule, "Storage/DevbookIndexReader.cs")]
    [InlineData(DevbookModule, "Roslyn/CSharpCodeReader.cs")]
    [InlineData(DevbookModule, "FileSystem/DevbookFileCache.cs")]
    [InlineData(DevbookModule, "FileSystem/DevbookFolderFinder.cs")]
    [InlineData(DevbookModule, "FileSystem/DevbookGraphDocuments.cs")]
    [InlineData(DevbookModule, "FileSystem/Chapters/DevbookChapterResolver.cs")]
    [InlineData(DevbookModule, "FileSystem/Chapters/DevbookChapterFileReader.cs")]
    [InlineData(DevbookModule, "FileSystem/Chapters/DevbookChapterWriter.cs")]
    [InlineData(DevbookModule, "FileSystem/Chapters/DevbookMarkdownRatingWriter.cs")]
    [InlineData(DevbookModule, "FileSystem/Documents/DocumentDevbook.cs")]
    [InlineData(DevbookModule, "FileSystem/Documents/DocumentDevbookFolder.cs")]
    [InlineData(DevbookModule, "FileSystem/Instructions/InstructionSourceDiscovery.cs")]
    [InlineData(DevbookModule, "FileSystem/Instructions/InstructionFileWalk.cs")]
    [InlineData(DevbookModule, "FileSystem/Instructions/InstructionPathTree.cs")]
    [InlineData(DevbookModule, "FileSystem/Instructions/UserContextSources.cs")]
    [InlineData(DevbookModule, "FileSystem/Fingerprints/DevbookFingerprint.cs")]
    [InlineData(DevbookModule, "FileSystem/Scenarios/ScenarioPage.cs")]
    public void Each_piece_the_devbook_ui_gave_up_lives_in_the_module_or_its_adapters(string project, string relativePath)
    {
        var name = relativePath.Split('/')[^1];

        Assert.False(
            File.Exists(Path.Combine([Repository.Root.FullName, .. DevbookUi.Split('/'), name])),
            $"{name} is back in the Devbook UI project; it belongs in {project}/{relativePath}.");
        Assert.True(
            File.Exists(Path.Combine([Repository.Root.FullName, .. project.Split('/'), .. relativePath.Split('/')])),
            $"{name} is not in {project}/{relativePath}.");
    }

    /// <summary>
    /// The project this all used to live in is gone (local ADR 0085 §10): nothing
    /// under <c>src/Infrastructure</c> is named for the Devbook context.
    /// </summary>
    [Fact]
    public void The_devbook_infrastructure_project_is_gone()
    {
        var old = Path.Combine(Repository.Root.FullName, "src", "Infrastructure", "Backlog.Infrastructure.Devbook");

        Assert.False(
            Directory.Exists(old) && Directory.EnumerateFiles(old, "*.cs*", SearchOption.TopDirectoryOnly).Any(),
            "Backlog.Infrastructure.Devbook is back; the module and its adapters are its home (local ADR 0085 §10).");
    }

    /// <summary>
    /// What moved must not drag the screen in after it: neither the module nor its
    /// adapters imports the component library or ASP.NET Core, which is why the
    /// sync reading's <c>Scope</c> stayed behind as a UI-side extension.
    /// </summary>
    [Theory]
    [InlineData(DevbookModule)]
    public void The_devbook_module_and_adapters_name_no_ui_namespace(string project)
    {
        var offenders = SourceFiles(project, "*.cs")
            .Where(file => file.Text.Contains("Backlog.UI.Components", StringComparison.Ordinal)
                || file.Text.Contains("Microsoft.AspNetCore", StringComparison.Ordinal))
            .Select(file => file.RelativePath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"{project} names a UI namespace; keep that code in the Devbook UI project:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>
    /// The Devbook's screens, and the Brain's pane that keeps remarks in the same store, send the
    /// Devbook's use cases (local ADR 0085 §6): a remark, a subject's workflow state or a sync
    /// direction the person writes goes through its handler and the pipeline, never straight to the
    /// store the handler writes through, which the Contracts still publish for the handlers, the
    /// replication and the reads. <c>DevbookWrites</c> resolves the handlers; the session stores a
    /// panel falls back on are stores themselves.
    /// </summary>
    [Fact]
    public void The_devbook_screens_send_the_use_cases_rather_than_write_the_stores()
    {
        string[] screens = [DevbookUi, "src/Modules/Brain/Backlog.Modules.Brain.UI"];

        var offenders = screens
            .SelectMany(root => SourceFiles(root, "*.cs").Concat(SourceFiles(root, "*.razor")))
            .SelectMany(file => file.Text.Split('\n')
                .Select((line, index) => (line, index))
                .Where(row => StoreWrite().IsMatch(row.line) && !row.line.Contains(".Add(new ", StringComparison.Ordinal))
                .Where(_ => !ScreenWritesNotYetUseCases.Contains(Path.GetFileName(file.RelativePath)))
                .Select(row => $"{file.RelativePath}:{row.index + 1}: {row.line.Trim()}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A Devbook screen writes a store directly; send the write's use case through DevbookWrites instead:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>
    /// The files that still write a Devbook store outside a use case, each with its written reason
    /// in local ADR 0085's wave3-devbook history row: the import worker seeds the stores from a
    /// repository's committed notes in the background, no person's write behind it.
    /// </summary>
    private static readonly HashSet<string> ScreenWritesNotYetUseCases = new(StringComparer.Ordinal)
    {
        "DevbookImportWorker.cs",
    };

    [Theory]
    [InlineData("        _annotations.Add(alias, path, 0, author);", true)]
    [InlineData("        Annotations?.Add(alias, path, 0, author);", true)]
    [InlineData("        _remarkStore.Delete(id);", true)]
    [InlineData("        store.SetResolved(id, true);", true)]
    [InlineData("        _remarks.ImportIfAbsent(remarks);", true)]
    [InlineData("        _subjects.ImportIfAbsent(states);", true)]
    [InlineData("        _subjects.SetState(alias, subject, state, by);", true)]
    [InlineData("        _directions.Set(alias, address, direction, by);", true)]
    [InlineData("        DevbookResolvedRemarks.Remove(_annotations, held);", true)]
    [InlineData("        await _writes.SetRemarkResolved.Handle(new SetRemarkResolved.Command(id, true));", false)]
    [InlineData("        _annotations.List(alias, path, branch);", false)]
    public void A_store_write_is_told_from_a_read_and_a_sent_use_case(string line, bool write) =>
        Assert.Equal(write, StoreWrite().IsMatch(line));

    private static IEnumerable<(string RelativePath, string Text)> SourceFiles(string root, string pattern)
    {
        var folder = new DirectoryInfo(Path.Combine([Repository.Root.FullName, .. root.Split('/')]));

        foreach (var file in folder.EnumerateFiles(pattern, SearchOption.AllDirectories))
        {
            if (file.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                || file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                continue;

            yield return (
                Path.GetRelativePath(Repository.Root.FullName, file.FullName).Replace('\\', '/'),
                File.ReadAllText(file.FullName));
        }
    }

    [GeneratedRegex(@"\b\w*(?:[Aa]nnotations|[Ss]ubjects|[Dd]irections|[Rr]emarks|[Ss]tore)\??\.(?:Add|Edit|SetResolved|Delete|SetState|Approve|Accept|Set|ImportIfAbsent|MarkImported)\(|DevbookResolvedRemarks\.Remove\(|DevbookRemarkReplies\.Append\(|DevbookProposalDecision\.(?:Approve|Accept)\(")]
    private static partial Regex StoreWrite();

    [GeneratedRegex(@"public\s+static\s+IServiceCollection\s+AddDevbookModule\s*\(\s*this\s+IServiceCollection\s+services\s*,[^)]*\)")]
    private static partial Regex ModuleDefinition();

    [GeneratedRegex(@"static\s+[\w<>?]+\s+NormalizePath\s*\(|static\s+bool\s+PathMatches\s*\(")]
    private static partial Regex PrivatePathHelper();
}
