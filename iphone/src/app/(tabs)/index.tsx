import { LinearGradient } from "expo-linear-gradient";
import { router } from "expo-router";
import React, { useMemo } from "react";
import { ScrollView, StyleSheet, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { albumsOf, artistsOf, erasOf, fmtLong } from "@/lib/groups";
import { pickAndImport } from "@/lib/importer";
import { playList, usePlayer } from "@/lib/player";
import { useHistory, usePlaylists, useReady, useSettings, useSongs } from "@/lib/store";
import { Song } from "@/lib/types";
import { BAR_SPACE } from "@/ui/bar";
import { Btn, Cover, Empty, Icon, IconBtn, Screen, SectionTitle, Tap, useAccent } from "@/ui/kit";
import { Card, GroupRow } from "@/ui/cards";
import { SongRow } from "@/ui/songs";
import { C, F, R, alpha, mix } from "@/ui/theme";

function greeting() {
  const h = new Date().getHours();
  return h < 5 ? "Up late" : h < 12 ? "Good morning" : h < 17 ? "Good afternoon" : "Good evening";
}

export default function Home() {
  const ins = useSafeAreaInsets();
  const songs = useSongs();
  const history = useHistory();
  const ready = useReady();
  const name = useSettings().name;
  const accent = useAccent();
  const nowKey = usePlayer((p) => p.now?.key);

  const recent = useMemo(() => {
    const seen = new Set<string>(), out: Song[] = [];
    const byId = new Map(songs.map((s) => [s.id, s]));
    for (const h of history) { if (seen.has(h.id)) continue; seen.add(h.id); const s = byId.get(h.id); if (s) out.push(s); if (out.length >= 12) break; }
    return out;
  }, [songs, history]);
  const top = useMemo(() => songs.filter((s) => s.plays > 0).sort((a, b) => b.plays - a.plays).slice(0, 5), [songs]);
  const added = useMemo(() => songs.slice().sort((a, b) => b.addedAt - a.addedAt).slice(0, 12), [songs]);
  const artists = useMemo(() => artistsOf(songs).filter((a) => a.name !== "Unknown Artist").sort((a, b) => b.plays - a.plays || b.songs.length - a.songs.length).slice(0, 12), [songs]);
  const eras = useMemo(() => erasOf(songs), [songs]);
  const albums = useMemo(() => albumsOf(songs).slice().sort((a, b) => b.lastAdded - a.lastAdded).slice(0, 12), [songs]);
  const totalTime = useMemo(() => songs.reduce((n, s) => n + (s.duration || 0), 0), [songs]);
  const favs = useMemo(() => songs.filter((s) => s.favorite), [songs]);
  const playlists = usePlaylists();

  if (ready && !songs.length) {
    return (
      <Screen>
        <ScrollView contentContainerStyle={{ paddingTop: ins.top + 40, paddingBottom: BAR_SPACE }}>
          <Text style={[F.hero, { color: C.text, paddingHorizontal: 22 }]}>Welcome to AURA</Text>
          <Empty icon="musical-notes" title="Add your music" sub="Pick songs from the Files app or iCloud Drive (MP3, M4A, FLAC, WAV). AURA copies them onto your phone, so they play anywhere, no internet needed. Pick .lrc files along with them for timed lyrics.">
            <Btn label="Add songs" icon="add" onPress={() => void pickAndImport()} />
          </Empty>
        </ScrollView>
      </Screen>
    );
  }

  return (
    <Screen>
      <ScrollView contentContainerStyle={{ paddingTop: ins.top + 14, paddingBottom: BAR_SPACE }} showsVerticalScrollIndicator={false}>
        <View style={hs.head}>
          <View style={{ flex: 1 }}>
            <Text style={[F.tiny, { color: accent }]}>{greeting().toUpperCase()}{name ? `, ${name.toUpperCase()}` : ""}</Text>
            <Text style={[F.hero, { color: C.text, marginTop: 4 }]}>Your music</Text>
          </View>
          <IconBtn name="search" onPress={() => router.push({ pathname: "/library", params: { search: "1" } })} bg={alpha("#FFFFFF", 0.08)} />
        </View>

        {/* the big card: everything, shuffled */}
        <Tap onPress={() => playList(songs.map((s) => s.id), undefined, true)} scale={0.98} style={{ marginHorizontal: 18, marginTop: 18 }}>
          <LinearGradient colors={[mix(accent, C.surface, 0.25), mix(accent, C.bg, 0.72)]} start={{ x: 0, y: 0 }} end={{ x: 1, y: 1 }} style={hs.hero}>
            <View style={{ flex: 1 }}>
              <Text style={[F.h1, { color: "#fff" }]}>Shuffle everything</Text>
              <Text style={[F.body, { color: alpha("#FFFFFF", 0.8), marginTop: 6 }]}>
                {songs.length} songs{totalTime > 0 ? ` · ${fmtLong(totalTime)}` : ""}
              </Text>
            </View>
            <View style={[hs.heroBtn, { backgroundColor: "#fff" }]}><Icon name="shuffle" size={26} color={mix(accent, "#000000", 0.35)} /></View>
          </LinearGradient>
        </Tap>

        <View style={hs.quick}>
          <Quick icon="heart" label="Favorites" sub={`${favs.length}`} onPress={() => router.push({ pathname: "/library", params: { tab: "Favorites" } })} accent={accent} />
          <Quick icon="time" label="Eras" sub={`${eras.length}`} onPress={() => router.push({ pathname: "/library", params: { tab: "Eras" } })} accent={accent} />
          <Quick icon="list" label="Playlists" sub={`${playlists.length}`} onPress={() => router.push({ pathname: "/library", params: { tab: "Playlists" } })} accent={accent} />
        </View>

        {recent.length ? (
          <>
            <SectionTitle title="Jump back in" />
            <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ paddingHorizontal: 18, gap: 14 }}>
              {recent.map((s) => (
                <Card key={s.id} cover={s.coverUri} accent={s.accent} title={s.title} sub={s.artist} on={s.id === nowKey} onPress={() => playList(recent.map((x) => x.id), s.id, false)} />
              ))}
            </ScrollView>
          </>
        ) : null}

        {top.length ? (
          <>
            <SectionTitle title="On repeat" action="Most played" onAction={() => router.push({ pathname: "/library", params: { sort: "plays" } })} />
            {top.map((s) => <SongRow key={s.id} song={s} sub={`${s.artist} · ${s.plays} play${s.plays === 1 ? "" : "s"}`} onPress={() => playList(top.map((x) => x.id), s.id, false)} />)}
          </>
        ) : null}

        {eras.length ? (
          <>
            <SectionTitle title="Eras" action="See all" onAction={() => router.push({ pathname: "/library", params: { tab: "Eras" } })} />
            <GroupRow groups={eras} kind="era" />
          </>
        ) : null}

        {artists.length ? (
          <>
            <SectionTitle title="Artists" action="See all" onAction={() => router.push({ pathname: "/library", params: { tab: "Artists" } })} />
            <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ paddingHorizontal: 18, gap: 16 }}>
              {artists.map((a) => (
                <Tap key={a.key} onPress={() => router.push({ pathname: "/artist/[key]", params: { key: a.key } })} style={{ width: 96, alignItems: "center" }}>
                  <Cover uri={a.cover} size={96} round accent={a.accent} />
                  <Text style={[F.small, { color: C.text, fontWeight: "700", marginTop: 8, textAlign: "center" }]} numberOfLines={1}>{a.name}</Text>
                </Tap>
              ))}
            </ScrollView>
          </>
        ) : null}

        {albums.length ? (
          <>
            <SectionTitle title="Albums" action="See all" onAction={() => router.push({ pathname: "/library", params: { tab: "Albums" } })} />
            <GroupRow groups={albums} kind="album" />
          </>
        ) : null}

        <SectionTitle title="Recently added" action="All songs" onAction={() => router.push({ pathname: "/library", params: { sort: "recent" } })} />
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ paddingHorizontal: 18, gap: 14 }}>
          {added.map((s) => <Card key={s.id} cover={s.coverUri} accent={s.accent} title={s.title} sub={s.artist} on={s.id === nowKey} onPress={() => playList(added.map((x) => x.id), s.id, false)} />)}
        </ScrollView>
      </ScrollView>
    </Screen>
  );
}

