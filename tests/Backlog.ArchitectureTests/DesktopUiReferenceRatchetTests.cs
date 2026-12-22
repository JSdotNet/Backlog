using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// What <c>Backlog.Desktop.UI</c>, the desktop shell, may reference (local ADR 0085 §2 and §5): the
/// shared kernel, the shared components, and modules' <c>.Contracts</c> and <c>.UI</c> — never a
/// technology project, an <c>.Adapters</c> project, a module's implementation or the MCP channel.
/// Every file a screen here reads or writes sits behind a port the composition root answers. Once a
/// ratchet that could only go down (plan entry <c>r18b-mcp-channel-project</c>), a hard rule since
/// plan entry <c>r18e-shell-store-ports</c> brought both counts to zero.
/// </summary>
public partial class DesktopUiReferenceRatchetTests
{
    private const string Shell = "src/App/Backlog.Desktop.UI/Backlog.Desktop.UI.csproj";

    [Fact]
    public void The_shell_references_no_technology_project()
    {
        var technology = References()
            .Where(name => name.StartsWith("Backlog.Infrastructure.", StringComparison.Ordinal)
                || name.EndsWith(".Adapters", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            technology is [],
            "Backlog.Desktop.UI references " + string.Join(", ", technology)
            + ". A screen reaches technology through a port in the kernel or a module's .Contracts, which the composition root answers.");
    }

    [Fact]
    public void The_shell_references_no_module_implementation()
    {
        var implementations = References()
            .Where(name => name.StartsWith("Backlog.Modules.", StringComparison.Ordinal)
                && name.Count(character => character == '.') == 2)
            .ToList();

        Assert.True(
            implementations is [],
            "Backlog.Desktop.UI references " + string.Join(", ", implementations)
            + ". The shell reads a module through its .Contracts or composes its .UI.");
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

    /// <summary>A project reference is not the only way in: a module's <c>.UI</c> brings its own
    /// implementation and technology along, so a shell file could still name them. None does — no
    /// <c>using</c>, and no fully qualified name, of a technology or channel namespace, or of a
    /// module namespace outside its <c>.Contracts</c> and <c>.UI</c>.</summary>
    [Fact]
    public void No_shell_file_names_a_technology_or_module_implementation_namespace()
    {
        var shell = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Desktop.UI"));
        var obj = $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}";
        var bin = $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}";

        var offences = shell.EnumerateFiles("*.*", SearchOption.AllDirectories)
            .Where(file => file.Extension is ".cs" or ".razor"
                && !file.FullName.Contains(obj, StringComparison.Ordinal)
                && !file.FullName.Contains(bin, StringComparison.Ordinal))
            .SelectMany(file => ForbiddenNamespace().Matches(File.ReadAllText(file.FullName))
                .Select(match => $"{Path.GetRelativePath(shell.FullName, file.FullName)}: {match.Value}"))
            .ToList();

        Assert.True(
            offences is [],
            "Backlog.Desktop.UI names a namespace it may not see:" + Environment.NewLine
            + string.Join(Environment.NewLine, offences));
    }

    private static List<string> References() =>
        [.. Repository.ReferencedProjectNames(new FileInfo(Path.Combine(Repository.Root.FullName, Shell)))];

    /// <summary><c>Backlog.Infrastructure.*</c>, <c>Backlog.Channel.*</c>, or
    /// <c>Backlog.Modules.&lt;Context&gt;</c> not followed by <c>.Contracts</c> or <c>.UI</c>.</summary>
    [GeneratedRegex(@"\bBacklog\.(?:Infrastructure\.\w+|Channel\.\w+|Modules\.(?>\w+)(?!\.(?:Contracts|UI)\b))")]
    private static partial Regex ForbiddenNamespace();
}
