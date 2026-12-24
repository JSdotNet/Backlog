using System.Diagnostics;

namespace Backlog.ArchitectureTests;

/// <summary>
/// <c>build/Deploy-Azure.ps1</c> and <c>build/Get-SyncServiceVersion.ps1</c> act only on the
/// deployment they are told to, and a deploy never drops the service's owner pin.
/// </summary>
/// <remarks>
/// Rule: .devbook/domain/sync/requirements.md#requirement-an-unpinned-deployed-service-enrols-no-device-beside-another-owners
/// <para>Run through <c>pwsh</c>, with <c>az</c> and <c>azd</c> replaced by functions that log their
/// arguments, so no case signs in or reaches Azure.</para>
/// </remarks>
public sealed class SyncDeploymentTargetTests : IDisposable
{
    private const string Subscription = "11111111-1111-1111-1111-111111111111";
    private const string OtherSubscription = "22222222-2222-2222-2222-222222222222";
    private const string Owner = "33333333-3333-3333-3333-333333333333";
    private const string OtherOwner = "44444444-4444-4444-4444-444444444444";

    private readonly TemporaryDirectory _directory = new("sync-deployment-target");

    public void Dispose() => _directory.Dispose();

    [Theory]
    [InlineData("Deploy-Azure.ps1", "")]
    [InlineData("Deploy-Azure.ps1", "-Mode deploy")]
    [InlineData("Get-SyncServiceVersion.ps1", "-Side deployed")]
    public void Without_a_subscription_a_script_stops_before_it_calls_Azure(string script, string arguments)
    {
        var run = Run(script, arguments);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("-SubscriptionId", run.Error, StringComparison.Ordinal);
        Assert.Empty(run.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData($$"""{"AZURE_SUBSCRIPTION_ID":"{{Subscription}}"}""")]
    [InlineData($$"""{"AZURE_SUBSCRIPTION_ID":"{{Subscription}}","SYNC_OWNER_ID":""}""")]
    public void A_deploy_without_an_owner_pin_changes_nothing(string? environment)
    {
        var run = Run("Deploy-Azure.ps1", $"-Mode deploy -SubscriptionId {Subscription}", environment);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("-OwnerId", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(run.Calls, ChangesSomething);
    }

    [Fact]
    public void A_deploy_into_a_new_environment_pins_the_owner_before_it_provisions()
    {
        var run = Run("Deploy-Azure.ps1", $"-Mode deploy -SubscriptionId {Subscription} -OwnerId {Owner}");

        Assert.True(run.ExitCode == 0, run.Error);
        AssertInOrder(run.Calls, "azd env new", $"azd env set SYNC_OWNER_ID {Owner}", "azd provision --no-prompt");
    }

    [Fact]
    public void A_deploy_keeps_the_pin_its_environment_holds()
    {
        var run = Run("Deploy-Azure.ps1", $"-Mode deploy -SubscriptionId {Subscription}", Environment(Subscription, Owner));

        Assert.True(run.ExitCode == 0, run.Error);
        AssertInOrder(run.Calls, $"azd env set SYNC_OWNER_ID {Owner}", "azd provision --no-prompt");
    }

    [Fact]
    public void A_given_owner_replaces_the_one_its_environment_holds()
    {
        var run = Run("Deploy-Azure.ps1", $"-Mode deploy -SubscriptionId {Subscription} -OwnerId {Owner}", Environment(Subscription, OtherOwner));

        Assert.True(run.ExitCode == 0, run.Error);
        AssertInOrder(run.Calls, $"azd env set SYNC_OWNER_ID {Owner}", "azd provision --no-prompt");
    }

    [Theory]
    [InlineData("deploy")]
    [InlineData("what-if")]
    public void An_environment_of_another_subscription_is_refused(string mode)
    {
        var run = Run("Deploy-Azure.ps1", $"-Mode {mode} -SubscriptionId {Subscription} -OwnerId {Owner}", Environment(OtherSubscription, Owner));

        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(OtherSubscription, run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(run.Calls, ChangesSomething);
    }

    [Fact]
    public void A_preview_without_an_owner_pin_still_runs_and_provisions_nothing()
    {
        var run = Run("Deploy-Azure.ps1", $"-SubscriptionId {Subscription}");

        Assert.True(run.ExitCode == 0, run.Error);
        Assert.Contains("azd provision --preview --no-prompt", run.Calls);
        Assert.DoesNotContain("azd provision --no-prompt", run.Calls);
    }

    private sealed record ScriptRun(int ExitCode, string Error, IReadOnlyList<string> Calls);

    private static string Environment(string subscription, string owner) =>
        $$"""{"AZURE_SUBSCRIPTION_ID":"{{subscription}}","SYNC_OWNER_ID":"{{owner}}"}""";

    private static bool ChangesSomething(string call) =>
        call.StartsWith("azd provision", StringComparison.Ordinal)
        || call.StartsWith("azd deploy", StringComparison.Ordinal)
        || call.StartsWith("azd env new", StringComparison.Ordinal)
        || call.StartsWith("azd env set", StringComparison.Ordinal);

    private static void AssertInOrder(IReadOnlyList<string> calls, params string[] prefixes)
    {
        var position = -1;
        foreach (var prefix in prefixes)
        {
            var found = calls.ToList().FindIndex(position + 1, call => call.StartsWith(prefix, StringComparison.Ordinal));
            Assert.True(found > position, $"'{prefix}' is missing or out of order in:\n{string.Join('\n', calls)}");
            position = found;
        }
    }

    /// <param name="environment">What <c>azd env get-values</c> answers, or <c>null</c> when the azd
    /// environment does not exist.</param>
    private ScriptRun Run(string script, string arguments, string? environment = null)
    {
        var log = _directory.Combine("calls.log");
        var answers = _directory.Combine("environment.json");
        File.WriteAllText(log, string.Empty);
        if (environment is not null)
        {
            File.WriteAllText(answers, environment);
        }

        var wrapper = _directory.Combine("run.ps1");
        File.WriteAllText(wrapper, $$"""
            $ErrorActionPreference = 'Stop'
            function az {
                Add-Content -LiteralPath '{{log}}' -Value "az $args"
                $global:LASTEXITCODE = 0
                if ("$args" -like 'account show*tenantId*') { return '55555555-5555-5555-5555-555555555555' }
                if ("$args" -like 'account show*--query*') { return '{"name":"Test","user":"test"}' }
                if ("$args" -like 'keyvault secret list*') { return '["sync-token-signing-key"]' }
            }
            function azd {
                Add-Content -LiteralPath '{{log}}' -Value "azd $args"
                $global:LASTEXITCODE = 0
                if ("$args" -like 'env select*' -and -not (Test-Path -LiteralPath '{{answers}}')) { $global:LASTEXITCODE = 1 }
                if ("$args" -like 'env get-values*' -and (Test-Path -LiteralPath '{{answers}}')) { return Get-Content -Raw -LiteralPath '{{answers}}' }
            }
            try { & '{{RepositoryRoot.File("build", script)}}' {{arguments}} }
            catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }
            exit 0
            """);

        var startInfo = new ProcessStartInfo("pwsh", ["-NoProfile", "-NonInteractive", "-File", wrapper])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Start(startInfo);
        var error = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return new ScriptRun(process.ExitCode, error.GetAwaiter().GetResult(), File.ReadAllLines(log));
    }

    private static Process Start(ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo)!;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip("PowerShell 7 (pwsh) is not installed.");
            throw;
        }
    }
}
