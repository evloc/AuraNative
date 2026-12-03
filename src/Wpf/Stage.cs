#if WPF
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DColor = System.Drawing.Color;
using DRect = System.Drawing.RectangleF;
using DPoint = System.Drawing.PointF;
using WinForms = System.Windows.Forms;

namespace Aura.Wpf
{
    // The full screen, drawn by the graphics card. What it shows is AbyssScene (shared with the older
    // drawing in FullLyrics); this window only runs the frames and passes on the mouse and keys.
    sealed class Stage : Window
    {
        public static int Open;
        public static double FrameMs;          // how long the last frame's work took
        readonly IShell shell;
        readonly AbyssScene scene;
        readonly Surface surface;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        double last;
        DateTime lastMove = DateTime.Now;
        Point lastMouse;
        string tipShown;

        public Stage(IShell shell, WinForms.Screen screen)
        {
            this.shell = shell;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            Background = Brushes.Black; Title = "AURA lyrics";
            WindowStartupLocation = WindowStartupLocation.Manual;
            double k = 96.0 / Math.Max(1, ScreenDpi());
            Left = screen.Bounds.Left * k; Top = screen.Bounds.Top * k; Width = screen.Bounds.Width * k; Height = screen.Bounds.Height * k;
            Loaded += (s, e) => WindowState = WindowState.Maximized;

            scene = new AbyssScene(shell, Close, a => Dispatcher.BeginInvoke(a));
            surface = new Surface { Scene = scene };
            RenderOptions.SetBitmapScalingMode(surface, BitmapScalingMode.HighQuality);
            System.Windows.Controls.ToolTipService.SetInitialShowDelay(surface, 500);
            Content = surface;

            KeyDown += OnKey;
            surface.MouseMove += (s, e) =>
            {
                var p = e.GetPosition(surface);
                if ((p - lastMouse).Length > 2) { lastMouse = p; Poke(); }
                scene.MouseMove((float)p.X, (float)p.Y);
                surface.Cursor = scene.OverSomething ? Cursors.Hand : Cursors.Arrow;
                if (scene.Tip != tipShown) { tipShown = scene.Tip; surface.ToolTip = tipShown; }
            };
            surface.MouseLeave += (s, e) => scene.Leave();
            surface.MouseLeftButtonDown += (s, e) =>
            {
                Poke();
                var p = e.GetPosition(surface);
                if (e.ClickCount == 2 && !scene.OverSomething) { Close(); return; }
                if (scene.MouseDown((float)p.X, (float)p.Y)) surface.CaptureMouse();
            };
            surface.MouseLeftButtonUp += (s, e) =>
            {
                var p = e.GetPosition(surface);
                if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
                scene.MouseUp((float)p.X, (float)p.Y);
            };
            surface.MouseWheel += (s, e) => { Poke(); scene.Wheel(e.Delta); };

            Open++; CrashGuard.Doing("full screen", "open");
            Closed += (s, e) => { Open--; if (Open == 0) CrashGuard.Doing("full screen", null); CompositionTarget.Rendering -= Frame; Mouse.OverrideCursor = null; scene.Close(); };
            CompositionTarget.Rendering += Frame;
        }

        static double ScreenDpi()
        {
            try { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX; } catch { return 96; }
        }

        void OnKey(object s, KeyEventArgs e)
        {
            var P = shell.Player;
            switch (e.Key)
            {
                case Key.Escape: case Key.F11: Close(); break;
                case Key.Space: shell.Now.Toggle(); break;
                case Key.Left: shell.Now.Seek(shell.Now.Pos - 5); break;
                case Key.Right: shell.Now.Seek(shell.Now.Pos + 5); break;
                case Key.Up: P.Volume += 5; break;
                case Key.Down: P.Volume -= 5; break;
                case Key.N: shell.Now.Next(); break;
                case Key.P: shell.Now.Prev(); break;
                case Key.H: scene.HideUi = !scene.HideUi; break;
                default: return;
            }
            Poke();
            e.Handled = true;
        }

        void Poke() { lastMove = DateTime.Now; if (Mouse.OverrideCursor != null) Mouse.OverrideCursor = null; }

        void Frame(object sender, EventArgs e)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (now - last < (App.Lite ? 1 / 31.0 : 1 / 121.0)) return;          // up to 120 frames a second (30 in performance mode)
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double dt = Math.Max(0.001, Math.Min(0.1, now - last));
            last = now;
            try
            {
                // the pointer hides when it rests
                bool idle = (DateTime.Now - lastMove).TotalSeconds > 3;
                if (idle && IsActive && Mouse.OverrideCursor == null) Mouse.OverrideCursor = Cursors.None;
                else if (!IsActive && Mouse.OverrideCursor != null) Mouse.OverrideCursor = null;
                scene.W = (float)Math.Max(1, surface.ActualWidth); scene.H = (float)Math.Max(1, surface.ActualHeight);
                scene.Step((float)dt);
                surface.InvalidateVisual();
            }
            catch (Exception x) { App.Log("full screen: " + x); }
            FrameMs = FrameMs * 0.9 + sw.Elapsed.TotalMilliseconds * 0.1;
        }

