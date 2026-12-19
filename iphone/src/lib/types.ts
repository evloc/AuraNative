export type Song = {
  id: string;
  title: string;
  artist: string;
  album?: string;
  albumArtist?: string;
  era?: string;
  year?: number;
  track?: number;
  uri?: string;               // the song file, in AURA's own folder on the phone
  fileDigest?: string;        // SHA-256 of AURA’s local copy, for exact duplicate checks
  coverUri?: string;          // a picture file, or a web address while it's being saved
  accent?: string;            // the color picked from the cover ("" = none found)
  duration?: number;          // seconds
  addedAt: number;
  plays: number;              // all plays, on this phone and (rplays of them) on your other devices
  rplays?: number;            // plays from your other devices (synced)
  lastPlayed?: number;
  favorite?: boolean;
  rating?: number;            // 0-5
  lyrics?: string;            // plain lines, or timed .lrc text
  lyricsFrom?: string;        // where they came from
  lyricsChecked?: number;     // when AURA last looked online and found none
  lyricOffset?: number; // seconds to delay the display for this recording
  tagsRead?: boolean;
};

export type Playlist = {
  id: string;
  name: string;
  songIds: string[];
  createdAt: number;
  syncId?: string;            // the same playlist on your other devices
  keys?: string[];            // its songs by fingerprint, with the ones this phone doesn't have (synced)
};

export type Settings = {
  name: string;
  autoLyrics: boolean;
  coverColors: boolean;
  lastRoomCode: string;
  lastRoomAt: number;
  sort: "recent" | "title" | "artist" | "plays";
};

export const DefaultSettings: Settings = {
  name: "",
  autoLyrics: true,
  coverColors: true,
  lastRoomCode: "",
  lastRoomAt: 0,
  sort: "recent",
};

export type HistoryEntry = { id: string; at: number };
