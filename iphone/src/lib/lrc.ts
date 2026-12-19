// Reading lyrics: timed ones (.lrc, "[01:02.50] a line") and plain ones.

export type Line = { t: number; text: string };
export type Lyrics = { timed: boolean; lines: Line[]; plain: string; from?: string };

const STAMP = /\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]/g;

export function parse(text: string | undefined, from?: string): Lyrics | null {
  if (!text || !text.trim()) return null;
  const rows = text.replace(/\r\n?/g, "\n").split("\n");
  const offset = Number(/\[offset\s*:\s*([+-]?\d{1,8})\s*\]/i.exec(text)?.[1] ?? 0) / 1000;
  const lines: Line[] = [];
  let timedRows = 0;
  for (const row of rows) {
    const stamps: number[] = [];
    let m: RegExpExecArray | null;
    STAMP.lastIndex = 0;
    let rest = row;
    while ((m = STAMP.exec(row))) {
      const frac = m[3] ? +m[3] / Math.pow(10, m[3].length) : 0;
      stamps.push(Math.max(0, +m[1] * 60 + +m[2] + frac - offset));
      rest = row.slice(m.index + m[0].length);
    }
    // word timings inside a line ("<00:12.30>word") aren't shown
    rest = rest.replace(/<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>/g, "").trim();
    if (stamps.length) { timedRows++; for (const t of stamps) lines.push({ t, text: rest }); }
    else if (/^\[[a-z]+:.*\]$/i.test(row.trim())) continue;     // [ar: …] [ti: …] tags
    else lines.push({ t: -1, text: row.trim() });
  }
  // A short transferred excerpt may only have one or two timed lines.
  // Keep mixed plain text with a stray timestamp in plain mode.
  if (timedRows >= 3 || (timedRows > 0 && lines.every(line => line.t >= 0 || !line.text))) {
    const timed = lines.filter((l) => l.t >= 0).sort((a, b) => a.t - b.t);
    return { timed: true, lines: timed, plain: timed.map((l) => l.text).join("\n"), from };
  }
  const plain = rows.map((r) => r.replace(STAMP, "").trim()).join("\n").replace(/\n{3,}/g, "\n\n").trim();
  return { timed: false, lines: plain.split("\n").map((text) => ({ t: -1, text })), plain, from };
}

// the line playing at a time (-1 before the first)
export function lineAt(l: Lyrics, t: number): number {
  let lo = 0, hi = l.lines.length - 1, ans = -1;
  while (lo <= hi) { const mid = (lo + hi) >> 1; if (l.lines[mid].t <= t + 0.15) { ans = mid; lo = mid + 1; } else hi = mid - 1; }
  return ans;
}

// "Song (feat. X) [v2]" → "Song": what lyrics sites know a song as
export function bareTitle(t: string): string {
  return t.replace(/\s*[([](?:feat|ft|prod|with|v\d|version|unreleased|leak|snippet|cdq|og|remaster)[^)\]]*[)\]]/gi, "").replace(/\s+-\s+(?:remaster|live|demo).*$/i, "").trim() || t;
}
