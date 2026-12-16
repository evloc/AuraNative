// Adding songs from the Files app (or iCloud Drive): each one is copied into AURA's own folder
// on the phone, then its title, artist, album, number, year and cover are read from the file.
// A .lrc file picked along with a song with the same name becomes its timed lyrics.
import { getAudioMetadata } from "@missingcore/audio-metadata";
import * as DocumentPicker from "expo-document-picker";
import { Directory, File, Paths } from "expo-file-system";

import { accentOf } from "./colors";
import { ensure, extOf, fileExists, musicFolder, saveCover, web } from "./files";
import { say, setJob } from "./jobs";
import { addSongs, getState, updateSong, updateSongs } from "./store";
import { Song } from "./types";

export const AUDIO = ["mp3", "m4a", "aac", "wav", "flac", "ogg", "opus", "aiff", "aif", "alac", "caf"];
const TAGGABLE = (ext: string) => !["wav", "m4p", "caf", "aiff", "aif"].includes(ext);

// "01 - Song.mp3" → "Song"; "21 Guns" and "3.14" keep their numbers
export function cleanTitle(name: string): string {
  const stem = name.replace(/\.[^/.]+$/, "").trim();
  const t = stem
    .replace(/^\(?\d{1,3}\)?\s*[-–.)_]+\s*(?!\d)/, "")
    .replace(/^0\d{1,2}\s+/, "")
    .replace(/\s+/g, " ")
    .trim();
  return t || stem;
}

// "Juice WRLD - Robbery (v2)" → artist and title, when the tags have nothing
function splitName(title: string): { artist?: string; title: string } {
  const m = /^(.{2,40}?)\s+[-–]\s+(.+)$/.exec(title);
  return m ? { artist: m[1].trim(), title: m[2].trim() } : { title };
}

const stemKey = (name: string) => name.replace(/\.[^/.]+$/, "").toLowerCase().replace(/[^a-z0-9]/g, "");
// the name a song file had before AURA put its id in front ("lx2k9-ab12cd-Song.mp3", or the first iPhone AURA's "1730000000000-0-ab12cd-Song.mp3")
const originalName = (uri: string | undefined) => decodeURIComponent((uri ?? "").split("/").pop() ?? "").replace(/^\d{10,}-\d+-[a-z0-9]{6}-|^[a-z0-9]+-[a-z0-9]{6}-/, "");

export async function pickAndImport() {
  if (web) { say("Adding songs works on the iPhone"); return; }
  const res = await DocumentPicker.getDocumentAsync({ type: "*/*", multiple: true, copyToCacheDirectory: true });
  if (res.canceled || !res.assets?.length) return;
  await importFiles(res.assets.map((a) => ({ uri: a.uri, name: a.name })));
}

export async function importFiles(items: { uri: string; name: string }[]) {
  const audio = items.filter((i) => AUDIO.includes(extOf(i.name)));
  const lrcs = items.filter((i) => extOf(i.name) === "lrc");
  if (!audio.length && !lrcs.length) { say("Those aren't songs (MP3, M4A, FLAC, WAV…)"); return; }
  ensure(musicFolder);
  const added: Song[] = [];
  // a song already in AURA: skipped if its file is here; if its file went missing, the new copy
  // reconnects it (plays, favorites, playlists and lyrics stay)
  const byName = new Map<string, Song>(), byTitle = new Map<string, Song>();
  for (const s of getState().songs) {
    byName.set(stemKey(originalName(s.uri)), s);
    if (!fileExists(s.uri)) byTitle.set(stemKey(s.title), s);
  }
  const relinked = new Map<string, Partial<Song>>();
  let skipped = 0;
  const failed: string[] = [];
  setJob({ label: "Adding songs", done: 0, total: audio.length });
  let i = 0;
  for (const item of audio) {
    i++;
    const safe = item.name.replace(/[^a-zA-Z0-9._-]/g, "_");
    const guess = splitName(cleanTitle(item.name));
    const match = byName.get(stemKey(safe)) ?? byTitle.get(stemKey(guess.title));
    if (match && !relinked.has(match.id) && fileExists(match.uri)) { skipped++; continue; }
    const id = Date.now().toString(36) + "-" + Math.random().toString(36).slice(2, 8);
    const src = new File(item.uri);
    const dest = new File(musicFolder, `${id}-${safe}`);
    try {
      // copying finishes later than it starts: wait for it, and make sure the song really arrived,
      // before the picker's copy is thrown away (deleting it too early left songs with no file)
      await src.copy(dest);
      if (!dest.exists) throw new Error("the copy didn't arrive");
      // the picker hands over a copy in the cache; once it's in AURA's folder, free that space
      try { if (item.uri.startsWith(Paths.cache.uri)) src.delete(); } catch {}
      if (match && !relinked.has(match.id)) { relinked.set(match.id, { uri: dest.uri }); byTitle.delete(stemKey(match.title)); }
      else added.push({ id, title: guess.title, artist: guess.artist ?? "Unknown Artist", uri: dest.uri, addedAt: Date.now(), plays: 0 });
    } catch (e) {
      failed.push(item.name);
      console.warn("AURA couldn't copy", item.name, e);
    }
    if (i % 5 === 0) setJob({ label: "Adding songs", done: i, total: audio.length });
  }
  addSongs(added);
  updateSongs(relinked);
  setJob(null);
  // .lrc files go with the song of the same name
  let lyrics = 0;
  for (const l of lrcs) {
    const k = stemKey(l.name);
    const song = [...added, ...getState().songs].find((s) => stemKey(originalName(s.uri)) === k || stemKey(s.title) === k);
    if (!song) continue;
    try { updateSong(song.id, { lyrics: await new File(l.uri).text(), lyricsFrom: "a .lrc file" }); lyrics++; } catch {}
  }
  const parts = [];
  if (relinked.size) parts.push(`Reconnected ${relinked.size} song${relinked.size === 1 ? "" : "s"}`);
  if (added.length) parts.push(`Added ${added.length} song${added.length === 1 ? "" : "s"}`);
  if (skipped) parts.push(`${skipped} already here`);
  if (lyrics) parts.push(`lyrics for ${lyrics}`);
  if (failed.length) parts.push(`couldn't copy ${failed.length === 1 ? `"${failed[0]}"` : `${failed.length} songs`} — try adding ${failed.length === 1 ? "it" : "them"} again`);
  say(parts.join(" · ") || "Nothing new to add");
  if (added.length) void readTags(added.map((s) => s.id), false);
}

