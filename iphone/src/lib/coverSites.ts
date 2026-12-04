// Find a cover: the same places AURA on the PC looks — Apple Music, Deezer, YouTube (fan uploads
// of unreleased songs usually show the cover), pictures from across the web, Last.fm, Genius and
// MusicBrainz. Each site is asked at once; whatever answers shows up.
// (Nothing iPhone-only in here, so it can be tested on a computer.)

export type Hit = { source: string; title: string; artist: string; small: string; big: string; fallback?: string };

export const SOURCES = ["Apple Music", "Deezer", "YouTube", "Web", "Last.fm", "Genius", "MusicBrainz"];

// where each site is (changed only for testing)
export const urls = {
  itunes: "https://itunes.apple.com",
  deezer: "https://api.deezer.com",
  youtube: "https://www.youtube.com",
  ytimg: "https://i.ytimg.com",
  bing: "https://www.bing.com",
  lastfm: "https://www.last.fm",
  genius: "https://genius.com",
  mb: "https://musicbrainz.org",
  caa: "https://coverartarchive.org",
};

const BROWSER = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1";
const APP = "AURA-iPhone/1.0 ( https://github.com/evloc/AuraNative )";

async function get(url: string, ua = APP, accept = "application/json", ms = 10000): Promise<string> {
  const ctl = new AbortController();
  const t = setTimeout(() => ctl.abort(), ms);
  try {
    const r = await fetch(url, { headers: { "User-Agent": ua, Accept: accept, "Accept-Language": "en-US,en;q=0.9" }, signal: ctl.signal });
    if (!r.ok) throw new Error(`${r.status}`);
    return await r.text();
  } finally { clearTimeout(t); }
}

export function htmlDecode(s: string): string {
  return s.replace(/&(#x?[0-9a-f]+|[a-z]+);/gi, (m, e: string) => {
    if (e[0] === "#") { const n = e[1] === "x" || e[1] === "X" ? parseInt(e.slice(2), 16) : parseInt(e.slice(1), 10); return isFinite(n) ? String.fromCodePoint(n) : m; }
    return ({ amp: "&", lt: "<", gt: ">", quot: '"', apos: "'", nbsp: " " } as Record<string, string>)[e.toLowerCase()] ?? m;
  });
}

// JSON text inside a page ("&" and friends)
function unescapeJson(s: string): string {
  try { return JSON.parse(`"${s}"`); } catch { return s; }
}

const q = encodeURIComponent;

async function apple(text: string): Promise<Hit[]> {
  const one = async (entity: string, limit: number) => {
    const j = JSON.parse(await get(`${urls.itunes}/search?media=music&entity=${entity}&limit=${limit}&term=${q(text)}`));
    return ((j.results ?? []) as any[]).filter((r) => r.artworkUrl100).map((r) => ({
      source: "Apple Music", title: r.collectionName ?? r.trackName ?? "", artist: r.artistName ?? "",
      small: String(r.artworkUrl100).replace("100x100bb", "300x300bb"), big: String(r.artworkUrl100).replace("100x100bb", "1000x1000bb"),
    }));
  };
  const [a, b] = await Promise.all([one("album", 12), one("song", 8).catch(() => [] as Hit[])]);
  return [...a, ...b];
}

async function deezer(text: string): Promise<Hit[]> {
  const [al, tr] = await Promise.all([
    get(`${urls.deezer}/search/album?limit=12&q=${q(text)}`).then((t) => JSON.parse(t).data ?? []),
    get(`${urls.deezer}/search?limit=10&q=${q(text)}`).then((t) => JSON.parse(t).data ?? []).catch(() => []),
  ]);
  return [
    ...(al as any[]).filter((r) => r.cover_xl).map((r) => ({ source: "Deezer", title: r.title ?? "", artist: r.artist?.name ?? "", small: r.cover_medium ?? r.cover_xl, big: r.cover_xl })),
    ...(tr as any[]).filter((r) => r.album?.cover_xl).map((r) => ({ source: "Deezer", title: r.album.title ?? r.title ?? "", artist: r.artist?.name ?? "", small: r.album.cover_medium ?? r.album.cover_xl, big: r.album.cover_xl })),
  ];
}

