using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Adapters.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

public sealed class DevbookMenuTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task Builds_hierarchical_tree_from_enabled_knowledge_folders()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".domain", "intake"));
        File.WriteAllText(Path.Combine(repo, ".domain", "context-map.md"), "# Context map");
        File.WriteAllText(Path.Combine(repo, ".domain", "intake", "domain.md"), "# Domain: Intake");
        Directory.CreateDirectory(Path.Combine(repo, ".domain", "_meta"));
        File.WriteAllText(Path.Combine(repo, ".domain", "_meta", "index.json"), "{}");
        Directory.CreateDirectory(Path.Combine(repo, ".design"));
        File.WriteAllText(Path.Combine(repo, ".design", "color-scheme.md"), "# Colour scheme");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["design", "domain"], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["Domain", "Design"], tree.Roots.Select(node => node.Label));
        var domain = tree.Roots.Single(node => node.AreaKey == "domain");
        Assert.True(domain.Available);
        Assert.Equal("context-map.md", domain.Children.First().Path);

        var intake = Assert.Single(domain.Children, node => node.Kind == DevbookMenuNodeKind.Folder && node.Path == "intake");
        Assert.Equal("Intake", intake.Label);
        Assert.Contains(intake.Children, node => node.Kind == DevbookMenuNodeKind.File && node.Path == "intake/domain.md");
        Assert.DoesNotContain(domain.Children, node => node.Path.StartsWith("_meta", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Uses_folder_index_as_group_target_without_showing_index_child()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".domain", "localization"));
        File.WriteAllText(Path.Combine(repo, ".domain", "context-map.md"), "# Context map");
        File.WriteAllText(Path.Combine(repo, ".domain", "localization", "index.md"), "# Localization");
        File.WriteAllText(Path.Combine(repo, ".domain", "localization", "config.md"), "# Config");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["domain"], cancellationToken: TestContext.Current.CancellationToken);

        var domain = Assert.Single(tree.Roots);
        var localization = Assert.Single(domain.Children, node => node.Kind == DevbookMenuNodeKind.Folder && node.Label == "Localization");
        Assert.Equal("localization/index.md", localization.Path);
        Assert.DoesNotContain(localization.Children, node => string.Equals(node.Label, "Index", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(localization.Children, node => node.Kind == DevbookMenuNodeKind.File && node.Path == "localization/config.md");
    }

    [Fact]
    public async Task Opens_a_bounded_context_on_its_context_md_without_a_context_child()
    {
        // context.md is the context's root document, so the context's own row is
        // the way into it — the same role an index.md plays — and the rest of the
        // context's files are its subpages.
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".domain", "capture"));
        File.WriteAllText(Path.Combine(repo, ".domain", "context-map.md"), "# Context map");
        File.WriteAllText(Path.Combine(repo, ".domain", "capture", "context.md"), "# Capture");
        File.WriteAllText(Path.Combine(repo, ".domain", "capture", "domain.md"), "# Capture");
        File.WriteAllText(Path.Combine(repo, ".domain", "capture", "requirements.md"), "# Requirements");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["domain"], cancellationToken: TestContext.Current.CancellationToken);

        var domain = Assert.Single(tree.Roots);
        var capture = Assert.Single(domain.Children, node => node.Kind == DevbookMenuNodeKind.Folder);
        Assert.Equal("capture/context.md", capture.Path);
        Assert.DoesNotContain(capture.Children, node => node.Path == "capture/context.md");
        Assert.Equal(["capture/domain.md", "capture/requirements.md"], capture.Children.Select(node => node.Path));
    }

    [Fact]
    public async Task Marks_missing_configured_folders_unavailable_without_throwing()
    {
        var repo = TempDir();
        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["design"], cancellationToken: TestContext.Current.CancellationToken);

        var design = Assert.Single(tree.Roots);
        Assert.Equal("Design", design.Label);
        Assert.False(design.Available);
        Assert.Contains("was not found", design.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Includes_virtual_instructions_folder_for_instruction_section()
    {
        var repo = TempDir();
        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["instructions"], cancellationToken: TestContext.Current.CancellationToken);

        var instructions = Assert.Single(tree.Roots);
        Assert.Equal("instructions", instructions.AreaKey);
        Assert.Equal("Instructions", instructions.Label);
        Assert.True(instructions.Available);
    }


    [Fact]
    public async Task Orders_arc42_adr_after_chapter_09_and_tdr_after_chapter_11()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".arc42", "adr"));
        Directory.CreateDirectory(Path.Combine(repo, ".arc42", "tdr"));
        File.WriteAllText(Path.Combine(repo, ".arc42", "09-architecture-decisions.md"), "# Decisions");
        File.WriteAllText(Path.Combine(repo, ".arc42", "10-quality-requirements.md"), "# Quality");
        File.WriteAllText(Path.Combine(repo, ".arc42", "11-risks-and-technical-debt.md"), "# Risks");
        File.WriteAllText(Path.Combine(repo, ".arc42", "12-glossary.md"), "# Glossary");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["arc42"], cancellationToken: TestContext.Current.CancellationToken);

        var arc42 = Assert.Single(tree.Roots);
        Assert.Equal(
            ["09-architecture-decisions.md", "adr", "10-quality-requirements.md", "11-risks-and-technical-debt.md", "tdr", "12-glossary.md"],
            arc42.Children.Select(node => node.Path));
    }

    [Fact]
    public async Task Labels_the_arc42_decision_record_folders_as_acronyms()
    {
        // "Adr" is a title-cased folder name; ADR is what the folder is called.
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".arc42", "adr"));
        Directory.CreateDirectory(Path.Combine(repo, ".arc42", "tdr"));
        File.WriteAllText(Path.Combine(repo, ".arc42", "adr", "0001-desktop-stack.md"), "# ADR 0001");
        File.WriteAllText(Path.Combine(repo, ".arc42", "01-introduction-and-goals.md"), "# Introduction");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["arc42"], cancellationToken: TestContext.Current.CancellationToken);

        var arc42 = Assert.Single(tree.Roots);
        Assert.Equal(
            ["01 Introduction And Goals", "ADR", "TDR"],
            arc42.Children.Select(node => node.Label));

        var adr = arc42.Children.Single(node => node.Label == "ADR");
        Assert.Equal(["0001 Desktop Stack"], adr.Children.Select(node => node.Label));
    }

    [Fact]
    public async Task Orders_the_folder_readme_first()
    {
        // Alphabetically the design folder's README lands between
        // "interaction-guidelines" and "typography"; it is the chapter that
        // introduces the rest, so it opens the folder instead — and the
        // convention's prescribed guidelines follow in its sequence, which reads
        // typography before accessibility.
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".design"));
        File.WriteAllText(Path.Combine(repo, ".design", "accessibility.md"), "# Accessibility");
        File.WriteAllText(Path.Combine(repo, ".design", "README.md"), "# Design");
        File.WriteAllText(Path.Combine(repo, ".design", "typography-and-layout.md"), "# Typography");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["design"], cancellationToken: TestContext.Current.CancellationToken);

        var design = Assert.Single(tree.Roots);
        Assert.Equal(
            ["README.md", "typography-and-layout.md", "accessibility.md"],
            design.Children.Select(node => node.Path));
    }

    /// <summary>
    /// <c>.ai</c> prescribes no files: its root is the adoption map by the
    /// folder's own convention and its stage files are numbered. Alphabetically
    /// the map lands after every stage, so the rail has to know the root.
    /// <c>concepts.md</c> sorting after the flow is what the numbering buys and
    /// needs no help.
    /// </summary>
    [Fact]
    public async Task Orders_the_ai_adoption_map_first_and_the_stages_in_flow_order()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".ai"));
        File.WriteAllText(Path.Combine(repo, ".ai", "concepts.md"), "# Concepts");
        File.WriteAllText(Path.Combine(repo, ".ai", "02-build.md"), "# Build");
        File.WriteAllText(Path.Combine(repo, ".ai", "adoption-map.md"), "# AI adoption map");
        File.WriteAllText(Path.Combine(repo, ".ai", "01-specify.md"), "# Specify");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["ai"], cancellationToken: TestContext.Current.CancellationToken);

        var ai = Assert.Single(tree.Roots);
        Assert.Equal("AI", ai.Label);
        Assert.Equal(
            ["adoption-map.md", "01-specify.md", "02-build.md", "concepts.md"],
            ai.Children.Select(node => node.Path));
    }

    [Fact]
    public async Task Builds_instruction_roots_from_agent_folders_and_all_files()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".github", "workflows"));
        Directory.CreateDirectory(Path.Combine(repo, ".claude", "rules"));
        Directory.CreateDirectory(Path.Combine(repo, ".agents", "guides"));
        File.WriteAllText(Path.Combine(repo, ".github", "copilot-instructions.md"), "# Copilot");
        File.WriteAllText(Path.Combine(repo, ".github", "workflows", "ci.yml"), "name: CI");
        File.WriteAllText(Path.Combine(repo, ".claude", "rules", "style.md"), "# Style");
        File.WriteAllText(Path.Combine(repo, ".agents", "guides", "coding.txt"), "Code well");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["instructions"], cancellationToken: TestContext.Current.CancellationToken);

        var instructions = Assert.Single(tree.Roots);
        Assert.Equal([".github", ".claude", ".agent"], instructions.Children.Select(node => node.Label));
        var github = instructions.Children.Single(node => node.Path == ".github");
        var agent = instructions.Children.Single(node => node.Path == ".agent");
        Assert.Contains(github.Children.Single(node => node.Path == ".github/workflows").Children, node => node.Path == ".github/workflows/ci.yml");
        Assert.Contains(agent.Children.Single(node => node.Path == ".agent/guides").Children, node => node.Path == ".agent/guides/coding.txt");
    }

    /// <summary>
    /// The menu walked <c>.claude/</c> whole, so every Claude Code worktree under
    /// it — each a full checkout, build output and dependencies included — was
    /// listed file by file. With a few hundred of them the load ran for minutes,
    /// and every area's menu, loaded in the same pass, sat on its skeleton. The
    /// menu skips what discovery skips.
    /// </summary>
    [Fact]
    public async Task Skips_claude_worktrees_and_build_output_in_the_instruction_folders()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".claude", "rules"));
        Directory.CreateDirectory(Path.Combine(repo, ".claude", "worktrees", "feature", "src"));
        Directory.CreateDirectory(Path.Combine(repo, ".claude", "skills", "run", "node_modules", "pkg"));
        Directory.CreateDirectory(Path.Combine(repo, ".github", "obj"));
        File.WriteAllText(Path.Combine(repo, ".claude", "rules", "style.md"), "# Style");
        File.WriteAllText(Path.Combine(repo, ".claude", "worktrees", "feature", "src", "app.cs"), "class App;");
        File.WriteAllText(Path.Combine(repo, ".claude", "skills", "run", "SKILL.md"), "# Run");
        File.WriteAllText(Path.Combine(repo, ".claude", "skills", "run", "node_modules", "pkg", "README.md"), "# Pkg");
        File.WriteAllText(Path.Combine(repo, ".github", "obj", "cache.json"), "{}");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["instructions"], cancellationToken: TestContext.Current.CancellationToken);

        var paths = Flatten(Assert.Single(tree.Roots).Children).Select(node => node.Path).ToList();
        Assert.Contains(".claude/rules/style.md", paths);
        Assert.Contains(".claude/skills/run/SKILL.md", paths);
        Assert.DoesNotContain(paths, path => path.StartsWith(".claude/worktrees", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(paths, path => path.Contains("node_modules", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(paths, path => path.StartsWith(".github/obj", StringComparison.OrdinalIgnoreCase));

        static IEnumerable<DevbookMenuNode> Flatten(IEnumerable<DevbookMenuNode> nodes) =>
            nodes.SelectMany(node => new[] { node }.Concat(Flatten(node.Children)));
    }

    /// <summary>
    /// The menu built its roots out of folders, so a file sitting at the root had
    /// no row: CLAUDE.md was discovered, listed in the loading comparison, and
    /// impossible to open from the menu that is supposed to reach it.
    /// </summary>
    [Fact]
    public async Task Offers_the_root_instruction_files_beside_the_folders()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".github"));
        File.WriteAllText(Path.Combine(repo, ".github", "copilot-instructions.md"), "# Copilot");
        File.WriteAllText(Path.Combine(repo, "CLAUDE.md"), "# Claude");
        File.WriteAllText(Path.Combine(repo, "AGENTS.md"), "# Agents");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["instructions"], cancellationToken: TestContext.Current.CancellationToken);

        var instructions = Assert.Single(tree.Roots);

        var claude = Assert.Single(instructions.Children, node => node.Path == "CLAUDE.md");
        Assert.Equal(DevbookMenuNodeKind.File, claude.Kind);
        Assert.True(claude.Available);
        Assert.Empty(claude.Children);

        Assert.Contains(instructions.Children, node => node.Path == "AGENTS.md");

        // The folders are the structure; the loose files read as a footnote to it.
        Assert.Equal(
            [".github", ".claude", ".agent", "CLAUDE.md", "AGENTS.md"],
            instructions.Children.Select(node => node.Path));
    }

    [Fact]
    public async Task Offers_no_row_for_a_root_file_that_is_not_there()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".github"));
        File.WriteAllText(Path.Combine(repo, "CLAUDE.md"), "# Claude");

        var settings = NewSettingsStore();
        ConfigureRepository(settings, repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings)).LoadAsync(["instructions"], cancellationToken: TestContext.Current.CancellationToken);

        var instructions = Assert.Single(tree.Roots);

        Assert.Contains(instructions.Children, node => node.Path == "CLAUDE.md");
        Assert.DoesNotContain(instructions.Children, node => node.Path == "AGENTS.md");
    }
    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private GitHubSettingsStore NewSettingsStore()
    {
        var path = Path.Combine(TempDir(), "github.json");
        return new GitHubSettingsStore(path);
    }

    private string TempDir()
    {
        var temp = new TemporaryDirectory("devbook-menu-tests");
        _temps.Add(temp);
        return temp.Path;
    }

    private static void ConfigureRepository(GitHubSettingsStore settings, string repo)
    {
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        settings.SetRepositories(repositories);
        settings.SetCloneDirectory("backlog", repo);
    }
}
