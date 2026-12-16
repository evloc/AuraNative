// Listen together on the phone: joining, the songs coming in, and keeping in time with everyone.
import { File, UploadType } from "expo-file-system";
import { useSyncExternalStore } from "react";

import { accentOf } from "./colors";
import { coversFolder, ensure, extOf, musicFolder, roomFolder, web } from "./files";
import { say } from "./jobs";
import { NowItem, enterRoom, getPlayer, leaveRoom, roomHooks, roomPlay, roomStop } from "./player";
import { RoomClient, RoomSong, findCode, normalizeCode, parseInvite, roomLyricsToLrc } from "./roomCore";
import { norm, mainArtist } from "./groups";
import { addSongs, getState, setSettings, updateSong } from "./store";
import { Song } from "./types";

type View = {
  client: RoomClient | null;
  code: string;
  waiting: boolean;          // the playing song is still on its way to the phone
  sending: string[];         // your songs on their way to the room
  version: number;
};

let v: View = { client: null, code: "", waiting: false, sending: [], version: 0 };
const ls = new Set<() => void>();
function set(n: Partial<View>) { v = { ...v, ...n, version: v.version + 1 }; ls.forEach((l) => l()); }
const sub = (l: () => void) => { ls.add(l); return () => { ls.delete(l); }; };
export const useRoom = () => useSyncExternalStore(sub, () => v, () => v);
export const getRoom = () => v;

// ---- files from the room (kept until you leave)
const files = new Map<string, string>();       // qid → the song file on the phone
const arts = new Map<string, string>();        // qid → its cover file
const accents = new Map<string, string>();
const lyr = new Map<string, string | null>();  // qid → .lrc text (null: none)
const fetching = new Set<string>();
const failedAt = new Map<string, number>();

function fileFor(c: RoomClient, s: RoomSong): string | null {
  const have = files.get(s.Qid);
  if (have) return have;
  if (web) { files.set(s.Qid, c.songUrl(s)); return files.get(s.Qid)!; }
  if (fetching.has(s.Qid) || Date.now() - (failedAt.get(s.Qid) ?? 0) < 3000) return null;
  fetching.add(s.Qid);
  void (async () => {
    try {
      ensure(roomFolder);
      const ext = /^\.[a-z0-9]{2,5}$/i.test(s.Ext || "") ? s.Ext.toLowerCase() : ".mp3";
      const dest = new File(roomFolder, `${s.Qid}${ext}`);
      if (!dest.exists) await File.downloadFileAsync(c.songUrl(s), dest, { idempotent: true });
      if (c.closed) return;
      files.set(s.Qid, dest.uri);
      tick();
    } catch (e) {
      console.warn("room song:", e);
      failedAt.set(s.Qid, Date.now());
    } finally { fetching.delete(s.Qid); }
  })();
  return null;
}

function artFor(c: RoomClient, s: RoomSong) {
  if (!s.Art || arts.has(s.Qid)) return;
  arts.set(s.Qid, c.artUrl(s)!);       // the web address until the file's here
  if (web) return;
  void (async () => {
    try {
      ensure(roomFolder);
      const dest = new File(roomFolder, `${s.Qid}-art.jpg`);
      if (!dest.exists) await File.downloadFileAsync(c.artUrl(s)!, dest, { idempotent: true });
      arts.set(s.Qid, dest.uri);
      accents.set(s.Qid, await accentOf(dest.uri));
      tick();
    } catch {
      arts.set(s.Qid, "");        // the host had no picture to send after all
      set({});
    }
  })();
}

function lyricsFor(c: RoomClient, s: RoomSong) {
  if (lyr.has(s.Qid)) return;
  lyr.set(s.Qid, null);
  void (async () => {
    for (let i = 0; i < 3 && !c.closed; i++) {
      try { const l = await c.lyrics(s.Qid); if (l) { lyr.set(s.Qid, roomLyricsToLrc(l)); set({}); } return; }
      catch { await new Promise((r) => setTimeout(r, 2000)); }
    }
  })();
}

export const roomLyrics = (qid: string) => lyr.get(qid) ?? undefined;

export function itemOf(s: RoomSong): NowItem {
  return { key: "room:" + s.Qid, title: s.Title || "Unknown song", artist: s.Artist || "", coverUri: arts.has(s.Qid) ? arts.get(s.Qid) || undefined : s.Art ? v.client?.artUrl(s) : undefined, accent: accents.get(s.Qid), duration: s.Dur };
}

// keeping the phone's player on the room's song, at the room's second
function tick() {
  const c = v.client;
  if (!c || c.closed) return;
  const st = c.state;
  if (!st?.Now) { roomStop(null); if (v.waiting) set({ waiting: false }); return; }
  const now = st.Now;
  artFor(c, now);
  lyricsFor(c, now);
  if (st.Queue[0]) { fileFor(c, st.Queue[0]); artFor(c, st.Queue[0]); }
  const file = fileFor(c, now);
  const item = itemOf(now);
  if (!file) { roomStop(item); if (!v.waiting) set({ waiting: true }); return; }
  if (v.waiting) set({ waiting: false });
  roomPlay(item, file, c.posNow(), st.Playing);
}

let ticker: ReturnType<typeof setInterval> | undefined;

