// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
// OpenPGP detached-signature check for the Tor Expert Bundle, and a reader for the
// bundle's .tar.gz. Only what is needed, and strict: v4 RSA keys (2048 bits or more) and
// signatures, SHA-256/384/512 only, the primary key pinned by fingerprint, every self-signature
// checked (user ID certification, subkey binding, the signing subkey's own back-signature),
// an unknown critical subpacket makes a signature invalid. Anything else is refused with a
// reason. No external program is run. Revocation and expiry (docs/decisions.md, #134):
// - Revocations fail closed. A key revocation (0x20) anywhere in the block, a subkey revocation
//   (0x28) after a subkey, or a certification revocation (0x30) after a user ID counts whatever
//   its reason or date, and whether or not its own signature checks out, unless it names another
//   key as its issuer. One that names another key counts only if the key designates a revoker
//   (RFC 9580 5.2.3, Revocation Key), as that key's signatures cannot be checked here: a 0x20 or
//   0x28 whichever key it names, a 0x30 only when it names that revoker (other keys withdrawing
//   their own certifications are routine). A 0x30 before any user ID, subkey or user attribute
//   withdraws the key's direct-key signatures made no later than it, but only when it is the key's
//   own and checks out: withdrawing one can lift an expiry, so an unchecked one must not count.
//   A 0x20 or 0x28 too damaged to read counts as well, a stricter reading
//   than RFC 9580 5.2.5. A repeated user ID or subkey is one, revoked if any copy is. A revoked
//   key or subkey is refused whatever the dates. A key whose every user ID is revoked is still
//   read (SigningKeyFingerprints marks it "user ID revoked: ") and refused when verifying, so a
//   fresh copy that says so is not passed over for an older one; so is a revoked key with no
//   user ID left (marked "key revoked: "). RevocationVerdict reads a copy that has no user ID at
//   all, as keys.openpgp.org serves a key whose user ID was revoked, so a caller that falls back
//   to an older copy must ask it of the fresh one first, for every signature it checks, and refuse
//   on any answer. A revoked user ID is not seen in such a copy: keys.openpgp.org drops
//   the user ID and its revocation together.
// - Expiry is judged at the time the file's signature says it was made: a signature made while
//   the key and its signing subkey were alive stays good after they expire. That time is the
//   signer's own claim, so a caller that needs a recent signature refuses old ones itself.
//   A signature that states its own expiry is refused once it has passed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

public static class SgcPgp {
    sealed class Packet { public int Tag; public byte[] Body; }

    sealed class Key {
        public byte[] Body, Fpr; public uint Created; public bool Rsa; public RSAParameters P; public int Bits;
        public bool Revoked; public bool Valid; public long Expires = -1; public int Flags = -1;
        public bool UidRevoked;                                                    // the primary: every user ID it certified has been revoked
        public bool Bound; public uint BestBind;                                   // a subkey: whether a binding was counted, and the newest one's time
    }

    sealed class Sig {
        public int Type, PkAlgo, HashAlgo; public byte[] HashedPart, Left16, Mpi;
        public uint Created; public long KeyExpire = -1, SigExpire = -1; public int Flags = -1;
        public byte[] IssuerFpr, IssuerId; public Sig Embedded; public bool BadCritical; public bool HasKeyExpire; public bool NamesRevoker;
        public List<byte[]> Revokers = new List<byte[]>();                       // the fingerprints of the revokers it names (subpacket 12)
    }

    // ---- armor and packets
    public static byte[] Dearmor(string text) {
        string[] lines = text.Replace("\r", "").Split('\n');
        int i = 0;
        while (i < lines.Length && !lines[i].StartsWith("-----BEGIN PGP ")) i++;
        if (i == lines.Length) throw new InvalidDataException("no OpenPGP armor");
        i++;
        while (i < lines.Length && lines[i].Trim().Length > 0) i++;    // armor headers, up to the blank line
        StringBuilder b64 = new StringBuilder(); string crc = null;
        for (i++; i < lines.Length; i++) {
            string l = lines[i].Trim();
            if (l.StartsWith("-----END PGP ")) break;
            if (l.StartsWith("=")) { crc = l.Substring(1); continue; }
            b64.Append(l);
        }
        byte[] data = Convert.FromBase64String(b64.ToString());
        if (crc != null) {
            byte[] c = Convert.FromBase64String(crc);
            if (c.Length != 3) throw new InvalidDataException("the armor checksum is damaged");
            int want = (c[0] << 16) | (c[1] << 8) | c[2];
            if (Crc24(data) != want) throw new InvalidDataException("armor checksum does not match");
        }
        return data;
    }

