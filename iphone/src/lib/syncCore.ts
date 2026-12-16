// Favorites sync between AURA on the iPhone and AURA on the PC — the parts that don't need a phone
// (checked on a computer by test/logic.test.ts against the real PC AURA).
//
// How it works: the two apps leave each other small notes on ntfy.sh (the same free message board
// rooms use for their codes), under a name only they know. Every note is locked with a key only the
// two of them have (AES-256 + HMAC-SHA256), so ntfy.sh — or anyone else — sees only scrambled text,
// and a note that's been changed or wasn't made with the key is thrown away.
//
// Pairing: the PC shows a one-time code (10 letters, good for 10 minutes); the phone types it, says
// hello under it, and the PC asks you to Allow it. Only then does the PC send the real key, locked
// with the code. The PC's src/FavSync.cs does exactly the same as this file — keep them in step.
import { cbc } from "@noble/ciphers/aes";
import { hmac } from "@noble/hashes/hmac";
import { sha256 } from "@noble/hashes/sha256";

export type Fav = { l: 0 | 1; t: number };          // liked or not, and when that was decided (ms; 1 = "was a favorite when paired")
export type FavMap = Record<string, Fav>;
export type Item = { h: string; l: number; t: number };
export type Msg = {
  k: "hello" | "welcome" | "no" | "favs" | "bye";
  from?: string; dev?: string; id?: string; secret?: string; name?: string;
  full?: boolean; part?: number; of?: number; items?: Item[];
};

// ---- which song is which: the same title and main artist on both (ignoring case, accents,
// curly quotes and "feat." parts). Sent as a short fingerprint, never the names.
export function normText(s: string): string {
  return (s || "").toLowerCase().normalize("NFD").replace(/[\u0300-\u036f]/g, "")
    .replace(/[\u2018\u2019\u0060\u00b4]/g, "'").replace(/[\u201c\u201d]/g, '"')
    .replace(/\s+/g, " ").trim();
}
const SEPS = [",", "&", "/", ";", " feat. ", " feat ", " ft. ", " ft ", " featuring ", " with "];
export function mainArtistOf(artist: string): string {
  const a = " " + normText(artist) + " ";
  let cut = a.length;
  for (const s of SEPS) { const i = a.indexOf(s, 1); if (i > 0 && i < cut) cut = i; }
  return a.slice(0, cut).trim() || "unknown artist";
}
export function songKey(title: string, artist: string): string {
  return hex(sha256(utf8(normText(title) + "\n" + mainArtistOf(artist)))).slice(0, 16);
}

