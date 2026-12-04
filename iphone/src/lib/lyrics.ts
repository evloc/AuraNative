// Lyrics: timed ones (.lrc, "[01:02.50] a line") scroll with the song; plain ones just show.
// AURA looks for them on LRCLIB, a free lyrics library with timed lyrics for most songs.
import { bareTitle } from "./lrc";
import { getSong, updateSong } from "./store";
import { Song } from "./types";

export { bareTitle, lineAt, parse } from "./lrc";
export type { Line, Lyrics } from "./lrc";

// ---- LRCLIB
export const LRCLIB = "https://lrclib.net";
const UA = { "User-Agent": "AURA for iPhone (https://github.com/evloc/AuraNative)" };

export type Found = { id: number; title: string; artist: string; album: string; duration: number; synced?: string; plain?: string; instrumental?: boolean };

function toFound(x: any): Found {
  return { id: x.id, title: x.trackName ?? x.name ?? "", artist: x.artistName ?? "", album: x.albumName ?? "", duration: x.duration ?? 0, synced: x.syncedLyrics || undefined, plain: x.plainLyrics || undefined, instrumental: !!x.instrumental };
}


export async function searchLyrics(q: string, signal?: AbortSignal): Promise<Found[]> {
  const r = await fetch(`${LRCLIB}/api/search?q=${encodeURIComponent(q)}`, { headers: UA, signal });
  if (!r.ok) throw new Error(`LRCLIB said ${r.status}`);
  const list = (await r.json()) as any[];
  return list.map(toFound).filter((f) => f.synced || f.plain);
}

// the best match for a song: the exact one first, then a search where the length is close
export async function findFor(song: Song): Promise<Found | null> {
  const title = bareTitle(song.title), artist = song.artist === "Unknown Artist" ? "" : song.artist.split(/\s+(?:feat\.?|ft\.?|featuring)\s+|,/i)[0];
  if (artist) {
    const u = `${LRCLIB}/api/get?artist_name=${encodeURIComponent(artist)}&track_name=${encodeURIComponent(title)}` +
      (song.album ? `&album_name=${encodeURIComponent(song.album)}` : "") + (song.duration ? `&duration=${Math.round(song.duration)}` : "");
    try {
      const r = await fetch(u, { headers: UA });
      if (r.ok) { const f = toFound(await r.json()); if (f.synced || f.plain) return f; }
    } catch {}
  }
  const list = await searchLyrics(`${artist} ${title}`.trim());
  const near = (f: Found) => !song.duration || !f.duration || Math.abs(f.duration - song.duration) < 8;
  return list.find((f) => f.synced && near(f)) ?? list.find((f) => near(f)) ?? null;
}

export function saveFound(id: string, f: Found) {
  updateSong(id, { lyrics: f.synced || f.plain, lyricsFrom: "LRCLIB", lyricsChecked: undefined });
}

// looked up once when a song plays without lyrics (and again a week later if none were found)
const asked = new Set<string>();
export async function autoFind(id: string) {
  const song = getSong(id);
  if (!song || song.lyrics || asked.has(id)) return;
  if (song.lyricsChecked && Date.now() - song.lyricsChecked < 7 * 86400000) return;
  asked.add(id);
  try {
    const f = await findFor(song);
    if (f && (f.synced || f.plain)) saveFound(id, f);
    else updateSong(id, { lyricsChecked: Date.now() });
  } catch {
    asked.delete(id);       // no internet: try again another time
  }
}
