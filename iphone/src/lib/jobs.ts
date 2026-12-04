// Work going on in the background (adding songs, reading covers), shown as a small banner.
import { useSyncExternalStore } from "react";

export type Job = { label: string; done: number; total: number } | null;

let job: Job = null;
let toast: { text: string; at: number } | null = null;
const ls = new Set<() => void>();
const emit = () => ls.forEach((l) => l());
const sub = (l: () => void) => { ls.add(l); return () => { ls.delete(l); }; };

export function setJob(j: Job) { job = j; emit(); }
export const useJob = () => useSyncExternalStore(sub, () => job, () => job);

// a short message at the bottom of the screen ("Added to the queue")
let toastTimer: ReturnType<typeof setTimeout> | undefined;
export function say(text: string) {
  toast = { text, at: Date.now() };
  emit();
  if (toastTimer) clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { toast = null; emit(); }, 2200);
}
export const useToast = () => useSyncExternalStore(sub, () => toast, () => toast);
