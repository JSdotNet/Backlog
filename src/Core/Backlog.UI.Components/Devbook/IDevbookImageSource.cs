using Microsoft.AspNetCore.Components;

namespace Backlog.UI.Components.Devbook;

/// <summary>
/// A host's answer to an image a devbook chapter names by something other than a
/// path — <c>scenario:&lt;scenarios file&gt;#&lt;label&gt;</c>, a journey's latest capture
/// of a screenshot point — cascaded to every chapter view below it.
/// <see cref="DevbookInlineTargets"/> asks it first; a null answer keeps its own rule.
/// The library resolves no file itself: the host knows the repository and its runs.
/// </summary>
public interface IDevbookImageSource
{
    /// <summary>What to draw for <c>![caption](target)</c> in the chapter at
    /// <paramref name="documentPath"/>, or null to leave the image to the chapter's own
    /// rule.</summary>
    RenderFragment? Image(string target, string caption, string? documentPath);
}
