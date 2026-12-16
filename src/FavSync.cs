using System;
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
    // Favorites sync with AURA on the iPhone. The two apps leave each other small notes on ntfy.sh
    // (the free message board rooms use for their codes), under a name only they know. Every note is
    // locked with a key only the two of them have (AES-256 + HMAC-SHA256): ntfy.sh — or anyone else —
    // sees scrambled text, and a note that was changed or wasn't made with the key is thrown away.
    // Nothing on this PC listens for connections; AURA only reads and leaves notes.
    //
    // Pairing: this PC shows a one-time code (10 letters, 10 minutes). The phone types it and says
    // hello under it; you click Allow here; only then is the real key sent, locked with the code.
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

        public static byte[] Random(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }

        // ---- the pairing code
        public const string Abc = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        public static string NewCode() => new string(Random(10).Select(x => Abc[x % Abc.Length]).ToArray());
        public static string ShowCode(string c) => c == null || c.Length != 10 ? c : c.Substring(0, 4) + "-" + c.Substring(4, 4) + "-" + c.Substring(8);
        public static byte[] PairSecret(string code) { using (var h = SHA256.Create()) return h.ComputeHash(U.GetBytes("aura pair v1|" + code)); }
    }

    [DataContract]
    sealed class SyncItem
    {
        [DataMember(Name = "h")] public string H = "";
        [DataMember(Name = "l")] public int L;
        [DataMember(Name = "t")] public long T;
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
        [DataMember(Name = "full", EmitDefaultValue = false)] public bool Full;
        [DataMember(Name = "part", EmitDefaultValue = false)] public int Part;
        [DataMember(Name = "of", EmitDefaultValue = false)] public int Of;
        [DataMember(Name = "items", EmitDefaultValue = false)] public List<SyncItem> Items;
    }

    // what's kept in favsync.json (the key itself is locked to this Windows account with DPAPI)
    [DataContract]
    sealed class SyncFile
    {
        [DataMember] public string Secret = "";
        [DataMember] public bool Locked;
        [DataMember] public string Me = "";
        [DataMember] public string Peer = "";
        [DataMember] public string Since = "12h";
        [DataMember] public List<SyncItem> Map = new List<SyncItem>();
        [DataMember] public long LastFull, LastSync;
        [DataMember] public List<string> Dirty = new List<string>();
    }

    sealed class FavSync : IDisposable
    {
        public static string Server => (Environment.GetEnvironmentVariable("AURA_SYNC_SERVER") ?? RoomCode.Server).TrimEnd('/');
        public const int PerNote = 55;
        public static long FullEvery = 6 * 3600 * 1000L;
        public static int Every = 20000;

        readonly Library lib;
        readonly Action<Action> onUi;           // runs on the window's thread
        readonly string file, myName;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread loop;
        volatile bool stop;
        SyncFile st;
        byte[] secret;
        readonly Dictionary<string, SyncItem> map = new Dictionary<string, SyncItem>();
        bool applying;
        int lastCount = -1;

        // pairing
        public string PairCode { get; private set; }
        long pairUntil;
        string askedBy, askedId;                // the phone waiting for Allow
        public string Asking => askedBy;
        volatile bool answering;                // Allow clicked, the key is on its way
        public volatile string PairError;

        public event Action Changed;            // for the window (on its thread)
        public bool Paired => secret != null;
        public string Peer => st.Peer;
        public long LastSync => st.LastSync;
        public volatile string Error;
        public volatile bool Busy;
        public int Count { get { lock (gate) return map.Values.Count(x => x.L == 1); } }

        public static long NowMs => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;

        public FavSync(Library lib, string dataDir, string myName, Action<Action> onUi)
        {
            this.lib = lib; this.onUi = onUi; this.myName = string.IsNullOrWhiteSpace(myName) ? Environment.MachineName : myName;
            file = Path.Combine(dataDir, "favsync.json");
            st = Load();
            if (st.Secret.Length > 0) secret = Unlock(st.Secret, st.Locked);
            foreach (var i in st.Map) if (i.H != null && i.H.Length == 16) map[i.H] = i;
            lib.FavChanged += LocalChange;
            // new songs (a scan): hearts from the phone that belong to them go on
            lib.Changed += () => { int n = lib.Tracks.Count; if (Paired && n != lastCount) { lastCount = n; onUi(CatchUp); } };
            loop = new Thread(Run) { IsBackground = true, Name = "favorites sync" };
            loop.Start();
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

        // songs that arrived later (a scan): their hearts from the phone go on now
        public void CatchUp()
        {
            if (!Paired) return;
            var by = ByKey();
            var want = new Dictionary<string, bool>();
            lock (gate)
                foreach (var i in map.Values)
                    if (by.TryGetValue(i.H, out var ts) && ts.Any(t => t.Fav != (i.L == 1)) && (i.T > 1 || i.L == 1)) want[i.H] = i.L == 1;
            Apply(want);
        }

        // favorites here when pairing count as liked "long ago", so both libraries' favorites add up
        void Seed()
        {
            foreach (var t in lib.Tracks.Where(x => x.Fav).ToList())
            {
                var h = SyncLock.KeyOf(t);
                if (!map.ContainsKey(h)) map[h] = new SyncItem { H = h, L = 1, T = 1 };
            }
        }

        static bool Newer(SyncItem a, int l, long t) => a == null || t > a.T || (t == a.T && l == 1 && a.L == 0);

        // ---- the loop: read notes, apply, send changes; every 20 seconds (or sooner after a change)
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
                    if (Error != msg) { Error = msg; App.Log("favorites sync: " + e.Message); Tell(); }
                }
                wake.WaitOne(PairCode != null ? 2500 : Every);
            }
        }

        void Tell() => onUi(() => Changed?.Invoke());

        void SyncStep()
        {
            byte[] key; string topic, since;
            lock (gate) { key = secret; if (key == null) return; topic = SyncLock.Topic(key); since = st.Since; }
            Busy = true;
            try
            {
                var notes = Read(topic, since);
                var want = new Dictionary<string, bool>();
                string peer = null;
                lock (gate)
                {
                    foreach (var (id, text) in notes)
                    {
                        st.Since = id;
                        var m = Parse(SyncLock.Open(key, text));
                        if (m == null || m.From == st.Me) continue;
                        if (m.Name != null) peer = m.Name;
                        if (m.K == "favs" && m.Items != null)
                            foreach (var it in m.Items)
                            {
                                if (it?.H == null || it.H.Length != 16) continue;
                                int l = it.L != 0 ? 1 : 0;
                                map.TryGetValue(it.H, out var have);
                                if (Newer(have, l, it.T)) { map[it.H] = new SyncItem { H = it.H, L = l, T = it.T }; want[it.H] = l == 1; }
                            }
                    }
                    if (peer != null) st.Peer = peer;
                }
                if (want.Count > 0) onUi(() => Apply(want));

                bool full; List<SyncItem> send;
                lock (gate)
                {
                    full = NowMs - st.LastFull > FullEvery;
                    var keys = full ? map.Keys.ToList() : st.Dirty.ToList();
                    send = keys.Where(map.ContainsKey).Select(k => map[k]).ToList();
                }
                if (full || send.Count > 0)
                {
                    var parts = new List<List<SyncItem>>();
                    for (int i = 0; i < send.Count; i += PerNote) parts.Add(send.Skip(i).Take(PerNote).ToList());
                    if (parts.Count == 0) parts.Add(new List<SyncItem>());
                    for (int i = 0; i < parts.Count; i++)
                        Write(topic, SyncLock.Seal(key, Together.Json(new SyncMsg { K = "favs", From = st.Me, Name = myName, Full = full, Part = i, Of = parts.Count, Items = parts[i] })));
                    lock (gate)
                    {
                        if (full) st.LastFull = NowMs;
                        foreach (var s in send) st.Dirty.Remove(s.H);
                    }
                }
                lock (gate) { st.LastSync = NowMs; Save(); }
                Tell();
            }
            finally { Busy = false; }
        }

        static SyncMsg Parse(string json) { if (json == null) return null; try { return Net.Json<SyncMsg>(json); } catch { return null; } }

        // ---- pairing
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
                Paired_(key, dev);
                answering = false;
            });
        }

        void Paired_(byte[] key, string dev)
        {
            lock (gate)
            {
                secret = key;
                st = new SyncFile { Me = string.IsNullOrEmpty(st.Me) ? SyncLock.Hex(SyncLock.Random(8)) : st.Me, Peer = dev, Since = "12h" };
                st.Secret = Lock(key, out st.Locked);
                map.Clear();
                Seed();
                PairCode = null; askedBy = askedId = null;
                Save();
            }
            wake.Set(); Tell();
        }

        public void Unpair()
        {
            byte[] key; lock (gate) key = secret;
            if (key != null) Together.Run(() => Write(SyncLock.Topic(key), SyncLock.Seal(key, Together.Json(new SyncMsg { K = "bye", From = st.Me }))));
            lock (gate) { secret = null; st = new SyncFile { Me = st.Me }; map.Clear(); Save(); }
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
            catch (Exception e) { App.Log("favorites sync: couldn't open the saved key: " + e.Message); return null; }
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
                            s.Secret = s.Secret ?? ""; s.Since = string.IsNullOrEmpty(s.Since) ? "12h" : s.Since; s.Peer = s.Peer ?? "";
                            if (string.IsNullOrEmpty(s.Me)) s.Me = SyncLock.Hex(SyncLock.Random(8));
                            return s;
                        }
                    }
            }
            catch (Exception e) { App.Log("favorites sync: " + e.Message); }
            return new SyncFile { Me = SyncLock.Hex(SyncLock.Random(8)) };
        }

        void Save()
        {
            try
            {
                st.Map = map.Values.ToList();
                var tmp = file + ".tmp";
                using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(SyncFile)).WriteObject(f, st);
                if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            }
            catch (Exception e) { App.Log("favorites sync: couldn't save: " + e.Message); }
        }

        public void Dispose() { stop = true; wake.Set(); lib.FavChanged -= LocalChange; }
    }
}
