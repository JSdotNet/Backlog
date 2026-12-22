using Backlog.Modules.Devbook;
using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The use cases a Devbook pane sends (local ADR 0085 §6): each handler as the host composed it,
/// wrapped in its pipeline — or, where the host composed none (the storybook, a unit test that
/// renders a panel with the handful of services it asks for), the module's handler over the store
/// the panel already fell back on, so a pane never writes a store directly.
/// </summary>
public sealed class DevbookWrites
{
    private DevbookWrites(IServiceProvider services, IDevbookAnnotationStore annotations, IDevbookSubjectStateStore? subjects, IDevbookSyncDirectionStore? directions)
    {
        AddRemark = services.GetService<ICommandHandler<AddRemark.Command, DevbookAnnotation>>() ?? new AddRemarkHandler(annotations);
        EditRemark = services.GetService<ICommandHandler<EditRemark.Command>>() ?? new EditRemarkHandler(annotations);
        SetRemarkResolved = services.GetService<ICommandHandler<SetRemarkResolved.Command>>() ?? new SetRemarkResolvedHandler(annotations);
        DeleteRemark = services.GetService<ICommandHandler<DeleteRemark.Command>>() ?? new DeleteRemarkHandler(annotations);
        ReplyToRemark = services.GetService<ICommandHandler<ReplyToRemark.Command, DevbookAnnotation?>>() ?? new ReplyToRemarkHandler(annotations);
        RemoveResolvedRemarks = services.GetService<ICommandHandler<RemoveResolvedRemarks.Command, IReadOnlyList<Guid>>>() ?? new RemoveResolvedRemarksHandler(annotations);

        if (subjects is not null)
        {
            SetSubjectState = services.GetService<ICommandHandler<SetSubjectState.Command, DevbookSubjectOutcome>>() ?? new SetSubjectStateHandler(subjects);
            ApproveSubject = services.GetService<ICommandHandler<ApproveSubject.Command, DevbookSubjectOutcome>>() ?? new ApproveSubjectHandler(subjects, annotations);
            AcceptSubject = services.GetService<ICommandHandler<AcceptSubject.Command, DevbookSubjectOutcome>>() ?? new AcceptSubjectHandler(subjects, annotations);
        }

        if (directions is not null) SetSyncDirection = SyncDirection(services, directions);
    }

    /// <summary>The sync-direction write alone, for a pane that keeps no remarks.</summary>
    /// <param name="services">The host's services, asked for the handler.</param>
    /// <param name="directions">The direction map the pane reads, fallback included.</param>
    public static ICommandHandler<SetSyncDirection.Command, DevbookSyncStatement?> SyncDirection(IServiceProvider services, IDevbookSyncDirectionStore directions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(directions);

        return services.GetService<ICommandHandler<SetSyncDirection.Command, DevbookSyncStatement?>>() ?? new SetSyncDirectionHandler(directions);
    }

    /// <summary>The pane's writes, over the stores it reads.</summary>
    /// <param name="services">The host's services, asked for each handler.</param>
    /// <param name="annotations">The remark store the pane reads, fallback included.</param>
    /// <param name="subjects">The subject-state store the pane reads, or null where it keeps no workflow state.</param>
    /// <param name="directions">The direction map the pane reads, or null where it states no sync direction.</param>
    public static DevbookWrites For(
        IServiceProvider services,
        IDevbookAnnotationStore annotations,
        IDevbookSubjectStateStore? subjects = null,
        IDevbookSyncDirectionStore? directions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(annotations);

        return new DevbookWrites(services, annotations, subjects, directions);
    }

    /// <summary>Starts a remark.</summary>
    public ICommandHandler<AddRemark.Command, DevbookAnnotation> AddRemark { get; }

    /// <summary>Replaces a remark's body.</summary>
    public ICommandHandler<EditRemark.Command> EditRemark { get; }

    /// <summary>Resolves or reopens a remark.</summary>
    public ICommandHandler<SetRemarkResolved.Command> SetRemarkResolved { get; }

    /// <summary>Deletes a remark.</summary>
    public ICommandHandler<DeleteRemark.Command> DeleteRemark { get; }

    /// <summary>Folds a reply under a remark.</summary>
    public ICommandHandler<ReplyToRemark.Command, DevbookAnnotation?> ReplyToRemark { get; }

    /// <summary>Removes the resolved remarks among those given.</summary>
    public ICommandHandler<RemoveResolvedRemarks.Command, IReadOnlyList<Guid>> RemoveResolvedRemarks { get; }

    /// <summary>Sets a subject's workflow state; null where the pane was given no subject store.</summary>
    public ICommandHandler<SetSubjectState.Command, DevbookSubjectOutcome>? SetSubjectState { get; }

    /// <summary>Approves a change proposal; null where the pane was given no subject store.</summary>
    public ICommandHandler<ApproveSubject.Command, DevbookSubjectOutcome>? ApproveSubject { get; }

    /// <summary>Accepts a change proposal; null where the pane was given no subject store.</summary>
    public ICommandHandler<AcceptSubject.Command, DevbookSubjectOutcome>? AcceptSubject { get; }

    /// <summary>States or clears a sync direction; null where the pane was given no direction map.</summary>
    public ICommandHandler<SetSyncDirection.Command, DevbookSyncStatement?>? SetSyncDirection { get; }
}