// ---- joining and leaving
export async function join(text: string): Promise<string | null> {
  const name = getState().settings.name.trim() || "A friend";
  let invite = text.trim();
  let code = "";
  if (!parseInvite(invite)) {
    const c = normalizeCode(invite);
    if (!c) return "Type the 6-letter room code (like K7Q M2X), or paste the room link";
    try { invite = (await findCode(c)) ?? ""; }
    catch { return "Couldn't look up that code. Check your internet."; }
    if (!invite) return "No room has that code (rooms forget their code 12 hours after they start)";
    code = c;
  }
  leave(false);
  let client: RoomClient;
  try { client = new RoomClient(invite, name); } catch (e: any) { return e.message; }
  enterRoom();
  roomHooks.toggle = () => { void client.toggle(); };
  roomHooks.skip = () => { void client.skip(); };
  client.onChange = () => { tick(); set({}); };
  client.start();
  ticker = setInterval(tick, 500);
  set({ client, code });
  setSettings({ lastRoomCode: code || invite, lastRoomAt: Date.now() });
  return null;
}

export function leave(forget = true) {
  const c = v.client;
  if (!c) return;
  c.close();
  if (ticker) clearInterval(ticker);
  roomHooks.toggle = roomHooks.skip = undefined;
  leaveRoom();
  files.clear(); arts.clear(); accents.clear(); lyr.clear(); failedAt.clear();
  if (!web) { try { if (roomFolder.exists) roomFolder.delete(); } catch {} }
  if (forget) setSettings({ lastRoomCode: "", lastRoomAt: 0 });
  set({ client: null, code: "", waiting: false, sending: [] });
}

// one of your songs, sent to the room (it goes in the queue for everyone)
export async function send(song: Song) {
  const c = v.client;
  if (!c || !song.uri) return;
  if (web) { say("Sending songs works on the iPhone"); return; }
  const f = new File(song.uri);
  if (!f.exists) { say("That song's file isn't on this phone"); return; }
  if ((f.size ?? 0) > 80 * 1024 * 1024) { say("That song is too big to send (80 MB at most)"); return; }
  set({ sending: [...v.sending, song.id] });
  try {
    const r = await f.upload(c.uploadUrl(song.title, song.artist, "." + (extOf(song.uri) || "mp3"), song.duration ?? 0), {
      httpMethod: "POST", uploadType: UploadType.BINARY_CONTENT, headers: { "Content-Type": "application/octet-stream" },
    });
    say(r.status < 300 ? `Sent "${song.title}" to the room` : `The room didn't take it: ${r.body}`);
  } catch (e: any) {
    say(`Couldn't send it: ${e?.message ?? e}`);
  } finally {
    set({ sending: v.sending.filter((x) => x !== song.id) });
  }
}

export const inRoom = () => !!v.client;
export const roomPlaying = () => getPlayer().room;

// ---- the heart on a room's song: your own copy (same title and artist) goes in Favorites;
// if you don't have it, the song is saved onto your phone first
const savedFromRoom = new Map<string, string>();      // room song → your song

export function roomMine(qid: string): Song | undefined {
  const c = v.client;
  const s = c?.state?.Now?.Qid === qid ? c.state.Now : c?.state?.Queue.find((x) => x.Qid === qid) ?? c?.state?.Played.find((x) => x.Qid === qid);
  const kept = savedFromRoom.get(qid);
  if (kept) { const k = getState().byId.get(kept); if (k) return k; }
  if (!s) return undefined;
  const t = norm(s.Title), a = norm(mainArtist(s.Artist || "Unknown Artist"));
  return getState().songs.filter((x) => norm(x.title) === t && norm(mainArtist(x.artist)) === a).sort((x, y) => (y.plays || 0) - (x.plays || 0))[0];
}

export function roomFavorite(qid: string) {
  const mine = roomMine(qid);
  if (mine) { updateSong(mine.id, { favorite: !mine.favorite }); say(mine.favorite ? "Removed from Favorites" : "Added to Favorites"); set({}); return; }
  const c = v.client;
  const s = c?.state?.Now?.Qid === qid ? c.state.Now : c?.state?.Queue.find((x) => x.Qid === qid);
  const file = files.get(qid);
  if (!s || !file || web) { say("The song is still on its way. Try again in a moment."); return; }
  try {
    ensure(musicFolder);
    const id = Date.now().toString(36) + "-" + Math.random().toString(36).slice(2, 8);
    const safe = `${s.Artist ? s.Artist + " - " : ""}${s.Title}`.replace(/[^a-zA-Z0-9._ -]/g, "_").replace(/\s+/g, "_").slice(0, 100);
    const dest = new File(musicFolder, `${id}-${safe}${"." + (extOf(file) || "mp3")}`);
    new File(file).copySync(dest);
    let coverUri: string | undefined;
    const art = arts.get(qid);
    if (art?.startsWith("file:")) { try { ensure(coversFolder); const c2 = new File(coversFolder, `room-${id}.jpg`); new File(art).copySync(c2); coverUri = c2.uri; } catch {} }
    addSongs([{ id, title: s.Title || "Unknown song", artist: s.Artist || "Unknown Artist", uri: dest.uri, coverUri, accent: accents.get(qid), duration: s.Dur || undefined, addedAt: Date.now(), plays: 0, favorite: true, tagsRead: false }]);
    savedFromRoom.set(qid, id);
    say(`Saved "${s.Title}" to your phone and Favorites`);
    set({});
  } catch (e: any) {
    say("Couldn't save the song: " + (e?.message ?? e));
  }
}
