extern alias DesktopHarness;
extern alias MobileHarness;

using System.Runtime.Versioning;
using System.Text.RegularExpressions;

using Backlog.Infrastructure.GitHub;
using Backlog.Mobile.UI.AppUpdate;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// That no host this project starts can send to GitHub or start <c>gh</c>, on a machine
/// where either would work. <see cref="HarnessWorkspaceTests"/> asks the same of the one
/// harness that is not an <see cref="IsolatedHarnessFactory{TEntryPoint}"/>.
/// </summary>
public sealed class GitHubIsolationTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-github-isolation");

    public void Dispose() => _temp.Dispose();

    /// <summary>The desktop harness over GitHub settings of the test's own: the file the
    /// harness names is shared by every host in this process, and a token written there
    /// would reach hosts other classes are running.</summary>
    private sealed class DesktopHost(string settingsPath) : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override void ConfigureHarness(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services => services.AddSingleton(_ => new GitHubSettingsStore(settingsPath)));
    }

    private sealed class MobileHost : IsolatedHarnessFactory<MobileHarness::Program>;

    [Fact]
    public async Task The_desktop_harness_refuses_every_github_call_even_with_a_token()
    {
        await using var harness = new DesktopHost(_temp.Combine("github.settings.json"));

        await AssertGitHubIsRefusedAsync(harness.Services);
    }

    [Fact]
    public async Task The_maui_shaped_container_refuses_every_github_call_even_with_a_token()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head's container and its DPAPI credential store are Windows-only.");
            return;
        }

        await using var provider = BuildMauiShaped();

        await AssertGitHubIsRefusedAsync(provider);
    }

    /// <summary>The mobile harness composes nothing that calls GitHub, which is why the
    /// isolation leaves it alone.</summary>
    [Fact]
    public void The_mobile_harness_composes_no_github_client()
    {
        using var harness = new MobileHost();

        var registered = harness.Services.GetRequiredService<IServiceProviderIsService>();

        Assert.False(registered.IsService(typeof(ResolvingGitHubTransport)));
        Assert.False(registered.IsService(typeof(GitHubApkUpdateCheck)));
    }

    /// <summary><c>UnreplacedHarness</c> is the one exception: it keeps the harness's own
    /// workspace store, so it applies the isolation itself and its test asserts it.</summary>
    [Fact]
    public void Every_harness_factory_in_this_project_is_an_isolated_one()
    {
        var unisolated = typeof(GitHubIsolationTests).Assembly.GetTypes()
            .Where(type => DerivesFrom(type, typeof(WebApplicationFactory<>)))
            .Where(type => type != typeof(IsolatedHarnessFactory<>) && !DerivesFrom(type, typeof(IsolatedHarnessFactory<>)))
            .Select(type => type.FullName);

        Assert.Equal([$"{typeof(HarnessWorkspaceTests).FullName}+UnreplacedHarness"], unisolated);
        Assert.Empty(CallsInThisProject(@"\bnew\s+(WebApplicationFactory)<"));
    }

    /// <summary>Read from the source, because a container composed in a test is no type
    /// that reflection could find.</summary>
    [Fact]
    public void Only_the_maui_shaped_container_composes_github_by_hand()
    {
        const string composer = "MauiDesktopCompositionTests.cs";

        Assert.Equal([$"{composer}: AddDesktopComposition"], CallsInThisProject(@"\b(AddDesktopComposition|AddGitHub)\("));
        Assert.Matches(
            @"IServiceCollection MauiShapedServices\(string appData\)\s*\{(?s:(?!\n    \}).)*\bAddDesktopComposition\(",
            File.ReadAllText(Path.Combine(ProjectFolder, composer)));
    }

    private static string ProjectFolder => RepositoryRoot.Directory("tests", "Backlog.HostComposition.UnitTests");

    /// <summary>Each match of <paramref name="pattern"/> in this project's source, as its
    /// file and the pattern's first group.</summary>
    private static IEnumerable<string> CallsInThisProject(string pattern) =>
        Directory.EnumerateFiles(ProjectFolder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(Path.GetRelativePath(ProjectFolder, file)))
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), pattern)
                .Select(match => $"{Path.GetRelativePath(ProjectFolder, file)}: {match.Groups[1].Value}"));

    [SupportedOSPlatform("windows")]
    private ServiceProvider BuildMauiShaped() =>
        MauiDesktopCompositionTests.MauiShapedServices(_temp.Path).BuildServiceProvider();

    /// <summary>Identity first, so a host that is not isolated fails before the send and
    /// the token never leaves the machine.</summary>
    private static async Task AssertGitHubIsRefusedAsync(IServiceProvider services)
    {
        var transport = IsolatedGitHub.AssertIn(services).Transport;
        var cancellationToken = TestContext.Current.CancellationToken;

        // Before the token, because a configured token alone counts as a connection.
        Assert.False((await transport.DescribeAsync(cancellationToken)).IsConnected);

        var settings = services.GetRequiredService<GitHubSettingsStore>();
        settings.AddRepository(new GitHubRepositoryRef("demo", "octo", "demo"));
        settings.SetRepositoryToken("demo", "ghp_test");
        Assert.True(settings.Current.HasAnyCredential);

        var refused = await Assert.ThrowsAsync<GitHubException>(
            () => transport.SendAsync(HttpMethod.Get, "repos/octo/demo", cancellationToken: cancellationToken));

        Assert.Equal(IsolatedGitHub.Refusal, Assert.IsType<HttpRequestException>(refused.InnerException).Message);
    }

    private static bool DerivesFrom(Type type, Type openGeneric)
    {
        for (var parent = type.BaseType; parent is not null; parent = parent.BaseType)
        {
            if (parent.IsGenericType && parent.GetGenericTypeDefinition() == openGeneric) return true;
        }

        return false;
    }

    private static bool IsBuildOutput(string relativePath) =>
        relativePath.Split(Path.DirectorySeparatorChar)[0] is "bin" or "obj";
}
