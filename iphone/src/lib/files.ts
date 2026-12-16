// Where AURA keeps things on the phone. The folder names are the same as the first iPhone
// AURA (AuraClean), so songs added there are still found after this version is installed.
import { Directory, File, Paths } from "expo-file-system";
import { Platform } from "react-native";

export const web = Platform.OS === "web";

function folder(name: string, base: "document" | "cache" = "document"): Directory {
  return new Directory(base === "document" ? Paths.document : Paths.cache, name);
}

export const musicFolder = web ? (null as unknown as Directory) : folder("AURAMusic");
export const coversFolder = web ? (null as unknown as Directory) : folder("AURACovers");
export const roomFolder = web ? (null as unknown as Directory) : folder("AURARoom", "cache");

export function ensure(d: Directory) {
  if (web || !d) return;
  try { d.create({ idempotent: true, intermediates: true }); } catch {}
}

// iOS keeps an app's files under a path that can change when the app is updated or
// reinstalled, so a saved file:// address can go stale while the file is still there.
// Look the file up again by its name in the folders it can be in.
export function rebase(uri: string | undefined): string | undefined {
  if (!uri || web) return uri;
  if (!uri.startsWith("file:")) return uri;
  try { if (new File(uri).exists) return uri; } catch {}
  let name = uri.split("?")[0].split("/").pop() ?? "";
  try { name = decodeURIComponent(name); } catch {}
  if (!name) return undefined;
  for (const f of [musicFolder, coversFolder]) {
    try { const file = new File(f, name); if (file.exists) return file.uri; } catch {}
  }
  // not found: keep the old address (it's never thrown away, so a later look can still find it)
  return uri;
}

export function fileExists(uri: string | undefined): boolean {
  if (!uri) return false;
  if (web || !uri.startsWith("file:")) return true;
  try { return new File(uri).exists; } catch { return false; }
}

export function deleteFile(uri: string | undefined) {
  if (!uri || web || !uri.startsWith("file:")) return;
  try { const f = new File(uri); if (f.exists) f.delete(); } catch {}
}

export function base64ToBytes(b64: string): Uint8Array {
  const bin = (globalThis as any).atob(b64) as string;
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

// a picture (base64, a data: address, or bytes) saved as a file in the covers folder
export function saveCover(name: string, data: string | Uint8Array, ext = "jpg"): string | undefined {
  if (web) return typeof data === "string" ? (data.startsWith("data:") ? data : `data:image/jpeg;base64,${data}`) : undefined;
  try {
    const bytes = typeof data === "string" ? base64ToBytes(data.startsWith("data:") ? data.slice(data.indexOf(",") + 1) : data) : data;
    if (bytes.length < 64) return undefined;
    ensure(coversFolder);
    const f = new File(coversFolder, `${name}.${ext}`);
    if (f.exists) f.delete();
    f.create();
    f.writeSync(bytes);
    return f.uri;
  } catch (e) {
    console.warn("AURA couldn't save a cover:", e);
    return undefined;
  }
}

export function extOf(name: string): string {
  const m = /\.([a-z0-9]{1,5})$/i.exec(name.split("?")[0]);
  return m ? m[1].toLowerCase() : "";
}
