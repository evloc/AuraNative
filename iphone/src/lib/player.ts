// Playing music. iOS's own queue player does the playing, so the lock screen and Control Center
// (play, pause, next, previous) keep working while AURA is in the background. AURA keeps the
// real order of songs here and hands iOS the playing song plus the one after it.
import AsyncStorage from "@react-native-async-storage/async-storage";
import { AudioPlaylist, createAudioPlaylist, setAudioModeAsync } from "expo-audio";
import { useSyncExternalStore } from "react";

import { accentOf } from "./colors";
import { say } from "./jobs";
import { getSong, getState, notePlayed, updateSong } from "./store";
import { Song } from "./types";

export type NowItem = {
  key: string;              // a song id, or "room:<id>" for a song in a friend's room
  title: string;
  artist: string;
  album?: string;
  coverUri?: string;
  accent?: string;
  duration?: number;
  song?: Song;              // a song in your library
};

export type Repeat = "off" | "all" | "one";

type PState = {
  queue: string[];          // the songs in the order they'll play
  pos: number;              // where the playing song is in it
  upNext: number;           // how many songs after it you put there yourself (Play next / Add to queue)
  shuffle: boolean;
  repeat: Repeat;
  playing: boolean;
  time: number;
  duration: number;
  loaded: boolean;
  buffering: boolean;
  now: NowItem | null;
  room: boolean;            // playing a friend's room instead of your own music
  sleepAt: number;          // when the sleep timer pauses (0 = off, -1 = at the end of this song)
};

let s: PState = { queue: [], pos: -1, upNext: 0, shuffle: false, repeat: "off", playing: false, time: 0, duration: 0, loaded: false, buffering: false, now: null, room: false, sleepAt: 0 };
let baseOrder: string[] = [];          // the order before shuffling
const ls = new Set<() => void>();
function set(n: Partial<PState>) { s = { ...s, ...n }; ls.forEach((l) => l()); }
const sub = (l: () => void) => { ls.add(l); return () => { ls.delete(l); }; };
export const getPlayer = () => s;
export function usePlayer<T>(pick: (p: PState) => T): T {
  return useSyncExternalStore(sub, () => pick(s), () => pick(s));
}

// ---- the iOS side
let pl: AudioPlaylist | null = null;
let native: string[] = [];             // what iOS has, in its order (song ids, or "room:" ids)
let cur = -1;                          // where iOS is in it
let lockOn = false;

export function itemFor(id: string): NowItem | null {
  const song = getSong(id);
  if (!song) return null;
  return { key: id, title: song.title, artist: song.artist, album: song.album, coverUri: song.coverUri, accent: song.accent, duration: song.duration, song };
}

async function session() {
  try {
    await setAudioModeAsync({ playsInSilentMode: true, shouldPlayInBackground: true, interruptionMode: "doNotMix" });
  } catch (e) { console.warn("AURA couldn't set up background audio:", e); }
}

function ensure(): AudioPlaylist {
  if (pl) return pl;
  pl = createAudioPlaylist({ sources: [], updateInterval: 250, loop: "none" });
  pl.addListener("playlistStatusUpdate", (st) => {
    const n: Partial<PState> = { playing: st.playing, time: st.currentTime || 0, duration: st.duration || 0, loaded: st.isLoaded, buffering: st.isBuffering };
    if (st.playing !== s.playing || Math.abs((st.currentTime || 0) - s.time) > 0.2 || st.isLoaded !== s.loaded || st.duration !== s.duration || st.isBuffering !== s.buffering) set(n);
    heard(st.currentTime || 0, st.playing, st.duration || 0);
    if ((st as any).didJustFinish && !s.room) {
      if (s.sleepAt === -1) { set({ sleepAt: 0 }); pl?.pause(); }
      else if (cur === native.length - 1 && s.repeat !== "one") ended();
    }
  });
  pl.addListener("trackChanged", ({ currentIndex }) => moved(currentIndex));
  return pl;
}

function meta(it: NowItem) {
  return {
    title: it.title,
    artist: it.artist === "Unknown Artist" ? undefined : it.artist,
    albumTitle: it.album || "AURA",
    artworkUrl: it.coverUri && (it.coverUri.startsWith("file:") || it.coverUri.startsWith("http")) ? it.coverUri : undefined,
  };
}

