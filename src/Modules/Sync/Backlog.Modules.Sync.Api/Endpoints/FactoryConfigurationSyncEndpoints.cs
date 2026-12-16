using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Api.Security;
using Backlog.Modules.Sync.Features.PullFactoryConfigurations;
using Backlog.Modules.Sync.Features.PushFactoryConfigurations;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Api.Endpoints;

/// <summary>
/// The two directions of factory configuration replication (local ADR 0081 §1): a device
/// pushes the factory records it saved, and pulls what its other devices saved.
/// <para>
/// <see cref="DevbookSubjectSyncEndpoints"/>' shape, down to the filter order and the edge
/// validation, for the reason that class gives. Only the numbers differ: a record may weigh
/// more than a megabyte, so a push carries few and a pull page is small. Neither route reads
/// a configuration.
/// </para>
/// <para>
/// Only the autonomy record still travels here. A change of the retired configuration kind
/// passes the edge validation, so an older desktop's batch is not refused whole, and the handler
/// drops it; a pull never hands one out (<see cref="FactoryRecordKinds"/>).
/// </para>
/// </summary>
internal static class FactoryConfigurationSyncEndpoints
{
    /// <summary>A pull page's default — few, because one record may carry forty versions of a
    /// configuration up to 32 KB each.</summary>
    private const int DefaultMaxItems = 10;

    private const int MaximumMaxItems = 20;

    internal static IEndpointRouteBuilder MapFactoryConfigurationSyncEndpoints(this IEndpointRouteBuilder sync)
    {
        var configurations = sync.MapGroup(string.Empty)
            .WithTags("FactoryConfigurations")
            .RequireAuthorization(SyncPolicies.PairedDevice)
            .AddEndpointFilter<ReplicaFaultFilter>()
            .RequireOwnerScope();

        configurations.MapPost(SyncRoutes.FactoryConfigurations, PushFactoryConfigurations)
            .WithMetadata(new RequestBodyLimit(SyncRequestLimits.FactoryConfigurationPushBodyBytes))
            .WithSummary("Writes a batch of factory configuration changes into this owner's replica.");

        configurations.MapGet(SyncRoutes.FactoryConfigurations, PullFactoryConfigurations)
            .WithSummary("Reads this owner's factory configuration changes from a cursor.");

        return sync;
    }

    /// <param name="request">Capped and validated here rather than in the handler: what one
    /// request may carry is a property of this transport.</param>
    private static async Task<IResult> PushFactoryConfigurations(
        HttpContext context,
        PushFactoryConfigurationsRequest request,
        ICommandHandler<PushFactoryConfigurationsCommand, Result<PushFactoryConfigurationsResponse>> handler,
        CancellationToken cancellationToken)
    {
        var changes = request.Configurations ?? [];

        if (changes.Count > SyncRequestLimits.MaximumPushFactoryConfigurations)
        {
            // Refused whole rather than trimmed, so a device is never told 200 for records
            // nobody stored.
            return SyncResults.From(
                context,
                Result.Failure<PushFactoryConfigurationsResponse>(Error.Validation(
                    SyncErrorCodes.FactoryConfigurationBatchTooLarge,
                    $"A push may carry at most {SyncRequestLimits.MaximumPushFactoryConfigurations} factory configuration changes; this one carried {changes.Count}.")),
                Results.Ok);
        }

        if (OutOfBounds(changes) is { } refusal)
        {
            return SyncResults.From(context, Result.Failure<PushFactoryConfigurationsResponse>(refusal), Results.Ok);
        }

        var result = await handler.Handle(
            new PushFactoryConfigurationsCommand(context.GetOwnerScope(), changes), cancellationToken);

        return SyncResults.From(context, result, Results.Ok);
    }

    private static async Task<IResult> PullFactoryConfigurations(
        HttpContext context,
        string? since,
        int? maxItems,
        IQueryHandler<PullFactoryConfigurationsQuery, Result<PullFactoryConfigurationsResponse>> handler,
        CancellationToken cancellationToken)
    {
        var page = Math.Clamp(maxItems ?? DefaultMaxItems, 1, MaximumMaxItems);

        var result = await handler.Handle(
            new PullFactoryConfigurationsQuery(context.GetOwnerScope(), since, page), cancellationToken);

        return SyncResults.From(context, result, Results.Ok, SyncPublishedCodes.CursorField);
    }

    /// <summary>
    /// The first change this service will not store, by
    /// <see cref="FactoryConfigurationRecordLimits.WhyRefused"/> — the rule the desktop runs
    /// before it pushes — or null. The whole batch is refused, so the service never answers
    /// 200 for a record it did not store.
    /// </summary>
    private static Error? OutOfBounds(IReadOnlyList<FactoryConfigurationChange> changes)
    {
        foreach (var change in changes)
        {
            // A null element is a caller's JSON, never ours.
            if (change is null)
            {
                return Error.Validation(SyncErrorCodes.FactoryConfigurationInvalid, "A push may not carry an empty change.");
            }

            if (FactoryConfigurationRecordLimits.WhyRefused(change) is { } reason)
            {
                return Error.Validation(SyncErrorCodes.FactoryConfigurationInvalid, reason);
            }
        }

        return null;
    }
}
