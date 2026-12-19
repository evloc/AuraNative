using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
#if !RECOGNITION_TEST
using System.Threading.Tasks;
using System.Windows.Forms;
#endif

namespace Aura
{
    // Only called by the Smart Library's explicit Identify online action.
    static class ExternalRecognition
    {
        const int SampleRate = 16000, ClipSeconds = 12;
        internal sealed class LookupError : Exception { public LookupError(string reason) : base(reason) { } }

#if !RECOGNITION_TEST
        static string Consent(IWin32Window owner, Track song)
        {
            using (var dialog = new DarkForm("Identify with AudD", 530, 312))
            {
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                var title = DarkForm.Lbl(song.Name + "  ·  " + song.ArtistName, Theme.Text, 16);
                title.UseMnemonic = false;
                title.AutoEllipsis = true;
                title.SetBounds(Theme.P(24), Theme.P(16), Theme.P(482), Theme.P(26));
                var info = DarkForm.Lbl("Send up to 12 seconds of audio from this song to AudD for identification? AURA leaves out the file name and tags. You can review the result before saving changes.");
                info.SetBounds(Theme.P(24), Theme.P(48), Theme.P(482), Theme.P(68));
                var label = DarkForm.Lbl("AudD API token (optional)", Theme.Text);
                label.SetBounds(Theme.P(24), Theme.P(124), Theme.P(480), Theme.P(22));
                var token = DarkForm.Box();
                token.UseSystemPasswordChar = true;
                token.AccessibleName = label.Text;
                token.MaxLength = 512;
                token.SetBounds(Theme.P(34), Theme.P(159), Theme.P(462), Theme.P(26));
                var note = DarkForm.Lbl("Leave blank for the limited public demo. Using your own token may incur charges on your AudD account. AURA does not save your token.");
                note.SetBounds(Theme.P(24), Theme.P(191), Theme.P(480), Theme.P(50));
                var cancel = DarkForm.Btn("Cancel", false);
                cancel.SetBounds(Theme.P(236), Theme.P(256), Theme.P(110), Theme.P(36));
                cancel.DialogResult = DialogResult.Cancel;
                var send = DarkForm.Btn("Send clip to AudD", true);
                send.SetBounds(Theme.P(356), Theme.P(256), Theme.P(150), Theme.P(36));
                send.DialogResult = DialogResult.OK;
                dialog.CancelButton = cancel;
                dialog.Controls.AddRange(new Control[] { title, info, label, token, note, cancel, send });
                return dialog.ShowDialog(owner) == DialogResult.OK ? token.Text.Trim() : null;
            }
        }

