import { useSyncExternalStore } from "react";
import { say, setJob } from "./jobs";
import { autoFind } from "./lyrics";
import { getSong, getState } from "./store";

type Scan = { done: number; found: number; total: number; stopping: boolean };
let scan: Scan | null = null;
const listeners = new Set<() => void>();
function subscribe(f: () => void) { listeners.add(f); return () => { listeners.delete(f); }; }
const snapshot = () => scan;
export function useLyricScan() { return useSyncExternalStore(subscribe, snapshot, snapshot); }
function publish(next: Scan | null) {
  scan = next;
  listeners.forEach(f => f());
  setJob(next ? { label: next.stopping ? "Stopping lyric search" : "Finding lyrics", done: next.done, total: next.total } : null);
}

// One scan across all tabs. Stop after the current song so a second tap
// cannot launch an overlapping batch or discard an in-flight result.
export async function scanLyrics() {
  if (scan) { publish({ ...scan, stopping: true }); return; }
  const ids = getState().songs.filter(s => !s.lyrics).map(s => s.id);
  if (!ids.length) { say("Every song has lyrics"); return; }
  let done = 0, found = 0;
  const stopped = () => snapshot()?.stopping ?? false;
  try {
    publish({ done, found, total: ids.length, stopping: false });
    for (const id of ids) {
      if (stopped()) break;
      const started = Date.now();
      const song = getSong(id);
      if (song && !song.lyrics) {
        await autoFind(id, true);
        if (getSong(id)?.lyrics) found++;
      }
      done++;
      if (stopped()) break;
      publish({ done, found, total: ids.length, stopping: false });
      const wait = 1250 - (Date.now() - started);
      if (done < ids.length && wait > 0) await new Promise(r => setTimeout(r, wait));
    }
    say((stopped() ? "Stopped · " : "") + `Found lyrics for ${found} of ${done} songs`);
  } finally { publish(null); }
}
