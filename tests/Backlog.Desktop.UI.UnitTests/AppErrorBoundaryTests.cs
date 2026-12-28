using Backlog.Modules.Repositories.GitHub;
using Backlog.UI.Components.AppUpdate;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What happens to a page that throws, driven through the layout that mounts
/// the boundary — because the point is the composition: the page goes, the
/// footer stays, and the footer is where the Report issue dialog lives.
///
/// <para>Before this boundary existed, an exception here reached the renderer's
/// own handler, which in the WebView draws the framework's banner and then stops
/// listening to the page altogether. Nothing below could be tested because
/// nothing below could run. Every assertion here is therefore on state the
/// boundary keeps alive.</para>
/// </summary>
public sealed class AppErrorBoundaryTests
{
    [Fact]
    public void A_page_that_throws_is_replaced_by_the_error_state_and_the_footer_stays()
    {
        using var host = Open();

        host.Layout.Find("[data-testid='page-throw']").Click();

        var state = host.Layout.Find("[data-testid='app-error-state']");
        Assert.Equal("alert", state.GetAttribute("role"));
        Assert.Contains("Something went wrong", state.TextContent);
        Assert.Contains("InvalidOperationException: The page threw.", host.Layout.Find("[data-testid='app-error-message']").TextContent);

        Assert.Empty(host.Layout.FindAll("[data-testid='page']"));
        Assert.NotNull(host.Layout.Find("[data-testid='app-footer']"));
        Assert.NotNull(host.Layout.Find("[data-testid='feedback-button']"));
    }

    [Fact]
    public void Try_again_renders_the_page_once_more()
    {
        using var host = Open();

        host.Layout.Find("[data-testid='page-throw']").Click();
        host.Layout.Find("[data-testid='app-error-retry']").Click();

        Assert.NotNull(host.Layout.Find("[data-testid='page']"));
        Assert.Empty(host.Layout.FindAll("[data-testid='app-error-state']"));
    }

    /// <summary>
    /// The case an error boundary has to be careful with: a page that fails
    /// while rendering fails again on every attempt. Trying again is allowed to
    /// land back here; it is not allowed to take the app down.
    /// </summary>
    [Fact]
    public void A_page_that_throws_while_rendering_lands_back_on_the_error_state_after_trying_again()
    {
        using var host = Open(throwOnRender: true);

        Assert.NotNull(host.Layout.Find("[data-testid='app-error-state']"));

        host.Layout.Find("[data-testid='app-error-retry']").Click();

        Assert.NotNull(host.Layout.Find("[data-testid='app-error-state']"));
        Assert.NotNull(host.Layout.Find("[data-testid='app-footer']"));
    }

    [Fact]
    public void Report_issue_opens_the_feedback_dialog_written_up_from_the_exception()
    {
        using var host = Open();

        host.Layout.Find("[data-testid='page-throw']").Click();
        host.Layout.Find("[data-testid='app-error-report']").Click();

        var dialog = host.Layout.Find("[data-testid='feedback-dialog']");
        Assert.NotNull(dialog);

        Assert.Equal(
            "Unhandled error: InvalidOperationException: The page threw.",
            host.Layout.Find("[data-testid='feedback-title-input']").GetAttribute("value"));

        // The library's TextArea writes its value as the element's value, not its
        // content — see TextAreaValueTests.
        var details = host.Layout.Find("[data-testid='feedback-details-input']").GetAttribute("value") ?? string.Empty;
        Assert.Contains("System.InvalidOperationException: The page threw.", details);
        Assert.Contains("- Version: `1.2.3`", details);

        // The error state stays behind the dialog: closing the dialog without
        // filing must not lose the way back to the page.
        Assert.NotNull(host.Layout.Find("[data-testid='app-error-state']"));
    }

