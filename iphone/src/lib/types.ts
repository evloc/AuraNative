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
  coverUri?: string;          // a picture file, or a web address while it's being saved
  accent?: string;            // the color picked from the cover ("" = none found)
  duration?: number;          // seconds
  addedAt: number;
  plays: number;
  lastPlayed?: number;
  favorite?: boolean;
  rating?: number;            // 0-5
  lyrics?: string;            // plain lines, or timed .lrc text
  lyricsFrom?: string;        // where they came from
  lyricsChecked?: number;     // when AURA last looked online and found none
  tagsRead?: boolean;
};

export type Playlist = {
  id: string;
  name: string;
  songIds: string[];
  createdAt: number;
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
