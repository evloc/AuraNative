using System;
using System.Drawing;
using System.Windows.Forms;

namespace Aura
{
    // Favorites sync with the iPhone (FavSync.cs): started with the window, the pairing window.
    sealed partial class MainForm
    {
        internal FavSync FavSync;
        PairForm pairing;

        void StartFavSync()
        {
            try
            {
                string name = (Prefs.TogetherName ?? "").Trim().Length > 0 ? Prefs.TogetherName.Trim() + "'s PC" : Environment.MachineName;
                FavSync = new FavSync(Lib, App.DataDir, name, a => { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } });
                FavSync.Changed += () => { if (Page is SettingsPage sp) sp.Invalidate(); pairing?.Refresh_(); };
            }
            catch (Exception e) { App.Log("favorites sync: " + e.Message); }
        }

        public void PairPhone()
        {
            if (FavSync == null) return;
            if (pairing != null && !pairing.IsDisposed) { pairing.Activate(); return; }
            FavSync.StartPairing();
            pairing = new PairForm(this);
            pairing.FormClosed += (s, e) => { if (FavSync.PairCode != null) FavSync.CancelPairing(); pairing = null; };
            pairing.Show(this);
        }

        public void UnpairPhone()
        {
            if (FavSync == null || !FavSync.Paired) return;
            if (MessageBox.Show(this, "Stop syncing favorites with " + (FavSync.Peer.Length > 0 ? FavSync.Peer : "your iPhone") + "? Your favorites stay as they are on both.", "Favorites sync", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            FavSync.Unpair();
            Toast("Favorites sync is off");
        }
    }

    // The code to type on the iPhone, then "Allow?" when the phone says hello.
    sealed class PairForm : DarkForm
    {
        readonly MainForm shell;
        readonly Label code, how, status;
        readonly Button allow, deny, close;

        public PairForm(MainForm shell) : base("Pair your iPhone", 520, 330)
        {
            this.shell = shell;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            int x = Theme.P(24), w = Theme.P(472);
            how = Lbl("On your iPhone: AURA → More → Sync favorites with your PC, and type this code:", Theme.Sub, 13.5f);
            how.SetBounds(x, Theme.P(18), w, Theme.P(44)); how.TextAlign = ContentAlignment.TopLeft;
            code = Lbl("", Theme.Text, 30);
            code.Font = new Font(FontFamily.GenericMonospace, Theme.P(26), FontStyle.Bold, GraphicsUnit.Pixel);
            code.TextAlign = ContentAlignment.MiddleCenter;
            code.SetBounds(x, Theme.P(66), w, Theme.P(64));
            status = Lbl("", Theme.Faint, 13);
            status.SetBounds(x, Theme.P(140), w, Theme.P(96)); status.TextAlign = ContentAlignment.TopLeft;
            allow = Btn("Allow", true); allow.SetBounds(Theme.P(386), Theme.P(276), Theme.P(110), Theme.P(36));
            deny = Btn("Don't allow", false); deny.SetBounds(Theme.P(256), Theme.P(276), Theme.P(120), Theme.P(36));
            close = Btn("Cancel", false); close.SetBounds(Theme.P(386), Theme.P(276), Theme.P(110), Theme.P(36));
            allow.Click += (s, e) => { shell.FavSync.Answer(true); Refresh_(); };
            deny.Click += (s, e) => { shell.FavSync.Answer(false); Close(); };
            close.Click += (s, e) => Close();
            Controls.AddRange(new Control[] { how, code, status, allow, deny, close });
            Refresh_();
        }

        public void Refresh_()
        {
            if (IsDisposed) return;
            var fs = shell.FavSync;
            bool asking = fs.Asking != null;
            if (fs.Paired && fs.PairCode == null)
            {
                code.Text = "✓ Paired";
                how.Text = "";
                status.Text = "Paired with " + (fs.Peer.Length > 0 ? fs.Peer : "your iPhone") + ". Hearts now go both ways while AURA is open on both. Favorites you already had on each are added to the other.";
                allow.Visible = deny.Visible = false; close.Visible = true; close.Text = "Done";
                return;
            }
            code.Text = fs.PairCode != null ? SyncLock.ShowCode(fs.PairCode) : "—";
            if (fs.PairError != null) status.Text = fs.PairError;
            else if (asking) status.Text = "“" + fs.Asking + "” wants to sync favorites with this PC.\nOnly click Allow if that's your phone and you just typed the code.";
            else if (fs.PairCode == null) status.Text = "The code ran out. Close this and click Pair again.";
            else status.Text = "Waiting for your phone… The code works for 10 minutes, once.\nEverything is locked so only this PC and your phone can read it.";
            status.ForeColor = asking ? Theme.Text : Theme.Faint;
            allow.Visible = deny.Visible = asking;
            close.Visible = !asking;
        }

        // for the tests
        internal string TestCode => code.Text;
        internal string TestStatus => status.Text;
        internal void TestAllow() => allow.PerformClick();
    }
}
