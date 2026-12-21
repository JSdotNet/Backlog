using Backlog.Modules.Sync.Api.Security;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Api.Endpoints;

/// <summary>
/// Registration, pairing, and the credential-for-token exchange.
/// <para>
/// Three of the five run anonymously, which is the whole shape of an
/// account-free product: a device with no owner yet has nothing to authenticate
/// as, and what authorizes each of those calls is in the body — an enrolment code,
/// a pairing code, or a device's signed assertion or registration credential —
/// rather than in a header.
/// </para>
/// </summary>
internal static class DeviceEndpoints
{
    internal static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder sync)
    {
        // The registry and the code store are Cosmos-backed, so every route
        // here can meet the store not being up yet — including the token
        // exchange, which is the one call every sync begins with. The filter
        // turns that into the coded 503 the client already treats as "come
        // back later" rather than an unclassified 500.
        var devices = sync.MapGroup(string.Empty)
            .WithTags("Devices")
            .AddEndpointFilter<ReplicaFaultFilter>();

        devices.MapPost(SyncRoutes.RegisterDevice, RegisterDevice)
            .AllowAnonymous()
            .WithSummary("Enrols a device as the owner's with the one-time code its owner sign-in handed back; recovery revokes the rest.");

        devices.MapPost(SyncRoutes.RedeemPairingCode, RedeemPairingCode)
            .AllowAnonymous()
            .WithSummary("Joins an existing owner by redeeming a pairing code.");

        devices.MapPost(SyncRoutes.DeviceToken, IssueDeviceToken)
            .AllowAnonymous()
            .WithSummary("Exchanges a signed device assertion, or a registration credential, for a short-lived device token.");

        var paired = devices.MapGroup(string.Empty)
            .RequireAuthorization(SyncPolicies.PairedDevice)
            .RequireOwnerScope();

        paired.MapPost(SyncRoutes.PairingCodes, IssuePairingCode)
            .WithSummary("Mints a single-use pairing code for a second device.");

        paired.MapGet(SyncRoutes.DeviceStatus, DescribeOwner)
            .WithSummary("Describes the calling device and its owner.");

        paired.MapGet(SyncRoutes.Devices, ListDevices)
            .WithSummary("Lists the owner's devices, each with the device that paired it.");

        paired.MapDelete(SyncRoutes.Device, RevokeDevice)
            .WithSummary("Revokes one of the owner's other devices.");

        return sync;
    }

    private static async Task<IResult> RegisterDevice(
        HttpContext context,
        RegisterDeviceRequest request,
        ICommandHandler<RegisterFirstDevice.Command, Result<DeviceRegistrationResponse>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new RegisterFirstDevice.Command(request.DeviceName, request.EnrolmentCode, request.CodeVerifier, request.PublicKey), cancellationToken);

        return SyncResults.From(
            context,
            result,
            registration => Results.Created(SyncRoutes.Absolute(SyncRoutes.DeviceStatus), registration));
    }

    private static async Task<IResult> RedeemPairingCode(
        HttpContext context,
        RedeemPairingCodeRequest request,
        ICommandHandler<RedeemPairingCode.Command, Result<DeviceRegistrationResponse>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(
            new RedeemPairingCode.Command(request.Code, request.DeviceName, request.PublicKey), cancellationToken);

        return SyncResults.From(
            context,
            result,
            registration => Results.Created(SyncRoutes.Absolute(SyncRoutes.DeviceStatus), registration));
    }

    private static async Task<IResult> IssueDeviceToken(
        HttpContext context,
        DeviceTokenRequest request,
        ICommandHandler<IssueDeviceToken.Command, Result<DeviceTokenResponse>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(
            new IssueDeviceToken.Command(
                request.DeviceId,
                request.Credential,
                request.ClientAssertionType,
                request.ClientAssertion,
                request.PublicKey),
            cancellationToken);

        return SyncResults.From(context, result, Results.Ok);
    }

    private static async Task<IResult> IssuePairingCode(
        HttpContext context,
        ICommandHandler<IssuePairingCode.Command, Result<PairingCodeResponse>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new IssuePairingCode.Command(context.GetOwnerScope()), cancellationToken);

        return SyncResults.From(
            context,
            result,
            code => Results.Created(SyncRoutes.Absolute(SyncRoutes.PairingCodes), code));
    }

    private static async Task<IResult> DescribeOwner(
        HttpContext context,
        IQueryHandler<DescribeOwner.Query, Result<DeviceStatusResponse>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new DescribeOwner.Query(context.GetOwnerScope()), cancellationToken);

        return SyncResults.From(context, result, Results.Ok);
    }

    private static async Task<IResult> ListDevices(
        HttpContext context,
        IQueryHandler<ListDevices.Query, Result<DeviceListResponse>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new ListDevices.Query(context.GetOwnerScope()), cancellationToken);

        return SyncResults.From(context, result, Results.Ok);
    }

    private static async Task<IResult> RevokeDevice(
        HttpContext context,
        Guid id,
        ICommandHandler<RevokeDevice.Command, Result> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new RevokeDevice.Command(context.GetOwnerScope(), id), cancellationToken);

        return SyncResults.From(context, result, Results.NoContent);
    }
}
