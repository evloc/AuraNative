// AURA sync 1.0.6 / PC 0.5.15, the phone's side, against the real PC AURA (its "sync2" test script) through a
// stand-in for ntfy.sh: signing in, favorites, plays, playlists and smart playlists both ways, songs sent
// from the PC, a second device, and one with the wrong password. Uses the app's own sync code
// (syncCore.ts, syncData.ts); only the phone's storage and downloads are stood in for.
import { createHash, randomBytes } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";

import type { MySmart } from "../src/lib/smart";
import { Host, Offer, PhoneSync, songKey } from "../src/lib/syncCore";
import { Lib, keyOf, listChanges, myLists, myPlays, playChanges } from "../src/lib/syncData";
import { HistoryEntry, Playlist, Song } from "../src/lib/types";

const SERVER = "http://127.0.0.1:7903";
let pass = 0, fail = 0;
function ok(c: unknown, what: string) { if (c) { pass++; console.log("PASS " + what); } else { fail++; console.log("FAIL " + what); } }
const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
async function until(f: () => boolean | Promise<boolean>, ms = 60000) { const t = Date.now(); while (Date.now() - t < ms) { if (await f()) return true; await sleep(400); } return false; }
const phase = () => (existsSync("/tmp/ev/s2-phase") ? readFileSync("/tmp/ev/s2-phase", "utf8").trim() : "");
const go = (n: number) => writeFileSync("/tmp/ev/s2-go-" + n, "1");
const rnd = (n: number) => new Uint8Array(randomBytes(n));

type Dev = { e: PhoneSync; lib: Lib; offers: Offer[]; secret: () => string | null };
function device(name: string, lib: Lib): Dev {
  const offers: Offer[] = [];
  let secure: string | null = null;
  const host: Host = {
    server: SERVER, fetch, random: rnd, now: () => Date.now(), deviceName: name, kind: "iphone",
    favorites: () => { const m = new Map<string, boolean>(); for (const s of lib.songs) { const k = keyOf(s); m.set(k, (m.get(k) ?? false) || !!s.favorite); } return m; },
    apply: (ch) => { const w = new Map(ch.map((c) => [c.h, c.l])); lib.songs = lib.songs.map((s) => (w.has(keyOf(s)) ? { ...s, favorite: w.get(keyOf(s)) } : s)); },
    save: () => {},
    saveSecret: (s) => { secure = s; },
    plays: () => myPlays(lib),
    applyPlays: (totals) => { const fix = playChanges(lib.songs, totals); lib.songs = lib.songs.map((s) => (fix.has(s.id) ? { ...s, ...fix.get(s.id) } : s)); },
    lists: () => { const r = myLists(lib); if (r.named) lib.playlists = r.named; return r.lists; },
    applyLists: (items) => { const r = listChanges(lib, items); lib.playlists = r.playlists; lib.smart = r.smart; },
    onOffer: (o) => offers.push(o),
  };
  return { e: new PhoneSync(host), lib, offers, secret: () => secure };
}

