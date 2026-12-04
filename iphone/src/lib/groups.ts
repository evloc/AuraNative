// Artists, albums and eras, worked out from the songs (and remembered until the songs change).
import { Song } from "./types";

export type Group = {
  key: string;
  name: string;
  sub: string;          // the artist of an album, or how many songs
  songs: Song[];
  cover?: string;
  accent?: string;
  plays: number;
  year?: number;
  lastAdded: number;
};

// "Juice WRLD feat. Halsey" → "Juice WRLD"
export function mainArtist(artist: string): string {
  const a = (artist || "").split(/\s+(?:feat\.?|ft\.?|featuring|with)\s+|\s*,\s*/i)[0].trim();
  return a || "Unknown Artist";
}

export const norm = (s: string) => (s || "").toLowerCase().normalize("NFD").replace(/[̀-ͯ]/g, "").replace(/\s+/g, " ").trim();

export function albumKey(s: Song): string {
  return norm(s.albumArtist || mainArtist(s.artist)) + "|" + norm(s.album || "");
}

function build(songs: Song[], keyOf: (s: Song) => string | null, nameOf: (s: Song) => string, subOf: (g: Song[]) => string): Group[] {
  const map = new Map<string, Song[]>();
  for (const s of songs) {
    const k = keyOf(s);
    if (k == null) continue;
    let list = map.get(k);
    if (!list) map.set(k, (list = []));
    list.push(s);
  }
  const out: Group[] = [];
  for (const [key, list] of map) {
    // the most played song with a cover gives the group its picture
    const withCover = list.filter((s) => s.coverUri).sort((a, b) => (b.plays || 0) - (a.plays || 0));
    const years = list.map((s) => s.year).filter((y): y is number => !!y);
    out.push({
      key,
      name: nameOf(list[0]),
      sub: subOf(list),
      songs: list,
      cover: withCover[0]?.coverUri,
      accent: withCover[0]?.accent || undefined,
      plays: list.reduce((n, s) => n + (s.plays || 0), 0),
      year: years.length ? Math.min(...years) : undefined,
      lastAdded: Math.max(...list.map((s) => s.addedAt || 0)),
    });
  }
  return out;
}

const count = (n: number) => `${n} song${n === 1 ? "" : "s"}`;

let memo: { songs: Song[] | null; artists: Group[]; albums: Group[]; eras: Group[] } = { songs: null, artists: [], albums: [], eras: [] };

function refresh(songs: Song[]) {
  if (memo.songs === songs) return memo;
  const byTrack = (a: Song, b: Song) => (a.track || 999) - (b.track || 999) || a.title.localeCompare(b.title);
  const artists = build(songs, (s) => norm(mainArtist(s.artist)), (s) => mainArtist(s.artist), (g) => count(g.length))
    .sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: "base" }));
  const albums = build(songs, (s) => (s.album?.trim() ? albumKey(s) : null), (s) => s.album!.trim(), (g) => g[0].albumArtist || mainArtist(g[0].artist))
    .map((g) => ({ ...g, songs: g.songs.slice().sort(byTrack) }))
    .sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: "base" }));
  const eras = build(songs, (s) => (s.era?.trim() ? norm(s.era) : null), (s) => s.era!.trim(), (g) => count(g.length))
    .sort((a, b) => (a.year || 9999) - (b.year || 9999) || a.lastAdded - b.lastAdded);
  memo = { songs, artists, albums, eras };
  return memo;
}

export const artistsOf = (songs: Song[]) => refresh(songs).artists;
export const albumsOf = (songs: Song[]) => refresh(songs).albums;
export const erasOf = (songs: Song[]) => refresh(songs).eras;

export function artistGroup(songs: Song[], key: string) { return artistsOf(songs).find((g) => g.key === key); }
export function albumGroup(songs: Song[], key: string) { return albumsOf(songs).find((g) => g.key === key); }
export function eraGroup(songs: Song[], key: string) { return erasOf(songs).find((g) => g.key === key); }

export function fmtTime(sec: number | undefined): string {
  if (!sec || !isFinite(sec) || sec < 0) return "0:00";
  const s = Math.floor(sec);
  const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), r = s % 60;
  return h > 0 ? `${h}:${String(m).padStart(2, "0")}:${String(r).padStart(2, "0")}` : `${m}:${String(r).padStart(2, "0")}`;
}

export function fmtLong(sec: number): string {
  const h = Math.floor(sec / 3600), m = Math.round((sec % 3600) / 60);
  return h > 0 ? `${h} hr ${m} min` : `${m} min`;
}

// songs whose words match a search, best first
export function search(songs: Song[], q: string): Song[] {
  const words = norm(q).split(" ").filter(Boolean);
  if (!words.length) return [];
  const scored: { s: Song; n: number }[] = [];
  for (const s of songs) {
    const t = norm(s.title), a = norm(s.artist), al = norm(s.album || ""), e = norm(s.era || "");
    const all = `${t} ${a} ${al} ${e}`;
    if (!words.every((w) => all.includes(w))) continue;
    let n = 0;
    if (t.startsWith(words[0])) n += 4;
    if (words.every((w) => t.includes(w))) n += 3;
    if (a.startsWith(words[0])) n += 2;
    n += Math.min(3, (s.plays || 0) / 20);
    scored.push({ s, n });
  }
  return scored.sort((x, y) => y.n - x.n).map((x) => x.s);
}
