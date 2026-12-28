using Backlog.Mobile.UI.Components;
using Backlog.Mobile.UI.Components.Notifications;
using Backlog.Modules.Notifications.Contracts;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>A page that reloads while a phone screen closes cancels the script call that lets
/// its gesture or watch go. The reference the script held is still released.</summary>
/// <remarks>Each component is disposed directly, because <c>DisposeComponentsAsync</c> does
/// not surface a cancelled disposal.</remarks>
public sealed class CancelledPhoneScriptCallTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public Task A_cancelled_lifecycle_watch_teardown_releases_its_reference() =>
        AssertReleasesItsReferenceAsync<LifecycleBridge>("inbox", "lifecycle.js", "watch");

    [Fact]
    public Task A_cancelled_pull_gesture_teardown_releases_its_reference() =>
        AssertReleasesItsReferenceAsync<Inbox>("inbox", "pull-refresh.js", "attach");

    [Fact]
    public Task A_cancelled_swipe_gesture_teardown_releases_its_reference() =>
        AssertReleasesItsReferenceAsync<NotificationPager>("notifications", "swipe-pager.js", "attach");

    private static async Task AssertReleasesItsReferenceAsync<TComponent>(string route, string script, string arming)
        where TComponent : IComponent, IAsyncDisposable
    {
        var notifications = new ScriptedNotificationService();
        notifications.Publish(TestNotifications.Question("Approve it?", Now.AddMinutes(-5)), Now.AddMinutes(-1));
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), notifications: notifications);
        var module = host.JSInterop.SetupModule($"./_content/Backlog.Mobile.UI/{script}");
        module.Mode = JSRuntimeMode.Loose;
        var held = module.SetupModule(arming, _ => true);
        held.SetupVoid("dispose").SetException(new TaskCanceledException("The page is reloading."));
        var app = host.Open(route);
        app.WaitForAssertion(() => Assert.Single(module.Invocations[arming]));
        dynamic reference = Assert.Single(Assert.Single(module.Invocations[arming]).Arguments.OfType<IDisposable>());
        var component = app.FindComponent<TComponent>().Instance;

        await app.InvokeAsync(() => component.DisposeAsync().AsTask());

        Assert.Single(held.Invocations["dispose"]);
        // A released reference refuses to give its component.
        Assert.Throws<ObjectDisposedException>(() => (object)reference.Value);
    }
}
