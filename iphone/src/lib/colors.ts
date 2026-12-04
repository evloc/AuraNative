// The color of a cover: AURA's buttons, glow and Now Playing take the playing song's color,
// like on the PC. The cover is shrunk to a few pixels and the liveliest color is picked.
import { ImageManipulator, SaveFormat } from "expo-image-manipulator";

import { base64ToBytes, web } from "./files";

import { decodePng, pickAccent } from "./png";

export { decodePng, pickAccent };

const cache = new Map<string, Promise<string>>();

export function accentOf(coverUri: string | undefined): Promise<string> {
  if (!coverUri || web) return Promise.resolve("");
  let p = cache.get(coverUri);
  if (!p) {
    p = (async () => {
      try {
        const img = await ImageManipulator.manipulate(coverUri).resize({ width: 24, height: 24 }).renderAsync();
        const out = await img.saveAsync({ format: SaveFormat.PNG, base64: true });
        const png = out.base64 ? decodePng(base64ToBytes(out.base64)) : null;
        return png ? pickAccent(png.px, png.ch) : "";
      } catch (e) {
        console.warn("AURA couldn't read a cover's color:", e);
        return "";
      }
    })();
    cache.set(coverUri, p);
  }
  return p;
}
