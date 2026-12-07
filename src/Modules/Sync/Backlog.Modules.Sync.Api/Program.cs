using System.Diagnostics;
using Backlog.Modules.Sync.Api.Adapters.BlobStorage.Extensions;
using Backlog.Modules.Sync.Api.Adapters.NotificationHubs.Extensions;
using Backlog.Modules.Sync.Api.Adapters.WebPubSub.Extensions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Api;
using Backlog.Modules.Sync.Api.Adapters.Extensions;
using Backlog.Modules.Sync.Api.Endpoints;
using Backlog.Modules.Sync.Api.Options;
using Backlog.Modules.Sync.Api.Security;
using Backlog.Modules.Sync.Api.Transcription;
using Backlog.Modules.Sync.Extensions;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Services;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Security first, because everything below is registered behind it: the
// fallback policy denies any endpoint that does not open itself.
var generatedDevelopmentSigningKey = builder.AddSyncAuthentication();

// Every non-success response is RFC 7807 (inherited ADR 0017), including the
// ones the framework produces rather than an endpoint: a 401 from the bearer
// handler and a 500 from an unhandled exception come back in the same shape as
// a 409 from a handler.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions["traceId"] =
        Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
});

builder.Services.AddOpenApi();

// Transport validation at the edge (org ADR 0004): the DataAnnotations on the request
// records say what a body must carry before any handler runs, and a body that misses one
// is a 400 Problem Details with an `errors` extension. What a value means — a code that
// matches, a cursor that is the caller's — stays with the handlers and the model.
builder.Services.AddValidation();

// Before AddSyncModule, so the concrete replicas win: the module registers its
// in-memory stand-ins with TryAdd, which no-op once this has registered the
// Cosmos-backed ones for both containers. And this call itself no-ops when there
// is no Cosmos connection string, which is what lets the endpoint tests and a
// bare `dotnet run` work with no emulator anywhere.
builder.AddCosmosReplicas();

// The attachment store (local ADR 0014), on the same terms: before AddSyncModule
// so the blob-backed store wins, and a no-op in Development with no `attachments`
// connection, which leaves the module's in-memory store standing.
builder.AddAttachmentBlobStore();

// The realtime nudge to the desktops (local ADR 0039 §4), on the same terms once more —
// except that with no hub configured it is a no-op in every environment, because the nudge
// holds no data: the module's no-op channel stands, negotiate hands out no URL, and every
// desktop keeps its two-minute poll. That is the Aspire run, which has no Web PubSub.
builder.AddWebPubSubNudge();

// The Android push to the phones (local ADR 0039 §4), on the nudge's terms: with no hub
// configured it is a no-op in every environment, because a push holds no data either — the
// module's no-op channel stands, registration answers "not registered", and a phone finds a
// notification on its next pull. That is the Aspire run, which has no Notification Hubs.
builder.AddNotificationHubsPush();

// The upload cap and the type allowlist. Settings, so widening "any file" is a
// configuration change; validated at startup like every other section.
builder.Services.AddOptions<SyncAttachmentOptions>()
    .BindConfiguration(SyncAttachmentOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

// The dictation relay (local ADR 0045), on the nudge's terms: before AddSyncModule so the
// Foundry-backed transcriber wins, and with no endpoint configured a no-op in every
// environment — the module's stand-in answers 503 and every phone dictates on the device.
// Its settings (the cap and the audio allowlist) are bound and validated either way.
builder.AddDictationTranscription();

// Who may enrol a device (local ADR 0058 §1): the configured owner, signed in through
// GitHub. Before AddSyncModule so the configured owner wins over the module's stand-in;
// anywhere but Development the service refuses to start without it.
builder.AddOwnerEnrolment();

// The remote connector's authorization server (local ADR 0058 §8): its settings and token
// issuer, on the same terms — before AddSyncModule, so the configured settings win.
builder.AddConnectorAuthorization();

// The remote /mcp endpoint the connector's tokens are for (local ADR 0058 §8): its own bearer
// scheme, the inbox:capture policy and the MCP server with its one tool group.
builder.AddRemoteMcpServer();

builder.Services.AddSyncModule();

// The module declares the port and the host implements it, so the signing key
// and the validation parameters that check it stay together.
builder.Services.AddSingleton<IDeviceTokenIssuer, JwtDeviceTokenIssuer>();

// Same reason, and the same key: the pull cursor is signed with a key derived
// from the token signing key, so minting and verifying stay in the one place
// that holds it.
builder.Services.AddSingleton<ISyncCursorCodec, HmacSyncCursorCodec>();

// The module's own activities and counters (inherited ADR 0010). ServiceDefaults
// only listens to the source named for the application, and these are named for
// the module so the signal reads the same wherever the handlers run.
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(SyncTelemetry.Name))
    .WithMetrics(metrics => metrics.AddMeter(SyncTelemetry.Name));

var app = builder.Build();

if (generatedDevelopmentSigningKey)
{
    app.WarnAboutEphemeralSigningKey();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Development only. The document names every route and its shape, which is a
// map of the surface handed to anyone who asks; a deployed sync service has no
// reason to publish one anonymously.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();

    // The API reference over that document (org ADR 0004), on the same terms.
    app.MapScalarApiReference().AllowAnonymous();
}

// The GitHub OAuth App's registered callback, at the root rather than under the
// sync group: the browser comes back here after the owner signs in.
app.MapGitHubCallback();

// The remote connector's authorization server, at the root for the same reason: claude.ai
// finds it from the issuer, and RFC 8414 puts the metadata at the origin.
app.MapAuthorizationServer();

// The resource server those tokens are for, and its RFC 9728 metadata, at the root: the
// /mcp URL is the tokens' audience (RFC 8707).
app.MapRemoteMcp();

var sync = app.MapGroup(SyncRoutes.Base);

sync.MapDeviceEndpoints();
sync.MapEnrolmentEndpoints();
sync.MapInboxEndpoints();
sync.MapTaskSyncEndpoints();
sync.MapSessionSyncEndpoints();
sync.MapAnnotationSyncEndpoints();
sync.MapDevbookSubjectSyncEndpoints();
sync.MapFactoryConfigurationSyncEndpoints();
sync.MapKnowledgeEventSyncEndpoints();
sync.MapNotificationSyncEndpoints();
sync.MapAttachmentSyncEndpoints();
sync.MapTranscriptionEndpoints();
sync.MapConnectorEndpoints();

// The service saying what it is, and which build it is. No owner, no data,
// nothing to protect — the commit is public history, and it is what lets a
// developer machine see that the deployed service is behind the repository
// without signing in to Azure to ask (see build/Get-SyncServiceVersion.ps1).
// `version` is the compatibility number clients compare against; `release` is the
// release the deploy shipped this build under, null when none did.
app.MapGet("/", () => Results.Ok(new
    {
        service = "Backlog Sync",
        role = "thin sync layer",
        version = BuildInformation.Version,
        release = BuildInformation.Release,
        commit = BuildInformation.Commit
    }))
    .AllowAnonymous();

app.Run();

/// <summary>
/// Named so <c>WebApplicationFactory&lt;Program&gt;</c> can find the entry point
/// of a top-level-statements host. The endpoints are worth testing against a
/// real pipeline: what a 401 looks like is decided by middleware, not by a
/// handler.
/// </summary>
public partial class Program;
