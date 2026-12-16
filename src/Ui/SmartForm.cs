using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Make or change a smart playlist: a name, some rules, how to sort and how many songs.
    // Shows how many songs match while you edit.
    sealed class SmartForm : DarkForm
    {
        readonly IShell shell;
        readonly TextBox name;
        readonly ComboBox match, sort, limit;
        readonly Panel rulesPanel;
        readonly Button add, save, cancel;
        readonly Label count;
        readonly List<Row> rows = new List<Row>();
        public SmartList Result;

        static readonly int[] Limits = { 0, 25, 50, 100, 250, 500 };

        sealed class Row { public ComboBox Field, Op; public TextBox Value; public Button Remove; }

        public SmartForm(IShell shell, SmartList start) : base(start == null ? "New smart playlist" : "Edit smart playlist", 760, 560)
        {
            this.shell = shell;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            int x = Theme.P(22), w = Theme.P(716), y = Theme.P(18);
            var nl = Lbl("Name"); nl.SetBounds(x, y, Theme.P(70), Theme.P(32));
            name = Box(start?.Name ?? ""); name.SetBounds(x + Theme.P(70), y, Theme.P(420), Theme.P(32)); y += Theme.P(48);

            var ml = Lbl("Songs that match"); ml.SetBounds(x, y, Theme.P(150), Theme.P(30));
            match = Combo(new[] { "all of these rules", "any of these rules" }, start != null && start.Any ? 1 : 0);
            match.SetBounds(x + Theme.P(150), y, Theme.P(220), Theme.P(30)); y += Theme.P(42);

            rulesPanel = new Panel { AutoScroll = true, BackColor = Theme.Surface };
            rulesPanel.SetBounds(x, y, w, Theme.P(250)); y += Theme.P(256);
            add = Btn("+  Add a rule", false); add.SetBounds(x, y, Theme.P(160), Theme.P(34)); y += Theme.P(50);
            add.Click += (s, e) => { AddRow(new SmartRule()); Count(); };

            var sl = Lbl("Sort by"); sl.SetBounds(x, y, Theme.P(70), Theme.P(30));
            sort = Combo(Smart.Sorts.Select(s => s.name), Math.Max(0, Array.FindIndex(Smart.Sorts, s => s.key == (start?.Sort ?? "added"))));
            sort.SetBounds(x + Theme.P(70), y, Theme.P(220), Theme.P(30));
            var ll = Lbl("Songs"); ll.SetBounds(x + Theme.P(320), y, Theme.P(60), Theme.P(30));
            limit = Combo(Limits.Select(n => n == 0 ? "All that match" : "At most " + n), Math.Max(0, Array.IndexOf(Limits, start?.Limit ?? 0)));
            limit.SetBounds(x + Theme.P(380), y, Theme.P(180), Theme.P(30)); y += Theme.P(46);

            count = Lbl("", Theme.AccentText, 13.5f); count.SetBounds(x, Theme.P(508), Theme.P(440), Theme.P(36));
            save = Btn("Save", true); save.SetBounds(Theme.P(628), Theme.P(508), Theme.P(110), Theme.P(36));
            cancel = Btn("Cancel", false); cancel.SetBounds(Theme.P(508), Theme.P(508), Theme.P(110), Theme.P(36));
            save.Click += (s, e) => { Result = Build(); Result.Id = start?.Id ?? 0; DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = save; CancelButton = cancel;
            Controls.AddRange(new Control[] { nl, name, ml, match, rulesPanel, add, sl, sort, ll, limit, count, save, cancel });

            var rules = start?.Rules.Count > 0 ? start.Rules : new List<SmartRule> { new SmartRule() };
            foreach (var r in rules) AddRow(r);
            match.SelectedIndexChanged += (s, e) => Count();
            sort.SelectedIndexChanged += (s, e) => Count();
            limit.SelectedIndexChanged += (s, e) => Count();
            Count();
        }

        static ComboBox Combo(IEnumerable<string> items, int sel)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Surface2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Font = Theme.Font(13) };
            foreach (var i in items) c.Items.Add(i);
            if (c.Items.Count > 0) c.SelectedIndex = Math.Max(0, Math.Min(c.Items.Count - 1, sel));
            return c;
        }

        void AddRow(SmartRule r)
        {
            var row = new Row();
            int fi = Math.Max(0, Array.FindIndex(Smart.Fields, f => f.key == r.Field));
            row.Field = Combo(Smart.Fields.Select(f => f.name), fi);
            row.Op = Combo(new string[0], 0);
            row.Value = Box(r.Value);
            row.Value.Font = Theme.Font(13);
            row.Remove = Btn("✕", false);
            FillOps(row, r.Op);
            row.Field.SelectedIndexChanged += (s, e) => { FillOps(row, null); Count(); };
            row.Op.SelectedIndexChanged += (s, e) => { ShowValue(row); Count(); };
            row.Value.TextChanged += (s, e) => Count();
            row.Remove.Click += (s, e) =>
            {
                if (rows.Count <= 1) { row.Value.Text = ""; return; }
                rows.Remove(row);
                foreach (var c in new Control[] { row.Field, row.Op, row.Value, row.Remove }) { rulesPanel.Controls.Remove(c); c.Dispose(); }
                rulesPanel.Invalidate();
                Place(); Count();
            };
            rows.Add(row);
            rulesPanel.Controls.AddRange(new Control[] { row.Field, row.Op, row.Value, row.Remove });
            Place();
        }

        void FillOps(Row row, string want)
        {
            var kind = Smart.Fields[Math.Max(0, row.Field.SelectedIndex)].kind;
            var ops = Smart.OpsFor(kind);
            row.Op.Items.Clear();
            foreach (var o in ops) row.Op.Items.Add(o.name);
            row.Op.SelectedIndex = Math.Max(0, Array.FindIndex(ops, o => o.key == want));
            ShowValue(row);
        }

        void ShowValue(Row row)
        {
            var r = RuleOf(row);
            row.Value.Visible = Smart.NeedsValue(r);
        }

        void Place()
        {
            int y = Theme.P(8) - (rulesPanel.VerticalScroll.Visible ? rulesPanel.VerticalScroll.Value : 0);
            foreach (var r in rows)
            {
                r.Field.SetBounds(0, y, Theme.P(190), Theme.P(30));
                r.Op.SetBounds(Theme.P(200), y, Theme.P(210), Theme.P(30));
                r.Value.SetBounds(Theme.P(432), y + Theme.P(4), Theme.P(196), Theme.P(24));
                r.Remove.SetBounds(Theme.P(648), y, Theme.P(36), Theme.P(30));
                y += Theme.P(40);
            }
            add.Enabled = rows.Count < 12;
        }

        SmartRule RuleOf(Row row)
        {
            var f = Smart.Fields[Math.Max(0, row.Field.SelectedIndex)];
            var ops = Smart.OpsFor(f.kind);
            return new SmartRule { Field = f.key, Op = ops[Math.Max(0, Math.Min(ops.Length - 1, row.Op.SelectedIndex))].key, Value = row.Value.Text.Trim() };
        }

        SmartList Build() => new SmartList
        {
            Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : "Smart playlist",
            Any = match.SelectedIndex == 1,
            Rules = rows.Select(RuleOf).ToList(),
            Sort = Smart.Sorts[Math.Max(0, sort.SelectedIndex)].key,
            Limit = Limits[Math.Max(0, limit.SelectedIndex)],
        };

        void Count()
        {
            if (count == null) return;
            var n = Smart.Run(Build(), shell.Lib.Tracks, Library.Now).Count;
            count.Text = n == 0 ? "No songs match yet" : Theme.Count(n, "song") + " match right now — the list keeps itself up to date";
        }

        // for the tests: fill the form like a person would
        internal void TestSet(string listName, bool any, params (int field, int op, string value)[] rules)
        {
            name.Text = listName;
            match.SelectedIndex = any ? 1 : 0;
            while (rows.Count < rules.Length) AddRow(new SmartRule());
            for (int i = 0; i < rules.Length; i++) { rows[i].Field.SelectedIndex = rules[i].field; rows[i].Op.SelectedIndex = rules[i].op; rows[i].Value.Text = rules[i].value; }
        }
        internal string TestCount => count.Text;
        internal void TestSave() => save.PerformClick();
    }
}
