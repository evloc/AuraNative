// AURA's library on the phone: songs, playlists, what you played and your settings.
// Saved on the phone and read back when AURA opens. Screens follow it with the use… hooks.
import AsyncStorage from "@react-native-async-storage/async-storage";
import { useSyncExternalStore } from "react";

import { Alert } from "react-native";

import { snapshots } from "./snapshots";
import { deleteFile, rebase } from "./files";
import type { MySmart } from "./smart";
import { DefaultSettings, HistoryEntry, Playlist, Settings, Song } from "./types";

const KEYS = {
  songs: "AURA2_SONGS",
  playlists: "AURA2_PLAYLISTS",
  history: "AURA2_HISTORY",
  settings: "AURA2_SETTINGS",
  smart: "AURA2_SMART",
};
// the first iPhone AURA's saved library, brought over once
const OLD = { songs: "AURA_MUSIC_LIBRARY", playlists: "AURA_PLAYLISTS", history: "AURA_LISTENING_HISTORY" };

type State = {
  ready: boolean;
  songs: Song[];
  byId: Map<string, Song>;
  playlists: Playlist[];
  history: HistoryEntry[];
  settings: Settings;
  smart: MySmart[];
};

let state: State = { ready: false, songs: [], byId: new Map(), playlists: [], history: [], settings: { ...DefaultSettings }, smart: [] };
const listeners = new Set<() => void>();

function set(next: Partial<State>, save: (keyof typeof KEYS)[] = []) {
  if (next.songs) next.byId = new Map(next.songs.map((s) => [s.id, s]));
  state = { ...state, ...next };
  listeners.forEach((l) => l());
  for (const k of save) schedule(k);
}

export function getState() { return state; }
export function subscribe(l: () => void) { listeners.add(l); return () => { listeners.delete(l); }; }

export function useStore<T>(pick: (s: State) => T): T {
  return useSyncExternalStore(subscribe, () => pick(state), () => pick(state));
}
export const useSongs = () => useStore((s) => s.songs);
export const useSong = (id: string | undefined) => useStore((s) => (id ? s.byId.get(id) : undefined));
export const usePlaylists = () => useStore((s) => s.playlists);
export const useSettings = () => useStore((s) => s.settings);
export const useHistory = () => useStore((s) => s.history);
export const useSmartLists = () => useStore((s) => s.smart);
export const useReady = () => useStore((s) => s.ready);
export const getSong = (id: string | undefined) => (id ? state.byId.get(id) : undefined);

// ---- saving: a moment after the last change, so a burst of changes is one write
const valueOf = (k: keyof typeof KEYS) => (k === "songs" ? state.songs : k === "playlists" ? state.playlists : k === "history" ? state.history : k === "smart" ? state.smart : state.settings);
const timers: Partial<Record<keyof typeof KEYS, ReturnType<typeof setTimeout>>> = {};
const copies = snapshots(AsyncStorage, (text) => Alert.alert("Library storage", text));
type Section = keyof typeof KEYS;
const dirty = new Set<Section>();

async function saveSection(k: Section) {
  dirty.delete(k);
  const ok = await copies.write(KEYS[k], valueOf(k));
  if (!ok) dirty.add(k);
}

function schedule(k: Section) {
  dirty.add(k);
  if (timers[k]) clearTimeout(timers[k]);
  timers[k] = setTimeout(() => {
    timers[k] = undefined;
    void saveSection(k);
  }, 700);
}

export async function flushSaves() {
  const pending = [...dirty].map((k) => {
    if (timers[k]) clearTimeout(timers[k]);
    timers[k] = undefined;
    return saveSection(k);
  });
  await Promise.all(pending);
  await copies.pending();
}

