// Checks of the parts of AURA for iPhone that don't need a phone: lyrics, cover colors, the
// cover sites (against stand-ins with the real page formats) and Listen together (against a
// real room hosted by AURA on a PC). Run: npx tsx test/logic.test.ts
import { execSync } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";

import { coverFixture } from "./covers.fixture";
import { searchCovers, urls } from "../src/lib/coverSites";
import { bareTitle, lineAt, parse } from "../src/lib/lrc";
import { decodePng, pickAccent } from "../src/lib/png";
import { clockOf, qClear, qMove, qRemove, qToEnd, qToNext, sleepLeft, sleepVolume } from "../src/lib/queueCore";
import { MySmart, describeSmart, runSmart, smartSongs } from "../src/lib/smart";
import { stats } from "../src/lib/stats";
import { Assembler, MAX_NOTE, accountKey, accountName, accountProblem, hex, keepHidden, monthOf, open, seal, songKey, split, topicOf } from "../src/lib/syncCore";
import { Song } from "../src/lib/types";
import { pbkdf2Sync, randomBytes } from "node:crypto";
import { RoomClient, codeServer, findCode, normalizeCode, parseInvite, roomLyricsToLrc } from "../src/lib/roomCore";

let pass = 0, fail = 0;
function ok(cond: unknown, what: string) { if (cond) { pass++; console.log("PASS " + what); } else { fail++; console.log("FAIL " + what); } }
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
async function until(f: () => boolean | Promise<boolean>, ms = 15000) { const t = Date.now(); while (Date.now() - t < ms) { if (await f()) return true; await sleep(250); } return false; }

async function lyrics() {
  const l = parse("[ar: Juice WRLD]\n[00:01.00]First\n[00:05.50]Second <00:06.00>word\n[01:02.3]Third\n[00:10.00][00:20.00]Twice")!;
  ok(l.timed && l.lines.length === 5, "timed lyrics are read (" + l.lines.length + " lines)");
  ok(l.lines[1].text === "Second word" && Math.abs(l.lines[4].t - 62.3) < 0.01, "word timings are left out and times are right");
  ok(lineAt(l, 0.5) === -1 && lineAt(l, 5.6) === 1 && lineAt(l, 15) === 2 && lineAt(l, 70) === 4, "the line playing is found");
  const p = parse("Just words\nNo times here\n\nAnother verse")!;
  ok(!p.timed && p.lines.length === 4, "plain lyrics stay plain");
  ok(parse("   ") === null, "empty lyrics are none");
  ok(bareTitle("Lucid Dreams (feat. X) [v2]") === "Lucid Dreams" && bareTitle("21 Guns") === "21 Guns", "song names are cleaned for lyrics searches");
  const rl = roomLyricsToLrc({ Plain: "", Source: "x", Lines: [{ T: 0.5, End: -1, Text: "One" }, { T: 64.25, End: -1, Text: "Two" }, { T: 70, End: -1, Text: "Three" }] });
  const back = parse(rl)!;
  ok(back.timed && Math.abs(back.lines[1].t - 64.25) < 0.01, "a room's timed lyrics come through timed");
}

