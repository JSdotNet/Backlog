using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Extensions;
using JSdotNet.Domain.Testing;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Inbox.UnitTests.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on an Inbox command (local ADRs 0079 and 0085 §12):
/// the command is validated by <see cref="CommandValidator"/> over the services <c>AddInboxModule()</c>
/// registers, the step the handler pipeline runs before the handler. With the rule knocked out the
/// command passes, so the test fails.
/// </summary>
public sealed class InboxCommandRuleProofs
{
    private static async Task IsRefusedAsync(string rule, string message, params object[] commands)
    {
        await using var services = new ServiceCollection().AddInboxModule().BuildServiceProvider();

        foreach (var command in commands)
        {
            var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);

            var refused = Assert.IsType<Failure>(result.Value);
            Assert.Equal([(rule, message)], refused.Errors.Select(error => (error.Code, error.Message)));
        }
    }

    [ProofFact("inbox.list.named", Adapter = typeof(ListToCreateIsNamed))]
    public Task A_list_is_not_created_without_a_name() =>
        IsRefusedAsync(
            "inbox.list.named",
            "A list needs a name.",
            new CreateList.Command("  "));

    [ProofFact("inbox.list.named", Adapter = typeof(ListToRenameIsNamed))]
    public Task A_list_is_not_renamed_to_nothing() =>
        IsRefusedAsync(
            "inbox.list.named",
            "A list needs a name.",
            new RenameList.Command(Guid.NewGuid(), ""));

    [ProofFact("inbox.group.named", Adapter = typeof(GroupToCreateIsNamed))]
    public Task A_group_is_not_created_without_a_name() =>
        IsRefusedAsync(
            "inbox.group.named",
            "A group needs a name.",
            new CreateGroup.Command("  "));

    [ProofFact("inbox.group.named", Adapter = typeof(GroupToRenameIsNamed))]
    public Task A_group_is_not_renamed_to_nothing() =>
        IsRefusedAsync(
            "inbox.group.named",
            "A group needs a name.",
            new RenameGroup.Command(Guid.NewGuid(), ""));

    [ProofFact("inbox.item.person-is-never-a-tag", Adapter = typeof(TagsToSetNameNoPerson))]
    public Task A_person_is_not_set_as_a_tag() =>
        IsRefusedAsync(
            "inbox.item.person-is-never-a-tag",
            "'@bob' names a person, and a person is not a tag.",
            new SetTags.Command(Guid.NewGuid(), ["deploy", " #@bob "]));
}
