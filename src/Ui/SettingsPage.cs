using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;

namespace Aura
{
    sealed class SettingsPage : Canvas
    {
        readonly IShell shell;
        public Action ImportAgain;
        public Action Changed;      // a look setting changed: redraw everything
        public Action<string> ThemeChanged;
        static readonly string[] Swatches = { "#1688FF", "#7C5CFF", "#F72BD6", "#FF3B6B", "#FF6B35", "#FFB020", "#22C55E", "#14B8A6", "#06B6D4" };

        readonly System.Windows.Forms.Timer perfTick = new System.Windows.Forms.Timer { Interval = 1500 };
        RectangleF perfCard;

        public SettingsPage(IShell shell)
        {
            this.shell = shell;
            Perf.Take();
            // the Performance card updates itself (only that card is redrawn)
            perfTick.Tick += (s, e) => { if (!Visible) return; Perf.Take(); if (perfCard.Height > 0) Invalidate(Rectangle.Round(new RectangleF(perfCard.X, perfCard.Y - Offset, perfCard.Width, perfCard.Height))); };
            perfTick.Start();
        }

        protected override void Dispose(bool disposing) { if (disposing) perfTick.Dispose(); base.Dispose(disposing); }
        public void Reload() => Invalidate();

        float Card(Graphics g, float y, float h, string title, string sub, float subH = 40)
        {
            float pad = Theme.F(28);
            var r = new RectangleF(pad, y, Math.Min(Width - pad * 2, Theme.F(820)), h);
            Theme.Fill(g, Theme.Surface, r, Theme.F(14));
            Theme.Stroke(g, Theme.Alpha(Theme.Ink, 14), r, Theme.F(14));
            Theme.Write(g, title, Theme.Font(17, FontStyle.Bold), Theme.Text, new RectangleF(r.X + Theme.F(22), r.Y + Theme.F(18), r.Width - Theme.F(44), Theme.F(26)));
            if (sub != null) Theme.Write(g, sub, Theme.Font(13), Theme.Sub, new RectangleF(r.X + Theme.F(22), r.Y + Theme.F(46), r.Width - Theme.F(44), Theme.F(subH)), Theme.Wrap);
            return r.X + Theme.F(22);
        }

        void Toggle(Graphics g, string id, float x, float y, float w, string label, bool on, Action flip)
        {
            var sw = new RectangleF(x, y + Theme.F(4), Theme.F(42), Theme.F(24));
            Theme.Fill(g, on ? Theme.Accent : Theme.Surface2, sw, sw.Height / 2);
            float d = Theme.F(18);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, on ? sw.Right - d - Theme.F(3) : sw.X + Theme.F(3), sw.Y + Theme.F(3), d, d);
            Theme.Write(g, label, Theme.Font(14), Hover(id) ? Theme.Text : Theme.Sub, new RectangleF(sw.Right + Theme.F(14), y, w - Theme.F(60), Theme.F(32)));
            AddHit(id, new RectangleF(x, y, w, Theme.F(32)), flip);
        }

