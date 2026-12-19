// Favorites sync, the phone's side, against the real PC AURA (its "favsync" test script) through a
// stand-in for ntfy.sh. Run together by the PC's test runner; see FavSyncScript in test/UiTest.cs.
import { randomBytes } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";

import { Host, PhoneSync, SyncState, b64, leaveNote, open, readNotes, seal, songKey, topicOf, unb64 } from "../src/lib/syncCore";

const SERVER = "http://127.0.0.1:7903";
let pass = 0, fail = 0;
function ok(c: unknown, what: string) { if (c) { pass++; console.log("PASS " + what); } else { fail++; console.log("FAIL " + what); } }
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
async function until(f: () => boolean | Promise<boolean>, ms = 60000) { const t = Date.now(); while (Date.now() - t < ms) { if (await f()) return true; await sleep(300); } return false; }
const phase = () => (existsSync("/tmp/ev/fs-phase") ? readFileSync("/tmp/ev/fs-phase", "utf8").trim() : "");
const go = (n: number) => writeFileSync("/tmp/ev/fs-go-" + n, "1");
const rnd = (n: number) => new Uint8Array(randomBytes(n));

type PSong = { title: string; artist: string; favorite: boolean };

function phone(name: string, songs: PSong[]) {
  let saved: Omit<SyncState, "secret"> | undefined;
  let secure: string | null = null;
  const host: Host = {
    server: SERVER, fetch, random: rnd, now: () => Date.now(), deviceName: name, kind: "iphone",
    favorites: () => { const m = new Map<string, boolean>(); for (const s of songs) { const k = songKey(s.title, s.artist); m.set(k, (m.get(k) ?? false) || s.favorite); } return m; },
    apply: (ch) => { for (const c of ch) for (const s of songs) if (songKey(s.title, s.artist) === c.h) s.favorite = c.l; },
    save: (st) => { saved = JSON.parse(JSON.stringify(st)); },
    saveSecret: (s) => { secure = s; },
  };
  const e = new PhoneSync(host);
  return { e, songs, saved: () => saved, secure: () => secure };
}

(async () => {
  if (!(await until(() => phase() === "code1", 120000))) { console.log("FAIL the PC never got ready"); process.exit(1); }
  const all: { Title: string; Artist: string }[] = JSON.parse(readFileSync("/tmp/ev/fs-songs.json", "utf8"));
  const code1 = readFileSync("/tmp/ev/fs-code", "utf8").trim();

  // ---- someone else's phone with the code: the PC says no
  const stranger = phone("Stranger's phone", []);
  await stranger.e.pairHello(code1);
  ok(await until(async () => phase() === "denied"), "the PC was asked about the stranger's phone");
  let a1: string = "waiting";
  await until(async () => (a1 = await stranger.e.pairAnswer(code1)) !== "waiting", 15000);
  ok(a1 === "no" && !stranger.e.paired, "Don't allow: the stranger's phone hears no and isn't paired");
  // a wrong code goes nowhere
  const wrong = phone("Wrong code", []);
  await wrong.e.pairHello("ABCDEFGHJK");
  go(2);

  // ---- the real phone: has songs 0-29, favorites 2 and 3
  if (!(await until(() => phase() === "code2"))) { console.log("FAIL no second code"); process.exit(1); }
  const code2 = readFileSync("/tmp/ev/fs-code", "utf8").trim();
  const songs: PSong[] = all.slice(0, 30).map((s, i) => ({ title: s.Title, artist: s.Artist, favorite: i === 2 || i === 3 }));
  const me = phone("Test iPhone", songs);
  await me.e.pairHello(code2);
  let ans: string = "waiting";
  await until(async () => (ans = await me.e.pairAnswer(code2)) !== "waiting", 60000);
  ok(ans === "yes" && me.e.paired, "after Allow on the PC, the phone is paired");
  ok(me.e.st.peer === "test" || (me.e.st.peer ?? "").length > 0, "it knows the PC's name: " + me.e.st.peer);
  ok(!JSON.stringify(me.saved()).includes(me.e.st.secret!) && me.secure() === me.e.st.secret, "the key goes to the iPhone's secure storage, not the phone's normal saved data");
  const favs = () => songs.map((s, i) => (s.favorite ? i : -1)).filter((i) => i >= 0).join(",");
  ok(await until(async () => { await me.e.sync(); return favs() === "0,1,2,3"; }, 60000), "the phone gets the PC's favorites (0, 1; 30 isn't on the phone): " + favs());
  go(4);

  // ---- the PC takes the heart off song 1
  ok(await until(async () => phase() === "unfav"), "the PC took the heart off song 1");
  ok(await until(async () => { await me.e.sync(); return !songs[1].favorite; }, 30000), "…and on the phone it's off too: " + favs());
  // ---- a heart given on the phone
  songs[4].favorite = true; me.e.local(songKey(songs[4].title, songs[4].artist), true);
  await me.e.sync();
  go(5);
  ok(await until(() => phase() === "fav4"), "the PC got the phone's heart on song 4");

  // ---- a song that wasn't on the phone (30, a PC favorite) is added later: its heart goes on
  songs.push({ title: all[30].Title, artist: all[30].Artist, favorite: false });
  me.e.catchUp();
  ok(songs[30].favorite, "song 30, added to the phone later, gets its heart from the PC");

  // ---- forged notes: a different key, a changed note, junk
  const secret = unb64(me.e.st.secret!), topic = topicOf(secret);
  const item5 = { h: songKey(all[5].Title, all[5].Artist), l: 1, t: Date.now() + 1000 };
  await leaveNote(SERVER, topic, seal(rnd(32), { k: "favs", from: "evil", items: [item5] }, rnd));
  const good = seal(secret, { k: "favs", from: "evil", items: [{ h: songKey(all[6].Title, all[6].Artist), l: 1, t: Date.now() + 1000 }] }, rnd);
  const bytes = unb64(good.slice(3)); bytes[20] ^= 1;
  await leaveNote(SERVER, topic, "v1." + b64(bytes));
  await leaveNote(SERVER, topic, "hello there");
  ok(open(secret, "v1." + b64(bytes)) === null && open(rnd(32), good) === null, "a changed note, or one opened with the wrong key, is rejected");
  go(6);

  // ---- what the message board saw: only locked notes, no song names
  ok(await until(() => phase() === "done", 90000), "the PC finished");
  const board = ((await (await fetch(SERVER + "/_all")).json()) as { notes: Record<string, { message: string }[]> }).notes;
  const texts = Object.values(board).flat().map((m) => m.message);
  const ours = texts.filter((t) => t.startsWith("v1.") || t.startsWith("p1."));
  ok(ours.length >= 6, `${ours.length} locked notes were left`);
  const names = all.slice(0, 31).flatMap((s) => [s.Title, s.Artist]).filter((x) => x && x.length > 3);
  ok(!texts.some((t) => names.some((n) => t.includes(n))), "no song or artist names are on the message board");
  ok(Object.keys(board).every((t) => /^aura-sync-[0-9a-f]{32}$/.test(t)), "the board only sees random-looking names: " + Object.keys(board).length + " topics");
  void readNotes;
  console.log(`PASSES ${pass} FAILS ${fail}`);
  process.exit(fail ? 1 : 0);
})();
