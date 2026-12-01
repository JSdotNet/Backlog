using Android.App;
using Android.Content;
using Android.OS;

namespace Backlog.Mobile;

/// <summary>
/// The <b>Journal</b> entry in the phone's share sheet, beside the capture one
/// MainActivity's own filter puts there (.devbook/domain/inbox/features.md#share-to-journal).
/// </summary>
/// <remarks>
/// <para>
/// A share sheet lists one entry per activity that filters the share, under that
/// activity's label, so a second target is a second activity. It draws nothing: it hands
/// the share to MainActivity, marked for the journal, and finishes. MainActivity is
/// SingleTask, so the share reaches the one instance the person sees and goes through
/// the same receiver as a capture share — the receiver reads the mark.
/// </para>
/// <para>
/// It takes text, which is what a browser or YouTube sends for a link, and a picture,
/// which the capture target does not. A picture arrives as a content address only this
/// activity was granted; the grant is passed on with the intent so MainActivity can read it.
/// </para>
/// </remarks>
[Activity(Label = "Journal", Exported = true, NoHistory = true, ExcludeFromRecents = true, Theme = "@android:style/Theme.NoDisplay")]
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "text/plain")]
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "image/*")]
public sealed class JournalShareActivity : Activity
{
    /// <summary>The extra that marks a share forwarded to MainActivity as one for the journal.</summary>
    public const string TargetExtra = "backlog.share.target";

    /// <summary><see cref="TargetExtra"/>'s value for the Journal target.</summary>
    public const string JournalTarget = "journal";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Restored from Recents or after process death, Android hands the original share
        // back; it was forwarded the first time, so it is not forwarded again.
        if (savedInstanceState is null && Intent is { Action: Intent.ActionSend } share)
        {
            var forward = new Intent(share);
            forward.SetComponent(new ComponentName(this, Java.Lang.Class.FromType(typeof(MainActivity))));
            forward.PutExtra(TargetExtra, JournalTarget);
            forward.AddFlags(ActivityFlags.GrantReadUriPermission);

            StartActivity(forward);
        }

        Finish();
    }
}
