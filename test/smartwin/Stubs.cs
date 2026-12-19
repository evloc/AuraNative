// The tests link the real SQLite store, fingerprint analysis, marker detection and catalog parser.
namespace Aura
{
    class Track
    {
        public long Id, Size;
        public string Title = "", Artist = "", Path = "", Album = "", AlbumArtist = "", Genre = "", Year = "";
        public int TrackNo, Plays;
        public double Duration, Mtime, Added;
        public bool HasArt, HasLyrics;
        public string Name => Title;
        public string AlbumKey => Album + Artist;
    }
    class TagEdit { public string Title, Artist, Album, Genre, Year, Track; public byte[] Picture; }
    class Library
    {
        public Db Db;
        public static double Now => 0;
        public Dictionary<long, Track> ById = new();
        public List<Track> Tracks => ById.Values.ToList();
        public static string VersionKey(Track t) => t.Title;
        public void Load() {}
    }
    static class FileX
    {
        public static string Long(string p) => p;
        public static bool Exists(string p) => false;
        public static string ForPlayer(string p) => p;
        public static Stream OpenRead(string p, int n) => throw new NotSupportedException();
    }
    static class App { public static bool Lite => true; public const string Version = "TEST"; public static void Log(string s) {} }
    static class Mf { public static void Read(string p, Action<float[], int, int, int> b, Func<bool> c) => throw new NotSupportedException(); }
    static class AudioKind
    {
        public static string Detect(string p) => "";
        public static bool Matches(string p, string k) => true;
        public static string PlayableCopy(string p, string k, long id) => p;
    }
    static class CrashGuard { public static void Doing(string name, string s) {} }
    static class Perf { public static void Here(string s) {} }
    class LyricsStore { public static string Sidecar(string p) => null; public void Forget(long id) {} }
    static class CoverSearch
    {
        public const string CoverArtUrl = "https://covers.invalid", MusicBrainzUrl = "https://music.invalid", ItunesUrl = "https://apple.invalid";
    }
    static class Editing { public static (string artist, string title, int track) FromName(string p) => ("", Path.GetFileNameWithoutExtension(p), 0); }
}
