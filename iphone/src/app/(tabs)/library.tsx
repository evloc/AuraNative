import { router, useLocalSearchParams } from "expo-router";
import React, { useEffect, useMemo, useRef, useState } from "react";
import { FlatList, ScrollView, StyleSheet, Text, TextInput, useWindowDimensions, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { Group, albumsOf, artistsOf, erasOf, search } from "@/lib/groups";
import { pickAndImport } from "@/lib/importer";
import { playList } from "@/lib/player";
import { SMART, describeSmart, runSmart, smartSongs } from "@/lib/smart";
import { newPlaylist, setSettings, useHistory, usePlaylists, useSettings, useSmartLists, useSongs } from "@/lib/store";
import { Settings, Song } from "@/lib/types";
import { BAR_SPACE } from "@/ui/bar";
import { Card } from "@/ui/cards";
import { Btn, Chip, Cover, Empty, Icon, IconBtn, Screen, Tap, useAccent } from "@/ui/kit";
import { askText, showSheet } from "@/ui/sheet";
import { ROW, SongRow } from "@/ui/songs";
import { C, F, R, alpha } from "@/ui/theme";

const TABS = ["Songs", "Artists", "Albums", "Eras", "Playlists", "Favorites"] as const;
type Tab = (typeof TABS)[number];
const SORTS: { k: Settings["sort"]; label: string }[] = [
  { k: "recent", label: "Recently added" }, { k: "title", label: "Title" }, { k: "artist", label: "Artist" }, { k: "plays", label: "Most played" },
];

export default function Library() {
  const ins = useSafeAreaInsets();
  const params = useLocalSearchParams<{ tab?: string; sort?: string; search?: string }>();
  const songs = useSongs();
  const settings = useSettings();
  const accent = useAccent();
  const [tab, setTab] = useState<Tab>("Songs");
  const [q, setQ] = useState("");
  const input = useRef<React.ComponentRef<typeof TextInput>>(null);

  useEffect(() => {
    // Home's buttons open a tab here
    // eslint-disable-next-line react-hooks/set-state-in-effect
    if (params.tab && (TABS as readonly string[]).includes(params.tab)) setTab(params.tab as Tab);
    if (params.sort) { setTab("Songs"); setSettings({ sort: params.sort as Settings["sort"] }); }
    if (params.search) setTimeout(() => input.current?.focus(), 300);
  }, [params.tab, params.sort, params.search]);

  const sorted = useMemo(() => {
    const list = songs.slice();
    const by: Record<Settings["sort"], (a: Song, b: Song) => number> = {
      recent: (a, b) => b.addedAt - a.addedAt,
      title: (a, b) => a.title.localeCompare(b.title, undefined, { sensitivity: "base" }),
      artist: (a, b) => a.artist.localeCompare(b.artist, undefined, { sensitivity: "base" }) || a.title.localeCompare(b.title),
      plays: (a, b) => (b.plays || 0) - (a.plays || 0) || (b.lastPlayed || 0) - (a.lastPlayed || 0),
    };
    return list.sort(by[settings.sort] ?? by.recent);
  }, [songs, settings.sort]);

  const found = useMemo(() => (q.trim() ? search(songs, q) : null), [songs, q]);
  const shown = found ?? (tab === "Favorites" ? sorted.filter((s) => s.favorite) : sorted);
  const ids = useMemo(() => shown.map((s) => s.id), [shown]);

  const header = (
    <View style={{ paddingTop: ins.top + 10 }}>
      <View style={ls.head}>
        <Text style={[F.hero, { color: C.text, flex: 1 }]}>Library</Text>
        <IconBtn name="add" onPress={() => void pickAndImport()} bg={alpha("#FFFFFF", 0.08)} />
      </View>
      <View style={ls.search}>
        <Icon name="search" size={18} color={C.faint} />
        <TextInput ref={input} value={q} onChangeText={setQ} placeholder="Songs, artists, albums, eras" placeholderTextColor={C.faint}
          style={ls.searchInput} selectionColor={accent} returnKeyType="search" keyboardAppearance="dark" clearButtonMode="while-editing" autoCorrect={false} />
      </View>
      {!found ? (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ paddingHorizontal: 18, paddingVertical: 12 }}>
          {TABS.map((t) => <Chip key={t} label={t} on={tab === t} onPress={() => setTab(t)} accent={accent} />)}
        </ScrollView>
      ) : <View style={{ height: 12 }} />}
    </View>
  );

  if (!found && (tab === "Artists" || tab === "Albums" || tab === "Eras" || tab === "Playlists")) {
    return (
      <Screen>
        {tab === "Playlists" ? <Playlists header={header} /> : <Groups kind={tab} header={header} songs={songs} />}
      </Screen>
    );
  }

  return (
    <Screen>
      <FlatList
        data={shown}
        keyExtractor={(s) => s.id}
        renderItem={({ item }) => <SongRow song={item} onPress={() => playList(ids, item.id, false)} />}
        getItemLayout={(_, i) => ({ length: ROW, offset: ROW * i, index: i })}
        keyboardDismissMode="on-drag"
        ListHeaderComponent={
          <>
            {header}
            {found ? <SearchGroups q={q} songs={songs} /> : null}
            {shown.length ? (
              <View style={ls.actions}>
                <Btn label="Play" icon="play" onPress={() => playList(ids, ids[0], false)} style={{ flex: 1 }} accent={accent} />
                <Btn label="Shuffle" icon="shuffle" kind="soft" onPress={() => playList(ids, undefined, true)} style={{ flex: 1 }} />
                {!found && tab === "Songs" ? (
                  <IconBtn name="swap-vertical" bg={alpha("#FFFFFF", 0.08)} onPress={() => showSheet({ title: "Sort songs by", items: SORTS.map((x) => ({ label: x.label, icon: "reorder-four-outline", on: settings.sort === x.k, onPress: () => setSettings({ sort: x.k }) })) })} />
                ) : null}
              </View>
            ) : null}
            {found ? <Text style={[F.tiny, { color: C.faint, paddingHorizontal: 20, marginBottom: 4 }]}>{shown.length} SONG{shown.length === 1 ? "" : "S"}</Text> : null}
          </>
        }
        ListEmptyComponent={
          found ? <Empty icon="search" title="Nothing found" sub={`No songs match "${q}".`} />
            : tab === "Favorites" ? <Empty icon="heart-outline" title="No favorites yet" sub="Tap the heart in Now Playing (or a song's menu) to keep your favorites here." />
            : <Empty icon="musical-notes" title="No songs yet" sub="Add songs from the Files app."><Btn label="Add songs" icon="add" onPress={() => void pickAndImport()} /></Empty>
        }
        contentContainerStyle={{ paddingBottom: BAR_SPACE }}
        initialNumToRender={14}
        windowSize={11}
      />
    </Screen>
  );
}

