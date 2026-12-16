// Smart playlists: lists that fill themselves from your library and what you play (the same ones
// as AURA on the PC, minus "Top rated" — the phone has no star ratings).
import { HistoryEntry, Song } from "./types";

export type SmartKey = "most" | "recent" | "added" | "never" | "forgotten";
export const SMART: { key: SmartKey; name: string; about: string; icon: "flame-outline" | "time-outline" | "sparkles-outline" | "help-circle-outline" | "heart-dislike-outline" }[] = [
  { key: "most", name: "Most played", about: "Your 100 most played songs", icon: "flame-outline" },
  { key: "recent", name: "Recently played", about: "The last 100 songs you played", icon: "time-outline" },
  { key: "added", name: "Recently added", about: "The 100 newest songs", icon: "sparkles-outline" },
  { key: "never", name: "Never played", about: "Songs you haven't played yet", icon: "help-circle-outline" },
  { key: "forgotten", name: "Forgotten favorites", about: "Favorites you haven't played in a month", icon: "heart-dislike-outline" },
];

const DAY = 86400000;

export function smartSongs(key: string, songs: Song[], history: HistoryEntry[], now = Date.now()): Song[] {
  switch (key) {
    case "most": return songs.filter((s) => (s.plays || 0) > 0).sort((a, b) => b.plays - a.plays || (b.lastPlayed || 0) - (a.lastPlayed || 0)).slice(0, 100);
    case "recent": {
      const byId = new Map(songs.map((s) => [s.id, s]));
      const seen = new Set<string>(), out: Song[] = [];
      for (const h of history) {
        if (seen.has(h.id)) continue;
        seen.add(h.id);
        const s = byId.get(h.id);
        if (s) out.push(s);
        if (out.length >= 100) break;
      }
      return out;
    }
    case "added": return songs.slice().sort((a, b) => b.addedAt - a.addedAt).slice(0, 100);
    case "never": return songs.filter((s) => !s.plays && !s.lastPlayed).sort((a, b) => b.addedAt - a.addedAt);
    case "forgotten": return songs.filter((s) => s.favorite && (!s.lastPlayed || now - s.lastPlayed > 30 * DAY)).sort((a, b) => (a.lastPlayed || 0) - (b.lastPlayed || 0));
    default: return [];
  }
}
