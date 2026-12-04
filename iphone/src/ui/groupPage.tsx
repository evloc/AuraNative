// The page for an artist, an album, an era or a playlist: its picture big at the top over a
// blurred copy of it, Play and Shuffle, then its songs.
import { Image } from "expo-image";
import { LinearGradient } from "expo-linear-gradient";
import React, { ReactNode, useState } from "react";
import { Animated, Platform, StyleSheet, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { fmtLong } from "@/lib/groups";
import { addToQueue, playList, playNext } from "@/lib/player";
import { Song } from "@/lib/types";
import { BAR_SPACE } from "./bar";
import { Btn, Cover, Empty, IconBtn, IconName, TopBar } from "./kit";
import { SheetItem, showSheet } from "./sheet";
import { ROW, SongRow, pickPlaylist, songMenu } from "./songs";
import { C, F, alpha, mix } from "./theme";

export function GroupPage({ kind, title, sub, cover, accent, songs, numbered, round, menu, playlistId, emptyText, extra }: {
  kind: string; title: string; sub?: string; cover?: string; accent?: string; songs: Song[]; numbered?: boolean; round?: boolean;
  menu?: SheetItem[]; playlistId?: string; emptyText?: string; extra?: ReactNode;
}) {
  const ins = useSafeAreaInsets();
  const a = accent || C.accent;
  const [y] = useState(() => new Animated.Value(0));
  const ids = songs.map((s) => s.id);
  const total = songs.reduce((n, s) => n + (s.duration || 0), 0);
  const barBg = y.interpolate({ inputRange: [180, 260], outputRange: [0, 1], extrapolate: "clamp" });

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <Animated.View pointerEvents="none" style={[StyleSheet.absoluteFill, { height: ins.top + 56, backgroundColor: alpha(C.bg, 0.94), opacity: barBg, zIndex: 9 }]} />
      <TopBar
        right={menu?.length ? <IconBtn name="ellipsis-horizontal" bg={alpha("#000000", 0.35)} onPress={() => showSheet({ title, sub, cover: cover ?? "", accent, round, items: menu })} /> : undefined}
      />
      <Animated.FlatList
        data={songs}
        keyExtractor={(s) => s.id}
        onScroll={Animated.event([{ nativeEvent: { contentOffset: { y } } }], { useNativeDriver: Platform.OS !== "web" })}
        scrollEventThrottle={16}
        getItemLayout={(_, i) => ({ length: ROW, offset: ROW * i, index: i })}
        contentContainerStyle={{ paddingBottom: BAR_SPACE - 60 }}
        ListHeaderComponent={
          <View>
            <View style={{ height: ins.top + 330, overflow: "hidden" }}>
              {cover ? <Image source={{ uri: cover }} style={StyleSheet.absoluteFill} blurRadius={50} contentFit="cover" /> : null}
              <LinearGradient colors={[alpha(mix(a, C.bg, 0.3), cover ? 0.55 : 0.9), alpha(C.bg, 0.75), C.bg]} locations={[0, 0.6, 1]} style={StyleSheet.absoluteFill} />
              <View style={{ position: "absolute", bottom: 0, left: 0, right: 0, alignItems: "center" }}>
                <View style={[gs.shadow, round && { borderRadius: 110 }]}>
                  <Cover uri={cover} size={round ? 190 : 210} radius={round ? 95 : 16} round={round} accent={accent} />
                </View>
              </View>
            </View>
            <View style={{ alignItems: "center", paddingHorizontal: 24, marginTop: 18 }}>
              <Text style={[F.tiny, { color: a }]}>{kind.toUpperCase()}</Text>
              <Text style={[F.h1, { color: C.text, textAlign: "center", marginTop: 4 }]} numberOfLines={2}>{title}</Text>
              <Text style={[F.small, { color: C.sub, marginTop: 6, textAlign: "center" }]} numberOfLines={2}>
                {[sub, `${songs.length} song${songs.length === 1 ? "" : "s"}`, total > 0 ? fmtLong(total) : ""].filter(Boolean).join(" · ")}
              </Text>
            </View>
            {songs.length ? (
              <View style={gs.actions}>
                <Btn label="Play" icon="play" accent={a} onPress={() => playList(ids, ids[0], false)} style={{ flex: 1 }} />
                <Btn label="Shuffle" icon="shuffle" kind="soft" onPress={() => playList(ids, undefined, true)} style={{ flex: 1 }} />
              </View>
            ) : null}
            {extra}
          </View>
        }
        ListEmptyComponent={<Empty icon="musical-notes-outline" title="No songs here" sub={emptyText} />}
        renderItem={({ item, index }) => (
          <SongRow song={item} index={index + 1} showCover={!numbered} onPress={() => playList(ids, item.id, false)}
            sub={numbered ? item.artist : undefined} playlistId={playlistId} />
        )}
      />
    </View>
  );
}

// the usual menu for a set of songs
export function setMenu(songs: Song[], more: SheetItem[] = []): SheetItem[] {
  const ids = songs.map((s) => s.id);
  const base: SheetItem[] = [
    { label: "Play next", icon: "return-down-forward" as IconName, onPress: () => playNext(ids) },
    { label: "Add to queue", icon: "list" as IconName, onPress: () => addToQueue(ids) },
    { label: "Add to a playlist", icon: "add-circle-outline" as IconName, onPress: () => pickPlaylist(ids) },
  ];
  return [...base, ...more];
}

export { songMenu };

const gs = StyleSheet.create({
  shadow: { shadowColor: "#000", shadowOpacity: 0.55, shadowRadius: 24, shadowOffset: { width: 0, height: 14 }, elevation: 12, borderRadius: 16 },
  actions: { flexDirection: "row", gap: 12, paddingHorizontal: 20, marginTop: 20, marginBottom: 14 },
});
