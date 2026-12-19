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

// ---- smart playlists you make: the same rules as AURA on the PC (src/Smart.cs), so a smart playlist
// made on either one picks the same songs. Synced between your devices.
export type Rule = { f: string; o: string; v: string };
export type MySmart = { id: string; name: string; any: boolean; rules: Rule[]; sort: string; limit: number };
export type Kind = "text" | "number" | "days" | "yesno";

export const FIELDS: { key: string; name: string; kind: Kind }[] = [
  { key: "artist", name: "Artist", kind: "text" }, { key: "title", name: "Title", kind: "text" }, { key: "album", name: "Album", kind: "text" },
  { key: "era", name: "Era", kind: "text" }, { key: "genre", name: "Genre", kind: "text" },
  { key: "year", name: "Year", kind: "number" }, { key: "plays", name: "Plays", kind: "number" }, { key: "rating", name: "Stars", kind: "number" },
  { key: "length", name: "Length (minutes)", kind: "number" },
  { key: "added", name: "Added", kind: "days" }, { key: "played", name: "Last played", kind: "days" },
  { key: "fav", name: "Favorite", kind: "yesno" }, { key: "lyrics", name: "Has lyrics", kind: "yesno" }, { key: "art", name: "Has a cover", kind: "yesno" },
];
export function opsFor(k: Kind): { key: string; name: string }[] {
  switch (k) {
    case "text": return [{ key: "contains", name: "contains" }, { key: "not", name: "doesn't contain" }, { key: "is", name: "is" }, { key: "isnot", name: "is not" }, { key: "starts", name: "starts with" }, { key: "empty", name: "is empty" }];
    case "number": return [{ key: "gt", name: "is more than" }, { key: "lt", name: "is less than" }, { key: "eq", name: "is" }];
    case "days": return [{ key: "within", name: "in the last (days)" }, { key: "older", name: "not in the last (days)" }, { key: "never", name: "never" }];
    default: return [{ key: "yes", name: "yes" }, { key: "no", name: "no" }];
  }
}
export const SORTS = [
  { key: "added", name: "Recently added" }, { key: "plays", name: "Most played" }, { key: "played", name: "Recently played" },
  { key: "title", name: "Title" }, { key: "artist", name: "Artist" }, { key: "year", name: "Year (newest first)" }, { key: "rating", name: "Stars" },
];
export const LIMITS = [0, 25, 50, 100, 250, 500];
export const kindOf = (field: string): Kind => FIELDS.find((f) => f.key === field)?.kind ?? "text";
export const needsValue = (r: Rule) => !(r.o === "empty" || r.o === "never" || kindOf(r.f) === "yesno");

const num = (s: string) => { const t = (s ?? "").trim().replace(",", "."); return /^[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?$/.test(t) ? parseFloat(t) : NaN; };
const yearOf = (s: Song) => { const m = /\b(1[89]\d\d|20\d\d)\b/.exec(String(s.year ?? "")); return m ? +m[1] : NaN; };
const low = (x: string) => x.toLocaleLowerCase();

export function matches(r: Rule, s: Song, nowMs: number): boolean {
  switch (kindOf(r.f)) {
    case "text": {
      const raw = r.f === "artist" ? `${s.artist ?? ""}\n${s.albumArtist ?? ""}` : r.f === "title" ? s.title : r.f === "album" ? s.album : r.f === "era" ? s.era : "";
      const have = (raw ?? "").trim(), want = (r.v ?? "").trim();
      const parts = have.split("\n").map((p) => p.trim()).filter((p) => p.length);
      switch (r.o) {
        case "empty": return parts.length === 0;
        case "not": return want.length === 0 || !low(have).includes(low(want));
        case "is": return parts.some((p) => low(p) === low(want));
        case "isnot": return !parts.some((p) => low(p) === low(want));
        case "starts": return parts.some((p) => low(p).startsWith(low(want)));
        default: return low(have).includes(low(want));
      }
    }
    case "number": {
      const v = r.f === "year" ? yearOf(s) : r.f === "plays" ? s.plays || 0 : r.f === "rating" ? s.rating || 0 : (s.duration || 0) / 60;
      const want = num(r.v);
      if (Number.isNaN(v) || Number.isNaN(want)) return false;
      if (r.o === "gt") return v > want;
      if (r.o === "lt") return v < want;
      return r.f === "length" ? Math.abs(v - want) < 0.5 : Math.abs(v - want) < 1e-9;
    }
    case "days": {
      const when = (r.f === "added" ? s.addedAt : s.lastPlayed) || 0;
      if (r.o === "never") return when <= 0;
      const days = num(r.v);
      if (Number.isNaN(days)) return false;
      const recent = when > 0 && nowMs - when <= days * 86400000;
      return r.o === "older" ? !recent : recent;
    }
    default: {
      const v = r.f === "fav" ? !!s.favorite : r.f === "lyrics" ? !!s.lyrics : !!s.coverUri;
      return r.o === "no" ? !v : v;
    }
  }
}

export function runSmart(l: MySmart, songs: Song[], nowMs = Date.now()): Song[] {
  const rules = l.rules.filter((r) => !needsValue(r) || (r.v ?? "").trim().length > 0);
  let hits = songs.filter((s) => rules.length === 0 || (l.any ? rules.some((r) => matches(r, s, nowMs)) : rules.every((r) => matches(r, s, nowMs))));
  const c = (a: string, b: string) => a.localeCompare(b, undefined, { sensitivity: "base" });
  switch (l.sort) {
    case "plays": hits = hits.sort((a, b) => (b.plays || 0) - (a.plays || 0) || (b.lastPlayed || 0) - (a.lastPlayed || 0)); break;
    case "played": hits = hits.sort((a, b) => (b.lastPlayed || 0) - (a.lastPlayed || 0) || (b.plays || 0) - (a.plays || 0)); break;
    case "title": hits = hits.sort((a, b) => c(a.title, b.title)); break;
    case "artist": hits = hits.sort((a, b) => c(a.artist, b.artist) || c(a.album ?? "", b.album ?? "") || (a.track ?? 0) - (b.track ?? 0)); break;
    case "year": hits = hits.sort((a, b) => (yearOf(b) || 0) - (yearOf(a) || 0) || c(a.album ?? "", b.album ?? "")); break;
    case "rating": hits = hits.sort((a, b) => (b.rating || 0) - (a.rating || 0) || (b.plays || 0) - (a.plays || 0)); break;
    default: hits = hits.sort((a, b) => b.addedAt - a.addedAt || c(a.title, b.title));
  }
  return l.limit > 0 ? hits.slice(0, l.limit) : hits;
}

export function describeRule(r: Rule): string {
  const f = FIELDS.find((x) => x.key === r.f) ?? FIELDS[0];
  const op = opsFor(f.kind).find((x) => x.key === r.o)?.name ?? r.o;
  if (f.kind === "yesno") return `${f.name}: ${op}`;
  if (f.kind === "days") return r.o === "never" ? `${f.name}: never` : `${f.name}${r.o === "older" ? " not in the last " : " in the last "}${(r.v ?? "").trim()} days`;
  return `${f.name} ${op}${needsValue(r) ? " " + (r.v ?? "").trim() : ""}`;
}
export function describeSmart(l: MySmart): string {
  const rules = l.rules.filter((r) => !needsValue(r) || (r.v ?? "").trim().length > 0).map(describeRule);
  return rules.length ? rules.join(l.any ? " or " : " and ") : "every song";
}
