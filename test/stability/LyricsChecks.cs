using System.Collections.Concurrent;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.Json;

namespace Aura
{
    // Exercise the actual provider fan-out, ranking, parsing and storage without
    // a web server. Failures in one provider should not affect another.
    static class Net
    {
        public const string BrowserUA = "AURA fixture";
        public static readonly ConcurrentQueue<Uri> Requests = new();
        public static Func<Uri, string> Respond;
        public static string Get(string url, int timeoutMs = 9000, string ua = null,
            string accept = "application/json", string referer = null)
        {
            var uri = new Uri(url);
            Requests.Enqueue(uri);
            return Respond(uri);
        }

        // Match the Windows app's DataContract parsing, including null fields.
        public static T Json<T>(string text) where T : class
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }
    }

    static class LyricsChecks
    {
        const string Artist = "North Arcade";
        const string Title = "City Signals";
        const string Plain = "Test phrase one for the first section\nTest phrase two for the second section\nTest phrase three";
        const string SyncedExample = "[00:03.00]Test phrase one\n[00:08.50]Test phrase two\n[00:16.00]Test phrase three";
        static readonly Track Song = new() { Id = 37, Title = Title, Artist = Artist, Duration = 184 };

        static string Mux(string level = "line", int duration = 184, string title = Title,
            string artist = Artist, bool instrumental = false, object lines = null) =>
            JsonSerializer.Serialize(new {
                track = new { title, artist, album = "First Press", duration },
                meta = new { level, instrumental, source = new { id = "kugou", name = "KuGou" } },
                lines = lines ?? new[] {
                    new { text = "Fixture one, first line", start = 3250 },
                    new { text = "Fixture two, next line", start = 12780 },
                    new { text = "Fixture three, after one minute", start = 63450 }
                }
            });

        static string Lr(int duration = 184, string synced = SyncedExample) =>
            JsonSerializer.Serialize(new[] { new {
                trackName = Title, artistName = Artist, duration, syncedLyrics = synced, plainLyrics = Plain
            } });

        static WebException Outage() => new("Simulated provider timeout", WebExceptionStatus.Timeout);

        static void Fixture(string mux = null, string lr = "[]", string ovh = null, bool offline = false)
        {
            Net.Requests.Clear();
            Net.Respond = uri => {
                if (offline) throw Outage();
                return uri.Host switch {
                    "mux.test" => mux ?? throw Outage(),
                    "lr.test" => lr ?? throw Outage(),
                    "ovh.test" => JsonSerializer.Serialize(new { lyrics = ovh ?? "" }),
                    "genius.test" => "{\"response\":{\"sections\":[]}}",
                    _ => throw new InvalidOperationException("Unexpected host " + uri.Host)
                };
            };
        }

        public static void Run(string dir, Action<bool, string> check)
        {
            LyricsOnline.LrcmuxUrl = "https://mux.test";
            LyricsOnline.LrclibUrl = "https://lr.test";
            LyricsOnline.OvhUrl = "https://ovh.test";
            LyricsOnline.GeniusUrl = "https://genius.test";
            var mux = LyricsOnline.ParseMux(Mux());
            check(mux?.Source == "lrcmux" && mux.SourceName == "LRCMux · KuGou" && mux.Duration == 184,
                "LRCMux attributes the provider and uses seconds for track length");
            var parsed = Lrc.Parse(mux.Synced);
            check(mux.IsTimed && parsed?.Count == 3 && parsed[0].t == 3.25 && parsed[1].t == 12.78 && parsed[2].t == 63.45,
                "LRCMux line milliseconds become LRC across minute boundaries");
            var plain = LyricsOnline.ParseMux(Mux(level: "none"));
            check(plain?.IsTimed == false && plain.Plain.Contains("Fixture two"), "plain provider result remains untimed");
            var unstamped = LyricsOnline.ParseMux(Mux(lines: new[] { new { text = "No timestamps in this line" }, new { text = "Or the following line" } }));
            check(unstamped?.IsTimed == false && unstamped.Plain.Contains("following"), "missing timestamps do not create false timings");
            check(LyricsOnline.ParseMux(Mux(instrumental: true)) == null, "instrumental response ignored");
            check(LyricsOnline.ParseMux(Mux(lines: Array.Empty<object>())) == null, "empty response ignored");
            check(LyricsOnline.ParseMux(Mux(artist: "")) == null && LyricsOnline.ParseMux(Mux(title: "")) == null,
                "missing artist or title is not treated as a match");
            var reversed = LyricsOnline.ParseMux(Mux(lines: new[] {
                new { text = "Test line at 30 seconds", start = 30000 },
                new { text = "Test line before it", start = 21000 }
            }));
            check(reversed?.IsTimed == false && reversed.Plain.Contains("Test line before it"),
                "out-of-order timestamps fall back to readable text");

            Fixture(Mux(), Lr(synced: null), Plain);
            var all = LyricsOnline.Search(Song, Artist + " " + Title);
            check(!all.Offline && all.Found.Select(f => f.Source).ToHashSet().SetEquals(new[] { "lrcmux", "lrclib", "ovh" }),
                "manual default search includes lyrics.ovh alongside both timed sources");
            check(Net.Requests.Select(uri => uri.Host).ToHashSet().SetEquals(new[] { "mux.test", "lr.test", "ovh.test", "genius.test" }),
                "all four Windows providers participate");
            var query = Net.Requests.Single(uri => uri.Host == "mux.test");
            check(query.AbsolutePath == "/get" && query.Query.Contains("duration=184") && query.Query.Contains("format=json")
                && query.Query.Contains("level=line"), "LRCMux requests line JSON for this recording");

            Fixture(Mux(), ovh: Plain);
            var custom = LyricsOnline.Search(Song, "Alternate Artist - Alternate Title", source: "ovh");
            check(custom.Found.Count == 1 && custom.Found[0].SourceName == "lyrics.ovh" && Net.Requests.Count == 1
                && Net.Requests.Single().AbsolutePath == "/v1/Alternate%20Artist/Alternate%20Title",
                "manual provider choice uses custom artist and song");
            Fixture(Mux(title: "小雨", artist: "Café + 1"));
            var unicode = LyricsOnline.Search(Song, "Café + 1 - 小雨", source: "lrcmux");
            check(unicode.Found.Single().Title == "小雨" && Net.Requests.Single().Query.Contains("artist=Caf%C3%A9%20%2B%201")
                && Net.Requests.Single().Query.Contains("title=%E5%B0%8F%E9%9B%A8"), "custom LRCMux query preserves Unicode and literal plus");
            Fixture(Mux(), Lr(), Plain);
            LyricsOnline.Search(Song, "a phrase from a local transcription", freeText: true);
            check(Net.Requests.All(r => r.Host != "ovh.test" && r.Host != "mux.test") && Net.Requests.Any(r => r.Host == "lr.test"),
                "transcript text stays with free-text providers");

            Fixture(Mux(), Lr(synced: null), Plain);
            var best = LyricsOnline.Pick(Song);
            check(!best.offline && best.source == mux.SourceName && best.text == mux.Synced, "timed LRCMux preferred to plain results");
            Fixture(Mux(duration: 225), Lr());
            var exact = LyricsOnline.Pick(Song);
            check(exact.source == "LRCLIB" && Lrc.IsTimed(exact.text), "duration match wins over a different recording");
            Fixture(Mux(duration: 225));
            check(!Lrc.IsTimed(LyricsOnline.Pick(Song).text), "distant recording cannot supply automatic timings");
            Fixture(Mux(artist: "Another Band"));
            check(LyricsOnline.Pick(Song).text == null, "a different artist cannot win by matching duration");
            Fixture(Mux(title: "Other Tune"));
            check(LyricsOnline.Pick(Song).text == null, "a different title cannot win by matching duration");
            Fixture(Mux(title: Title + " (Live)"));
            check(LyricsOnline.Pick(Song).text == null, "alternate recording requires a manual choice");
            Fixture(Mux());
            var unknown = new Track { Artist = "Unknown Artist", Title = Title, Duration = 184 };
            check(LyricsOnline.Pick(unknown).text == null && Net.Requests.IsEmpty, "missing artist skips automatic lookups");
            Fixture();
            var retryable = LyricsOnline.Pick(Song, out var retry);
            check(retryable.text == null && retry && !retryable.offline, "one broken provider leaves the empty search retryable");
            Fixture(Mux(), lr: null);
            var recovered = LyricsOnline.Pick(Song);
            check(!recovered.offline && recovered.source == mux.SourceName, "LRCLIB timeout still returns LRCMux");
            Fixture(lr: Lr());
            check(LyricsOnline.Pick(Song).source == "LRCLIB", "LRCMux timeout still returns LRCLIB");
            Fixture(mux: "{bad json", lr: "[]", ovh: Plain);
            var fallback = LyricsOnline.Pick(Song);
            check(!fallback.offline && fallback.source == "lyrics.ovh" && fallback.text == Plain, "malformed provider JSON leaves plain fallback available");
            Fixture(offline: true);
            check(LyricsOnline.Pick(Song).offline, "network outage is not recorded as a lyrics miss");

            using var db = new Db(Path.Combine(dir, "lyrics.db"));
            var library = new Library { Db = db, Tracks = new() { Song } };
            var lyrics = new LyricsStore(library);
            lyrics.Save(Song, mux.Synced, mux.SourceName, true);
            var stored = new LyricsStore(library).Get(Song);
            check(stored?.Timed == true && stored.Source.Contains(mux.SourceName) && stored.Lines[1].T == 12.78,
                "chosen lyrics, source and timestamps survive a reload");
            lyrics.SetOffset(Song, 250);
            check(Math.Abs(new LyricsStore(library).Get(Song).Lines[1].T - 13.03) < .001, "timing adjustment survives reopening");
            lyrics.SetOffset(Song, -250);
            check(Math.Abs(lyrics.Get(Song).Lines[1].T - 12.53) < .001 && lyrics.Get(Song).Lines[0].T >= 0, "timing edits use the original, never negative times");
            lyrics.SetOffset(Song, 0);
            check(lyrics.Get(Song).Lines[1].T == 12.78, "reset restores original timestamp");
            lyrics.SetOffset(Song, 500);
            lyrics.Save(Song, mux.Synced, mux.SourceName, true);
            check(lyrics.Get(Song).OffsetMs == 0, "new lyrics reset the previous delay");
            check(!lyrics.Without().Any(), "manually saved lyrics are excluded from auto lookup");
            CheckTransfer(lyrics, library, check);
        }

        static void CheckTransfer(LyricsStore lyrics, Library library, Action<bool, string> check)
        {
            // Same envelope and test song as iphone/test/lyricSync.test.ts.
            const string key = "a749ab1803b28581";
            const string text = "[00:00.100]One\n[00:04.300]Two\n[00:12.200]三";
            var item = Net.Json<LyricTransfer>(JsonSerializer.Serialize(new { h = key, d = 184, text, ms = -500 }));
            check(item.Valid && item.Target(library.Tracks, _ => key) == Song, "iPhone transfer matches one desktop song");
            check(item.Target(library.Tracks, _ => "0000000000000000") == null, "wrong song is skipped");
            var other = new Track { Id = 38, Title = Title, Artist = Artist, Duration = 186 };
            check(item.Target(new[] { Song, other }, _ => key) == null, "two plausible recordings are skipped");
            other.Duration = 200;
            check(item.Target(new[] { Song, other }, _ => key) == Song && item.Target(new[] { other }, _ => key) == null,
                "duration filters alternate recordings");
            check(lyrics.Get(Song).Unshifted != item.Text, "matching alone does not write to the library");
            int count = 0;
            lyrics.Changed += _ => count++;
            item.Apply(lyrics, Song);
            var saved = new LyricsStore(library).Get(Song);
            check(saved.Source == "AURA sync" && saved.Unshifted == text && saved.Lines[0].T == 0 &&
                Math.Abs(saved.Lines[1].T - 3.8) < .001 && count == 1, "one change stores lyrics and offset atomically");
            var exported = LyricTransfer.Create(key, Song.Duration, saved);
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(LyricTransfer)).WriteObject(stream, exported);
            using var json = JsonDocument.Parse(stream.ToArray());
            var root = json.RootElement;
            check(root.GetProperty("text").GetString() == text && root.GetProperty("ms").GetInt32() == -500 &&
                root.GetProperty("h").GetString() == key && root.GetProperty("d").GetDouble() == 184,
                "PC export retains the unclamped first timestamp, Unicode and one separate offset");
            lyrics.Save(Song, text, "AURA original", true,
                "[00:00.100]<00:00.100>One\n[00:04.300]<00:04.300>Two\n[00:12.200]<00:12.200>三");
            item.Offset = 750;
            item.Apply(lyrics, Song);
            saved = new LyricsStore(library).Get(Song);
            check(saved.Source == "AURA original" && saved.ByWord && Math.Abs(saved.Lines[0].T - .85) < .001,
                "offset-only transfer keeps desktop word timings and source");
            check(Lyrics.From("one", new List<(double, string)> { (4.5, "one") }, null, "").Unshifted == "[00:04.50]one",
                "embedded synchronized tags are sent as line timestamps");
            item.Text = Plain;
            item.Offset = 0;
            item.Apply(lyrics, Song);
            check(lyrics.Get(Song).Plain == Plain && !lyrics.Get(Song).Timed, "plain text transfer works");
            item.Offset = 15001;
            check(!item.Valid, "out-of-range timing is rejected");
            item.Offset = 0;
            item.Text = new string('x', 16001);
            check(!item.Valid, "oversized lyrics are rejected");
            item.Text = "   ";
            check(!item.Valid, "empty incoming lyrics cannot clear local lyrics");
        }
    }
}
