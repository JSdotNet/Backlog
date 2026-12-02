using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The Devbook module's registration, its path helper and its file IO, each pinned
/// where issue #738 put it.
///
/// <para>
/// The two desktop heads used to register some twenty Devbook services line by line,
/// each its own copy, and the copies had drifted: the harness built the Copilot
/// launcher's two consumers by hand and held the domain store per circuit, the MAUI
/// head did neither. <c>AddDevbookModule</c> in the Devbook UI project is the one copy
/// now, called from <c>AddDesktopComposition</c> with what each head does differently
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
    private const string DevbookAdapters = "src/Modules/Devbook/Backlog.Modules.Devbook.Adapters";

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
        "IDevbookSearch",
        "IDevbookVectorSearch",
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
            Repository.Root.FullName, "src", "Modules", "Devbook", "Backlog.Modules.Devbook.Abstractions", "DevbookPath.cs");

        Assert.True(File.Exists(helper), $"{helper} is not where the shared path helper lives.");
        Assert.Matches(@"public\s+static\s+class\s+DevbookPath\b", File.ReadAllText(helper));
    }

    /// <summary>
    /// Where each piece the Devbook UI project gave up lives now (issue #738, then
    /// local ADR 0074 §3). The chapter format is Devbook's language, so its parser,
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
    [InlineData(DevbookAdapters, "Remarks/RemarkNotificationStore.cs")]
    [InlineData(DevbookAdapters, "Remarks/RemarkSubjectProbe.cs")]
    [InlineData(DevbookAdapters, "Sqlite/DevbookDatabaseBuilder.cs")]
    [InlineData(DevbookAdapters, "Sqlite/DevbookDatabaseRefresher.cs")]
    [InlineData(DevbookAdapters, "Sqlite/DevbookIndexReader.cs")]
    [InlineData(DevbookAdapters, "Roslyn/CSharpCodeReader.cs")]
    [InlineData(DevbookAdapters, "FileSystem/DevbookFileCache.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Chapters/DevbookChapterResolver.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Chapters/DevbookChapterFileReader.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Chapters/DevbookChapterWriter.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Chapters/DevbookMarkdownRatingWriter.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Documents/DocumentDevbook.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Documents/DocumentDevbookFolder.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Instructions/InstructionSourceDiscovery.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Instructions/InstructionFileWalk.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Instructions/InstructionPathTree.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Instructions/UserContextSources.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Fingerprints/DevbookFingerprint.cs")]
    [InlineData(DevbookAdapters, "FileSystem/Scenarios/ScenarioPage.cs")]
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
    /// The project this all used to live in is gone (local ADR 0074 §3): nothing
    /// under <c>src/Infrastructure</c> is named for the Devbook context.
    /// </summary>
    [Fact]
    public void The_devbook_infrastructure_project_is_gone()
    {
        var old = Path.Combine(Repository.Root.FullName, "src", "Infrastructure", "Backlog.Infrastructure.Devbook");

        Assert.False(
            Directory.Exists(old) && Directory.EnumerateFiles(old, "*.cs*", SearchOption.TopDirectoryOnly).Any(),
            "Backlog.Infrastructure.Devbook is back; the module and its adapters are its home (local ADR 0074 §3).");
    }

    /// <summary>
    /// What moved must not drag the screen in after it: neither the module nor its
    /// adapters imports the component library or ASP.NET Core, which is why the
    /// sync reading's <c>Scope</c> stayed behind as a UI-side extension.
    /// </summary>
    [Theory]
    [InlineData(DevbookModule)]
    [InlineData(DevbookAdapters)]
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

    [GeneratedRegex(@"public\s+static\s+IServiceCollection\s+AddDevbookModule\s*\(\s*this\s+IServiceCollection\s+services\s*,[^)]*\)")]
    private static partial Regex ModuleDefinition();

    [GeneratedRegex(@"static\s+[\w<>?]+\s+NormalizePath\s*\(|static\s+bool\s+PathMatches\s*\(")]
    private static partial Regex PrivatePathHelper();
}
