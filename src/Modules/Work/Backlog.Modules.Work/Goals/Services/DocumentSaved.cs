using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>The notice a saved impediment raises (<see cref="ImpedimentSaved"/>), and the one
/// <see cref="ImpedimentReplication"/> forwards a person's change from. A goal raises
/// <see cref="Domain.GoalChanged"/> instead (local ADR 0086 §6).</summary>
public abstract class DocumentSaved
{
    public event Action? Changed;

    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}
