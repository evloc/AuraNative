import assert from "node:assert/strict";
import { audioClip } from "../src/lib/audioClip";
import { auddMatch, auddRequest } from "../src/lib/recognition";

async function read(buf: Buffer, reads: number[] = []) {
  return audioClip(async (pos, length) => {
    assert.ok(length > 0 && length <= 4_000_000 && pos + length <= buf.length);
    reads.push(pos);
    return buf.subarray(pos, pos + length);
  }, buf.length);
}

function mp3(vbr = false) {
  // ID3v2.4 tag with 2 MiB picture and footer. The first MPEG frame is Info.
  const tag = Buffer.alloc(10 + 2 ** 21 + 10, 88);
  tag.set([73, 68, 51, 4, 0, 16, 1, 0, 0, 0]);
  tag.write("PRIVATE_TAG", 10);
  const frames = Array.from({ length: 990 }, (_, i) => {
    const slow = vbr && i % 2 === 1;
    const buf = Buffer.alloc((slow ? 288 : 384) + i % 2, 7);
    buf.set([255, 251, (slow ? 0x74 : 0x94) | ((i % 2) << 1), 0]);
    if (!i) buf.write("Info", 36);
    return buf;
  });
  return { tag, frames, file: Buffer.concat([tag, ...frames, Buffer.from("TRAILER")]) };
}

function wav() {
  const format = Buffer.alloc(36);
  format.write("RIFF");
  format.write("WAVEfmt ", 8);
  format.writeUInt32LE(16, 16);
  format.writeUInt16LE(1, 20);
  format.writeUInt16LE(1, 22);
  format.writeUInt32LE(16000, 24);
  format.writeUInt32LE(32000, 28);
  format.writeUInt16LE(2, 32);
  format.writeUInt16LE(16, 34);
  const tags = Buffer.from("LIST\x0b\0\0\0PRIVATE_TAG\0");
  const data = Buffer.alloc(8 + 32000 * 30, 6);
  data.write("data"); data.writeUInt32LE(data.length - 8, 4);
  format.writeUInt32LE(format.length + tags.length + data.length - 8, 4);
  return Buffer.concat([format, tags, data]);
}

async function main() {
  for (const vbr of [false, true]) {
    const { file, frames, tag } = mp3(vbr);
    const reads: number[] = [];
    const clip = await read(file, reads);
    assert.ok(clip && clip.kind === "mp3");
    assert.deepEqual(reads, [0, tag.length]);
    assert.deepEqual(Buffer.from(clip.bytes), Buffer.concat(frames.slice(490)));
    const short = await read(Buffer.concat(frames.slice(0, 250)));
    assert.ok(short && !Buffer.from(short.bytes).includes("Info"));
    assert.equal(await read(Buffer.concat(frames.slice(0, 120))), null);
    const { body, headers } = auddRequest(clip, vbr ? " my-token " : "");
    const parts = await new Response(body, { headers }).formData();
    assert.deepEqual([...parts.keys()], ["api_token", "return", "file"]);
    assert.equal(parts.get("api_token"), vbr ? "my-token" : "test");
    assert.equal(parts.get("return"), "apple_music");
    const sent = parts.get("file") as File;
    assert.equal(sent.name, "clip.mp3");
    assert.equal(sent.type, "audio/mpeg");
    assert.deepEqual(Buffer.from(await sent.arrayBuffer()), Buffer.from(clip.bytes));
    assert.throws(() => auddRequest(clip, "a\nb"));
    file[6] = 128;
    assert.equal(await read(file), null);
  }
  const wave = wav();
  const clip = await read(wave);
  assert.ok(clip && clip.kind === "wav");
  const bytes = Buffer.from(clip.bytes);
  assert.equal(bytes.length, 44 + 12 * 32000);
  assert.equal(bytes.readUInt32LE(4), bytes.length - 8);
  assert.equal(bytes.readUInt32LE(40), bytes.length - 44);
  assert.ok(!bytes.includes("PRIVATE_TAG"));
  assert.equal(await read(wave.subarray(0, wave.length - 500)), null);
  wave.writeUInt16LE(3, 20); // unsupported float
  assert.equal(await read(wave), null);
  assert.equal(await read(Buffer.alloc(512)), null);
  assert.equal(await read(Buffer.from("ID3")), null);
  assert.equal(auddMatch({ status: "success", result: null }), null);
  assert.throws(() => auddMatch({ status: "error", error: { error_message: "PRIVATE" } }), /^Error: AudD unavailable$/);
  const result = { artist: " Band ", title: "Song", release_date: "2024-01-01", apple_music: {
    albumName: "Album", trackNumber: 2, durationInMillis: 141900, artwork: { url: "https://is1.mzstatic.com/path/{w}x{h}.jpg" } } };
  assert.deepEqual(auddMatch({ status: "success", result }), {
    title: "Song", artist: "Band", album: "Album", year: 2024, duration: 142, track: 2,
    artwork: "https://is1.mzstatic.com/path/1000x1000.jpg" });
  result.apple_music.artwork.url = "https://is1.mzstatic.com.example.com/picture.jpg";
  assert.equal(auddMatch({ status: "success", result })?.artwork, undefined);
  console.log("Recognition passed — MP3, VBR, ID3, PCM WAV, multipart, metadata and service errors.");
}

main().catch(err => { console.error(err); process.exitCode = 1; });
