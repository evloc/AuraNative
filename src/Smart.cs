using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;

namespace Aura
{
    // Smart playlists you make yourself: rules like "Artist contains Juice WRLD" and "Plays is more
    // than 5". The list fills itself from your library every time it's opened. Saved in settings.json.
    [DataContract]
    sealed class SmartList
    {
        [DataMember] public long Id;
        [DataMember] public string Name = "";
        [DataMember] public bool Any;                     // false: every rule must match; true: any one is enough
        [DataMember] public List<SmartRule> Rules = new List<SmartRule>();
        [DataMember] public string Sort = "added";        // see Smart.Sorts
        [DataMember] public int Limit;                    // 0 = no limit
        [DataMember] public string SyncId = "";           // the same smart playlist on your other devices

        [OnDeserializing] void Defaults(StreamingContext c) { Name = ""; Rules = new List<SmartRule>(); Sort = "added"; SyncId = ""; }
    }

    [DataContract]
    sealed class SmartRule
    {
        [DataMember] public string Field = "artist";
        [DataMember] public string Op = "contains";
        [DataMember] public string Value = "";

        [OnDeserializing] void Defaults(StreamingContext c) { Field = "artist"; Op = "contains"; Value = ""; }
    }

    static class Smart
    {
        public enum Kind { Text, Number, Days, YesNo }

        // what a rule can look at
        public static readonly (string key, string name, Kind kind)[] Fields =
        {
            ("artist", "Artist", Kind.Text), ("title", "Title", Kind.Text), ("album", "Album", Kind.Text), ("era", "Era", Kind.Text), ("genre", "Genre", Kind.Text),
            ("year", "Year", Kind.Number), ("plays", "Plays", Kind.Number), ("rating", "Stars", Kind.Number), ("length", "Length (minutes)", Kind.Number),
            ("added", "Added", Kind.Days), ("played", "Last played", Kind.Days),
            ("fav", "Favorite", Kind.YesNo), ("lyrics", "Has lyrics", Kind.YesNo), ("art", "Has a cover", Kind.YesNo),
        };

        // how it compares, for each kind of field
        public static (string key, string name)[] OpsFor(Kind k)
        {
            switch (k)
            {
                case Kind.Text: return new[] { ("contains", "contains"), ("not", "doesn't contain"), ("is", "is"), ("isnot", "is not"), ("starts", "starts with"), ("empty", "is empty") };
                case Kind.Number: return new[] { ("gt", "is more than"), ("lt", "is less than"), ("eq", "is") };
                case Kind.Days: return new[] { ("within", "in the last (days)"), ("older", "not in the last (days)"), ("never", "never") };
                default: return new[] { ("yes", "yes"), ("no", "no") };
            }
        }

        public static readonly (string key, string name)[] Sorts =
        {
            ("added", "Recently added"), ("plays", "Most played"), ("played", "Recently played"), ("title", "Title"), ("artist", "Artist"), ("year", "Year (newest first)"), ("rating", "Stars"),
        };

        public static Kind KindOf(string field) => Fields.FirstOrDefault(f => f.key == field).kind;
        public static bool NeedsValue(SmartRule r) => !(r.Op == "empty" || r.Op == "never" || KindOf(r.Field) == Kind.YesNo);

        static double Num(string s) => double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN;

        // "2019" from "2019", "2019-05-12" or "May 2019"
        static double YearOf(Track t)
        {
            var m = System.Text.RegularExpressions.Regex.Match(t.Year ?? "", @"\b(1[89]\d\d|20\d\d)\b");
            return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : double.NaN;
        }