// title, artist, album, number, year and the cover from inside the files
export async function readTags(ids: string[], redo: boolean) {
  const songs = ids.map((id) => getState().byId.get(id)).filter((s): s is Song => !!s?.uri);
  if (!songs.length) return;
  setJob({ label: "Reading song info", done: 0, total: songs.length });
  const changes = new Map<string, Partial<Song>>();
  let done = 0, next = 0;
  const flush = () => { if (changes.size) { updateSongs(new Map(changes)); changes.clear(); } };
  const worker = async () => {
    while (next < songs.length) {
      const s = songs[next++];
      const ext = extOf(s.uri!);
      const fields: Partial<Song> = { tagsRead: true };
      if (TAGGABLE(ext)) {
        try {
          const r = await getAudioMetadata(s.uri!, ["name", "artist", "album", "albumArtist", "artwork", "track", "year"] as const);
          const m = r?.metadata ?? {};
          if (m.name?.trim()) fields.title = m.name.trim();
          if (m.artist?.trim()) fields.artist = m.artist.trim();
          if (m.album?.trim()) fields.album = m.album.trim();
          if (m.albumArtist?.trim()) fields.albumArtist = m.albumArtist.trim();
          if (m.track) fields.track = m.track;
          if (m.year) fields.year = m.year;
          // a cover picked by hand stays
          if (m.artwork && (redo || !s.coverUri) && !s.coverUri?.includes("/picked-")) {
            const uri = saveCover(`tag-${s.id}`, m.artwork);
            if (uri) { fields.coverUri = uri; fields.accent = undefined; }
          }
        } catch (e) {
          console.warn("AURA couldn't read the tags of", s.title, e);
        }
      }
      changes.set(s.id, fields);
      done++;
      if (done % 10 === 0) { flush(); setJob({ label: "Reading song info", done, total: songs.length }); }
    }
  };
  await Promise.all([worker(), worker()]);
  flush();
  setJob(null);
  void fillAccents();
}

// the color of every cover that doesn't have one yet, a few at a time
let filling = false;
export async function fillAccents() {
  if (filling || web || !getState().settings.coverColors) return;
  filling = true;
  try {
    for (;;) {
      const s = getState().songs.find((x) => x.coverUri && x.accent === undefined);
      if (!s) break;
      const accent = await accentOf(s.coverUri);
      // every song with the same picture gets it at once
      const same = new Map<string, Partial<Song>>();
      for (const o of getState().songs) if (o.coverUri === s.coverUri) same.set(o.id, { accent });
      updateSongs(same);
      await new Promise((r) => setTimeout(r, 30));
    }
  } finally { filling = false; }
}

// songs whose file went missing: look through everything AURA can see on the phone for a file
// with the same name, and reconnect the song to it
export function findLostFiles(): { found: number; missing: number } {
  const lost = getState().songs.filter((s) => !fileExists(s.uri));
  if (!lost.length || web) return { found: 0, missing: 0 };
  const files = new Map<string, string>();
  const walk = (d: Directory, depth: number) => {
    if (depth > 6) return;
    let items: (Directory | File)[] = [];
    try { items = d.list(); } catch { return; }
    for (const it of items) {
      if (it instanceof Directory) walk(it, depth + 1);
      else if (AUDIO.includes(extOf(it.name))) {
        files.set(stemKey(originalName(it.uri)), it.uri);
        const t = splitName(cleanTitle(originalName(it.uri))).title;
        if (!files.has(stemKey(t))) files.set(stemKey(t), it.uri);
      }
    }
  };
  walk(Paths.document, 0);
  walk(Paths.cache, 0);
  const fix = new Map<string, Partial<Song>>();
  for (const s of lost) {
    const uri = files.get(stemKey(originalName(s.uri))) ?? files.get(stemKey(s.title));
    if (uri) fix.set(s.id, { uri });
  }
  updateSongs(fix);
  return { found: fix.size, missing: lost.length - fix.size };
}
