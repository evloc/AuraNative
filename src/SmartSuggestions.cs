using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;

namespace Aura
{
    // Suggestions are kept separate from Track until the user has reviewed each change.
    sealed class SmartSuggestion
    {
        public string Source = "", Title = "", Artist = "", Album = "", Year = "", Genre = "", CoverUrl = "";
        public int TrackNo;
        public double Duration;
        public bool Recognized;
        public string CoverPath, CoverFallback, Version;
        public double Error;
        public static readonly string[] Labels = { "Title", "Artist", "Album", "Year", "Genre", "Track" };
        public static string[] Current(Track t) => new[] { t.Title, t.Artist, t.Album, t.Year, t.Genre, t.TrackNo > 0 ? t.TrackNo.ToString() : "" };
        public string[] Values => new[] { Title ?? "", Artist ?? "", Album ?? "", Year ?? "", Genre ?? "", TrackNo > 0 ? TrackNo.ToString() : "" };

        public static string Missing(Track t)
        {
            var current = Current(t);
            var missing = Labels.Where((name, i) => string.IsNullOrWhiteSpace(current[i])).ToList();
            if (!t.HasArt) missing.Add("Cover");
            return string.Join(", ", missing);
        }

        static string Key(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]", "");
        public bool Alternate(Track t) =>
            (Duration > 0 && t.Duration > 0 && Math.Abs(t.Duration - Duration) > 4) ||
            Duplicates.Markers(t) != (Version ?? Duplicates.Markers(new Track { Title = Title ?? "", Path = "" }));

        public bool Preselect(Track t)
        {
            if (Alternate(t)) return false;
            if (Recognized || Source == "File name") return true;
            var file = Editing.FromName(t.Path);
            var title = Key(string.IsNullOrWhiteSpace(t.Title) ? file.title : t.Title);
            var artist = Key(string.IsNullOrWhiteSpace(t.Artist) ? file.artist : t.Artist);
            return title.Length > 0 && artist.Length > 0 && title == Key(Title) && artist == Key(Artist) &&
                   (string.IsNullOrWhiteSpace(t.Album) || Key(t.Album) == Key(Album));
        }

        public bool[] Defaults(Track t)
        {
            var old = Current(t);
            bool suggest = Preselect(t);
            return Values.Select((v, i) => suggest && !string.IsNullOrWhiteSpace(v) && string.IsNullOrWhiteSpace(old[i])).ToArray();
        }

        public static TagEdit Edit(Track t, string[] values, bool[] selected, byte[] picture)
        {
            var old = Current(t);
            string Get(int i)
            {
                var value = values[i]?.Trim();
                return selected[i] && !string.IsNullOrEmpty(value) && value != old[i] ? value : null;
            }
            return new TagEdit { Title = Get(0), Artist = Get(1), Album = Get(2), Year = Get(3),
                Genre = Get(4), Track = Get(5), Picture = picture };
        }

        public static List<SmartSuggestion> Rank(Track t, IEnumerable<SmartSuggestion> input)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return input.OrderBy(x => x.Alternate(t)).ThenByDescending(x => x.Preselect(t))
                .ThenBy(x => x.Error).ThenBy(x => x.Duration > 0 && t.Duration > 0 ? Math.Abs(x.Duration - t.Duration) : 0)
                .ThenByDescending(x => x.CoverPath != null || !string.IsNullOrEmpty(x.CoverUrl))
                .ThenByDescending(x => x.Values.Count(v => v.Length > 0))
                .Where(x => seen.Add(string.Join("\t", Key(x.Title), Key(x.Artist), Key(x.Album), x.Version ?? "", Math.Round(x.Duration).ToString())))
                .Take(24).ToList();
        }

        public static SmartSuggestion FromFile(Track song, IEnumerable<Track> songs)
        {
            var f = Editing.FromName(song.Path);
            var result = new SmartSuggestion { Source = "File name", Title = f.title, Artist = f.artist, TrackNo = f.track };
            if (!string.IsNullOrWhiteSpace(song.Album) && (!string.IsNullOrWhiteSpace(song.Artist) || !string.IsNullOrWhiteSpace(song.AlbumArtist)))
            {
                var key = song.AlbumKey;
                var other = songs.FirstOrDefault(x => x.Id != song.Id && x.HasArt && x.AlbumKey == key);
                if (other != null) result.CoverPath = other.Path;
            }
            return result;
        }

        static bool Usable(SongSound sound) => sound?.Print != null && sound.Print.Length >= 200 && sound.Print.Distinct().Take(32).Count() == 32;

