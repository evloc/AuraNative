import { router } from "expo-router";
import React, { useEffect, useMemo, useRef, useState } from "react";
import { ActivityIndicator, FlatList, StyleSheet, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { search } from "@/lib/groups";
import { say } from "@/lib/jobs";
import { send, useRoom } from "@/lib/room";
import { RoomSong } from "@/lib/roomCore";
import { useSongs } from "@/lib/store";
import { Chip, Cover, Icon, IconBtn, Tap, useAccent } from "@/ui/kit";
import { C, F, R, alpha, onColor } from "@/ui/theme";

export default function RoomAdd() {
  const ins = useSafeAreaInsets();
  const room = useRoom();
  const c = room.client;
  const accent = useAccent();
  const songs = useSongs();
  const [tab, setTab] = useState<"host" | "mine">("host");
  const [q, setQ] = useState("");
  const [host, setHost] = useState<RoomSong[] | null>(null);
  const [added, setAdded] = useState<Set<string>>(new Set());
  const run = useRef(0);

  // the host's songs: their most played before you type, then what matches
  useEffect(() => {
    if (!c || tab !== "host") return;
    const no = ++run.current;
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setHost(null);
    const t = setTimeout(() => {
      c.search(q).then((r) => { if (run.current === no) setHost(r); }).catch(() => { if (run.current === no) setHost([]); });
    }, q ? 300 : 0);
    return () => clearTimeout(t);
  }, [q, tab, c]);

  const mine = useMemo(() => (q.trim() ? search(songs, q) : songs.slice().sort((a, b) => (b.plays || 0) - (a.plays || 0))).slice(0, 80), [songs, q]);
  useEffect(() => { if (!c) router.back(); }, [c]);
  if (!c) return null;

  const addHost = (s: RoomSong) => { void c.add(s.Id); setAdded(new Set(added).add("h" + s.Id)); say(`Added "${s.Title}"`); };
  const addMine = (id: string) => { const s = songs.find((x) => x.id === id); if (s) { void send(s); setAdded(new Set(added).add("m" + id)); } };

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <View style={[as.head, { paddingTop: 14 }]}>
        <Text style={[F.h2, { color: C.text, flex: 1 }]}>Add to the room</Text>
        <IconBtn name="close" onPress={() => router.back()} bg={alpha("#FFFFFF", 0.08)} />
      </View>
      <View style={{ flexDirection: "row", paddingHorizontal: 16, marginBottom: 10 }}>
        <Chip label={`${c.state?.Host ?? "Host"}'s songs`} on={tab === "host"} onPress={() => setTab("host")} accent={accent} />
        <Chip label="From your phone" on={tab === "mine"} onPress={() => setTab("mine")} accent={accent} />
      </View>
      <View style={as.search}>
        <Icon name="search" size={17} color={C.faint} />
        <TextInput value={q} onChangeText={setQ} placeholder={tab === "host" ? "Search their songs" : "Search your songs"} placeholderTextColor={C.faint} style={as.input} keyboardAppearance="dark" selectionColor={accent} autoCorrect={false} clearButtonMode="while-editing" />
      </View>
      {tab === "host" ? (
        <FlatList
          data={host ?? []}
          keyExtractor={(s) => String(s.Id)}
          keyboardDismissMode="on-drag"
          contentContainerStyle={{ paddingBottom: ins.bottom + 30 }}
          ListHeaderComponent={!q && host?.length ? <Text style={[F.tiny, { color: C.faint, paddingHorizontal: 18, marginBottom: 6 }]}>THEIR MOST PLAYED</Text> : undefined}
          ListEmptyComponent={host === null ? <ActivityIndicator color={C.sub} style={{ marginTop: 30 }} /> : <Text style={[F.body, { color: C.sub, textAlign: "center", marginTop: 30 }]}>Nothing found</Text>}
          renderItem={({ item }) => <Row title={item.Title} sub={item.Artist} cover={item.Art ? c.coverUrl(item.Id) : undefined} done={added.has("h" + item.Id)} accent={accent} onAdd={() => addHost(item)} />}
        />
      ) : (
        <FlatList
          data={mine}
          keyExtractor={(s) => s.id}
          keyboardDismissMode="on-drag"
          contentContainerStyle={{ paddingBottom: ins.bottom + 30 }}
          ListHeaderComponent={<Text style={[F.small, { color: C.sub, paddingHorizontal: 18, marginBottom: 8, lineHeight: 18 }]}>Your song is sent to the host’s AURA and goes in the queue for everyone.</Text>}
          renderItem={({ item }) => <Row title={item.title} sub={item.artist} cover={item.coverUri} accent={accent} done={added.has("m" + item.id)} busy={room.sending.includes(item.id)} onAdd={() => addMine(item.id)} />}
        />
      )}
    </View>
  );
}

function Row({ title, sub, cover, done, busy, onAdd, accent }: { title: string; sub: string; cover?: string; done?: boolean; busy?: boolean; onAdd: () => void; accent: string }) {
  return (
    <View style={as.row}>
      <Cover uri={cover} size={46} radius={8} />
      <View style={{ flex: 1, marginLeft: 12 }}>
        <Text style={[F.body, { color: C.text, fontWeight: "600" }]} numberOfLines={1}>{title}</Text>
        <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{sub}</Text>
      </View>
      {busy ? <ActivityIndicator color={accent} style={{ width: 70 }} /> : (
        <Tap onPress={onAdd} style={[as.add, { backgroundColor: done ? alpha("#FFFFFF", 0.08) : accent }]}>
          <Text style={{ color: done ? C.sub : onColor(accent), fontWeight: "800", fontSize: 13 }}>{done ? "Added" : "Add"}</Text>
        </Tap>
      )}
    </View>
  );
}

const as = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingBottom: 10 },
  search: { flexDirection: "row", alignItems: "center", height: 44, borderRadius: R.md, backgroundColor: C.surface, paddingHorizontal: 12, marginHorizontal: 16, marginBottom: 10, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  input: { flex: 1, color: C.text, fontSize: 16, marginLeft: 8, height: 44 },
  row: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingVertical: 7 },
  add: { height: 32, minWidth: 70, paddingHorizontal: 14, borderRadius: 16, alignItems: "center", justifyContent: "center" },
});
