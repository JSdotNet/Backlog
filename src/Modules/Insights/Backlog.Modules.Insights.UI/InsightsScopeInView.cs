using Backlog.Modules.Insights.Abstractions;

namespace Backlog.Modules.Insights.UI;

/// <summary>
/// What the Insights view is looking at right now, for whoever needs to know
/// without being the pane.
/// </summary>
/// <remarks>
/// <para>
/// The pane keeps its scope as a field on purpose — closing the surface
/// forgets it, and that is the whole reason the Insights view has no settings — and
/// that stays exactly as it was. This is a mirror the pane writes whenever its
/// scope moves, so <see cref="InsightsAiContentSource"/> can fetch for the
/// same repositories and the same window the parts on screen are showing. A
/// source that read the repository directory itself would answer about every
/// repository while the reader was looking at one.
/// </para>
/// <para>
/// Whatever is left here after the pane goes is read by nobody: the shell
/// offers the Insights view as an Ask AI scope only while the surface is up.
/// </para>
/// </remarks>
public sealed class InsightsScopeInView
{
    /// <summary>The scope the parts were last given. The Insights view's default
    /// until a pane has rendered.</summary>
    public InsightsScope Current { get; private set; } = InsightsScope.Default;

    /// <summary>The pane's scope moved. Called by the pane and nothing else.</summary>
    public void Set(InsightsScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Current = scope;
    }
}
