// Bound reads even for a lossless album or a large ID3 picture. The only output
// is a run of complete MPEG audio frames or PCM with a new 44-byte WAV header.
type ReadAt = (offset: number, length: number) => Promise<Uint8Array>;
export type Clip = { kind: "mp3" | "wav"; bytes: Uint8Array };
const seconds = 12;

function label(data: Uint8Array, offset: number, length = 4) {
  return String.fromCharCode(...data.subarray(offset, offset + length));
}

function view(data: Uint8Array) {
  return new DataView(data.buffer, data.byteOffset, data.byteLength);
}

export async function audioClip(read: ReadAt, size: number): Promise<Clip | null> {
  if (!Number.isSafeInteger(size) || size < 12) return null;
  const head = await read(0, 12);
  if (label(head, 0) === "RIFF" && label(head, 8) === "WAVE") return waveClip(read, size);
  let offset = 0;
  if (label(head, 0, 3) === "ID3") {
    if (head.length < 10 || head[3] < 2 || head[3] > 4) return null;
    let tagSize = 0;
    for (const byte of head.subarray(6, 10)) {
      if (byte > 127) return null;
      tagSize = tagSize * 128 + byte;
    }
    offset = tagSize + 10 + (head[3] === 4 && (head[5] & 16) ? 10 : 0);
  } else if (!header(head, 0)) return null;
  if (offset >= size) return null;
  // At 320 kbps this covers 24 seconds. No ID3 section is read into the clip.
  return mp3Clip(await read(offset, Math.min(size - offset, 1024 * 1024)));
}

const high = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
const low = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
function header(data: Uint8Array, i: number) {
  if (i + 4 > data.length || data[i] !== 255 || (data[i + 1] & 0xe6) !== 0xe2) return;
  const version = (data[i + 1] >> 3) & 3;
  const b = data[i + 2];
  const rate = [44100, 48000, 32000][(b >> 2) & 3] / (version === 3 ? 1 : version === 2 ? 2 : 4);
  const kbps = (version === 3 ? high : low)[b >> 4];
  if (version === 1 || !rate || !kbps) return;
  const samples = version === 3 ? 1152 : 576;
  const length = Math.floor(samples * kbps * 125 / rate) + ((b >> 1) & 1);
  return { length, rate, samples };
}

function mp3Clip(data: Uint8Array): Clip | null {
  const first = header(data, 0);
  if (!first) return null;
  const { rate, samples } = first;
  // Drop the first frame, which can contain Xing/Info and the full song length.
  const offsets = [first.length];
  const limit = Math.floor(seconds * rate / samples);
  for (let i = first.length; offsets.length <= limit * 2;) {
    const frame = header(data, i);
    if (!frame || frame.rate !== rate || i + frame.length > data.length) break;
    i += frame.length;
    offsets.push(i);
  }
  const frames = offsets.length - 1;
  const count = Math.min(limit, frames);
  if (count * samples < rate * 5) return null;
  // Prefer the portion after the intro. Recompute every boundary for VBR.
  return { kind: "mp3", bytes: data.subarray(offsets[frames - count], offsets[frames]) };
}

async function waveClip(read: ReadAt, size: number): Promise<Clip | null> {
  let format: Uint8Array | undefined;
  for (let i = 12, chunks = 0; i + 8 <= size && chunks++ < 64;) {
    const chunk = await read(i, 8);
    if (chunk.length !== 8) return null;
    const n = view(chunk).getUint32(4, true);
    const kind = label(chunk, 0);
    i += 8;
    if (i + n > size) return null;
    if (kind === "fmt " && n >= 16) format = await read(i, 16);
    if (kind === "data" && format?.length === 16) {
      const fmt = view(format);
      const rate = fmt.getUint32(4, true), channels = fmt.getUint16(2, true), bits = fmt.getUint16(14, true);
      const block = channels * bits / 8;
      if (fmt.getUint16(0, true) !== 1 || ![1, 2].includes(channels) || ![8, 16, 24, 32].includes(bits)
        || rate < 8000 || rate > 96000 || fmt.getUint16(12, true) !== block
        || fmt.getUint32(8, true) !== block * rate) return null;
      const frames = Math.floor(n / block);
      const count = Math.min(rate * seconds, Math.floor(4_000_000 / block), frames - 1);
      if (count < rate * 5) return null;
      const start = Math.min(frames - count, rate * seconds);
      const pcm = await read(i + block * start, count * block);
      if (pcm.length !== count * block) return null;
      const bytes = new Uint8Array(44 + pcm.length);
      const wav = view(bytes);
      const ascii = (offset: number, text: string) => bytes.set(new TextEncoder().encode(text), offset);
      ascii(0, "RIFF");
      wav.setUint32(4, 36 + pcm.length, true);
      ascii(8, "WAVEfmt ");
      wav.setUint32(16, 16, true);
      bytes.set(format, 20);
      ascii(36, "data");
      wav.setUint32(40, pcm.length, true);
      bytes.set(pcm, 44);
      return { kind: "wav", bytes };
    }
    i += n + (n & 1);
  }
  return null;
}