function png(color: string, file: string) {
  execSync(`python3 -c "from PIL import Image, ImageDraw; im=Image.new('RGB',(24,24),'${color}'); d=ImageDraw.Draw(im); d.rectangle([0,0,6,24],fill='black'); im.save('${file}')"`);
  return new Uint8Array(readFileSync(file));
}
async function colors() {
  const o = decodePng(png("#e8572a", "/tmp/c1.png"))!;
  ok(o && o.w === 24 && o.h === 24, "a PNG is read");
  const a = pickAccent(o.px, o.ch);
  ok(/^#[0-9a-f]{6}$/.test(a) && parseInt(a.slice(1, 3), 16) > 180 && parseInt(a.slice(5, 7), 16) < 120, "an orange cover gives an orange color (" + a + ")");
  const g = decodePng(png("#808080", "/tmp/c2.png"))!;
  ok(pickAccent(g.px, g.ch) === "", "a grey cover gives no color (AURA blue is used)");
}

async function covers() {
  const B = "http://127.0.0.1:7902";
  Object.assign(urls, { itunes: B + "/itunes", deezer: B + "/deezer", youtube: B + "/yt", ytimg: B + "/ytimg", bing: B + "/bing", lastfm: B + "/lastfm", genius: "http://127.0.0.1:1", mb: B + "/mb", caa: B + "/caa" });
  let last: any[] = [], failed: string[] = [];
  const savedFetch = globalThis.fetch;
  if (!process.env.AURA_COVER_SERVER) globalThis.fetch = coverFixture;
  try { await searchCovers("Juice WRLD Night Drive", (h, _w, f) => { last = h; failed = f; }); }
  finally { globalThis.fetch = savedFetch; }
  const src = new Set(last.map((h) => h.source));
  for (const s of ["Apple Music", "Deezer", "YouTube", "Web", "Last.fm", "MusicBrainz"]) ok(src.has(s), "covers come from " + s);
  ok(failed.includes("Genius"), "a site that doesn't answer is skipped");
  ok(last.slice(0, 6).map((h) => h.source).length === 6 && new Set(last.slice(0, 6).map((h) => h.source)).size === 6, "the sites take turns at the top");
  ok(last.some((h) => h.source === "Web" && h.title === "Juice WRLD Night Drive cover art" && h.artist === "reddit.com"), "web pictures show their name and site");
  ok(last.some((h) => h.source === "YouTube" && h.title === "Juice Wrld - Night Drive & more (prod. Nick Mira)" && h.big === "yt:Zx9_yW8-vU7"), "YouTube titles read right");
  ok(last.some((h) => h.source === "Last.fm" && h.title === "Night Drive & Chill" && h.big.includes("/770x0/")), "Last.fm albums read right, big size");
  ok(!last.some((h) => h.title === "No cover"), "Last.fm's empty picture is skipped");
  ok(last.some((h) => h.source === "Apple Music" && h.big.includes("1000x1000bb")), "Apple Music gives the big picture");
}

async function room() {
  ok(normalizeCode("k7q-m2x") === "K7QM2X" && normalizeCode("K7Q M2O") === null, "room codes are read like on the PC");
  ok(parseInvite("https://a-b.trycloudflare.com/#abcd2345")?.key === "abcd2345", "room links are read like on the PC");
  if (!existsSync("/tmp/aura-bin/AURA Native.exe")) { console.log("SKIP room (no PC AURA built)"); return; }
  execSync("rm -f /tmp/ev/room.txt; (setsid nohup /tmp/host.sh </dev/null >/dev/null 2>&1 &)");
  const ready = await until(() => existsSync("/tmp/ev/room.txt"), 90000);
  ok(ready, "the PC AURA started a room");
  if (!ready) return;
  const [code, invite, song] = readFileSync("/tmp/ev/room.txt", "utf8").trim().split("\n");
  codeServer.url = "http://127.0.0.1:7901";
  const found = await findCode(code);
  ok(found === invite, "the room code finds the room (" + code + ")");
  const c = new RoomClient(found!, "Phone");
  c.start();
  ok(await until(() => !!c.state?.Now), "the phone joins and sees what's playing");
  ok(c.state?.Now?.Title === song && c.state.Host === "Evan", "it's the host's song (" + c.state?.Now?.Title + ")");
  ok(await until(() => !!c.state?.People.includes("Phone")), "the host sees the phone in the room");
  const p1 = c.posNow(); await sleep(2000); const p2 = c.posNow();
  ok(c.state!.Playing && p2 - p1 > 1.5 && p2 - p1 < 2.6, `the room's place in the song moves on (${p1.toFixed(1)} → ${p2.toFixed(1)})`);
  const r = await fetch(c.songUrl(c.state!.Now!));
  const got = new Uint8Array(await r.arrayBuffer());
  const bytes = got.byteLength;
  ok(r.ok && bytes > 100000, "the song comes to the phone (" + Math.round(bytes / 1024) + " KB)");
  const l = await c.lyrics(c.state!.Now!.Qid);
  const lp = l ? parse(roomLyricsToLrc(l)) : null;
  ok(lp?.timed && lp.lines.length === 4 && lp.lines[1].text === "Second line right here", "the host's timed lyrics reach the phone");
  if (c.state!.Now!.Art) {
    const a = await fetch(c.artUrl(c.state!.Now!)!);
    if (a.status === 404) console.log("SKIP the cover: the host's song file has no picture inside it (" + (await a.text()) + ")");
    else ok(a.ok && (a.headers.get("content-type") ?? "").startsWith("image/"), "the cover reaches the phone");
  }
  const ideas = await c.search("");
  ok(ideas.length > 3, "the host's most played show before typing (" + ideas.length + ")");
  const pick = ideas.find((s) => s.Title !== song)!;
  const hits = await c.search(pick.Title.split(" ")[0]);
  ok(hits.some((h) => h.Id === pick.Id), "searching the host's songs finds them");
  await c.add(pick.Id);
  ok(await until(() => !!c.state?.Queue.some((q) => q.Title === pick.Title && q.By === "Phone")), "a song the phone adds goes in the queue, by Phone");
  // sending one of the phone's own songs (on the phone, the file is sent the same way)
  {
    const body = got;
    const up = await fetch(c.uploadUrl("Phone Song", "Me", ".mp3", 200), { method: "POST", headers: { "Content-Type": "application/octet-stream" }, body });
    ok(up.ok, "a song sent from the phone is taken (" + up.status + ")");
    ok(await until(() => !!c.state?.Queue.some((q) => q.Title === "Phone Song" && q.By === "Phone")), "the phone's song is in the queue for everyone");
  }
  await c.toggle();
  ok(await until(() => c.state?.Playing === false), "pause from the phone pauses the room");
  await c.toggle();
  ok(await until(() => c.state?.Playing === true), "play from the phone plays the room");
  const before = c.state!.Now!.Qid;
  await c.skip();
  ok(await until(() => c.state?.Now?.Qid !== before), "skip from the phone goes to the next song (" + c.state?.Now?.Title + ")");
  c.close();
  try { execSync("pkill -f 'ui-test[ ]host'"); } catch {}
}

// Up next editing, the sleep timer's numbers, and smart playlists
function queueSleepSmart() {
  // playing B; C and D are songs you added ("Next in queue"); E, F come after ("Then")
  const q = { queue: ["A", "B", "C", "D", "E", "F"], pos: 1, upNext: 2 };
  const show = (x: { queue: string[]; upNext: number } | null) => (x ? x.queue.join("") + "/" + x.upNext : "none");
  ok(show(qRemove(q, 2)) === "ABDEF/1", "remove a song you added: " + show(qRemove(q, 2)));
  ok(show(qRemove(q, 4)) === "ABCDF/2", "remove a song from Then: " + show(qRemove(q, 4)));
  ok(qRemove(q, 1) === null && qRemove(q, 0) === null, "the playing song and earlier ones can't be removed");
  ok(show(qMove(q, 2, 3)) === "ABDCEF/2", "move a song down inside Next in queue: " + show(qMove(q, 2, 3)));
  ok(show(qMove(q, 3, 4)) === "ABCDEF/1", "moving the last added song down puts it at the top of Then: " + show(qMove(q, 3, 4)));
  ok(show(qMove(q, 4, 3)) === "ABCDEF/3", "moving the top of Then up adds it to the end of Next in queue: " + show(qMove(q, 4, 3)));
  ok(show(qMove(q, 5, 4)) === "ABCDFE/2", "move a song up inside Then: " + show(qMove(q, 5, 4)));
  ok(qMove(q, 2, 1) === null, "nothing moves above the playing song");
  ok(show(qToNext(q, 5)) === "ABFCDE/3", "Play next on a Then song: " + show(qToNext(q, 5)));
  ok(show(qToNext(q, 3)) === "ABDCEF/2", "Play next on an added song: " + show(qToNext(q, 3)));
  ok(show(qToEnd(q, 2)) === "ABDEFC/1", "Move to the end: " + show(qToEnd(q, 2)));
  ok(show(qClear(q, true)) === "ABEF/0", "Clear just the songs you added: " + show(qClear(q, true)));
  ok(show(qClear(q, false)) === "AB/0", "Clear everything after this song: " + show(qClear(q, false)));

  const now = 1_000_000;
  ok(sleepLeft({ sleepAt: now + 90_000, time: 0, duration: 0 }, now) === 90, "a timer 90 s away has 90 s left");
  ok(sleepLeft({ sleepAt: -1, time: 170, duration: 200 }, now) === 30, "'end of this song' has the rest of the song left");
  ok(sleepLeft({ sleepAt: 0, time: 0, duration: 0 }, now) === 0, "no timer: nothing left");
  ok(sleepVolume(60) === 1 && sleepVolume(12) === 1 && Math.abs(sleepVolume(6) - 0.5) < 1e-9 && sleepVolume(0) === 0, "full volume until the last 12 s, half at 6 s, silent at 0");
  ok(clockOf(872) === "14:32" && clockOf(3900) === "1:05:00" && clockOf(0.4) === "0:01", "countdown text: " + [clockOf(872), clockOf(3900), clockOf(0.4)].join(" "));

  const day = 86400000, t = 100 * day;
  const song = (id: string, plays: number, addedAt: number, lastPlayed?: number, favorite?: boolean) => ({ id, title: id, artist: "X", plays, addedAt, lastPlayed, favorite });
  const songs = [song("a", 5, 1, t - day), song("b", 9, 2, t - 2 * day), song("c", 0, 3), song("d", 0, 4, undefined, true), song("e", 1, 5, t - 40 * day, true), song("f", 2, 6, t - 3 * day, true)];
  const hist = [{ id: "a", at: t - day }, { id: "b", at: t - 2 * day }, { id: "a", at: t - 3 * day }, { id: "gone", at: t - 4 * day }, { id: "f", at: t - 5 * day }];
  const ids = (k: string) => smartSongs(k, songs, hist, t).map((x) => x.id).join("");
  ok(ids("most") === "bafe", "Most played, most first: " + ids("most"));
  ok(ids("recent") === "abf", "Recently played: newest first, each song once, deleted songs skipped: " + ids("recent"));
  ok(ids("added") === "fedcba", "Recently added: newest first: " + ids("added"));
  ok(ids("never") === "dc", "Never played: " + ids("never"));
  ok(ids("forgotten") === "de", "Forgotten favorites (not played in a month): " + ids("forgotten"));
}

// 1.0.6: your own smart playlists, Your stats, and the pieces of the sign-in sync
async function update106() {
  const now = Date.UTC(2026, 11, 19, 12);
  const day = 86400000;
  const mk = (id: string, title: string, artist: string, x: Partial<Song> = {}): Song => ({ id, title, artist, addedAt: now - 10 * day, plays: 0, duration: 180, ...x });
  const lib = [
    mk("a", "Lucid Dreams", "Juice WRLD", { plays: 9, duration: 240, year: 2018, favorite: true, addedAt: now - 1 * day }),
    mk("b", "Robbery", "Juice WRLD", { plays: 3, duration: 240, year: 2019, addedAt: now - 2 * day }),
    mk("c", "Short one", "Someone", { plays: 5, duration: 90, year: 2020, addedAt: now - 3 * day }),
    mk("d", "Long one", "Other Artist", { plays: 1, duration: 400, favorite: true, addedAt: now - 40 * day }),
    mk("e", "Never", "Juice WRLD & Friend", { duration: 200, addedAt: now - 50 * day }),
  ];
  const ids = (l: Song[]) => l.map((s) => s.id).join("");
  const juice: MySmart = { id: "x", name: "Juice", any: false, rules: [{ f: "artist", o: "contains", v: "juice" }, { f: "length", o: "gt", v: "3" }], sort: "plays", limit: 0 };
  ok(ids(runSmart(juice, lib, now)) === "abe", "smart playlist, all rules: Juice WRLD and over 3 minutes, most played first: " + ids(runSmart(juice, lib, now)));
  ok(describeSmart(juice) === "Artist contains juice and Length (minutes) is more than 3", "and it's described in words: " + describeSmart(juice));
  const anyOf: MySmart = { id: "y", name: "Faves or new", any: true, rules: [{ f: "fav", o: "yes", v: "" }, { f: "added", o: "within", v: "7" }], sort: "added", limit: 3 };
  ok(ids(runSmart(anyOf, lib, now)) === "abc", "any rule: favorites or added this week, newest first, top 3: " + ids(runSmart(anyOf, lib, now)));
  ok(describeSmart(anyOf).includes(" or ") && describeSmart({ ...anyOf, rules: [] }) === "every song", "\"or\" between rules, and no rules is every song");
  ok(ids(runSmart({ ...juice, rules: [{ f: "artist", o: "contains", v: "" }] }, lib, now)).length === 5, "a rule with nothing filled in is left out");

  // stats: this phone's history plus the other devices' months (from the sync)
  const thisMonth = monthOf(now), lastMonth = monthOf(now - 25 * day);
  const history = [
    { id: "a", at: now - day }, { id: "a", at: now - 2 * day }, { id: "c", at: now - 3 * day },
    { id: "b", at: now - 25 * day },
  ];
  const kA = songKey("Lucid Dreams", "Juice WRLD"), kOnlyPc = songKey("Only on PC", "PC Artist");
  const other = {
    months: new Map([[kA, new Map([[thisMonth, 3]])], [kOnlyPc, new Map([[thisMonth, 2], [lastMonth, 1]])]]),
    names: { [kOnlyPc]: { ti: "Only on PC", ar: "PC Artist", d: 300 } },
  };
  const m = stats("month", lib, history, other, new Date(now));
  ok(m.label === "December 2026" && m.plays === 8, `this month: here 3 + other devices 5 = ${m.plays} plays (${m.label})`);
  ok(m.minutes === Math.round((5 * 240 + 90 + 2 * 300) / 60), "minutes from each song's length: " + m.minutes);
  ok(m.topSongs[0].title === "Lucid Dreams" && m.topSongs[0].plays === 5 && m.topSongs[1].title === "Only on PC" && !m.topSongs[1].id, "top songs count other devices' plays, songs only on another device included (not playable here)");
  ok(m.topArtists[0].name === "Juice WRLD" && m.artists === 3, "top artist: " + m.topArtists[0].name + `, ${m.artists} artists`);
  const lm = stats("lastmonth", lib, history, other, new Date(now));
  ok(lm.plays === 2 && lm.label === "November 2026", `last month: ${lm.plays} plays (${lm.label})`);
  const all = stats("all", lib, history, other, new Date(now));
  ok(all.plays === 18 + 3, "all time: every play count here plus songs only elsewhere: " + all.plays);
  ok(all.months.length === 12 && all.months[11].month === thisMonth && all.months[11].plays === 3 + 5 && all.months[10].plays === 2, "12 months of bars, other devices included");
  ok(stats("year", lib, history, other, new Date(now)).label === "2026", "this year");

  // long notes go in pieces and come back whole
  const rnd = (n: number) => new Uint8Array(randomBytes(n));
  const secret = rnd(32);
  const big = seal(secret, { k: "plays", plays: Array.from({ length: 120 }, (_, i) => ({ h: "h" + i, m: "", n: i, t: i, ti: "Some song title number " + i, ar: "An artist" })) }, rnd);
  const pieces = split(big, rnd);
  ok(big.length > MAX_NOTE && pieces.length >= 2 && pieces.every((p) => p.length <= MAX_NOTE), `a ${big.length}-letter note goes in ${pieces.length} pieces, each small enough`);
  const asm = new Assembler();
  const shuffled = [...pieces].reverse();
  const outs = shuffled.map((p) => asm.add(p, now));
  ok(outs.slice(0, -1).every((x) => x === null) && outs[outs.length - 1] === big, "pieces in any order come back as the whole note");
  ok((open(secret, outs[outs.length - 1]!)?.plays?.length ?? 0) === 120, "and it opens");
  const asm2 = new Assembler();
  ok(pieces.slice(1).map((p) => asm2.add(p, now)).every((x) => x === null), "a missing piece: nothing comes out");
  ok(split("v1.short", rnd).length === 1 && new Assembler().add("v1.short", now) === "v1.short" && new Assembler().add("hello", now) === null, "short notes stay whole; anything else is ignored");

  // a playlist keeps songs this device doesn't have
  const here = new Set(["a", "b", "c"]);
  ok(keepHidden(["a", "x", "b"], ["a", "b"], here).join() === "a,x,b", "unchanged here: kept as it was (with the hidden song where it was)");
  ok(keepHidden(["a", "x", "b"], ["b", "c"], here).join() === "b,c,x", "changed here: your songs in your order, then the ones this phone doesn't have");

  // fingerprints, names, passwords, and the key (must match the PC: 4e1d18aa…)
  ok(songKey("Lucid Dreams (feat. X)", "Juice WRLD, Lil Uzi Vert") === "1e1a71b8bf4ce996" && songKey("Café", "Beyoncé") === "cc87fa39c1c2ba26", "song fingerprints don't change between versions");
  ok(accountName("  Evan   Smith ") === "evan smith", "names: spaces and capitals don't matter");
  ok(accountProblem("ev", "longenough") !== null && accountProblem("evan", "short") !== null && accountProblem("evan", "longenough") === null, "a name needs 3 letters and a password 8 characters");
  const key = await accountKey("  Evan ", "correct horse battery");
  const want = "4e1d18aaf5eb201eed4304587bf894f7806e636c8f8cccaeb5a14557caf6584f";
  ok(hex(key) === want && pbkdf2Sync("correct horse battery", "aura account v1|evan", 100000, 32, "sha256").toString("hex") === want, "the key from name + password is the standard one (PBKDF2, 100,000 rounds): " + hex(key).slice(0, 16) + "…");
  ok(topicOf(key) === "aura-sync-75eeae2b3272fef5572155a7914ae293", "and its message board name: " + topicOf(key));
  ok(hex(await accountKey("evan", "correct horse batterY")) !== want, "a different password gives a different key");
}

(async () => {
  queueSleepSmart();
  await update106();
  await lyrics();
  await colors();
  await covers();
  await room();
  console.log(`PASSES ${pass} FAILS ${fail}`);
  process.exit(fail ? 1 : 0);
})();
