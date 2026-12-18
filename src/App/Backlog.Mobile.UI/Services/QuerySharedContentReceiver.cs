using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Backlog.Mobile.UI.Services;

/// <summary>
/// <see cref="ISharedContentReceiver"/> over the address bar, for the mobile web
/// harness.
/// </summary>
/// <remarks>
/// Reads <c>/?shared=…&amp;subject=…</c> on construction, so the payload is buffered before
/// <see cref="SharedContentCapture"/> subscribes, as an Android intent is. Deliberately not
/// registered in the MAUI head, where a WebView URL is not how a share arrives.
/// </remarks>
public sealed class QuerySharedContentReceiver : BufferedSharedContentReceiver, IDisposable
{
    /// <summary>The shared text, usually a link.</summary>
    public const string TextParameter = "shared";

    /// <summary>The sending app's title for it, standing in for <c>EXTRA_SUBJECT</c>.</summary>
    public const string SubjectParameter = "subject";

    /// <summary>
    /// The share target picked, standing in for which entry of the share sheet was
    /// tapped: <c>journal</c> for the <b>Journal</b> target; absent, or anything else,
    /// for the capture one. <c>/?shared=…&amp;to=journal</c> shares into today's journal.
    /// A photo cannot travel in an address, so the harness shares text and links only.
    /// </summary>
    public const string TargetParameter = "to";

    private readonly NavigationManager _navigation;

    public QuerySharedContentReceiver(NavigationManager navigation)
    {
        ArgumentNullException.ThrowIfNull(navigation);

        _navigation = navigation;

        // A second share into a running app arrives as a navigation here, the way
        // it arrives as OnNewIntent on Android.
        _navigation.LocationChanged += OnLocationChanged;

        PublishFrom(navigation.Uri);
    }

    /// <inheritdoc />
    public void Dispose() => _navigation.LocationChanged -= OnLocationChanged;

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => PublishFrom(e.Location);

    private void PublishFrom(string location)
    {
        if (!Uri.TryCreate(location, UriKind.Absolute, out var uri)) return;

        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);

        // No parameters at all is the ordinary case — someone opening the harness
        // to look at the inbox — and it has to capture nothing.
        Publish(string.Equals(query[TargetParameter], "journal", StringComparison.OrdinalIgnoreCase)
            ? SharedContent.ToJournal(query[TextParameter], query[SubjectParameter])
            : SharedContent.From(query[TextParameter], query[SubjectParameter]));
    }
}
