// One song, sent on demand. Keep field names and limits aligned with src/LyricTransfer.cs.
import { keyOf } from "./syncData";
import type { Song } from "./types";

export type LyricTransfer = { h: string; d: number; text: string; ms: number };
const clean = (text?: string) => (text ?? "").replace(/\r\n?|[\u2028\u2029\u0085]/g, "\n").trim();

export function validLyrics(item: LyricTransfer): boolean {
  return !!item && typeof item.h === "string" && /^[0-9a-f]{16}$/.test(item.h) &&
    typeof item.text === "string" && item.text.length <= 16000 && !!item.text.trim() && !item.text.includes("\0") &&
    Number.isFinite(item.d) && item.d >= 0 && Number.isInteger(item.ms) && Math.abs(item.ms) <= 15000;
}

export function lyricTransfer(song: Song): LyricTransfer {
  return {
    h: keyOf(song), d: song.duration && Number.isFinite(song.duration) && song.duration > 0 ? song.duration : 0,
    text: clean(song.lyrics), ms: Math.round((song.lyricOffset ?? 0) * 1000),
  };
}

export function lyricTarget(songs: Song[], item: LyricTransfer): Song | undefined {
  if (!validLyrics(item)) return;
  let hit: Song | undefined;
  for (const song of songs) {
    if (item.d && song.duration && song.duration > 0 && Math.abs(song.duration - item.d) > 3) continue;
    if (keyOf(song) !== item.h) continue;
    if (hit) return; // never guess between two possible recordings
    hit = song;
  }
  return hit;
}

export function lyricChanges(song: Song, item: LyricTransfer): Partial<Song> | null {
  if (!lyricTarget([song], item)) return null;
  const lyricOffset = item.ms / 1000;
  if (clean(song.lyrics) === clean(item.text)) {
    return (song.lyricOffset ?? 0) === lyricOffset ? null : { lyricOffset };
  }
  return { lyrics: clean(item.text), lyricsFrom: "AURA sync", lyricsChecked: undefined, lyricOffset };
}
