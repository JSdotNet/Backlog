using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Goals.Features.ListImpediments;
using Backlog.Modules.Work.Goals.Features.TrackImpediment;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The published <see cref="IImpediments"/> port over the module's impediment handlers,
/// always on as the goals are (local ADR 0097 §9). <see cref="Changed"/> is held on
/// <see cref="ImpedimentSaved"/>, the singleton every save raises.
/// </summary>
/// <remarks>Each use case arrives as the handler interface the module registers it under
/// (local ADR 0085 §6), as <see cref="Goals"/>' do.</remarks>
public sealed class Impediments(
    IQueryHandler<ListImpedimentsQuery, IReadOnlyList<ImpedimentDto>> list,
    IQueryHandler<GetImpedimentQuery, Result<ImpedimentDto>> get,
    ICommandHandler<RaiseImpedimentCommand, Result<ImpedimentDto>> raise,
    ICommandHandler<MoveImpedimentCommand, Result<ImpedimentDto>> move,
    ICommandHandler<SetCheckAgainCommand, Result<ImpedimentDto>> setCheckAgain,
    ICommandHandler<EditImpedimentNoteCommand, Result<ImpedimentDto>> editNote,
    ICommandHandler<HoldBackItemCommand, Result<ImpedimentDto>> holdBack,
    ICommandHandler<ReleaseItemCommand, Result<ImpedimentDto>> release,
    ImpedimentSaved? saved = null)
    : IImpediments
{
    public event Action? Changed
    {
        add
        {
            if (saved is not null) saved.Changed += value;
        }
        remove
        {
            if (saved is not null) saved.Changed -= value;
        }
    }

    public async Task<Result<IReadOnlyList<ImpedimentDto>>> ListAsync(
        DateOnly? resolvedFrom = null,
        DateOnly? resolvedTo = null,
        CancellationToken cancellationToken = default) =>
        Result.Success(await list.Handle(new ListImpedimentsQuery(resolvedFrom, resolvedTo), cancellationToken).ConfigureAwait(false));

    public Task<Result<ImpedimentDto>> GetAsync(Guid impedimentId, CancellationToken cancellationToken = default) =>
        get.Handle(new GetImpedimentQuery(impedimentId), cancellationToken);

    public Task<Result<ImpedimentDto>> RaiseAsync(RaiseImpedimentRequest request, CancellationToken cancellationToken = default) =>
        raise.Handle(new RaiseImpedimentCommand(request), cancellationToken);

    public Task<Result<ImpedimentDto>> MoveAsync(
        Guid impedimentId,
        ImpedimentState state,
        string? with = null,
        CancellationToken cancellationToken = default) =>
        move.Handle(new MoveImpedimentCommand(impedimentId, state, with), cancellationToken);

    public Task<Result<ImpedimentDto>> SetCheckAgainAsync(Guid impedimentId, DateOnly? checkAgain, CancellationToken cancellationToken = default) =>
        setCheckAgain.Handle(new SetCheckAgainCommand(impedimentId, checkAgain), cancellationToken);

    public Task<Result<ImpedimentDto>> EditNoteAsync(Guid impedimentId, string? note, CancellationToken cancellationToken = default) =>
        editNote.Handle(new EditImpedimentNoteCommand(impedimentId, note), cancellationToken);

    public Task<Result<ImpedimentDto>> HoldBackAsync(Guid impedimentId, HeldBackItemDto item, CancellationToken cancellationToken = default) =>
        holdBack.Handle(new HoldBackItemCommand(impedimentId, item), cancellationToken);

    public Task<Result<ImpedimentDto>> ReleaseAsync(Guid impedimentId, HeldBackItemDto item, CancellationToken cancellationToken = default) =>
        release.Handle(new ReleaseItemCommand(impedimentId, item), cancellationToken);
}
