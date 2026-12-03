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
            try { h = new RoomHost(Lib, name, Environment.GetEnvironmentVariable("AURA_TOGETHER_LOCAL") != "1"); }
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
            EnterRoom(new RoomGuest(link, name));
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
                if (!Player.IsPlaying) Bar.Invalidate();
            };
            roomTimer.Start();
            Go(new Route("together"));
            Side?.Invalidate();
        }

        public void LeaveRoom(bool say = true)
        {
            if (Room == null) return;
            roomTimer?.Stop(); roomTimer?.Dispose(); roomTimer = null;
            try { RoomAudio?.Dispose(); } catch { }
            try { Room.Dispose(); } catch { }
            RoomAudio = null; Room = null;
            Side?.Invalidate();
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
