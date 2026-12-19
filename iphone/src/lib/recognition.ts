import type { Clip } from "./audioClip";
import type { SmartMatch } from "./smartLibrary";

// Use one in-memory multipart body. No copied files, song paths or query parameters.
export function auddRequest(clip: Clip, token: string) {
  const key = token.trim() || "test"; // AudD's public demo
  if (key.length > 512 || /[\r\n]/.test(key)) throw new Error("Invalid token");
  const boundary = "AURAclip" + Date.now().toString(36) + Math.random().toString(36).slice(2);
  const field = (name: string) => '--' + boundary + '\r\nContent-Disposition: form-data; name="' + name + '"';
  const mime = clip.kind === "mp3" ? "audio/mpeg" : "audio/wav";
  const encoder = new TextEncoder();
  const pre = encoder.encode(field("api_token") + "\r\n\r\n" + key + "\r\n" +
    field("return") + "\r\n\r\napple_music\r\n" + field("file") +
    '; filename="clip.' + clip.kind + '"\r\nContent-Type: ' + mime + "\r\n\r\n");
  const end = encoder.encode("\r\n--" + boundary + "--\r\n");
  const body = new Uint8Array(pre.length + clip.bytes.length + end.length);
  body.set(pre);
  body.set(clip.bytes, pre.length);
  body.set(end, pre.length + clip.bytes.length);
  return { body, headers: { "Content-Type": "multipart/form-data; boundary=" + boundary } };
}

function text(value: unknown) {
  return typeof value === "string" ? value.trim().slice(0, 500) : "";
}

function object(value: unknown): Record<string, unknown> {
  return value && typeof value === "object" ? value as Record<string, unknown> : {};
}

export function auddMatch(data: unknown): SmartMatch | null {
  const reply = object(data);
  if (reply.status !== "success" || !("result" in reply)) throw new Error("AudD unavailable");
  if (reply.result === null) return null;
  const found = object(reply.result), apple = object(found.apple_music);
  const title = text(found.title), artist = text(found.artist);
  if (!artist || !title) return null;
  const album = text(found.album) || text(apple.albumName) || undefined;
  const date = text(found.release_date) || text(apple.releaseDate);
  const year = Number(date.match(/^[1-9]\d{3}(?=-|$)/)?.[0]) || undefined;
  const art = text(object(apple.artwork).url).replace(/\{[wh]\}/g, "1000");
  const artwork = /^https:\/\/[a-z0-9.-]+\.mzstatic\.com\//i.test(art) ? art : undefined;
  const number = apple.trackNumber, millis = apple.durationInMillis;
  const track = typeof number === "number" && Number.isInteger(number) && number > 0 && number < 10000 ? number : undefined;
  const duration = typeof millis === "number" && isFinite(millis) && millis > 0 ? Math.round(millis / 1000) : undefined;
  return { title, artist, album, artwork, year, track, duration };
}