    static int Crc24(byte[] d) {
        int crc = 0xB704CE;
        foreach (byte x in d) { crc ^= x << 16; for (int k = 0; k < 8; k++) { crc <<= 1; if ((crc & 0x1000000) != 0) crc ^= 0x1864CFB; } }
        return crc & 0xFFFFFF;
    }

    // Check the bytes are there before reading any length. Compare as "n > end - i" so the sum
    // cannot overflow; damaged input is refused cleanly.
    static void Need(byte[] b, int i, int n, string what) { if (n > b.Length - i) throw new InvalidDataException(what); }

    static List<Packet> Packets(byte[] d) {
        List<Packet> list = new List<Packet>(); int i = 0;
        const string Truncated = "truncated packet";
        while (i < d.Length) {
            int h = d[i++]; if ((h & 0x80) == 0) throw new InvalidDataException("not an OpenPGP packet");
            int tag; long len;
            if ((h & 0x40) != 0) {
                tag = h & 0x3F; Need(d, i, 1, Truncated); int o = d[i++];
                if (o < 192) len = o;
                else if (o < 224) { Need(d, i, 1, Truncated); len = ((o - 192) << 8) + d[i++] + 192; }
                else if (o == 255) { Need(d, i, 4, Truncated); len = U32(d, i); i += 4; }
                else throw new InvalidDataException("partial-length packets are not expected here");
            } else {
                tag = (h >> 2) & 0x0F; int lt = h & 3;
                if (lt == 0) { Need(d, i, 1, Truncated); len = d[i++]; }
                else if (lt == 1) { Need(d, i, 2, Truncated); len = (d[i] << 8) | d[i + 1]; i += 2; }
                else if (lt == 2) { Need(d, i, 4, Truncated); len = U32(d, i); i += 4; }
                else throw new InvalidDataException("indeterminate-length packets are not expected here");
            }
            if (len > d.Length - i) throw new InvalidDataException(Truncated);
            byte[] body = new byte[len]; Buffer.BlockCopy(d, i, body, 0, (int)len); i += (int)len;
            list.Add(new Packet { Tag = tag, Body = body });
        }
        return list;
    }

    static byte[] Mpi(byte[] b, ref int i) {
        Need(b, i, 2, "truncated number");
        int bits = (b[i] << 8) | b[i + 1]; i += 2;
        int n = (bits + 7) / 8; Need(b, i, n, "truncated number");
        byte[] r = new byte[n]; Buffer.BlockCopy(b, i, r, 0, n); i += n; return r;
    }

    static uint U32(byte[] b, int i) { return ((uint)b[i] << 24) | ((uint)b[i + 1] << 16) | ((uint)b[i + 2] << 8) | b[i + 3]; }

    static Key ParseKey(byte[] body) {
        if (body.Length < 6 || body[0] != 4) throw new InvalidDataException("only version 4 keys are supported");
        Key k = new Key { Body = body, Created = U32(body, 1) };
        using (SHA1 s = SHA1.Create()) k.Fpr = s.ComputeHash(Prefix(0x99, body));
        int algo = body[5];
        if (algo == 1 || algo == 3) {
            int i = 6; byte[] n = Mpi(body, ref i); byte[] e = Mpi(body, ref i);
            k.Rsa = true; k.P = new RSAParameters { Modulus = n, Exponent = e }; k.Bits = n.Length * 8;
        }
        return k;
    }

    static byte[] Prefix(byte tag, byte[] body) {
        byte[] r = new byte[body.Length + 3]; r[0] = tag; r[1] = (byte)(body.Length >> 8); r[2] = (byte)body.Length;
        Buffer.BlockCopy(body, 0, r, 3, body.Length); return r;
    }

    // depth: 0 for a signature packet, 1 for one embedded in it (a subkey's back-signature).
    // Deeper nesting is refused so it cannot exhaust the stack.
    static Sig ParseSig(byte[] b) { return ParseSig(b, 0); }

