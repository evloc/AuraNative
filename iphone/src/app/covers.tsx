import { Image } from "expo-image";
import { router, useLocalSearchParams } from "expo-router";
import * as WebBrowser from "expo-web-browser";
import React, { useEffect, useMemo, useRef, useState } from "react";
import { ActivityIndicator, FlatList, ScrollView, StyleSheet, Text, TextInput, useWindowDimensions, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { Hit, SOURCES, saveHit, searchCovers } from "@/lib/covers";
import { fillAccents } from "@/lib/importer";
import { say } from "@/lib/jobs";
import { coverFromFiles, coverFromPhotos } from "@/lib/pictures";
import { updateSongs } from "@/lib/store";
import { Btn, Chip, Icon, IconBtn, Tap, useAccent } from "@/ui/kit";
import { C, F, R, alpha, onColor } from "@/ui/theme";

export default function CoverFinder() {
  const ins = useSafeAreaInsets();
  const { width } = useWindowDimensions();
  const params = useLocalSearchParams<{ ids: string; q?: string }>();
  const ids = useMemo(() => (params.ids ?? "").split(",").filter(Boolean), [params.ids]);
  const accent = useAccent();
  const [q, setQ] = useState((params.q ?? "").replace(/\s+/g, " ").trim());
  const [hits, setHits] = useState<Hit[]>([]);
  const [waiting, setWaiting] = useState(0);
  const [failed, setFailed] = useState<string[]>([]);
  const [only, setOnly] = useState<string | null>(null);
  const [picked, setPicked] = useState<Hit | null>(null);
  const [saving, setSaving] = useState(false);
  const run = useRef(0);

  const go = (text = q) => {
    const t = text.trim();
    if (!t) return;
    const no = ++run.current;
    setHits([]); setPicked(null); setOnly(null); setFailed([]); setWaiting(SOURCES.length);
    void searchCovers(t, (h, w, f) => { if (run.current === no) { setHits(h); setWaiting(w); setFailed(f.slice()); } });
  };
  // the search starts as soon as the window opens
  // eslint-disable-next-line react-hooks/set-state-in-effect, react-hooks/exhaustive-deps
  useEffect(() => { go(); }, []);

  const shown = only ? hits.filter((h) => h.source === only) : hits;
  const counts = SOURCES.map((s) => ({ s, n: hits.filter((h) => h.source === s).length })).filter((x) => x.n > 0);
  const cols = 3, gap = 10, tile = (width - 16 * 2 - gap * (cols - 1)) / cols;

  const use = async () => {
    if (!picked) return;
    setSaving(true);
    try {
      const uri = await saveHit(picked);
      updateSongs(new Map(ids.map((id) => [id, { coverUri: uri, accent: undefined }])));
      void fillAccents();
      say(ids.length === 1 ? "New cover" : `New cover for ${ids.length} songs`);
      router.back();
    } catch (e: any) {
      say(e?.message ?? "Couldn't get that picture");
    } finally { setSaving(false); }
  };
  const mine = (how: "photos" | "files") => { router.back(); setTimeout(() => void (how === "photos" ? coverFromPhotos(ids) : coverFromFiles(ids)), 400); };
  const google = () => {
    void WebBrowser.openBrowserAsync(`https://www.google.com/search?udm=2&q=${encodeURIComponent(q + " cover")}`);
    say("Press and hold a picture → Save to Photos, then come back and tap Photos");
  };

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <View style={[cs.head, { paddingTop: 14 }]}>
        <Text style={[F.h2, { color: C.text, flex: 1 }]}>Find a cover</Text>
        <IconBtn name="close" onPress={() => router.back()} bg={alpha("#FFFFFF", 0.08)} />
      </View>
      <View style={cs.searchRow}>
        <View style={cs.search}>
          <Icon name="search" size={17} color={C.faint} />
          <TextInput value={q} onChangeText={setQ} onSubmitEditing={() => go()} returnKeyType="search" style={cs.input} placeholder="Artist and album or song" placeholderTextColor={C.faint} keyboardAppearance="dark" selectionColor={accent} autoCorrect={false} />
        </View>
      </View>
      {hits.length ? (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ flexGrow: 0 }} contentContainerStyle={{ paddingHorizontal: 16, paddingBottom: 10 }}>
          <Chip label={`All ${hits.length}`} on={!only} onPress={() => setOnly(null)} accent={accent} />
          {counts.map((c) => <Chip key={c.s} label={`${c.s} ${c.n}`} on={only === c.s} onPress={() => setOnly(c.s)} accent={accent} />)}
        </ScrollView>
      ) : null}
      <Text style={[F.small, { color: C.sub, paddingHorizontal: 18, marginBottom: 8 }]}>
        {waiting > 0 ? `Looking on ${waiting} more site${waiting === 1 ? "" : "s"}…` : hits.length ? "Tap a cover, then Use this cover." : failed.length === SOURCES.length ? "Couldn't reach any of the sites. Check your internet." : "Nothing found. Try the artist with the album or song name, or Google Images."}
      </Text>
      <FlatList
        data={shown}
        keyExtractor={(h, i) => h.big + i}
        numColumns={cols}
        columnWrapperStyle={{ gap, paddingHorizontal: 16 }}
        contentContainerStyle={{ paddingBottom: 190 + ins.bottom, gap: 14 }}
        renderItem={({ item }) => <Tile hit={item} size={tile} on={picked === item} accent={accent} onPress={() => setPicked(item)} />}
        ListFooterComponent={waiting > 0 ? <ActivityIndicator color={C.sub} style={{ marginTop: 20 }} /> : undefined}
      />
      <View style={[cs.bottom, { paddingBottom: ins.bottom + 12 }]}>
        <View style={{ flexDirection: "row", gap: 8, marginBottom: 10 }}>
          <Btn small kind="soft" label="Photos" icon="images-outline" onPress={() => mine("photos")} style={{ flex: 1 }} />
          <Btn small kind="soft" label="Files" icon="folder-outline" onPress={() => mine("files")} style={{ flex: 1 }} />
          <Btn small kind="soft" label="Google" icon="logo-google" onPress={google} style={{ flex: 1 }} />
        </View>
        <Btn label={saving ? "Getting the full-size picture…" : ids.length > 1 ? `Use this cover for ${ids.length} songs` : "Use this cover"} icon="checkmark" accent={accent} disabled={!picked || saving} onPress={() => void use()} />
      </View>
    </View>
  );
}

