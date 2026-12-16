// Favorites sync with AURA on the PC, on the phone: keeps the key in the iPhone's secure storage,
// watches your hearts, and syncs while AURA is open (every 20 seconds, and soon after a change).
// The sync itself is in syncCore.ts.
import AsyncStorage from "@react-native-async-storage/async-storage";
import * as Crypto from "expo-crypto";
import * as Device from "expo-device";
import * as SecureStore from "expo-secure-store";
import { useSyncExternalStore } from "react";
import { AppState } from "react-native";

import { web } from "./files";
import { getState, subscribe, updateSongs } from "./store";
import { Host, PhoneSync, SyncState, normalizeCode, songKey } from "./syncCore";
import { Song } from "./types";

const KEY = "AURA2_SYNC", SECRET = "aura-fav-sync-key";
export const SYNC_SERVER = "https://ntfy.sh";

export type SyncView = { paired: boolean; peer?: string; lastSync: number; pairing: "waiting" | null; error?: string; busy: boolean };
let view: SyncView = { paired: false, lastSync: 0, pairing: null, busy: false };
const ls = new Set<() => void>();
function set(n: Partial<SyncView>) { view = { ...view, ...n }; ls.forEach((l) => l()); }
export const getSyncView = () => view;
export const useSync = () => useSyncExternalStore((l) => { ls.add(l); return () => { ls.delete(l); }; }, () => view, () => view);

const keyOf = (s: Song) => songKey(s.title, s.artist);
let applying = false;

const host: Host = {
  server: SYNC_SERVER,
  fetch: (...a) => fetch(...a),
  random: (n) => Crypto.getRandomBytes(n),
  now: () => Date.now(),
  deviceName: Device.deviceName || Device.modelName || "iPhone",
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
};

let engine: PhoneSync | null = null;
let favsById = new Map<string, boolean>();
let songCount = -1;
let timer: ReturnType<typeof setTimeout> | undefined;
let running = false;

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
  set({ paired: engine.paired, peer: engine.st.peer, lastSync: engine.st.lastSync });
  // your hearts: each change made here (not by sync) is noted and sent
  subscribe(() => {
    const songs = getState().songs;
    if (!applying && engine?.paired) {
      for (const s of songs) {
        const was = favsById.get(s.id);
        if (was !== undefined && was !== !!s.favorite) engine.local(keyOf(s), !!s.favorite);
      }
    }
    if (engine?.paired && songs.length !== songCount && songCount >= 0) engine.catchUp();
    remember();
    if (engine?.st.dirty.length) soon(3000);
  });
  AppState.addEventListener("change", (a) => { if (a === "active") soon(500); });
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
  if (!engine?.paired || running) { if (engine?.paired) soon(20000); return; }
  if (AppState.currentState !== "active") return;      // picked up again when AURA comes back
  running = true;
  set({ busy: true });
  try {
    engine.catchUp();
    await engine.sync();
    remember();
    set({ lastSync: engine.st.lastSync, peer: engine.st.peer, error: undefined });
  } catch (e: any) {
    set({ error: "Couldn't reach the sync board: " + (e?.message ?? e) });
  } finally {
    running = false;
    set({ busy: false });
    soon(20000);
  }
}

export function syncNow() { soon(0); }

// ---- pairing: type the code the PC shows; AURA waits up to 10 minutes for you to click Allow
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
    if (a === "yes") {
      remember();
      set({ pairing: null, paired: true, peer: engine!.st.peer });
      soon(300);
      return;
    }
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
  set({ paired: false, peer: undefined, lastSync: 0 });
}
