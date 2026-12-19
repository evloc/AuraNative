// Offline. The same wire fixture is checked against the PC serializer and SQLite store.
import assert from "node:assert/strict";
import { randomBytes } from "node:crypto";

import { LyricTransfer, lyricChanges, lyricTarget, lyricTransfer, validLyrics } from "../src/lib/lyricSync";
import { parse } from "../src/lib/lrc";
import { Host, PhoneSync } from "../src/lib/syncCore";
import type { Song } from "../src/lib/types";

const text = "[00:00.100]One\n[00:04.300]Two\n[00:12.200]三";
const wire: LyricTransfer = { h: "a749ab1803b28581", d: 184, text, ms: -500 };
const song: Song = { title: "City Signals", artist: "North Arcade", id: "1", duration: 184, addedAt: 1, plays: 0 };
let passes = 0;
function check(value: unknown, expected: unknown, name: string) {
  assert.deepStrictEqual(value, expected, name);
  passes++;
}

async function run() {
  const local: Song = { ...song, lyrics: text, lyricsFrom: "My edit", lyricOffset: -0.5 };
  check(lyricTransfer(local), wire, "same transfer format as the PC");
  check(lyricTarget([song], wire), song, "one match");
  check(lyricTarget([{ ...song, artist: "North Arcade feat. V" }], wire)?.id, song.id, "same main artist");
  check(lyricTarget([{ ...song, artist: "South Arcade" }], wire), undefined, "other artist");
  check(lyricTarget([{ ...song, title: "City Signals (Live)" }], wire), undefined, "other title");
  check(lyricTarget([{ ...song, duration: 188 }], wire), undefined, "different recording");
  check(lyricTarget([song, { ...song, id: "2", duration: 185 }], wire), undefined, "ambiguous copies");
  check(lyricTarget([song, { ...song, id: "2", duration: 200 }], wire), song, "duration distinguishes copies");
  check(lyricTarget([song, { ...song, id: "2", duration: undefined }], wire), undefined, "unknown duration leaves two possible copies");
  check(lyricChanges(local, wire), null, "identical incoming version ignored");
  check(lyricChanges(local, { ...wire, ms: 500 }), { lyricOffset: .5 }, "same text keeps original source");
  check(lyricChanges(local, { ...wire, text: text.replace(/\n/g, "\r\n") }), null, "PC line endings");
  const patch = lyricChanges(song, wire);
  check(song.lyrics, undefined, "no change before approval");
  check(patch, { lyrics: text, lyricsFrom: "AURA sync", lyricsChecked: undefined, lyricOffset: -.5 }, "lyrics and offset are saved together");
  check(parse(patch?.lyrics)?.lines[0].t, .1, "early timestamp is still unshifted");
  check(parse("[00:04.50]Short recording")?.timed, true, "single timed line stays timed");
  check(parse("[00:04.50]Stray time\nAnother plain line")?.timed, false, "partial time in plain lyrics");
  check(lyricTransfer({ ...song, ...patch }), wire, "no doubled delay on return");
  check(lyricChanges(local, { ...wire, text: "A plain line", ms: 0 })?.lyrics, "A plain line", "plain lyrics");
  for (const bad of [{ ms: 15001 }, { ms: -15001 }, { ms: .1 }, { text: " " }, { text: "x".repeat(16001) },
    { text: "a\0b" }, { h: "bad" }, { d: -5 }, { d: NaN }, { d: Infinity }])
    check(validLyrics({ ...wire, ...bad }), false, "invalid payload");

  // Test the normal send, split, reassembly and dispatch path. Only the server is replaced.
  const notes: { id: string; message: string; event: string }[] = [];
  const board: typeof fetch = async (url, init) => {
    if (init?.method === "POST") {
      notes.push({ id: String(notes.length + 1), message: String(init.body), event: "message" });
      return new Response("");
    }
    const since = Number(new URL(String(url)).searchParams.get("since")) || 0;
    return new Response(notes.slice(since).map(n => JSON.stringify(n)).join("\n"));
  };
  function device(name: string) {
    const inbox: { device: string; item: LyricTransfer }[] = [];
    const host: Host = {
      server: "https://sync.invalid", fetch: board, random: n => new Uint8Array(randomBytes(n)), now: Date.now,
      deviceName: name, favorites: () => new Map(), apply: () => {}, save: () => {}, saveSecret: () => {},
      onLyrics: (device, item) => inbox.push({ device, item }),
    };
    return { sync: new PhoneSync(host), inbox };
  }
  const a = device("First"), b = device("Second");
  await a.sync.signIn("AURA fixtures", "test-only-lyrics");
  await b.sync.signIn("AURA fixtures", "test-only-lyrics");
  const large = { ...wire, text: text.repeat(110) };
  await a.sync.tell({ k: "lyrics", lyrics: large });
  check(notes.length > 1 && notes.every(n => n.message.length <= 3800), true, "long lyrics use existing message chunks");
  await b.sync.sync();
  check(b.inbox, [{ device: "First", item: large }], "receiver gets one complete song");
  check(JSON.stringify(b.sync.st).includes("One"), false, "no lyric text in periodic sync state");
  await a.sync.sync();
  await b.sync.sync();
  check(a.inbox, [], "no echo");
  check(b.inbox.length, 1, "no repeat on next poll");
  await b.sync.tell({ k: "lyrics", lyrics: wire });
  await a.sync.sync();
  check(a.inbox, [{ device: "Second", item: wire }], "send the other direction");
  console.log(passes + " lyric sync checks passed");
}
run().catch(error => { console.error(error); process.exitCode = 1; });
