// AURA sync on the phone: signing in (or 1.0.5's pairing), and what's synced with your other devices —
// favorites, play counts, playlists and smart playlists — while AURA is open (about every 30 seconds,
// and soon after a change). The key is kept in the iPhone's secure storage. The sync itself is in
// syncCore.ts; songs the PC sends are in receive.ts.
import AsyncStorage from "@react-native-async-storage/async-storage";
import * as Crypto from "expo-crypto";
import * as Device from "expo-device";
import * as SecureStore from "expo-secure-store";
import { useSyncExternalStore } from "react";
import { Alert, AppState } from "react-native";

import { web } from "./files";
import { say } from "./jobs";
import { LyricTransfer, lyricChanges, lyricTarget, lyricTransfer, validLyrics } from "./lyricSync";
import { download, offered, onAnswer } from "./receive";
import { getSong, getState, setPlaylists, setSmartLists, subscribe, updateSong, updateSongs } from "./store";
import { Host, PhoneSync, SyncState, accountProblem, normalizeCode } from "./syncCore";
import { keyOf, listChanges, myLists, myPlays, playChanges } from "./syncData";
import { Song } from "./types";

const KEY = "AURA2_SYNC", SECRET = "aura-fav-sync-key";
export const SYNC_SERVER = "https://ntfy.sh";
const EVERY = 30000;

export type SyncView = { paired: boolean; account: string; peer?: string; peers: string[]; lastSync: number; pairing: "waiting" | null; signingIn: boolean; error?: string; busy: boolean };
let view: SyncView = { paired: false, account: "", peers: [], lastSync: 0, pairing: null, signingIn: false, busy: false };
const ls = new Set<() => void>();
function set(n: Partial<SyncView>) { view = { ...view, ...n }; ls.forEach((l) => l()); }
export const getSyncView = () => view;
export const useSync = () => useSyncExternalStore((l) => { ls.add(l); return () => { ls.delete(l); }; }, () => view, () => view);

let applying = false;

// ---- what this phone has, for the sync (syncData.ts)
const lib = () => { const st = getState(); return { songs: st.songs, playlists: st.playlists, smart: st.smart, history: st.history }; };
function quietly(f: () => void) { applying = true; try { f(); } finally { applying = false; } }

const host: Host = {
  server: SYNC_SERVER,
  fetch: (...a) => fetch(...a),
  random: (n) => Crypto.getRandomBytes(n),
  now: () => Date.now(),
  deviceName: Device.deviceName || Device.modelName || "iPhone",
  kind: "iphone",
  favorites: () => {
    const m = new Map<string, boolean>();
    for (const s of getState().songs) { const k = keyOf(s); m.set(k, (m.get(k) ?? false) || !!s.favorite); }
    return m;
  },
  apply: (changes) => {
    const want = new Map(changes.map((c) => [c.h, c.l]));
    const fix = new Map<string, Partial<Song>>();
    for (const s of getState().songs) {
      const l = want.get(keyOf(s));
      if (l !== undefined && !!s.favorite !== l) fix.set(s.id, { favorite: l });
    }
    applying = true;
    try { updateSongs(fix); } finally { applying = false; }
  },
  save: (st) => { AsyncStorage.setItem(KEY, JSON.stringify(st)).catch(() => {}); },
  saveSecret: (secret) => {
    if (secret) void SecureStore.setItemAsync(SECRET, secret, { keychainAccessible: SecureStore.AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY }).catch(() => {});
    else void SecureStore.deleteItemAsync(SECRET).catch(() => {});
  },
  plays: () => myPlays(lib()),
  applyPlays: (totals) => quietly(() => updateSongs(playChanges(getState().songs, totals))),
  lists: () => { const r = myLists(lib()); if (r.named) quietly(() => setPlaylists(r.named!)); return r.lists; },
  applyLists: (items) => { const r = listChanges(lib(), items); quietly(() => { setPlaylists(r.playlists); setSmartLists(r.smart); }); },
  onOffer: (o) => offered(o),
  onLyrics: (device, item) => {
    if (engine?.paired && validLyrics(item)) {
      lyricInbox.push({ device, item, session: engine.st });
      reviewNext();
    }
  },
};

