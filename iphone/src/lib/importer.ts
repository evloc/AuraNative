// Adding songs from the Files app (or iCloud Drive): each one is copied into AURA's own folder
// on the phone, then its title, artist, album, number, year and cover are read from the file.
// A .lrc file picked along with a song with the same name becomes its timed lyrics.
import { getAudioMetadata } from "@missingcore/audio-metadata";
import * as DocumentPicker from "expo-document-picker";
import { Directory, File, Paths } from "expo-file-system";

import { accentOf } from "./colors";
import { ensure, extOf, fileExists, musicFolder, saveCover, web } from "./files";
import { FileIndex, fileKey, indexUnique, stemKey } from "./importCore";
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

function leaf(uri: string | undefined) {
  const last = (uri ?? "").split("/").pop() ?? "";
  try { return decodeURIComponent(last); } catch { return last; }
}
const originalName = (uri?: string) => leaf(uri).replace(/^\d{10,}-\d+-[a-z0-9]{6}-|^[a-z0-9]+-[a-z0-9]{6}-/, "");

async function digest(uri: string) {
  try { return await new File(uri).digest("SHA-256"); }
  catch { return undefined; }
}

export async function pickAndImport() {
  if (web) { say("Adding songs works on the iPhone"); return; }
  const res = await DocumentPicker.getDocumentAsync({ type: "*/*", multiple: true, copyToCacheDirectory: true });
  if (res.canceled || !res.assets?.length) return;
  await importFiles(res.assets.map((a) => ({ uri: a.uri, name: a.name })));
}

// A PC transfer and a file picker import can arrive at the same time.
let importing = Promise.resolve();
export function importFiles(items: { uri: string; name: string }[]) {
  const task = importing.then(() => importBatch(items));
  importing = task.then(() => {}, () => { setJob(null); });
  return task;
}

async function importBatch(items: { uri: string; name: string }[]) {
  const accepted = new Set<string>();
  const audio = items.filter((i) => AUDIO.includes(extOf(i.name)));
  const lrcs = items.filter((i) => extOf(i.name) === "lrc");
  if (!audio.length && !lrcs.length) { say("Those aren't songs (MP3, M4A, FLAC, WAV…)"); return accepted; }
  ensure(musicFolder);
  const added: Song[] = [];
  const index = new FileIndex();
  const missing = new Map<string, Song | null>();
  const incoming = new Map<string, string | null>();
  for (const item of audio) indexUnique(incoming, fileKey(item.name), item.uri);
  for (const s of getState().songs) {
    if (!s.uri || !fileExists(s.uri)) {
      if (s.fileDigest) indexUnique(missing, "hash:" + s.fileDigest, s);
      else indexUnique(missing, fileKey(originalName(s.uri)), s);
      continue;
    }
    try { index.add(new File(s.uri).size, { id: s.id, uri: s.uri, digest: s.fileDigest }); } catch {}
  }
  const relinked = new Map<string, Partial<Song>>();
  let skipped = 0;
  const failed: string[] = [];
  setJob({ label: "Adding songs", done: 0, total: audio.length });
  let i = 0;
  for (const item of audio) {
    i++;
    const safe = Array.from(item.name.normalize("NFC"), (c) =>
      c.charCodeAt(0) < 32 || '/\\:*?"<>|'.includes(c) ? "_" : c).join("");
    const guess = splitName(cleanTitle(item.name));
    const id = Date.now().toString(36) + "-" + Math.random().toString(36).slice(2, 8);
    try {
      const src = new File(item.uri);
      const size = src.size;
      const fileDigest = await digest(item.uri);
      if (await index.match(size, fileDigest, digest)) {
        accepted.add(item.uri);
        try { if (item.uri.startsWith(Paths.cache.uri)) src.delete(); } catch {}
        skipped++;
        continue;
      }
      const name = fileKey(item.name);
      const match = (fileDigest ? missing.get("hash:" + fileDigest) : null)
        ?? (incoming.get(name) ? missing.get(name) : null);
      const dest = new File(musicFolder, id + "-" + safe);
      // copying finishes later than it starts: wait for it, and make sure the song really arrived,
      // before the picker's copy is thrown away (deleting it too early left songs with no file)
      await src.copy(dest);
      if (!dest.exists || !dest.size || (size > 0 && dest.size !== size)) {
        try { if (dest.exists) dest.delete(); } catch {}
        throw new Error("Incomplete audio file");
      }
      const reconnect = match && !relinked.has(match.id) ? match : null;
      if (reconnect) relinked.set(reconnect.id, { uri: dest.uri, fileDigest });
      else added.push({ id, title: guess.title, artist: guess.artist ?? "Unknown Artist", uri: dest.uri, fileDigest, addedAt: Date.now(), plays: 0 });
      accepted.add(item.uri);
      index.add(dest.size, { id: reconnect?.id ?? id, uri: dest.uri, digest: fileDigest });
      try { if (item.uri.startsWith(Paths.cache.uri)) src.delete(); } catch {}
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
    const matches = getState().songs.filter((s) => stemKey(originalName(s.uri)) === k || fileKey(s.title) === k);
    const song = matches.length === 1 ? matches[0] : undefined;
    if (!song) continue;
    try { updateSong(song.id, { lyrics: await new File(l.uri).text(), lyricsFrom: "a .lrc file", lyricOffset: 0 }); lyrics++; } catch {}
  }
  const parts = [];
  if (relinked.size) parts.push(`Reconnected ${relinked.size} song${relinked.size === 1 ? "" : "s"}`);
  if (added.length) parts.push(`Added ${added.length} song${added.length === 1 ? "" : "s"}`);
  if (skipped) parts.push(`${skipped} already here`);
  if (lyrics) parts.push(`lyrics for ${lyrics}`);
  if (failed.length) parts.push(`couldn't copy ${failed.length === 1 ? `"${failed[0]}"` : `${failed.length} songs`} — try adding ${failed.length === 1 ? "it" : "them"} again`);
  say(parts.join(" · ") || "Nothing new to add");
  if (added.length) void readTags(added.map((s) => s.id), false);
  return accepted;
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
// with its unique stored name, and reconnect the song to it
export function findLostFiles(): { found: number; missing: number } {
  const lost = getState().songs.filter((s) => !fileExists(s.uri));
  if (!lost.length || web) return { found: 0, missing: 0 };
  // Match the complete stored name (including AURA's unique prefix). Never
  // attach another track's file, or a temporary copy from a listening room.
  const files = new Map<string, string | null>();
  const claimed = new Set(getState().songs.map((s) => s.uri).filter(Boolean));
  const walk = (d: Directory, depth: number) => {
    if (depth > 6) return;
    let items: (Directory | File)[] = [];
    try { items = d.list(); } catch { return; }
    for (const it of items) {
      if (it instanceof Directory) walk(it, depth + 1);
      else if (AUDIO.includes(extOf(it.name)) && !claimed.has(it.uri))
        indexUnique(files, fileKey(leaf(it.uri)), it.uri);
    }
  };
  walk(Paths.document, 0);
  const fix = new Map<string, Partial<Song>>();
  for (const s of lost) {
    const uri = files.get(fileKey(leaf(s.uri)));
    if (uri && !claimed.has(uri)) { fix.set(s.id, { uri }); claimed.add(uri); }
  }
  updateSongs(fix);
  return { found: fix.size, missing: lost.length - fix.size };
}
