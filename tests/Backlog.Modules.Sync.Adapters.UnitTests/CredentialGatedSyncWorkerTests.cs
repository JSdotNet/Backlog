using Backlog.Modules.Sync.Abstractions;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// What every credential-gated sync worker shares. With the feature on but no device
/// credential stored, no cycle runs however long the clock goes on, and the first
/// cycle runs once one is stored. The work a worker starts on a caller's flow — a
/// requested cycle, the loop's timer — does not take that caller's change set (local
/// ADR 0071 §2). Written once here, run once per worker by each worker's own test
/// class, which supplies its fixture.
/// <para>
/// The Devbook subject and knowledge event workers assert their cycle's summary
/// beside the count, so they keep their own copy of these tests.
/// </para>
/// </summary>
public abstract class CredentialGatedSyncWorkerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan WellPastSeveralCycles = TimeSpan.FromMinutes(30);

    /// <summary>As much of a worker's fixture as these tests read.</summary>
    internal interface IGateFixture : IDisposable
    {
        FakeTimeProvider Clock { get; }

        InMemoryDeviceCredentialStore Credentials { get; }

        int SessionsResolved { get; }

        /// <summary>The change set current when the last cycle resolved its session.</summary>
        ChangeSet? ChangeSetDuringCycle { get; }

        /// <summary>Per timer the worker created, whether the flow was suppressed.</summary>
        IReadOnlyList<bool> TimersCreated { get; }

        Task NextCycle();

        /// <summary>The worker's own request, finished once its cycle has run.</summary>
        Task RequestSyncAsync();
    }

    /// <summary>The worker's fixture with its feature on and no credential stored.</summary>
    private protected abstract IGateFixture CreateUnpaired();

    /// <summary>The worker's fixture with its feature on and a credential stored.</summary>
    private protected abstract IGateFixture CreatePaired();

    /// <summary>The worker's own delay before its first cycle.</summary>
    private protected abstract TimeSpan FirstCycleDelay { get; }

    /// <summary>The credential a pairing would store.</summary>
    private protected abstract DeviceCredential PairedCredential { get; }

    [Fact]
    public async Task No_cycle_runs_until_a_device_credential_is_stored()
    {
        using var fixture = CreateUnpaired();

        fixture.Clock.Advance(WellPastSeveralCycles);

        Assert.Equal(0, fixture.SessionsResolved);

        var first = fixture.NextCycle();
        fixture.Credentials.Save(PairedCredential);
        fixture.Clock.Advance(FirstCycleDelay);
        await first.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);
    }

    /// <summary>A sync asked for inside a gesture is nobody's gesture: its cycle runs
    /// with no change set, so what it writes is not filed under the person's.</summary>
    [Fact]
    public async Task A_request_made_inside_a_change_set_runs_its_cycle_with_none()
    {
        using var fixture = CreatePaired();

        Task dispatched;
        using (ChangeContext.Enter(ChangeSet.Start(ChangeActor.Person, "A gesture")))
        {
            dispatched = fixture.RequestSyncAsync();
        }

        await dispatched.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);
        Assert.Null(fixture.ChangeSetDuringCycle);
    }

    /// <summary>A pairing saved inside a gesture starts the loop's timer on that call;
    /// the timer must not take the gesture's execution context, or every cycle after
    /// would run in its change set for the app's life.</summary>
    [Fact]
    public void A_timer_started_inside_a_change_set_does_not_take_its_execution_context()
    {
        using var fixture = CreateUnpaired();
        var before = fixture.TimersCreated.Count;

        using (ChangeContext.Enter(ChangeSet.Start(ChangeActor.Person, "Pairing")))
        {
            fixture.Credentials.Save(PairedCredential);
        }

        var created = fixture.TimersCreated.Skip(before).ToList();
        Assert.NotEmpty(created);
        Assert.All(created, suppressed => Assert.True(suppressed, "A timer created inside a change set took its execution context."));
    }
}
