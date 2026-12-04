using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Listen together: starting, joining and leaving a room
    partial class MainForm
    {
        public IRoom Room { get; private set; }
        public string RoomId { get; private set; } = "";
        string joining;   // this visit to a room, for the room history
        RoomSong heardSong; double heardFor; long heardTick = -1;
        NowView now;
        public NowView Now => now ?? (now = new NowView(this));
        public RoomAudio RoomAudio { get; private set; }
        Timer roomTimer;

        string RoomName()
        {
            if (string.IsNullOrWhiteSpace(Prefs.TogetherName))
            {
                var n = Ask.ForText(this, "Listen together", "Your name, so your friends know who's there:", Environment.UserName, "OK");
                if (n == null) return null;
                Prefs.TogetherName = n.Length > 30 ? n.Substring(0, 30) : n; Prefs.Save();
            }
            return Prefs.TogetherName;
        }

        public void ChangeRoomName()
        {
            var n = Ask.ForText(this, "Listen together", "Your name in rooms:", Prefs.TogetherName.Length > 0 ? Prefs.TogetherName : Environment.UserName, "Save");
            if (n == null) return;
            Prefs.TogetherName = n.Length > 30 ? n.Substring(0, 30) : n; Prefs.Save();
            Page?.Invalidate();
        }

        public void StartRoom()
        {
            var name = RoomName();
            if (name == null) return;
            RoomHost h;
            try { h = new RoomHost(Lib, name, Environment.GetEnvironmentVariable("AURA_TOGETHER_LOCAL") != "1", Lyrics, t => Sound?.Quick(t).bpm ?? 0); }
            catch (Exception e) { Toast("Couldn't start a room: " + e.Message); return; }
            // the song you're listening to carries on in the room
            if (Player.Current != null) h.StartWith(Player.Current, Player.Position, Player.IsPlaying);
            EnterRoom(h);
            Toast("Room started. Give your friend the room code");
        }

        public void JoinRoom(string link = null)
        {
            if (link == null)
            {
                // a code or link already copied fills itself in
                string clip = "";
                try { if (Clipboard.ContainsText()) { var c = Clipboard.GetText().Trim(); if (c.Length < 300 && (Together.ParseInvite(c) != null || RoomCode.Normalize(c) != null)) clip = Together.ParseInvite(c) != null ? c : RoomCode.Show(RoomCode.Normalize(c)); } } catch { }
                link = Ask.ForText(this, "Join a room", "Type the room code your friend gave you (like K7Q M2X), or paste the room link:", clip, "Join");
            }
            if (link == null) return;
            if (Together.ParseInvite(link) == null)
            {
                var code = RoomCode.Normalize(link);
                if (code == null) { Toast("That isn't a room code. It's 6 letters and numbers, like K7Q M2X"); return; }
                if (RoomName() == null) return;
                // look the code up (a second or two), then join
                Toast("Finding room " + RoomCode.Show(code) + "…");
                joining = code;
                Together.Run(() =>
                {
                    string found = null, err = null;
                    try { found = RoomCode.Find(code); } catch (Exception e) { err = e.Message; }
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (joining != code) return;
                            joining = null;
                            if (found != null) JoinRoom(found);
                            else Toast(err != null ? "Couldn't look up the code (" + err + "). Ask your friend for the room link instead" : "No room with the code " + RoomCode.Show(code) + ". Check it with your friend (their room has to be open)");
                        }));
                    }
                    catch { }
                });
                return;
            }
            var name = RoomName();
            if (name == null) return;
            var g = new RoomGuest(link, name);
            g.LyricsArrived += () => { try { BeginInvoke((Action)(() => { if (Page is NowPlayingPage np) np.Reload(); })); } catch { } };
            EnterRoom(g);
            // remembered, so AURA can rejoin by itself if it closes while you're in the room
            Prefs.TogetherLast = g.Invite; Prefs.TogetherLastAt = DateTime.UtcNow.ToString("o"); Prefs.Save();
        }

        // AURA closed while you were in a friend's room (or crashed): go back in, if it was in the last 12 hours
        internal void MaybeRejoin()
        {
            if (Prefs.TogetherLast.Length == 0 || Room != null) return;
            if (!DateTime.TryParse(Prefs.TogetherLastAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var at) || (DateTime.UtcNow - at).TotalHours > 12) { Prefs.TogetherLast = ""; Prefs.Save(); return; }
            JoinRoom(Prefs.TogetherLast);
            if (Room != null) Toast("Back in the room you were in. Leave it on the Listen together page");
        }

        void EnterRoom(IRoom r)
        {
            LeaveRoom(false);
            if (Player.IsPlaying) Player.Toggle();
            Room = r;
            RoomId = DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Together.NewId(4);
            heardSong = null; heardFor = 0;
            RoomAudio = new RoomAudio(r, Player);
            roomTimer = new Timer { Interval = 250 };
            roomTimer.Tick += (s, e) =>
            {
                try { RoomAudio?.Tick(); } catch (Exception ex) { App.Log("room: " + ex.Message); }
                try { NoteHeard(false); } catch (Exception ex) { App.Log("room history: " + ex.Message); }
                if (Page is TogetherPage) Page.Invalidate();
                // the room's song changed: Now Playing shows the new one
                var rt = RoomAudio?.Track;
                if (rt != lastRoomTrack) { lastRoomTrack = rt; if (Page is NowPlayingPage np) np.Reload(); }
                UpdateDiscord();
                if (!Player.IsPlaying) Bar.Invalidate();
            };
            roomTimer.Start();
            Go(new Route("together"));
            Side?.Invalidate();
        }

        Track lastRoomTrack;

        // the room history: a song counts once you've heard 10 seconds of it here
        void NoteHeard(bool leaving)
        {
            var r = Room;
            if (r == null) return;
            var st = r.State;
            var now = st.Now;
            long ms = Clock.Ms, dt = heardTick < 0 ? 0 : ms - heardTick;
            heardTick = ms;
            if (!leaving && now?.Qid == heardSong?.Qid)
            {
                // the time actually heard here (the timer can run late when the PC is busy)
                if (now != null && st.Playing && !Player.IsPlaying) heardFor += Math.Min(2, dt / 1000.0);
                return;
            }
            if (heardSong != null && heardFor >= 10)
            {
                long id = r.IsHost ? (r.TrackFor(heardSong)?.Id ?? 0) : 0;
                RoomLog.Add(Lib, RoomId, r.IsHost, st.Host.Length > 0 ? st.Host : Prefs.TogetherName, string.Join(", ", st.People), heardSong, id > 0 ? id : 0);
            }
            heardSong = now; heardFor = 0;
        }

        // Discord shows the room's song, and who you're with
        public void UpdateDiscord()
        {
            if (discord == null) return;
            var n = Now;
            string with = null;
            if (n.Room)
            {
                var others = Room.State.People.Where(p => p != Prefs.TogetherName).ToList();
                with = others.Count == 0 ? "in a Listen together room" : "with " + string.Join(", ", others.Take(3)) + (others.Count > 3 ? " and " + (others.Count - 3) + " more" : "");
            }
            discord.Update(n.Track, n.Playing, n.Pos, with);
        }

        // forget: you left on purpose (closing AURA keeps the room, to rejoin next time)
        public void LeaveRoom(bool say = true, bool forget = true)
        {
            if (forget && Prefs.TogetherLast.Length > 0) { Prefs.TogetherLast = ""; Prefs.Save(); }
            if (Room == null) return;
            try { NoteHeard(true); } catch { }
            roomTimer?.Stop(); roomTimer?.Dispose(); roomTimer = null;
            try { RoomAudio?.Dispose(); } catch { }
            try { Room.Dispose(); } catch { }
            RoomAudio = null; Room = null; lastRoomTrack = null;
            Side?.Invalidate();
            UpdateDiscord();
            if (Page is NowPlayingPage np2) np2.Reload();
            if (Page is TogetherPage) Page.Invalidate();
            if (say) Toast("You left the room");
        }

        // play/pause and next: the room's, while you're in one and not playing your own music
        bool RoomControls => Room != null && !Player.IsPlaying && Room.State.Now != null;
        public void PlayPause() { if (RoomControls) Room.Toggle(); else Player.Toggle(); }
        public void NextSong() { if (RoomControls) Room.Skip(); else Player.Next(); }

        // ---------- favorites in a room ----------
        // your own copy of a room's song: the host's library song, or the same song (title and artist)
        // in your library. Remembered per song until your library changes.
        readonly Dictionary<string, long> roomMine = new Dictionary<string, long>();
        int roomMineCount = -1;
        readonly HashSet<string> savingRoom = new HashSet<string>();
        readonly Dictionary<string, long> savedRoom = new Dictionary<string, long>();    // room songs you saved → your copy
        readonly List<(string path, bool fav, string qid)> afterScan = new List<(string, bool, string)>();

        public Track RoomMine(RoomSong s)
        {
            if (s == null || Room == null) return null;
            if (Room.IsHost && Room.TrackFor(s) is Track own && own.Id > 0) return own;
            if (savedRoom.TryGetValue(s.Qid, out var saved) && Lib.Get(saved) is Track kept) return kept;
            if (roomMineCount != Lib.Tracks.Count) { roomMine.Clear(); roomMineCount = Lib.Tracks.Count; }
            if (!roomMine.TryGetValue(s.Qid, out var id)) roomMine[s.Qid] = id = RoomLog.Match(Lib, s.Title, s.Artist);
            return id > 0 ? Lib.Get(id) : null;
        }

        public bool RoomSaving(RoomSong s) => s != null && savingRoom.Contains(s.Qid);

        public string RoomFavTip(RoomSong s)
        {
            var mine = RoomMine(s);
            if (RoomSaving(s)) return "Saving it to your library…";
            if (mine == null) return "Save it to your library and Favorites (you don't have this song)";
            return mine.Fav ? "Remove from Favorites" : "Add to Favorites (it's in your library)";
        }

        // the heart on a room's song: your copy goes in (or out of) Favorites; if you don't have the
        // song, it's saved into your library first
        public void RoomFavorite(RoomSong s)
        {
            if (s == null) return;
            var mine = RoomMine(s);
            if (mine != null)
            {
                Lib.SetFav(mine, !mine.Fav);
                Toast(mine.Fav ? "Added " + mine.Name + " to Favorites" : "Removed " + mine.Name + " from Favorites");
                return;
            }
            SaveRoomSong(s, true);
        }

        // a room's song copied into your music folder ("From Listen together"), then into your library
        public void SaveRoomSong(RoomSong s, bool fav)
        {
            if (s == null || Room == null || savingRoom.Contains(s.Qid)) return;
            if (RoomMine(s) is Track have) { Toast(have.Name + " is already in your library"); return; }
            var file = Room.FileFor(s);
            if (file == null || !File.Exists(file)) { Toast("The song is still on its way. Try again in a moment."); return; }
            try
            {
                var root = Prefs.Folders.FirstOrDefault(Directory.Exists);
                if (root == null)
                {
                    root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "AURA");
                    Directory.CreateDirectory(root);
                    Prefs.Folders.Add(root); Prefs.Save();
                }
                var dir = Path.Combine(root, "From Listen together");
                Directory.CreateDirectory(dir);
                var bad = Path.GetInvalidFileNameChars();
                var baseName = new string(((s.Artist.Length > 0 ? s.Artist + " - " : "") + s.Name).Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
                if (baseName.Length > 120) baseName = baseName.Substring(0, 120);
                var ext = Path.GetExtension(file);
                var dest = Path.Combine(dir, baseName + ext);
                for (int n = 2; File.Exists(dest); n++) dest = Path.Combine(dir, baseName + " (" + n + ")" + ext);
                File.Copy(file, dest);
                savingRoom.Add(s.Qid);
                lock (afterScan) afterScan.Add((dest, fav, s.Qid));
                roomMine.Remove(s.Qid);
                Toast("Saving " + s.Name + " to your library…");
                Rescan();
            }
            catch (Exception e) { App.Log("save room song: " + e.Message); Toast("Couldn't save the song: " + e.Message); }
        }

        // after a scan: the room songs that were just saved get their heart
        void AfterScanSaved()
        {
            List<(string path, bool fav, string qid)> todo;
            lock (afterScan) { todo = afterScan.ToList(); }
            foreach (var x in todo)
            {
                var t = Lib.Tracks.FirstOrDefault(tr => string.Equals(tr.Path, x.path, StringComparison.OrdinalIgnoreCase));
                if (t == null) continue;
                lock (afterScan) afterScan.Remove(x);
                savedRoom[x.qid] = t.Id;
                if (x.fav && !t.Fav) Lib.SetFav(t, true);
                Toast(x.fav ? "Saved " + t.Name + " to your library and Favorites" : "Saved " + t.Name + " to your library");
            }
            savingRoom.Clear();
            lock (afterScan) foreach (var x in afterScan) savingRoom.Add(x.qid);
            roomMine.Clear();
            Page?.Invalidate(); Bar?.Invalidate();
        }

        public void AddToRoom(IList<Track> tracks)
        {
            var r = Room;
            if (r == null || tracks.Count == 0) return;
            if (r.IsHost) { foreach (var t in tracks) r.Add(t.Id); Toast(tracks.Count == 1 ? "Added to the room: " + tracks[0].Name : "Added " + tracks.Count + " songs to the room"); return; }
            int left = tracks.Count, bad = 0; string lastErr = null;
            Toast(tracks.Count == 1 ? "Sending " + tracks[0].Name + " to the room…" : "Sending " + tracks.Count + " songs to the room…");
            // one at a time, in order
            void Next(int i)
            {
                if (i >= tracks.Count) return;
                r.Send(tracks[i], err => BeginInvoke((Action)(() =>
                {
                    left--; if (err != null) { bad++; lastErr = err; }
                    if (left == 0) Toast(bad == 0 ? (tracks.Count == 1 ? "In the room's queue: " + tracks[0].Name : tracks.Count + " songs are in the room's queue") : "Couldn't send " + (bad == 1 && tracks.Count == 1 ? "it" : bad + " of them") + ": " + lastErr);
                    Next(i + 1);
                })));
            }
            Next(0);
        }
    }
}
