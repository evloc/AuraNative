using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Aura
{
    // A mix AURA makes by itself from how you listen. They're the same all day and change the next day.
    sealed class Mix
    {
        public string Key, Name, Blurb;
        public List<Track> Songs = new List<Track>();
        public Color A, B;              // the two colors of its cover
    }

    static class Mixes
    {
        public const int Size = 50;

        static List<Mix> last; static DateTime lastDay; static List<Track> lastTracks; static int lastPlays = -1, lastFavs = -1, lastAt;

        // the mixes for today; worked out once and kept while nothing important changes
        public static List<Mix> Today(Library lib, Func<Track, double> bpm)
        {
            int plays = 0, favs = 0;
            foreach (var t in lib.Tracks) { plays += t.Plays; if (t.Fav) favs++; }
            var day = DateTime.Today;
            // a new play doesn't reshuffle what's on screen right away: at most every 10 minutes
            bool stale = last == null || day != lastDay || !ReferenceEquals(lastTracks, lib.Tracks) || favs != lastFavs
                || (plays != lastPlays && unchecked(Environment.TickCount - lastAt) > 600000);
            if (!stale) return last;
            last = Make(lib.Tracks, bpm, day, Library.Now);
            lastDay = day; lastTracks = lib.Tracks; lastPlays = plays; lastFavs = favs; lastAt = Environment.TickCount;
            return last;
        }

        public static Mix Find(Library lib, Func<Track, double> bpm, string key) => Today(lib, bpm).FirstOrDefault(m => m.Key == key);

        public static void Forget() { last = null; }

        // a song worth putting in a mix: not a short snippet
        static bool Ok(Track t) => t.Duration <= 0 || t.Duration >= 60;

        // one song per version group (the most played one), so a mix isn't five takes of the same song
        static List<Track> OnePerSong(IEnumerable<Track> list)
        {
            var seen = new HashSet<string>();
            var res = new List<Track>();
            foreach (var t in list)
            {
                var k = Library.VersionKey(t);
                if (k.Length == 0 || seen.Add(k)) res.Add(t);
            }
            return res;
        }

        static List<Track> Shuffled(IEnumerable<Track> list, Random r) => list.Select(t => (t, k: r.Next())).OrderBy(x => x.k).Select(x => x.t).ToList();

        public static List<Mix> Make(List<Track> tracks, Func<Track, double> bpm, DateTime day, double now)
        {
            var mixes = new List<Mix>();
            if (tracks.Count < 20) return mixes;
            int seed = day.Year * 400 + day.DayOfYear;
            const double Day = 86400;
            var pool = tracks.Where(Ok).ToList();
            // the most played version first, so OnePerSong keeps that one
            var byPlays = pool.OrderByDescending(t => t.Plays).ThenByDescending(t => t.Fav).ThenBy(t => t.Id).ToList();

            // ---- Daily Mix: songs you love, and songs like them
            {
                var r = new Random(seed);
                var loved = OnePerSong(byPlays.Where(t => t.Fav || t.Plays >= 2 || t.Rating >= 4)).Take(60).ToList();
                if (loved.Count >= 6)
                {
                    var picks = Shuffled(loved, r).Take(20).ToList();
                    var albums = new HashSet<string>(picks.Select(t => t.AlbumKey));
                    var eras = new HashSet<string>(picks.Where(t => t.Era.Length > 0).Select(t => t.Era.ToLowerInvariant()));
                    var tempos = bpm == null ? new List<double>() : picks.Select(bpm).Where(b => b > 0).ToList();
                    var taken = new HashSet<string>(picks.Select(Library.VersionKey));
                    double Like(Track t)
                    {
                        double s = 0;
                        if (albums.Contains(t.AlbumKey)) s += 2;
                        if (t.Era.Length > 0 && eras.Contains(t.Era.ToLowerInvariant())) s += 2;
                        if (tempos.Count > 0) { double b = bpm(t); if (b > 0 && tempos.Any(x => Math.Abs(x - b) / x < 0.05)) s += 1; }
                        if (t.Fav) s += 1;
                        return s + r.NextDouble() * 1.5;
                    }
                    var more = OnePerSong(byPlays.Where(t => !taken.Contains(Library.VersionKey(t))))
                        .Select(t => (t, s: Like(t))).OrderByDescending(x => x.s).Take(Size - picks.Count).Select(x => x.t);
                    var songs = Shuffled(picks.Concat(more), r);
                    mixes.Add(new Mix { Key = "daily", Name = "Daily Mix", Blurb = "Your favorites and songs like them. New every day", Songs = songs, A = Color.FromArgb(30, 130, 255), B = Color.FromArgb(120, 60, 255) });
                }
            }

            // ---- Forgotten favorites: songs you played a lot, but not lately
            {
                var r = new Random(seed + 1);
                var old = OnePerSong(byPlays.Where(t => (t.Fav || t.Plays >= 3) && t.LastPlayed > 0 && now - t.LastPlayed > 21 * Day)).Take(80).ToList();
                if (old.Count >= 8)
                    mixes.Add(new Mix { Key = "forgotten", Name = "Forgotten favorites", Blurb = "Songs you loved that you haven't played in a while", Songs = Shuffled(old, r).Take(Size).ToList(), A = Color.FromArgb(255, 120, 60), B = Color.FromArgb(220, 40, 110) });
            }

            // ---- Never played
            {
                var r = new Random(seed + 2);
                var fresh = OnePerSong(Shuffled(pool.Where(t => t.Plays == 0), r));
                // songs added lately come first
                var newer = fresh.Where(t => now - t.Added < 30 * Day).Take(15).ToList();
                var songs = newer.Concat(fresh.Where(t => !newer.Contains(t))).Take(Size).ToList();
                if (songs.Count >= 8)
                    mixes.Add(new Mix { Key = "fresh", Name = "Never played", Blurb = "Songs in your library you haven't heard in AURA yet", Songs = songs, A = Color.FromArgb(20, 190, 150), B = Color.FromArgb(20, 110, 200) });
            }

            // ---- by tempo: the quickest and the slowest quarter of your songs
            if (bpm != null)
            {
                var timed = pool.Select(t => (t, b: bpm(t))).Where(x => x.b > 0).ToList();
                if (timed.Count >= 40)
                {
                    var sorted = timed.Select(x => x.b).OrderBy(b => b).ToList();
                    double low = sorted[sorted.Count / 4], high = sorted[sorted.Count * 3 / 4];
                    var r = new Random(seed + 3);
                    var fast = OnePerSong(Shuffled(timed.Where(x => x.b >= high).Select(x => x.t), r)).Take(Size).ToList();
                    if (fast.Count >= 8)
                        mixes.Add(new Mix { Key = "fast", Name = "High energy", Blurb = "Your fastest songs, " + Math.Round(high) + " BPM and up", Songs = fast, A = Color.FromArgb(255, 60, 80), B = Color.FromArgb(255, 170, 40) });
                    var slow = OnePerSong(Shuffled(timed.Where(x => x.b <= low).Select(x => x.t), r)).Take(Size).ToList();
                    if (slow.Count >= 8)
                        mixes.Add(new Mix { Key = "slow", Name = "Laid back", Blurb = "Your slowest songs, " + Math.Round(low) + " BPM and under", Songs = slow, A = Color.FromArgb(90, 80, 220), B = Color.FromArgb(40, 170, 210) });
                }
            }

            // ---- Deep cuts: songs you've only played once or twice
            {
                var r = new Random(seed + 4);
                var deep = OnePerSong(Shuffled(pool.Where(t => t.Plays >= 1 && t.Plays <= 2 && !t.Fav), r)).Take(Size).ToList();
                if (deep.Count >= 8)
                    mixes.Add(new Mix { Key = "deep", Name = "Deep cuts", Blurb = "Songs you've only played once or twice", Songs = deep, A = Color.FromArgb(160, 60, 230), B = Color.FromArgb(240, 80, 170) });
            }
            return mixes;
        }

        // the cover of a mix: its two colors, a soft light, and its name
        public static void DrawCover(System.Drawing.Graphics g, Mix m, RectangleF r, float rad, bool big = false)
        {
            var st = g.Save();
            using (var clip = Theme.Round(r, rad)) g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(r, m.A, m.B, 45f)) g.FillRectangle(b, r);
            // a soft light in the top corner, and the first cover in the mix faded into the bottom
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                var lr = new RectangleF(r.X - r.Width * 0.35f, r.Y - r.Height * 0.45f, r.Width * 1.1f, r.Height * 1.1f);
                path.AddEllipse(lr);
                using (var pb = new System.Drawing.Drawing2D.PathGradientBrush(path) { CenterColor = Color.FromArgb(90, 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) } })
                    g.FillEllipse(pb, lr);
            }
            var cover = m.Songs.FirstOrDefault(t => t.HasArt);
            var img = cover == null ? null : Art.Get(cover);
            if (img != null)
            {
                float s = r.Width * 0.46f;
                var ir = new RectangleF(r.Right - s - r.Width * 0.08f, r.Y + r.Width * 0.08f, s, s);
                using (var sh = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillRectangle(sh, ir.X + 3, ir.Y + 5, ir.Width, ir.Height);
                Theme.Image(g, img, ir, r.Width * 0.03f);
            }
            else
            {
                float s = r.Width * 0.26f;
                Icons.Draw(g, "note", new RectangleF(r.Right - s - r.Width * 0.12f, r.Y + r.Width * 0.12f, s, s), Color.FromArgb(150, 255, 255, 255));
            }
            using (var shade = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(r.X, r.Y + r.Height * 0.45f, r.Width, r.Height * 0.55f + 1), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(110, 0, 0, 0), 90f))
                g.FillRectangle(shade, r.X, r.Y + r.Height * 0.45f + 1, r.Width, r.Height * 0.55f);
            float pad = r.Width * 0.08f;
            var f = Theme.Font(Math.Max(13, r.Width / Theme.S * (big ? 0.11f : 0.115f)), System.Drawing.FontStyle.Bold);
            Theme.Write(g, m.Name, f, Color.White, new RectangleF(r.X + pad, r.Bottom - pad - r.Height * 0.34f, r.Width - pad * 2, r.Height * 0.34f), Theme.BottomLeft);
            Theme.Write(g, "MIX", Theme.Font(Math.Max(9, r.Width / Theme.S * 0.05f), System.Drawing.FontStyle.Bold), Color.FromArgb(220, 255, 255, 255), new RectangleF(r.X + pad, r.Y + pad, r.Width / 2, r.Height * 0.12f));
            g.Restore(st);
        }
    }
}