async function read<T>(key: string): Promise<T | null> {
  if (!key.startsWith("AURA2_")) {
    const raw = await AsyncStorage.getItem(key);
    if (raw === null) return null;
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed)) throw new Error("Unreadable legacy library");
    return parsed as T;
  }
  return copies.read<T>(key, (x) => {
    if (key === KEYS.settings) return !!x && typeof x === "object" && !Array.isArray(x);
    if (!Array.isArray(x)) return false;
    return x.every((row) => {
      if (!row || typeof row.id !== "string") return false;
      if (key === KEYS.songs) return typeof row.title === "string" && typeof row.artist === "string";
      if (key === KEYS.playlists) return Array.isArray(row.songIds);
      if (key === KEYS.smart) return Array.isArray(row.rules);
      return typeof row.at === "number";
    });
  });
}

// "3:21" → 201
function parseDuration(d: unknown): number | undefined {
  if (typeof d === "number") return d > 0 ? d : undefined;
  if (typeof d !== "string") return undefined;
  const m = /^(\d+):(\d{2})$/.exec(d.trim());
  return m ? +m[1] * 60 + +m[2] : undefined;
}

export async function load() {
  let songs = await read<Song[]>(KEYS.songs);
  let playlists = await read<Playlist[]>(KEYS.playlists);
  let history = await read<HistoryEntry[]>(KEYS.history);
  const settings = { ...DefaultSettings, ...((await read<Settings>(KEYS.settings)) ?? {}) };
  const smart = (await read<MySmart[]>(KEYS.smart)) ?? [];
  const migrate: (keyof typeof KEYS)[] = [];
  if (!songs) {
    // the first iPhone AURA's library
    const old = await read<any[]>(OLD.songs);
    if (old?.length) {
      songs = old.filter((o) => o && o.id && o.uri).map((o) => ({
        id: String(o.id),
        title: String(o.title ?? "Unknown song"),
        artist: String(o.artist ?? "Unknown Artist"),
        uri: o.uri,
        coverUri: o.coverUri,
        favorite: !!o.favorite,
        lyrics: o.lyrics || undefined,
        plays: Number(o.playCount) || 0,
        duration: parseDuration(o.duration),
        addedAt: Number(String(o.id).split("-")[0]) || Date.now(),
      }));
      migrate.push("songs");
      const op = await read<any[]>(OLD.playlists);
      if (op?.length) {
        playlists = op.map((p) => ({ id: String(p.id), name: String(p.name ?? "Playlist"), songIds: Array.isArray(p.songIds) ? p.songIds.map(String) : [], createdAt: Date.now() }));
        migrate.push("playlists");
      }
      const oh = await read<string[]>(OLD.history);
      if (oh?.length) {
        const now = Date.now();
        history = oh.slice(0, 300).map((id, i) => ({ id: String(id), at: now - i * 60000 }));
        migrate.push("history");
      }
    }
  }
  // songs whose address was lost: look again with the first iPhone AURA's saved address
  let oldUris: Map<string, string> | null = null;
  if ((songs ?? []).some((s) => !s.uri)) {
    const old = await read<any[]>(OLD.songs);
    oldUris = new Map((old ?? []).filter((o) => o?.id && o.uri).map((o) => [String(o.id), String(o.uri)]));
  }
  let fixed = false;
  songs = (songs ?? []).map((s) => {
    const uri = rebase(s.uri ?? oldUris?.get(s.id)), coverUri = rebase(s.coverUri);
    if (uri === s.uri && coverUri === s.coverUri) return s;
    fixed = true;
    return { ...s, uri, coverUri };
  });
  if (fixed && !migrate.includes("songs")) migrate.push("songs");
  set({ ready: true, songs, playlists: playlists ?? [], history: history ?? [], settings, smart: Array.isArray(smart) ? smart.filter((x) => x && typeof x.id === "string" && Array.isArray(x.rules)) : [] }, migrate);
}

// ---- songs
export function addSongs(add: Song[]) {
  if (add.length) set({ songs: [...state.songs, ...add] }, ["songs"]);
}

export function updateSong(id: string, fields: Partial<Song>) {
  if (!state.byId.has(id)) return;
  set({ songs: state.songs.map((s) => (s.id === id ? { ...s, ...fields } : s)) }, ["songs"]);
}