function showOnLockScreen(it: NowItem) {
  const p = ensure();
  try {
    if (!lockOn) {
      p.setActiveForLockScreen(true, meta(it), { showNextTrack: true, showPreviousTrack: true, showSeekForward: false, showSeekBackward: false });
      lockOn = true;
    } else p.updateLockScreenMetadata(meta(it));
  } catch (e) { console.warn("AURA couldn't show the song on the lock screen:", e); }
}

// ---- which song comes next
function nextId(): string | null {
  if (s.repeat === "one") return null;
  if (s.pos + 1 < s.queue.length) return s.queue[s.pos + 1];
  if (s.repeat === "all" && s.queue.length) return s.queue[0];
  return null;
}

// iOS gets the song after this one, so it can go straight on (and the lock screen's next works)
function syncNext() {
  if (!pl || s.room) return;
  if (cur < 0) return;
  const want = nextId();
  const uri = want ? getSong(want)?.uri : undefined;
  if (native.length === cur + 2 && native[cur + 1] === want && uri) return;
  for (let i = native.length - 1; i > cur; i--) { try { pl.remove(i); } catch {} native.splice(i, 1); }
  if (want && uri) { pl.add({ uri }); native.push(want); }
}

function nowFor(id: string) {
  const it = itemFor(id);
  set({ now: it });
  if (it) {
    showOnLockScreen(it);
    // the cover's color, the first time this song plays
    if (it.song && it.coverUri && it.song.accent === undefined) {
      void accentOf(it.coverUri).then((accent) => { updateSong(id, { accent }); if (s.now?.key === id) set({ now: { ...s.now, accent } }); });
    }
  }
}

// iOS moved to another song (it finished, or next/previous from the lock screen)
function moved(index: number) {
  if (s.room) return;
  const id = native[index];
  if (!id || index === cur) return;
  cur = index;
  let pos = s.pos, upNext = s.upNext;
  if (s.queue[s.pos + 1] === id) { pos = s.pos + 1; upNext = Math.max(0, upNext - 1); }
  else if (s.repeat === "all" && s.pos === s.queue.length - 1 && s.queue[0] === id) pos = 0;
  else if (s.queue[s.pos - 1] === id) pos = s.pos - 1;
  else pos = Math.max(0, s.queue.indexOf(id));
  set({ pos, upNext });
  resetHeard();
  nowFor(id);
  syncNext();
  save();
}

function ended() {
  set({ playing: false });
  save();
}

// start a song (and iOS's list over)
function load(id: string, play = true, at = 0) {
  const song = getSong(id);
  if (!song?.uri) { say("That song's file isn't on this phone anymore"); return; }
  void session();
  const p = ensure();
  p.clear();
  native = [id];
  cur = 0;
  p.add({ uri: song.uri });
  p.loop = s.repeat === "one" ? "single" : "none";
  resetHeard();
  nowFor(id);
  syncNext();
  if (at > 1) void p.seekTo(at);
  if (play) p.play();
  set({ time: at, playing: play });
  save();
}

// ---- what the buttons do
export function playList(ids: string[], startId?: string, shuffle?: boolean) {
  const list = ids.filter((id) => !!getSong(id)?.uri);
  if (!list.length) return;
  if (s.room) { say("Leave the room first to play your own music"); return; }
  const sh = shuffle ?? s.shuffle;
  const first = startId && list.includes(startId) ? startId : sh ? list[Math.floor(Math.random() * list.length)] : list[0];
  baseOrder = list;
  const queue = sh ? [first, ...shuffled(list.filter((x) => x !== first))] : list;
  set({ queue, pos: queue.indexOf(first), upNext: 0, shuffle: sh });
  load(first);
}

export function toggle() {
  if (s.room) { roomHooks.toggle?.(); return; }
  const p = ensure();
  if (!s.now && s.queue.length) { load(s.queue[Math.max(0, s.pos)]); return; }
  if (!native.length && s.now) { load(s.now.key, true, s.time); return; }
  if (s.playing) p.pause(); else { void session(); p.play(); }
}

export function next() {
  if (s.room) { roomHooks.skip?.(); return; }
  if (!pl || !s.now) return;
  if (cur >= 0 && cur + 1 < native.length) { pl.next(); return; }
  const n = s.pos + 1 < s.queue.length ? s.queue[s.pos + 1] : s.queue[0];
  if (n) { set({ pos: s.queue.indexOf(n), upNext: Math.max(0, s.upNext - 1) }); load(n, s.playing || true); }
}