    static Sig ParseSig(byte[] b, int depth) {
        if (b.Length < 6 || b[0] != 4) throw new InvalidDataException("only version 4 signatures are supported");
        Sig s = new Sig { Type = b[1], PkAlgo = b[2], HashAlgo = b[3] };
        int hl = (b[4] << 8) | b[5]; int i = 6;
        Need(b, i, hl, "truncated signature");
        s.HashedPart = new byte[6 + hl]; Buffer.BlockCopy(b, 0, s.HashedPart, 0, 6 + hl);
        Subpackets(b, i, hl, s, true, depth); i += hl;
        Need(b, i, 2, "truncated signature");
        int ul = (b[i] << 8) | b[i + 1]; i += 2;
        Need(b, i, ul + 2, "truncated signature");
        Subpackets(b, i, ul, s, false, depth); i += ul;
        s.Left16 = new byte[] { b[i], b[i + 1] }; i += 2;
        s.Mpi = Mpi(b, ref i);
        return s;
    }

    // The caller has checked that start + len is inside b.
    static void Subpackets(byte[] b, int start, int len, Sig s, bool hashed, int depth) {
        const string Bad = "bad signature subpacket";
        int i = start, end = start + len;
        while (i < end) {
            int o = b[i++]; int n;
            if (o < 192) n = o;
            else if (o < 255) { if (i >= end) throw new InvalidDataException(Bad); n = ((o - 192) << 8) + b[i++] + 192; }
            else { if (end - i < 4) throw new InvalidDataException(Bad); n = (int)U32(b, i); i += 4; }
            if (n < 1 || n > end - i) throw new InvalidDataException(Bad);
            int t = b[i] & 0x7F; bool crit = (b[i] & 0x80) != 0; int p = i + 1; int pl = n - 1;
            bool known = true;
            switch (t) {
                case 2: case 3: case 9:                                            // a time: exactly four bytes
                    if (pl != 4) throw new InvalidDataException("a time in the signature is not four bytes long");
                    if (hashed) { uint v = U32(b, p); if (t == 2) s.Created = v; else if (t == 3) s.SigExpire = v; else { s.KeyExpire = v == 0 ? -1L : (long)v; s.HasKeyExpire = true; } }   // a key expiry of 0 means never
                    break;
                case 27: if (hashed && pl > 0) s.Flags = b[p]; break;
                case 12:                                                           // a designated revoker: noted; critical still makes the signature invalid
                    // class, algorithm, a v4 fingerprint (22 bytes). Of any other length the key still names a revoker, so another key's 0x20 or
                    // 0x28 counts, but no fingerprint is known, so no other key's 0x30 does.
                    if (hashed) { s.NamesRevoker = true; if (pl == 22) s.Revokers.Add(Slice(b, p + 2, 20)); }
                    known = false; break;
                case 16: s.IssuerId = Slice(b, p, pl); break;
                case 33: if (pl == 21 && b[p] == 4) s.IssuerFpr = Slice(b, p + 1, 20); break;
                case 32:
                    if (depth > 0) throw new InvalidDataException("a signature is embedded inside an embedded signature");
                    s.Embedded = ParseSig(Slice(b, p, pl), depth + 1); break;
                case 4: case 7: case 11: case 21: case 22: case 23: case 24: case 25: case 26:
                case 28: case 29: case 30: case 34: case 39: break;        // understood, nothing to use
                default: known = false; break;
            }
            if (crit && !known && hashed) s.BadCritical = true;
            i += n;
        }
    }

    // The type a signature packet states, read without parsing it (RFC 9580 5.2.2 and 5.2.3: a v2 or v3
    // signature puts it third, later versions second), or -1 if the packet is too short to say.
    static int SigType(byte[] b) {
        if (b.Length >= 3 && (b[0] == 2 || b[0] == 3)) return b[2];
        return b.Length >= 2 ? b[1] : -1;
    }

    static byte[] Slice(byte[] b, int i, int n) { byte[] r = new byte[n]; Buffer.BlockCopy(b, i, r, 0, n); return r; }

