// A song in a list, and everything you can do with one (its menu).
import { router } from "expo-router";
import React, { memo } from "react";
import { Alert, Platform, StyleSheet, Text, View } from "react-native";

import { sendLyrics } from "@/lib/favSync";
import { albumKey, fmtTime, mainArtist, norm } from "@/lib/groups";
import { say } from "@/lib/jobs";
import { addToQueue, playNext, usePlayer } from "@/lib/player";
import { inRoom, send } from "@/lib/room";
import { addToPlaylist, getState, newPlaylist, removeSongs, setPlaylistSongs, toggleFavorite } from "@/lib/store";
import { Song } from "@/lib/types";
import { Cover, Icon, PlayingBars, Tap, useAccent } from "./kit";
import { SheetItem, askText, showSheet } from "./sheet";
import { C, F } from "./theme";

export const ROW = 66;

export const SongRow = memo(function SongRow({ song, onPress, index, showCover = true, sub, right, playlistId }: {
  song: Song; onPress: () => void; index?: number; showCover?: boolean; sub?: string; right?: React.ReactNode; playlistId?: string;
}) {
  const menu = () => songMenu(song, { playlistId });
  const playing = usePlayer((p) => p.now?.key === song.id);
  const isPlaying = usePlayer((p) => p.now?.key === song.id && p.playing);
  const accent = useAccent();
  return (
    <Tap onPress={onPress} onLongPress={menu} scale={0.985} feel={false} style={rs.row}>
      {showCover ? (
        <Cover uri={song.coverUri} size={50} radius={9} accent={song.accent} />
      ) : (
        <View style={{ width: 28, alignItems: "center" }}>
          {playing ? <PlayingBars color={accent} playing={isPlaying} /> : <Text style={[F.body, { color: C.faint }]}>{index ?? song.track ?? ""}</Text>}
        </View>
      )}
      <View style={{ flex: 1, marginLeft: 13 }}>
        <View style={{ flexDirection: "row", alignItems: "center" }}>
          {playing && showCover ? <View style={{ marginRight: 7 }}><PlayingBars color={accent} playing={isPlaying} size={12} /></View> : null}
          <Text style={[F.body, { color: playing ? accent : C.text, fontSize: 16, fontWeight: "600", flexShrink: 1 }]} numberOfLines={1}>{song.title}</Text>
          {song.favorite ? <Icon name="heart" size={12} color={accent} style={{ marginLeft: 6 }} /> : null}
        </View>
        <Text style={[F.small, { color: C.sub, marginTop: 3 }]} numberOfLines={1}>
          {sub ?? [song.artist, song.album].filter(Boolean).join(" · ")}
        </Text>
      </View>
      {right ?? (song.duration ? <Text style={[F.small, { color: C.faint, marginLeft: 8 }]}>{fmtTime(song.duration)}</Text> : null)}
      <Tap onPress={menu} hitSlop={10} style={{ paddingLeft: 12, paddingVertical: 8 }}>
        <Icon name="ellipsis-horizontal" size={18} color={C.sub} />
      </Tap>
    </Tap>
  );
});

export function songMenu(song: Song, from?: { playlistId?: string }) {
  const items: SheetItem[] = [
    { label: "Play next", icon: "return-down-forward", onPress: () => playNext([song.id]) },
    { label: "Add to queue", icon: "list", onPress: () => addToQueue([song.id]) },
    { label: "Add to a playlist", icon: "add-circle-outline", onPress: () => pickPlaylist([song.id]) },
    { label: song.favorite ? "Unfavorite" : "Favorite", icon: song.favorite ? "heart-dislike-outline" : "heart-outline", onPress: () => toggleFavorite(song.id) },
  ];
  if (inRoom()) items.push({ label: "Send to the room", icon: "radio-outline", onPress: () => void send(song) });
  items.push(
    { label: "Go to " + mainArtist(song.artist), icon: "person-outline", onPress: () => router.push({ pathname: "/artist/[key]", params: { key: norm(mainArtist(song.artist)) } }) },
  );
  if (song.album) items.push({ label: "Go to the album", icon: "disc-outline", onPress: () => router.push({ pathname: "/album/[key]", params: { key: albumKey(song) } }) });
  if (song.era) items.push({ label: "Go to " + song.era, icon: "time-outline", onPress: () => router.push({ pathname: "/era/[key]", params: { key: norm(song.era!) } }) });
  items.push(
    { label: "Edit info", icon: "create-outline", onPress: () => router.push({ pathname: "/edit/[id]", params: { id: song.id } }) },
    { label: "Smart Library", icon: "sparkles-outline", onPress: () => router.push({ pathname: "/smart-library", params: { id: song.id } }) },
    { label: "Find a cover", icon: "image-outline", onPress: () => router.push({ pathname: "/covers", params: { ids: song.id, q: `${mainArtist(song.artist)} ${song.album || song.title}` } }) },
    { label: song.lyrics ? "Change the lyrics" : "Find lyrics", icon: "text-outline", onPress: () => router.push({ pathname: "/lyrics/[id]", params: { id: song.id } }) },
  );
  if (song.lyrics) items.push({ label: "Send lyrics to devices", icon: "send-outline", onPress: () => void sendLyrics(song.id) });
  if (from?.playlistId) {
    const pid = from.playlistId;
    items.push({ label: "Take out of this playlist", icon: "remove-circle-outline", onPress: () => {
      const p = getState().playlists.find((x) => x.id === pid);
      if (p) setPlaylistSongs(pid, p.songIds.filter((x) => x !== song.id));
    } });
  }
  items.push({ label: "Remove from AURA", icon: "trash-outline", danger: true, onPress: () => confirmRemove([song]) });
  showSheet({ title: song.title, sub: [song.artist, song.album].filter(Boolean).join(" · "), cover: song.coverUri ?? "", accent: song.accent, items });
}

export function confirmRemove(songs: Song[]) {
  const what = songs.length === 1 ? `"${songs[0].title}"` : `${songs.length} songs`;
  const go = () => { removeSongs(songs.map((s) => s.id)); say(songs.length === 1 ? "Removed" : `Removed ${songs.length} songs`); };
  if (Platform.OS === "web") { go(); return; }
  Alert.alert(`Remove ${what}?`, "The song file is deleted from this phone (your original in Files stays).", [
    { text: "Cancel", style: "cancel" },
    { text: "Remove", style: "destructive", onPress: go },
  ]);
}

export function pickPlaylist(ids: string[]) {
  const pls = getState().playlists;
  showSheet({
    title: "Add to a playlist",
    sub: ids.length === 1 ? undefined : `${ids.length} songs`,
    items: [
      { label: "New playlist…", icon: "add", onPress: () => askText({ title: "New playlist", placeholder: "Name it", ok: "Create", onDone: (name) => { newPlaylist(name, ids); say(`Added to ${name.trim() || "New playlist"}`); } }) },
      ...pls.map((p) => ({ label: p.name, icon: "musical-notes-outline" as const, sub: `${p.songIds.length} songs`, onPress: () => { addToPlaylist(p.id, ids); say(`Added to ${p.name}`); } })),
    ],
  });
}

const rs = StyleSheet.create({
  row: { flexDirection: "row", alignItems: "center", height: ROW, paddingHorizontal: 18 },
});
