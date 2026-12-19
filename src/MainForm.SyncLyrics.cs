using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Aura
{
    sealed partial class MainForm
    {
        bool sendingLyrics, reviewingLyrics;
        readonly Queue<(string device, LyricTransfer item, object session)> lyricInbox = new Queue<(string, LyricTransfer, object)>();

        async void SendLyrics(Track track)
        {
            if (sendingLyrics) { Toast("Already sending lyrics"); return; }
            if (FavSync == null || !FavSync.Paired) { Toast("Sign in or pair both devices first"); ShowSignIn(); return; }
            var session = FavSync.Session;
            try
            {
                var current = Lyrics.Get(track);
                if (current == null) { Toast("Add lyrics to this song first"); return; }
                var item = LyricTransfer.Create(SyncLock.KeyOf(track), track.Duration, current);
                if (!item.Valid) { Toast("Use up to 16,000 characters of lyrics per song"); return; }
                if (MessageBox.Show(this, "Send the saved lyrics and timing for “" + track.Name +
                    "” to your other AURA devices? Each device will ask before saving. Both devices need this song and the latest update.",
                    "Send lyrics", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                sendingLyrics = true;
                Toast("Sending lyrics…");
                await Task.Run(() => FavSync.Tell(new SyncMsg { K = "lyrics", Lyrics = item }, session));
                if (!IsDisposed) Toast("Lyrics sent. Open AURA on your other device to review.");
            }
            catch (Exception) { if (!IsDisposed) Toast("Couldn’t send the lyrics. Check your connection and try again."); }
            finally { sendingLyrics = false; }
        }

        void ReviewLyrics(string device, LyricTransfer item)
        {
            lyricInbox.Enqueue((device, item, FavSync.Session));
            if (reviewingLyrics) return;
            reviewingLyrics = true;
            try
            {
                while (lyricInbox.Count > 0 && !IsDisposed)
                {
                    var next = lyricInbox.Dequeue();
                    if (next.session != FavSync.Session) continue;
                    try { ReviewOne(next.device, next.item, next.session); }
                    catch (Exception) { if (!IsDisposed) Toast("Couldn’t apply these lyrics. Try sending them again."); }
                }
            }
            finally { reviewingLyrics = false; }
        }

        void ReviewOne(string device, LyricTransfer item, object session)
        {
            var target = item.Target(Lib.Tracks, SyncLock.KeyOf);
            if (target == null) { Toast("Lyrics skipped. Check that one copy matches the title, artist and duration."); return; }
            var current = Lyrics.Get(target);
            bool same = item.SameText(current);
            if (same && current.OffsetMs == item.Offset) return;
            string action = same ? "Change the timing adjustment" : current != null ? "Replace your saved lyrics and timing" : "Save these lyrics";
            string preview = item.Text.Length <= 170 ? item.Text : item.Text.Substring(0, 170) + "…";
            string from = string.IsNullOrWhiteSpace(device) ? "Another device" : device;
            string prompt = from + " sent lyrics for “" + target.Name + "” by " + target.Artist +
                ".\n\n" + preview + "\n\n" + action + " on this PC? The new adjustment is " + item.Offset + " ms.";
            if (MessageBox.Show(ActiveForm ?? this, prompt, "Review lyrics", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            // Metadata, lyrics or even the whole account can change while reviewing.
            if (IsDisposed || session != FavSync.Session) return;
            if (item.Target(Lib.Tracks, SyncLock.KeyOf) != target || Lyrics.Get(target) != current)
            {
                Toast("The song changed. Please send the lyrics again.");
                return;
            }
            item.Apply(Lyrics, target);
            Toast("Lyrics saved for " + target.Name);
        }
    }
}
