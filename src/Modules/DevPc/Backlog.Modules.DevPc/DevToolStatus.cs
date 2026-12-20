using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc;

/// <summary>
/// What a tools row says about itself: its status line and the version columns
/// that summarise several hosts.
///
/// <para>The adapter decides what each host answered; the wording a person reads
/// from those answers is this context's rule, so it sits here rather than in the
/// class that runs the CLIs (local ADR 0074 §3).</para>
/// </summary>
public static class DevToolStatus
{
    /// <summary>One host's status line: disabled, missing, behind, or fine.</summary>
    public static string Describe(bool enabled, bool installed, bool updateAvailable, string kind)
    {
        if (!enabled)
        {
            return "Disabled in config";
        }

        if (!installed)
        {
            return "Not installed";
        }

        return updateAvailable ? "Update available" : $"Enabled {kind}";
    }

    /// <summary>
    /// One row's status line, from what every host it could inspect answered plus
    /// whatever it could not inspect at all.
    ///
    /// <para>The notes are the half that matters most and the half a boolean cannot
    /// hold: "the Claude CLI is not on this machine" and "no marketplace is
    /// configured" are both reasons a row is quieter than it looks, and a row that
    /// simply read "Enabled plugin" while silently doing half its job is what this
    /// exists to prevent.</para>
    /// </summary>
    public static string Aggregate(bool enabled, IReadOnlyList<DevToolHostState> states, IReadOnlyList<string> notes, string kind)
    {
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(notes);

        var headline = states.Count == 0
            ? enabled ? "Nothing could be checked" : "Disabled in config"
            : Describe(
                enabled,
                states.All(state => state.Installed),
                states.Any(state => state.ReportsUpdate),
                kind);

        return notes.Count == 0 ? headline : $"{headline} · {string.Join(" · ", notes)}";
    }

    /// <summary>
    /// Several hosts' versions as one column.
    ///
    /// <para>The hosts agree most of the time, and when they do the column reads
    /// exactly as it did when there was only one of them. When they disagree, that
    /// disagreement <em>is</em> the answer — a plugin at 1.2.0 in Copilot and
    /// absent from Claude is not summarised by either number alone — so both are
    /// named rather than one being picked.</para>
    /// </summary>
    public static string Summarize(IReadOnlyList<DevToolHostState> states, Func<DevToolHostState, string> select)
    {
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(select);

        if (states.Count == 0)
        {
            return DevToolOutput.Unknown;
        }

        var values = states.Select(select).ToArray();

        return values.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
            ? values[0]
            : string.Join(" · ", states.Select(state => $"{HostLabel(state.Host)} {select(state)}"));
    }

    /// <summary>How a host is named inside a disagreeing column.</summary>
    internal static string HostLabel(DevToolHosts hosts) => hosts switch
    {
        DevToolHosts.Copilot => "copilot",
        DevToolHosts.Claude => "claude",
        DevToolHosts.ClaudeDesktop => "claude desktop",
        DevToolHosts.Herdr => "herdr",
        DevToolHosts.Default => "shared",
        _ => "none"
    };
}
