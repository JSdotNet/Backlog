using Backlog.Mobile.Services;
using Backlog.Mobile.UI.AppUpdate;
using Backlog.Mobile.UI.Notifications;
using Backlog.Mobile.UI.Recordings;
using Backlog.Mobile.UI.Services;
using Backlog.UI.Components.AppUpdate;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Adapters.Extensions;
using Backlog.Modules.Notifications.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;

namespace Backlog.Mobile;

public static partial class MauiProgram
{
	// The sync address, in SyncServiceEndpoint.ResolveStandalone's order: Aspire's
	// services__sync__http__0 (ports are dynamic, see
	// src/Backlog.Aspire.AppHost/Properties/launchSettings.json), then BACKLOG_SYNC_URL,
	// then the address compiled in from -p:BacklogSyncServiceUrl= - the release APK's
	// deployed service - and last 10.0.2.2, the Android emulator's route to the host machine.
	private static readonly Uri EmulatorHostFallback = new("http://10.0.2.2:5000");

	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		builder.Services.AddMauiBlazorWebView();

		// Resolved once and handed to both registrations below, so the pairing
		// client and the data client cannot disagree about which service they talk to.
		var syncBaseAddress = SyncServiceEndpoint.ResolveStandalone(
			Environment.GetEnvironmentVariable,
			SyncServiceBuildDefaults.Url,
			EmulatorHostFallback).Address;

		// The device half of cloud sync: the phone's registration (owner, device
		// and name, and a credential only from before its Keystore key), kept in
		// Android's Keystore-backed secure storage so a force-stop does not
		// un-pair the phone. DPAPI is Windows; this is the platform's own answer.
		// ISecureStorage is registered explicitly because MAUI does not put its
		// Essentials interfaces in the container on its own, and the store takes
		// it through the constructor so its logic is testable off a device.
		builder.Services.AddSingleton<ISecureStorage>(SecureStorage.Default);
		builder.Services.AddSingleton<IDeviceCredentialStore, SecureStorageDeviceCredentialStore>();

		// The phone's device key (local ADR 0058 §2): a non-exportable P-256 key in
		// Android Keystore, StrongBox first. With it registered, pairing sends the key
		// rather than keeping a secret, and a phone already paired on a secret moves onto
		// the key on its next token fetch and deletes the secret above.
		builder.Services.AddSingleton<IDeviceKeyStore, AndroidKeystoreDeviceKeyStore>();

		// Pairing and tokens only. Task replication is AddTaskSyncClient, and it is
		// not called here on purpose: it needs Work's ITaskReplication over an ITaskRepository, and this head has
		// none - the phone carries the Inbox, not a local task database. Registering
		// it anyway is not a dormant feature, it is a head that cannot start.
		builder.Services.AddSyncClient(syncBaseAddress);

		// The version compared with the sync service's: the APK's, the one the
		// update window shows. A service newer than it stops every sync client.
		builder.Services.AddSyncAppVersion(services => services.GetRequiredService<IAppUpdateService>().CurrentVersion);

		// The inbox endpoints are bearer-only, so the data client leaves carrying
		// the same short-lived token the pairing client mints, and stops with the
		// rest when the service is newer than the app. The pipeline is chained here
		// rather than inside AddSyncClient because which of a host's clients are
		// sync clients is the host's to know.
		builder.Services.AddHttpClient<CloudSyncClient>(client =>
			client.BaseAddress = syncBaseAddress)
			.AddSyncPipeline();

		// Cloud dictation's upload (local ADR 0045 §6), with the same bearer and
		// version check as the data client. This head composes no ServiceDefaults,
		// so there is no retry to take off; the client bounds each call at sixty
		// seconds itself.
		builder.Services.AddHttpClient<CloudTranscriptionClient>(client =>
			client.BaseAddress = syncBaseAddress)
			.AddSyncPipeline();

		// The Android recogniser, not the Web Speech one: the System WebView
		// generally has no webkitSpeechRecognition, so the browser implementation
		// would look wired up here and then do nothing on a device. The cloud
		// engine records m4a through Android's MediaRecorder. The browser harness
		// registers WebSpeechTranscriber and WebAudioRecorder against the same
		// abstractions; the selecting transcriber the screens inject picks one each turn.
		builder.Services.AddScoped<IAudioRecorder, AndroidAudioRecorder>();
		builder.Services.AddDictation<AndroidSpeechTranscriber>();

		// A meeting recording on a note (local ADR 0048): AAC in ADTS through MediaRecorder, in a
		// microphone foreground service. Singletons, not the shell's scoped defaults: the
		// service's notification drives the session from outside any scope, and has to reach
		// the recording the note page started. Before AddMobileShell, whose recorder cannot record.
		builder.Services.AddSingleton<IMeetingRecorder, AndroidMeetingRecorder>();
		builder.Services.AddSingleton<NoteRecordingSession>();
		builder.Services.AddSingleton<IFreeSpace, AndroidFreeSpace>();

		// The camera and the platform pickers for a talk note's attachments. The
		// browser harness registers WebAttachmentPicker, over <InputFile>, instead.
		builder.Services.AddScoped<IAttachmentPicker, AndroidAttachmentPicker>();

