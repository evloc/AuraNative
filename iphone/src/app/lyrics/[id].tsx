import { router, useLocalSearchParams } from "expo-router";
import React, { useEffect, useRef, useState } from "react";
import { ActivityIndicator, Alert, FlatList, Keyboard, ScrollView, StyleSheet, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { fmtTime } from "@/lib/groups";
import { say } from "@/lib/jobs";
import { Found, Provider, defaultQuery, providers, saveFound, searchLyrics, targetFor, timeFits } from "@/lib/lyrics";
import { getSong, useSong } from "@/lib/store";
import { Chip, Icon, IconBtn, Tap, useAccent } from "@/ui/kit";
import { C, F, R, alpha, onColor } from "@/ui/theme";

type Status = Awaited<ReturnType<typeof searchLyrics>>;
const empty: Status = { hits: [], waiting: [], failed: [] };

export default function FindLyrics() {
  const ins = useSafeAreaInsets();
  const { id } = useLocalSearchParams<{ id: string }>();
  const song = useSong(id);
  const accent = useAccent();
  const [q, setQ] = useState(song ? defaultQuery(song) : "");
  const [searched, setSearched] = useState(q);
  const [result, setResult] = useState<Status>(empty);
  const [filter, setFilter] = useState<Provider | "All">("All");
  const [open, setOpen] = useState<string | null>(null);
  const running = useRef<AbortController | null>(null);

  function go() {
    if (!song || !q.trim()) return;
    Keyboard.dismiss();
    running.current?.abort();
    const controller = new AbortController();
    running.current = controller;
    setSearched(q.trim());
    setOpen(null);
    setFilter("All");
    void searchLyrics(song, q, controller.signal, (s) => {
      if (!controller.signal.aborted) setResult(s);
    });
  }
  // Reopen on track change only. Playback updates must not restart searches.
  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect
    go();
    return () => running.current?.abort();
  }, [id]); // eslint-disable-line react-hooks/exhaustive-deps

  if (!song) return null;
  const hasArtist = !!targetFor(song, searched).artist;
  const visible = result.hits.filter(f => filter === "All" || f.provider === filter);
  const waiting = result.waiting.length > 0;
  const unavailable = result.failed.length > 0;
  const choose = (item: Found, plainOnly = false) => {
    const save = () => {
      if (!getSong(id)) return;
      running.current?.abort();
      saveFound(id, item, plainOnly);
      say("Lyrics saved from " + item.source);
      router.back();
    };
    if (getSong(id)?.lyrics) {
      Alert.alert("Replace saved lyrics?", "This replaces this song’s lyrics and resets its timing adjustment.", [
        { text: "Cancel", style: "cancel" }, { text: "Replace", onPress: save },
      ]);
    } else save();
  };
  const hint = !hasArtist ? "Use Artist - Title to include all sources." :
    filter !== "All" && !visible.length ? "Try All to see results from other sources." :
    "Try fewer words or correct the artist and title. You can also paste lyrics in Edit info.";

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <View style={ls.head}>
        <View style={{ flex: 1 }}>
          <Text style={[F.h2, { color: C.text }]}>Find lyrics</Text>
          <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{song.title}{song.duration ? " · " + fmtTime(song.duration) : ""}</Text>
        </View>
        <IconBtn name="close" onPress={() => router.back()} bg={alpha("#FFFFFF", 0.08)} />
      </View>
      <View style={ls.search}>
        <TextInput value={q} onChangeText={setQ} onSubmitEditing={go} returnKeyType="search" placeholder="Artist - Title"
          style={ls.input} placeholderTextColor={C.faint} keyboardAppearance="dark" selectionColor={accent} autoCorrect={false} />
        <Tap onPress={go} hitSlop={10} disabled={!q.trim()}><Icon name="search" size={21} color={accent} /></Tap>
      </View>
      <View>
        <ScrollView horizontal showsHorizontalScrollIndicator={false} keyboardShouldPersistTaps="handled" contentContainerStyle={ls.chips}>
          {(["All", ...providers] as const).map(p => <Chip key={p} label={p} on={filter === p} accent={accent} onPress={() => setFilter(p)} />)}
        </ScrollView>
      </View>
      <View style={ls.status}>
        {waiting && <ActivityIndicator color={accent} size="small" />}
        <Text style={[F.small, { color: C.sub, flex: 1 }]}>
          {waiting ? "Searching " + result.waiting.join(", ") + "…" :
            unavailable ? "Unavailable · " + result.failed.join(", ") :
            !hasArtist ? "Use Artist - Title to search all sources." :
            visible.length ? "Tap a result to preview the words." : "No matches"}
        </Text>
        {!waiting && unavailable && <Tap onPress={go} hitSlop={10}><Text style={[F.body, { color: accent }]}>Retry</Text></Tap>}
      </View>
      <FlatList
        data={visible} keyExtractor={(f) => f.id} keyboardShouldPersistTaps="handled"
        contentContainerStyle={{ paddingBottom: ins.bottom + 30 }}
        ListEmptyComponent={waiting ? undefined : <Text style={[F.body, ls.empty]}>{hint}</Text>}
        renderItem={({ item }) => {
          const selected = open === item.id;
          const off = !!(item.synced && item.duration && song.duration && !timeFits(song, item));
          return (
            <View style={[ls.card, selected && { borderColor: alpha(accent, 0.7) }]}>
              <Tap onPress={() => setOpen(selected ? null : item.id)} scale={0.99} style={ls.row}>
                <View style={{ flex: 1 }}>
                  <Text style={[F.small, { color: accent, fontWeight: "700" }]} numberOfLines={1}>{item.source}</Text>
                  <Text style={[F.body, { color: C.text, fontWeight: "700", marginTop: 4 }]} numberOfLines={1}>{item.title}</Text>
                  <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={2}>
                    {[item.artist, item.album, item.duration ? fmtTime(item.duration) : ""].filter(Boolean).join(" · ")}
                  </Text>
                </View>
                <View style={[ls.tag, { backgroundColor: item.synced ? alpha(accent, 0.16) : C.bg }]}>
                  <Text style={{ color: item.synced ? accent : C.sub, fontSize: 11, fontWeight: "800" }}>{item.synced ? "TIMED" : "PLAIN"}</Text>
                </View>
                <Icon name={selected ? "chevron-up" : "chevron-down"} size={16} color={C.sub} />
              </Tap>
              {off && <Text style={[F.small, { color: "#FFBD78", marginTop: 8 }]}>Different length · Timing may drift.</Text>}
              {selected && <>
                <Text style={[F.body, ls.preview]} numberOfLines={10}>{item.plain}</Text>
                <View style={[ls.row, { flexWrap: "wrap" }]}>
                  <Tap onPress={() => choose(item)} style={[ls.use, { backgroundColor: accent }]}>
                    <Text style={{ color: onColor(accent), fontWeight: "800" }}>{item.synced ? "Use timed lyrics" : "Use these lyrics"}</Text>
                  </Tap>
                  {item.synced && <Tap onPress={() => choose(item, true)} style={ls.use}><Text style={{ color: C.text }}>Words only</Text></Tap>}
                </View>
              </>}
            </View>
          );
        }}
      />
    </View>
  );
}

const ls = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingTop: 14, paddingBottom: 10 },
  search: { flexDirection: "row", alignItems: "center", height: 46, borderRadius: R.md, backgroundColor: C.surface, paddingHorizontal: 14, marginHorizontal: 16, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  input: { flex: 1, color: C.text, fontSize: 16, marginRight: 10, height: 44 },
  chips: { gap: 7, paddingHorizontal: 16, paddingVertical: 12 },
  status: { minHeight: 24, flexDirection: "row", alignItems: "center", gap: 8, paddingHorizontal: 18 },
  row: { flexDirection: "row", alignItems: "center", gap: 8 },
  card: { marginHorizontal: 16, marginTop: 10, padding: 14, borderRadius: R.lg, backgroundColor: C.surface, borderWidth: 1, borderColor: C.hair },
  tag: { paddingHorizontal: 8, paddingVertical: 5, borderRadius: 6 },
  empty: { color: C.sub, textAlign: "center", marginTop: 30, paddingHorizontal: 30 },
  preview: { color: C.text, marginVertical: 16, lineHeight: 24 },
  use: { paddingHorizontal: 14, height: 42, borderRadius: 21, alignItems: "center", justifyContent: "center", backgroundColor: C.bg },
});
