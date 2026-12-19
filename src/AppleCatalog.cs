using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace Aura
{
    // Text-only fallback for Smart Library. Audio recognition has its own consent step.
    static class AppleCatalog
    {
        [DataContract] sealed class Reply
        {
            [DataMember(Name = "results", IsRequired = true)] public Row[] Results;
        }
        [DataContract] sealed class Row
        {
            [DataMember] public string kind, trackName, artistName, collectionName, releaseDate, primaryGenreName;
            [DataMember] public int? trackNumber, trackTimeMillis;
        }

        public static List<SmartSuggestion> Search(Track t, string artist, string title)
        {
            var term = (artist + " " + title).Trim();
            if (term.Length == 0) return new List<SmartSuggestion>();
            var url = CoverSearch.ItunesUrl + "/search?media=music&entity=song&limit=25&term=" + Uri.EscapeDataString(term);
            return Parse(t, Net.Get(url, 10000));
        }

        public static List<SmartSuggestion> Parse(Track t, string json)
        {
            var matches = new List<SmartSuggestion>();
            foreach (var row in Net.Json<Reply>(json)?.Results ?? Array.Empty<Row>())
            {
                if (row == null || (!string.IsNullOrEmpty(row.kind) && row.kind != "song") ||
                    string.IsNullOrWhiteSpace(row.trackName) || string.IsNullOrWhiteSpace(row.artistName)) continue;
                var number = row.trackNumber ?? 0;
                matches.Add(new SmartSuggestion
                {
                    Source = "iTunes", Title = row.trackName.Trim(), Artist = row.artistName.Trim(),
                    Album = row.collectionName?.Trim() ?? "", Genre = row.primaryGenreName?.Trim() ?? "",
                    Year = Regex.Match(row.releaseDate ?? "", @"^[1-9]\d{3}(?=-|$)").Value,
                    TrackNo = number > 0 && number < 10000 ? number : 0,
                    Duration = Math.Max(0, row.trackTimeMillis ?? 0) / 1000.0
                });
            }
            return SmartSuggestion.Rank(t, matches);
        }
    }
}
