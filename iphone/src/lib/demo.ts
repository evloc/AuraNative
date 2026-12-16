// Made-up songs with drawn covers, only for looking at AURA's screens in a web browser on a
// computer (opened with ?demo). Never used on the phone.
import { getPlayer } from "./player";
import { seed } from "./store";
import { HistoryEntry, Playlist, Song } from "./types";

const PAL: [string, string][] = [["#ff5a36", "#3a0d06"], ["#7c5cff", "#120a33"], ["#1fb8a6", "#05211e"], ["#ffb020", "#2b1700"], ["#ff3d8b", "#2b0616"], ["#2f8bff", "#06142b"], ["#9be15d", "#0f2306"], ["#e0e0e0", "#1a1a1a"]];

function art(label: string, i: number): string {
  const [a, b] = PAL[i % PAL.length];
  const rings = Array.from({ length: 6 }, (_, k) => `<circle cx="150" cy="150" r="${30 + k * 20}" fill="none" stroke="${a}" stroke-opacity="${0.55 - k * 0.07}" stroke-width="3"/>`).join("");
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="300" height="300"><defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="${a}"/><stop offset="1" stop-color="${b}"/></linearGradient></defs><rect width="300" height="300" fill="url(#g)"/>${rings}<text x="22" y="270" font-family="Helvetica,Arial" font-weight="800" font-size="30" fill="#fff">${label}</text></svg>`;
  return "data:image/svg+xml;utf8," + encodeURIComponent(svg);
}

export async function seedDemo() {
  const albums = [
    { album: "Night Drive", artist: "Juice WRLD", era: "Death Race for Love", year: 2019, n: 6, c: 0 },
    { album: "Lucid Tapes", artist: "Juice WRLD", era: "Goodbye & Good Riddance", year: 2018, n: 5, c: 4 },
    { album: "Purple Hours", artist: "Lil Uzi Vert", n: 4, year: 2020, c: 1 },
    { album: "Ocean Room", artist: "Frank Ocean", n: 4, year: 2016, c: 2 },
    { album: "Gold Static", artist: "Travis Scott", n: 4, year: 2018, c: 3 },
    { album: "Blue Hour", artist: "The Weeknd", n: 3, year: 2020, c: 5 },
  ];
  const titles = ["Underworld", "Wishing Well Demo", "Fast Lane", "Hide Away", "Righteous Night", "No Vanity", "Burn Slow", "Glass House", "Moonwalk", "Cold Summer", "Drift", "Static", "Paper Hearts", "Gravity", "Aftershow", "Late Bloom", "Overdrive", "Silhouette", "Echoes", "Low Battery", "Nightcall", "Cloud Nine", "Kaleidoscope", "Afterglow", "Last Call", "Signals"];
  const accents = ["#FF6A45", "#8E73FF", "#2CC9B5", "#FFB52E", "#FF4F95", "#3D95FF"];
  const songs: Song[] = [];
  let t = 0;
  albums.forEach((al, ai) => {
    const cover = art(al.album, al.c);
    for (let k = 0; k < al.n; k++) {
      const title = titles[t++ % titles.length];
      songs.push({
        id: `d${ai}-${k}`, title, artist: k === 2 ? `${al.artist} feat. Halsey` : al.artist, album: al.album, era: al.era, year: al.year, track: k + 1,
        uri: "https://example.invalid/song.mp3", coverUri: cover, accent: accents[al.c % accents.length], duration: 150 + ((ai * 37 + k * 23) % 90),
        addedAt: Date.now() - (ai * 5 + k) * 86400000, plays: Math.max(0, 40 - ai * 7 - k * 3), favorite: (ai + k) % 4 === 0,
        lastPlayed: Date.now() - (ai + k) * 3600000,
        lyrics: k === 0 && ai === 0 ? "[00:00.50]Yeah, yeah\n[00:04.00]Driving through the city with the windows down\n[00:08.20]Every light is turning gold around\n[00:12.40]I don't need a reason, I just need the sound\n[00:16.80]Underworld, we don't make a sound\n[00:21.00]Hold on, hold on\n[00:25.50]Night drive, night drive\n[00:30.00]Keep it moving 'til the morning comes" : undefined,
        lyricsFrom: k === 0 && ai === 0 ? "LRCLIB" : undefined,
      });
    }
  });
  const history: HistoryEntry[] = songs.slice().sort((a, b) => b.plays - a.plays).slice(0, 10).map((s, i) => ({ id: s.id, at: Date.now() - i * 3600000 }));
  const playlists: Playlist[] = [
    { id: "pl1", name: "Late night", songIds: songs.slice(0, 7).map((s) => s.id), createdAt: Date.now() },
    { id: "pl2", name: "Gym", songIds: songs.slice(10, 16).map((s) => s.id), createdAt: Date.now() },
  ];
  seed(songs, playlists, history, { name: "Evan" });
  // show a song as playing (nothing actually plays)
  const p = getPlayer() as any;
  Object.assign(p, { now: { key: songs[0].id, title: songs[0].title, artist: songs[0].artist, album: songs[0].album, coverUri: songs[0].coverUri, accent: songs[0].accent, duration: songs[0].duration, song: songs[0] }, queue: songs.slice(0, 8).map((s) => s.id), pos: 0, upNext: 2, sleepAt: Date.now() + 14.5 * 60000, time: 13.1, duration: songs[0].duration, playing: true });
}
