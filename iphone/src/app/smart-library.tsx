import { router, useLocalSearchParams } from "expo-router";
import React, { useEffect, useMemo, useRef, useState } from "react";
import { FlatList, ScrollView, StyleSheet, Switch, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { Hit, saveHit, searchCovers, SOURCES } from "@/lib/covers";
import { deleteFile, fileExists } from "@/lib/files";
import { fmtTime, norm } from "@/lib/groups";
import { fillAccents } from "@/lib/importer";
import { say } from "@/lib/jobs";
import {
  albumCover, changes, defaults, draftFor, queryFor, reviewWarning, safeToApply, scanLibrary,
  searchCatalog, SmartMatch, tags,
} from "@/lib/smartLibrary";
import { getSong, updateSong, useSong, useSongs } from "@/lib/store";
import type { Song } from "@/lib/types";
import { Identify } from "@/ui/identify";
import { Btn, Chip, Cover, Empty, Icon, Screen, Tap, TopBar, useAccent } from "@/ui/kit";
import { C, F, R } from "@/ui/theme";

export default function SmartLibrary() {
  const { id } = useLocalSearchParams<{ id?: string }>();
  const song = useSong(id);
  return (
    <Screen>
      <TopBar solid title={id ? "Review song" : "Smart Library"} />
      {!id ? <Library /> : song ? <Review key={id} song={song} /> :
        <Empty title="This song is no longer here" icon="musical-note" />}
    </Screen>
  );
}

const filters = ["Missing details", "Missing covers", "All songs"] as const;
function Library() {
  const songs = useSongs(), accent = useAccent(), ins = useSafeAreaInsets();
  const [filter, setFilter] = useState<number | null>(null);
  const [query, setQuery] = useState("");
  const lists = useMemo(() => {
    const all = scanLibrary(songs);
    return [all.filter(x => x.gaps.length), all.filter(x => x.cover), all];
  }, [songs]);
  const current = filter ?? (lists[0].length ? 0 : lists[1].length ? 1 : 2);
  const term = norm(query);
  const rows = lists[current].filter(({ song }) => !term || norm([song.title, song.artist, song.album].join(" ")).includes(term));
  return (
    <View style={[s.page, { paddingTop: ins.top + 68 }]}>
      <Text style={s.heading}>{songs.length} {songs.length === 1 ? "song" : "songs"} checked on this phone</Text>
      <Text style={s.sub}>Choose a song to review. Online searches start only when you ask.</Text>
      <TextInput style={s.input} placeholderTextColor={C.sub} placeholder="Filter by title, artist or album" value={query}
        onChangeText={setQuery} keyboardAppearance="dark" autoCorrect={false} clearButtonMode="while-editing" />
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ flexGrow: 0 }}>
        {filters.map((label, i) => <Chip key={label} label={label + " · " + lists[i].length} on={i === current} accent={accent} onPress={() => setFilter(i)} />)}
      </ScrollView>
      <FlatList data={rows} keyExtractor={item => item.song.id} contentContainerStyle={{ paddingBottom: ins.bottom + 30 }}
        keyboardDismissMode="on-drag" keyboardShouldPersistTaps="handled"
        ListEmptyComponent={<Text style={s.sub}>{!songs.length ? "Add songs in More to get started." : term ? "No songs match that filter." : "Nothing missing here."}</Text>}
        renderItem={({ item: { song, gaps, cover } }) => (
          <Tap style={s.song} onPress={() => router.push({ pathname: "/smart-library", params: { id: song.id } })}>
            <Cover size={50} uri={song.coverUri} />
            <View style={{ flex: 1 }}>
              <Text style={s.body} numberOfLines={1}>{song.title || "Untitled"}</Text>
              <Text style={s.sub} numberOfLines={1}>{song.artist}</Text>
              {gaps.length || cover ? <Text style={[F.small, { color: accent }]}>Missing {[...gaps, ...(cover ? ["cover"] : [])].join(", ")}</Text> : null}
            </View>
            <Icon name="chevron-forward" color={C.sub} size={17} />
          </Tap>
        )} />
    </View>
  );
}

