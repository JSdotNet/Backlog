# Mobile Stack

```meta
rating: adopted
related: [".devbook/tech/technology-graph.md", ".devbook/architecture/04-solution-strategy.md#technology-choices"]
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
([ADR 0098 §1](../architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md)).

## SkiaSharp

```meta
rating: adopted
type: library
version: "4.158.0"
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/domain/inbox/features.md#notes-on-the-phone", ".devbook/domain/capture/features.md#talk-note", ".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md"]
alternatives: ["ImageSharp", "Android Bitmap plus a browser canvas"]
```

The image codec the phone downscales a note's pictures with, before they
enter the outbox. It serves the Notes editor and the capture sheet's photo.

- **Used for** — decoding a photo, resizing it to a 1600 px longest edge
  and re-encoding it as JPEG. The downscaler carries the EXIF orientation over by
  hand and drops everything else in EXIF.
- **Why** — it is MIT-licensed with the Android and Windows natives in the
  package, so the MAUI head, the browser harness and the unit tests run one codec.
  The package carries no Linux native, so the browser harness also references
  `SkiaSharp.NativeAssets.Linux.NoDependencies` at SkiaSharp's version: the nightly
  walks it on Linux, and without that native the first photo it saves fails.

## Android MediaRecorder

```meta
rating: adopted
type: library
depends-on: [".devbook/tech/mobile.md#android"]
related: [".devbook/domain/capture/features.md#meeting-recording", ".devbook/architecture/06-runtime-view.md#meeting-recording", ".devbook/architecture/adr/0095-model-calls-and-audio.md"]
alternatives: ["AudioRecord with an encoder of our own", "Plugin.Maui.Audio"]
```

Android's own audio recorder, called directly from the MAUI head, with a
foreground service of type microphone for a meeting recording.

- **Used for** — a meeting recording writes an AAC ADTS stream, 16 kHz mono
  at 32 kbps (local ADR 0095 §4), from `RecordingService`. That is a foreground service
  of type microphone, started while the note is on screen, whose ongoing
  notification carries the timer, Pause and Stop. The manifest declares
  `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_MICROPHONE` and the service.
- **Why** — the platform API writes the AAC ADTS file itself inside a microphone
  foreground service
  ([local ADR 0095 §4](../architecture/adr/0095-model-calls-and-audio.md)).
- **Rating** — `adopted` for meeting recording.
  `AndroidMeetingRecorder` writes the ADTS stream through a pipe into 24 MiB part
  files, and `RecordingService` holds the microphone in the background.

## Xamarin.Firebase.Messaging

```meta
rating: candidate
type: library
version: "125.1.3"
depends-on: [".devbook/tech/mobile.md#android", ".devbook/tech/cloud.md#firebase-cloud-messaging"]
related: [".devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/architecture/07-deployment-view.md#local-deployment-mobile", ".devbook/tech/cloud.md#azure-notification-hubs"]
alternatives: ["Plugin.Firebase"]
```

The Android binding of Firebase Cloud Messaging that the phone receives the
Android push through (local ADR 0039).

- **Used for** — the FCM token the phone registers with the sync service, and
  the data messages Notification Hubs relays. `BacklogFirebaseMessagingService`
  in the Android head takes both. The reference sits in `Backlog.Mobile` under
  an Android-only condition, so `Backlog.Mobile.UI` and its web harness stay free
  of it.
- **Why** — it is the Microsoft-maintained binding, whose Play Services targets
  turn `google-services.json` into the resources Firebase reads at start.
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
related: [".devbook/architecture/07-deployment-view.md#installation-and-updates-mobile", ".devbook/architecture/07-deployment-view.md#release", ".devbook/architecture/05-building-block-view.md#mobile-app"]
```

The packaging and release format for the Android client: a signed APK sideloaded
from GitHub Releases, whose signing, versioning, trust and update channel are
[Installation and Updates (Mobile)](../architecture/07-deployment-view.md#installation-and-updates-mobile).

- **Why** — sideloading needs an `.apk`; only the Play Store consumes an `.aab`.
- **How** — `dotnet publish` targets `net11.0-android` with
  `AndroidPackageFormat=apk`; `build/Install-AndroidApp.ps1` uses the same
  publish shape for developer sideloads.
