// No native imports here. Manual searches can show partial results, while the
// background picker only accepts an artist, title and recording it can match.
import { parse } from "./lrc";
import type { Song } from "./types";

export const providers = ["LRCLIB", "LRCMux", "lyrics.ovh"] as const;
export type Provider = typeof providers[number];
export type Found = {
  id: string; provider: Provider; source: string;
  title: string; artist: string; album: string; duration: number;
  plain: string; synced?: string;
};
type Target = Pick<Song, "title" | "artist" | "duration" | "album">;
type Status = { hits: Found[]; waiting: Provider[]; failed: Provider[] };
type Data = Record<string, unknown>;
const record = (x: unknown): x is Data => !!x && typeof x === "object" && !Array.isArray(x);
const str = (v: unknown) => typeof v === "string" ? v.replace(/\r\n?/g, "\n").trim() : "";
const sec = (v: unknown) => typeof v === "number" && isFinite(v) && v > 0 ? v : 0;
const norm = (v: string) => v.normalize("NFKD").replace(/\p{M}/gu, "").toLowerCase().replace(/[^\p{L}\p{N}]+/gu, " ").trim();
const name = (v: string) => v.replace(/\s+(?:feat\.?|ft\.?|featuring)\s+.*$/i, "").trim();
const titleOf = (v: string) => name(v.replace(/\s*[(\[](?:feat\.? |ft\.? |featuring |prod\.? |produced by |cdq\b|hq\b|unreleased\b)[^)\]]*[)\]]/gi, "").replace(/_/g, " ")).replace(/\s+/g, " ").trim();
const artistOf = (v: string) => /^(unknown artist|unknown|various artists)$/i.test(v.trim()) ? "" : name(v);
const valid = (t: string) => !!t && t.length < 250000 && !/^(?:<(!doctype|html)|\[?instrumental\]?\s*$|(?:no )?lyrics (?:not found|unavailable|available\s*$))/i.test(t);
const UA = "AURA-iPhone/1.1.0 (https://github.com/evloc/AuraNative)";
const esc = encodeURIComponent;
const base = { LRCLIB: "https://lrclib.net", LRCMux: "https://api.lrcmux.dev", "lyrics.ovh": "https://api.lyrics.ovh" };
const cooling = new Map<Provider, number>();

export function defaultQuery(song: Target) {
  const artist = artistOf(song.artist);
  return (artist ? artist + " - " : "") + titleOf(song.title);
}

export function targetFor(song: Target, query: string): Target {
  const clean = query.trim();
  if (clean === defaultQuery(song) && artistOf(song.artist)) return { ...song, artist: artistOf(song.artist), title: titleOf(song.title) };
  const pair = /^(.+?)\s+[-–—]\s+(.+)$/.exec(clean);
  if (pair) return { artist: pair[1].trim(), title: pair[2].trim(), duration: song.duration };
  const artist = artistOf(song.artist);
  const title = artist && clean.toLowerCase().startsWith(artist.toLowerCase() + " ") ? clean.slice(artist.length).trim() : clean;
  return { title, artist, duration: song.duration };
}

async function request(provider: Provider, path: string, signal?: AbortSignal): Promise<unknown> {
  if (signal?.aborted || (cooling.get(provider) ?? 0) > Date.now()) throw Error("Unavailable");
  const controller = new AbortController();
  const stop = () => controller.abort();
  signal?.addEventListener("abort", stop);
  const timer = setTimeout(stop, 8500);
  try {
    const response = await fetch(base[provider] + path, {
      headers: { "User-Agent": UA, Accept: "application/json" }, signal: controller.signal,
    });
    if (response.status === 404 || response.status === 204) return null;
    if (response.status === 429 || response.status === 503) {
      const retry = response.headers.get("Retry-After") ?? "";
      const until = /^\d+$/.test(retry) ? Date.now() + Number(retry) * 1000 : Date.parse(retry);
      cooling.set(provider, Math.max(Date.now() + 1000, until || Date.now() + 60000));
    }
    if (!response.ok) throw Error(provider + " " + response.status);
    const body: unknown = await response.json();
    if (body == null) throw Error("Empty provider response");
    return body;
  } finally {
    clearTimeout(timer);
    signal?.removeEventListener("abort", stop);
  }
}