        protected override void Draw(Graphics g, RectangleF view)
        {
            float pad = Theme.F(28), y = Theme.F(8);
            Theme.Write(g, "Settings", Theme.Font(34, FontStyle.Bold), Theme.Text, new RectangleF(pad, y + Theme.F(24), Width - pad * 2, Theme.F(48)));
            y += Theme.F(100);
            float cw = Math.Min(Width - pad * 2, Theme.F(820));

            // ---- music folders
            var folders = shell.Prefs.Folders;
            float h = Theme.F(150) + folders.Count * Theme.F(44);
            float x = Card(g, y, h, "Music folders", "AURA plays your songs from these folders and notices new ones by itself. Nothing is moved or copied.");
            float fy = y + Theme.F(92);
            foreach (var f in folders.ToList())
            {
                var r = new RectangleF(x, fy, cw - Theme.F(44), Theme.F(38));
                Theme.Fill(g, Theme.Surface2, r, Theme.F(9));
                float s = Theme.F(18);
                Icons.Draw(g, "folder", new RectangleF(r.X + Theme.F(12), r.Y + (r.Height - s) / 2, s, s), Directory.Exists(f) ? Theme.Sub : Color.FromArgb(255, 120, 120));
                Theme.Write(g, f + (Directory.Exists(f) ? "" : "   (not connected)"), Theme.Font(13.5f), Theme.Text, new RectangleF(r.X + Theme.F(42), r.Y, r.Width - Theme.F(90), r.Height));
                var ff = f;
                IconButton(g, "rm:" + f, new RectangleF(r.Right - Theme.F(36), r.Y + Theme.F(4), Theme.F(30), Theme.F(30)), "close", () =>
                {
                    shell.Prefs.Folders.Remove(ff); shell.Prefs.Save(); shell.Rescan(); Invalidate();
                }, "Stop using this folder");
                fy += Theme.F(44);
            }
            float bx = Pill(g, "add", x, fy + Theme.F(4), "Add folder", shell.AddFolder, true, "folder").Right + Theme.F(10);
            Pill(g, "rescan", bx, fy + Theme.F(4), shell.Lib.Scan.Running ? "Scanning…" : "Scan again", shell.Rescan, false, "refresh");
            y += h + Theme.F(20);

            if (FindForm() is MainForm libraryWindow)
            {
                h = Theme.F(150);
                x = Card(g, y, h, "Smart Library", "Find missing tags and covers, identify songs by sound and review each change before saving it to your files.");
                Pill(g, "smartlibrary", x, y + Theme.F(92), "Review library", () => libraryWindow.OpenSmartLibrary(), true, "search");
                y += h + Theme.F(20);
            }

            // ---- look
            h = Theme.F(366);
            x = Card(g, y, h, "Look", null);
            float ly = y + Theme.F(58);
            // themes as little previews
            float tx = x, tsz = Math.Min(Theme.F(132), (cw - Theme.F(44) - Theme.F(12) * (Theme.Palettes.Length - 1)) / Theme.Palettes.Length);
            foreach (var p in Theme.Palettes)
            {
                var r = new RectangleF(tx, ly, tsz, Theme.F(76));
                bool on = Theme.ThemeName == p.Name && shell.Prefs.ThemeName != "Match Windows", hot = Hover("th:" + p.Name);
                Theme.Fill(g, p.Bg, r, Theme.F(10));
                Theme.Fill(g, p.Side, new RectangleF(r.X, r.Y, r.Width * 0.28f, r.Height), Theme.F(10));
                Theme.Fill(g, p.Surface2, new RectangleF(r.X + r.Width * 0.36f, r.Y + Theme.F(14), r.Width * 0.5f, Theme.F(8)), Theme.F(4));
                Theme.Fill(g, p.Surface, new RectangleF(r.X + r.Width * 0.36f, r.Y + Theme.F(28), r.Width * 0.36f, Theme.F(8)), Theme.F(4));
                using (var b = new SolidBrush(Theme.Parse(p.Accent, Theme.AccentBase))) g.FillEllipse(b, r.X + r.Width * 0.36f, r.Y + Theme.F(46), Theme.F(18), Theme.F(18));
                Theme.Stroke(g, on ? Theme.Text : hot ? Theme.Sub : Theme.Alpha(Theme.Ink, 30), r, Theme.F(10), on ? Theme.F(2) : 1);
                Theme.Write(g, p.Name, Theme.Font(13, FontStyle.Regular, on), on ? Theme.Text : Theme.Sub, new RectangleF(r.X, r.Bottom + Theme.F(4), r.Width, Theme.F(22)), Theme.Center);
                var name = p.Name;
                AddHit("th:" + p.Name, new RectangleF(r.X, r.Y, r.Width, r.Height + Theme.F(26)), () => ThemeChanged?.Invoke(name));
                tx += tsz + Theme.F(12);
            }
            ly += Theme.F(112);
            bool match = shell.Prefs.ThemeName == "Match Windows";
            Toggle(g, "mw", x, ly, cw - Theme.F(44), "Match Windows — Light when Windows is set to light, Midnight when it's dark", match, () => ThemeChanged?.Invoke(match ? Theme.ThemeName : "Match Windows"));
            ly += Theme.F(42);
            Toggle(g, "cc", x, ly, cw - Theme.F(44), "Colors follow the song — AURA takes its color from the cover that's playing", shell.Prefs.CoverColors, () => { shell.Prefs.CoverColors = !shell.Prefs.CoverColors; Changed?.Invoke(); });
            ly += Theme.F(42);
            Toggle(g, "cmp", x, ly, cw - Theme.F(44), "Compact song list — smaller rows, more songs on screen", shell.Prefs.Compact, () => { shell.Prefs.Compact = !shell.Prefs.Compact; Changed?.Invoke(); });
            ly += Theme.F(50);
            Theme.Write(g, "Accent color", Theme.Font(14), Theme.Sub, new RectangleF(x, ly, Theme.F(140), Theme.F(30)));
            float sx = x + Theme.F(140);
            foreach (var hex in Swatches)
            {
                var c = Theme.Parse(hex, Theme.AccentBase);
                var r = new RectangleF(sx, ly + Theme.F(2), Theme.F(26), Theme.F(26));
                bool on = string.Equals(shell.Prefs.Accent, hex, StringComparison.OrdinalIgnoreCase);
                if (on || Hover("sw:" + hex)) using (var pen = new Pen(Theme.Text, Theme.F(2))) g.DrawEllipse(pen, RectangleF.Inflate(r, Theme.F(3), Theme.F(3)));
                using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
                var hh = hex;
                AddHit("sw:" + hex, r, () => { shell.Prefs.Accent = hh; Changed?.Invoke(); }, shell.Prefs.CoverColors ? "Used when a song has no cover" : null);
                sx += Theme.F(36);
            }
            Theme.Write(g, shell.Prefs.CoverColors ? "Used when a song has no cover." : "", Theme.Font(12.5f), Theme.Faint, new RectangleF(x, ly + Theme.F(34), cw, Theme.F(22)));
            y += h + Theme.F(20);

            // ---- lyrics
            h = Theme.F(226);
            x = Card(g, y, h, "Lyrics", "AURA reads lyrics from your music and nearby .lrc files first. For missing lyrics it checks LRCLIB, LRCMux, lyrics.ovh and Genius. Timed results with a matching artist, title and length come first. Picks stay in AURA.", 60);
            float lyy = y + Theme.F(128);
            Toggle(g, "auto", x, lyy, cw - Theme.F(44), "Look for lyrics by itself", shell.Prefs.AutoLyrics, () => { shell.Prefs.AutoLyrics = !shell.Prefs.AutoLyrics; shell.Prefs.Save(); shell.Lyrics.Nudge(); Invalidate(); });
            var au = shell.Lyrics.Auto;
            int without = shell.Lyrics.Without().Count;
            string ls = au.Offline ? "Couldn't reach the lyric sites — AURA will try again later."
                : au.Running ? "Looking… " + au.Current + (au.Found > 0 ? "  ·  found " + au.Found + " so far" : "")
                : without == 0 ? "Every song has lyrics."
                : Theme.Count(without, "song") + " without lyrics" + (au.Found > 0 ? "  ·  found " + au.Found + " this time" : "");
            Theme.Write(g, ls, Theme.Font(13), Theme.Faint, new RectangleF(x, lyy + Theme.F(38), cw - Theme.F(260), Theme.F(24)));
            if (without > 0) Pill(g, "again", x + cw - Theme.F(44) - Theme.F(220), lyy + Theme.F(32), "Look again for all", () => { shell.Lyrics.TryAllAgain(); shell.Toast("Looking again for songs without lyrics"); Invalidate(); }, false, "refresh", 34);
            y += h + Theme.F(20);

            // ---- years
            {
                var mfy = FindForm() as MainForm;
                h = Theme.F(170);
                x = Card(g, y, h, "Years", "Songs without a year get one looked up on MusicBrainz, Apple Music and Genius (it only uses a match when the title and artist both agree, and the earliest year it finds). It's written into the song file; Ctrl+Z or Settings → Undo puts it back.", 60);
                float yy = y + Theme.F(112);
                Toggle(g, "years", x, yy, cw - Theme.F(44), "Fill in missing years from the internet", shell.Prefs.AutoYears, () => { shell.Prefs.AutoYears = !shell.Prefs.AutoYears; shell.Prefs.Save(); mfy?.YearsChanged(); Invalidate(); });
                Theme.Write(g, mfy?.YearStatus ?? "", Theme.Font(12.5f), Theme.Faint, new RectangleF(x, yy + Theme.F(36), cw - Theme.F(44), Theme.F(22)));
                y += h + Theme.F(20);
            }

            // ---- listening
            h = Theme.F(196);
            x = Card(g, y, h, "Listening", "AURA listens to each song once, slowly in the background, to draw its waveform, find its tempo (BPM) and key, line up versions when you switch between them, and spot duplicates that have different names. It runs at the lowest priority and rests between songs.", 60);
            float sy = y + Theme.F(128);
            Toggle(g, "listen", x, sy, cw - Theme.F(44), "Listen to songs in the background", shell.Prefs.Listen, () =>
            {
                shell.Prefs.Listen = !shell.Prefs.Listen; shell.Prefs.Save();
                shell.Sound.Background = shell.Prefs.Listen; shell.Sound.Kick(); Invalidate();
            });
            int heard = shell.Sound.Done, all = shell.Lib.Tracks.Count;
            string cur = shell.Sound.Current;
            Theme.Write(g, heard >= all ? "Listened to every song." : "Listened to " + heard.ToString("N0") + " of " + all.ToString("N0") + " songs" + (cur.Length > 0 ? "  ·  now: " + cur : shell.Prefs.Listen ? "" : "  ·  paused (the song that's playing is still listened to)"),
                Theme.Font(13), Theme.Faint, new RectangleF(x, sy + Theme.F(38), cw - Theme.F(60), Theme.F(24)));
            y += h + Theme.F(20);

            // ---- between songs, leveling, radio
            var mf = FindForm() as MainForm;
            h = Theme.F(300);
            x = Card(g, y, h, "Sound", "How one song moves into the next, and how loud each one plays.");
            float by = y + Theme.F(84);
            Theme.Write(g, "Between songs", Theme.Font(14), Theme.Sub, new RectangleF(x, by, Theme.F(140), Theme.F(32)));
            float bpx = x + Theme.F(140);
            foreach (var (val, label) in new[] { (0, "A short gap"), (-1, "No gap"), (3, "Crossfade 3 s"), (6, "6 s"), (10, "10 s") })
            {
                int v = val;
                bpx = Pill(g, "bt:" + v, bpx, by, label, () => { shell.Prefs.Between = v; shell.Player.Between = v; shell.Prefs.Save(); Invalidate(); }, shell.Prefs.Between == v, null, 32).Right + Theme.F(8);
            }
            by += Theme.F(48);
            Toggle(g, "lvl", x, by, cw - Theme.F(44), "Even out loudness — loud songs are turned down to match the rest (uses what AURA heard while listening)", shell.Prefs.Leveling, () => { shell.Prefs.Leveling = !shell.Prefs.Leveling; shell.Player.Leveling = shell.Prefs.Leveling; shell.Sound.NeedLoudness = shell.Prefs.Leveling; shell.Prefs.Save(); Invalidate(); });
            by += Theme.F(42);
            Toggle(g, "rad", x, by, cw - Theme.F(44), "Radio — when Up next runs out, keep going with songs like the last one", shell.Prefs.Radio, () => { shell.Prefs.Radio = !shell.Prefs.Radio; shell.Player.Radio = shell.Prefs.Radio; shell.Prefs.Save(); Invalidate(); });
            by += Theme.F(42);
            Theme.Write(g, "Equalizer", Theme.Font(14), Theme.Sub, new RectangleF(x, by, Theme.F(140), Theme.F(32)));
            var eqr = Pill(g, "eq", x + Theme.F(140), by, shell.Prefs.Eq >= 0 ? Eq.Presets[shell.Prefs.Eq].name + "  ›" : "Off  ›", () => mf?.ShowEq(), shell.Prefs.Eq >= 0, null, 32);
            Theme.Write(g, "Speed " + shell.Player.Rate.ToString("0.##") + "×   ·   Sleep timer: the moon button at the bottom", Theme.Font(13), Theme.Faint, new RectangleF(eqr.Right + Theme.F(18), by + Theme.F(4), cw - (eqr.Right - x) - Theme.F(60), Theme.F(24)));
            y += h + Theme.F(20);

            // ---- Discord
            h = Theme.F(shell.Prefs.Discord ? 330 : 190);
            x = Card(g, y, h, "Discord status", "Shows \"Listening to\" the song you're playing on your Discord profile, while Discord is open on this PC. Discord needs an Application ID: make a free app at discord.com/developers/applications (name it AURA — that name is what people see), then copy its Application ID here.", 60);
            float dy = y + Theme.F(124);
            Toggle(g, "dsc", x, dy, cw - Theme.F(44), "Show what I'm listening to on Discord", shell.Prefs.Discord, () =>
            {
                shell.Prefs.Discord = !shell.Prefs.Discord;
                if (shell.Prefs.Discord && shell.Prefs.DiscordApp.Trim().Length == 0) AskDiscordId();
                shell.Prefs.Save(); mf?.ApplyDiscord(); Invalidate();
            });
            if (shell.Prefs.Discord)
            {
                dy += Theme.F(44);
                float dx = Pill(g, "dscid", x, dy, shell.Prefs.DiscordApp.Length > 0 ? "Application ID: " + shell.Prefs.DiscordApp : "Add the Application ID", () => { AskDiscordId(); shell.Prefs.Save(); mf?.ApplyDiscord(); Invalidate(); }, false, "edit", 32).Right + Theme.F(12);
                Theme.Write(g, mf?.DiscordStatus ?? "", Theme.Font(13), Theme.Faint, new RectangleF(dx, dy, cw - (dx - x) - Theme.F(44), Theme.F(32)));
                dy += Theme.F(46);
                Toggle(g, "dscown", x, dy, cw - Theme.F(44), "Show my own covers — each cover is uploaded once to catbox.moe (a free picture site) so Discord can show it", shell.Prefs.DiscordOwnCovers, () =>
                {
                    shell.Prefs.DiscordOwnCovers = !shell.Prefs.DiscordOwnCovers; shell.Prefs.Save(); mf?.ApplyDiscord(); Invalidate();
                });
                Theme.Write(g, shell.Prefs.DiscordOwnCovers ? "Anyone with a cover's link can see that picture. Songs without a cover show the AURA logo."
                    : "Off: Discord shows the cover from Apple Music when it's the very same song and picture, otherwise the AURA logo.",
                    Theme.Font(12.5f), Theme.Faint, new RectangleF(x + Theme.F(56), dy + Theme.F(34), cw - Theme.F(100), Theme.F(22)));
            }
            y += h + Theme.F(20);

            // ---- the local control API (for the Minecraft mod)
            h = Theme.F(224);
            x = Card(g, y, h, "Minecraft / local control API", "Lets the AURA Minecraft mod (or another program on this PC) see what's playing and play, pause, skip or pick a song. Only this PC can use it — it listens on 127.0.0.1, never the network.", 60);
            float cy = y + Theme.F(124);
            string apiStatus = mf?.ControlStatus ?? "Off";
            Toggle(g, "capi", x, cy, cw - Theme.F(300), "Turn on the local control API", shell.Prefs.ControlApi, () =>
            {
                shell.Prefs.ControlApi = !shell.Prefs.ControlApi; shell.Prefs.Save(); mf?.ApplyControlApi(); Invalidate();
            });
            Theme.Write(g, apiStatus, Theme.Font(13, FontStyle.Regular, true), apiStatus.StartsWith("Running") ? Theme.Accent : apiStatus == "Off" ? Theme.Faint : Color.FromArgb(255, 107, 107),
                new RectangleF(x + cw - Theme.F(290), cy, Theme.F(246), Theme.F(32)), Theme.Right);
            cy += Theme.F(46);
            Pill(g, "cport", x, cy, "Port: " + shell.Prefs.ControlPort, () =>
            {
                var t = Ask.ForText(FindForm(), "Port", "The port the control API listens on (1024 to 65535). The Minecraft mod has to use the same one. Normally " + ControlApi.DefaultPort + ".", shell.Prefs.ControlPort.ToString(), "Save", true);
                if (t == null) return;
                if (!int.TryParse(t.Trim(), out var port) || !ControlApi.PortOk(port)) { shell.Toast("The port has to be a number from 1024 to 65535"); return; }
                if (port == shell.Prefs.ControlPort) return;
                shell.Prefs.ControlPort = port; shell.Prefs.Save(); mf?.ApplyControlApi(); Invalidate();
            }, false, "edit", 32);
            y += h + Theme.F(20);

            // ---- sync between your devices (FavSync.cs)
            h = Theme.F(196);
            x = Card(g, y, h, "Sync", "Sign in with an AURA name and password — the same in AURA on your iPhone and other PCs — and favorites, plays, playlists and smart playlists sync between them. It's locked so only your devices can read it. Songs can be sent to the phone too (right-click → Send to iPhone).", 60);
            float fsy = y + Theme.F(132);
            var fsync = mf?.FavSync;
            if (fsync == null) Theme.Write(g, "Not available", Theme.Font(13), Theme.Faint, new RectangleF(x, fsy, cw, Theme.F(32)));
            else if (fsync.Paired)
            {
                var sr = Pill(g, "fsnow", x, fsy, fsync.Busy ? "Syncing…" : "Sync now", () => { fsync.SyncNow(); Invalidate(); }, false, null, 32);
                var ur = Pill(g, "fsoff", sr.Right + Theme.F(8), fsy, fsync.Account.Length > 0 ? "Sign out" : "Unpair", () => { mf.UnpairPhone(); Invalidate(); }, false, null, 32);
                var devs = fsync.Peers.Select(p => p.Name).ToList();
                string who = fsync.Account.Length > 0 ? "Signed in as " + fsync.Account : "Paired with " + (fsync.Peer.Length > 0 ? fsync.Peer : "your iPhone");
                string st = fsync.Error ?? (who + "  ·  " + (devs.Count > 0 ? string.Join(", ", devs) : "no other devices yet") + "  ·  " + (fsync.LastSync > 0 ? "last synced " + SyncedAgo(fsync.LastSync) : "syncing soon"));
                Theme.Write(g, st, Theme.Font(13), fsync.Error != null ? Color.FromArgb(255, 107, 107) : Theme.Faint, new RectangleF(ur.Right + Theme.F(16), fsy, cw - (ur.Right - x) - Theme.F(30), Theme.F(32)));
            }
            else
            {
                var sr = Pill(g, "fsin", x, fsy, fsync.SigningIn ? "Signing in…" : "Sign in", () => mf.ShowSignIn(), true, null, 32);
                Pill(g, "fspair", sr.Right + Theme.F(8), fsy, "Pair with a code (iPhone 1.0.5)", () => mf.PairPhone(), false, null, 32);
            }
            y += h + Theme.F(20);

            // ---- speech (auto-sync and transcribe)
            h = Theme.F(374);
            x = Card(g, y, h, "Lyrics in time", "Right-click a song → More → \"Write lyrics in time\" to time its lyrics to the song (auto-sync), or to write them down by listening (transcribe). It uses Whisper, on this PC. Each model downloads once.", 60);
            float wy = y + Theme.F(124), wx = x;
            bool any = false;
            foreach (var m in Whisper.Models)
            {
                if (!m.Ready) continue;
                any = true;
                var mm = m;
                long size = 0; try { size = new System.IO.FileInfo(m.File).Length; } catch { }
                wx = Pill(g, "wm:" + m.Name, wx, wy, m.Name + " · " + (size / 1e6).ToString("0") + " MB", () =>
                {
                    if (System.Windows.Forms.MessageBox.Show(this, "Delete the " + mm.Name + " model? It can be downloaded again any time.", "AURA", System.Windows.Forms.MessageBoxButtons.OKCancel) != System.Windows.Forms.DialogResult.OK) return;
                    try { System.IO.File.Delete(mm.File); } catch (Exception e) { shell.Toast("Couldn't delete it: " + e.Message); }
                    Invalidate();
                }, false, "trash", 32, "Delete this model").Right + Theme.F(8);
            }
            if (!any) Theme.Write(g, Whisper.Load() ? "No models downloaded yet." : "Not available: " + Whisper.LoadError + ".", Theme.Font(13), Theme.Faint, new RectangleF(x, wy, cw - Theme.F(60), Theme.F(30)));
            wy += Theme.F(46);
            Toggle(g, "asa", x, wy, cw - Theme.F(44), "Time every song by itself, word by word — slowly, in the background (songs with no timings, or timed only line by line)", shell.Prefs.AutoSyncAll, () => { shell.Prefs.AutoSyncAll = !shell.Prefs.AutoSyncAll; shell.Prefs.Save(); mf?.AutoSyncChanged(); Invalidate(); });
            wy += Theme.F(38);
            Theme.Write(g, mf?.AutoSyncStatus ?? "", Theme.Font(12.5f), Theme.Faint, new RectangleF(x + Theme.F(56), wy - Theme.F(4), cw - Theme.F(100), Theme.F(22)));
            wy += Theme.F(24);
            Toggle(g, "loa", x, wy, cw - Theme.F(44), "After writing lyrics down, look online for the real words and line them up", shell.Prefs.LookOnlineAfterTranscribe, () => { shell.Prefs.LookOnlineAfterTranscribe = !shell.Prefs.LookOnlineAfterTranscribe; shell.Prefs.Save(); Invalidate(); });
            wy += Theme.F(44);
            Theme.Write(g, "Take the vocals out first", Theme.Font(14), Theme.Sub, new RectangleF(x, wy, Theme.F(200), Theme.F(32)));
            float spx = x + Theme.F(200);
            foreach (var (val, label) in new[] { ("transcribe", "When writing down"), ("always", "Always"), ("off", "Never") })
            {
                string v = val;
                spx = Pill(g, "sep:" + v, spx, wy, label, () => { shell.Prefs.Separate = v; shell.Prefs.Save(); Invalidate(); }, shell.Prefs.Separate == v, null, 32).Right + Theme.F(8);
            }
            Theme.Write(g, Separator.Ready ? "Uses the MDX-Net vocal model (" + Separator.SizeText + ", downloaded)." : "Uses the MDX-Net vocal model — it downloads once (about 65 MB) the first time it's needed. Helps a lot with loud music.", Theme.Font(12.5f), Theme.Faint, new RectangleF(x, wy + Theme.F(38), cw - Theme.F(44), Theme.F(22)));
            y += h + Theme.F(20);

            // ---- performance: what AURA is using right now, and which part of it
            {
                var ps = Perf.Last;
                var parts = ps?.Parts ?? new System.Collections.Generic.List<(string part, double cpu)>();
                h = Theme.F(196) + Math.Max(1, Math.Min(7, parts.Count)) * Theme.F(26);
                x = Card(g, y, h, "Performance", "What AURA is using right now. If it ever seems slow, press Copy report and send it over.");
                perfCard = new RectangleF(0, y, Width, h);
                float py = y + Theme.F(84);
                string line = ps == null ? "Measuring…" : "Processor " + ps.Cpu.ToString("0.0") + "%   ·   Memory " + Perf.Mb(ps.Private) + "   ·   covers kept ready " + Perf.Mb(Theme.ScaledBytes);
                Theme.Write(g, line, Theme.Font(14, FontStyle.Regular, true), Theme.Text, new RectangleF(x, py, cw - Theme.F(200), Theme.F(26)));
                var mf2 = FindForm() as MainForm;
                Pill(g, "perfcopy", x + cw - Theme.F(44) - PillWidth(g, "Copy report"), py - Theme.F(4), "Copy report", () =>
                {
                    if (mf2 == null) return;
                    Perf.Take();
                    var rep = Perf.Report(mf2);
                    try { System.Windows.Forms.Clipboard.SetText(rep); shell.Toast("Report copied — paste it in a message"); }
                    catch { shell.Toast("Couldn't copy the report"); }
                    try { System.IO.File.WriteAllText(System.IO.Path.Combine(App.DataDir, "performance.txt"), rep); } catch { }
                }, false, null, 32);
                Pill(g, "whatsnew", x + cw - Theme.F(52) - PillWidth(g, "Copy report") - PillWidth(g, "What's new"), py - Theme.F(4), "What's new", () => mf2?.WhatsNew(), false, null, 32, "What changed in this version");
                Pill(g, "keys", x + cw - Theme.F(60) - PillWidth(g, "Copy report") - PillWidth(g, "What's new") - PillWidth(g, "Shortcuts"), py - Theme.F(4), "Shortcuts", () => mf2?.ShowKeys(), false, null, 32, "Keyboard shortcuts (?)");
                py += Theme.F(34);
                Toggle(g, "lite", x, py, cw - Theme.F(44), "Performance mode — no effects, fewer frames, background work waits (P)", shell.Prefs.Lite, () => mf2?.TogglePerformance());
                py += Theme.F(46);
                if (App.IsWindows)
                    foreach (var (part, cpu) in parts.Take(7))
                    {
                        float bw = cw - Theme.F(44) - Theme.F(330);
                        Theme.Write(g, part, Theme.Font(12.5f), Theme.Sub, new RectangleF(x, py, Theme.F(270), Theme.F(22)));
                        Theme.Fill(g, Theme.Surface2, new RectangleF(x + Theme.F(280), py + Theme.F(8), bw, Theme.F(6)), Theme.F(3));
                        Theme.Fill(g, Theme.Accent, new RectangleF(x + Theme.F(280), py + Theme.F(8), Math.Max(Theme.F(2), bw * (float)Math.Min(1, cpu / 25)), Theme.F(6)), Theme.F(3));
                        Theme.Write(g, cpu.ToString("0.0") + "%", Theme.Font(12.5f), Theme.Faint, new RectangleF(x + Theme.F(290) + bw, py, Theme.F(60), Theme.F(22)));
                        py += Theme.F(26);
                    }
                else Theme.Write(g, "The parts are only measured on Windows.", Theme.Font(12.5f), Theme.Faint, new RectangleF(x, py, cw, Theme.F(22)));
                y += h + Theme.F(20);
            }

            // ---- undo
            var steps = shell.Lib.UndoSteps().Take(6).ToList();
            h = Theme.F(110) + Math.Max(1, steps.Count) * Theme.F(42);
            x = Card(g, y, h, "Undo", "Tag changes, eras and ratings can be put back. Ctrl+Z undoes the last one.");
            float uy0 = y + Theme.F(86);
            if (steps.Count == 0) Theme.Write(g, "Nothing to undo.", Theme.Font(13), Theme.Faint, new RectangleF(x, uy0, cw, Theme.F(30)));
            foreach (var st in steps)
            {
                var r = new RectangleF(x, uy0, cw - Theme.F(44), Theme.F(36));
                Theme.Fill(g, Theme.Surface2, r, Theme.F(9));
                var when = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(st.Ts).ToLocalTime();
                Theme.Write(g, st.Label + "  ·  " + Theme.Count(st.Rows.Count, "song"), Theme.Font(13.5f), Theme.Text, new RectangleF(r.X + Theme.F(14), r.Y, r.Width - Theme.F(260), r.Height));
                Theme.Write(g, when.ToString("MMM d, h:mm tt"), Theme.Font(12.5f), Theme.Faint, new RectangleF(r.Right - Theme.F(250), r.Y, Theme.F(140), r.Height));
                var ss = st;
                Pill(g, "undo:" + st.Id, r.Right - Theme.F(100), r.Y + Theme.F(3), "Undo", () => { mf?.Undo(ss); Invalidate(); }, false, null, 30);
                uy0 += Theme.F(42);
            }
            y += h + Theme.F(20);

            // ---- updates
            h = Theme.F(176);
            x = Card(g, y, h, "Updates", "AURA Native checks GitHub for a new version when it opens, and puts an Update button at the top when there is one.");
            float uy = y + Theme.F(96);
            float ub = Pill(g, "chk", x, uy, Updater.Checking ? "Checking…" : "Check now", () => Updater.Check(true), false, "refresh", 34).Right + Theme.F(10);
            if (Updater.Available && !Updater.Downloading) ub = Pill(g, "upd", ub, uy, "Update to " + Updater.Latest, () => (FindForm() as MainForm)?.InstallUpdate(), true, "download", 34).Right + Theme.F(10);
            Theme.Write(g, Updater.Status, Theme.Font(13), Theme.Faint, new RectangleF(ub + Theme.F(6), uy, cw - (ub - x) - Theme.F(50), Theme.F(34)));
#if WPF
            string drawing = Aura.Wpf.WpfUi.Available ? "Lyrics and full screen are drawn by the graphics card" + (Aura.Wpf.WpfUi.Why.Length > 0 ? " (" + Aura.Wpf.WpfUi.Why + ")" : ".") : "Lyrics and full screen use the older drawing" + (Aura.Wpf.WpfUi.Why.Length > 0 ? ": " + Aura.Wpf.WpfUi.Why : ".");
#else
            string drawing = "Lyrics and full screen use the older drawing.";
#endif
            Theme.Write(g, "Version " + App.Version + "  ·  " + drawing, Theme.Font(12.5f), Theme.Faint, new RectangleF(x, uy + Theme.F(42), cw - Theme.F(44), Theme.F(22)));
            y += h + Theme.F(20);

            // ---- from the first AURA
            h = Theme.F(150);
            x = Card(g, y, h, "From the first AURA", "Your folders, playlists, favorites and play counts were brought over the first time this app opened. Do it again to pick up anything new — nothing is doubled up.");
            Pill(g, "imp", x, y + Theme.F(98), "Bring them over again", () => ImportAgain?.Invoke(), false, "refresh");
            y += h + Theme.F(20);

            // ---- about
            h = Theme.F(200);
            x = Card(g, y, h, "About", null);
            float ay = y + Theme.F(56);
            void Line(string k, string v) { Theme.Write(g, k, Theme.Font(13.5f), Theme.Faint, new RectangleF(x, ay, Theme.F(150), Theme.F(26))); Theme.Write(g, v, Theme.Font(13.5f), Theme.Text, new RectangleF(x + Theme.F(150), ay, cw - Theme.F(200), Theme.F(26))); ay += Theme.F(28); }
            Line("Version", "AURA Native " + App.Version + "  (early)");
            Line("Plays with", shell.Player.EngineName);
            Line("Library", Theme.Count(shell.Lib.Tracks.Count, "song") + " · " + Theme.Count(shell.Lib.Playlists.Count, "playlist"));
            Line("Saved in", App.DataDir);
            Pill(g, "open", x, ay + Theme.F(6), "Open that folder", () => { try { Process.Start("explorer.exe", "\"" + App.DataDir + "\""); } catch { } }, false, "folder", 34);
            y += h + Theme.F(40);
            ContentHeight = y;
        }

        void AskDiscordId()
        {
            var id = Ask.ForText(FindForm(), "Discord Application ID", "Paste the Application ID of your Discord app (a long number, from discord.com/developers/applications → your app → General Information).", shell.Prefs.DiscordApp, "Save", true);
            if (id == null) return;
            id = new string(id.Where(char.IsDigit).ToArray());
            shell.Prefs.DiscordApp = id;
            if (id.Length == 0) shell.Prefs.Discord = false;
        }

        protected override void OnBackButton() => shell.Back();
        protected override void OnForwardButton() => shell.Forward();
    
        static string SyncedAgo(long ms)
        {
            double sec = (FavSync.NowMs - ms) / 1000.0;
            return sec < 60 ? "just now" : sec < 3600 ? (int)(sec / 60) + " min ago" : sec < 86400 ? (int)(sec / 3600) + " h ago" : Theme.Ago(ms / 1000.0).ToLowerInvariant();
        }
    }
}
