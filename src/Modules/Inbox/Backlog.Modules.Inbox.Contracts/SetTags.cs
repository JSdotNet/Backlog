using System.ComponentModel.DataAnnotations;
using Backlog.Modules.Inbox.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>SetTags</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>SetTagsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetTags
{
    /// <summary>Replaces an item's tags with what the person picked. Bare names;
    /// every tag written this way is theirs, so none is auto-generated.</summary>
    [ValidatableType]
    public sealed record Command(Guid Id, [Required] [Rule<TagsToSetNameNoPerson>] IReadOnlyList<string> Tags);
}

/// <summary>
/// Asks <see cref="InboxItemFieldRules.PersonIsNeverATag"/> about the tags, each as the item bares it:
/// the first one the rule refuses. No tags — a clear — and a missing list, which
/// <c>[Required]</c> refuses, are nothing to judge.
/// </summary>
public sealed class TagsToSetNameNoPerson : RuleAdapter<SetTags.Command, string>
{
    /// <inheritdoc />
    protected override Guard<string> Guard => InboxItemFieldRules.PersonIsNeverATag;

    /// <inheritdoc />
    protected override bool TryMap(SetTags.Command model, out string input)
    {
        ArgumentNullException.ThrowIfNull(model);
        var bare = model.Tags?.Select(InboxItemFieldRules.BareTag).ToList() ?? [];
        input = bare.FirstOrDefault(tag => !Guard.Check(tag), string.Empty);
        return bare.Count > 0;
    }
}
