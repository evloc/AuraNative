using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // The equalizer window: on/off, a preset, and 10 sliders (drag one to make your own "Custom").
    sealed class EqForm : DarkForm
    {
        readonly MainForm shell;
        readonly CheckBox on;
        readonly ComboBox preset;
        readonly Panel bands;
        readonly Label note;
        readonly double[] shown = new double[10];
        int drag = -1;
        bool loading;

        public EqForm(MainForm shell) : base("Equalizer", 620, 420)
        {
            this.shell = shell;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            int x = Theme.P(22);
            on = new CheckBox { Text = "Equalizer on", ForeColor = Theme.Text, Font = Theme.Font(14, FontStyle.Regular, true), Checked = shell.Prefs.Eq >= 0 };
            on.SetBounds(x, Theme.P(18), Theme.P(200), Theme.P(30));
            var pl = Lbl("Preset"); pl.SetBounds(Theme.P(300), Theme.P(18), Theme.P(64), Theme.P(30));
            preset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Surface2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Font = Theme.Font(13) };
            foreach (var p in Eq.Presets) preset.Items.Add(p.name);
            preset.SetBounds(Theme.P(364), Theme.P(18), Theme.P(234), Theme.P(30));
            bands = new DoubleBufferedPanel { BackColor = Theme.Surface2 };
            bands.SetBounds(x, Theme.P(64), Theme.P(576), Theme.P(260));
            bands.Paint += PaintBands;
            bands.MouseDown += (s, e) => { drag = BandAt(e.X); DragTo(e.Y); };
            bands.MouseMove += (s, e) => { if (drag >= 0 && e.Button == MouseButtons.Left) DragTo(e.Y); };
            bands.MouseUp += (s, e) => drag = -1;
            bands.MouseDoubleClick += (s, e) => { int b = BandAt(e.X); if (b >= 0) { drag = b; SetBand(b, 0); drag = -1; } };
            note = Lbl("", Theme.Faint, 12f);
            note.SetBounds(x, Theme.P(332), Theme.P(576), Theme.P(36)); note.TextAlign = ContentAlignment.TopLeft;
            var close = Btn("Done", true); close.SetBounds(Theme.P(488), Theme.P(370), Theme.P(110), Theme.P(36));
            close.Click += (s, e) => Close();
            var reset = Btn("Reset", false); reset.SetBounds(Theme.P(368), Theme.P(370), Theme.P(110), Theme.P(36));
            reset.Click += (s, e) => { preset.SelectedIndex = 0; on.Checked = true; };
            AcceptButton = close;
            Controls.AddRange(new Control[] { on, pl, preset, bands, note, reset, close });

            loading = true;
            int pi = shell.Prefs.Eq >= 0 ? shell.Prefs.Eq : Math.Max(0, shell.Prefs.EqLast);
            preset.SelectedIndex = Math.Max(0, Math.Min(Eq.Presets.Length - 1, pi));
            Show(preset.SelectedIndex);
            loading = false;
            on.CheckedChanged += (s, e) => Apply();
            preset.SelectedIndexChanged += (s, e) => { if (loading) return; Show(preset.SelectedIndex); if (!on.Checked) on.Checked = true; else Apply(); };
            Note();
        }

        sealed class DoubleBufferedPanel : Panel { public DoubleBufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; } }

        void Show(int p)
        {
            var g = Eq.Presets[p].gains ?? Enumerable.Range(0, 10).Select(i => i < shell.Prefs.EqGains.Count ? shell.Prefs.EqGains[i] : 0).ToArray();
            for (int i = 0; i < 10; i++) shown[i] = g[i];
            bands.Invalidate();
        }

        void Apply()
        {
            bool wasEver = Eq.EverOn;
            int p = on.Checked ? preset.SelectedIndex : -1;
            if (p >= 0) shell.Prefs.EqLast = p;
            if (preset.SelectedIndex == Eq.CustomIndex) shell.Prefs.EqGains = shown.ToList();
            shell.Prefs.Eq = p;
            shell.Prefs.Save();
            Eq.Failed = false;
            Eq.Set(p, shell.Prefs.EqGains);
            if (p >= 0 && !wasEver) MfAudio.EqTurnedOn();
            shell.Bar.Invalidate();
            Note();
            bands.Invalidate();
        }

        void Note()
        {
            note.Text = Eq.Failed ? "The equalizer hit a problem and turned itself off. Turn it on to try again."
                : !on.Checked ? "Off — the music plays exactly as it is."
                : "Drag a slider to make your own (Custom); double-click one to put it back to 0. When you boost, AURA turns the sound down a little first so loud songs don't distort.";
        }

        // ---- the sliders, drawn
        RectangleF Area => new RectangleF(Theme.F(50), Theme.F(18), bands.Width - Theme.F(70), bands.Height - Theme.F(52));
        float ColX(int i) { var a = Area; return a.X + a.Width * (i + 0.5f) / 10f; }
        float YOf(double db) { var a = Area; return a.Y + (float)((Eq.Max - db) / (2 * Eq.Max)) * a.Height; }
        int BandAt(int x) { for (int i = 0; i < 10; i++) if (Math.Abs(x - ColX(i)) < Area.Width / 20f) return i; return -1; }

        void DragTo(int y)
        {
            if (drag < 0) return;
            var a = Area;
            double db = Eq.Max - (y - a.Y) / a.Height * 2 * Eq.Max;
            SetBand(drag, Math.Round(Math.Max(-Eq.Max, Math.Min(Eq.Max, db)) * 2) / 2);
        }

        void SetBand(int b, double db)
        {
            shown[b] = db;
            // dragging makes it your own
            if (preset.SelectedIndex != Eq.CustomIndex) { loading = true; preset.SelectedIndex = Eq.CustomIndex; loading = false; }
            if (!on.Checked) { on.Checked = true; return; }   // Apply() runs from the check box
            Apply();
        }

        void PaintBands(object s, PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Setup(g);
            var a = Area;
            bool live = on.Checked;
            using (var pen = new Pen(Theme.Alpha(Color.White, 22)))
                foreach (var db in new[] { 12, 6, 0, -6, -12 })
                {
                    float y = YOf(db);
                    g.DrawLine(pen, a.X, y, a.Right, y);
                    Theme.Write(g, (db > 0 ? "+" : "") + db + " dB", Theme.Font(10.5f), Theme.Faint, new RectangleF(0, y - Theme.F(9), a.X - Theme.F(6), Theme.F(18)), Theme.Right);
                }
            // the curve through the bands
            var pts = Enumerable.Range(0, 10).Select(i => new PointF(ColX(i), YOf(shown[i]))).ToArray();
            using (var pen = new Pen(live ? Theme.Alpha(Theme.Accent, 160) : Theme.Alpha(Color.White, 40), Theme.F(2.5f))) g.DrawCurve(pen, pts, 0.4f);
            for (int i = 0; i < 10; i++)
            {
                float cx = ColX(i);
                using (var pen = new Pen(Theme.Alpha(Color.White, 30), Theme.F(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, cx, a.Y, cx, a.Bottom);
                float r = Theme.F(drag == i ? 9 : 7);
                using (var b = new SolidBrush(live ? Theme.Accent : Theme.Faint)) g.FillEllipse(b, cx - r, pts[i].Y - r, 2 * r, 2 * r);
                Theme.Write(g, Eq.BandNames[i], Theme.Font(11.5f), Theme.Sub, new RectangleF(cx - Theme.F(24), a.Bottom + Theme.F(8), Theme.F(48), Theme.F(18)), Theme.Center);
                if (Math.Abs(shown[i]) >= 0.5) Theme.Write(g, (shown[i] > 0 ? "+" : "") + shown[i].ToString("0.#"), Theme.Font(10f), Theme.Faint, new RectangleF(cx - Theme.F(24), a.Y - Theme.F(17), Theme.F(48), Theme.F(16)), Theme.Center);
            }
        }

        // for the tests
        internal void TestPreset(int i) => preset.SelectedIndex = i;
        internal void TestOn(bool v) => on.Checked = v;
        internal void TestDrag(int band, double db) { drag = band; SetBand(band, db); drag = -1; }
        internal double[] TestShown => (double[])shown.Clone();
    }
}
