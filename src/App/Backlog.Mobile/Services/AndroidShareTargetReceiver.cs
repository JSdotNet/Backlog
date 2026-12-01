using Android.Content;

using Backlog.Mobile.UI.Services;

namespace Backlog.Mobile.Services;

/// <summary>
/// <see cref="ISharedContentReceiver"/> over Android's own share sheet.
/// </summary>
/// <remarks>
/// <para>
/// The platform API is used directly rather than through a wrapper package: the
/// head targets <c>net11.0-android</c> only, so there is no second platform to
/// abstract over, and a new central package version would be carrying a
/// dependency for two <c>GetStringExtra</c> calls.
/// </para>
/// <para>
/// It is registered as a singleton, not a scoped service. The activity is what
/// receives an intent, and it does so both before the <c>BlazorWebView</c> exists
/// and again — through <c>OnNewIntent</c> — while the app is already on
/// screen. A scoped receiver would give the activity nothing to hand
/// the payload to on the first share and the wrong instance on the next one, so
/// the buffer has to outlive the WebView.
/// </para>
/// </remarks>
public sealed class AndroidShareTargetReceiver : BufferedSharedContentReceiver
{
    /// <summary>
    /// Takes what an <c>ACTION_SEND</c> intent carries, if that is what this is.
    /// </summary>
    /// <remarks>
    /// Anything else — the launcher icon, a notification tap — is passed over
    /// rather than treated as an empty share, because the activity forwards every
    /// intent it is given and only some of them are shares.
    /// </remarks>
    public void Receive(Intent? intent)
    {
        if (intent?.Action != Intent.ActionSend) return;

        var text = intent.GetStringExtra(Intent.ExtraText);
        var subject = intent.GetStringExtra(Intent.ExtraSubject);

        // JournalShareActivity — the Journal entry of the share sheet — forwards its share
        // here marked for the journal; only that target takes a picture.
        var content = intent.GetStringExtra(JournalShareActivity.TargetExtra) == JournalShareActivity.JournalTarget
            ? SharedContent.ToJournal(text, subject, PhotoOf(intent))
            : SharedContent.From(text, subject);

        if (content.IsEmpty) return;

        // The extras are cleared once read. Android hands the same launch intent
        // back to an activity recreated in this process, and reading it again would
        // put the same capture in the inbox twice. A restored process gets the
        // original intent back whole, so MainActivity does not forward it at all.
        intent.RemoveExtra(Intent.ExtraText);
        intent.RemoveExtra(Intent.ExtraSubject);
        intent.RemoveExtra(Intent.ExtraStream);
        intent.RemoveExtra(JournalShareActivity.TargetExtra);

        Publish(content);
    }

    /// <summary>
    /// The picture a share carries as <c>EXTRA_STREAM</c>, read through the content
    /// resolver: its display name, type and size now, its bytes when the journal stages
    /// it. Null for a share with no picture, or one whose address cannot be read.
    /// </summary>
    private static PickedFile? PhotoOf(Intent intent)
    {
        var type = intent.Type;
        if (type is null || !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return null;

        if (StreamOf(intent) is not { } uri) return null;

        var resolver = Android.App.Application.Context.ContentResolver;
        if (resolver is null) return null;

        string? name = null;
        long size = 0;

        try
        {
            using var cursor = resolver.Query(uri, [Android.Provider.IOpenableColumns.DisplayName, Android.Provider.IOpenableColumns.Size], null, null, null);
            if (cursor is not null && cursor.MoveToFirst())
            {
                var nameColumn = cursor.GetColumnIndex(Android.Provider.IOpenableColumns.DisplayName);
                var sizeColumn = cursor.GetColumnIndex(Android.Provider.IOpenableColumns.Size);
                if (nameColumn >= 0 && !cursor.IsNull(nameColumn)) name = cursor.GetString(nameColumn);
                if (sizeColumn >= 0 && !cursor.IsNull(sizeColumn)) size = cursor.GetLong(sizeColumn);
            }
        }
        catch (Java.Lang.SecurityException)
        {
            return null;
        }

        return new PickedFile(
            string.IsNullOrWhiteSpace(name) ? uri.LastPathSegment ?? "photo.jpg" : name,
            resolver.GetType(uri) ?? type,
            size,
            _ => Task.FromResult(resolver.OpenInputStream(uri) ?? throw new IOException("The shared photo could not be opened.")));
    }

    private static Android.Net.Uri? StreamOf(Intent intent)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Android.Net.Uri))) as Android.Net.Uri;
        }

#pragma warning disable CA1422 // The typed overload above is API 33+; this is the only one before it.
        return intent.GetParcelableExtra(Intent.ExtraStream) as Android.Net.Uri;
#pragma warning restore CA1422
    }
}
