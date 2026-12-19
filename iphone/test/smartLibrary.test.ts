import assert from "node:assert/strict";
import { albumCover, changes, defaults, draftFor, queryFor, reviewWarning, safeToApply, scanLibrary, searchCatalog, versions } from "../src/lib/smartLibrary";
import type { Song } from "../src/lib/types";

const song: Song = {
  id: "local", title: "Daybreak", artist: "Noon", duration: 180, addedAt: 1234, plays: 30,
  lyrics: "saved", favorite: true, era: "Custom", uri: "file:///music/private.mp3", coverUri: "file:///picked-custom.jpg",
};
const partial = { ...song, id: "other", artist: "Unknown Artist", album: "Unknown Album", coverUri: undefined };
const complete = { ...song, id: "full", album: "Blue", track: 5, year: 2001 };
const suggestion = { title: "Daybreak (Live)", artist: "Evening", album: "Red", year: 2025, track: 7 };
const draft = draftFor(suggestion);
const result = {
  trackName: song.title, artistName: song.artist, collectionName: "Blue", trackTimeMillis: 180000,
  releaseDate: "2001-05-05T00:00:00Z", trackNumber: 5,
};

async function run() {
  const real = globalThis.fetch;
  const requests: URL[] = [];
  globalThis.fetch = async (url) => {
    requests.push(new URL(String(url)));
    return Response.json({ results: [result] });
  };
  try {
    const scan = scanLibrary([partial, song, complete]);
    assert.deepEqual(scan[0].gaps, ["artist", "album", "year", "track"]);
    assert.equal(scan[0].cover, true);
    assert.equal(scan[1].cover, false);
    assert.deepEqual(scan[2].gaps, []);
    assert.deepEqual(scanLibrary([{ ...complete, title: "Unknown Artist" }])[0].gaps, [], "preserve a title that resembles an artist placeholder");
    assert.equal(albumCover(partial, [song, complete]), undefined);
    assert.equal(albumCover({ ...song, album: "blue", coverUri: undefined }, [complete]), complete.coverUri);
    assert.equal(albumCover({ ...song, album: "Blue", artist: "Other", coverUri: undefined }, [complete]), undefined);
    assert.equal(queryFor(partial), song.title);
    assert.equal(queryFor(suggestion, true), "Evening Red");
    assert.equal(requests.length, 0, "local scan must work offline");

    assert.match(reviewWarning(song, suggestion), /version/);
    assert.match(reviewWarning(song, { ...song, duration: 234 }), /54 seconds/);
    assert.deepEqual(changes(song, draft, defaults(song, draft, suggestion)), {}, "no automatic selection for another version");
    assert.equal(defaults(song, draftFor(complete), complete).album, true);
    assert.deepEqual(changes(complete, draft, defaults(complete, draft)), {}, "keep all existing tags and artwork");
    assert.deepEqual(changes(song, draft, defaults(song, draft)), { album: "Red", year: 2025, track: 7 });
    const picked = { ...defaults(partial, draft), year: false, track: false };
    const patch = changes(partial, draft, picked);
    assert.deepEqual(patch, { album: "Red", artist: "Evening" });
    assert.deepEqual(changes(song, { ...draft, title: "  New  " }, { ...defaults(complete, draft), title: true }), { title: "New" });
    assert.throws(() => changes(song, { ...draft, year: "199X" }, defaults(song, draft)), /year/);
    assert.throws(() => changes(song, { ...draft, track: "-1" }, defaults(song, draft)), /track/);
    assert.equal(safeToApply(partial, undefined, patch), false);
    assert.equal(safeToApply(partial, { ...partial, uri: "file:///replacement.mp3" }, patch), false);
    assert.equal(safeToApply(partial, { ...partial, title: "New" }, patch), false);
    assert.equal(safeToApply(partial, { ...partial, artist: "Edited" }, patch), false);
    assert.equal(safeToApply(partial, { ...partial, plays: 31 }, patch), true);
    assert.equal(safeToApply(partial, { ...partial, coverUri: "picked" }, { coverUri: "new art" }), false);

    const live = { ...result, trackName: "Daybreak (Live)" };
    const long = { ...result, trackTimeMillis: 220000 };
    const found = versions({ results: [null, {}, live, long, result, { ...result }, { ...result, kind: "movie" }] }, song);
    assert.equal(found.length, 3, "retain other versions, discard duplicates and invalid results");
    assert.equal(found[0].duration, 180);
    assert.equal(found[0].year, 2001);
    assert.equal(found[0].track, 5);
    assert.throws(() => versions({ error: "missing" }, song));
    assert.deepEqual(await searchCatalog(" ", song, new AbortController()), []);
    const term = "A & B + Café";
    assert.equal((await searchCatalog(term, song, new AbortController())).length, 1);
    assert.equal(requests.length, 1);
    assert.equal(requests[0].searchParams.get("term"), term);
    assert.equal(requests[0].hostname, "itunes.apple.com");
    assert(!requests[0].href.includes("private.mp3"));
    globalThis.fetch = async () => new Response(null, { status: 429 });
    await assert.rejects(searchCatalog("title", song, new AbortController()));
    console.log("PASS Smart Library scan, artwork, selective edits, conflicts and catalog results");
  } finally { globalThis.fetch = real; }
}
void run().catch(error => { console.error(error); process.exitCode = 1; });
