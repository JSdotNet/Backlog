using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Pressing a tab of the pane's section strip the way a reader does. The pane opens
/// on its first visible tab, Architecture, so a test that reads another section
/// presses that section's tab first rather than relying on the strip's order.
/// </summary>
internal static class DevbookPaneSectionTabs
{
    /// <summary>Presses the tab of the section keyed <paramref name="sectionKey"/>
    /// once the strip has drawn it, waits for the strip to show it pressed, and
    /// hands the pane back.</summary>
    public static IRenderedComponent<DevbookPane> OpenSection(this IRenderedComponent<DevbookPane> pane, string sectionKey)
    {
        var tab = $"#tab-{sectionKey}";
        pane.WaitForElement(tab);

        // Found and pressed in one dispatch: the pane is still loading its folders,
        // and a render between the two would leave the click on a stale handler.
        pane.InvokeAsync(() => pane.Find(tab).Click()).GetAwaiter().GetResult();
        pane.WaitForAssertion(() => Assert.Equal("true", pane.Find(tab).GetAttribute("aria-selected")));
        return pane;
    }
}
