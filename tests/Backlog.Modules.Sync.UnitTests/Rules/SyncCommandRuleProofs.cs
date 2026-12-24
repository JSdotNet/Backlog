using Backlog.Modules.Sync.Extensions;
using JSdotNet.Domain.Testing;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sync.UnitTests.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on a Sync command (local ADRs 0079 and 0085 §12):
/// the command is validated by <see cref="CommandValidator"/> over the services <c>AddSyncModule()</c>
/// registers, the step the handler pipeline runs before the handler. With the rule knocked out the
/// command passes, so the test fails.
/// </summary>
public sealed class SyncCommandRuleProofs
{
    private static async Task IsRefusedAsync(string rule, string message, params object[] commands)
    {
        await using var services = new ServiceCollection().AddSyncModule().BuildServiceProvider();

        foreach (var command in commands)
        {
            var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);

            var refused = Assert.IsType<Failure>(result.Value);
            Assert.Equal([(rule, message)], refused.Errors.Select(error => (error.Code, error.Message)));
        }
    }

    [ProofFact("sync.device.has-a-name", Adapter = typeof(DeviceToRegisterHasAName))]
    public Task A_device_does_not_enrol_without_a_name() =>
        IsRefusedAsync(
            "sync.device.has-a-name",
            "A device needs a name so it can be told apart from the others.",
            new RegisterFirstDevice.Command("  "));

    [ProofFact("sync.device.has-a-name", Adapter = typeof(DeviceToPairHasAName))]
    public Task A_device_does_not_pair_without_a_name() =>
        IsRefusedAsync(
            "sync.device.has-a-name",
            "A device needs a name so it can be told apart from the others.",
            new RedeemPairingCode.Command("ABCD", ""));
}
