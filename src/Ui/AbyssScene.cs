using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Aura
{
    // What the full screen draws with. The graphics-card version (Wpf/Stage) and the older drawing
    // (FullLyrics) each give one of these, so both show exactly the same picture.
    interface IPaint
    {
        void Rect(float x, float y, float w, float h, Color c);
        void Ellipse(float cx, float cy, float rx, float ry, Color c);
        // an ellipse filled from the middle (stop 0) out to its edge (stop 1)
        void Radial(float cx, float cy, float rx, float ry, Color[] colors, float[] stops);
        // half an ellipse's outline around (0, 0): the near half (bottom) or the far half (top), colored from left to right
        void HalfRing(float rx, float ry, bool front, float width, Color left, Color right);
        void Line(float x1, float y1, float x2, float y2, float width, Color c);
        void Loop(PointF[] pts, float width, Color c);
        void Box(RectangleF r, float radius, Color top, Color bottom, Color border);
        void Picture(Bitmap b, RectangleF r, float radius);
        void Text(string s, float px, bool bold, Color c, RectangleF r, int align);     // align: 0 left, 1 middle, 2 right
        float Measure(string s, float px, bool bold);
        void Icon(string name, RectangleF r, Color c);
        // from here on, (x, y) is drawn at (x*m11 + y*m21 + dx, x*m12 + y*m22 + dy) of what was there before
        void Push(float m11, float m12, float m21, float m22, float dx, float dy);
        void Pop();
    }

    // The full screen, made after Abyss: a black hole in the middle with a glowing ring of dust in the
    // cover's colors, stars flying toward you, the cover on a tilted card, the line being sung over the
    // hole, the queue leaning in on the left, and a small player bar with round buttons under it.
    // Everything moves a little with the mouse and with the music.
    sealed class AbyssScene
    {
        readonly IShell shell;
        readonly Action close;
        readonly Action<Action> post;
        public float W = 1920, H = 1080;
        double time;
        public bool HideUi, NoQueue, NoLyrics;
        public int Grains = 1100, Lanes = 11;       // fewer for the older drawing, which is slower

        public AbyssScene(IShell shell, Action close, Action<Action> post)
        {
            this.shell = shell; this.close = close; this.post = post;
            var rnd = new Random(11);
            for (int i = 0; i < stars.Length; i++) stars[i] = new Star { X = (float)(rnd.NextDouble() * 2 - 1), Y = (float)(rnd.NextDouble() * 2 - 1), Z = (float)rnd.NextDouble() };
            for (int i = 0; i < dust.Length; i++)
            {
                int zi = rnd.NextDouble() < 0.4 ? 0 : rnd.NextDouble() < 0.55 ? 1 : rnd.NextDouble() < 0.6 ? 2 : 3;
                var z = Zones[zi];
                float r = z[0] + (z[1] - z[0]) * (float)(0.5 + (rnd.NextDouble() - 0.5) * rnd.NextDouble() * 1.9);
                dust[i] = new Grain
                {
                    A = (float)(rnd.NextDouble() * 6.283), R = r, Y = (float)((rnd.NextDouble() - 0.5) * 0.05 * r), S = (float)(Math.Pow(1.2 / r, 1.5) * (0.55 + rnd.NextDouble() * 0.25)),
                    Z = (float)rnd.NextDouble(), Tw = (float)(rnd.NextDouble() * 6.28), Hs = (float)((rnd.NextDouble() - 0.5) * 30),
                    Pi = zi == 0 ? 0 : rnd.NextDouble() < 0.6 ? zi % 3 : rnd.Next(3), Big = rnd.NextDouble() < 0.025,
                };
            }
            for (int i = 0; i < lanes.Length; i++) lanes[i] = (float)rnd.NextDouble();
            SetPal(Cosmos.SpacePal, true);
        }

        // ---------- the song ----------
        Track shown, askedFor; DateTime askedAt;
        StageSong song, loading;
        float songFade = 1, intro;
        public Track Shown => shown;

        public void Dispose() { song?.Dispose(); song = null; }

        void Want(Track t)
        {
            if (t == null || loading?.T == t || song?.T == t) return;
            var small = Art.Get(t);
            if (askedFor != t) { askedFor = t; askedAt = DateTime.Now; }
            if (small == null && !Art.Missing(t) && (DateTime.Now - askedAt).TotalSeconds < 1.5) return;
            loading = StageSong.Make(t, small, (int)Math.Max(256, Math.Min(900, H * 0.2f)), 8, 8, s =>
            {
                if (loading == s) loading = null;
                if (shell.Now.Track != s.T || disposed) { s.Dispose(); return; }
                var old = song; song = s; old?.Dispose();
                SetPal(s.Pal, false);
            }, post, true);
        }
        bool disposed;
        public void Close() { disposed = true; Dispose(); }

        // ---------- colors: three from the cover, eased from song to song ----------
        readonly float[] ph = new float[3], ps = new float[3], pl = new float[3], th = new float[3], ts = new float[3], tl = new float[3];
        void SetPal(Color[] pal, bool now)
        {
            for (int i = 0; i < 3; i++)
            {
                var c = pal[i % pal.Length];
                th[i] = c.GetHue(); ts[i] = Math.Max(0.45f, Math.Min(0.95f, c.GetSaturation())); tl[i] = Math.Max(0.52f, Math.Min(0.72f, c.GetBrightness() + 0.04f));
                if (now) { ph[i] = th[i]; ps[i] = ts[i]; pl[i] = tl[i]; }
            }
        }
        void EasePal(float dt)
        {
            float k = Math.Min(1, dt * 2.5f);
            for (int i = 0; i < 3; i++)
            {
                float dh = ((th[i] - ph[i] + 540) % 360) - 180;
                ph[i] = (ph[i] + dh * k + 360) % 360; ps[i] += (ts[i] - ps[i]) * k; pl[i] += (tl[i] - pl[i]) * k;
            }
        }
        static Color Hsl(float h, float s, float l, float a)
        {
            var c = Theme.FromHsl(h, Math.Max(0, Math.Min(1, s)), Math.Max(0, Math.Min(1, l)));
            return Color.FromArgb(Math.Max(0, Math.Min(255, (int)(a * 255))), c.R, c.G, c.B);
        }
        // the same, rounded a little so the graphics card can reuse its paint
        static Color HslQ(float h, float s, float l, float a)
        {
            h = (float)Math.Round(h / 4) * 4; l = (float)Math.Round(l * 40) / 40; s = (float)Math.Round(s * 20) / 20;
            int ai = Math.Max(0, Math.Min(255, (int)(a * 255))) & ~7;
            var c = Theme.FromHsl(h, Math.Max(0, Math.Min(1, s)), Math.Max(0, Math.Min(1, l)));
            return Color.FromArgb(ai, c.R, c.G, c.B);
        }

        // ---------- the music ----------
        float lvl, avg, pulse, spin;
        double beatT = -1;
        float Loudness(Track t, double pos)
        {
            var s = shell.Sound.Get(t);
            if (s == null || s.Env.Length == 0) return -1;
            int i = (int)(pos * SongSound.Fps);
            if (i < 0 || i >= s.Env.Length) return 0;
            int m = 0; for (int j = Math.Max(0, i - 2); j <= Math.Min(s.Env.Length - 1, i + 2); j++) m = Math.Max(m, s.Env[j]);
            return Math.Max(0, Math.Min(1, (m - 150) / 100f));
        }

        // ---------- stars and dust ----------
        sealed class Star { public float X, Y, Z; }
        sealed class Grain { public float A, R, Y, S, Z, Tw, Hs; public int Pi; public bool Big; }
        readonly Star[] stars = new Star[90];
        readonly Grain[] dust = new Grain[1100];
        static readonly float[][] Zones = { new[] { 1.12f, 1.34f, 1f }, new[] { 1.42f, 1.68f, 0.8f }, new[] { 1.78f, 2.02f, 0.58f }, new[] { 2.12f, 2.42f, 0.36f } };
        readonly float[] lanes = new float[60];
        readonly Random rnd = new Random(5);

        // ---------- the mouse ----------
        float mx = -1, my = -1, sx, sy;
        sealed class Spot { public RectangleF R; public string Id, Tip; public Action Click; public Action<float> Drag; }
        List<Spot> spots = new List<Spot>(), building = new List<Spot>();
        string hover, pressed;
        public string Tip { get; private set; }
        public bool OverSomething => hover != null;

        void Add(string id, RectangleF r, Action click, string tip = null, Action<float> drag = null) => building.Add(new Spot { Id = id, R = r, Click = click, Tip = tip, Drag = drag });
        Spot At(float x, float y) { for (int i = spots.Count - 1; i >= 0; i--) if (spots[i].R.Contains(x, y)) return spots[i]; return null; }
        Spot ById(string id) => id == null ? null : spots.FirstOrDefault(s => s.Id == id);

        public void MouseMove(float x, float y)
        {
            mx = x; my = y;
            var p = ById(pressed);
            if (p?.Drag != null) { p.Drag(x); return; }
            var s = At(x, y);
            hover = s?.Id; Tip = s?.Tip;
        }
        public bool MouseDown(float x, float y)
        {
            var s = At(x, y);
            if (s == null) return false;
            pressed = s.Id;
            s.Drag?.Invoke(x);
            return true;
        }
        public void MouseUp(float x, float y)
        {
            var p = ById(pressed); pressed = null;
            if (p != null && p.Drag == null && p.Click != null && p.R.Contains(x, y)) p.Click();
        }
#if TESTHOOKS
        public bool Press(string id) { var s = ById(id); if (s == null) return false; s.Click?.Invoke(); return true; }
        public string[] SpotIds => spots.Select(x => x.Id).ToArray();
#endif
        public void Wheel(int delta) { shell.Player.Volume += delta > 0 ? 5 : -5; }
        public void Leave() { mx = my = -1; hover = null; Tip = null; }

        // ---------- each frame ----------
        public void Step(float dt)
        {
            time += dt;
            var P = shell.Now;
            var t = P.Track;
            double pos = P.Pos;
            if (t != shown)
            {
                shown = t; songFade = 0;
                lyr = t == null ? null : P.Lyrics;
                lineNow = -2; lineFade = 0;
                if (t != null && t.Id > 0) shell.Sound.Want(t);
            }
            Want(t);
            // lyrics found or timed while it's open show up
            if (t != null && (int)time != lyrCheck) { lyrCheck = (int)time; var l = P.Lyrics; if (l != lyr) { lyr = l; lineNow = -2; } }
            songFade +=(1 - songFade) * FrameClock.Ease(dt, 3);
            intro = Math.Min(1, intro + dt * 1.8f);
            EasePal(dt);

            // loudness, and a kick on the beat
            float loud = t == null ? 0 : Loudness(t, pos);
            if (loud < 0) loud = P.Playing ? (float)Math.Max(0, 0.34 + 0.3 * Math.Sin(time * 2.1) + 0.22 * Math.Sin(time * 3.9)) * 0.8f : 0;
            if (!P.Playing) loud = 0;
            float k60 = Math.Min(1, dt * 60);
            avg += (loud - avg) * 0.04f * k60; lvl += (loud - lvl) * Math.Min(1, 0.3f * k60);
            if (P.Playing && loud > avg * 1.22f && loud > 0.28f && time - beatT > 0.2) { beatT = time; pulse = 1; }
            pulse *= (float)Math.Pow(0.04, dt);
            float L = Math.Min(1.3f, lvl * 1.5f);
            spin += dt * (0.25f + L * 0.8f);

            // the mouse leans everything a little
            float tx = mx < 0 ? 0 : mx / Math.Max(1, W) - 0.5f, ty = my < 0 ? 0 : my / Math.Max(1, H) - 0.5f;
            sx += (tx - sx) * Math.Min(1, 0.08f * k60); sy += (ty - sy) * Math.Min(1, 0.08f * k60);

            // stars fly toward you
            float sp = (0.0016f + lvl * 0.012f + (P.Playing ? 0.002f : 0)) * k60;
            foreach (var s in stars)
            {
                s.Z -= sp;
                if (s.Z <= 0.02f) { s.X = (float)(rnd.NextDouble() * 2 - 1); s.Y = (float)(rnd.NextDouble() * 2 - 1); s.Z = 1; }
            }
            StepLyrics(pos, dt);
        }

        // ---------- lyrics: just the line being sung ----------
        Lyrics lyr;
        Lyrics plainFor; List<LyricLine> plainLines = new List<LyricLine>();
        // the lines to show: timed ones, or the plain lyrics' lines
        List<LyricLine> Lines()
        {
            if (lyr == null) return plainLines = new List<LyricLine>();
            if (lyr.Timed) return lyr.Lines;
            if (plainFor != lyr)
            {
                plainFor = lyr;
                plainLines = Lyrics.NormLines(lyr.Plain).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !(x.StartsWith("[") && x.EndsWith("]")))
                    .Select(x => new LyricLine { T = 0, Text = x }).ToList();
            }
            return plainLines;
        }
        int lyrCheck = -1;
        int lineNow = -2, lineOld = -1;
        float lineFade;
        void StepLyrics(double pos, float dt)
        {
            int at = -1;
            var lines = Lines();
            if (lyr != null && lyr.Timed)
                for (int i = 0; i < lines.Count; i++) { if (lines[i].T <= pos + 0.15) at = i; else break; }
            else if (lines.Count > 0)
            {
                // lyrics without times: move through them over the length of the song
                double d = shell.Now.Duration;
                double k = d > 40 ? (pos - 8) / (d - 30) : d > 0 ? pos / d : 0;
                at = k < 0 ? -1 : Math.Min(lines.Count - 1, (int)(k * lines.Count));
            }
            if (at >= 0 && lines[at].Text.Trim().Length == 0) at = -1;
            if (at != lineNow) { lineOld = lineNow; lineNow = at; lineFade = 0; }
#if TESTHOOKS
            if (Environment.GetEnvironmentVariable("AURA_TEST_TRACE") != null && (int)(time * 2) % 4 == 0) Console.WriteLine("    lyrics: " + (lyr == null ? "none" : lyr.Timed ? lyr.Lines.Count + " lines" : "plain") + ", at " + pos.ToString("0.0") + " line " + lineNow);
#endif
            lineFade = Math.Min(1, lineFade + dt * 4);
        }

        // ---------- drawing ----------
        public void Draw(IPaint p)
        {
            building = new List<Spot>();
            var P = shell.Now;
            var t = P.Track;
            double pos = P.Pos;
            bool lite = App.Lite;
            float u = Math.Max(0.5f, H / 1080f);
            float L = Math.Min(1.3f, lvl * 1.5f);
            float hue = ph[0];
            float R = H * 0.18f;
            float cx = W / 2 - sx * 26 * u, cy = H * 0.5f - sy * 18 * u;

            // the dark, with two slow clouds of color and a glow around the middle
            p.Rect(0, 0, W, H, Color.FromArgb(4, 3, 7));
            for (int k = 0; k < 2; k++)
            {
                float bx = W * (0.5f + 0.4f * (float)Math.Sin(time * 0.13 * (k + 1) + k * 2)), by = H * (0.5f + 0.36f * (float)Math.Cos(time * 0.11 * (k + 2) + k));
                float rad = Math.Min(W, H) * (0.55f + lvl * 0.4f) * (1 + k * 0.06f);
                var c = Hsl(hue + k * 180, 0.85f, 0.55f, 0.09f + lvl * 0.2f);
                p.Radial(bx, by, rad, rad, new[] { c, Color.FromArgb(0, c) }, new[] { 0f, 1f });
            }
            {
                float rad = (300 + lvl * 160) * u * 1.15f;
                var c = Hsl(hue, 0.9f, 0.6f, 0.07f + lvl * 0.16f);
                p.Radial(cx, cy, rad, rad, new[] { c, c, Color.FromArgb(0, c) }, new[] { 0f, 60 * u / rad, 1f });
            }

            // stars streaking out of the middle
            {
                float scx = W / 2 - sx * 60 * u, scy = H / 2 - sy * 40 * u, F = Math.Max(W, H) * 0.5f * 0.35f;
                float sp = 0.0016f + lvl * 0.012f + (P.Playing ? 0.002f : 0);
                int n = lite ? 40 : stars.Length;
                for (int i = 0; i < n; i++)
                {
                    var s = stars[i];
                    float oz = s.Z + sp * 1.6f;
                    float px = scx + s.X / s.Z * F, py = scy + s.Y / s.Z * F, ox = scx + s.X / oz * F, oy = scy + s.Y / oz * F;
                    if (px < 0 || px > W || py < 0 || py > H) { s.Z = 1; s.X = (float)(rnd.NextDouble() * 2 - 1); s.Y = (float)(rnd.NextDouble() * 2 - 1); continue; }
                    float a = Math.Min(1, (1 - s.Z) * 1.4f);
                    p.Line(ox, oy, px, py, ((1 - s.Z) * 2.4f + 0.3f) * 1.15f * u, HslQ(hue + s.X * 60, 0.7f, 0.85f, a));
                }
            }

            // the black hole: the far half of the ring, the hole, then the near half
            float tilt = -0.2f, cs = (float)Math.Cos(tilt), sn = (float)Math.Sin(tilt);
            p.Push(cs, sn, -sn, cs, cx, cy);
            Ring(p, R, L, false, lite);
            p.Pop();
            Hole(p, cx, cy, R, L, hue, lite);
            p.Push(cs, sn, -sn, cs, cx, cy);
            Ring(p, R, L, true, lite);
            p.Pop();

            if (t == null)
            {
                p.Text("Nothing playing", 30 * u, true, Color.FromArgb(220, 255, 255, 255), new RectangleF(0, cy + R * 1.2f, W, 50 * u), 1);
                Controls(p, u, null, pos, hue);
                Finish(p);
                return;
            }

            if (!NoLyrics) DrawLyrics(p, cx + R * 0.74f, cy + R * 0.3f, R * 1.95f, H * 0.034f, hue, pos);
            Card(p, t, cx - R * 0.63f, cy + R * 0.53f, R, u, hue);
            if (!NoQueue) Queue(p, t, u);
            Controls(p, u, t, pos, hue);
            Finish(p);
        }

        void Finish(IPaint p)
        {
            if (intro < 1) p.Rect(0, 0, W, H, Color.FromArgb((int)(255 * (1 - intro) * (1 - intro)), 0, 0, 0));
            spots = building;
        }

        // one half of the ring of dust: glowing gas, bands with gaps, and grains (brighter on the side spinning toward you)
        void Ring(IPaint p, float R, float L, bool front, bool lite)
        {
            const float flat = 0.22f;
            float h0 = ph[0];
            if (!front)
            {
                float gr = R * 2.8f;
                var a = Hsl(h0, 0.9f, 0.7f, 0.22f + L * 0.25f); var b = Hsl(h0 + 15, 0.85f, 0.55f, 0.12f + L * 0.12f);
                p.Radial(0, 0, gr, gr * flat, new[] { Color.FromArgb(0, a), a, b, Color.FromArgb(0, b) }, new[] { 0.3f, 0.4f, 0.61f, 1f });
            }
            int per = lite ? 3 : Lanes, li = 0;
            for (int zi = 0; zi < Zones.Length; zi++)
            {
                var z = Zones[zi];
                for (int i = 0; i < per; i++, li++)
                {
                    float f = per == 1 ? 0.5f : i / (float)(per - 1), edge = (float)Math.Sin(f * Math.PI), rr = R * (z[0] + (z[1] - z[0]) * f) * (1 + pulse * 0.03f), seed = lanes[li % lanes.Length];
                    float bse = z[2] * (0.1f + 0.2f * seed) * (0.35f + 0.65f * edge) * (0.65f + L * 0.55f) * (front ? 1 : 0.7f) * (lite ? 2f : 0.85f);
                    int c = zi % 3;
                    float lt = pl[c] + 0.12f - zi * 0.06f;
                    p.HalfRing(rr, rr * flat, front, R * (z[1] - z[0]) / per * 1.6f * (1 + L * 0.3f), HslQ(ph[c], ps[c], lt, Math.Min(0.9f, bse * 1.7f)), HslQ(ph[c], ps[c], lt, Math.Min(0.9f, bse * 0.3f)));
                }
            }
            if (lite) return;
            float u = Math.Max(0.5f, H / 1080f);
            for (int gi = 0; gi < Math.Min(Grains, dust.Length); gi++)
            {
                var g = dust[gi];
                float a = g.A + spin * g.S, s = (float)Math.Sin(a), c = (float)Math.Cos(a);
                if (front ? s < 0 : s >= 0) continue;
                float rr = R * g.R * (1 + pulse * 0.04f), x = c * rr, y = s * rr * flat + g.Y * R;
                float dop = 1 + 0.55f * -c, heat = Math.Max(0, 1 - (g.R - 1.2f) / 1.6f), tw = 0.75f + 0.25f * (float)Math.Sin(time * 2 + g.Tw);
                float al = Math.Min(1, (0.18f + 0.75f * heat) * dop * tw * (0.55f + L * 0.6f) * (front ? 1 : 0.7f));
                int pi = g.Pi % 3;
                var col = HslQ(ph[pi] + g.Hs * 0.3f, ps[pi] * (1 - heat * 0.45f), Math.Min(0.96f, pl[pi] + heat * 0.25f + g.Z * 0.08f), al);
                float sz = (g.Big ? 2.6f : 0.8f + g.Z * 1.4f) * (1 + L * 0.35f) * u;
                p.Rect(x - sz / 2, y - sz / 2, sz * 1.6f, sz, col);
            }
        }

        // the hole: a halo that swells on the beat, black, a little shading, a bright edge, and an outline that moves with the music
        void Hole(IPaint p, float cx, float cy, float R, float L, float h, bool lite)
        {
            float u = Math.Max(0.5f, H / 1080f);
            float hr = R + (28 + L * 45 + pulse * 30) * u;
            var hc = Hsl(h, 0.9f, 0.62f, Math.Min(1, 0.4f + L * 0.25f + pulse * 0.2f));
            p.Radial(cx, cy, hr, hr, new[] { hc, hc, Hsl(h, 0.9f, 0.6f, 0.1f + L * 0.08f), Color.FromArgb(0, hc) }, new[] { 0f, R / hr, R / hr + (1 - R / hr) * 0.3f, 1f });
            p.Ellipse(cx, cy, R, R, Color.FromArgb(2, 2, 4));
            var sh = Color.FromArgb(46, 40, 40, 60);
            p.Radial(cx - R * 0.35f, cy - R * 0.4f, R * 0.6f, R * 0.6f, new[] { sh, Color.FromArgb(0, sh) }, new[] { 0.15f, 1f });
            p.Radial(cx, cy, R * 1.015f, R * 1.015f,
                new[] { Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), Hsl(h, 0.85f, 0.55f, 0.2f + L * 0.25f), Hsl(h, 0.95f, 0.85f, 0.95f) },
                new[] { 0f, 0.887f, 0.972f, 1f });
            int seg = lite ? 90 : 180;
            var pts = new PointF[seg];
            var echo = new PointF[seg];
            bool playing = shell.Now.Playing;
            float rot = (float)(time * 0.15);
            for (int i = 0; i < seg; i++)
            {
                float f = i / (float)seg, ang = f * 6.283f + rot;
                float v = lite ? 0 : lvl * (0.55f + 0.45f * (float)Math.Sin(f * 6.283 * 5 + time * 1.7)) * (0.7f + 0.3f * (float)Math.Sin(f * 6.283 * 9 - time * 1.1));
                v = Math.Min(0.9f, v * 0.8f);
                float r = R * (1.02f + v * 0.06f * (playing ? 1 : 0.3f) + pulse * 0.02f);
                pts[i] = new PointF(cx + (float)Math.Cos(ang) * r, cy + (float)Math.Sin(ang) * r);
                float e = 1.05f + L * 0.05f;
                echo[i] = new PointF(cx + (pts[i].X - cx) * e, cy + (pts[i].Y - cy) * e);
            }
            float lw = (2.4f + L * 2.5f + pulse * 2) * u;
            if (!lite)
            {
                p.Loop(pts, lw + (12 + L * 20 + pulse * 18) * u, Hsl(h, 1, 0.65f, 0.05f));
                p.Loop(pts, lw + (5 + L * 9 + pulse * 8) * u, Hsl(h, 1, 0.65f, 0.12f));
            }
            p.Loop(pts, lw, Hsl(h, 0.95f, 0.75f, Math.Min(1, 0.75f + L * 0.25f)));
            p.Loop(pts, 1 * u, Hsl(h, 1, 0.94f, 0.95f));
            if (!lite) p.Loop(echo, 1.2f * u, Hsl(h + 20, 0.9f, 0.7f, Math.Min(1, 0.18f + L * 0.3f)));
        }

        // the line being sung, word by word when the song has word timings
        void DrawLyrics(IPaint p, float cx, float cy, float maxW, float px, float hue, double pos)
        {
            var lines = Lines();
            if (lines.Count == 0) return;
            float ease = 1 - (1 - lineFade) * (1 - lineFade);
            if (lineOld >= 0 && lineOld < lines.Count && lineFade < 1) Line(p, lines[lineOld], cx, cy - px * 2f * ease, maxW, px, hue, double.MaxValue, (1 - ease) * (1 - ease) * (1 - ease) * songFade);
            if (lineNow >= 0 && lineNow < lines.Count) Line(p, lines[lineNow], cx, cy + px * 0.8f * (1 - ease), maxW, px, hue, pos, ease * songFade);
        }

        void Line(IPaint p, LyricLine ln, float cx, float cy, float maxW, float px, float hue, double pos, float fade)
        {
            if (fade < 0.02f) return;
            List<(string w, double t)> words;
            if (ln.Words != null && ln.Words.Count > 0) words = ln.Words.Select(w => (w.w.Trim(), w.t)).Where(w => w.Item1.Length > 0).ToList();
            else words = ln.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(w => (w, ln.T)).ToList();
            if (words.Count == 0) return;
            float space = p.Measure("a a", px, true) - p.Measure("aa", px, true);
            var rows = new List<List<(string w, double t, float wd)>> { new List<(string, double, float)>() };
            float rowW = 0;
            var widths = new List<float>();
            foreach (var w in words)
            {
                float wd = p.Measure(w.Item1, px, true);
                if (rows[rows.Count - 1].Count > 0 && rowW + space + wd > maxW) { widths.Add(rowW); rows.Add(new List<(string, double, float)>()); rowW = 0; }
                rowW += (rows[rows.Count - 1].Count > 0 ? space : 0) + wd;
                rows[rows.Count - 1].Add((w.Item1, w.Item2, wd));
            }
            widths.Add(rowW);
            float lh = px * 1.25f, y = cy - rows.Count * lh / 2;
            var lit = Hsl(hue, 0.9f, 0.8f, fade);
            for (int r = 0; r < rows.Count; r++)
            {
                float x = cx - widths[r] / 2;
                foreach (var w in rows[r])
                {
                    float k = (float)Math.Max(0, Math.Min(1, (pos - w.t) / 0.15 + 1));
                    var box = new RectangleF(x - 2, y - px * 0.3f, w.wd + px, lh + px * 0.6f);
                    p.Text(w.w, px, true, Color.FromArgb((int)(120 * fade), 0, 0, 0), new RectangleF(box.X + px * 0.05f, box.Y + px * 0.07f, box.Width, box.Height), 0);
                    var c = Theme.Mix(Color.FromArgb((int)(80 * fade), 255, 255, 255), lit, k);
                    p.Text(w.w, px, true, c, box, 0);
                    x += w.wd + space;
                }
                y += lh;
            }
        }

        // the cover on a glass card, leaning with the mouse and swelling a little with the beat
        void Card(IPaint p, Track t, float ccx, float ccy, float R, float u, float hue)
        {
            float cw = R * 0.74f, pad = cw * 0.06f, cov = cw - pad * 2, ch = pad + cov + cw * 0.34f;
            float k = 1 + lvl * 0.035f;
            k *= 0.96f + 0.04f * songFade;
            var glow = Hsl(hue, 0.85f, 0.6f, 0.32f);
            p.Radial(ccx, ccy, cw * 1.15f, ch * 0.95f, new[] { glow, Color.FromArgb(0, glow) }, new[] { 0.2f, 1f });
            p.Push(k, 0.05f + sx * 0.14f, -sy * 0.1f, k, ccx, ccy);
            var r = new RectangleF(-cw / 2, -ch / 2, cw, ch);
            p.Box(r, cw * 0.09f, Hsl(hue, 0.3f, 0.3f, 0.86f), Hsl(hue, 0.3f, 0.17f, 0.9f), Color.FromArgb(60, 255, 255, 255));
            var cr = new RectangleF(r.X + pad, r.Y + pad, cov, cov);
            var img = song?.T == t && song.Cover != null ? song.Cover : Art.Get(t);
            if (img != null) p.Picture(img, cr, cw * 0.06f);
            else { p.Box(cr, cw * 0.06f, Hsl(hue, 0.4f, 0.3f, 1), Hsl(hue, 0.4f, 0.2f, 1), Color.Transparent); p.Icon("note", RectangleF.Inflate(cr, -cov * 0.33f, -cov * 0.33f), Color.FromArgb(120, 255, 255, 255)); }
            int a = (int)(255 * songFade);
            p.Text(t.Name, cw * 0.085f, true, Color.FromArgb(a, 255, 255, 255), new RectangleF(r.X + pad, cr.Bottom + cw * 0.06f, cov, cw * 0.13f), 1);
            p.Text(t.ArtistName, cw * 0.068f, false, Color.FromArgb((int)(a * 0.55f), 255, 255, 255), new RectangleF(r.X + pad, cr.Bottom + cw * 0.19f, cov, cw * 0.11f), 1);
            p.Pop();
        }

        // what's playing and what plays next, leaning in from the left; click a song to play it
        void Queue(IPaint p, Track t, float u)
        {
            if (shell.Now.Room) { RoomQueue(p, t, u); return; }
            var P = shell.Player;
            var next = new List<Track>();
            for (int i = P.Pos + 1; i < P.Order.Count && next.Count < 4; i++)
            {
                if (i < 0) continue;
                var tr = shell.Lib.Get(P.Queue[P.Order[i]]);
                next.Add(tr);
            }
            int left = Math.Max(0, P.Order.Count - P.Pos - 1);
            float qw = 216 * u, rh = 42 * u, gap = 4 * u, th = 30 * u;
            float qx = W * 0.15f - sx * 14 * u, qy = H * 0.4f - (rh * (2 + next.Count) + gap * (1 + next.Count)) * 0.55f - sy * 10 * u;
            float shear = 0.06f + sx * 0.05f;
            p.Push(1, shear, 0, 1, qx, qy);
            float y = 0;
            // the header
            var img = song?.T == t && song.Cover != null ? song.Cover : Art.Get(t);
            var tb = new RectangleF(6 * u, y + (rh - th) / 2, th, th);
            if (img != null) p.Picture(img, tb, 6 * u);
            p.Text("Queue", 14 * u, true, Color.FromArgb(235, 255, 255, 255), new RectangleF(tb.Right + 10 * u, y + rh * 0.12f, qw, rh * 0.45f), 0);
            p.Text(left == 1 ? "1 up next" : left + " up next", 10.5f * u, false, Color.FromArgb(120, 255, 255, 255), new RectangleF(tb.Right + 10 * u, y + rh * 0.52f, qw, rh * 0.4f), 0);
            y += rh + gap;
            // playing now
            var nr = new RectangleF(0, y, qw, rh);
            p.Box(nr, 10 * u, Color.FromArgb(70, 70, 70, 78), Color.FromArgb(60, 40, 40, 46), Hsl(ph[0], 0.8f, 0.7f, 0.55f));
            Row(p, t, nr, th, u, true);
            y += rh + gap;
            for (int i = 0; i < next.Count; i++)
            {
                var tr = next[i];
                var rr = new RectangleF(0, y, qw, rh);
                string id = "q" + i;
                if (hover == id) p.Box(rr, 10 * u, Color.FromArgb(34, 255, 255, 255), Color.FromArgb(20, 255, 255, 255), Color.FromArgb(40, 255, 255, 255));
                if (tr != null)
                {
                    Row(p, tr, rr, th, u, false);
                    int k = i;      // JumpTo(k) plays the k-th song after the one playing
                    Add(id, new RectangleF(qx, qy + y + shear * qw / 2, qw, rh), () => P.JumpTo(k), "Play " + tr.Name);
                }
                y += rh + gap;
            }
            p.Pop();
        }

        // in a Listen together room: the room's queue; clicking a song plays it for everyone
        void RoomQueue(IPaint p, Track t, float u)
        {
            var room = (shell as MainForm)?.Room;
            if (room == null) return;
            var st = room.State;
            var next = st.Queue.Take(4).ToList();
            float qw = 216 * u, rh = 42 * u, gap = 4 * u, th = 30 * u;
            float qx = W * 0.15f - sx * 14 * u, qy = H * 0.4f - (rh * (2 + next.Count) + gap * (1 + next.Count)) * 0.55f - sy * 10 * u;
            float shear = 0.06f + sx * 0.05f;
            p.Push(1, shear, 0, 1, qx, qy);
            float y = 0;
            var tb = new RectangleF(6 * u, y + (rh - th) / 2, th, th);
            p.Icon("together", tb, Color.FromArgb(235, 255, 255, 255));
            p.Text("The room", 14 * u, true, Color.FromArgb(235, 255, 255, 255), new RectangleF(tb.Right + 10 * u, y + rh * 0.12f, qw, rh * 0.45f), 0);
            p.Text(string.Join(", ", st.People.Take(3)) + (st.People.Count > 3 ? " +" + (st.People.Count - 3) : ""), 10.5f * u, false, Color.FromArgb(120, 255, 255, 255), new RectangleF(tb.Right + 10 * u, y + rh * 0.52f, qw - th - 16 * u, rh * 0.4f), 0);
            y += rh + gap;
            var nr = new RectangleF(0, y, qw, rh);
            p.Box(nr, 10 * u, Color.FromArgb(70, 70, 70, 78), Color.FromArgb(60, 40, 40, 46), Hsl(ph[0], 0.8f, 0.7f, 0.55f));
            if (st.Now != null) RoomRow(p, room, st.Now, nr, th, u, true);
            y += rh + gap;
            for (int i = 0; i < next.Count; i++)
            {
                var s = next[i];
                var rr = new RectangleF(0, y, qw, rh);
                string id = "q" + i;
                if (hover == id) p.Box(rr, 10 * u, Color.FromArgb(34, 255, 255, 255), Color.FromArgb(20, 255, 255, 255), Color.FromArgb(40, 255, 255, 255));
                RoomRow(p, room, s, rr, th, u, false);
                Add(id, new RectangleF(qx, qy + y + shear * qw / 2, qw, rh), () => { room.Move(s.Qid, 0); room.Skip(); }, "Play " + s.Name + " now, for everyone");
                y += rh + gap;
            }
            p.Pop();
        }

        void RoomRow(IPaint p, IRoom room, RoomSong s, RectangleF r, float th, float u, bool now)
        {
            var tb = new RectangleF(r.X + 6 * u, r.Y + (r.Height - th) / 2, th, th);
            var img = room.ArtFor(s);
            if (img is Bitmap bm) p.Picture(bm, tb, 6 * u);
            else p.Box(tb, 6 * u, Color.FromArgb(40, 255, 255, 255), Color.FromArgb(25, 255, 255, 255), Color.Transparent);
            if (now)
            {
                p.Box(tb, 6 * u, Color.FromArgb(120, 0, 0, 0), Color.FromArgb(120, 0, 0, 0), Color.Transparent);
                p.Icon("bars", RectangleF.Inflate(tb, -7 * u, -7 * u), Color.White);
            }
            float tx = tb.Right + 10 * u, tw = r.Right - tx - 8 * u;
            p.Text(s.Name, 12.5f * u, true, Color.FromArgb(now ? 245 : 215, 255, 255, 255), new RectangleF(tx, r.Y + r.Height * 0.14f, tw, r.Height * 0.42f), 0);
            p.Text((s.Artist.Length > 0 ? s.Artist : "Unknown artist") + "  ·  " + s.By, 10.5f * u, false, Color.FromArgb(120, 255, 255, 255), new RectangleF(tx, r.Y + r.Height * 0.52f, tw, r.Height * 0.38f), 0);
        }

        void Row(IPaint p, Track tr, RectangleF r, float th, float u, bool now)
        {
            var tb = new RectangleF(r.X + 6 * u, r.Y + (r.Height - th) / 2, th, th);
            var img = Art.Get(tr);
            if (img != null) p.Picture(img, tb, 6 * u);
            else p.Box(tb, 6 * u, Color.FromArgb(40, 255, 255, 255), Color.FromArgb(25, 255, 255, 255), Color.Transparent);
            if (now)
            {
                p.Box(tb, 6 * u, Color.FromArgb(120, 0, 0, 0), Color.FromArgb(120, 0, 0, 0), Color.Transparent);
                p.Icon("bars", RectangleF.Inflate(tb, -7 * u, -7 * u), Color.White);
            }
            float tx = tb.Right + 10 * u, tw = r.Right - tx - 8 * u;
            p.Text(tr.Name, 12.5f * u, true, Color.FromArgb(now ? 245 : 215, 255, 255, 255), new RectangleF(tx, r.Y + r.Height * 0.14f, tw, r.Height * 0.42f), 0);
            p.Text(tr.ArtistName, 10.5f * u, false, Color.FromArgb(120, 255, 255, 255), new RectangleF(tx, r.Y + r.Height * 0.52f, tw, r.Height * 0.38f), 0);
        }

        // the small player bar, with round buttons above it
        void Controls(IPaint p, float u, Track t, double pos, float hue)
        {
            var P = shell.Player;
            float bw = 440 * u, bh = 50 * u, bx = (W - bw) / 2, by = H * 0.755f;
            float rb = 32 * u, ry = by - rb - 10 * u;
            // the eye hides everything but the picture
            Round(p, "eye", new RectangleF(bx + 6 * u, ry + 3 * u, rb - 6 * u, rb - 6 * u), "eye", () => HideUi = !HideUi, HideUi ? "Show the buttons (H)" : "Hide the buttons (H)", false, HideUi ? 0.35f : 1);
            if (HideUi) return;
            var row = new (string id, string icon, Action a, string tip, bool on)[]
            {
                ("lyr", "mic", () => NoLyrics = !NoLyrics, NoLyrics ? "Show the lyrics" : "Hide the lyrics", !NoLyrics),
                ("que", "queue", () => NoQueue = !NoQueue, NoQueue ? "Show the queue" : "Hide the queue", !NoQueue),
                ("perf", "bolt", () => { if (shell is MainForm mf) mf.TogglePerformance(); }, App.Lite ? "Performance mode is on (click to turn off)" : "Performance mode: no effects, fewer frames", App.Lite),
                ("exit", "exitfull", close, "Leave full screen (Esc)", false),
            };
            float x = bx + bw - rb;
            for (int i = row.Length - 1; i >= 0; i--)
            {
                Round(p, row[i].id, new RectangleF(x, ry, rb, rb), row[i].icon, row[i].a, row[i].tip, row[i].on && row[i].id == "perf", 1);
                x -= rb + 8 * u;
            }

            var bar = new RectangleF(bx, by, bw, bh);
            p.Box(bar, bh / 2, Color.FromArgb(200, 38, 36, 44), Color.FromArgb(215, 22, 21, 27), Color.FromArgb(48, 255, 255, 255));
            Add("bar", bar, null);
            float cy = by + bh / 2, ib = 26 * u, xx = bx + 10 * u;
            var dim = Color.FromArgb(170, 255, 255, 255);
            var on = Hsl(hue, 0.85f, 0.72f, 1);
            void Btn(string id, string icon, Action a, string tip, Color c, float size)
            {
                var r = new RectangleF(xx, cy - size / 2, size, size);
                if (hover == id) p.Ellipse(r.X + size / 2, cy, size / 2, size / 2, Color.FromArgb(34, 255, 255, 255));
                p.Icon(icon, RectangleF.Inflate(r, -size * 0.27f, -size * 0.27f), c);
                Add(id, r, a, tip);
                xx += size + 2 * u;
            }
            var N = shell.Now;
            bool inRoom = N.Room;
            // in a Listen together room: play and skip are everyone's; shuffle, previous and repeat are your own player's
            if (!inRoom) Btn("shuf", "shuffle", () => P.SetShuffle(!P.Shuffle), "Shuffle", P.Shuffle ? on : dim, ib); else xx += ib + 2 * u;
            if (!inRoom) Btn("prev", "prev", () => P.Prev(), "Previous", Color.White, ib); else xx += ib + 2 * u;
            Btn("play", N.Playing ? "pause" : "play", () => N.Toggle(), (N.Playing ? "Pause" : "Play") + (inRoom ? " for everyone in the room" : "") + " (Space)", Color.White, ib * 1.15f);
            Btn("next", "next", () => N.Next(), inRoom ? "Skip, for everyone in the room" : "Next", Color.White, ib);
            if (!inRoom) Btn("rep", P.Repeat == 2 ? "repeat1" : "repeat", () => P.CycleRepeat(), "Repeat", P.Repeat > 0 ? on : dim, ib); else xx += ib + 2 * u;
            xx += 6 * u;
            // the song, and how far along
            float rightW = ib * 2 + 12 * u;
            if (t != null)
            {
                float th = 32 * u;
                var tb = new RectangleF(xx, cy - th / 2, th, th);
                var img = Art.Get(t);
                if (img != null) p.Picture(img, tb, 5 * u);
                float tx = tb.Right + 9 * u, tw = bx + bw - rightW - tx - 6 * u;
                p.Text(t.Name, 11.5f * u, true, Color.White, new RectangleF(tx, by + bh * 0.14f, tw, bh * 0.34f), 0);
                var al = t.Album.Length > 0 ? t.Album : t.Era;
                p.Text(t.ArtistName + (al.Length > 0 ? " — " + al : ""), 9.5f * u, false, Color.FromArgb(140, 255, 255, 255), new RectangleF(tx, by + bh * 0.45f, tw, bh * 0.3f), 0);
                double d = N.Duration;
                float k = d > 0 ? (float)Math.Max(0, Math.Min(1, pos / d)) : 0;
                float ly = by + bh * 0.8f, lx = tb.X, lw = tx + tw - lx;
                p.Rect(lx, ly, lw, 2 * u, Color.FromArgb(46, 255, 255, 255));
                p.Rect(lx, ly, lw * k, 2 * u, Color.FromArgb(hover == "seek" ? 255 : 210, 255, 255, 255));
                if (hover == "seek") p.Ellipse(lx + lw * k, ly + u, 4.5f * u, 4.5f * u, Color.White);
                Add("seek", new RectangleF(lx, ly - 6 * u, lw, 14 * u), null, Theme.Time(pos) + " / " + Theme.Time(d),
                    N.CanSeek ? x => { if (d > 0) N.Seek(Math.Max(0, Math.Min(1, (x - lx) / lw)) * d); } : (Action<float>)null);
            }
            xx = bx + bw - rightW;
            if (inRoom) Btn("fav", N.Fav ? "heartfill" : "heart", N.ToggleFav, N.FavTip, N.Fav ? on : dim, ib);
            else if (t != null && t.Id > 0) Btn("fav", t.Fav ? "heartfill" : "heart", () => shell.Lib.SetFav(t, !t.Fav), t.Fav ? "Remove from Favorites" : "Add to Favorites", t.Fav ? on : dim, ib);
            Btn("vol", P.Volume <= 0 ? "mute" : "volume", () => P.Volume = P.Volume > 0 ? 0 : 70, "Volume " + P.Volume + "% (scroll to change)", dim, ib);
        }

        void Round(IPaint p, string id, RectangleF r, string icon, Action a, string tip, bool lit, float alpha)
        {
            bool hot = hover == id;
            p.Ellipse(r.X + r.Width / 2, r.Y + r.Height / 2, r.Width / 2, r.Height / 2, Color.FromArgb((int)((hot ? 60 : 26) * alpha), 255, 255, 255));
            p.Ellipse(r.X + r.Width / 2, r.Y + r.Height / 2, r.Width / 2 - 1, r.Height / 2 - 1, Color.FromArgb((int)(170 * alpha), 20, 19, 25));
            var c = lit ? Hsl(ph[0], 0.85f, 0.72f, alpha) : Color.FromArgb((int)(225 * alpha), 255, 255, 255);
            p.Icon(icon, RectangleF.Inflate(r, -r.Width * 0.3f, -r.Height * 0.3f), c);
            Add(id, r, a, tip);
        }
    }
}
