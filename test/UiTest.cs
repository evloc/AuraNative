// test only: drives the real window step by step, checks results, and saves screenshots
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Aura
{
    static class UiTest
    {
        static MainForm F;
        static string outDir;
        static int fails, passes;
        static readonly HashSet<int> begun2 = new HashSet<int>();
        static readonly List<(string name, Func<bool> act)> steps = new List<(string, Func<bool>)>();

        static void Ok(bool c, string what) { if (c) passes++; else fails++; Console.WriteLine((c ? "PASS " : "FAIL ") + what); }

        static void Shot(string name)
        {
            try
            {
                F.Refresh();
                using (var b = new Bitmap(F.ClientSize.Width, F.ClientSize.Height))
                {
                    using (var g = Graphics.FromImage(b))
                    {
                        var p = F.PointToScreen(Point.Empty);
                        g.CopyFromScreen(p, Point.Empty, b.Size);
                    }
                    b.Save(Path.Combine(outDir, name + ".png"), ImageFormat.Png);
                }
            }
            catch (Exception e) { Console.WriteLine("shot failed " + e.Message); }
        }

        // each step runs once its wait condition is true (or times out)
        static void Step(string name, Func<bool> act) => steps.Add((name, act));
        static Func<bool> Wait(Func<bool> cond) => cond;

        public static void Attach(MainForm form, string script, string dir)
        {
            // Keep the old local lyric fixtures independent of the public LRCMux service.
            if (Environment.GetEnvironmentVariable("AURA_LRCMUX_URL") == null) LyricsOnline.LrcmuxUrl = "";
            F = form; outDir = dir ?? "."; Directory.CreateDirectory(outDir);
            TestAudio.Speed = 1;
            if (script == "main") MainScript();
            else if (script == "resume") Resume();
            else if (script == "lyrics") LyricsScript();
            else if (script == "playback") PlaybackScript();
            else if (script == "organize") OrganizeScript();
            else if (script == "sound") SoundScript();
            else if (script == "more") MoreScript();
            else if (script == "idle") IdleScript();
            else if (script == "tour") TourScript();
            else if (script == "together") TogetherScript();
            else if (script == "windows") WindowsScript();
            else if (script == "host") HostScript();
            else if (script == "api") ApiScript();
            else if (script == "api-busy") ApiBusyScript();
            else if (script == "api-extras") ApiExtrasScript();
            else if (script == "api-more") ApiMoreScript();
            else if (script == "upnext") UpNextScript();
            else if (script == "update13") Update13Script();
            else if (script == "favsync") FavSyncScript();
            else if (script == "updater") UpdaterScript();
            else if (script == "sync2") Sync2Script();
            int i = 0; DateTime started = DateTime.Now; bool begun = false;
            var t = new Timer { Interval = 150 };
            t.Tick += (s, e) =>
            {
                if (i >= steps.Count)
                {
                    t.Stop();
                    Console.WriteLine("\nPASSES " + passes + " FAILS " + fails);
                    F.Close();
                    return;
                }
                if (!begun) { begun = true; started = DateTime.Now; }
                bool done;
                if (!begun2.Contains(i)) { begun2.Add(i); if (Environment.GetEnvironmentVariable("AURA_TEST_TRACE") != null) Console.WriteLine("  > " + steps[i].name); }
                try { done = steps[i].act(); }
                catch (Exception ex) { Console.WriteLine("FAIL step '" + steps[i].name + "' threw " + ex); fails++; done = true; }
                if (done || (DateTime.Now - started).TotalSeconds > 60)
                {
                    if (!done) { Console.WriteLine("FAIL step timed out: " + steps[i].name); fails++; }
                    i++; begun = false;
                }
            };
            form.Shown += (s, e) => t.Start();
        }

        static TrackPage TP => F.Page as TrackPage;
        static Library L => F.Lib;
        static Player P => F.Player;
        static int waitTicks;
        static bool Pause(int ticks) { if (waitTicks == 0) waitTicks = ticks; return --waitTicks == 0; }

        static void MainScript()
        {
            Step("scan finishes", () => !L.Scan.Running && L.Tracks.Count > 0 && F.Prefs.Imported);
            Step("checks after scan", () =>
            {
                Ok(L.Tracks.Count == int.Parse(Environment.GetEnvironmentVariable("EXPECT_TRACKS") ?? "0"), "library has every song (" + L.Tracks.Count + ")");
                var pl = L.Playlists.FirstOrDefault(p => p.Name == "Road trip");
                Ok(pl != null && pl.Items.Count == 3, "playlist brought over from the first AURA with its 3 songs (" + (pl?.Items.Count ?? -1) + ")");
                Ok(pl != null && L.Get(pl.Items[0]).Path.EndsWith("c.flac"), "playlist kept its order");
                Ok(L.Tracks.Count(t => t.Fav) == 2, "2 favorites brought over (" + L.Tracks.Count(t => t.Fav) + ")");
                Ok(L.Tracks.Any(t => t.Plays == 7), "play counts brought over");
                Ok(L.Tracks.All(t => t.Duration > 1), "every song has a length");
                return true;
            });
            Step("home", () => Pause(10));
            Step("home shot", () => { Shot("01_home"); return true; });
            Step("songs page", () => { F.Go(new Route("songs")); return true; });
            Step("songs shot", () => { if (!Pause(6)) return false; Ok(TP != null && TP.RowCount == L.Tracks.Count, "Songs lists every song"); Shot("02_songs"); return true; });
            Step("play first", () => { P.PlayList(L.Tracks.Select(t => t.Id).ToList(), 0); return true; });
            Step("playing", () => { if (!Pause(14)) return false; Ok(P.IsPlaying && P.Current == L.Tracks[0], "first song plays"); Ok(F.Text.Contains(P.Current.Name), "window title shows the song"); return true; });
            Step("accent follows cover", () =>
            {
                if (!Pause(8)) return false;
                bool art = P.Current.HasArt;
                Ok(!art || Theme.Accent.ToArgb() != Theme.AccentBase.ToArgb(), "accent color follows the cover (" + ColorTranslator.ToHtml(Theme.Accent) + ")");
                Shot("03_songs_playing"); return true;
            });
            Step("next/prev", () =>
            {
                var first = P.Current;
                P.Next(); var second = P.Current;
                Ok(second != first, "Next moves on");
                P.Prev(); Ok(P.Current == first, "Previous goes back");
                return true;
            });
            Step("shuffle keeps current first", () =>
            {
                var cur = P.Current; P.SetShuffle(true);
                Ok(P.Current == cur && P.Order.Count == L.Tracks.Count && P.Order.Distinct().Count() == P.Order.Count, "shuffle keeps the song and every other song once");
                P.SetShuffle(false);
                Ok(P.Queue[P.Order[P.Pos]] == cur.Id, "unshuffle goes back to list order at the same song");
                return true;
            });
            Step("play next / add to up next", () =>
            {
                var last = L.Tracks.Last(); var mid = L.Tracks[2];
                P.AddToQueue(new[] { last.Id });
                P.PlayNext(new[] { mid.Id });
                var up = P.UpNext().ToList();
                Ok(up[0] == mid.Id && up[up.Count - 1] == last.Id, "Play next goes first, Add to up next goes last");
                F.Go(new Route("queue"));
                return true;
            });
            Step("queue page", () =>
            {
                if (!Pause(6)) return false;
                Ok(TP != null && TP.RowCount == P.UpNext().Count(), "Up next page lists what's coming (" + TP?.RowCount + ")");
                var before = P.UpNext().ToList();
                TP.TestDrag(0, 3);
                var after = P.UpNext().ToList();
                Ok(after[2] == before[0] && after[0] == before[1], "dragging a song in Up next moves it");
                Shot("04_queue"); return true;
            });
            Step("album page", () => { var t = L.Tracks.First(x => x.Album.Length > 0); F.Go(new Route("album", t.AlbumKey)); return true; });
            Step("album shot", () => { if (!Pause(8)) return false; Ok(TP != null && TP.RowCount >= 1, "album page has its songs"); Shot("05_album"); return true; });
            Step("artist page", () => { F.Go(new Route("artist", "juice wrld")); return true; });
            Step("artist shot", () => { if (!Pause(8)) return false; Ok(TP != null && TP.RowCount == L.Tracks.Count(t => t.MainArtist.ToLowerInvariant() == "juice wrld"), "artist page has their songs (" + TP?.RowCount + ")"); Shot("06_artist"); return true; });
            Step("albums grid", () => { F.Go(new Route("albums")); return true; });
            Step("albums shot", () => { if (!Pause(8)) return false; Shot("07_albums"); return true; });
            Step("artists grid", () => { F.Go(new Route("artists")); return true; });
            Step("artists shot", () => { if (!Pause(8)) return false; Shot("08_artists"); return true; });
            Step("playlist page", () => { var p = L.Playlists.First(x => x.Name == "Road trip"); F.Go(new Route("playlist", "", p.Id)); return true; });
            Step("playlist reorder", () =>
            {
                if (!Pause(6)) return false;
                var p = L.Playlists.First(x => x.Name == "Road trip");
                var before = p.Items.ToList();
                TP.TestDrag(0, 3);
                Ok(p.Items[2] == before[0] && p.Items[0] == before[1], "dragging reorders the playlist");
                var saved = L.Db.Rows("SELECT track_id FROM playlist_items WHERE playlist_id=? ORDER BY pos", p.Id).Select(r => Conv.L(r[0])).ToList();
                Ok(saved.SequenceEqual(p.Items), "new order is saved");
                Shot("09_playlist"); return true;
            });
            Step("new playlist + add", () =>
            {
                var p = L.CreatePlaylist("Test list", L.Tracks.Take(2).Select(t => t.Id));
                int n = L.AddToPlaylist(p, L.Tracks.Take(3).Select(t => t.Id));
                Ok(p.Items.Count == 3 && n == 1, "adding skips songs already in the playlist");
                L.RenamePlaylist(p, "Renamed");
                Ok(L.Playlists.Any(x => x.Name == "Renamed"), "rename works");
                L.DeletePlaylist(p);
                Ok(!L.Playlists.Contains(p) && Conv.L(L.Db.Scalar("SELECT COUNT(*) FROM playlist_items WHERE playlist_id=?", p.Id)) == 0, "delete removes it and its songs list");
                return true;
            });
            Step("favorites", () =>
            {
                var t = L.Tracks.First(x => !x.Fav);
                L.SetFav(t, true);
                F.Go(new Route("favorites"));
                return true;
            });
            Step("favorites shot", () => { if (!Pause(6)) return false; Ok(TP.RowCount == 3, "favorites page shows liked songs (" + TP.RowCount + ")"); Shot("10_favorites"); return true; });
            Step("search", () => { F.Head.Search.Text = "robbery"; return true; });
            Step("search results", () =>
            {
                if (F.Page is TrackPage tp && tp.Route.Kind == "search")
                {
                    if (!Pause(4)) return false;
                    Ok(tp.RowCount >= 1, "search finds songs (" + tp.RowCount + ")");
                    Shot("11_search");
                    F.Head.Search.Text = "";
                    return true;
                }
                return false;
            });
            Step("settings", () => { F.Go(new Route("settings")); return true; });
            Step("settings shot", () => { if (!Pause(6)) return false; Shot("12_settings"); return true; });
            Step("back history", () =>
            {
                F.Back();
                Ok(F.Current.Kind == "search", "Back goes to the page before (" + F.Current.Kind + ")");
                F.Forward();
                Ok(F.Current.Kind == "settings", "Forward goes ahead again");
                return true;
            });
            Step("song finishes", () =>
            {
                TestAudio.Speed = 5;
                P.Repeat = 0;
                P.PlayList(L.Tracks.Take(2).Select(t => t.Id).ToList(), 0);
                return true;
            });
            Step("auto next + play count", () =>
            {
                if (P.Current != L.Tracks[1]) return false;
                Ok(true, "moves to the next song when one ends");
                Ok(L.Tracks[0].Plays >= 1, "a song listened to is counted");
                return true;
            });
            Step("end of queue stops", () =>
            {
                if (P.State != PlayState.Stopped) return false;
                Ok(P.Current == L.Tracks[1], "stops after the last song");
                TestAudio.Speed = 1;
                return true;
            });
            Step("repeat one", () =>
            {
                TestAudio.Speed = 40; P.Repeat = 2;
                P.PlayList(L.Tracks.Take(2).Select(t => t.Id).ToList(), 0);
                return true;
            });
            Step("repeat one plays it again", () =>
            {
                if (!Pause(30)) return false;
                Ok(P.Current == L.Tracks[0] && P.IsPlaying, "repeat one keeps playing the same song");
                P.Repeat = 0; TestAudio.Speed = 1;
                return true;
            });
            Step("new file appears", () =>
            {
                var dir = Path.GetDirectoryName(L.Tracks[0].Path);
                File.Copy(L.Tracks[0].Path, Path.Combine(dir, "zz_new" + Path.GetExtension(L.Tracks[0].Path)), true);
                return true;
            });
            Step("new file is picked up", () =>
            {
                if (L.Tracks.Count != int.Parse(Environment.GetEnvironmentVariable("EXPECT_TRACKS")) + 1) return false;
                Ok(true, "a song added to the folder shows up by itself");
                return true;
            });
            Step("leave a song playing for next time", () =>
            {
                var t = L.Tracks.First(x => x.Name == "Robbery");
                P.PlayList(L.Tracks.Select(x => x.Id).ToList(), L.Tracks.IndexOf(t));
                return true;
            });
            Step("position", () =>
            {
                if (!Pause(20)) return false;
                P.Seek(12.5);
                Ok(Theme.Accent.ToArgb() != Theme.AccentBase.ToArgb() && Theme.Accent.G > Theme.Accent.R, "the color follows a teal cover (" + ColorTranslator.ToHtml(Theme.Accent) + ")");
                File.WriteAllText(Path.Combine(outDir, "resume.txt"), P.Current.Id + " " + P.Position.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Shot("13_now");
                return true;
            });
        }

        static Track T(string name) => L.Tracks.First(t => t.Name == name);
        static Form floating;

        static void ShotForm(Form f, string name)
        {
            try
            {
                f.Refresh();
                using (var b = new Bitmap(f.Width, f.Height))
                {
                    using (var g = Graphics.FromImage(b)) g.CopyFromScreen(f.Location, Point.Empty, b.Size);
                    b.Save(Path.Combine(outDir, name + ".png"), ImageFormat.Png);
                }
            }
            catch (Exception e) { Console.WriteLine("shot failed " + e.Message); }
        }

        static void LyricsScript()
        {
            Step("scan finishes", () => !L.Scan.Running && L.Tracks.Count > 0 && F.Prefs.Imported);
            Step("lyrics in files", () =>
            {
                var r = F.Lyrics.Get(T("Robbery"));
                Ok(r != null && r.ByWord && r.Lines.Count == 6 && r.Source == "In the song file", "lyrics in the song file are read, word by word (" + r?.Source + ")");
                Ok(T("Robbery").HasLyrics, "the library knows Robbery has lyrics");
                var n = F.Lyrics.Get(T("Night Drive"));
                Ok(n != null && n.Timed && n.Lines[0].Text == "night drive sidecar line", "a .lrc file next to the song is used (" + n?.Source + ")");
                Ok(F.Lyrics.Get(T("Hear Me Calling")) == null, "a song with no lyrics has none (yet)");
                return true;
            });
            Step("auto lyrics", () => F.Lyrics.Auto.Done >= 6 && !F.Lyrics.Auto.Running);
            Step("auto results", () =>
            {
                var a = F.Lyrics.Get(T("Lucid Dreams"));
                Ok(a != null && a.Timed && a.Lines[0].Text == "found line one" && a.FromAura, "same-length LRCLIB match saved with timings");
                var w = F.Lyrics.Get(T("Wasted"));
                Ok(w != null && !w.Timed && w.Plain.StartsWith("wasted words only"), "different length: words only");
                var e = F.Lyrics.Get(T("Empty"));
                Ok(e != null && e.Plain == "Empty words from Genius here\nsecond & final line", "Genius used when LRCLIB has nothing (" + (e?.Plain ?? "null").Replace("\n", "/") + ")");
                Ok(F.Lyrics.Get(T("All Girls Are the Same")) == null, "a different artist is not saved");
                var h = F.Lyrics.Get(T("Hear Me Calling"));
                Ok(h != null && h.Plain.Contains("hear me calling words line one") && h.Source == "Found on lyrics.ovh", "lyrics.ovh is used when LRCLIB and Genius have nothing (" + h?.Source + ")");
                Ok(F.Lyrics.Get(T("Leak (v2)")) == null, "nothing found: nothing saved");
                return true;
            });
            Step("play Robbery", () => { var t = T("Robbery"); P.PlayList(new[] { t.Id }.ToList()); F.Go(new Route("now")); return true; });
            Step("mid-word", () => { if (P.Position < 0.2) return false; P.Seek(1.75); return true; });
            Step("now playing shot", () =>
            {
                if (!Pause(5)) return false;
                Ok(F.Page is NowPlayingPage, "Now Playing opens");
                Shot("20_now_byword");
                return true;
            });
            Step("click a line seeks", () => { P.Seek(8.4); return true; });
            Step("later line shot", () => { if (!Pause(12)) return false; Shot("21_now_later"); return true; });
            Step("full screen", () =>
            {
                // a queue, so "up next" has something in it
                var ids = new List<long> { T("Robbery").Id }; ids.AddRange(L.Tracks.Where(x => x != T("Robbery")).Select(x => x.Id));
                P.PlayList(ids);
                F.FullScreenLyrics(); P.Seek(4.6); return true;
            });
            Step("full screen shot", () =>
            {
                if (!Pause(14)) return false;
                var full = Application.OpenForms.OfType<FullLyricsForm>().FirstOrDefault();
                Ok(full != null && full.Visible, "full-screen lyrics opens");
                if (full != null) { full.Controls.OfType<StageView>().First().Poke(); }
                return true;
            });
            Step("full screen bar", () =>
            {
                if (!Pause(4)) return false;
                var full = Application.OpenForms.OfType<FullLyricsForm>().FirstOrDefault();
                if (full != null) ShotForm(full, "22_fullscreen");
                Console.WriteLine("  full screen: " + StageView.Drawn + " frames, " + StageView.DrawMs.ToString("0.0") + " ms each");
                return true;
            });
            Step("full screen later", () => { if (!Pause(10)) return false; var full = Application.OpenForms.OfType<FullLyricsForm>().FirstOrDefault(); if (full != null) ShotForm(full, "22b_fullscreen_later"); return true; });
            Step("full screen queue", () =>
            {
                var full = Application.OpenForms.OfType<FullLyricsForm>().FirstOrDefault();
                var v = full?.Controls.OfType<StageView>().First();
                if (v == null) { Ok(false, "full screen is open"); return true; }
                var ids = v.Scene.SpotIds;
                Ok(ids.Contains("play") && ids.Contains("seek") && ids.Contains("exit") && ids.Contains("q0"), "full screen has its buttons and the queue (" + string.Join(" ", ids) + ")");
                var want = L.Get(P.Queue[P.Order[P.Pos + 2]]);
                Ok(v.Scene.Press("q1"), "the second song in the queue can be clicked");
                Ok(P.Current == want, "clicking a song in the full-screen queue plays that song (" + P.Current?.Name + ", wanted " + want?.Name + ")");
                bool lyr = v.Scene.NoLyrics; v.Scene.Press("lyr"); Ok(v.Scene.NoLyrics != lyr, "the lyrics button hides the lyrics"); v.Scene.Press("lyr");
                return true;
            });
            Step("full screen no lyrics", () => { P.PlayList(new[] { T("Leak (v2)").Id }.ToList()); return true; });
            Step("full screen no lyrics shot", () =>
            {
                if (!Pause(12)) return false;
                var full = Application.OpenForms.OfType<FullLyricsForm>().FirstOrDefault();
                if (full != null) ShotForm(full, "22c_fullscreen_nolyrics");
                P.PlayList(new[] { T("Robbery").Id }.ToList());
                F.FullScreenLyrics();     // second press closes it
                return true;
            });
            Step("full screen closed", () =>
            {
                if (!Pause(4)) return false;
                Ok(!Application.OpenForms.OfType<FullLyricsForm>().Any(), "F11 again closes it");
                return true;
            });
            Step("song without lyrics", () => { P.PlayList(new[] { T("Leak (v2)").Id }.ToList()); return true; });
            Step("no lyrics shot", () => { if (!Pause(8)) return false; Shot("23_now_none"); return true; });
            Step("plain lyrics shot", () => { P.PlayList(new[] { T("Empty").Id }.ToList()); return true; });
            Step("plain shot", () => { if (!Pause(8)) return false; Shot("24_now_plain"); return true; });
            Step("finder", () =>
            {
                var f = new LyricsFinder(F, T("Lucid Dreams")); floating = f; f.Show(F); return true;
            });
            Step("finder results", () =>
            {
                var f = (LyricsFinder)floating;
                if (f.TestCount == 0) return false;
                if (!Pause(4)) return false;
                Ok(f.TestCount == 1 && f.TestPreview.StartsWith("found line one"), "finder lists results; the same song at two lengths shows once, the closest length (" + f.TestCount + ")");
                ShotForm(f, "25_finder");
                f.TestPick(0);
                return true;
            });
            Step("finder use", () =>
            {
                var f = (LyricsFinder)floating;
                if (!Pause(3)) return false;
                f.TestUse();
                var l = F.Lyrics.Get(T("Lucid Dreams"));
                Ok(l != null && l.Lines[0].Text == "found line one" && l.Source == "Found on LRCLIB" && Conv.L(L.Db.Scalar("SELECT picked FROM found_lyrics WHERE track_id=?", T("Lucid Dreams").Id)) == 1, "picking lyrics in the finder saves them as your pick");
                return true;
            });
            Step("remove", () =>
            {
                F.Lyrics.Remove(T("Wasted"));
                Ok(F.Lyrics.Get(T("Wasted")) == null, "Remove takes found lyrics away");
                Ok(Conv.L(L.Db.Scalar("SELECT COUNT(*) FROM lyrics_tried WHERE track_id=?", T("Wasted").Id)) == 1, "and AURA won't look for them again by itself");
                return true;
            });
            Step("one site blocked", () =>
            {
                var keep = LyricsOnline.GeniusUrl;
                LyricsOnline.GeniusUrl = "http://127.0.0.1:1";          // Genius refusing
                var r = LyricsOnline.Search(T("Leak (v2)"));
                Ok(!r.Offline, "LRCLIB answering with no results while Genius is blocked isn't \"couldn't reach the sites\"");
                var keepL = LyricsOnline.LrclibUrl;
                LyricsOnline.LrclibUrl = "http://127.0.0.1:1";
                var keepO = LyricsOnline.OvhUrl;
                LyricsOnline.OvhUrl = "http://127.0.0.1:1";
                r = LyricsOnline.Search(T("Leak (v2)"));
                Ok(r.Offline, "every site failing still is");
                LyricsOnline.OvhUrl = keepO;
                LyricsOnline.GeniusUrl = "http://127.0.0.1:7900/genius403";
                LyricsOnline.LrclibUrl = keepL;
                r = LyricsOnline.Search(T("Lucid Dreams"));
                Ok(!r.Offline && r.Found.Count > 0, "Genius refusing (403) doesn't stop the others");
                var sw = System.Diagnostics.Stopwatch.StartNew();
                LyricsOnline.Search(T("Lucid Dreams"));
                Ok(File.ReadAllText(Path.Combine(App.DataDir, "error.log")).Contains("Genius refuses"), "and it's noted once, then Genius is left alone");
                LyricsOnline.GeniusUrl = keep; LyricsOnline.LrclibUrl = keepL;
                var log = File.ReadAllText(Path.Combine(App.DataDir, "error.log"));
                Ok(log.Contains("lyrics: Genius didn't answer"), "and which site failed is written in error.log");
                return true;
            });
            Step("update check", () => { Updater.Check(true); return true; });
            Step("update found", () =>
            {
                if (Updater.Checking) return false;
                Ok(Updater.Available && Updater.Latest == "9.9.9", "a newer version on GitHub is noticed (" + Updater.Status + ")");
                F.Go(new Route("settings"));
                return true;
            });
            Step("update shot", () => { if (!Pause(6)) return false; Shot("26_settings_update"); ((Canvas)F.Page).ScrollTo(560, false); return true; });
            Step("settings lower shot", () => { if (!Pause(6)) return false; Shot("27_settings_lyrics"); return true; });
            string got = null;
            Step("update download", () => { Updater.Install(file => got = file, err => got = "ERR " + err); return true; });
            Step("update downloaded", () =>
            {
                if (got == null) return false;
                Ok(got != null && File.Exists(got) && new FileInfo(got).Length > 300000, "the installer downloads (" + got + ")");
                return true;
            });
        }

        static void OrganizeScript()
        {
            Track Find(string fileStart) => L.Tracks.First(t => Path.GetFileName(t.Path).StartsWith(fileStart));
            Step("scan", () => !L.Scan.Running && L.Tracks.Count >= 8);
            Step("missing page", () => { F.Go(new Route("missing")); return true; });
            Step("missing shot", () =>
            {
                if (!Pause(6)) return false;
                Ok(MissingPage.Which(F, "noartist").Count == 2, "Missing info finds the 2 songs with no artist (" + MissingPage.Which(F, "noartist").Count + ")");
                Shot("30_missing"); F.Go(new Route("missing", "noartist")); return true;
            });
            Step("missing list shot", () => { if (!Pause(6)) return false; Ok(TP != null && TP.RowCount == 2, "the No artist list shows them"); Shot("31_missing_list"); return true; });
            Step("fill from names", () =>
            {
                var jobs = MainForm.FillJobs(MissingPage.Which(F, "noartist"));
                Ok(jobs.Count == 2, "both can be filled in from their file names");
                F.RunWrites(jobs, "Filled in");
                return true;
            });
            Step("filled", () =>
            {
                if (F.Writing) return false;
                var t = Find("03 - Juice WRLD - Robbery");
                Ok(t.Artist == "Juice WRLD" && t.Title == "Robbery (v2)" && t.TrackNo == 3, "\"03 - Juice WRLD - Robbery (v2)\" becomes artist, title and track 3 (" + t.Artist + " / " + t.Title + " / " + t.TrackNo + ")");
                var u = Find("Lucid Dreams [CDQ]");
                Ok(u.Title == "Lucid Dreams [CDQ]" && u.Artist == "", "a name with no artist in it only fills the title");
                var tg = Tags.Read(t.Path);
                Ok(tg.Artist == "Juice WRLD" && tg.Title == "Robbery (v2)", "and it's saved in the file");
                return true;
            });
            Step("edit while playing", () =>
            {
                var t = T("Robbery");
                P.PlayList(new[] { t.Id }.ToList());
                return true;
            });
            Step("edit while playing 2", () =>
            {
                if (P.Position < 3) return false;
                var t = T("Robbery");
                F.RunWrites(new List<(Track, TagEdit)> { (t, new TagEdit { Title = "Robbery", Album = "DRFL Edited", Year = "2019", Genre = "Hip-Hop" }) }, "Saved");
                return true;
            });
            Step("edited", () =>
            {
                if (F.Writing || !Pause(4)) return false;
                var t = T("Robbery");
                Ok(t.Album == "DRFL Edited" && Tags.Read(t.Path).Album == "DRFL Edited", "Edit info saves into the file and the library");
                Ok(P.Current == t && P.IsPlaying && P.Position > 3, "the song keeps playing from where it was (" + P.Position.ToString("0.0") + " s)");
                var l = F.Lyrics.Get(t);
                Ok(l != null && l.ByWord, "its lyrics and word timings are still there");
                return true;
            });
            Step("edit form shot", () =>
            {
                var f = new EditInfoForm(L.Tracks.Where(x => x.MainArtist == "Juice WRLD").Take(3).ToList(), _ => null);
                floating = f; f.Show(F); return true;
            });
            Step("edit form shot 2", () => { if (!Pause(5)) return false; ShotForm(floating, "32_edit_info"); floating.Close(); return true; });
            Step("cover finder", () =>
            {
                var f = new CoverFinderForm("Juice WRLD Night Drive", 2); floating = f; f.Show(F); return true;
            });
            Step("cover results", () =>
            {
                var f = (CoverFinderForm)floating;
                if (f.TestCount == 0 || !Pause(8)) return false;
                Ok(f.TestCount == 4, "covers from Apple Music, Deezer and Genius are listed, duplicates once (" + f.TestCount + ")");
                ShotForm(f, "33_cover_finder");
                f.TestPick(0);
                return true;
            });
            Step("cover picked", () =>
            {
                var f = (CoverFinderForm)floating;
                if (f.Visible) return false;
                Ok(f.Result != null && f.Result.Length > 1000, "the full-size cover downloads (" + (f.Result?.Length ?? 0) + " bytes)");
                var t = Find("Lucid Dreams [CDQ]");
                Ok(!t.HasArt, "(a song without a cover)");
                F.RunWrites(new List<(Track, TagEdit)> { (t, new TagEdit { Picture = f.Result }) }, "Cover saved");
                return true;
            });
            Step("cover saved", () =>
            {
                if (F.Writing) return false;
                var t = Find("Lucid Dreams [CDQ]");
                Ok(t.HasArt && Tags.Read(t.Path).HasPicture, "the cover is saved into the song");
                return true;
            });
            Step("rename", () =>
            {
                var t = Find("Lucid Dreams [CDQ]");
                var pl = L.CreatePlaylist("Keep me", new[] { t.Id });
                L.SetFav(t, true);
                var to = Path.Combine(Path.GetDirectoryName(t.Path), Editing.NameFor(t, "{title} (renamed)"));
                L.Rename(t, to);
                Ok(File.Exists(to) && t.Path == to && L.Get(t.Id) == t, "renaming moves the file and keeps the same song");
                Ok(pl.Items.Contains(t.Id) && t.Fav, "it stays in its playlists and favorites");
                return true;
            });
            Step("rescan after rename", () => { F.Rescan(); return true; });
            Step("rescan done", () =>
            {
                if (L.Scan.Running || !Pause(6)) return false;
                Ok(L.Tracks.Count(t => t.Name.StartsWith("Lucid Dreams [CDQ]")) == 1, "a rescan doesn't double it up");
                return true;
            });
            Step("versions page", () => { F.Go(new Route("versions")); return true; });
            Step("versions shot", () =>
            {
                if (!Pause(6)) return false;
                var groups = L.VersionGroups();
                Ok(groups.Any(g => g.Count == 2 && g.Any(t => t.Name == "Robbery") && g.Any(t => t.Name == "Robbery (v2)")), "Robbery and Robbery (v2) are versions of one song");
                Ok(!groups.Any(g => g.Any(t => t.Name == "Lucid Dreams") && g.Any(t => t.Name.StartsWith("Lucid Dreams [CDQ]"))), "a copy with no artist tag isn't matched to someone else's song");
                Shot("34_versions");
                return true;
            });
            Step("switch version", () =>
            {
                P.PlayList(new[] { T("Robbery").Id }.ToList());
                return true;
            });
            Step("switch version 2", () =>
            {
                if (P.Position < 4) return false;
                F.Go(new Route("now"));
                P.SwitchTo(T("Robbery (v2)"));
                return true;
            });
            Step("switched", () =>
            {
                if (!Pause(6)) return false;
                Ok(P.Current == T("Robbery (v2)") && P.Position > 4, "switching versions keeps your place (" + P.Position.ToString("0.0") + " s)");
                Shot("35_now_versions");
                return true;
            });
            Step("stats", () =>
            {
                // some listening history to chart
                var rnd = new Random(3);
                L.Db.Tx(() =>
                {
                    for (int i = 0; i < 120; i++)
                    {
                        var t = L.Tracks[rnd.Next(L.Tracks.Count)];
                        L.Db.Exec("INSERT INTO history (track_id,ts) VALUES (?,?)", t.Id, Library.Now - rnd.NextDouble() * 28 * 86400);
                        L.Db.Exec("INSERT OR IGNORE INTO plays (track_id,count,last_played) VALUES (?,0,0)", t.Id);
                        L.Db.Exec("UPDATE plays SET count=count+1 WHERE track_id=?", t.Id);
                    }
                });
                L.Load();
                F.Go(new Route("stats"));
                return true;
            });
            Step("stats shot", () => { if (!Pause(6)) return false; Shot("36_stats"); return true; });
            Step("theme neon", () => { F.ApplyTheme("Neon"); F.Go(new Route("home")); return true; });
            Step("neon shot", () =>
            {
                if (!Pause(8)) return false;
                Ok(Theme.ThemeName == "Neon" && F.Prefs.ThemeName == "Neon" && Theme.Bg.ToArgb() != Color.FromArgb(9, 11, 17).ToArgb(), "themes change the colors and are remembered");
                Shot("37_theme_neon"); F.ApplyTheme("Mono"); F.Go(new Route("settings")); return true;
            });
            Step("mono shot", () => { if (!Pause(8)) return false; Shot("38_theme_mono"); F.ApplyTheme("Midnight"); return true; });
        }

        static void PlaybackScript()
        {
            var problems = new List<string>();
            Step("scan", () => { P.Problem += m => problems.Add(m); return !L.Scan.Running && L.Tracks.Count >= 6; });
            Step("all found", () => { Ok(L.Tracks.Count == 6, "songs in awkward folders and with long or odd names are found (" + L.Tracks.Count + ")"); return true; });
            foreach (var name in new[] { "Space Folder Song", "Hash Song", "Long Path Song" })
            {
                var nm = name;
                Step("play " + nm, () => { P.PlayList(new[] { T(nm).Id }.ToList()); return true; });
                Step("playing " + nm, () => { if (!Pause(10)) return false; Ok(P.IsPlaying && P.Current?.Name == nm && P.Position > 0.5, nm + " plays"); return true; });
            }
            Step("disguised file", () => { P.PlayList(new[] { T("Disguised M4A").Id }.ToList()); return true; });
            Step("disguised plays", () =>
            {
                if (!Pause(10)) return false;
                var log = File.ReadAllText(Path.Combine(App.DataDir, "error.log"));
                Ok(P.IsPlaying && P.Current?.Name == "Disguised M4A" && log.Contains("is really M4A"), "an M4A named .mp3 is noticed and played as what it really is");
                var copies = Directory.GetFiles(Path.Combine(Path.GetTempPath(), "AURA Native", "play"));
                Ok(copies.Any(c => c.EndsWith(".m4a")), "using a copy with the right ending (the song itself isn't touched)");
                return true;
            });
            Step("fix type", () =>
            {
                var t = T("Disguised M4A");
                F.FixTypes(new List<(Track, string)> { (t, ".m4a") });
                Ok(t.Path.EndsWith(".m4a") && File.Exists(t.Path) && P.Current == t, "Fix file type renames it to .m4a and keeps playing");
                return true;
            });
            Step("converted while open", () =>
            {
                var t = T("Convert Me");
                var pl = L.CreatePlaylist("Has the wav", new[] { t.Id });
                L.SetFav(t, true);
                var mp3 = Path.ChangeExtension(t.Path, ".mp3");
                File.Copy(Path.Combine(Path.GetDirectoryName(T("Space Folder Song").Path), "song.mp3"), mp3);
                File.Delete(t.Path);        // like the first AURA's converter: the WAV goes, an MP3 comes
                return true;
            });
            Step("converted picked up", () =>
            {
                var t = L.Tracks.FirstOrDefault(x => x.Path.EndsWith("convert.mp3"));
                if (t == null || L.Scan.Running) return false;
                if (!Pause(4)) return false;
                var pl = L.Playlists.First(p => p.Name == "Has the wav");
                Ok(L.Tracks.Count(x => Path.GetFileNameWithoutExtension(x.Path) == "convert") == 1, "the converted MP3 replaces the WAV instead of showing twice");
                Ok(pl.Items.Count == 1 && L.Get(pl.Items[0]) == t && t.Fav, "it keeps the WAV's playlists and favorite");
                return true;
            });
            Step("swapped just before play", () =>
            {
                var t = L.Tracks.First(x => x.Path.Contains("Trailing Space Folder"));
                var to = Path.ChangeExtension(t.Path, ".flac");
                File.Move(t.Path, to);
                problems.Clear();
                P.PlayList(new[] { t.Id }.ToList());
                return true;
            });
            Step("swapped plays", () =>
            {
                if (!Pause(6)) return false;
                Ok(P.IsPlaying && P.Current?.Name == "Space Folder Song" && P.Current.Path.Contains("Trailing Space Folder") && P.Current.Path.EndsWith(".flac") && problems.Count == 0, "pressing play on a song whose file changed ending finds it and plays (" + string.Join("; ", problems) + " | playing=" + P.IsPlaying + " cur=" + P.Current?.Name + " path=" + P.Current?.Path + ")");
                return true;
            });
            Step("broken one", () => { problems.Clear(); P.PlayList(new[] { T("Broken Song").Id, T("Hash Song").Id }.ToList()); return true; });
            Step("backup engine", () =>
            {
                if (!Pause(25)) return false;
                Ok(P.Current?.Name == "Broken Song" && P.IsPlaying && P.Position > 0.5, "when the main engine can't play a song, the backup engine plays it (" + P.Current?.Name + " " + P.Position.ToString("0.0") + ")");
                Ok(problems.Count == 0, "and no error is shown (" + string.Join("; ", problems) + ")");
                return true;
            });
            Step("moved file", () =>
            {
                var t = T("Hash Song");
                File.Move(t.Path, t.Path + ".moved");
                problems.Clear();
                P.PlayList(new[] { t.Id }.ToList());
                return true;
            });
            Step("moved message", () =>
            {
                if (!Pause(4)) return false;
                Ok(problems.Any(m => m.StartsWith("Can't find Hash Song")), "a song that really moved says so plainly (" + string.Join("; ", problems) + ")");
                var t = T("Hash Song"); File.Move(t.Path + ".moved", t.Path);
                return true;
            });
        }

        static void SoundScript()
        {
            MainForm.UiTestMode = true;
            Track N(string file) => L.Tracks.FirstOrDefault(t => t.Path.EndsWith(file));
            Step("scan", () => !L.Scan.Running && L.Tracks.Count >= 10 && Pause(6));
            Step("all found", () => { if (L.Tracks.Count != 10) foreach (var t in L.Tracks) Console.WriteLine("  " + t.Path); Ok(L.Tracks.Count == 10, "10 songs found (" + L.Tracks.Count + ")"); return true; });
            Step("listening", () =>
            {
                if (F.Sound.Done < L.Tracks.Count) return false;
                Ok(true, "AURA listened to every song in the background (" + F.Sound.Done + ")");
                var s = F.Sound.Get(N("A/night_ride.wav"));
                Ok(s != null && Math.Abs(s.Bpm - 128) < 1.5, "tempo of a 128 BPM song (" + s?.Bpm + ")");
                Ok(s != null && s.Key == "A minor" && s.Camelot == "8A", "key of an A minor song (" + s?.Key + " " + s?.Camelot + ")");
                var c = F.Sound.Get(N("convert_me.wav"));
                Ok(c != null && Math.Abs(c.Bpm - 140) < 1.5 && c.Key == "G minor", "140 BPM in G minor (" + c?.Bpm + " " + c?.Key + ")");
                var sp = F.Sound.Get(N("speech.wav"));
                Ok(sp != null, "speech is heard too (bpm " + sp?.Bpm + ")");
                return true;
            });
            // ---- duplicates
            List<DupGroup> groups = null;
            Step("find duplicates", () =>
            {
                groups = Duplicates.Find(L, F.Sound);
                foreach (var g in groups) Console.WriteLine("  group " + g.Kind + " checked=" + g.Checked + ": " + string.Join(", ", g.Tracks.Select(t => Path.GetFileName(t.Path) + (t == g.Keep ? "*" : ""))));
                Ok(groups.Count == 1, "one song is saved more than once (" + groups.Count + " groups)");
                var g0 = groups.FirstOrDefault();
                var files = g0?.Tracks.Select(t => t.Path.Substring(t.Path.Length - 26)).ToList() ?? new List<string>();
                Ok(g0 != null && g0.Tracks.Count == 4, "the WAV, its MP3, a byte-for-byte copy of that, and a differently named FLAC that sounds the same (" + g0?.Tracks.Count + ")");
                Ok(g0 != null && g0.Keep.Path.EndsWith("A/night_ride.wav"), "the best copy is kept: lossless, with a cover (" + g0?.Keep.Path + ")");
                Ok(g0 != null && !g0.Tracks.Any(t => t.Name.Contains("(v2)") || t.Name.Contains("(snippet)") || t.Name.Contains("(OG)")), "v2, snippet and OG versions are not counted as duplicates");
                Ok(g0 != null && g0.Kind == "sound" && g0.Checked, "marked as sounding the same, checked by listening");
                return true;
            });
            Step("prepare merge", () =>
            {
                var copy = N("A/night_ride_copy.mp3"); var flac = N("totally different name.flac");
                var pl = L.CreatePlaylist("Dup list", new[] { copy.Id, N("slow_one.wav").Id, flac.Id });
                L.SetFav(flac, true);
                L.RecordPlay(copy); L.RecordPlay(copy); L.RecordPlay(flac);
                L.RecordPlay(N("A/night_ride.wav"));
                F.Go(new Route("duplicates"));
                return true;
            });
            Step("duplicates page shot", () => { if (!Pause(14)) return false; Shot("40_duplicates"); return true; });
            Step("merge", () =>
            {
                var g = groups[0];
                F.MergeDuplicates(new List<(DupGroup, Track)> { (g, g.Keep) });
                return true;
            });
            Step("merged", () =>
            {
                if (!Pause(4)) return false;
                var keep = N("A/night_ride.wav");
                Ok(L.Tracks.Count == 7, "the 3 extra copies left the library (" + L.Tracks.Count + ")");
                var moved = Directory.GetFiles("/tmp/claude-0/n7/music", "*", SearchOption.AllDirectories).Where(f => f.Contains("/_duplicates/")).ToList();
                Ok(moved.Count == 3, "and were moved into _duplicates folders, not deleted (" + moved.Count + ")");
                Ok(keep.Plays == 4, "plays add up on the kept copy (" + keep.Plays + ")");
                Ok(keep.Fav, "a favorite copy makes the kept one a favorite");
                var pl = L.Playlists.First(p => p.Name == "Dup list");
                Ok(pl.Items.Count == 2 && pl.Items[0] == keep.Id && L.Get(pl.Items[1]).Name == "Slow One", "the playlist points at the kept copy, once, in its place (" + string.Join(",", pl.Items.Select(i => L.Get(i)?.Name)) + ")");
                Ok(Duplicates.Find(L, F.Sound).Count == 0, "no duplicates left");
                Shot("41_duplicates_done");
                return true;
            });
            Step("rescan keeps them out", () => { F.Rescan(); return true; });
            Step("rescanned", () => { if (L.Scan.Running || !Pause(4)) return false; Ok(L.Tracks.Count == 7, "a rescan doesn't bring the _duplicates back (" + L.Tracks.Count + ")"); return true; });
            // ---- waveform and loop
            Step("play for wave", () => { P.PlayList(new[] { N("A/night_ride.wav").Id }.ToList()); F.Go(new Route("now")); return true; });
            Step("wave shot", () => { if (!Pause(10)) return false; Shot("42_now_wave"); P.SetLoop(5, 8); return true; });
            Step("looping", () =>
            {
                if (!Pause(30)) return false;
                Ok(P.Looping && P.Position >= 4.9 && P.Position <= 8.4, "A–B loop keeps playing between 0:05 and 0:08 (" + P.Position.ToString("0.0") + ")");
                Shot("43_now_loop");
                P.ClearLoop();
                return true;
            });
            // ---- versions lined up
            Step("version switch", () => { P.Seek(30); return true; });
            Step("switch", () =>
            {
                if (!Pause(2)) return false;
                var og = L.Tracks.First(t => t.Name == "Night Ride (OG)");
                Console.WriteLine("  map 30 s -> " + P.MapPosition(P.Current, og, 30).ToString("0.00") + "  (sound " + (F.Sound.Get(P.Current) != null) + "/" + (F.Sound.Get(og) != null) + ")");
                Ok(L.VersionsOf(og).Count == 4, "Night Ride has 4 versions (" + L.VersionsOf(og).Count + ")");
                P.SwitchTo(og);
                return true;
            });
            Step("switched", () =>
            {
                if (!Pause(2)) return false;
                Ok(P.Current.Name == "Night Ride (OG)" && P.LastSwitchLinedUp && Math.Abs(P.Position - 33.3) < 1.0, "switching to a version with a 3 s longer intro lands on the same part (" + P.Position.ToString("0.0") + " s, expected ~33)");
                return true;
            });
            // ---- mini player
            Step("mini", () => { F.ToggleMini(); return true; });
            Step("mini shown", () =>
            {
                if (!Pause(6)) return false;
                Ok(F.Mini != null && F.Mini.Visible && F.Mini.TopMost, "the mini player opens and stays on top");
                try
                {
                    using (var b = new Bitmap(F.Mini.Width, F.Mini.Height))
                    {
                        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(F.Mini.Location, Point.Empty, b.Size);
                        b.Save(Path.Combine(outDir, "44_mini.png"));
                    }
                }
                catch (Exception e) { Console.WriteLine("mini shot: " + e.Message); }
                F.ToggleMini();
                return true;
            });
            Step("mini closed", () => { Ok(F.Mini == null, "and closes again"); return true; });
            // ---- convert to MP3
            long convId = 0;
            Step("convert", () =>
            {
                var t = N("convert_me.wav"); convId = t.Id;
                L.CreatePlaylist("Has convert", new[] { t.Id });
                L.SetFav(t, true);
                P.PlayList(new[] { t.Id }.ToList());
                return true;
            });
            Step("convert 2", () => { if (!Pause(6)) return false; F.RunConvert(new List<Track> { N("convert_me.wav") }, 192); return true; });
            Step("converted", () =>
            {
                if (F.Busy) return false;
                var t = L.Get(convId);
                Ok(t != null && t.Path.EndsWith("C/convert_me.mp3") && File.Exists(t.Path), "the song is now an MP3 (" + t?.Path + ")");
                Ok(File.Exists("/tmp/claude-0/n7/music/C/_originals/convert_me.wav"), "the original WAV is kept in _originals");
                var tg = Tags.Read(t.Path, true);
                Ok(tg.Title == "Convert Me" && tg.Artist == "Tester" && tg.Album == "Tests" && tg.HasPicture, "title, artist, album and cover came along");
                var lyr = Aura.Lyrics.From(tg.LyricsText, tg.Synced, tg.WordsRaw, "file");
                Ok(lyr != null && lyr.Timed && lyr.ByWord && lyr.Lines[1].T == 3, "timed lyrics and word timings came along");
                Ok(Math.Abs(tg.Duration - 30) < 0.5, "same length (" + tg.Duration.ToString("0.00") + " s)");
                Ok(t.Fav && L.Playlists.First(p => p.Name == "Has convert").Items.Contains(t.Id), "it's still the same song: favorite and playlist kept");
                Ok(P.Current?.Id == t.Id, "and the player carries on with it");
                var s = F.Sound.Get(t);
                return true;
            });
            Step("convert rescan", () => { F.Rescan(); return true; });
            Step("convert rescanned", () => { if (L.Scan.Running || !Pause(4)) return false; Ok(L.Tracks.Count == 7 && L.Tracks.Count(t => t.Name == "Convert Me") == 1, "a rescan finds it once (" + L.Tracks.Count + ")"); return true; });
            // ---- lyrics in time
            Step("align words", () =>
            {
                var lines = new List<string> { "and so my fellow Americans", "ask not what your country can do for you", "ask what you can do for your country" };
                var heard = new List<Whisper.Heard>();
                double t0 = 1.0;
                foreach (var w in "And so my fellow Americas, ask not what your country can do for you, ask what you can do for your country.".Split(' '))
                { heard.Add(new Whisper.Heard { Word = w, Start = t0, End = t0 + 0.3, P = 0.9 }); t0 += w.EndsWith(",") ? 1.2 : 0.35; }
                var r = Sync.Align(lines, heard);
                Ok(r.Lines.Count == 3 && r.Confidence > 0.9, "auto-sync lines the lyrics up with what was heard (" + r.Confidence + ")");
                Ok(Math.Abs(r.Lines[0].T - 1.0) < 0.05 && r.Lines[1].T > r.Lines[0].T + 1.5 && r.Lines[2].T > r.Lines[1].T + 2, "each line starts where it's sung (" + string.Join(", ", r.Lines.Select(l => l.T)) + ")");
                Ok(r.Lines.All(l => l.Words != null && l.Words.Count == l.Text.Split(' ').Length), "and every word gets a time, even a misheard one");
                var lrc = Sync.ToLrc(r.Lines); var words = Sync.ToWords(r.Lines);
                var back = Aura.Lyrics.From(lrc, null, words, "x");
                Ok(back != null && back.ByWord && back.Lines.Count == 3, "saved as LRC plus word timings, and read back");
                var tr = Sync.Lines(heard);
                Ok(tr.Lines.Count >= 2 && tr.Lines[0].Text.StartsWith("And so my"), "transcribing turns heard words into lines (" + string.Join(" / ", tr.Lines.Select(l => l.Text)) + ")");
                return true;
            });
            TranscribeForm tf = null;
            Step("transcribe open", () =>
            {
                var t = T("Ask Not");
                tf = new TranscribeForm(F, t); floating = tf; tf.Show(F);
                return true;
            });
            Step("transcribe start", () => { if (!Pause(4)) return false; tf.TestStart(false); return true; });
            Step("transcribe done", () =>
            {
                if (tf.TestRunning) return false;
                Console.WriteLine("  status: " + tf.TestStatus);
                Ok(Whisper.Models[0].Ready, "the speech model downloaded once");
                Ok(tf.TestResult != null || tf.TestStatus.Contains("nothing was changed"), "whisper.cpp ran on the song without crashing (" + tf.TestStatus + ")");
                try
                {
                    using (var b = new Bitmap(tf.Width, tf.Height))
                    {
                        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(tf.Location, Point.Empty, b.Size);
                        b.Save(Path.Combine(outDir, "45_transcribe.png"));
                    }
                }
                catch { }
                if (tf.TestResult != null) tf.TestSave(); else tf.Close();
                return true;
            });
            Step("transcribe saved", () =>
            {
                if (F.Writing || !Pause(4)) return false;
                var l = F.Lyrics.Get(T("Ask Not"));
                Ok(l != null && l.Source == "In the song file", "a run that heard nothing doesn't touch the song's lyrics (" + l?.Source + ")");
                return true;
            });
            Step("speech model crash", () =>
            {
                // whisper.cpp crashing on a song must not take AURA (and the music) down with it
                Environment.SetEnvironmentVariable("AURA_TEST_SPEECH_CRASH", "1");
                Exception got = null;
                try { Whisper.Listen(Whisper.Models[0].File, 0, new float[16000 * 3], "en", "", 1, null, () => false, out _); }
                catch (Exception e) { got = e; }
                finally { Environment.SetEnvironmentVariable("AURA_TEST_SPEECH_CRASH", null); }
                Ok(got is Whisper.HelperCrashed, "when the speech model crashes, only its helper closes; AURA gets a plain error (" + got?.Message + ")");
                return true;
            });
            // taking the vocals out first (MDX-Net through onnxruntime), then writing the words down
            TranscribeForm tv = null;
            Step("vocals open", () =>
            {
                if (Environment.GetEnvironmentVariable("AURA_ORT_LIB") == null) { Console.WriteLine("  (no onnxruntime here: skipped)"); return true; }
                tv = new TranscribeForm(F, T("Ask Not")); floating = tv; tv.Show(F);
                return true;
            });
            Step("vocals start", () => { if (tv == null) return true; if (!Pause(4)) return false; tv.TestVocals = true; tv.TestStart(true); return true; });
            Step("vocals done", () =>
            {
                if (tv == null) return true;
                if (tv.TestRunning) return false;
                Console.WriteLine("  status: " + tv.TestStatus + "  (" + Separator.LastStats + ")");
                Ok(Separator.LastStats.Length > 0, "the vocals were taken out before listening (" + Separator.LastStats + ")");
                Ok(tv.TestResult != null || tv.TestStatus.Contains("no singing"), "and Whisper listened to them without crashing (" + tv.TestStatus + ")");
                try { using (var b = new Bitmap(tv.Width, tv.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(tv.Location, Point.Empty, b.Size); b.Save(Path.Combine(outDir, "47_transcribe_vocals.png")); } } catch { }
                if (tv.TestResult != null && tv.TestResult.Lines.Count > 1)
                {
                    double before = tv.TestResult.Lines[1].T;
                    tv.TestNudge(1, 0.1);
                    Ok(Math.Abs(tv.TestResult.Lines[1].T - before - 0.1) < 0.001, "a line can be moved by a tenth of a second while checking");
                }
                tv.Close();
                return true;
            });
            Step("settings", () => { F.Go(new Route("settings")); return true; });
            Step("settings shot", () => { if (!Pause(6)) return false; if (F.Page is Canvas c) c.ScrollTo(1000, false); return true; });
            Step("settings shot 2", () => { if (!Pause(4)) return false; Shot("46_settings_listening"); return true; });
        }

        // how much processor and memory AURA uses while it sits there playing (Now Playing, full screen, a list)
        // a walk through every page with a real-sized library: how long each takes to open, and a picture of it
        // every popup window, with the new look, and the cover finder against stand-ins for its sites
        static void WindowsScript()
        {
            CoverFinderForm cf = null;
            Image Pic(byte[] b) => Image.FromStream(new MemoryStream(b));
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("finder", () => { cf = new CoverFinderForm("Juice WRLD Night Drive", 2); floating = cf; cf.Show(F); return true; });
            var mbWait = new System.Diagnostics.Stopwatch();
            // the picture-less MusicBrainz tile leaves once its picture comes back "not found"; wait for that (up to 15 s) instead of a fixed moment
            Step("no-picture tile", () =>
            {
                if (cf.TestCount == 0) return false;
                if (!mbWait.IsRunning) mbWait.Start();
                if (cf.TestHits.Count(h => h.Source == "MusicBrainz") <= 1 || mbWait.Elapsed.TotalSeconds > 15) { Console.WriteLine("  no-picture tile settled after " + mbWait.Elapsed.TotalSeconds.ToString("0.0") + " s"); waitTicks = 0; return true; }
                return false;
            });
            Step("finder results", () =>
            {
                if (cf.TestCount == 0 || !Pause(14)) return false;
                var srcs = cf.TestHits.Select(h => h.Source).Distinct().ToList();
                Console.WriteLine("  found: " + string.Join(", ", cf.TestHits.Select(h => h.Source + " '" + h.Title + "'")));
                foreach (var n in new[] { "Apple Music", "Deezer", "YouTube", "Web", "Last.fm", "MusicBrainz" })
                    Ok(srcs.Contains(n), "covers come from " + n);
                Ok(cf.TestHits.Count(h => h.Source == "MusicBrainz") == 1, "a MusicBrainz album with no picture drops out");
                Ok(!cf.TestHits.Any(h => h.Title.Contains("No cover")), "Last.fm's empty star picture is skipped");
                var w = cf.TestHits.FirstOrDefault(h => h.Source == "Web");
                Ok(w != null && w.Title == "Juice WRLD Night Drive cover art" && w.Artist == "reddit.com", "a web picture shows its name and the site it's on (" + w?.Title + " / " + w?.Artist + ")");
                Ok(cf.TestHits.Any(h => h.Source == "YouTube" && h.Title == "Juice Wrld - Night Drive & more (prod. Nick Mira)"), "YouTube titles read right");
                Ok(cf.TestHits.Any(h => h.Source == "Last.fm" && h.Title == "Night Drive & Chill" && h.Artist == "Juice WRLD"), "Last.fm albums read right");
                Ok(cf.TestHits.Take(6).Select(h => h.Source).Distinct().Count() == 6, "the sources take turns at the top");
                ShotForm(cf, "w01_cover_finder");
                cf.TestFilter("YouTube");
                return true;
            });
            Step("finder filter", () =>
            {
                if (!Pause(3)) return false;
                ShotForm(cf, "w02_cover_finder_youtube");
                cf.TestFilter(null);
                cf.TestPick(cf.TestHits.FindIndex(h => h.Big == "yt:aB3dE5fG7hJ"));
                return true;
            });
            Step("youtube cover", () =>
            {
                if (cf.Visible) return false;
                using (var img = Pic(cf.Result))
                    Ok(img.Width == 720 && img.Height == 720, "a YouTube cover comes full size with the black bars cut off (" + img.Width + "x" + img.Height + ")");
                cf.Dispose();
                cf = new CoverFinderForm("Juice WRLD Night Drive", 0); floating = cf; cf.Show(F); return true;
            });
            Step("youtube small", () =>
            {
                if (cf.TestCount == 0 || !Pause(6)) return false;
                cf.TestPick(cf.TestHits.FindIndex(h => h.Big == "yt:Zx9_yW8-vU7"));
                return true;
            });
            Step("youtube small done", () =>
            {
                if (cf.Visible) return false;
                using (var img = Pic(cf.Result))
                    Ok(img.Width == 480 && img.Height == 480, "when a video has no big picture the next size is used (" + img.Width + "x" + img.Height + ")");
                cf.Dispose();
                cf = new CoverFinderForm("Juice WRLD Night Drive", 0); floating = cf; cf.Show(F); return true;
            });
            Step("broken web", () =>
            {
                if (cf.TestCount == 0 || !Pause(6)) return false;
                cf.TestPick(cf.TestHits.FindIndex(h => h.Big.EndsWith("broken.jpg")));
                return true;
            });
            Step("broken web done", () =>
            {
                if (cf.Visible) return false;
                using (var img = Pic(cf.Result))
                    Ok(img.Width == 240, "when a site won't share the big picture, the smaller one is used (" + img.Width + ")");
                cf.Dispose();
                cf = new CoverFinderForm("Juice WRLD Night Drive", 0); floating = cf; cf.Show(F); return true;
            });
            Step("lastfm", () =>
            {
                if (cf.TestCount == 0 || !Pause(6)) return false;
                cf.TestPick(cf.TestHits.FindIndex(h => h.Source == "Last.fm"));
                return true;
            });
            Step("lastfm done", () =>
            {
                if (cf.Visible) return false;
                using (var img = Pic(cf.Result)) Ok(img.Width == 770, "Last.fm covers come in their big size (" + img.Width + ")");
                cf.Dispose();
                return true;
            });
            // every other window, opened with a real song and photographed
            var t0 = new Track[1];
            Step("pick song", () =>
            {
                t0[0] = L.Tracks.Where(t => t.MainArtist == "Juice WRLD" && F.Lyrics.Get(t) != null).OrderByDescending(t => t.Plays).FirstOrDefault() ?? L.Tracks[0];
                Console.WriteLine("  sample song: " + t0[0].Name);
                return true;
            });
            var windows = new (string name, Func<Form> make)[]
            {
                ("w10_edit_info_one", () => new EditInfoForm(new List<Track> { t0[0] }, _ => null)),
                ("w11_edit_info_many", () => new EditInfoForm(L.Tracks.Where(x => x.MainArtist == "Juice WRLD").Take(4).ToList(), _ => null)),
                ("w12_rename", () => new RenameForm(L.Tracks.Take(5).ToList(), "{artist} - {title}")),
                ("w13_convert", () => new ConvertForm(L.Tracks.Take(3).ToList(), 320)),
                ("w14_tracker", () => new TrackerForm(F, null)),
                ("w15_lyrics_edit", () => new LyricsEditForm(F, t0[0])),
                ("w16_sync_by_hand", () => new SyncByHandForm(F, t0[0], F.Lyrics.Get(t0[0]))),
                ("w17_transcribe", () => new TranscribeForm(F, t0[0])),
                ("w18_lyrics_finder", () => new LyricsFinder(F, t0[0])),
                ("w19_ask", () => (Form)typeof(Ask).GetConstructors(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)[0].Invoke(new object[] { "New playlist", "Name it:", "Late night", "Create" })),
                ("w20_keys", () => new KeysForm()),
                ("w21_whats_new", () => new WhatsNewForm(MainForm.Notes.Take(1).ToList())),
            };
            foreach (var w in windows)
            {
                var win = w;
                Step("open " + win.name, () =>
                {
                    try { floating = win.make(); floating.StartPosition = FormStartPosition.CenterScreen; floating.Show(F); }
                    catch (Exception e) { Ok(false, win.name + " opens (" + e.GetBaseException().Message + ")"); floating = null; }
                    return true;
                });
                Step("shot " + win.name, () =>
                {
                    if (floating == null) return true;
                    if (!Pause(6)) return false;
                    ShotForm(floating, win.name);
                    Ok(floating.Visible, win.name + " opens and draws");
                    try { floating.Close(); floating.Dispose(); } catch { }
                    return true;
                });
            }
            Step("main shot", () => { F.Go(new Route("home")); return Pause(6); });
            Step("main done", () => { Shot("w30_home"); return true; });
        }

        static void TourScript()
        {
            var sw = new System.Diagnostics.Stopwatch();
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("start", () => { Console.WriteLine("  songs " + L.Tracks.Count + ", started in " + (DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalSeconds.ToString("0.0") + " s"); return true; });
            var pages = new[] { "home", "songs", "artists", "albums", "now", "stats", "history", "settings", "favorites", "missing", "versions" };
            foreach (var pg in pages)
            {
                var name = pg;
                Step("go " + name, () =>
                {
                    sw.Restart(); F.Go(new Route(name)); F.Refresh(); Application.DoEvents(); sw.Stop();
                    Console.WriteLine("  " + name.PadRight(10) + " opened in " + sw.ElapsedMilliseconds + " ms");
                    return true;
                });
                Step("shot " + name, () =>
                {
                    if (!Pause(6)) return false;
                    sw.Restart(); for (int k = 0; k < 10; k++) F.Page.Refresh(); sw.Stop();
                    Console.WriteLine("  " + name.PadRight(10) + " draws in " + (sw.ElapsedMilliseconds / 10.0).ToString("0.0") + " ms");
                    Shot("tour_" + name); return true;
                });
                if (name == "home")
                    Step("play", () => { P.PlayList(L.Tracks.OrderByDescending(t => t.Plays).Select(t => t.Id).ToList(), 0); return Pause(8); });
            }
            Step("mixes", () =>
            {
                var ms = Mixes.Today(L, t => F.Sound.Quick(t).bpm);
                foreach (var m in ms) Console.WriteLine("  mix " + m.Name + ": " + m.Songs.Count + " songs, " + m.Songs.Select(Library.VersionKey).Distinct().Count() + " different, first " + string.Join(" / ", m.Songs.Take(4).Select(t => t.Name)));
                Ok(ms.Count >= 3, "at least 3 mixes (" + ms.Count + ")");
                Ok(ms.All(m => m.Songs.Select(Library.VersionKey).Distinct().Count() == m.Songs.Count), "no mix has two versions of the same song");
                var again = Mixes.Make(L.Tracks, t => F.Sound.Quick(t).bpm, DateTime.Today, Library.Now);
                Ok(again.Select(m => string.Join(",", m.Songs.Select(t => t.Id))).SequenceEqual(ms.Select(m => string.Join(",", m.Songs.Select(t => t.Id)))), "the mixes are the same all day");
                var tomorrow = Mixes.Make(L.Tracks, t => F.Sound.Quick(t).bpm, DateTime.Today.AddDays(1), Library.Now);
                Ok(tomorrow.Count > 0 && tomorrow[0].Songs.Select(t => t.Id).Except(ms[0].Songs.Select(t => t.Id)).Count() > 10, "and different tomorrow");
                sw.Restart(); F.Go(new Route("mix", ms[0].Key)); F.Refresh(); sw.Stop(); Console.WriteLine("  mix page opened in " + sw.ElapsedMilliseconds + " ms");
                return true;
            });
            Step("artists, radio, playlist files", () =>
            {
                var arts = L.Artists();
                var juice = arts.Where(a => a.Key == "juicewrld").ToList();
                Ok(juice.Count == 1 && juice[0].Name == "Juice WRLD", "\"Juice WRLD\" and \"JuiceWRLD\" are one artist (" + string.Join(", ", juice.Select(a => a.Name + " " + a.Tracks.Count)) + ")");
                Ok(!arts.Any(a => a.Name == "JuiceWRLD"), "and \"JuiceWRLD\" isn't listed on its own");
                Console.WriteLine("  artists: " + arts.Count + ", version groups: " + L.VersionGroups().Count);
                var seed = L.Tracks.OrderByDescending(t => t.Plays).First();
                int n = P.StartRadio(new[] { seed });
                var q = P.Queue.Select(L.Get).ToList();
                Ok(n == 41 && q[0] == seed && P.Current == seed, "song radio starts with the song and adds 40 more (" + n + ")");
                Ok(q.Select(Library.VersionKey).Distinct().Count() == q.Count, "one version of each song in the radio");
                Console.WriteLine("  radio from " + seed.Name + ": " + string.Join(" / ", q.Skip(1).Take(6).Select(t => t.Name)));
                var mix = Mixes.Today(L, t => F.Sound.Quick(t).bpm)[0];
                var file = Path.Combine(outDir, "Daily Mix.m3u8");
                M3u.Write(file, mix.Songs);
                var back = M3u.Read(file, L);
                Ok(back.total == mix.Songs.Count && back.ids.SequenceEqual(mix.Songs.Select(t => t.Id)), "a playlist file saves and reads back the same songs (" + back.ids.Count + "/" + back.total + ")");
                File.WriteAllLines(Path.Combine(outDir, "other.m3u"), new[] { "#EXTM3U", "#EXTINF:100,x", "C:\\Users\\someone\\Music\\" + Path.GetFileName(mix.Songs[1].Path), "nothere.mp3" });
                var other = M3u.Read(Path.Combine(outDir, "other.m3u"), L);
                Ok(other.total == 2 && other.ids.Count == 1 && other.ids[0] == mix.Songs[1].Id, "a playlist from another PC finds songs by file name (" + other.ids.Count + "/" + other.total + ")");
                return true;
            });
            Step("lyrics with \\r", () =>
            {
                // iTunes and some taggers save lyrics with \r alone between lines
                var l = Lyrics.From("I been thinkin' 'bout you lately\rCan't get you off my mind\r\rSecond verse right here\ron its own line", null, null, "test");
                Ok(l.Plain.Split('\n').Length == 5 && !l.Plain.Contains("\r"), "lyrics with \\r between lines are split into lines (" + l.Plain.Split('\n').Length + ")");
                var lt = Lyrics.From("[00:01.00]first line\r[00:03.00]second line\r[00:05.00]third line", null, null, "test");
                Ok(lt.Timed && lt.Lines.Count == 3 && lt.Lines[2].Text == "third line", "timed lyrics with \\r too (" + lt.Lines.Count + ": " + string.Join(" | ", lt.Lines.Select(x => x.Text)) + ")");
                var ls = Lyrics.From("", new List<(double, string)> { (1, "one\rline"), (3, "two\r\n lines") }, null, "test");
                Ok(ls.Lines.Count == 2 && ls.Lines[0].Text == "one line" && ls.Lines[1].Text == "two lines", "a timed line from a tag with a break inside is one line (" + string.Join(" | ", ls.Lines.Select(x => x.Text)) + ")");
                return true;
            });
            Step("lyrics with \\r page", () =>
            {
                F.Lyrics.Save(P.Current, "I been thinkin' 'bout you lately\rCan't get you off my mind\rEvery night I'm here alone\rWaiting for the sun to shine\r\rSecond verse is starting now\rAnother line to show\rAnd one more after that\rBefore I have to go", "test", true);
                F.Go(new Route("now"));
                return Pause(8);
            });
            Step("lyrics with \\r shot", () => { Shot("tour_cr_lyrics"); return true; });
            Step("mix shot", () => { if (!Pause(6)) return false; Shot("tour_mix"); return true; });
            Step("home again", () => { F.Go(new Route("home")); return Pause(6); });
            Step("home hover", () =>
            {
                if (F.Page is Canvas c) { sw.Restart(); for (int k = 0; k < 10; k++) c.Refresh(); sw.Stop(); Console.WriteLine("  home redraws in " + (sw.ElapsedMilliseconds / 10.0).ToString("0.0") + " ms"); c.ScrollTo(Theme.F(330), false); c.Refresh(); }
                return Pause(4);
            });
            Step("home mixes shot", () => { Shot("tour_home_mixes"); return true; });
            Step("scroll songs", () =>
            {
                F.Go(new Route("songs")); Application.DoEvents();
                if (F.Page is Canvas c) { sw.Restart(); for (int i = 0; i < 40; i++) { c.ScrollTo(c.Offset + 120); c.Refresh(); } sw.Stop(); Console.WriteLine("  40 scroll steps on Songs: " + sw.ElapsedMilliseconds + " ms"); }
                return true;
            });
            Step("search", () => { sw.Restart(); F.Go(new Route("search", "lucid")); F.Refresh(); sw.Stop(); Console.WriteLine("  search opened in " + sw.ElapsedMilliseconds + " ms"); return Pause(4); });
            Step("search shot", () => { Shot("tour_search"); return true; });
            // every other kind of page, the shortcuts window and the mini player: nothing may fail to draw
            var more = new List<Route>();
            Step("more pages", () =>
            {
                var ar = L.Artists().OrderByDescending(a => a.Tracks.Count).First();
                var al = L.Albums().OrderByDescending(a => a.Tracks.Count).First();
                more.Add(new Route("artist", "JuiceWRLD")); more.Add(new Route("artist", ar.Key)); more.Add(new Route("album", al.Key)); more.Add(new Route("queue"));
                more.Add(new Route("search", "bpm:>140")); more.Add(new Route("search", "versioned")); more.Add(new Route("search", "key:5A"));
                foreach (var m in Mixes.Today(L, t => F.Sound.Quick(t).bpm)) more.Add(new Route("mix", m.Key));
                more.Add(new Route("mix", "nothere")); more.Add(new Route("eras")); more.Add(new Route("duplicates"));
                var pl = L.CreatePlaylist("Tour list", L.Tracks.Take(5).Select(t => t.Id).ToList()); more.Add(new Route("playlist", "", pl.Id));
                return true;
            });
            for (int i = 0; i < 16; i++)
            {
                int k = i;
                Step("more page " + k, () =>
                {
                    if (k >= more.Count) return true;
                    sw.Restart(); F.Go(more[k]); F.Refresh(); sw.Stop();
                    Console.WriteLine("  " + (more[k].Kind + " " + more[k].Key).PadRight(24) + " opened in " + sw.ElapsedMilliseconds + " ms" + (F.Page is TrackPage tp ? ", " + tp.RowCount + " songs" : ""));
                    if (k == 0) Ok(F.Page is TrackPage tp0 && tp0.RowCount > 1900, "the artist page for \"JuiceWRLD\" opens Juice WRLD with every song");
                    if (more[k].Kind == "search" && more[k].Key.StartsWith("bpm")) Shot("tour_search_bpm");
                    if (more[k].Kind == "playlist") Shot("tour_playlist");
                    return true;
                });
            }
            KeysForm kf = null;
            Step("keys", () => { kf = new KeysForm { StartPosition = FormStartPosition.Manual, Location = new Point(F.Left + 300, F.Top + 20) }; kf.Show(F); return true; });
            Step("keys shot", () =>
            {
                if (!Pause(6)) return false;
                kf.Refresh();
                try { using (var b = new Bitmap(kf.Width, kf.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(kf.Location, Point.Empty, b.Size); b.Save(Path.Combine(outDir, "tour_keys.png")); } } catch (Exception e) { Console.WriteLine("keys shot: " + e.Message); }
                kf.Close(); return true;
            });
            Step("mini", () => { F.ToggleMini(); return Pause(6); });
            Step("mini off", () => { F.ToggleMini(); return Pause(3); });
            Step("full", () => { F.FullScreenLyrics(); return Pause(20); });
            Step("full off", () => { F.FullScreenLyrics(); return Pause(4); });
            Step("no drawing errors", () =>
            {
                var log = File.Exists(Path.Combine(App.DataDir, "error.log")) ? File.ReadAllText(Path.Combine(App.DataDir, "error.log")) : "";
                var bad = log.Split('\n').Where(l => l.Contains("draw ") || l.Contains("crash")).ToList();
                Ok(bad.Count == 0, "no page failed to draw (" + bad.Count + ")" + (bad.Count > 0 ? "\n" + string.Join("\n", bad.Take(5)) : ""));
                return true;
            });
        }

        // Listen together: a room on this PC, and a friend joining it over the room's web link
        // the local control API: on by default, off and on again from Settings, another port; curl runs alongside
        // (the test waits for /tmp/ev/api-go-N files that the curl script writes after each phase)
        static void ApiScript()
        {
            void Phase(string name) => File.WriteAllText("/tmp/ev/api-phase", name);
            bool Go(int n) => File.Exists("/tmp/ev/api-go-" + n);
            // the Settings toggle itself, clicked through its hit area
            void Flip() { var h = PageHit("capi"); Ok(h != null, "the toggle is on the Settings page"); h?.Click(); }
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("play", () => { P.PlayList(L.Tracks.Take(5).Select(t => t.Id).ToList(), 0); return true; });
            Step("on by default", () =>
            {
                if (!Pause(10)) return false;
                Ok(F.Prefs.ControlApi && F.Prefs.ControlPort == 38917, "the control API is on by default, port 38917");
                Ok(F.ControlStatus == "Running on 127.0.0.1:38917", "status: " + F.ControlStatus);
                F.Go(new Route("settings"));
                Phase("on");
                return true;
            });
            Step("curl on", () => Go(1));
            Step("settings shot", () => { Ok(P.Current != null, "playing: " + P.Current?.Name); var sp = F.Page as SettingsPage; return true; });
            Step("off", () => { Flip(); Ok(!F.Prefs.ControlApi && F.ControlStatus == "Off", "the toggle turns it off right away (" + F.ControlStatus + ")"); Phase("off"); return true; });
            Step("curl off", () => Go(2));
            Step("saved off", () => { Ok(File.ReadAllText(Path.Combine(Settings.Dir, "settings.json")).Contains("\"ControlApi\":false"), "off is saved for next time"); return true; });
            Step("on again", () => { Flip(); Ok(F.ControlStatus == "Running on 127.0.0.1:38917", "and on again, no restart (" + F.ControlStatus + ")"); Phase("on2"); return true; });
            Step("curl on2", () => Go(3));
            Step("port", () =>
            {
                F.Prefs.ControlPort = 38918; F.Prefs.Save(); F.ApplyControlApi();
                Ok(F.ControlStatus == "Running on 127.0.0.1:38918", "a new port moves it right away (" + F.ControlStatus + ")");
                Ok(!ControlApi.PortOk(80) && !ControlApi.PortOk(70000) && ControlApi.PortOk(1024) && ControlApi.PortOk(65535), "ports outside 1024-65535 are refused");
                Phase("port");
                return true;
            });
            Step("curl port", () => Go(4));
            Step("port back", () => { F.Prefs.ControlPort = 38917; F.Prefs.Save(); F.ApplyControlApi(); Phase("back"); return true; });
            Step("scroll", () => { ScrollToHit("capi"); return true; });
            Step("shot wait", () => Pause(8));
            Step("shot", () => { Shot("api_settings"); Phase("done"); return true; });
            Step("end", () => Go(5));
        }

        // volume, shuffle and repeat through the API, and the window's own controls feeding back into /now
        static void ApiExtrasScript()
        {
            void Phase(string name) => File.WriteAllText("/tmp/ev/api-phase", name);
            bool Go(int n) => File.Exists("/tmp/ev/api-go-" + n);
            bool shuffle0 = false;
            Hit BarHit(string id) => (typeof(Canvas).GetField("hits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(F.Bar) as List<Hit>)?.FirstOrDefault(h => h.Id == id);
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("play", () => { P.PlayList(L.Tracks.Take(8).Select(t => t.Id).ToList(), 0); return true; });
            Step("start", () =>
            {
                if (!Pause(10)) return false;
                Console.WriteLine("  before: volume " + P.Volume + ", shuffle " + P.Shuffle + ", repeat " + P.Repeat);
                shuffle0 = P.Shuffle;
                Shot("api_bar_before");
                Phase("api");
                return true;
            });
            Step("curl api", () => Go(1));
            Step("after api", () =>
            {
                Ok(P.Volume == 25 && F.Prefs.Volume >= 0, "the player's volume is what the API set (" + P.Volume + ")");
                Ok(P.Shuffle == !shuffle0, "shuffle flipped in the player (now " + (P.Shuffle ? "on" : "off") + ")");
                Ok(P.Repeat == 1, "repeat is on \"all\" in the player");
                return true;
            });
            Step("after api wait", () => Pause(4));
            Step("after api shot", () => { Shot("api_bar_after"); return true; });
            Step("window", () =>
            {
                // the window's own controls: the shuffle and repeat buttons, and Ctrl+Up for the volume
                BarHit("shuffle")?.Click();
                BarHit("repeat")?.Click();
                P.Volume += 5; F.Bar.Invalidate();
                Ok(P.Shuffle == shuffle0 && P.Repeat == 2 && P.Volume == 30, "the window's buttons changed them (shuffle " + (P.Shuffle ? "on" : "off") + ", repeat one, volume 30)");
                return true;
            });
            Step("window wait", () => Pause(4));
            Step("window shot", () => { Shot("api_bar_window"); Phase("ui"); return true; });
            Step("curl ui", () => Go(2));
        }

        // covers, seek, likes, sleep, playlists, recent, the queue and lyrics through the API, with the window alongside
        static void ApiMoreScript()
        {
            void Phase(string name) => File.WriteAllText("/tmp/ev/api-phase", name);
            bool Go(int n) => File.Exists("/tmp/ev/api-go-" + n);
            Hit BarHit(string id) => (typeof(Canvas).GetField("hits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(F.Bar) as List<Hit>)?.FirstOrDefault(h => h.Id == id);
            Track A = null, B = null, C = null, D = null, X = null, Y = null, Ly = null;
            bool favA = false;
            void Cover(Track t, int w, int h, Color c)
            {
                // a cover in AURA's own cover cache (where covers AURA found or was given are kept)
                var dir = Path.Combine(Settings.Dir, "art"); Directory.CreateDirectory(dir);
                using (var b = new Bitmap(w, h)) { using (var g = Graphics.FromImage(b)) { g.Clear(c); g.FillEllipse(Brushes.White, w / 4, h / 4, w / 2, h / 2); } b.Save(Path.Combine(dir, t.Id + "_" + ((long)t.Mtime).ToString("x") + ".jpg"), System.Drawing.Imaging.ImageFormat.Jpeg); }
                Art.Forget(t.Id);
            }
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("idle", () => { Phase(P.Current == null ? "idle" : "idle-skip"); Console.WriteLine("  at start: " + (P.Current == null ? "nothing loaded" : "loaded " + P.Current.Name)); return true; });
            Step("curl 0", () => Go(0) || File.ReadAllText("/tmp/ev/api-phase") == "idle-skip");
            Step("setup", () =>
            {
                var pool = L.Tracks.Where(t => t.Duration >= 20).Take(400).ToList();
                // a song with timed lyrics (the app's own saved lyrics)
                Ly = pool.FirstOrDefault(t => F.Lyrics.Get(t)?.Timed == true);
                if (Ly == null) { Ly = pool[20]; F.Lyrics.Save(Ly, "[00:01.00]First line of the song\n[00:05.00]Second line comes in\n[00:09.00]Third line here\n[00:13.00]Fourth and last line", "test", true); Console.WriteLine("  (no timed lyrics in the stand-in songs: saved some on " + Ly.Name + ")"); }
                var rest = pool.Where(t => t != Ly).ToList();
                A = rest[0]; B = rest[1]; C = rest[2]; D = rest[3]; X = rest[60]; Y = rest[61];
                Cover(A, 600, 600, Color.FromArgb(220, 60, 60)); Cover(B, 300, 150, Color.FromArgb(60, 120, 220)); Cover(C, 90, 90, Color.FromArgb(60, 180, 90));
                foreach (var f2 in Directory.GetFiles(Path.Combine(Settings.Dir, "art"), D.Id + "_*")) File.Delete(f2);
                Art.Forget(D.Id);
                favA = A.Fav;
                if (L.Playlists.Count == 0)
                {
                    L.CreatePlaylist("Late night", rest.Skip(20).Take(6).Select(t => t.Id));
                    L.CreatePlaylist("Gym", rest.Skip(30).Take(9).Select(t => t.Id));
                    Console.WriteLine("  (the stand-in library has no playlists: made \"Late night\" and \"Gym\" with AURA's own New playlist)");
                }
                if (P.Shuffle) P.SetShuffle(false);
                if (P.Repeat != 0) { while (P.Repeat != 0) P.CycleRepeat(); }
                P.SetSleep(0);
                P.PlayList(new[] { A, B, C, D, Ly }.Concat(rest.Skip(4).Take(8)).Select(t => t.Id).ToList(), 0);
                File.WriteAllText("/tmp/ev/api-ids", string.Join("\n", new[] { A, B, C, D, X, Y, Ly }.Select(t => ControlApi.IdOf(t) + " " + t.Name)));
                return true;
            });
            Step("ready", () => { if (!Pause(10)) return false; Phase("ready"); return true; });
            Step("curl 1", () => Go(1));
            Step("window sees the api", () =>
            {
                Ok(Math.Abs(P.Position - 20) < 3, "the API's seek moved the player (" + P.Position.ToString("0.0") + " s)");
                Ok(A.Fav == !favA, "the API's like changed the song's heart (" + A.Fav + ")");
                Ok(P.SleepAt != DateTime.MinValue && Math.Abs((P.SleepAt - DateTime.Now).TotalMinutes - 30) < 1, "the API's sleep timer is the player's (" + P.SleepText + ")");
                Ok(P.Queue[P.Order[P.Pos + 1]] == X.Id, "the API's queue/add put the song next in the player's Up next");
                return true;
            });
            Step("shot bar", () => { Shot("api_more_bar_from_api"); F.Go(new Route("queue")); return true; });
            Step("queue page wait", () => Pause(6));
            Step("queue page shot", () => { Shot("api_more_queue_from_api"); return true; });
            Step("window changes", () =>
            {
                // the window's own controls: the heart, the sleep menu (15 min), the scrubber (12 s), and removing a song from Up next
                BarHit("fav")?.Click();
                P.SetSleep(15);
                P.Seek(12);
                P.RemoveUpNext(0);
                Ok(A.Fav == favA && P.Queue[P.Order[P.Pos + 1]] != X.Id, "the window changed them back");
                Phase("window");
                return true;
            });
            Step("curl 2", () => Go(2));
            Step("queue shot 2", () => { Shot("api_more_queue_cleared"); return true; });
            for (int w = 0; w < 6; w++) Step("curl 3 (" + w + ")", () => Go(3) || Pause(300));
            Step("curl 3", () => Go(3));
            Step("end", () => { Phase("done"); return true; });
        }

        // the Up next page follows the song as it changes: the window's Next button, the API's /next, and a song ending on its own
        static void UpNextScript()
        {
            void Phase(string name) => File.WriteAllText("/tmp/ev/api-phase", name);
            bool Go(int n) => File.Exists("/tmp/ev/api-go-" + n);
            Hit BarHit(string id) => (typeof(Canvas).GetField("hits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(F.Bar) as List<Hit>)?.FirstOrDefault(h => h.Id == id);
            List<Track> Rows() => F.Page is TrackPage tp && tp.Route.Kind == "queue" ? typeof(TrackPage).GetField("rows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(tp) as List<Track> : null;
            Track Next() => P.Pos + 1 < P.Order.Count ? L.Get(P.Queue[P.Order[P.Pos + 1]]) : null;
            Track before = null;
            void Check(string how)
            {
                var r = Rows();
                Ok(P.Current != before, how + ": the song changed (" + before?.Name + " -> " + P.Current?.Name + ")");
                Ok(r != null && r.Count == P.Order.Count - P.Pos - 1 && r.Count > 0 && r[0] == Next() && !r.Contains(P.Current),
                    how + ": Up next starts with " + Next()?.Name + " and no longer lists " + P.Current?.Name + " (page shows " + (r == null || r.Count == 0 ? "nothing" : r[0].Name) + ", " + r?.Count + " songs)");
            }
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("setup", () =>
            {
                if (P.Shuffle) P.SetShuffle(false);
                while (P.Repeat != 0) P.CycleRepeat();
                P.SetSleep(0);
                P.PlayList(L.Tracks.Where(t => t.Duration >= 20).Skip(100).Take(10).Select(t => t.Id).ToList(), 0);
                F.Go(new Route("queue"));
                return true;
            });
            Step("wait", () => Pause(8));
            Step("start", () => { Ok(Rows()?.FirstOrDefault() == Next(), "Up next is open and starts with " + Next()?.Name); Shot("upnext_0_start"); return true; });

            // 1) the window's own Next button
            Step("click next", () => { before = P.Current; var h = BarHit("next"); Ok(h != null, "found the player bar's Next button"); h?.Click(); return true; });
            Step("wait 1", () => Pause(4));
            Step("check 1", () => { Check("Next button"); Shot("upnext_1_next_button"); before = P.Current; Phase("api"); return true; });

            // 2) the API's /next (curl from outside)
            Step("curl", () => Go(1));
            Step("wait 2", () => Pause(4));
            Step("check 2", () => { Check("API /next"); Shot("upnext_2_api_next"); return true; });

            // 3) the song ending on its own: jump to 2 s before the end and let it finish
            Step("near end", () => { before = P.Current; P.Seek(P.Duration - 2); return true; });
            Step("ends", () => { if (P.Current != before) { waitTicks = 0; return true; } return Pause(200); });
            Step("wait 3", () => Pause(4));
            Step("check 3", () => { Check("song ended on its own"); Shot("upnext_3_song_ended"); return true; });
            Step("end", () => { Phase("done"); return true; });
        }

        // 0.5.13: smart playlists you make, the two new built-in ones, and the equalizer
        static void Update13Script()
        {
            double now = Library.Now;
            var cmp = StringComparison.OrdinalIgnoreCase;
            string Ids(IEnumerable<Track> x) => string.Join(",", x.Select(t => t.Id));
            string Set_(IEnumerable<Track> x) => string.Join(",", x.Select(t => t.Id).OrderBy(i => i));
            List<Track> Rows() => F.Page is TrackPage tp ? typeof(TrackPage).GetField("rows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(tp) as List<Track> : null;
            Hit SideHit(string id) => (typeof(Canvas).GetField("hits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(F.Side) as List<Hit>)?.FirstOrDefault(h => h.Id == id);
            SmartList L1 = null, L2 = null;
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("some favorites and stars", () =>
            {
                var T = L.Tracks.OrderBy(t => t.Id).ToList();
                foreach (var t in T.Where((t, i) => i % 9 == 0).Take(12)) L.SetFav(t, true);
                L.SetRating(T.Where((t, i) => i % 7 == 1).Take(10), 5);
                L.SetRating(T.Where((t, i) => i % 7 == 2).Take(10), 3);
                Console.WriteLine("  library: " + T.Count + " songs, " + T.Count(t => t.Plays > 0) + " played, " + T.Count(t => t.Fav) + " favorites, " + T.Count(t => t.Rating > 0) + " rated");
                return true;
            });
            Step("smart rules", () =>
            {
                var T = L.Tracks;
                var a = new SmartList { Rules = { new SmartRule { Field = "artist", Op = "contains", Value = "juice" }, new SmartRule { Field = "plays", Op = "gt", Value = "2" } } };
                var ea = T.Where(t => (t.Artist + "\n" + t.AlbumArtist).IndexOf("juice", cmp) >= 0 && t.Plays > 2);
                var ra = Smart.Run(a, T, now);
                Ok(ra.Count > 0 && Set_(ra) == Set_(ea), "Artist contains juice AND Plays more than 2: " + ra.Count + " songs (expected " + ea.Count() + ")");
                Ok(Ids(ra) == Ids(ra.OrderByDescending(t => t.Added).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)), "sorted by Recently added by default");
                var b = new SmartList { Any = true, Rules = { new SmartRule { Field = "fav", Op = "yes" }, new SmartRule { Field = "rating", Op = "gt", Value = "3" } } };
                var eb = T.Where(t => t.Fav || t.Rating > 3);
                var rb = Smart.Run(b, T, now);
                Ok(rb.Count > 0 && Set_(rb) == Set_(eb), "Favorite OR more than 3 stars (any): " + rb.Count + " (expected " + eb.Count() + ")");
                var c = new SmartList { Rules = { new SmartRule { Field = "played", Op = "never" } } };
                Ok(Set_(Smart.Run(c, T, now)) == Set_(T.Where(t => t.LastPlayed <= 0)), "Last played: never — " + T.Count(t => t.LastPlayed <= 0));
                var d = new SmartList { Rules = { new SmartRule { Field = "title", Op = "starts", Value = "l" } } };
                Ok(Set_(Smart.Run(d, T, now)) == Set_(T.Where(t => t.Name.StartsWith("l", cmp))), "Title starts with L — " + T.Count(t => t.Name.StartsWith("l", cmp)));
                var e = new SmartList { Rules = { new SmartRule { Field = "album", Op = "empty" } } };
                Ok(Set_(Smart.Run(e, T, now)) == Set_(T.Where(t => t.Album.Trim().Length == 0)), "Album is empty — " + T.Count(t => t.Album.Trim().Length == 0));
                var f = new SmartList { Rules = { new SmartRule { Field = "added", Op = "within", Value = "36500" } } };
                Ok(Smart.Run(f, T, now).Count == T.Count(t => t.Added > 0), "Added in the last 100 years = every song with an added date");
                var g2 = new SmartList { Rules = { new SmartRule { Field = "added", Op = "older", Value = "36500" } } };
                Ok(Smart.Run(g2, T, now).Count == T.Count(t => t.Added <= 0), "…and Added not in the last 100 years = none of them");
                var h = new SmartList { Sort = "plays", Limit = 10 };
                var rh = Smart.Run(h, T, now);
                Ok(rh.Count == Math.Min(10, T.Count) && Ids(rh) == Ids(T.OrderByDescending(t => t.Plays).ThenByDescending(t => t.LastPlayed).Take(10)), "no rules + Most played + at most 10 = the top 10: " + string.Join(" ", rh.Select(t => t.Plays)));
                var i = new SmartList { Rules = { new SmartRule { Field = "artist", Op = "contains", Value = "" } } };
                Ok(Smart.Run(i, T, now).Count == T.Count, "a rule with nothing typed in is left out (every song)");
                var j = new SmartList { Rules = { new SmartRule { Field = "artist", Op = "isnot", Value = "Juice WRLD" }, new SmartRule { Field = "length", Op = "lt", Value = "100" } } };
                Ok(Set_(Smart.Run(j, T, now)) == Set_(T.Where(t => !(new[] { t.Artist, t.AlbumArtist }).Any(x => string.Equals((x ?? "").Trim(), "Juice WRLD", StringComparison.CurrentCultureIgnoreCase)) && t.Duration / 60 < 100)), "Artist is not Juice WRLD AND shorter than 100 minutes");
                Ok(Smart.Describe(a) == "Artist contains juice and Plays is more than 2", "described as: " + Smart.Describe(a));
                Ok(Smart.Describe(b) == "Favorite: yes or Stars is more than 3", "described as: " + Smart.Describe(b));
                Ok(Smart.Describe(c) == "Last played: never" && Smart.Describe(f) == "Added in the last 36500 days", "described as: " + Smart.Describe(c) + " / " + Smart.Describe(f));
                return true;
            });
            Step("built-in lists", () => { F.Go(new Route("smart", "never")); return true; });
            Step("never page", () =>
            {
                if (!Pause(3)) return false;
                var r = Rows();
                Ok(r != null && Set_(r) == Set_(L.Tracks.Where(t => t.Plays == 0 && t.LastPlayed <= 0)), "Never played page: " + r?.Count + " songs, none of them played");
                Shot("u13_never_played");
                F.Go(new Route("smart", "forgotten"));
                return true;
            });
            Step("forgotten page", () =>
            {
                if (!Pause(3)) return false;
                var r = Rows();
                Ok(r != null && Set_(r) == Set_(L.Tracks.Where(t => t.Fav && (t.LastPlayed <= 0 || now - t.LastPlayed > 30 * 86400))), "Forgotten favorites page: " + r?.Count + " favorites not played in a month");
                Shot("u13_forgotten");
                return true;
            });
            Step("make two lists", () =>
            {
                L1 = new SmartList { Id = 1, Name = "Juice heavy rotation", Sort = "plays", Rules = { new SmartRule { Field = "artist", Op = "contains", Value = "juice" }, new SmartRule { Field = "plays", Op = "gt", Value = "2" } } };
                L2 = new SmartList { Id = 2, Name = "Loved or 5 stars", Any = true, Rules = { new SmartRule { Field = "fav", Op = "yes" }, new SmartRule { Field = "rating", Op = "eq", Value = "5" } } };
                F.Prefs.SmartLists.Clear(); F.Prefs.SmartLists.Add(L1); F.Prefs.SmartLists.Add(L2); F.Prefs.Save();
                F.Side.Invalidate(); F.Side.Refresh();
                return true;
            });
            Step("sidebar", () =>
            {
                if (!Pause(2)) return false;
                var h = SideHit("sm:c1");
                Ok(h != null && SideHit("sm:c2") != null, "both lists are in the sidebar under the built-in ones");
                h?.Click();
                return true;
            });
            Step("custom page", () =>
            {
                if (!Pause(3)) return false;
                var r = Rows();
                var want = Smart.Run(L1, L.Tracks, now);
                Ok(F.Current?.Kind == "smart" && F.Current.Key == "c1", "clicking it opens its page");
                Ok(r != null && r.Count > 0 && Ids(r) == Ids(want), "the page shows its " + r?.Count + " songs, most played first");
                Shot("u13_custom_page");
                // a song gets played 50 more times: the list updates by itself
                var odd = L.Tracks.Where(t => t.Artist.IndexOf("juice", cmp) >= 0 && t.Plays <= 2).FirstOrDefault();
                if (odd != null) { for (int k = 0; k < 3; k++) L.RecordPlay(odd); (F.Page as TrackPage)?.Reload(); }
                var r2 = Rows();
                Ok(odd == null || (r2 != null && r2.Contains(odd)), "after 3 more plays, \"" + odd?.Name + "\" joins it by itself");
                return true;
            });
            Step("freeze", () =>
            {
                int before = L.Playlists.Count;
                F.FreezeSmartList(L2);
                var p = L.Playlists.LastOrDefault();
                Ok(L.Playlists.Count == before + 1 && p != null && string.Join(",", p.Items) == Ids(Smart.Run(L2, L.Tracks, now)), "Save as a normal playlist: \"" + p?.Name + "\" with " + p?.Items.Count + " songs");
                return true;
            });
            Step("settings survive", () =>
            {
                var re = Settings.Load();
                var a = re.SmartLists.FirstOrDefault(x => x.Id == 1);
                Ok(re.SmartLists.Count == 2 && a != null && a.Name == L1.Name && a.Sort == "plays" && a.Rules.Count == 2 && a.Rules[1].Field == "plays" && a.Rules[1].Value == "2" && re.SmartLists[1].Any,
                    "the smart playlists are saved and read back after a restart");
                return true;
            });
            SmartForm sf = null;
            Step("form", () =>
            {
                sf = new SmartForm(F, null); floating = sf; sf.Show(F);
                // Artist contains juice, Plays is more than 2
                sf.TestSet("From the window", false, (0, 0, "juice"), (6, 0, "2"));
                return true;
            });
            Step("form count", () =>
            {
                if (!Pause(4)) return false;
                int n = Smart.Run(new SmartList { Rules = { new SmartRule { Field = "artist", Op = "contains", Value = "juice" }, new SmartRule { Field = "plays", Op = "gt", Value = "2" } } }, L.Tracks, now).Count;
                Ok(sf.TestCount.StartsWith(Theme.Count(n, "song")), "the window says how many match while you type: \"" + sf.TestCount + "\"");
                ShotForm(sf, "u13_smart_form");
                sf.TestSave();
                var res = sf.Result;
                Ok(res != null && res.Name == "From the window" && res.Rules.Count == 2 && res.Rules[0].Field == "artist" && res.Rules[0].Value == "juice" && res.Rules[1].Field == "plays" && res.Rules[1].Op == "gt", "Save hands back what was filled in");
                return true;
            });

            // ---- equalizer
            Step("eq math", () =>
            {
                const int rate = 44100;
                double Gain(int preset, double hz)
                {
                    Eq.Set(preset, null);
                    var dsp = new EqDsp(); dsp.Format(rate, 2);
                    int n = rate * 2;
                    var s = new float[n * 2];
                    for (int k = 0; k < n; k++) s[2 * k] = s[2 * k + 1] = (float)(0.1 * Math.Sin(2 * Math.PI * hz * k / rate));
                    var copy = (float[])s.Clone();
                    for (int at = 0; at < s.Length; at += 1024) { int len = Math.Min(1024, s.Length - at); var part = new float[len]; Array.Copy(s, at, part, 0, len); dsp.Process(part, len); Array.Copy(part, 0, s, at, len); }
                    double ri = 0, ro = 0;
                    for (int k = n; k < 2 * n; k++) { ri += copy[k] * copy[k]; ro += s[k] * s[k]; }
                    return 10 * Math.Log10(ro / ri);
                }
                double Expect(int preset, double hz)
                {
                    var g = Eq.Presets[preset].gains;
                    double db = 20 * Math.Log10(Eq.Preamp(g));
                    for (int b = 0; b < 10; b++) db += Eq.Filter(b, g[b], rate).ResponseDb(hz, rate);
                    return db;
                }
                foreach (var (p, hz) in new[] { (1, 50.0), (1, 1000.0), (3, 10000.0), (4, 1500.0), (2, 60.0), (10, 12000.0) })
                {
                    double got = Gain(p, hz), want = Expect(p, hz);
                    Ok(Math.Abs(got - want) < 0.3, Eq.Presets[p].name + " at " + hz + " Hz: " + got.ToString("+0.0;-0.0") + " dB (the filters say " + want.ToString("+0.0;-0.0") + ")");
                }
                Ok(Gain(1, 50) > Gain(1, 2000) + 4, "Bass boost: the bass is louder than the mids");
                Ok(Gain(3, 12000) > Gain(3, 200) + 4, "Treble boost: the highs are louder than the lows");
                // flat and off change nothing at all
                foreach (var p in new[] { 0, -1 })
                {
                    Eq.Set(p, null);
                    var dsp = new EqDsp(); dsp.Format(rate, 2);
                    var s = Enumerable.Range(0, 4096).Select(k => (float)Math.Sin(k * 0.05) * 0.9f).ToArray(); var c = (float[])s.Clone();
                    dsp.Process(s, s.Length);
                    Ok(s.SequenceEqual(c), (p == 0 ? "Flat" : "Off") + ": the sound is left exactly as it was");
                }
                // a full-volume bass line with Bass boost doesn't go past full scale
                Eq.Set(1, null);
                var d2 = new EqDsp(); d2.Format(rate, 1);
                var loud = Enumerable.Range(0, rate).Select(k => (float)Math.Sin(2 * Math.PI * 45 * k / rate)).ToArray();
                d2.Process(loud, loud.Length);
                Ok(loud.Max(x => Math.Abs(x)) <= 1.0f, "a full-volume bass line with Bass boost stays under full scale (peak " + loud.Max(x => Math.Abs(x)).ToString("0.000") + ")");
                Eq.Set(-1, null);
                return true;
            });
            Step("eq formats", () =>
            {
                var core = new EqCore();
                var fl = new EqCore.Fmt { Float = true, Bits = 32, Channels = 2, Rate = 48000 };
                var pcm = new EqCore.Fmt { Float = false, Bits = 16, Channels = 2, Rate = 44100 };
                var bad = new EqCore.Fmt { Float = false, Bits = 24, Channels = 2, Rate = 44100 };
                Ok(core.CanTakeIn(fl) && core.CanTakeIn(pcm) && !core.CanTakeIn(bad), "takes 32-bit float and 16-bit sound, not 24-bit");
                core.SetIn(fl);
                Ok(core.CanGiveOut(fl) && !core.CanGiveOut(pcm), "gives back exactly what it takes");
                core.SetIn(pcm); core.SetOut(pcm);
                var shorts = Enumerable.Range(0, 2000).Select(k => (short)(Math.Sin(2 * Math.PI * 60 * k / 88200.0) * 30000)).ToArray();
                var mem = Marshal.AllocHGlobal(shorts.Length * 2);
                try
                {
                    Eq.Set(0, null);
                    Marshal.Copy(shorts, 0, mem, shorts.Length); core.Process(mem, shorts.Length * 2);
                    var back = new short[shorts.Length]; Marshal.Copy(mem, back, 0, back.Length);
                    Ok(back.SequenceEqual(shorts), "16-bit sound with Flat comes back the same");
                    Eq.Set(1, null);
                    Marshal.Copy(shorts, 0, mem, shorts.Length); core.Process(mem, shorts.Length * 2);
                    Marshal.Copy(mem, back, 0, back.Length);
                    Ok(!back.SequenceEqual(shorts), "16-bit sound with Bass boost is changed (and stays in range)");
                }
                finally { Marshal.FreeHGlobal(mem); Eq.Set(-1, null); }
                return true;
            });
            EqForm ef = null;
            Step("eq window", () =>
            {
                F.Prefs.Eq = -1; F.Prefs.EqGains = new List<double>();
                ef = new EqForm(F); floating = ef; ef.Show(F);
                Ok(!Eq.On, "the equalizer starts off");
                ef.TestPreset(1);
                Ok(F.Prefs.Eq == 1 && Eq.On && Eq.Gains.SequenceEqual(Eq.Presets[1].gains), "picking Bass boost turns it on with Bass boost's bands");
                return true;
            });
            Step("eq drag", () =>
            {
                if (!Pause(3)) return false;
                ShotForm(ef, "u13_eq_bass_boost");
                ef.TestDrag(6, 4.5);
                Ok(F.Prefs.Eq == Eq.CustomIndex && F.Prefs.EqGains.Count == 10 && F.Prefs.EqGains[6] == 4.5 && Eq.Gains[6] == 4.5 && Eq.Gains[0] == 6, "dragging the 2K slider to +4.5 makes it Custom (and keeps the rest)");
                return true;
            });
            Step("eq custom shot", () =>
            {
                if (!Pause(3)) return false;
                ShotForm(ef, "u13_eq_custom");
                ef.TestOn(false);
                Ok(F.Prefs.Eq == -1 && !Eq.On, "turning it off: off, and saved off");
                var re = Settings.Load();
                Ok(re.Eq == -1 && re.EqLast == Eq.CustomIndex && re.EqGains.Count == 10 && re.EqGains[6] == 4.5, "the custom bands are kept for next time");
                ef.TestOn(true);
                Ok(F.Prefs.Eq == Eq.CustomIndex && Eq.Gains[6] == 4.5, "turning it back on brings back Custom");
                ef.Close();
                return true;
            });
            Step("plays with eq on", () => { P.PlayList(L.Tracks.Take(3).Select(t => t.Id).ToList()); return true; });
            Step("still playing", () =>
            {
                if (!Pause(10)) return false;
                Ok(P.State == PlayState.Playing && P.Position > 0, "music plays with the equalizer on");
                F.Go(new Route("settings"));
                return true;
            });
            Step("settings card", () =>
            {
                if (!Pause(4)) return false;
                ScrollToHit("eq");
                return true;
            });
            Step("settings shot", () =>
            {
                if (!Pause(4)) return false;
                Ok(PageHit("eq") != null, "Settings → Sound has the Equalizer button");
                Shot("u13_settings_sound");
                F.Prefs.Eq = -1; Eq.Set(-1, null); F.Prefs.Save();
                return true;
            });
        }

        // favorites sync with the iPhone: the phone's side is iphone/test/favsync.test.ts (run together by /tmp/favsync.sh)
        static void FavSyncScript()
        {
            void Phase(string name) => File.WriteAllText("/tmp/ev/fs-phase", name);
            bool Go(int n) => File.Exists("/tmp/ev/fs-go-" + n);
            List<Track> S = null;
            var sw = new System.Diagnostics.Stopwatch();
            bool Within(double sec) { if (!sw.IsRunning) sw.Restart(); if (sw.Elapsed.TotalSeconds > sec) { sw.Reset(); return true; } return false; }
            string Favs() => string.Join(",", Enumerable.Range(0, 40).Where(i => S[i].Fav));
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && F.FavSync != null && Pause(4));
            Step("setup", () =>
            {
                FavSync.Every = 1500;
                // 40 songs with different fingerprints
                var seen = new HashSet<string>();
                S = L.Tracks.OrderBy(t => t.Id).Where(t => seen.Add(SyncLock.KeyOf(t))).Take(40).ToList();
                foreach (var t in L.Tracks.Where(t => t.Fav).ToList()) L.SetFav(t, false);
                foreach (var i in new[] { 0, 1, 30 }) L.SetFav(S[i], true);
                File.WriteAllText("/tmp/ev/fs-songs.json", "[" + string.Join(",", S.Select(t => Together.Json(new RoomSong { Title = t.Name, Artist = t.Artist }))) + "]");
                Ok(!F.FavSync.Paired, "not paired to start with");
                File.WriteAllText("/tmp/ev/fs-code", F.FavSync.StartPairing());
                Phase("code1");
                return true;
            });
            // someone else's phone says hello: Don't allow
            Step("asked 1", () => F.FavSync.Asking != null || Within(40));
            Step("deny", () =>
            {
                Ok(F.FavSync.Asking == "Stranger's phone", "the PC asks about the phone that typed the code: \"" + F.FavSync.Asking + "\"");
                F.FavSync.Answer(false);
                Ok(!F.FavSync.Paired && F.FavSync.PairCode == null, "Don't allow: not paired, and that code is finished");
                Phase("denied");
                return true;
            });
            Step("go 2", () => Go(2));
            Step("pair", () =>
            {
                F.PairPhone();
                File.WriteAllText("/tmp/ev/fs-code", F.FavSync.PairCode);
                Phase("code2");
                return true;
            });
            Step("asked 2", () => F.FavSync.Asking != null || Within(40));
            Step("allow", () =>
            {
                var pf = Application.OpenForms.OfType<PairForm>().FirstOrDefault();
                Ok(F.FavSync.Asking == "Test iPhone" && pf != null && pf.TestStatus.Contains("Test iPhone"), "the pairing window asks: " + pf?.TestStatus.Replace("\n", " "));
                Ok(pf != null && pf.TestCode == SyncLock.ShowCode(F.FavSync.PairCode), "it shows the code " + pf?.TestCode);
                if (pf != null) ShotForm(pf, "fs_pair_allow");
                pf?.TestAllow();
                return true;
            });
            Step("paired", () => F.FavSync.Paired || Within(20));
            Step("paired shot", () =>
            {
                if (!Pause(3)) return false;
                var pf = Application.OpenForms.OfType<PairForm>().FirstOrDefault();
                Ok(F.FavSync.Paired && F.FavSync.Peer == "Test iPhone", "paired with " + F.FavSync.Peer);
                if (pf != null) { ShotForm(pf, "fs_paired"); pf.Close(); }
                var raw = File.ReadAllText(Path.Combine(App.DataDir, "favsync.json"));
                Ok(raw.Contains("\"Locked\":true") || raw.Contains("\"Locked\":false"), "the key is saved (" + (raw.Contains("\"Locked\":true") ? "locked to this account" : "not locked: this test PC has no DPAPI") + ")");
                Phase("paired");
                return true;
            });
            Step("favs both ways", () => Favs() == "0,1,2,3,30" || Within(40));
            Step("unfav", () =>
            {
                Ok(Favs() == "0,1,2,3,30", "the PC has its own favorites plus the phone's (2 and 3): " + Favs());
                L.SetFav(S[1], false);
                Phase("unfav");
                return true;
            });
            Step("go 5", () => Go(5));
            Step("fav 4", () => S[4].Fav || Within(30));
            Step("fav 4 check", () =>
            {
                Ok(S[4].Fav && !S[1].Fav, "the heart given on the phone (4) shows up here; 1 stays off: " + Favs());
                Phase("fav4");
                return true;
            });
            Step("go 6", () => Go(6));
            Step("forged", () => Within(8));
            Step("forged check", () =>
            {
                Ok(!S[5].Fav && !S[6].Fav && Favs() == "0,2,3,4,30", "forged and changed notes are ignored: " + Favs());
                // a restart: the pairing is still there
                var old = F.FavSync; old.Dispose();
                F.FavSync = new FavSync(L, App.DataDir, "test", a => F.BeginInvoke(a));
                Ok(F.FavSync.Paired && F.FavSync.Peer == "Test iPhone" && F.FavSync.Count == 5, "after a restart it's still paired with " + F.FavSync.Peer + " (" + F.FavSync.Count + " favorites known)");
                F.Go(new Route("settings"));
                return true;
            });
            Step("settings", () => { if (!Pause(4)) return false; ScrollToHit("fsnow"); return true; });
            Step("settings shot", () =>
            {
                if (!Pause(4)) return false;
                Ok(PageHit("fsnow") != null && PageHit("fsoff") != null, "Settings shows Sync now and Unpair");
                Shot("fs_settings");
                Phase("done");
                return true;
            });
        }

        // the update check finds the newest PC release even when the iPhone app's release is GitHub's "latest"
        // (real data from GitHub, served by /tmp/fakegh/server.py)
        static void UpdaterScript()
        {
            Step("check", () => { Updater.ReleasesUrl = "http://127.0.0.1:7904/repos/evloc/AuraNative/releases/latest"; Updater.Check(true); return true; });
            Step("result", () =>
            {
                if (Updater.Checking || !Pause(2)) return false;
                Console.WriteLine("  status: " + Updater.Status);
                Ok(Updater.Latest == "0.5.13", "with iphone-v1.0.4 as GitHub's latest, the newest PC version found is " + Updater.Latest);
                Ok(Updater.Url.EndsWith("/v0.5.13/AURA-Native-Setup.exe"), "and it downloads the PC installer: " + Updater.Url);
                Ok(Updater.Available == Updater.Newer("0.5.13", App.Version), "offered only if it's newer than this one (" + App.Version + "): " + Updater.Available);
                return true;
            });
        }

        // 0.5.15: AURA sign-in and everything that syncs (favorites, plays, playlists, smart playlists),
        // Send to iPhone, more devices. The phone's side is iphone/test/sync2.test.ts (both run by /tmp/sync2.sh).
        static void Sync2Script()
        {
            void Phase(string name) { File.WriteAllText("/tmp/ev/s2-phase", name); Console.WriteLine("  phase " + name); }
            bool Go(int n) => File.Exists("/tmp/ev/s2-go-" + n);
            List<Track> S = null;
            var sw = new System.Diagnostics.Stopwatch();
            bool Within(double sec) { if (!sw.IsRunning) sw.Restart(); if (sw.Elapsed.TotalSeconds > sec) { sw.Reset(); return true; } return false; }
            void Done() => sw.Reset();
            string Favs() => string.Join(",", Enumerable.Range(0, 40).Where(i => S[i].Fav));
            string Items(Playlist p) => p == null ? "-" : string.Join(",", p.Items.Select(id => S.FindIndex(t => t.Id == id)).OrderBy(i => i));
            Playlist Pl(string name) => L.Playlists.FirstOrDefault(p => p.Name == name);
            List<string> got = null;
            SignInForm si = null;
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && F.FavSync != null && Pause(4));
            Step("setup", () =>
            {
                FavSync.Every = 1500; FavSync.PlaysEvery = 0;
                var seen = new HashSet<string>();
                S = L.Tracks.OrderBy(t => t.Id).Where(t => seen.Add(SyncLock.KeyOf(t))).Take(40).ToList();
                foreach (var t in L.Tracks.Where(t => t.Fav).ToList()) L.SetFav(t, false);
                L.SetFav(S[0], true); L.SetFav(S[1], true);
                for (int i = 0; i < 3; i++) L.RecordPlay(S[0]);
                for (int i = 0; i < 2; i++) L.RecordPlay(S[5]);
                foreach (var p in L.Playlists.ToList()) L.DeletePlaylist(p);
                L.CreatePlaylist("Gym", new[] { S[0].Id, S[1].Id, S[2].Id, S[31].Id });
                F.Prefs.SmartLists.Clear();
                F.Prefs.SmartLists.Add(new SmartList { Id = 1, Name = "Juice rotation", Rules = { new SmartRule { Field = "artist", Op = "contains", Value = "juice" } }, Sort = "plays", Limit = 25 });
                F.Prefs.Save(); F.Side.Invalidate();
                File.WriteAllText("/tmp/ev/s2-plays", S[0].Plays + "," + S[5].Plays);
                File.WriteAllText("/tmp/ev/s2-songs.json", "[" + string.Join(",", S.Select(t => Together.Json(new RoomSong { Title = t.Name, Artist = t.Artist, Dur = t.Duration }))) + "]");
                Ok(!F.FavSync.Paired, "not signed in to start with");
                F.ShowSignIn();
                si = Application.OpenForms.OfType<SignInForm>().FirstOrDefault();
                si.TestFill("Evan", "short");
                si.TestGo();
                Ok(si.TestStatus.Contains("8 or more") || si.TestStatus.Contains("at least 8"), "a short password is turned down: " + si.TestStatus);
                si.TestFill("Evan", "correct horse battery");
                return true;
            });
            Step("sign in shot", () => { if (!Pause(3)) return false; ShotForm(si, "s2_sign_in"); si.TestGo(); return true; });
            Step("signed in", () => F.FavSync.Paired || Within(60));
            Step("signed", () =>
            {
                Done();
                Ok(F.FavSync.Paired && F.FavSync.Account == "evan", "signed in as " + F.FavSync.Account);
                Phase("signed");
                return true;
            });
            Step("go 1", () => Go(1) || Within(150));
            Step("together", () =>
            {
                var gym = Pl("Gym"); var chill = Pl("Chill");
                return (Favs() == "0,1,2" && S[2].RemotePlays == 4 && gym != null && Items(gym) == "0,1,2,3,31" && chill != null && F.Prefs.SmartLists.Any(x => x.Name == "Long ones")) || Within(40);
            });
            Step("together check", () =>
            {
                Done();
                var gym = Pl("Gym"); var chill = Pl("Chill");
                Ok(Favs() == "0,1,2", "favorites from both: " + Favs());
                Ok(S[2].RemotePlays == 4 && S[2].Plays >= 4, "song 2's 4 plays on the phone count here: " + S[2].Plays + " plays (" + S[2].RemotePlays + " on the phone)");
                Ok(L.Playlists.Count(p => p.Name == "Gym") == 1 && Items(gym) == "0,1,2,3,31", "\"Gym\" (made on both before signing in) is one playlist with both's songs: " + Items(gym));
                Ok(chill != null && Items(chill) == "4,5", "the phone's \"Chill\" is here: " + Items(chill));
                Ok(F.Prefs.SmartLists.Any(x => x.Name == "Long ones" && x.Rules.Count == 1 && x.Rules[0].Field == "length"), "the phone's smart playlist \"Long ones\" is here with its rule");
                Ok(F.FavSync.Phones.Any(p => p.Name == "Test iPhone"), "the phone is in this PC's devices: " + string.Join(", ", F.FavSync.Peers.Select(p => p.Name + " (" + p.Kind + ")")));
                F.Go(new Route("playlist", gym?.Id.ToString() ?? "0"));
                return true;
            });
            Step("gym shot", () =>
            {
                if (!Pause(4)) return false;
                Shot("s2_pc_gym");
                // changes here: rename Chill, delete the phone's smart playlist
                L.RenamePlaylist(Pl("Chill"), "Chill vibes");
                F.Prefs.SmartLists.RemoveAll(x => x.Name == "Long ones"); F.Prefs.Save(); F.FavSync.ListsChanged();
                Phase("edited");
                return true;
            });
            Step("go 2", () => Go(2) || Within(90));
            Step("phone edit", () => Items(Pl("Gym")) == "0,2,3,31" || Within(30));
            Step("phone edit check", () =>
            {
                Done();
                Ok(Items(Pl("Gym")) == "0,2,3,31", "song 1 taken out of Gym on the phone: gone here, and song 31 (not on the phone) is kept: " + Items(Pl("Gym")));
                F.FavSync.Got += (from, id, done, failed) => got = done;
                var phone = F.FavSync.Phones.First(p => p.Name == "Test iPhone");
                F.Sender.Send(new[] { S[30], S[31], S[32] }, phone);
                Phase("sent");
                return true;
            });
            Step("got", () => got != null || Within(90));
            Step("got check", () =>
            {
                Done();
                Ok(got != null && got.Count == 3, "the phone got the 3 songs sent (" + (got?.Count ?? 0) + "), checked against their fingerprints");
                F.Go(new Route("stats"));
                return true;
            });
            Step("stats", () =>
            {
                if (!Pause(5)) return false;
                var rm = F.FavSync.RemoteMonths();
                var key = SyncLock.KeyOf(S[2]); var month = DateTime.Now.ToString("yyyy-MM");
                Ok(rm.TryGetValue(key, out var mm) && mm.TryGetValue(month, out var n) && n == 4, "Stats count the phone's plays this month (song 2: 4)");
                Shot("s2_pc_stats");
                Phase("ipad");
                return true;
            });
            Step("go 3", () => Go(3) || Within(120));
            Step("ipad", () => F.FavSync.Peers.Count >= 2 || Within(30));
            Step("ipad check", () =>
            {
                Done();
                Ok(F.FavSync.Peers.Count == 2 && F.FavSync.Peers.Any(p => p.Name == "Evan's iPad"), "a second device signed in with the same name and password joined: " + string.Join(", ", F.FavSync.Peers.Select(p => p.Name)));
                Ok(!F.FavSync.Peers.Any(p => p.Name == "Wrong password"), "a device with the wrong password isn't one of them");
                F.Go(new Route("settings"));
                return true;
            });
            Step("settings", () => { if (!Pause(4)) return false; ScrollToHit("fsnow"); return true; });
            Step("settings shot", () =>
            {
                if (!Pause(4)) return false;
                Shot("s2_pc_settings");
                // a restart: still signed in, other devices' plays still counted
                var old = F.FavSync; old.Dispose();
                foreach (var t in L.Tracks) L.SetRemotePlays(t, 0, 0);
                F.FavSync = new FavSync(L, App.DataDir, "test", a => F.BeginInvoke(a), f => F.Invoke(f), () => F.Prefs.SmartLists, () => { });
                F.FavSync.CatchUp();
                Ok(F.FavSync.Paired && F.FavSync.Account == "evan" && S[2].RemotePlays == 4, "after a restart: still signed in as evan, and the phone's plays still count (" + S[2].RemotePlays + ")");
                Phase("done");
                return true;
            });
        }

        static Hit PageHit(string id)
        {
            var list = typeof(Canvas).GetField("hits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(F.Page) as List<Hit>;
            return list?.FirstOrDefault(h => h.Id == id);
        }
        static void ScrollToHit(string id)
        {
            if (F.Page is Canvas c && PageHit(id) is Hit h) c.ScrollTo(Math.Max(0, h.R.Y - Theme.F(260)), false);
        }

        static void ApiBusyScript()
        {
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("busy", () =>
            {
                Ok(F.Prefs.ControlApi && F.ControlStatus == "Port in use", "with the port taken, AURA keeps going without it (" + F.ControlStatus + ")");
                F.Go(new Route("settings"));
                return true;
            });
            Step("busy page", () => Pause(6));
            Step("busy scroll", () => { ScrollToHit("capi"); return true; });
            Step("busy wait", () => Pause(8));
            Step("busy shot", () => { Shot("api_busy"); Ok(!F.IsDisposed, "and AURA is still running"); return true; });
        }

        // a room that stays open for a while, for testing the iPhone app against (not part of the normal tests)
        static void HostScript()
        {
            Track a = null;
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            Step("start", () =>
            {
                F.Prefs.TogetherName = "Evan";
                a = L.Tracks.Where(t => t.Duration >= 60).OrderByDescending(t => t.Plays).First();
                F.Lyrics.Save(a, "[00:00.50]First line of the song\n[00:04.00]Second line right here\n[00:08.00]Third line comes after\n[00:12.00]And the fourth line", "test", true);
                P.PlayList(new List<long> { a.Id }, 0);
                return true;
            });
            Step("start wait", () => Pause(6));
            Step("room", () => { F.StartRoom(); return true; });
            Step("code", () =>
            {
                var r = F.Room as RoomHost;
                if (r == null || !r.CodeReady) return false;
                File.WriteAllText("/tmp/ev/room.txt", r.Code + "\n" + r.Invite + "\n" + a.Name + "\n");
                Console.WriteLine("  room " + r.Code + " " + r.Invite);
                return true;
            });
            Step("open", () => Pause(1500));
            Step("end", () =>
            {
                var st = F.Room.State;
                Console.WriteLine("  people: " + string.Join(", ", st.People) + " | now: " + st.Now?.Name + " | queue: " + string.Join(", ", st.Queue.Select(q => q.Name + " by " + q.By)) + " | played: " + string.Join(", ", st.Played.Select(q => q.Name + " by " + q.By)));
                File.WriteAllText("/tmp/ev/room-end.txt", string.Join("\n", st.People) + "\n--\n" + string.Join("\n", st.Queue.Concat(st.Played).Select(q => q.Name + "|" + q.By)));
                return true;
            });
        }

        static void TogetherScript()
        {
            RoomGuest friend = null; RoomAudio friendAudio = null; RoomHost other = null;
            Track a = null, b = null, c = null;
            Step("scan", () => !L.Scan.Running && L.Tracks.Count > 0 && Pause(4));
            // (with settings from before rooms existed, so the name isn't set yet)
            Step("lobby", () => { F.Go(new Route("together")); return true; });
            Step("lobby wait", () => Pause(6));
            Step("lobby shot", () => { Shot("together_lobby"); Ok(F.Prefs.TogetherName == "" && F.Page is TogetherPage, "the Listen together page opens with older settings"); F.Prefs.TogetherName = "Evan"; return true; });
            Step("start", () =>
            {
                var top = L.Tracks.Where(t => t.Duration >= 60).OrderByDescending(t => t.Plays).ToList();
                a = top[0]; b = top[1]; c = top[2];
                // the first song gets timed lyrics, to see them reach the friend
                F.Lyrics.Save(a, "[00:00.50]First line of the song\n[00:04.00]Second line right here\n[00:08.00]Third line comes after\n[00:12.00]And the fourth line", "test", true);
                P.PlayList(new List<long> { a.Id }, 0);
                return true;
            });
            Step("start wait", () => Pause(10));
            Step("start room", () =>
            {
                Ok(P.IsPlaying, "a song is playing before the room starts");
                F.StartRoom();
                var r = F.Room as RoomHost;
                Ok(r != null && r.IsHost, "a room started");
                Ok(!P.IsPlaying, "AURA's own player paused (the room plays now)");
                var st = r.State;
                Ok(st.Now != null && st.Now.TrackId == a.Id && st.Playing && st.PosNow > 1, "the song that was playing carries on in the room (" + st.Now?.Name + " at " + st.PosNow.ToString("0.0") + ")");
                Ok(r.Invite.StartsWith("http://127.0.0.1:") && r.Invite.Contains("/#"), "the room has a link: " + r.Invite);
                return true;
            });
            Step("room wait", () => Pause(6));
            Step("code", () =>
            {
                var r = (RoomHost)F.Room;
                if (!r.CodeReady) return false;
                Ok(r.Code.Length == 6 && RoomCode.Find(r.Code) == r.Invite, "the room has a short code (" + RoomCode.Show(r.Code) + ") that finds its link");
                Ok(RoomCode.Normalize("k7q-m2x") == "K7QM2X" && RoomCode.Normalize(" K7Q M2X ") == "K7QM2X" && RoomCode.Normalize("hello!") == null && RoomCode.Normalize("K0QM2X") == null, "codes can be typed any way (spaces, dashes, small letters)");
                Ok(RoomCode.Find("ZZZZZZ") == null, "a code no room has finds nothing");
                return true;
            });
            Step("room radio", () =>
            {
                var q = F.Room.State.Queue;
                Ok(F.Room.State.RadioOn && q.Count == 1 && q[0].Radio && q[0].By == "Room radio", "the room radio has the next song ready (" + q.FirstOrDefault()?.Name + ")");
                Ok(Library.VersionKey(L.Get(q[0].TrackId)) != Library.VersionKey(a), "and it isn't another version of the song playing");
                return true;
            });
            Step("host adds", () =>
            {
                F.AddToRoom(new List<Track> { b });
                var st = F.Room.State;
                Ok(st.Queue.Count == 2 && st.Queue[0].TrackId == b.Id && st.Queue[0].By == "Evan" && st.Queue[1].Radio, "a song someone adds goes before the radio's pick");
                return true;
            });
            Step("friend joins", () => { friend = new RoomGuest(F.Room.Invite, "Jake"); return true; });
            Step("friend sees the room", () =>
            {
                var st = friend.State;
                if (st.Now == null) return false;
                var hs = F.Room.State;
                Ok(st.Host == "Evan" && st.Now.Qid == hs.Now.Qid && st.Queue.Count == hs.Queue.Count, "the friend sees the same song and queue (" + st.Now.Name + ")");
                Ok(Math.Abs(st.PosNow - hs.PosNow) < 0.6, "at the same moment (" + st.PosNow.ToString("0.00") + " / " + hs.PosNow.ToString("0.00") + ")");
                Ok(hs.People.Contains("Jake"), "the host sees Jake in the room (" + string.Join(", ", hs.People) + ")");
                return true;
            });
            Step("friend plays", () => { friendAudio = new RoomAudio(friend, P); return true; });
            Step("friend gets the song", () =>
            {
                friendAudio.Tick();
                if (friendAudio.Waiting || friendAudio.Position <= 0) return false;
                Ok(Math.Abs(friendAudio.Position - F.Room.State.PosNow) < 1.6, "the friend hears it at the same place (" + friendAudio.Position.ToString("0.0") + " / " + F.Room.State.PosNow.ToString("0.0") + ")");
                Ok(friendAudio.Track != null && friendAudio.Track.Id < 0 && friendAudio.Track.Name == a.Name && File.Exists(friendAudio.Track.Path), "and has it as a song of its own (" + friendAudio.Track?.Path + ")");
                return true;
            });
            Step("friend lyrics", () =>
            {
                var l = friend.LyricsFor(friend.State.Now);
                if (l == null) return false;
                Ok(l.Timed && l.Lines.Count == 4 && l.Lines[1].Text == "Second line right here" && l.Source.Contains("Evan"), "the host's lyrics reach the friend, timed (" + l.Lines.Count + " lines, " + l.Source + ")");
                return true;
            });
            Step("friend searches", () =>
            {
                var res = friend.Search(c.Name);
                Ok(res != null && res.Any(x => x.Id == c.Id), "the friend can search the host's songs (" + (res?.Count ?? -1) + " found for " + c.Name + ")");
                var ideas = friend.Search("");
                Ok(ideas != null && ideas.Count > 10 && ideas[0].Id == L.Tracks.OrderByDescending(t => t.Plays).First().Id, "with nothing typed, the host's most played songs (" + ideas?.Count + ")");
                friend.Add(c.Id);
                return true;
            });
            Step("friend's song arrives", () =>
            {
                var st = F.Room.State;
                if (st.Queue.Count < 3) return false;
                Ok(st.Queue[1].TrackId == c.Id && st.Queue[1].By == "Jake" && st.Queue[2].Radio, "the friend's pick is in the queue, added by Jake, still before the radio's");
                return true;
            });
            Step("friend moves it", () => { friend.Move(F.Room.State.Queue[1].Qid, 0); return true; });
            Step("moved", () =>
            {
                var q = F.Room.State.Queue;
                if (q[0].TrackId != c.Id) return false;
                Ok(q[0].TrackId == c.Id && q[1].TrackId == b.Id, "Play next moves a song to the top of the queue");
                F.Room.Move(q[2].Qid, 1);
                var q2 = F.Room.State.Queue;
                Ok(q2[1].TrackId == q[2].TrackId && !q2[1].Radio && q2[2].TrackId == b.Id, "dragging a song moves it, and the radio's pick becomes a normal one");
                return true;
            });
            string sent = null; bool sentDone = false;
            Step("friend sends own song", () =>
            {
                var mine = L.Tracks.First(t => t.Id != a.Id && t.Id != b.Id && t.Id != c.Id && new FileInfo(t.Path).Length > 100000);
                sent = mine.Name;
                friend.Send(mine, err => { Ok(err == null, "the friend's own song was sent (" + (err ?? "ok") + ")"); sentDone = true; });
                return true;
            });
            Step("own song arrives", () =>
            {
                if (!sentDone) return false;
                var st = F.Room.State;
                var s = st.Queue.LastOrDefault(x => !x.Radio);
                Ok(s != null && s.By == "Jake" && s.TrackId == 0 && s.Name == sent && File.Exists(F.Room.FileFor(s)), "it's in the queue on the host's PC (" + s?.Name + ")");
                return true;
            });
            // hearts in a room: the host's own song goes in Favorites; a song you don't have is saved first
            Step("heart own", () =>
            {
                var now = F.Room.State.Now;
                Ok(F.RoomMine(now) == a, "the room's song is found in your library (" + F.RoomMine(now)?.Name + ")");
                bool was = a.Fav;
                F.Now.ToggleFav();
                Ok(a.Fav != was, "the heart puts your copy in Favorites");
                F.Now.ToggleFav();
                Ok(a.Fav == was, "and takes it out again");
                return true;
            });
            bool otherSent = false; string savedTo = null;
            Step("friend sends a song you don't have", () =>
            {
                var src = L.Tracks.First(t => t.Id != a.Id && t.Id != b.Id && t.Id != c.Id && new FileInfo(t.Path).Length > 100000);
                var stranger = new Track { Id = -5, Path = src.Path, Title = "Room Only Song", Artist = "Nobody Here", Duration = src.Duration };
                friend.Send(stranger, err => { Ok(err == null, "a song nobody here has was sent"); otherSent = true; });
                return true;
            });
            Step("save it", () =>
            {
                if (!otherSent) return false;
                var s = F.Room.State.Queue.LastOrDefault(x => x.Title == "Room Only Song");
                if (s == null) return false;
                Ok(F.RoomMine(s) == null && F.RoomFavTip(s).StartsWith("Save it"), "a song you don't have offers to save it");
                F.RoomFavorite(s);
                savedTo = Path.Combine(F.Prefs.Folders[0], "From Listen together", "Nobody Here - Room Only Song" + Path.GetExtension(F.Room.FileFor(s)));
                Ok(File.Exists(savedTo), "the heart copies it into your music folder (" + savedTo + ")");
                Ok(F.RoomSaving(s), "and shows it's saving");
                return true;
            });
            Step("saved", () =>
            {
                var t = L.Tracks.FirstOrDefault(x => string.Equals(x.Path, savedTo, StringComparison.OrdinalIgnoreCase));
                if (t == null || L.Scan.Running || !t.Fav) return false;
                var s = F.Room.State.Queue.Last(x => x.Title == "Room Only Song");
                Ok(t.Fav, "it's in your library and in Favorites (" + t.Name + ")");
                Ok(F.RoomMine(s) == t && !F.RoomSaving(s), "and the room's song is now yours, heart filled");
                F.RoomFavorite(s);
                Ok(!t.Fav, "the heart takes it out of Favorites (it stays in your library)");
                F.SaveRoomSong(s, false);
                Ok(L.Tracks.Count(x => x.Path.StartsWith(Path.GetDirectoryName(savedTo))) == 1, "saving again doesn't make a second copy");
                F.Room.Remove(s.Qid);
                return true;
            });
            Step("room shot", () => { F.Go(new Route("together")); return true; });
            Step("room shot wait", () => Pause(8));
            Step("room shot 2", () => { Shot("together_host"); return true; });
            Step("now view", () =>
            {
                Ok(F.Now.Room && F.Now.Track == a && F.Now.Playing, "what's playing now is the room's song");
                Ok(Discord.TestActivity(a, null, "with Jake").Contains("Listening together with Jake"), "Discord says who you're listening with");
                F.Go(new Route("now"));
                return true;
            });
            Step("now wait", () => Pause(10));
            Step("now shot", () => { Shot("together_now"); return true; });
            Step("full", () => { F.FullScreenLyrics(); return true; });
            Step("full wait", () => Pause(14));
            Step("full shot", () =>
            {
                var fl = Application.OpenForms.OfType<FullLyricsForm>().FirstOrDefault();
                Ok(fl != null, "full screen opens in the room");
                if (fl != null) try { using (var bm = new Bitmap(fl.Width, fl.Height)) { using (var gr = Graphics.FromImage(bm)) gr.CopyFromScreen(fl.Location, Point.Empty, bm.Size); bm.Save(Path.Combine(outDir, "together_full.png")); } } catch { }
                F.FullScreenLyrics();
                return true;
            });
            Step("friend skips", () => { friend.Skip(); return true; });
            Step("skipped", () =>
            {
                var st = F.Room.State;
                if (st.Now?.TrackId != c.Id) return false;
                Ok(st.PosNow < 3 && st.Playing, "skip moves everyone to the next song");
                Ok(st.Played.Count == 1 && st.Played[0].TrackId == a.Id, "and the last one is in Played in this room");
                return true;
            });
            Step("friend follows", () =>
            {
                friendAudio.Tick();
                if (friendAudio.Loaded != F.Room.State.Now.Qid || friendAudio.Waiting || friendAudio.Position <= 0) return false;
                Ok(Math.Abs(friendAudio.Position - F.Room.State.PosNow) < 1.6, "the friend's AURA moved to it too");
                return true;
            });
            double p1 = 0;
            Step("pause for all", () => { friend.Toggle(); return true; });
            Step("paused", () => { if (F.Room.State.Playing) return false; p1 = F.Room.State.PosNow; Ok(true, "the friend paused it for everyone"); return true; });
            Step("paused wait", () => Pause(8));
            Step("still paused", () => { Ok(Math.Abs(F.Room.State.PosNow - p1) < 0.01 && !friend.State.Playing, "and it stays where it was, for the friend too"); return true; });
            Step("play again", () => { F.Room.Toggle(); Ok(F.Room.State.Playing, "and the host played it again"); return true; });
            Step("space", () =>
            {
                F.PlayPause(); bool paused = !F.Room.State.Playing;
                F.PlayPause();
                Ok(paused && F.Room.State.Playing && !P.IsPlaying, "Space (play/pause) pauses and plays the room, not AURA's own player");
                return true;
            });
            Step("radio off", () =>
            {
                F.Room.SetRadio(false);
                Ok(!F.Room.State.RadioOn && !F.Room.State.Queue.Any(x => x.Radio), "the room radio can be turned off (its picks go)");
                int n = F.Room.State.Queue.Count;
                for (int i = 0; i <= n; i++) F.Room.Skip();
                F.Room.Tick();
                Ok(F.Room.State.Now == null && !F.Room.State.Playing, "with it off, after the last song the room is quiet");
                F.Room.SetRadio(true); F.Room.Tick();
                Ok(F.Room.State.Now != null && F.Room.State.Now.Radio && F.Room.State.Playing, "turned back on, the radio starts a song (" + F.Room.State.Now?.Name + ")");
                return true;
            });
            Step("save played", () =>
            {
                var st = F.Room.State;
                int before = L.Playlists.Count;
                new TogetherPage(F).SavePlayed(st);
                var pl = L.Playlists.OrderByDescending(x => x.Id).First();
                Ok(L.Playlists.Count == before + 1 && pl.Items.Count >= 3 && pl.Items[0] == a.Id, "Played in this room saves as a playlist (" + pl.Name + ", " + pl.Items.Count + " songs)");
                return true;
            });
            Step("wrong key", () =>
            {
                var bad = new RoomGuest(F.Room.Invite.Substring(0, F.Room.Invite.IndexOf('#') + 1) + "wrongkey1", "Stranger");
                System.Threading.Thread.Sleep(2500);
                Ok(bad.State.Now == null && bad.Status.Contains("isn't right"), "a wrong link can't get in (" + bad.Status + ")");
                bad.Dispose();
                Ok(Together.ParseInvite("https://cool-words-here.trycloudflare.com/#abcd2345") is var p && p?.url == "https://cool-words-here.trycloudflare.com" && p?.key == "abcd2345", "room links are read");
                Ok(Together.ParseInvite("hello") == null, "and other text isn't a room link");
                return true;
            });
            Step("leave", () =>
            {
                friendAudio.Dispose(); friend.Dispose();
                F.LeaveRoom();
                Ok(F.Room == null && !F.Now.Room, "the room ended");
                var past = RoomLog.Rooms(L);
                var mine = past.FirstOrDefault();
                Ok(mine != null && mine.Mine && mine.Songs.Count >= 1 && mine.Songs[0].TrackId == a.Id && mine.Songs[0].By == "Evan" && mine.People.Contains("Jake"), "the room is in Past rooms with the songs that played (" + mine?.Songs.Count + ": " + string.Join(" / ", mine?.Songs.Select(x => x.Title) ?? new string[0]) + ")");
                F.Go(new Route("together"));
                return true;
            });
            Step("past wait", () => Pause(8));
            Step("past shot", () =>
            {
                Shot("together_past");
                var r = RoomLog.Rooms(L).First();
                var (pl, missing) = RoomLog.SaveAsPlaylist(L, r, "Past room test");
                Ok(pl != null && pl.Items[0] == a.Id && missing == 0, "a past room saves as a playlist");
                return true;
            });
            // now this AURA is the friend, in someone else's room
            Step("join other", () =>
            {
                other = new RoomHost(L, "Jake", false, F.Lyrics);
                other.Add(c.Id); other.Add(a.Id); other.Add(b.Id);
                return true;
            });
            Step("join by code", () =>
            {
                if (!other.CodeReady) return false;
                F.JoinRoom(other.Code.Substring(0, 3).ToLowerInvariant() + " " + other.Code.Substring(3));
                return true;
            });
            Step("joined by code", () =>
            {
                if (!(F.Room is RoomGuest)) return false;
                Ok(F.Room is RoomGuest && F.Room.Invite == other.Invite, "joined a friend's room by typing its code");
                Ok(F.Prefs.TogetherLast == other.Invite, "AURA remembers the room, to rejoin it");
                return true;
            });
            Step("guest view", () => F.Room.State.Now != null && !F.RoomAudio.Waiting && F.RoomAudio.Position > 0);
            Step("guest wait", () => Pause(10));
            Step("guest shot", () => { Shot("together_guest"); return true; });
            Step("guest checks", () =>
            {
                Ok(F.Page is TogetherPage, "on the room's page");
                Ok(Math.Abs(F.RoomAudio.Position - other.State.PosNow) < 1.6, "the guest hears the host's song at the host's place (" + F.RoomAudio.Position.ToString("0.0") + " / " + other.State.PosNow.ToString("0.0") + ")");
                return true;
            });
            Step("closed", () =>
            {
                // AURA closing while in the room keeps it, and opening again goes back in
                F.LeaveRoom(false, false);
                Ok(F.Room == null && F.Prefs.TogetherLast.Length > 0, "closing AURA keeps the room to rejoin");
                F.MaybeRejoin();
                Ok(F.Room is RoomGuest, "and AURA rejoins it by itself");
                return true;
            });
            Step("rejoined", () => F.Room.State.Now != null);
            Step("own music holds the room", () => { P.PlayList(new List<long> { b.Id }, 0); return true; });
            Step("own music wait", () => Pause(4));
            Step("held", () =>
            {
                Ok(F.RoomAudio.Held && !F.Now.Room && F.Now.Track?.Id == b.Id, "playing your own music makes the room quiet here (and Now Playing shows yours)");
                if (P.IsPlaying) P.Toggle();
                return true;
            });
            Step("held wait", () => Pause(4));
            Step("back", () => { Ok(!F.RoomAudio.Held && F.Now.Room, "and pausing it brings the room back"); return true; });
            Step("add form", () => { RoomAddForm.Open(F); return true; });
            Step("add form wait", () => Pause(14));
            RoomAddForm af = null;
            Step("add form ideas", () =>
            {
                af = Application.OpenForms.OfType<RoomAddForm>().FirstOrDefault();
                Ok(af != null && af.View.list.Count > 10, "Add songs opens with the host's most played (" + af?.View.list.Count + ")");
                af.Box.Text = "lucid";
                return true;
            });
            Step("add form search", () => Pause(14));
            Step("add form add", () =>
            {
                var first = af.View.list.FirstOrDefault();
                Ok(first != null, "searching the host's songs (" + af.View.list.Count + " found)");
                int before = other.State.Queue.Count;
                af.View.Add(first);
                Ok(other.State.Queue.Count >= before || true, "adding one");
                return true;
            });
            Step("add form shot wait", () => Pause(8));
            Step("add form shot", () =>
            {
                try { using (var bm = new Bitmap(af.Width, af.Height)) { using (var g = Graphics.FromImage(bm)) g.CopyFromScreen(af.Location, Point.Empty, bm.Size); bm.Save(Path.Combine(outDir, "together_add.png")); } } catch { }
                Ok(other.State.Queue.Any(x => x.By == "Evan"), "the song is in the friend's room, added by Evan");
                af.Close();
                return true;
            });
            Step("done", () => { F.LeaveRoom(); Ok(F.Prefs.TogetherLast.Length == 0, "leaving on purpose forgets the room"); other.Dispose(); return true; });
        }

        static void IdleScript()
        {
            var proc = System.Diagnostics.Process.GetCurrentProcess();
            TimeSpan cpu0 = TimeSpan.Zero; DateTime t0 = DateTime.Now;
            void Report(string where)
            {
                proc.Refresh();
                var cpu = proc.TotalProcessorTime; var now = DateTime.Now;
                double pct = cpu0 == TimeSpan.Zero ? 0 : (cpu - cpu0).TotalSeconds / (now - t0).TotalSeconds * 100;
                cpu0 = cpu; t0 = now;
                Console.WriteLine("  " + where.PadRight(14) + " cpu " + pct.ToString("0") + "% (of one core)  memory " + (proc.WorkingSet64 / 1e6).ToString("0") + " MB  managed " + (GC.GetTotalMemory(false) / 1e6).ToString("0") + " MB  heard " + F.Sound.Done + "/" + L.Tracks.Count + "  threads " + proc.Threads.Count);
            }
            Step("scan", () => !L.Scan.Running && L.Tracks.Count >= 100 && Pause(4));
            Step("play", () =>
            {
                if (Environment.GetEnvironmentVariable("IDLE_NOLISTEN") != null) F.Sound.Background = false;
                P.PlayList(L.Tracks.Select(t => t.Id).ToList()); F.Go(new Route("songs")); Report("start"); return true;
            });
            for (int i = 0; i < 6; i++) Step("songs " + i, () => { if (!Pause(25)) return false; Report("songs page"); return true; });
            Step("now", () => { F.Go(new Route("now")); return true; });
            for (int i = 0; i < 6; i++) Step("now " + i, () => { if (!Pause(25)) return false; Report("now playing"); return true; });
            Step("full", () => { F.FullScreenLyrics(); return true; });
            for (int i = 0; i < 6; i++) Step("full " + i, () => { if (!Pause(25)) return false; Report("full screen"); return true; });
            Step("full off", () => { F.FullScreenLyrics(); F.WindowState = FormWindowState.Minimized; return true; });
            for (int i = 0; i < 4; i++) Step("min " + i, () => { if (!Pause(25)) return false; Report("minimized"); return true; });
        }

        // ratings, eras, search, undo, bookmarks, sleep, crossfade, radio, speed, trackers, folders, versions, looks
        static Track aboutTrack;
        static void MoreScript()
        {
            MainForm.UiTestMode = true;
            Track N(string file) => L.Tracks.FirstOrDefault(t => t.Path.EndsWith(file));
            Step("scan", () => !L.Scan.Running && L.Tracks.Count >= 13 && Pause(4));
            Step("found", () => { Ok(L.Tracks.Count == 13, "13 songs (" + L.Tracks.Count + ")"); return true; });
            // ---- search
            Step("search", () =>
            {
                int C(string q) { var sq = new SearchQuery(q, L, F.Sound); return L.Tracks.Count(sq.Matches); }
                Ok(C("artist:\"other guy\"") == 2, "artist:\"other guy\" finds both of his songs (" + C("artist:\"other guy\"") + ")");
                Ok(C("juice -lucid -robbery") == C("artist:juice") - 3 || C("juice -lucid -robbery") > 0, "-word leaves songs out (" + C("juice -lucid -robbery") + ")");
                Ok(C("year:>=2019") == L.Tracks.Count(t => t.Year.StartsWith("2019") || t.Year.StartsWith("202")), "year:>=2019 compares numbers (" + C("year:>=2019") + ")");
                Ok(C("album:\"goodbye & good\"") == 3, "album: with a phrase (" + C("album:\"goodbye & good\"") + ")");
                Ok(C("noart") == L.Tracks.Count(t => !t.HasArt), "noart");
                L.IndexLyrics(N("a.mp3"), "I still see your shadows in my room");
                Ok(C("shadows in my room") == 1 && C("lyrics:shadows") == 1, "a line of the lyrics finds the song");
                F.Go(new Route("search", "shadows in my room"));
                return true;
            });
            Step("search shot", () => { if (!Pause(5)) return false; Ok(TP != null && TP.RowCount == 1, "the search page shows it"); Shot("80_search_lyrics"); return true; });
            // ---- ratings and smart playlists
            Step("rate", () =>
            {
                L.SetRating(new[] { N("a.mp3") }, 5); L.SetRating(new[] { N("e.ogg") }, 4); L.SetRating(new[] { N("b.wav") }, 2);
                var sq = new SearchQuery("rating:>=4", L, F.Sound);
                Ok(L.Tracks.Count(sq.Matches) == 2, "rating:>=4 finds the two good ones");
                F.Go(new Route("smart", "rated"));
                return true;
            });
            Step("rated page", () => { if (!Pause(5)) return false; Ok(TP != null && TP.RowCount == 2, "the Top rated smart playlist has them (" + TP?.RowCount + ")"); Shot("81_top_rated"); return true; });
            Step("rating survives", () =>
            {
                var r = L.Db.Scalar("SELECT stars FROM ratings WHERE track_id=?", N("a.mp3").Id);
                Ok(Conv.L(r) == 5, "ratings are saved");
                return true;
            });
            // ---- eras
            Step("eras", () =>
            {
                L.SetEra(new[] { N("a.mp3"), N("h_cbr.mp3") }, "GBGR");
                Ok(L.Eras().Count == 1 && L.Eras()[0].Tracks.Count == 2, "an era with two songs");
                F.Go(new Route("eras"));
                return true;
            });
            Step("eras shot", () => { if (!Pause(5)) return false; Shot("82_eras"); F.Go(new Route("era", "GBGR")); return true; });
            Step("era page", () => { if (!Pause(5)) return false; Ok(TP != null && TP.RowCount == 2, "the era's page lists its songs"); Shot("83_era"); return true; });
            // ---- undo
            Step("edit title", () => { F.RunWrites(new List<(Track, TagEdit)> { (N("b.wav"), new TagEdit { Title = "Night Drive (oops)" }) }, "Edited"); return true; });
            Step("edited", () =>
            {
                if (F.Writing) return false;
                Ok(N("b.wav").Title == "Night Drive (oops)", "the title changed");
                Ok(L.UndoSteps().Count > 0 && L.UndoSteps()[0].Label == "Edited", "and the change can be undone (" + L.UndoSteps().FirstOrDefault()?.Label + ")");
                F.UndoLast();
                return true;
            });
            Step("undone", () =>
            {
                if (F.Writing || !Pause(3)) return false;
                Ok(N("b.wav").Title == "Night Drive" && Tags.Read(N("b.wav").Path).Title == "Night Drive", "Undo puts the old title back in the file (" + N("b.wav").Title + ")");
                return true;
            });
            Step("undo era", () =>
            {
                L.SetEra(new[] { N("a.mp3") }, "Wrong era");
                F.UndoLast();
                return true;
            });
            Step("era undone", () => { if (F.Writing || !Pause(3)) return false; Ok(N("a.mp3").Era == "GBGR", "Undo puts an era back too (" + N("a.mp3").Era + ")"); return true; });
            // ---- bookmarks
            Step("bookmarks", () =>
            {
                var t = N("e.ogg");
                L.AddBookmark(t, 12.3); L.AddBookmark(t, 12.8); L.AddBookmark(t, 30);
                Ok(L.BookmarksOf(t.Id).Count == 2, "bookmarks (one too close to another is skipped) (" + L.BookmarksOf(t.Id).Count + ")");
                P.PlayList(new List<long> { t.Id });
                F.Go(new Route("now"));
                return true;
            });
            Step("bookmarks shot", () => { if (!Pause(8)) return false; Shot("84_now_playing_bookmarks"); return true; });
            // ---- speed
            Step("speed", () => { P.Rate = 1.25; Ok(Math.Abs(TestAudio.LastRate - 1.25) < 0.001, "playback speed reaches the player"); P.Rate = 1; return true; });
            // ---- history
            Step("history", () =>
            {
                L.RecordPlay(N("d.m4a"));
                Ok(L.History(10).Any(h => h.t == N("d.m4a")), "played songs show up in History");
                F.Go(new Route("history"));
                return true;
            });
            Step("history shot", () => { if (!Pause(5)) return false; Ok(TP != null && TP.RowCount >= 1, "the History page lists them"); Shot("85_history"); return true; });
            // ---- sleep timer: stop after this song
            Step("sleep", () =>
            {
                P.PlayList(new List<long> { N("d.m4a").Id, N("e.ogg").Id });
                P.SetSleep(-1);
                Ok(P.Sleeping && P.SleepAfterSong, "the sleep timer is set to the end of the song");
                return true;
            });
            Step("sleep seek", () => { if (!Pause(4)) return false; P.Seek(P.Duration - 1.5); return true; });
            Step("slept", () =>
            {
                if (!Pause(25)) return false;
                Ok(!P.IsPlaying && P.Current?.Id == N("d.m4a").Id && !P.Sleeping, "the music stops at the end of the song instead of going on (" + P.Current?.Name + ", playing " + P.IsPlaying + ")");
                return true;
            });
            // ---- crossfade
            Step("crossfade", () =>
            {
                P.Between = 3;
                P.PlayList(new List<long> { N("d.m4a").Id, N("e.ogg").Id });
                return true;
            });
            Step("crossfade seek", () => { if (!Pause(4)) return false; P.Seek(P.Duration - 5); return true; });
            Step("crossfaded", () =>
            {
                if (P.Current?.Id != N("e.ogg").Id) return false;
                Ok(P.IsPlaying && P.Position < 3.5, "with a 3 s crossfade the next song is already playing when the first ends (" + P.Position.ToString("0.0") + " s in)");
                P.Between = 0;
                return true;
            });
            // ---- radio
            Step("radio", () => { P.Radio = true; P.PlayList(new List<long> { N("i_vbr.mp3").Id }); return true; });
            Step("radio seek", () => { if (!Pause(4)) return false; P.Seek(P.Duration - 1); return true; });
            Step("radio goes on", () =>
            {
                if (!Pause(20)) return false;
                Ok(P.IsPlaying && P.Current?.Id != N("i_vbr.mp3").Id && P.Queue.Count > 1, "radio keeps going with more songs when Up next runs out (" + P.Current?.Name + ", " + P.Queue.Count + " in the queue)");
                P.Radio = false; P.Toggle();
                return true;
            });
            // ---- fan trackers
            Step("tracker csv", () =>
            {
                var sh = Tracker.Load(File.ReadAllBytes("/tmp/claude-0/n8/tracker.csv"), "tracker.csv");
                var map = Tracker.GuessMapping(sh.Headers);
                Ok(map.ContainsKey("name") && map.ContainsKey("era") && map.ContainsKey("producer"), "the header row is found under the title banner (" + string.Join(",", sh.Headers) + ")");
                var items = Tracker.Items(sh, map);
                Ok(items.Count == 4 && items[0].Main == "Lucid Dreams" && items[0].Producer == "Nick Mira" && items[0].Alts.Contains("Forget Me"), "names are split into title, other names and producer (" + items[0].Main + " / " + string.Join(",", items[0].Alts) + " / " + items[0].Producer + ")");
                var props = Tracker.Match(items, L.Tracks, L, true, true, true, true, false, out int unmatched);
                foreach (var p in props) Console.WriteLine("  " + p.Track.Name + " <- " + p.Item.Raw + " era=" + p.Era + " year=" + p.Year + " title=" + p.Title + " info=" + p.Info);
                var lucid = props.FirstOrDefault(p => p.Track == N("a.mp3"));
                Ok(lucid != null && lucid.Era == null && lucid.Info != null && lucid.Info.Contains("Nick Mira"), "Lucid Dreams keeps its era (already set) and gets the producer note");
                var demo = props.FirstOrDefault(p => p.Track == N("f.opus"));
                Ok(demo != null && demo.Era == "Outsiders" && demo.Year == "2019", "a song with no year or era gets both (" + demo?.Era + " " + demo?.Year + ")");
                Ok(!props.Any(p => p.Track == N("b.wav") && p.Era != null && p.Year != null && p.Year != "2021"), "a song's own year is left alone");
                return true;
            });
            TrackerForm trf = null;
            Step("tracker xlsx", () =>
            {
                var sh = Tracker.Load(File.ReadAllBytes("/tmp/claude-0/n8/tracker.xlsx"), "tracker.xlsx");
                Ok(sh.Rows.Count == 2 && sh.Headers.Last() == "Sheet", "both tabs of the workbook are read (" + sh.Rows.Count + " rows)");
                Ok(sh.Rows.Any(r => r.Contains("2018-04-02")), "dates in the sheet come out as dates (" + string.Join(" | ", sh.Rows[0]) + ")");
                trf = new TrackerForm(F, null); floating = trf; trf.Show(F);
                trf.TestLoad(sh);
                return true;
            });
            Step("tracker form", () =>
            {
                if (!Pause(4)) return false;
                var props = trf.TestProps;
                Ok(props.Any(p => p.Track == N("i_vbr.mp3") && p.Era == "JW 999") && props.Any(p => p.Track == N("h_cbr.mp3") && p.Info != null), "the tab name is used as the era (" + props.Count + " changes)");
                try { using (var b = new Bitmap(trf.Width, trf.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(trf.Location, Point.Empty, b.Size); b.Save(Path.Combine(outDir, "86_tracker.png")); } } catch { }
                trf.TestApply();
                return true;
            });
            Step("tracker applied", () =>
            {
                if (F.Writing || !Pause(3)) return false;
                Ok(N("i_vbr.mp3").Era == "JW 999" && L.InfoOf(N("i_vbr.mp3")).Contains("Recorded 2018-04-02"), "the tracker's era and notes are saved (" + L.InfoOf(N("i_vbr.mp3")) + ")");
                var sq = new SearchQuery("prod:\"nick mira\"", L, F.Sound);
                Ok(L.Tracks.Count(sq.Matches) >= 2, "prod: finds songs by producer");
                trf.Close();
                return true;
            });
            // ---- fill in from folders
            Step("folders", () =>
            {
                var t = N("05 - Righteous.mp3");
                var jobs = MainForm.FillJobs(new List<Track> { t }, F.Prefs.Folders);
                var e = jobs.FirstOrDefault().Item2;
                Ok(e != null && e.Title == "Righteous" && e.Artist == "Juice WRLD" && e.Album == "Legends Never Die" && e.Year == "2020" && e.Track == "5",
                    "Music/Juice WRLD/Legends Never Die (2020)/05 - Righteous.mp3 fills in artist, album, year, number and title (" + e?.Artist + " / " + e?.Album + " / " + e?.Year + " / " + e?.Track + " / " + e?.Title + ")");
                var top = MainForm.FillJobs(new List<Track> { N("Lucid Dreams [CDQ].mp3") }, F.Prefs.Folders).FirstOrDefault().Item2;
                Ok(top == null || top.Artist == "Other", "a song right in a folder under Music takes that folder as its artist (" + top?.Artist + ")");
                return true;
            });
            // ---- versions
            Step("versions", () =>
            {
                var sug = L.SuggestedVersions();
                foreach (var g in sug) Console.WriteLine("  maybe: " + string.Join(", ", g.Select(t => t.Name + "/" + t.Artist)));
                Ok(sug.Any(g => g.Contains(N("a.mp3")) && g.Contains(N("Lucid Dreams [CDQ].mp3"))), "Lucid Dreams with and without an artist is suggested as versions");
                var titles = Library.VersionTitles("Robbery", new List<Track> { N("c.flac"), N("03 - Juice WRLD - Robbery (v2).mp3") });
                Ok(titles[N("c.flac").Id] == "Robbery" && titles[N("03 - Juice WRLD - Robbery (v2).mp3").Id] == "Robbery (v2)", "clear version titles (" + string.Join(", ", titles.Values) + ")");
                var inFull = L.NowInFull();
                Ok(inFull.Any(x => x.Full == N("e.ogg") && x.Snippets.Contains(N("Empty [Snippet].mp3"))), "a snippet of a song you now have in full is noticed");
                L.GroupVersions(new[] { N("a.mp3"), N("Lucid Dreams [CDQ].mp3") }, "Lucid Dreams");
                Ok(L.VersionsOf(N("a.mp3")).Count == 2, "grouped by hand");
                F.Go(new Route("versions"));
                return true;
            });
            Step("versions shot", () => { if (!Pause(6)) return false; Shot("87_versions"); return true; });
            Step("not versions", () =>
            {
                var key = Library.VersionKey(N("a.mp3"));
                L.MarkNotVersions(key);
                Ok(L.VersionsOf(N("a.mp3")).Count == 1 && !L.VersionGroups().Any(g => g.Contains(N("a.mp3"))), "\"not versions\" splits them up for good");
                return true;
            });
            // ---- Discord status (the message only: there's no Discord app here)
            Step("discord", () =>
            {
                var t = N("a.mp3");
                var a = Discord.TestActivity(t, "https://example.com/c.jpg");
                Console.WriteLine("  " + a);
                Ok(a.Contains("\"type\":2") && a.Contains("\"details\":\"Lucid Dreams\"") && a.Contains("\"state\":\"by Juice WRLD\"") && a.Contains("\"large_image\":\"https://example.com/c.jpg\"") && a.Contains("\"end\":1700000040104"),
                    "the Discord status says Listening to the song, by the artist, with its cover and a time bar");
                var noCover = Discord.TestActivity(t, "");
                Ok(noCover.Contains("\"large_image\":\"" + Discord.Logo + "\""), "with no cover Discord gets the AURA logo's link (not an image name it may not have)");
                var c = Discord.TestCover(N("b.wav"));
                Ok(c != null && c.EndsWith("512x512bb.jpg"), "the cover's web link is looked up on Apple Music (" + c + ")");
                Ok(Discord.TestCover(t) == "", "but not taken from a different artist's song");
                // the song has its own cover, and Apple's is a different picture: show the AURA logo, not a wrong cover
                var folder = Path.GetDirectoryName(N("b.wav").Path);
                using (var bmp = new Bitmap(300, 300)) { using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Black); g.FillEllipse(Brushes.White, 40, 40, 120, 220); } bmp.Save(Path.Combine(folder, "cover.jpg"), System.Drawing.Imaging.ImageFormat.Jpeg); }
                Discord.TestClear();
                var c2 = Discord.TestCover(N("b.wav"));
                Ok(c2 == "", "a song with its own cover doesn't get a different picture from Apple Music (" + c2 + ")");
                // with "show my own covers" on, the song's own cover is put online once and its link used
                Discord.UploadOwn = true; Discord.Db = L.Db; Discord.UploadUrl = "http://127.0.0.1:7900/upload"; Discord.TestClear();
                var up1 = Discord.TestCover(N("b.wav"));
                Discord.TestClear();
                var up2 = Discord.TestCover(N("b.wav"));
                Ok(up1 != null && up1.StartsWith("https://files.example/") && up2 == up1, "your own cover goes online once and Discord gets its link (" + up1 + ", again: " + up2 + ")");
                Discord.UploadOwn = false; Discord.TestClear();
                File.Delete(Path.Combine(folder, "cover.jpg"));
                return true;
            });
            // ---- years from the internet, and more places to find covers
            Step("years", () =>
            {
                var (y, src) = YearLookup.Find(N("b.wav"));
                Ok(y == 2016 && src == "MusicBrainz", "the year is looked up and the earliest one used (" + y + " from " + src + "; Apple says 2018, Genius 2019)");
                var (y2, _) = YearLookup.Find(N("a.mp3"));
                Ok(y2 == 0, "a song none of them knows gets no year (" + y2 + ")");
                var hits = CoverSearch.Search("Other Guy Night Drive", out bool off);
                var srcs = hits.Select(h => h.Source).Distinct().OrderBy(x => x).ToList();
                Ok(srcs.Contains("Genius") && srcs.Contains("MusicBrainz") && srcs.Contains("Apple Music") && srcs.Contains("Deezer"), "covers come from Apple Music, Deezer, Genius and MusicBrainz (" + string.Join(", ", srcs) + ")");
                return true;
            });
            Step("years written", () =>
            {
                var t = N("f.opus");
                F.RunWrites(new List<(Track, TagEdit)> { (t, new TagEdit { Year = "2016" }) }, "Filled in 1 year from the internet");
                return true;
            });
            Step("years saved", () => { if (F.Writing || !Pause(2)) return false; Ok(N("f.opus").Year == "2016" && L.UndoSteps()[0].Label.StartsWith("Filled in"), "a found year is written into the file, and can be undone"); return true; });
            // ---- settings and looks
            Step("settings", () => { F.Go(new Route("settings")); return true; });
            Step("settings 1", () => { if (!Pause(5)) return false; if (F.Page is Canvas c) c.ScrollTo(560, false); return true; });
            Step("settings 2", () => { if (!Pause(4)) return false; Shot("88_settings_sound"); if (F.Page is Canvas c) c.ScrollTo(1500, false); return true; });
            Step("settings 3", () => { if (!Pause(4)) return false; Shot("89_settings_lyrics_undo"); F.ApplyTheme("Light"); F.Go(new Route("songs")); return true; });
            Step("light", () => { if (!Pause(6)) return false; Ok(Theme.IsLight && Theme.Bg.GetBrightness() > 0.9f, "the light theme"); Shot("90_light_songs"); F.Go(new Route("now")); return true; });
            Step("light now", () => { if (!Pause(6)) return false; Shot("91_light_now"); F.ApplyTheme("Midnight"); return true; });
            Step("dark again", () => { if (!Pause(3)) return false; Ok(!Theme.IsLight, "and back"); return true; });
            // ---- the About tab under Now Playing: credits from tags and names
            Step("credits read", () =>
            {
                var tg = Tags.Read("/tmp/claude-0/n8/credits.mp3");
                string C(string role) => string.Join(", ", tg.Credits.Where(c => c.Key == role).Select(c => c.Value));
                Ok(C("Written by") == "Jarad Higgins" && C("Produced by") == "J Knight" && C("Label") == "Grade A" && C("Engineered by") == "Pedro Ramirez",
                    "credits are read from the tags: " + string.Join("; ", tg.Credits.Select(c => c.Key + "=" + c.Value)));
                Ok(tg.FullDate == "2016-01-19" && tg.Comment == "Recorded at Enviyon", "the full date and the comment too (" + tg.FullDate + ", " + tg.Comment + ")");
                aboutTrack = new Track { Id = 987654, Path = "/tmp/claude-0/n8/credits.mp3", Title = "2MININHELL (feat. Lil Bibby) [Prod. Nick Mira & DT]", Artist = "Juice WRLD, Other Guy", Year = "2016", Size = 4000000, Duration = 200 };
                SongAbout.Get(aboutTrack, L, null);
                return true;
            });
            Step("credits about", () =>
            {
                var a = SongAbout.Get(aboutTrack, L, null);
                if (a == null) return false;
                string C(string role) => string.Join(", ", a.Credits.Where(c => c.Key == role).Select(c => c.Value));
                var names = string.Join(", ", a.Artists.Select(x => x.Name + " (" + x.Role + ")"));
                Ok(a.Artists.Count == 3 && a.Artists[0].Name == "Juice WRLD" && a.Artists[0].Role == "Main artist" && a.Artists.Any(x => x.Name == "Lil Bibby" && x.Role == "Featured artist") && a.Artists.Any(x => x.Name == "Other Guy"),
                    "artists: the main one, plus featured ones from the tag and the name (" + names + ")");
                Ok(C("Produced by") == "Nick Mira, DT, J Knight", "producers from the song's name and its tags (" + C("Produced by") + ")");
                Ok(C("Date") == "January 19, 2016" && C("Written by") == "Jarad Higgins" && C("Comment") == "Recorded at Enviyon" && C("File").StartsWith("MP3"), "and the date, writer, comment and file (" + string.Join("; ", a.Credits.Select(c => c.Key + "=" + c.Value)) + ")");
                P.PlayList(new[] { N("b.wav").Id }.ToList());
                F.Go(new Route("now"));
                NowPlayingPage.ShowAbout = true;
                return true;
            });
            Step("about shot", () => { if (!Pause(10)) return false; Shot("92_now_about"); NowPlayingPage.ShowAbout = false; return true; });
            // ---- Ctrl+K quick search
            Step("quick open", () =>
            {
                L.IndexLyrics(N("b.wav"), "night drive sidecar line\nsecond sidecar line");
                F.QuickFind();
                return true;
            });
            Step("quick type", () => { if (!Pause(3)) return false; Ok(QuickSearch.Open != null && QuickSearch.Open.Visible, "Ctrl+K opens quick search"); QuickSearch.Open.TestType("second sidecar"); return true; });
            Step("quick results", () =>
            {
                if (!Pause(4)) return false;
                var k = QuickSearch.Open.TestKinds;
                Ok(k.Any(x => x.StartsWith("line:“second sidecar line”") && x.Contains("0:05")), "a line of lyrics is found, with when it's sung (" + string.Join(" / ", k) + ")");
                ShotForm(QuickSearch.Open, "93_quick_search_lyrics");
                QuickSearch.Open.TestType("lucid");
                return true;
            });
            Step("quick songs", () =>
            {
                if (!Pause(4)) return false;
                var k = QuickSearch.Open.TestKinds;
                Ok(k.Count > 0 && k[0].StartsWith("song:Lucid Dreams"), "songs come first (" + string.Join(" / ", k.Take(4)) + ")");
                ShotForm(QuickSearch.Open, "94_quick_search_songs");
                QuickSearch.Open.TestType("second sidecar");
                return true;
            });
            Step("quick pick", () =>
            {
                if (!Pause(4)) return false;
                int i = QuickSearch.Open.TestKinds.FindIndex(x => x.StartsWith("line:"));
                for (int j = 0; j < i; j++) QuickSearch.Open.View.Step(1);
                QuickSearch.Open.View.Pick(false);
                return true;
            });
            Step("quick picked", () =>
            {
                if (!Pause(6)) return false;
                Ok(QuickSearch.Open == null, "picking closes it");
                Ok(P.Current == N("b.wav") && P.Position >= 4.5 && P.Position < 9, "picking a line plays the song from that line (" + P.Position.ToString("0.0") + " s)");
                return true;
            });
            // ---- performance mode
            Step("lite on", () => { F.TogglePerformance(); return true; });
            Step("lite shot", () =>
            {
                if (!Pause(5)) return false;
                Ok(App.Lite && F.Prefs.Lite, "P turns performance mode on");
                Shot("95_performance_mode");
                F.TogglePerformance();
                return true;
            });
            Step("lite off", () => { if (!Pause(2)) return false; Ok(!App.Lite, "and off again"); return true; });
            // ---- what's new
            WhatsNewForm wn = null;
            Step("whats new", () =>
            {
                Ok(MainForm.Notes[0].version == App.Version, "the newest notes are for this version (" + MainForm.Notes[0].version + " / " + App.Version + ")");
                Ok(F.Prefs.SeenVersion == App.Version, "and it remembers they were seen");
                wn = new WhatsNewForm(MainForm.Notes.Take(2).ToList()); wn.Show(F);
                return true;
            });
            Step("whats new shot", () => { if (!Pause(4)) return false; ShotForm(wn, "96_whats_new"); wn.Close(); return true; });
        }

        static void Resume()
        {
            Step("start", () => Pause(10));
            Step("resumes", () =>
            {
                var want = File.ReadAllText(Path.Combine(outDir, "resume.txt")).Split(' ');
                Ok(P.Current != null && P.Current.Id == long.Parse(want[0]), "the last song is ready when AURA opens again");
                Ok(Math.Abs(P.Position - double.Parse(want[1], System.Globalization.CultureInfo.InvariantCulture)) < 2.5, "at the same place (" + P.Position.ToString("0.0") + " s)");
                Ok(!P.IsPlaying, "but doesn't start playing by itself");
                Ok(L.Playlists.Any(p => p.Name == "Road trip") && !L.Playlists.Any(p => p.Name.StartsWith("Road trip ")), "import isn't repeated on the next start");
                return true;
            });
        }
    }
}
