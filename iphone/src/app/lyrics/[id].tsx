import { router, useLocalSearchParams } from "expo-router";
import React, { useEffect, useRef, useState } from "react";
import { ActivityIndicator, FlatList, StyleSheet, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { fmtTime } from "@/lib/groups";
import { say } from "@/lib/jobs";
import { Found, bareTitle, saveFound, searchLyrics } from "@/lib/lyrics";
import { useSong } from "@/lib/store";
import { Icon, IconBtn, Tap, useAccent } from "@/ui/kit";
import { C, F, R, alpha } from "@/ui/theme";

export default function FindLyrics() {
  const ins = useSafeAreaInsets();
  const { id } = useLocalSearchParams<{ id: string }>();
  const song = useSong(id);
  const accent = useAccent();
  const [q, setQ] = useState(song ? `${song.artist === "Unknown Artist" ? "" : song.artist} ${bareTitle(song.title)}`.trim() : "");
  const [list, setList] = useState<Found[] | null>(null);
  const [err, setErr] = useState("");
  const [open, setOpen] = useState<number | null>(null);
  const run = useRef(0);

  const go = async () => {
    const no = ++run.current;
    setList(null); setErr("");
    try {
      const r = await searchLyrics(q);
      if (run.current !== no) return;
      // ones close to the song's length (and timed ones) first
      const d = song?.duration ?? 0;
      r.sort((a, b) => (b.synced ? 1 : 0) - (a.synced ? 1 : 0) || (d ? Math.abs(a.duration - d) - Math.abs(b.duration - d) : 0));
      setList(r);
    } catch {
      if (run.current === no) { setErr("Couldn't reach LRCLIB. Check your internet."); setList([]); }
    }
  };
  // the search starts as soon as the window opens
  // eslint-disable-next-line react-hooks/set-state-in-effect, react-hooks/exhaustive-deps
  useEffect(() => { void go(); }, []);

  if (!song) return null;
  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <View style={[ls.head, { paddingTop: 14 }]}>
        <View style={{ flex: 1 }}>
          <Text style={[F.h2, { color: C.text }]}>Find lyrics</Text>
          <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{song.title}{song.duration ? ` · ${fmtTime(song.duration)}` : ""}</Text>
        </View>
        <IconBtn name="close" onPress={() => router.back()} bg={alpha("#FFFFFF", 0.08)} />
      </View>
      <View style={ls.search}>
        <Icon name="search" size={17} color={C.faint} />
        <TextInput value={q} onChangeText={setQ} onSubmitEditing={() => void go()} returnKeyType="search" style={ls.input} placeholderTextColor={C.faint} keyboardAppearance="dark" selectionColor={accent} autoCorrect={false} />
      </View>
      <FlatList
        data={list ?? []}
        keyExtractor={(f) => String(f.id)}
        contentContainerStyle={{ paddingBottom: ins.bottom + 30 }}
        ListEmptyComponent={list === null ? <ActivityIndicator color={C.sub} style={{ marginTop: 30 }} /> :
          <Text style={[F.body, { color: C.sub, textAlign: "center", marginTop: 30, paddingHorizontal: 30 }]}>{err || "Nothing found on LRCLIB. Try fewer words (just the song name), or type the lyrics yourself from Edit info."}</Text>}
        renderItem={({ item }) => (
          <View style={ls.card}>
            <Tap onPress={() => setOpen(open === item.id ? null : item.id)} scale={0.99} style={{ flexDirection: "row", alignItems: "center" }}>
              <View style={{ flex: 1 }}>
                <Text style={[F.body, { color: C.text, fontWeight: "700" }]} numberOfLines={1}>{item.title}</Text>
                <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{[item.artist, item.album, item.duration ? fmtTime(item.duration) : ""].filter(Boolean).join(" · ")}</Text>
              </View>
              <View style={[ls.tag, { backgroundColor: item.synced ? alpha(accent, 0.2) : alpha("#FFFFFF", 0.08) }]}>
                <Text style={{ color: item.synced ? accent : C.sub, fontSize: 11, fontWeight: "800" }}>{item.synced ? "TIMED" : "PLAIN"}</Text>
              </View>
            </Tap>
            {open === item.id ? (
              <Text style={[F.small, { color: C.sub, marginTop: 10, lineHeight: 19 }]} numberOfLines={10}>
                {(item.plain ?? item.synced ?? "").replace(/\[[\d:.]+\]\s?/g, "")}
              </Text>
            ) : null}
            <Tap onPress={() => { saveFound(song.id, item); say("Lyrics saved"); router.back(); }} style={[ls.use, { backgroundColor: accent }]}>
              <Text style={{ color: "#fff", fontWeight: "800" }}>Use these</Text>
            </Tap>
          </View>
        )}
      />
    </View>
  );
}

const ls = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingBottom: 10 },
  search: { flexDirection: "row", alignItems: "center", height: 44, borderRadius: R.md, backgroundColor: C.surface, paddingHorizontal: 12, marginHorizontal: 16, marginBottom: 10, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  input: { flex: 1, color: C.text, fontSize: 16, marginLeft: 8, height: 44 },
  card: { marginHorizontal: 16, marginTop: 10, padding: 14, borderRadius: R.lg, backgroundColor: C.surface, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  tag: { paddingHorizontal: 8, paddingVertical: 4, borderRadius: 6, marginLeft: 10 },
  use: { alignSelf: "flex-start", marginTop: 12, height: 34, paddingHorizontal: 16, borderRadius: 17, alignItems: "center", justifyContent: "center" },
});