export function prev() {
  if (s.room || !pl || !s.now) return;
  if (s.time > 3) { void pl.seekTo(0); return; }
  const p = s.pos > 0 ? s.queue[s.pos - 1] : s.repeat === "all" ? s.queue[s.queue.length - 1] : null;
  if (!p) { void pl.seekTo(0); return; }
  if (cur > 0 && native[cur - 1] === p) { pl.previous(); return; }
  set({ pos: s.queue.indexOf(p) });
  load(p, true);
}

export function seek(t: number) {
  if (s.room || !pl) return;
  set({ time: t });
  void pl.seekTo(t);
}

export function playNext(ids: string[]) {
  if (s.room) { say("In a room, add songs from the room page"); return; }
  if (!s.now) { playList(ids); return; }
  const add = ids.filter((id) => getSong(id)?.uri && id !== s.now?.key);
  const q = s.queue.filter((id, i) => i <= s.pos || !add.includes(id));
  q.splice(s.pos + 1, 0, ...add);
  set({ queue: q, upNext: s.upNext + add.length });
  syncNext(); save();
  say(add.length === 1 ? "Playing next" : `${add.length} songs playing next`);
}

export function addToQueue(ids: string[]) {
  if (s.room) { say("In a room, add songs from the room page"); return; }
  if (!s.now) { playList(ids); return; }
  const add = ids.filter((id) => getSong(id)?.uri && id !== s.now?.key);
  const q = s.queue.filter((id, i) => i <= s.pos || !add.includes(id));
  const at = Math.min(q.length, s.pos + 1 + s.upNext);
  q.splice(at, 0, ...add);
  set({ queue: q, upNext: s.upNext + add.length });
  syncNext(); save();
  say(add.length === 1 ? "Added to the queue" : `${add.length} songs added to the queue`);
}

export function removeFromQueue(index: number) {
  if (index <= s.pos || index >= s.queue.length) return;
  const q = s.queue.slice(); q.splice(index, 1);
  set({ queue: q, upNext: index <= s.pos + s.upNext ? Math.max(0, s.upNext - 1) : s.upNext });
  syncNext(); save();
}

export function moveInQueue(from: number, to: number) {
  if (from <= s.pos || to <= s.pos || from >= s.queue.length || to >= s.queue.length) return;
  const q = s.queue.slice(); const [x] = q.splice(from, 1); q.splice(to, 0, x);
  set({ queue: q });
  syncNext(); save();
}

export function jumpTo(index: number) {
  if (index < 0 || index >= s.queue.length) return;
  set({ pos: index, upNext: index > s.pos ? Math.max(0, s.upNext - (index - s.pos)) : 0 });
  load(s.queue[index]);
}

export function setShuffle(on: boolean) {
  if (s.room) return;
  if (!s.now) { set({ shuffle: on }); return; }
  const cur = s.now.key;
  if (on) {
    const rest = s.queue.slice(s.pos + 1 + s.upNext);
    set({ shuffle: true, queue: [...s.queue.slice(0, s.pos + 1 + s.upNext), ...shuffled(rest)] });
  } else {
    const order = baseOrder.length ? baseOrder : s.queue;
    const at = order.indexOf(cur);
    set({ shuffle: false, queue: at >= 0 ? order : s.queue, pos: at >= 0 ? at : s.pos, upNext: 0 });
  }
  syncNext(); save();
}

export function cycleRepeat() {
  const repeat: Repeat = s.repeat === "off" ? "all" : s.repeat === "all" ? "one" : "off";
  set({ repeat });
  if (pl) pl.loop = repeat === "one" ? "single" : "none";
  syncNext(); save();
}

// ---- sleep timer
let sleepTimer: ReturnType<typeof setTimeout> | undefined;
export function sleepIn(minutes: number | "end" | null) {
  if (sleepTimer) clearTimeout(sleepTimer);
  if (minutes === null) { set({ sleepAt: 0 }); return; }
  if (minutes === "end") { set({ sleepAt: -1 }); say("Pausing at the end of this song"); return; }
  const at = Date.now() + minutes * 60000;
  set({ sleepAt: at });
  sleepTimer = setTimeout(() => { pl?.pause(); set({ sleepAt: 0 }); }, minutes * 60000);
  say(`Pausing in ${minutes} minutes`);
}

