import { findFor, type Found } from "./lyricSources";
import { getSong, updateSong } from "./store";

export { bareTitle, lineAt, parse } from "./lrc";
export type { Line, Lyrics } from "./lrc";
export { defaultQuery, findFor, providers, searchLyrics, targetFor, timeFits } from "./lyricSources";
export type { Found, Provider } from "./lyricSources";

export function saveFound(id: string, f: Found, plainOnly = false) {
  updateSong(id, { lyrics: (!plainOnly && f.synced) || f.plain, lyricsFrom: f.source, lyricsChecked: undefined, lyricOffset: 0 });
}

// Only coalesce active requests. A user-initiated rescan can retry old misses.
const inflight = new Map<string, Promise<void>>();
export function autoFind(id: string, force = false): Promise<void> {
  const pending = inflight.get(id);
  if (pending) return pending;
  const song = getSong(id);
  if (!song || song.lyrics || (!force && song.lyricsChecked && Date.now() - song.lyricsChecked < 7 * 86400000)) return Promise.resolve();
  const job = findFor(song).then((hit) => {
    const now = getSong(id);
    if (!now || now.lyrics || now.title !== song.title || now.artist !== song.artist || now.album !== song.album ||
        now.lyricsChecked !== song.lyricsChecked || now.uri !== song.uri) return;
    if (hit) saveFound(id, hit);
    else updateSong(id, { lyricsChecked: Date.now() });
  }).catch(() => { /* A failed service should not mark the song as missing for a week. */ })
    .finally(() => inflight.delete(id));
  inflight.set(id, job);
  return job;
}