    // ---- signature arithmetic
    static HashAlgorithm NewHash(int id, out HashAlgorithmName name) {
        switch (id) {
            case 8: name = HashAlgorithmName.SHA256; return SHA256.Create();
            case 9: name = HashAlgorithmName.SHA384; return SHA384.Create();
            case 10: name = HashAlgorithmName.SHA512; return SHA512.Create();
        }
        throw new InvalidDataException("signature uses hash algorithm " + id + ", which is not accepted");
    }

    static byte[] Trailer(Sig s) {
        byte[] t = new byte[6]; t[0] = 4; t[1] = 0xFF; int n = s.HashedPart.Length;
        t[2] = (byte)(n >> 24); t[3] = (byte)(n >> 16); t[4] = (byte)(n >> 8); t[5] = (byte)n; return t;
    }

    static bool Check(Key k, Sig s, Action<HashAlgorithm> feed) {
        if (!k.Rsa || k.Bits < 2048 || (s.PkAlgo != 1 && s.PkAlgo != 3) || s.BadCritical) return false;
        HashAlgorithmName name;
        using (HashAlgorithm h = NewHash(s.HashAlgo, out name)) {
            feed(h);
            h.TransformBlock(s.HashedPart, 0, s.HashedPart.Length, null, 0);
            byte[] tr = Trailer(s); h.TransformFinalBlock(tr, 0, tr.Length);
            byte[] digest = h.Hash;
            if (digest[0] != s.Left16[0] || digest[1] != s.Left16[1]) return false;
            int m = k.P.Modulus.Length; if (s.Mpi.Length > m) return false;
            byte[] sig = new byte[m]; Buffer.BlockCopy(s.Mpi, 0, sig, m - s.Mpi.Length, s.Mpi.Length);
            using (RSA r = new RSACng()) {
                r.ImportParameters(k.P);
                return r.VerifyHash(digest, sig, name, RSASignaturePadding.Pkcs1);
            }
        }
    }

    static void Feed(HashAlgorithm h, byte[] b) { h.TransformBlock(b, 0, b.Length, null, 0); }

    static bool IssuedBy(Sig s, Key k) {
        if (s.IssuerFpr != null) return Same(s.IssuerFpr, k.Fpr);
        if (s.IssuerId != null) return Same(s.IssuerId, Slice(k.Fpr, 12, 8));
        return false;
    }

