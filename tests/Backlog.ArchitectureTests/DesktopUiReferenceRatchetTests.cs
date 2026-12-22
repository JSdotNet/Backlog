namespace Backlog.ArchitectureTests;

/// <summary>
/// What <c>Backlog.Desktop.UI</c>, the desktop shell, may reference directly (local ADR 0085 §2 and
/// §5): each count may only go down. A count that drops fails too, so the ceiling is lowered in the
/// change that earned it and no later change can spend it again. Direct references only: what a
/// referenced module <c>.UI</c> brings with it is held by that project's own rules.
/// </summary>
public class DesktopUiReferenceRatchetTests
{
    private const string Shell = "src/App/Backlog.Desktop.UI/Backlog.Desktop.UI.csproj";

    /// <summary>The shell's <c>Infrastructure.*</c> and <c>.Adapters</c> references: the Claude,
    /// GitHub and file-system adapters its settings pages and home page read, and the sync loops
    /// its footer reads.</summary>
    private const int TechnologyCeiling = 4;

    /// <summary>The shell's references to a module's implementation project rather than its
    /// <c>.Contracts</c> or <c>.UI</c>: Brain, for the Storage page's Brain card, and Events, for
    /// the map key's store.</summary>
    private const int ModuleImplementationCeiling = 2;

    [Fact]
    public void The_shell_references_no_more_technology_than_its_ceiling()
    {
        var technology = References()
            .Where(name => name.StartsWith("Backlog.Infrastructure.", StringComparison.Ordinal)
                || name.EndsWith(".Adapters", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            technology.Count == TechnologyCeiling,
            technology.Count > TechnologyCeiling
                ? $"Backlog.Desktop.UI references {technology.Count} Infrastructure.* or .Adapters projects, over its ceiling of {TechnologyCeiling}: "
                    + string.Join(", ", technology) + ". A screen reaches technology through a port its module or the composition answers."
                : $"Backlog.Desktop.UI references {technology.Count} Infrastructure.* or .Adapters projects, under its ceiling of {TechnologyCeiling}: "
                    + $"lower {nameof(TechnologyCeiling)} to {technology.Count} so the reference cannot come back.");
    }

    [Fact]
    public void The_shell_references_no_more_module_implementations_than_its_ceiling()
    {
        var implementations = References()
            .Where(name => name.StartsWith("Backlog.Modules.", StringComparison.Ordinal)
                && name.Count(character => character == '.') == 2)
            .ToList();

        Assert.True(
            implementations.Count == ModuleImplementationCeiling,
            implementations.Count > ModuleImplementationCeiling
                ? $"Backlog.Desktop.UI references {implementations.Count} module implementations, over its ceiling of {ModuleImplementationCeiling}: "
                    + string.Join(", ", implementations) + ". The shell reads a module through its .Contracts or composes its .UI."
                : $"Backlog.Desktop.UI references {implementations.Count} module implementations, under its ceiling of {ModuleImplementationCeiling}: "
                    + $"lower {nameof(ModuleImplementationCeiling)} to {implementations.Count} so the reference cannot come back.");
    }

    /// <summary>The MCP channel is reached through <c>Backlog.SharedKernel.Mcp</c>'s contracts
    /// alone: the channel project references every module, so a shell that referenced it, or its
    /// technology half, would see them all again.</summary>
    [Fact]
    public void The_shell_reaches_the_mcp_channel_only_through_contracts()
    {
        var channel = References()
            .Where(name => name is "Backlog.Channel.Mcp" or "Backlog.Infrastructure.Mcp")
            .ToList();

        Assert.True(
            channel is [],
            "Backlog.Desktop.UI references the MCP channel directly: " + string.Join(", ", channel)
            + ". A screen reaches it through the ports in Backlog.SharedKernel.Mcp.");
    }

    private static List<string> References() =>
        [.. Repository.ReferencedProjectNames(new FileInfo(Path.Combine(Repository.Root.FullName, Shell)))];
}
