using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;

namespace Backlog.Mobile;

/// <summary>
/// The <b>Journal</b> widget on the home screen (.devbook/domain/inbox/features.md#journal-widget):
/// a tap anywhere on it opens the app on the Journal tab, today, with the composer's field
/// focused, through <see cref="MainActivity"/>.
/// </summary>
/// <remarks>
/// <para>
/// It draws one fixed layout and reads nothing — no count, no last line — so it needs no
/// update period, no service and no network: it works with no signal, as the composer does.
/// Android asks it to draw when it is placed and after a restart or an app update, and each
/// time it gets the same layout and the same tap.
/// </para>
/// <para>
/// The tap is an explicit intent with <see cref="Action"/> on MainActivity, the way the Capture
/// shortcut's is (<see cref="CaptureShortcut"/>). MainActivity is SingleTask, so a running app is
/// brought forward with the tap through <c>OnNewIntent</c>, keeping a line typed but not sent,
/// rather than restarted.
/// </para>
/// </remarks>
[BroadcastReceiver(Label = "Journal", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/journal_widget_info")]
public sealed class JournalWidget : AppWidgetProvider
{
    /// <summary>The intent action of a tap on the widget.</summary>
    public const string Action = "com.jsdotnet.backlog.mobile.JOURNAL";

    /// <summary>The tap's request code; one widget kind, so one pending intent for all of them.</summary>
    private const int TapRequest = 3802;

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null) return;

        // Started from outside any activity, so it asks for a task; SingleTask makes that
        // Backlog's own. The binding's setters answer a nullable intent, so they are not chained.
        var tap = new Intent(context, typeof(MainActivity));
        tap.SetAction(Action);
        tap.AddFlags(ActivityFlags.NewTask);

        // Immutable: nothing fills the intent in, and Android 12 and later refuse one that does
        // not say. UpdateCurrent keeps one pending intent across app updates.
        var pending = PendingIntent.GetActivity(context, TapRequest, tap,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        if (pending is null) return;

        foreach (var id in appWidgetIds)
        {
            var views = new RemoteViews(context.PackageName ?? string.Empty, Resource.Layout.journal_widget);
            views.SetOnClickPendingIntent(Resource.Id.journal_widget_root, pending);
            appWidgetManager.UpdateAppWidget(id, views);
        }
    }
}
