import { inflate } from "pako";

import { rgbToHex } from "../ui/theme";

// ---- a small PNG reader (8-bit RGB/RGBA, which is what the shrunk picture is saved as)
export function decodePng(bytes: Uint8Array): { w: number; h: number; px: Uint8Array; ch: number } | null {
  if (bytes.length < 33 || bytes[0] !== 0x89 || bytes[1] !== 0x50) return null;
  const dv = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  let p = 8, w = 0, h = 0, depth = 0, type = 0;
  const idat: Uint8Array[] = [];
  while (p + 8 <= bytes.length) {
    const len = dv.getUint32(p), kind = String.fromCharCode(bytes[p + 4], bytes[p + 5], bytes[p + 6], bytes[p + 7]);
    const data = bytes.subarray(p + 8, p + 8 + len);
    if (kind === "IHDR") { w = dv.getUint32(p + 8); h = dv.getUint32(p + 12); depth = bytes[p + 16]; type = bytes[p + 17]; }
    else if (kind === "IDAT") idat.push(data);
    else if (kind === "IEND") break;
    p += 12 + len;
  }
  const ch = type === 6 ? 4 : type === 2 ? 3 : type === 4 ? 2 : type === 0 ? 1 : 0;
  if (!w || !h || depth !== 8 || !ch) return null;
  const all = new Uint8Array(idat.reduce((n, d) => n + d.length, 0));
  let o = 0; for (const d of idat) { all.set(d, o); o += d.length; }
  const raw = inflate(all);
  const stride = w * ch, px = new Uint8Array(stride * h);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)], src = y * (stride + 1) + 1, row = y * stride, prev = row - stride;
    for (let x = 0; x < stride; x++) {
      const v = raw[src + x], a = x >= ch ? px[row + x - ch] : 0, b = y > 0 ? px[prev + x] : 0, c = x >= ch && y > 0 ? px[prev + x - ch] : 0;
      let out = v;
      if (f === 1) out = v + a;
      else if (f === 2) out = v + b;
      else if (f === 3) out = v + ((a + b) >> 1);
      else if (f === 4) { const pp = a + b - c, pa = Math.abs(pp - a), pb = Math.abs(pp - b), pc = Math.abs(pp - c); out = v + (pa <= pb && pa <= pc ? a : pb <= pc ? b : c); }
      px[row + x] = out & 255;
    }
  }
  return { w, h, px, ch };
}

function rgbToHsl(r: number, g: number, b: number): [number, number, number] {
  r /= 255; g /= 255; b /= 255;
  const max = Math.max(r, g, b), min = Math.min(r, g, b), l = (max + min) / 2;
  if (max === min) return [0, 0, l];
  const d = max - min, s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
  const h = max === r ? (g - b) / d + (g < b ? 6 : 0) : max === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return [h * 60, s, l];
}

function hslToHex(h: number, s: number, l: number): string {
  const k = (n: number) => (n + h / 30) % 12, a = s * Math.min(l, 1 - l);
  const f = (n: number) => l - a * Math.max(-1, Math.min(k(n) - 3, Math.min(9 - k(n), 1)));
  return rgbToHex(f(0) * 255, f(8) * 255, f(4) * 255);
}

// the liveliest color among the pixels, made bright enough to read on AURA's dark background
export function pickAccent(px: Uint8Array, ch: number): string {
  const buckets = new Array(24).fill(0).map(() => ({ w: 0, r: 0, g: 0, b: 0 }));
  for (let i = 0; i + 2 < px.length; i += ch) {
    if (ch === 4 && px[i + 3] < 128) continue;
    const r = px[i], g = px[i + 1], b = px[i + 2];
    const [h, s, l] = rgbToHsl(r, g, b);
    if (s < 0.22 || l < 0.12 || l > 0.92) continue;
    const weight = s * (1 - Math.abs(l - 0.5) * 1.4);
    const k = buckets[Math.floor(h / 15) % 24];
    k.w += weight; k.r += r * weight; k.g += g * weight; k.b += b * weight;
  }
  // neighbouring hues count together, so a gradient of reds beats one stray blue pixel
  let best = -1, bestW = 0;
  for (let i = 0; i < 24; i++) {
    const w = buckets[i].w + 0.5 * (buckets[(i + 23) % 24].w + buckets[(i + 1) % 24].w);
    if (w > bestW) { bestW = w; best = i; }
  }
  const pixels = px.length / ch;
  if (best < 0 || bestW < pixels * 0.015) return "";
  const k = buckets[best];
  const [h, s, l] = rgbToHsl(k.r / k.w, k.g / k.w, k.b / k.w);
  return hslToHex(h, Math.max(0.55, Math.min(0.95, s)), Math.max(0.52, Math.min(0.66, l)));
}

