// Index by size first. Hash old files lazily, only when an import is the
// same size. A failed read is never evidence that two songs are identical.
type Candidate = { id: string; uri: string; digest?: string };
export class FileIndex {
  private pending = new Map<number, Candidate[]>();
  private known = new Map<string, string>();

  add(size: number, file: Candidate) {
    if (!(size > 0)) return;
    if (file.digest) this.known.set(size + ":" + file.digest, file.id);
    else {
      let bucket = this.pending.get(size);
      if (!bucket) this.pending.set(size, bucket = []);
      bucket.push(file);
    }
  }

  async match(size: number, digest: string | undefined, read: (uri: string) => Promise<string | undefined>) {
    if (!digest || !size) return;
    const key = size + ":" + digest;
    if (this.known.has(key)) return this.known.get(key);
    const pending = this.pending.get(size);
    while (pending?.length) {
      const entry = pending.pop()!;
      const other = await read(entry.uri);
      if (other) this.known.set(size + ":" + other, entry.id);
      if (digest === other) return entry.id;
    }
  }
}

export const fileKey = (s: string) => s.normalize("NFC").trim().toLowerCase();
export const stemKey = (name: string) => fileKey(name.replace(/\.[^/.]+$/, ""));

// Mark ambiguous names instead of guessing which library entry owns a file.
export function indexUnique<T>(map: Map<string, T | null>, key: string, value: T) {
  if (key) map.set(key, map.has(key) ? null : value);
}