function lrItem(x: unknown, i: number): Found[] {
  if (!record(x) || x.instrumental === true) return [];
  const title = str(x.trackName) || str(x.name), artist = str(x.artistName);
  const raw = str(x.syncedLyrics);
  const lrc = valid(raw) ? parse(raw) : null;
  const plain = str(x.plainLyrics) || lrc?.plain.trim() || "";
  if (!valid(plain) || !title) return [];
  return [{ id: "lr-" + (typeof x.id === "number" ? x.id : i), provider: "LRCLIB", source: "LRCLIB",
    title, artist, album: str(x.albumName), duration: sec(x.duration), plain, synced: lrc?.timed ? raw : undefined }];
}

function stamp(ms: number) {
  const pad = (n: number, digits = 2) => String(n).padStart(digits, "0");
  return "[" + pad(Math.floor(ms / 60000)) + ":" + pad(Math.floor(ms / 1000) % 60) + "." + pad(ms % 1000, 3) + "]";
}

export function muxItem(x: unknown): Found[] {
  if (!record(x) || !record(x.track) || !record(x.meta)) throw Error("Invalid LRCMux response");
  if (x.meta.instrumental === true || x.lines === null) return [];
  if (!Array.isArray(x.lines)) throw Error("No lyric lines");
  const title = str(x.track.title), artist = str(x.track.artist);
  let timed = x.meta.level === "word" || x.meta.level === "line";
  const lines: string[] = [], stamps: string[] = [];
  let last = -1, distinct = 0;
  for (const row of x.lines) {
    if (!record(row)) continue;
    const text = str(row.text).replace(/\n+/g, " ");
    if (!text) { if (lines.length && lines[lines.length - 1]) lines.push(""); continue; }
    lines.push(text);
    const ms = row.start;
    if (typeof ms !== "number" || !Number.isSafeInteger(ms) || ms < 0 || ms >= 60000000 || ms <= last || (sec(x.track.duration) > 0 && ms > (sec(x.track.duration) + 2.5) * 1000)) timed = false;
    else {
      if (ms > last) distinct++;
      last = ms;
      stamps.push(stamp(ms) + text);
    }
  }
  const plain = lines.join("\n").trim();
  if (!valid(plain) || !title || !artist) return [];
  const via = record(x.meta.source) ? str(x.meta.source.name).replace(/\s+/g, " ").slice(0, 40) : "";
  return [{ id: "mux", provider: "LRCMux", source: via ? "LRCMux · " + via : "LRCMux",
    artist, title, album: str(x.track.album), duration: sec(x.track.duration), plain,
    synced: timed && distinct >= 3 ? stamps.join("\n") : undefined }];
}

async function querySite(p: Provider, t: Target, signal?: AbortSignal): Promise<Found[]> {
  const a = esc(t.artist), b = esc(t.title);
  if (p === "LRCLIB") {
    const j = await request(p, "/api/search?q=" + esc((t.artist + " " + t.title).trim()), signal);
    if (j === null) return [];
    if (!Array.isArray(j)) throw Error("Invalid LRCLIB response");
    return j.slice(0, 30).flatMap(lrItem);
  }
  if (!a || !b) return [];
  if (p === "LRCMux") {
    const path = "/get?artist=" + a + "&title=" + b + "&format=json&level=line" +
      (t.duration ? "&duration=" + Math.round(t.duration) : "") + (t.album ? "&album=" + esc(t.album) : "");
    const j = await request(p, path, signal);
    return j === null ? [] : muxItem(j);
  }
  const j = await request(p, "/v1/" + a + "/" + b, signal);
  if (j === null) return [];
  if (!record(j) || typeof j.lyrics !== "string") throw Error("Invalid lyrics.ovh response");
  const plain = str(j.lyrics).replace(/\n{3,}/g, "\n\n");
  return valid(plain) && plain.length >= 40 ? [{ id: "ovh", provider: p, source: p, title: t.title, artist: t.artist,
    album: "", duration: 0, plain }] : [];
}

