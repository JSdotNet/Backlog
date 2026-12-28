using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Extensions;
using Backlog.Modules.Factory.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Factory's page as the Devbook's supplied tab, for a test of the pane or of the shell
/// around it: the real tab over the real use cases, reading a committed file every repository
/// answers with.
/// </summary>
internal static class FactoryTabTestServices
{
    /// <summary>Supplies the tab. Its flag stays as the host has it: off by default.</summary>
    public static CommittedFactoryConfigurations AddFactoryPage(this IServiceCollection services)
    {
        var configurations = new CommittedFactoryConfigurations();
        services.AddFactoryTab();
        services.AddFactoryUseCases();
        services.AddSingleton<IFactoryConfigurations>(configurations);
        return configurations;
    }

    /// <summary>Switches the Factory on or off in a composed host.</summary>
    public static void SetFactory(this IServiceProvider services, bool on) =>
        _ = ((AppFeatureSettingsStore)services.GetRequiredService<IAppFeatureSettings>()).SetEnabled(FactoryFeatures.Factory, on);

    /// <summary>Turns every devbook folder of the one configured repository off, so it has
    /// nothing to browse.</summary>
    public static void LeaveNoDevbookFolder(this IServiceProvider services)
    {
        var settings = services.GetRequiredService<GitHubSettingsStore>();
        var repository = Assert.Single(settings.Current.Repositories);
        foreach (var folder in repository.DevbookFolders)
        {
            Assert.IsType<Ok>(settings.SetDevbookFolder(repository.Alias, folder.Key, enabled: false, folder.Path).Value);
        }
    }
}

/// <summary>Every repository commits the default lanes in its clone. Counts the reads.</summary>
internal sealed class CommittedFactoryConfigurations : IFactoryConfigurations
{
    private int _reads;

    public int Reads => Volatile.Read(ref _reads);

    public Task<FactoryConfigurationRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _reads);
        return Task.FromResult(new FactoryConfigurationRead(
            repositoryAlias,
            FactoryConfigurationSource.Clone,
            FactoryContractResources.DefaultLanes,
            "0123456789",
            null,
            [],
            null,
            null,
            null));
    }

    public Task<FactorySaveResult> SaveAsync(string repositoryAlias, string configuration, string by, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<FactoryExportResult> ExportAsync(string repositoryAlias, string by, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<FactoryConfigurationRead> DiscardDraftAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