// ---- bytes
// (by hand: not every phone's JavaScript has TextDecoder)
export function utf8(s: string): Uint8Array {
  const out: number[] = [];
  for (const ch of s) {
    const c = ch.codePointAt(0)!;
    if (c < 0x80) out.push(c);
    else if (c < 0x800) out.push(0xc0 | (c >> 6), 0x80 | (c & 63));
    else if (c < 0x10000) out.push(0xe0 | (c >> 12), 0x80 | ((c >> 6) & 63), 0x80 | (c & 63));
    else out.push(0xf0 | (c >> 18), 0x80 | ((c >> 12) & 63), 0x80 | ((c >> 6) & 63), 0x80 | (c & 63));
  }
  return Uint8Array.from(out);
}
export function fromUtf8(b: Uint8Array): string {
  let s = "";
  for (let i = 0; i < b.length;) {
    const x = b[i];
    let c: number;
    if (x < 0x80) { c = x; i += 1; }
    else if (x < 0xe0) { c = ((x & 31) << 6) | (b[i + 1] & 63); i += 2; }
    else if (x < 0xf0) { c = ((x & 15) << 12) | ((b[i + 1] & 63) << 6) | (b[i + 2] & 63); i += 3; }
    else { c = ((x & 7) << 18) | ((b[i + 1] & 63) << 12) | ((b[i + 2] & 63) << 6) | (b[i + 3] & 63); i += 4; }
    s += String.fromCodePoint(c);
  }
  return s;
}
export const hex = (b: Uint8Array) => Array.from(b, (x) => x.toString(16).padStart(2, "0")).join("");
const B64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
export function b64(b: Uint8Array): string {
  let s = "";
  for (let i = 0; i < b.length; i += 3) {
    const n = (b[i] << 16) | ((b[i + 1] ?? 0) << 8) | (b[i + 2] ?? 0);
    s += B64[(n >> 18) & 63] + B64[(n >> 12) & 63] + (i + 1 < b.length ? B64[(n >> 6) & 63] : "=") + (i + 2 < b.length ? B64[n & 63] : "=");
  }
  return s;
}
export function unb64(s: string): Uint8Array {
  const clean = s.replace(/[^A-Za-z0-9+/]/g, "");
  const out = new Uint8Array(Math.floor((clean.length * 3) / 4));
  let o = 0;
  for (let i = 0; i < clean.length; i += 4) {
    const n = (B64.indexOf(clean[i]) << 18) | (B64.indexOf(clean[i + 1]) << 12) | ((B64.indexOf(clean[i + 2] ?? "A") & 63) << 6) | (B64.indexOf(clean[i + 3] ?? "A") & 63);
    if (o < out.length) out[o++] = (n >> 16) & 255;
    if (o < out.length) out[o++] = (n >> 8) & 255;
    if (o < out.length) out[o++] = n & 255;
  }
  return out;
}
function same(a: Uint8Array, b: Uint8Array) { if (a.length !== b.length) return false; let d = 0; for (let i = 0; i < a.length; i++) d |= a[i] ^ b[i]; return d === 0; }

// ---- locking notes
const derive = (secret: Uint8Array, label: string) => hmac(sha256, secret, utf8(label));
export const topicOf = (secret: Uint8Array) => "aura-sync-" + hex(derive(secret, "aura sync topic")).slice(0, 32);

export function seal(secret: Uint8Array, msg: Msg, random: (n: number) => Uint8Array): string {
  const iv = random(16);
  const ct = cbc(derive(secret, "aura sync enc"), iv).encrypt(utf8(JSON.stringify(msg)));
  const body = new Uint8Array(16 + ct.length); body.set(iv); body.set(ct, 16);
  const tag = hmac(sha256, derive(secret, "aura sync mac"), concat(utf8("v1"), body));
  return "v1." + b64(concat(body, tag));
}

export function open(secret: Uint8Array, text: string): Msg | null {
  try {
    if (!text.startsWith("v1.")) return null;
    const all = unb64(text.slice(3));
    if (all.length < 16 + 16 + 32) return null;
    const body = all.slice(0, all.length - 32), tag = all.slice(all.length - 32);
    if (!same(tag, hmac(sha256, derive(secret, "aura sync mac"), concat(utf8("v1"), body)))) return null;
    const pt = cbc(derive(secret, "aura sync enc"), body.slice(0, 16)).decrypt(body.slice(16));
    const m = JSON.parse(fromUtf8(pt));
    return m && typeof m.k === "string" ? (m as Msg) : null;
  } catch { return null; }
}
function concat(a: Uint8Array, b: Uint8Array) { const o = new Uint8Array(a.length + b.length); o.set(a); o.set(b, a.length); return o; }

