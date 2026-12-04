import React, { useMemo } from "react";
import { FlatList, StyleSheet, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { jumpTo, moveInQueue, removeFromQueue, usePlayer } from "@/lib/player";
import { useSongs } from "@/lib/store";
import { Song } from "@/lib/types";
import { Cover, Icon, Tap, useAccent } from "@/ui/kit";
import { C, F } from "@/ui/theme";

type Row = { kind: "head"; title: string } | { kind: "song"; song: Song; index: number; now?: boolean };

export default function Queue() {
  const ins = useSafeAreaInsets();
  const queue = usePlayer((p) => p.queue);
  const pos = usePlayer((p) => p.pos);
  const upNext = usePlayer((p) => p.upNext);
  const repeat = usePlayer((p) => p.repeat);
  const songs = useSongs();
  const accent = useAccent();
  const rows = useMemo(() => {
    const byId = new Map(songs.map((s) => [s.id, s]));
    const out: Row[] = [];
    const add = (i: number, now?: boolean) => { const s = byId.get(queue[i]); if (s) out.push({ kind: "song", song: s, index: i, now }); };
    if (pos >= 0 && pos < queue.length) { out.push({ kind: "head", title: "Now playing" }); add(pos, true); }
    if (upNext > 0) { out.push({ kind: "head", title: "Next in queue" }); for (let i = pos + 1; i <= pos + upNext && i < queue.length; i++) add(i); }
    const rest = pos + 1 + upNext;
    if (rest < queue.length) { out.push({ kind: "head", title: repeat === "all" ? "Then (and around again)" : "Then" }); for (let i = rest; i < Math.min(queue.length, rest + 300); i++) add(i); }
    return out;
  }, [queue, pos, upNext, repeat, songs]);

  return (
    <View style={{ flex: 1, backgroundColor: C.surface }}>
      <FlatList
        data={rows}
        keyExtractor={(r, i) => (r.kind === "head" ? "h" + r.title : r.song.id + ":" + r.index) + i}
        contentContainerStyle={{ paddingTop: 22, paddingBottom: ins.bottom + 30 }}
        ListHeaderComponent={<Text style={[F.h1, { color: C.text, paddingHorizontal: 20, marginBottom: 6 }]}>Up next</Text>}
        renderItem={({ item }) => item.kind === "head" ? (
          <Text style={[F.tiny, { color: C.faint, paddingHorizontal: 20, marginTop: 18, marginBottom: 6 }]}>{item.title.toUpperCase()}</Text>
        ) : (
          <Tap onPress={() => !item.now && jumpTo(item.index)} scale={0.985} style={qs.row}>
            <Cover uri={item.song.coverUri} size={46} radius={8} accent={item.song.accent} />
            <View style={{ flex: 1, marginLeft: 12 }}>
              <Text style={[F.body, { color: item.now ? accent : C.text, fontWeight: "600" }]} numberOfLines={1}>{item.song.title}</Text>
              <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{item.song.artist}</Text>
            </View>
            {!item.now ? (
              <>
                <Tap onPress={() => moveInQueue(item.index, item.index - 1)} hitSlop={6} style={qs.btn}><Icon name="chevron-up" size={18} color={C.sub} /></Tap>
                <Tap onPress={() => moveInQueue(item.index, item.index + 1)} hitSlop={6} style={qs.btn}><Icon name="chevron-down" size={18} color={C.sub} /></Tap>
                <Tap onPress={() => removeFromQueue(item.index)} hitSlop={6} style={qs.btn}><Icon name="close" size={19} color={C.sub} /></Tap>
              </>
            ) : null}
          </Tap>
        )}
      />
    </View>
  );
}

const qs = StyleSheet.create({
  row: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingVertical: 7 },
  btn: { width: 32, height: 36, alignItems: "center", justifyContent: "center" },
});
