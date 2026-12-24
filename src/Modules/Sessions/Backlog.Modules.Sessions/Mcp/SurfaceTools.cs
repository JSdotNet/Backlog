using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The names the delivery engine's <c>delivery.surface.lifecycle@1</c> capability is reached by —
/// one use case each, addressed by the worktree the caller names — and the checks they share.
/// The port's refusals are raised as the <see cref="ArgumentException"/> on the argument they
/// judged. <c>runContext</c>, <c>execution</c> and <c>quality</c> bind as <see cref="JsonElement"/>,
/// not <see cref="JsonObject"/>, so a non-object reaches the handler and fails with an
/// <see cref="ModelContextProtocol.McpException"/> naming the argument.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#delivery-run-recording</remarks>
public static class SurfaceTools
{
    internal const string OpenDashboard = DeliverySurfaceOperations.OpenDashboard;
    internal const string StartRun = DeliverySurfaceOperations.StartRun;
    internal const string RecordPrompt = DeliverySurfaceOperations.RecordPrompt;
    internal const string SetRunContext = DeliverySurfaceOperations.SetRunContext;
    internal const string UpdateStage = DeliverySurfaceOperations.UpdateStage;
    internal const string FinishRun = DeliverySurfaceOperations.FinishRun;
    internal const string ListRuns = DeliverySurfaceOperations.ListRuns;
    internal const string GetRun = DeliverySurfaceOperations.GetRun;

    /// <summary>The argument as the object the port takes, or null where it was left
    /// out or sent as JSON null — both say nothing about it. A string holding the JSON
    /// text of an object is that object: <see cref="ToolArguments"/> decodes such a
    /// string for every other argument, but leaves this one alone because its schema
    /// names no type, so it is decoded here. Anything else is refused by name, here rather
    /// than at the binder, which would answer a generic sentence.</summary>
    internal static JsonObject? ObjectOrRefuse(JsonElement? argument, string name) => argument switch
    {
        null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        { ValueKind: JsonValueKind.Object } element => JsonObject.Create(element),
        { ValueKind: JsonValueKind.String } element when EncodedObject(element.GetString()) is { } decoded => decoded,
        { } element => throw McpFailure.From(Error.Validation(
            $"{name}.not-an-object",
            $"{name} must be a JSON object; it was sent as {Kind(element.ValueKind)}."))
    };

    private static JsonObject? EncodedObject(string? text)
    {
        try
        {
            return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Kind(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Array => "an array",
        JsonValueKind.String => "a string",
        JsonValueKind.Number => "a number",
        _ => "a boolean"
    };

    /// <summary>
    /// A delivery-run rule's refusal as the exception this edge publishes for it:
    /// the <see cref="ArgumentException"/> on the argument the rule
    /// judged, with the rule's message — an <see cref="ArgumentOutOfRangeException"/> where
    /// the argument is an index, carrying the value refused. The SDK answers either with
    /// "An error occurred invoking '&lt;tool&gt;'."; a rule id is the code
    /// inside the domain only (local ADR 0079 §3), so it does not cross. An error no
    /// delivery-run rule raised is no argument's fault, and crosses as an
    /// <see cref="McpFailure"/>.
    /// </summary>
    internal static Exception Relayed(Error refused, string argument, int? index = null)
    {
        if (refused.Code == LocalDeliverySurfaceLifecycle.AStageOutsideTheListIsRefused.Id && index is { } actual)
        {
            return new ArgumentOutOfRangeException(argument, actual, refused.Message);
        }

        if (refused.Code == LocalDeliverySurfaceLifecycle.AnUnknownTriggerIsRefused.Id
            || refused.Code == LocalDeliverySurfaceLifecycle.AnUnknownStageStatusIsRefused.Id
            || refused.Code == LocalDeliverySurfaceLifecycle.ARecordedRunIsWrittenInOneStatusVocabulary.Id)
        {
            return new ArgumentException(refused.Message, argument);
        }

        return McpFailure.From(refused);
    }
}
