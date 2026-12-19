// What this phone has, as the sync sees it — plays, playlists, smart playlists — and putting other
// devices' versions in. Plain functions over the library (no phone needed), so the test of the sync
// against the real PC AURA (test/favsync.test.ts) runs exactly this. favSync.ts calls them.
import type { MySmart } from "./smart";
import { ListItem, PlayItem, keepHidden, monthOf, songKey } from "./syncCore";
import { HistoryEntry, Playlist, Song } from "./types";

export type Lib = { songs: Song[]; playlists: Playlist[]; smart: MySmart[]; history: HistoryEntry[] };
export const keyOf = (s: Song) => songKey(s.title, s.artist);
const newId = (p: string) => p + Date.now().toString(36) + Math.random().toString(36).slice(2, 8);

// this phone's own play counters: all-time per song (with its name, for stats elsewhere) and per month
export function myPlays(lib: Lib): PlayItem[] {
  const byId = new Map(lib.songs.map((s) => [s.id, s]));
  const all = new Map<string, PlayItem>(), months = new Map<string, number>(), last = new Map<string, number>();
  for (const e of lib.history) {
    const s = byId.get(e.id);
    if (!s) continue;
    const h = keyOf(s), mk = h + "|" + monthOf(e.at);
    months.set(mk, (months.get(mk) ?? 0) + 1);
    last.set(h, Math.max(last.get(h) ?? 0, e.at));
  }
  for (const s of lib.songs) {
    const n = Math.max(0, (s.plays || 0) - (s.rplays || 0));
    if (!n) continue;
    const h = keyOf(s), x = all.get(h);
    if (x) { x.n += n; continue; }
    all.set(h, { h, m: "", n, t: last.get(h) ?? (s.rplays ? 0 : s.lastPlayed ?? 0), ti: s.title, ar: s.artist, d: Math.round(s.duration ?? 0) });
  }
  const out = [...all.values()];
  for (const [mk, n] of months) { const [h, m] = mk.split("|"); out.push({ h, m, n, t: 0 }); }
  return out;
}

// other devices' plays (added up) on the songs here: one copy of each song carries them
export function playChanges(songs: Song[], totals: { h: string; n: number; t: number }[]): Map<string, Partial<Song>> {
  const want = new Map(totals.map((x) => [x.h, x]));
  const fix = new Map<string, Partial<Song>>(), seen = new Set<string>();
  for (const s of songs) {
    const h = keyOf(s), x = want.get(h);
    if (!x) continue;
    const n = seen.has(h) ? 0 : x.n;
    seen.add(h);
    const old = s.rplays || 0;
    if (old === n && (!x.t || (s.lastPlayed ?? 0) >= x.t)) continue;
    fix.set(s.id, { rplays: n, plays: Math.max(0, (s.plays || 0) - old + n), lastPlayed: Math.max(s.lastPlayed ?? 0, x.t || 0) || undefined });
  }
  return fix;
}

// this phone's playlists and smart playlists; playlists without a sync id get one (returned to save)
export function myLists(lib: Lib): { lists: ListItem[]; named: Playlist[] | null } {
  const byId = new Map(lib.songs.map((s) => [s.id, s]));
  const here = new Set(lib.songs.map(keyOf));
  let assigned = false;
  const pls = lib.playlists.map((p) => {
    if (p.syncId) return p;
    assigned = true;
    return { ...p, syncId: newId("pl-") };
  });
  const lists: ListItem[] = pls.map((p) => {
    const visible = p.songIds.map((id) => byId.get(id)).filter((s): s is Song => !!s).map(keyOf);
    return { id: p.syncId!, name: p.name, keys: keepHidden(p.keys ?? [], visible, here), t: 0 };
  });
  for (const m of lib.smart) lists.push({ id: m.id, name: m.name, keys: [], t: 0, smart: { any: m.any, sort: m.sort, limit: m.limit, rules: m.rules } });
  return { lists, named: assigned ? pls : null };
}

// newer versions from other devices: make, change or remove them
export function listChanges(lib: Lib, items: ListItem[]): { playlists: Playlist[]; smart: MySmart[] } {
  const byId = new Map(lib.songs.map((s) => [s.id, s]));
  const firstByKey = new Map<string, string>();
  for (const s of lib.songs) { const h = keyOf(s); if (!firstByKey.has(h)) firstByKey.set(h, s.id); }
  let pls: Playlist[] = lib.playlists.slice(), smart: MySmart[] = lib.smart.slice();
  for (const l of items) {
    // a removal note doesn't say what it was: a smart playlist with that id goes too
    if (l.del) smart = smart.filter((m) => m.id !== l.id);
    if (l.smart) {
      smart = smart.filter((m) => m.id !== l.id && m.id !== l.adopt);
      if (!l.del) smart.push({ id: l.id, name: l.name, any: !!l.smart.any, sort: l.smart.sort || "added", limit: l.smart.limit || 0, rules: Array.isArray(l.smart.rules) ? l.smart.rules : [] });
      continue;
    }
    const i = pls.findIndex((p) => p.syncId === l.id || (!!l.adopt && p.syncId === l.adopt));
    if (l.del) { if (i >= 0) pls.splice(i, 1); continue; }
    let keys = (l.keys ?? []).filter((h) => typeof h === "string");
    // the same playlist made here before signing in: both lists' songs together
    if (l.adopt && i >= 0) {
      const mine = pls[i].songIds.map((id) => byId.get(id)).filter((s): s is Song => !!s).map(keyOf);
      const extra = [...(pls[i].keys ?? []), ...mine].filter((h, j, a) => !keys.includes(h) && a.indexOf(h) === j);
      keys = [...keys, ...extra];
    }
    const songIds = keys.map((h) => firstByKey.get(h)).filter((x): x is string => !!x);
    const p: Playlist = { id: i >= 0 ? pls[i].id : newId("pl-"), name: l.name || "Playlist", songIds, createdAt: i >= 0 ? pls[i].createdAt : Date.now(), syncId: l.id, keys };
    if (i >= 0) pls[i] = p; else pls = [...pls, p];
  }
  return { playlists: pls, smart };
}
