using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Aura
{
    // "Send to iPhone": the phone is told which songs (a locked sync note, FavSync.cs) and where to get
    // them; the songs come straight from this PC — on your home Wi-Fi from a little file server here,
    // otherwise through a private internet link (the same kind rooms use). Each file comes with a
    // fingerprint (SHA-256) in the locked note, and the phone checks it, so nothing else can be slipped
    // in; and only someone with the random token in that note can download anything.
    sealed class SongSender : IDisposable
    {
        readonly MainForm shell;
        TcpListener listener;
        Thread accept;
        int port;
        string token;
        Tunnel tunnel;
        readonly Dictionary<string, string> files = new Dictionary<string, string>();       // file id → path
        readonly Dictionary<string, (string phone, int count)> waiting = new Dictionary<string, (string, int)>();
        readonly object gate = new object();
        DateTime lastUse = DateTime.Now;
        System.Windows.Forms.Timer idle;
        public volatile string Status = "";

        public SongSender(MainForm shell)
        {
            this.shell = shell;
            idle = new System.Windows.Forms.Timer { Interval = 60000 };
            // nothing waiting and nothing asked for in a while: the file server and the link close
            idle.Tick += (s, e) => { lock (gate) if (listener != null && waiting.Count == 0 && (DateTime.Now - lastUse).TotalMinutes > 10) Stop(); };
            idle.Start();
        }

        public void Send(IList<Track> tracks, PeerItem phone)
        {
            var list = tracks.Where(t => File.Exists(t.Path)).Distinct().ToList();
            if (list.Count == 0) { shell.Toast("Those songs' files aren't on this PC"); return; }
            shell.Toast("Getting " + (list.Count == 1 ? "\"" + list[0].Name + "\"" : list.Count + " songs") + " ready for " + phone.Name + "…");
            Together.Run(() =>
            {
                try
                {
                    Start();
                    var offer = new OfferMsg { Id = SyncLock.Hex(SyncLock.Random(6)), Token = token };
                    foreach (var t in list)
                    {
                        string fid = SyncLock.Hex(SyncLock.Random(6)), sha;
                        using (var f = File.OpenRead(t.Path)) using (var h = SHA256.Create()) sha = SyncLock.Hex(h.ComputeHash(f));
                        lock (gate) files[fid] = t.Path;
                        offer.Songs.Add(new OfferSong
                        {
                            F = fid, H = SyncLock.KeyOf(t), Name = Path.GetFileName(t.Path), Title = t.Name, Artist = t.Artist,
                            Album = string.IsNullOrEmpty(t.Album) ? null : t.Album, Size = new FileInfo(t.Path).Length, Sha = sha,
                            Ext = Path.GetExtension(t.Path).TrimStart('.').ToLowerInvariant(),
                        });
                    }
                    offer.Lan = Addresses().Select(ip => "http://" + ip + (ip.Contains(":") ? "" : ":" + port)).ToList();
                    offer.Net = InternetLink();
                    lock (gate) { waiting[offer.Id] = (phone.Name, offer.Songs.Count); lastUse = DateTime.Now; }
                    shell.FavSync.Tell(new SyncMsg { K = "offer", To = phone.Id, Offer = offer });
                    shell.BeginInvoke((Action)(() => shell.Toast("Sent to " + phone.Name + ": open AURA on the phone to get " + (list.Count == 1 ? "it" : "them") + (offer.Net == null ? " (on the same Wi-Fi as this PC)" : ""))));
                }
                catch (Exception e)
                {
                    App.Log("send to iPhone: " + e);
                    shell.BeginInvoke((Action)(() => shell.Toast("Couldn't send to " + phone.Name + ": " + e.Message)));
                }
            });
        }

        // the phone said how it went
        public void Answered(string from, string id, List<string> done, List<string> failed)
        {
            (string phone, int count) w;
            lock (gate) { if (!waiting.TryGetValue(id, out w)) return; waiting.Remove(id); lastUse = DateTime.Now; }
            shell.Toast(failed.Count == 0 ? w.phone + " got " + (done.Count == 1 ? "the song" : "all " + done.Count + " songs")
                : w.phone + " got " + done.Count + " of " + w.count + " songs (" + failed.Count + " didn't come through)");
        }

        // ---- the little file server
        void Start()
        {
            lock (gate)
            {
                if (listener != null) return;
                token = SyncLock.Hex(SyncLock.Random(16));
                listener = new TcpListener(IPAddress.Any, 0);     // Windows asks once whether AURA may use your home network
                listener.Start();
                port = ((IPEndPoint)listener.LocalEndpoint).Port;
                accept = new Thread(Accept) { IsBackground = true, Name = "send to iPhone" };
                accept.Start();
                App.Log("send to iPhone: serving on port " + port);
            }
        }

        string InternetLink()
        {
            var fake = Environment.GetEnvironmentVariable("AURA_FAKE_TUNNEL");
            if (!string.IsNullOrEmpty(fake)) return fake == "1" ? "http://127.0.0.1:" + port : fake.Replace("{port}", port.ToString());
            if (!App.IsWindows) return null;
            lock (gate) if (tunnel == null) { tunnel = new Tunnel(); tunnel.Start(port); }
            for (int i = 0; i < 90 && tunnel.Url == null; i++) Thread.Sleep(500);      // a first time also downloads the link helper
            return tunnel.Url;
        }

        void Stop()
        {
            try { listener?.Stop(); } catch { }
            listener = null;
            tunnel?.Dispose(); tunnel = null;
            files.Clear();
            App.Log("send to iPhone: closed");
        }

        // this PC's addresses on your home network
        static IEnumerable<string> Addresses()
        {
            var forced = Environment.GetEnvironmentVariable("AURA_SEND_LAN");
            if (!string.IsNullOrEmpty(forced)) { foreach (var a in forced.Split(',')) yield return a.Trim(); yield break; }
            NetworkInterface[] all;
            try { all = NetworkInterface.GetAllNetworkInterfaces(); } catch { yield break; }
            foreach (var ni in all)
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var b = a.Address.GetAddressBytes();
                    bool home = b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
                    if (home) yield return a.Address.ToString();
                }
            }
        }

        void Accept()
        {
            var l = listener;
            while (l != null)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); } catch { return; }
                new Thread(() => Serve(c)) { IsBackground = true }.Start();
            }
        }

        void Serve(TcpClient c)
        {
            using (c)
            {
                try
                {
                    c.ReceiveTimeout = 15000; c.SendTimeout = 60000;
                    var s = c.GetStream();
                    var line = ReadLine(s);
                    if (line == null) return;
                    while (ReadLine(s)?.Length > 0) { }                 // the headers
                    var parts = line.Split(' ');
                    if (parts.Length < 2 || parts[0] != "GET") { Reply(s, 405, "text/plain", Encoding.UTF8.GetBytes("no")); return; }
                    var path = parts[1];
                    string tok; lock (gate) tok = token;
                    if (path.StartsWith("/ping?t="))
                    {
                        bool ok = path.Substring(8) == tok;
                        Reply(s, ok ? 200 : 403, "text/plain", Encoding.UTF8.GetBytes(ok ? "aura" : "no"));
                        return;
                    }
                    var seg = path.Split('/');      // "", "f", token, file id
                    string file = null;
                    if (seg.Length == 4 && seg[1] == "f" && seg[2] == tok) lock (gate) { files.TryGetValue(seg[3], out file); lastUse = DateTime.Now; }
                    if (file == null || !File.Exists(file)) { Reply(s, 404, "text/plain", Encoding.UTF8.GetBytes("not here")); return; }
                    using (var f = File.OpenRead(file))
                    {
                        var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: " + f.Length + "\r\nConnection: close\r\n\r\n");
                        s.Write(head, 0, head.Length);
                        f.CopyTo(s, 81920);
                    }
                }
                catch (Exception e) { App.Log("send to iPhone: " + e.Message); }
            }
        }

        static string ReadLine(Stream s)
        {
            var b = new List<byte>();
            int x;
            while ((x = s.ReadByte()) >= 0) { if (x == '\n') break; if (x != '\r') b.Add((byte)x); if (b.Count > 8192) return null; }
            return x < 0 && b.Count == 0 ? null : Encoding.ASCII.GetString(b.ToArray());
        }

        static void Reply(Stream s, int code, string type, byte[] body)
        {
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + (code == 200 ? " OK" : code == 403 ? " Forbidden" : code == 404 ? " Not Found" : " Method Not Allowed") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
            s.Write(head, 0, head.Length); s.Write(body, 0, body.Length);
        }

        public void Dispose() { idle?.Dispose(); lock (gate) Stop(); }
    }
}