    static bool Same(byte[] a, byte[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

    public static string Hex(byte[] b) { StringBuilder s = new StringBuilder(); foreach (byte x in b) s.Append(x.ToString("X2")); return s.ToString(); }

    static bool AliveAt(Key k, uint t) { return k.Valid && !k.Revoked && t >= k.Created && (k.Expires < 0 || t < k.Created + k.Expires); }

    // ---- the key block: the pinned primary and its signing subkeys, every binding checked
    static bool Expired(Sig s, long now) { return s.SigExpire > 0 && now >= s.Created + s.SigExpire; }

    // a self-signature counts only when it states when it was made and has not expired
    static bool Counts(Sig s, long now) { return s.Created != 0 && !Expired(s, now); }

    static List<Key> SigningKeys(byte[] block, string pinned, long now, out Key primary) {
        List<Key> all; return SigningKeys(block, pinned, now, true, out primary, out all);
    }

    // needCertification false: read the revocations of a copy with no certification left (RevocationVerdict)
    static List<Key> SigningKeys(byte[] block, string pinned, long now, bool needCertification, out Key primary, out List<Key> subs) {
        List<Packet> ps = Packets(block);
        if (ps.Count == 0 || ps[0].Tag != 6) throw new InvalidDataException("not a public key");
        primary = ParseKey(ps[0].Body);
        string want = pinned.Replace(" ", "").ToUpperInvariant();
        if (Hex(primary.Fpr) != want) throw new InvalidDataException("the key is " + Hex(primary.Fpr) + ", not the pinned Tor Browser Developers key");
        if (!primary.Rsa || primary.Bits < 2048) throw new InvalidDataException("the primary key is not a supported RSA key");
        primary.Valid = true;
        Key pk = primary;
        subs = new List<Key>();
        // a user ID or subkey that comes twice is one: its signatures and revocations add up, whichever copy they follow
        Dictionary<string, int> uidIds = new Dictionary<string, int>(); Dictionary<string, Key> subIds = new Dictionary<string, Key>();
        // The newest valid self-signature wins, in any read order. Primary expiry: newest user-ID certification
        // (none stated: never expires), unless a newer direct-key signature states one. Flags: newest
        // self-signature that states flags. Subkey: newest binding. Expired or undated self-signatures don't count.
        Key curSub = null; byte[] curUid = null; int uid = -1; bool directExpiry = false, flagsSeen = false;
        uint bestDirect = 0, bestFlags = 0; long directExpires = -1;
        int directFlags = -1; uint bestDirectFlags = 0; bool directRevoked = false; uint directRevokedAt = 0;
        List<Sig> directSigs = new List<Sig>();                                    // checked direct-key signatures, weighed once every withdrawal is known
        bool attr = false;                                                          // after a user attribute: a 0x30 there withdraws no direct-key signature (a 0x1F there still counts: it is hashed over the key alone)
        Key skipped = new Key();                                                    // a subkey RevocationVerdict could not read: what follows it is not another subkey's
        // Revocations (see the header): a designated revoker's count only if the key names one, which may come later in the block.
        bool namesRevoker = false, foreignKeyRevocation = false; List<Key> foreignSubRevocations = new List<Key>();
        List<byte[]> revokers = new List<byte[]>(); List<Sig> foreignUidRevocations = new List<Sig>(); List<int> foreignUidRevoked = new List<int>();
        // Certifications are weighed once the whole block is read, as a user ID's revocation may come after them.
        List<Sig> certs = new List<Sig>(); List<int> certUid = new List<int>(); HashSet<int> revokedUids = new HashSet<int>();
        for (int i = 1; i < ps.Count; i++) {
            Packet p = ps[i];
            if (p.Tag == 13) {
                string u = Hex(p.Body); int id;
                if (!uidIds.TryGetValue(u, out id)) { id = uidIds.Count; uidIds[u] = id; }
                curUid = p.Body; uid = id; curSub = null; attr = false; continue;
            }
            if (p.Tag == 17) { curUid = null; curSub = null; attr = true; continue; }   // user attribute: not used
            if (p.Tag == 14) {
                attr = false; curUid = null; Key k;
                // Verifying, a subkey that cannot be read makes the key unreadable, as before. RevocationVerdict reads past it,
                // so one strange subkey cannot hide a revocation it has already read; the subkey itself is no signing key.
                try { k = ParseKey(p.Body); } catch { if (needCertification) throw; curSub = skipped; continue; }
                string f = Hex(k.Fpr); Key seen;
                if (subIds.TryGetValue(f, out seen)) k = seen; else { subIds[f] = k; subs.Add(k); }
                curSub = k; curUid = null; continue;
            }
            if (p.Tag != 2) continue;
            Sig s; try { s = ParseSig(p.Body); } catch { s = null; }
            if (s == null) {
                // Unreadable: ignored (RFC 9580 5.2.5), unless it is a key or subkey revocation. A real 0x30 by this v4 key
                // would be a readable v4 packet, and other keys' certification revocations are routine, so an unreadable one is ignored.
                int t = SigType(p.Body);
                if (t == 0x20) primary.Revoked = true;
                else if (t == 0x28 && curSub != null) curSub.Revoked = true;
                continue;
            }
            bool own = IssuedBy(s, pk), foreign = !own && (s.IssuerFpr != null || s.IssuerId != null);
            if (own && s.NamesRevoker) { namesRevoker = true; revokers.AddRange(s.Revokers); }
            if (s.Type == 0x20) { if (foreign) foreignKeyRevocation = true; else primary.Revoked = true; continue; }
            if (s.Type == 0x28) { if (curSub != null) { if (foreign) foreignSubRevocations.Add(curSub); else curSub.Revoked = true; } continue; }
            if (s.Type == 0x30) {
                if (curUid != null) { if (foreign) { foreignUidRevocations.Add(s); foreignUidRevoked.Add(uid); } else revokedUids.Add(uid); }
                else if (curSub == null && !attr && own) {
                    // RFC 9580 5.2.1: it may revoke a direct-key signature, so it is hashed over the key alone (5.2.4). Withdrawing one can widen
                    // what the key may do, so only a checked one by the key itself counts, and only for the ones made no later than it.
                    try {
                        if (Counts(s, now) && Check(pk, s, h => Feed(h, Prefix(0x99, pk.Body))) && (!directRevoked || s.Created > directRevokedAt)) { directRevoked = true; directRevokedAt = s.Created; }
                    } catch (InvalidDataException) { }                             // a SHA-1 one, say: not counted
                }
                continue;
            }
            if (!own) continue;                                                    // third-party signatures are not used
            byte[] pkPre = Prefix(0x99, pk.Body);
            try {
                if (curSub == null && curUid == null) {
                    if (s.Type == 0x1F && Counts(s, now) && Check(pk, s, h => Feed(h, pkPre))) directSigs.Add(s);
                } else if (curUid != null && s.Type >= 0x10 && s.Type <= 0x13) {
                    byte[] u = curUid; byte[] uh = new byte[5]; uh[0] = 0xB4; uh[1] = (byte)(u.Length >> 24); uh[2] = (byte)(u.Length >> 16); uh[3] = (byte)(u.Length >> 8); uh[4] = (byte)u.Length;
                    if (Counts(s, now) && Check(pk, s, h => { Feed(h, pkPre); Feed(h, uh); Feed(h, u); })) { certs.Add(s); certUid.Add(uid); }
                } else if (curSub != null && curSub != skipped) {
                    Key sk = curSub; byte[] skPre = Prefix(0x99, sk.Body);
                    Action<HashAlgorithm> both = h => { Feed(h, pkPre); Feed(h, skPre); };
                    if (s.Type == 0x18 && Counts(s, now) && (!sk.Bound || s.Created >= sk.BestBind) && Check(pk, s, both)) {
                        // A signing subkey needs a back-signature (0x19) so nobody else can claim it. The newest binding
                        // decides: if it drops signing or its back-signature fails, the subkey is off.
                        sk.Bound = true; sk.BestBind = s.Created; sk.Valid = false; sk.Expires = s.KeyExpire; sk.Flags = s.Flags;
                        bool sign = s.Flags >= 0 && (s.Flags & 0x02) != 0;
                        bool back;
                        try { back = s.Embedded != null && s.Embedded.Type == 0x19 && !Expired(s.Embedded, now) && Check(sk, s.Embedded, both); }
                        catch (InvalidDataException) { back = false; }                 // a back-signature by a hash not accepted: no back-signature
                        sk.Valid = sign && back && s.Created >= sk.Created;
                    }
                }
            } catch (InvalidDataException) { }                                     // e.g. a SHA-1 self-signature: simply not counted
        }
        if (namesRevoker) {
            if (foreignKeyRevocation) primary.Revoked = true;
            foreach (Key k in foreignSubRevocations) k.Revoked = true;
            for (int r = 0; r < foreignUidRevocations.Count; r++)
                foreach (byte[] f in revokers)
                    if (IssuedBy(foreignUidRevocations[r], new Key { Fpr = f })) revokedUids.Add(foreignUidRevoked[r]);
        }
        foreach (Sig d in directSigs) {
            if (directRevoked && d.Created <= directRevokedAt) continue;          // withdrawn: its expiry and flags no longer count
            // a direct-key signature that states no expiry says nothing about it (one made to add a revoker, say)
            if (d.HasKeyExpire && (!directExpiry || d.Created >= bestDirect)) { directExpiry = true; bestDirect = d.Created; directExpires = d.KeyExpire; }
            if (d.Flags >= 0 && (directFlags < 0 || d.Created >= bestDirectFlags)) { bestDirectFlags = d.Created; directFlags = d.Flags; }
        }
        if (directFlags >= 0) { flagsSeen = true; bestFlags = bestDirectFlags; primary.Flags = directFlags; }
        bool certified = false; uint bestCert = 0; long certExpires = -1;
        for (int c = 0; c < certs.Count; c++) {
            if (revokedUids.Contains(certUid[c])) continue;
            Sig s = certs[c];
            if (!certified || s.Created >= bestCert) { bestCert = s.Created; certExpires = s.KeyExpire; }
            certified = true;
            if (s.Flags >= 0 && (!flagsSeen || s.Created >= bestFlags)) { flagsSeen = true; bestFlags = s.Created; primary.Flags = s.Flags; }
        }
        // A revoked user ID is a verdict on a key that could be read, not a failure to read it: it is recorded and
        // VerifyDetached refuses, so a current copy that says so decides rather than an older one that does not.
        // So is a revoked key with no user ID left (keys.openpgp.org serves no revoked user ID): VerifyDetached refuses it as revoked.
        if (!certified && (certs.Count > 0 || revokedUids.Count > 0)) primary.UidRevoked = true;
        else if (!certified && needCertification && !primary.Revoked) throw new InvalidDataException("the key has no valid self-certification");
        primary.Expires = directExpiry && bestDirect > bestCert ? directExpires : certExpires;
        List<Key> keys = new List<Key>();
        if (primary.Flags < 0 || (primary.Flags & 0x02) != 0) keys.Add(primary);
        foreach (Key k in subs) if (k.Valid && k.Rsa) keys.Add(k);
        return keys;
    }

    // '' if $sigArmor is a good signature over $data by the pinned key or a valid signing subkey;
    // otherwise the reason. $nowUnix is the current time.
    public static string VerifyDetached(string keyArmor, string pinnedFingerprint, string sigArmor, byte[] data, long nowUnix) {
        try {
            Key primary; List<Key> keys = SigningKeys(Dearmor(keyArmor), pinnedFingerprint, nowUnix, out primary);
            if (primary.Revoked) return "the Tor Browser Developers key has been revoked";
            if (primary.UidRevoked) return "the key's user ID has been revoked";
            List<Packet> sp = Packets(Dearmor(sigArmor));
            if (sp.Count != 1 || sp[0].Tag != 2) return "the signature file does not hold exactly one signature";
            Sig s = ParseSig(sp[0].Body);
            if (s.Type != 0x00) return "not a signature over a file (type " + s.Type + ")";
            if (s.BadCritical) return "the signature has a critical part this checker does not understand";
            if (s.HashAlgo < 8 || s.HashAlgo > 10) return "the signature uses hash algorithm " + s.HashAlgo + ", which is not accepted";
            if (s.Created == 0) return "the signature has no creation time";
            if (s.Created > nowUnix + 86400) return "the signature is dated in the future";
            if (Expired(s, nowUnix)) return "the signature has expired";
            Key by = null;
            foreach (Key k in keys) if (IssuedBy(s, k)) { by = k; break; }
            if (by == null) return "the signature was not made by a current signing key of the Tor Browser Developers key";
            if (by.Revoked) return "the signing subkey has been revoked";
            if (!AliveAt(primary, s.Created)) return "the Tor Browser Developers key was not valid when this was signed";
            if (!AliveAt(by, s.Created)) return "the signing subkey was not valid when this was signed";
            if (!Check(by, s, h => Feed(h, data))) return "the signature does not match the file";
            return "";
        } catch (Exception e) { return e.Message; }
    }

    // the creation time a signature states (unverified on its own; VerifyDetached checks it)
    public static long SignatureTime(string sigArmor) {
        List<Packet> sp = Packets(Dearmor(sigArmor));
        if (sp.Count != 1 || sp[0].Tag != 2) throw new InvalidDataException("not a single signature");
        return ParseSig(sp[0].Body).Created;
    }

    public static string SigningKeyFingerprints(string keyArmor, string pinnedFingerprint) {
        Key primary; List<Key> keys = SigningKeys(Dearmor(keyArmor), pinnedFingerprint, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), out primary);
        List<string> r = new List<string>();
        foreach (Key k in keys) r.Add(Hex(k.Fpr) + (k.Expires >= 0 ? " until " + DateTimeOffset.FromUnixTimeSeconds(k.Created + k.Expires).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "") + (k.Revoked ? " revoked" : ""));
        // a key whose user ID is revoked, or a revoked key with none left, is still read and listed (the caller's current copy then decides), marked as such
        return (primary.Revoked ? "key revoked: " : "") + (primary.UidRevoked ? "user ID revoked: " : "") + string.Join("; ", r.ToArray());
    }

    // '' unless this copy of the key revokes the pinned key, every user ID it certifies or the subkey that made $sigArmor; otherwise the reason.
    // Unlike the others it needs no certification, so it reads a copy whose user ID is gone (keys.openpgp.org serves
    // no revoked user ID): a caller that falls back to an older copy must ask it of the fresh one first, once for each
    // signature it will check, and refuse on any reason. It reads past a subkey it cannot read. Throws when the copy is
    // not the pinned key or its packets cannot be read, or the signature is not one signature: the caller cannot tell
    // then, and the older copy decides alone.
    public static string RevocationVerdict(string keyArmor, string pinnedFingerprint, string sigArmor) {
        Key primary; List<Key> subs;
        SigningKeys(Dearmor(keyArmor), pinnedFingerprint, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), false, out primary, out subs);
        if (primary.Revoked) return "the Tor Browser Developers key has been revoked";
        if (primary.UidRevoked) return "the key's user ID has been revoked";
        List<Packet> sp = Packets(Dearmor(sigArmor));
        if (sp.Count != 1 || sp[0].Tag != 2) throw new InvalidDataException("not a single signature");
        Sig s = ParseSig(sp[0].Body);
        foreach (Key k in subs) if (k.Revoked && IssuedBy(s, k)) return "the signing subkey has been revoked";
        return "";
    }

