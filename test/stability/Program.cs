using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Aura {
    sealed partial class Player {
        static int passed;
        static void Check(bool value, string label) {
            if (!value) throw new Exception(label);
            Console.WriteLine("PASS " + label);
            passed++;
        }
        public static void Main() {
            if (OperatingSystem.IsLinux())
                NativeLibrary.SetDllImportResolver(typeof(Db).Assembly, (s,a,p) => s=="winsqlite3" ? NativeLibrary.Load("libsqlite3.so.0") : IntPtr.Zero);
            string dir = Directory.CreateTempSubdirectory("aura-test").FullName;
            try {
                Settings.Dir = dir;
                var lib = new Library();
                using var p = new Player(lib, new IAudio());
                p.PlayList(new long[]{1,2,3,4,5},1);
                p.RemoveUpNext(1);
                p.PlayNext(new long[]{6,7});
                p.SetShuffle(true);
                Check(p.Current.Id==2 && p.UpNext().Take(2).SequenceEqual(new long[]{6,7}), "shuffle holds priority songs");
                p.SetShuffle(false);
                Check(p.UpNext().SequenceEqual(new long[]{6,7,3,5}), "removed track stays removed");
                p.MoveUpNext(new List<int>{3},1);
                p.SetShuffle(true); p.SetShuffle(false);
                Check(p.UpNext().SequenceEqual(new long[]{6,5,7,3}), "drag order retained");
                p.ClearUpNext(); p.SetShuffle(true); p.SetShuffle(false);
                Check(!p.UpNext().Any(), "cleared queue stays empty");
                p.Next();
                Check(!p.IsPlaying && p.Current.Id==2, "repeat off stops");
                foreach (int mode in new[]{-1,5}) {
                    p.PlayList(new long[]{1,2,3}); p.Between=mode; p.audio.Position=119;
                    p.PollMore();
                    Check(p.twin?.Track.Id==2, "next prepared " + mode);
                    var old=p.twin.Engine;
                    p.PlayNext(new long[]{4});
                    Check(p.twin==null && old.State!=PlayState.Playing, "stale engine cancelled " + mode);
                    p.PollMore();
                    Check(p.TakeOverFromTwin() && p.Current.Id==4 && p.Queue[p.Order[p.Pos]]==4, "edited handoff " + mode);
                    p.audio.Position=119; p.PollMore(); p.ClearUpNext();
                    Check(!p.TakeOverFromTwin(), "no stale handoff after clear " + mode);
                }
                p.PlayList(new long[]{1,2}); p.audio.Position=119; p.PollMore();
                p.SetSleep(-1); Check(p.twin==null,"sleep cancels active fade"); p.SetSleep(0);
                foreach(int n in new[]{1000,5000,10000}) {
                    var ids = Enumerable.Range(1,n).Select(x=>(long)x).ToList();
                    var runs = new List<double>();
                    for(int run=0;run<7;run++) {
                    var time=Stopwatch.StartNew();
                    p.PlayList(ids,n/3); p.SetShuffle(true); p.SetShuffle(false);
                    var settings=new Settings();
                    p.SaveTo(settings); settings.Save(); var read=Settings.Load();
                    using var restored=new Player(lib,new IAudio());
                    restored.RestoreFrom(read);
                    runs.Add(time.Elapsed.TotalMilliseconds);
                    if (!restored.Queue.SequenceEqual(ids) || !restored.Order.SequenceEqual(p.Order)
                       || restored.Current.Id!=p.Current.Id) throw new Exception("queue round trip failed");
                    }
                    runs.Sort();
                    Check(runs.Count==7,"queue round trip " + n);
                    Console.WriteLine(n+" playlist / shuffle / settings save and restore median ms "+runs[3].ToString("F1"));
                }
                File.WriteAllText(Path.Combine(dir,"settings.json"),"{");
                var rescued=Settings.Load();
                Check(rescued.Queue.Count==10000 && Settings.LoadWarning!=null,"settings fallback to previous");
                rescued.Save();
                Check(Settings.Load().Queue.Count==10000,"recovered settings saved");
                string db=Path.Combine(dir,"library.db"), backup=Path.Combine(dir,"Backups","library.db");
                using var live=new Db(db);
                live.Exec("CREATE TABLE tracks (id INTEGER)");
                live.Exec("INSERT INTO tracks VALUES (42)");
                Db.BackupIfDue(db);
                using (var copy=new Db(backup,true)) Check(Convert.ToInt64(copy.Scalar("SELECT id FROM tracks"))==42,"SQLite backup includes WAL");
                live.Exec("INSERT INTO tracks VALUES (43)");
                Db.BackupIfDue(db);
                Check(!File.Exists(backup+".previous"),"daily throttle");
                File.SetLastWriteTimeUtc(backup,DateTime.UtcNow.AddDays(-2));
                Db.BackupIfDue(db);
                using(var prev=new Db(backup+".previous",true)) Check(Convert.ToInt64(prev.Scalar("SELECT count(*) FROM tracks"))==1,"prior backup kept");
                using(var current=new Db(backup,true)) Check(Convert.ToInt64(current.Scalar("SELECT count(*) FROM tracks"))==2,"latest backup verified");
                LyricsChecks.Run(dir, Check);
                Console.WriteLine(passed+" desktop checks passed");
            } finally { Directory.Delete(dir,true); }
        }
    }
}
