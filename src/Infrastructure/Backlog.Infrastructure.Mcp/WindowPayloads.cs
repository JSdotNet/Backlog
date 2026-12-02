namespace Backlog.Infrastructure.Mcp;

/*
    What a tool answers with.

    This project's own records rather than the modules' DTOs, and the difference
    is not ceremony. A DTO is a module's published shape and changes when the
    module's screens need it to; a tool's answer is a contract with a session
    that has no way to be told it moved. Projecting also lets a payload leave out
    the fields a reading session has no use for — an attachment, a recurrence
    rule, a band colour — which is the whole of what keeps a tool answer readable
    in a transcript.

    Enums cross as their published wire tokens (EnumMap) where the module has
    one, and as their member name where it does not. Never as an ordinal: a
    number would silently change meaning the day somebody inserts a member.
*/
/// <summary>What <c>open_window</c> answered.</summary>
/// <param name="Surface">The surface's id, as the catalog holds it.</param>
/// <param name="Target"><c>desktop</c> or <c>web</c>.</param>
/// <param name="Opened">True when a native window was opened. Always false for
/// <c>web</c>, which opens nothing.</param>
/// <param name="Url">For <c>web</c>, the page's full address with its single-use link
/// token, or null when no page is served now. Null for <c>desktop</c>.</param>
/// <param name="BacklogLink">The <c>backlog://window/{surfaceId}?…</c> link that opens the
/// same surface in the installed app. It carries no token and stays valid.</param>
/// <param name="Answer">The sentence to report, already written for a person.</param>
public sealed record WindowOpenedPayload(
    string Surface,
    string Target,
    bool Opened,
    string? Url,
    string BacklogLink,
    string Answer);
