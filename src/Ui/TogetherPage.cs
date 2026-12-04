using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Listen together: start or join a room; in a room, what's playing, who's there, what's next and what played
    sealed class TogetherPage : Canvas
    {
        readonly MainForm shell;
        public TogetherPage(MainForm shell) { this.shell = shell; Scrollable = true; }

        // dragging a song in the queue to a new place
        string dragQid; float dragY = -1; int dropAt = -1;
        readonly List<(string qid, RectangleF r)> rowRects = new List<(string, RectangleF)>();

        protected override void Draw(Graphics g, RectangleF view)
        {
            float pad = Theme.F(36), y = Theme.F(30), w = Width - pad * 2;
            var room = shell.Room;
            var st = room?.State;
            var glow = room != null && st?.Now != null ? Theme.Accent : Color.FromArgb(120, 70, 255);
            using (var b = new LinearGradientBrush(new RectangleF(0, -1, Width, Theme.F(320)), Theme.Alpha(glow, 70), Theme.Alpha(glow, 0), 90f))
            { b.WrapMode = WrapMode.TileFlipXY; g.FillRectangle(b, 0, 0, Width, Theme.F(320)); }

            Theme.Write(g, "LISTEN TOGETHER", Theme.Font(12, FontStyle.Regular, true), Theme.AccentText, new RectangleF(pad, y, w, Theme.F(20)));
            if (room == null) { DrawLobby(g, view, pad, y + Theme.F(24), w); return; }

            string title = room.IsHost ? "Your room" : (st.Host.Length > 0 ? st.Host + "'s room" : "The room");
            Theme.Write(g, title, Theme.Font(34, FontStyle.Bold), Theme.Text, new RectangleF(pad, y + Theme.F(22), w, Theme.F(50)));
            var people = st.People.Count > 0 ? string.Join(", ", st.People) + (st.People.Count == 1 ? " is here" : " are listening") : "";
            Theme.Write(g, people, Theme.Font(14), Theme.Sub, new RectangleF(pad, y + Theme.F(74), w, Theme.F(24)));
            y += Theme.F(112);

            // the buttons
            float bx = pad;
            bx = Pill(g, "find", bx, y, "Add songs", () => RoomAddForm.Open(shell), true, "plus", 40).Right + Theme.F(12);
            bx = Pill(g, "radio", bx, y, st.RadioOn ? "Room radio: on" : "Room radio: off", () => room.SetRadio(!st.RadioOn), false, "radio", 40,
                st.RadioOn ? "When the queue runs out, the room keeps going with songs like the last ones. Click to turn it off" : "Turn on: when the queue runs out, the room keeps going with songs like the last ones").Right + Theme.F(12);
            Pill(g, "leave", bx, y, room.IsHost ? "End the room" : "Leave", () =>
            {
                if (room.IsHost && st.People.Count > 1 && MessageBox.Show(shell, "End the room for everyone?", "Listen together", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                shell.LeaveRoom();
            }, false, "close", 40);
            y += Theme.F(56);

            // what's going on
            string note = room.Status;
            var ra = shell.RoomAudio;
            if (note.Length == 0 && ra != null && ra.Held) note = "You're playing your own music, so the room is quiet here. Pause it to hear the room again.";
            else if (note.Length == 0 && ra != null && ra.Waiting) note = "Getting the song from the room…";
            if (note.Length > 0)
            {
                Theme.Write(g, note, Theme.Font(13), Theme.Faint, new RectangleF(pad, y, w, Theme.F(40)), Theme.Wrap);
                y += Theme.F(44);
            }

            // the room code, big, for the host to give out
            if (room is RoomHost rh0)
            {
                var kr = new RectangleF(pad, y, w, Theme.F(92));
                Theme.Fill(g, Theme.Alpha(Theme.Accent, 38), kr, Theme.F(14));
                Theme.Write(g, "ROOM CODE", Theme.Font(11.5f, FontStyle.Regular, true), Theme.AccentText, new RectangleF(kr.X + Theme.F(22), kr.Y + Theme.F(14), Theme.F(200), Theme.F(18)));
                bool ready = rh0.CodeReady, linkReady = room.Invite.Length > 0;
                string big = ready ? RoomCode.Show(rh0.Code) : rh0.CodeFailed ? "No code" : "· · ·";
                var cf = Theme.Font(30, FontStyle.Bold);
                Theme.Write(g, big, cf, ready ? Theme.Text : Theme.Faint, new RectangleF(kr.X + Theme.F(22), kr.Y + Theme.F(32), Theme.F(260), Theme.F(46)));
                float cx2 = kr.X + Theme.F(22) + Math.Max(Theme.F(170), Theme.Measure(g, big, cf) + Theme.F(24));
                string how = ready ? "Your friend opens AURA → Listen together → Join a room, and types this code."
                    : rh0.CodeFailed ? "Couldn't make a code (ntfy.sh didn't answer). Send your friend the room link instead: it works the same."
                    : linkReady ? "Making the code…" : "Making the room's link…";
                float bw2 = PillWidth(g, "Copy code", "copies") + PillWidth(g, "Copy link", "copies") + Theme.F(30);
                Theme.Write(g, how, Theme.Font(13.5f), Theme.Sub, new RectangleF(cx2, kr.Y + Theme.F(16), kr.Right - cx2 - bw2 - Theme.F(10), kr.Height - Theme.F(32)), Theme.Wrap);
                float px2 = kr.Right - Theme.F(20) - bw2 + Theme.F(10);
                px2 = Pill(g, "copycode", px2, kr.Y + Theme.F(26), "Copy code", () =>
                {
                    try { Clipboard.SetText("Join my AURA room: " + RoomCode.Show(rh0.Code)); shell.Toast("Code copied. Send it to your friend"); } catch { }
                }, ready, "copies", 40).Right + Theme.F(10);
                Pill(g, "copy", px2, kr.Y + Theme.F(26), "Copy link", () =>
                {
                    if (room.Invite.Length == 0) return;
                    try { Clipboard.SetText(room.Invite); shell.Toast("Link copied. Your friend can paste it in Join a room"); } catch { }
                }, !ready && linkReady, "copies", 40, linkReady ? room.Invite : "Making the link…");
                y += kr.Height + Theme.F(24);
            }

            // now playing
            float cs = Math.Min(Theme.F(220), w * 0.32f);
            var card = new RectangleF(pad, y, w, cs + Theme.F(40));
            Theme.Fill(g, Theme.Alpha(Theme.Surface, 220), card, Theme.F(14));
            var cr = new RectangleF(pad + Theme.F(20), y + Theme.F(20), cs, cs);
            var now = st.Now;
            var img = now == null ? null : room.ArtFor(now);
            if (img != null) Theme.Image(g, img, cr, Theme.F(10));
            else Theme.NoArt(g, cr, Theme.F(10), (now?.Qid ?? "").GetHashCode(), false, now == null ? "radio" : "note");
            float tx = cr.Right + Theme.F(26), tw = card.Right - tx - Theme.F(24);
            if (now == null)
            {
                Theme.Write(g, "Nothing playing", Theme.Font(24, FontStyle.Bold), Theme.Text, new RectangleF(tx, cr.Y + Theme.F(20), tw, Theme.F(36)));
                Theme.Write(g, "Add a song: press Add songs, or right-click any song → " + (room.IsHost ? "Add to the room" : "Send to the room") + ".", Theme.Font(14), Theme.Sub, new RectangleF(tx, cr.Y + Theme.F(62), tw, Theme.F(48)), Theme.Wrap);
            }
            else
            {
                Theme.Write(g, "NOW PLAYING", Theme.Font(11.5f, FontStyle.Regular, true), Theme.AccentText, new RectangleF(tx, cr.Y + Theme.F(6), tw, Theme.F(18)));
                Theme.Write(g, now.Name, Theme.Font(26, FontStyle.Bold), Theme.Text, new RectangleF(tx, cr.Y + Theme.F(26), tw, Theme.F(40)));
                Theme.Write(g, now.Artist, Theme.Font(15), Theme.Sub, new RectangleF(tx, cr.Y + Theme.F(68), tw, Theme.F(24)));
                Theme.Write(g, "Added by " + now.By, Theme.Font(13), Theme.Faint, new RectangleF(tx, cr.Y + Theme.F(94), tw, Theme.F(22)));
                double pos = st.PosNow, dur = Math.Max(1, now.Dur);
                float py = cr.Bottom - Theme.F(70);
                var bar = new RectangleF(tx, py, tw, Theme.F(5));
                Theme.Fill(g, Theme.Surface2, bar, Theme.F(3));
                Theme.Fill(g, Theme.Accent, new RectangleF(bar.X, bar.Y, (float)(bar.Width * Math.Min(1, pos / dur)), bar.Height), Theme.F(3));
                Theme.Write(g, Theme.Time(pos), Theme.Font(12), Theme.Faint, new RectangleF(tx, py + Theme.F(10), Theme.F(80), Theme.F(18)));
                Theme.Write(g, Theme.Time(dur), Theme.Font(12), Theme.Faint, new RectangleF(bar.Right - Theme.F(80), py + Theme.F(10), Theme.F(80), Theme.F(18)), Theme.Right);
                var pr = new RectangleF(tx, cr.Bottom - Theme.F(40), Theme.F(44), Theme.F(44));
                PlayButton(g, "toggle", pr, st.Playing, room.Toggle, st.Playing ? "Pause for everyone" : "Play for everyone");
                IconButton(g, "skip", new RectangleF(pr.Right + Theme.F(14), pr.Y + Theme.F(4), Theme.F(36), Theme.F(36)), "next", room.Skip, "Skip, for everyone");
                float lx = pr.Right + Theme.F(64);
                if (shell is MainForm mf)
                {
                    var mine = mf.RoomMine(now);
                    IconButton(g, "rfav", new RectangleF(lx, pr.Y + Theme.F(3), Theme.F(38), Theme.F(38)), mf.RoomSaving(now) ? "download" : "heart", () => mf.RoomFavorite(now), mf.RoomFavTip(now), mine?.Fav == true, filled: mine?.Fav == true, circleBg: true, dot: false);
                    lx += Theme.F(48);
                    if (mine == null && !mf.RoomSaving(now))
                        lx = Pill(g, "rsave", lx, pr.Y + Theme.F(4), "Save to my library", () => mf.SaveRoomSong(now, false), false, "download", 36, "Keep this song: it's copied into your music folder (From Listen together)").Right + Theme.F(8);
                }
                Pill(g, "lyrics", lx, pr.Y + Theme.F(4), "Lyrics", () => shell.Go(new Route("now")), false, "mic", 36, "The room's song in Now Playing, with its lyrics");
            }
            y = card.Bottom + Theme.F(34);

            // up next: drag a song to move it
            Theme.Write(g, "Up next", Theme.Font(20, FontStyle.Bold), Theme.Text, new RectangleF(pad, y, w, Theme.F(30)));
            if (st.Queue.Count > 1) Theme.Write(g, "Drag a song to move it", Theme.Font(12.5f), Theme.Faint, new RectangleF(pad + Theme.F(110), y + Theme.F(8), w, Theme.F(20)));
            y += Theme.F(42);
            if (st.Queue.Count == 0)
            {
                Theme.Write(g, st.RadioOn ? "The room radio picks the next song when this one is nearly over. Or add your own." :
                    "Nothing yet. Everyone can add songs, from " + (room.IsHost ? "your library, and your friends can send their own" : "the host's library or your own (right-click a song → Send to the room)") + ".",
                    Theme.Font(14), Theme.Sub, new RectangleF(pad, y, w, Theme.F(44)), Theme.Wrap);
                y += Theme.F(50);
            }
            float rh = Theme.F(56);
            rowRects.Clear();
            float listTop = y;
            for (int i = 0; i < st.Queue.Count; i++)
            {
                var s = st.Queue[i];
                var r = new RectangleF(pad - Theme.F(10), y, w + Theme.F(20), rh);
                rowRects.Add((s.Qid, r));
                if (r.Bottom >= view.Top && r.Top <= view.Bottom) QueueRow(g, room, s, i, r, rh);
                y += rh;
            }
            // where a dragged song would land
            if (dragQid != null && dragY >= 0 && rowRects.Count > 0)
            {
                dropAt = Math.Max(0, Math.Min(rowRects.Count, (int)Math.Round((dragY - listTop) / rh)));
                float ly = listTop + dropAt * rh;
                Theme.Fill(g, Theme.AccentText, new RectangleF(pad, ly - Theme.F(1.5f), w, Theme.F(3)), Theme.F(1.5f));
            }

            // played in this room (kept: it's also under Past rooms after the room ends)
            y += Theme.F(30);
            var here = History(shell.RoomId).FirstOrDefault();
            int heard = here?.Songs.Count ?? 0;
            Theme.Write(g, "Played in this room", Theme.Font(20, FontStyle.Bold), Theme.Text, new RectangleF(pad, y, w, Theme.F(30)));
            if (heard > 0) Pill(g, "savepl", pad + Theme.F(250), y - Theme.F(1), "Save as playlist", () => Save(here), false, "playlist", 32, "Keep the songs that played as a playlist in your library");
            y += Theme.F(44);
            if (heard == 0)
            {
                Theme.Write(g, "Songs show up here once you've heard them in the room. They're kept after the room ends too (Listen together → Past rooms).", Theme.Font(14), Theme.Sub, new RectangleF(pad, y, w, Theme.F(44)), Theme.Wrap);
                y += Theme.F(50);
            }
            else foreach (var s in here.Songs.AsEnumerable().Reverse().Take(100)) y = HeardRow(g, view, s, pad, w, y, true);
            ContentHeight = y + Theme.F(40);
        }

        void QueueRow(Graphics g, IRoom room, RoomSong s, int i, RectangleF r, float rh)
        {
            string id = "q:" + s.Qid;
            bool hot = HoverStarts(id), dragged = dragQid == s.Qid;
            if (hot || dragged) Theme.Fill(g, dragged ? Theme.Alpha(Theme.Accent, 50) : Theme.Surface, r, Theme.F(8));
            // a grip on the left, the number otherwise
            if (hot) { for (int k = 0; k < 3; k++) for (int j = 0; j < 2; j++) Theme.Fill(g, Theme.Faint, new RectangleF(r.X + Theme.F(15) + j * Theme.F(6), r.Y + rh / 2 - Theme.F(8) + k * Theme.F(6), Theme.F(3), Theme.F(3)), Theme.F(1.5f)); }
            else Theme.Write(g, (i + 1).ToString(), Theme.Font(13), Theme.Faint, new RectangleF(r.X, r.Y, Theme.F(40), rh), Theme.Center);
            var ar = new RectangleF(r.X + Theme.F(44), r.Y + Theme.F(8), rh - Theme.F(16), rh - Theme.F(16));
            var im = room.ArtFor(s);
            if (im != null) Theme.Image(g, im, ar, Theme.F(4)); else Theme.NoArt(g, ar, Theme.F(4), s.Qid.GetHashCode(), false, s.Radio ? "radio" : "note");
            float x2 = ar.Right + Theme.F(14), cw = r.Right - x2 - Theme.F(330);
            Theme.Write(g, s.Name, Theme.Font(14.5f), Theme.Text, new RectangleF(x2, r.Y + Theme.F(8), cw, Theme.F(22)));
            Theme.Write(g, s.Artist, Theme.Font(13), Theme.Sub, new RectangleF(x2, r.Y + Theme.F(29), cw, Theme.F(20)));
            Theme.Write(g, s.Radio ? "picked by the room radio" : "added by " + s.By, Theme.Font(13), s.Radio ? Theme.AccentText : Theme.Faint, new RectangleF(r.Right - Theme.F(320), r.Y, Theme.F(180), rh));
            Theme.Write(g, Theme.Time(s.Dur), Theme.Font(13), Theme.Faint, new RectangleF(r.Right - Theme.F(130), r.Y, Theme.F(46), rh), Theme.Right);
            var h = AddHit(id, r, null);
            h.Cursor = Cursors.SizeAll;
            var qid = s.Qid;
            h.DragTo = p => { if (dragQid == null) dragQid = qid; dragY = p.Y; Invalidate(); };
            h.DragEnd = () =>
            {
                if (dragQid != null && dropAt >= 0)
                {
                    int from = rowRects.FindIndex(x => x.qid == dragQid);
                    int to = dropAt > from ? dropAt - 1 : dropAt;
                    if (from >= 0 && to != from) room.Move(dragQid, to);
                }
                dragQid = null; dragY = -1; dropAt = -1; Invalidate();
            };
            if (hot && dragQid == null)
            {
                if (i > 0) IconButton(g, id + ":next", new RectangleF(r.Right - Theme.F(78), r.Y + (rh - Theme.F(30)) / 2, Theme.F(30), Theme.F(30)), "forward", () => room.Move(qid, 0), "Play next");
                IconButton(g, id + ":x", new RectangleF(r.Right - Theme.F(40), r.Y + (rh - Theme.F(30)) / 2, Theme.F(30), Theme.F(30)), "close", () => room.Remove(qid), "Take it out of the queue");
            }
        }

        float HeardRow(Graphics g, RectangleF view, RoomHeard s, float pad, float w, float y, bool showBy)
        {
            var r = new RectangleF(pad - Theme.F(10), y, w + Theme.F(20), Theme.F(46));
            if (r.Bottom >= view.Top && r.Top <= view.Bottom)
            {
                var t = s.TrackId > 0 ? shell.Lib.Get(s.TrackId) : null;
                var ar = new RectangleF(r.X + Theme.F(10), r.Y + Theme.F(6), Theme.F(34), Theme.F(34));
                var im = Art.Get(t);
                if (im != null) Theme.Image(g, im, ar, Theme.F(4)); else Theme.NoArt(g, ar, Theme.F(4), (s.Title + s.Artist).GetHashCode(), false, "note");
                float x2 = ar.Right + Theme.F(14), cw = r.Right - x2 - Theme.F(300);
                Theme.Write(g, s.Title + (s.Artist.Length > 0 ? "  ·  " + s.Artist : ""), Theme.Font(13.5f), t != null ? Theme.Text : Theme.Sub, new RectangleF(x2, r.Y, cw, r.Height));
                Theme.Write(g, (showBy ? "added by " + s.By + "  ·  " : "") + DateTimeOffset.FromUnixTimeSeconds((long)s.Ts).LocalDateTime.ToString("h:mm tt"), Theme.Font(12.5f), Theme.Faint, new RectangleF(r.Right - Theme.F(290), r.Y, Theme.F(280), r.Height), Theme.Right);
                if (t != null)
                {
                    var tt = t;
                    var h = AddHit("heard:" + s.Ts + s.Title, r, null, "Right-click for the song's menu");
                    h.Double = () => shell.Player.PlayList(new List<long> { tt.Id }, 0);
                    h.Right = pt => shell.TrackMenu(new List<Track> { tt }, pt, new TrackContext());
                }
            }
            return y + Theme.F(46);
        }

        // the room history, read again at most every 2 seconds (the page redraws often)
        List<PastRoom> histCache; string histFor; int histAt;
        List<PastRoom> History(string only)
        {
            if (histCache != null && histFor == (only ?? "*") && unchecked(Environment.TickCount - histAt) < 2000) return histCache;
            histCache = RoomLog.Rooms(shell.Lib, 20, only); histFor = only ?? "*"; histAt = Environment.TickCount;
            return histCache;
        }

        void Save(PastRoom r)
        {
            string name = (r.Mine ? "My room" : (r.Host.Length > 0 ? r.Host + "'s room" : "Room")) + " · " + DateTimeOffset.FromUnixTimeSeconds((long)r.Start).LocalDateTime.ToString("MMM d");
            var (p, missing) = RoomLog.SaveAsPlaylist(shell.Lib, r, name);
            if (p == null) { shell.Toast("None of those songs are in your library"); return; }
            shell.Toast("Saved \"" + p.Name + "\": " + Theme.Count(p.Items.Count, "song") + (missing > 0 ? " (" + missing + " aren't in your library)" : ""));
        }

        // the songs that played, as a playlist of your own: songs from your library as they are, and for a
        // friend's songs, the same song (title and artist) when it's in your library too
        internal void SavePlayed(RoomState st)
        {
            var room = shell.Room;
            if (room == null) return;
            var ids = new List<long>(); int missing = 0;
            var byName = shell.Lib.Tracks.GroupBy(t => LyricsOnline.Norm(t.Name) + "|" + t.ArtistKey).ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.Plays).First());
            foreach (var s in st.Played.AsEnumerable().Reverse())
            {
                Track t = null;
                if (room.IsHost) { var rt = room.TrackFor(s); if (rt != null && rt.Id > 0) t = rt; }
                if (t == null) byName.TryGetValue(LyricsOnline.Norm(s.Name) + "|" + Library.ArtistKeyOf(s.Artist.Length > 0 ? s.Artist : "Unknown artist"), out t);
                if (t == null) { missing++; continue; }
                if (!ids.Contains(t.Id)) ids.Add(t.Id);
            }
            if (ids.Count == 0) { shell.Toast("None of the songs that played are in your library"); return; }
            var name = (room.IsHost ? "My room" : (st.Host.Length > 0 ? st.Host + "'s room" : "Room")) + " · " + DateTime.Now.ToString("MMM d");
            var p = shell.Lib.CreatePlaylist(name, ids);
            shell.Toast("Saved \"" + p.Name + "\": " + Theme.Count(ids.Count, "song") + (missing > 0 ? " (" + missing + " aren't in your library)" : ""));
        }

        string openRoom;
        void DrawLobby(Graphics g, RectangleF view, float pad, float y, float w)
        {
            Theme.Write(g, "Listen together", Theme.Font(34, FontStyle.Bold), Theme.Text, new RectangleF(pad, y, w, Theme.F(50)));
            Theme.Write(g, "Hear the same song at the same second as a friend, wherever they are, and both add songs to the queue.", Theme.Font(15), Theme.Sub, new RectangleF(pad, y + Theme.F(54), Math.Min(w, Theme.F(760)), Theme.F(48)), Theme.Wrap);
            y += Theme.F(124);
            if (shell.Prefs.TogetherLast.Length > 0)
            {
                Pill(g, "rejoin", pad, y, "Rejoin the last room", () => shell.JoinRoom(shell.Prefs.TogetherLast), true, "together", 40, "Go back into the room you were in (if it's still open)");
                y += Theme.F(60);
            }
            float gap = Theme.F(20), cw = Math.Min((w - gap) / 2, Theme.F(460)), ch = Theme.F(236);
            Card(g, new RectangleF(pad, y, cw, ch), "radio", "Start a room",
                "Your friend hears what you play. AURA gives the room a short code (like K7Q M2X) to send them. Your PC plays the songs, so keep AURA open.",
                "start", "Start a room", shell.StartRoom, Color.FromArgb(120, 70, 255), Color.FromArgb(40, 150, 255));
            Card(g, new RectangleF(pad + cw + gap, y, cw, ch), "together", "Join a room",
                "Got a room code from a friend? Type it here (or paste their link). You'll hear their room, and you can add songs from their library or your own.",
                "join", "Join a room", () => shell.JoinRoom(), Color.FromArgb(20, 190, 150), Color.FromArgb(20, 110, 200));
            y += ch + Theme.F(26);
            string name = shell.Prefs.TogetherName.Length > 0 ? shell.Prefs.TogetherName : Environment.UserName;
            Theme.Write(g, "Your name in rooms: " + name, Theme.Font(13.5f), Theme.Sub, new RectangleF(pad, y + Theme.F(7), Theme.F(320), Theme.F(22)));
            Pill(g, "name", pad + Math.Min(Theme.F(330), Theme.Measure(g, "Your name in rooms: " + name, Theme.Font(13.5f)) + Theme.F(14)), y, "Change", shell.ChangeRoomName, false, null, 32);
            y += Theme.F(56);
            Theme.Write(g, "Rooms go through Cloudflare's free quick tunnels (AURA gets their small helper once, about 60 MB), and the code is looked up on ntfy.sh. Only people with the code or link can join, and they stop working when the room ends.", Theme.Font(12.5f), Theme.Faint, new RectangleF(pad, y, Math.Min(w, Theme.F(760)), Theme.F(40)), Theme.Wrap);
            y += Theme.F(70);

            // past rooms: what played, kept after each room ends
            Theme.Write(g, "Past rooms", Theme.Font(20, FontStyle.Bold), Theme.Text, new RectangleF(pad, y, w, Theme.F(30)));
            y += Theme.F(44);
            var past = History(null);
            if (past.Count == 0)
            {
                Theme.Write(g, "Rooms you've been in show up here, with every song that played.", Theme.Font(14), Theme.Sub, new RectangleF(pad, y, w, Theme.F(24)));
                y += Theme.F(40);
            }
            foreach (var r in past)
            {
                var rr = r;
                bool open = openRoom == r.Id;
                var hr = new RectangleF(pad - Theme.F(10), y, w + Theme.F(20), Theme.F(60));
                string hid = "past:" + r.Id;
                if (HoverStarts(hid) || open) Theme.Fill(g, Theme.Surface, hr, Theme.F(10));
                Icons.Draw(g, open ? "back" : "forward", new RectangleF(hr.X + Theme.F(14), hr.Y + Theme.F(21), Theme.F(18), Theme.F(18)), Theme.Faint);
                var when = DateTimeOffset.FromUnixTimeSeconds((long)r.Start).LocalDateTime;
                string title = (r.Mine ? "Your room" : (r.Host.Length > 0 ? r.Host + "'s room" : "A room")) + "  ·  " + when.ToString("ddd MMM d, h:mm tt");
                var others = r.People.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Where(n => n != shell.Prefs.TogetherName).ToList();
                string sub = Theme.Count(r.Songs.Count, "song") + (others.Count > 0 ? "  ·  with " + string.Join(", ", others) : "");
                Theme.Write(g, title, Theme.Font(15, FontStyle.Bold), Theme.Text, new RectangleF(hr.X + Theme.F(44), hr.Y + Theme.F(9), hr.Width - Theme.F(320), Theme.F(24)));
                Theme.Write(g, sub, Theme.Font(13), Theme.Sub, new RectangleF(hr.X + Theme.F(44), hr.Y + Theme.F(32), hr.Width - Theme.F(320), Theme.F(20)));
                AddHit(hid, hr, () => { openRoom = open ? null : rr.Id; Invalidate(); }, open ? "Hide the songs" : "Show the songs");
                float px = hr.Right - Theme.F(14) - PillWidth(g, "Save as playlist", "playlist");
                Pill(g, hid + ":save", px, hr.Y + Theme.F(13), "Save as playlist", () => Save(rr), false, "playlist", 34);
                IconButton(g, hid + ":x", new RectangleF(px - Theme.F(44), hr.Y + Theme.F(14), Theme.F(32), Theme.F(32)), "trash", () =>
                {
                    if (MessageBox.Show(shell, "Remove this room from Past rooms?", "Listen together", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                    RoomLog.Forget(shell.Lib, rr.Id); histCache = null; Invalidate();
                }, "Remove it from Past rooms");
                y += Theme.F(64);
                if (open) { foreach (var s in r.Songs) y = HeardRow(g, view, s, pad + Theme.F(30), w - Theme.F(30), y, true); y += Theme.F(10); }
            }
            ContentHeight = y + Theme.F(40);
        }

        void Card(Graphics g, RectangleF r, string icon, string title, string text, string id, string button, Action click, Color a, Color b)
        {
            Theme.Fill(g, HoverStarts(id) ? Theme.Surface2 : Theme.Alpha(Theme.Surface, 230), r, Theme.F(14));
            var ir = new RectangleF(r.X + Theme.F(24), r.Y + Theme.F(24), Theme.F(52), Theme.F(52));
            using (var path = Theme.Round(ir, Theme.F(12)))
            using (var br = new LinearGradientBrush(ir, a, b, 45f)) g.FillPath(br, path);
            Icons.Draw(g, icon, new RectangleF(ir.X + Theme.F(13), ir.Y + Theme.F(13), Theme.F(26), Theme.F(26)), Color.White);
            Theme.Write(g, title, Theme.Font(20, FontStyle.Bold), Theme.Text, new RectangleF(r.X + Theme.F(24), r.Y + Theme.F(90), r.Width - Theme.F(48), Theme.F(30)));
            Theme.Write(g, text, Theme.Font(13.5f), Theme.Sub, new RectangleF(r.X + Theme.F(24), r.Y + Theme.F(124), r.Width - Theme.F(48), Theme.F(60)), Theme.Wrap);
            AddHit(id, r, click);
            Pill(g, id + ":b", r.X + Theme.F(24), r.Bottom - Theme.F(52), button, click, true, null, 36);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Add songs to the room: search the host's library (or, for a friend, your own), with covers,
    // and an Add button on each song. With nothing typed it suggests the most played songs.
    // ---------------------------------------------------------------------------------------------
    sealed class RoomAddForm : Form
    {
        static RoomAddForm open;
        public static void Open(MainForm shell)
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            open = new RoomAddForm(shell);
            open.FormClosed += (s, e) => open = null;
            open.Show(shell);
        }

        readonly MainForm shell;
        internal readonly TextBox Box;
        internal readonly RoomAddView View;
        readonly Timer wait = new Timer { Interval = 300 }, refresh = new Timer { Interval = 400 };
        int ask;

        RoomAddForm(MainForm shell)
        {
            this.shell = shell;
            Text = "Add songs to the room";
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; KeyPreview = true;
            BackColor = Theme.Surface; ForeColor = Theme.Text;
            var wa = Screen.FromControl(shell).WorkingArea;
            Size = new Size(Theme.P(660), Math.Min(Theme.P(720), (int)(wa.Height * 0.9)));
            if (shell.IsHandleCreated) Location = new Point(shell.Left + (shell.Width - Width) / 2, shell.Top + Math.Max(20, (shell.Height - Height) / 2));
            StartPosition = FormStartPosition.Manual;
            View = new RoomAddView(shell, this) { Dock = DockStyle.Fill };
            Box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Surface2, ForeColor = Theme.Text, Font = Theme.Font(15) };
            View.Controls.Add(Box);
            Controls.Add(View);
            Box.TextChanged += (s, e) => { wait.Stop(); wait.Start(); };
            Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; View.AddFirst(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); }
            };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            wait.Tick += (s, e) => { wait.Stop(); Run(); };
            refresh.Tick += (s, e) => { if (shell.Room == null) { Close(); return; } View.Invalidate(); };
            refresh.Start();
            Shown += (s, e) => { Box.Focus(); Run(); };
            FormClosed += (s, e) => { wait.Dispose(); refresh.Dispose(); };
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (App.IsWindows) try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }

        internal void Run()
        {
            var room = shell.Room;
            if (room == null) { Close(); return; }
            var q = Box.Text.Trim();
            int me = ++ask;
            if (View.Mine)
            {
                IEnumerable<Track> found;
                if (q.Length == 0) found = shell.Lib.Tracks.Where(t => t.Plays > 0 || t.Fav).OrderByDescending(t => t.Plays).ThenByDescending(t => t.Fav).Take(40);
                else { var sq = new SearchQuery(q, shell.Lib, null); found = shell.Lib.Tracks.Where(sq.Matches).OrderByDescending(t => t.Plays).Take(60); }
                View.Show(found.Select(t => new RoomSong { Id = t.Id, Title = t.Name, Artist = t.Artist, Dur = t.Duration, Art = t.HasArt }).ToList(), q.Length == 0);
                return;
            }
            View.Searching = true; View.Invalidate();
            Together.Run(() =>
            {
                var res = room.Search(q);
                try { BeginInvoke((Action)(() => { if (me != ask || IsDisposed) return; View.Searching = false; if (res == null) shell.Toast("Couldn't search the room"); View.Show(res ?? new List<RoomSong>(), q.Length == 0); })); } catch { }
            });
        }
    }

    sealed class RoomAddView : Canvas
    {
        readonly MainForm shell;
        readonly RoomAddForm form;
        public bool Mine;                       // a friend's own library (otherwise the host's)
        public bool Searching;
        internal List<RoomSong> list = new List<RoomSong>();
        bool ideas;
        internal readonly Dictionary<string, string> state = new Dictionary<string, string>();   // "added" / "sending"
        float listTop;

        public RoomAddView(MainForm shell, RoomAddForm form) { this.shell = shell; this.form = form; Scrollable = true; BackColor = Theme.Surface; }

        public void Show(List<RoomSong> songs, bool asIdeas) { list = songs; ideas = asIdeas; ScrollTo(0, false); Invalidate(); }

        string Key(RoomSong s) => (Mine ? "m" : "h") + s.Id;

        public void AddFirst() { if (list.Count > 0) Add(list[0]); }

        internal void Add(RoomSong s)
        {
            var room = shell.Room;
            if (room == null) return;
            var k = Key(s);
            if (state.TryGetValue(k, out var was) && was != "failed") return;
            if (!Mine || room.IsHost) { room.Add(s.Id); state[k] = "added"; Invalidate(); return; }
            var t = shell.Lib.Get(s.Id);
            if (t == null) return;
            state[k] = "sending"; Invalidate();
            room.Send(t, err => { try { BeginInvoke((Action)(() => { state[k] = err == null ? "added" : "failed"; if (err != null) shell.Toast("Couldn't send " + t.Name + ": " + err); Invalidate(); })); } catch { } });
        }

        protected override void Draw(Graphics g, RectangleF view)
        {
            var room = shell.Room;
            if (room == null) return;
            float pad = Theme.F(28), w = Width - pad * 2;
            float top = Offset;      // the header stays put while the list scrolls under it
            // ---- the list
            float y = Theme.F(196), rh = Theme.F(58);
            listTop = y;
            string section = Searching ? "Searching…" : ideas ? (Mine ? "Your most played" : (room.IsHost ? "Your most played" : (room.State.Host.Length > 0 ? room.State.Host + "'s" : "The host's") + " most played")) : list.Count == 0 ? "Nothing found" : Theme.Count(list.Count, "song");
            Theme.Write(g, section.ToUpperInvariant(), Theme.Font(11.5f, FontStyle.Regular, true), Theme.Faint, new RectangleF(pad, y - Theme.F(28), w, Theme.F(20)));
            foreach (var s in list)
            {
                var r = new RectangleF(pad - Theme.F(10), y, w + Theme.F(20), rh);
                if (r.Bottom >= view.Top + Theme.F(176) && r.Top <= view.Bottom) Row(g, room, s, r, rh);
                y += rh;
            }
            ContentHeight = y + Theme.F(24);

            // ---- the header, drawn last so it covers the list scrolling under it
            var hr = new RectangleF(0, top, Width, Theme.F(176));
            using (var b = new SolidBrush(Theme.Surface)) g.FillRectangle(b, hr);
            using (var b = new LinearGradientBrush(new RectangleF(0, top - 1, Width, Theme.F(120)), Theme.Alpha(Theme.Accent, 60), Theme.Alpha(Theme.Accent, 0), 90f)) { b.WrapMode = WrapMode.TileFlipXY; g.FillRectangle(b, 0, top, Width, Theme.F(120)); }
            Theme.Write(g, "LISTEN TOGETHER", Theme.Font(11.5f, FontStyle.Regular, true), Theme.AccentText, new RectangleF(pad, top + Theme.F(20), w, Theme.F(20)));
            Theme.Write(g, "Add songs", Theme.Font(26, FontStyle.Bold), Theme.Text, new RectangleF(pad, top + Theme.F(38), w, Theme.F(40)));
            AddHit("hdr", hr, null);        // the list under the header can't be clicked through it
            IconButton(g, "close", new RectangleF(Width - pad - Theme.F(30), top + Theme.F(22), Theme.F(32), Theme.F(32)), "close", form.Close, "Done (Esc)");
            // where from: the host's songs, or your own (a friend's own songs are sent to the host)
            float ty = top + Theme.F(84);
            if (!room.IsHost)
            {
                string theirs = (room.State.Host.Length > 0 ? room.State.Host + "'s" : "The host's") + " songs";
                float x = Pill(g, "t:host", pad, ty, theirs, () => { if (Mine) { Mine = false; form.Run(); } }, !Mine, "together", 32).Right + Theme.F(8);
                Pill(g, "t:mine", x, ty, "My songs", () => { if (!Mine) { Mine = true; form.Run(); } }, Mine, "songs", 32, "Your own songs are sent to the room");
                ty += Theme.F(42);
            }
            else ty += Theme.F(4);
            // the search box (a real text box, over this)
            var sr = new RectangleF(pad, ty, w, Theme.F(40));
            Theme.Fill(g, Theme.Surface2, sr, Theme.F(20));
            Icons.Draw(g, "search", new RectangleF(sr.X + Theme.F(14), sr.Y + Theme.F(11), Theme.F(18), Theme.F(18)), Theme.Faint);
            var box = form.Box;
            var want = new Rectangle((int)(sr.X + Theme.F(42)), (int)(sr.Y - top + Theme.F(10)), (int)(sr.Width - Theme.F(60)), (int)Theme.F(22));
            if (box.Bounds != want) box.Bounds = want;
            if (box.Text.Length == 0) Theme.Write(g, Mine ? "Search your songs" : "Search songs, artists, albums", Theme.Font(14.5f), Theme.Faint, new RectangleF(sr.X + Theme.F(44), sr.Y, sr.Width, sr.Height));
            using (var pen = new Pen(Theme.Hair)) g.DrawLine(pen, 0, top + Theme.F(176) - 1, Width, top + Theme.F(176) - 1);
        }

        void Row(Graphics g, IRoom room, RoomSong s, RectangleF r, float rh)
        {
            string id = "r:" + s.Id;
            bool hot = HoverStarts(id);
            if (hot) Theme.Fill(g, Theme.Surface2, r, Theme.F(10));
            var ar = new RectangleF(r.X + Theme.F(10), r.Y + Theme.F(8), rh - Theme.F(16), rh - Theme.F(16));
            Image im = Mine ? Art.Get(shell.Lib.Get(s.Id)) : s.Art ? room.CoverOf(s.Id) : null;
            if (im != null) Theme.Image(g, im, ar, Theme.F(6)); else Theme.NoArt(g, ar, Theme.F(6), (int)s.Id, false, "note");
            float tx = ar.Right + Theme.F(14), tw = r.Right - tx - Theme.F(170);
            Theme.Write(g, s.Name, Theme.Font(14.5f), Theme.Text, new RectangleF(tx, r.Y + Theme.F(9), tw, Theme.F(22)));
            Theme.Write(g, s.Artist.Length > 0 ? s.Artist : "Unknown artist", Theme.Font(13), Theme.Sub, new RectangleF(tx, r.Y + Theme.F(30), tw, Theme.F(20)));
            state.TryGetValue(Key(s), out var st);
            string label = st == "added" ? "Added" : st == "sending" ? "Sending…" : st == "failed" ? "Try again" : "Add";
            var ss = s;
            string icon = st == "added" ? "check" : st == "sending" ? null : "plus";
            float pw = PillWidth(g, label, icon);
            Theme.Write(g, Theme.Time(s.Dur), Theme.Font(12.5f), Theme.Faint, new RectangleF(r.Right - Theme.F(24) - pw - Theme.F(50), r.Y, Theme.F(50), rh), Theme.Right);
            Pill(g, id + ":add", r.Right - Theme.F(10) - pw, r.Y + (rh - Theme.F(32)) / 2, label, () => Add(ss), st == null || st == "failed", icon, 32);
            AddHit(id, r, () => Add(ss), "Add " + s.Name).Double = () => Add(ss);
        }
    }
}