// while searching: artists, albums and eras that match too
function SearchGroups({ q, songs }: { q: string; songs: Song[] }) {
  const words = q.toLowerCase().split(/\s+/).filter(Boolean);
  const match = (g: Group) => words.every((w) => g.name.toLowerCase().includes(w));
  const artists = artistsOf(songs).filter(match).slice(0, 8);
  const albums = albumsOf(songs).filter(match).slice(0, 8);
  const eras = erasOf(songs).filter(match).slice(0, 8);
  const all = [...artists.map((g) => ({ g, k: "artist" as const })), ...eras.map((g) => ({ g, k: "era" as const })), ...albums.map((g) => ({ g, k: "album" as const }))];
  if (!all.length) return null;
  return (
    <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ paddingHorizontal: 18, gap: 14, paddingBottom: 18 }}>
      {all.map(({ g, k }) => (
        <Tap key={k + g.key} style={{ width: 104, alignItems: "center" }} onPress={() => router.push({ pathname: `/${k}/[key]` as any, params: { key: g.key } })}>
          <Cover uri={g.cover} size={104} round={k === "artist"} radius={R.md} accent={g.accent} />
          <Text style={[F.small, { color: C.text, fontWeight: "700", marginTop: 7 }]} numberOfLines={1}>{g.name}</Text>
          <Text style={[F.small, { color: C.faint, fontSize: 11 }]}>{k === "artist" ? "Artist" : k === "era" ? "Era" : "Album"}</Text>
        </Tap>
      ))}
    </ScrollView>
  );
}

