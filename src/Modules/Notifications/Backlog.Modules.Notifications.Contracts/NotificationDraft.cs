using Backlog.Modules.Notifications.Contracts.Rules;
using Backlog.SharedKernel;
using JSdotNet.Validation;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// The boundary that raised a notification and the key inside it, for example
/// <c>sessions</c> / <c>run-58</c> (<c>.devbook/domain/notifications/domain.md#source</c>).
/// The accepted answer goes back to the <see cref="INotificationAnswerHandler"/> registered
/// for <see cref="Context"/>.
/// </summary>
public sealed record NotificationSource(string Context, string Key);

/// <summary>Where a notification came from, in words a person reads; optional beside the
/// <see cref="NotificationSource"/>. A source builds it through <see cref="Fit"/>.</summary>
/// <remarks>Invariant: .devbook/domain/notifications/domain.invariants.md#invariant-an-origin-stays-within-its-bounds</remarks>
/// <param name="System">The system that raised it — "Claude Code", "Backlog", "spec-manager". Required.</param>
/// <param name="Place">Where in that system — a repository and session title, a product and item.</param>
/// <param name="AskedBy">The person who asked, when known.</param>
/// <param name="Via">How it was asked — "Agent session", "MCP ask", "MCP notify".</param>
/// <param name="OpenLink">An absolute <c>http</c> or <c>https</c> link that opens it at its origin, or null.</param>
public sealed record NotificationOrigin(
    string System,
    string? Place = null,
    string? AskedBy = null,
    string? Via = null,
    string? OpenLink = null)
{
    /// <summary>The most characters <see cref="System"/> holds.</summary>
    public const int MaxSystemLength = 40;

    /// <summary>The most characters <see cref="Place"/> holds.</summary>
    public const int MaxPlaceLength = 120;

    /// <summary>The most characters <see cref="AskedBy"/> holds.</summary>
    public const int MaxAskedByLength = 80;

    /// <summary>The most characters <see cref="Via"/> holds.</summary>
    public const int MaxViaLength = 40;

    /// <summary>The most characters <see cref="OpenLink"/> holds.</summary>
    public const int MaxOpenLinkLength = 2048;

    /// <summary>What sits between the system and the place in <see cref="Line"/>.</summary>
    public const string Separator = " · ";

    /// <summary>"System · Place", or the system alone — the attribution line of a Windows
    /// notification, the phone's origin line and the push's <c>origin</c>.</summary>
    public string Line => string.IsNullOrWhiteSpace(Place) ? System : System + Separator + Place;

    /// <summary><see cref="Line"/> cut to <paramref name="length"/> characters, the last one an
    /// ellipsis when it was cut, by <see cref="NotificationText.Cut"/>.</summary>
    public string LineWithin(int length) => NotificationText.Cut(Line, length);

    /// <summary>
    /// An origin built to fit: every part made one line, trimmed, and cut to its bound; a blank
    /// part dropped, and a link that is not an absolute <c>http</c> or <c>https</c> address
    /// dropped. Null when <paramref name="system"/> is blank, since an origin names its system.
    /// </summary>
    public static NotificationOrigin? Fit(string? system, string? place = null, string? askedBy = null, string? via = null, string? openLink = null)
    {
        var named = Part(system, MaxSystemLength);
        if (named is null) return null;

        return new NotificationOrigin(
            named,
            Part(place, MaxPlaceLength),
            Part(askedBy, MaxAskedByLength),
            Part(via, MaxViaLength),
            IsOpenLink(openLink) ? openLink!.Trim() : null);
    }

    /// <summary>Whether <paramref name="link"/> may be an <see cref="OpenLink"/>: an absolute
    /// <c>http</c> or <c>https</c> address within <see cref="MaxOpenLinkLength"/>.</summary>
    public static bool IsOpenLink(string? link) =>
        !string.IsNullOrWhiteSpace(link)
        && link.Trim().Length <= MaxOpenLinkLength
        && Uri.TryCreate(link.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static string? Part(string? text, int length)
    {
        var line = NotificationText.OneLine(text);
        return line.Length == 0 ? null : NotificationText.Cut(line, length);
    }
}

/// <summary>The words the sources inside Backlog put in a <see cref="NotificationOrigin"/>, so
/// two sources that mean the same system say it the same way.</summary>
public static class NotificationOrigins
{
    /// <summary>Backlog itself: pairing, Devbook remarks, the settings test.</summary>
    public const string Backlog = "Backlog";

    /// <summary>A Claude Code session, as a delivery run reports it.</summary>
    public const string ClaudeCode = "Claude Code";

    /// <summary>A spec-manager installation: a question parked on a backlog item or a change.</summary>
    public const string SpecManager = "spec-manager";

    /// <summary>Asked by an agent in a session.</summary>
    public const string AgentSession = "Agent session";

    /// <summary>Asked through the MCP <c>ask</c> tool.</summary>
    public const string McpAsk = "MCP ask";

    /// <summary>Told through the MCP <c>notify</c> tool.</summary>
    public const string McpNotify = "MCP notify";

    /// <summary>Typed by a person in spec-manager, not asked by an agent there.</summary>
    public const string TypedInSpecManager = "typed in spec-manager";

    /// <summary>Who raised it, by its source alone — "Sessions", "MCP", "Devbook": a context of
    /// three letters or fewer upper-cased, any other capitalised. What a notification without an
    /// origin is drawn by.</summary>
    public static string SourceLabel(NotificationSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var context = source.Context.Trim();
        if (context.Length == 0) return context;
        if (context.Length <= 3) return context.ToUpperInvariant();
        return char.ToUpperInvariant(context[0]) + context[1..];
    }

    /// <summary>The system a notification comes from, which every From filter picks by — the
    /// desktop centre's and the phone's: its origin's system, or its source for one that names
    /// no origin (<c>.devbook/domain/notifications/domain.md#origin</c>).</summary>
    public static string From(NotificationOrigin? origin, NotificationSource source) =>
        origin?.System ?? SourceLabel(source);
}

/// <summary>
/// The entity a notification is about, named by its boundary, its type and its id, for
/// example <c>sessions</c> / <c>session</c> / <c>sess-91</c>
/// (<c>.devbook/domain/notifications/domain.md#subject</c>). Two subjects are the same when
/// all three parts are equal, compared ordinally.
/// </summary>
public sealed record NotificationSubject(string Context, string Type, string Id);

/// <summary>One set answer a question offers.</summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#answer-spec</remarks>
/// <param name="Id">The choice id a reply names.</param>
/// <param name="Label">What a person reads on the button.</param>
/// <param name="Style">How the choice is drawn.</param>
/// <param name="TakesText">Whether picking it must carry non-empty text, within the open answer's
/// limit or <see cref="OpenAnswer.DefaultMaxLength"/>. Single-choice questions only.</param>
/// <param name="Placeholder">The hint in the text box of a choice that takes text, or null.</param>
/// <param name="Quiet">Whether it is drawn as a small text action apart from the buttons; takes no
/// text. A flag, not a style, so an older reader draws a button rather than drop the notification.</param>
public sealed record AnswerChoice(
    string Id,
    string Label,
    AnswerChoiceStyle Style = AnswerChoiceStyle.Default,
    bool TakesText = false,
    string? Placeholder = null,
    bool Quiet = false);

/// <summary>
/// The plain-text answer a question takes, with an optional placeholder and a length
/// limit. Markdown is not allowed in an answer; the text is kept and shown as written.
/// </summary>
public sealed record OpenAnswer(string? Placeholder = null, int MaxLength = OpenAnswer.DefaultMaxLength)
{
    /// <summary>The length an open answer may run to when the question names none.</summary>
    public const int DefaultMaxLength = 2000;
}

/// <summary>What makes a question a question: the answers the owner will accept, in one of four shapes.</summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#answer-spec</remarks>
/// <param name="Choices">The set answers; empty for an open question.</param>
/// <param name="AllowMultiple">Whether a reply may pick several choices.</param>
/// <param name="Open">The open answer, or null when only set choices are accepted.</param>
/// <param name="MinChoices">A multiple-choice question's least number of picks; one when null.</param>
/// <param name="MaxChoices">A multiple-choice question's most picks; every choice when null.</param>
/// <param name="AnswerOn">Whether any paired viewer may answer, or only the owner instance.</param>
/// <param name="Note">The optional note a reply may add beside its answer, never answering on
/// its own; null when the question takes none.</param>
public sealed record AnswerSpec(
    IReadOnlyList<AnswerChoice> Choices,
    bool AllowMultiple = false,
    OpenAnswer? Open = null,
    int? MinChoices = null,
    int? MaxChoices = null,
    AnswerOn AnswerOn = AnswerOn.AnyInstance,
    OpenAnswer? Note = null);

/// <summary>What a source hands <see cref="PublishNotification.Command"/>.</summary>
/// <remarks>Invariant: .devbook/domain/notifications/domain.invariants.md#invariant-no-deadline-and-no-default-answer</remarks>
/// <param name="Source">Who asks.</param>
/// <param name="Subject">What it is about; required for a question, optional for an alert.</param>
/// <param name="Kind">Alert or question.</param>
/// <param name="Severity">Info, warning or critical.</param>
/// <param name="Title">Plain text, one line, at most 80 characters.</param>
/// <param name="Summary">Plain text, at most 180 characters.</param>
/// <param name="BodyMarkdown">Markdown, at most 32 KB.</param>
/// <param name="Answer">The answer spec; required for a question, absent on an alert.</param>
/// <param name="DeepLink">A link that opens the item that raised it, or null.</param>
/// <param name="IsPrivate">Replace the summary with a fixed text outside the app.</param>
/// <param name="Origin">Where it came from, in words a person reads, or null.</param>
/// <param name="Id">The id the source names it by, or null for a fresh one; an id this instance
/// already holds publishes nothing and answers that id.</param>
/// <param name="Actions">An alert's <see cref="NotificationAction"/>s, at most
/// <see cref="NotificationAction.MaxActions"/>; null or empty for none. Refused on a question.</param>
/// <param name="Images">The screenshots the body opens with (local ADR 0039 §7), at most
/// <see cref="NotificationImage.MaxImages"/>; null or empty for none.</param>
public sealed record NotificationDraft(
    NotificationSource Source,
    NotificationSubject? Subject,
    [Rule<DraftKindAndSeverityAreKnown>] NotificationKind Kind,
    NotificationSeverity Severity,
    [Rule<DraftContentStaysWithinBounds>] string Title,
    string Summary,
    string BodyMarkdown,
    [Rule<DraftQuestionHasAnswerSpecAndSubject>] AnswerSpec? Answer = null,
    string? DeepLink = null,
    bool IsPrivate = false,
    [Rule<DraftOriginStaysWithinBounds>] NotificationOrigin? Origin = null,
    Guid? Id = null,
    [Rule<DraftOnlyAnAlertCarriesActions>] IReadOnlyList<NotificationAction>? Actions = null,
    [Rule<DraftNamesAtMostSixScreenshots>] IReadOnlyList<NotificationImage>? Images = null);

/// <summary>
/// One thing an alert offers to open in Backlog: a button label and the
/// <c>backlog://window/{surfaceId}?…</c> link (<see cref="SurfaceLink"/>) the owner's centre
/// opens. It changes nothing but where the person looks, and stays on the owner.
/// </summary>
/// <remarks>Invariant: .devbook/domain/notifications/domain.invariants.md#invariant-only-an-alert-carries-actions-each-a-backlog-window-link</remarks>
/// <param name="Label">One line of plain text, at most <see cref="MaxLabelLength"/> characters.</param>
/// <param name="Link">A <c>backlog://window/…</c> link <see cref="SurfaceLink.Parse"/> reads.</param>
public sealed record NotificationAction(string Label, string Link)
{
    /// <summary>The most actions one alert carries.</summary>
    public const int MaxActions = 3;

    /// <summary>The most characters a label holds.</summary>
    public const int MaxLabelLength = 40;

    /// <summary>The most characters a link holds.</summary>
    public const int MaxLinkLength = 2048;

    /// <summary>Whether <paramref name="link"/> may be an action's link: a
    /// <c>backlog://window/…</c> link that names a surface, within <see cref="MaxLinkLength"/>.</summary>
    public static bool IsActionLink(string? link) =>
        link is { Length: <= MaxLinkLength } && SurfaceLink.Parse(link) is not null;
}

/// <summary>What a person submitted to answer a question, from any instance; a proposal until the owner accepts it.</summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#reply</remarks>
/// <param name="Id">The reply's own id.</param>
/// <param name="NotificationId">The question it answers.</param>
/// <param name="OwnerInstanceId">The owner instance the reply is addressed to.</param>
/// <param name="FromDeviceId">The device the person replied on.</param>
/// <param name="ChoiceIds">The chosen choice ids; empty for an open answer.</param>
/// <param name="Text">The open answer, or a picked choice's words; null otherwise.</param>
/// <param name="RepliedAt">When the person replied.</param>
/// <param name="Note">The note beside the answer, or null; only where the spec takes one.</param>
public sealed record NotificationReply(
    Guid Id,
    Guid NotificationId,
    Guid OwnerInstanceId,
    Guid FromDeviceId,
    IReadOnlyList<string> ChoiceIds,
    string? Text,
    DateTimeOffset RepliedAt,
    string? Note = null);

/// <summary>The reply the owner accepted; handed over at least once, keyed by <see cref="NotificationId"/>.</summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#answer</remarks>
/// <param name="NotificationId">The question it answers — the idempotency key.</param>
/// <param name="Source">The source that asked, whose handler receives it.</param>
/// <param name="ReplyId">The reply the owner accepted.</param>
/// <param name="FromDeviceId">The device the person answered on.</param>
/// <param name="ChoiceIds">The chosen choice ids; empty for an open answer.</param>
/// <param name="Text">The open answer, or a picked choice's words; null otherwise.</param>
/// <param name="AnsweredAt">When the owner accepted it.</param>
/// <param name="Note">The note written beside the answer, or null.</param>
public sealed record NotificationAnswer(
    Guid NotificationId,
    NotificationSource Source,
    Guid ReplyId,
    Guid FromDeviceId,
    IReadOnlyList<string> ChoiceIds,
    string? Text,
    DateTimeOffset AnsweredAt,
    string? Note = null);