(async () => {
  if (!(await until(() => phase() === "signed", 180000))) { console.log("FAIL the PC never signed in"); process.exit(1); }
  const all: { Title: string; Artist: string; Dur: number }[] = JSON.parse(readFileSync("/tmp/ev/s2-songs.json", "utf8"));
  const [pc0, pc5] = readFileSync("/tmp/ev/s2-plays", "utf8").trim().split(",").map(Number);  // the PC's plays of songs 0 and 5
  const now = Date.now();
  const song = (i: number, extra: Partial<Song> = {}): Song => ({ id: "s" + i, title: all[i].Title, artist: all[i].Artist, duration: all[i].Dur, addedAt: now - i * 1000, plays: 0, ...extra });
  // the phone: songs 0-29; favorite 2; song 2 played 4 times; "Gym" (3), "Chill" (4, 5); smart "Long ones"
  const songs = Array.from({ length: 30 }, (_, i) => song(i, i === 2 ? { favorite: true, plays: 4, lastPlayed: now - 60000 } : {}));
  const history: HistoryEntry[] = [0, 1, 2, 3].map((k) => ({ id: "s2", at: now - k * 60000 }));
  const playlists: Playlist[] = [
    { id: "p1", name: "Gym", songIds: ["s3"], createdAt: now },
    { id: "p2", name: "Chill", songIds: ["s4", "s5"], createdAt: now },
  ];
  const smart: MySmart[] = [{ id: "sm-long", name: "Long ones", any: false, rules: [{ f: "length", o: "gt", v: "3" }], sort: "added", limit: 0 }];
  const me = device("Test iPhone", { songs, playlists, smart, history });
  const idx = (s: Song) => +s.id.slice(1);
  const favs = () => me.lib.songs.filter((s) => s.favorite).map(idx).sort((a, b) => a - b).join(",");
  const pl = (n: string) => me.lib.playlists.find((p) => p.name === n);
  const items = (p?: Playlist) => (p ? p.songIds.map((id) => +id.slice(1)).sort((a, b) => a - b).join(",") : "-");
  const sp = (i: number) => me.lib.songs.find((s) => s.id === "s" + i)!;

  await me.e.signIn("  Evan ", "correct horse battery");
  ok(me.e.paired && me.e.account === "evan", "the phone signs in with the same name (spaces and capitals don't matter): " + me.e.account);
  ok(me.secret() === me.e.st.secret, "its key goes to the iPhone's secure storage");
  ok(await until(async () => {
    await me.e.sync();
    return favs() === "0,1,2" && sp(0).plays === pc0 && sp(5).plays === pc5 && me.lib.playlists.filter((p) => p.name === "Gym").length === 1 && items(pl("Gym")) === "0,1,2,3" && me.lib.smart.some((m) => m.name === "Juice rotation");
  }, 60000), "everything comes together on the phone");
  ok(favs() === "0,1,2", "favorites from both: " + favs());
  ok(sp(0).plays === pc0 && sp(0).rplays === pc0 && sp(5).plays === pc5 && sp(2).plays === 4, `the PC's plays count here: song 0 ${sp(0).plays} (PC ${pc0}), song 5 ${sp(5).plays} (PC ${pc5}); song 2 keeps its own ${sp(2).plays}`);
  ok(items(pl("Gym")) === "0,1,2,3" && (pl("Gym")?.keys ?? []).length === 5, `"Gym" is one playlist with both's songs (${items(pl("Gym"))}), and keeps the PC's song 31 that isn't on the phone (${(pl("Gym")?.keys ?? []).length} songs in all)`);
  ok(items(pl("Chill")) === "4,5", "the phone's own \"Chill\" is still here: " + items(pl("Chill")));
  const juice = me.lib.smart.find((m) => m.name === "Juice rotation");
  ok(juice && juice.sort === "plays" && juice.limit === 25 && juice.rules[0]?.f === "artist" && juice.rules[0]?.v === "juice", "the PC's smart playlist \"Juice rotation\" is here, rules and all");
  ok(me.e.peers.some((p) => p.kind === "pc"), "the PC is among the phone's devices: " + me.e.peers.map((p) => `${p.name} (${p.kind})`).join(", "));
  go(1);

  // ---- the PC renames Chill and deletes the phone's smart playlist; the phone takes song 1 out of Gym
  ok(await until(() => phase() === "edited", 90000), "the PC made its changes");
  ok(await until(async () => { await me.e.sync(); return !!pl("Chill vibes") && !pl("Chill") && !me.lib.smart.some((m) => m.name === "Long ones"); }, 40000),
    "the PC's rename (\"Chill vibes\") and deleted smart playlist show up here");
  me.lib.playlists = me.lib.playlists.map((p) => (p.name === "Gym" ? { ...p, songIds: p.songIds.filter((id) => id !== "s1") } : p));
  await me.e.sync();
  go(2);

  // ---- songs from the PC: not reachable on "Wi-Fi" here, so over "the internet"; each file checked
  ok(await until(() => phase() === "sent", 90000), "the PC sent songs");
  ok(await until(async () => { await me.e.sync(); return me.offers.length > 0; }, 40000), "the phone hears about them");
  const o = me.offers[0];
  ok(o && o.songs.length === 3 && o.songs.every((s) => /^[0-9a-f]{64}$/.test(s.sha) && s.size > 0) && o.fromName.length > 0, `the offer: ${o?.songs.map((s) => s.title).join(", ")} from ${o?.fromName}`);
  const ping = async (base: string, token: string, ms: number) => { const ac = new AbortController(); const t = setTimeout(() => ac.abort(), ms); try { const r = await fetch(`${base}/ping?t=${token}`, { signal: ac.signal }); return r.ok && (await r.text()) === "aura"; } catch { return false; } finally { clearTimeout(t); } };
  let base: string | null = null;
  for (const l of o.lan) if (await ping(l, o.token, 2500)) { base = l; break; }
  ok(base === null, "the PC's home-network address isn't reachable from here (as if away from home)");
  if (!base && o.net && (await ping(o.net, o.token, 5000))) base = o.net;
  ok(base === o.net, "so the songs come over the internet link");
  ok(!(await ping(base!, "0".repeat(32), 3000)), "without the token from the locked note, the PC says no");
  const wrong = await fetch(`${base}/f/${"0".repeat(32)}/${o.songs[0].f}`);
  ok(wrong.status === 404 || wrong.status === 403, "and won't hand over a song (" + wrong.status + ")");
  const done: string[] = [], failed: string[] = [];
  for (const s of o.songs) {
    const r = await fetch(`${base}/f/${o.token}/${s.f}`);
    const buf = Buffer.from(await r.arrayBuffer());
    const sum = createHash("sha256").update(buf).digest("hex");
    if (r.ok && sum === s.sha && buf.length === s.size) done.push(s.f); else failed.push(s.f);
  }
  ok(done.length === 3, `all 3 songs downloaded and match their fingerprints (${done.length})`);
  ok(o.songs.every((s) => s.h === songKey(s.title, s.artist)), "each comes with the song's fingerprint for the sync");
  await me.e.tell({ k: "got", id: o.id, done, failed });

  // ---- a second device with the same name and password; and one with the wrong password
  ok(await until(() => phase() === "ipad", 90000), "the PC is ready for more devices");
  const ipad = device("Evan's iPad", { songs: songs.slice(0, 10).map((s) => ({ ...s, favorite: false, plays: 0, lastPlayed: undefined })), playlists: [], smart: [], history: [] });
  await ipad.e.signIn("evan", "correct horse battery");
  const ipadFavs = () => ipad.lib.songs.filter((s) => s.favorite).map(idx).join(",");
  ok(await until(async () => { await ipad.e.sync(); return ipadFavs() === "0,1,2" && !!ipad.lib.playlists.find((p) => p.name === "Gym") && ipad.lib.smart.some((m) => m.name === "Juice rotation"); }, 60000),
    "a second device signed in as evan gets the favorites, playlists and smart playlists: favorites " + ipadFavs() + ", playlists " + ipad.lib.playlists.map((p) => p.name).join(", "));
  ok(ipad.e.peers.length >= 2, "and sees the other devices: " + ipad.e.peers.map((p) => p.name).join(", "));
  const stranger = device("Wrong password", { songs: songs.slice(0, 10).map((s) => ({ ...s, favorite: false })), playlists: [], smart: [], history: [] });
  await stranger.e.signIn("evan", "correct horse batterY");
  for (let i = 0; i < 3; i++) { await stranger.e.sync(); await sleep(500); }
  ok(stranger.lib.songs.every((s) => !s.favorite) && stranger.lib.playlists.length === 0 && stranger.e.peers.length === 0, "with the wrong password: nothing comes through, and it can't see anyone");
  go(3);

  // ---- what the message board saw
  ok(await until(() => phase() === "done", 120000), "the PC finished");
  const board = await (await fetch(SERVER + "/_all")).json() as { notes: Record<string, { message: string }[]>; posts: number };
  const texts = Object.values(board.notes).flat().map((m) => m.message);
  // (short words like "Gym" turn up by chance inside long scrambled text, so only longer names are looked for;
  // that every note is nothing but scrambled letters is checked too)
  const names = all.flatMap((s) => [s.Title, s.Artist]).filter((x) => x && x.length >= 8).concat(["Juice rotation", "Long ones", "Evan's iPad", "Test iPhone", "correct horse"]);
  ok(!texts.some((t) => names.some((n) => t.includes(n))) && texts.every((t) => /^[A-Za-z0-9+/=.]+$/.test(t)), "no song, playlist or device names (or the password) on the message board — only scrambled notes");
  ok(texts.every((t) => t.startsWith("v1.") || t.startsWith("p1.")), `every note is locked (${texts.filter((t) => t.startsWith("p1.")).length} of ${texts.length} were parts of longer ones)`);
  console.log(`  notes left in all: ${board.posts} on ${Object.keys(board.notes).length} board names`);
  console.log(`PASSES ${pass} FAILS ${fail}`);
  process.exit(fail ? 1 : 0);
})();