		// The Android share target, not the harness's query-string reader: an
		// ACTION_SEND intent cannot reach a browser and a WebView URL is not how a
		// share reaches a MAUI app, which is why there are two registrations rather
		// than one. Singleton, and registered twice on purpose: MainActivity resolves
		// the concrete type to hand it an intent, the shell's SharedContentCapture
		// takes the abstraction, and both have to be the same instance or the buffered share is
		// left in an object nothing is listening to.
		builder.Services.AddSingleton<AndroidShareTargetReceiver>();
		builder.Services.AddSingleton<ISharedContentReceiver>(
			services => services.GetRequiredService<AndroidShareTargetReceiver>());

		// The outbox and the cached inbox, in the app's own data directory: private
		// to the app, kept across updates, and gone with an uninstall — which is
		// the lifetime a queue of unsent captures should have.
		builder.Services.AddDeviceOutbox(Path.Combine(FileSystem.AppDataDirectory, "backlog-mobile.db"));

		// A singleton here, not the shell's scoped default: the window's Resumed
		// and Connectivity's change arrive in App, outside any scope, and have to
		// reach the same instance the Inbox listens to.
		builder.Services.AddSingleton<AppLifecycle>();

		// The in-app update, from GitHub Releases. The channel is compiled in by
		// release-all.yml (-p:BacklogUpdateRepository=); every other build has
		// none, and its update window says a development build cannot update itself.
		// Registered before AddMobileShell, whose UnsupportedAppUpdateService is only
		// the default for a host that registers nothing. Transient, like the typed
		// client it holds: it keeps no state between a check and an install.
		builder.Services.AddSingleton(new ApkUpdateChannel(UpdateChannelBuildDefaults.Repository));
		builder.Services.AddHttpClient<GitHubApkUpdateCheck>();
		builder.Services.AddHttpClient(AndroidApkInstaller.DownloadClientName, client =>
			client.Timeout = TimeSpan.FromMinutes(10));
		builder.Services.AddSingleton<IApkInstaller, AndroidApkInstaller>();
		builder.Services.AddTransient<IAppUpdateService, ApkAppUpdateService>();

		// When the quiet launch check last got an answer, kept across launches.
		builder.Services.AddSingleton<IPreferences>(Preferences.Default);
		builder.Services.AddSingleton<IAppUpdateCheckStamp, PreferencesAppUpdateCheckStamp>();

		// The Dictation language the recogniser listens for, kept across launches.
		// Before AddMobileShell, whose in-memory store is only the default.
		builder.Services.AddSingleton<ISpeechSettingsStore, PreferencesSpeechSettingsStore>();

		// The Notifications screen's From and Repository choices, kept across launches.
		builder.Services.AddSingleton<Backlog.Mobile.UI.Notifications.INotificationFilterStore, PreferencesNotificationFilterStore>();

		// The Android push (local ADR 0039 §4): Firebase's token, registered with the sync
		// service by the shell's PushRegistration, and the tray the messaging service and the
		// answer receiver draw in. Before AddMobileShell, whose token source answers no token
		// for a host without OS push.
		builder.Services.AddSingleton<IPushTokenSource, FirebasePushTokenSource>();
		builder.Services.AddSingleton(_ => new PushTrayPresenter(Android.App.Application.Context));

		// The shell's own state: the capture draft that outlives a tab switch, and
		// the sync status the app bar reads. The browser harness calls the same method.
		builder.Services.AddMobileShell();

		// Notifications as a viewer (local ADR 0039): the phone never publishes or changes a
		// notification, so every write through INotifications is refused here. What it shows,
		// and the replies it sends through the outbox, arrive with the sync exchange.
		builder.Services.AddNotificationsModule(NotificationsRole.Viewer);

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		var app = builder.Build();

		// The credential store reads secure storage once, in its constructor,
		// and answers from memory afterwards. Resolving it here puts that one
		// blocking read at startup, where the head is already doing startup
		// work, rather than under the Inbox's first render — see the seam note
		// on SecureValueDeviceCredentialStore.
		_ = app.Services.GetRequiredService<IDeviceCredentialStore>();

		// The push token goes to the sync service now, in the background, and again on every
		// new pairing; a new token from Firebase reaches it through the messaging service.
		app.Services.GetRequiredService<PushRegistration>().Start();

		// What a killed app left of a recording is attached to its note as interrupted. Here,
		// once per process and before anything can record, never on a render: an activity is
		// recreated while RecordingService keeps recording, and a sweep then would take its live file.
		_ = RecoverRecordingsAsync(app.Services);

		return app;
	}

	private static async Task RecoverRecordingsAsync(IServiceProvider services)
	{
		try
		{
			await Task.Run(() => services.GetRequiredService<RecordingRecovery>().RecoverAsync());
		}
		catch (Exception ex)
		{
			// The files stay in the recordings folder, and the next start tries again.
			if (services.GetService<ILogger<RecordingRecovery>>() is { } logger)
				LogRecoveryFailed(logger, ex);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Recovering interrupted recordings failed.")]
	private static partial void LogRecoveryFailed(ILogger logger, Exception exception);
}
