using System.Net;
using System.Text;

using Backlog.Modules.Sync.Adapters;
using Backlog.Mobile.UI.Components;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Tasks;
using Backlog.UI.Components.AppUpdate;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The whole app as the hosts render it — the Router, the layout and whichever
/// page the address names — over a sync service that answers pairing from a
/// script and the inbox from a <see cref="ScriptedInboxService"/>.
/// </summary>
internal sealed class ShellHost : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly ScriptedSyncHandler _handler;

    private ShellHost(
        IDeviceCredentialStore credentials,
        Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>>? pair,
        ScriptedInboxService? inbox,
        IDeviceStore? store,
        TimeProvider? clock,
        ScriptedTaskService? tasks = null,
        ITaskViewStore? taskView = null,
        IAppUpdateService? updates = null,
        ScriptedNotificationService? notifications = null,
        ScriptedEventService? events = null,
        Action<IServiceCollection>? configure = null)
    {
        Inbox = inbox ?? new ScriptedInboxService();
        Tasks = tasks ?? new ScriptedTaskService();
        Notifications = notifications ?? new ScriptedNotificationService();
        Events = events ?? new ScriptedEventService();
        _handler = new ScriptedSyncHandler(pair, Inbox, Tasks, Notifications, Events);
        Credentials = credentials;

        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        if (clock is not null) _context.Services.AddSingleton(clock);
        _context.Services.AddSingleton<ISharedContentReceiver>(Share);
        Speech.Settings = SpeechSettings;
        _context.Services.AddSingleton<ISpeechTranscriber>(Speech);
        _context.Services.AddSingleton<ISpeechSettingsStore>(SpeechSettings);
        _context.Services.AddSingleton<Backlog.Mobile.UI.Notifications.INotificationFilterStore>(NotificationFilters);
        _context.Services.AddSingleton<IAttachmentPicker>(Picker);
        _context.Services.AddSingleton<IMeetingRecorder>(MeetingRecorder);
        _context.Services.AddSingleton<IFreeSpace>(FreeSpace);
        _context.Services.AddSingleton(credentials);
        _context.Services.AddSingleton(new CloudSyncClient(
            new HttpClient(_handler) { BaseAddress = new Uri("https://sync.test") }));
        _context.Services.AddSingleton(new DevicePairingClient(
            new HttpClient(_handler) { BaseAddress = new Uri("https://sync.test") },
            credentials));
        // Before AddMobileShell, whose unsupported service is only a default.
        if (updates is not null) _context.Services.AddSingleton(updates);
        _context.Services.AddMobileShell();
        _context.Services.AddTestDeviceOutbox(store, taskView);
        configure?.Invoke(_context.Services);
    }

    /// <summary>Another app sharing into this one, triggered by hand.</summary>
    public TestSharedContentReceiver Share { get; } = new();

    /// <summary>The device's recogniser, finished by hand. It has none until a
    /// test says it has, so the mic never takes a turn while a test is reading
    /// the markup around it.</summary>
    public ScriptedSpeechTranscriber Speech { get; } = new();

    /// <summary>The phone's Dictation setting, which the Settings sheet writes and
    /// <see cref="Speech"/> reads at the start of every turn.</summary>
    public InMemorySpeechSettingsStore SpeechSettings { get; } = new();

    /// <summary>The Notifications tab's filter choices as this device keeps them; set before
    /// opening the tab to play a choice made in an earlier launch.</summary>
    public Backlog.Mobile.UI.Notifications.InMemoryNotificationFilterStore NotificationFilters { get; } = new();

    /// <summary>What the Note page's and the capture sheet's attach buttons hand back.</summary>
    public TestAttachmentPicker Picker { get; } = new();

    /// <summary>The Note page's meeting recorder, driven by hand: it records, and a stop
    /// writes the parts it is given into the recordings folder.</summary>
    public ScriptedMeetingRecorder MeetingRecorder { get; } = new();

    /// <summary>The phone's free space as the recording sees it: plenty unless a test says not.</summary>
    public FakeFreeSpace FreeSpace { get; } = new();

    public IDeviceCredentialStore Credentials { get; }

    /// <summary>The service's side of the inbox: what it holds, whether it
    /// answers, and every capture that reached it.</summary>
    public ScriptedInboxService Inbox { get; }

    public int InboxRequests => Inbox.Requests;

    /// <summary>The service's side of the task feed.</summary>
    public ScriptedTaskService Tasks { get; }

    /// <summary>The service's side of the notification feed and its replies.</summary>
    public ScriptedNotificationService Notifications { get; }

    /// <summary>The service's side of the knowledge event feed.</summary>
    public ScriptedEventService Events { get; }

    public NavigationManager Navigation => _context.Services.GetRequiredService<NavigationManager>();

    /// <summary>The JavaScript calls the app made, such as moving the focus.</summary>
    public BunitJSInterop JSInterop => _context.JSInterop;

    public DeviceOutbox Outbox => _context.Services.GetRequiredService<DeviceOutbox>();

    public T Service<T>() where T : notnull => _context.Services.GetRequiredService<T>();

    /// <summary>
    /// Makes a capture the way the phone's quick capture does — straight into the
    /// outbox, which keeps it and starts sending it — on <paramref name="app"/>'s
    /// render thread, so the Inbox redraws from the outbox's change as it would.
    /// The Inbox itself has no field to type one into.
    /// </summary>
    public void Capture(IRenderedComponent<Routes> app, string title)
    {
        var capture = CaptureOutboxKind.Create(title);

        app.InvokeAsync(() => Outbox.EnqueueAsync(CaptureOutboxKind.Token, capture.Id!.Value, CaptureOutboxKind.Write(capture)))
            .GetAwaiter().GetResult();
    }

    public static ShellHost Unpaired(
        Func<HttpRequestMessage, int, HttpResponseMessage>? pair = null,
        ScriptedInboxService? inbox = null) =>
        new(
            TestDevices.Unpaired(),
            pair is null ? null : (request, index, _) => Task.FromResult(pair(request, index)),
            inbox,
            store: null,
            clock: null);

    /// <summary>An unpaired phone whose pair request answers when the test says
    /// so, or never: the token is the one the gate's own timeout cancels.</summary>
    public static ShellHost Unpaired(
        Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> pairAsync,
        TimeProvider? clock = null) =>
        new(TestDevices.Unpaired(), pairAsync, inbox: null, store: null, clock);

    public static ShellHost Paired(
        ScriptedInboxService? inbox = null,
        IDeviceStore? store = null,
        TimeProvider? clock = null,
        ScriptedTaskService? tasks = null,
        ITaskViewStore? taskView = null,
        IAppUpdateService? updates = null,
        ScriptedNotificationService? notifications = null,
        ScriptedEventService? events = null,
        Action<IServiceCollection>? configure = null) =>
        new(TestDevices.Paired(), pair: null, inbox, store, clock, tasks, taskView, updates, notifications, events, configure);

    /// <summary>A phone paired onto its key — a credential with no secret — on a host
    /// that cannot open that key, the way an Android Keystore key lost to a
    /// screen-lock change looks: the token provider has no proof to send. Nothing
    /// asks it for a token until the test does.</summary>
    public static ShellHost KeyBound()
    {
        var credentials = new InMemoryDeviceCredentialStore(
            new DeviceCredential(Guid.NewGuid(), Guid.NewGuid(), "Phone", null));

        return new(
            credentials, pair: null, inbox: null, store: null, clock: null,
            configure: services => services.AddSingleton(
                new SyncTokenProvider(new NoTokenEndpoint(), credentials, TimeProvider.System, keys: null)));
    }

    /// <summary>Renders the app opened on <paramref name="route"/>, relative to
    /// the base address — "" is Today, and the default is the Inbox, which most
    /// of these tests are about.</summary>
    public IRenderedComponent<Routes> Open(string route = "inbox")
    {
        Navigation.NavigateTo(route);
        return _context.Render<Routes>();
    }

    public void Dispose() => _context.Dispose();

    /// <summary>A token endpoint nothing reaches: a device with no key to sign with
    /// sends no request.</summary>
    private sealed class NoTokenEndpoint : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new() { BaseAddress = new Uri("https://sync.test") };
    }

    private sealed class ScriptedSyncHandler(
        Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>>? pair,
        ScriptedInboxService inbox,
        ScriptedTaskService tasks,
        ScriptedNotificationService notifications,
        ScriptedEventService events) : HttpMessageHandler
    {
        private int _pairAttempts;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.Contains("/devices/pair", StringComparison.Ordinal))
            {
                var index = _pairAttempts++;

                return pair is not null
                    ? await pair(request, index, cancellationToken)
                    : new HttpResponseMessage(HttpStatusCode.Created)
                    {
                        Content = new StringContent(
                            $$"""{"ownerId":"{{Guid.NewGuid()}}","deviceId":"{{Guid.NewGuid()}}","credential":"a-registration-credential"}""",
                            Encoding.UTF8,
                            "application/json")
                    };
            }

            if (path.StartsWith("/api/sync/notifications", StringComparison.Ordinal))
            {
                return await notifications.AnswerAsync(request, cancellationToken);
            }

            if (path.StartsWith("/api/sync/knowledge-events", StringComparison.Ordinal))
            {
                return await events.AnswerAsync(request, cancellationToken);
            }

            if (path.EndsWith("/api/sync/tasks", StringComparison.Ordinal))
            {
                return await tasks.AnswerAsync(request, cancellationToken);
            }

            return await inbox.AnswerAsync(request, cancellationToken);
        }
    }
}
