// AURA sync between your devices (the iPhone and the PC, or several of each) — the parts that don't
// need a phone, checked on a computer by test/logic.test.ts and against the real PC AURA by
// test/favsync.test.ts. The PC's src/FavSync.cs does exactly the same — keep them in step.
//
// How it works: the apps leave each other small notes on ntfy.sh (the free message board rooms use
// for their codes), under a name only they know. Every note is locked with a key only your devices
// have (AES-256 + HMAC-SHA256), so ntfy.sh — or anyone else — sees only scrambled text, and a note
// that's been changed or wasn't made with the key is thrown away.
//
// The key comes from your AURA name and password (sign in with the same on every device; worked out
// slowly on purpose, so guessing passwords is slow too), or from pairing with a code (1.0.5's way).
// What's synced: favorites, play counts (per device, added up), playlists and smart playlists.
// The PC can also offer songs to a phone; the songs themselves come straight from the PC.
import { cbc } from "@noble/ciphers/aes";
import { hmac } from "@noble/hashes/hmac";
import { pbkdf2Async } from "@noble/hashes/pbkdf2";
import { sha256 } from "@noble/hashes/sha256";
import type { LyricTransfer } from "./lyricSync";

export type Fav = { l: 0 | 1; t: number };          // liked or not, and when that was decided (ms; 1 = "was a favorite when paired")
export type FavMap = Record<string, Fav>;
export type Item = { h: string; l: number; t: number };
// a play counter: song h, month m ("2026-12", or "" for all time), n plays, last played t;
// the all-time one also carries the song's title, artist and length (for stats on other devices)
export type PlayItem = { h: string; m: string; n: number; t: number; ti?: string; ar?: string; d?: number };
export type Rule = { f: string; o: string; v: string };
export type SmartDef = { any: boolean; sort: string; limit: number; rules: Rule[] };
// a playlist (or a smart playlist, with smart set): its songs by fingerprint, in order
export type ListItem = { id: string; name: string; keys: string[]; t: number; del?: number; smart?: SmartDef; adopt?: string };
export type OfferSong = { f: string; h: string; name: string; title: string; artist: string; album?: string; size: number; sha: string; ext: string };
export type Offer = { id: string; from: string; fromName: string; songs: OfferSong[]; lan: string[]; net?: string; token: string; t: number };
export type Msg = {
  k: "hello" | "welcome" | "no" | "favs" | "bye" | "plays" | "lists" | "ask" | "offer" | "got" | "lyrics";
  lyrics?: LyricTransfer;
  from?: string; dev?: string; id?: string; secret?: string; name?: string; kind?: string; to?: string;
  full?: boolean; part?: number; of?: number; items?: Item[];
  plays?: PlayItem[]; lists?: ListItem[];
  offer?: { id: string; songs: OfferSong[]; lan: string[]; net?: string; token: string };
  done?: string[]; failed?: string[];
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

// ---- bytes (by hand: not every phone's JavaScript has TextDecoder)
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
function concat(a: Uint8Array, b: Uint8Array) { const o = new Uint8Array(a.length + b.length); o.set(a); o.set(b, a.length); return o; }
export const shortHash = (s: string) => hex(sha256(utf8(s))).slice(0, 16);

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

// ntfy.sh takes notes up to 4 KB: a longer locked note goes in parts ("p1.<id>.<i>.<n>.<piece>"),
// put back together before it's opened (so the lock covers the whole thing)
export const MAX_NOTE = 3800;
export function split(sealed: string, random: (n: number) => Uint8Array): string[] {
  if (sealed.length <= MAX_NOTE) return [sealed];
  const id = hex(random(6)), size = MAX_NOTE - 40, n = Math.ceil(sealed.length / size), out: string[] = [];
  for (let i = 0; i < n; i++) out.push(`p1.${id}.${i}.${n}.${sealed.slice(i * size, (i + 1) * size)}`);
  return out;
}
export class Assembler {
  private parts = new Map<string, { n: number; got: Map<number, string>; at: number }>();
  // a whole locked note, once all its parts are in (null until then, or for anything else)
  add(text: string, now: number): string | null {
    if (text.startsWith("v1.")) return text;
    const m = /^p1\.([0-9a-f]{12})\.(\d+)\.(\d+)\.([\s\S]*)$/.exec(text);
    if (!m) return null;
    const [, id, is, ns, piece] = m, i = +is, n = +ns;
    if (n < 2 || n > 200 || i >= n) return null;
    for (const [k, v] of this.parts) if (now - v.at > 3600000) this.parts.delete(k);
    const p = this.parts.get(id) ?? { n, got: new Map<number, string>(), at: now };
    if (p.n !== n) return null;
    p.got.set(i, piece);
    this.parts.set(id, p);
    if (p.got.size < n) return null;
    this.parts.delete(id);
    return Array.from({ length: n }, (_, k) => p.got.get(k) ?? "").join("");
  }
}

// ---- signing in: your AURA name and password make the key (the same on every device)
export const ITERATIONS = 100000;
export const accountName = (s: string) => (s || "").trim().toLowerCase().replace(/\s+/g, " ");
export function accountProblem(name: string, password: string): string | null {
  if (accountName(name).length < 3) return "Pick a name with at least 3 letters";
  if ((password || "").length < 8) return "The password needs at least 8 characters";
  return null;
}
export const accountKey = (name: string, password: string) =>
  pbkdf2Async(sha256, utf8(password), utf8("aura account v1|" + accountName(name)), { c: ITERATIONS, dkLen: 32 });

// ---- the pairing code (1.0.5's way): 10 letters/numbers with no look-alikes (no 0/O, 1/I/L)
export const CODE_ABC = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
export function normalizeCode(text: string): string | null {
  const t = (text || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
  return t.length === 10 && [...t].every((c) => CODE_ABC.includes(c)) ? t : null;
}
export const showCode = (c: string) => `${c.slice(0, 4)}-${c.slice(4, 8)}-${c.slice(8)}`;
export const pairSecret = (code: string) => sha256(utf8("aura pair v1|" + code));

// ---- favorites: newer decisions win; when two are equally new, liked wins (so signing in two
// libraries keeps every favorite from both)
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

// favorites go 55 to a note (1.0.5 and PC 0.5.14 read only whole notes)
export const PER_NOTE = 55;
export function parts<T>(items: T[], per = PER_NOTE): T[][] {
  const out: T[][] = [];
  for (let i = 0; i < items.length; i += per) out.push(items.slice(i, i + per));
  return out.length ? out : [[]];
}

// a playlist's fingerprint list after you change it here: the songs you see, in your order, plus
// the ones this device doesn't have (kept, so syncing never drops them)
export function keepHidden(stored: string[], visible: string[], here: Set<string>): string[] {
  const shownBefore = stored.filter((h) => here.has(h));
  if (shownBefore.length === visible.length && shownBefore.every((h, i) => h === visible[i])) return stored;
  const hidden = stored.filter((h) => !here.has(h) && !visible.includes(h));
  return [...visible, ...hidden];
}
export const listHash = (l: { name: string; keys: string[]; smart?: SmartDef }) => shortHash(JSON.stringify([l.name, l.keys, l.smart ?? null]));
export const monthOf = (ms: number) => { const d = new Date(ms); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}`; };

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

// ---- this device's side, with what it needs from the device handed in (so it runs on a computer too)
export type Peer = { name: string; kind: string; seen: number };
export type SyncState = {
  secret?: string;          // base64; kept in the phone's secure storage, not here
  account?: string;         // the AURA name signed in with ("" or missing: paired with a code)
  me: string;               // this device's random id
  peer?: string;            // a name to show for the other device(s)
  peers?: Record<string, Peer>;
  since: string;            // the last note read ("12h" before the first)
  map: FavMap;
  lastFull: number;
  lastSync: number;
  dirty: string[];          // favorites changed here, not sent yet
  remote?: Record<string, Record<string, { n: number; t: number }>>;   // other devices' play counters: device → "h|m"
  names?: Record<string, { ti: string; ar: string; d: number }>;       // songs' names from other devices (for stats)
  sentPlays?: Record<string, number>;   // this device's counters as last sent ("h|m" → n)
  lastPlays?: number;
  lists?: Record<string, { t: number; hash: string; del?: number }>;  // every playlist's newest version known
  seedLists?: boolean;      // just signed in: this device's playlists count as "from before" (t = 1)
  lastAsk?: number;
};
export type Host = {
  server: string;
  fetch: typeof fetch;
  random: (n: number) => Uint8Array;
  now: () => number;
  deviceName: string;
  kind?: string;            // "iphone" or "pc"
  // this device's favorites by fingerprint (true = favorite)
  favorites: () => Map<string, boolean>;
  // make every song with this fingerprint a favorite or not (songs not here: nothing to do)
  apply: (changes: { h: string; l: boolean }[]) => void;
  // what to keep in normal storage (never the key)…
  save: (s: Omit<SyncState, "secret">) => void;
  // …and the key, for the device's secure storage (null: forget it)
  saveSecret: (secret: string | null) => void;
  // this device's own play counters (from what was played here)
  plays?: () => PlayItem[];
  // other devices' plays, added up, for songs whose total changed
  applyPlays?: (totals: { h: string; n: number; t: number }[]) => void;
  // this device's playlists and smart playlists (each with a lasting id)
  lists?: () => ListItem[];
  // newer versions from other devices: make, change or (del) remove them here
  applyLists?: (lists: ListItem[]) => void;
  // the PC offered songs to this device
  onOffer?: (o: Offer) => void;
  onLyrics?: (device: string, item: LyricTransfer) => void;
  onGot?: (from: string, id: string, done: string[], failed: string[]) => void;
};

export const FULL_EVERY = 11 * 3600 * 1000;      // a full catch-up note (ntfy.sh keeps notes 12 hours)
export const PLAYS_EVERY = 10 * 60 * 1000;       // plays are sent in batches
export const ASK_EVERY = 30 * 60 * 1000;
const fresh = (me: string): SyncState => ({ me, since: "12h", map: {}, lastFull: 0, lastSync: 0, dirty: [], peers: {}, remote: {}, names: {}, sentPlays: {}, lastPlays: 0, lists: {}, lastAsk: 0 });

export class PhoneSync {
  st: SyncState;
  host: Host;
  private asm = new Assembler();
  private pendingFull = false;
  private askedThisRun = false;
  constructor(host: Host, st?: SyncState) {
    this.host = host;
    this.st = { ...fresh(hex(host.random(8))), ...(st ?? {}) };
    for (const k of ["peers", "remote", "names", "sentPlays", "lists"] as const) if (!this.st[k]) (this.st as Record<string, unknown>)[k] = {};
  }
  get paired() { return !!this.st.secret; }
  get account() { return this.st.account || ""; }
  get peers(): Peer[] { return Object.values(this.st.peers ?? {}).sort((a, b) => b.seen - a.seen); }
  private key() { return unb64(this.st.secret!); }
  private keep() { const { secret, ...rest } = this.st; void secret; this.host.save(rest); }

  // a heart changed here (not by sync)
  local(h: string, liked: boolean) {
    this.st.map[h] = { l: liked ? 1 : 0, t: this.host.now() };
    if (!this.st.dirty.includes(h)) this.st.dirty.push(h);
    this.keep();
  }

  // favorites already here when joining count as liked "long ago", so both libraries' favorites add up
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
    if (this.host.applyPlays) this.host.applyPlays(this.remoteTotals());
  }

  // other devices' play counts, added up (for these songs, or all)
  remoteTotals(keys?: Iterable<string>): { h: string; n: number; t: number }[] {
    const want = keys ? new Set(keys) : null, tot = new Map<string, { n: number; t: number }>();
    for (const [dev, cs] of Object.entries(this.st.remote ?? {})) {
      if (dev === this.st.me) continue;
      for (const [hm, c] of Object.entries(cs)) {
        const [h, m] = hm.split("|");
        if (m !== "" || (want && !want.has(h))) continue;
        const x = tot.get(h) ?? { n: 0, t: 0 };
        x.n += c.n; x.t = Math.max(x.t, c.t);
        tot.set(h, x);
      }
    }
    if (want) for (const h of want) if (!tot.has(h)) tot.set(h, { n: 0, t: 0 });
    return [...tot].map(([h, x]) => ({ h, ...x }));
  }

  // plays by month on other devices (for stats): h → month → n
  remoteMonths(): Map<string, Map<string, number>> {
    const out = new Map<string, Map<string, number>>();
    for (const [dev, cs] of Object.entries(this.st.remote ?? {})) {
      if (dev === this.st.me) continue;
      for (const [hm, c] of Object.entries(cs)) {
        const [h, m] = hm.split("|");
        if (!m) continue;
        const mm = out.get(h) ?? new Map<string, number>();
        mm.set(m, (mm.get(m) ?? 0) + c.n);
        out.set(h, mm);
      }
    }
    return out;
  }

  private async send(topic: string, secret: Uint8Array, m: Msg) {
    for (const p of split(seal(secret, { ...m, from: this.st.me, name: this.host.deviceName, kind: this.host.kind ?? "iphone" }, this.host.random), this.host.random))
      await leaveNote(this.host.server, topic, p, this.host.fetch);
  }
  async tell(m: Msg) { if (this.paired) { const s = this.key(); await this.send(topicOf(s), s, m); } }

  // what this device's playlists look like now; changes since last time get a new time and are sent
  private localLists(now: number): string[] {
    if (!this.host.lists) return [];
    const lists = this.st.lists!, cur = this.host.lists(), changed: string[] = [], seen = new Set<string>();
    for (const l of cur) {
      seen.add(l.id);
      const hash = listHash(l), known = lists[l.id];
      if (!known || known.del || known.hash !== hash) {
        lists[l.id] = { t: this.st.seedLists && !known ? 1 : now, hash };
        changed.push(l.id);
      }
    }
    for (const [id, k] of Object.entries(lists)) if (!k.del && !seen.has(id)) { lists[id] = { t: now, hash: "", del: 1 }; changed.push(id); }
    this.st.seedLists = false;
    return changed;
  }

  async sync(): Promise<{ got: number; sent: number }> {
    if (!this.paired) return { got: 0, sent: 0 };
    const secret = this.key(), topic = topicOf(secret), now = this.host.now();
    const session = this.st;
    const notes = await readNotes(this.host.server, topic, this.st.since, this.host.fetch);
    if (this.st !== session) return { got: 0, sent: 0 };
    const favChanged = new Set<string>(), playChanged = new Set<string>(), incoming: ListItem[] = [];
    // this device's playlists before applying anyone else's (so changes made here are noticed)
    let listsDirty = this.localLists(now);
    for (const n of notes) {
      this.st.since = n.id;
      const whole = this.asm.add(n.message, now);
      const m = whole ? open(secret, whole) : null;
      if (!m || m.from === this.st.me) continue;
      if (m.from && m.name) this.st.peers![m.from] = { name: m.name, kind: m.kind ?? "pc", seen: now };
      if (m.name) this.st.peer = m.name;
      if (m.k === "favs" && Array.isArray(m.items)) for (const h of merge(this.st.map, m.items)) favChanged.add(h);
      else if (m.k === "plays" && m.from && Array.isArray(m.plays)) {
        const r = (this.st.remote![m.from] ??= {});
        for (const p of m.plays) {
          if (typeof p?.h !== "string" || typeof p.n !== "number") continue;
          const k = p.h + "|" + (p.m || "");
          if (!r[k] || p.n > r[k].n || (p.n === r[k].n && p.t > r[k].t)) { r[k] = { n: p.n, t: p.t || 0 }; if (!p.m) playChanged.add(p.h); }
          if (!p.m && p.ti) this.st.names![p.h] = { ti: p.ti, ar: p.ar ?? "", d: p.d ?? 0 };
        }
      } else if (m.k === "lists" && Array.isArray(m.lists)) {
        for (const l of m.lists) {
          if (typeof l?.id !== "string" || typeof l.t !== "number") continue;
          const known = this.st.lists![l.id];
          if (known && !(l.t > known.t)) continue;
          // the same playlist made separately on each device before signing in: put them together
          if (!known && !l.del && this.host.lists) {
            const twin = this.host.lists().find((x) => x.id !== l.id && !!x.smart === !!l.smart && normText(x.name) === normText(l.name) && (this.st.lists![x.id]?.t ?? 1) <= 1);
            // both devices see the other's copy at about the same time: the smaller id stays, so they
            // don't swap ids (and end up with two). The other device merges into ours and sends it back.
            if (twin && l.id > twin.id) { this.st.lists![l.id] = { t: l.t, hash: "", del: 1 }; continue; }
            if (twin) { delete this.st.lists![twin.id]; listsDirty = listsDirty.filter((x) => x !== twin.id); l.adopt = twin.id; }
          }
          this.st.lists![l.id] = { t: l.t, hash: l.del ? "" : listHash(l), del: l.del ? 1 : undefined };
          incoming.push(l);
        }
      } else if (m.k === "ask") this.pendingFull = true;
      else if (m.k === "lyrics" && m.from && m.lyrics) this.host.onLyrics?.(m.name || "Another device", m.lyrics);
      else if (m.k === "offer" && m.offer && m.to === this.st.me && this.host.onOffer)
        this.host.onOffer({ ...m.offer, from: m.from ?? "", fromName: m.name ?? "your PC", t: now });
      else if (m.k === "got" && this.host.onGot && m.id) this.host.onGot(m.from ?? "", m.id, m.done ?? [], m.failed ?? []);
      else if (m.k === "bye" && m.from) delete this.st.peers![m.from];
    }
    if (favChanged.size) {
      const favs = this.host.favorites();
      this.host.apply([...favChanged].filter((h) => favs.has(h)).map((h) => ({ h, l: this.st.map[h].l === 1 })));
    }
    if (playChanged.size && this.host.applyPlays) this.host.applyPlays(this.remoteTotals(playChanged));
    if (incoming.length && this.host.applyLists) {
      this.host.applyLists(incoming);
      // a merged twin now differs from what came in: it's sent back as the newest version
      for (const l of incoming) if (l.adopt) {
        const cur = this.host.lists!().find((x) => x.id === l.id);
        if (cur && listHash(cur) !== this.st.lists![l.id].hash) { this.st.lists![l.id] = { t: now, hash: listHash(cur) }; listsDirty.push(l.id); }
      }
    }

    let sent = 0;
    const full = this.pendingFull || now - this.st.lastFull > FULL_EVERY;
    // just started or signed in: ask the others for everything they know (they answer with a full catch-up)
    if (!this.askedThisRun && now - (this.st.lastAsk ?? 0) > ASK_EVERY) { await this.send(topic, secret, { k: "ask" }); this.st.lastAsk = now; }
    this.askedThisRun = true;
    // favorites (in whole notes of 55, readable by 1.0.5 and PC 0.5.14 too)
    const fkeys = full ? Object.keys(this.st.map) : this.st.dirty;
    if (full || fkeys.length) {
      const items = fkeys.filter((h) => this.st.map[h]).map((h) => ({ h, l: this.st.map[h].l, t: this.st.map[h].t }));
      const ps = parts(items);
      for (let i = 0; i < ps.length; i++) { await this.send(topic, secret, { k: "favs", full, part: i, of: ps.length, items: ps[i] }); sent += ps[i].length; }
      this.st.dirty = [];
    }
    // plays: what changed, every 10 minutes at most (everything on a full catch-up)
    if (this.host.plays && (full || now - (this.st.lastPlays ?? 0) > PLAYS_EVERY)) {
      const mine = this.host.plays(), sp = this.st.sentPlays!;
      const out = full ? mine : mine.filter((p) => sp[p.h + "|" + p.m] !== p.n);
      if (out.length) {
        for (const chunk of parts(out, 400)) await this.send(topic, secret, { k: "plays", full, plays: chunk });
        for (const p of out) sp[p.h + "|" + p.m] = p.n;
        sent += out.length;
      }
      this.st.lastPlays = now;
    }
    // playlists: the changed ones (every one, removed ones too, on a full catch-up)
    if (this.host.lists) {
      const ids = full ? Object.keys(this.st.lists!) : [...new Set(listsDirty)];
      if (ids.length) {
        const cur = new Map(this.host.lists().map((l) => [l.id, l]));
        const out: ListItem[] = [];
        for (const id of ids) {
          const k = this.st.lists![id];
          if (!k) continue;
          if (k.del) { if (now - k.t < 30 * 86400000 || !full) out.push({ id, name: "", keys: [], t: k.t, del: 1 }); continue; }
          const l = cur.get(id);
          if (l) out.push({ ...l, t: k.t, adopt: undefined });
        }
        for (const chunk of parts(out, 25)) if (chunk.length) await this.send(topic, secret, { k: "lists", full, lists: chunk });
        sent += out.length;
      }
    }
    if (full) { this.st.lastFull = now; this.pendingFull = false; }
    this.st.lastSync = now;
    this.keep();
    return { got: favChanged.size + playChanged.size + incoming.length, sent };
  }

  // ---- signing in with an AURA name and password (works for any number of devices)
  async signIn(name: string, password: string): Promise<void> {
    const key = await accountKey(name, password);
    this.st = { ...fresh(this.st.me), secret: b64(key), account: accountName(name), seedLists: true };
    this.seed();
    this.host.saveSecret(this.st.secret!);
    this.keep();
  }

  // ---- pairing with a code, from the phone: say hello under the code, then wait for the PC's answer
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
        this.st = { ...fresh(this.st.me), secret: m.secret, peer: m.name, seedLists: true };
        this.seed();
        this.host.saveSecret(m.secret);
        this.keep();
        return "yes";
      }
    }
    return "waiting";
  }

  async unpair(): Promise<void> {
    if (this.paired) { try { const s = this.key(); await this.send(topicOf(s), s, { k: "bye" }); } catch {} }
    this.st = fresh(this.st.me);
    this.host.saveSecret(null);
    this.keep();
  }
}