export function timeFits(song: Target, hit: Found) {
  return !!song.duration && !!hit.duration && Math.abs(hit.duration - song.duration) <= 2.5;
}
function matches(t: Target, f: Found) {
  const artist = norm(artistOf(t.artist)), title = norm(titleOf(t.title));
  return !!artist && !!title && norm(artistOf(f.artist)) === artist && norm(titleOf(f.title)) === title;
}
function score(t: Target, hit: Found) {
  return (matches(t, hit) ? 100 : 0) + (hit.synced ? timeFits(t, hit) ? 35 : 8 : 0)
    + (timeFits(t, hit) ? 12 : 0) + (t.album && norm(t.album) === norm(hit.album) ? 4 : 0)
    - (hit.provider === "lyrics.ovh" ? 6 : 0)
    - (t.duration && hit.duration ? Math.min(20, Math.abs(hit.duration - t.duration)) : 0);
}
function ranked(t: Target, hits: Found[]) {
  const seen = new Set<string>();
  return [...hits].sort((a,b) => score(t,b) - score(t,a) || a.id.localeCompare(b.id)).filter(f => {
    if (seen.has(f.id)) return false;
    seen.add(f.id);
    return true;
  });
}

// Keep usable results on screen even if another provider times out.
export async function searchLyrics(song: Target, query: string, signal?: AbortSignal, changed?: (s: Status) => void,
  sites: readonly Provider[] = providers) {
  const target = targetFor(song, query);
  const waiting = new Set(sites.filter(p => target.title && (target.artist || p === "LRCLIB")));
  const failures: Provider[] = [], hits: Found[] = [];
  const snapshot = () => ({ hits: ranked(target, hits), waiting: [...waiting], failed: [...failures] });
  changed?.(snapshot());
  await Promise.all([...waiting].map(async p => {
    try { hits.push(...await querySite(p, target, signal)); }
    catch { failures.push(p); }
    waiting.delete(p);
    if (!signal?.aborted) changed?.(snapshot());
  }));
  return snapshot();
}

// The background search is stricter than a manual preview. Don't attach
// timestamps for an unknown length, or guess the artist from the first result.
export async function findFor(song: Target): Promise<Found | null> {
  const q = defaultQuery(song), t = targetFor(song, q);
  if (!norm(artistOf(song.artist)) || !norm(t.artist) || !norm(t.title)) return null;
  if (t.album && t.duration) {
    try {
      const exact = await request("LRCLIB", "/api/get?artist_name=" + esc(t.artist) + "&track_name=" + esc(t.title)
        + "&album_name=" + esc(t.album) + "&duration=" + Math.round(t.duration));
      if (record(exact) && exact.instrumental === true) return null;
      const f = lrItem(exact, 0)[0];
      if (f && f.synced && matches(t, f) && timeFits(t, f)) return f;
      if (f && matches(t, f) && timeFits(t, f)) {
        const mux = await querySite("LRCMux", t).catch(() => []);
        return mux.find(m => m.synced && matches(t,m) && timeFits(t,m)) ?? f;
      }
    } catch { /* search by name when the exact lookup fails */ }
    await new Promise(resolve => setTimeout(resolve, 300));
  }
  const result = await searchLyrics(song, q, undefined, undefined, ["LRCLIB","LRCMux"]);
  const best = result.hits.find(f => matches(t, f) && (!f.duration || !t.duration || Math.abs(f.duration - t.duration) <= 8));
  if (best) return timeFits(t, best) ? best : { ...best, synced: undefined };
  // The plain endpoint returns no recording metadata. Require explicit review
  // for special versions where the site might return the studio recording.
  if (!/\b(live|remix|edit|acoustic|demo|instrumental|snippet|sped up|slowed|v\d+)\b/i.test(song.title)) {
    const plain = await querySite("lyrics.ovh", t);
    if (plain.length) return plain[0];
  }
  if (result.failed.length) throw Error("Some lyric sources did not respond");
  return null;
}