function Tile({ hit, size, on, accent, onPress }: { hit: Hit; size: number; on: boolean; accent: string; onPress: () => void }) {
  const [bad, setBad] = useState(false);
  if (bad) return <View style={{ width: size }} />;
  return (
    <Tap onPress={onPress} scale={0.95} style={{ width: size }}>
      <View style={[{ width: size, height: size, borderRadius: R.md, overflow: "hidden", backgroundColor: C.surface2 }, on && { borderWidth: 3, borderColor: accent }]}>
        <Image source={{ uri: hit.small }} style={{ width: "100%", height: "100%" }} contentFit="cover" transition={150} onError={() => setBad(true)} />
        <View style={cs.badge}><Text style={cs.badgeText}>{hit.source}</Text></View>
        {on ? <View style={[cs.check, { backgroundColor: accent }]}><Icon name="checkmark" size={16} color={onColor(accent)} /></View> : null}
      </View>
      <Text style={[F.small, { color: C.text, fontWeight: "600", marginTop: 5, fontSize: 12 }]} numberOfLines={1}>{hit.title || " "}</Text>
      <Text style={[F.small, { color: C.faint, fontSize: 11 }]} numberOfLines={1}>{hit.artist || " "}</Text>
    </Tap>
  );
}

const cs = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingBottom: 8 },
  searchRow: { paddingHorizontal: 16, paddingBottom: 12 },
  search: { flexDirection: "row", alignItems: "center", height: 44, borderRadius: R.md, backgroundColor: C.surface, paddingHorizontal: 12, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  input: { flex: 1, color: C.text, fontSize: 16, marginLeft: 8, height: 44 },
  badge: { position: "absolute", left: 5, top: 5, paddingHorizontal: 6, paddingVertical: 2, borderRadius: 7, backgroundColor: "rgba(10,12,18,0.78)" },
  badgeText: { color: "#fff", fontSize: 9.5, fontWeight: "800" },
  check: { position: "absolute", right: 6, bottom: 6, width: 24, height: 24, borderRadius: 12, alignItems: "center", justifyContent: "center" },
  bottom: { position: "absolute", left: 0, right: 0, bottom: 0, paddingHorizontal: 16, paddingTop: 12, backgroundColor: alpha(C.bg, 0.96), borderTopWidth: StyleSheet.hairlineWidth, borderTopColor: C.hair },
});