    /// <summary>The report's "When" is the moment the page threw, read from the host's clock
    /// (app-defaults ADR 0007), not the moment the report is written.</summary>
    [Fact]
    public void The_report_carries_the_moment_of_the_error_from_the_injected_clock()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero));
        using var host = Open(time: time);

        host.Layout.Find("[data-testid='page-throw']").Click();
        time.Advance(TimeSpan.FromHours(1));
        host.Layout.Find("[data-testid='app-error-report']").Click();

        var details = host.Layout.Find("[data-testid='feedback-details-input']").GetAttribute("value") ?? string.Empty;
        Assert.Contains("- When: 2026-03-04 05:06:07 UTC", details);
    }

    /// <summary>A page can fail while its window closes, when the window's services can no longer be asked
    /// for anything. The boundary still reports the page's own error instead of failing on its own.</summary>
    [Fact]
    public void A_page_that_throws_once_the_windows_services_are_gone_is_still_caught()
    {
        var windowClosed = false;
        using var host = Open(clock: () => windowClosed ? throw new ObjectDisposedException(nameof(IServiceProvider)) : TimeProvider.System);

        windowClosed = true;
        host.Layout.Find("[data-testid='page-throw']").Click();

        Assert.Contains("InvalidOperationException: The page threw.", host.Layout.Find("[data-testid='app-error-message']").TextContent);
    }

    [Fact]
    public void Go_to_Home_leaves_the_failed_route_and_renders_the_page_again()
    {
        using var host = Open();
        var navigation = host.Context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/settings");

        host.Layout.Find("[data-testid='page-throw']").Click();
        host.Layout.Find("[data-testid='app-error-home']").Click();

        Assert.Equal(navigation.BaseUri, navigation.Uri);
        Assert.NotNull(host.Layout.Find("[data-testid='page']"));
        Assert.Empty(host.Layout.FindAll("[data-testid='app-error-state']"));
    }

    /// <summary>A popped-out window never becomes a second main window (local ADR 0098 §5), whether
    /// its head named it by a key or, as in a harness tab, only its address says so.</summary>
    [Theory]
    [InlineData("window-1")]
    [InlineData(null)]
    public void A_popped_out_window_offers_no_way_home_and_tries_again_at_its_own_address(string? windowKey)
    {
        using var host = Open(address: "window/devbook?scope=docs", windowKey: windowKey);
        var navigation = host.Context.Services.GetRequiredService<NavigationManager>();
        var address = navigation.Uri;

        host.Layout.Find("[data-testid='page-throw']").Click();

        Assert.Empty(host.Layout.FindAll("[data-testid='app-error-home']"));
        Assert.NotNull(host.Layout.Find("[data-testid='app-error-report']"));

        host.Layout.Find("[data-testid='app-error-retry']").Click();

        Assert.Equal(address, navigation.Uri);
        Assert.NotNull(host.Layout.Find("[data-testid='page']"));
        Assert.Empty(host.Layout.FindAll("[data-testid='app-error-state']"));
    }

    private static LayoutHost Open(bool throwOnRender = false, TimeProvider? time = null, string address = "", string? windowKey = null, Func<TimeProvider>? clock = null)
    {
        var context = new BunitContext();
        if (clock is not null)
        {
            context.Services.AddTransient(_ => clock());
        }

        if (time is not null)
        {
            context.Services.AddSingleton(time);
        }

        // The feedback dialog moves focus into itself when it opens; nothing here
        // is about that.
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var temp = new TemporaryDirectory("backlog-error-boundary");
        var root = temp.Path;

        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features.json"));

        context.Services.AddSingleton<IAppUpdateService>(new UnsupportedAppUpdateService(currentVersion: "1.2.3"));
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton(new FeedbackReporter(new GitHubIssueFiling(
            new GitHubIntegration(
                new GitHubSettingsStore(Path.Combine(root, "github.json")),
                new StubGitHubClient(),
                new StubProbe()))));
        context.Services.AddSingleton<FeedbackReportChannel>();

        context.Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        var layout = context.Render<MainLayout>(parameters =>
        {
            parameters.Add(
                l => l.Body,
                builder =>
                {
                    builder.OpenComponent<ThrowingPage>(0);
                    builder.AddComponentParameter(1, nameof(ThrowingPage.ThrowOnRender), throwOnRender);
                    builder.CloseComponent();
                });
            if (windowKey is not null) parameters.AddCascadingValue(SurfaceWindowRoute.WindowKeyCascade, windowKey);
        });

        return new LayoutHost(context, layout, temp);
    }

    private sealed record LayoutHost(BunitContext Context, IRenderedComponent<MainLayout> Layout, TemporaryDirectory Temp) : IDisposable
    {
        public void Dispose()
        {
            Context.Dispose();
            Temp.Dispose();
        }
    }

    /// <summary>A page with one button, which throws — or a page that throws
    /// before it has a button at all.</summary>
    private sealed class ThrowingPage : ComponentBase
    {
        [Parameter]
        public bool ThrowOnRender { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (ThrowOnRender)
            {
                throw new InvalidOperationException("The page threw while rendering.");
            }

            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "data-testid", "page");
            builder.OpenElement(2, "button");
            builder.AddAttribute(3, "type", "button");
            builder.AddAttribute(4, "data-testid", "page-throw");
            builder.AddAttribute(5, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, Throw));
            builder.AddContent(6, "Throw");
            builder.CloseElement();
            builder.CloseElement();
        }

        private static void Throw() => throw new InvalidOperationException("The page threw.");
    }
}