function Quick({ icon, label, sub, onPress, accent }: { icon: any; label: string; sub: string; onPress: () => void; accent: string }) {
  return (
    <Tap onPress={onPress} style={hs.quickItem}>
      <View style={{ flexDirection: "row", alignItems: "center", justifyContent: "space-between" }}>
        <View style={[hs.quickIcon, { backgroundColor: alpha(accent, 0.18) }]}><Icon name={icon} size={17} color={accent} /></View>
        {sub ? <Text style={[F.small, { color: C.faint, fontWeight: "700" }]}>{sub}</Text> : null}
      </View>
      <Text style={[F.small, { color: C.text, fontWeight: "700", marginTop: 8 }]} numberOfLines={1}>{label}</Text>
    </Tap>
  );
}

const hs = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "flex-end", paddingHorizontal: 20 },
  hero: { flexDirection: "row", alignItems: "center", borderRadius: R.xl, padding: 22, minHeight: 118 },
  heroBtn: { width: 58, height: 58, borderRadius: 29, alignItems: "center", justifyContent: "center", marginLeft: 12 },
  quick: { flexDirection: "row", paddingHorizontal: 18, marginTop: 12, gap: 10 },
  quickItem: { flex: 1, backgroundColor: C.surface, borderRadius: R.md, padding: 11, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  quickIcon: { width: 30, height: 30, borderRadius: 8, alignItems: "center", justifyContent: "center" },
});
