using System.Runtime.InteropServices;
using Aura;

if (OperatingSystem.IsLinux())
    NativeLibrary.SetDllImportResolver(typeof(Db).Assembly, (s, a, p) => s == "winsqlite3" ? NativeLibrary.Load("libsqlite3.so.0") : IntPtr.Zero);
int passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine("PASS " + name); passed++;
}

var track = new Track { Id = 1, Path = "Cloud.mp3", Title = "Cloud", Artist = "The Rain", Genre = "Custom", Duration = 180, HasArt = true };
var catalog = SmartCatalog.Parse(track, """
{"recordings":[
{"title":"Cloud","length":180100,"artist-credit":[{"name":"The Rain"}],"first-release-date":"2021-03-18","releases":[
  {"title":"Sky","release-group":{"id":"11111111-2222-3333-4444-555555555555"},"media":[{"track":[{"number":"7"}]}]},
  {"title":"Sky"},{"title":"The Hits"}]},
{"title":"Cloud","disambiguation":"live","length":180000,"artist-credit":[{"name":"The Rain"}]},
{"title":"Cloud","length":240000,"artist-credit":[{"name":"The Rain"}]}]}
""");
Check(catalog.Count == 4, "Repeated editions collapse and alternate recordings remain");
var first = catalog[0];
Check(first.Album == "Sky" && first.TrackNo == 7 && first.Year == "2021" && first.Duration == 180.1, "MusicBrainz recording fields");
Check(first.CoverUrl == "https://covers.invalid/release-group/11111111-2222-3333-4444-555555555555/front-1200", "Cover Art Archive release group");
Check(catalog.Count(x => x.Alternate(track)) == 2 && catalog.Where(x => x.Alternate(track)).All(x => !x.Defaults(track).Any(on => on)), "Live and different-duration versions start unchecked");
Check(SmartSuggestion.Missing(track) == "Album, Year, Track", "Local missing tags and artwork scan");
first.Genre = "Overwritten";
var defaults = first.Defaults(track);
Check(defaults.SequenceEqual(new[] { false, false, true, true, false, true }), "Default checkboxes preserve custom tags");
defaults[2] = false;
var edit = SmartSuggestion.Edit(track, first.Values, defaults, null);
Check(edit.Genre == null && edit.Album == null && edit.Picture == null && edit.Track == "7" && edit.Year == "2021", "Only approved fields in edit");
Check(track.Genre == "Custom" && track.Year == "" && track.HasArt, "Review has no side effects");
Check(SmartCatalog.Parse(track, "{}").Count == 0, "Empty catalog response");
var backup = AppleCatalog.Parse(track, """
{"results":[{"kind":"song","trackName":"Cloud","artistName":"The Rain","collectionName":"Sky","primaryGenreName":"Indie",
"releaseDate":"2020-03-01","trackTimeMillis":180200,"trackNumber":2},{"kind":"music-video","trackName":"Cloud","artistName":"The Rain"}]}
""").Single();
Check(backup.Source == "iTunes" && backup.Genre == "Indie" && backup.TrackNo == 2 && backup.Duration == 180.2 && backup.Year == "2020",
    "Fallback catalog reads song text and skips music videos");
Check(!new SmartSuggestion { Title = "Cloud", Artist = "Wrong" }.Preselect(track), "Unrelated artist checkboxes start clear");

using var db = new Db(":memory:");
var lib = new Library { Db = db };
var store = new SoundStore(lib);
void Seed(Track t, int seed)
{
    lib.ById.Add(t.Id, t);
    var rng = new Random(seed);
    var pcm = new float[SongSound.Rate * 14];
    if (seed > 0) for (int i = 0; i < pcm.Length; i++) pcm[i] = (float)(rng.NextDouble() - .5);
    var sound = SongSound.FromSamples(pcm, 14);
    byte[] data = new byte[sound.Print.Length * 4];
    Buffer.BlockCopy(sound.Print, 0, data, 0, data.Length);
    db.Exec("INSERT INTO sound (track_id,size,mtime,version,length,print,err) VALUES (?,?,?,?,?,?,?)",
      t.Id, 0, 0, SongSound.Version, 14, data, "");
}
var target = new Track { Id = 1, Path = "unknown.wav", Duration = 14 };
Seed(target, 42);
Seed(new Track { Id = 2, Title = "Found", Artist = "Me", Path = "a.mp3", Duration = 14 }, 42);
Seed(new Track { Id = 3, Title = "Found", Artist = "Me", Path = "b.mp3", Duration = 14, HasArt = true }, 42);
Seed(new Track { Id = 4, Title = "Unrelated", Artist = "You", Path = "c.mp3", Duration = 14 }, 12);
var silent = new Track { Id = 5, Path = "silent.mp3", Duration = 14 };
Seed(silent, 0);
store = new SoundStore(lib);
var local = SmartSuggestion.Recognize(target, lib.Tracks, store, () => false);
Check(local.Count == 1 && local[0].Recognized && local[0].Title == "Found" && local[0].CoverPath == "b.mp3", "Indexed audio recognition excludes self, unrelated audio and duplicates and prefers artwork");
Check(SmartSuggestion.Recognize(target, lib.Tracks, store, () => true).Count == 0, "Cancelled audio lookup");
try { SmartSuggestion.Recognize(silent, lib.Tracks, store, () => false); Check(false, "Silent audio"); }
catch (InvalidDataException) { Check(true, "Silent audio rejected"); }
Console.WriteLine(passed + " Smart Library checks passed");