let engine: PhoneSync | null = null;
let favsById = new Map<string, boolean>();
let songCount = -1;
let timer: ReturnType<typeof setTimeout> | undefined;
let running = false;
let lastPls: unknown = null, lastSmart: unknown = null;

function show() {
  if (!engine) return;
  set({ paired: engine.paired, account: engine.account, peer: engine.st.peer, peers: engine.peers.map((p) => p.name), lastSync: engine.st.lastSync });
}

export async function startSync() {
  if (web || engine) return;
  let st: SyncState | undefined;
  try {
    const saved = JSON.parse((await AsyncStorage.getItem(KEY)) ?? "null");
    const secret = await SecureStore.getItemAsync(SECRET);
    if (saved && typeof saved.me === "string") st = { ...saved, secret: secret ?? undefined, map: saved.map ?? {}, dirty: saved.dirty ?? [] };
  } catch {}
  engine = new PhoneSync(host, st);
  remember();
  show();
  // songs the PC sent: the answer goes back to it
  onAnswer((id, done, failed) => { void engine?.tell({ k: "got", id, done, failed }).catch(() => {}); });
  // your hearts: each change made here (not by sync) is noted and sent; playlists are looked at on each sync
  subscribe(() => {
    const songs = getState().songs;
    if (!applying && engine?.paired) {
      for (const s of songs) {
        const was = favsById.get(s.id);
        if (was !== undefined && was !== !!s.favorite) engine.local(keyOf(s), !!s.favorite);
      }
    }
    if (engine?.paired && songs.length !== songCount && songCount >= 0 && !applying) {
      songCount = songs.length;
      applying = true;
      try { engine.catchUp(); } finally { applying = false; }
    }
    // a playlist or smart playlist changed here: sent a few seconds from now
    const st = getState();
    if (engine?.paired && !applying && (st.playlists !== lastPls || st.smart !== lastSmart)) soon(4000);
    lastPls = st.playlists; lastSmart = st.smart;
    remember();
    if (engine?.st.dirty.length && !applying) soon(3000);
  });
  AppState.addEventListener("change", (a) => { if (a === "active") { soon(500); reviewNext(); } });
  soon(1500);
}

function remember() {
  favsById = new Map(getState().songs.map((s) => [s.id, !!s.favorite]));
  songCount = getState().songs.length;
}

function soon(ms: number) {
  if (timer) clearTimeout(timer);
  timer = setTimeout(() => { void tick(); }, ms);
}

async function tick() {
  timer = undefined;
  if (!engine?.paired || running) { if (engine?.paired) soon(EVERY); return; }
  if (AppState.currentState !== "active") return;      // picked up again when AURA comes back
  running = true;
  set({ busy: true });
  try {
    await engine.sync();
    remember();
    show();
    set({ error: undefined });
  } catch (e: any) {
    set({ error: "Couldn't reach the sync board: " + (e?.message ?? e) });
  } finally {
    running = false;
    set({ busy: false });
    soon(EVERY);
  }
}

export function syncNow() { soon(0); }

// Review one song at a time, including when several devices sent lyrics while the
// app was closed. Re-check the target and its saved lyrics at confirmation time.
const lyricInbox: { device: string; item: LyricTransfer; session: SyncState }[] = [];
let reviewing = false, sending = false;
function reviewNext() {
  if (reviewing || AppState.currentState !== "active") return;
  while (lyricInbox.length) {
    const { device, item, session } = lyricInbox.shift()!;
    if (engine?.st !== session) continue;
    const song = lyricTarget(getState().songs, item);
    if (!song) { say("Lyrics skipped. Check title, artist, duration and duplicates."); continue; }
    const change = lyricChanges(song, item);
    if (!change) continue;
    const action = change.lyrics === undefined ? "Adjust the timing" : song.lyrics ? "Replace your saved lyrics and timing" : "Save these lyrics";
    const preview = item.text.length <= 170 ? item.text : item.text.slice(0, 170) + "…";
    reviewing = true;
    const finish = () => { reviewing = false; setTimeout(reviewNext, 300); };
    const apply = () => {
      const current = lyricTarget(getState().songs, item);
      if (engine?.st === session && current?.id === song.id && current.uri === song.uri &&
          current.lyrics === song.lyrics && current.lyricOffset === song.lyricOffset) {
        quietly(() => updateSong(song.id, change));
        say("Lyrics saved for " + song.title);
      } else say("Song or account changed. Please send the lyrics again.");
      finish();
    };
    Alert.alert("Lyrics from " + device, song.title + " · " + song.artist + "\n\n" + preview +
      "\n\n" + action + " on this iPhone? The new adjustment is " + item.ms + " ms.", [
      { text: "Keep mine", style: "cancel", onPress: finish },
      { text: change.lyrics && song.lyrics ? "Replace" : "Apply", onPress: apply },
    ]);
    return;
  }
}

