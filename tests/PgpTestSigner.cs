// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
// Test-only: makes throwaway OpenPGP v4 RSA keys and signatures, correct or deliberately wrong,
// so tests\Test-Chappaai.ps1 can check that tools\SgcPgp.cs accepts the right things and
// refuses each wrong one. Never shipped.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

public sealed class PgpTestKey {
    public RSA Rsa; public byte[] Body; public byte[] Fpr; public uint Created;
}

public static class PgpTestSigner {
    public static PgpTestKey NewKey(int bits, uint created) {
        RSA r = new RSACng(bits);
        RSAParameters p = r.ExportParameters(false);
        List<byte> b = new List<byte>();
        b.Add(4);
        b.AddRange(U32(created));
        b.Add(1);
        b.AddRange(Mpi(p.Modulus));
        b.AddRange(Mpi(p.Exponent));
        PgpTestKey k = new PgpTestKey { Rsa = r, Body = b.ToArray(), Created = created };
        using (SHA1 s = SHA1.Create()) k.Fpr = s.ComputeHash(Prefix(0x99, k.Body));
        return k;
    }

    static byte[] U32(uint v) { return new byte[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }
    static byte[] Mpi(byte[] x) {
        int i = 0;
        while (i < x.Length - 1 && x[i] == 0) i++;
        int bits = (x.Length - i - 1) * 8;
        byte top = x[i];
        int tb = 0;
        while (top != 0)
        {
            tb++;
            top >>= 1;
        } bits += tb;
        byte[] r = new byte[2 + x.Length - i];
        r[0] = (byte)(bits >> 8);
        r[1] = (byte)bits;
        Buffer.BlockCopy(x, i, r, 2, x.Length - i);
        return r;
    }
    static byte[] Prefix(byte tag, byte[] body)
    {
        byte[] r = new byte[body.Length + 3];
        r[0] = tag;
        r[1] = (byte)(body.Length >> 8);
        r[2] = (byte)body.Length;
        Buffer.BlockCopy(body, 0, r, 3, body.Length);
        return r;
    }

    public static byte[] Packet(int tag, byte[] body) {
        List<byte> r = new List<byte>();
        r.Add((byte)(0xC0 | tag));
        int n = body.Length;
        if (n < 192) r.Add((byte)n);
        else if (n < 8384)
        {
            n -= 192;
            r.Add((byte)((n >> 8) + 192));
            r.Add((byte)n);
        }
        else
        {
            r.Add(255);
            r.AddRange(U32((uint)body.Length));
        }
        r.AddRange(body);
        return r.ToArray();
    }

    public static byte[] Sub(int type, byte[] data, bool critical) {
        List<byte> r = new List<byte>();
        int n = data.Length + 1;
        if (n < 192) r.Add((byte)n); else
        {
            n -= 192;
            r.Add((byte)((n >> 8) + 192));
            r.Add((byte)n);
        }
        r.Add((byte)(type | (critical ? 0x80 : 0)));
        r.AddRange(data);
        return r.ToArray();
    }
    public static byte[] Time(uint t) { return Sub(2, U32(t), false); }
    public static byte[] Expire(int type, uint seconds) { return Sub(type, U32(seconds), false); }
    public static byte[] Flags(byte f) { return Sub(27, new byte[] { f }, false); }
    public static byte[] IssuerFpr(PgpTestKey k)
    {
        byte[] d = new byte[21];
        d[0] = 4;
        Buffer.BlockCopy(k.Fpr, 0, d, 1, 20);
        return Sub(33, d, false);
    }

    static byte[] Concat(params byte[][] parts)
    {
        MemoryStream m = new MemoryStream();
        foreach (byte[] p in parts) if (p != null) m.Write(p, 0, p.Length);
        return m.ToArray();
    }

    // a v4 signature packet body by $signer over $data (already in OpenPGP's hashing form)
    public static byte[] SigBody(PgpTestKey signer, int type, int hashAlgo, byte[] hashedSubs, byte[] unhashedSubs, byte[] data) {
        byte[] head = new byte[] { 4, (byte)type, 1, (byte)hashAlgo, (byte)(hashedSubs.Length >> 8), (byte)hashedSubs.Length };
        byte[] hashed = Concat(head, hashedSubs);
        byte[] trailer = Concat(new byte[] { 4, 0xFF }, U32((uint)hashed.Length));
        HashAlgorithmName name;
        HashAlgorithm h;
        switch (hashAlgo) { case 2:
            name = HashAlgorithmName.SHA1;
            h = SHA1.Create();
            break; case 8:
                name = HashAlgorithmName.SHA256;
                h = SHA256.Create();
                break; default:
                    name = HashAlgorithmName.SHA512;
                    h = SHA512.Create();
                    break; }
        byte[] digest;
        using (h) digest = h.ComputeHash(Concat(data, hashed, trailer));
        byte[] sig = signer.Rsa.SignHash(digest, name, RSASignaturePadding.Pkcs1);
        unhashedSubs = unhashedSubs ?? new byte[0];
        return Concat(hashed, new byte[] { (byte)(unhashedSubs.Length >> 8), (byte)unhashedSubs.Length }, unhashedSubs,
            new byte[] { digest[0], digest[1] }, Mpi(sig));
    }

    public static byte[] KeyData(PgpTestKey k) { return Prefix(0x99, k.Body); }
    public static byte[] UidData(PgpTestKey k, string uid)
    {
        byte[] u = Encoding.UTF8.GetBytes(uid);
        return Concat(KeyData(k), new byte[] { 0xB4 }, U32((uint)u.Length), u);
    }
    public static byte[] BindData(PgpTestKey primary, PgpTestKey sub) { return Concat(KeyData(primary), KeyData(sub)); }

    public static string Armor(string kind, byte[] data) {
        StringBuilder s = new StringBuilder();
        s.Append("-----BEGIN PGP " + kind + "-----\n\n");
        string b = Convert.ToBase64String(data);
        for (int i = 0; i < b.Length; i += 64) s.Append(b.Substring(i, Math.Min(64, b.Length - i)) + "\n");
        int crc = 0xB704CE;
        foreach (byte x in data)
        {
            crc ^= x << 16;
            for (int k = 0; k < 8; k++)
            {
                crc <<= 1;
                if ((crc & 0x1000000) != 0) crc ^= 0x1864CFB;
            }
        }
        crc &= 0xFFFFFF;
        s.Append("=" + Convert.ToBase64String(new byte[] { (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc }) + "\n");
        s.Append("-----END PGP " + kind + "-----\n");
        return s.ToString();
    }

    // a tar.gz holding the given files (name -> bytes); 'L' long-name entries when a name is long
    public static byte[] TarGz(string[] names, byte[][] files) {
        MemoryStream raw = new MemoryStream();
        for (int i = 0; i < names.Length; i++) {
            byte[] nb = Encoding.UTF8.GetBytes(names[i]);
            if (nb.Length > 99)
            {
                WriteEntry(raw, "././@LongLink", 'L', Concat(nb, new byte[] { 0 }));
                WriteEntry(raw, names[i].Substring(0, 99), '0', files[i]);
            }
            else WriteEntry(raw, names[i], '0', files[i]);
        }
        raw.Write(new byte[1024], 0, 1024);
        MemoryStream gz = new MemoryStream();
        using (GZipStream z = new GZipStream(gz, CompressionMode.Compress, true))
        {
            byte[] r = raw.ToArray();
            z.Write(r, 0, r.Length);
        }
        return gz.ToArray();
    }
    static void WriteEntry(Stream s, string name, char type, byte[] data) {
        byte[] h = new byte[512];
        byte[] n = Encoding.UTF8.GetBytes(name);
        Buffer.BlockCopy(n, 0, h, 0, Math.Min(n.Length, 100));
        byte[] size = Encoding.ASCII.GetBytes(Convert.ToString(data.Length, 8).PadLeft(11, '0') + "\0");
        Buffer.BlockCopy(size, 0, h, 124, 12);
        h[156] = (byte)type;
        byte[] magic = Encoding.ASCII.GetBytes("ustar\0");
        Buffer.BlockCopy(magic, 0, h, 257, 6);
        s.Write(h, 0, 512);
        s.Write(data, 0, data.Length);
        int pad = (512 - data.Length % 512) % 512;
        s.Write(new byte[pad], 0, pad);
    }
}
