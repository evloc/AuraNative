// Each section has one live value and one previous good value. Keep the old
// keys readable by earlier releases. Never overwrite unreadable data on boot.
type Storage = {
  getItem(key: string): Promise<string | null>;
  setItem(key: string, value: string): Promise<void>;
};

async function retry<T>(op: () => Promise<T>): Promise<T> {
  try { return await op(); }
  catch { await new Promise((resolve) => setTimeout(resolve, 150)); return op(); }
}

export function snapshots(storage: Storage, notify: (text: string) => void) {
  const tails = new Map<string, Promise<boolean>>();
  const recovered = new Set<string>();
  const failures = new Set<string>();
  const backup = (key: string) => key + "_PREVIOUS";

  async function read<T>(key: string, valid: (x: unknown) => boolean): Promise<T | null> {
    let damaged = false;
    for (const k of [key, backup(key)]) {
      // A temporary read error is different from a missing or damaged value.
      const raw = await retry(() => storage.getItem(k));
      if (raw === null) continue;
      try {
        const parsed = JSON.parse(raw);
        if (!valid(parsed)) { damaged = true; continue; }
        if (k !== key) {
          recovered.add(key);
          notify("AURA recovered " + key.slice(6).toLowerCase() + " from the previous save.");
        }
        return parsed as T;
      } catch { damaged = true; }
    }
    if (damaged) throw new Error("No readable save for " + key);
    return null;
  }

  function write(key: string, value: unknown): Promise<boolean> {
    const previous = tails.get(key) ?? Promise.resolve(true);
    const current = previous.then(async () => {
      try {
        const text = JSON.stringify(value);
        if (!recovered.has(key)) {
          const old = await retry(() => storage.getItem(key));
          if (old !== text) await retry(() => storage.setItem(backup(key), old ?? text));
        }
        await retry(() => storage.setItem(key, text));
        recovered.delete(key);
        failures.delete(key);
        return true;
      } catch {
        if (!failures.has(key)) notify("AURA couldn't save " + key.slice(6).toLowerCase() + ". Check free space. Your changes are still in memory.");
        failures.add(key);
        return false;
      }
    });
    tails.set(key, current);
    return current;
  }
  return { read, write, pending: () => Promise.all(tails.values()) };
}
