using Android.App;
using Android.Content;
using Android.OS;

namespace Backlog.Mobile;

/// <summary>
/// The <b>Journal</b> entry in the phone's share sheet, beside the capture one
/// MainActivity's own filter puts there (.devbook/domain/inbox/features.md#share-to-journal).
/// It takes text and a picture, draws nothing, hands the share to MainActivity marked for the
/// journal, with the picture's read grant, and finishes.
/// </summary>
/// <remarks>A share sheet lists one entry per activity, so a second target is a second activity.</remarks>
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
