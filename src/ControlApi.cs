using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Aura
{
    // A small local control API, for the Minecraft mod (and anything else on this PC): what's playing,
    // the library, and play / pause / next / previous / play a song. Only this PC can reach it
    // (127.0.0.1). It answers on its own threads; anything that touches the player is handed to the
    // UI thread and goes through the same calls as the player bar's buttons.
    sealed class ControlApi : IDisposable
    {
        public const int DefaultPort = 38917;
        public static bool PortOk(int p) => p >= 1024 && p <= 65535;

        readonly MainForm f;
        readonly TcpListener listener;
        readonly System.Windows.Forms.Timer tick;
        volatile bool closed;
        volatile string now = Empty(0, false, 0);              // /now, kept up to date on the UI thread
        volatile Snapshot lib;                                  // /library and the ids for /play (null: build again)

        sealed class Snapshot { public string Json; public Dictionary<string, long> Ids; }

        public int Port { get; }
        public bool Running => listener != null && !closed;
        public string Status { get; }

        // starts on the UI thread; if the port can't be used, it stays off (and says why) instead of failing
        public ControlApi(MainForm f, int port)
        {
            this.f = f;
            Port = port;
            try
            {
                listener = Listen(port);
                Status = "Running on 127.0.0.1:" + port;
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse || e.SocketErrorCode == SocketError.AccessDenied)
            {
                Status = "Port in use";
                App.Log("control api: port " + port + " in use");
                return;
            }
            catch (Exception e)
            {
                Status = "Couldn't start (" + e.Message + ")";
                App.Log("control api: " + e.Message);
                return;
            }
            f.Lib.Changed += LibraryChanged;
            // the window's own changes show in /now straight away, not only on the next tick
            f.Player.StateChanged += Refresh; f.Player.TrackChanged += Refresh; f.Player.SleepChanged += Refresh; f.Player.QueueChanged += Refresh;
            tick = new System.Windows.Forms.Timer { Interval = 250 };
            tick.Tick += (s, e) => Refresh();
            tick.Start();
            Refresh();
            new Thread(Accept) { IsBackground = true, Name = "control api" }.Start();
        }

        // turning it off and straight back on can find the port still letting go of the last requests:
        // a few quick tries (on Linux, where that lasts a minute, the port may be taken over again)
        static TcpListener Listen(int port)
        {
            for (int i = 0; ; i++)
            {
                var l = new TcpListener(IPAddress.Loopback, port);
                if (!App.IsWindows) l.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                try { l.Start(); return l; }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse && i < 3) { Thread.Sleep(100); }
            }
        }

        void LibraryChanged() { lib = null; Refresh(); }

        // what's playing, read on the UI thread (the same view the player bar shows, rooms included)
        void Refresh()
        {
            if (closed) return;
            try
            {
                var n = f.Now;
                var t = n.Track;
                var p = f.Player;
                if (t == null) { now = Empty(p.Volume, p.Shuffle, p.Repeat); return; }
                double pos = n.Pos;
                now = "{\"title\":" + Str(TitleOf(t)) + ",\"artist\":" + Str(ArtistOf(t)) + ",\"playing\":" + (n.Playing ? "true" : "false") +
                    ",\"positionMs\":" + Ms(pos) + ",\"durationMs\":" + Ms(n.Duration) +
                    ",\"volume\":" + p.Volume + ",\"shuffle\":" + (p.Shuffle ? "true" : "false") + ",\"repeat\":" + Str(RepeatName(p.Repeat)) +
                    ",\"artId\":" + Str(ArtId(n, t)) + ",\"liked\":" + (n.Fav ? "true" : "false") + ",\"sleepRemainingSec\":" + SleepLeft() +
                    ",\"lyric\":" + Str(LyricAt(n, t, pos)) + "}";
            }
            catch (Exception e) { App.Log("control api: " + e.Message); }
        }

        static string Empty(int volume, bool shuffle, int repeat) =>
            "{\"title\":\"\",\"artist\":\"\",\"playing\":false,\"positionMs\":0,\"durationMs\":0,\"volume\":" + volume + ",\"shuffle\":" + (shuffle ? "true" : "false") +
            ",\"repeat\":" + Str(RepeatName(repeat)) + ",\"artId\":\"\",\"liked\":false,\"sleepRemainingSec\":0,\"lyric\":\"\"}";

        // the cover's id: the song's id (or the room song's), "" when it has no cover; the same until the song changes
        string ArtId(NowView n, Track t)
        {
            if (n.Room) { var rs = n.RoomSong; return rs != null && (rs.Art || t.HasArt || n.Art != null) ? "room-" + rs.Qid : ""; }
            return Aura.Art.Get(t) != null || (t.HasArt && !Aura.Art.Missing(t)) ? IdOf(t) : "";
        }

        // seconds left on the sleep timer (to the end of this song when it's set to "after this song")
        int SleepLeft()
        {
            var p = f.Player;
            if (p.SleepAt != DateTime.MinValue) return Math.Max(0, (int)Math.Ceiling((p.SleepAt - DateTime.Now).TotalSeconds));
            if (p.SleepAfterSong) return Math.Max(0, (int)Math.Ceiling(p.Duration - p.Position));
            return 0;
        }

        // the lyric line at this moment, like the lyrics in the window ("" without timed lyrics, or before the first line).
        // Your own songs' lyrics are read once per song off the UI thread; a room's come from the room, as in the window.
        static readonly Regex OddSpaces = new Regex(@"[\u00A0\u2000-\u200A\u202F\u205F\u3000]", RegexOptions.Compiled);
        long lyrFor = long.MinValue;
        volatile Lyrics lyr;
        string LyricAt(NowView n, Track t, double pos)
        {
            Lyrics l;
            if (n.Room) l = n.Lyrics;
            else
            {
                if (lyrFor != t.Id)
                {
                    lyrFor = t.Id; lyr = null;
                    var tt = t; var lyrics = f.Lyrics;
                    ThreadPool.QueueUserWorkItem(_ => { try { var got = lyrics.Get(tt); if (lyrFor == tt.Id) lyr = got; } catch { } });
                }
                l = lyr;
            }
            if (l == null || !l.Timed) return "";
            int at = -1;
            for (int i = 0; i < l.Lines.Count; i++) { if (l.Lines[i].T <= pos + 0.12) at = i; else break; }
            // lyrics sites use thin and no-break spaces; plain spaces show in any font
            return at < 0 ? "" : OddSpaces.Replace(l.Lines[at].Text ?? "", " ");
        }

        // the title the player shows, without a track number in front ("01 - Song" → "Song")
        static readonly Regex Number = new Regex(@"^(?:\d{1,3}\s*[.\-–)]\s*|0\d\s+)(?=\S)", RegexOptions.Compiled);
        static string TitleOf(Track t)
        {
            var name = t.Title.Length > 0 ? t.Title : Editing.FromName(t.Path).title;
            var clean = Number.Replace(name, "").Trim();
            return clean.Length > 0 ? clean : name;
        }
        static string ArtistOf(Track t) => t.Artist.Length > 0 ? t.Artist : Editing.FromName(t.Path).artist;

        // the player's repeat (0 off, 1 all, 2 one) by name
        static string RepeatName(int r) => r == 1 ? "all" : r == 2 ? "one" : "off";

        static long Ms(double s) => double.IsNaN(s) || double.IsInfinity(s) || s < 0 ? 0 : (long)Math.Round(s * 1000);

        // a song's id: the same every time (from its file's path), so the mod can keep it
        static readonly Dictionary<string, string> idCache = new Dictionary<string, string>();
        internal static string IdOf(Track t)
        {
            var key = (t.Path ?? "").ToLowerInvariant();
            lock (idCache) if (idCache.TryGetValue(key, out var known)) return known;
            var id = Hash(key);
            lock (idCache) idCache[key] = id;
            return id;
        }
        static string Hash(string path)
        {
            using (var sha = SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(path));
                return BitConverter.ToString(h, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }

        // the library, built on the UI thread when it's asked for after a change
        Snapshot Library()
        {
            var s = lib;
            if (s != null) return s;
            s = OnUi(() =>
            {
                var ids = new Dictionary<string, long>();
                var sb = new StringBuilder("{\"tracks\":[");
                bool first = true;
                foreach (var t in f.Lib.Tracks)
                {
                    var id = IdOf(t);
                    if (ids.ContainsKey(id)) continue;
                    ids[id] = t.Id;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"id\":").Append(Str(id)).Append(",\"title\":").Append(Str(TitleOf(t))).Append(",\"artist\":").Append(Str(ArtistOf(t))).Append('}');
                }
                sb.Append("]}");
                return new Snapshot { Json = sb.ToString(), Ids = ids };
            });
            if (s != null) lib = s;
            return s;
        }

        static string TrackJson(Track t) => "{\"id\":" + Str(IdOf(t)) + ",\"title\":" + Str(TitleOf(t)) + ",\"artist\":" + Str(ArtistOf(t)) + "}";
        static string Tracks(IEnumerable<Track> list) => "[" + string.Join(",", list.Select(TrackJson)) + "]";

        // an answer worked out on the UI thread: its status and JSON (or picture)
        sealed class Res { public int Code = 200; public string Json; public byte[] Png; public bool Wait; }
        static Res Ok(string json) => new Res { Json = json };
        static Res Err(int code, string error) => new Res { Code = code, Json = "{\"error\":" + Str(error) + "}" };

        // runs on the UI thread and waits for the answer (a few seconds at most, so a request never hangs)
        T OnUi<T>(Func<T> work) where T : class
        {
            if (closed || f.IsDisposed) return null;
            T result = null;
            using (var done = new ManualResetEventSlim())
            {
                try { f.BeginInvoke(new Action(() => { try { result = work(); } catch (Exception e) { App.Log("control api: " + e.Message); } finally { done.Set(); } })); }
                catch { return null; }
                done.Wait(5000);
            }
            return result;
        }

        // the player bar's own calls, on the UI thread; the request doesn't wait for them
        void Do(Action a)
        {
            if (closed || f.IsDisposed) return;
            try { f.BeginInvoke(new Action(() => { try { a(); } catch (Exception e) { App.Log("control api: " + e.Message); } })); } catch { }
        }

        void Accept()
        {
            while (!closed)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); } catch { if (closed) return; Thread.Sleep(50); continue; }
                ThreadPool.QueueUserWorkItem(_ => { try { Serve(c); } catch (Exception e) { if (!closed) App.Log("control api: " + e.Message); } finally { try { c.Close(); } catch { } } });
            }
        }

        void Serve(TcpClient c)
        {
            c.ReceiveTimeout = 5000; c.SendTimeout = 5000;
            var ns = c.GetStream();
            var head = new MemoryStream();
            int b, n = 0;
            while ((b = ns.ReadByte()) >= 0)
            {
                head.WriteByte((byte)b);
                n = b == '\r' || b == '\n' ? n + 1 : 0;
                if (n == 4 || head.Length > 8192) break;
            }
            var first = Encoding.UTF8.GetString(head.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None)[0].Split(' ');
            if (first.Length < 2) return;
            string method = first[0].ToUpperInvariant(), target = first[1], path = target, query = "";
            int qi = target.IndexOf('?');
            if (qi >= 0) { path = target.Substring(0, qi); query = target.Substring(qi + 1); }
            path = path.TrimEnd('/');
            if (path.Length == 0) path = "/";

            if (method == "GET" && path == "/now") { Reply(ns, 200, now); return; }
            if (method == "GET" && path == "/library")
            {
                var s = Library();
                if (s == null) Reply(ns, 503, "{\"error\":\"busy\"}"); else Reply(ns, 200, s.Json);
                return;
            }
            if (method == "POST" && path == "/toggle") { Do(() => f.Now.Toggle()); Reply(ns, 200, "{\"ok\":true}"); return; }
            if (method == "POST" && path == "/next") { Do(() => f.Now.Next()); Reply(ns, 200, "{\"ok\":true}"); return; }
            if (method == "POST" && path == "/prev") { Do(() => f.Now.Prev()); Reply(ns, 200, "{\"ok\":true}"); return; }
            if ((method == "POST" || method == "GET") && path == "/play")
            {
                string id = "";
                foreach (var kv in query.Split('&'))
                {
                    int e = kv.IndexOf('=');
                    if (e > 0 && kv.Substring(0, e) == "id") id = Uri.UnescapeDataString(kv.Substring(e + 1).Replace('+', ' ')).Trim().ToLowerInvariant();
                }
                var s = Library();
                if (s == null) { Reply(ns, 503, "{\"error\":\"busy\"}"); return; }
                if (id.Length == 0 || !s.Ids.TryGetValue(id, out var trackId)) { Reply(ns, 404, "{\"error\":\"unknown id\"}"); return; }
                // like playing a song from the Songs page: the library in order, starting at that song
                Do(() =>
                {
                    var ids = f.Lib.Tracks.Select(t => t.Id).ToList();
                    int at = ids.IndexOf(trackId);
                    if (at >= 0) f.Player.PlayList(ids, at);
                });
                Reply(ns, 200, "{\"ok\":true}");
                return;
            }
            if (method == "GET" && path == "/art") { Send(ns, CoverPng()); return; }
            if (method == "POST" && path == "/seek")
            {
                if (!Args(query).TryGetValue("ms", out var mv) || !long.TryParse(mv, NumberStyles.None, CultureInfo.InvariantCulture, out var ms)) { Send(ns, Err(400, "bad request")); return; }
                Send(ns, Ui(() =>
                {
                    var n = f.Now;
                    if (n.Track == null) return Err(404, "nothing playing");
                    if (!n.CanSeek) return Err(409, "can't seek in a room");
                    n.Seek(ms / 1000.0);          // the player keeps it inside the song
                    Refresh();
                    return Ok("{\"ok\":true,\"positionMs\":" + Ms(f.Player.Position) + "}");
                }));
                return;
            }
            if (method == "GET" && path == "/playlists")
            {
                Send(ns, Ui(() => Ok("{\"playlists\":[" + string.Join(",", f.Lib.Playlists.Select(pl =>
                    "{\"id\":" + Str(pl.Id.ToString(CultureInfo.InvariantCulture)) + ",\"name\":" + Str(pl.Name) + ",\"count\":" + pl.Items.Count(id => f.Lib.Get(id) != null) + "}")) + "]}")));
                return;
            }
            if (method == "GET" && path == "/playlist")
            {
                var pid = Args(query).TryGetValue("id", out var pv) ? pv : "";
                Send(ns, Ui(() =>
                {
                    var pl = PlaylistById(pid);
                    if (pl == null) return Err(404, "unknown id");
                    return Ok("{\"id\":" + Str(pid) + ",\"name\":" + Str(pl.Name) + ",\"tracks\":" + Tracks(pl.Items.Select(f.Lib.Get).Where(t => t != null)) + "}");
                }));
                return;
            }
            if (method == "POST" && path == "/playlist/play")
            {
                var pid = Args(query).TryGetValue("id", out var pv) ? pv : "";
                Send(ns, Ui(() =>
                {
                    var pl = PlaylistById(pid);
                    if (pl == null) return Err(404, "unknown id");
                    // like the playlist page's Play: from its first song (the player shuffles the rest when shuffle is on)
                    var ids = pl.Items.Where(id => f.Lib.Get(id) != null).ToList();
                    if (ids.Count > 0) f.Player.PlayList(ids, 0);
                    Refresh();
                    return Ok("{\"ok\":true}");
                }));
                return;
            }
            if (method == "GET" && path == "/recent")
            {
                // the History page's list (a song goes in once it has played long enough to count), newest first, each song once
                Send(ns, Ui(() =>
                {
                    var seen = new HashSet<long>();
                    var list = f.Lib.History(2000).Select(h => h.t).Where(t => seen.Add(t.Id)).Take(50);
                    return Ok("{\"tracks\":" + Tracks(list) + "}");
                }));
                return;
            }
            if (method == "POST" && path == "/like")
            {
                Send(ns, Ui(() =>
                {
                    var n = f.Now;
                    if (n.Track == null) return Err(404, "nothing playing");
                    n.ToggleFav();              // the heart's own call (in a room: your copy, saved first if you don't have it)
                    f.Bar.Invalidate(); f.Page?.Invalidate();
                    Refresh();
                    return Ok("{\"ok\":true,\"liked\":" + (n.Fav ? "true" : "false") + "}");
                }));
                return;
            }
            if (method == "POST" && path == "/sleep")
            {
                if (!Args(query).TryGetValue("minutes", out var mv) || !int.TryParse(mv, NumberStyles.None, CultureInfo.InvariantCulture, out var min) || min > 480) { Send(ns, Err(400, "bad request")); return; }
                Send(ns, Ui(() =>
                {
                    f.Player.SetSleep(min);      // the moon button's own call: 0 turns it off; the last seconds fade out
                    f.Bar.Invalidate();
                    Refresh();
                    return Ok("{\"ok\":true,\"sleepRemainingSec\":" + SleepLeft() + "}");
                }));
                return;
            }
            if (method == "GET" && path == "/queue") { Send(ns, Ui(() => Ok("{\"tracks\":" + Tracks(UpNext(20)) + "}"))); return; }
            if (method == "POST" && path == "/queue/add")
            {
                var id = Args(query).TryGetValue("id", out var iv) ? iv.ToLowerInvariant() : "";
                var snap = Library();
                if (snap == null) { Send(ns, Err(503, "busy")); return; }
                if (!snap.Ids.TryGetValue(id, out var trackId)) { Send(ns, Err(404, "unknown id")); return; }
                Send(ns, Ui(() =>
                {
                    var p = f.Player;
                    bool idle = p.Current == null;
                    p.PlayNext(new[] { trackId });       // the menu's "Play next"
                    if (!idle) { if (addedTo != p.Queue) { addedTo = p.Queue; added.Clear(); } added.Add(p.Queue.Count - 1); }
                    Refresh();
                    return Ok("{\"ok\":true}");
                }));
                return;
            }
            if (method == "POST" && path == "/queue/clear")
            {
                Send(ns, Ui(() =>
                {
                    var p = f.Player;
                    // only the songs this API added, while that queue is still the one playing; the rest of Up next stays
                    if (addedTo == p.Queue)
                        for (int k = p.Order.Count - 1 - (p.Pos + 1); k >= 0; k--)
                            if (added.Contains(p.Order[p.Pos + 1 + k])) p.RemoveUpNext(k);
                    added.Clear(); addedTo = null;
                    return Ok("{\"ok\":true}");
                }));
                return;
            }
            // volume, shuffle and repeat: the same calls as the player bar's slider and buttons (and Ctrl+Up / Down),
            // made on the UI thread; the answer is the new value
            if (method == "POST" && path == "/volume")
            {
                var a = Args(query);
                int? level = null, delta = null;
                if (a.TryGetValue("level", out var lv)) { if (!int.TryParse(lv, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)) { Reply(ns, 400, "{\"error\":\"bad request\"}"); return; } level = x; }
                else if (a.TryGetValue("delta", out var dv)) { if (!int.TryParse(dv, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)) { Reply(ns, 400, "{\"error\":\"bad request\"}"); return; } delta = x; }
                else { Reply(ns, 400, "{\"error\":\"bad request\"}"); return; }
                var json = OnUi(() =>
                {
                    var p = f.Player;
                    long want = level ?? (long)p.Volume + delta.Value;
                    p.Volume = (int)Math.Max(0, Math.Min(100, want));
                    f.Bar.Invalidate();
                    Refresh();
                    return "{\"ok\":true,\"volume\":" + p.Volume + "}";
                });
                if (json == null) Reply(ns, 503, "{\"error\":\"busy\"}"); else Reply(ns, 200, json);
                return;
            }
            if (method == "POST" && path == "/shuffle")
            {
                var json = OnUi(() =>
                {
                    var p = f.Player;
                    p.SetShuffle(!p.Shuffle);
                    Refresh();
                    return "{\"ok\":true,\"shuffle\":" + (p.Shuffle ? "true" : "false") + "}";
                });
                if (json == null) Reply(ns, 503, "{\"error\":\"busy\"}"); else Reply(ns, 200, json);
                return;
            }
            if (method == "POST" && path == "/repeat")
            {
                var json = OnUi(() =>
                {
                    var p = f.Player;
                    p.CycleRepeat();
                    Refresh();
                    return "{\"ok\":true,\"repeat\":" + Str(RepeatName(p.Repeat)) + "}";
                });
                if (json == null) Reply(ns, 503, "{\"error\":\"busy\"}"); else Reply(ns, 200, json);
                return;
            }
            Reply(ns, 404, "{\"error\":\"not found\"}");
        }

        static Dictionary<string, string> Args(string query)
        {
            var a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in query.Split('&'))
            {
                int e = kv.IndexOf('=');
                if (e > 0) a[Uri.UnescapeDataString(kv.Substring(0, e))] = Uri.UnescapeDataString(kv.Substring(e + 1).Replace('+', ' ')).Trim();
            }
            return a;
        }

        Res Ui(Func<Res> work) => OnUi(work) ?? Err(503, "busy");

        static void Send(Stream s, Res r)
        {
            if (r.Png != null) ReplyBytes(s, 200, "image/png", r.Png);
            else Reply(s, r.Code, r.Json);
        }

        Playlist PlaylistById(string id) => long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? f.Lib.Playlists.FirstOrDefault(p => p.Id == n) : null;

        // songs added with /queue/add: their places in the player's queue (forgotten when a new queue starts)
        List<long> addedTo;
        readonly HashSet<int> added = new HashSet<int>();

        // what plays after this song, the way the player goes on: the rest of the order, then (repeat all) from the start
        // again; with repeat one it's this song again. (When repeat all wraps with shuffle on, the player reshuffles then.)
        List<Track> UpNext(int max)
        {
            var p = f.Player;
            var list = new List<Track>();
            if (p.Current == null || p.Pos < 0) return list;
            if (p.Repeat == 2) { list.Add(p.Current); return list; }
            var order = p.Order;
            for (int i = p.Pos + 1; i < order.Count && list.Count < max; i++) Add(order[i]);
            if (p.Repeat == 1) for (int i = 0; i <= p.Pos && i < order.Count && list.Count < max; i++) Add(order[i]);
            return list;
            void Add(int qi) { if (qi >= 0 && qi < p.Queue.Count && f.Lib.Get(p.Queue[qi]) is Track t) list.Add(t); }
        }

        // the cover the window shows, as a PNG no bigger than 128 x 128, made once per song
        readonly Dictionary<string, byte[]> pngs = new Dictionary<string, byte[]>();
        Res CoverPng()
        {
            // a cover that's still being read waits a moment (the window asks for it the same way)
            for (int tries = 0; tries < 25; tries++)
            {
                var r = Ui(() =>
                {
                    var n = f.Now;
                    var t = n.Track;
                    if (t == null) return Err(404, "no art");
                    var id = ArtId(n, t);
                    if (id.Length == 0) return Err(404, "no art");
                    lock (pngs) if (pngs.TryGetValue(id, out var have)) return new Res { Png = have };
                    var img = n.Art;
                    if (img == null) return n.Room || !Aura.Art.Missing(t) ? new Res { Wait = true } : Err(404, "no art");
                    var png = Png128(img);
                    lock (pngs) { if (pngs.Count > 64) pngs.Clear(); pngs[id] = png; }
                    return new Res { Png = png };
                });
                if (!r.Wait) return r;
                Thread.Sleep(100);
            }
            return Err(404, "no art");
        }

        static byte[] Png128(System.Drawing.Image img)
        {
            double k = Math.Min(1.0, 128.0 / Math.Max(img.Width, img.Height));     // fits in 128 x 128, never bigger than it is
            int w = Math.Max(1, (int)Math.Round(img.Width * k)), h = Math.Max(1, (int)Math.Round(img.Height * k));
            using (var b = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(b))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(img, new System.Drawing.Rectangle(0, 0, w, h));
                }
                using (var ms = new MemoryStream()) { b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return ms.ToArray(); }
            }
        }

        static void ReplyBytes(Stream s, int code, string type, byte[] data)
        {
            var hdr = "HTTP/1.1 " + code + " OK\r\nContent-Type: " + type + "\r\nContent-Length: " + data.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(hdr);
            s.Write(hb, 0, hb.Length); s.Write(data, 0, data.Length); s.Flush();
        }

        static void Reply(Stream s, int code, string json)
        {
            var data = Encoding.UTF8.GetBytes(json);
            var reason = code == 200 ? "OK" : code == 404 ? "Not Found" : code == 400 ? "Bad Request" : code == 409 ? "Conflict" : "Error";
            var hdr = "HTTP/1.1 " + code + " " + reason + "\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " + data.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(hdr);
            s.Write(hb, 0, hb.Length); s.Write(data, 0, data.Length); s.Flush();
        }

        static string Str(string v)
        {
            var sb = new StringBuilder("\"");
            foreach (var ch in v ?? "")
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else sb.Append(ch);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            tick?.Stop(); tick?.Dispose();
            if (listener != null)
            {
                f.Lib.Changed -= LibraryChanged;
                f.Player.StateChanged -= Refresh; f.Player.TrackChanged -= Refresh; f.Player.SleepChanged -= Refresh; f.Player.QueueChanged -= Refresh;
                try { listener.Stop(); } catch { }
            }
        }
    }
}
