// Listen together, the phone's side: joins a room that AURA on a PC is hosting. Talks to the
// host's AURA exactly like a friend's PC AURA does (the same room codes, the same link).
// This part has nothing iPhone-only in it, so it can be tested on a computer.

export type RoomSong = { Qid: string; Title: string; Artist: string; Dur: number; By: string; Art: boolean; Ext: string; Id: number; Radio: boolean };
export type RoomState = { Now: RoomSong | null; Pos: number; Playing: boolean; Queue: RoomSong[]; People: string[]; Host: string; V: number; Played: RoomSong[]; RadioOn: boolean };
export type RoomLine = { T: number; End: number; Text: string };
export type RoomLyrics = { Plain: string; Source: string; Lines: RoomLine[] | null };

export const CODE_LETTERS = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
export const codeServer = { url: "https://ntfy.sh" };

// "K7Q M2X", "k7q-m2x" → "K7QM2X"; null when it isn't a room code
export function normalizeCode(text: string): string | null {
  const t = (text || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
  return t.length === 6 && [...t].every((c) => CODE_LETTERS.includes(c)) ? t : null;
}
export const showCode = (c: string) => (c.length === 6 ? c.slice(0, 3) + " " + c.slice(3) : c);

// "https://some-words.trycloudflare.com/#key" → the address and the key
export function parseInvite(text: string): { url: string; key: string } | null {
  const t = (text || "").trim().replace(/^["'<]+|["'>]+$/g, "");
  const m = /(https?:\/\/[^\s/#?]+)[^\s#]*?(?:[#?&](?:k=)?([a-z0-9]{6,32}))/i.exec(t);
  return m ? { url: m[1].replace(/\/$/, ""), key: m[2].toLowerCase() } : null;
}

// the room link the host's AURA left under a code (on ntfy.sh, kept 12 hours)
export async function findCode(code: string, f: typeof fetch = fetch): Promise<string | null> {
  const r = await f(`${codeServer.url}/aura-room-${code.toLowerCase()}-v1/json?poll=1&since=12h`);
  if (!r.ok) throw new Error(`the code server said ${r.status}`);
  let found: string | null = null;
  for (const line of (await r.text()).split("\n")) {
    if (!line.trim()) continue;
    try { const m = JSON.parse(line); if (m.event === "message" && parseInvite(m.message)) found = String(m.message).trim(); } catch {}
  }
  return found;
}

const now = () => (typeof performance !== "undefined" ? performance.now() : Date.now());

export class RoomClient {
  readonly url: string;
  readonly key: string;
  readonly me = Math.random().toString(36).slice(2, 12);
  state: RoomState | null = null;
  at = 0;                  // when the host's position was read (this clock)
  status = "Joining the room…";
  joined = false;
  closed = false;
  private fails = 0;
  private timer: ReturnType<typeof setTimeout> | undefined;
  onChange: () => void = () => {};

  constructor(invite: string, public name: string, private f: typeof fetch = fetch) {
    const p = parseInvite(invite);
    if (!p) throw new Error("That isn't a room link");
    this.url = p.url; this.key = p.key;
  }

  get invite() { return `${this.url}/#${this.key}`; }

  u(path: string, more = "") {
    return `${this.url}${path}?k=${this.key}&me=${this.me}&name=${encodeURIComponent(this.name || "")}${more}`;
  }

  private async get(path: string, more = "", ms = 8000): Promise<Response> {
    const ctl = new AbortController();
    const t = setTimeout(() => ctl.abort(), ms);
    try { return await this.f(this.u(path, more), { signal: ctl.signal, headers: { "Cache-Control": "no-store" } }); }
    finally { clearTimeout(t); }
  }

  start() { void this.poll(); }

  private async poll() {
    if (this.closed) return;
    const t0 = now();
    try {
      const r = await this.get("/api/state");
      if (r.status === 403) { this.status = "That room isn't open anymore (the host may have started a new room)"; }
      else if (!r.ok) throw new Error(`${r.status}`);
      else {
        const st = (await r.json()) as RoomState;
        st.Queue ??= []; st.People ??= []; st.Played ??= [];
        this.state = st;
        // the host's clock was read about halfway through the trip
        this.at = (t0 + now()) / 2;
        this.fails = 0; this.joined = true; this.status = "";
      }
    } catch (e: any) {
      this.fails++;
      if (!this.joined) this.status = this.fails < 30 ? "Joining the room…" : `Can't reach the room. Is the host's AURA still open? (${e?.message ?? e})`;
      else if (this.fails >= 4) this.status = "Lost the room for a moment… trying again";
    }
    if (this.closed) return;
    this.onChange();
    this.timer = setTimeout(() => this.poll(), Math.max(50, 1000 - (now() - t0)));
  }

  // where the room is in the playing song right now
  posNow(): number {
    const st = this.state;
    if (!st?.Now) return 0;
    const p = st.Playing ? st.Pos + (now() - this.at) / 1000 : st.Pos;
    return st.Now.Dur > 0 ? Math.min(st.Now.Dur, p) : p;
  }

  private async fire(path: string, more = "") {
    try { const r = await this.get(path, more); if (!r.ok) throw new Error(await r.text()); }
    catch (e: any) { this.status = `The room didn't get that: ${e?.message ?? e}`; this.onChange(); }
  }

  toggle() { return this.fire("/api/toggle"); }
  skip() { return this.fire("/api/skip"); }
  add(id: number) { return this.fire("/api/add", `&id=${id}`); }
  remove(qid: string) { return this.fire("/api/remove", `&qid=${encodeURIComponent(qid)}`); }
  move(qid: string, to: number) { return this.fire("/api/move", `&qid=${encodeURIComponent(qid)}&to=${to}`); }
  setRadio(on: boolean) { return this.fire("/api/radio", `&on=${on ? 1 : 0}`); }

  async search(q: string): Promise<RoomSong[]> {
    const r = await this.get("/api/search", `&q=${encodeURIComponent(q)}`, 15000);
    if (!r.ok) throw new Error(`${r.status}`);
    return ((await r.json()) as RoomSong[]) ?? [];
  }

  async lyrics(qid: string): Promise<RoomLyrics | null> {
    const r = await this.get(`/lyrics/${qid}`, "", 15000);
    if (!r.ok) return null;
    const l = (await r.json()) as RoomLyrics | null;
    return l && (l.Plain?.trim() || l.Lines?.length) ? l : null;
  }

  songUrl(s: RoomSong) { return this.u(`/song/${s.Qid}`); }
  artUrl(s: RoomSong) { return s.Art ? this.u(`/art/${s.Qid}`) : undefined; }
  coverUrl(id: number) { return this.u("/api/cover", `&id=${id}`); }
  uploadUrl(title: string, artist: string, ext: string, dur: number) {
    return this.u("/api/upload", `&title=${encodeURIComponent(title)}&artist=${encodeURIComponent(artist)}&ext=${encodeURIComponent(ext)}&dur=${dur || 0}`);
  }

  close() { this.closed = true; if (this.timer) clearTimeout(this.timer); }
}

// a room's timed lyrics as .lrc text, so the same lyrics view shows them
export function roomLyricsToLrc(l: RoomLyrics): string {
  if (l.Lines?.length) {
    const ts = (t: number) => { const m = Math.floor(t / 60), s = t - m * 60; return `[${String(m).padStart(2, "0")}:${s.toFixed(2).padStart(5, "0")}]`; };
    return l.Lines.map((x) => ts(Math.max(0, x.T)) + x.Text).join("\n");
  }
  return l.Plain;
}
