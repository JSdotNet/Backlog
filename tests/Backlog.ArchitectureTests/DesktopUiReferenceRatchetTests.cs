using System.Reflection.Metadata;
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

    /// <summary>
    /// What the compiler was handed when it built the shell: every project assembly a file here
    /// could name, whichever project brought it along. None is a technology, an
    /// <c>.Adapters</c>, a channel or a module's implementation (local ADR 0085 §5).
    /// <para>
    /// Read off the shell's own symbols, which record the whole reference list. The assembly's
    /// metadata records only what some file used, and following it through a module's
    /// <c>.UI</c> would reach the technology that screen may use and the shell may not.
    /// </para>
    /// </summary>
    [Fact]
    public void The_shell_compiles_against_no_technology_adapter_channel_or_implementation()
    {
        var output = ModuleAssemblyReferenceTests.BuildOutputOf(new FileInfo(Path.Combine(Repository.Root.FullName, Shell)));
        var symbols = new FileInfo(Path.Combine(output.FullName, "Backlog.Desktop.UI.pdb"));

        Assert.True(symbols.Exists, $"{symbols.FullName} is not built. Build the solution before running this test.");

        var compiled = CompiledReferences(symbols);

        // A reader that found nothing would turn the rule green.
        Assert.Contains("Backlog.Modules.Work.UI", compiled);

        var offences = compiled.Where(IsForbiddenAssembly).Order(StringComparer.Ordinal).ToList();

        Assert.True(
            offences is [],
            "Backlog.Desktop.UI was compiled against " + string.Join(", ", offences)
            + ". Keep DisableTransitiveProjectReferences on in its project, and reach what the shell needs through a "
            + "port or a module's .Contracts.");
    }

    [Theory]
    [InlineData("Backlog.Infrastructure.GitHub", true)]
    [InlineData("Backlog.Modules.Sync.Adapters", true)]
    [InlineData("Backlog.Channel.Mcp", true)]
    [InlineData("Backlog.Modules.Devbook", true)]
    [InlineData("Backlog.Modules.Sync.UI", false)]
    [InlineData("Backlog.Modules.Sync.Contracts", false)]
    [InlineData("Backlog.SharedKernel", false)]
    [InlineData("Backlog.UI.Components", false)]
    public void An_assembly_is_forbidden_to_the_shell_by_its_name(string assembly, bool forbidden) =>
        Assert.Equal(forbidden, IsForbiddenAssembly(assembly));

    private static bool IsForbiddenAssembly(string name) =>
        name.StartsWith("Backlog.Infrastructure.", StringComparison.Ordinal)
        || name.StartsWith("Backlog.Channel.", StringComparison.Ordinal)
        || name.EndsWith(".Adapters", StringComparison.Ordinal)
        || (name.StartsWith("Backlog.Modules.", StringComparison.Ordinal) && name.Count(character => character == '.') == 2);

    /// <summary>The Compilation Metadata References record of a portable PDB: per reference its
    /// file name and its aliases, each null-terminated, then a flags byte, a timestamp, an image
    /// size and an MVID.</summary>
    private static List<string> CompiledReferences(FileInfo symbols)
    {
        const int flagsTimestampSizeAndMvid = 1 + 4 + 4 + 16;
        var kind = new Guid("7E4D4708-096E-4C5C-AEDA-CB10BA6A740D");

        using var stream = symbols.OpenRead();
        using var provider = MetadataReaderProvider.FromPortablePdbStream(stream);
        var metadata = provider.GetMetadataReader();
        var names = new List<string>();

        foreach (var handle in metadata.GetCustomDebugInformation(EntityHandle.ModuleDefinition))
        {
            var information = metadata.GetCustomDebugInformation(handle);
            if (metadata.GetGuid(information.Kind) != kind) continue;

            var record = metadata.GetBlobReader(information.Value);
            while (record.RemainingBytes > 0)
            {
                names.Add(Path.GetFileNameWithoutExtension(NullTerminated(ref record)));
                NullTerminated(ref record);
                record.Offset += flagsTimestampSizeAndMvid;
            }
        }

        return names;
    }

    private static string NullTerminated(ref BlobReader record)
    {
        var length = record.IndexOf(0);
        var text = record.ReadUTF8(length);
        record.ReadByte();
        return text;
    }

    private static List<string> References() =>
        [.. Repository.ReferencedProjectNames(new FileInfo(Path.Combine(Repository.Root.FullName, Shell)))];

    /// <summary><c>Backlog.Infrastructure.*</c>, <c>Backlog.Channel.*</c>, or
    /// <c>Backlog.Modules.&lt;Context&gt;</c> not followed by <c>.Contracts</c> or <c>.UI</c>.</summary>
    [GeneratedRegex(@"\bBacklog\.(?:Infrastructure\.\w+|Channel\.\w+|Modules\.(?>\w+)(?!\.(?:Contracts|UI)\b))")]
    private static partial Regex ForbiddenNamespace();
}
