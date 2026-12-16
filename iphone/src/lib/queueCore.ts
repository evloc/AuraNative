// The arithmetic of Up next and the sleep timer, kept apart from the iPhone player so it can be
// checked on a computer (test/logic.test.ts). player.ts does the playing.
export type Q = { queue: string[]; pos: number; upNext: number };

// "Next in queue" (the songs you added) is pos+1 … pos+upNext; "Then" is everything after
export function qRemove(q: Q, index: number): Q | null {
  if (index <= q.pos || index >= q.queue.length) return null;
  const queue = q.queue.slice(); queue.splice(index, 1);
  return { ...q, queue, upNext: index <= q.pos + q.upNext ? Math.max(0, q.upNext - 1) : q.upNext };
}

// one step across the line between the two parts changes the song's part, not its place
export function qMove(q: Q, from: number, to: number): Q | null {
  if (from <= q.pos || to <= q.pos || from >= q.queue.length || to >= q.queue.length || from === to) return null;
  const last = q.pos + q.upNext;
  if (from === last + 1 && to === last) return { ...q, upNext: q.upNext + 1 };
  if (from === last && to === last + 1 && q.upNext > 0) return { ...q, upNext: q.upNext - 1 };
  const queue = q.queue.slice(); const [x] = queue.splice(from, 1); queue.splice(to, 0, x);
  const wasMine = from <= last, nowMine = to <= last;
  return { ...q, queue, upNext: q.upNext + (nowMine && !wasMine ? 1 : !nowMine && wasMine ? -1 : 0) };
}

export function qToNext(q: Q, index: number): Q | null {
  if (index <= q.pos || index >= q.queue.length) return null;
  const queue = q.queue.slice(); const [x] = queue.splice(index, 1); queue.splice(q.pos + 1, 0, x);
  return { ...q, queue, upNext: index <= q.pos + q.upNext ? q.upNext : q.upNext + 1 };
}

export function qToEnd(q: Q, index: number): Q | null {
  if (index <= q.pos || index >= q.queue.length) return null;
  const queue = q.queue.slice(); const [x] = queue.splice(index, 1); queue.push(x);
  return { ...q, queue, upNext: index <= q.pos + q.upNext ? Math.max(0, q.upNext - 1) : q.upNext };
}

// mine: only the songs you added; otherwise everything after the playing song
export function qClear(q: Q, mine: boolean): Q | null {
  if (q.pos < 0) return null;
  const queue = mine ? [...q.queue.slice(0, q.pos + 1), ...q.queue.slice(q.pos + 1 + q.upNext)] : q.queue.slice(0, q.pos + 1);
  return { ...q, queue, upNext: 0 };
}

// ---- sleep timer: sleepAt is a time (ms), -1 for "at the end of this song", 0 for off
export const SLEEP_FADE = 12;
export function sleepLeft(p: { sleepAt: number; time: number; duration: number }, now = Date.now()): number {
  if (p.sleepAt > 0) return Math.max(0, (p.sleepAt - now) / 1000);
  if (p.sleepAt === -1) return Math.max(0, p.duration - p.time);
  return 0;
}
// the volume while the timer fades out: full until the last SLEEP_FADE seconds, then down to 0
export const sleepVolume = (left: number) => (left >= SLEEP_FADE ? 1 : Math.max(0, left / SLEEP_FADE));
// "14:32" / "1:05:00"
export function clockOf(sec: number): string {
  const t = Math.ceil(sec), h = Math.floor(t / 3600), m = Math.floor((t % 3600) / 60), x = t % 60;
  return h ? `${h}:${String(m).padStart(2, "0")}:${String(x).padStart(2, "0")}` : `${m}:${String(x).padStart(2, "0")}`;
}
