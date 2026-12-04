using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>A fact source answering what the test sets, per kind, counting the reads.</summary>
internal sealed class FakeGateFacts : IGateFacts
{
    public Dictionary<string, FactReading> Readings { get; } = new(StringComparer.Ordinal);

    public List<FactGateRequest> Asked { get; } = [];

    public Task<FactReading> ReadAsync(FactGateRequest request, CancellationToken cancellationToken = default)
    {
        Asked.Add(request);
        return Task.FromResult(Readings.GetValueOrDefault(request.Kind) ?? FactReading.Holds($"{request.Kind} holds."));
    }
}

/// <summary>The notices a run sent and the questions it asked, answered as the test sets.</summary>
internal sealed class FakeNotices : IGateNotices
{
    public List<GateNotice> Informed { get; } = [];

    public List<GateNotice> Asks { get; } = [];

    public List<GateNotice> ContinueAsks { get; } = [];

    public List<(string Handle, string Reason)> Closed { get; } = [];

    public Dictionary<string, GateReply> Replies { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, bool> Continues { get; } = new(StringComparer.Ordinal);

    public Task InformAsync(GateNotice notice, CancellationToken cancellationToken = default)
    {
        Informed.Add(notice);
        return Task.CompletedTask;
    }

    public Task<string?> AskAsync(GateNotice notice, CancellationToken cancellationToken = default)
    {
        Asks.Add(notice);
        return Task.FromResult<string?>($"ask-{Asks.Count}");
    }

    public Task<GateReply?> ReadReplyAsync(string handle, CancellationToken cancellationToken = default) =>
        Task.FromResult(Replies.GetValueOrDefault(handle));

    public Task<string?> AskToContinueAsync(GateNotice notice, CancellationToken cancellationToken = default)
    {
        ContinueAsks.Add(notice);
        return Task.FromResult<string?>($"continue-{ContinueAsks.Count}");
    }

    public Task<bool?> ReadContinueAsync(string handle, CancellationToken cancellationToken = default) =>
        Task.FromResult(Continues.TryGetValue(handle, out var answer) ? answer : (bool?)null);

    public Task CloseAsync(string handle, string reason, CancellationToken cancellationToken = default)
    {
        Closed.Add((handle, reason));
        return Task.CompletedTask;
    }
}

/// <summary>Records every resume request, refusing with what the test sets.</summary>
internal sealed class FakeResumer : IRunResumer
{
    public List<(string Repository, Guid Entry)> Queued { get; } = [];

    public ResumeOutcome Outcome { get; set; } = ResumeOutcome.Done;

    public bool Throws { get; set; }

    public int Asked { get; private set; }

    public Task<ResumeOutcome> QueueResumeAsync(string repository, Guid entryId, CancellationToken cancellationToken = default)
    {
        Asked++;
        if (Throws) throw new InvalidOperationException("The queue is unreachable.");
        if (Outcome.Queued) Queued.Add((repository, entryId));
        return Task.FromResult(Outcome);
    }
}
