using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Aura
{
    // Favorites sync with the iPhone (FavSync.cs): started with the window, the pairing window.
    sealed partial class MainForm
    {
        internal FavSync FavSync;
        internal SongSender Sender;
        PairForm pairing;
        SignInForm signIn;

        void StartFavSync()
        {
            try
            {
                Sender = new SongSender(this);
                string name = (Prefs.TogetherName ?? "").Trim().Length > 0 ? Prefs.TogetherName.Trim() + "'s PC" : Environment.MachineName;
                FavSync = new FavSync(Lib, App.DataDir, name,
                    a => { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } },
                    f => IsHandleCreated && !IsDisposed ? Invoke(f) : null,
                    () => Prefs.SmartLists,
                    () => { Prefs.Save(); Side.Invalidate(); if (Current?.Kind == "smart" && Page is TrackPage tp) tp.Reload(); });
                FavSync.Changed += () => { if (Page is SettingsPage sp) sp.Invalidate(); pairing?.Refresh_(); signIn?.Refresh_(); };
                FavSync.Got += (from, id, done, failed) => Sender?.Answered(from, id, done, failed);
                FavSync.LyricsReceived += ReviewLyrics;
                // a playlist changed here: sent a few seconds from now
                double lastSig = -1;
                Lib.Changed += () =>
                {
                    double sig = Lib.Playlists.Count * 1e9 + Lib.Playlists.Sum(p => p.Updated + p.Items.Count + p.Name.Length);
                    if (sig != lastSig) { if (lastSig >= 0) FavSync?.ListsChanged(); lastSig = sig; }
                };
            }
            catch (Exception e) { App.Log("favorites sync: " + e.Message); }
        }

        public void ShowSignIn()
        {
            if (FavSync == null) return;
            if (signIn != null && !signIn.IsDisposed) { signIn.Activate(); return; }
            signIn = new SignInForm(this);
            signIn.FormClosed += (s, e) => signIn = null;
            signIn.Show(this);
        }

        // "Send to iPhone" in the songs and playlists menus (signed in, with a phone seen)
        public ToolStripMenuItem SendToPhoneItem(IList<Track> tracks)
        {
            var phones = FavSync?.Paired == true ? FavSync.Phones : new List<PeerItem>();
            if (phones.Count <= 1)
            {
                var phone = phones.FirstOrDefault();
                return Menus.Item(phone == null ? "Send to iPhone (sign in on the phone first)" : "Send to " + phone.Name, () => { if (phone != null) Sender.Send(tracks, phone); else ShowSignIn(); }, true);
            }
            var item = Menus.Item("Send to iPhone", null);
            Menus.Sub(item);
            foreach (var p in phones) { var pp = p; item.DropDownItems.Add(Menus.Item(p.Name, () => Sender.Send(tracks, pp))); }
            return item;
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

namespace Aura
{
    // Sign in with your AURA name and password: the same on every device, and they all sync.
    sealed class SignInForm : DarkForm
    {
        readonly MainForm shell;
        readonly TextBox name, pw;
        readonly CheckBox show;
        readonly Label note, status;
        readonly Button go, close;

        public SignInForm(MainForm shell) : base("Sign in to sync", 560, 430)
        {
            this.shell = shell;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            int x = Theme.P(24), w = Theme.P(512);
            var how = Lbl("Pick a name and a password, and use the same ones in AURA on your iPhone (More → Your devices). There's no account to make: signing in the first time makes it. Favorites, plays, playlists and smart playlists then sync between every device signed in.", Theme.Sub, 13f);
            how.SetBounds(x, Theme.P(16), w, Theme.P(76)); how.TextAlign = ContentAlignment.TopLeft;
            var nl = Lbl("AURA name"); nl.SetBounds(x, Theme.P(102), Theme.P(110), Theme.P(30));
            name = Box(""); name.SetBounds(x + Theme.P(120), Theme.P(104), Theme.P(380), Theme.P(26));
            var pl = Lbl("Password"); pl.SetBounds(x, Theme.P(146), Theme.P(110), Theme.P(30));
            pw = Box(""); pw.UseSystemPasswordChar = true; pw.SetBounds(x + Theme.P(120), Theme.P(148), Theme.P(380), Theme.P(26));
            show = new CheckBox { Text = "Show the password", ForeColor = Theme.Sub, Font = Theme.Font(12) };
            show.SetBounds(x + Theme.P(120), Theme.P(184), Theme.P(240), Theme.P(26));
            show.CheckedChanged += (s, e) => pw.UseSystemPasswordChar = !show.Checked;
            note = Lbl("Use a password you don't use anywhere else: it's what locks your data, so only your devices can read it (not even the message board that carries it). AURA can't get it back if you forget it — then sign in everywhere with a new one (your music stays). 8 or more characters.", Theme.Faint, 12f);
            note.SetBounds(x, Theme.P(220), w, Theme.P(80)); note.TextAlign = ContentAlignment.TopLeft;
            status = Lbl("", Theme.AccentText, 13f);
            status.SetBounds(x, Theme.P(306), w, Theme.P(50)); status.TextAlign = ContentAlignment.TopLeft;
            go = Btn("Sign in", true); go.SetBounds(Theme.P(426), Theme.P(372), Theme.P(110), Theme.P(36));
            close = Btn("Cancel", false); close.SetBounds(Theme.P(306), Theme.P(372), Theme.P(110), Theme.P(36));
            go.Click += (s, e) => Go();
            close.Click += (s, e) => Close();
            // an old "too short" message goes away once you type again
            EventHandler typed = (s, e) => { if (go.Enabled) status.Text = ""; };
            name.TextChanged += typed; pw.TextChanged += typed;
            AcceptButton = go; CancelButton = close;
            Controls.AddRange(new Control[] { how, nl, name, pl, pw, show, note, status, go, close });
        }

        void Go()
        {
            var n = name.Text; var p = pw.Text;
            var bad = SyncLock.AccountProblem(n, p);
            if (bad != null) { status.ForeColor = Color.FromArgb(255, 107, 107); status.Text = bad; return; }
            go.Enabled = false; status.ForeColor = Theme.AccentText;
            status.Text = "Signing in… this takes a moment — it makes your password slow to guess.";
            Together.Run(() =>
            {
                var err = shell.FavSync.SignIn(n, p);
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    if (err != null) { go.Enabled = true; status.ForeColor = Color.FromArgb(255, 107, 107); status.Text = err; return; }
                    shell.Toast("Signed in as " + SyncLock.AccountName(n) + " — syncing now");
                    Close();
                }));
            });
        }

        public void Refresh_() { }

        // for the tests
        internal void TestFill(string n, string p) { name.Text = n; pw.Text = p; }
        internal void TestGo() => Go();
        internal string TestStatus => status.Text;
    }
}
