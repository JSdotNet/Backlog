using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.SharedKernel;

// The namespace deliberately does not match the folder, for the reason
// Settings.razor sets out at length in this same folder: a sibling namespace
// Backlog.Desktop.UI.Settings shadows the Settings component for everything
// under Backlog.Desktop.UI. This file sits beside the screen that renders it
// and keeps the Shell's published namespace.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What features the app has, what they are called, and how they are described.
/// <para>
/// This is product copy rendered by one screen, so it lives with that screen
/// rather than in the shared kernel: nothing else in the solution needs to read
/// a feature's display name, and a catalog in the kernel would make every module
/// recompile for a wording change. What the modules do need — the keys — sits
/// with whatever owns each feature, and is only gathered here.
/// </para>
/// <para>
/// The keys declared on this class are the ones the Shell alone gates on. A key
/// any context also reads is that context's, and is referenced from there.
/// </para>
/// <para>
/// The catalog is also where a feature's <see cref="AppFeatureStatus"/> is
/// authored. Deliberately here and nowhere else: the status is a claim about how
/// finished something is, which is a judgement rather than something the code
/// can work out about itself, and keeping every such judgement on one screen of
/// one file is what makes it possible for a script to later write them from the
/// matching <c>.domain</c> chapters. A feature that says nothing is
/// <see cref="AppFeatureStatus.Released"/>, so the list stays quiet about the
/// ordinary case.
/// </para>
/// <para>
/// A key moves with the context that owns it and keeps its string: the pull
/// requests key moved from <c>SessionFeatures</c> to
/// <see cref="RepositoriesFeatures"/> when Repositories took over
/// pull-request state (local ADR 0042), its string <c>"pull-requests"</c> unchanged,
/// so nobody's settings file forgot what they had switched off.
/// </para>
/// </summary>
public static class AppFeatures
{
    /// <summary>The assistant panel in the app chrome.</summary>
    public const string AiAssistant = "ai-assistant";

    /// <summary>The AI usage report on the settings screen.</summary>
    public const string UsageMetrics = "usage-metrics";