    // ---- .tar.gz: the named regular files, read into memory (at most maxTotal bytes in all)
    public static Dictionary<string, byte[]> ReadTarGz(byte[] tgz, string[] wanted, long maxTotal) {
        Dictionary<string, byte[]> got = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        HashSet<string> want = new HashSet<string>(wanted, StringComparer.Ordinal);
        long total = 0; byte[] hdr = new byte[512]; string longName = null;
        using (GZipStream z = new GZipStream(new MemoryStream(tgz), CompressionMode.Decompress)) {
            while (true) {
                if (!Fill(z, hdr, 512)) throw new InvalidDataException("the archive ends without its end marker (truncated)");
                bool zero = true; foreach (byte x in hdr) if (x != 0) { zero = false; break; }
                if (zero) break;
                long size = Octal(hdr, 124, 12); char type = (char)hdr[156];
                string name = Str(hdr, 0, 100);
                if (Str(hdr, 257, 5) == "ustar") { string pre = Str(hdr, 345, 155); if (pre.Length > 0) name = pre + "/" + name; }
                if (longName != null) { name = longName; longName = null; }
                long padded = (size + 511) / 512 * 512;
                if (type == 'L') { byte[] ln = ReadN(z, padded); longName = Encoding.UTF8.GetString(ln, 0, (int)size).TrimEnd('\0'); continue; }
                if ((type == '0' || type == '\0') && want.Contains(name)) {
                    if (got.ContainsKey(name)) throw new InvalidDataException("the archive holds " + name + " twice");
                    total += size; if (total > maxTotal) throw new InvalidDataException("the archive is larger than expected");
                    byte[] f = ReadN(z, padded); byte[] exact = new byte[size]; Buffer.BlockCopy(f, 0, exact, 0, (int)size); got[name] = exact;
                } else Skip(z, padded);
            }
        }
        return got;
    }