function Groups({ kind, header, songs }: { kind: "Artists" | "Albums" | "Eras"; header: React.ReactElement; songs: Song[] }) {
  const { width } = useWindowDimensions();
  const groups = kind === "Artists" ? artistsOf(songs) : kind === "Albums" ? albumsOf(songs) : erasOf(songs);
  const path = kind === "Artists" ? "/artist/[key]" : kind === "Albums" ? "/album/[key]" : "/era/[key]";
  const empty = kind === "Albums"
    ? <Empty icon="disc-outline" title="No albums yet" sub="Songs with an album name in their info show up here. Edit a song's info to set one." />
    : kind === "Eras"
    ? <Empty icon="time-outline" title="No eras yet" sub="Put songs in an era with Edit info (open a song's menu → Edit info → Era), or set one for a whole album from the album's page." />
    : <Empty icon="person-outline" title="No artists yet" />;
  if (kind === "Artists") {
    return (
      <FlatList
        data={groups} keyExtractor={(g) => g.key} ListHeaderComponent={header} ListEmptyComponent={empty}
        contentContainerStyle={{ paddingBottom: BAR_SPACE }}
        renderItem={({ item }) => (
          <Tap onPress={() => router.push({ pathname: path, params: { key: item.key } })} scale={0.985} style={ls.artist}>
            <Cover uri={item.cover} size={56} round accent={item.accent} />
            <View style={{ flex: 1, marginLeft: 14 }}>
              <Text style={[F.body, { color: C.text, fontSize: 16, fontWeight: "700" }]} numberOfLines={1}>{item.name}</Text>
              <Text style={[F.small, { color: C.sub, marginTop: 2 }]}>{item.sub}{item.plays ? ` · ${item.plays} plays` : ""}</Text>
            </View>
            <Icon name="chevron-forward" size={18} color={C.faint} />
          </Tap>
        )}
      />
    );
  }
  const size = (width - 18 * 2 - 14) / 2;
  return (
    <FlatList
      data={groups} keyExtractor={(g) => g.key} numColumns={2} ListHeaderComponent={header} ListEmptyComponent={empty}
      columnWrapperStyle={{ paddingHorizontal: 18, gap: 14, marginBottom: 18 }}
      contentContainerStyle={{ paddingBottom: BAR_SPACE }}
      renderItem={({ item }) => (
        <Card cover={item.cover} accent={item.accent} size={size} title={item.name}
          sub={kind === "Albums" ? item.sub : `${item.songs.length} songs${item.year ? " · " + item.year : ""}`}
          onPress={() => router.push({ pathname: path, params: { key: item.key } })} />
      )}
    />
  );
}

