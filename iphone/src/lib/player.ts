// Playing music: one song at a time on iOS's player (the same kind the first iPhone AURA used),
// with AURA keeping the order. When a song ends, AURA starts the next one — also with the screen
// locked. The lock screen and Control Center show the song with previous / play-pause / next.
import AsyncStorage from "@react-native-async-storage/async-storage";
import { AudioPlayer, createAudioPlayer, setAudioModeAsync } from "expo-audio";
import { File } from "expo-file-system";
import { useSyncExternalStore } from "react";

import { accentOf } from "./colors";
import { Q, SLEEP_FADE, clockOf, qEnqueue, qNext, qPrune, qUnshuffle, qClear, qMove, qRemove, qToEnd, qToNext, sleepLeft as coreSleepLeft, sleepVolume } from "./queueCore";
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
let ap: AudioPlayer | null = null;
let loadedKey = "";                    // the song (or "room:" song) in the player
let lockOn = false;
let watchdog: ReturnType<typeof setTimeout> | undefined;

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

function ensure(): AudioPlayer {
  if (ap) return ap;
  ap = createAudioPlayer(null, { updateInterval: 250 });
  const source = ap;
  ap.addListener("playbackStatusUpdate", (st) => {
    if (source !== ap) return;
    // the lock screen's / Control Center's next and previous buttons (see patches/expo-audio)
    const remote = (st as unknown as { remoteCommand?: string }).remoteCommand;
    if (remote) { if (remote === "next") next(); else if (remote === "previous") prev(); return; }
    const n: Partial<PState> = { playing: st.playing, time: st.currentTime || 0, duration: st.duration || 0, loaded: st.isLoaded, buffering: st.isBuffering };
    if (st.playing !== s.playing || Math.abs((st.currentTime || 0) - s.time) > 0.2 || st.isLoaded !== s.loaded || st.duration !== s.duration || st.isBuffering !== s.buffering) set(n);
    if (st.isLoaded && watchdog) { clearTimeout(watchdog); watchdog = undefined; }
    heard(st.currentTime || 0, st.playing, st.duration || 0);
    sleepFade(st.currentTime || 0, st.duration || 0, st.playing);
    if (st.didJustFinish && !s.room) finished();
  });
  return ap;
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
      // previous / play-pause / next, like Apple Music (the ±15 s buttons stay as the fallback)
      p.setActiveForLockScreen(true, meta(it), { showNextTrack: true, showPreviousTrack: true, showSeekForward: true, showSeekBackward: true, seekForwardIntervalSeconds: 15, seekBackwardIntervalSeconds: 15 });
      lockOn = true;
    } else p.updateLockScreenMetadata(meta(it));
  } catch (e) { console.warn("AURA couldn't show the song on the lock screen:", e); }
}

