// Saving the cover picked in Find a cover (or from Photos / Files) on the phone, square.
import { ImageManipulator, SaveFormat } from "expo-image-manipulator";
import { File } from "expo-file-system";

import { Hit, urls } from "./coverSites";
import { coversFolder, ensure, web } from "./files";

export { SOURCES, searchCovers } from "./coverSites";
export type { Hit } from "./coverSites";

// ---- saving the picked picture
async function download(url: string, name: string): Promise<File> {
  ensure(coversFolder);
  const dest = new File(coversFolder, name);
  if (dest.exists) dest.delete();
  const f = await File.downloadFileAsync(url, dest);
  if (!f.exists || (f.size ?? 0) < 1000) throw new Error("no picture there");
  return f;
}

async function squareJpeg(src: string, name: string, cropTo?: { w: number; h: number }): Promise<string> {
  let ctx = ImageManipulator.manipulate(src);
  if (cropTo) {
    const side = Math.min(cropTo.w, cropTo.h);
    ctx = ctx.crop({ originX: Math.round((cropTo.w - side) / 2), originY: Math.round((cropTo.h - side) / 2), width: side, height: side });
  }
  const img = await ctx.renderAsync();
  let out = img;
  if (img.width > 1200) out = await ImageManipulator.manipulate(img).resize({ width: 1200 }).renderAsync();
  const saved = await out.saveAsync({ format: SaveFormat.JPEG, compress: 0.9 });
  ensure(coversFolder);
  const dest = new File(coversFolder, name);
  if (dest.exists) dest.delete();
  await new File(saved.uri).move(dest);
  return dest.uri;
}

// the full-size picture saved on the phone; returns its file
export async function saveHit(hit: Hit): Promise<string> {
  if (web) return hit.big.startsWith("yt:") ? hit.small : hit.big;
  const stamp = Date.now().toString(36);
  if (hit.big.startsWith("yt:")) {
    // the biggest picture the video has, with the black bars on the sides cut off
    const id = hit.big.slice(3);
    for (const size of ["maxresdefault", "sddefault", "hqdefault"]) {
      try {
        const f = await download(`${urls.ytimg}/vi/${id}/${size}.jpg`, `dl-${stamp}.jpg`);
        const img = await ImageManipulator.manipulate(f.uri).renderAsync();
        if (img.width < 400) { f.delete(); continue; }       // YouTube's "no picture" stand-in
        const uri = await squareJpeg(f.uri, `picked-${stamp}.jpg`, { w: img.width, h: img.height });
        try { f.delete(); } catch {}
        return uri;
      } catch {}
    }
    throw new Error("YouTube didn't give a picture for that video");
  }
  for (const url of [hit.big, hit.fallback, hit.small].filter((u): u is string => !!u)) {
    try {
      const f = await download(url, `dl-${stamp}`);
      const uri = await squareJpeg(f.uri, `picked-${stamp}.jpg`);
      try { f.delete(); } catch {}
      return uri;
    } catch {}
  }
  throw new Error("That site wouldn't give the picture");
}

// a picture from Photos or Files, made square-ish and saved
export async function savePicked(uri: string): Promise<string> {
  if (web) return uri;
  const img = await ImageManipulator.manipulate(uri).renderAsync();
  const ratio = img.width / img.height;
  return squareJpeg(uri, `picked-${Date.now().toString(36)}.jpg`, ratio > 1.15 || ratio < 0.87 ? { w: img.width, h: img.height } : undefined);
}