function Playlists({ header }: { header: React.ReactElement }) {
  const pls = usePlaylists();
  const songs = useSongs();
  const history = useHistory();
  const mySmart = useSmartLists();
  const byId = useMemo(() => new Map(songs.map((s) => [s.id, s])), [songs]);
  const accent = useAccent();
  return (
    <FlatList
      data={pls} keyExtractor={(p) => p.id}
      contentContainerStyle={{ paddingBottom: BAR_SPACE }}
      ListHeaderComponent={
        <>
          {header}
          <Tap style={ls.artist} scale={0.985} onPress={() => askText({ title: "New playlist", placeholder: "Name it", ok: "Create", onDone: (n) => { const id = newPlaylist(n); router.push({ pathname: "/playlist/[id]", params: { id } }); } })}>
            <View style={[ls.newPl, { backgroundColor: alpha(accent, 0.16) }]}><Icon name="add" size={28} color={accent} /></View>
            <Text style={[F.body, { color: C.text, fontSize: 16, fontWeight: "700", marginLeft: 14 }]}>New playlist</Text>
          </Tap>
          <Text style={[F.tiny, { color: C.faint, paddingHorizontal: 20, marginTop: 14, marginBottom: 4 }]}>SMART PLAYLISTS</Text>
          {SMART.map((m) => {
            const n = smartSongs(m.key, songs, history).length;
            return (
              <Tap key={m.key} onPress={() => router.push({ pathname: "/smart/[key]", params: { key: m.key } })} scale={0.985} style={ls.artist}>
                <View style={[ls.newPl, { backgroundColor: alpha(accent, 0.12) }]}><Icon name={m.icon} size={24} color={accent} /></View>
                <View style={{ flex: 1, marginLeft: 14 }}>
                  <Text style={[F.body, { color: C.text, fontSize: 16, fontWeight: "700" }]} numberOfLines={1}>{m.name}</Text>
                  <Text style={[F.small, { color: C.sub, marginTop: 2 }]}>{n} song{n === 1 ? "" : "s"}</Text>
                </View>
                <Icon name="chevron-forward" size={18} color={C.faint} />
              </Tap>
            );
          })}
          {mySmart.map((m) => {
            const n = runSmart(m, songs).length;
            return (
              <Tap key={m.id} onPress={() => router.push({ pathname: "/smart/[key]", params: { key: m.id } })} scale={0.985} style={ls.artist}>
                <View style={[ls.newPl, { backgroundColor: alpha(accent, 0.12) }]}><Icon name="options-outline" size={24} color={accent} /></View>
                <View style={{ flex: 1, marginLeft: 14 }}>
                  <Text style={[F.body, { color: C.text, fontSize: 16, fontWeight: "700" }]} numberOfLines={1}>{m.name}</Text>
                  <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{n} song{n === 1 ? "" : "s"} · {describeSmart(m)}</Text>
                </View>
                <Icon name="chevron-forward" size={18} color={C.faint} />
              </Tap>
            );
          })}
          <Tap onPress={() => router.push("/smart-edit")} scale={0.985} style={ls.artist}>
            <View style={[ls.newPl, { backgroundColor: alpha("#FFFFFF", 0.06) }]}><Icon name="add" size={24} color={C.sub} /></View>
            <Text style={[F.body, { color: C.sub, fontSize: 15, fontWeight: "600", marginLeft: 14 }]}>New smart playlist</Text>
          </Tap>
          {pls.length ? <Text style={[F.tiny, { color: C.faint, paddingHorizontal: 20, marginTop: 14, marginBottom: 4 }]}>YOUR PLAYLISTS</Text> : null}
        </>
      }
      renderItem={({ item }) => {
        const first = item.songIds.map((id) => byId.get(id)).find((s) => s?.coverUri);
        return (
          <Tap onPress={() => router.push({ pathname: "/playlist/[id]", params: { id: item.id } })} scale={0.985} style={ls.artist}>
            <Cover uri={first?.coverUri} size={56} radius={10} accent={first?.accent} />
            <View style={{ flex: 1, marginLeft: 14 }}>
              <Text style={[F.body, { color: C.text, fontSize: 16, fontWeight: "700" }]} numberOfLines={1}>{item.name}</Text>
              <Text style={[F.small, { color: C.sub, marginTop: 2 }]}>{item.songIds.length} songs</Text>
            </View>
            <Icon name="chevron-forward" size={18} color={C.faint} />
          </Tap>
        );
      }}
    />
  );
}

const ls = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 20 },
  search: { flexDirection: "row", alignItems: "center", marginHorizontal: 18, marginTop: 14, height: 44, borderRadius: R.md, backgroundColor: C.surface, paddingHorizontal: 12, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  searchInput: { flex: 1, color: C.text, fontSize: 16, marginLeft: 8, height: 44 },
  actions: { flexDirection: "row", alignItems: "center", gap: 10, paddingHorizontal: 18, marginBottom: 10 },
  artist: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingVertical: 8 },
  newPl: { width: 56, height: 56, borderRadius: 10, alignItems: "center", justifyContent: "center" },
});
