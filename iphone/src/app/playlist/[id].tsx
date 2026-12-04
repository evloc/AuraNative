import { router, useLocalSearchParams } from "expo-router";
import React, { useMemo } from "react";
import { Alert, Platform } from "react-native";

import { deletePlaylist, renamePlaylist, usePlaylists, useSongs } from "@/lib/store";
import { Song } from "@/lib/types";
import { GroupPage, setMenu } from "@/ui/groupPage";
import { Empty } from "@/ui/kit";
import { askText } from "@/ui/sheet";

export default function PlaylistPage() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const p = usePlaylists().find((x) => x.id === id);
  const songs = useSongs();
  const list = useMemo(() => {
    const byId = new Map(songs.map((s) => [s.id, s]));
    return (p?.songIds ?? []).map((x) => byId.get(x)).filter((s): s is Song => !!s);
  }, [p, songs]);
  if (!p) return <Empty icon="list" title="That playlist isn't here anymore" />;
  const cover = list.find((s) => s.coverUri);
  const del = () => { deletePlaylist(p.id); router.back(); };
  return (
    <GroupPage
      kind="Playlist" title={p.name} cover={cover?.coverUri} accent={cover?.accent} songs={list} playlistId={p.id}
      emptyText="Add songs with a song's menu → Add to a playlist."
      menu={setMenu(list, [
        { label: "Rename", icon: "create-outline", onPress: () => askText({ title: "Playlist name", initial: p.name, onDone: (n) => renamePlaylist(p.id, n) }) },
        { label: "Delete the playlist", icon: "trash-outline", danger: true, onPress: () => Platform.OS === "web" ? del() : Alert.alert(`Delete "${p.name}"?`, "The songs stay in your library.", [{ text: "Cancel", style: "cancel" }, { text: "Delete", style: "destructive", onPress: del }]) },
      ])}
    />
  );
}