function Review({ song }: { song: Song }) {
  const ins = useSafeAreaInsets(), accent = useAccent(), songs = useSongs();
  const [original] = useState(song);
  const [query, setQuery] = useState(() => queryFor(song));
  const [results, setResults] = useState<SmartMatch[]>([]);
  const [searching, setSearching] = useState(false);
  const [status, setStatus] = useState("");
  const [draft, setDraft] = useState(() => draftFor(song));
  const [selected, setSelected] = useState(() => defaults(song, draft));
  const [source, setSource] = useState("Your song");
  const [version, setVersion] = useState<SmartMatch>();
  const [hit, setHit] = useState<Hit>();
  const [includeArt, setIncludeArt] = useState(false);
  const [covers, setCovers] = useState<Hit[]>([]);
  const [coverStatus, setCoverStatus] = useState("");
  const [error, setError] = useState("");
  const [saving, setSaving] = useState(false);
  const request = useRef<AbortController | null>(null);
  const coverRun = useRef(0);
  const mounted = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; request.current?.abort(); };
  }, []);
  const local = useMemo(() => albumCover({ ...original, title: draft.title, artist: draft.artist, album: draft.album }, songs),
    [original, draft.title, draft.artist, draft.album, songs]);
  const art = hit?.small ?? local;
  const warning = reviewWarning(original, version);
  const hasChanges = (includeArt && !!art) || tags.some(k => selected[k]);
  const coverQuery = queryFor({ title: draft.title, artist: draft.artist, album: draft.album }, true);

  const search = async () => {
    if (!query.trim() || searching) return;
    const ctl = new AbortController();
    request.current = ctl;
    setSearching(true); setResults([]); setStatus("");
    try {
      const matches = await searchCatalog(query, original, ctl);
      if (request.current !== ctl || !mounted.current) return;
      setResults(matches);
      setStatus(matches.length ? "Tap a version to preview its details." : "No matches. Try a shorter title or another artist.");
    } catch {
      if (request.current === ctl && mounted.current) setStatus("Couldn’t reach iTunes. Check your connection and retry.");
    } finally {
      if (request.current === ctl && mounted.current) setSearching(false);
    }
  };

  const preview = (match: SmartMatch, label: string) => {
    request.current?.abort(); request.current = null; setSearching(false);
    coverRun.current++; setCovers([]); setCoverStatus(""); setError("");
    const next = draftFor(match);
    setDraft(next); setSelected(defaults(original, next, match)); setSource(label); setVersion(match);
    setQuery(queryFor(match));
    const url = match.artwork;
    setHit(url?.startsWith("https://") ? { source: label, title: match.title, artist: match.artist, big: url, small: url } : undefined);
    setIncludeArt(false);
  };

  const lookup = () => {
    const run = ++coverRun.current;
    setCovers([]); setCoverStatus("Checking cover sites…");
    void searchCovers(coverQuery, (hits, pending, failed) => {
      if (!mounted.current || run !== coverRun.current) return;
      const usable = hits.filter(h => h.small.startsWith("https://") && (h.big.startsWith("https://") || /^yt:[\w-]{11}$/.test(h.big)));
      setCovers(usable.slice(0, 24));
      setCoverStatus(pending ? `Checking ${pending} more sites…` : [
        usable.length ? "Tap a picture to select it." : "No covers found. Check the artist and album.",
        failed.length ? "Unavailable · " + failed.join(", ") : "",
      ].filter(Boolean).join(" "));
    });
  };

  const apply = async () => {
    if (saving) return;
    setSaving(true); setError("");
    let download: string | undefined;
    try {
      const patch = changes(original, draft, selected);
      if (includeArt && art) {
        if (hit) download = await saveHit(hit);
        patch.coverUri = download ?? local;
        if (!fileExists(patch.coverUri)) throw new Error("Cover unavailable. Choose another or switch off the cover.");
        patch.accent = undefined;
      }
      if (!Object.keys(patch).length) throw new Error("Select a changed field or a cover first.");
      if (!mounted.current) return;
      if (!safeToApply(original, getSong(song.id), patch)) throw new Error("The song changed during review. Reopen it to review the latest details.");
      updateSong(song.id, patch);
      download = undefined;
      if (patch.coverUri) void fillAccents();
      say("Saved in AURA");
      if (router.canGoBack()) router.back(); else router.replace("/smart-library");
    } catch (e) {
      if (mounted.current) setError(e instanceof Error ? e.message : "Couldn’t save. Please retry.");
    } finally {
      if (download) deleteFile(download);
      if (mounted.current) setSaving(false);
    }
  };

  return (
    <ScrollView contentContainerStyle={[s.content, { paddingTop: ins.top + 66, paddingBottom: ins.bottom + 36 }]}
      automaticallyAdjustKeyboardInsets keyboardDismissMode="on-drag" keyboardShouldPersistTaps="handled">
      <View style={s.row}>
        <Cover size={62} uri={original.coverUri} />
        <View style={{ flex: 1 }}>
          <Text style={s.heading}>{original.title}</Text>
          <Text style={s.sub}>{[original.artist, original.album, original.duration && fmtTime(original.duration)].filter(Boolean).join(" · ")}</Text>
        </View>
      </View>
      <View style={s.panel} pointerEvents={saving ? "none" : "auto"}>
        <Text style={s.heading}>Find a version</Text>
        <Text style={s.sub}>Search sends this text to iTunes. You can also edit details below while offline.</Text>
        <TextInput style={s.input} value={query} onChangeText={setQuery} placeholder="Artist and title" placeholderTextColor={C.sub}
          onSubmitEditing={() => void search()} returnKeyType="search" keyboardAppearance="dark" autoCorrect={false} />
        <Btn label={searching ? "Searching…" : "Search iTunes"} disabled={!query.trim() || searching} icon="search" kind="soft" onPress={() => void search()} />
        <Identify song={song} onMatch={(match: SmartMatch) => preview(match, "AudD audio match")} />
        {status ? <Text style={s.sub}>{status}</Text> : null}
        {results.length ? <ScrollView horizontal showsHorizontalScrollIndicator={false} keyboardShouldPersistTaps="handled">
          {results.map((m, i) => (
            <Tap key={i} style={[s.version, version === m && { borderColor: accent }]} onPress={() => preview(m, "iTunes · " + (i + 1))}>
              <Text style={s.body} numberOfLines={2}>{m.title}</Text>
              <Text style={s.sub} numberOfLines={2}>{[m.artist, m.album].filter(Boolean).join(" · ")}</Text>
              <Text style={[F.small, { color: accent }]}>{[m.year, m.track && "Track " + m.track, m.duration && fmtTime(m.duration)].filter(Boolean).join(" · ")}</Text>
            </Tap>
          ))}
        </ScrollView> : null}
      </View>
      <View style={s.panel} pointerEvents={saving ? "none" : "auto"}>
        <Text style={s.heading}>{source}{version?.duration ? " · " + fmtTime(version.duration) : ""}</Text>
        {!!warning && <Text style={[s.sub, { color: C.gold }]}>{warning}</Text>}
        <Text style={s.sub}>Only switched-on changes will be saved. Your original audio file stays untouched.</Text>
        {tags.map(k => (
          <View key={k}>
            <Text style={s.sub}>{k[0].toUpperCase() + k.slice(1)} · {original[k] || "Missing"}</Text>
            <View style={s.row}>
              <TextInput style={[s.input, { flex: 1 }]} accessibilityLabel={k} value={draft[k]} keyboardAppearance="dark"
                keyboardType={k === "year" || k === "track" ? "number-pad" : "default"} autoCorrect={false}
                placeholder={"Enter " + k} placeholderTextColor={C.sub}
                onChangeText={value => {
                  setError(""); setDraft({ ...draft, [k]: value });
                  setSelected({ ...selected, [k]: !!value.trim() && value.trim() !== String(original[k] ?? "") });
                  if (k !== "year" && k !== "track") {
                    coverRun.current++; setCovers([]); setCoverStatus(""); setIncludeArt(false); setHit(undefined);
                  }
                }} />
              <Switch accessibilityLabel={"Apply " + k} trackColor={{ true: accent }} value={selected[k]}
                disabled={!draft[k].trim() || draft[k].trim() === String(original[k] ?? "")}
                onValueChange={on => setSelected({ ...selected, [k]: on })} />
            </View>
          </View>
        ))}
      </View>
      <View style={s.panel} pointerEvents={saving ? "none" : "auto"}>
        <Text style={s.heading}>Artwork</Text>
        {art ? <View style={s.row}>
          <Cover uri={art} size={72} />
          <View style={{ flex: 1 }}>
            <Text style={s.body}>{hit?.source ?? "From this album on your phone"}</Text>
            <Text style={s.sub}>{original.coverUri ? "Replace current cover" : "Use this cover"}</Text>
          </View>
          <Switch accessibilityLabel="Apply artwork" value={includeArt} trackColor={{ true: accent }} onValueChange={setIncludeArt} />
        </View> : null}
        <Text style={s.sub}>{coverQuery ? "Search " + SOURCES.join(", ") + " for “" + coverQuery + "”" : "Enter an artist, title or album above."}</Text>
        <Btn kind="soft" icon="images-outline" label="Find artwork" disabled={!coverQuery} onPress={lookup} />
        {coverStatus ? <Text style={s.sub}>{coverStatus}</Text> : null}
        {covers.length ? <ScrollView horizontal showsHorizontalScrollIndicator={false}>
          {covers.map(h => (
            <Tap key={h.big} style={{ width: 92, marginRight: 10 }} onPress={() => { setHit(h); setIncludeArt(true); setError(""); }}>
              <Cover uri={h.small} size={92} />
              <Text style={[s.sub, h.big === hit?.big && { color: accent }]} numberOfLines={1}>{h.source}</Text>
            </Tap>
          ))}
        </ScrollView> : null}
      </View>
      {error ? <Text style={[s.body, { color: C.danger }]}>{error}</Text> : null}
      <Btn label={saving ? "Saving…" : "Apply selected changes"} icon="checkmark" disabled={saving || !hasChanges} accent={accent} onPress={() => void apply()} />
    </ScrollView>
  );
}

const s = StyleSheet.create({
  page: { flex: 1, gap: 12, paddingHorizontal: 18 },
  content: { gap: 16, paddingHorizontal: 18 },
  panel: { backgroundColor: C.surface, padding: 14, borderRadius: R.lg, gap: 10 },
  heading: { ...F.h3, color: C.text },
  body: { ...F.body, color: C.text },
  sub: { ...F.small, color: C.sub, lineHeight: 18 },
  row: { flexDirection: "row", gap: 12, alignItems: "center" },
  song: { flexDirection: "row", gap: 12, alignItems: "center", paddingVertical: 11, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: C.hair },
  input: { backgroundColor: C.surface2, color: C.text, height: 46, paddingHorizontal: 12, borderRadius: R.md, fontSize: 16 },
  version: { width: 198, marginRight: 10, borderRadius: R.md, padding: 12, borderColor: C.hair, borderWidth: 1.5, backgroundColor: C.surface2, gap: 5 },
});
