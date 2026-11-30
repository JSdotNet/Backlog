# Mobile Stack

```meta
rating: adopted
related: [".devbook/tech/technology-graph.md", ".devbook/arc42/04-solution-strategy.md#technology-choices"]
```

> The phone channel: quick capture and read-mostly access. It is sync-dependent
> by design and exposes only a subset of the domains.

## Android

```meta
rating: adopted
type: platform
related: [".devbook/tech/cloud.md#firebase-cloud-messaging", ".devbook/tech/shared.md#net-maui"]
```

The primary mobile target platform; the platform head that `.devbook/tech/shared.md#net-maui`
uses on this channel.

- **Used for** — these phone features:
  - speech-shortcut capture;
  - share-sheet capture;
  - launcher-shortcut capture (a dynamic shortcut through `ShortcutManagerCompat`);
  - inbox review;
  - push notifications.
- **Why** — the personal-use scope is Android-first; iOS is not in the current
  baseline.

The mobile app shell is documented once, in
[.NET MAUI](shared.md#net-maui) and [Blazor Hybrid](shared.md#blazor-hybrid),
because the desktop channel uses the same framework
([ADR 0001](../arc42/adr/0001-desktop-stack-maui-blazor-hybrid.md)).

## Local Offline Store

```meta
rating: adopted
type: library
depends-on: [".devbook/tech/shared.md#sqlite", ".devbook/tech/shared.md#microsoftdatasqlite", ".devbook/tech/shared.md#json"]
related: [".devbook/arc42/06-runtime-view.md#mobile-capture-and-sync", ".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/tech/desktop.md#local-task-store"]
alternatives: ["JSON files on the device"]
```

One SQLite file on the device, written through Microsoft.Data.Sqlite, for work
made while offline. The stores in `Backlog.Mobile.UI` share it, each with its
own tables.

- **Used for** — `SqliteDeviceStore` holds the outbox of captures and tasks
  waiting for the next sync flush. It also holds the cached inbox the phone draws
  before it asks the service. Five view stores hold the phone's projections of
  the feeds: tasks, notes, progress, notifications and events. Each is a
  `<prefix>_view` table and a `<prefix>_cursor`, kept by one generic
  `SqliteViewStore<TRow>` that a store gives its table prefix and row mapping.
  The tables are created additively and never migrated, so the names and columns
  a mapping declares are the layout every phone already has.
- **Why** — mobile is not canonical, so it needs only a durable queue and a
  cache, not the whole task database. It keeps a schema of its own rather than
  sharing the desktop's adapter.

## SkiaSharp

```meta
rating: adopted
type: library
version: "4.153.1"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/domain/inbox/features.md#notes-on-the-phone", ".devbook/domain/capture/features.md#talk-note", ".devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md"]
alternatives: ["ImageSharp", "Android Bitmap plus a browser canvas"]
```

The image codec the phone downscales a note's pictures with, before they
enter the outbox. It serves the Notes editor and the capture sheet's photo.

- **Used for** — decoding a photo, resizing it to a 1600 px longest edge
  and re-encoding it as JPEG. The downscaler carries the EXIF orientation over by
  hand and drops everything else in EXIF.
- **Why** — it is MIT-licensed, with the Android and Windows natives in the
  package. The MAUI head, the browser harness and the unit tests therefore run
  one codec, and the downscaler has one implementation a test can hold. The
  alternatives were ImageSharp, with its split licence, and a per-platform pair
  of Android `Bitmap` beside a browser canvas.

## Android MediaRecorder

```meta
rating: adopted
type: library
depends-on: [".devbook/tech/mobile.md#android"]
related: [".devbook/domain/capture/features.md#meeting-recording", ".devbook/domain/capture/features.md#speech-to-text-capture", ".devbook/arc42/06-runtime-view.md#meeting-recording", ".devbook/arc42/adr/0048-meeting-audio-is-recorded-as-aac-in-an-adts-stream.md", ".devbook/arc42/adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md"]
alternatives: ["AudioRecord with an encoder of our own", "Plugin.Maui.Audio"]
```

Android's own audio recorder, called directly from the MAUI head, with a
foreground service of type microphone for a meeting recording.

- **Used for** — `AndroidAudioRecorder` records a cloud dictation turn as M4A
  (local ADR 0045). A meeting recording writes an AAC ADTS stream, 16 kHz mono
  at 32 kbps (local ADR 0048), from `RecordingService`. That is a foreground service
  of type microphone, started while the note is on screen, whose ongoing
  notification carries the timer, Pause and Stop. The manifest declares
  `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_MICROPHONE` and the service.
- **Why** — the platform API writes the file itself, with no package between,
  for the reason the speech code gives. Android cuts a background app off the
  microphone, and only a visible foreground service of that type keeps it with
  the screen off. `AudioRecord` would need an encoder of our own; a wrapper
  package hides the output format this choice depends on.
- **Rating** — `adopted` for dictation and for meeting recording.
  `AndroidMeetingRecorder` writes the ADTS stream through a pipe into 24 MiB part
  files, and `RecordingService` holds the microphone in the background.

## Xamarin.Firebase.Messaging

```meta
rating: candidate
type: library
version: "125.1.3"
depends-on: [".devbook/tech/mobile.md#android", ".devbook/tech/cloud.md#firebase-cloud-messaging"]
related: [".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/07-deployment-view.md#local-deployment-mobile", ".devbook/tech/cloud.md#azure-notification-hubs"]
alternatives: ["Plugin.Firebase"]
```

The Android binding of Firebase Cloud Messaging that the phone receives the
Android push through (local ADR 0039).

- **Used for** — the FCM token the phone registers with the sync service, and
  the data messages Notification Hubs relays. `BacklogFirebaseMessagingService`
  in the Android head takes both. The reference sits in `Backlog.Mobile` under
  an Android-only condition, so `Backlog.Mobile.UI` and its web harness stay free
  of it.
- **Why** — the Microsoft-maintained binding, with an explicit
  `net10.0-android36.0` group. Its Play Services targets turn
  `google-services.json` into the resources Firebase reads at start.
  `Plugin.Firebase` is a community package with a much wider surface than one
  token and one message.
- **How** — Firebase's Play Services graph lifts AndroidX Collection, Fragment
  and Lifecycle past MAUI's own pins. So `Backlog.Mobile` also references their
  `-ktx` and companion packages at the matching versions, which keeps each class
  in the dex once. `Directory.Packages.props` says why beside each version.
- **Rating** — `candidate` until a push reaches a phone.

## Android SDK Build Tools

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/mobile.md#android", ".devbook/tech/mobile.md#java-jdk"]
related: [".devbook/tech/mobile.md#apk-packaging"]
```

The Android toolchain the MAUI Android head builds and signs through.

- **Used for** — producing the APK, and `apksigner verify`, which
  `.github/workflows/release-all.yml` runs before publishing so an unsigned
  package cannot reach a release.
- **Why** — signing verification has to be a separate check. `dotnet publish`
  produces an unsigned package when a signing value is missing, and that failure
  is silent at the point it happens.

## Java JDK

```meta
rating: adopted
type: runtime
```

The runtime the Android toolchain itself needs.

- **Used for** — installed by `actions/setup-java` in the Release All
  workflow's mobile job, ahead of the `maui-android` workload.
- **Why** — required by the Android SDK build tools; not a choice this project
  makes.

## APK Packaging

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/mobile.md#android", ".devbook/tech/mobile.md#android-sdk-build-tools"]
related: [".devbook/arc42/07-deployment-view.md#installation-and-updates-mobile", ".devbook/arc42/07-deployment-view.md#release", ".devbook/arc42/05-building-block-view.md#mobile-app"]
```

The packaging and release format for the Android client.

- **Used for** — building the mobile app as a signed, sideloadable APK and
  publishing it to GitHub Releases; `build/Install-AndroidApp.ps1` uses the
  same publish shape for developer sideloads.
- **Why** — the app is installed by sideloading rather than through Google
  Play. It requires an `.apk`, not an `.aab`, because only the Play Store can
  consume `.aab` bundles.
- **How** — `dotnet publish` targets `net11.0-android` with
  `AndroidPackageFormat=apk`. `ApplicationDisplayVersion` is the semantic
  version. `ApplicationVersion` is a packed integer `versionCode`
  (`major*10^7 + minor*10^5 + patch`), so `0.1.123` packs to `100123` and a
  newer release always installs over an older one. The release number comes
  from `build/Get-NextReleaseVersion.ps1`, which the desktop MSIX shares.
- **Signing** — `.github/workflows/release-all.yml` passes these signing values
  on the publish command line from repository secrets:
  - `AndroidSigningKeyStore`;
  - `AndroidSigningKeyAlias`;
  - `AndroidSigningStorePass`;
  - `AndroidSigningKeyPass`.

  `Backlog.Mobile.csproj` carries none of them. The
  workflow refuses to produce an unsigned package and runs `apksigner verify`
  before publishing. The keystore is self-signed, and Android rejects signature
  changes, so an APK signed with a different key cannot upgrade an existing
  install.
- **Update channel** — `BacklogUpdateRepository` is the GitHub repository, as
  `owner/repository`, whose releases the installed APK checks for a newer one.
  Only `release-all.yml` passes it (`-p:BacklogUpdateRepository=`), because
  only its APKs carry the release key a later release can update. A target in
  `Backlog.Mobile.csproj` compiles it into `UpdateChannelBuildDefaults.Repository`
  and fails the build on a value that is not `owner/repository`. Empty is the
  default and means a development build. `build/Install-AndroidApp.ps1` and a
  debug deploy leave it out, and their update window reports that the build
  cannot update itself.
