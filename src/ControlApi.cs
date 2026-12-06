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
        volatile string now = Now("", "", false, 0, 0, 0, false, 0);   // /now, kept up to date on the UI thread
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

        void LibraryChanged() => lib = null;

        // what's playing, read on the UI thread (the same view the player bar shows, rooms included)
        void Refresh()
        {
            if (closed) return;
            try
            {
                var n = f.Now;
                var t = n.Track;
                var p = f.Player;
                now = t == null ? Now("", "", false, 0, 0, p.Volume, p.Shuffle, p.Repeat) : Now(TitleOf(t), ArtistOf(t), n.Playing, n.Pos, n.Duration, p.Volume, p.Shuffle, p.Repeat);
            }
            catch { }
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

        static string Now(string title, string artist, bool playing, double pos, double dur, int volume, bool shuffle, int repeat) =>
            "{\"title\":" + Str(title) + ",\"artist\":" + Str(artist) + ",\"playing\":" + (playing ? "true" : "false") +
            ",\"positionMs\":" + Ms(pos) + ",\"durationMs\":" + Ms(dur) +
            ",\"volume\":" + volume + ",\"shuffle\":" + (shuffle ? "true" : "false") + ",\"repeat\":" + Str(RepeatName(repeat)) + "}";

        // the player's repeat (0 off, 1 all, 2 one) by name
        static string RepeatName(int r) => r == 1 ? "all" : r == 2 ? "one" : "off";

        static long Ms(double s) => double.IsNaN(s) || double.IsInfinity(s) || s < 0 ? 0 : (long)Math.Round(s * 1000);

        // a song's id: the same every time (from its file's path), so the mod can keep it
        static string IdOf(Track t)
        {
            using (var sha = SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes((t.Path ?? "").ToLowerInvariant()));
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

        static void Reply(Stream s, int code, string json)
        {
            var data = Encoding.UTF8.GetBytes(json);
            var reason = code == 200 ? "OK" : code == 404 ? "Not Found" : code == 400 ? "Bad Request" : "Error";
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
                try { listener.Stop(); } catch { }
            }
        }
    }
}
