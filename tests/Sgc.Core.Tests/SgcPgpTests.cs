// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace Sgc.Core.Tests;

/// <summary>
/// tools\SgcPgp.cs, the OpenPGP check the apps' Tor download tools share: how it treats revocations and expiry (the rules in its header).
/// Every key and signature is made up here with tests\PgpTestSigner.cs; nothing is downloaded and no other program is run.
/// </summary>
public sealed class SgcPgpTests
{
    private const string Uid = "Test signing key";
    private static readonly long Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private static readonly uint T0 = (uint)(Now - (400 * 86400));
    private static readonly byte[] File = Encoding.UTF8.GetBytes("a release file");

    // a primary (certifies), its signing subkey and a stranger: RSA key making is slow, so once for the class
    private static readonly Lazy<(PgpTestKey Primary, PgpTestKey Sub, PgpTestKey Stranger)> Keys = new(() =>
        (PgpTestSigner.NewKey(2048, T0), PgpTestSigner.NewKey(2048, T0 + 10), PgpTestSigner.NewKey(2048, T0)));

    private static PgpTestKey P => Keys.Value.Primary;

    private static PgpTestKey S => Keys.Value.Sub;

    private static PgpTestKey X => Keys.Value.Stranger;

    private static string Pin => Convert.ToHexString(P.Fpr);

    private static byte[] Cat(params byte[][] parts) => [.. parts.SelectMany(p => p)];

    private static uint Day(int days) => T0 + (uint)(days * 86400);

    /// <summary>A signature packet by <paramref name="by"/> over <paramref name="data"/> (already in OpenPGP's hashing form).</summary>
    private static byte[] Sig(PgpTestKey by, int type, byte[] data, uint when, int hash = 10, byte[]? extra = null, bool issuer = true) =>
        PgpTestSigner.Packet(2, PgpTestSigner.SigBody(by, type, hash, Cat(PgpTestSigner.Time(when), extra ?? [], issuer ? PgpTestSigner.IssuerFpr(by) : []), null, data));

    /// <summary>Who may revoke the key besides itself (RFC 9580 5.2.3, Revocation Key): class 0x80, the algorithm, the fingerprint.</summary>
    private static byte[] NamesRevoker(PgpTestKey k) => PgpTestSigner.Sub(12, Cat([0x80, 1], k.Fpr), false);

    private static byte[] KeyRevocation(PgpTestKey by, int hash = 10, bool issuer = true) => Sig(by, 0x20, PgpTestSigner.KeyData(P), Day(300), hash, issuer: issuer);

    private static byte[] SubRevocation(PgpTestKey by, int hash = 10) => Sig(by, 0x28, PgpTestSigner.BindData(P, S), Day(300), hash);

    private static byte[] UidRevocation(PgpTestKey by, string uid = Uid) => Sig(by, 0x30, PgpTestSigner.UidData(P, uid), Day(300));

    /// <summary>The key block: primary, user ID and its certification, signing subkey and its binding, with packets added after each part.</summary>
    private static string KeyBlock(byte[]? afterPrimary = null, byte[]? afterUid = null, byte[]? afterSub = null, byte[]? certExtra = null,
        uint? keyExpires = null, uint? subExpires = null)
    {
        byte[] bind = PgpTestSigner.BindData(P, S);
        byte[] back = PgpTestSigner.SigBody(S, 0x19, 10, Cat(PgpTestSigner.Time(Day(0) + 20), PgpTestSigner.IssuerFpr(S)), null, bind);
        byte[] certSubs = Cat(PgpTestSigner.Flags(1), keyExpires is uint k ? PgpTestSigner.Expire(9, k) : [], certExtra ?? []);
        byte[] bindSubs = Cat(PgpTestSigner.Flags(2), subExpires is uint s ? PgpTestSigner.Expire(9, s) : []);
        byte[] packets = Cat(
            PgpTestSigner.Packet(6, P.Body),
            afterPrimary ?? [],
            PgpTestSigner.Packet(13, Encoding.UTF8.GetBytes(Uid)),
            Sig(P, 0x13, PgpTestSigner.UidData(P, Uid), Day(0) + 1, extra: certSubs),
            afterUid ?? [],
            PgpTestSigner.Packet(14, S.Body),
            PgpTestSigner.Packet(2, PgpTestSigner.SigBody(P, 0x18, 10, Cat(PgpTestSigner.Time(Day(0) + 20), bindSubs, PgpTestSigner.IssuerFpr(P)), PgpTestSigner.Sub(32, back, false), bind)),
            afterSub ?? []);
        return PgpTestSigner.Armor("PUBLIC KEY BLOCK", packets);
    }

    /// <summary>The subkey's signature over the file, made on the given day after the keys were made.</summary>
    private static string Signed(int day) =>
        PgpTestSigner.Armor("SIGNATURE", Sig(S, 0, File, Day(day)));

    private static string Verify(string keyBlock, int signedOnDay = 390) => SgcPgp.VerifyDetached(keyBlock, Pin, Signed(signedOnDay), File, Now);

    /// <summary>A signature packet whose body is cut short, so it cannot be read.</summary>
    private static byte[] Truncated(byte[] packet) => PgpTestSigner.Packet(2, Body(packet)[..^40]);