        public static BitmapSource ToSource(System.Drawing.Bitmap img)
        {
            if (img == null) return null;
            try
            {
                using (var copy = new System.Drawing.Bitmap(img.Width, img.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (var g = System.Drawing.Graphics.FromImage(copy)) g.DrawImage(img, 0, 0, img.Width, img.Height);
                    var bd = copy.LockBits(new System.Drawing.Rectangle(0, 0, copy.Width, copy.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    var c = BitmapSource.Create(copy.Width, copy.Height, 96, 96, PixelFormats.Pbgra32, null, bd.Scan0, bd.Stride * copy.Height, bd.Stride);
                    copy.UnlockBits(bd);
                    c.Freeze();
                    return c;
                }
            }
            catch (Exception e) { App.Log("full screen picture: " + e.Message); return null; }
        }

        sealed class Surface : FrameworkElement
        {
            public AbyssScene Scene;
            protected override void OnRender(DrawingContext dc)
            {
                if (Scene == null) return;
                double ppd = 1;
                try { ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
                var p = new WpfPaint(dc, ppd);
                try { Scene.Draw(p); }
                catch (Exception x) { App.Log("full screen drawing: " + x); }
                finally { p.Unwind(); }
            }
        }
    }

    // IPaint for the graphics card. Paints, pens and words are kept and reused between frames.
    sealed class WpfPaint : IPaint
    {
        readonly DrawingContext dc;
        readonly double ppd;
        int pushed;
        public WpfPaint(DrawingContext dc, double ppd) { this.dc = dc; this.ppd = ppd; }
        public void Unwind() { while (pushed > 0) { dc.Pop(); pushed--; } }

        static Color C(DColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);
        static readonly Dictionary<int, SolidColorBrush> brushes = new Dictionary<int, SolidColorBrush>();
        static SolidColorBrush B(DColor c)
        {
            int k = c.ToArgb();
            if (brushes.TryGetValue(k, out var b)) return b;
            if (brushes.Count > 6000) brushes.Clear();
            b = new SolidColorBrush(C(c)); b.Freeze();
            brushes[k] = b;
            return b;
        }

        public void Rect(float x, float y, float w, float h, DColor c) { if (c.A == 0 || w <= 0 || h <= 0) return; dc.DrawRectangle(B(c), null, new Rect(x, y, w, h)); }
        public void Ellipse(float cx, float cy, float rx, float ry, DColor c) { if (c.A == 0 || rx <= 0 || ry <= 0) return; dc.DrawEllipse(B(c), null, new Point(cx, cy), rx, ry); }

        public void Radial(float cx, float cy, float rx, float ry, DColor[] colors, float[] stops)
        {
            if (rx < 1 || ry < 1) return;
            var g = new RadialGradientBrush();
            for (int i = 0; i < colors.Length; i++) g.GradientStops.Add(new GradientStop(C(colors[i]), stops[i]));
            g.Freeze();
            dc.DrawEllipse(g, null, new Point(cx, cy), rx, ry);
        }

        public void HalfRing(float rx, float ry, bool front, float width, DColor left, DColor right)
        {
            if (rx < 1 || ry < 0.5f || (left.A == 0 && right.A == 0)) return;
            var geo = new StreamGeometry();
            using (var c = geo.Open())
            {
                // clockwise on screen: from the right, under, to the left is the near half
                c.BeginFigure(new Point(front ? rx : -rx, 0), false, false);
                c.ArcTo(new Point(front ? -rx : rx, 0), new Size(rx, ry), 0, false, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            var br = new LinearGradientBrush(C(left), C(right), new Point(-rx, 0), new Point(rx, 0)) { MappingMode = BrushMappingMode.Absolute };
            br.Freeze();
            var pen = new Pen(br, Math.Max(0.5, width)); pen.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        public void Line(float x1, float y1, float x2, float y2, float width, DColor c)
        {
            if (c.A == 0) return;
            var pen = new Pen(B(c), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; pen.Freeze();
            dc.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
        }

        public void Loop(DPoint[] pts, float width, DColor c)
        {
            if (c.A == 0 || pts.Length < 3) return;
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(pts[0].X, pts[0].Y), false, true);
                var rest = new List<Point>(pts.Length - 1);
                for (int i = 1; i < pts.Length; i++) rest.Add(new Point(pts[i].X, pts[i].Y));
                g.PolyLineTo(rest, true, true);
            }
            geo.Freeze();
            var pen = new Pen(B(c), width) { LineJoin = PenLineJoin.Round }; pen.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        public void Box(DRect r, float radius, DColor top, DColor bottom, DColor border)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            Brush fill = null;
            if (top.A > 0 || bottom.A > 0)
            {
                if (top == bottom) fill = B(top);
                else { var g = new LinearGradientBrush(C(top), C(bottom), 90); g.Freeze(); fill = g; }
            }
            Pen pen = null;
            if (border.A > 0) { pen = new Pen(B(border), 1); pen.Freeze(); }
            dc.DrawRoundedRectangle(fill, pen, new Rect(r.X, r.Y, r.Width, r.Height), radius, radius);
        }

        static readonly Dictionary<System.Drawing.Bitmap, BitmapSource> pictures = new Dictionary<System.Drawing.Bitmap, BitmapSource>();
        public void Picture(System.Drawing.Bitmap b, DRect r, float radius)
        {
            if (b == null || r.Width <= 0) return;
            if (!pictures.TryGetValue(b, out var src))
            {
                if (pictures.Count > 80) pictures.Clear();
                try { src = Stage.ToSource(b); } catch { src = null; }
                pictures[b] = src;
            }
            if (src == null) return;
            var box = new Rect(r.X, r.Y, r.Width, r.Height);
            double k = Math.Max(box.Width / Math.Max(1, src.PixelWidth), box.Height / Math.Max(1, src.PixelHeight));
            double w = src.PixelWidth * k, h = src.PixelHeight * k;
            dc.PushClip(new RectangleGeometry(box, radius, radius));
            dc.DrawImage(src, new Rect(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h));
            dc.Pop();
        }

        static readonly FontFamily family = new FontFamily(Theme.Family);
        static readonly FontFamily glyphs = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Typeface regular = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Typeface bold = new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        static readonly Typeface glyphFace = new Typeface(glyphs, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Dictionary<string, FormattedText> texts = new Dictionary<string, FormattedText>();
        static readonly Dictionary<string, double> widths = new Dictionary<string, double>();

        FormattedText Make(string s, double px, Typeface face) => new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, Math.Max(1, px), Brushes.White, ppd);

        public void Text(string s, float px, bool isBold, DColor c, DRect r, int align)
        {
            if (string.IsNullOrEmpty(s) || c.A == 0 || r.Width <= 1) return;
            double size = Math.Round(px * 4) / 4;
            string key = (isBold ? "b" : "r") + size.ToString(CultureInfo.InvariantCulture) + "|" + ((int)r.Width) + "|" + align + "|" + s;
            if (!texts.TryGetValue(key, out var ft))
            {
                if (texts.Count > 900) texts.Clear();
                ft = Make(s, size, isBold ? bold : regular);
                ft.MaxTextWidth = Math.Max(1, (int)r.Width); ft.MaxLineCount = 1; ft.Trimming = TextTrimming.CharacterEllipsis;
                ft.TextAlignment = align == 1 ? TextAlignment.Center : align == 2 ? TextAlignment.Right : TextAlignment.Left;
                texts[key] = ft;
            }
            ft.SetForegroundBrush(B(c));
            dc.DrawText(ft, new Point(r.X, r.Y + (r.Height - ft.Height) / 2));
        }

        public float Measure(string s, float px, bool isBold)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            double size = Math.Round(px * 4) / 4;
            string key = (isBold ? "b" : "r") + size.ToString(CultureInfo.InvariantCulture) + "|" + s;
            if (!widths.TryGetValue(key, out var w))
            {
                if (widths.Count > 3000) widths.Clear();
                w = Make(s, size, isBold ? bold : regular).WidthIncludingTrailingWhitespace;
                widths[key] = w;
            }
            return (float)w;
        }

        public void Icon(string name, DRect r, DColor c)
        {
            if (c.A == 0) return;
            if (name == "bars")
            {
                // three little bars, like a level meter
                float bw = r.Width / 5;
                float[] hs = { 0.55f, 1f, 0.75f };
                for (int i = 0; i < 3; i++) { float h = r.Height * hs[i]; dc.DrawRectangle(B(c), null, new Rect(r.X + bw * (i * 2), r.Bottom - h, bw, h)); }
                return;
            }
            string g;
            switch (name)
            {
                case "play": g = ""; break;
                case "pause": g = ""; break;
                case "next": g = ""; break;
                case "prev": g = ""; break;
                case "shuffle": g = ""; break;
                case "repeat": g = ""; break;
                case "repeat1": g = ""; break;
                case "heart": g = ""; break;
                case "heartfill": g = ""; break;
                case "volume": g = ""; break;
                case "mute": g = ""; break;
                case "eye": g = ""; break;
                case "mic": g = ""; break;
                case "queue": g = ""; break;
                case "bolt": g = ""; break;
                case "exitfull": g = ""; break;
                case "close": g = ""; break;
                case "note": g = "\uE8D6"; break;
                default: return;
            }
            double size = Math.Round(Math.Min(r.Width, r.Height) * 4) / 4;
            string key = "g" + size.ToString(CultureInfo.InvariantCulture) + "|" + g;
            if (!texts.TryGetValue(key, out var ft))
            {
                if (texts.Count > 900) texts.Clear();
                ft = Make(g, size, glyphFace);
                texts[key] = ft;
            }
            ft.SetForegroundBrush(B(c));
            dc.DrawText(ft, new Point(r.X + (r.Width - ft.Width) / 2, r.Y + (r.Height - ft.Height) / 2));
        }

        public void Push(float m11, float m12, float m21, float m22, float dx, float dy) { dc.PushTransform(new MatrixTransform(m11, m12, m21, m22, dx, dy)); pushed++; }
        public void Pop() { if (pushed > 0) { dc.Pop(); pushed--; } }
    }
}
#endif
