namespace Backlog.UI.Components.Diagrams;

/// <summary>One node of an atlas as the Blazor index list and live region read it: what a
/// reader is told, nothing about painting. <see cref="Status"/> is the host's own word;
/// <see cref="ToneSlug"/> names a class the stylesheet defines.</summary>
/// <param name="Id">Stable identity, and what a selection is reported as.</param>
/// <param name="Label">The node's name, as a reader sees it.</param>
/// <param name="Kind">What sort of thing it is, in the host's words. May be empty.</param>
/// <param name="Status">The status word, printed as given. May be empty.</param>
/// <param name="ToneSlug">The tone modifier the stylesheet dresses the mark with. Empty draws the unknown mark.</param>
/// <param name="Group">The cluster this node belongs to, named for a reader.</param>
/// <param name="InDegree">How many nodes point at this one.</param>
/// <param name="OutDegree">How many nodes this one points at.</param>
public sealed record GraphAtlasNode(
    string Id,
    string Label,
    string Kind = "",
    string Status = "",
    string ToneSlug = "",
    string Group = "",
    int InDegree = 0,
    int OutDegree = 0);
