using System.Security.Cryptography;
using Azure.Core;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Api.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Backlog.Modules.Sync.Api.Security;

/// <summary>
/// The service's one security layer (inherited ADR 0008): options, token
/// validation, and the authorization policy, registered together rather than
/// inline beside the endpoints that rely on them.
/// </summary>
public static class SyncAuthenticationExtensions
{
    private const string SigningKeyPath = $"{SyncTokenOptions.SectionName}:SigningKey";
    private const string KeyVaultUriPath = $"{SyncTokenOptions.SectionName}:KeyVaultUri";

    /// <summary>
    /// Binds <see cref="SyncTokenOptions"/>, wires JWT bearer validation
    /// against it, and registers the fallback-deny authorization policy.
    /// </summary>
    /// <returns>
    /// True when no signing key was configured and a throwaway one was
    /// generated for a development run. The caller logs that after
    /// <c>Build()</c>, because there is no logger yet at this point and a
    /// warning nobody sees is not a warning.
    /// </returns>
    public static bool AddSyncAuthentication(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var generatedDevelopmentKey = EnsureDevelopmentSigningKey(builder);

        var tokenOptions = builder.Services
            .AddOptions<SyncTokenOptions>()
            .BindConfiguration(SyncTokenOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(
                options => options.UsesKeyVault || options.HasUsableSigningKey(),
                $"{SigningKeyPath} must be base64 for at least {SyncTokenOptions.MinimumKeyBytes} bytes.");

        // Local ADR 0093 §16: a deployed service reads its signing key from the
        // vault, and only a Development run may take it from configuration.
        if (!builder.Environment.IsDevelopment())
        {
            tokenOptions.Validate(
                options => options.UsesKeyVault,
                $"{KeyVaultUriPath} must name the vault the signing key is read from; only a Development run reads {SigningKeyPath}.");
        }

        tokenOptions.ValidateOnStart();

        AddSigningKeys(builder);

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured from the bound options rather than from configuration
        // directly, so the generated development key above reaches the
        // validator by the same route the issuer reads it.
        builder.Services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<SyncTokenOptions>, SigningKeyRing>(ConfigureJwtBearer);

        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(PairedDevicePolicy())
            .AddPolicy(SyncPolicies.PairedDevice, PairedDevicePolicy());

        return generatedDevelopmentKey;
    }

    /// <summary>
    /// A caller has to be authenticated and its token has to name an owner.
    /// The owner claim is part of the policy rather than a check inside an
    /// endpoint, so an endpoint cannot be added that forgets it.
    /// </summary>
    private static AuthorizationPolicy PairedDevicePolicy() =>
        new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(SyncClaims.OwnerId)
            .Build();

    /// <summary>
    /// Where the signing key comes from, and the ring and refresher that hold
    /// it. With a vault named, the managed identity reads it — the user-assigned
    /// one <c>AZURE_CLIENT_ID</c> names, as every other Azure client in this
    /// service — and the vault also supplies the named secrets of
    /// <see cref="KeyVaultSecretsConfigurationSource"/>. Without one,
    /// configuration does, which the options allow in Development only.
    /// </summary>
    private static void AddSigningKeys(IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<SigningKeyRing>();
        builder.Services.AddHostedService<SigningKeyRefresher>();

        var vaultUri = builder.Configuration[KeyVaultUriPath];
        if (string.IsNullOrWhiteSpace(vaultUri))
        {
            builder.Services.AddSingleton<ISigningKeySource, ConfigurationSigningKeySource>();
            return;
        }

        var clientId = builder.Configuration["AZURE_CLIENT_ID"];
        TokenCredential credential = string.IsNullOrWhiteSpace(clientId)
            ? new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned)
            : new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId));

        var client = new SecretClient(new Uri(vaultUri), credential);

        builder.Configuration.Add(new KeyVaultSecretsConfigurationSource(client));
        builder.Services.AddSingleton(client);
        builder.Services.AddSingleton<ISigningKeySource, KeyVaultSigningKeySource>();
    }

    private static void ConfigureJwtBearer(JwtBearerOptions jwt, IOptions<SyncTokenOptions> sync, SigningKeyRing keys)
    {
        var settings = sync.Value;

        // The claims are read back under the names they were written with.
        // The default mapping rewrites `sub` to the long WS-Federation URI,
        // which would leave SyncClaims naming something the principal does not
        // carry.
        jwt.MapInboundClaims = false;

        jwt.TokenValidationParameters = new TokenValidationParameters
        {
            // Every one of these, on purpose: inherited ADR 0008 says partial
            // validation is not an option just because the issuer is our own.
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.Audience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidateIssuerSigningKey = true,

            // Asked per token rather than fixed at startup, so a rotation the
            // ring picked up is honoured at once, and the previous key is
            // accepted for exactly as long as the ring says.
            IssuerSigningKeyResolver = (_, _, _, _) =>
                keys.Accepted().Select(key => new SymmetricSecurityKey(key)),

            // Half a minute covers a clock that drifted; anything longer starts
            // to extend the lifetime the token asked for.
            ClockSkew = TimeSpan.FromSeconds(30),

            // Pinned, so a token naming `alg: none` or a weaker HMAC is not
            // something the validator will even consider.
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],

            NameClaimType = SyncClaims.DeviceId,
        };

        // Inherited ADR 0008 asks that authorization failures be audited. What
        // is logged is that a call failed and why the library said so, never
        // the token or any part of it.
        jwt.Events = new JwtBearerEvents
        {
            OnAuthenticationFailed = context =>
            {
                // UseAuthentication runs this default scheme on every request, /mcp
                // included, where a connector token always fails it. That endpoint's
                // own scheme audits its refusals; a device-scheme warning there would
                // be one false alarm per legitimate connector call.
                if (context.Request.Path.StartsWithSegments(SyncRoutes.RemoteMcp))
                {
                    return Task.CompletedTask;
                }

                DeviceTokenRejected(
                    Logger(context.HttpContext),
                    context.Request.Method,
                    context.Request.Path,
                    context.Exception.GetType().Name,
                    null);

                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                UnauthenticatedCallChallenged(
                    Logger(context.HttpContext),
                    context.Request.Method,
                    context.Request.Path,
                    context.Error ?? "no bearer token",
                    null);

                return Task.CompletedTask;
            },
        };
    }

    private static ILogger Logger(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SyncAuthenticationExtensions).FullName!);

    /// <summary>
    /// Lets a development run start without anybody having configured a secret,
    /// by minting one that lives as long as the process. Only in Development:
    /// anywhere else a missing key has to stop the start, because a generated
    /// key would mean every restart silently signs every device out.
    /// </summary>
    private static bool EnsureDevelopmentSigningKey(IHostApplicationBuilder builder)
    {
        if (!builder.Environment.IsDevelopment()
            || !string.IsNullOrWhiteSpace(builder.Configuration[SigningKeyPath])
            || !string.IsNullOrWhiteSpace(builder.Configuration[KeyVaultUriPath]))
        {
            return false;
        }

        builder.Configuration[SigningKeyPath] =
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(SyncTokenOptions.MinimumKeyBytes));

        return true;
    }

    /// <summary>The warning that goes with a generated key, said once at
    /// startup where somebody reading the log will meet it.</summary>
    public static void WarnAboutEphemeralSigningKey(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        EphemeralSigningKey(app.Logger, SigningKeyPath, null);
    }

    // LoggerMessage.Define rather than [LoggerMessage], for the reason GitHubOwnerSignIn
    // gives: this project sees two copies of the logging source generator.
    private static readonly Action<ILogger, string, PathString, string, Exception?> DeviceTokenRejected = LoggerMessage.Define<string, PathString, string>(
        LogLevel.Warning, new EventId(1, nameof(DeviceTokenRejected)), "Device token rejected on {Method} {Path}: {Reason}.");

    private static readonly Action<ILogger, string, PathString, string, Exception?> UnauthenticatedCallChallenged = LoggerMessage.Define<string, PathString, string>(
        LogLevel.Warning, new EventId(2, nameof(UnauthenticatedCallChallenged)), "Unauthenticated call to {Method} {Path} challenged: {Error}.");

    private static readonly Action<ILogger, string, Exception?> EphemeralSigningKey = LoggerMessage.Define<string>(
        LogLevel.Warning,
        new EventId(3, nameof(EphemeralSigningKey)),
        "No {Key} configured; generated an ephemeral development key. "
        + "Every device token is invalidated when this service restarts.");
}
