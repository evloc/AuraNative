using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;

namespace Aura
{
    // Full screen: a black hole in the cover's colors, the song and its lyrics (see AbyssScene).
    sealed class FullLyricsForm : Form
    {
        public static int Open;            // while it's up, pages behind it stop animating
        readonly StageView view;
        public FullLyricsForm(IShell shell, Screen screen)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screen.Bounds;
            BackColor = Color.Black;
            ShowInTaskbar = false;
            KeyPreview = true;
            Text = "AURA lyrics";
            view = new StageView(shell, this) { Dock = DockStyle.Fill };
            Controls.Add(view);
            KeyDown += (s, e) =>
            {
                switch (e.KeyCode)
                {
                    case Keys.Escape: case Keys.F11: Close(); break;
                    case Keys.Space: shell.Player.Toggle(); break;
                    case Keys.Left: shell.Player.Seek(shell.Player.Position - 5); break;
                    case Keys.Right: shell.Player.Seek(shell.Player.Position + 5); break;
                    case Keys.Up: shell.Player.Volume += 5; break;
                    case Keys.Down: shell.Player.Volume -= 5; break;
                    case Keys.N: shell.Player.Next(); break;
                    case Keys.P: shell.Player.Prev(); break;
                    case Keys.H: view.Scene.HideUi = !view.Scene.HideUi; break;
                    default: return;
                }
                view.Poke();
                e.Handled = true;
            };
            Open++;
            FormClosed += (s, e) => { Open--; view.Dispose(); };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Space) { OnKeyDown(new KeyEventArgs(keyData)); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // The older drawing of the full screen (when the graphics card's can't start): the same scene as
    // Wpf/Stage, drawn with GDI+.
    sealed class StageView : Control
    {
        readonly IShell shell;
        readonly Form owner;
        public readonly AbyssScene Scene;
        readonly FrameClock frames;
        readonly ToolTip tip = new ToolTip { InitialDelay = 500, ReshowDelay = 200, AutoPopDelay = 6000 };
        string tipShown;
        DateTime lastMove = DateTime.Now;
        bool cursorHidden;
        Point lastPoint;

        public StageView(IShell shell, Form owner)
        {
            this.shell = shell; this.owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.StandardDoubleClick, true);
            DoubleBuffered = true;
            BackColor = Color.Black;
            Scene = new AbyssScene(shell, owner.Close, a => { if (!IsDisposed) BeginInvoke(a); }) { Grains = 450, Lanes = 6 };
            frames = new FrameClock(this, () => Visible);
        }

        public void Poke() { lastMove = DateTime.Now; ShowCursor(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { frames.Dispose(); ShowCursor(); Scene.Close(); tip.Dispose(); }
            base.Dispose(disposing);
        }

        void ShowCursor() { if (cursorHidden) { Cursor.Show(); cursorHidden = false; } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Location != lastPoint) { lastPoint = e.Location; Poke(); }
            Scene.MouseMove(e.X, e.Y);
            Cursor = Scene.OverSomething ? Cursors.Hand : Cursors.Default;
            if (Scene.Tip != tipShown) { tipShown = Scene.Tip; tip.SetToolTip(this, tipShown); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Scene.Leave(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Poke(); if (e.Button == MouseButtons.Left && Scene.MouseDown(e.X, e.Y)) Capture = true; }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Capture = false; if (e.Button == MouseButtons.Left) Scene.MouseUp(e.X, e.Y); }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (!Scene.OverSomething) owner.Close(); }
        protected override void OnMouseWheel(MouseEventArgs e) { Poke(); Scene.Wheel(e.Delta); }

        internal static double DrawMs; internal static int Drawn;      // how long a frame takes to draw (for tests)
        readonly System.Diagnostics.Stopwatch drawWatch = new System.Diagnostics.Stopwatch();

        protected override void OnPaint(PaintEventArgs e)
        {
            drawWatch.Restart();
            try
            {
                float dt = frames.Step();
                if ((DateTime.Now - lastMove).TotalSeconds > 3 && !cursorHidden && App.IsWindows && Form.ActiveForm == owner) { Cursor.Hide(); cursorHidden = true; }
                Scene.W = Width; Scene.H = Height;
                Scene.Step(dt);
                Scene.Draw(new GdiPaint(e.Graphics));
            }
            catch (Exception x) { App.Log("full screen: " + x); }
            finally
            {
                DrawMs = DrawMs * 0.9 + drawWatch.Elapsed.TotalMilliseconds * 0.1; Drawn++;
            }
        }
    }

