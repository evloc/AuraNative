// The scan and review run locally. Only an explicit search sends the edited query.
import { urls } from "./coverSites";
import { albumKey, mainArtist, norm } from "./groups";
import type { Song } from "./types";

export type SmartMatch = Pick<Song, "title" | "artist" | "album" | "year" | "track" | "duration"> & { artwork?: string };
export const tags = ["title", "artist", "album", "year", "track"] as const;
export type Tag = typeof tags[number];
export type Draft = Record<Tag, string>;
export type Selection = Record<Tag, boolean>;

function absent(k: Tag, value?: string) {
  if (!value?.trim()) return true;
  if (k === "title") return /^unknown (song|title|track)$/i.test(value.trim());
  if (k === "artist") return /^unknown artist$/i.test(value.trim());
  return k === "album" && /^unknown album$/i.test(value.trim());
}

export function missing(song: Song) {
  return tags.filter(k => k === "year" || k === "track" ? !song[k] : absent(k, song[k]));
}

export function scanLibrary(songs: Song[]) {
  return songs.map(song => ({ song, gaps: missing(song), cover: !song.coverUri }));
}

export function albumCover(song: Song, songs: Song[]) {
  if (absent("artist", song.albumArtist || song.artist) || absent("album", song.album)) return;
  const key = albumKey(song);
  return songs.find(s => s.id !== song.id && s.coverUri && s.coverUri !== song.coverUri && albumKey(s) === key)?.coverUri;
}

export function queryFor(match: SmartMatch, cover = false) {
  const field = cover && !absent("album", match.album) ? "album" : "title";
  return [absent("artist", match.artist) ? "" : match.artist, absent(field, match[field]) ? "" : match[field]].join(" ").trim();
}

export function draftFor(match: SmartMatch): Draft {
  return { title: match.title, artist: match.artist, album: match.album ?? "",
    year: match.year ? String(match.year) : "", track: match.track ? String(match.track) : "" };
}

export function reviewWarning(song: Song, match?: SmartMatch): string {
  if (!match) return "";
  if (song.duration && match.duration && Math.abs(song.duration - match.duration) > 4)
    return "The lengths differ by " + Math.round(Math.abs(song.duration - match.duration)) + " seconds. Check the recording before selecting changes.";
  if ((!absent("title", song.title) && norm(song.title) !== norm(match.title)) ||
      (!absent("artist", song.artist) && norm(mainArtist(song.artist)) !== norm(mainArtist(match.artist))) ||
      (!absent("album", song.album) && match.album && norm(song.album ?? "") !== norm(match.album)))
    return "Some details differ. Check the version and select the fields you want to change.";
  return "";
}

export function defaults(song: Song, draft: Draft, match?: SmartMatch): Selection {
  if (reviewWarning(song, match)) return { title: false, artist: false, album: false, year: false, track: false };
  const gaps = missing(song);
  const choose = (k: Tag) => gaps.includes(k) && !absent(k, draft[k]);
  return { title: choose("title"), artist: choose("artist"), album: choose("album"), year: choose("year"), track: choose("track") };
}

// Produce a minimal patch. Never clear a tag because a result was incomplete.
export function changes(song: Song, draft: Draft, selected: Selection): Partial<Song> {
  const patch: Partial<Song> = {};
  for (const k of tags) {
    const value = draft[k].trim();
    if (!selected[k] || value === String(song[k] ?? "") || !value) continue;
    if (k === "year" || k === "track") {
      if (!(k === "year" ? /^[1-9]\d{3}$/ : /^\d{1,4}$/).test(value) || Number(value) < 1)
        throw new Error(k === "year" ? "Enter a four-digit year." : "Enter a track number from 1 to 9999.");
      if (Number(value) !== song[k]) patch[k] = Number(value);
    } else patch[k] = value;
  }
  if ((patch.title || patch.artist) && !song.lyrics && song.lyricsChecked) patch.lyricsChecked = undefined;
  return patch;
}

// Do not overwrite an edit made while this review was open or artwork was downloading.
export function safeToApply(before: Song, current: Song | undefined, patch: Partial<Song>) {
  return !!current && before.id === current.id && before.uri === current.uri &&
    before.title === current.title && before.artist === current.artist &&
    [...tags, "coverUri" as const].every(k => !(k in patch) || before[k] === current[k]);
}

function text(v: unknown) { return typeof v === "string" ? v.trim() : ""; }

export function versions(data: unknown, song: Song): SmartMatch[] {
  if (!data || typeof data !== "object" || !("results" in data) || !Array.isArray(data.results))
    throw new Error("The catalog returned an unexpected response. Try again.");
  const seen = new Set<string>();
  const found: SmartMatch[] = [];
  for (const row of data.results.slice(0, 25)) {
    const title = text(row?.trackName), artist = text(row?.artistName);
    if (!title || !artist || (row.kind && row.kind !== "song")) continue;
    const album = text(row.collectionName) || undefined;
    const year = Number(text(row.releaseDate).match(/^[1-9]\d{3}(?=-|$)/)?.[0]) || undefined;
    const track = Number.isInteger(row.trackNumber) && row.trackNumber > 0 && row.trackNumber <= 9999 ? row.trackNumber : undefined;
    const duration = Number.isFinite(row.trackTimeMillis) && row.trackTimeMillis > 0 ? Math.round(row.trackTimeMillis / 1000) : undefined;
    const key = JSON.stringify([norm(title), norm(artist), norm(album ?? ""), year, track, duration]);
    if (seen.has(key)) continue;
    seen.add(key);
    found.push({ title, artist, album, year, track, duration });
  }
  const score = (m: SmartMatch) =>
    (norm(m.title) === norm(song.title) ? 6 : 0) + (norm(m.artist) === norm(song.artist) ? 4 : 0)
    + (m.album && norm(m.album) === norm(song.album ?? "") ? 2 : 0)
    + (song.duration && m.duration && Math.abs(m.duration - song.duration) <= 3 ? 3 : 0);
  return found.sort((a, b) => score(b) - score(a));
}

export async function searchCatalog(query: string, song: Song, controller: AbortController) {
  const term = query.trim();
  if (!term) return [];
  const timer = setTimeout(() => controller.abort(), 10000);
  try {
    const response = await fetch(`${urls.itunes}/search?media=music&entity=song&limit=25&term=${encodeURIComponent(term)}`, { signal: controller.signal });
    if (!response.ok) throw new Error("Catalog unavailable");
    return versions(await response.json(), song);
  } finally { clearTimeout(timer); }
}
