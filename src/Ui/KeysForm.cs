using System;
using System.Drawing;
using System.Windows.Forms;

namespace Aura
{
    // the keyboard shortcuts, shown with ? (Shift+/)
    sealed class KeysForm : Form
    {
        public static readonly (string keys, string does)[] List =
        {
            ("Space", "Play / pause"),
            ("Ctrl+→  /  Ctrl+←", "Next / previous song"),
            ("Shift+→  /  Shift+←", "Jump 10 seconds"),
            ("Ctrl+↑  /  Ctrl+↓", "Volume"),
            ("N  or  Ctrl+L", "Now Playing"),
            ("K  or  F11", "Full screen"),
            ("H  (full screen)", "Hide or show the buttons"),
            ("Q", "Up next"),
            ("R", "Song radio from the song that's playing"),
            ("M  or  Ctrl+M", "Mini player"),
            ("P  or  Ctrl+P", "Performance mode"),
            ("F", "Favorite the song that's playing"),
            ("1–5,  0", "Rate it, clear the rating"),
            ("B", "Bookmark this moment"),
            ("[   ]   \\", "Loop start, loop end, loop off"),
            ("Ctrl+K", "Quick search"),
            ("/  or  Ctrl+F", "Search"),
            ("Ctrl+Z", "Undo the last change"),
            ("Alt+←  /  Alt+→", "Back / forward"),
            ("?", "These shortcuts"),
        };

        public KeysForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Surface; Text = "Keyboard shortcuts";
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter || e.KeyCode == Keys.OemQuestion) Close(); };
            Controls.Add(new KeysView(Close) { Dock = DockStyle.Fill });
            Size = new Size(Theme.P(600), (int)Math.Min(Screen.FromPoint(Cursor.Position).WorkingArea.Height * 0.9f, Theme.P(150 + List.Length * 34 + 70)));
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (App.IsWindows) try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }
    }

    sealed class KeysView : Canvas
    {
        readonly Action close;
        public KeysView(Action close) { this.close = close; Scrollable = true; BackColor = Theme.Surface; }

        protected override void Draw(Graphics g, RectangleF view)
        {
            float pad = Theme.F(36);
            using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, 0, Width, Theme.F(120)), Theme.Alpha(Theme.Accent, 70), Theme.Alpha(Theme.Accent, 0), 90f))
                g.FillRectangle(b, 0, 0, Width, Theme.F(120));
            Theme.Write(g, "KEYBOARD", Theme.Font(12, FontStyle.Regular, true), Theme.AccentText, new RectangleF(pad, Theme.F(30), Width, Theme.F(20)));
            Theme.Write(g, "Shortcuts", Theme.Font(28, FontStyle.Bold), Theme.Text, new RectangleF(pad, Theme.F(50), Width - pad * 2, Theme.F(42)));
            float y = Theme.F(112), kw = Theme.F(200);
            var kf = Theme.Font(12.5f, FontStyle.Regular, true);
            foreach (var (keys, does) in KeysForm.List)
            {
                // the keys on a small rounded key cap
                float w = Theme.Measure(g, keys, kf) + Theme.F(20);
                var kr = new RectangleF(pad, y + Theme.F(3), Math.Min(w, kw - Theme.F(10)), Theme.F(26));
                Theme.Fill(g, Theme.Surface2, kr, Theme.F(6));
                Theme.Write(g, keys, kf, Theme.Text, kr, Theme.Center);
                Theme.Write(g, does, Theme.Font(14), Theme.Sub, new RectangleF(pad + kw, y, Width - pad * 2 - kw, Theme.F(32)));
                y += Theme.F(34);
            }
            Theme.Write(g, "The single-letter keys work when you're not typing in a box.", Theme.Font(12.5f), Theme.Faint, new RectangleF(pad, y + Theme.F(6), Width - pad * 2, Theme.F(22)));
            ContentHeight = y + Theme.F(90);
            Pill(g, "ok", Width - pad - PillWidth(g, "Got it"), y + Theme.F(34), "Got it", close, true);
        }
    }
}
