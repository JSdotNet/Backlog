using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// A module's change signal is raised by the module after the save, as Work's <c>ImpedimentChanges</c> does, and never by a
/// storage adapter, a tool or any other <c>.Adapters</c> type (local ADR 0085 §8). A module signal's <c>Raise()</c> takes
/// no argument — <c>ITaskChangeSignal</c>, <c>IInboxChangeSignal</c>, <c>IDeliveryRunChangeSignal</c>, <c>ImpedimentSaved</c>
/// and the rest — so no code line in an <c>.Adapters</c> project, or in the adapter folders of a module whose adapters
/// folded in (<see cref="Repository.FoldedModules"/>), may call a parameterless <c>Raise()</c>, or hand
/// <c>.Raise</c> on as a method group. Comments and string literals are left out of the match. A <c>Suppress()</c>
/// scope for pulled replicas stays allowed: it silences the module's raise, it raises nothing.
/// </summary>
public sealed partial class ChangeSignalRaiserTests
{
    [Fact]
    public void No_adapters_type_raises_a_module_signal()
    {
        var files = AdaptersSourceFiles().ToList();
        Assert.NotEmpty(files);

        var offenders = files
            .SelectMany(file => File.ReadLines(file.FullName)
                .Select((line, index) => (Line: line, Number: index + 1))
                .Where(row => Raises(Code(row.Line)))
                .Select(row => $"{Repository.RelativePath(file)}:{row.Number}: {row.Line.Trim()}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Raise a module's change signal in the module, after its save, never in an .Adapters type:\n"
            + string.Join('\n', offenders));
    }

    /// <summary>The pattern finds what it is for: the modules themselves raise their signals, each where it took the
    /// raise over from an adapter, so a rule that passes on the adapters passes for the right reason.</summary>
    [Theory]
    [InlineData("Work/Backlog.Modules.Work/Goals/Services/ImpedimentChanges.cs")]
    [InlineData("Work/Backlog.Modules.Work/Tasks/Services/SignalledTaskRepository.cs")]
    [InlineData("Inbox/Backlog.Modules.Inbox/Services/InboxOutsideWrites.cs")]
    [InlineData("Sessions/Backlog.Modules.Sessions/DeliveryRunWrites.cs")]
    public void The_modules_still_raise_their_signals(string module)
    {
        var raiser = new FileInfo(Path.Combine([Repository.Root.FullName, "src", "Modules", .. module.Split('/')]));
        Assert.True(raiser.Exists, $"{raiser.FullName} does not exist.");

        Assert.Contains(File.ReadLines(raiser.FullName), line => Raises(Code(line)));
    }

    /// <summary>A method group stays a raise, since whoever holds it calls it later; a comment, a string, an
    /// aggregate's <c>Raise(title, …)</c> factory or a raise that takes an argument is none.</summary>
    [Theory]
    [InlineData("        _changes?.Raise();", true)]
    [InlineData("        changes.Raise( );", true)]
    [InlineData("        Action onSaved = signal.Raise;", true)]
    [InlineData("        Raise(alert);", false)]
    [InlineData("        Impediment.Raise(title, now);", false)]
    [InlineData("        // the module calls Raise() after the save", false)]
    [InlineData("        /// raises <see cref=\"ITaskChangeSignal.Raise\"/>", false)]
    [InlineData("        Log(\"Raise() later\"); // then Raise()", false)]
    public void The_match_reads_code_only(string line, bool raises) =>
        Assert.Equal(raises, Raises(Code(line)));

    private static bool Raises(string code) => ParameterlessRaise().IsMatch(code) || RaiseGroup().IsMatch(code);

    /// <summary>The line without its comment, its string literals emptied.</summary>
    private static string Code(string line)
    {
        if (CommentLine().IsMatch(line)) return string.Empty;

        var withoutStrings = StringLiteral().Replace(line, "\"\"");
        var comment = withoutStrings.IndexOf("//", StringComparison.Ordinal);
        return comment < 0 ? withoutStrings : withoutStrings[..comment];
    }

    /// <summary>The adapters' source: every file of an <c>.Adapters</c> project, and, in a module whose adapters
    /// folded in (local ADR 0085 §8), every file under the adapter folders <see cref="Repository.FoldedModules"/>
    /// names — the folder form of the same rule.</summary>
    private static IEnumerable<FileInfo> AdaptersSourceFiles() =>
        Repository.ProjectsUnder("src", "Modules")
            .Where(project => Path.GetFileNameWithoutExtension(project.Name).EndsWith(".Adapters", StringComparison.Ordinal))
            .SelectMany(project => Repository.SourceFilesUnder(project.Directory!, ".cs"))
            .Concat(Repository.FoldedAdapterSourceFiles());

    /// <summary>The folder form reaches the folded adapters: Work's task store and the use-case files that hold
    /// its tools are scanned, and the module's own raisers and a use case with no tool are not.</summary>
    [Fact]
    public void The_scan_reads_a_folded_modules_adapter_folders_and_not_its_raisers()
    {
        var scanned = AdaptersSourceFiles().Select(Repository.RelativePath).ToList();

        Assert.Contains("src/Modules/Work/Backlog.Modules.Work/Tasks/Storage/RootedSqliteTaskRepository.cs", scanned);
        Assert.Contains("src/Modules/Work/Backlog.Modules.Work/Tasks/TransitionItem.cs", scanned);
        Assert.DoesNotContain("src/Modules/Work/Backlog.Modules.Work/Tasks/ChangeTaskStatus.cs", scanned);
        Assert.Contains("src/Modules/Work/Backlog.Modules.Work/Sync/TaskReplication.cs", scanned);
        Assert.DoesNotContain("src/Modules/Work/Backlog.Modules.Work/Tasks/Services/SignalledTaskRepository.cs", scanned);
        Assert.DoesNotContain("src/Modules/Work/Backlog.Modules.Work/Goals/Services/ImpedimentChanges.cs", scanned);
    }

    [GeneratedRegex(@"\bRaise\(\s*\)")]
    private static partial Regex ParameterlessRaise();

    [GeneratedRegex(@"\.Raise\b(?!\s*\()")]
    private static partial Regex RaiseGroup();

    [GeneratedRegex(@"""(?:[^""\\]|\\.)*""")]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"^\s*(//|\*|/\*)")]
    private static partial Regex CommentLine();
}
