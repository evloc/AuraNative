// Songs your PC sends to this phone ("Send to iPhone" in AURA on the PC). The PC says which songs and
// where to get them (a locked note, see syncCore.ts); the songs come straight from the PC — over your
// home Wi-Fi when you're there, otherwise over the internet. Each file is checked against the
// fingerprint the PC sent before it's added, so nothing else can be slipped in.
import * as Crypto from "expo-crypto";
import { Directory, File, Paths } from "expo-file-system";
import { useSyncExternalStore } from "react";

import { importFiles } from "./importer";
import { say } from "./jobs";
import { getState } from "./store";
import { fileExists } from "./files";
import { Offer } from "./syncCore";

export type Incoming = Offer & { state: "new" | "getting" | "done" | "dismissed"; got: number; failed: number; via?: "wifi" | "internet"; error?: string };
let offers: Incoming[] = [];
const ls = new Set<() => void>();
function set(o: Incoming[]) { offers = o; ls.forEach((l) => l()); }
const patch = (id: string, p: Partial<Incoming>) => set(offers.map((o) => (o.id === id ? { ...o, ...p } : o)));
export const useOffers = () => useSyncExternalStore((l) => { ls.add(l); return () => { ls.delete(l); }; }, () => offers, () => offers);
export const getOffers = () => offers;

let tell: ((id: string, done: string[], failed: string[]) => void) | null = null;
export function onAnswer(f: (id: string, done: string[], failed: string[]) => void) { tell = f; }

export function offered(o: Offer) {
  if (offers.some((x) => x.id === o.id)) return;
  // songs already on the phone are left out
  const here = new Set(getState().songs.filter((s) => s.fileDigest && fileExists(s.uri)).map((s) => s.fileDigest));
  const songs = o.songs.filter((s) => !s.sha || !here.has(s.sha));
  if (!songs.length) { tell?.(o.id, o.songs.map((s) => s.f), []); return; }
  set([...offers, { ...o, songs, state: "new", got: 0, failed: 0 }]);
  say(`${o.fromName} sent ${songs.length === 1 ? `"${songs[0].title}"` : `${songs.length} songs`} — open More to get ${songs.length === 1 ? "it" : "them"}`);
}

export const dismiss = (id: string) => patch(id, { state: "dismissed" });

async function reachable(base: string, token: string, ms: number): Promise<boolean> {
  const ac = new AbortController();
  const t = setTimeout(() => ac.abort(), ms);
  try { const r = await fetch(`${base}/ping?t=${token}`, { signal: ac.signal }); return r.ok && (await r.text()).trim() === "aura"; }
  catch { return false; }
  finally { clearTimeout(t); }
}

export async function download(id: string) {
  const o = offers.find((x) => x.id === id);
  if (!o || o.state === "getting") return;
  patch(id, { state: "getting", got: 0, failed: 0, error: undefined });
  // the PC on this Wi-Fi first; the internet if it isn't
  let base: string | null = null, via: "wifi" | "internet" = "wifi";
  for (const lan of o.lan) if (await reachable(lan, o.token, 2500)) { base = lan; break; }
  if (!base && o.net && (await reachable(o.net, o.token, 15000))) { base = o.net; via = "internet"; }
  if (!base) { patch(id, { state: "new", error: "Couldn't reach your PC. Make sure AURA is open on it, then try again." }); return; }
  patch(id, { via });
  const dir = new Directory(Paths.cache, "from-pc");
  try { if (!dir.exists) dir.create(); } catch {}
  const done: string[] = [], failed: string[] = [], files: { uri: string; name: string; token: string }[] = [];
  for (const s of o.songs) {
    try {
      const name = (s.name || `${s.title}.${s.ext}`).replace(/[\\/:*?"<>|]/g, "_");
      const dest = new File(dir, Crypto.randomUUID() + "." + name.split(".").pop());
      const f = await File.downloadFileAsync(`${base}/f/${o.token}/${s.f}`, dest);
      const sum = await f.digest("SHA-256");
      if (sum !== s.sha) { try { f.delete(); } catch {} throw new Error("the file didn't match what the PC sent"); }
      files.push({ uri: f.uri, name, token: s.f });
      patch(id, { got: files.length });
    } catch (e) {
      console.warn("AURA couldn't get", s.title, e);
      failed.push(s.f);
      patch(id, { failed: failed.length });
    }
  }
  if (files.length) {
    const accepted = await importFiles(files).catch(() => new Set<string>());
    for (const file of files) (accepted.has(file.uri) ? done : failed).push(file.token);
  }
  tell?.(id, done, failed);
  patch(id, { got: done.length, failed: failed.length, state: failed.length ? "new" : "done", error: failed.length ? "Some songs could not be saved. Check storage and try again." : undefined });
  say(failed.length ? `Got ${done.length} of ${o.songs.length} songs from ${o.fromName}` : `Got ${done.length === 1 ? "the song" : `all ${done.length} songs`} from ${o.fromName}`);
}
