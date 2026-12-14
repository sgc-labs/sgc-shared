// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// The installer test's network proof program (tools\lifecycle\Lifecycle-Sharing.ps1, sgc-labs/sgc-shared#115). Compiled INSIDE the test
// VM (the .NET Framework's own csc.exe, C# 5) and put at the sharing program's own path, so the firewall rule that guards sharing is
// tried on the very path it names. It does what the sharing program does to reach the internet, and nothing more:
//   tcp  opens HTTPS to www.cloudflare.com and reads /cdn-cgi/trace (what Cloudflare sees: the address and warp=on|off)
//   udp  sends a STUN binding request to stun.l.google.com:19302 (one of the STUN servers Snowflake uses) and reads the address it saw
// Either may first bind to one local address (as WebRTC does for each network adapter), or "-" to let Windows choose the route.
// It never prints an address: only a salted SHA-256 of it (the salt is passed in and kept nowhere), so two runs can be compared.
// Prints one line: result=ok|blocked|timeout|error code=<socket error> warp=<on|off|?> seen=<hash>. Exit 0 only for ok.
using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;

internal static class Probe
{
    private static int Main(string[] args)
    {
        if (args.Length != 3) { Console.WriteLine("result=error code=usage"); return 3; }
        string mode = args[0];
        IPAddress bind = args[1] == "-" ? null : IPAddress.Parse(args[1]);
        string salt = args[2];
        try
        {
            if (mode == "tcp") { return Tcp(bind, salt); }
            if (mode == "udp") { return Udp(bind, salt); }
            Console.WriteLine("result=error code=mode");
            return 3;
        }
        catch (SocketException e)
        {
            // WSAEACCES (10013) is what a Windows Firewall block gives the program; a timeout is no answer at all
            string kind = e.ErrorCode == 10013 ? "blocked" : (e.SocketErrorCode == SocketError.TimedOut ? "timeout" : "error");
            Console.WriteLine("result=" + kind + " code=" + e.ErrorCode);
            return 2;
        }
        catch (Exception e)
        {
            SocketException inner = e.InnerException as SocketException;
            if (inner != null)
            {
                string kind = inner.ErrorCode == 10013 ? "blocked" : (inner.SocketErrorCode == SocketError.TimedOut ? "timeout" : "error");
                Console.WriteLine("result=" + kind + " code=" + inner.ErrorCode);
                return 2;
            }
            Console.WriteLine("result=error code=" + e.GetType().Name);
            return 2;
        }
    }

    private static IPAddress FirstV4(string host)
    {
        foreach (IPAddress a in Dns.GetHostAddresses(host)) { if (a.AddressFamily == AddressFamily.InterNetwork) { return a; } }
        throw new InvalidOperationException("no IPv4 address");
    }

    private static string Seen(string salt, string address)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(salt + "|" + address));
            return BitConverter.ToString(h, 0, 8).Replace("-", string.Empty);
        }
    }

    private static int Tcp(IPAddress bind, string salt)
    {
        IPAddress dest = FirstV4("www.cloudflare.com");
        using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
        {
            if (bind != null) { s.Bind(new IPEndPoint(bind, 0)); }
            IAsyncResult r = s.BeginConnect(dest, 443, null, null);
            if (!r.AsyncWaitHandle.WaitOne(10000)) { Console.WriteLine("result=timeout code=connect"); return 2; }
            s.EndConnect(r);
            using (NetworkStream ns = new NetworkStream(s, false))
            using (SslStream ssl = new SslStream(ns))
            {
                ssl.ReadTimeout = 10000;
                ssl.WriteTimeout = 10000;
                ssl.AuthenticateAsClient("www.cloudflare.com", null, SslProtocols.Tls12, true);
                byte[] req = Encoding.ASCII.GetBytes("GET /cdn-cgi/trace HTTP/1.1" + "\r\n" + "Host: www.cloudflare.com" + "\r\n" + "User-Agent: sgc-killswitch-probe" + "\r\n" + "Connection: close" + "\r\n" + "\r\n");
                ssl.Write(req);
                string body;
                using (StreamReader sr = new StreamReader(ssl, Encoding.ASCII)) { body = sr.ReadToEnd(); }
                string ip = "", warp = "?";
                foreach (string raw in body.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("ip=")) { ip = line.Substring(3); }
                    if (line.StartsWith("warp=")) { warp = line.Substring(5); }
                }
                if (ip.Length == 0) { Console.WriteLine("result=error code=no-trace"); return 2; }
                Console.WriteLine("result=ok code=0 warp=" + warp + " seen=" + Seen(salt, ip));
                return 0;
            }
        }
    }

    private static int Udp(IPAddress bind, string salt)
    {
        IPAddress dest = FirstV4("stun.l.google.com");
        using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
        {
            s.Bind(new IPEndPoint(bind ?? IPAddress.Any, 0));
            s.ReceiveTimeout = 4000;
            byte[] req = new byte[20];
            req[1] = 0x01;                                                   // Binding Request
            req[4] = 0x21; req[5] = 0x12; req[6] = 0xA4; req[7] = 0x42;      // magic cookie (RFC 5389)
            byte[] tid = new byte[12];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) { rng.GetBytes(tid); }
            Array.Copy(tid, 0, req, 8, 12);
            byte[] buf = new byte[1500];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                s.SendTo(req, new IPEndPoint(dest, 19302));
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try { n = s.ReceiveFrom(buf, ref from); }
                catch (SocketException e) { if (e.SocketErrorCode == SocketError.TimedOut) { continue; } throw; }
                if (n < 20 || buf[0] != 0x01 || buf[1] != 0x01) { continue; }  // Binding Success Response
                int at = 20;
                while (at + 4 <= n)
                {
                    int type = (buf[at] << 8) | buf[at + 1];
                    int len = (buf[at + 2] << 8) | buf[at + 3];
                    int v = at + 4;
                    if ((type == 0x0020 || type == 0x0001) && len >= 8 && buf[v + 1] == 0x01)
                    {
                        byte[] a = new byte[4];
                        for (int i = 0; i < 4; i++) { a[i] = type == 0x0020 ? (byte)(buf[v + 4 + i] ^ req[4 + i]) : buf[v + 4 + i]; }
                        Console.WriteLine("result=ok code=0 warp=? seen=" + Seen(salt, new IPAddress(a).ToString()));
                        return 0;
                    }
                    at = v + ((len + 3) & ~3);
                }
            }
            Console.WriteLine("result=timeout code=no-answer");
            return 2;
        }
    }
}
