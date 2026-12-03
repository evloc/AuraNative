using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Listen together: starting, joining and leaving a room
    partial class MainForm
    {
        public IRoom Room { get; private set; }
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
            Toast("Room started. Copy its link and send it to your friend");
        }

        public void JoinRoom(string link = null)
        {
            link = link ?? Ask.ForText(this, "Join a room", "Paste the room link your friend sent you:", Clipboard.ContainsText() && Together.ParseInvite(Clipboard.GetText()) != null ? Clipboard.GetText().Trim() : "", "Join");
            if (link == null) return;
            if (Together.ParseInvite(link) == null) { Toast("That isn't a room link. It looks like https://some-words.trycloudflare.com/#abcd1234"); return; }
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
            RoomAudio = new RoomAudio(r, Player);
            roomTimer = new Timer { Interval = 250 };
            roomTimer.Tick += (s, e) =>
            {
                try { RoomAudio?.Tick(); } catch (Exception ex) { App.Log("room: " + ex.Message); }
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
