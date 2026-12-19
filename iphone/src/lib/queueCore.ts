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

// Move existing entries instead of counting them twice. Only the prefix before
// the current position is history and must stay untouched.
export function qEnqueue(q: Q, ids: string[], first: boolean): Q {
  const add = new Set(ids);
  add.delete(q.queue[q.pos]);
  const start = q.pos + 1, end = start + q.upNext;
  const keep = (id: string) => !add.has(id);
  const mine = q.queue.slice(start, end).filter(keep);
  const next = first ? [...add, ...mine] : [...mine, ...add];
  return { queue: [...q.queue.slice(0, start), ...next, ...q.queue.slice(end).filter(keep)], pos: q.pos, upNext: next.length };
}

// Restore only the live remainder, keeping explicit requests and history intact.
// Count occurrences so a playlist can legitimately contain the same song twice.
export function qUnshuffle(q: Q, original: string[]): Q {
  const split = q.pos + 1 + q.upNext;
  const remaining = q.queue.slice(split);
  const counts = new Map<string, number>();
  for (const id of remaining) counts.set(id, (counts.get(id) ?? 0) + 1);
  const queue = q.queue.slice(0, split);
  function take(id: string) {
    const n = counts.get(id) ?? 0;
    if (n) { counts.set(id, n - 1); queue.push(id); }
  }
  original.forEach(take);
  remaining.forEach(take);
  return { queue, pos: q.pos, upNext: q.upNext };
}

export function qNext(q: Q, repeatAll: boolean) {
  if (q.pos + 1 < q.queue.length) return q.pos + 1;
  return repeatAll && q.queue.length ? 0 : -1;
}

// Keep the same occurrence when earlier songs disappear. If the playing song
// is gone, select its successor, or pause at the end unless Repeat All is on.
export function qPrune(q: Q, keep: (id: string) => boolean, repeatAll: boolean) {
  const queue: string[] = [];
  let before = 0, upNext = 0, removed = false;
  q.queue.forEach((id, i) => {
    if (!keep(id)) { if (i === q.pos) removed = true; return; }
    queue.push(id);
    if (i < q.pos) before++;
    if (i > q.pos && i <= q.pos + q.upNext) upNext++;
  });
  const end = before >= queue.length;
  const pos = !queue.length ? -1 : end ? (repeatAll ? 0 : queue.length - 1) : before;
  const next: Q = { queue, pos, upNext: Math.max(0, upNext - (removed ? 1 : 0)) };
  return { next, removed, canContinue: queue.length > 0 && (!end || repeatAll) };
}