    static bool Fill(Stream s, byte[] b, int n) { int o = 0; while (o < n) { int r = s.Read(b, o, n - o); if (r <= 0) { if (o == 0) return false; throw new InvalidDataException("truncated archive"); } o += r; } return true; }
    static byte[] ReadN(Stream s, long n) { if (n > int.MaxValue) throw new InvalidDataException("archive entry too large"); byte[] b = new byte[n]; if (n > 0 && !Fill(s, b, (int)n)) throw new InvalidDataException("truncated archive"); return b; }
    static void Skip(Stream s, long n) { byte[] b = new byte[65536]; while (n > 0) { int r = s.Read(b, 0, (int)Math.Min(b.Length, n)); if (r <= 0) throw new InvalidDataException("truncated archive"); n -= r; } }
    static string Str(byte[] b, int i, int n) { int e = i; while (e < i + n && b[e] != 0) e++; return Encoding.UTF8.GetString(b, i, e - i); }
    static long Octal(byte[] b, int i, int n) {
        if ((b[i] & 0x80) != 0) throw new InvalidDataException("archive entry size not supported");
        long v = 0;
        for (int k = i; k < i + n; k++) {
            byte c = b[k];
            if (c == 0 || c == 32) continue;                                    // NUL or space padding
            if (c < 48 || c > 55) throw new InvalidDataException("bad archive header");
            v = v * 8 + (c - 48);
        }
        return v;
    }
}