function advance() {
  const pos = qNext(s, s.repeat === "all");
  if (pos < 0) {
    ap?.pause();
    void ap?.seekTo(0);
    set({ playing: false, time: 0 });
    resetHeard();
    save();
    return;
  }
  set({ pos, upNext: Math.max(0, s.upNext - 1) });
  load(s.queue[pos]);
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

// the song ended: the same one again (repeat one), the next one, or stop
function finished() {
  if (s.sleepAt === -1) restoreVolume();
  if (s.sleepAt === -1) { set({ sleepAt: 0, playing: false }); return; }
  if (s.repeat === "one" && s.now) { void ap?.seekTo(0); ap?.play(); set({ playing: true, time: 0 }); resetHeard(); return; }
  advance();
}

// start a song
function load(id: string, play = true, at = 0) {
  const song = getSong(id);
  if (!song?.uri) { say("That song's file isn't on this phone anymore"); return; }
  void session();
  const p = ensure();
  p.replace({ uri: song.uri });
  restoreVolume();
  loadedKey = id;
  resetHeard();
  nowFor(id);
  if (at > 1) void p.seekTo(at);
  if (play) p.play();
  set({ time: at, playing: play, loaded: false, duration: 0 });
  save();
  // if the song doesn't start, say why instead of sitting at 0:00
  if (watchdog) clearTimeout(watchdog);
  watchdog = setTimeout(() => {
    watchdog = undefined;
    if (s.loaded || s.now?.key !== id) return;
    let there = true;
    try { there = new File(song.uri!).exists; } catch {}
    say(there ? `"${song.title}" won't play — iPhone can't read this file (${(song.uri!.split(".").pop() || "").toUpperCase()})` : `"${song.title}" won't play — its file is missing. More → Check song files to get it back.`);
    console.warn("AURA couldn't play", song.uri);
  }, 6000);
}

// ---- what the buttons do
export function playList(ids: string[], startId?: string, shuffle?: boolean) {
  const list = ids.filter((id) => !!getSong(id)?.uri);
  if (!list.length) { say("That song's file isn't on this phone. Add it again: Library → +"); return; }
  if (s.room) { say("Leave the room first to play your own music"); return; }
  const sh = shuffle ?? s.shuffle;
  const first = startId && list.includes(startId) ? startId : sh ? list[Math.floor(Math.random() * list.length)] : list[0];
  baseOrder = list;
  const start = list.indexOf(first);
  const queue = sh ? [first, ...shuffled([...list.slice(0, start), ...list.slice(start + 1)])] : list;
  set({ queue, pos: queue.indexOf(first), upNext: 0, shuffle: sh });
  load(first);
}

export function toggle() {
  if (s.room) { roomHooks.toggle?.(); return; }
  const p = ensure();
  if (!s.now) { if (s.queue.length) load(s.queue[Math.max(0, s.pos)]); return; }
  if (s.now && loadedKey !== s.now.key) { load(s.now.key, true, s.time); return; }
  if (s.playing) p.pause(); else { void session(); p.play(); }
}

export function next() {
  if (s.room) { roomHooks.skip?.(); return; }
  if (!s.now) return;
  advance();
}

export function prev() {
  if (s.room || !s.now) return;
  if (s.time > 3) { if (ap) void ap.seekTo(0); set({ time: 0 }); save(); return; }
  const i = s.pos > 0 ? s.pos - 1 : s.repeat === "all" ? s.queue.length - 1 : -1;
  if (i < 0) { if (ap) void ap.seekTo(0); return; }
  // Keep pending requests immediately after the selected previous song.
  // The song we backed out of belongs in Then, never in the manual count.
  if (i < s.pos && s.upNext > 0) {
    const queue = s.queue.slice();
    const [current] = queue.splice(s.pos, 1);
    queue.splice(s.pos + s.upNext, 0, current);
    set({ pos: i, queue });
  } else set({ pos: i, upNext: 0 });
  load(s.queue[i], true);
}

export function seek(t: number) {
  if (s.room || !ap) return;
  set({ time: t });
  void ap.seekTo(t);
}

function enqueue(ids: string[], first: boolean) {
  if (s.room) { say("In a room, add songs from the room page"); return; }
  const add = [...new Set(ids.filter((id) => getSong(id)?.uri && id !== s.now?.key))];
  if (!add.length) { say("No other playable songs selected"); return; }
  if (!s.now) { playList(add); return; }
  applyQ(qEnqueue(s, add, first));
  if (first) say(add.length === 1 ? "Playing next" : `${add.length} songs playing next`);
  else say(add.length === 1 ? "Added to the queue" : `${add.length} songs added to the queue`);
}
export function playNext(ids: string[]) { enqueue(ids, true); }
export function addToQueue(ids: string[]) { enqueue(ids, false); }

function applyQ(n: Q | null, rearranged = false) {
  if (!n || s.room) return;
  // An explicit drag defines a new order. Simple removals keep the reference
  // order while shuffled, and qUnshuffle intersects it with the live queue.
  if (!s.shuffle || rearranged) baseOrder = n.queue;
  set(n);
  save();
}
export const removeFromQueue = (index: number) => applyQ(qRemove(s, index));
// move a song in Up next; crossing between "Next in queue" (songs you added) and "Then" moves it
// into or out of your part
export const moveInQueue = (from: number, to: number) => applyQ(qMove(s, from, to), true);
// press and hold a song in Up next
export const moveToNext = (index: number) => applyQ(qToNext(s, index));
export const moveToEnd = (index: number) => applyQ(qToEnd(s, index), true);
// "mine": only the songs you put in Up next yourself; otherwise everything after this song
export function clearUpNext(mine: boolean) {
  if (s.room) return;
  const n = qClear(s, mine);
  if (n && !mine) baseOrder = n.queue;
  applyQ(n);
}

export function jumpTo(index: number) {
  if (s.room || index < 0 || index >= s.queue.length) return;
  set({ pos: index, upNext: index > s.pos ? Math.max(0, s.upNext - (index - s.pos)) : 0 });
  load(s.queue[index]);
}

export function setShuffle(on: boolean) {
  if (s.room) return;
  if (!s.now) { set({ shuffle: on }); return; }
  if (s.shuffle === on) return;
  if (on) {
    baseOrder = s.queue;
    const split = s.pos + 1 + s.upNext;
    set({ shuffle: true, queue: [...s.queue.slice(0, split), ...shuffled(s.queue.slice(split))] });
  } else {
    const n = qUnshuffle(s, baseOrder);
    baseOrder = n.queue;
    set({ shuffle: false, ...n });
  }
  save();
}

export function cycleRepeat() {
  const repeat: Repeat = s.repeat === "off" ? "all" : s.repeat === "all" ? "one" : "off";
  set({ repeat });
  save();
}

// ---- sleep timer: the music fades out over the last 12 seconds, then pauses (like AURA on the PC)
let sleepTimer: ReturnType<typeof setTimeout> | undefined;
let faded = false;
function restoreVolume() { if (faded && ap) { ap.volume = 1; } faded = false; }
function sleepDone() {
  if (sleepTimer) clearTimeout(sleepTimer);
  sleepTimer = undefined;
  ap?.pause();
  restoreVolume();
  set({ sleepAt: 0, playing: false });
}
export function sleepIn(minutes: number | "end" | null) {
  if (sleepTimer) clearTimeout(sleepTimer);
  sleepTimer = undefined;
  restoreVolume();
  if (minutes === null) { set({ sleepAt: 0 }); return; }
  if (minutes === "end") { set({ sleepAt: -1 }); say("Pausing at the end of this song"); return; }
  const at = Date.now() + minutes * 60000;
  set({ sleepAt: at });
  sleepTimer = setTimeout(sleepDone, minutes * 60000);
  say(minutes >= 60 && minutes % 60 === 0 ? `Pausing in ${minutes / 60} hour${minutes === 60 ? "" : "s"}` : `Pausing in ${minutes} minutes`);
}
// seconds until the timer pauses the music (0 = no timer)
export const sleepLeft = (p: { sleepAt: number; time: number; duration: number } = s) => coreSleepLeft(p);
export { clockOf };
function sleepFade(time: number, duration: number, playing: boolean) {
  if (!s.sleepAt || s.room || !ap) return;
  if (s.sleepAt > 0 && Date.now() >= s.sleepAt) { sleepDone(); return; }
  if (!playing) return;
  const left = sleepLeft({ sleepAt: s.sleepAt, time, duration });
  if (s.sleepAt === -1 && duration <= 0) return;
  if (left <= SLEEP_FADE) { ap.volume = sleepVolume(left); faded = true; }
  else if (faded) restoreVolume();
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
let saveChain = Promise.resolve();
let warned = false;
export function flushPlayback() {
  if (saveTimer) clearTimeout(saveTimer);
  saveTimer = undefined;
  if (s.room) return saveChain;
  const snapshot = JSON.stringify({ queue: s.queue, pos: s.pos, upNext: s.upNext, shuffle: s.shuffle, repeat: s.repeat, time: s.time, base: s.shuffle ? baseOrder : undefined, now: s.now?.key });
  saveChain = saveChain.then(async () => {
    try { await AsyncStorage.setItem(KEY, snapshot); warned = false; }
    catch { if (!warned) say("Couldn't save your queue. Check free space."); warned = true; }
  });
  return saveChain;
}

function save() {
  if (s.room) return;
  if (saveTimer) clearTimeout(saveTimer);
  saveTimer = setTimeout(() => void flushPlayback(), 400);
}
setInterval(() => { if (s.playing && !s.room) save(); }, 5000);

export async function restore() {
  try {
    const initialQueue = s.queue;
    await saveChain;
    const v = JSON.parse((await AsyncStorage.getItem(KEY)) ?? "null");
    if (s.room || s.queue !== initialQueue || s.playing || !v || !Array.isArray(v.queue)) return;
    const keep = (id: string) => !!getSong(id)?.uri;
    const pos = v.queue[v.pos] === v.now && Number.isInteger(v.pos) ? v.pos : Math.max(0, v.queue.indexOf(v.now));
    const repeat = v.repeat === "all" || v.repeat === "one" ? v.repeat : "off";
    const { next, removed } = qPrune({ queue: v.queue, pos, upNext: Math.max(0, v.upNext | 0) }, keep, repeat === "all");
    baseOrder = Array.isArray(v.base) ? v.base.filter(keep) : next.queue;
    const now = next.pos >= 0 ? itemFor(next.queue[next.pos]) : null;
    set({ ...next, shuffle: !!v.shuffle, repeat, time: !removed && now && v.time > 0 ? v.time : 0, now });
  } catch { say("Couldn't restore the last playback queue"); }
}

// keep the song on screen up to date when its info changes (Edit info, a new cover)
let lastSongs = getState().songs;
export function songsChanged() {
  const songs = getState().songs;
  if (songs === lastSongs) return;
  lastSongs = songs;
  if (s.room) return;
  if (s.queue.some((id) => !getSong(id))) {
    const keep = (id: string) => !!getSong(id);
    const { next, removed, canContinue } = qPrune(s, keep, s.repeat === "all");
    baseOrder = baseOrder.filter(keep);
    if (removed) {
      const play = s.playing && canContinue && s.sleepAt !== -1;
      const old = ap;
      ap = null;
      loadedKey = "";
      lockOn = false;
      if (watchdog) clearTimeout(watchdog);
      try { old?.pause(); } catch {}
      try { old?.clearLockScreenControls(); } catch {}
      try { old?.remove(); } catch {}
      resetHeard();
      if (s.sleepAt === -1 || next.pos < 0) sleepIn(null);
      set({ ...next, playing: false, now: null, time: 0, duration: 0, loaded: false, buffering: false });
      if (next.pos >= 0) load(next.queue[next.pos], play);
      save();
      return;
    }
    set(next);
    save();
  }
  if (s.now?.song) {
    const it = itemFor(s.now.key);
    if (!it) { set({ now: null }); return; }
    if (it.song !== s.now.song) { set({ now: it }); try { ap?.updateLockScreenMetadata(meta(it)); } catch {} }
  }
}

// ---- a friend's room plays through the same player (see room.ts)
export const roomHooks: { toggle?: () => void; skip?: () => void } = {};

export function enterRoom() {
  if (s.room) return;
  void flushPlayback();
  ap?.pause();
  set({ room: true, playing: false, now: null, time: 0, duration: 0 });
  loadedKey = "";
}

export function leaveRoom() {
  if (!s.room) return;
  ap?.pause();
  loadedKey = "";
  set({ room: false, queue: [], pos: -1, upNext: 0, playing: false, now: null, time: 0 });
  void restore();
}

// play a room song: the file, where everyone is in it, and whether it's playing
export function roomPlay(item: NowItem, fileUri: string, at: number, playing: boolean) {
  const p = ensure();
  if (loadedKey !== item.key) {
    void session();
    p.replace({ uri: fileUri });
    loadedKey = item.key;
    set({ now: item, loaded: false });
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
  if (s.playing) ap?.pause();
  if (!item) loadedKey = "";
  if (item?.key !== s.now?.key) set({ now: item });
}
