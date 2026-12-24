using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Rules for the shared component library in <c>src/Core/Backlog.UI.Components</c>.
/// The library exists so the UI can be reviewed and driven on its own, in the
/// storybook harness, without the application behind it. That only stays true
/// while the library knows nothing about the domain — the moment it can see a
/// module or an adapter, a component starts reaching for state instead of taking
/// a parameter, and the storybook stops being able to render it.
/// </summary>
public class UiLibraryBoundaryTests
{
    /// <summary>
    /// Reading all of <c>src/Modules</c> means this now covers the context
    /// <c>.UI</c> projects too, which is right and needs no clause of its own: a
    /// library that references a context's pane is a library that cannot render
    /// without that context, whichever kind of project the pane happens to be.
    /// </summary>
    [Fact]
    public void The_shared_ui_library_never_references_a_module_or_infrastructure()
    {
        var forbidden = Repository.ProjectsUnder("src", "Modules")
            .Concat(Repository.ProjectsUnder("src", "Infrastructure"))
            .Select(p => Path.GetFileNameWithoutExtension(p.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(forbidden);

        // Scoped to the component library's own project folder rather than all of
        // src/Core: Backlog.SharedKernel now shares that folder and is not the
        // shared UI library, and ModuleBoundaryTests already covers it.
        foreach (var project in Repository.ProjectsUnder("src", "Core", "Backlog.UI.Components"))
        {
            var offenders = Repository.ReferencedProjectNames(project)
                .Where(forbidden.Contains)
                .ToList();

            Assert.True(
                offenders.Count == 0,
                $"{project.Name} must stay domain-free so the storybook can render it "
                + $"without the application: {string.Join(", ", offenders)}");
        }
    }

    [Fact]
    public void The_shared_ui_library_never_references_an_application_project()
    {
        var apps = Repository.ProjectsUnder("src", "App")
            .Select(p => Path.GetFileNameWithoutExtension(p.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(apps);

        // Scoped to the component library's own project folder rather than all of
        // src/Core: Backlog.SharedKernel now shares that folder and is not the
        // shared UI library, and ModuleBoundaryTests already covers it.
        foreach (var project in Repository.ProjectsUnder("src", "Core", "Backlog.UI.Components"))
        {
            var offenders = Repository.ReferencedProjectNames(project)
                .Where(apps.Contains)
                .ToList();

            Assert.True(
                offenders.Count == 0,
                $"{project.Name} is referenced BY the applications, never the other way round: "
                + string.Join(", ", offenders));
        }
    }

    /// <summary>
    /// The storybook shows the library, and the parts a module keeps in its <c>.UI</c> project's
    /// <c>Components/</c> folder (local ADR 0085 §5) — so a module <c>.UI</c> with no such part has
    /// no business here, nor has a module, a contract project, an adapter or an app.
    /// </summary>
    [Fact]
    public void The_storybook_harness_hosts_only_the_library_and_module_parts()
    {
        var storybook = Repository.ProjectsUnder("src", "Harness")
            .SingleOrDefault(p => p.Name.Equals("Backlog.UI.Storybook.csproj", StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(storybook);

        var parts = Repository.ModuleParts().Select(part => part.Project).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.NotEmpty(parts);

        // A component is drawn here with nothing registered behind it. A reference to
        // an app, a module or an adapter would let a story reach for state instead.
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Backlog.UI.Components",
            "Backlog.Aspire.ServiceDefaults",
        };

        var offenders = Repository.ReferencedProjectNames(storybook)
            .Where(reference => !allowed.Contains(reference) && !parts.Contains(reference))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "The storybook runs on the component library and the .UI projects whose Components/ parts it shows, "
            + "with no module, contract project, adapter or app behind them (local ADR 0085 §5): " + string.Join(", ", offenders));
    }

    /// <summary>
    /// A module's part draws from its parameters alone (local ADR 0085 §5): the script runtime is the
    /// one service it may inject, as the library's own components do, so the storybook can show it
    /// with nothing registered. Read from the folder's markup and code, and from the
    /// <c>_Imports.razor</c> files Razor applies to it.
    /// </summary>
    [Fact]
    public void A_module_part_injects_only_the_script_runtime()
    {
        var folders = Repository.ModuleParts()
            .Select(part => Path.Combine(Repository.Root.FullName, part.Folder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(folder => new DirectoryInfo(folder))
            .ToList();
        Assert.NotEmpty(folders);

        var offenders = folders
            .SelectMany(folder => Repository.SourceFilesUnder(folder, ".razor", ".cs")
                .Append(new FileInfo(Path.Combine(folder.Parent!.FullName, "_Imports.razor"))))
            .Where(file => file.Exists)
            .SelectMany(file => ServicesTaken(File.ReadAllText(file.FullName))
                .Select(taken => $"{Repository.RelativePath(file)}: {taken}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A part in a module .UI's Components/ folder draws from its parameters; what reads a port or sends a "
            + "use case is a screen and sits outside that folder: " + string.Join(", ", offenders));
    }

    /// <summary>The shapes the rule above has to see, and the two it lets through.</summary>
    [Theory]
    [InlineData("@inject IStore Store", true)]
    [InlineData("@inject IQueryHandler<List.Query, List.Response> List", true)]
    [InlineData("[Inject] private IStore Store { get; set; } = default!;", true)]
    [InlineData("[Inject] private IQueryHandler<List.Query, List.Response> List { get; set; } = default!;", true)]
    [InlineData("[Inject] private global::Backlog.Modules.Work.IStore Store { get; set; } = default!;", true)]
    [InlineData("[Parameter, Inject] public IStore Store { get; set; } = default!;", true)]
    [InlineData("[Inject(Key = \"k\")]\n    public required IStore Store { get; set; }", true)]
    [InlineData("public CaptureRow(IStore store) => _store = store;", true)]
    [InlineData("@inherits StoreComponent", true)]
    [InlineData("@inject IJSRuntime Js", false)]
    [InlineData("[Inject] private IJSRuntime Js { get; set; } = default!;", false)]
    [InlineData("public CaptureRow() => _acts = new PendingAct(StateHasChanged);", false)]
    public void The_injection_scan_sees_every_way_a_part_takes_a_service(string source, bool taken) =>
        Assert.Equal(taken, ServicesTaken(source).Any());

    /// <summary>What a part takes from the container, each as the text that takes it. It fails
    /// closed: an injection whose type it cannot read as <c>IJSRuntime</c> is reported.</summary>
    private static IEnumerable<string> ServicesTaken(string source) =>
        ServiceTaken.Matches(source).Select(match => match.Value.Trim());

    private static readonly Regex ServiceTaken = new(
        @"^[ \t]*@inject\s+(?!IJSRuntime\s).*"
        + @"|\[[^\]\n]*\bInject\b[^\]\n]*\](?!\s*(?:(?:public|private|protected|internal|required)\s+)*IJSRuntime\s).*"
        + @"|^[ \t]*@inherits\s.*"
        + @"|^[ \t]*public\s+\w+\((?!\)).*",
        RegexOptions.Multiline);

    /// <summary>
    /// Every project that renders screens takes the library, wherever it lives.
    /// This used to enumerate <c>src/App</c> only, which was the same set while
    /// the desktop's contexts were folders inside <c>Backlog.Desktop.UI</c>;
    /// since they became projects under <c>src/Modules</c> that code checked the
    /// shell and the mobile app and let three context UIs — and the module UI
    /// scaffolds — grow their own controls unnoticed.
    /// </summary>
    [Fact]
    public void Every_ui_project_uses_the_shared_library()
    {
        var uiProjects = Repository.UserInterfaceProjects().ToList();

        Assert.NotEmpty(uiProjects);

        foreach (var project in uiProjects)
        {
            Assert.True(
                Repository.ReferencedProjectNames(project)
                    .Contains("Backlog.UI.Components", StringComparer.OrdinalIgnoreCase),
                $"{project.Name} should render the shared components rather than growing its own copies.");
        }
    }

    /// <summary>
    /// The Calendar owns its grid (local ADR 0099 §3, Verification 1 and 2): the grid
    /// component and the records it draws from live in <c>Backlog.Modules.Calendar.UI</c>,
    /// and the shared part contract that once let Tasks hand the Calendar its body is gone
    /// with the library's <c>Calendar/</c> folder. What stays here is the detail panel's
    /// Planned hours editor and the <c>CalendarHours</c> helpers it uses.
    /// </summary>
    [Fact]
    public void The_shared_ui_library_holds_no_calendar_grid()
    {
        var library = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "Core", "Backlog.UI.Components"));
        Assert.True(library.Exists);
        Assert.False(
            Repository.HoldsSource(Path.Combine(library.FullName, "Calendar")),
            "Backlog.UI.Components/Calendar/ held the retired Tasks part contract (local ADR 0099 §2).");

        var declaration = new Regex(
            @"\b(?:class|record|struct|enum|interface)\s+(?:struct\s+)?(?<name>TaskCalendar|CalendarGrid|CalendarTask|CalendarTaskState|CalendarDueChange|CalendarMonth"
            + @"|CalendarPlan|CalendarMilestone|CalendarShelfPlan|CalendarPlanStart|CalendarPlanSegment|CalendarPlanLanes"
            + @"|CalendarEvent|CalendarKeyDate|CalendarEventSegment|CalendarEventLanes|CalendarLanes|CalendarRange"
            + @"|CalendarHoursBlock|CalendarHoursChange|CalendarDayHours|CalendarTasksLayer|CalendarLayerInputs)\b");

        var offenders = Repository.SourceFilesUnder(library, ".cs", ".razor")
            .SelectMany(file => FileName(file) is "TaskCalendar" or "CalendarGrid"
                ? [Repository.RelativePath(file)]
                : declaration.Matches(File.ReadAllText(file.FullName))
                    .Select(match => $"{Repository.RelativePath(file)}: {match.Groups["name"].Value}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "The Calendar's grid and its records belong to Backlog.Modules.Calendar.UI: " + string.Join(", ", offenders));

        static string FileName(FileInfo file) => Path.GetFileNameWithoutExtension(file.Name);
    }
}
