using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Listen together: start or join a room; in a room, what's playing, who's there and what's next
    sealed class TogetherPage : Canvas
    {
        readonly MainForm shell;
        public TogetherPage(MainForm shell) { this.shell = shell; Scrollable = true; }

        protected override void Draw(Graphics g, RectangleF view)
        {
            float pad = Theme.F(36), y = Theme.F(30), w = Width - pad * 2;
            var room = shell.Room;
            var st = room?.State;
            var glow = room != null && st?.Now != null ? Theme.Accent : Color.FromArgb(120, 70, 255);
            using (var b = new LinearGradientBrush(new RectangleF(0, -1, Width, Theme.F(320)), Theme.Alpha(glow, 70), Theme.Alpha(glow, 0), 90f))
            { b.WrapMode = WrapMode.TileFlipXY; g.FillRectangle(b, 0, 0, Width, Theme.F(320)); }

            Theme.Write(g, "LISTEN TOGETHER", Theme.Font(12, FontStyle.Regular, true), Theme.AccentText, new RectangleF(pad, y, w, Theme.F(20)));
            if (room == null) { DrawLobby(g, pad, y + Theme.F(24), w); return; }

            string title = room.IsHost ? "Your room" : (st.Host.Length > 0 ? st.Host + "'s room" : "The room");
            Theme.Write(g, title, Theme.Font(34, FontStyle.Bold), Theme.Text, new RectangleF(pad, y + Theme.F(22), w, Theme.F(50)));
            var people = st.People.Count > 0 ? string.Join(", ", st.People) + (st.People.Count == 1 ? " is here" : " are listening") : "";
            Theme.Write(g, people, Theme.Font(14), Theme.Sub, new RectangleF(pad, y + Theme.F(74), w, Theme.F(24)));
            y += Theme.F(112);

            // the buttons
            float bx = pad;
            if (room.IsHost)
            {
                bool ready = room.Invite.Length > 0;
                bx = Pill(g, "copy", bx, y, ready ? "Copy invite link" : "Making the link…", () =>
                {
                    if (room.Invite.Length == 0) return;
                    try { Clipboard.SetText(room.Invite); shell.Toast("Link copied. Send it to your friend (Discord, text…)"); } catch { }
                }, ready, ready ? "copies" : "refresh", 40).Right + Theme.F(12);
            }
            bx = Pill(g, "find", bx, y, "Add songs", () => { using (var f = new RoomSearchForm(shell)) f.ShowDialog(shell); }, !room.IsHost, "plus", 40).Right + Theme.F(12);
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
            if (room.IsHost && room.Invite.Length > 0 && note.Length == 0)
                note = "Invite link: " + room.Invite + "  — it works until you end the room or close AURA.";
            if (note.Length > 0)
            {
                Theme.Write(g, note, Theme.Font(13), Theme.Faint, new RectangleF(pad, y, w, Theme.F(40)), Theme.Wrap);
                y += Theme.F(44);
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
                Theme.Write(g, "Add a song: press Add songs, or right-click any song → Add to the room.", Theme.Font(14), Theme.Sub, new RectangleF(tx, cr.Y + Theme.F(62), tw, Theme.F(48)), Theme.Wrap);
            }
            else
            {
                Theme.Write(g, "NOW PLAYING", Theme.Font(11.5f, FontStyle.Regular, true), Theme.AccentText, new RectangleF(tx, cr.Y + Theme.F(6), tw, Theme.F(18)));
                Theme.Write(g, now.Name, Theme.Font(26, FontStyle.Bold), Theme.Text, new RectangleF(tx, cr.Y + Theme.F(26), tw, Theme.F(40)));
                Theme.Write(g, now.Artist, Theme.Font(15), Theme.Sub, new RectangleF(tx, cr.Y + Theme.F(68), tw, Theme.F(24)));
                Theme.Write(g, "Added by " + now.By, Theme.Font(13), Theme.Faint, new RectangleF(tx, cr.Y + Theme.F(94), tw, Theme.F(22)));
                // progress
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
            }
            y = card.Bottom + Theme.F(34);

            // up next
            Theme.Write(g, "Up next", Theme.Font(20, FontStyle.Bold), Theme.Text, new RectangleF(pad, y, w, Theme.F(30)));
            y += Theme.F(42);
            if (st.Queue.Count == 0)
            {
                Theme.Write(g, "Nothing yet. Everyone can add songs, from " + (room.IsHost ? "your library, and your friends can send their own" : "the host's library or your own (right-click a song → Add to the room)") + ".", Theme.Font(14), Theme.Sub, new RectangleF(pad, y, w, Theme.F(44)), Theme.Wrap);
                y += Theme.F(50);
            }
            float rh = Theme.F(56);
            for (int i = 0; i < st.Queue.Count; i++)
            {
                var s = st.Queue[i];
                var r = new RectangleF(pad - Theme.F(10), y, w + Theme.F(20), rh);
                if (r.Bottom >= view.Top && r.Top <= view.Bottom)
                {
                    string id = "q:" + s.Qid;
                    bool hot = HoverStarts(id);
                    if (hot) Theme.Fill(g, Theme.Surface, r, Theme.F(8));
                    Theme.Write(g, (i + 1).ToString(), Theme.Font(13), Theme.Faint, new RectangleF(r.X, r.Y, Theme.F(40), rh), Theme.Center);
                    var ar = new RectangleF(r.X + Theme.F(44), r.Y + Theme.F(8), rh - Theme.F(16), rh - Theme.F(16));
                    var im = room.ArtFor(s);
                    if (im != null) Theme.Image(g, im, ar, Theme.F(4)); else Theme.NoArt(g, ar, Theme.F(4), s.Qid.GetHashCode(), false, "note");
                    float x2 = ar.Right + Theme.F(14), cw = r.Right - x2 - Theme.F(240);
                    Theme.Write(g, s.Name, Theme.Font(14.5f), Theme.Text, new RectangleF(x2, r.Y + Theme.F(8), cw, Theme.F(22)));
                    Theme.Write(g, s.Artist, Theme.Font(13), Theme.Sub, new RectangleF(x2, r.Y + Theme.F(29), cw, Theme.F(20)));
                    Theme.Write(g, "added by " + s.By, Theme.Font(13), Theme.Faint, new RectangleF(r.Right - Theme.F(240), r.Y, Theme.F(150), rh));
                    Theme.Write(g, Theme.Time(s.Dur), Theme.Font(13), Theme.Faint, new RectangleF(r.Right - Theme.F(96), r.Y, Theme.F(50), rh), Theme.Right);
                    AddHit(id, r, null);
                    if (hot) IconButton(g, id + ":x", new RectangleF(r.Right - Theme.F(40), r.Y + (rh - Theme.F(30)) / 2, Theme.F(30), Theme.F(30)), "close", () => room.Remove(s.Qid), "Take it out of the queue");
                }
                y += rh;
            }
            ContentHeight = y + Theme.F(40);
        }

        void DrawLobby(Graphics g, float pad, float y, float w)
        {
            Theme.Write(g, "Listen together", Theme.Font(34, FontStyle.Bold), Theme.Text, new RectangleF(pad, y, w, Theme.F(50)));
            Theme.Write(g, "Hear the same song at the same second as a friend, wherever they are, and both add songs to the queue.", Theme.Font(15), Theme.Sub, new RectangleF(pad, y + Theme.F(54), Math.Min(w, Theme.F(760)), Theme.F(48)), Theme.Wrap);
            y += Theme.F(124);
            float gap = Theme.F(20), cw = Math.Min((w - gap) / 2, Theme.F(460)), ch = Theme.F(236);
            Card(g, new RectangleF(pad, y, cw, ch), "radio", "Start a room",
                "Your friend hears what you play. AURA makes a private link for the room; send it to them. Your PC plays the songs, so keep AURA open.",
                "start", "Start a room", shell.StartRoom, Color.FromArgb(120, 70, 255), Color.FromArgb(40, 150, 255));
            Card(g, new RectangleF(pad + cw + gap, y, cw, ch), "together", "Join a room",
                "Got a link from a friend? Paste it here. You'll hear their room, and you can add songs from their library or your own.",
                "join", "Join a room", () => shell.JoinRoom(), Color.FromArgb(20, 190, 150), Color.FromArgb(20, 110, 200));
            y += ch + Theme.F(26);
            string name = shell.Prefs.TogetherName.Length > 0 ? shell.Prefs.TogetherName : Environment.UserName;
            Theme.Write(g, "Your name in rooms: " + name, Theme.Font(13.5f), Theme.Sub, new RectangleF(pad, y + Theme.F(7), Theme.F(320), Theme.F(22)));
            Pill(g, "name", pad + Math.Min(Theme.F(330), Theme.Measure(g, "Your name in rooms: " + name, Theme.Font(13.5f)) + Theme.F(14)), y, "Change", shell.ChangeRoomName, false, null, 32);
            y += Theme.F(56);
            Theme.Write(g, "The link goes through Cloudflare's free quick tunnels (AURA gets their small helper once, about 60 MB). Only people with the link can join, and it stops working when the room ends.", Theme.Font(12.5f), Theme.Faint, new RectangleF(pad, y, Math.Min(w, Theme.F(760)), Theme.F(40)), Theme.Wrap);
            ContentHeight = y + Theme.F(60);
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

    // Find songs to add to the room: in the host's library, or (for a friend) in your own
    sealed class RoomSearchForm : Form
    {
        readonly MainForm shell;
        readonly TextBox box;
        readonly ListBox list;
        readonly Button add, mine, theirs;
        readonly Timer wait = new Timer { Interval = 350 };
        bool fromMine;
        List<RoomSong> results = new List<RoomSong>();
        int ask;

        public RoomSearchForm(MainForm shell)
        {
            this.shell = shell;
            var room = shell.Room;
            Text = "Add songs to the room";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Surface; ForeColor = Theme.Text; Font = Theme.Font(14);
            ClientSize = new Size(Theme.P(560), Theme.P(520));
            int top = Theme.P(16);
            if (!room.IsHost)
            {
                theirs = Tab(room.State.Host.Length > 0 ? room.State.Host + "'s songs" : "Host's songs", Theme.P(18), top, () => { fromMine = false; Run(); });
                mine = Tab("My songs", Theme.P(18) + Theme.P(150), top, () => { fromMine = true; Run(); });
                Controls.Add(theirs); Controls.Add(mine);
                top += Theme.P(46);
            }
            box = new TextBox { Location = new Point(Theme.P(18), top), Width = Theme.P(524), BackColor = Theme.Surface2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(15) };
            list = new ListBox
            {
                Location = new Point(Theme.P(18), top + Theme.P(44)), Size = new Size(Theme.P(524), ClientSize.Height - top - Theme.P(44) - Theme.P(66)),
                BackColor = Theme.Bg, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Theme.P(44),
                SelectionMode = SelectionMode.MultiExtended, IntegralHeight = false,
            };
            list.DrawItem += DrawRow;
            list.DoubleClick += (s, e) => Add();
            add = new Button { Text = "Add to the room", FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.White, Size = new Size(Theme.P(170), Theme.P(38)), Location = new Point(ClientSize.Width - Theme.P(188), ClientSize.Height - Theme.P(52)) };
            var close = new Button { Text = "Done", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, BackColor = Theme.Surface2, ForeColor = Theme.Text, Size = new Size(Theme.P(100), Theme.P(38)), Location = new Point(ClientSize.Width - Theme.P(300), ClientSize.Height - Theme.P(52)) };
            add.FlatAppearance.BorderSize = 0; close.FlatAppearance.BorderSize = 0;
            add.Click += (s, e) => Add();
            Controls.AddRange(new Control[] { box, list, add, close });
            CancelButton = close;
            box.TextChanged += (s, e) => { wait.Stop(); wait.Start(); };
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (list.SelectedIndices.Count > 0) Add(); else Run(); } if (e.KeyCode == Keys.Down && list.Items.Count > 0) { list.Focus(); list.SelectedIndex = 0; } };
            wait.Tick += (s, e) => { wait.Stop(); Run(); };
            Shown += (s, e) => box.Focus();
            HandleCreated += (s, e) => Win.DarkTitle(Handle);
            FormClosed += (s, e) => wait.Dispose();
            Mark();
        }

        Button Tab(string text, int x, int y, Action click)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, Size = new Size(Theme.P(140), Theme.P(34)), Location = new Point(x, y), ForeColor = Theme.Text };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (s, e) => { click(); Mark(); };
            return b;
        }

        void Mark()
        {
            if (theirs == null) return;
            theirs.BackColor = fromMine ? Theme.Surface2 : Theme.Accent;
            mine.BackColor = fromMine ? Theme.Accent : Theme.Surface2;
            theirs.ForeColor = fromMine ? Theme.Text : Color.White; mine.ForeColor = fromMine ? Color.White : Theme.Text;
        }

        void Run()
        {
            var q = box.Text.Trim();
            var room = shell.Room;
            if (room == null) { Close(); return; }
            int me = ++ask;
            if (q.Length == 0) { Show(new List<RoomSong>()); return; }
            if (fromMine)
            {
                var sq = new SearchQuery(q, shell.Lib, null);
                Show(shell.Lib.Tracks.Where(sq.Matches).OrderByDescending(t => t.Plays).Take(60).Select(t => new RoomSong { Id = t.Id, Title = t.Name, Artist = t.Artist, Dur = t.Duration }).ToList());
                return;
            }
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                var res = room.Search(q);
                try { BeginInvoke((Action)(() => { if (me == ask && !IsDisposed) { if (res == null) shell.Toast("Couldn't search the room"); Show(res ?? new List<RoomSong>()); } })); } catch { }
            });
        }

        void Show(List<RoomSong> res)
        {
            results = res;
            list.BeginUpdate(); list.Items.Clear();
            foreach (var r in res) list.Items.Add(r.Name);
            list.EndUpdate();
        }

        void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= results.Count) return;
            var r = results[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel ? Theme.Surface2 : Theme.Bg)) e.Graphics.FillRectangle(b, e.Bounds);
            var bd = e.Bounds;
            TextRenderer.DrawText(e.Graphics, r.Name, Theme.Font(13.5f), new Rectangle(bd.X + Theme.P(10), bd.Y + Theme.P(3), bd.Width - Theme.P(80), Theme.P(22)), Theme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, r.Artist, Theme.Font(12), new Rectangle(bd.X + Theme.P(10), bd.Y + Theme.P(23), bd.Width - Theme.P(80), Theme.P(18)), Theme.Sub, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, Theme.Time(r.Dur), Theme.Font(12), new Rectangle(bd.Right - Theme.P(70), bd.Y, Theme.P(60), bd.Height), Theme.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        void Add()
        {
            var room = shell.Room;
            if (room == null) { Close(); return; }
            var picked = list.SelectedIndices.Cast<int>().Where(i => i < results.Count).Select(i => results[i]).ToList();
            if (picked.Count == 0) return;
            if (fromMine) shell.AddToRoom(picked.Select(p => shell.Lib.Get(p.Id)).Where(t => t != null).ToList());
            else { foreach (var p in picked) room.Add(p.Id); shell.Toast(picked.Count == 1 ? "Added to the room: " + picked[0].Name : "Added " + picked.Count + " songs to the room"); }
            list.ClearSelected();
        }
    }
}
