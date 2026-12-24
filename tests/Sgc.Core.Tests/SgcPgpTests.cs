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

    // the exact refusals, so a revocation counted against the wrong part of the key cannot pass as another
    private const string KeyRevoked = "the Tor Browser Developers key has been revoked";
    private const string SubRevoked = "the signing subkey has been revoked";
    private const string UidRevoked = "the key's user ID has been revoked";

    // a primary (certifies), two signing subkeys and a stranger: RSA key making is slow, so once for the class
    private static readonly Lazy<(PgpTestKey Primary, PgpTestKey Sub, PgpTestKey Stranger, PgpTestKey Sub2)> Keys = new(() =>
        (PgpTestSigner.NewKey(2048, T0), PgpTestSigner.NewKey(2048, T0 + 10), PgpTestSigner.NewKey(2048, T0),
            PgpTestSigner.NewKey(2048, T0 + 10)));

    private static PgpTestKey P => Keys.Value.Primary;

    private static PgpTestKey S => Keys.Value.Sub;

    private static PgpTestKey X => Keys.Value.Stranger;

    private static PgpTestKey S2 => Keys.Value.Sub2;

    private static string Pin => Convert.ToHexString(P.Fpr);

    private static byte[] Cat(params byte[][] parts) => [.. parts.SelectMany(p => p)];

    private static uint Day(int days) => T0 + (uint)(days * 86400);

    /// <summary>A signature packet by <paramref name="by"/> over <paramref name="data"/> (already in OpenPGP's hashing form).</summary>
    private static byte[] Sig(PgpTestKey by, int type, byte[] data, uint when, int hash = 10, byte[]? extra = null, bool issuer = true) =>
        PgpTestSigner.Packet(2,
            PgpTestSigner.SigBody(by, type, hash,
                Cat(PgpTestSigner.Time(when), extra ?? [], issuer ? PgpTestSigner.IssuerFpr(by) : []), null, data));

    /// <summary>Who may revoke the key besides itself (RFC 9580 5.2.3, Revocation Key):
    /// class 0x80, the algorithm, the fingerprint.</summary>
    private static byte[] NamesRevoker(PgpTestKey k) => PgpTestSigner.Sub(12, Cat([0x80, 1], k.Fpr), false);

    private static byte[] KeyRevocation(PgpTestKey by, int hash = 10,
        bool issuer = true) => Sig(by, 0x20, PgpTestSigner.KeyData(P), Day(300), hash, issuer: issuer);

    private static byte[] SubRevocation(PgpTestKey by, int hash = 10,
        PgpTestKey? sub = null) => Sig(by, 0x28, PgpTestSigner.BindData(P, sub ?? S), Day(300), hash);

    private static byte[] UidRevocation(PgpTestKey by, string uid = Uid) => Sig(by, 0x30, PgpTestSigner.UidData(P, uid), Day(300));

    /// <summary>
    /// The key block: primary, user ID and its certification, signing subkey and its binding, with packets added after each part;
    /// with <paramref name="secondSub"/>, a second signing subkey and its binding last, then <paramref name="afterSub2"/>.
    /// </summary>
    private static string KeyBlock(byte[]? afterPrimary = null, byte[]? afterUid = null, byte[]? afterSub = null, byte[]? certExtra = null,
        uint? keyExpires = null, uint? subExpires = null, bool secondSub = false, byte[]? afterSub2 = null)
    {
        byte[] certSubs = Cat(PgpTestSigner.Flags(1), keyExpires is uint k ? PgpTestSigner.Expire(9, k) : [], certExtra ?? []);
        byte[] packets = Cat(
            PgpTestSigner.Packet(6, P.Body),
            afterPrimary ?? [],
            PgpTestSigner.Packet(13, Encoding.UTF8.GetBytes(Uid)),
            Sig(P, 0x13, PgpTestSigner.UidData(P, Uid), Day(0) + 1, extra: certSubs),
            afterUid ?? [],
            Subkey(S, subExpires),
            afterSub ?? [],
            secondSub ? Subkey(S2, null) : [],
            afterSub2 ?? []);
        return PgpTestSigner.Armor("PUBLIC KEY BLOCK", packets);
    }

    /// <summary>A signing subkey's packet and its binding, with the subkey's back-signature inside.</summary>
    private static byte[] Subkey(PgpTestKey sub, uint? expires)
    {
        byte[] bind = PgpTestSigner.BindData(P, sub);
        byte[] back = PgpTestSigner.SigBody(sub, 0x19, 10, Cat(PgpTestSigner.Time(Day(0) + 20), PgpTestSigner.IssuerFpr(sub)), null, bind);
        byte[] bindSubs = Cat(PgpTestSigner.Flags(2), expires is uint s ? PgpTestSigner.Expire(9, s) : []);
        return Cat(
            PgpTestSigner.Packet(14, sub.Body),
            PgpTestSigner.Packet(2,
                PgpTestSigner.SigBody(P, 0x18, 10, Cat(PgpTestSigner.Time(Day(0) + 20), bindSubs, PgpTestSigner.IssuerFpr(P)),
                    PgpTestSigner.Sub(32, back, false), bind)));
    }

    /// <summary>A subkey's signature over the file, made on the given day after the keys were made.</summary>
    private static string Signed(int day, PgpTestKey? by = null) =>
        PgpTestSigner.Armor("SIGNATURE", Sig(by ?? S, 0, File, Day(day)));

    private static string Verify(string keyBlock, int signedOnDay = 390, PgpTestKey? by = null) =>
        SgcPgp.VerifyDetached(keyBlock, Pin, Signed(signedOnDay, by), File, Now);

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
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: KeyRevocation(P))));
        Assert.Equal(SubRevoked, Verify(KeyBlock(afterSub: SubRevocation(P))));
    }

    [Fact]
    public void AKeyRevocationThatCannotBeReadIsRefused()
    {
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: Truncated(KeyRevocation(P)))));
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: Version(KeyRevocation(P), 5))));
        Assert.Equal(SubRevoked, Verify(KeyBlock(afterSub: Truncated(SubRevocation(P)))));
    }

    [Fact]
    public void AVersion3KeyRevocationIsRefused()
    {
        // RFC 9580 5.2.2: version 3, the hashed length 5, then the type, the time,
        // the issuer's key ID, the algorithms, two hash bytes, the number
        byte[] body = Cat([3, 5, 0x20], [0, 0, 0, 1], P.Fpr[12..], [1, 10, 0, 0], [0, 8, 1]);
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: PgpTestSigner.Packet(2, body))));
    }

    [Fact]
    public void ARevocationWhoseSignatureCannotBeCheckedIsRefused()
    {
        // SHA-1, which this checker does not accept
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: KeyRevocation(P, hash: 2))));
        Assert.Equal(SubRevoked, Verify(KeyBlock(afterSub: SubRevocation(P, hash: 2))));
        // one whose signature does not match
        byte[] broken = KeyRevocation(P);
        broken[^1] ^= 0x55;
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: broken)));
        // one that does not say who made it
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: KeyRevocation(P, issuer: false))));
    }

    [Fact]
    public void AnotherKeysRevocationCountsOnlyWhenTheKeyNamesThatKeyAsARevoker()
    {
        // RFC 9580 5.2.1, Key and Subkey Revocation Signature: only the key itself, or a revoker it names
        Assert.Equal("", Verify(KeyBlock(afterPrimary: KeyRevocation(X))));
        Assert.Equal("", Verify(KeyBlock(afterSub: SubRevocation(X))));
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: KeyRevocation(X), certExtra: NamesRevoker(X))));
        Assert.Equal(SubRevoked, Verify(KeyBlock(afterSub: SubRevocation(X), certExtra: NamesRevoker(X))));
    }

    [Fact]
    public void AUserIdTheKeyRevokedNoLongerCertifiesIt()
    {
        Assert.Equal(UidRevoked, Verify(KeyBlock(afterUid: UidRevocation(P))));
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
        Assert.Contains("not valid when this was signed",
            Verify(KeyBlock(keyExpires: 200 * 86400), signedOnDay: 300), StringComparison.Ordinal);
        Assert.Equal("", Verify(KeyBlock(subExpires: 200 * 86400), signedOnDay: 100));
        Assert.Contains("not valid when this was signed",
            Verify(KeyBlock(subExpires: 200 * 86400), signedOnDay: 300), StringComparison.Ordinal);
    }

    [Fact]
    public void ARevokedKeyIsRefusedWhenItSignedBeforeTheRevocation()
    {
        // the revocations are dated day 300; the file was signed on day 100
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterPrimary: KeyRevocation(P)), signedOnDay: 100));
        Assert.Equal(SubRevoked, Verify(KeyBlock(afterSub: SubRevocation(P)), signedOnDay: 100));
    }

    [Fact]
    public void ARevokedSubkeyStopsOnlyItsOwnSignatures()
    {
        // the real key has a revoked signing subkey beside current ones: revoking one leaves the other's signatures good
        Assert.Equal("", Verify(KeyBlock(secondSub: true)));
        Assert.Equal("", Verify(KeyBlock(secondSub: true), by: S2));
        Assert.Equal(SubRevoked, Verify(KeyBlock(afterSub: SubRevocation(P), secondSub: true)));
        Assert.Equal("", Verify(KeyBlock(afterSub: SubRevocation(P), secondSub: true), by: S2));
        Assert.Equal("", Verify(KeyBlock(secondSub: true, afterSub2: SubRevocation(P, sub: S2))));
        Assert.Equal(SubRevoked, Verify(KeyBlock(secondSub: true, afterSub2: SubRevocation(P, sub: S2)), by: S2));
    }

    [Fact]
    public void AKeyWhoseUserIdIsRevokedIsStillReadSoTheCurrentCopyDecides()
    {
        // the download tools read a fresh copy with SigningKeyFingerprints and fall back to an older copy only when it throws:
        // a revoked user ID is a verdict on a copy that could be read, so it must not throw there, and VerifyDetached refuses
        string revoked = KeyBlock(afterUid: UidRevocation(P));
        string listed = SgcPgp.SigningKeyFingerprints(revoked, Pin);
        Assert.StartsWith("user ID revoked: ", listed, StringComparison.Ordinal);
        Assert.Contains(Convert.ToHexString(S.Fpr), listed, StringComparison.Ordinal);
        Assert.Equal(UidRevoked, Verify(revoked));
        Assert.DoesNotContain("revoked", SgcPgp.SigningKeyFingerprints(KeyBlock(), Pin), StringComparison.Ordinal);
    }

    /// <summary>A key block as keys.openpgp.org serves a key whose user ID was revoked: no user ID at all.</summary>
    private static string NoUserId(byte[]? afterPrimary = null, byte[]? afterSub = null) =>
        PgpTestSigner.Armor("PUBLIC KEY BLOCK",
            Cat(PgpTestSigner.Packet(6, P.Body), afterPrimary ?? [], Subkey(S, null), afterSub ?? [], Subkey(S2, null)));

    /// <summary>A user ID whose only certification is made with SHA-1, which is not counted.</summary>
    private static byte[] Sha1OnlyUid() =>
        Cat(PgpTestSigner.Packet(13, Encoding.UTF8.GetBytes(Uid)),
            Sig(P, 0x13, PgpTestSigner.UidData(P, Uid), Day(0) + 1, hash: 2, extra: PgpTestSigner.Flags(1)));

    [Fact]
    public void ARevokedKeyWithNoUserIdLeftIsStillReadSoTheCurrentCopyDecides()
    {
        // the download tools fall back to an older copy when SigningKeyFingerprints throws: a copy that revokes the key must not throw
        string revoked = NoUserId(afterPrimary: KeyRevocation(P));
        Assert.Contains(Convert.ToHexString(S.Fpr), SgcPgp.SigningKeyFingerprints(revoked, Pin), StringComparison.Ordinal);
        Assert.Equal(KeyRevoked, Verify(revoked));
        string sha1Revoked = PgpTestSigner.Armor("PUBLIC KEY BLOCK",
            Cat(PgpTestSigner.Packet(6, P.Body), KeyRevocation(P), Sha1OnlyUid(), Subkey(S, null)));
        Assert.Equal(KeyRevoked, Verify(sha1Revoked));
        // a user ID the key revoked whose only certification is not counted: revoked, not unreadable
        string uidGone = PgpTestSigner.Armor("PUBLIC KEY BLOCK",
            Cat(PgpTestSigner.Packet(6, P.Body), Sha1OnlyUid(), UidRevocation(P), Subkey(S, null)));
        Assert.StartsWith("user ID revoked: ", SgcPgp.SigningKeyFingerprints(uidGone, Pin), StringComparison.Ordinal);
        Assert.Equal(UidRevoked, Verify(uidGone));
        // with nothing revoked and no user ID, it still cannot be read, as before
        Assert.Throws<InvalidDataException>(() => SgcPgp.SigningKeyFingerprints(NoUserId(), Pin));
    }

    [Fact]
    public void ACopyWithNoUserIdStillSaysWhichKeysItRevokes()
    {
        // RevocationVerdict needs no certification: it is the question a tool asks of a fresh copy before it falls back to an older one
        string Ask(string keyBlock, PgpTestKey by) => SgcPgp.RevocationVerdict(keyBlock, Pin, Signed(390, by));
        Assert.Equal("", Ask(NoUserId(), S));
        Assert.Equal(KeyRevoked, Ask(NoUserId(afterPrimary: KeyRevocation(P)), S));
        Assert.Equal(SubRevoked, Ask(NoUserId(afterSub: SubRevocation(P)), S));
        Assert.Equal("", Ask(NoUserId(afterSub: SubRevocation(P)), S2));
        Assert.Equal(SubRevoked, Ask(KeyBlock(afterSub: SubRevocation(P)), S));
        Assert.Equal("", Ask(KeyBlock(afterSub: SubRevocation(X)), S));
        Assert.Throws<InvalidDataException>(() => SgcPgp.RevocationVerdict(NoUserId(), Convert.ToHexString(X.Fpr), Signed(390)));
    }

    [Fact]
    public void TheNamedRevokerCanRevokeAUserIdAndNoOtherKeyCan()
    {
        Assert.Equal(UidRevoked, Verify(KeyBlock(afterUid: UidRevocation(X), certExtra: NamesRevoker(X))));
        // other keys withdrawing their own certifications stay routine, even on a key that names a revoker
        Assert.Equal("", Verify(KeyBlock(afterUid: UidRevocation(S2), certExtra: NamesRevoker(X))));
    }

    [Fact]
    public void AnOwnCertificationRevocationBeforeAnyUserIdWithdrawsTheDirectKeySignatures()
    {
        // the certification says the key lives 200 days; a newer direct-key signature says it never expires
        byte[] direct = Sig(P, 0x1F, PgpTestSigner.KeyData(P), Day(1), extra: PgpTestSigner.Expire(9, 0));
        Assert.Equal("", Verify(KeyBlock(afterPrimary: direct, keyExpires: 200 * 86400), signedOnDay: 300));
        byte[] withdrawn = Cat(direct, Sig(P, 0x30, PgpTestSigner.KeyData(P), Day(2)));
        Assert.Contains("not valid when this was signed",
            Verify(KeyBlock(afterPrimary: withdrawn, keyExpires: 200 * 86400), signedOnDay: 300), StringComparison.Ordinal);
    }

    /// <summary>A direct-key signature (0x1F) and a direct-key withdrawal (0x30 over the key alone) by <paramref name="by"/>.</summary>
    private static byte[] Direct(int day, byte[] subs) => Sig(P, 0x1F, PgpTestSigner.KeyData(P), Day(day), extra: subs);

    private static byte[] Withdraw(int day, PgpTestKey? by = null, int hash = 10, bool issuer = true, byte[]? claims = null) =>
        Sig(by ?? P, 0x30, PgpTestSigner.KeyData(P), Day(day), hash, claims, issuer && claims is null);

    [Fact]
    public void OnlyTheKeysOwnCheckedWithdrawalLiftsADirectKeyExpiry()
    {
        // withdrawing a direct-key signature can widen what the key may do, so an added packet must not be able to do it
        byte[] dies = Direct(1, PgpTestSigner.Expire(9, 200 * 86400));
        const string Expired = "not valid when this was signed";
        Assert.Contains(Expired, Verify(KeyBlock(afterPrimary: dies), signedOnDay: 300), StringComparison.Ordinal);
        Assert.Equal("", Verify(KeyBlock(afterPrimary: Cat(dies, Withdraw(2))), signedOnDay: 300));
        Assert.Contains(Expired,
            Verify(KeyBlock(afterPrimary: Cat(dies, Withdraw(2, by: X, claims: PgpTestSigner.IssuerFpr(P)))), signedOnDay: 300),
            StringComparison.Ordinal);
        Assert.Contains(Expired,
            Verify(KeyBlock(afterPrimary: Cat(dies, Withdraw(2, by: X, issuer: false))), signedOnDay: 300), StringComparison.Ordinal);
        Assert.Contains(Expired,
            Verify(KeyBlock(afterPrimary: Cat(dies, Withdraw(2, issuer: false))), signedOnDay: 300), StringComparison.Ordinal);
        Assert.Contains(Expired,
            Verify(KeyBlock(afterPrimary: Cat(dies, Withdraw(2, hash: 2))), signedOnDay: 300), StringComparison.Ordinal);
        // after a user attribute, a user ID or a subkey it is no direct-key withdrawal
        byte[] attribute = PgpTestSigner.Packet(17, [0, 1, 2, 3]);
        Assert.Contains(Expired,
            Verify(KeyBlock(afterPrimary: dies, afterUid: Cat(attribute, Withdraw(2))), signedOnDay: 300), StringComparison.Ordinal);
        // after a user ID it withdraws that
        Assert.Equal(UidRevoked, Verify(KeyBlock(afterPrimary: dies, afterUid: Withdraw(2)), signedOnDay: 300));
        Assert.Contains(Expired, Verify(KeyBlock(afterPrimary: dies, afterSub: Withdraw(2)), signedOnDay: 300), StringComparison.Ordinal);
        // it withdraws only the ones made no later than it, wherever it comes in the block
        Assert.Contains(Expired,
            Verify(KeyBlock(afterPrimary: Cat(Withdraw(2), Direct(5, PgpTestSigner.Expire(9, 200 * 86400)))), signedOnDay: 300),
            StringComparison.Ordinal);
        Assert.Contains(Expired,
            Verify(KeyBlock(afterPrimary: Cat(Direct(5, PgpTestSigner.Expire(9, 200 * 86400)), Withdraw(2))), signedOnDay: 300),
            StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheKeysOwnCheckedWithdrawalLiftsADirectKeyFlagsLimit()
    {
        // the certification lets the primary sign; a newer direct-key signature says it may only certify
        string signedByPrimary(byte[] afterPrimary) =>
            Verify(KeyBlock(afterPrimary: afterPrimary, certExtra: PgpTestSigner.Flags(3)), by: P);
        byte[] certifyOnly = Direct(1, PgpTestSigner.Flags(1));
        Assert.Equal("", signedByPrimary([]));
        Assert.Contains("not made by a current signing key", signedByPrimary(certifyOnly), StringComparison.Ordinal);
        Assert.Contains("not made by a current signing key",
            signedByPrimary(Cat(certifyOnly, Withdraw(2, by: X, claims: PgpTestSigner.IssuerFpr(P)))), StringComparison.Ordinal);
        Assert.Equal("", signedByPrimary(Cat(certifyOnly, Withdraw(2))));
    }

    [Fact]
    public void RevocationVerdictReadsPastASubkeyItCannotReadAndNamesARevokedUserId()
    {
        string Ask(string keyBlock) => SgcPgp.RevocationVerdict(keyBlock, Pin, Signed(390));
        byte[] v5 = S2.Body.ToArray();
        v5[0] = 5;
        byte[] strange = PgpTestSigner.Packet(14, v5);
        Assert.Equal(KeyRevoked, Ask(NoUserId(afterPrimary: KeyRevocation(P), afterSub: strange)));
        // a subkey revocation after the strange subkey is that subkey's, not the one before it
        Assert.Equal("", Ask(NoUserId(afterSub: Cat(strange, SubRevocation(P)))));
        Assert.Equal(SubRevoked, Ask(NoUserId(afterSub: Cat(SubRevocation(P), strange))));
        // verifying, a subkey that cannot be read still makes the copy unreadable, as before
        Assert.Contains("only version 4 keys", Verify(KeyBlock(afterSub: strange)), StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => SgcPgp.SigningKeyFingerprints(KeyBlock(afterSub: strange), Pin));
        Assert.Equal(UidRevoked, Ask(KeyBlock(afterUid: UidRevocation(P))));
        Assert.StartsWith("key revoked: ",
            SgcPgp.SigningKeyFingerprints(NoUserId(afterPrimary: KeyRevocation(P)), Pin), StringComparison.Ordinal);
    }

    [Fact]
    public void ARevokerNamedWithAFingerprintOfTheWrongLengthRevokesTheKeyButNoUserId()
    {
        byte[] badRevoker = PgpTestSigner.Sub(12, Cat([0x80, 1], X.Fpr[..19]), false);
        Assert.Equal("", Verify(KeyBlock(afterUid: UidRevocation(X), certExtra: badRevoker)));
        Assert.Equal(KeyRevoked, Verify(KeyBlock(afterSub: KeyRevocation(X), certExtra: badRevoker)));
    }

    [Fact]
    public void AUserIdOrSubkeyThatComesTwiceIsOne()
    {
        byte[] uidAgain = PgpTestSigner.Packet(13, Encoding.UTF8.GetBytes(Uid));
        Assert.Equal(UidRevoked, Verify(KeyBlock(afterSub: Cat(uidAgain, UidRevocation(P)))));
        Assert.Equal(SubRevoked, Verify(KeyBlock(afterSub2: Cat(PgpTestSigner.Packet(14, S.Body), SubRevocation(P)))));
        // and a repeated user ID still certifies the key
        Assert.Equal("", Verify(KeyBlock(afterSub: uidAgain)));
    }
}
