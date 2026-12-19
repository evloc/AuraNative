// Stats / Wrapped: what you listened to in a month, a year or ever — counting plays on your other
// devices too (from the sync). Kept apart from the screen so it can be checked on a computer.
import { mainArtistOf, monthOf, songKey } from "./syncCore";
import { HistoryEntry, Song } from "./types";

export type Period = "month" | "lastmonth" | "year" | "all";
export type Stats = {
  label: string;
  plays: number;
  minutes: number;
  songs: number;
  artists: number;
  topSongs: { h: string; title: string; artist: string; plays: number; id?: string; cover?: string }[];
  topArtists: { name: string; plays: number; minutes: number }[];
  months: { month: string; plays: number }[];      // the last 12 months, oldest first
};
type Other = { months: Map<string, Map<string, number>>; names: Record<string, { ti: string; ar: string; d: number }> };

const MONTHS = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
export function periodMonths(p: Period, now: Date): { label: string; test: (m: string) => boolean } {
  const y = now.getFullYear(), mo = now.getMonth();
  if (p === "month") { const m = monthOf(now.getTime()); return { label: `${MONTHS[mo]} ${y}`, test: (x) => x === m }; }
  if (p === "lastmonth") { const d = new Date(y, mo - 1, 15), m = monthOf(d.getTime()); return { label: `${MONTHS[d.getMonth()]} ${d.getFullYear()}`, test: (x) => x === m }; }
  if (p === "year") return { label: `${y}`, test: (x) => x.startsWith(`${y}-`) };
  return { label: "All time", test: () => true };
}

export function stats(p: Period, songs: Song[], history: HistoryEntry[], other: Other, now = new Date()): Stats {
  const { label, test } = periodMonths(p, now);
  const byId = new Map(songs.map((s) => [s.id, s]));
  const byKey = new Map<string, Song>();
  for (const s of songs) { const h = songKey(s.title, s.artist); if (!byKey.has(h)) byKey.set(h, s); }
  const count = new Map<string, number>();
  const add = (h: string, n: number) => count.set(h, (count.get(h) ?? 0) + n);
  // the last 12 months, for the bars
  const last12: string[] = [];
  for (let i = 11; i >= 0; i--) last12.push(monthOf(new Date(now.getFullYear(), now.getMonth() - i, 15).getTime()));
  const perMonth = new Map(last12.map((m) => [m, 0]));

  if (p === "all") {
    // every play this phone knows of: its own and (rplays) your other devices', plus songs only they have
    for (const s of songs) if (s.plays) add(songKey(s.title, s.artist), s.plays);
    for (const [h, mm] of other.months) if (!byKey.has(h)) add(h, [...mm.values()].reduce((a, b) => a + b, 0));
  } else {
    for (const e of history) { const s = byId.get(e.id); if (s && test(monthOf(e.at))) add(songKey(s.title, s.artist), 1); }
    for (const [h, mm] of other.months) for (const [m, n] of mm) if (test(m)) add(h, n);
  }
  for (const e of history) { const m = monthOf(e.at); if (perMonth.has(m) && byId.has(e.id)) perMonth.set(m, perMonth.get(m)! + 1); }
  for (const mm of other.months.values()) for (const [m, n] of mm) if (perMonth.has(m)) perMonth.set(m, perMonth.get(m)! + n);

  const info = (h: string) => {
    const s = byKey.get(h), o = other.names[h];
    return { title: s?.title ?? o?.ti ?? "A song on your other device", artist: s?.artist ?? o?.ar ?? "", d: s?.duration ?? o?.d ?? 0, id: s?.id, cover: s?.coverUri };
  };
  let plays = 0, minutes = 0;
  const artists = new Map<string, { name: string; plays: number; minutes: number }>();
  for (const [h, n] of count) {
    const i = info(h);
    plays += n; minutes += (n * (i.d || 0)) / 60;
    if (!i.artist) continue;
    const a = mainArtistOf(i.artist), shown = i.artist.split(/,|&| feat\.? | ft\.? /i)[0].trim() || i.artist;
    const x = artists.get(a) ?? { name: shown, plays: 0, minutes: 0 };
    x.plays += n; x.minutes += (n * (i.d || 0)) / 60;
    artists.set(a, x);
  }
  const topSongs = [...count].sort((a, b) => b[1] - a[1]).slice(0, 10).map(([h, n]) => { const i = info(h); return { h, title: i.title, artist: i.artist, plays: n, id: i.id, cover: i.cover }; });
  return {
    label, plays, minutes: Math.round(minutes), songs: count.size, artists: artists.size,
    topSongs,
    topArtists: [...artists.values()].sort((a, b) => b.plays - a.plays).slice(0, 5).map((a) => ({ ...a, minutes: Math.round(a.minutes) })),
    months: last12.map((m) => ({ month: m, plays: perMonth.get(m) ?? 0 })),
  };
}

export const shortMonth = (m: string) => MONTHS[+m.slice(5) - 1]?.slice(0, 3) ?? m;
