import { router } from "expo-router";
import React from "react";
import { ScrollView, StyleSheet, Text, View } from "react-native";

import { Group } from "@/lib/groups";
import { Cover, Icon, Tap, useAccent } from "./kit";
import { C, F, R, onColor } from "./theme";

export function Card({ cover, accent, title, sub, onPress, size = 148, on }: { cover?: string; accent?: string; title: string; sub?: string; onPress: () => void; size?: number; on?: boolean }) {
  const a = useAccent();
  return (
    <Tap onPress={onPress} style={{ width: size }}>
      <View>
        <Cover uri={cover} size={size} radius={R.lg} accent={accent} />
        {on ? <View style={[cs.onBadge, { backgroundColor: a }]}><Icon name="volume-high" size={13} color={onColor(a)} /></View> : null}
      </View>
      <Text style={[F.body, { color: C.text, fontWeight: "700", marginTop: 9 }]} numberOfLines={1}>{title}</Text>
      {sub ? <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{sub}</Text> : null}
    </Tap>
  );
}

export function GroupRow({ groups, kind }: { groups: Group[]; kind: "album" | "era" }) {
  return (
    <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ paddingHorizontal: 18, gap: 14 }}>
      {groups.map((g) => (
        <Card key={g.key} cover={g.cover} accent={g.accent} title={g.name} sub={kind === "album" ? g.sub : `${g.songs.length} songs${g.year ? " · " + g.year : ""}`}
          onPress={() => router.push({ pathname: kind === "album" ? "/album/[key]" : "/era/[key]", params: { key: g.key } })} />
      ))}
    </ScrollView>
  );
}

const cs = StyleSheet.create({
  onBadge: { position: "absolute", right: 8, bottom: 8, width: 26, height: 26, borderRadius: 13, alignItems: "center", justifyContent: "center" },
});
