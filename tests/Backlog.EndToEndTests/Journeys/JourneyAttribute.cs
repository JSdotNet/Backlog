namespace Backlog.EndToEndTests.Journeys;

/// <summary>
/// Marks a class as the spec of one devbook journey: its address,
/// <c>&lt;scenarios file&gt;#&lt;journey&gt;</c>, and the signature it was derived
/// from, which <c>node .devbook/_tools/scenarios/signature.mjs</c> prints. devbook's
/// coverage check (<c>.devbook/_tools/scenarios/check.mjs</c>) reads both from the
/// source, with the <c>Shot("&lt;label&gt;")</c> calls after it, the way it reads a
/// Playwright spec's header — so the label is always a literal at the call.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class JourneyAttribute(string address, string signature) : Attribute
{
    public string Address { get; } = address;

    public string Signature { get; } = signature;
}