    /// <summary>The catalog, in the order the settings screen lists it —
    /// the domain features first, then the cross-cutting ones, matching the two
    /// headings the screen draws. One list in one order, so what the screen
    /// shows and what the store is handed cannot disagree.</summary>
    public static IReadOnlyList<AppFeatureDefinition> All { get; } =
    [
        // --- Domain: an area of the product ---------------------------------
        new(
            GoalsFeatures.WeeklyReview,
            "Weekly review",
            "Offer the Weekly review beside the Inbox in the Home shell: the GTD review over the Inbox, the Brain and the backlog, one stage at a time, each finding with its action in place.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            DevbookFeatures.LobesAtlas,
            "Lobes atlas",
            "Offer the Atlas in the header: the Brain and every registered devbook drawn as brains in one full-window map, with a scope switch for each. The Devbook's own Atlas button opens it at the scope it is reading.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            DevbookFeatures.Search,
            "Devbook search",
            "Find the chapter that answers a question across every devbook area at once. Results name the chapter they came from, so you can open it. A repository whose devbook database has not been generated says so instead of showing an empty list.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            DevbookFeatures.SemanticSearch,
            "Devbook search by meaning",
            "Also find chapters that mean what you asked even when they do not use your words, beside the search that matches the words themselves. Needs a devbook database built with an embedding model; without one, searching by words still answers.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            DevbookFeatures.Editing,
            "Devbook editing",
            "Offer Edit on a repository devbook chapter, to rewrite it in place. Off, the chapter reads only and its file header shows no Edit control. Brain notes stay editable either way.",
            EnabledByDefault: false),
        new(
            DevbookFeatures.Status,
            "Devbook status",
            "Show the status every devbook file and each of its chapters state, Brain notes included, beside the file's name and beside each heading, with who signed it off. Off, no status or decision state is shown there; a chapter's other fields still are, and the AI loop's usage pills and the atlas badges are not affected.",
            EnabledByDefault: false),
        new(
            DevbookFeatures.BehaviourView,
            "Behaviour view",
            "Read a domain context's features, requirements and journeys as one graph: one Behaviour row per context replaces its Features and Requirements rows, and opens a page you can read from any of the three, each with how far its proof reached. Off, the Features and Requirements rows stay as they are.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            DevPcFeatures.SystemTools,
            "System tools",
            "Check, update, enable, and disable what this machine is configured to have: Copilot and Claude plugins, marketplaces, MCP servers, and the applications and checks the setup guide asks for.",
            Status: AppFeatureStatus.Dev),
        new(
            SessionFeatures.Sessions,
            "Sessions",
            "Open the full-screen list of Claude and Copilot sessions this PC has a record of, grouped by environment or by assistant.",
            Status: AppFeatureStatus.Dev),
        new(
            RepositoriesFeatures.PullRequests,
            "Pull requests",
            "Open the full-screen list of your open pull requests across every registered repository, and update, ready or merge them from there.",
            Status: AppFeatureStatus.Dev),
        new(
            SessionFeatures.SessionRequests,
            "Session requests",
            "Start a Claude session on a prompt entry or a plan with one click: the app queues a request naming the entry or plan, the repository and its clone folder, and a dispatcher session waiting on the MCP server starts it. Nothing of the entry's text is handed over.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            SyncFeatures.Sync,
            "Sync",
            "Pair this device with the cloud sync service, push this machine's task changes and Claude and Copilot session records to the cloud replica, and pull back what the other devices changed and reported. Session records travel as metadata only: never a prompt, a transcript, a working folder, or a session's title.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Beta),
        new(
            NotificationsFeatures.Notifications,
            "Notifications",
            "Let this desktop tell you something, or ask you something, and hear the answer from whichever paired device you are holding.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            FactoryFeatures.Factory,
            "Factory",
            "Offer the Factory tab, the lanes a delivery run follows for the selected repository drawn as a map or a grid with the gates between their steps, and let Backlog decide that order and hold those gates: the delivery-backlog plugin's sequencer tools answer on the MCP server. Every edit saves at once; one that breaks the factory contract stays a draft and runs keep the last valid version. Off, every run follows the delivery engine's built-in order.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),
        new(
            EventsFeatures.Events,
            "Events",
            "Keep the knowledge events you attend to learn something: whether to go, and what you learned there.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev),

        // --- Cross-cutting: something the whole product uses -----------------
        new(
            TasksFeatures.GitHubIntegration,
            "GitHub integration",
            "Configure GitHub access, push entries to issues, and refresh issue or pull request state.",
            Status: AppFeatureStatus.Dev,
            Group: AppFeatureGroup.CrossCutting),
        new(
            AppFeatureKeys.CopilotCli,
            "Copilot CLI",
            "Start GitHub Copilot CLI from Backlog workflows.",
            Status: AppFeatureStatus.Dev,
            Group: AppFeatureGroup.CrossCutting),
        new(
            AiAssistant,
            "AI assistant",
            "Ask questions about visible task content through Azure Foundry.",
            Status: AppFeatureStatus.Dev,
            Group: AppFeatureGroup.CrossCutting),
        new(
            UsageMetrics,
            "AI usage metrics",
            "Read Claude and GitHub Copilot usage from their organization APIs as evidence for productivity metrics. Both are organization-scoped: Claude needs an API key an organization admin can use, and GitHub needs organization-owner access.",
            EnabledByDefault: false,
            Status: AppFeatureStatus.Dev,
            Group: AppFeatureGroup.CrossCutting)
    ];

    /// <summary>The catalog split into the sections the settings screen draws,
    /// in <see cref="All"/>'s order.
    ///
    /// <para>Derived rather than declared, so a feature cannot be listed in a
    /// section and left out of the catalog — or listed twice. The headings are
    /// product copy and belong with the rest of it here; the enum they key off
    /// is in the kernel with the record.</para></summary>
    public static IReadOnlyList<AppFeatureSection> Sections { get; } =
    [
        new(
            AppFeatureGroup.Domain,
            "Product areas",
            "Parts of the product with a screen of their own.",
            [.. All.Where(feature => feature.Group == AppFeatureGroup.Domain)]),
        new(
            AppFeatureGroup.CrossCutting,
            "Cross-cutting",
            "Integrations and assistants the whole product reaches through.",
            [.. All.Where(feature => feature.Group == AppFeatureGroup.CrossCutting)])
    ];
}

/// <summary>One heading on the settings screen and the switches under it.</summary>
public sealed record AppFeatureSection(
    AppFeatureGroup Group,
    string Title,
    string Description,
    IReadOnlyList<AppFeatureDefinition> Features);