export function updateSongs(changes: Map<string, Partial<Song>>) {
  if (!changes.size) return;
  set({ songs: state.songs.map((s) => (changes.has(s.id) ? { ...s, ...changes.get(s.id) } : s)) }, ["songs"]);
}

export function removeSongs(ids: string[]) {
  const gone = new Set(ids);
  const removed = state.songs.filter((s) => gone.has(s.id));
  const retained = state.songs.filter((s) => !gone.has(s.id));
  const inUse = new Set(retained.flatMap((s) => [s.uri, s.coverUri]));
  set({
    songs: retained,
    playlists: state.playlists.map((p) => ({ ...p, songIds: p.songIds.filter((id) => !gone.has(id)) })),
    history: state.history.filter((h) => !gone.has(h.id)),
  }, ["songs", "playlists", "history"]);
  // Notify playback first so native audio lets go of the file. Keep shared files.
  for (const s of removed) {
    if (s.uri && !inUse.has(s.uri)) deleteFile(s.uri);
    if (s.coverUri && !inUse.has(s.coverUri)) deleteFile(s.coverUri);
  }
}

export function toggleFavorite(id: string) {
  const s = state.byId.get(id);
  if (s) updateSong(id, { favorite: !s.favorite });
}

export function notePlayed(id: string) {
  const s = state.byId.get(id);
  if (!s) return;
  const at = Date.now();
  set({
    songs: state.songs.map((x) => (x.id === id ? { ...x, plays: (x.plays || 0) + 1, lastPlayed: at } : x)),
    history: [{ id, at }, ...state.history].slice(0, 5000),
  }, ["songs", "history"]);
}

// ---- playlists
export function newPlaylist(name: string, songIds: string[] = []): string {
  const id = "pl-" + Date.now().toString(36) + Math.random().toString(36).slice(2, 6);
  set({ playlists: [...state.playlists, { id, name: name.trim() || "New playlist", songIds, createdAt: Date.now() }] }, ["playlists"]);
  return id;
}
export function renamePlaylist(id: string, name: string) {
  set({ playlists: state.playlists.map((p) => (p.id === id ? { ...p, name: name.trim() || p.name } : p)) }, ["playlists"]);
}
export function deletePlaylist(id: string) {
  set({ playlists: state.playlists.filter((p) => p.id !== id) }, ["playlists"]);
}
export function addToPlaylist(id: string, songIds: string[]) {
  set({ playlists: state.playlists.map((p) => (p.id === id ? { ...p, songIds: [...p.songIds, ...songIds.filter((s) => !p.songIds.includes(s))] } : p)) }, ["playlists"]);
}
export function setPlaylistSongs(id: string, songIds: string[]) {
  set({ playlists: state.playlists.map((p) => (p.id === id ? { ...p, songIds } : p)) }, ["playlists"]);
}

// replace them all at once (favorites sync: playlists from your other devices)
export function setPlaylists(playlists: Playlist[]) {
  set({ playlists }, ["playlists"]);
}

// ---- smart playlists you made
export function newSmart(l: Omit<MySmart, "id">): string {
  const id = "sm-" + Date.now().toString(36) + Math.random().toString(36).slice(2, 8);
  set({ smart: [...state.smart, { ...l, id }] }, ["smart"]);
  return id;
}
export function updateSmart(id: string, l: Partial<MySmart>) {
  set({ smart: state.smart.map((x) => (x.id === id ? { ...x, ...l, id } : x)) }, ["smart"]);
}
export function deleteSmart(id: string) {
  set({ smart: state.smart.filter((x) => x.id !== id) }, ["smart"]);
}
export function setSmartLists(smart: MySmart[]) {
  set({ smart }, ["smart"]);
}

// ---- settings
export function setSettings(fields: Partial<Settings>) {
  set({ settings: { ...state.settings, ...fields } }, ["settings"]);
}

// for the screenshots of the look on a computer (never used on the phone)
export function seed(songs: Song[], playlists: Playlist[], history: HistoryEntry[], settings: Partial<Settings>) {
  set({ ready: true, songs, playlists, history, settings: { ...DefaultSettings, ...settings } });
}
