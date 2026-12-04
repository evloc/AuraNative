using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Aura
{
    // shared look for AURA's small windows
    class DarkForm : Form
    {
        public DarkForm(string title, int w, int h)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Surface; ForeColor = Theme.Text; Font = Theme.Font(13.5f);
            ClientSize = new Size(Theme.P(w), Theme.P(h));
            ShowInTaskbar = false; MinimizeBox = false;
            HandleCreated += (s, e) => Win.DarkTitle(Handle);
        }

        protected override void OnLoad(EventArgs e) { Skin.Apply(this); base.OnLoad(e); }

        public static Button Btn(string text, bool primary)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = primary ? Theme.Accent : Theme.Surface2, ForeColor = primary ? Theme.OnAccent : Theme.Text, Font = Theme.Font(13.5f, FontStyle.Regular, true), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        public static TextBox Box(string text = "") => new TextBox { Text = text ?? "", BackColor = Theme.Surface2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(14.5f) };
        public static Label Lbl(string text, Color? c = null, float size = 13) => new Label { Text = text, AutoSize = false, ForeColor = c ?? Theme.Sub, Font = Theme.Font(size), TextAlign = ContentAlignment.MiddleLeft };
    }

    static class Editing
    {
        // "03 - Juice WRLD - Lucid Dreams (v2)" -> track 3, artist "Juice WRLD", title "Lucid Dreams (v2)"
        public static (string artist, string title, int track) FromName(string path)
        {
            var stem = Path.GetFileNameWithoutExtension(path).Replace('_', ' ').Trim();
            int track = 0;
            var m = Regex.Match(stem, @"^(\d{1,3})\s*(?:[.\-–)]\s*|\s+)(.+)$");
            if (m.Success && int.TryParse(m.Groups[1].Value, out track)) stem = m.Groups[2].Value.Trim();
            else track = 0;
            string artist = "", title = stem;
            var parts = Regex.Split(stem, @"\s+[-–—]\s+");
            if (parts.Length >= 2) { artist = parts[0].Trim(); title = string.Join(" - ", parts.Skip(1)).Trim(); }
            return (artist, Regex.Replace(title, @"\s+", " "), track);
        }

        // a cover, made a sensible size and kind (JPEG, at most 1200 pixels)
        public static byte[] CoverBytes(byte[] raw)
        {
            using (var ms = new MemoryStream(raw))
            using (var img = Image.FromStream(ms))
            {
                bool jpgOrPng = img.RawFormat.Guid == ImageFormat.Jpeg.Guid || img.RawFormat.Guid == ImageFormat.Png.Guid;
                if (jpgOrPng && img.Width <= 1400 && img.Height <= 1400 && raw.Length < 3 * 1024 * 1024) return raw;
                int s = Math.Min(1200, Math.Min(img.Width, img.Height));
                using (var sq = Art.Square(img, s))
                using (var o = new MemoryStream())
                {
                    var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    var ps = new EncoderParameters(1); ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                    sq.Save(o, enc, ps);
                    return o.ToArray();
                }
            }
        }

        static readonly char[] Bad = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }).Distinct().ToArray();

        public static string NameFor(Track t, string pattern)
        {
            string tn = t.TrackNo > 0 ? t.TrackNo.ToString("00") : "";
            var s = pattern.Replace("{artist}", t.ArtistName).Replace("{title}", t.Name).Replace("{album}", t.AlbumName)
                           .Replace("{track}", tn).Replace("{year}", t.Year);
            s = new string(s.Select(c => Bad.Contains(c) ? ' ' : c).ToArray());
            s = Regex.Replace(s, @"\s+", " ").Trim(' ', '.', '-');
            if (s.Length > 150) s = s.Substring(0, 150).Trim();
            return s.Length == 0 ? null : s + Path.GetExtension(t.Path).ToLowerInvariant();
        }
    }

    // ---------------- Edit info ----------------
    sealed class EditInfoForm : DarkForm
    {
        readonly List<Track> tracks;
        readonly Dictionary<string, TextBox> boxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, string> start = new Dictionary<string, string>();
        readonly PictureBox cover;
        byte[] newCover; bool removeCover;
        public List<(Track, TagEdit)> Result;
        public string EraResult;          // null: not changed
        readonly TextBox era; readonly string eraStart;
        readonly Func<IList<Track>, byte[]> findCover;

        static readonly (string key, string label)[] Fields = { ("title", "Title"), ("artist", "Artist"), ("album", "Album"), ("albumartist", "Album artist"), ("year", "Year"), ("genre", "Genre"), ("track", "Track #") };

        static string Get(Track t, string k)
        {
            switch (k)
            {
                case "title": return t.Title; case "artist": return t.Artist; case "album": return t.Album; case "albumartist": return t.AlbumArtist;
                case "year": return t.Year; case "genre": return t.Genre; default: return t.TrackNo > 0 ? t.TrackNo.ToString() : "";
            }
        }

        public EditInfoForm(List<Track> tracks, Func<IList<Track>, byte[]> findCover)
            : base(tracks.Count == 1 ? "Edit info — " + tracks[0].Name : "Edit info — " + tracks.Count + " songs", 720, 566)
        {
            this.tracks = tracks; this.findCover = findCover;
            int pad = Theme.P(22), art = Theme.P(190), lx = pad * 2 + art, lw = Theme.P(110), bw = ClientSize.Width - lx - lw - pad;
            cover = new PictureBox { Bounds = new Rectangle(pad, pad, art, art), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Surface2 };
            var first = tracks.FirstOrDefault(t => t.HasArt);
            try { if (first != null) { var pic = Tags.Read(first.Path, true).Picture; if (pic != null) cover.Image = Image.FromStream(new MemoryStream(pic)); } } catch { }
            Controls.Add(cover);
            var change = Btn("Change cover", false); change.SetBounds(pad, pad + art + Theme.P(12), art, Theme.P(36));
            change.Click += (s, e) =>
            {
                var m = Menus.New();
                m.Items.Add(Menus.Item("Find one online…", () => { var b = findCover(tracks); if (b != null) SetCover(b); }));
                m.Items.Add(Menus.Item("Choose a picture file…", () =>
                {
                    using (var d = new OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp|All files|*.*", Title = "Choose a cover" })
                        if (d.ShowDialog(this) == DialogResult.OK)
                            try { SetCover(Editing.CoverBytes(File.ReadAllBytes(d.FileName))); } catch (Exception x) { MessageBox.Show(this, "That picture couldn't be read: " + x.Message, "AURA"); }
                }));
                m.Items.Add(Menus.Item("Remove the cover", () => { newCover = null; removeCover = true; cover.Image = null; }));
                m.Show(change, new Point(0, change.Height));
            };
            Controls.Add(change);
            int y = pad;
            foreach (var (key, label) in Fields)
            {
                var vals = tracks.Select(t => Get(t, key) ?? "").Distinct().ToList();
                string common = vals.Count == 1 ? vals[0] : "";
                var l = Lbl(label); l.SetBounds(lx, y, lw, Theme.P(34)); Controls.Add(l);
                var b = Box(common); b.SetBounds(lx + lw, y + Theme.P(2), bw, Theme.P(32)); Controls.Add(b);
                if (vals.Count > 1) b.HandleCreated += (s, e) => Win.Cue(b.Handle, "Different for each — leave as is");
                boxes[key] = b; start[key] = common;
                y += Theme.P(46);
            }
            {
                var vals = tracks.Select(t => t.Era ?? "").Distinct().ToList();
                eraStart = vals.Count == 1 ? vals[0] : "";
                var l = Lbl("Era"); l.SetBounds(lx, y, lw, Theme.P(34)); Controls.Add(l);
                era = Box(eraStart); era.SetBounds(lx + lw, y + Theme.P(2), bw, Theme.P(32)); Controls.Add(era);
                if (vals.Count > 1) era.HandleCreated += (s, e) => Win.Cue(era.Handle, "Different for each — leave as is");
                else era.HandleCreated += (s, e) => Win.Cue(era.Handle, "Like \"2018 sessions\" — kept in AURA, not in the file");
                y += Theme.P(46);
            }
            var cant = tracks.Where(t => !TagWriter.CanWrite(t.Path)).ToList();
            var note = Lbl(cant.Count > 0 ? cant.Count + " of these can't be changed yet (" + string.Join(", ", cant.Select(t => Path.GetExtension(t.Path)).Distinct()) + " files)."
                                         : tracks.Count > 1 ? "Only the boxes you change are saved; the rest stay as they are for each song." : "Changes are saved into the music file.", Theme.Faint, 12.5f);
            note.SetBounds(lx, y + Theme.P(4), bw + lw, Theme.P(40));
            Controls.Add(note);
            var ok = Btn("Save", true); ok.SetBounds(ClientSize.Width - pad - Theme.P(120), ClientSize.Height - pad - Theme.P(38), Theme.P(120), Theme.P(38));
            var cancel = Btn("Cancel", false); cancel.SetBounds(ok.Left - Theme.P(110), ok.Top, Theme.P(100), Theme.P(38));
            ok.Click += (s, e) => { Build(); DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => Close();
            Controls.Add(ok); Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
        }

        void SetCover(byte[] b)
        {
            newCover = b; removeCover = false;
            try { cover.Image = Image.FromStream(new MemoryStream(b)); } catch { }
        }

        void Build()
        {
            Result = new List<(Track, TagEdit)>();
            EraResult = era.Text.Trim() == eraStart.Trim() ? null : era.Text.Trim();
            foreach (var t in tracks)
            {
                if (!TagWriter.CanWrite(t.Path)) continue;
                var e = new TagEdit();
                foreach (var (key, _) in Fields)
                {
                    var v = boxes[key].Text.Trim();
                    if (v == start[key].Trim()) continue;                 // not changed
                    if (v.Length == 0 && tracks.Count > 1 && start[key].Length == 0) continue;
                    switch (key)
                    {
                        case "title": e.Title = v; break; case "artist": e.Artist = v; break; case "album": e.Album = v; break;
                        case "albumartist": e.AlbumArtist = v; break; case "year": e.Year = v; break; case "genre": e.Genre = v; break; case "track": e.Track = v; break;
                    }
                }
                if (newCover != null) e.Picture = newCover;
                if (removeCover) e.RemovePicture = true;
                if (e.Any) Result.Add((t, e));
            }
        }
    }

    // ---------------- Cover finder ----------------
    [DataContract] sealed class ItunesResp { [DataMember(Name = "results")] public List<ItunesItem> Results; }
    [DataContract] sealed class ItunesItem
    {
        [DataMember(Name = "collectionName")] public string Album;
        [DataMember(Name = "trackName")] public string Track;
        [DataMember(Name = "artistName")] public string Artist;
        [DataMember(Name = "artworkUrl100")] public string Art;
        [DataMember(Name = "releaseDate")] public string Released;
    }
    [DataContract] sealed class MbReleaseGroups { [DataMember(Name = "release-groups")] public List<MbGroup> Groups; }
    [DataContract] sealed class MbGroup
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "title")] public string Title;
        [DataMember(Name = "first-release-date")] public string First;
        [DataMember(Name = "artist-credit")] public List<MbCredit> Credit;
        [DataMember(Name = "score")] public int Score;
    }
    [DataContract] sealed class MbCredit { [DataMember(Name = "name")] public string Name; }
    [DataContract] sealed class MbRecordings { [DataMember(Name = "recordings")] public List<MbRecording> Recordings; }
    [DataContract] sealed class MbRecording
    {
        [DataMember(Name = "title")] public string Title;
        [DataMember(Name = "first-release-date")] public string First;
        [DataMember(Name = "artist-credit")] public List<MbCredit> Credit;
        [DataMember(Name = "score")] public int Score;
    }
    [DataContract] sealed class DeezerResp { [DataMember(Name = "data")] public List<DeezerItem> Data; }
    [DataContract] sealed class DeezerItem
    {
        [DataMember(Name = "title")] public string Title;
        [DataMember(Name = "cover_medium")] public string Small;
        [DataMember(Name = "cover_xl")] public string Big;
        [DataMember(Name = "artist")] public DeezerArtist Artist;
    }
    [DataContract] sealed class DeezerArtist { [DataMember(Name = "name")] public string Name; }

    sealed class CoverHit { public string Source, Title, Artist, Small, Big, Fallback; public Image Thumb; public Size Got; }
    [DataContract] sealed class DeezerTrackResp { [DataMember(Name = "data")] public List<DeezerTrack> Data; }
    [DataContract] sealed class DeezerTrack
    {
        [DataMember(Name = "title")] public string Title;
        [DataMember(Name = "artist")] public DeezerArtist Artist;
        [DataMember(Name = "album")] public DeezerAlbumRef Album;
    }
    [DataContract] sealed class DeezerAlbumRef
    {
        [DataMember(Name = "title")] public string Title;
        [DataMember(Name = "cover_medium")] public string Small;
        [DataMember(Name = "cover_xl")] public string Big;
    }

    static class CoverSearch
    {
        public static string ItunesUrl = Environment.GetEnvironmentVariable("AURA_ITUNES_URL") ?? "https://itunes.apple.com";
        public static string DeezerUrl = Environment.GetEnvironmentVariable("AURA_DEEZER_URL") ?? "https://api.deezer.com";
        public static string MusicBrainzUrl = Environment.GetEnvironmentVariable("AURA_MB_URL") ?? "https://musicbrainz.org";
        public static string CoverArtUrl = Environment.GetEnvironmentVariable("AURA_CAA_URL") ?? "https://coverartarchive.org";
        public static string YouTubeUrl = Environment.GetEnvironmentVariable("AURA_YT_URL") ?? "https://www.youtube.com";
        public static string YtImgUrl = Environment.GetEnvironmentVariable("AURA_YTIMG_URL") ?? "https://i.ytimg.com";
        public static string BingUrl = Environment.GetEnvironmentVariable("AURA_BING_URL") ?? "https://www.bing.com";
        public static string LastFmUrl = Environment.GetEnvironmentVariable("AURA_LASTFM_URL") ?? "https://www.last.fm";
        public const string Sources = "Apple Music, Deezer, YouTube, the web, Last.fm, Genius and MusicBrainz";
        // in the order the filter buttons show them
        public static readonly string[] SourceNames = { "Apple Music", "Deezer", "YouTube", "Web", "Last.fm", "Genius", "MusicBrainz" };

        static string Html(string s) => System.Net.WebUtility.HtmlDecode(s ?? "").Trim();

        // YouTube: fan uploads of unreleased songs almost always show the song's cover. The picture is the
        // video's thumbnail; the black bars around it are cut off when it's used.
        public static List<CoverHit> YouTube(string q)
        {
            var page = Net.Get(YouTubeUrl + "/results?hl=en&search_query=" + Uri.EscapeDataString(q), 10000, Net.BrowserUA, "text/html");
            var res = new List<CoverHit>();
            var seen = new HashSet<string>();
            foreach (Match m in Regex.Matches(page, @"""videoRenderer"":\{""videoId"":""([\w-]{11})"".{0,1500}?""title"":\{""runs"":\[\{""text"":""((?:[^""\\]|\\.)*)""", RegexOptions.Singleline))
            {
                var id = m.Groups[1].Value;
                if (!seen.Add(id)) continue;
                string title;
                try { title = Regex.Unescape(m.Groups[2].Value); } catch { title = m.Groups[2].Value; }
                res.Add(new CoverHit { Source = "YouTube", Title = title, Artist = "", Small = YtImgUrl + "/vi/" + id + "/mqdefault.jpg", Big = "yt:" + id });
                if (res.Count >= 10) break;
            }
            return res;
        }

        // pictures from all over the web (Bing image search, square ones)
        public static List<CoverHit> Web(string q)
        {
            var page = Net.Get(BingUrl + "/images/async?q=" + Uri.EscapeDataString(q) + "&first=0&count=30&adlt=moderate&qft=+filterui:aspect-square", 10000, Net.BrowserUA, "text/html");
            var res = new List<CoverHit>();
            foreach (Match m in Regex.Matches(page, @"\bm=""(\{[^""]*\})"""))
            {
                var j = Html(m.Groups[1].Value);
                string F(string k) { var x = Regex.Match(j, "\"" + k + "\":\"((?:[^\"\\\\]|\\\\.)*)\""); return x.Success ? Regex.Unescape(x.Groups[1].Value) : ""; }
                string big = F("murl"), small = F("turl"), title = Regex.Replace(F("t"), "[\ue000-\uf8ff]", ""), from = F("purl");
                if (!big.StartsWith("http") || small.Length == 0) continue;
                string site = "";
                try { site = new Uri(from.Length > 0 ? from : big).Host.Replace("www.", ""); } catch { }
                res.Add(new CoverHit { Source = "Web", Title = title.Length > 0 ? title : site, Artist = site, Small = small, Big = big, Fallback = small });
                if (res.Count >= 16) break;
            }
            return res;
        }

        // Last.fm's album search (its own covers, including for many mixtapes)
        public static List<CoverHit> LastFm(string q)
        {
            var page = Net.Get(LastFmUrl + "/search/albums?q=" + Uri.EscapeDataString(q), 10000, Net.BrowserUA, "text/html");
            var res = new List<CoverHit>();
            foreach (var block in page.Split(new[] { "album-result-inner" }, StringSplitOptions.None).Skip(1))
            {
                var t = Regex.Match(block, @"album-result-heading"">\s*<a[^>]*title=""([^""]*)""");
                var a = Regex.Match(block, @"album-result-artist"">\s*<a[^>]*>([^<]*)</a>");
                var im = Regex.Match(block, @"album-result-image""\s*src=""(https?://[^""]+/i/u/)[^/""]+/([0-9a-f]{20,})(\.\w+)?""");
                if (!im.Success || im.Groups[2].Value == "2a96cbd8b46e442fc41c2b86b821562f") continue;     // Last.fm's empty star picture
                string baseUrl = im.Groups[1].Value, hash = im.Groups[2].Value, ext = im.Groups[3].Success ? im.Groups[3].Value : ".jpg";
                res.Add(new CoverHit { Source = "Last.fm", Title = Html(t.Groups[1].Value), Artist = Html(a.Groups[1].Value), Small = baseUrl + "300x300/" + hash + ext, Big = baseUrl + "770x0/" + hash + ext, Fallback = baseUrl + "300x300/" + hash + ext });
                if (res.Count >= 10) break;
            }
            return res;
        }

        // MusicBrainz asks programs to say who they are
        static string MbUA => "AURA-Native/" + App.Version + " ( https://github.com/evloc/AuraNative )";

        public static List<CoverHit> Search(string q, out bool offline)
        {
            var jobs = new[]
            {
                Task.Run(() => (Net.Json<ItunesResp>(Net.Get(ItunesUrl + "/search?media=music&entity=album&limit=12&term=" + Uri.EscapeDataString(q)))?.Results ?? new List<ItunesItem>())
                    .Where(r => !string.IsNullOrEmpty(r.Art)).Select(r => new CoverHit { Source = "Apple Music", Title = r.Album ?? r.Track ?? "", Artist = r.Artist ?? "", Small = r.Art, Big = r.Art.Replace("100x100bb", "1000x1000bb") }).ToList()),
                Task.Run(() => (Net.Json<ItunesResp>(Net.Get(ItunesUrl + "/search?media=music&entity=song&limit=8&term=" + Uri.EscapeDataString(q)))?.Results ?? new List<ItunesItem>())
                    .Where(r => !string.IsNullOrEmpty(r.Art)).Select(r => new CoverHit { Source = "Apple Music", Title = r.Album ?? r.Track ?? "", Artist = r.Artist ?? "", Small = r.Art, Big = r.Art.Replace("100x100bb", "1000x1000bb") }).ToList()),
                Task.Run(() => (Net.Json<DeezerResp>(Net.Get(DeezerUrl + "/search/album?limit=12&q=" + Uri.EscapeDataString(q)))?.Data ?? new List<DeezerItem>())
                    .Where(r => !string.IsNullOrEmpty(r.Big)).Select(r => new CoverHit { Source = "Deezer", Title = r.Title ?? "", Artist = r.Artist?.Name ?? "", Small = r.Small ?? r.Big, Big = r.Big }).ToList()),
                // Deezer songs (the cover of the album each song is on)
                Task.Run(() => (Net.Json<DeezerTrackResp>(Net.Get(DeezerUrl + "/search?limit=10&q=" + Uri.EscapeDataString(q)))?.Data ?? new List<DeezerTrack>())
                    .Where(r => !string.IsNullOrEmpty(r.Album?.Big)).Select(r => new CoverHit { Source = "Deezer", Title = r.Album.Title ?? r.Title ?? "", Artist = r.Artist?.Name ?? "", Small = r.Album.Small ?? r.Album.Big, Big = r.Album.Big }).ToList()),
                Task.Run(() => YouTube(q)),
                Task.Run(() => Web(q)),
                Task.Run(() => LastFm(q)),
                // Genius: song art too, so unreleased songs and leaks often have a picture here
                Task.Run(() => LyricsOnline.GeniusSearch(q).Select(x => x.type == "song"
                        ? new CoverHit { Source = "Genius", Title = x.r.Title ?? "", Artist = x.r.Primary?.Name ?? x.r.ArtistNames ?? "", Small = x.r.SongArtSmall ?? x.r.SongArt, Big = x.r.SongArt }
                        : new CoverHit { Source = "Genius", Title = x.r.Name ?? "", Artist = x.r.Artist?.Name ?? "", Small = x.r.AlbumArtSmall ?? x.r.AlbumArt, Big = x.r.AlbumArt })
                    .Where(h => !string.IsNullOrEmpty(h.Big) && !h.Big.Contains("default_cover")).ToList()),
                // MusicBrainz + the Cover Art Archive (albums, EPs and singles; some have no picture — those tiles drop out)
                Task.Run(() => (Net.Json<MbReleaseGroups>(Net.Get(MusicBrainzUrl + "/ws/2/release-group?fmt=json&limit=8&query=" + Uri.EscapeDataString(q), 9000, MbUA))?.Groups ?? new List<MbGroup>())
                    .Where(g => g.Score >= 70 && !string.IsNullOrEmpty(g.Id))
                    .Select(g => new CoverHit { Source = "MusicBrainz", Title = g.Title ?? "", Artist = g.Credit?.FirstOrDefault()?.Name ?? "", Small = CoverArtUrl + "/release-group/" + g.Id + "/front-250", Big = CoverArtUrl + "/release-group/" + g.Id + "/front-1200" }).ToList()),
            };
            try { Task.WaitAll(jobs, 12000); } catch { }
            var all = new List<CoverHit>(); int errors = 0;
            foreach (var j in jobs) { if (j.Status == TaskStatus.RanToCompletion) all.AddRange(j.Result); else { errors++; if (j.IsFaulted) App.Log("cover search: " + j.Exception?.GetBaseException().Message); } }
            offline = errors == jobs.Length;
            // the same picture often comes back twice; the sources take turns so each shows near the top
            var unique = all.GroupBy(h => h.Big).Select(g => g.First()).ToList();
            var bySource = SourceNames.Select(n => new Queue<CoverHit>(unique.Where(h => h.Source == n))).ToList();
            var mixed = new List<CoverHit>();
            while (mixed.Count < 80 && bySource.Any(b => b.Count > 0))
                foreach (var b in bySource) if (b.Count > 0) mixed.Add(b.Dequeue());
            return mixed;
        }

        // a YouTube thumbnail, as big as it comes, with the black bars cut off
        static byte[] YouTubeCover(string id)
        {
            foreach (var size in new[] { "maxresdefault", "sddefault", "hqdefault" })
            {
                try
                {
                    var raw = Download(YtImgUrl + "/vi/" + id + "/" + size + ".jpg");
                    using (var ms = new MemoryStream(raw))
                    using (var img = new Bitmap(ms))
                    {
                        if (size == "maxresdefault" && img.Width < 400) continue;     // YouTube's "no picture" stand-in
                        using (var cut = Art.TrimBars(img))
                        using (var o = new MemoryStream()) { cut.Save(o, ImageFormat.Png); return o.ToArray(); }
                    }
                }
                catch { }
            }
            throw new Exception("YouTube has no picture for that video");
        }

        public static byte[] Download(string url)
        {
            if (url.StartsWith("yt:")) return YouTubeCover(url.Substring(3));
            var file = Path.GetTempFileName();
            try { Net.Download(url, file, null); return File.ReadAllBytes(file); }
            finally { try { File.Delete(file); } catch { } }
        }
    }

    sealed class CoverFinderForm : DarkForm
    {
        readonly TextBox query;
        readonly Label status;
        readonly FlowLayoutPanel grid, chips;
        readonly Button use;
        readonly CheckBox wholeAlbum;
        List<CoverHit> hits = new List<CoverHit>();
        CoverHit picked;
        string only;                // the source the filter shows (null: all)
        int searchNo;
        public byte[] Result;
        public bool WholeAlbum => wholeAlbum.Visible && wholeAlbum.Checked;

        public CoverFinderForm(string q, int albumSongs)
            : base("Find a cover", 980, 700)
        {
            int pad = Theme.P(20);
            FormBorderStyle = FormBorderStyle.Sizable; MinimumSize = new Size(Theme.P(720), Theme.P(520));
            query = Box(q);
            var go = Btn("Search", true);
            go.Click += (s, e) => Search();
            query.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Search(); } };
            status = Lbl("");
            chips = new FlowLayoutPanel { BackColor = Color.Transparent, WrapContents = false, AutoScroll = false };
            grid = new FlowLayoutPanel { AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(Theme.P(10)) };
            use = Btn("Use this cover", true); use.Enabled = false;
            use.Click += (s, e) => Use();
            var file = Btn("Choose a file…", false);
            file.Click += (s, e) =>
            {
                using (var d = new OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp|All files|*.*", Title = "Choose a cover" })
                    if (d.ShowDialog(this) == DialogResult.OK) TakeFile(d.FileName);
            };
            var paste = Btn("Paste picture", false);
            paste.Click += (s, e) => Paste();
            var google = Btn("Google Images", false);
            google.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start("https://www.google.com/search?udm=2&q=" + Uri.EscapeDataString(query.Text.Trim() + " cover")); } catch { }
                status.Text = "In Google, right-click the picture you want → Copy image, then come back and press Paste picture (or drag it here).";
            };
            var cancel = Btn("Cancel", false); cancel.Click += (s, e) => Close();
            wholeAlbum = new CheckBox { Text = "Use it for all " + albumSongs + " songs on this album", Checked = true, Visible = albumSongs > 1, ForeColor = Theme.Text, Font = Theme.Font(13), AutoSize = false };
            Controls.AddRange(new Control[] { query, go, chips, status, grid, use, file, paste, google, cancel, wholeAlbum });
            CancelButton = cancel;
            // a picture dragged in from a browser or a folder
            AllowDrop = true; grid.AllowDrop = true;
            DragEventHandler enter = (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Bitmap) || e.Data.GetDataPresent(DataFormats.Text) ? DragDropEffects.Copy : DragDropEffects.None;
            DragEventHandler drop = (s, e) => TakeData(e.Data);
            DragEnter += enter; DragDrop += drop; grid.DragEnter += enter; grid.DragDrop += drop;
            void Place()
            {
                int w = ClientSize.Width, h = ClientSize.Height, bh = Theme.P(40);
                go.SetBounds(w - pad - Theme.P(120), pad, Theme.P(120), bh);
                query.SetBounds(pad + Theme.P(10), pad + (bh - query.PreferredHeight) / 2, w - pad * 3 - Theme.P(130), query.PreferredHeight);
                chips.SetBounds(pad, pad + bh + Theme.P(14), w - pad * 2, Theme.P(36));
                status.SetBounds(pad, chips.Bottom + Theme.P(4), w - pad * 2, Theme.P(26));
                int top = status.Bottom + Theme.P(6), bottom = h - pad - bh - Theme.P(14);
                grid.SetBounds(pad, top, w - pad * 2, bottom - top);
                use.SetBounds(w - pad - Theme.P(170), h - pad - bh, Theme.P(170), bh);
                cancel.SetBounds(use.Left - Theme.P(112), h - pad - bh, Theme.P(100), bh);
                file.SetBounds(pad, h - pad - bh, Theme.P(150), bh);
                paste.SetBounds(file.Right + Theme.P(10), h - pad - bh, Theme.P(140), bh);
                google.SetBounds(paste.Right + Theme.P(10), h - pad - bh, Theme.P(150), bh);
                if (albumSongs > 1)
                {
                    // the album box sits above the buttons, under the covers
                    grid.Height -= Theme.P(34);
                    wholeAlbum.SetBounds(pad, grid.Bottom + Theme.P(6), w - pad * 2, Theme.P(28));
                }
            }
            Resize += (s, e) => Place();
            Place();
            Shown += (s, e) => Search();
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.V && !query.Focused) { e.SuppressKeyPress = true; Paste(); } };
        }

        // ---- pictures from elsewhere: a file, the clipboard, or dragged in
        void TakeFile(string path)
        {
            try { Result = Editing.CoverBytes(File.ReadAllBytes(path)); DialogResult = DialogResult.OK; Close(); }
            catch (Exception x) { status.Text = "That picture couldn't be read: " + x.Message; }
        }

        void TakeImage(Image img)
        {
            try
            {
                using (var ms = new MemoryStream()) { img.Save(ms, ImageFormat.Png); Result = Editing.CoverBytes(ms.ToArray()); }
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception x) { status.Text = "That picture couldn't be used: " + x.Message; }
        }

        void TakeUrl(string url)
        {
            url = url.Trim().Split('\n')[0].Trim();
            if (!url.StartsWith("http")) { status.Text = "That isn't a picture. Copy the picture itself (right-click → Copy image)."; return; }
            status.Text = "Getting the picture…";
            Task.Run(() => Editing.CoverBytes(CoverSearch.Download(url))).ContinueWith(tk =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    if (tk.IsFaulted) { status.Text = "Couldn't get a picture from that link. Copy the picture itself (right-click → Copy image)."; return; }
                    Result = tk.Result; DialogResult = DialogResult.OK; Close();
                }));
            });
        }

        void Paste()
        {
            try
            {
                if (Clipboard.ContainsImage()) { TakeImage(Clipboard.GetImage()); return; }
                if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList().Count > 0) { TakeFile(Clipboard.GetFileDropList()[0]); return; }
                if (Clipboard.ContainsText()) { TakeUrl(Clipboard.GetText()); return; }
                status.Text = "There's no picture copied. In your browser, right-click a picture → Copy image, then press Paste picture.";
            }
            catch (Exception x) { status.Text = "Couldn't paste: " + x.Message; }
        }

        void TakeData(IDataObject d)
        {
            try
            {
                if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0) { TakeFile(files[0]); return; }
                if (d.GetDataPresent(DataFormats.Bitmap) && d.GetData(DataFormats.Bitmap) is Image img) { TakeImage(img); return; }
                // a picture dragged from a browser comes as its web address (sometimes inside some HTML)
                var html = d.GetDataPresent(DataFormats.Html) ? d.GetData(DataFormats.Html) as string : null;
                var src = html == null ? null : Regex.Match(html, @"<img[^>]+src=""(https?://[^""]+)""", RegexOptions.IgnoreCase);
                if (src != null && src.Success) { TakeUrl(System.Net.WebUtility.HtmlDecode(src.Groups[1].Value)); return; }
                if (d.GetDataPresent(DataFormats.Text)) TakeUrl(d.GetData(DataFormats.Text) as string ?? "");
            }
            catch (Exception x) { status.Text = "Couldn't use that: " + x.Message; }
        }

        // ---- searching
        void Search()
        {
            int no = ++searchNo;
            string q = query.Text.Trim();
            if (q.Length == 0) return;
            status.Text = "Searching " + CoverSearch.Sources + "…";
            foreach (Control c in grid.Controls.Cast<Control>().ToList()) c.Dispose();
            grid.Controls.Clear(); hits.Clear(); picked = null; use.Enabled = false; only = null; Chips();
            Task.Run(() => { var r = CoverSearch.Search(q, out bool off); return (r, off); }).ContinueWith(tk =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || no != searchNo) return;
                    if (tk.IsFaulted) { status.Text = "Something went wrong: " + tk.Exception?.GetBaseException().Message; return; }
                    var (r, off) = tk.Result;
                    hits = r;
                    status.Text = off ? "Couldn't reach " + CoverSearch.Sources + " — check your internet." : r.Count == 0 ? "Nothing found. Try the album or song name with the artist, or Google Images." : "Click a cover, then Use this cover (or double-click it).";
                    grid.SuspendLayout();
                    foreach (var h in r) AddTile(h, no);
                    grid.ResumeLayout();
                    Chips();
                }));
            });
        }

        // the filter: All, then each source that found something, with how many
        void Chips()
        {
            chips.SuspendLayout();
            foreach (Control c in chips.Controls.Cast<Control>().ToList()) c.Dispose();
            chips.Controls.Clear();
            var counts = CoverSearch.SourceNames.Select(n => (n, c: hits.Count(h => h.Source == n))).Where(x => x.c > 0).ToList();
            if (hits.Count > 0)
            {
                Chip("All  " + hits.Count, null);
                foreach (var (n, c) in counts) Chip(n + "  " + c, n);
            }
            chips.ResumeLayout();
        }

        void Chip(string text, string source)
        {
            var b = Btn(text, only == source);
            b.Font = Theme.Font(12.5f, FontStyle.Regular, true);
            b.Height = Theme.P(32);
            b.Width = TextRenderer.MeasureText(text, b.Font).Width + Theme.P(28);
            b.Margin = new Padding(0, 0, Theme.P(8), 0);
            b.Click += (s, e) => { only = source; foreach (Control t in grid.Controls) t.Visible = only == null || (t.Tag as CoverHit)?.Source == only; Chips(); };
            chips.Controls.Add(b);
        }

        void AddTile(CoverHit h, int no)
        {
            var tile = new CoverTile(h) { Margin = new Padding(Theme.P(6)), Tag = h };
            tile.Click += (s, e) =>
            {
                picked = h; use.Enabled = true;
                foreach (Control c in grid.Controls) if (c is CoverTile ct) { ct.Picked = c.Tag == h; ct.Invalidate(); }
            };
            tile.DoubleClick += (s, e) => { picked = h; Use(); };
            tile.Visible = only == null || h.Source == only;
            grid.Controls.Add(tile);
            Task.Run(() => CoverSearch.Download(h.Small)).ContinueWith(tk =>
            {
                if (IsDisposed) return;
                // no picture there after all (MusicBrainz often has none): take the tile away
                void Drop() { try { BeginInvoke(new Action(() => { if (!IsDisposed && no == searchNo) { grid.Controls.Remove(tile); tile.Dispose(); hits.Remove(h); Chips(); } })); } catch { } }
                if (tk.IsFaulted) { Drop(); return; }
                try
                {
                    Image img = Image.FromStream(new MemoryStream(tk.Result));
                    // video pictures are wide with black bars; the tile shows just the cover in the middle
                    if (h.Source == "YouTube") { var cut = Art.TrimBars(new Bitmap(img)); img.Dispose(); img = cut; }
                    BeginInvoke(new Action(() => { if (!IsDisposed && no == searchNo) { tile.Picture = img; tile.Invalidate(); } }));
                }
                catch { Drop(); }
            });
        }

        void Use()
        {
            if (picked == null) return;
            status.Text = "Getting the full-size picture…";
            use.Enabled = false;
            var h = picked;
            Task.Run(() =>
            {
                try { return Editing.CoverBytes(CoverSearch.Download(h.Big)); }
                catch when (h.Fallback != null)
                {
                    // the big one failed (some sites don't share their pictures): the smaller one is better than nothing
                    return Editing.CoverBytes(CoverSearch.Download(h.Fallback));
                }
            }).ContinueWith(tk =>
            {
                if (IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    if (tk.IsFaulted) { status.Text = "Couldn't download that cover: " + tk.Exception?.GetBaseException().Message; use.Enabled = true; return; }
                    Result = tk.Result;
                    DialogResult = DialogResult.OK;
                    Close();
                }));
            });
        }

