using System.Buffers.Text;
using System.Text;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Api.Options;
using Backlog.Modules.Sync.Api.Security;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Services;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// The pull cursor on its own, away from HTTP. The endpoint tests prove the
/// codec is wired in; these prove what it decides, including the two failures a
/// client can tell apart only because the codec keeps them apart.
/// </summary>
public class SyncCursorCodecTests
{
    private static readonly OwnerId Mine = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly OwnerId Theirs = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));

    private static HmacSyncCursorCodec Codec(string? signingKey = null) =>
        new(SigningKeyRing.Fixed(new SyncTokenOptions
        {
            SigningKey = signingKey ?? SyncServiceFactory.SigningKey,
        }.DecodeSigningKey()));

    /// <summary>The issue time in the payload is read from the injected clock (app-defaults
    /// ADR 0005), so a minted cursor carries a moment a test can name.</summary>
    [Fact]
    public void A_cursor_carries_the_moment_the_injected_clock_minted_it_at()
    {
        var minted = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var codec = new HmacSyncCursorCodec(
            SigningKeyRing.Fixed(new SyncTokenOptions { SigningKey = SyncServiceFactory.SigningKey }.DecodeSigningKey()),
            new FakeTimeProvider(minted));

        var payload = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(codec.Mint(Mine, "c").Split('.')[1]));

        Assert.Contains($"\"i\":{minted.ToUnixTimeSeconds()}", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_minted_cursor_comes_back_as_it_went_in()
    {
        var codec = Codec();

        var verified = Assert.IsType<Ok<SyncCursor>>(codec.Verify(codec.Mint(Mine, "continuation-from-the-store"), Mine).Value).Value;

        Assert.Equal(Mine, verified.Owner);
        Assert.Equal("continuation-from-the-store", verified.Continuation);
    }

    /// <summary>A continuation is opaque and the store is free to put anything
    /// in it, including the JSON Cosmos actually returns. Base64url in the
    /// middle segment is what keeps that safe to put in a query string.</summary>
    [Fact]
    public void A_continuation_full_of_punctuation_survives_the_round_trip()
    {
        var codec = Codec();
        const string awkward = """{"V":2,"Rid":"abc==","Continuation":[{"token":"\"42\"","range":{"min":"","max":"FF"}}]}""";

        var verified = Assert.IsType<Ok<SyncCursor>>(codec.Verify(codec.Mint(Mine, awkward), Mine).Value).Value;

        Assert.Equal(awkward, verified.Continuation);
    }

    [Fact]
    public void A_cursor_that_is_not_ours_at_all_is_malformed()
    {
        var codec = Codec();

        foreach (var nonsense in new[] { string.Empty, "  ", "not-a-cursor", "v2.aaa.bbb", "v1.aaa", "v1.!!!.!!!" })
        {
            var verified = codec.Verify(nonsense, Mine);

            Assert.True(verified is Failure, nonsense);
            Assert.Equal(SyncErrorCodes.SyncCursorMalformed, Assert.IsType<Failure>(verified.Value).Error.Code);
            Assert.Equal(ErrorType.Validation, Assert.IsType<Failure>(verified.Value).Error.Type);
        }
    }

    /// <summary>The one a client could plausibly produce by accident and an
    /// attacker on purpose: a real cursor with a byte changed.</summary>
    [Fact]
    public void A_tampered_signature_is_malformed()
    {
        var codec = Codec();
        var minted = codec.Mint(Mine, "continuation");

        var verified = Assert.IsType<Failure>(codec.Verify(Tamper(minted), Mine).Value).Error;

        AssertSignatureRefused(verified);
    }

    /// <summary>A payload edited to name another owner does not verify either,
    /// because the signature covers the payload. This is the case that would
    /// otherwise let a caller promote itself into somebody else's feed without
    /// ever needing a cursor of theirs.</summary>
    [Fact]
    public void A_payload_rewritten_to_another_owner_is_malformed()
    {
        var codec = Codec();
        var parts = codec.Mint(Mine, "continuation").Split('.');
        var payload = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(parts[1]))
            .Replace(Mine.ToString(), Theirs.ToString(), StringComparison.Ordinal);

        var forged = $"{parts[0]}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payload))}.{parts[2]}";

        var verified = Assert.IsType<Failure>(codec.Verify(forged, Theirs).Value).Error;

        AssertSignatureRefused(verified);
    }

    /// <summary>
    /// The case .devbook/arc42/adr/0005 §Consequences names: a cursor this service
    /// really did mint, replayed verbatim by a different owner. It verifies, and
    /// it is still refused — with its own code, because "somebody presented a
    /// valid cursor for another person's feed" is a different event from
    /// "somebody sent junk" and only one of them is worth waking up for.
    /// </summary>
    [Fact]
    public void A_cursor_minted_for_another_owner_is_refused_by_its_own_code()
    {
        var codec = Codec();

        var verified = Assert.IsType<Failure>(codec.Verify(codec.Mint(Theirs, "continuation"), Mine).Value).Error;

        // Coded by the rule; the edge publishes it as sync.cursor_not_yours.
        Assert.Equal(HmacSyncCursorCodec.CursorCarriesItsOwner.Id, verified.Code);
        Assert.Equal(ErrorType.Validation, verified.Type);
    }

    /// <summary>Two services with different keys mint cursors the other will not
    /// take. The cursor key is derived from the token signing key, so this also
    /// pins that the derivation actually uses it.</summary>
    [Fact]
    public void A_cursor_minted_under_another_key_does_not_verify()
    {
        var minted = Codec(SyncServiceFactory.OtherSigningKey).Mint(Mine, "continuation");

        var verified = Assert.IsType<Failure>(Codec().Verify(minted, Mine).Value).Error;

        AssertSignatureRefused(verified);
    }

    /// <summary>A signature that is not ours is refused by the constant-time comparison's rule,
    /// in the malformed refusal's words and type; the pull endpoints publish it as
    /// <c>sync.cursor_malformed</c>.</summary>
    private static void AssertSignatureRefused(Error refused)
    {
        Assert.Equal(Sha256CredentialHasher.SecretComparedInConstantTime.Id, refused.Code);
        Assert.Equal("That is not a cursor this service issued. Pull again without one to start from the beginning.", refused.Message);
        Assert.Equal(ErrorType.Validation, refused.Type);
    }

    private static string Tamper(string cursor)
    {
        var parts = cursor.Split('.');
        var signature = Base64Url.DecodeFromChars(parts[2]);
        signature[0] ^= 0xFF;

        return $"{parts[0]}.{parts[1]}.{Base64Url.EncodeToString(signature)}";
    }
}