        public static async Task<SmartSuggestion> RecognizeAsync(IWin32Window owner, Track song)
        {
            string path = song.Path, key = Consent(owner, song);
            if (key == null) return null;
            long id = song.Id;
            var window = owner as Control;
            using (var stop = new CancellationTokenSource())
            {
                EventHandler close = (s, e) => stop.Cancel();
                if (window != null) window.Disposed += close;
                try
                {
                    string notice;
                    try
                    {
                        var match = await Task.Run(() =>
                        {
                            float[] pcm;
                            double seconds;
                            try { pcm = Decoder.Mono(path, id, SampleRate, 24, () => stop.IsCancellationRequested, out seconds); }
                            catch { throw new LookupError("AURA couldn't read this audio file. Check that the song plays on this PC."); }
                            stop.Token.ThrowIfCancellationRequested();
                            // Mono downsamples but does not upsample low-rate recordings.
                            int rate = seconds > 0 ? (int)Math.Round(pcm.Length / seconds) : SampleRate;
                            return Upload(Wave(pcm, Math.Min(rate, SampleRate)), key, stop.Token);
                        });
                        if (match != null && !stop.IsCancellationRequested) return match;
                        notice = "AudD didn't recognize this clip. Try searching by title or artist instead.";
                    }
                    catch (LookupError ex) { notice = ex.Message; }
                    catch { notice = "AURA couldn't complete this lookup. Check your connection and try again."; }
                    if (!stop.IsCancellationRequested)
                        MessageBox.Show(owner, notice, "Identify with AudD", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return null;
                }
                finally { if (window != null) window.Disposed -= close; }
            }
        }
#endif

        // Prefer a later window with the most audible half-seconds, avoiding silent intros.
        // Only freshly encoded mono samples are sent. No path, tags, cover or original container.
        internal static byte[] Wave(float[] samples, int rate)
        {
            if (rate < 1000 || rate > SampleRate || samples.Length < 5 * rate)
                throw new LookupError("Choose a track with at least five seconds of audio.");
            int step = rate / 2, count = Math.Min(samples.Length, rate * ClipSeconds);
            int best = 0, start = 0;
            for (int i = 0; i + count <= samples.Length; i += step)
            {
                int active = 0;
                for (int j = i; j + step <= i + count; j += step)
                {
                    double energy = 0;
                    for (int k = j; k < j + step; k++)
                        energy += samples[k] * samples[k];
                    if (energy > step * 1e-7) active++;
                }
                if (active >= best) { start = i; best = active; }
            }
            if (best < 6) throw new LookupError("The opening of this track is too quiet to identify. Try a title search.");
            using (var ms = new MemoryStream(44 + count * 2))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + count * 2);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2);
                w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(count * 2);
                for (int i = start; i < start + count; i++)
                    w.Write((short)Math.Max(-32768, Math.Min(32767, Math.Round(samples[i] * 32768.0))));
                return ms.ToArray();
            }
        }

        internal static byte[] Multipart(byte[] wave, string token, string boundary)
        {
            if (string.IsNullOrWhiteSpace(token)) token = "test"; // AudD's documented public demo
            if (token.Any(char.IsControl)) throw new LookupError("Check the AudD API token and try again.");
            var prefix = Encoding.UTF8.GetBytes(
                "--" + boundary + "\r\nContent-Disposition: form-data; name=\"api_token\"\r\n\r\n" + token +
                "\r\n--" + boundary + "\r\nContent-Disposition: form-data; name=\"return\"\r\n\r\napple_music" +
                "\r\n--" + boundary + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"clip.wav\"\r\nContent-Type: audio/wav\r\n\r\n");
            var suffix = Encoding.ASCII.GetBytes("\r\n--" + boundary + "--\r\n");
            using (var data = new MemoryStream(prefix.Length + wave.Length + suffix.Length))
            {
                data.Write(prefix, 0, prefix.Length);
                data.Write(wave, 0, wave.Length);
                data.Write(suffix, 0, suffix.Length);
                return data.ToArray();
            }
        }

        static SmartSuggestion Upload(byte[] wave, string key, CancellationToken stop)
        {
            var boundary = "Aura" + Guid.NewGuid().ToString("N");
            var body = Multipart(wave, key, boundary);
            var request = (HttpWebRequest)WebRequest.Create("https://api.audd.io/");
            request.Method = "POST";
            request.UserAgent = Net.AppUA;
            request.Accept = "application/json";
            request.AllowAutoRedirect = false;
            request.ReadWriteTimeout = request.Timeout = 20000;
            request.ContentType = "multipart/form-data; boundary=" + boundary;
            request.ContentLength = body.Length;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
            using (timeout.Token.Register(request.Abort))
            {
                timeout.CancelAfter(20000);
                try
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    using (var stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
                    using (var reply = (HttpWebResponse)request.GetResponse())
                    using (var input = reply.GetResponseStream())
                    using (var reader = new StreamReader(input))
                    {
                        if (reply.StatusCode != HttpStatusCode.OK) throw new LookupError("AudD is unavailable right now.");
                        var buffer = new char[256 * 1024];
                        int n = reader.ReadBlock(buffer, 0, buffer.Length);
                        if (n == buffer.Length) throw new LookupError("AudD returned an unusually large response.");
                        return Parse(new string(buffer, 0, n));
                    }
                }
                catch (WebException e)
                {
                    using (var response = e.Response as HttpWebResponse)
                    {
                        if ((int?)response?.StatusCode == 429 || response?.StatusCode == HttpStatusCode.Unauthorized ||
                            response?.StatusCode == HttpStatusCode.Forbidden) throw new LookupError(AccessIssue);
                    }
                    throw new LookupError("AURA couldn't reach AudD. Check your connection and try again.");
                }
            }
        }

        const string AccessIssue = "AudD declined the request. The demo may have reached its limit. If you use a personal token, check your token and quota.";
        [DataContract] sealed class Reply
        {
            [DataMember] public string status;
            [DataMember] public Result result;
            [DataMember] public Failure error;
        }
        [DataContract] sealed class Failure { [DataMember] public int? error_code; }
        [DataContract] sealed class Result
        {
            [DataMember] public string title, artist, album, release_date;
            [DataMember] public Apple apple_music;
        }
        [DataContract] sealed class Apple
        {
            [DataMember] public string albumName, releaseDate;
            [DataMember] public string[] genreNames;
            [DataMember] public int? trackNumber, durationInMillis;
            [DataMember] public Artwork artwork;
        }
        [DataContract] sealed class Artwork { [DataMember] public string url; }

        internal static SmartSuggestion Parse(string json)
        {
            Reply reply;
            try { reply = Net.Json<Reply>(json); }
            catch { throw new LookupError("AURA couldn't read the response from AudD."); }
            if (reply?.status != "success")
            {
                // Never surface a raw server message, which may echo the supplied token.
                switch (reply?.error?.error_code)
                {
                    case 900: case 901: throw new LookupError(AccessIssue);
                    case 300: case 400: case 500:
                        throw new LookupError("AudD couldn't analyze this clip. Try searching by title or artist.");
                    default: throw new LookupError("AudD couldn't complete the request. Check your quota or try again later.");
                }
            }
            var result = reply.result;
            if (string.IsNullOrWhiteSpace(result?.title) || string.IsNullOrWhiteSpace(result.artist)) return null;
            var apple = result.apple_music;
            var art = apple?.artwork?.url?.Replace("{w}", "1000").Replace("{h}", "1000");
            if (!Uri.TryCreate(art, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !uri.Host.EndsWith(".mzstatic.com", StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort || uri.UserInfo.Length > 0)
                art = "";
            string date = !string.IsNullOrWhiteSpace(result.release_date) ? result.release_date : apple?.releaseDate;
            return new SmartSuggestion
            {
                Source = "AudD", Recognized = true,
                Title = result.title.Trim(), Artist = result.artist.Trim(),
                Album = (!string.IsNullOrWhiteSpace(result.album) ? result.album : apple?.albumName ?? "").Trim(),
                Year = date?.Length >= 4 && int.TryParse(date.Substring(0, 4), out var year) && year >= 1000 ? date.Substring(0, 4) : "",
                Genre = apple?.genreNames?.FirstOrDefault(g => !string.IsNullOrWhiteSpace(g) && g != "Music") ?? "",
                TrackNo = Math.Max(0, apple?.trackNumber ?? 0),
                Duration = Math.Max(0, apple?.durationInMillis ?? 0) / 1000.0, CoverUrl = art
            };
        }
    }
}