        public static bool Matches(SmartRule r, Track t, double now)
        {
            if (r == null || t == null) return false;
            switch (KindOf(r.Field))
            {
                case Kind.Text:
                    {
                        string have = r.Field == "artist" ? t.Artist + "\n" + t.AlbumArtist : r.Field == "title" ? t.Name : r.Field == "album" ? t.Album : r.Field == "era" ? t.Era : t.Genre;
                        have = (have ?? "").Trim();
                        string want = (r.Value ?? "").Trim();
                        var cmp = StringComparison.CurrentCultureIgnoreCase;
                        var parts = have.Split('\n').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
                        switch (r.Op)
                        {
                            case "empty": return parts.Count == 0;
                            case "not": return want.Length == 0 || have.IndexOf(want, cmp) < 0;
                            case "is": return parts.Any(p => string.Equals(p, want, cmp));
                            case "isnot": return !parts.Any(p => string.Equals(p, want, cmp));
                            case "starts": return parts.Any(p => p.StartsWith(want, cmp));
                            default: return have.IndexOf(want, cmp) >= 0;
                        }
                    }
                case Kind.Number:
                    {
                        double v = r.Field == "year" ? YearOf(t) : r.Field == "plays" ? t.Plays : r.Field == "rating" ? t.Rating : t.Duration / 60.0;
                        double want = Num(r.Value);
                        if (double.IsNaN(v) || double.IsNaN(want)) return false;
                        switch (r.Op)
                        {
                            case "gt": return v > want;
                            case "lt": return v < want;
                            default: return r.Field == "length" ? Math.Abs(v - want) < 0.5 : Math.Abs(v - want) < 1e-9;
                        }
                    }
                case Kind.Days:
                    {
                        double when = r.Field == "added" ? t.Added : t.LastPlayed;
                        if (r.Op == "never") return when <= 0;
                        double days = Num(r.Value);
                        if (double.IsNaN(days)) return false;
                        bool recent = when > 0 && now - when <= days * 86400;
                        return r.Op == "older" ? !recent : recent;
                    }
                default:
                    {
                        bool v = r.Field == "fav" ? t.Fav : r.Field == "lyrics" ? t.HasLyrics : t.HasArt;
                        return r.Op == "no" ? !v : v;
                    }
            }
        }

        public static List<Track> Run(SmartList l, IEnumerable<Track> tracks, double now)
        {
            if (l == null) return new List<Track>();
            var rules = l.Rules.Where(r => !NeedsValue(r) || (r.Value ?? "").Trim().Length > 0).ToList();
            var hits = tracks.Where(t => rules.Count == 0 || (l.Any ? rules.Any(r => Matches(r, t, now)) : rules.All(r => Matches(r, t, now))));
            var c = StringComparer.CurrentCultureIgnoreCase;
            switch (l.Sort)
            {
                case "plays": hits = hits.OrderByDescending(t => t.Plays).ThenByDescending(t => t.LastPlayed); break;
                case "played": hits = hits.OrderByDescending(t => t.LastPlayed).ThenByDescending(t => t.Plays); break;
                case "title": hits = hits.OrderBy(t => t.Name, c); break;
                case "artist": hits = hits.OrderBy(t => t.ArtistName, c).ThenBy(t => t.Album, c).ThenBy(t => t.TrackNo); break;
                case "year": hits = hits.OrderByDescending(t => double.IsNaN(YearOf(t)) ? 0 : YearOf(t)).ThenBy(t => t.Album, c).ThenBy(t => t.TrackNo); break;
                case "rating": hits = hits.OrderByDescending(t => t.Rating).ThenByDescending(t => t.Plays); break;
                default: hits = hits.OrderByDescending(t => t.Added).ThenBy(t => t.Name, c); break;
            }
            return (l.Limit > 0 ? hits.Take(l.Limit) : hits).ToList();
        }

        // "Artist contains Juice WRLD" — for the page's subtitle
        public static string Describe(SmartRule r)
        {
            var f = Fields.FirstOrDefault(x => x.key == r.Field);
            var op = OpsFor(f.kind).FirstOrDefault(x => x.key == r.Op).name ?? r.Op;
            if (f.kind == Kind.YesNo) return f.name + ": " + op;
            if (f.kind == Kind.Days)
                return r.Op == "never" ? f.name + ": never" : f.name + (r.Op == "older" ? " not in the last " : " in the last ") + (r.Value ?? "").Trim() + " days";
            return f.name + " " + op + (NeedsValue(r) ? " " + (r.Value ?? "").Trim() : "");
        }

        public static string Describe(SmartList l)
        {
            var rules = l.Rules.Where(r => !NeedsValue(r) || (r.Value ?? "").Trim().Length > 0).Select(Describe).ToList();
            if (rules.Count == 0) return "every song";
            return string.Join(l.Any ? " or " : " and ", rules);
        }
    }
}
