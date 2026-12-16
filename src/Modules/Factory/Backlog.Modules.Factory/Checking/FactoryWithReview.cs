using System.Text.Json.Nodes;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// The retired <c>withReview</c> read once and saved in the shape that replaced it (devbook's
/// factory contract, <b>Retired: <c>withReview</c></b>). Until delivery 1.42.0 the pairing was
/// <c>withReview</c> on <c>phase-implement</c>, and its <c>together</c> is what <c>sliced</c> is
/// now; only a provider's own store ever held the key, so Backlog rewrites a stored
/// configuration when it exports one into a pull request. The checker never accepts the key: on
/// a step it is <c>unknown-field</c>.
/// </summary>
public static class FactoryWithReview
{
    private const string Retired = "withReview";

    /// <summary>
    /// A copy of <paramref name="configuration"/> without <c>withReview</c>: each
    /// <c>together</c> becomes <c>withPrevious: "sliced"</c> on the step Implement's
    /// <c>built</c> edge leads to, and <c>in-turns</c>, the default, is dropped. The input is
    /// left as it is; a configuration that never held the key comes back equal to it.
    /// </summary>
    public static JsonObject Rewrite(JsonObject configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var rewritten = (JsonObject)configuration.DeepClone();
        if (rewritten["lanes"] is not JsonObject lanes) return rewritten;

        foreach (var (_, laneNode) in lanes)
        {
            if (laneNode?["steps"] is not JsonObject steps) continue;

            foreach (var (_, stepNode) in steps.ToList())
            {
                if (stepNode is not JsonObject step || !step.ContainsKey(Retired)) continue;

                var together = FactoryChecker.Text(step[Retired]) == "together";
                step.Remove(Retired);

                if (together
                    && FactoryChecker.Edge(step, "built") is { } built
                    && steps[built] is JsonObject paired
                    && paired.ContainsKey("phase"))
                {
                    paired["withPrevious"] = "sliced";
                }
            }
        }

        return rewritten;
    }
}
