using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Aura
{
    // The modern look for AURA's small windows (Edit info, Find a cover, Find lyrics, Rename…), put on
    // after each window has made its controls: rounded buttons that light up under the mouse, rounded
    // text boxes and lists, flat check boxes, a title bar in the window's own color and a soft glow of
    // the accent color at the top. The windows keep their own layout; only the look changes.
    static class Skin
    {
        // text boxes and lists get a rounded field drawn around them by their parent
        sealed class Field { public Control C; public int PadX, PadY; }
        static readonly Dictionary<Control, List<Field>> fields = new Dictionary<Control, List<Field>>();
        static readonly HashSet<Control> hot = new HashSet<Control>(), down = new HashSet<Control>();

        public static void Apply(Form f)
        {
            if (f.Tag as string == "skinned") return;
            f.Tag = f.Tag ?? "skinned";
            f.BackColor = Theme.Surface;
            Walk(f);
            // the glow at the top, behind everything
            f.Paint += (s, e) =>
            {
                var r = new Rectangle(0, 0, f.ClientSize.Width, Math.Min(f.ClientSize.Height, Theme.P(110)));
                if (r.Width <= 0 || r.Height <= 0) return;
                using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Theme.Alpha(Theme.Accent, 34), Theme.Alpha(Theme.Accent, 0), 90f)) { b.WrapMode = WrapMode.TileFlipXY; e.Graphics.FillRectangle(b, r); }
            };
            f.ControlAdded += (s, e) => Walk(e.Control);
            if (f.IsHandleCreated) Title(f); else f.HandleCreated += (s, e) => Title(f);
        }

        // Windows 11: the title bar and border in the window's colors, and round corners
        static void Title(Form f)
        {
            if (!App.IsWindows) return;
            try
            {
                Win.DarkTitle(f.Handle);
                int cap = Win.ColorToBgr(Theme.Surface), text = Win.ColorToBgr(Theme.Text), border = Win.ColorToBgr(Theme.Mix(Theme.Surface, Theme.Accent, 0.35f)), round = 2;
                Win.Dwm(f.Handle, 35, cap); Win.Dwm(f.Handle, 36, text); Win.Dwm(f.Handle, 34, border); Win.Dwm(f.Handle, 33, round);
            }
            catch { }
        }

        static void Walk(Control c)
        {
            Style(c);
            foreach (Control k in c.Controls) Walk(k);
            c.ControlAdded += (s, e) => Walk(e.Control);
        }

        static void Style(Control c)
        {
            switch (c)
            {
                case Button b: Button(b); break;
                case TextBox t when t.BorderStyle != BorderStyle.None || t.Tag as string == "field":
                    t.BorderStyle = BorderStyle.None; t.BackColor = Theme.Surface2; t.ForeColor = Theme.Text;
                    AddField(t, Theme.P(10), Theme.P(t.Multiline ? 8 : 6));
                    break;
                case ListBox l:
                    l.BorderStyle = BorderStyle.None; if (l.BackColor == SystemColors.Window) l.BackColor = Theme.Bg;
                    AddField(l, Theme.P(6), Theme.P(6));
                    break;
                case ListView v:
                    v.BorderStyle = BorderStyle.None; v.BackColor = Theme.Bg; v.ForeColor = Theme.Text;
                    AddField(v, Theme.P(6), Theme.P(6));
                    if (v.View == View.Details && !v.OwnerDraw) DarkHeaders(v);
                    break;
                case ComboBox cb:
                    cb.FlatStyle = FlatStyle.Flat; cb.BackColor = Theme.Surface2; cb.ForeColor = Theme.Text;
                    break;
                case CheckBox ck:
                    ck.FlatStyle = FlatStyle.Flat; ck.BackColor = Color.Transparent; ck.ForeColor = Theme.Text;
                    ck.FlatAppearance.BorderColor = Theme.Faint; ck.FlatAppearance.CheckedBackColor = Theme.Accent; ck.FlatAppearance.MouseOverBackColor = Theme.Surface2;
                    break;
                case RadioButton rb:
                    rb.FlatStyle = FlatStyle.Flat; rb.BackColor = Color.Transparent; rb.ForeColor = Theme.Text;
                    rb.FlatAppearance.BorderColor = Theme.Faint; rb.FlatAppearance.CheckedBackColor = Theme.Accent;
                    break;
                case Label lb when !(lb is LinkLabel):
                    if (lb.Parent is Form) lb.BackColor = Color.Transparent;
                    break;
            }
        }

        // a table's column names on dark, in the small caps style the pages use (the rows draw as before)
        static void DarkHeaders(ListView v)
        {
            v.OwnerDraw = true;
            // the last column reaches the edge, so no plain light strip is left beside the names
            void Fill()
            {
                if (v.Columns.Count == 0 || v.IsDisposed) return;
                int rest = v.ClientSize.Width; for (int i = 0; i < v.Columns.Count - 1; i++) rest -= v.Columns[i].Width;
                if (rest > Theme.P(60)) v.Columns[v.Columns.Count - 1].Width = rest;
            }
            v.Resize += (s, e) => Fill(); v.HandleCreated += (s, e) => Fill();
            v.DrawItem += (s, e) => e.DrawDefault = true;
            v.DrawSubItem += (s, e) => e.DrawDefault = true;
            v.DrawColumnHeader += (s, e) =>
            {
                using (var b = new SolidBrush(Theme.Surface)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var p = new Pen(Theme.Hair)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                var r = Rectangle.Inflate(e.Bounds, -Theme.P(6), 0);
                TextRenderer.DrawText(e.Graphics, (e.Header.Text ?? "").ToUpperInvariant(), Theme.Font(10.5f, FontStyle.Bold), r, Theme.Sub,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        // ---- buttons: a rounded pill; the accent color for the main one
        static void Button(Button b)
        {
            if (b.Tag as string == "skin") return;
            b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0; b.UseVisualStyleBackColor = false;
            b.FlatAppearance.MouseOverBackColor = b.BackColor; b.FlatAppearance.MouseDownBackColor = b.BackColor;
            b.Cursor = Cursors.Hand;
            b.MouseEnter += (s, e) => { hot.Add(b); b.Invalidate(); };
            b.MouseLeave += (s, e) => { hot.Remove(b); down.Remove(b); b.Invalidate(); };
            b.MouseDown += (s, e) => { down.Add(b); b.Invalidate(); };
            b.MouseUp += (s, e) => { down.Remove(b); b.Invalidate(); };
            b.EnabledChanged += (s, e) => b.Invalidate();
            b.Paint += (s, e) => PaintButton(b, e.Graphics);
        }

        static void PaintButton(Button b, Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var back = b.Parent?.BackColor ?? Theme.Surface;
            if (back.A < 255) back = Theme.Surface;
            using (var br = new SolidBrush(back)) g.FillRectangle(br, b.ClientRectangle);
            bool primary = b.BackColor.ToArgb() == Theme.Accent.ToArgb();
            bool over = hot.Contains(b) && b.Enabled, press = down.Contains(b) && b.Enabled;
            Color fill = primary ? Theme.Accent : Theme.Surface2;
            if (over) fill = Theme.Mix(fill, Color.White, primary ? 0.12f : 0.07f);
            if (press) fill = Theme.Mix(fill, Color.Black, 0.12f);
            if (!b.Enabled) fill = Theme.Mix(fill, back, 0.55f);
            var r = new RectangleF(0.5f, 0.5f, b.Width - 1, b.Height - 1);
            float rad = Math.Min(r.Height / 2, Theme.F(20));
            using (var p = Theme.Round(r, rad)) using (var br = new SolidBrush(fill)) g.FillPath(br, p);
            if (!primary)
                using (var p = Theme.Round(r, rad)) using (var pen = new Pen(Theme.Alpha(Color.White, over ? 40 : 22))) g.DrawPath(pen, p);
            var fg = primary ? Theme.OnAccent : Theme.Text;
            if (!b.Enabled) fg = Theme.Mix(fg, back, 0.5f);
            TextRenderer.DrawText(g, b.Text, b.Font, Rectangle.Round(r), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        // ---- fields: a rounded box drawn on the parent around a text box or list, lit when it has the focus
        static void AddField(Control c, int padX, int padY)
        {
            if (c.Tag as string == "skin-field") return;
            if (c.Tag == null) c.Tag = "skin-field";
            var parent = c.Parent;
            if (parent == null) { c.ParentChanged += (s, e) => { if (c.Parent != null) Hook(c.Parent, new Field { C = c, PadX = padX, PadY = padY }); }; return; }
            Hook(parent, new Field { C = c, PadX = padX, PadY = padY });
        }

        static void Hook(Control parent, Field f)
        {
            if (!fields.TryGetValue(parent, out var list))
            {
                fields[parent] = list = new List<Field>();
                parent.Paint += (s, e) => PaintFields(parent, e.Graphics);
                parent.Disposed += (s, e) => fields.Remove(parent);
            }
            list.Add(f);
            void Again(object s, EventArgs e) => parent.Invalidate();
            f.C.LocationChanged += Again; f.C.SizeChanged += Again; f.C.VisibleChanged += Again;
            f.C.GotFocus += Again; f.C.LostFocus += Again;
            parent.Invalidate();
        }

        public static Rectangle FrameOf(Control c, int padX, int padY) => Rectangle.Inflate(c.Bounds, padX, padY);

        static void PaintFields(Control parent, Graphics g)
        {
            if (!fields.TryGetValue(parent, out var list)) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var f in list)
            {
                if (!f.C.Visible || f.C.IsDisposed) continue;
                var r = FrameOf(f.C, f.PadX, f.PadY);
                bool focus = f.C.Focused || f.C.ContainsFocus;
                float rad = Math.Min(Theme.F(12), r.Height / 2f);
                using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), rad))
                {
                    using (var b = new SolidBrush(f.C.BackColor)) g.FillPath(b, p);
                    using (var pen = new Pen(focus ? Theme.Alpha(Theme.Accent, 220) : Theme.Alpha(Color.White, 26), focus ? 1.6f : 1f)) g.DrawPath(pen, p);
                }
            }
        }
    }
}