// ---- the pairing code: 10 letters/numbers with no look-alikes (no 0/O, 1/I/L)
export const CODE_ABC = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
export function normalizeCode(text: string): string | null {
  const t = (text || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
  return t.length === 10 && [...t].every((c) => CODE_ABC.includes(c)) ? t : null;
}
export const showCode = (c: string) => `${c.slice(0, 4)}-${c.slice(4, 8)}-${c.slice(8)}`;
export const pairSecret = (code: string) => sha256(utf8("aura pair v1|" + code));

// ---- merging what the other side says into what this side knows. Newer decisions win; when two
// are equally new, liked wins (so pairing two libraries keeps every favorite from both).
export function newer(a: Fav | undefined, l: number, t: number): boolean {
  if (!a) return true;
  return t > a.t || (t === a.t && l === 1 && a.l === 0);
}
export function merge(map: FavMap, items: Item[]): string[] {
  const changed: string[] = [];
  for (const it of items) {
    if (typeof it?.h !== "string" || it.h.length !== 16 || typeof it.t !== "number") continue;
    const l = it.l ? 1 : 0;
    if (newer(map[it.h], l, it.t)) { map[it.h] = { l, t: it.t }; changed.push(it.h); }
  }
  return changed;
}

// notes are kept short (ntfy.sh takes up to 4 KB): the list is sent in parts
export const PER_NOTE = 55;
export function parts(items: Item[]): Item[][] {
  const out: Item[][] = [];
  for (let i = 0; i < items.length; i += PER_NOTE) out.push(items.slice(i, i + PER_NOTE));
  return out.length ? out : [[]];
}

// ---- talking to ntfy.sh
export type Note = { id: string; message: string };
export async function readNotes(server: string, topic: string, since: string, f: typeof fetch = fetch): Promise<Note[]> {
  const r = await f(`${server}/${topic}/json?poll=1&since=${encodeURIComponent(since)}`);
  if (!r.ok) throw new Error(`the message board said ${r.status}`);
  const out: Note[] = [];
  for (const line of (await r.text()).split("\n")) {
    if (!line.trim()) continue;
    try { const m = JSON.parse(line); if (m.event === "message" && typeof m.message === "string") out.push({ id: String(m.id), message: m.message }); } catch {}
  }
  return out;
}
export async function leaveNote(server: string, topic: string, text: string, f: typeof fetch = fetch): Promise<void> {
  const r = await f(`${server}/${topic}`, { method: "POST", body: text, headers: { "Content-Type": "text/plain", Cache: "yes" } });
  if (!r.ok) throw new Error(`the message board said ${r.status}`);
}

// ---- the phone's side, with what it needs from the phone handed in (so it runs on a computer too)
export type SyncState = {
  secret?: string;          // base64; kept in the phone's secure storage, not here
  me: string;               // this phone's random id
  peer?: string;            // the PC's name
  since: string;            // the last note read ("12h" before the first)
  map: FavMap;
  lastFull: number;
  lastSync: number;
  dirty: string[];          // keys changed here, not sent yet
};
export type Host = {
  server: string;
  fetch: typeof fetch;
  random: (n: number) => Uint8Array;
  now: () => number;
  deviceName: string;
  // this phone's favorites by fingerprint (true = favorite)
  favorites: () => Map<string, boolean>;
  // make every song with this fingerprint a favorite or not (songs not on the phone: nothing to do)
  apply: (changes: { h: string; l: boolean }[]) => void;
  // what to keep in normal storage (never the key)…
  save: (s: Omit<SyncState, "secret">) => void;
  // …and the key, for the phone's secure storage (null: forget it)
  saveSecret: (secret: string | null) => void;
};

export const FULL_EVERY = 6 * 3600 * 1000;

export class PhoneSync {
  st: SyncState;
  host: Host;
  constructor(host: Host, st?: SyncState) {
    this.host = host;
    this.st = st ?? { me: hex(host.random(8)), since: "12h", map: {}, lastFull: 0, lastSync: 0, dirty: [] };
  }
  get paired() { return !!this.st.secret; }
  private keep() { const { secret, ...rest } = this.st; void secret; this.host.save(rest); }
  private key() { return unb64(this.st.secret!); }

  // a heart changed here (not by sync)
  local(h: string, liked: boolean) {
    this.st.map[h] = { l: liked ? 1 : 0, t: this.host.now() };
    if (!this.st.dirty.includes(h)) this.st.dirty.push(h);
    this.keep();
  }

  // favorites already here when pairing count as liked "long ago", so both libraries' favorites add up
  seed() {
    for (const [h, fav] of this.host.favorites()) if (fav && !this.st.map[h]) this.st.map[h] = { l: 1, t: 1 };
  }

  // hearts for songs that weren't here before (added later): put them on now
  catchUp() {
    const favs = this.host.favorites(), changes: { h: string; l: boolean }[] = [];
    for (const [h, f] of Object.entries(this.st.map)) {
      const here = favs.get(h);
      if (here === undefined) continue;
      if (here !== (f.l === 1) && f.t > 1) changes.push({ h, l: f.l === 1 });
      else if (!here && f.l === 1) changes.push({ h, l: true });
    }
    if (changes.length) this.host.apply(changes);
  }

  async sync(): Promise<{ got: number; sent: number }> {
    if (!this.paired) return { got: 0, sent: 0 };
    const secret = this.key(), topic = topicOf(secret);
    const notes = await readNotes(this.host.server, topic, this.st.since, this.host.fetch);
    const changed = new Set<string>();
    for (const n of notes) {
      this.st.since = n.id;
      const m = open(secret, n.message);
      if (!m || m.from === this.st.me) continue;
      if (m.k === "favs" && Array.isArray(m.items)) for (const h of merge(this.st.map, m.items)) changed.add(h);
      if (m.name) this.st.peer = m.name;
    }
    if (changed.size) {
      const favs = this.host.favorites();
      this.host.apply([...changed].filter((h) => favs.has(h)).map((h) => ({ h, l: this.st.map[h].l === 1 })));
    }
    let sent = 0;
    const full = this.host.now() - this.st.lastFull > FULL_EVERY;
    const keys = full ? Object.keys(this.st.map) : this.st.dirty;
    if (full || keys.length) {
      const items = keys.filter((h) => this.st.map[h]).map((h) => ({ h, l: this.st.map[h].l, t: this.st.map[h].t }));
      const ps = parts(items);
      for (let i = 0; i < ps.length; i++) {
        await leaveNote(this.host.server, topic, seal(secret, { k: "favs", from: this.st.me, name: this.host.deviceName, full, part: i, of: ps.length, items: ps[i] }, this.host.random), this.host.fetch);
        sent += ps[i].length;
      }
      if (full) this.st.lastFull = this.host.now();
      this.st.dirty = [];
    }
    this.st.lastSync = this.host.now();
    this.keep();
    return { got: changed.size, sent };
  }

  // ---- pairing, from the phone: say hello under the code, then wait for the PC's answer
  async pairHello(code: string): Promise<void> {
    const ps = pairSecret(code);
    await leaveNote(this.host.server, topicOf(ps), seal(ps, { k: "hello", dev: this.host.deviceName, id: this.st.me }, this.host.random), this.host.fetch);
  }
  // "waiting" until the PC answers; "yes" (paired) or "no" (you clicked Don't allow)
  async pairAnswer(code: string): Promise<"waiting" | "yes" | "no"> {
    const ps = pairSecret(code);
    const notes = await readNotes(this.host.server, topicOf(ps), "10m", this.host.fetch);
    for (const n of notes) {
      const m = open(ps, n.message);
      if (!m || (m.id && m.id !== this.st.me)) continue;
      if (m.k === "no") return "no";
      if (m.k === "welcome" && m.secret && unb64(m.secret).length === 32) {
        this.st = { me: this.st.me, secret: m.secret, peer: m.name, since: "12h", map: {}, lastFull: 0, lastSync: 0, dirty: [] };
        this.seed();
        this.host.saveSecret(m.secret);
        this.keep();
        return "yes";
      }
    }
    return "waiting";
  }

  async unpair(): Promise<void> {
    if (this.paired) { try { await leaveNote(this.host.server, topicOf(this.key()), seal(this.key(), { k: "bye", from: this.st.me }, this.host.random), this.host.fetch); } catch {} }
    this.st = { me: this.st.me, since: "12h", map: {}, lastFull: 0, lastSync: 0, dirty: [] };
    this.host.saveSecret(null);
    this.keep();
  }
}
