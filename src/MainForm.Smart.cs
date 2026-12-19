using System;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Smart playlists you make yourself (see Smart.cs and SmartForm.cs).
    sealed partial class MainForm
    {
        public void NewSmartList()
        {
            using (var f = new SmartForm(this, null))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Result == null) return;
                var l = f.Result;
                l.Id = Prefs.SmartLists.Count == 0 ? 1 : Prefs.SmartLists.Max(x => x.Id) + 1;
                Prefs.SmartLists.Add(l);
                Prefs.Save();
                FavSync?.ListsChanged();
                Side.Invalidate();
                Go(new Route("smart", "c" + l.Id));
            }
        }

        public void EditSmartList(SmartList l)
        {
            using (var f = new SmartForm(this, l))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Result == null) return;
                l.Name = f.Result.Name; l.Any = f.Result.Any; l.Rules = f.Result.Rules; l.Sort = f.Result.Sort; l.Limit = f.Result.Limit;
                Prefs.Save();
                FavSync?.ListsChanged();
                Side.Invalidate();
                if (Current?.Kind == "smart" && Current.Key == "c" + l.Id && Page is TrackPage tp) tp.Reload(); else Go(new Route("smart", "c" + l.Id));
            }
        }

        public void DeleteSmartList(SmartList l)
        {
            if (MessageBox.Show(this, "Delete the smart playlist \"" + l.Name + "\"? The songs stay in your library.", "Delete smart playlist", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Prefs.SmartLists.Remove(l);
            Prefs.Save();
            FavSync?.ListsChanged();
            Side.Invalidate();
            if (Current?.Kind == "smart" && Current.Key == "c" + l.Id) Go(new Route("home"));
        }

        // a normal playlist with the songs it has right now (it won't change by itself after that)
        public void FreezeSmartList(SmartList l)
        {
            var ids = Smart.Run(l, Lib.Tracks, Library.Now).Select(t => t.Id).ToList();
            var p = Lib.CreatePlaylist(l.Name, ids);
            Toast("Made the playlist " + p.Name + " with " + Theme.Count(ids.Count, "song"));
        }
    }
}