// ---- plays: a song counts once you've heard 30 seconds (or half of a short one)
let heardFor = 0, lastT = -1, counted = false;
function resetHeard() { heardFor = 0; lastT = -1; counted = false; }
function heard(t: number, playing: boolean, dur: number) {
  if (s.room) return;
  const id = s.now?.key;
  if (!id) return;
  if (playing && lastT >= 0 && t > lastT && t - lastT < 1.5) heardFor += t - lastT;
  lastT = t;
  if (!counted && heardFor >= Math.min(30, dur > 0 ? dur / 2 : 30)) { counted = true; notePlayed(id); }
  const song = getSong(id);
  if (song && dur > 1 && (!song.duration || Math.abs(song.duration - dur) > 1)) updateSong(id, { duration: dur });
}

function shuffled<T>(a: T[]): T[] {
  const c = a.slice();
  for (let i = c.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [c[i], c[j]] = [c[j], c[i]]; }
  return c;
}

// ---- remembering where you were, for next time AURA opens
const KEY = "AURA2_PLAYBACK";
let saveTimer: ReturnType<typeof setTimeout> | undefined;
function save() {
  if (s.room) return;
  if (saveTimer) clearTimeout(saveTimer);
  saveTimer = setTimeout(() => {
    AsyncStorage.setItem(KEY, JSON.stringify({ queue: s.queue, pos: s.pos, upNext: s.upNext, shuffle: s.shuffle, repeat: s.repeat, time: s.time, base: baseOrder, now: s.now?.key })).catch(() => {});
  }, 400);
}
setInterval(() => { if (s.playing && !s.room) save(); }, 5000);

export async function restore() {
  try {
    const v = JSON.parse((await AsyncStorage.getItem(KEY)) ?? "null");
    if (!v || !Array.isArray(v.queue)) return;
    const queue = (v.queue as string[]).filter((id) => getSong(id));
    const now = v.now && getSong(v.now) ? v.now : queue[0];
    if (!now) return;
    baseOrder = (v.base as string[] ?? queue).filter((id) => getSong(id));
    set({ queue, pos: Math.max(0, queue.indexOf(now)), upNext: v.upNext || 0, shuffle: !!v.shuffle, repeat: v.repeat || "off", time: v.time || 0, now: itemFor(now) });
  } catch {}
}

// keep the song on screen up to date when its info changes (Edit info, a new cover)
let lastSongs = getState().songs;
export function songsChanged() {
  const songs = getState().songs;
  if (songs === lastSongs) return;
  lastSongs = songs;
  if (!s.room && s.now?.song) {
    const it = itemFor(s.now.key);
    if (!it) { set({ now: null }); return; }
    if (it.song !== s.now.song) { set({ now: it }); try { pl?.updateLockScreenMetadata(meta(it)); } catch {} }
  }
}

// ---- a friend's room plays through the same player (see room.ts)
export const roomHooks: { toggle?: () => void; skip?: () => void } = {};

export function enterRoom() {
  if (s.room) return;
  pl?.pause();
  set({ room: true, playing: false, now: null, time: 0, duration: 0 });
  native = []; cur = -1;
  try { pl?.clear(); } catch {}
}

export function leaveRoom() {
  if (!s.room) return;
  try { pl?.clear(); } catch {}
  native = []; cur = -1;
  set({ room: false, playing: false, now: null, time: 0 });
  void restore();
}

// play a room song: the file, where everyone is in it, and whether it's playing
export function roomPlay(item: NowItem, fileUri: string, at: number, playing: boolean) {
  const p = ensure();
  if (native[0] !== item.key) {
    void session();
    p.clear();
    native = [item.key]; cur = 0;
    p.add({ uri: fileUri });
    p.loop = "none";
    set({ now: item });
    showOnLockScreen(item);
    void p.seekTo(at);
    if (playing) p.play();
    return;
  }
  if (s.now?.coverUri !== item.coverUri || s.now?.accent !== item.accent || s.now?.title !== item.title) set({ now: item });
  if (playing && !s.playing) { void p.seekTo(at); p.play(); }
  else if (!playing && s.playing) { p.pause(); void p.seekTo(at); }
  // keep within a second and a half of everyone else
  else if (playing && s.loaded && Math.abs(s.time - at) > 1.5) void p.seekTo(at);
}

export function roomStop(item: NowItem | null) {
  if (!s.room) return;
  if (s.playing) pl?.pause();
  if (!item && native.length) { try { pl?.clear(); } catch {} native = []; cur = -1; }
  if (item?.key !== s.now?.key) set({ now: item });
}
