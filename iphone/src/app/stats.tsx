import { router } from "expo-router";
import React, { useMemo, useState } from "react";
import { ScrollView, StyleSheet, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { otherPlays, useSync } from "@/lib/favSync";
import { playList } from "@/lib/player";
import { Period, shortMonth, stats } from "@/lib/stats";
import { useHistory, useSongs } from "@/lib/store";
import { Chip, Cover, IconBtn, Tap, useAccent } from "@/ui/kit";
import { C, F, R, alpha } from "@/ui/theme";

// Stats / Wrapped: your top songs and artists, minutes listened and plays by month
export default function StatsPage() {
  const ins = useSafeAreaInsets();
  const songs = useSongs();
  const history = useHistory();
  const sync = useSync();
  const accent = useAccent();
  const [p, setP] = useState<Period>("month");
  const s = useMemo(() => stats(p, songs, history, otherPlays()), [p, songs, history, sync.lastSync]); // eslint-disable-line react-hooks/exhaustive-deps
  const max = Math.max(1, ...s.months.map((m) => m.plays));
  const hours = Math.floor(s.minutes / 60);

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <ScrollView contentContainerStyle={{ paddingTop: ins.top + 6, paddingBottom: ins.bottom + 140 }}>
        <View style={{ flexDirection: "row", alignItems: "center", paddingHorizontal: 12 }}>
          <IconBtn name="chevron-back" onPress={() => router.back()} />
          <Text style={[F.h1, { color: C.text, marginLeft: 4 }]}>Your stats</Text>
        </View>
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ paddingHorizontal: 18, marginTop: 8 }}>
          <Chip label="This month" on={p === "month"} onPress={() => setP("month")} accent={accent} />
          <Chip label="Last month" on={p === "lastmonth"} onPress={() => setP("lastmonth")} accent={accent} />
          <Chip label="This year" on={p === "year"} onPress={() => setP("year")} accent={accent} />
          <Chip label="All time" on={p === "all"} onPress={() => setP("all")} accent={accent} />
        </ScrollView>

        <View style={[ss.hero, { backgroundColor: alpha(accent, 0.16), borderColor: alpha(accent, 0.4) }]}>
          <Text style={[F.tiny, { color: accent }]}>{s.label.toUpperCase()}{sync.paired ? " · ALL YOUR DEVICES" : ""}</Text>
          <Text style={[ss.big, { color: C.text }]}>{s.minutes.toLocaleString()}</Text>
          <Text style={[F.body, { color: C.sub, marginTop: -2 }]}>minutes listened{hours >= 2 ? ` · about ${hours} hours` : ""}</Text>
          <View style={{ flexDirection: "row", marginTop: 16 }}>
            {[["plays", s.plays], ["songs", s.songs], ["artists", s.artists]].map(([k, v]) => (
              <View key={k as string} style={{ flex: 1 }}>
                <Text style={[F.h2, { color: C.text }]}>{(v as number).toLocaleString()}</Text>
                <Text style={[F.small, { color: C.sub }]}>{k}</Text>
              </View>
            ))}
          </View>
        </View>

        {s.topSongs.length ? (
          <>
            <Text style={[F.h2, ss.title]}>Top songs</Text>
            {s.topSongs.map((t, i) => (
              <Tap key={t.h} onPress={() => { if (t.id) playList(s.topSongs.map((x) => x.id).filter((x): x is string => !!x), t.id); }} scale={0.985} style={ss.row}>
                <Text style={[ss.rank, { color: i === 0 ? accent : C.faint }]}>{i + 1}</Text>
                <Cover uri={t.cover} size={44} radius={8} />
                <View style={{ flex: 1, marginLeft: 12 }}>
                  <Text style={[F.body, { color: t.id ? C.text : C.sub, fontWeight: "600" }]} numberOfLines={1}>{t.title}</Text>
                  <Text style={[F.small, { color: C.sub }]} numberOfLines={1}>{t.artist}{t.id ? "" : " · not on this phone"}</Text>
                </View>
                <Text style={[F.small, { color: C.sub }]}>{t.plays} play{t.plays === 1 ? "" : "s"}</Text>
              </Tap>
            ))}
          </>
        ) : (
          <Text style={[F.body, { color: C.sub, paddingHorizontal: 20, marginTop: 26 }]}>Nothing played {p === "all" ? "yet" : "in this time"}. Play some music and this fills up.</Text>
        )}

        {s.topArtists.length ? (
          <>
            <Text style={[F.h2, ss.title]}>Top artists</Text>
            {s.topArtists.map((a, i) => (
              <View key={a.name} style={ss.row}>
                <Text style={[ss.rank, { color: i === 0 ? accent : C.faint }]}>{i + 1}</Text>
                <View style={{ flex: 1 }}>
                  <Text style={[F.body, { color: C.text, fontWeight: "600" }]} numberOfLines={1}>{a.name}</Text>
                  <Text style={[F.small, { color: C.sub }]}>{a.minutes} min</Text>
                </View>
                <Text style={[F.small, { color: C.sub }]}>{a.plays} plays</Text>
              </View>
            ))}
          </>
        ) : null}

        <Text style={[F.h2, ss.title]}>The last 12 months</Text>
        <View style={ss.chart}>
          {s.months.map((m) => (
            <View key={m.month} style={{ flex: 1, alignItems: "center" }}>
              <Text style={[F.tiny, { color: C.faint, marginBottom: 4 }]}>{m.plays || ""}</Text>
              <View style={{ width: "62%", height: Math.max(3, (m.plays / max) * 120), borderRadius: 4, backgroundColor: m.plays ? accent : alpha("#FFFFFF", 0.08) }} />
              <Text style={[F.tiny, { color: C.sub, marginTop: 6 }]}>{shortMonth(m.month)}</Text>
            </View>
          ))}
        </View>
        {sync.paired ? null : <Text style={[F.small, { color: C.faint, paddingHorizontal: 20, marginTop: 14 }]}>Sign in under More → Your devices to count what you play on your PC too.</Text>}
      </ScrollView>
    </View>
  );
}

const ss = StyleSheet.create({
  hero: { marginHorizontal: 18, marginTop: 16, borderRadius: R.xl, padding: 20, borderWidth: StyleSheet.hairlineWidth },
  big: { fontSize: 56, fontWeight: "800", letterSpacing: -1.5, marginTop: 6, fontVariant: ["tabular-nums"] },
  title: { color: C.text, paddingHorizontal: 20, marginTop: 26, marginBottom: 8 },
  row: { flexDirection: "row", alignItems: "center", paddingHorizontal: 20, paddingVertical: 8 },
  rank: { width: 28, fontSize: 17, fontWeight: "800" },
  chart: { flexDirection: "row", alignItems: "flex-end", height: 170, marginHorizontal: 14, paddingTop: 10 },
});
