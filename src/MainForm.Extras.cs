using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Ctrl+K quick search, performance mode, and "what's new" after an update.
    sealed partial class MainForm
    {
        public void QuickFind()
        {
            if (QuickSearch.Open != null && !QuickSearch.Open.IsDisposed) { QuickSearch.Open.Done(); return; }
            new QuickSearch(this, this).Show(this);
        }

        // ---------- performance mode ----------
        public void TogglePerformance()
        {
            Prefs.Lite = !Prefs.Lite;
            ApplyPerformance();
            Prefs.Save();
            Toast(Prefs.Lite ? "Performance mode on — no effects, fewer frames, and AURA's background work waits (P to turn off)"
                             : "Performance mode off");
        }

        public void ApplyPerformance()
        {
            App.Lite = Prefs.Lite;
            Sound.Kick();
            Bar?.Invalidate(); Page?.Invalidate();
        }

        // ---------- what's new ----------
        public static readonly (string version, string[] changes)[] Notes =
        {
            ("0.6.0", new[]
            {
                "Smart Library finds missing tags and artwork. Open it in Settings or right-click a song. You choose which changes go into your files.",
                "Compare audio with songs already analyzed on this PC. Search by artist and title using MusicBrainz, with iTunes as a fallback.",
                "Identify online lets you send a clip of up to 12 seconds to AudD. Review the match before saving.",
                "Right-click a song and choose More → Send lyrics to devices to share the words and timing. Update both devices and approve the change on the receiving device.",
            }),
            ("0.5.17", new[]
            {
                "Find lyrics now checks LRCMux as well as LRCLIB, lyrics.ovh and Genius. Filter by source and preview the words before saving.",
                "In Now Playing, click Timing to shift lyrics earlier or later for that recording.",
                "For a song with incorrect tags, enter Artist - Title in Find lyrics. Your music files stay unchanged.",
                "Timed results are preferred when their length matches your recording. Settings → Lyrics → Look again for all retries previous misses.",
            }),
            ("0.5.16", new[]
            {
                "Shuffle keeps your Play Next picks and skips songs you removed. Large queues now survive a restart.",
                "Changing the queue during crossfade or gapless playback updates the next song.",
                "AURA keeps a daily library backup in its data folder and can recover settings from the previous save.",
            }),
            ("0.5.15", new[]
            {
                "Sign in to sync: pick a name and password (Settings → Sync → Sign in) and use the same ones in AURA on your iPhone 1.0.6, or on any number of PCs and phones. No account server: the name and password make the lock itself",
                "Now more than favorites sync: playlists, your own smart playlists, and play counts. Playlists made on both before signing in are put together into one",
                "Send to iPhone: right-click a song, playlist or smart playlist → Send to iPhone. It goes straight over your home Wi-Fi, or over the internet when the phone is away from home",
                "Stats now has a Wrapped banner (minutes listened, top song, top artist), This week / This month / Last month / This year, and counts what you played on your phone too",
            }),
            ("0.5.14", new[]
            {
                "iPhone favorites sync: hearts you give here show up in AURA on your iPhone, and the other way round. Settings → iPhone favorites sync → Pair your iPhone, then type the code on the phone and click Allow here",
                "It's locked so only this PC and your phone can read it (AES-256 + HMAC), and nothing on this PC opens up to the internet: the two apps leave each other locked notes",
            }),
            ("0.5.13", new[]
            {
                "Equalizer: 10 bands with presets (Bass boost, Vocal, Hip-hop, Late night and more), or drag the sliders to make your own. Settings → Sound, or the speed button's menu",
                "Make your own smart playlists: + next to Playlists → New smart playlist. Pick rules like \"Artist contains…\", \"Plays is more than…\" or \"Added in the last 30 days\" and the list keeps itself up to date",
                "Two new smart playlists: Never played and Forgotten favorites (favorites you haven't played in a month)",
            }),
            ("0.5.12", new[]
            {
                "The local control API (for the AURA Minecraft mod) can now show the song's cover and the lyric line that's playing, jump to a spot in the song, like it, and set the sleep timer",
                "The mod can also see and play your playlists, see what you played recently, and see or add to Up next",
                "The Up next page now updates as soon as the song changes, whether it skipped, ended on its own, or was changed from the mod",
            }),
            ("0.5.11", new[]
            {
                "The local control API (for the AURA Minecraft mod) can now change the volume, shuffle and repeat, and tells the mod what they're set to",
                "Changes from the mod show right away on AURA's volume slider and shuffle / repeat buttons, and changes you make in AURA show in the mod",
            }),
            ("0.5.10", new[]
            {
                "For the AURA Minecraft mod: Settings → Minecraft / local control API. The mod can show what's playing and play, pause, skip, go back or pick a song",
                "It's on by default, only this PC can reach it (127.0.0.1), and it shows whether it's running. You can turn it off or change its port (normally 38917) — no restart needed",
            }),
            ("0.5.9", new[]
            {
                "Favorite the song playing in a room: the heart (in the player bar, Now Playing, full screen, the room page, or press F) puts your own copy in Favorites",
                "If you don't have that song, the heart saves it into your library first (in your music folder, under From Listen together), then favorites it. Save to my library keeps it without the heart",
                "Works for the host and for friends, and for songs a friend sent from their own library",
            }),
            ("0.5.8", new[]
            {
                "Room codes: a room gets a short code like K7Q M2X. Your friend clicks Join a room and types it, no long link needed (Copy link still works too)",
                "Room history: Played in this room is always on the room page, and Past rooms on the Listen together page keeps every room with the songs that played (save any of them as a playlist)",
                "Rooms answer faster when lots is going on (searching, covers, songs on their way)",
                "A new look for every window (Edit info, Find a cover, Rename, Convert, lyrics, the tracker, and the rest): rounded boxes and buttons, a soft glow at the top, and dark title bars on Windows 11",
                "Find a cover looks in many more places: YouTube (fan uploads of unreleased songs usually show the cover; the black bars are cut off), pictures from all over the web, Last.fm and Deezer songs, along with Apple Music, Genius and MusicBrainz",
                "Find a cover: buttons to show only one site's covers, a Google Images button, and Paste picture. In Google, right-click a picture → Copy image, then Paste picture (or drag a picture or a file onto the window)",
                "If a site won't give the big picture, Find a cover uses the smaller one instead of failing",
            }),
            ("0.5.7", new[]
            {
                "Room radio: when a room's queue runs out, it keeps going with songs like the last ones (turn it off on the room page). Songs people add always go before the radio's picks",
                "In a room, Now Playing, the lyrics and full screen show the room's song, with the host's lyrics (even ones their AURA found or timed)",
                "Discord says who you're listening with",
                "Drag songs in the room's queue to move them, or press Play next",
                "Played in this room: everything that played, and Save as playlist",
                "If AURA closes while you're in a friend's room, it goes back in by itself next time",
                "A better Add songs window: covers, an Add button on each song, and the most played songs before you type",
                "Fixed: the Listen together page could fail to open the first time",
            }),
            ("0.5.6", new[]
            {
                "Listen together, in the sidebar: start a room and send your friend its link, or join theirs. You both hear the same song at the same second, wherever you are",
                "Everyone in the room can add songs: from the host's library (Add songs), or one of your own (right-click a song → Send to the room)",
                "In a room, the play button, Space and the media keys pause, play and skip for everyone",
                "The room's link goes through Cloudflare's free quick tunnels: the first time you start a room, AURA downloads their small helper (about 60 MB)",
            }),
            ("0.5.5", new[]
            {
                "Lyrics saved by iTunes and some other apps showed piled on top of each other in Now Playing: each line is on its own line now",
                "Timed lyrics from those apps also showed every line at once, and they follow the song now",
            }),
            ("0.5.4", new[]
            {
                "Made for you, on Home: a Daily Mix that's new every day, plus Never played, High energy, Laid back, Deep cuts and Forgotten favorites. Only one version of each song in a mix",
                "Song radio: right-click a song → Start song radio, or press R, for that song and 40 songs like it",
                "Now Playing is a lot lighter: it was checking every song in your library for versions many times a second",
                "Artists spelled differently (Juice WRLD and JuiceWRLD) are one artist now, and their versions group together",
                "Faster Home page, radio, and bpm:, key: and versioned searches",
                "Songs with ’ or accents in their names start right away instead of failing once first",
                "Playlists: Export saves an .m3u8 file, and the + next to Playlists can import .m3u files",
                "Press ? to see every keyboard shortcut (also in Settings → Performance → Shortcuts)",
            }),
            ("0.5.3", new[]
            {
                "A new full screen, like Abyss: a black hole with a glowing ring of dust in the cover's colors that moves with the music, stars flying toward you, the cover on a tilted card, the lyrics over the hole, the queue on the left and a small player bar. No clock",
                "In full screen: click a song in the queue to play it, the eye (or H) hides the buttons, and scrolling changes the volume",
                "Full screen lyrics are big, and songs whose lyrics have no times show them too (moving along with the song)",
            }),
            ("0.5.1", new[]
            {
                "Full screen: clicking a song in Up next plays that song (it used to play the one after it)",
            }),
            ("0.5.0", new[]
            {
                "About tab on Now Playing: the artists on the song (featured ones too), credits like producer, writer, label and date from the song's tags and name, its album and era, and how you've listened to it",
                "Quick search from anywhere: Ctrl+K. Songs, artists, albums and lines of lyrics — pick a line and the song starts right where it's sung",
                "Performance mode: P or Ctrl+P (or the lightning button) turns off the effects, draws fewer frames and pauses AURA's background work",
                "A new look for full screen: the sky is made from the cover, the cover sits big on the left with the song's name under it, and the lyrics are calmer — the line being sung is white with a glowing dot, the rest fade. Press V in full screen (or the button at the top) to switch back to space",
                "This window: what changed, the first time a new version opens (Settings → What's new to see it again)",
            }),
            ("0.4.13", new[]
            {
                "The speech model (timing lyrics) runs on its own now, so if it crashes on a song, only it closes — the music keeps playing and that song is skipped",
            }),
            ("0.4.12", new[]
            {
                "Songs with ’ or accents in their names play in the main player",
                "The Windows media pop-up (volume keys, lock screen) works again",
                "If AURA ever closes without warning, the next start says so, and Copy report shows what it was doing",
            }),
        };

        void MaybeWhatsNew()
        {
            string seen = Prefs.SeenVersion ?? "";
            if (seen == App.Version) return;
            bool existing = Lib.Tracks.Count > 0 || Prefs.Folders.Count > 0;
            Prefs.SeenVersion = App.Version; Prefs.Save();
            if (!existing || Environment.GetEnvironmentVariable("AURA_NO_WHATS_NEW") != null || Environment.GetCommandLineArgs().Contains("--ui-test")) return;
            var later = new Timer { Interval = 1500 };
            later.Tick += (s, e) => { later.Stop(); later.Dispose(); WhatsNew(seen); };
            later.Start();
        }

        // since: the version they had before (notes newer than it are shown); "" shows the newest
        public void WhatsNew(string since = "")
        {
            var show = Notes.Where(n => since.Length > 0 ? Updater.Newer(n.version, since) : n.version == Notes[0].version).ToList();
            if (show.Count == 0) show = Notes.Take(1).ToList();
            using (var f = new WhatsNewForm(show)) f.ShowDialog(this);
        }
    }

    sealed class WhatsNewForm : Form
    {
        public WhatsNewForm(List<(string version, string[] changes)> notes)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Surface; Text = "What's new in AURA";
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) Close(); };
            var view = new WhatsNewView(notes, Close) { Dock = DockStyle.Fill };
            Controls.Add(view);
            Size = new Size(Theme.P(560), Theme.P(200));
            using (var g = CreateGraphics()) Height = (int)Math.Min(Screen.FromPoint(Cursor.Position).WorkingArea.Height * 0.85f, view.Measure(g, Theme.P(560)));
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (App.IsWindows) try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }
    }

    sealed class WhatsNewView : Canvas
    {
        readonly List<(string version, string[] changes)> notes;
        readonly Action close;
        public WhatsNewView(List<(string version, string[] changes)> notes, Action close) { this.notes = notes; this.close = close; Scrollable = true; BackColor = Theme.Surface; }

        public float Measure(Graphics g, float width)
        {
            float y = Theme.F(110), w = width - Theme.F(96);
            foreach (var n in notes)
            {
                y += Theme.F(40);
                foreach (var c in n.changes) y += g.MeasureString(c, Theme.Font(14), (int)w).Height + Theme.F(12);
                y += Theme.F(10);
            }
            return y + Theme.F(76);
        }

        protected override void Draw(Graphics g, RectangleF view)
        {
            float pad = Theme.F(36);
            // a soft glow of the accent color at the top
            using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, 0, Width, Theme.F(120)), Theme.Alpha(Theme.Accent, 70), Theme.Alpha(Theme.Accent, 0), 90f))
                g.FillRectangle(b, 0, 0, Width, Theme.F(120));
            Theme.Write(g, "WHAT'S NEW", Theme.Font(12, FontStyle.Regular, true), Theme.AccentText, new RectangleF(pad, Theme.F(30), Width, Theme.F(20)));
            Theme.Write(g, "AURA " + notes[0].version, Theme.Font(28, FontStyle.Bold), Theme.Text, new RectangleF(pad, Theme.F(50), Width - pad * 2, Theme.F(42)));
            float y = Theme.F(110), w = Width - pad * 2 - Theme.F(24);
            for (int k = 0; k < notes.Count; k++)
            {
                var n = notes[k];
                if (notes.Count > 1 || k > 0) Theme.Write(g, n.version, Theme.Font(13, FontStyle.Bold), Theme.Sub, new RectangleF(pad, y + Theme.F(8), Width, Theme.F(22)));
                y += Theme.F(40);
                foreach (var c in n.changes)
                {
                    float h = g.MeasureString(c, Theme.Font(14), (int)w).Height;
                    using (var dot = new SolidBrush(Theme.AccentText)) g.FillEllipse(dot, pad + Theme.F(2), y + Theme.F(8), Theme.F(6), Theme.F(6));
                    Theme.Write(g, c, Theme.Font(14), Theme.Text, new RectangleF(pad + Theme.F(24), y, w, h + Theme.F(4)), Theme.Wrap);
                    y += h + Theme.F(12);
                }
                y += Theme.F(10);
            }
            ContentHeight = y + Theme.F(76);
            Pill(g, "ok", Width - pad - PillWidth(g, "Got it"), y + Theme.F(12), "Got it", close, true);
        }
    }
}
