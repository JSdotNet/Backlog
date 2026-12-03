using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.Sync;

namespace Backlog.Modules.Devbook.Adapters.UnitTests;

/// <summary>
/// The devbook subject exchange's wire shape against the subject state store's record: what
/// leaves this machine has to come back in as it went out.
/// </summary>
public class DevbookSubjectReplicaDocumentsTests
{
    private const string Repository = "JSdotNet/Backlog";

    private static readonly DateTimeOffset Noon = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A proposal carries its approval and acceptance, a decision record
    /// its pull request; both have to come back out of the wire as they went
    /// in.</summary>
    [Fact]
    public void The_wire_shape_round_trips_the_stored_record()
    {
        var proposal = DevbookSubject.Proposal("add-subject-store");
        var approval = new DevbookSubjectDecision("DEV-TOWER", Noon, "sha256:0123abcd");
        var accepted = Local("accepted", Noon.AddMinutes(1), proposal) with
        {
            Approval = approval,
            Acceptance = approval with { At = Noon.AddMinutes(1) },
        };
        var decided = Local("decided", Noon, DevbookSubject.Decision(".devbook/arc42/adr/0044-subject-state.md", 1604));

        Assert.Equal(accepted, DevbookSubjectReplicaDocuments.ToState(DevbookSubjectReplicaDocuments.ToChange(accepted)));
        Assert.Equal(decided, DevbookSubjectReplicaDocuments.ToState(DevbookSubjectReplicaDocuments.ToChange(decided)));

        var wire = DevbookSubjectReplicaDocuments.ToChange(decided).Subject;
        Assert.Equal("decision", wire.Kind);
        Assert.Equal(".devbook/arc42/adr/0044-subject-state.md", wire.Key);
        Assert.Equal(1604, wire.PullRequest);
    }

    private static DevbookSubjectState Local(string state, DateTimeOffset updatedAt, DevbookSubject subject) =>
        new(DevbookSubject.IdFor(Repository, subject), Repository, subject, state, "DEV-TOWER", updatedAt, null, null, updatedAt);
}
