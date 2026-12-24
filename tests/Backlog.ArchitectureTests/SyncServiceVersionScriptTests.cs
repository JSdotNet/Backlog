using System.Diagnostics;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// <c>build/Get-SyncServiceVersion.ps1 -Side wanted</c> names the commit the sync service should be
/// running: the newest one that touches what the service is built from
/// (<c>docs/deployment/sync.md</c>, "Run from the System tools pane").
///
/// <para>Run through <c>pwsh</c>, over a temporary git repository that holds this repository's own
/// project files, so the reference graph is the real one and the history is the test's.</para>
/// </summary>
public sealed class SyncServiceVersionScriptTests : IDisposable
{
    private const string Host = "src/App/Backlog.Sync.Api";

    private static readonly Lazy<bool> PwshInstalled = new(StartsPwsh);

    private readonly TemporaryDirectory _repository = new("sync-service-version");

    public void Dispose() => _repository.Dispose();

    [Theory]
    [InlineData("src/App/Backlog.Sync.Api")]
    [InlineData("src/Aspire/Backlog.Aspire.ServiceDefaults")]
    [InlineData("src/Modules/Sync/Backlog.Modules.Sync")]
    [InlineData("src/Modules/Sync/Backlog.Modules.Sync.Contracts")]
    [InlineData("src/Infrastructure/Backlog.Infrastructure.Cosmos")]
    [InlineData("src/Core/Backlog.SharedKernel")]
    public void A_commit_to_a_project_the_service_is_built_from_moves_the_version(string project)
    {
        StartHistory();

        var commit = Commit($"{project}/Changed.cs");

        Assert.Equal(commit, WantedVersion());
    }

    [Theory]
    [InlineData("infra/sync/main.bicep")]
    [InlineData("azure.yaml")]
    [InlineData("Directory.Build.props")]
    [InlineData("Directory.Packages.props")]
    [InlineData("global.json")]
    [InlineData("nuget.config")]
    public void A_commit_to_what_the_deploy_reads_beside_the_projects_moves_the_version(string file)
    {
        StartHistory();

        var commit = Commit(file);

        Assert.Equal(commit, WantedVersion());
    }

    [Theory]
    [InlineData("docs/deployment/sync.md")]
    [InlineData("src/App/Backlog.Desktop/Changed.cs")]
    [InlineData("src/Modules/Sync/Backlog.Modules.Sync.Adapters/Changed.cs")]
    public void A_commit_to_nothing_the_service_is_built_from_leaves_the_version(string file)
    {
        var first = StartHistory();

        Commit(file);

        Assert.Equal(first, WantedVersion());
    }

    [Fact]
    public void A_project_the_host_starts_to_reference_counts_without_a_change_to_the_script()
    {
        StartHistory();
        Write("src/Core/Backlog.Added/Backlog.Added.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        AddReferenceToHost(@"..\..\Core\Backlog.Added\Backlog.Added.csproj");
        Commit($"{Host}/Changed.cs");

        var commit = Commit("src/Core/Backlog.Added/Changed.cs");

        Assert.Equal(commit, WantedVersion());
    }

    /// <summary>The first commit: the scripts and every project file under <c>src</c>, so it touches
    /// everything the service is built from.</summary>
    /// <returns>The commit as the script prints one.</returns>
    private string StartHistory()
    {
        foreach (var file in Repository.ProjectsUnder("src")
                     .Concat(new DirectoryInfo(Path.Combine(Repository.Root.FullName, "build")).EnumerateFiles("*.ps1")))
        {
            Write(Repository.RelativePath(file), File.ReadAllText(file.FullName));
        }

        Git("init", "--quiet");
        return Commit("README.md");
    }

    /// <summary>Changes <paramref name="file"/>, commits everything written so far, and moves the
    /// remote's main there, as a fetch would.</summary>
    /// <returns>The commit as the script prints one.</returns>
    private string Commit(string file)
    {
        Write(file, Guid.NewGuid().ToString());
        Git("add", "--all");
        Git("-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false",
            "commit", "--quiet", "--no-verify", "--message", $"Change {file}");
        Git("update-ref", "refs/remotes/origin/main", "HEAD");

        return Git("rev-parse", "HEAD")[..7];
    }

    private void AddReferenceToHost(string include)
    {
        var path = _repository.Combine(Host, "Backlog.Sync.Api.csproj");
        var project = XDocument.Load(path);
        project.Root!.Add(new XElement("ItemGroup", new XElement("ProjectReference", new XAttribute("Include", include))));
        project.Save(path);
    }

    private void Write(string file, string content)
    {
        var path = _repository.Combine(file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>The endpoint's scheme is one no client speaks, so the script's question to the deployed
    /// service fails at once and never reaches the network or <c>az</c>.</summary>
    private string WantedVersion()
    {
        Assert.SkipUnless(PwshInstalled.Value, "PowerShell 7 (pwsh) is not installed.");

        return Run("pwsh", "-NoProfile", "-NonInteractive", "-File", _repository.Combine("build", "Get-SyncServiceVersion.ps1"),
            "-Side", "wanted", "-NoFetch", "-Endpoint", "unreachable://sync");
    }

    private string Git(params string[] arguments) => Run("git", arguments);

    private string Run(string command, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(command, arguments)
        {
            WorkingDirectory = _repository.Path,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        // A test run started from a git hook inherits these, and git would then write to that
        // repository instead of the temporary one.
        foreach (var variable in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR" })
        {
            startInfo.Environment.Remove(variable);
        }

        using var process = Process.Start(startInfo)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"{command} exited {process.ExitCode}: {error.GetAwaiter().GetResult()}");
        return output.Trim();
    }

    private static bool StartsPwsh()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("pwsh", "-NoProfile -Command exit")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });

            process?.WaitForExit(30_000);
            return process is { ExitCode: 0 };
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