export function sendLyrics(id: string) {
  if (!engine?.paired) { Alert.alert("Connect your devices", "Sign in or pair both devices in AURA first."); return; }
  if (sending) { say("Already sending lyrics"); return; }
  const song = getSong(id), session = engine.st;
  if (!song?.lyrics) { say("Add lyrics to this song first"); return; }
  const item = lyricTransfer(song);
  if (!validLyrics(item)) { say("Use up to 16,000 characters of lyrics per song"); return; }
  Alert.alert("Send lyrics", "Send the saved lyrics and timing for “" + song.title +
    "” to your other AURA devices? Each will ask before saving. Both devices need this song and the latest update.", [
    { text: "Cancel", style: "cancel" },
    { text: "Send", onPress: async () => {
      if (engine?.st !== session || !engine.paired || sending) return;
      sending = true;
      say("Sending lyrics…");
      try {
        await engine.tell({ k: "lyrics", lyrics: item });
        say("Lyrics sent. Open AURA on your other device to review.");
      } catch { Alert.alert("Couldn’t send lyrics", "Check your connection and try again."); }
      finally { sending = false; }
    } },
  ]);
}

// a playlist or smart playlist changed here: sent on the next sync, a moment from now
export function listsChanged() { if (engine?.paired) soon(4000); }

// ---- signing in with your AURA name and password
export async function signIn(name: string, password: string): Promise<string | null> {
  if (web) return "Syncing works on the iPhone";
  const bad = accountProblem(name, password);
  if (bad) return bad;
  if (!engine) await startSync();
  set({ signingIn: true, error: undefined });
  try {
    await engine!.signIn(name, password);
    remember();
    show();
    soon(200);
    return null;
  } catch (e: any) {
    return "Couldn't sign in: " + (e?.message ?? e);
  } finally {
    set({ signingIn: false });
  }
}

// ---- pairing with a code (1.0.5's way; still works)
let pairTimer: ReturnType<typeof setTimeout> | undefined;
export async function pair(text: string): Promise<string | null> {
  if (web) return "Syncing works on the iPhone";
  if (!engine) await startSync();
  const code = normalizeCode(text);
  if (!code) return "That isn't a pairing code. It's 10 letters and numbers, like K7QM-2XP9-RT.";
  try { await engine!.pairHello(code); } catch (e: any) { return "Couldn't reach the sync board: " + (e?.message ?? e); }
  set({ pairing: "waiting", error: undefined });
  const until = Date.now() + 10 * 60000;
  const check = async () => {
    pairTimer = undefined;
    let a: "waiting" | "yes" | "no" = "waiting";
    try { a = await engine!.pairAnswer(code); } catch {}
    if (a === "yes") { remember(); set({ pairing: null }); show(); soon(300); return; }
    if (a === "no") { set({ pairing: null, error: "The PC said no. Try again and click Allow on the PC." }); return; }
    if (Date.now() > until) { set({ pairing: null, error: "The code ran out. Make a new one on the PC." }); return; }
    pairTimer = setTimeout(() => { void check(); }, 3000);
  };
  pairTimer = setTimeout(() => { void check(); }, 2500);
  return null;
}

export function cancelPairing() { if (pairTimer) clearTimeout(pairTimer); pairTimer = undefined; set({ pairing: null }); }

export async function unpair() {
  if (!engine) return;
  await engine.unpair();
  show();
}

// plays on your other devices by month (for Stats): fingerprint → month → plays, and their names
export function otherPlays() {
  return { months: engine?.remoteMonths() ?? new Map<string, Map<string, number>>(), names: engine?.st.names ?? {} };
}

export { download };
