using System;
using System.Linq;
using System.Text;
using static Aura.ExternalRecognition;

namespace Aura
{
    static class App { public const string Version = "offline-tests"; }
    sealed class SmartSuggestion
    {
        public string Source, Title, Artist, Album, Year, Genre, CoverUrl;
        public int TrackNo;
        public double Duration;
        public bool Recognized;
    }

    // Synthetic samples and fixture JSON only. No external calls or audio files.
    static class Program
    {
        static int passed;
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception(reason);
            passed++;
        }

        static void Reject(Action work, string reason)
        {
            try { work(); }
            catch (LookupError e) { Check(!e.Message.Contains("PRIVATE"), "don't display raw data"); return; }
            throw new Exception(reason);
        }

        static void Main()
        {
            const int rate = 16000;
            var pcm = new float[rate * 24];
            for (int i = rate * 12; i < pcm.Length; i++) pcm[i] = 0.5f;
            pcm[rate * 12] = 1.2f;
            pcm[rate * 12 + 1] = -1.5f;
            var wave = Wave(pcm, rate);
            Check(wave.Length == 44 + 12 * 2 * rate, "12 second cap");
            Check(Encoding.ASCII.GetString(wave, 0, 4) == "RIFF" && BitConverter.ToInt32(wave, 4) == wave.Length - 8, "RIFF");
            Check(Encoding.ASCII.GetString(wave, 8, 8) == "WAVEfmt " && BitConverter.ToInt32(wave, 16) == 16, "wave format");
            Check(BitConverter.ToInt16(wave, 20) == 1 && BitConverter.ToInt16(wave, 22) == 1, "PCM mono");
            Check(BitConverter.ToInt32(wave, 24) == rate && BitConverter.ToInt32(wave, 28) == rate * 2, "sample and byte rates");
            Check(BitConverter.ToInt16(wave, 32) == 2 && BitConverter.ToInt16(wave, 34) == 16, "sample alignment");
            Check(Encoding.ASCII.GetString(wave, 36, 4) == "data" && BitConverter.ToInt32(wave, 40) == wave.Length - 44, "data length");
            Check(BitConverter.ToInt16(wave, 44) == short.MaxValue && BitConverter.ToInt16(wave, 46) == short.MinValue, "skip silence and clamp");
            Check(BitConverter.ToInt16(wave, 48) == 16384, "amplitude");
            var shortClip = Wave(Enumerable.Repeat(0.1f, 8000 * 6).ToArray(), 8000);
            Check(shortClip.Length == 44 + 8000 * 6 * 2 && BitConverter.ToInt32(shortClip, 24) == 8000, "low sample rate");
            Reject(() => Wave(new float[rate * 4], rate), "too short");
            Reject(() => Wave(new float[rate * 13], rate), "silent");

            var payload = Multipart(shortClip, "", "B");
            var wire = Encoding.ASCII.GetString(payload);
            Check(wire.StartsWith("--B\r\nContent-Disposition: form-data; name=\"api_token\"\r\n\r\ntest\r\n"), "demo token");
            Check(wire.Contains("name=\"return\"\r\n\r\napple_music\r\n"), "artwork requested");
            Check(wire.Contains("name=\"file\"; filename=\"clip.wav\"\r\nContent-Type: audio/wav\r\n\r\nRIFF"), "generic filename");
            Check(payload.Skip(wire.IndexOf("RIFF")).Take(shortClip.Length).SequenceEqual(shortClip), "unchanged binary bytes");
            Check(wire.EndsWith("\r\n--B--\r\n"), "multipart terminator");
            Check(Encoding.UTF8.GetString(Multipart(shortClip, "sample", "B")).Contains("\r\n\r\nsample\r\n"), "optional personal token");
            Reject(() => Multipart(shortClip, "PRIVATE\r\n", "B"), "invalid token");

            var full = """
                {"status":"success","result":{"artist":"  Artist 🎸 ","title":" Song ","release_date":"2023-04-12",
                "apple_music":{"albumName":"Release","trackNumber":3,"genreNames":["Music","Pop"],"durationInMillis":170250,
                "artwork":{"url":"https://is1-ssl.mzstatic.com/art/{w}x{h}bb.jpg"}}}}
                """;
            var result = Parse(full);
            Check(result.Recognized && result.Source == "AudD", "recognition origin");
            Check(result.Title == "Song" && result.Artist == "Artist 🎸", "unicode metadata");
            Check(result.Year == "2023" && result.Album == "Release", "year and album");
            Check(result.TrackNo == 3 && result.Duration == 170.25 && result.Genre == "Pop", "additional fields");
            Check(result.CoverUrl == "https://is1-ssl.mzstatic.com/art/1000x1000bb.jpg", "artwork");
            Check(Parse(full.Replace("https://", "http://")).CoverUrl == "", "https only");
            Check(Parse(full.Replace("mzstatic.com", "mzstatic.com.unknown")).CoverUrl == "", "only Apple artwork hosts");
            Check(Parse("""{"status":"success","result":{"artist":"A","title":"T","album":"Songs"}}""").Album == "Songs", "without Apple data");
            Check(Parse("""{"status":"success","result":null}""") == null, "no match");
            Check(Parse("""{"status":"success","result":[]}""") == null, "empty result list");
            Check(Parse("""{"status":"success","result":{"artist":" ","title":"T"}}""") == null, "incomplete match");
            Reject(() => Parse("""{"status":"error","error":{"error_message":"PRIVATE"}}"""), "API error");
            Reject(() => Parse("""{"status":"error","error":{"error_code":900,"error_message":"PRIVATE"}}"""), "account error");
            Reject(() => Parse("""{"status":"error","error":{"error_code":500,"error_message":"PRIVATE"}}"""), "unsupported audio");
            Reject(() => Parse("<PRIVATE>"), "malformed response");
            Console.WriteLine("Windows recognition checks passed: " + passed);
        }
    }
}
