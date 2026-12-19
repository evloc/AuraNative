using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace Aura
{
    // Single-song transfer, compatible with iphone/src/lib/lyricSync.ts. An explicit
    // action only. Never put lyrics in periodic sync snapshots or on disk in favsync.json.
    [DataContract]
    sealed class LyricTransfer
    {
        public const int Limit = 16000;
        [DataMember(Name = "h", IsRequired = true)] public string H;
        [DataMember(Name = "d", IsRequired = true)] public double Duration;
        [DataMember(Name = "text", IsRequired = true)] public string Text;
        [DataMember(Name = "ms", IsRequired = true)] public int Offset;

        public bool Valid => H != null && Regex.IsMatch(H, @"\A[0-9a-f]{16}\z") &&
            Duration >= 0 && !double.IsInfinity(Duration) && Offset >= -15000 && Offset <= 15000 &&
            Text != null && Text.Length <= Limit && !string.IsNullOrWhiteSpace(Text) && !Text.Contains("\0");

        public static LyricTransfer Create(string key, double duration, Lyrics lyrics) => new LyricTransfer
        {
            H = key, Duration = duration > 0 && !double.IsInfinity(duration) ? duration : 0,
            Text = lyrics.Unshifted, Offset = lyrics.OffsetMs
        };

        // Match the same title and main artist used throughout AURA sync. Refuse to
        // guess between multiple plausible recordings, even if only one has lyrics.
        public Track Target(IEnumerable<Track> tracks, Func<Track, string> keyOf)
        {
            if (!Valid) return null;
            var matches = tracks.Where(t => (Duration == 0 || t.Duration <= 0 || Math.Abs(t.Duration - Duration) <= 3)
                && keyOf(t) == H).Take(2).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        public bool SameText(Lyrics current) => current != null && current.Unshifted == Lyrics.NormLines(Text).Trim();

        // Called only after approval. If the source is already here, preserve it,
        // including any desktop word timings, and adjust only its display offset.
        public void Apply(LyricsStore store, Track target)
        {
            if (!Valid) throw new InvalidOperationException("Invalid lyrics.");
            if (SameText(store.Get(target))) store.SetOffset(target, Offset);
            else store.Save(target, Text, "AURA sync", true, offsetMs: Offset);
        }
    }
}