    // IPaint with GDI+
    sealed class GdiPaint : IPaint
    {
        readonly Graphics g;
        readonly Stack<GraphicsState> saved = new Stack<GraphicsState>();
        static readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
        static readonly StringFormat fmt = MakeFormat();
        static readonly StringFormat measure = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap };
        static StringFormat MakeFormat()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.NoWrap;
            f.Trimming = StringTrimming.EllipsisCharacter;
            f.LineAlignment = StringAlignment.Center;
            return f;
        }

        public GdiPaint(Graphics g)
        {
            this.g = g;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }

        static Font F(float px, bool bold)
        {
            int key = (int)Math.Round(px * 4) * 2 + (bold ? 1 : 0);
            if (!fonts.TryGetValue(key, out var f))
            {
                if (fonts.Count > 120) fonts.Clear();
                f = new Font(Theme.Family, Math.Max(1, (float)Math.Round(px * 4) / 4), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
                fonts[key] = f;
            }
            return f;
        }

        public void Rect(float x, float y, float w, float h, Color c) { if (c.A == 0 || w <= 0 || h <= 0) return; using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h); }
        public void Ellipse(float cx, float cy, float rx, float ry, Color c) { if (c.A == 0) return; using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - rx, cy - ry, rx * 2, ry * 2); }

        public void Radial(float cx, float cy, float rx, float ry, Color[] colors, float[] stops)
        {
            if (rx < 1 || ry < 1) return;
            var cs = new List<Color>(colors); var ps = new List<float>(stops);
            if (ps[0] > 0) { ps.Insert(0, 0); cs.Insert(0, cs[0]); }
            if (ps[ps.Count - 1] < 1) { ps.Add(1); cs.Add(cs[cs.Count - 1]); }
            // a path gradient counts from the edge (0) to the middle (1)
            cs.Reverse(); ps.Reverse();
            for (int i = 0; i < ps.Count; i++) ps[i] = 1 - ps[i];
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                using (var b = new PathGradientBrush(path) { CenterPoint = new PointF(cx, cy) })
                {
                    b.InterpolationColors = new ColorBlend { Colors = cs.ToArray(), Positions = ps.ToArray() };
                    g.FillPath(b, path);
                }
            }
        }

        public void HalfRing(float rx, float ry, bool front, float width, Color left, Color right)
        {
            if (rx < 1 || ry < 0.5f || (left.A == 0 && right.A == 0)) return;
            using (var path = new GraphicsPath())
            using (var b = new LinearGradientBrush(new PointF(-rx - 1, 0), new PointF(rx + 1, 0), left, right))
            using (var pen = new Pen(b, Math.Max(0.5f, width)))
            {
                path.AddArc(-rx, -ry, rx * 2, ry * 2, front ? 0 : 180, 180);
                g.DrawPath(pen, path);
            }
        }

        public void Line(float x1, float y1, float x2, float y2, float width, Color c)
        {
            if (c.A == 0) return;
            using (var pen = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, x1, y1, x2, y2);
        }

        public void Loop(PointF[] pts, float width, Color c)
        {
            if (c.A == 0) return;
            using (var pen = new Pen(c, width) { LineJoin = LineJoin.Round }) g.DrawPolygon(pen, pts);
        }

        public void Box(RectangleF r, float radius, Color top, Color bottom, Color border)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = Theme.Round(r, radius))
            {
                if (top.A > 0 || bottom.A > 0)
                    using (var b = new LinearGradientBrush(RectangleF.Inflate(r, 0, 1), top, bottom, 90f)) g.FillPath(b, path);
                if (border.A > 0) using (var pen = new Pen(border, 1)) g.DrawPath(pen, path);
            }
        }

        public void Picture(Bitmap b, RectangleF r, float radius) { try { Theme.Image(g, b, r, radius); } catch { } }

        public void Text(string s, float px, bool bold, Color c, RectangleF r, int align)
        {
            if (string.IsNullOrEmpty(s) || c.A == 0) return;
            fmt.Alignment = align == 1 ? StringAlignment.Center : align == 2 ? StringAlignment.Far : StringAlignment.Near;
            using (var b = new SolidBrush(c)) g.DrawString(s, F(px, bold), b, r, fmt);
        }

        public float Measure(string s, float px, bool bold)
        {
            return g.MeasureString(s, F(px, bold), PointF.Empty, measure).Width;
        }

        public void Icon(string name, RectangleF r, Color c)
        {
            if (name == "eye")
            {
                using (var pen = new Pen(c, Math.Max(1, r.Width * 0.09f)))
                using (var path = new GraphicsPath())
                {
                    float cy = r.Y + r.Height / 2;
                    path.AddBezier(r.X, cy, r.X + r.Width * 0.3f, r.Y + r.Height * 0.1f, r.X + r.Width * 0.7f, r.Y + r.Height * 0.1f, r.Right, cy);
                    path.AddBezier(r.Right, cy, r.X + r.Width * 0.7f, r.Bottom - r.Height * 0.1f, r.X + r.Width * 0.3f, r.Bottom - r.Height * 0.1f, r.X, cy);
                    g.DrawPath(pen, path);
                    float pr = r.Width * 0.14f;
                    g.DrawEllipse(pen, r.X + r.Width / 2 - pr, cy - pr, pr * 2, pr * 2);
                }
                return;
            }
            if (name == "exitfull")
            {
                using (var pen = new Pen(c, Math.Max(1, r.Width * 0.09f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    float m = r.Width * 0.1f, cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, k = r.Width * 0.3f;
                    // two arrows pointing in at the middle
                    g.DrawLine(pen, r.Right, r.Y, cx + m, cy - m); g.DrawLines(pen, new[] { new PointF(cx + m, cy - m - k), new PointF(cx + m, cy - m), new PointF(cx + m + k, cy - m) });
                    g.DrawLine(pen, r.X, r.Bottom, cx - m, cy + m); g.DrawLines(pen, new[] { new PointF(cx - m - k, cy + m), new PointF(cx - m, cy + m), new PointF(cx - m, cy + m + k) });
                }
                return;
            }
            if (name == "heartfill") { Icons.Draw(g, "heart", r, c, true); return; }
            Icons.Draw(g, name, r, c);
        }

        public void Push(float m11, float m12, float m21, float m22, float dx, float dy)
        {
            saved.Push(g.Save());
            using (var m = new Matrix(m11, m12, m21, m22, dx, dy)) g.MultiplyTransform(m, MatrixOrder.Prepend);
        }
        public void Pop() { if (saved.Count > 0) g.Restore(saved.Pop()); }
    }

    // a song's big cover, its colors and its sky (blurred cover), prepared on a worker thread
    sealed class StageSong : IDisposable
    {
        public Track T; public Bitmap Cover; public Color[] Pal; public Bitmap Sky;
        public void Dispose() { Cover?.Dispose(); Sky?.Dispose(); }

        // small: the cover AURA already has (copied here on the UI thread); done runs on the UI thread
        public static StageSong Make(Track t, Bitmap small, int coverPx, int skyW, int skyH, Action<StageSong> done, Control ui)
            => Make(t, small, coverPx, skyW, skyH, done, a => { if (!ui.IsDisposed) ui.BeginInvoke(a); });

        public static StageSong Make(Track t, Bitmap small, int coverPx, int skyW, int skyH, Action<StageSong> done, Action<Action> post, bool fromCover = false)
        {
            var s = new StageSong { T = t };
            Bitmap copy = null;
            try { if (small != null) copy = new Bitmap(small); } catch { }
            var accent = Theme.AccentTarget;
            new System.Threading.Thread(() =>
            {
                Perf.Here("full screen: reading the cover");
                try
                {
                    s.Cover = Art.LoadBig(t, coverPx) ?? copy;
                    if (s.Cover != copy) copy?.Dispose();
                    s.Pal = Cosmos.SpacePal;
                    // the cover look: the sky and the colors come from the cover
                    if (fromCover)
                    {
                        s.Pal = Cosmos.Palette(s.Cover, accent);
                        s.Sky = Cosmos.Backdrop(s.Cover, s.Pal, skyW, skyH);
                    }
                }
                catch (Exception e) { App.Log("full screen song: " + e.Message); s.Pal = Cosmos.SpacePal; }
                try { post(() => done(s)); } catch { }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "stage song" }.Start();
            return s;
        }
    }
}
