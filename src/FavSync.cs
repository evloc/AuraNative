using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Aura
{
    // AURA sync between your devices (this PC, your iPhone, other PCs): favorites, play counts,
    // playlists and smart playlists — and "Send to iPhone" (SongSender.cs). The apps leave each other
    // small notes on ntfy.sh (the free message board rooms use for their codes), under a name only
    // they know. Every note is locked with a key only your devices have (AES-256 + HMAC-SHA256):
    // ntfy.sh — or anyone else — sees scrambled text, and a note that was changed or wasn't made with
    // the key is thrown away. Nothing on this PC listens for connections for the sync.
    //
    // The key comes from your AURA name and password (sign in with the same on every device; worked out
    // slowly on purpose, so guessing passwords is slow too), or from pairing with a code (0.5.14's way).
    // The phone's iphone/src/lib/syncCore.ts does exactly the same — keep them in step.
    static class SyncLock
    {
        static readonly Encoding U = new UTF8Encoding(false);

        // ---- which song is which: title + main artist, ignoring case, accents, curly quotes, "feat."
        public static string NormText(string s)
        {
            s = (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var b = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                if (c >= '\u0300' && c <= '\u036f') continue;
                b.Append(c == '\u2018' || c == '\u2019' || c == '`' || c == '\u00b4' ? '\'' : c == '\u201c' || c == '\u201d' ? '"' : c);
            }
            return System.Text.RegularExpressions.Regex.Replace(b.ToString(), @"\s+", " ").Trim();
        }

        static readonly string[] Seps = { ",", "&", "/", ";", " feat. ", " feat ", " ft. ", " ft ", " featuring ", " with " };
        public static string MainArtist(string artist)
        {
            var a = " " + NormText(artist) + " ";
            int cut = a.Length;
            foreach (var s in Seps) { int i = a.IndexOf(s, 1, StringComparison.Ordinal); if (i > 0 && i < cut) cut = i; }
            var m = a.Substring(0, cut).Trim();
            return m.Length > 0 ? m : "unknown artist";
        }

        public static string Key(string title, string artist)
        {
            using (var h = SHA256.Create()) return Hex(h.ComputeHash(U.GetBytes(NormText(title) + "\n" + MainArtist(artist)))).Substring(0, 16);
        }

        // fingerprints are worked out once per song (and again if its title or artist changes)
        static readonly Dictionary<long, (string name, string artist, string key)> keys = new Dictionary<long, (string, string, string)>();
        public static string KeyOf(Track t)
        {
            lock (keys)
            {
                if (keys.TryGetValue(t.Id, out var k) && k.name == t.Name && k.artist == t.Artist) return k.key;
                var key = Key(t.Name, t.Artist);
                keys[t.Id] = (t.Name, t.Artist, key);
                return key;
            }
        }

        public static string Hex(byte[] b) => string.Concat(b.Select(x => x.ToString("x2")));
        public static string ShortHash(string s) { using (var h = SHA256.Create()) return Hex(h.ComputeHash(U.GetBytes(s))).Substring(0, 16); }
        public static string MonthOf(double unixSeconds) => DateTimeOffset.FromUnixTimeMilliseconds((long)(unixSeconds * 1000)).LocalDateTime.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

        static byte[] Derive(byte[] secret, string label) { using (var h = new HMACSHA256(secret)) return h.ComputeHash(U.GetBytes(label)); }
        public static string Topic(byte[] secret) => "aura-sync-" + Hex(Derive(secret, "aura sync topic")).Substring(0, 32);

        public static string Seal(byte[] secret, string json)
        {
            var iv = Random(16);
            byte[] ct;
            using (var aes = new AesCryptoServiceProvider { KeySize = 256, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7, Key = Derive(secret, "aura sync enc"), IV = iv })
            using (var e = aes.CreateEncryptor()) { var pt = U.GetBytes(json); ct = e.TransformFinalBlock(pt, 0, pt.Length); }
            var body = iv.Concat(ct).ToArray();
            byte[] tag;
            using (var h = new HMACSHA256(Derive(secret, "aura sync mac"))) tag = h.ComputeHash(U.GetBytes("v1").Concat(body).ToArray());
            return "v1." + Convert.ToBase64String(body.Concat(tag).ToArray());
        }

        // the note's text, or null if it isn't one of ours (wrong key, changed, or not a note at all)
        public static string Open(byte[] secret, string text)
        {
            try
            {
                if (text == null || !text.StartsWith("v1.")) return null;
                var all = Convert.FromBase64String(text.Substring(3).Trim());
                if (all.Length < 16 + 16 + 32) return null;
                var body = all.Take(all.Length - 32).ToArray();
                var tag = all.Skip(all.Length - 32).ToArray();
                byte[] want;
                using (var h = new HMACSHA256(Derive(secret, "aura sync mac"))) want = h.ComputeHash(U.GetBytes("v1").Concat(body).ToArray());
                int d = 0; for (int i = 0; i < 32; i++) d |= tag[i] ^ want[i];
                if (d != 0) return null;
                using (var aes = new AesCryptoServiceProvider { KeySize = 256, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7, Key = Derive(secret, "aura sync enc"), IV = body.Take(16).ToArray() })
                using (var dd = aes.CreateDecryptor()) return U.GetString(dd.TransformFinalBlock(body, 16, body.Length - 16));
            }
            catch { return null; }
        }

        // ntfy.sh takes notes up to 4 KB: a longer locked note goes in parts ("p1.<id>.<i>.<n>.<piece>")
        public const int MaxNote = 3800;
        public static List<string> Split(string sealedText)
        {
            if (sealedText.Length <= MaxNote) return new List<string> { sealedText };
            string id = Hex(Random(6)); int size = MaxNote - 40, n = (sealedText.Length + size - 1) / size;
            var out_ = new List<string>();
            for (int i = 0; i < n; i++) out_.Add("p1." + id + "." + i + "." + n + "." + sealedText.Substring(i * size, Math.Min(size, sealedText.Length - i * size)));
            return out_;
        }

        public static byte[] Random(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }

        // ---- signing in: your AURA name and password make the key (the same on every device)
        public const int Iterations = 100000;
        public static string AccountName(string s) => System.Text.RegularExpressions.Regex.Replace((s ?? "").Trim().ToLowerInvariant(), @"\s+", " ");
        public static string AccountProblem(string name, string password)
        {
            if (AccountName(name).Length < 3) return "Pick a name with at least 3 letters";
            if ((password ?? "").Length < 8) return "The password needs at least 8 characters";
            return null;
        }
        public static byte[] AccountKey(string name, string password)
        {
            using (var k = new Rfc2898DeriveBytes(U.GetBytes(password ?? ""), U.GetBytes("aura account v1|" + AccountName(name)), Iterations, HashAlgorithmName.SHA256))
                return k.GetBytes(32);
        }

        // ---- the pairing code (0.5.14's way)
        public const string Abc = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        public static string NewCode() => new string(Random(10).Select(x => Abc[x % Abc.Length]).ToArray());
        public static string ShowCode(string c) => c == null || c.Length != 10 ? c : c.Substring(0, 4) + "-" + c.Substring(4, 4) + "-" + c.Substring(8);
        public static byte[] PairSecret(string code) { using (var h = SHA256.Create()) return h.ComputeHash(U.GetBytes("aura pair v1|" + code)); }

        // a playlist's fingerprint list after you change it here: the songs you see, in your order, plus
        // the ones this device doesn't have (kept, so syncing never drops them)
        public static List<string> KeepHidden(List<string> stored, List<string> visible, HashSet<string> here)
        {
            stored = stored ?? new List<string>();
            var shownBefore = stored.Where(here.Contains).ToList();
            if (shownBefore.SequenceEqual(visible)) return stored;
            var hidden = stored.Where(h => !here.Contains(h) && !visible.Contains(h));
            return visible.Concat(hidden).ToList();
        }
    }

    // parts of long notes, put back together
    sealed class Assembler
    {
        readonly Dictionary<string, (int n, Dictionary<int, string> got, long at)> parts = new Dictionary<string, (int, Dictionary<int, string>, long)>();
        static readonly System.Text.RegularExpressions.Regex P = new System.Text.RegularExpressions.Regex(@"^p1\.([0-9a-f]{12})\.(\d+)\.(\d+)\.([\s\S]*)$");
        public string Add(string text, long now)
        {
            if (text.StartsWith("v1.")) return text;
            var m = P.Match(text);
            if (!m.Success) return null;
            string id = m.Groups[1].Value; int i = int.Parse(m.Groups[2].Value), n = int.Parse(m.Groups[3].Value);
            if (n < 2 || n > 200 || i >= n) return null;
            foreach (var k in parts.Where(kv => now - kv.Value.at > 3600000).Select(kv => kv.Key).ToList()) parts.Remove(k);
            if (!parts.TryGetValue(id, out var p)) parts[id] = p = (n, new Dictionary<int, string>(), now);
            if (p.n != n) return null;
            p.got[i] = m.Groups[4].Value;
            if (p.got.Count < n) return null;
            parts.Remove(id);
            return string.Concat(Enumerable.Range(0, n).Select(k => p.got.TryGetValue(k, out var s) ? s : ""));
        }
    }

    [DataContract] sealed class SyncItem { [DataMember(Name = "h")] public string H = ""; [DataMember(Name = "l")] public int L; [DataMember(Name = "t")] public long T; }
    [DataContract]
    sealed class PlayItem
    {
        [DataMember(Name = "h")] public string H = "";
        [DataMember(Name = "m")] public string M = "";
        [DataMember(Name = "n")] public int N;
        [DataMember(Name = "t")] public long T;
        [DataMember(Name = "ti", EmitDefaultValue = false)] public string Ti;
        [DataMember(Name = "ar", EmitDefaultValue = false)] public string Ar;
        [DataMember(Name = "d", EmitDefaultValue = false)] public double D;
    }
    [DataContract] sealed class RuleDef { [DataMember(Name = "f")] public string F = ""; [DataMember(Name = "o")] public string O = ""; [DataMember(Name = "v")] public string V = ""; }
    [DataContract]
    sealed class SmartDef
    {
        [DataMember(Name = "any")] public bool Any;
        [DataMember(Name = "sort")] public string Sort = "added";
        [DataMember(Name = "limit")] public int Limit;
        [DataMember(Name = "rules")] public List<RuleDef> Rules = new List<RuleDef>();
    }
    [DataContract]
    sealed class ListItem
    {
        [DataMember(Name = "id")] public string Id = "";
        [DataMember(Name = "name")] public string Name = "";
        [DataMember(Name = "keys")] public List<string> Keys = new List<string>();
        [DataMember(Name = "t")] public long T;
        [DataMember(Name = "del", EmitDefaultValue = false)] public int Del;
        [DataMember(Name = "smart", EmitDefaultValue = false)] public SmartDef Smart;
        public string Adopt;    // (not sent) the same list made here before signing in
    }
    [DataContract]
    sealed class OfferSong
    {
        [DataMember(Name = "f")] public string F = "";
        [DataMember(Name = "h")] public string H = "";
        [DataMember(Name = "name")] public string Name = "";
        [DataMember(Name = "title")] public string Title = "";
        [DataMember(Name = "artist")] public string Artist = "";
        [DataMember(Name = "album", EmitDefaultValue = false)] public string Album;
        [DataMember(Name = "size")] public long Size;
        [DataMember(Name = "sha")] public string Sha = "";
        [DataMember(Name = "ext")] public string Ext = "";
    }
    [DataContract]
    sealed class OfferMsg
    {
        [DataMember(Name = "id")] public string Id = "";
        [DataMember(Name = "songs")] public List<OfferSong> Songs = new List<OfferSong>();
        [DataMember(Name = "lan")] public List<string> Lan = new List<string>();
        [DataMember(Name = "net", EmitDefaultValue = false)] public string Net;
        [DataMember(Name = "token")] public string Token = "";
    }

    [DataContract]
    sealed class SyncMsg
    {
        [DataMember(Name = "k")] public string K = "";
        [DataMember(Name = "from", EmitDefaultValue = false)] public string From;
        [DataMember(Name = "dev", EmitDefaultValue = false)] public string Dev;
        [DataMember(Name = "id", EmitDefaultValue = false)] public string Id;
        [DataMember(Name = "secret", EmitDefaultValue = false)] public string Secret;
        [DataMember(Name = "name", EmitDefaultValue = false)] public string Name;
        [DataMember(Name = "kind", EmitDefaultValue = false)] public string Kind;
        [DataMember(Name = "to", EmitDefaultValue = false)] public string To;
        [DataMember(Name = "full", EmitDefaultValue = false)] public bool Full;
        [DataMember(Name = "part", EmitDefaultValue = false)] public int Part;
        [DataMember(Name = "of", EmitDefaultValue = false)] public int Of;
        [DataMember(Name = "items", EmitDefaultValue = false)] public List<SyncItem> Items;
        [DataMember(Name = "plays", EmitDefaultValue = false)] public List<PlayItem> Plays;
        [DataMember(Name = "lists", EmitDefaultValue = false)] public List<ListItem> Lists;
        [DataMember(Name = "offer", EmitDefaultValue = false)] public OfferMsg Offer;
        [DataMember(Name = "lyrics", EmitDefaultValue = false)] public LyricTransfer Lyrics;
        [DataMember(Name = "done", EmitDefaultValue = false)] public List<string> Done;
        [DataMember(Name = "failed", EmitDefaultValue = false)] public List<string> Failed;
    }

    [DataContract] sealed class PeerItem { [DataMember] public string Id = "", Name = "", Kind = ""; [DataMember] public long Seen; }
    [DataContract] sealed class RemoteItem { [DataMember] public string Dev = "", Hm = ""; [DataMember] public int N; [DataMember] public long T; }
    [DataContract] sealed class NameItem { [DataMember] public string H = "", Ti = "", Ar = ""; [DataMember] public double D; }
    [DataContract] sealed class SentItem { [DataMember] public string K = ""; [DataMember] public int N; }
    [DataContract] sealed class ListState { [DataMember] public string Id = "", Hash = ""; [DataMember] public long T; [DataMember] public int Del; }
    [DataContract] sealed class PlLink { [DataMember] public long Local; [DataMember] public string Id = ""; [DataMember] public List<string> Keys = new List<string>(); }

    // what's kept in favsync.json (the key itself is locked to this Windows account with DPAPI)
    [DataContract]
    sealed class SyncFile
    {
        [DataMember] public string Secret = "";
        [DataMember] public bool Locked;
        [DataMember] public string Account = "";
        [DataMember] public string Me = "";
        [DataMember] public string Peer = "";
        [DataMember] public string Since = "12h";
        [DataMember] public List<SyncItem> Map = new List<SyncItem>();
        [DataMember] public long LastFull, LastSync, LastPlays, LastAsk;
        [DataMember] public List<string> Dirty = new List<string>();
        [DataMember] public List<PeerItem> Peers = new List<PeerItem>();
        [DataMember] public List<RemoteItem> Remote = new List<RemoteItem>();
        [DataMember] public List<NameItem> Names = new List<NameItem>();
        [DataMember] public List<SentItem> SentPlays = new List<SentItem>();
        [DataMember] public List<ListState> Lists = new List<ListState>();
        [DataMember] public List<PlLink> PlMap = new List<PlLink>();
        [DataMember] public bool SeedLists;
    }

    sealed class FavSync : IDisposable
    {
        public static string Server => (Environment.GetEnvironmentVariable("AURA_SYNC_SERVER") ?? RoomCode.Server).TrimEnd('/');
        public const int PerNote = 55;
        public static long FullEvery = 11 * 3600 * 1000L;
        public static long PlaysEvery = 10 * 60 * 1000L;
        public static long AskEvery = 30 * 60 * 1000L;
        public static int Every = 20000;

        readonly Library lib;
        readonly Action<Action> onUi;           // runs on the window's thread (later)
        readonly Func<Func<object>, object> onUiWait;   // runs on the window's thread and waits
        readonly Func<List<SmartList>> smartLists;
        readonly Action smartChanged;
        readonly string file, myName;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread loop, stream;
        volatile bool stop;
        SyncFile st;
        byte[] secret;
        readonly Dictionary<string, SyncItem> map = new Dictionary<string, SyncItem>();
        readonly Dictionary<string, Dictionary<string, (int n, long t)>> remote = new Dictionary<string, Dictionary<string, (int, long)>>();
        readonly Dictionary<string, NameItem> names = new Dictionary<string, NameItem>();
        readonly Dictionary<string, int> sentPlays = new Dictionary<string, int>();
        readonly Dictionary<string, ListState> lists = new Dictionary<string, ListState>();
        readonly Dictionary<string, PeerItem> peers = new Dictionary<string, PeerItem>();
        readonly Assembler asm = new Assembler();
        readonly ConcurrentQueue<(string id, string text)> inbox = new ConcurrentQueue<(string, string)>();
        bool applying, pendingFull, askedThisRun;
        int lastCount = -1;
        object lastTracks;

        // pairing with a code (0.5.14's way)
        public string PairCode { get; private set; }
        long pairUntil;
        string askedBy, askedId;                // the phone waiting for Allow
        public string Asking => askedBy;
        volatile bool answering;
        public volatile string PairError;

        public event Action Changed;            // for the window (on its thread)
        public event Action<string, LyricTransfer> LyricsReceived;
        // A fresh session starts on sign-in, pairing or disconnect. Dialogs opened
        // under an old session must not be able to send to a new one.
        public object Session => st;
        public event Action<string, string, List<string>, List<string>> Got;     // a phone got songs: (from, offer id, done, failed)
        public bool Paired => secret != null;
        public string Account => st.Account ?? "";
        public string Peer => st.Peer;
        public long LastSync => st.LastSync;
        public string Me => st.Me;
        public volatile string Error;
        public volatile bool Busy, Live, SigningIn;
        public int Count { get { lock (gate) return map.Values.Count(x => x.L == 1); } }
        public List<PeerItem> Peers { get { lock (gate) return peers.Values.OrderByDescending(p => p.Seen).ToList(); } }
        public List<PeerItem> Phones => Peers.Where(p => p.Kind == "iphone").ToList();

        public static long NowMs => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;

        public FavSync(Library lib, string dataDir, string myName, Action<Action> onUi, Func<Func<object>, object> onUiWait = null, Func<List<SmartList>> smartLists = null, Action smartChanged = null)
        {
            this.lib = lib; this.onUi = onUi; this.myName = string.IsNullOrWhiteSpace(myName) ? Environment.MachineName : myName;
            this.onUiWait = onUiWait ?? (f => f());
            this.smartLists = smartLists ?? (() => new List<SmartList>());
            this.smartChanged = smartChanged ?? (() => { });
            file = Path.Combine(dataDir, "favsync.json");
            st = Load();
            if (st.Secret.Length > 0) secret = Unlock(st.Secret, st.Locked);
            Unpack();
            lib.FavChanged += LocalChange;
            // new songs (a scan), or the library read again: hearts and other devices' plays go on
            lib.Changed += () => { int n = lib.Tracks.Count; if (Paired && (n != lastCount || !ReferenceEquals(lib.Tracks, lastTracks))) { lastCount = n; lastTracks = lib.Tracks; onUi(CatchUp); } };
            loop = new Thread(Run) { IsBackground = true, Name = "sync" };
            loop.Start();
            stream = new Thread(Listen) { IsBackground = true, Name = "sync (listening)" };
            stream.Start();
        }

        void Unpack()
        {
            map.Clear(); remote.Clear(); names.Clear(); sentPlays.Clear(); lists.Clear(); peers.Clear();
            foreach (var i in st.Map) if (i.H != null && i.H.Length == 16) map[i.H] = i;
            foreach (var r in st.Remote) { if (!remote.TryGetValue(r.Dev, out var d)) remote[r.Dev] = d = new Dictionary<string, (int, long)>(); d[r.Hm] = (r.N, r.T); }
            foreach (var n in st.Names) names[n.H] = n;
            foreach (var s in st.SentPlays) sentPlays[s.K] = s.N;
            foreach (var l in st.Lists) lists[l.Id] = l;
            foreach (var p in st.Peers) peers[p.Id] = p;
        }

        // ---- your hearts here
        void LocalChange(Track t, bool on)
        {
            if (applying || !Paired) return;
            var h = SyncLock.KeyOf(t);
            lock (gate)
            {
                map[h] = new SyncItem { H = h, L = on ? 1 : 0, T = NowMs };
                if (!st.Dirty.Contains(h)) st.Dirty.Add(h);
                Save();
            }
            wake.Set();
        }

        // a playlist or smart playlist changed here: sent a few seconds from now
        public void ListsChanged() { if (Paired) ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(3000); wake.Set(); }); }

        Dictionary<string, List<Track>> ByKey()
        {
            var d = new Dictionary<string, List<Track>>();
            foreach (var t in lib.Tracks) { var k = SyncLock.KeyOf(t); if (!d.TryGetValue(k, out var l)) d[k] = l = new List<Track>(); l.Add(t); }
            return d;
        }

        // set hearts here to what sync decided (on the window's thread)
        void Apply(Dictionary<string, bool> want)
        {
            if (want.Count == 0) return;
            var by = ByKey();
            applying = true;
            try
            {
                foreach (var kv in want)
                    if (by.TryGetValue(kv.Key, out var ts))
                        foreach (var t in ts) if (t.Fav != kv.Value) lib.SetFav(t, kv.Value);
            }
            finally { applying = false; }
        }

        // other devices' plays, added up (for these songs, or all)
        Dictionary<string, (int n, long t)> RemoteTotals(IEnumerable<string> only = null)
        {
            var want = only == null ? null : new HashSet<string>(only);
            var tot = new Dictionary<string, (int n, long t)>();
            lock (gate)
                foreach (var dev in remote)
                {
                    if (dev.Key == st.Me) continue;
                    foreach (var kv in dev.Value)
                    {
                        int bar = kv.Key.IndexOf('|');
                        if (bar < 0 || bar != kv.Key.Length - 1) continue;      // all-time counters only ("h|")
                        var h = kv.Key.Substring(0, bar);
                        if (want != null && !want.Contains(h)) continue;
                        tot.TryGetValue(h, out var x);
                        tot[h] = (x.n + kv.Value.n, Math.Max(x.t, kv.Value.t));
                    }
                }
            if (want != null) foreach (var h in want) if (!tot.ContainsKey(h)) tot[h] = (0, 0);
            return tot;
        }

        // plays by month on other devices (for Stats): fingerprint → month → plays, and their names
        public Dictionary<string, Dictionary<string, int>> RemoteMonths()
        {
            var out_ = new Dictionary<string, Dictionary<string, int>>();
            lock (gate)
                foreach (var dev in remote)
                {
                    if (dev.Key == st.Me) continue;
                    foreach (var kv in dev.Value)
                    {
                        int bar = kv.Key.IndexOf('|');
                        if (bar < 0 || bar == kv.Key.Length - 1) continue;
                        string h = kv.Key.Substring(0, bar), m = kv.Key.Substring(bar + 1);
                        if (!out_.TryGetValue(h, out var mm)) out_[h] = mm = new Dictionary<string, int>();
                        mm.TryGetValue(m, out var n); mm[m] = n + kv.Value.n;
                    }
                }
            return out_;
        }
        public NameItem NameOf(string h) { lock (gate) return names.TryGetValue(h, out var n) ? n : null; }

        void ApplyPlays(Dictionary<string, (int n, long t)> totals)
        {
            if (totals.Count == 0) return;
            var seen = new HashSet<string>();
            foreach (var t in lib.Tracks)
            {
                var h = SyncLock.KeyOf(t);
                if (!totals.TryGetValue(h, out var x)) continue;
                // one copy of a song carries the other devices' plays
                lib.SetRemotePlays(t, seen.Add(h) ? x.n : 0, x.t / 1000.0);
            }
        }

        // songs that arrived later (a scan): their hearts and other devices' plays go on now
        public void CatchUp()
        {
            if (!Paired) return;
            var by = ByKey();
            var want = new Dictionary<string, bool>();
            lock (gate)
                foreach (var i in map.Values)
                    if (by.TryGetValue(i.H, out var ts) && ts.Any(t => t.Fav != (i.L == 1)) && (i.T > 1 || i.L == 1)) want[i.H] = i.L == 1;
            Apply(want);
            ApplyPlays(RemoteTotals());
        }

        // favorites here when joining count as liked "long ago", so both libraries' favorites add up
        void Seed()
        {
            foreach (var t in lib.Tracks.Where(x => x.Fav).ToList())
            {
                var h = SyncLock.KeyOf(t);
                if (!map.ContainsKey(h)) map[h] = new SyncItem { H = h, L = 1, T = 1 };
            }
        }

        static bool Newer(SyncItem a, int l, long t) => a == null || t > a.T || (t == a.T && l == 1 && a.L == 0);

        // ---- this PC's plays, playlists and smart playlists, as the sync sees them (on the window's thread)
        List<PlayItem> MyPlays()
        {
            var all = new Dictionary<string, PlayItem>();
            var months = new Dictionary<string, int>();
            var last = new Dictionary<string, long>();
            foreach (var r in lib.Db.Rows("SELECT track_id, ts FROM history"))
            {
                var t = lib.Get(Conv.L(r[0]));
                if (t == null) continue;
                var h = SyncLock.KeyOf(t); double ts = Conv.D(r[1]);
                var mk = h + "|" + SyncLock.MonthOf(ts);
                months.TryGetValue(mk, out var n); months[mk] = n + 1;
                last.TryGetValue(h, out var l); last[h] = Math.Max(l, (long)(ts * 1000));
            }
            foreach (var r in lib.Db.Rows("SELECT track_id, count, last_played FROM plays WHERE count > 0"))
            {
                var t = lib.Get(Conv.L(r[0]));
                if (t == null) continue;
                var h = SyncLock.KeyOf(t); int n = (int)Conv.L(r[1]);
                if (all.TryGetValue(h, out var x)) { x.N += n; continue; }
                last.TryGetValue(h, out var lt);
                all[h] = new PlayItem { H = h, M = "", N = n, T = lt > 0 ? lt : (long)(Conv.D(r[2]) * 1000), Ti = t.Name, Ar = t.Artist, D = Math.Round(t.Duration) };
            }
            var out_ = all.Values.ToList();
            foreach (var kv in months) { int bar = kv.Key.IndexOf('|'); out_.Add(new PlayItem { H = kv.Key.Substring(0, bar), M = kv.Key.Substring(bar + 1), N = kv.Value }); }
            return out_;
        }

        List<ListItem> MyLists()
        {
            var here = new HashSet<string>(lib.Tracks.Select(SyncLock.KeyOf));
            var out_ = new List<ListItem>();
            var links = st.PlMap.ToDictionary(l => l.Local, l => l);
            foreach (var p in lib.Playlists)
            {
                if (!links.TryGetValue(p.Id, out var link)) { link = new PlLink { Local = p.Id, Id = "pl-" + SyncLock.Hex(SyncLock.Random(6)) }; st.PlMap.Add(link); links[p.Id] = link; }
                var visible = p.Items.Select(lib.Get).Where(t => t != null).Select(SyncLock.KeyOf).ToList();
                out_.Add(new ListItem { Id = link.Id, Name = p.Name, Keys = SyncLock.KeepHidden(link.Keys, visible, here) });
            }
            st.PlMap.RemoveAll(l => !lib.Playlists.Any(p => p.Id == l.Local));
            bool named = false;
            foreach (var s in smartLists())
            {
                if (string.IsNullOrEmpty(s.SyncId)) { s.SyncId = "sm-" + SyncLock.Hex(SyncLock.Random(6)); named = true; }
                out_.Add(new ListItem { Id = s.SyncId, Name = s.Name, Smart = new SmartDef { Any = s.Any, Sort = s.Sort, Limit = s.Limit, Rules = s.Rules.Select(r => new RuleDef { F = r.Field, O = r.Op, V = r.Value }).ToList() } });
            }
            if (named) smartChanged();
            return out_;
        }

        static string ListHash(ListItem l) => SyncLock.ShortHash(Together.Json(new ListItem { Name = l.Name, Keys = l.Keys, Smart = l.Smart }));

        // newer versions from your other devices: make, change or remove them here
        void ApplyLists(List<ListItem> items)
        {
            var firstByKey = new Dictionary<string, long>();
            foreach (var t in lib.Tracks) { var h = SyncLock.KeyOf(t); if (!firstByKey.ContainsKey(h)) firstByKey[h] = t.Id; }
            bool smartTouched = false;
            applying = true;
            try
            {
                foreach (var l in items)
                {
                    // a removal note doesn't say what it was: a smart playlist with that id goes too
                    if (l.Del != 0)
                    {
                        var sl0 = smartLists();
                        if (sl0.RemoveAll(s => s.SyncId == l.Id) > 0) smartTouched = true;
                    }
                    if (l.Smart != null)
                    {
                        var sl = smartLists();
                        var have = sl.FirstOrDefault(s => s.SyncId == l.Id) ?? (l.Adopt != null ? sl.FirstOrDefault(s => s.SyncId == l.Adopt) : null);
                        if (l.Del != 0) { if (have != null) { sl.Remove(have); smartTouched = true; } continue; }
                        if (have == null) { have = new SmartList { Id = sl.Count == 0 ? 1 : sl.Max(s => s.Id) + 1 }; sl.Add(have); }
                        have.SyncId = l.Id; have.Name = l.Name; have.Any = l.Smart.Any; have.Sort = l.Smart.Sort ?? "added"; have.Limit = l.Smart.Limit;
                        have.Rules = (l.Smart.Rules ?? new List<RuleDef>()).Select(r => new SmartRule { Field = r.F ?? "artist", Op = r.O ?? "contains", Value = r.V ?? "" }).ToList();
                        smartTouched = true;
                        continue;
                    }
                    var link = st.PlMap.FirstOrDefault(x => x.Id == l.Id) ?? (l.Adopt != null ? st.PlMap.FirstOrDefault(x => x.Id == l.Adopt) : null);
                    var p = link == null ? null : lib.Playlists.FirstOrDefault(x => x.Id == link.Local);
                    if (l.Del != 0)
                    {
                        if (p != null) lib.DeletePlaylist(p);
                        if (link != null) st.PlMap.Remove(link);
                        continue;
                    }
                    var keys = (l.Keys ?? new List<string>()).Where(h => h != null).ToList();
                    // the same playlist made here before signing in: both lists' songs together
                    if (l.Adopt != null && p != null)
                    {
                        var mine = (link.Keys ?? new List<string>()).Concat(p.Items.Select(lib.Get).Where(t => t != null).Select(SyncLock.KeyOf));
                        keys = keys.Concat(mine.Where(h => !keys.Contains(h)).Distinct()).ToList();
                    }
                    var ids = keys.Where(firstByKey.ContainsKey).Select(h => firstByKey[h]).Distinct().ToList();
                    if (p == null) p = lib.CreatePlaylist(string.IsNullOrWhiteSpace(l.Name) ? "Playlist" : l.Name);
                    else if (p.Name != l.Name && !string.IsNullOrWhiteSpace(l.Name)) lib.RenamePlaylist(p, l.Name);
                    if (!p.Items.SequenceEqual(ids)) { p.Items = ids; lib.SavePlaylist(p); }
                    if (link == null) st.PlMap.Add(link = new PlLink { Local = p.Id });
                    link.Id = l.Id; link.Keys = keys;
                }
            }
            finally { applying = false; }
            if (smartTouched) smartChanged();
        }

        // ---- the loop: read notes, apply, send changes
        void Run()
        {
            while (!stop)
            {
                try
                {
                    if (PairCode != null) PairStep();
                    if (Paired) SyncStep();
                    if (Error != null) { Error = null; Tell(); }
                }
                catch (Exception e)
                {
                    var msg = e is WebException ? "Couldn't reach the sync board (" + e.Message + ")" : e.Message;
                    if (Error != msg) { Error = msg; App.Log("sync: " + e.Message); Tell(); }
                }
                wake.WaitOne(PairCode != null ? 2500 : Every);
            }
        }

        void Tell() => onUi(() => Changed?.Invoke());

        // the notes, as they're left: one open connection to ntfy.sh (far fewer requests than asking every few seconds)
        string streamTopic;
        HttpWebRequest streamReq;
        void Listen()
        {
            int wait = 2000;
            while (!stop)
            {
                byte[] key; string since;
                lock (gate) { key = secret; since = st.Since; }
                if (key == null) { Live = false; Thread.Sleep(1000); continue; }
                var topic = SyncLock.Topic(key);
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(Server + "/" + topic + "/json?since=" + Uri.EscapeDataString(lastHeard ?? since));
                    req.UserAgent = Net.AppUA; req.Timeout = 15000; req.ReadWriteTimeout = 90000;
                    streamReq = req; streamTopic = topic;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        Live = true; wait = 2000;
                        string line;
                        while (!stop && (line = r.ReadLine()) != null)
                        {
                            if (line.Length == 0) continue;
                            Note m; try { m = Net.Json<Note>(line); } catch { continue; }
                            if (m?.Event == "message" && m.Message != null) { inbox.Enqueue((m.Id, m.Message)); lastHeard = m.Id; wake.Set(); }
                            byte[] now; lock (gate) now = secret;
                            if (now == null || SyncLock.Topic(now) != topic) break;    // signed out, or in with another name
                        }
                    }
                }
                catch (Exception e) { if (!stop && secret != null) App.Log("sync: listening: " + e.Message); }
                Live = false; streamReq = null;
                if (!stop) { Thread.Sleep(wait); wait = Math.Min(60000, wait * 2); }
            }
        }
        volatile string lastHeard;
        long lastPoll;

        void SyncStep()
        {
            byte[] key; string topic, since;
            lock (gate) { key = secret; if (key == null) return; topic = SyncLock.Topic(key); since = st.Since; }
            Busy = true;
            try
            {
                // what's come in (or, while the open connection isn't up, a quick look)
                var notes = new List<(string id, string text)>();
                while (inbox.TryDequeue(out var n)) notes.Add(n);
                if (!Live && NowMs - lastPoll > 30000) { lastPoll = NowMs; notes.AddRange(Read(topic, since)); }
                var msgs = new List<SyncMsg>();
                string lastId = null;
                foreach (var (id, text) in notes)
                {
                    lastId = id;
                    var whole = asm.Add(text, NowMs);
                    var m = whole == null ? null : Parse(SyncLock.Open(key, whole));
                    if (m != null) msgs.Add(m);
                }
                var outgoing = (List<SyncMsg>)onUiWait(() => ReferenceEquals(secret, key) ? Process(msgs, lastId) : null);
                if (outgoing == null) return;
                foreach (var m in outgoing)
                    foreach (var part in SyncLock.Split(SyncLock.Seal(key, Together.Json(m))))
                        Write(topic, part);
                lock (gate) { st.LastSync = NowMs; Save(); }
                Tell();
            }
            finally { Busy = false; }
        }

        SyncMsg Stamp(SyncMsg m) { m.From = st.Me; m.Name = myName; m.Kind = "pc"; return m; }

        // on the window's thread: take in what came, put it here, and work out what to send
        List<SyncMsg> Process(List<SyncMsg> msgs, string lastId)
        {
            long now = NowMs;
            var outgoing = new List<SyncMsg>();
            var favChanged = new Dictionary<string, bool>();
            var playChanged = new HashSet<string>();
            var incoming = new List<ListItem>();
            List<ListItem> mine = MyLists();
            List<string> listsDirty;
            lock (gate)
            {
                if (lastId != null) st.Since = lastId;
                listsDirty = LocalLists(mine, now);
                foreach (var m in msgs)
                {
                    if (m.From == st.Me) continue;
                    if (m.From != null && m.Name != null) peers[m.From] = new PeerItem { Id = m.From, Name = m.Name, Kind = m.Kind ?? "iphone", Seen = now };
                    if (m.Name != null) st.Peer = m.Name;
                    switch (m.K)
                    {
                        case "favs":
                            foreach (var it in m.Items ?? new List<SyncItem>())
                            {
                                if (it?.H == null || it.H.Length != 16) continue;
                                int l = it.L != 0 ? 1 : 0;
                                map.TryGetValue(it.H, out var have);
                                if (Newer(have, l, it.T)) { map[it.H] = new SyncItem { H = it.H, L = l, T = it.T }; favChanged[it.H] = l == 1; }
                            }
                            break;
                        case "plays":
                            if (m.From == null || m.Plays == null) break;
                            if (!remote.TryGetValue(m.From, out var r)) remote[m.From] = r = new Dictionary<string, (int, long)>();
                            foreach (var p in m.Plays)
                            {
                                if (p?.H == null) continue;
                                var k = p.H + "|" + (p.M ?? "");
                                if (!r.TryGetValue(k, out var c) || p.N > c.n || (p.N == c.n && p.T > c.t)) { r[k] = (p.N, p.T); if (string.IsNullOrEmpty(p.M)) playChanged.Add(p.H); }
                                if (string.IsNullOrEmpty(p.M) && !string.IsNullOrEmpty(p.Ti)) names[p.H] = new NameItem { H = p.H, Ti = p.Ti, Ar = p.Ar ?? "", D = p.D };
                            }
                            break;
                        case "lists":
                            foreach (var l in m.Lists ?? new List<ListItem>())
                            {
                                if (l?.Id == null) continue;
                                lists.TryGetValue(l.Id, out var known);
                                if (known != null && !(l.T > known.T)) continue;
                                if (known == null && l.Del == 0)
                                {
                                    var twin = mine.FirstOrDefault(x => x.Id != l.Id && (x.Smart != null) == (l.Smart != null) && SyncLock.NormText(x.Name) == SyncLock.NormText(l.Name) && (lists.TryGetValue(x.Id, out var xs) ? xs.T : 1) <= 1);
                                    // both devices see the other's copy at about the same time: the smaller id stays, so they
                                    // don't swap ids (and end up with two). The other device merges into ours and sends it back.
                                    if (twin != null && string.CompareOrdinal(l.Id, twin.Id) > 0) { lists[l.Id] = new ListState { Id = l.Id, T = l.T, Hash = "", Del = 1 }; continue; }
                                    if (twin != null) { lists.Remove(twin.Id); listsDirty.Remove(twin.Id); l.Adopt = twin.Id; }
                                }
                                lists[l.Id] = new ListState { Id = l.Id, T = l.T, Hash = l.Del != 0 ? "" : ListHash(l), Del = l.Del != 0 ? 1 : 0 };
                                incoming.Add(l);
                            }
                            break;
                        case "ask": pendingFull = true; break;
                        case "lyrics":
                            if (!string.IsNullOrEmpty(m.From) && m.Lyrics?.Valid == true)
                            {
                                // Show the review prompt outside the sync lock and worker's UI wait.
                                var session = Session;
                                onUi(() => { if (Session == session) LyricsReceived?.Invoke(m.Name, m.Lyrics); });
                            }
                            break;
                        case "got": if (m.Id != null) { var (f, id, d, fl) = (m.From, m.Id, m.Done ?? new List<string>(), m.Failed ?? new List<string>()); Got?.Invoke(f, id, d, fl); } break;
                        case "bye": if (m.From != null) peers.Remove(m.From); break;
                    }
                }
            }
            if (favChanged.Count > 0) Apply(favChanged);
            if (playChanged.Count > 0) ApplyPlays(RemoteTotals(playChanged));
            if (incoming.Count > 0)
            {
                ApplyLists(incoming);
                var cur = MyLists();
                lock (gate)
                    foreach (var l in incoming.Where(x => x.Adopt != null))
                    {
                        var c = cur.FirstOrDefault(x => x.Id == l.Id);
                        if (c != null && ListHash(c) != lists[l.Id].Hash) { lists[l.Id] = new ListState { Id = l.Id, T = now, Hash = ListHash(c) }; listsDirty.Add(l.Id); }
                    }
            }

            lock (gate)
            {
                bool full = pendingFull || now - st.LastFull > FullEvery;
                // just started or signed in: ask the others for everything they know
                if (!askedThisRun && now - st.LastAsk > AskEvery) { outgoing.Add(Stamp(new SyncMsg { K = "ask" })); st.LastAsk = now; }
                askedThisRun = true;
                // favorites, in whole notes of 55 (readable by iPhone 1.0.5 and PC 0.5.14 too)
                var fkeys = full ? map.Keys.ToList() : st.Dirty.ToList();
                if (full || fkeys.Count > 0)
                {
                    var items = fkeys.Where(map.ContainsKey).Select(h => map[h]).ToList();
                    var parts = new List<List<SyncItem>>();
                    for (int i = 0; i < items.Count; i += PerNote) parts.Add(items.Skip(i).Take(PerNote).ToList());
                    if (parts.Count == 0) parts.Add(new List<SyncItem>());
                    for (int i = 0; i < parts.Count; i++) outgoing.Add(Stamp(new SyncMsg { K = "favs", Full = full, Part = i, Of = parts.Count, Items = parts[i] }));
                    st.Dirty.Clear();
                }
                // plays: what changed, every 10 minutes at most (everything on a full catch-up)
                if (full || now - st.LastPlays > PlaysEvery)
                {
                    var minePlays = MyPlays();
                    var send = full ? minePlays : minePlays.Where(p => !sentPlays.TryGetValue(p.H + "|" + p.M, out var n) || n != p.N).ToList();
                    for (int i = 0; i < send.Count; i += 400) outgoing.Add(Stamp(new SyncMsg { K = "plays", Full = full, Plays = send.Skip(i).Take(400).ToList() }));
                    foreach (var p in send) sentPlays[p.H + "|" + p.M] = p.N;
                    st.LastPlays = now;
                }
                // playlists: the changed ones (every one, removed ones too, on a full catch-up)
                var ids = full ? lists.Keys.ToList() : listsDirty.Distinct().ToList();
                if (ids.Count > 0)
                {
                    var cur = MyLists().ToDictionary(l => l.Id, l => l);
                    var send = new List<ListItem>();
                    foreach (var id in ids)
                    {
                        if (!lists.TryGetValue(id, out var k)) continue;
                        if (k.Del != 0) { if (now - k.T < 30 * 86400000L || !full) send.Add(new ListItem { Id = id, T = k.T, Del = 1 }); continue; }
                        if (cur.TryGetValue(id, out var l)) { l.T = k.T; send.Add(l); }
                    }
                    for (int i = 0; i < send.Count; i += 25) outgoing.Add(Stamp(new SyncMsg { K = "lists", Full = full, Lists = send.Skip(i).Take(25).ToList() }));
                }
                if (full) { st.LastFull = now; pendingFull = false; }
                Save();
            }
            return outgoing;
        }

        // what this PC's playlists look like now; changes since last time get a new time and are sent
        List<string> LocalLists(List<ListItem> cur, long now)
        {
            var changed = new List<string>();
            var seen = new HashSet<string>();
            foreach (var l in cur)
            {
                seen.Add(l.Id);
                var hash = ListHash(l);
                lists.TryGetValue(l.Id, out var known);
                if (known == null || known.Del != 0 || known.Hash != hash)
                {
                    lists[l.Id] = new ListState { Id = l.Id, T = st.SeedLists && known == null ? 1 : now, Hash = hash };
                    changed.Add(l.Id);
                }
            }
            foreach (var kv in lists.ToList())
                if (kv.Value.Del == 0 && !seen.Contains(kv.Key)) { lists[kv.Key] = new ListState { Id = kv.Key, T = now, Del = 1 }; changed.Add(kv.Key); }
            st.SeedLists = false;
            return changed;
        }

        // send a note to your other devices (Send to iPhone uses this)
        public void Tell(SyncMsg m, object session = null)
        {
            byte[] key;
            lock (gate)
            {
                if (session != null && (session != Session || !Paired)) throw new InvalidOperationException("Sync account changed.");
                key = secret;
            }
            if (key == null) return;
            foreach (var part in SyncLock.Split(SyncLock.Seal(key, Together.Json(Stamp(m))))) Write(SyncLock.Topic(key), part);
        }

        static SyncMsg Parse(string json) { if (json == null) return null; try { return Net.Json<SyncMsg>(json); } catch { return null; } }

        // ---- signing in with your AURA name and password (works for any number of devices)
        public string SignIn(string name, string password)
        {
            var bad = SyncLock.AccountProblem(name, password);
            if (bad != null) return bad;
            SigningIn = true; Tell();
            try
            {
                var key = SyncLock.AccountKey(name, password);
                onUiWait(() =>
                {
                    lock (gate)
                    {
                        secret = key;
                        st = new SyncFile { Me = string.IsNullOrEmpty(st.Me) ? SyncLock.Hex(SyncLock.Random(8)) : st.Me, Account = SyncLock.AccountName(name), Since = "12h", SeedLists = true };
                        st.Secret = Lock(key, out st.Locked);
                        Unpack(); askedThisRun = false; pendingFull = false; lastHeard = null;
                        Seed();
                        Save();
                    }
                    return null;
                });
                try { streamReq?.Abort(); } catch { }
                wake.Set();
                return null;
            }
            catch (Exception e) { return "Couldn't sign in: " + e.Message; }
            finally { SigningIn = false; Tell(); }
        }

        // ---- pairing with a code (0.5.14's way; still works)
        public string StartPairing()
        {
            lock (gate) { PairCode = SyncLock.NewCode(); pairUntil = NowMs + 10 * 60000; askedBy = askedId = null; PairError = null; }
            wake.Set(); Tell();
            return PairCode;
        }

        public void CancelPairing() { lock (gate) { PairCode = null; askedBy = askedId = null; } Tell(); }

        void PairStep()
        {
            string code; lock (gate) code = PairCode;
            if (code == null) return;
            if (NowMs > pairUntil) { CancelPairing(); return; }
            if (askedBy != null || answering) return;            // waiting for you to answer
            var ps = SyncLock.PairSecret(code);
            foreach (var (id, text) in Read(SyncLock.Topic(ps), "10m"))
            {
                var m = Parse(SyncLock.Open(ps, text));
                if (m?.K != "hello" || string.IsNullOrEmpty(m.Id)) continue;
                lock (gate) { if (PairCode != code) return; askedBy = string.IsNullOrWhiteSpace(m.Dev) ? "An iPhone" : m.Dev.Trim(); askedId = m.Id; }
                Tell();
                return;
            }
        }

        // you clicked Allow (or Don't allow) for the phone that said hello
        public void Answer(bool allow)
        {
            string code, id, dev;
            lock (gate) { code = PairCode; id = askedId; dev = askedBy; }
            if (code == null || id == null) return;
            var ps = SyncLock.PairSecret(code);
            var topic = SyncLock.Topic(ps);
            if (!allow)
            {
                Together.Run(() => Write(topic, SyncLock.Seal(ps, Together.Json(new SyncMsg { K = "no", Id = id }))));
                CancelPairing();
                return;
            }
            lock (gate) { askedBy = askedId = null; answering = true; }     // answered (stops a second click)
            Together.Run(() =>
            {
                var key = SyncLock.Random(32);
                try { Write(topic, SyncLock.Seal(ps, Together.Json(new SyncMsg { K = "welcome", Id = id, Secret = Convert.ToBase64String(key), Name = myName }))); }
                catch (Exception e) { PairError = "Couldn't reach the sync board to finish pairing (" + e.Message + "). Try again."; answering = false; CancelPairing(); return; }
                onUiWait(() =>
                {
                    lock (gate)
                    {
                        secret = key;
                        st = new SyncFile { Me = string.IsNullOrEmpty(st.Me) ? SyncLock.Hex(SyncLock.Random(8)) : st.Me, Peer = dev, Since = "12h", SeedLists = true };
                        st.Secret = Lock(key, out st.Locked);
                        Unpack(); askedThisRun = false; lastHeard = null;
                        Seed();
                        PairCode = null; askedBy = askedId = null;
                        Save();
                    }
                    return null;
                });
                answering = false;
                try { streamReq?.Abort(); } catch { }
                wake.Set(); Tell();
            });
        }

        public void Unpair()
        {
            byte[] key; lock (gate) key = secret;
            if (key != null) { var bye = Stamp(new SyncMsg { K = "bye" }); Together.Run(() => Write(SyncLock.Topic(key), SyncLock.Seal(key, Together.Json(bye)))); }
            lock (gate) { secret = null; st = new SyncFile { Me = st.Me }; Unpack(); Save(); }
            try { streamReq?.Abort(); } catch { }
            // other devices' plays come off the counts here
            onUi(() => { foreach (var t in lib.Tracks) if (t.RemotePlays != 0) lib.SetRemotePlays(t, 0, 0); });
            Tell();
        }

        public void SyncNow() => wake.Set();

        // ---- ntfy.sh
        static List<(string id, string text)> Read(string topic, string since)
        {
            var req = (HttpWebRequest)WebRequest.Create(Server + "/" + topic + "/json?poll=1&since=" + Uri.EscapeDataString(since));
            req.UserAgent = Net.AppUA; req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            string body;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) body = r.ReadToEnd();
            var res = new List<(string, string)>();
            foreach (var line in body.Split('\n'))
            {
                if (line.Trim().Length == 0) continue;
                try { var m = Net.Json<Note>(line); if (m?.Event == "message" && m.Message != null) res.Add((m.Id, m.Message)); } catch { }
            }
            return res;
        }

        [DataContract] sealed class Note { [DataMember(Name = "id")] public string Id = ""; [DataMember(Name = "event")] public string Event = ""; [DataMember(Name = "message")] public string Message; }

        static void Write(string topic, string text)
        {
            var req = (HttpWebRequest)WebRequest.Create(Server + "/" + topic);
            req.Method = "POST"; req.UserAgent = Net.AppUA; req.Timeout = 15000;
            req.Headers["Cache"] = "yes";
            var data = Encoding.UTF8.GetBytes(text);
            req.ContentType = "text/plain"; req.ContentLength = data.Length;
            using (var rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
            using (var resp = (HttpWebResponse)req.GetResponse()) { }
        }

        // ---- saving (the key locked to this Windows account; where that isn't possible, kept as is)
        static string Lock(byte[] key, out bool locked)
        {
            try { locked = true; return Convert.ToBase64String(ProtectedData.Protect(key, Encoding.UTF8.GetBytes("AURA favorites sync"), DataProtectionScope.CurrentUser)); }
            catch { locked = false; return Convert.ToBase64String(key); }
        }

        static byte[] Unlock(string s, bool locked)
        {
            try
            {
                var b = Convert.FromBase64String(s);
                var k = locked ? ProtectedData.Unprotect(b, Encoding.UTF8.GetBytes("AURA favorites sync"), DataProtectionScope.CurrentUser) : b;
                return k.Length == 32 ? k : null;
            }
            catch (Exception e) { App.Log("sync: couldn't open the saved key: " + e.Message); return null; }
        }

        SyncFile Load()
        {
            try
            {
                if (File.Exists(file))
                    using (var f = File.OpenRead(file))
                    {
                        var s = (SyncFile)new DataContractJsonSerializer(typeof(SyncFile)).ReadObject(f);
                        if (s != null)
                        {
                            s.Map = s.Map ?? new List<SyncItem>(); s.Dirty = s.Dirty ?? new List<string>();
                            s.Secret = s.Secret ?? ""; s.Since = string.IsNullOrEmpty(s.Since) ? "12h" : s.Since; s.Peer = s.Peer ?? ""; s.Account = s.Account ?? "";
                            s.Peers = s.Peers ?? new List<PeerItem>(); s.Remote = s.Remote ?? new List<RemoteItem>(); s.Names = s.Names ?? new List<NameItem>();
                            s.SentPlays = s.SentPlays ?? new List<SentItem>(); s.Lists = s.Lists ?? new List<ListState>(); s.PlMap = s.PlMap ?? new List<PlLink>();
                            foreach (var l in s.PlMap) l.Keys = l.Keys ?? new List<string>();
                            if (string.IsNullOrEmpty(s.Me)) s.Me = SyncLock.Hex(SyncLock.Random(8));
                            return s;
                        }
                    }
            }
            catch (Exception e) { App.Log("sync: " + e.Message); }
            return new SyncFile { Me = SyncLock.Hex(SyncLock.Random(8)) };
        }

        void Save()
        {
            try
            {
                st.Map = map.Values.ToList();
                st.Remote = remote.SelectMany(d => d.Value.Select(kv => new RemoteItem { Dev = d.Key, Hm = kv.Key, N = kv.Value.n, T = kv.Value.t })).ToList();
                st.Names = names.Values.ToList();
                st.SentPlays = sentPlays.Select(kv => new SentItem { K = kv.Key, N = kv.Value }).ToList();
                st.Lists = lists.Values.ToList();
                st.Peers = peers.Values.ToList();
                var tmp = file + ".tmp";
                using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(SyncFile)).WriteObject(f, st);
                if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            }
            catch (Exception e) { App.Log("sync: couldn't save: " + e.Message); }
        }

        public void Dispose() { stop = true; wake.Set(); try { streamReq?.Abort(); } catch { } lib.FavChanged -= LocalChange; }
    }
}