    /// <summary>The body of a packet PgpTestSigner.Packet wrote (a new-format header of one, two or five length bytes).</summary>
    private static byte[] Body(byte[] packet) => packet[(packet[1] < 192 ? 2 : packet[1] < 224 ? 3 : 6)..];

    /// <summary>A signature packet with its version byte changed to one this checker does not read.</summary>
    private static byte[] Version(byte[] packet, byte version)
    {
        byte[] body = Body(packet);
        body[0] = version;
        return PgpTestSigner.Packet(2, body);
    }

    [Fact]
    public void AGoodKeyAndSignatureAreAccepted()
    {
        Assert.Equal("", Verify(KeyBlock()));
    }

    [Fact]
    public void ARevocationTheKeyMadeIsRefused()
    {
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: KeyRevocation(P))), StringComparison.Ordinal);
        Assert.Contains("revoked", Verify(KeyBlock(afterSub: SubRevocation(P))), StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyRevocationThatCannotBeReadIsRefused()
    {
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: Truncated(KeyRevocation(P)))), StringComparison.Ordinal);
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: Version(KeyRevocation(P), 5))), StringComparison.Ordinal);
        Assert.Contains("revoked", Verify(KeyBlock(afterSub: Truncated(SubRevocation(P)))), StringComparison.Ordinal);
    }

    [Fact]
    public void AVersion3KeyRevocationIsRefused()
    {
        // RFC 9580 5.2.2: version 3, the hashed length 5, then the type, the time, the issuer's key ID, the algorithms, two hash bytes, the number
        byte[] body = Cat([3, 5, 0x20], [0, 0, 0, 1], P.Fpr[12..], [1, 10, 0, 0], [0, 8, 1]);
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: PgpTestSigner.Packet(2, body))), StringComparison.Ordinal);
    }

    [Fact]
    public void ARevocationWhoseSignatureCannotBeCheckedIsRefused()
    {
        // SHA-1, which this checker does not accept
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: KeyRevocation(P, hash: 2))), StringComparison.Ordinal);
        Assert.Contains("revoked", Verify(KeyBlock(afterSub: SubRevocation(P, hash: 2))), StringComparison.Ordinal);
        // one whose signature does not match
        byte[] broken = KeyRevocation(P);
        broken[^1] ^= 0x55;
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: broken)), StringComparison.Ordinal);
        // one that does not say who made it
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: KeyRevocation(P, issuer: false))), StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherKeysRevocationCountsOnlyWhenTheKeyNamesThatKeyAsARevoker()
    {
        // RFC 9580 5.2.1, Key and Subkey Revocation Signature: only the key itself, or a revoker it names
        Assert.Equal("", Verify(KeyBlock(afterPrimary: KeyRevocation(X))));
        Assert.Equal("", Verify(KeyBlock(afterSub: SubRevocation(X))));
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: KeyRevocation(X), certExtra: NamesRevoker(X))), StringComparison.Ordinal);
        Assert.Contains("revoked", Verify(KeyBlock(afterSub: SubRevocation(X), certExtra: NamesRevoker(X))), StringComparison.Ordinal);
    }

    [Fact]
    public void AUserIdTheKeyRevokedNoLongerCertifiesIt()
    {
        Assert.Contains("user ID has been revoked", Verify(KeyBlock(afterUid: UidRevocation(P))), StringComparison.Ordinal);
        // another key withdrawing its own certification, as several have on the real key, changes nothing
        Assert.Equal("", Verify(KeyBlock(afterUid: UidRevocation(X))));
    }

    [Fact]
    public void ASignatureThatCannotBeReadAndIsNotARevocationIsIgnored()
    {
        // RFC 9580 5.2.5: ignored, without rejecting the others
        Assert.Equal("", Verify(KeyBlock(afterUid: Version(Sig(X, 0x10, PgpTestSigner.UidData(P, Uid), Day(5)), 5))));
        Assert.Equal("", Verify(KeyBlock(afterUid: Truncated(UidRevocation(X)))));
    }

    [Fact]
    public void ExpiryIsJudgedWhenTheFileWasSigned()
    {
        // the key lives 200 days: a file signed on day 100 stays good after it expires, one signed on day 300 does not
        Assert.Equal("", Verify(KeyBlock(keyExpires: 200 * 86400), signedOnDay: 100));
        Assert.Contains("not valid when this was signed", Verify(KeyBlock(keyExpires: 200 * 86400), signedOnDay: 300), StringComparison.Ordinal);
        Assert.Equal("", Verify(KeyBlock(subExpires: 200 * 86400), signedOnDay: 100));
        Assert.Contains("not valid when this was signed", Verify(KeyBlock(subExpires: 200 * 86400), signedOnDay: 300), StringComparison.Ordinal);
    }

    [Fact]
    public void ARevokedKeyIsRefusedWhenItSignedBeforeTheRevocation()
    {
        // the revocations are dated day 300; the file was signed on day 100
        Assert.Contains("revoked", Verify(KeyBlock(afterPrimary: KeyRevocation(P)), signedOnDay: 100), StringComparison.Ordinal);
        Assert.Contains("revoked", Verify(KeyBlock(afterSub: SubRevocation(P)), signedOnDay: 100), StringComparison.Ordinal);
    }
}
