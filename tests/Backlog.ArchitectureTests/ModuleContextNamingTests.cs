using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Each module is named by one context (local ADR 0085 §1). A <c>code</c> entry names a module
/// when it is the module's folder or a folder inside it.
/// </summary>
public sealed partial class ModuleContextNamingTests
{
    [Fact]
    public void Every_module_folder_is_named_by_exactly_one_context()
    {
        var modules = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "Modules"));
        Assert.True(modules.Exists, $"{modules.FullName} does not exist, so the rule would pass on nothing.");

        var folders = modules.EnumerateDirectories().Where(module => Repository.HoldsSource(module.FullName)).Select(Repository.RelativePath).ToList();
        Assert.NotEmpty(folders);

        var contexts = ContextCode();
        Assert.NotEmpty(contexts);

        var offenders = folders
            .Select(module => (
                Module: module,
                Contexts: contexts
                    .Where(context => context.Code.Any(entry => Names(entry, module)))
                    .Select(context => context.Name)
                    .ToList()))
            .Where(module => module.Contexts.Count != 1)
            .Select(module => module.Contexts.Count == 0
                ? $"{module.Module} is named by no context"
                : $"{module.Module} is named by {string.Join(", ", module.Contexts)}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Name each module in the `code` of exactly one .devbook/domain/<context>/context.md: "
                + string.Join("; ", offenders));
    }

    private static bool Names(string entry, string module) =>
        string.Equals(entry, module, StringComparison.Ordinal)
        || entry.StartsWith(module + "/", StringComparison.Ordinal);

    /// <summary>A <c>code</c> entry in the slash-separated, root-relative form
    /// <see cref="Repository.RelativePath"/> gives a module.</summary>
    private static string Normalized(string entry)
    {
        var path = entry.Replace('\\', '/').TrimEnd('/');
        return path.StartsWith("./", StringComparison.Ordinal) ? path[2..] : path;
    }

    /// <summary>Each context folder's name and the <c>code</c> list of its <c>context.md</c>,
    /// empty when it has none.</summary>
    private static List<(string Name, IReadOnlyList<string> Code)> ContextCode()
    {
        var domain = new DirectoryInfo(Path.Combine(Repository.Root.FullName, ".devbook", "domain"));
        if (!domain.Exists) return [];

        return domain
            .EnumerateDirectories()
            .Select(folder => new FileInfo(Path.Combine(folder.FullName, "context.md")))
            .Where(file => file.Exists)
            .Select(file =>
            {
                var match = CodeLine().Match(File.ReadAllText(file.FullName));
                IReadOnlyList<string> code = match.Success
                    ? match.Groups["list"].Value
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(entry => Normalized(entry.Trim('"', '\'')))
                        .ToList()
                    : [];
                return (file.Directory!.Name, code);
            })
            .ToList();
    }

    [GeneratedRegex(@"^code:\s*\[(?<list>[^\]]*)\]", RegexOptions.Multiline)]
    private static partial Regex CodeLine();
}
