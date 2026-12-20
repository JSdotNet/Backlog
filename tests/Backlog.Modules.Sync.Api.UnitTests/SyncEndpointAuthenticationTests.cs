using System.Net;
using System.Net.Http.Json;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// What the sync service does with a caller it cannot place. The fallback
/// policy denies anything that has not opened itself, so these are about the
/// three ways a bearer token fails: absent, signed by somebody else, and out
/// of date.
/// </summary>
public class SyncEndpointAuthenticationTests : IDisposable
{
    private readonly SyncServiceFactory _service = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>
    /// Every GET behind the paired-device policy. It is a table rather than one
    /// route because each of these cases is about the bearer handler, not about
    /// the endpoint underneath it — and a route added to the group without being
    /// added here would be a route nobody ever proved was closed.
    /// </summary>
    public static TheoryData<string> BearerProtectedReads =>
    [
        SyncRoutes.Absolute(SyncRoutes.Inbox),
        SyncRoutes.Absolute(SyncRoutes.Tasks),
        SyncRoutes.Absolute(SyncRoutes.Sessions),
    ];

    public void Dispose()
    {
        _service.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [MemberData(nameof(BearerProtectedReads))]
    public async Task A_caller_with_no_token_is_turned_away(string route)
    {
        var response = await _service.CreateClient().GetAsync(route, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation);
        Assert.Equal(401, problem?.Status);
        Assert.False(string.IsNullOrWhiteSpace(problem?.TraceId));
    }

    [Theory]
    [MemberData(nameof(BearerProtectedReads))]
    public async Task A_token_signed_by_somebody_else_is_refused(string route)
    {
        var client = _service.CreateClient().Bearing(TestTokens.SignedWith(SyncServiceFactory.OtherSigningKey));

        var response = await client.GetAsync(route, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [MemberData(nameof(BearerProtectedReads))]
    public async Task An_expired_token_is_refused(string route)
    {
        var expired = TestTokens.SignedWith(SyncServiceFactory.SigningKey, TimeSpan.FromMinutes(-5));
        var client = _service.CreateClient().Bearing(expired);

        var response = await client.GetAsync(route, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// A token another service minted, correct in every other respect. Issuer
    /// validation is what stops a token that is perfectly valid somewhere else
    /// from being valid here, and it is only worth having if it is checked.
    /// </summary>
    [Theory]
    [MemberData(nameof(BearerProtectedReads))]
    public async Task A_token_from_another_issuer_is_refused(string route)
    {
        var foreign = TestTokens.SignedWith(SyncServiceFactory.SigningKey, issuer: "https://someone-else.example/sts");
        var client = _service.CreateClient().Bearing(foreign);

        var response = await client.GetAsync(route, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>
    /// A token this service issued for somewhere else. Without audience
    /// validation, a token minted for one relying party is a token for all of
    /// them.
    /// </summary>
    [Theory]
    [MemberData(nameof(BearerProtectedReads))]
    public async Task A_token_for_another_audience_is_refused(string route)
    {
        var elsewhere = TestTokens.SignedWith(SyncServiceFactory.SigningKey, audience: "somebody-elses-api");
        var client = _service.CreateClient().Bearing(elsewhere);

        var response = await client.GetAsync(route, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>
    /// The right key, the right issuer, the right audience — and the wrong
    /// algorithm. The validator pins HS256, so this is refused on the algorithm
    /// alone. Nothing else in this file would catch a validator that accepted
    /// whatever the token's own header asked for, which is how algorithm
    /// confusion gets in.
    /// </summary>
    [Theory]
    [MemberData(nameof(BearerProtectedReads))]
    public async Task A_token_signed_with_an_algorithm_the_service_does_not_issue_is_refused(string route)
    {
        var hs512 = TestTokens.SignedWith(
            SyncServiceFactory.SigningKey,
            algorithm: Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha512);

        var client = _service.CreateClient().Bearing(hs512);

        var response = await client.GetAsync(route, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Minting_a_pairing_code_needs_a_token_too()
    {
        var response = await _service.CreateClient()
            .PostAsync(SyncRoutes.Absolute(SyncRoutes.PairingCodes), content: null, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_service_says_what_it_is_without_a_token()
    {
        var response = await _service.CreateClient().GetAsync("/", Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_wrong_credential_gets_no_token_and_says_why()
    {
        var client = _service.CreateClient();
        var device = await client.RegisterDevice("Study desktop");

        var response = await client.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.DeviceToken),
            new DeviceTokenRequest(device.DeviceId, "not-the-credential"),
            Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var problem = await response.Content.ReadFromJsonAsync<ProblemBody>(Cancellation);
        Assert.EndsWith(SyncErrorCodes.DeviceCredentialInvalid, problem?.Type);
        Assert.Equal(SyncErrorCodes.DeviceCredentialInvalid, problem?.Code);
    }

    [Fact]
    public void Anywhere_but_development_a_missing_signing_key_stops_the_start()
    {
        using var misconfigured = new SyncServiceFactory
        {
            // Explicitly not Development: it is the deployed shape this case is
            // about, and the factory's own default is the local one.
            Environment = "Production",
            ConfiguredSigningKey = null,

            // And a Cosmos endpoint and an attachment container, because a
            // deployed host with either missing refuses to start for that reason
            // first and this case is about the key.
            Configuration = ("Sync:Cosmos:AccountEndpoint", "https://localhost:8081/"),
            MoreConfiguration =
            [
                ("ConnectionStrings:attachments", "Endpoint=https://localhost:10000/devstoreaccount1;ContainerName=attachments"),
                .. SyncServiceFactory.ConfiguredOwner,
                .. SyncServiceFactory.ConfiguredConnector,
            ],
        };

        // Inherited ADR 0002: bind, validate, fail fast. A service that started
        // anyway would sign tokens with nothing and only say so on the first
        // sync.
        Assert.ThrowsAny<Microsoft.Extensions.Options.OptionsValidationException>(
            () => misconfigured.CreateClient());
    }

    /// <summary>Local ADR 0093 §16: a deployed service takes its key from the
    /// vault, so a key in configuration alone is not enough outside
    /// Development.</summary>
    [Fact]
    public void Anywhere_but_development_a_configured_key_without_a_vault_stops_the_start()
    {
        using var misconfigured = new SyncServiceFactory
        {
            Environment = "Production",
            Configuration = ("Sync:Cosmos:AccountEndpoint", "https://localhost:8081/"),
            MoreConfiguration =
            [
                ("ConnectionStrings:attachments", "Endpoint=https://localhost:10000/devstoreaccount1;ContainerName=attachments"),
                .. SyncServiceFactory.ConfiguredOwner,
                .. SyncServiceFactory.ConfiguredConnector,
            ],
        };

        var failure = Assert.ThrowsAny<Microsoft.Extensions.Options.OptionsValidationException>(
            () => misconfigured.CreateClient());
        Assert.Contains("KeyVaultUri", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_development_run_starts_without_a_configured_signing_key()
    {
        using var development = new SyncServiceFactory { Environment = "Development", ConfiguredSigningKey = null };

        var client = development.CreateClient();
        var device = await client.RegisterDevice("Study desktop");
        client.Bearing(await client.DeviceToken(device));

        // The generated key is real enough to sign a token this same process
        // then validates; what it is not is stable across a restart.
        var response = await client.GetAsync(SyncRoutes.Absolute(SyncRoutes.Inbox), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