export async function youtube(text: string, html?: string): Promise<Hit[]> {
  html ??= await get(`${urls.youtube}/results?hl=en&search_query=${q(text)}`, BROWSER, "text/html");
  const out: Hit[] = [];
  const re = /"videoRenderer":\{"videoId":"([\w-]{11})"[\s\S]{0,1500}?"title":\{"runs":\[\{"text":"((?:[^"\\]|\\.)*)"/g;
  let m: RegExpExecArray | null;
  const seen = new Set<string>();
  while ((m = re.exec(html)) && out.length < 12) {
    if (seen.has(m[1])) continue;
    seen.add(m[1]);
    out.push({ source: "YouTube", title: unescapeJson(m[2]), artist: "YouTube", small: `${urls.ytimg}/vi/${m[1]}/mqdefault.jpg`, big: `yt:${m[1]}` });
  }
  return out;
}

export async function bing(text: string, html?: string): Promise<Hit[]> {
  html ??= await get(`${urls.bing}/images/async?q=${q(text)}&first=0&count=30&adlt=moderate&qft=+filterui:aspect-square`, BROWSER, "text/html");
  const out: Hit[] = [];
  const re = /\bm="(\{[^"]*\})"/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(html)) && out.length < 16) {
    try {
      const j = JSON.parse(htmlDecode(m[1]));
      if (!j.murl || !j.turl) continue;
      let host = "";
      try { host = String(j.purl ?? "").replace(/^https?:\/\/(www\.)?/, "").split("/")[0]; } catch {}
      out.push({ source: "Web", title: String(j.t ?? "").replace(/[-]/g, "").trim(), artist: host, small: j.turl, big: j.murl, fallback: j.turl });
    } catch {}
  }
  return out;
}

export async function lastfm(text: string, html?: string): Promise<Hit[]> {
  html ??= await get(`${urls.lastfm}/search/albums?q=${q(text)}`, BROWSER, "text/html");
  const out: Hit[] = [];
  for (const block of html.split("album-result-inner").slice(1)) {
    const img = /album-result-image"\s*src="(https?:\/\/[^"]+\/i\/u\/)[^/"]+\/([0-9a-f]{20,})(\.\w+)?"/.exec(block);
    const title = /album-result-heading">\s*<a[^>]*>([^<]+)<\/a>/.exec(block);
    const artist = /album-result-artist">\s*<a[^>]*>([^<]+)<\/a>/.exec(block);
    if (!img || !title || img[2] === "2a96cbd8b46e442fc41c2b86b821562f") continue;     // Last.fm's empty star picture
    const ext = img[3] ?? ".jpg";
    out.push({ source: "Last.fm", title: htmlDecode(title[1].trim()), artist: artist ? htmlDecode(artist[1].trim()) : "", small: `${img[1]}300x300/${img[2]}${ext}`, big: `${img[1]}770x0/${img[2]}${ext}` });
  }
  return out.slice(0, 10);
}

async function genius(text: string): Promise<Hit[]> {
  const j = JSON.parse(await get(`${urls.genius}/api/search/multi?per_page=5&q=${q(text)}`, BROWSER, "application/json, text/plain, */*"));
  const out: Hit[] = [];
  for (const sec of j.response?.sections ?? []) for (const h of sec.hits ?? []) {
    const r = h.result;
    if (!r) continue;
    if (h.type === "song" && r.song_art_image_url && !/default_cover/.test(r.song_art_image_url))
      out.push({ source: "Genius", title: r.title ?? "", artist: r.primary_artist?.name ?? r.artist_names ?? "", small: r.song_art_image_thumbnail_url ?? r.song_art_image_url, big: r.song_art_image_url });
    else if (h.type === "album" && r.cover_art_url && !/default_cover/.test(r.cover_art_url))
      out.push({ source: "Genius", title: r.name ?? "", artist: r.artist?.name ?? "", small: r.cover_art_thumbnail_url ?? r.cover_art_url, big: r.cover_art_url });
  }
  return out;
}

async function musicbrainz(text: string): Promise<Hit[]> {
  const j = JSON.parse(await get(`${urls.mb}/ws/2/release-group?fmt=json&limit=8&query=${q(text)}`));
  return ((j["release-groups"] ?? []) as any[]).filter((g) => (g.score ?? 100) >= 60).map((g) => ({
    source: "MusicBrainz", title: g.title ?? "", artist: g["artist-credit"]?.[0]?.name ?? "",
    small: `${urls.caa}/release-group/${g.id}/front-250`, big: `${urls.caa}/release-group/${g.id}/front-1200`,
  }));
}

const RUN: Record<string, (t: string) => Promise<Hit[]>> = {
  "Apple Music": apple, Deezer: deezer, YouTube: (t) => youtube(t), Web: (t) => bing(t), "Last.fm": (t) => lastfm(t), Genius: genius, MusicBrainz: musicbrainz,
};

// every site at once; results arrive as each answers, and the sites take turns at the top
export async function searchCovers(text: string, onUpdate: (hits: Hit[], waiting: number, failed: string[]) => void) {
  const per = new Map<string, Hit[]>();
  const failed: string[] = [];
  let waiting = SOURCES.length;
  const mixed = () => {
    const out: Hit[] = [], seen = new Set<string>();
    const lists = SOURCES.map((s) => per.get(s) ?? []);
    for (let i = 0; out.length < 90; i++) {
      let any = false;
      for (const l of lists) if (i < l.length) {
        any = true;
        const k = l[i].big;
        if (!seen.has(k)) { seen.add(k); out.push(l[i]); }
      }
      if (!any) break;
    }
    return out;
  };
  await Promise.all(SOURCES.map(async (name) => {
    try { per.set(name, await RUN[name](text)); }
    catch (e) { failed.push(name); console.warn(`Find a cover: ${name}`, e); }
    waiting--;
    onUpdate(mixed(), waiting, failed);
  }));
}