        public static List<SmartSuggestion> Recognize(Track t, IEnumerable<Track> index, SoundStore store, Func<bool> cancelled)
        {
            var target = store.Get(t) ?? SongSound.Analyze(t.Path, t.Id, cancelled);
            if (cancelled()) return new List<SmartSuggestion>();
            if (!Usable(target)) throw new InvalidDataException("This recording is too short or too quiet to identify.");
            var result = new List<SmartSuggestion>();
            double duration = target.Length > 0 ? target.Length : t.Duration;
            foreach (var other in index)
            {
                if (cancelled()) break;
                if (other.Id == t.Id || string.Equals(other.Path, t.Path, StringComparison.OrdinalIgnoreCase) ||
                    !store.Has(other.Id) || (duration > 0 && other.Duration > 0 && Math.Abs(other.Duration - duration) > 6)) continue;
                var sound = store.Get(other);
                if (!Usable(sound)) continue;
                var error = SongSound.Match(target, sound, 6).ber;
                if (error >= 0.15) continue;
                var file = Editing.FromName(other.Path);
                result.Add(new SmartSuggestion {
                    Source = "Local audio", Recognized = true, Error = error, Version = Duplicates.Markers(other),
                    Artist = other.Artist.Length > 0 ? other.Artist : file.artist,
                    Title = other.Title.Length > 0 ? other.Title : file.title,
                    Album = other.Album, Year = other.Year, Genre = other.Genre, TrackNo = other.TrackNo,
                    Duration = other.Duration > 0 ? other.Duration : sound.Length, CoverPath = other.HasArt ? other.Path : null
                });
            }
            return Rank(t, result);
        }
    }

    static class SmartCatalog
    {
        [DataContract] sealed class Response { [DataMember(Name = "recordings")] public Recording[] Songs; }
        [DataContract] sealed class Recording
        {
            [DataMember(Name = "title")] public string Title;
            [DataMember(Name = "artist-credit")] public Credit[] Artists;
            [DataMember(Name = "length")] public double? Milliseconds;
            [DataMember(Name = "first-release-date")] public string First;
            [DataMember(Name = "releases")] public Release[] Releases;
            [DataMember(Name = "disambiguation")] public string Details;
        }
        [DataContract] sealed class Credit
        {
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "joinphrase")] public string Join;
        }
        [DataContract] sealed class Release
        {
            [DataMember(Name = "title")] public string Title;
            [DataMember(Name = "date")] public string Date;
            [DataMember(Name = "id")] public string Id;
            [DataMember(Name = "release-group")] public Group Group;
            [DataMember(Name = "media")] public Medium[] Media;
        }
        [DataContract] sealed class Group { [DataMember(Name = "id")] public string Id; }
        [DataContract] sealed class Medium { [DataMember(Name = "track")] public Position[] Tracks; }
        [DataContract] sealed class Position { [DataMember(Name = "number")] public string Number; }

        static string Cover(string type, string id) => Guid.TryParseExact(id, "D", out var uuid)
            ? CoverSearch.CoverArtUrl + "/" + type + "/" + uuid + "/front-1200" : null;

        public static List<SmartSuggestion> Parse(Track t, string json)
        {
            var results = new List<SmartSuggestion>();
            foreach (var song in Net.Json<Response>(json)?.Songs ?? Array.Empty<Recording>())
            {
                if (string.IsNullOrWhiteSpace(song?.Title)) continue;
                var artists = song.Artists ?? Array.Empty<Credit>();
                string artist = string.Concat(artists.Select((a, i) => a.Name + (a.Join ?? (i < artists.Length - 1 ? ", " : ""))));
                foreach (var r in (song.Releases ?? Array.Empty<Release>()).DefaultIfEmpty())
                {
                    var year = Regex.Match(song.First ?? r?.Date ?? "", @"^\d{4}").Value;
                    var track = r?.Media?.FirstOrDefault()?.Tracks?.FirstOrDefault()?.Number;
                    int.TryParse(track, out var number);
                    string group = Cover("release-group", r?.Group?.Id), release = Cover("release", r?.Id);
                    results.Add(new SmartSuggestion {
                        Source = "MusicBrainz", Title = song.Title, Artist = artist, Year = year, Album = r?.Title ?? "",
                        TrackNo = number, Duration = (song.Milliseconds ?? 0) / 1000.0,
                        CoverUrl = group ?? release, CoverFallback = group != null ? release : null,
                        Version = Duplicates.Markers(new Track { Title = song.Title + " " + song.Details, Path = "" })
                    });
                }
            }
            return SmartSuggestion.Rank(t, results);
        }

        static readonly object Gate = new object();
        static DateTime nextRequest;
        public static List<SmartSuggestion> Search(Track t, string artist, string title, Func<bool> cancelled)
        {
            string Quote(string s) => "\"" + s.Replace("\\", " ").Replace("\"", " ").Trim() + "\"";
            var q = "recording:" + Quote(title);
            if (!string.IsNullOrWhiteSpace(artist)) q += " AND artist:" + Quote(artist);
            var url = CoverSearch.MusicBrainzUrl + "/ws/2/recording?fmt=json&limit=12&query=" + Uri.EscapeDataString(q);
            lock (Gate)
            {
                var delay = nextRequest - DateTime.UtcNow;
                if (delay.TotalMilliseconds > 0) Thread.Sleep((int)Math.Min(1100, delay.TotalMilliseconds) + 1);
                if (cancelled()) return new List<SmartSuggestion>();
                nextRequest = DateTime.UtcNow.AddMilliseconds(1050);
            }
            try
            {
                var hits = Parse(t, Net.Get(url, 12000));
                if (hits.Count > 0 || cancelled()) return hits;
            }
            catch (System.Net.WebException) { }
            catch (SerializationException) { }
            return cancelled() ? new List<SmartSuggestion>() : AppleCatalog.Search(t, artist, title);
        }
    }
}
