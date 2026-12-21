using Backlog.Modules.Capture.Abstractions.DataTransferObjects;
using Backlog.Modules.Capture.Abstractions.Services;
using Backlog.Modules.Capture.Features.RunCapture;
using Backlog.Modules.Capture.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Capture.Extensions;

/// <summary>
/// The module's composition root: a host calls this once and gets the run and its handler.
/// </summary>
/// <remarks>
/// <see cref="ICaptureSourceSettings"/>, <see cref="ICaptureRunLog"/>, <see cref="ICaptureTargetLedger"/>,
/// the <c>ICaptureSourceAdapter</c>s and <c>ICaptureDelivery</c> are ports the host composes, so they are
/// not registered here; <see cref="ICaptureSourceAvailability"/> is, only as a fail-closed fallback.
/// </remarks>
public static class CaptureModuleRegistration
{
    public static IServiceCollection AddCaptureModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<ICommandHandler<RunCaptureCommand, Result<CaptureRunResultDto>>, RunCaptureCommandHandler>();
        });
        services.AddScoped<ICaptureRunner, CaptureRunner>();

        // The run stamps when it happened. TryAdd, so a host that already fixed
        // the clock — a test, or the dashboard's fake — keeps its own.
        services.TryAddSingleton(TimeProvider.System);

        // Which sources are offered: every kind but the event page, until an
        // adapter that can read the Events area's flag answers instead. TryAdd,
        // so a host that answered first keeps its answer.
        services.TryAddSingleton<ICaptureSourceAvailability, DefaultCaptureSourceAvailability>();

        return services;
    }
}
