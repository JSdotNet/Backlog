using System.Xml.Linq;
using Backlog.Desktop.UI.Shell;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The header's Dev PCs link (local ADR 0103 §8): with a launcher, a click asks it to open the
/// app or its install page; without one, as in the browser harness, it is a plain link to the
/// install page that opens in a tab of its own.
/// </summary>
public sealed class DevPcsLinkTests
{
    [Fact]
    public void Without_a_launcher_the_link_is_the_install_page_in_a_new_tab()
    {
        using var context = new BunitContext();

        var link = context.Render<DevPcsLink>().Find("[data-testid='dev-pcs-link']");

        Assert.Equal("Dev PCs", link.TextContent.Trim());
        Assert.Equal(DevPcsLinks.InstallPage, link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Contains("noopener", link.GetAttribute("rel"), StringComparison.Ordinal);
    }

    [Fact]
    public void With_a_launcher_a_click_asks_it_to_open_dev_pcs()
    {
        using var context = new BunitContext();
        var launcher = new RecordingLauncher();
        context.Services.AddSingleton<IDevPcsLauncher>(launcher);

        context.Render<DevPcsLink>().Find("[data-testid='dev-pcs-link']").Click();

        Assert.Equal(1, launcher.Opens);
    }

    /// <summary>The scheme Backlog opens is the one Dev PCs' package registers; a rename on
    /// either side alone would send every click to the install page.</summary>
    [Fact]
    public void The_link_opens_the_scheme_dev_pcs_registers()
    {
        var manifest = XDocument.Load(Path.Combine(
            RepositoryRoot.Root.FullName, "src", "App", "Backlog.DevPcs", "Platforms", "Windows", "Package.appxmanifest"));
        var registered = manifest.Descendants()
            .Where(element => element.Name.LocalName == "Protocol")
            .Select(element => element.Attribute("Name")?.Value);

        Assert.Contains(new Uri(DevPcsLinks.App).Scheme, registered);
    }

    private sealed class RecordingLauncher : IDevPcsLauncher
    {
        public int Opens { get; private set; }

        public Task<DevPcsLaunch> OpenAsync(CancellationToken cancellationToken = default)
        {
            Opens++;
            return Task.FromResult(DevPcsLaunch.App);
        }
    }
}
