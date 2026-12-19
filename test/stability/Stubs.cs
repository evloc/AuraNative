// Deterministic replacements for WinForms, audio devices and the library UI.
// The actual Player, Settings and SQLite logic are linked by the test project.
namespace System.Windows.Forms {
    class Timer { public int Interval; public event EventHandler Tick; public void Start() {} public void Stop() {} }
}
namespace Aura {
    class Track {
        public long Id;
        public string ArtistKey="", AlbumKey="", Era="", Title="", Artist="", Album="";
        public string Path => Id.ToString();
        public string Name => Title.Length == 0 ? Path : Title;
        public bool Fav, HasLyrics;
        public double Duration = 120, Added;
        public int Rating, Plays;
    }
    class Library {
        public Db Db;
        public static double Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public readonly ScanState Scan = new();
        public class ScanState { public bool Running; }
        public List<Track> Tracks = Enumerable.Range(1,10000).Select(i => new Track { Id=i }).ToList();
        public Track Get(long id) => id < 1 || id > Tracks.Count ? null : Tracks[(int)id-1];
        public bool Relocate(Track t) => false;
        public void RecordPlay(Track t) { t.Plays++; }
        public IEnumerable<(Track,double)> History(int n) => Array.Empty<(Track,double)>();
        public static string VersionKey(Track t) => t.Name;
    }
    enum PlayState { Stopped, Playing, Paused, Ended, Failed }
    class IAudio : IDisposable {
        public string Name => "simulated";
        public double Duration=120, Position, Rate;
        public int Volume;
        public PlayState State;
        public bool Load(string path) { Position=0; return true; }
        public void Unload() => Stop();
        public void Play() => State=PlayState.Playing;
        public void Pause() => State=PlayState.Paused;
        public void Stop() => State=PlayState.Stopped;
        public PlayState Poll() => State;
        public void Dispose() {}
    }
    class WmpAudio:IAudio { public string LastError = ""; }
    class MfAudio:IAudio {}
    class TestAudio:IAudio {}
    static class AudioEngine {
        public static IAudio Twin(IAudio a) => new IAudio();
        public static IAudio Create(bool test) => new IAudio();
        public static IAudio Fallback(IAudio a) => null;
    }
    static class AudioKind {
        public static string Detect(string p) => ".mp3";
        public static bool Matches(string p,string k) => true;
        public static string PlayableCopy(string p,string k,long id) => p;
        public static string Name(string k) => k;
        public static string Header(string p) => "";
    }
    static class FileX { public static bool Exists(string p)=>long.TryParse(p,out _) || File.Exists(p); public static string Long(string p)=>p; }
    static class App { public static void Log(string text) {} }
    static class Perf { public static void Here(string label) {} }
    class Tags {
        public bool HasLyrics;
        public string LyricsText, WordsRaw;
        public List<(double,string)> Synced;
        public static Tags Read(string path) => new();
    }
    static class CrashGuard { public static void Doing(string a,string b) {} }
    public class SmartRule {}
    public class SmartList { public List<SmartRule> Rules; public string Name,Sort; }
    static class Converter { public static int[] Rates = {320}; }
    static class Eq { public static int[] Presets = {0}; }
    static class ControlApi { public const int DefaultPort = 38917; }
}
