using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Sequencing;

using ModelContextProtocol;

namespace Backlog.Modules.Factory.Mcp;

/// <summary>What the sequencer tools' handlers share: a ship block's brief told from a run's call,
/// a run id required, and a refusal turned into the one exception whose message the SDK hands back.</summary>
internal static class SequencerCalls
{
    /// <summary>A ship block's brief, when the call names all three of its parts; null when it
    /// names none, so the call is a run's. Part of one is refused.</summary>
    internal static (string Repository, int PullRequest, string Head)? Ship(string? repository, int? pullRequest, string? head)
    {
        var named = (string.IsNullOrWhiteSpace(repository) ? 0 : 1) + (pullRequest is null ? 0 : 1) + (string.IsNullOrWhiteSpace(head) ? 0 : 1);

        return named switch
        {
            0 => null,
            3 => (repository!.Trim(), pullRequest!.Value, head!.Trim()),
            _ => throw new McpException("sequencer.incomplete_brief: a ship block names repository, pullRequest and head together."),
        };
    }

    internal static string RunId(string? runId) =>
        string.IsNullOrWhiteSpace(runId)
            ? throw new McpException("sequencer.no_run: name the runId start_run answered with, or a ship block's brief.")
            : runId;

    /// <summary>A refusal reaches the caller with its code, as the one exception whose message
    /// the SDK hands back.</summary>
    internal static async Task<JsonObject> Guard(Func<Task<JsonObject>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (SequencerRefusal refusal)
        {
            throw new McpException($"{refusal.Code}: {refusal.Message}");
        }
    }
}
