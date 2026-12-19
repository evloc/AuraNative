using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Aura
{
    sealed partial class MainForm
    {
        internal void OpenSmartLibrary(IList<Track> selection = null)
        {
            if (Writing) { Toast("Finish saving the current changes first."); return; }
            var tracks = (selection ?? Lib.Tracks).GroupBy(x => x.Id).Select(g => g.First()).ToList();
            if (tracks.Count == 0) { Toast("Add songs to your library first."); return; }
            using (var f = new SmartLibraryForm(this, tracks, selection == null))
                if (f.ShowDialog(this) == DialogResult.OK) RunWrites(f.Jobs, "Smart Library updated tags");
        }
    }

    sealed class SmartLibraryForm : DarkForm
    {
        readonly MainForm host;
        readonly List<Track> all;
        readonly ListBox songs = new ListBox { IntegralHeight = false, HorizontalScrollbar = true };
        readonly ComboBox filter = DropDown(), matches = DropDown();
        readonly TextBox artist = Box(), title = Box();
        readonly Label summary = Lbl(""), status = Lbl(""), filename = Lbl("", Theme.Text, 16), details = Lbl("");
        readonly Label[] old = new Label[6], proposed = new Label[6];
        readonly CheckBox[] fields = new CheckBox[6];
        readonly CheckBox cover = new CheckBox { Text = "Use cover" };
        readonly Label artLabel = Lbl("");
        readonly PictureBox preview = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Bg };
        readonly Button search = Btn("Search catalog", true), local = Btn("Match on this PC", false),
            online = Btn("Identify online…", false), pick = Btn("Find cover…", false),
            queue = Btn("Queue & next", false), save = Btn("Save changes", true), remove = Btn("Remove", false);
        readonly Dictionary<long, (Track song, TagEdit edit, string path, long size, double mtime)> pending =
            new Dictionary<long, (Track, TagEdit, string, long, double)>();
        public List<(Track t, TagEdit e)> Jobs => pending.Values.Select(x => (x.song, x.edit)).ToList();
        Track song;
        List<Track> visible;
        List<SmartSuggestion> suggestions;
        byte[] picture;
        volatile int request;
        volatile int artRequest;
        bool filling;
        static ComboBox DropDown() => new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
        void Place(Control c, int x, int y, int w, int h)
        {
            if (c is ListBox || c is ComboBox) { c.BackColor = Theme.Surface2; c.ForeColor = Theme.Text; }
            if (c is Label l) { l.AutoEllipsis = true; l.UseMnemonic = false; }
            c.SetBounds(Theme.P(x), Theme.P(y), Theme.P(w), Theme.P(h));
            Controls.Add(c);
        }

        public SmartLibraryForm(MainForm owner, List<Track> tracks, bool scan) : base("Smart Library", 978, 636)
        {
            host = owner; all = tracks;
            AutoScroll = true; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
            var screen = Screen.FromControl(owner).WorkingArea;
            Size = new Size(Math.Min(Width, screen.Width), Math.Min(Height, screen.Height));
            Place(Lbl(scan ? "Library review" : "Selected songs", Theme.Text, 20), 20, 12, 270, 34);
            Place(summary, 20, 48, 265, 24);
            Place(filter, 20, 82, 265, 28);
            Place(songs, 20, 120, 265, 443);
            Place(remove, 20, 578, 94, 36);
            Place(save, 123, 578, 162, 36);
            Place(filename, 310, 12, 644, 34);
            Place(details, 310, 48, 644, 24);
            Place(Lbl("Artist"), 310, 82, 210, 20);
            Place(Lbl("Title"), 538, 82, 260, 20);
            Place(artist, 310, 106, 216, 28);
            Place(title, 538, 106, 262, 28);
            Place(search, 812, 101, 142, 34);
            Place(local, 310, 147, 164, 34);
            Place(online, 484, 147, 155, 34);
            Place(Lbl("Catalog search sends artist and title to MusicBrainz and, if needed, iTunes.", null, 12), 653, 142, 301, 44);
            Place(matches, 310, 199, 644, 32);
            matches.DropDownWidth = Theme.P(750);
            Place(status, 310, 233, 644, 44);
            Place(Lbl("Change"), 310, 284, 98, 24);
            Place(Lbl("Current"), 417, 284, 169, 24);
            Place(Lbl("Suggested"), 596, 284, 196, 24);
            for (int i = 0; i < fields.Length; i++)
            {
                int y = 311 + 37 * i;
                fields[i] = new CheckBox { Text = SmartSuggestion.Labels[i] };
                Place(fields[i], 310, y, 104, 32);
                Place(old[i] = Lbl(""), 417, y, 169, 32);
                Place(proposed[i] = Lbl("", Theme.Text), 596, y, 196, 32);
            }
            Place(preview, 807, 283, 147, 147);
            Place(artLabel, 807, 433, 147, 39);
            Place(cover, 807, 472, 147, 28);
            Place(pick, 807, 505, 147, 33);
            Place(Lbl("Check the changes to write to your music file. Existing tags and covers start unchecked."), 310, 538, 644, 32);
            Place(queue, 786, 578, 168, 36);
            Place(Lbl(tracks.Count > 1 ? "Queue songs individually, then save the reviewed changes." : "Nothing changes until you confirm.", null, 12), 310, 579, 462, 34);
            queue.UseMnemonic = false;
            queue.Text = tracks.Count == 1 ? "Apply selected" : "Queue & next";
            save.Visible = remove.Visible = tracks.Count > 1;
            pick.Click += (s, e) => PickCover();
            local.Click += (s, e) => Lookup(1);
            online.Click += (s, e) => Lookup(2);
            search.Click += (s, e) => Lookup(0);
            foreach (var box in new[] { title, artist })
                box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (search.Enabled) Lookup(0); } };
            songs.SelectedIndexChanged += (s, e) => { if (!filling && songs.SelectedIndex >= 0) SelectTrack(visible[songs.SelectedIndex]); };
            matches.SelectedIndexChanged += (s, e) => { if (matches.SelectedIndex >= 0) ShowSuggestion(suggestions[matches.SelectedIndex]); };
            queue.Click += (s, e) => Queue();
            remove.Click += (s, e) => { pending.Remove(song.Id); RefreshList(song); };
            save.Click += (s, e) => SaveChanges();
            filter.Items.AddRange(new[] { "Needs attention", "Missing title or artist", "Missing cover", "Missing album", "Missing year", "Missing genre or number", "All songs", "Queued changes" });
            filter.SelectedIndexChanged += (s, e) => RefreshList(null);
            filter.SelectedIndex = scan && tracks.Any(t => SmartSuggestion.Missing(t) != "") ? 0 : 6;
        }

        string Row(Track t) => (pending.ContainsKey(t.Id) ? "✓  " : "") + t.Name + (t.Artist.Length > 0 ? "  ·  " + t.Artist : "");
        void RefreshList(Track preferred)
        {
            bool Include(Track t) => filter.SelectedIndex switch {
                0 => SmartSuggestion.Missing(t) != "", 1 => string.IsNullOrWhiteSpace(t.Title) || string.IsNullOrWhiteSpace(t.Artist),
                2 => !t.HasArt, 3 => string.IsNullOrWhiteSpace(t.Album), 4 => string.IsNullOrWhiteSpace(t.Year),
                5 => string.IsNullOrWhiteSpace(t.Genre) || t.TrackNo < 1, 7 => pending.ContainsKey(t.Id), _ => true };
            visible = all.Where(Include).ToList();
            filling = true;
            songs.BeginUpdate(); songs.Items.Clear(); songs.Items.AddRange(visible.Select(Row).ToArray()); songs.EndUpdate();
            filling = false;
            summary.Text = visible.Count + " of " + all.Count + " songs  ·  " + pending.Count + " queued";
            save.Text = "Save " + Theme.Count(pending.Count, "song");
            save.Enabled = pending.Count > 0;
            if (visible.Count > 0) songs.SelectedIndex = Math.Max(0, visible.IndexOf(preferred));
            else SelectTrack(null);
        }

        void Ready(bool ready)
        {
            bool available = ready && song != null;
            search.Enabled = online.Enabled = local.Enabled = artist.Enabled = title.Enabled = matches.Enabled = pick.Enabled = available;
            queue.Enabled = available && TagWriter.CanWrite(song.Path);
            remove.Enabled = available && pending.ContainsKey(song.Id);
        }

        void SelectTrack(Track t)
        {
            ++request; ++artRequest; song = t;
            Ready(true);
            if (song == null)
            {
                filename.Text = "No songs in this view"; details.Text = artist.Text = title.Text = status.Text = "";
                matches.Items.Clear();
                for (int i = 0; i < fields.Length; i++) { fields[i].Enabled = fields[i].Checked = false; old[i].Text = proposed[i].Text = ""; }
                SetArt(null, "", false); return;
            }
            var file = SmartSuggestion.FromFile(t, host.Lib.Tracks);
            artist.Text = t.Artist.Length > 0 ? t.Artist : file.Artist;
            title.Text = t.Title.Length > 0 ? t.Title : file.Title;
            filename.Text = Path.GetFileName(t.Path) + "  ·  " + Theme.Time(t.Duration);
            var missing = SmartSuggestion.Missing(t);
            details.Text = !TagWriter.CanWrite(t.Path) ? "Read only. AURA cannot edit this format." :
                missing.Length > 0 ? "Missing   " + missing : "All fields present";
            var options = new List<SmartSuggestion> { file };
            if (pending.TryGetValue(t.Id, out var change))
            {
                var e = change.edit;
                int.TryParse(e.Track, out var n);
                options.Insert(0, new SmartSuggestion { Source = "Queued changes", Title = e.Title, Artist = e.Artist, Album = e.Album, Year = e.Year, Genre = e.Genre, TrackNo = n });
            }
            ShowOptions(options);
        }

        void ShowOptions(List<SmartSuggestion> options)
        {
            suggestions = options; matches.Items.Clear();
            foreach (var x in options)
                matches.Items.Add(string.Join("  ·  ", new[] { x.Source, x.Title, x.Artist, x.Album, x.Year, x.Duration > 0 ? Theme.Time(x.Duration) : "", x.Version }.Where(v => !string.IsNullOrWhiteSpace(v))));
            matches.SelectedIndex = 0;
        }

        async void Lookup(int kind)
        {
            var t = song;
            var a = artist.Text.Trim(); var name = title.Text.Trim();
            if (kind == 0 && name.Length == 0) { status.Text = "Enter a title to search the catalog."; return; }
            var token = ++request;
            Ready(false);
            string before = status.Text;
            status.Text = kind == 1 ? "Comparing sound with indexed songs on this PC…" : kind == 2 ? "Identifying online…" : "Searching the catalog…";
            try
            {
                List<SmartSuggestion> hits;
                if (kind == 2)
                {
                    var found = await ExternalRecognition.RecognizeAsync(this, t);
                    if (token != request) return;
                    if (found == null) { status.Text = before; return; }
                    hits = new List<SmartSuggestion> { found };
                }
                else if (kind == 1)
                {
                    var index = host.Lib.Tracks.ToList();
                    hits = await Task.Run(() => SmartSuggestion.Recognize(t, index, host.Sound, () => token != request));
                }
                else hits = await Task.Run(() => SmartCatalog.Search(t, a, name, () => token != request));
                if (token != request) return;
                if (hits.Count == 0)
                    status.Text = kind == 1 ? "No matching indexed audio. Check Listening in Settings or try Identify online." :
                        "No catalog matches. Try a shorter title or leave the artist blank.";
                else ShowOptions(hits);
            }
            catch (Exception ex) { if (token == request) status.Text = "Lookup failed. " + ex.Message; }
            finally { if (token == request) Ready(true); }
        }

        async void ShowSuggestion(SmartSuggestion item)
        {
            var token = ++artRequest;
            bool queued = item.Source == "Queued changes";
            var current = SmartSuggestion.Current(song); var next = item.Values;
            var defaults = item.Defaults(song);
            for (int i = 0; i < fields.Length; i++)
            {
                old[i].Text = string.IsNullOrWhiteSpace(current[i]) ? "—" : current[i];
                proposed[i].Text = string.IsNullOrWhiteSpace(next[i]) ? "—" : next[i];
                fields[i].Enabled = next[i].Length > 0 && next[i] != current[i];
                fields[i].Checked = fields[i].Enabled && (queued || defaults[i]);
            }
            status.Text = queued ? "These changes are queued for saving." :
                item.Alternate(song) ? "This may be a different version or edit. Check the duration and title before choosing any changes." :
                item.Recognized ? "Matched by sound. Confirm the recording and album before saving." :
                item.Source == "File name" ? "Suggestions from the file name. Search the catalog or compare the recording by sound." :
                "Choose a recording above. Confirm the artist, album and duration before saving.";
            if (item.Recognized) { artist.Text = item.Artist; title.Text = item.Title; }
            if (queued) { SetArt(pending[song.Id].edit.Picture, "Queued cover", true); return; }
            bool localArt = item.CoverPath != null;
            if (!localArt && string.IsNullOrWhiteSpace(item.CoverUrl)) { SetArt(null, "No suggestion", false); return; }
            SetArt(null, "Loading cover…", false);
            try
            {
                var data = await Task.Run(() =>
                {
                    if (localArt) return Editing.CoverBytes(Tags.Read(item.CoverPath, true).Picture);
                    try { return Editing.CoverBytes(Net.Bytes(item.CoverUrl)); }
                    catch when (item.CoverFallback != null && token == artRequest) { return Editing.CoverBytes(Net.Bytes(item.CoverFallback)); }
                });
                if (token == artRequest) SetArt(data, localArt ? "From your library" : item.Source == "MusicBrainz" ? "Cover Art Archive" : item.Source, !song.HasArt && item.Preselect(song));
            }
            catch { if (token == artRequest) SetArt(null, "Cover unavailable", false); }
        }

        void SetArt(byte[] bytes, string label, bool use)
        {
            preview.Image?.Dispose(); preview.Image = null;
            if (bytes != null)
                using (var stream = new MemoryStream(bytes))
                using (var image = Image.FromStream(stream)) preview.Image = new Bitmap(image);
            picture = bytes;
            artLabel.Text = label;
            cover.Text = song?.HasArt == true ? "Replace cover" : "Use cover";
            cover.Enabled = bytes != null; cover.Checked = use && bytes != null;
        }

        void PickCover()
        {
            using (var f = new CoverFinderForm((artist.Text + " " + title.Text).Trim(), 0))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Result == null) return;
                ++artRequest;
                SetArt(f.Result, "Chosen cover", !song.HasArt);
            }
        }

        void Queue()
        {
            var edit = SmartSuggestion.Edit(song, suggestions[matches.SelectedIndex].Values, fields.Select(x => x.Checked).ToArray(), cover.Checked ? picture : null);
            if (!edit.Any) { status.Text = "Check at least one change first."; return; }
            pending[song.Id] = (song, edit, song.Path, song.Size, song.Mtime);
            if (all.Count == 1) { SaveChanges(); return; }
            var next = visible.Skip(songs.SelectedIndex + 1).Concat(visible).FirstOrDefault(x => !pending.ContainsKey(x.Id));
            RefreshList(next ?? song);
        }

        void SaveChanges()
        {
            if (host.Writing) { status.Text = "Another save is running. Try again in a moment."; return; }
            var changed = pending.Values.FirstOrDefault(j =>
            {
                try
                {
                    var file = new FileInfo(FileX.Long(j.path));
                    return host.Lib.Get(j.song.Id)?.Path != j.path || file.Length != j.size ||
                        Math.Abs((file.LastWriteTimeUtc - new DateTime(1970, 1, 1)).TotalSeconds - j.mtime) > 0.01;
                }
                catch { return true; }
            });
            if (changed.song != null)
            {
                MessageBox.Show(this, changed.song.Name + " changed or is unavailable. Remove it from the queue or rescan your library before saving.", "Smart Library");
                return;
            }
            string warning = pending.Values.Any(x => x.edit.Picture != null) ? "\n\nUndo restores text tags only. Cover changes cannot be undone." : "";
            if (MessageBox.Show(this, "Write the reviewed changes to " + Theme.Count(pending.Count, "song") + "?" + warning, "Smart Library",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) DialogResult = DialogResult.OK;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && DialogResult != DialogResult.OK && all.Count > 1 && pending.Count > 0 &&
                MessageBox.Show(this, "Discard the queued changes?", "Smart Library", MessageBoxButtons.YesNo) != DialogResult.Yes) e.Cancel = true;
            if (!e.Cancel) { ++request; ++artRequest; }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ++request; ++artRequest; preview.Image?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
