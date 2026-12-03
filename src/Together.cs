using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Aura
{
    // ---------------------------------------------------------------------------------------------
    // Listen together. One person hosts a room: AURA on their PC keeps the room's queue and clock,
    // and shares it through a private web link (a free Cloudflare quick tunnel, so it works between
    // houses with nothing to set up). Friends join with that link from their own AURA. Everyone's AURA
    // plays the same song at the same second: the host plays from their own files, friends download
    // each song from the host as it comes up. Anyone can add songs: from the host's library, or one
    // of their own songs, which is sent to the host.
    // ---------------------------------------------------------------------------------------------

    [DataContract]
    sealed class RoomSong
    {
        [DataMember] public string Qid = "";
        [DataMember] public string Title = "";
        [DataMember] public string Artist = "";
        [DataMember] public double Dur;
        [DataMember] public string By = "";
        [DataMember] public bool Art;
        [DataMember] public string Ext = ".mp3";
        [DataMember] public long Id;            // search results: the song's id in the host's library
        public string File;                     // host only: where the song is
        public long TrackId;                    // host only: the library song (0 for a song a friend sent)
        public string Name => Title.Length > 0 ? Title : "Unknown song";
    }

    [DataContract]
    sealed class RoomState
    {
        [DataMember] public RoomSong Now;
        [DataMember] public double Pos;
        [DataMember] public bool Playing;
        [DataMember] public List<RoomSong> Queue = new List<RoomSong>();
        [DataMember] public List<string> People = new List<string>();
        [DataMember] public string Host = "";
        [DataMember] public int V;
        public long At = Clock.Ms;              // when this was true (here)
        public double PosNow => Now == null ? 0 : Math.Min(Now.Dur > 0 ? Now.Dur : double.MaxValue, Playing ? Pos + (Clock.Ms - At) / 1000.0 : Pos);
    }

    static class Clock
    {
        static readonly Stopwatch sw = Stopwatch.StartNew();
        public static long Ms => sw.ElapsedMilliseconds;
    }

    interface IRoom : IDisposable
    {
        bool IsHost { get; }
        string Invite { get; }                  // the link to send to friends ("" while it's being made)
        string Status { get; }                  // what's going on, when something is ("" when all is well)
        RoomState State { get; }
        List<RoomSong> Search(string q);        // songs in the host's library
        void Add(long hostTrackId);             // a song from the host's library
        void Send(Track t, Action<string> done); // one of my own songs
        void Skip();
        void Toggle();
        void Remove(string qid);
        string FileFor(RoomSong s);             // the file to play, or null while it's on its way
        Image ArtFor(RoomSong s);               // the cover, or null
        void Tick();                            // called a few times a second
    }

    static class Together
    {
        public const long MaxUpload = 80L << 20;
        public static string NewId(int n = 8)
        {
            const string abc = "abcdefghjkmnpqrstuvwxyz23456789";
            var b = new byte[n];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(b);
            return new string(b.Select(x => abc[x % abc.Length]).ToArray());
        }

        // "https://some-words.trycloudflare.com/#key" → (base, key); null when it isn't a room link
        public static (string url, string key)? ParseInvite(string text)
        {
            text = (text ?? "").Trim().Trim('"', '\'', '<', '>');
            var m = Regex.Match(text, @"(https?://[^\s/#?]+)[^\s#]*?(?:[#?&](?:k=)?([a-z0-9]{6,32}))", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            return (m.Groups[1].Value.TrimEnd('/'), m.Groups[2].Value.ToLowerInvariant());
        }

        public static string Json<T>(T o)
        {
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(ms, o);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static string TempDir(string what)
        {
            var d = Path.Combine(Path.GetTempPath(), "AURA together", what);
            Directory.CreateDirectory(d);
            return d;
        }

        public static void Clean(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
    }

    // ---------------------------------------------------------------------------------------------
    // The host: the room itself, and a small web server for friends (only reachable through the link)
    // ---------------------------------------------------------------------------------------------
    sealed class RoomHost : IRoom
    {
        readonly Library lib;
        readonly string me;
        public readonly string Key = Together.NewId();
        readonly object gate = new object();
        readonly List<RoomSong> items = new List<RoomSong>();
        int cur = -1;                           // items[cur] is playing; songs after it are up next
        double basePos; long baseAt = Clock.Ms; bool playing;
        int v;
        readonly Dictionary<string, (string name, long seen)> people = new Dictionary<string, (string, long)>();
        readonly string upDir = Together.TempDir("sent to me " + Together.NewId(4));
        readonly Dictionary<string, Image> art = new Dictionary<string, Image>();
        TcpListener listener; Thread loop; volatile bool closed;
        Tunnel tunnel;
        public int Port { get; private set; }
        public bool IsHost => true;
        public string Invite => tunnel?.Url is string u ? u + "/#" + Key : "";
        public string Status => tunnel?.Status ?? "";

        public RoomHost(Library lib, string myName, bool useTunnel = true)
        {
            this.lib = lib; me = myName;
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            loop = new Thread(Accept) { IsBackground = true, Name = "room server" };
            loop.Start();
            tunnel = new Tunnel();
            if (useTunnel) tunnel.Start(Port); else tunnel.Url = "http://127.0.0.1:" + Port;
        }

        // ---- the room
        public void StartWith(Track t, double pos, bool play)
        {
            if (t == null) return;
            lock (gate)
            {
                AddLocked(FromTrack(t, me));
                basePos = Math.Max(0, pos); baseAt = Clock.Ms; playing = play; v++;
            }
        }

        RoomSong FromTrack(Track t, string by)
        {
            double dur = t.Duration;
            if (dur <= 0) try { dur = Tags.Read(t.Path).Duration; } catch { }
            return new RoomSong { Qid = Together.NewId(10), Title = t.Name, Artist = t.Artist, Dur = dur > 0 ? dur : 240, By = by, Art = t.HasArt, Ext = Path.GetExtension(t.Path).ToLowerInvariant(), File = t.Path, TrackId = t.Id };
        }

        void AddLocked(RoomSong s)
        {
            bool idle = NowLocked() == null;
            items.Add(s);
            // nothing was playing: this song starts now
            if (idle) { cur = items.Count - 1; basePos = 0; baseAt = Clock.Ms; playing = true; }
            v++;
        }

        RoomSong NowLocked() => cur >= 0 && cur < items.Count ? items[cur] : null;
        double PosLocked() => NowLocked() == null ? 0 : playing ? basePos + (Clock.Ms - baseAt) / 1000.0 : basePos;

        void NextLocked()
        {
            if (cur < items.Count) cur++;
            basePos = 0; baseAt = Clock.Ms;
            if (NowLocked() == null) playing = false;
            else playing = true;
            v++;
        }

        public RoomState State
        {
            get
            {
                lock (gate)
                {
                    var now = NowLocked();
                    var names = new List<string> { me };
                    foreach (var p in people.Values) if (Clock.Ms - p.seen < 8000 && !names.Contains(p.name)) names.Add(p.name);
                    return new RoomState
                    {
                        Now = now, Pos = PosLocked(), Playing = playing && now != null, At = Clock.Ms,
                        Queue = cur + 1 < items.Count ? items.Skip(Math.Max(0, cur + 1)).ToList() : new List<RoomSong>(),
                        People = names, Host = me, V = v,
                    };
                }
            }
        }

        public void Tick()
        {
            lock (gate)
            {
                var now = NowLocked();
                if (now != null && playing && PosLocked() >= now.Dur) NextLocked();
            }
        }

        public void Add(long id) => AddFrom(id, me);
        void AddFrom(long id, string by)
        {
            var t = lib.Get(id);
            if (t == null) return;
            lock (gate) AddLocked(FromTrack(t, by));
        }

        public void Send(Track t, Action<string> done) { Add(t.Id); done?.Invoke(null); }

        public void Skip() { lock (gate) if (NowLocked() != null) NextLocked(); }

        public void Toggle()
        {
            lock (gate)
            {
                if (NowLocked() == null) return;
                if (playing) { basePos = PosLocked(); playing = false; }
                else { baseAt = Clock.Ms; playing = true; }
                v++;
            }
        }

        public void Remove(string qid)
        {
            lock (gate)
            {
                int i = items.FindIndex(s => s.Qid == qid);
                if (i < 0) return;
                items.RemoveAt(i);
                if (i < cur) cur--;
                else if (i == cur) { basePos = 0; baseAt = Clock.Ms; if (NowLocked() == null) playing = false; }
                v++;
            }
        }

        public List<RoomSong> Search(string q)
        {
            q = (q ?? "").Trim();
            if (q.Length == 0) return new List<RoomSong>();
            var sq = new SearchQuery(q, lib, null);
            return lib.Tracks.Where(sq.Matches).OrderByDescending(t => t.Plays).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).Take(60)
                .Select(t => new RoomSong { Id = t.Id, Title = t.Name, Artist = t.Artist, Dur = t.Duration, Art = t.HasArt }).ToList();
        }

        RoomSong Find(string qid) { lock (gate) return items.FirstOrDefault(s => s.Qid == qid); }

        public string FileFor(RoomSong s) => Find(s?.Qid)?.File;

        public Image ArtFor(RoomSong s)
        {
            var it = Find(s?.Qid);
            if (it == null || !it.Art) return null;
            if (it.TrackId != 0) return Art.Get(lib.Get(it.TrackId));
            lock (art)
            {
                if (art.TryGetValue(it.Qid, out var im)) return im;
                try { var pic = Tags.Read(it.File, true).Picture; im = pic == null ? null : Image.FromStream(new MemoryStream(pic)); } catch { im = null; }
                return art[it.Qid] = im;
            }
        }

        // a song a friend sent
        public string Receive(byte[] data, string title, string artist, double dur, string ext, string by)
        {
            ext = (ext ?? "").ToLowerInvariant();
            if (!ext.StartsWith(".")) ext = "." + ext;
            if (!Tags.Extensions.Contains(ext)) return "AURA can't play that kind of file";
            var qid = Together.NewId(10);
            var file = Path.Combine(upDir, qid + ext);
            File.WriteAllBytes(file, data);
            bool pic = false;
            try { var ti = Tags.Read(file); if (dur <= 0) dur = ti.Duration; pic = ti.HasPicture; } catch { }
            lock (gate) AddLocked(new RoomSong { Qid = qid, Title = title ?? "", Artist = artist ?? "", Dur = dur > 0 ? dur : 240, By = by, Art = pic, Ext = ext, File = file });
            return null;
        }

        // ---- the web side: a few small requests, answered one connection at a time per friend
        void Accept()
        {
            while (!closed)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); } catch { if (closed) return; Thread.Sleep(50); continue; }
                ThreadPool.QueueUserWorkItem(_ => { try { Serve(c); } catch (Exception e) { if (!closed) App.Log("room: " + e.Message); } finally { try { c.Close(); } catch { } } });
            }
        }

        void Serve(TcpClient c)
        {
            c.ReceiveTimeout = 30000; c.SendTimeout = 120000;
            var ns = c.GetStream();
            // the request line and headers
            var head = new MemoryStream();
            int b, n = 0;
            while ((b = ns.ReadByte()) >= 0)
            {
                head.WriteByte((byte)b);
                n = b == '\r' || b == '\n' ? n + 1 : 0;
                if (n == 4 || head.Length > 32768) break;
            }
            var lines = Encoding.UTF8.GetString(head.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = lines[0].Split(' ');
            if (first.Length < 2) return;
            string method = first[0].ToUpperInvariant(), target = first[1];
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines.Skip(1)) { int i = l.IndexOf(':'); if (i > 0) headers[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); }
            long len = headers.TryGetValue("Content-Length", out var cl) && long.TryParse(cl, out var x) ? x : 0;
            if (len > Together.MaxUpload) { Reply(ns, 413, "text/plain", "That file is too big (80 MB at most)"); return; }
            var body = new byte[len];
            int got = 0;
            while (got < len) { int r = ns.Read(body, got, (int)Math.Min(65536, len - got)); if (r <= 0) break; got += r; }

            string path = target, query = "";
            int qi = target.IndexOf('?');
            if (qi >= 0) { path = target.Substring(0, qi); query = target.Substring(qi + 1); }
            var q = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in query.Split('&'))
            {
                int e = kv.IndexOf('=');
                if (e > 0) q[Uri.UnescapeDataString(kv.Substring(0, e).Replace('+', ' '))] = Uri.UnescapeDataString(kv.Substring(e + 1).Replace('+', ' '));
            }

            if (path == "/" || path == "/favicon.ico")
            {
                Reply(ns, 200, "text/html; charset=utf-8", "<!doctype html><meta name=viewport content='width=device-width'><title>AURA room</title><body style='font:16px system-ui;background:#0b0f1a;color:#e8ecf5;padding:40px'><h2>This is an AURA room</h2><p>Open AURA, click <b>Listen together</b> → <b>Join a room</b>, and paste this whole link.</p></body>");
                return;
            }
            if (!q.TryGetValue("k", out var k) || k != Key) { Reply(ns, 403, "text/plain", "wrong room key"); return; }
            string who = q.TryGetValue("name", out var nm) && nm.Trim().Length > 0 ? nm.Trim() : "A friend";
            if (who.Length > 30) who = who.Substring(0, 30);
            if (q.TryGetValue("me", out var id) && id.Length > 0) lock (gate) people[id] = (who, Clock.Ms);

            switch (path)
            {
                case "/api/state": Reply(ns, 200, "application/json", Together.Json(State)); return;
                case "/api/search": Reply(ns, 200, "application/json", Together.Json(Search(q.TryGetValue("q", out var s) ? s : ""))); return;
                case "/api/add": if (long.TryParse(q.TryGetValue("id", out var ids) ? ids : "", out var tid)) AddFrom(tid, who); Reply(ns, 200, "text/plain", "ok"); return;
                case "/api/skip": Skip(); Reply(ns, 200, "text/plain", "ok"); return;
                case "/api/toggle": Toggle(); Reply(ns, 200, "text/plain", "ok"); return;
                case "/api/remove": Remove(q.TryGetValue("qid", out var rq) ? rq : ""); Reply(ns, 200, "text/plain", "ok"); return;
                case "/api/upload":
                    if (method != "POST" || got < len || len == 0) { Reply(ns, 400, "text/plain", "the song didn't arrive"); return; }
                    double.TryParse(q.TryGetValue("dur", out var ds) ? ds : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dur);
                    var err = Receive(body, q.TryGetValue("title", out var ti) ? ti : "", q.TryGetValue("artist", out var ar) ? ar : "", dur, q.TryGetValue("ext", out var ex) ? ex : "", who);
                    Reply(ns, err == null ? 200 : 415, "text/plain", err ?? "ok");
                    return;
            }
            if (path.StartsWith("/song/"))
            {
                var it = Find(path.Substring(6));
                if (it == null || !File.Exists(it.File)) { Reply(ns, 404, "text/plain", "not in the room"); return; }
                using (var f = File.OpenRead(it.File))
                {
                    var hdr = "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: " + f.Length + "\r\nConnection: close\r\n\r\n";
                    var hb = Encoding.ASCII.GetBytes(hdr);
                    ns.Write(hb, 0, hb.Length);
                    if (method != "HEAD") f.CopyTo(ns, 81920);
                }
                return;
            }
            if (path.StartsWith("/art/"))
            {
                // straight from the song's file (the pictures on screen belong to the window)
                var it = Find(path.Substring(5));
                byte[] pic = null;
                try { if (it != null) pic = Tags.Read(it.File, true).Picture; } catch { }
                if (pic == null || pic.Length == 0) { Reply(ns, 404, "text/plain", "no cover"); return; }
                Reply(ns, 200, pic.Length > 3 && pic[0] == 0x89 && pic[1] == (byte)'P' ? "image/png" : "image/jpeg", pic);
                return;
            }
            Reply(ns, 404, "text/plain", "not found");
        }

        static void Reply(Stream s, int code, string type, string text) => Reply(s, code, type, Encoding.UTF8.GetBytes(text ?? ""));
        static void Reply(Stream s, int code, string type, byte[] data)
        {
            var hdr = "HTTP/1.1 " + code + " " + (code == 200 ? "OK" : "Error") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + data.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(hdr);
            s.Write(hb, 0, hb.Length); s.Write(data, 0, data.Length); s.Flush();
        }

        public void Dispose()
        {
            closed = true;
            try { listener.Stop(); } catch { }
            tunnel?.Dispose();
            lock (art) { foreach (var im in art.Values) im?.Dispose(); art.Clear(); }
            Together.Clean(upDir);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // A friend's side: asks the host what's going on every second, fetches songs and covers
    // ---------------------------------------------------------------------------------------------
    sealed class RoomGuest : IRoom
    {
        readonly string url, key, me = Together.NewId(10), myName;
        readonly string dir = Together.TempDir("from the room " + Together.NewId(4));
        volatile RoomState state = new RoomState { Host = "" };
        volatile string status = "Joining the room…";
        volatile bool closed;
        int fails; bool everJoined;
        readonly Thread poller;
        readonly HashSet<string> fetching = new HashSet<string>();
        readonly Dictionary<string, Image> art = new Dictionary<string, Image>();
        public bool IsHost => false;
        public string Invite { get; }
        public string Status => status;
        public RoomState State => state;
        public string Downloading;              // the song being fetched right now (for the page)

        public RoomGuest(string invite, string myName)
        {
            var p = Together.ParseInvite(invite) ?? throw new ArgumentException("That isn't a room link");
            url = p.url; key = p.key; this.myName = myName;
            Invite = url + "/#" + key;
            poller = new Thread(Poll) { IsBackground = true, Name = "room guest" };
            poller.Start();
        }

        string U(string path, string more = "") =>
            url + path + "?k=" + key + "&me=" + me + "&name=" + Uri.EscapeDataString(myName ?? "") + more;

        static string Get(string u, int timeout = 8000)
        {
            var req = (HttpWebRequest)WebRequest.Create(u);
            req.UserAgent = Net.AppUA; req.Timeout = timeout; req.ReadWriteTimeout = timeout;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd();
        }

        void Poll()
        {
            while (!closed)
            {
                long t0 = Clock.Ms;
                try
                {
                    var st = Net.Json<RoomState>(Get(U("/api/state")));
                    // the host's clock was read about halfway through the trip
                    st.At = (t0 + Clock.Ms) / 2;
                    st.Queue = st.Queue ?? new List<RoomSong>(); st.People = st.People ?? new List<string>();
                    state = st; fails = 0; everJoined = true;
                    status = "";
                    // get the next song ready before it starts
                    if (st.Now != null) FileFor(st.Now);
                    if (st.Queue.Count > 0) FileFor(st.Queue[0]);
                }
                catch (WebException e) when (e.Response is HttpWebResponse r && r.StatusCode == HttpStatusCode.Forbidden)
                {
                    status = "That room link isn't right anymore (the host may have started a new room)";
                }
                catch (Exception e)
                {
                    fails++;
                    // a new link takes a few seconds to work everywhere
                    if (!everJoined) status = fails < 30 ? "Joining the room…" : "Can't reach the room. Is the host's AURA still open? (" + e.Message + ")";
                    else if (fails >= 4) status = "Lost the room for a moment… trying again";
                }
                int wait = 1000 - (int)(Clock.Ms - t0);
                if (wait > 0) Thread.Sleep(wait);
            }
        }

        void Fire(string path, string more = "")
        {
            ThreadPool.QueueUserWorkItem(_ => { try { Get(U(path, more)); } catch (Exception e) { status = "The room didn't get that: " + e.Message; } });
        }

        public List<RoomSong> Search(string q)
        {
            try { return Net.Json<List<RoomSong>>(Get(U("/api/search", "&q=" + Uri.EscapeDataString(q ?? "")), 15000)) ?? new List<RoomSong>(); }
            catch (Exception e) { App.Log("room search: " + e.Message); return null; }
        }

        public void Add(long id) => Fire("/api/add", "&id=" + id);
        public void Skip() => Fire("/api/skip");
        public void Toggle() => Fire("/api/toggle");
        public void Remove(string qid) => Fire("/api/remove", "&qid=" + Uri.EscapeDataString(qid));
        public void Tick() { }

        public void Send(Track t, Action<string> done)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null;
                try
                {
                    var fi = new FileInfo(t.Path);
                    if (!fi.Exists) err = "the file isn't there";
                    else if (fi.Length > Together.MaxUpload) err = "it's bigger than 80 MB";
                    else
                    {
                        var more = "&title=" + Uri.EscapeDataString(t.Name) + "&artist=" + Uri.EscapeDataString(t.Artist) + "&ext=" + Uri.EscapeDataString(fi.Extension)
                                 + "&dur=" + t.Duration.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var req = (HttpWebRequest)WebRequest.Create(U("/api/upload", more));
                        req.Method = "POST"; req.UserAgent = Net.AppUA; req.Timeout = 300000; req.ReadWriteTimeout = 300000;
                        req.ContentType = "application/octet-stream"; req.ContentLength = fi.Length; req.AllowWriteStreamBuffering = false;
                        using (var rs = req.GetRequestStream()) using (var f = fi.OpenRead()) f.CopyTo(rs, 81920);
                        using (var resp = (HttpWebResponse)req.GetResponse()) { }
                    }
                }
                catch (WebException e) when (e.Response is HttpWebResponse r)
                {
                    try { using (var sr = new StreamReader(r.GetResponseStream())) err = sr.ReadToEnd(); } catch { err = e.Message; }
                }
                catch (Exception e) { err = e.Message; }
                done?.Invoke(err);
            });
        }

        public string FileFor(RoomSong s)
        {
            if (s == null || s.Qid.Length == 0) return null;
            var ext = Tags.Extensions.Contains((s.Ext ?? "").ToLowerInvariant()) ? s.Ext.ToLowerInvariant() : ".mp3";
            var file = Path.Combine(dir, s.Qid + ext);
            if (File.Exists(file)) return file;
            lock (fetching) { if (!fetching.Add(s.Qid)) return null; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Downloading = s.Qid;
                    var part = file + ".part";
                    var req = (HttpWebRequest)WebRequest.Create(U("/song/" + s.Qid));
                    req.UserAgent = Net.AppUA; req.Timeout = 30000; req.ReadWriteTimeout = 60000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var rs = resp.GetResponseStream())
                    using (var f = File.Create(part)) rs.CopyTo(f, 81920);
                    if (!closed) File.Move(part, file);
                }
                catch (Exception e) { App.Log("room song: " + e.Message); }
                finally { if (Downloading == s.Qid) Downloading = null; lock (fetching) fetching.Remove(s.Qid); }
            });
            return null;
        }

        public Image ArtFor(RoomSong s)
        {
            if (s == null || !s.Art) return null;
            lock (art)
            {
                if (art.TryGetValue(s.Qid, out var im)) return im;
                art[s.Qid] = null;      // asked once
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(U("/art/" + s.Qid));
                    req.UserAgent = Net.AppUA; req.Timeout = 15000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var ms = new MemoryStream())
                    {
                        resp.GetResponseStream().CopyTo(ms); ms.Position = 0;
                        Bitmap im;
                        using (var src = Image.FromStream(ms)) im = new Bitmap(src);
                        lock (art) { if (closed) im.Dispose(); else art[s.Qid] = im; }
                    }
                }
                catch { }
            });
            return null;
        }

        public void Dispose()
        {
            closed = true;
            lock (art) { foreach (var im in art.Values) im?.Dispose(); art.Clear(); }
            ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(1500); Together.Clean(dir); });
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Plays the room on this PC, keeping to the room's clock
    // ---------------------------------------------------------------------------------------------
    sealed class RoomAudio : IDisposable
    {
        readonly IRoom room;
        readonly Player player;
        IAudio engine;
        string loaded;                          // the room song in the engine
        bool on;                                // the engine is playing
        public bool Held;                       // paused here because you're playing your own music
        public bool Waiting;                    // the song is still on its way
        public double Position => engine != null && loaded != null ? engine.Position : 0;
        public string Loaded => loaded;

        public RoomAudio(IRoom room, Player player)
        {
            this.room = room; this.player = player;
            engine = player.NewEngine();
        }

        public void Tick()
        {
            room.Tick();
            var st = room.State;
            var now = st.Now;
            Held = player.IsPlaying;
            if (now == null || Held)
            {
                if (on) { engine.Pause(); on = false; }
                if (now == null && loaded != null) { engine.Unload(); loaded = null; }
                Waiting = false;
                return;
            }
            double want = st.PosNow;
            if (loaded != now.Qid)
            {
                var file = room.FileFor(now);
                Waiting = file == null;
                if (file == null) { if (on) { engine.Pause(); on = false; } return; }
                if (!engine.Load(file)) { App.Log("room: couldn't play " + now.Name); loaded = now.Qid; return; }
                loaded = now.Qid; on = false;
                engine.Volume = player.Volume;
                engine.Position = want;
            }
            Waiting = false;
            engine.Volume = player.Volume;
            if (st.Playing && !on) { engine.Position = want; engine.Play(); on = true; }
            else if (!st.Playing && on) { engine.Pause(); on = false; engine.Position = want; }
            // keep within a second and a half of everyone else
            if (on && Math.Abs(engine.Position - want) > 1.5) engine.Position = want;
        }

        public void Dispose()
        {
            try { engine?.Stop(); engine?.Unload(); engine?.Dispose(); } catch { }
            engine = null;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // The private link: a Cloudflare quick tunnel (free, no account). cloudflared.exe is downloaded
    // once from Cloudflare's GitHub page into AURA's folder.
    // ---------------------------------------------------------------------------------------------
    sealed class Tunnel : IDisposable
    {
        public volatile string Url;
        public volatile string Status = "";
        Process proc;
        volatile bool closed;
        public static string Exe => Path.Combine(App.DataDir, "tools", "cloudflared.exe");
        const string Download = "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe";

        public void Start(int port)
        {
            Status = "Making the room's link…";
            new Thread(() =>
            {
                try
                {
                    if (!App.IsWindows) { Status = "Room links need Windows"; return; }
                    if (!File.Exists(Exe))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Exe));
                        var part = Exe + ".part";
                        Net.Download(Download, part, pct => Status = "Getting Cloudflare's link helper (once, about 60 MB)… " + (pct >= 0 ? pct + "%" : ""), () => closed);
                        File.Move(part, Exe);
                    }
                    if (closed) return;
                    // a helper left behind when AURA last closed without warning
                    foreach (var old in Process.GetProcessesByName("cloudflared"))
                        try { if (string.Equals(old.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) old.Kill(); } catch { }
                    Status = "Making the room's link…";
                    var psi = new ProcessStartInfo(Exe, "tunnel --no-autoupdate --url http://127.0.0.1:" + port)
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                    proc = Process.Start(psi);
                    App.Log("room: link helper started");
                    void Line(string l)
                    {
                        if (l == null) return;
                        var m = Regex.Match(l, @"https://[a-z0-9-]+\.trycloudflare\.com");
                        if (m.Success && Url == null) { Url = m.Value; Status = ""; App.Log("room: link ready"); }
                    }
                    proc.ErrorDataReceived += (s, e) => Line(e.Data);
                    proc.OutputDataReceived += (s, e) => Line(e.Data);
                    proc.BeginErrorReadLine(); proc.BeginOutputReadLine();
                    for (int i = 0; i < 60 && Url == null && !closed && !proc.HasExited; i++) Thread.Sleep(500);
                    if (Url == null && !closed) Status = "Couldn't make the room's link. Check your internet and try again.";
                }
                catch (Exception e)
                {
                    App.Log("room link: " + e.Message);
                    Status = "Couldn't make the room's link: " + e.Message;
                    try { File.Delete(Exe + ".part"); } catch { }
                }
            }) { IsBackground = true, Name = "room link" }.Start();
        }

        public void Dispose()
        {
            closed = true;
            try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
        }
    }
}