#if TESTHOOKS
        internal int TestCount => hits.Count;
        internal List<CoverHit> TestHits => hits;
        internal void TestPick(int i) { picked = hits[i]; Use(); }
        internal void TestFilter(string source) { only = source; foreach (Control t in grid.Controls) t.Visible = only == null || (t.Tag as CoverHit)?.Source == only; Chips(); }
#endif
    }

    // one cover in the finder: the picture with round corners, where it's from, and its name
    sealed class CoverTile : Control
    {
        readonly CoverHit hit;
        public Image Picture;
        public bool Picked;
        bool over;
        public CoverTile(CoverHit h)
        {
            hit = h;
            Size = new Size(Theme.P(164), Theme.P(214));
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            MouseEnter += (s, e) => { over = true; Invalidate(); };
            MouseLeave += (s, e) => { over = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Theme.Bg);
            float pad = Theme.F(6), s = Width - pad * 2;
            if (over || Picked) Theme.Fill(g, Picked ? Theme.Alpha(Theme.Accent, 70) : Theme.Surface, new RectangleF(0, 0, Width, Height), Theme.F(12));
            var r = new RectangleF(pad, pad, s, s);
            if (Picture != null) Theme.Image(g, Picture, r, Theme.F(8));
            else { Theme.Fill(g, Theme.Surface2, r, Theme.F(8)); Theme.Write(g, "…", Theme.Font(16), Theme.Faint, r, Theme.Center); }
            if (Picked) using (var p = Theme.Round(RectangleF.Inflate(r, 1.5f, 1.5f), Theme.F(9))) using (var pen = new Pen(Theme.Accent, Theme.F(3))) g.DrawPath(pen, p);
            // where it's from, on a little label in the corner
            var bf = Theme.Font(10.5f, FontStyle.Bold);
            float bw = TextRenderer.MeasureText(hit.Source, bf).Width + Theme.F(4);
            var br = new RectangleF(r.X + Theme.F(6), r.Y + Theme.F(6), bw, Theme.F(20));
            Theme.Fill(g, Color.FromArgb(190, 10, 12, 18), br, Theme.F(10));
            Theme.Write(g, hit.Source, bf, Color.White, br, Theme.Center);
            Theme.Write(g, hit.Title, Theme.Font(12.5f, FontStyle.Regular, true), Theme.Text, new RectangleF(pad, r.Bottom + Theme.F(6), s, Theme.F(20)));
            Theme.Write(g, hit.Artist, Theme.Font(11.5f), Theme.Sub, new RectangleF(pad, r.Bottom + Theme.F(25), s, Theme.F(18)));
        }
    }

    // ---------------- Rename files ----------------
    sealed class RenameForm : DarkForm
    {
        readonly List<Track> tracks;
        readonly TextBox pattern, preview;
        public string Pattern => pattern.Text;

        public RenameForm(List<Track> tracks, string last)
            : base("Rename files — " + Theme.Count(tracks.Count, "song"), 760, 520)
        {
            this.tracks = tracks;
            int pad = Theme.P(20);
            var l = Lbl("Name pattern — {artist} {title} {album} {track} {year}"); l.SetBounds(pad, pad, Theme.P(700), Theme.P(26));
            pattern = Box(string.IsNullOrWhiteSpace(last) ? "{artist} - {title}" : last); pattern.SetBounds(pad, pad + Theme.P(30), ClientSize.Width - pad * 2, Theme.P(32));
            preview = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false, BackColor = Theme.Bg, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = Theme.Font(13) };
            preview.SetBounds(pad, pad + Theme.P(78), ClientSize.Width - pad * 2, ClientSize.Height - pad * 2 - Theme.P(78) - Theme.P(52));
            var ok = Btn("Rename", true); ok.SetBounds(ClientSize.Width - pad - Theme.P(120), ClientSize.Height - pad - Theme.P(38), Theme.P(120), Theme.P(38));
            var cancel = Btn("Cancel", false); cancel.SetBounds(ok.Left - Theme.P(110), ok.Top, Theme.P(100), Theme.P(38));
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => Close();
            var note = Lbl("Files stay in their folders. Plays, playlists and favorites stay with each song.", Theme.Faint, 12.5f);
            note.SetBounds(pad, ok.Top, cancel.Left - pad * 2, Theme.P(38));
            Controls.AddRange(new Control[] { l, pattern, preview, ok, cancel, note });
            AcceptButton = ok; CancelButton = cancel;
            pattern.TextChanged += (s, e) => Preview();
            Preview();
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
        }

        void Preview()
        {
            var lines = new List<string>();
            foreach (var t in tracks.Take(300))
            {
                var n = Editing.NameFor(t, pattern.Text);
                var old = Path.GetFileName(t.Path);
                lines.Add(n == null ? old + "   (skipped: the pattern gives an empty name)" : n == old ? old + "   (no change)" : old + "   →   " + n);
            }
            if (tracks.Count > 300) lines.Add("… and " + (tracks.Count - 300) + " more");
            preview.Text = string.Join(Environment.NewLine, lines);
        }
    }
}
