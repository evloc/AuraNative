import { router, useLocalSearchParams } from "expo-router";
import React, { useMemo, useState } from "react";
import { KeyboardAvoidingView, Platform, ScrollView, StyleSheet, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { erasOf, mainArtist } from "@/lib/groups";
import { readTags } from "@/lib/importer";
import { coverFromFiles, coverFromPhotos } from "@/lib/pictures";
import { say } from "@/lib/jobs";
import { updateSong, useSong, useSongs } from "@/lib/store";
import { Song } from "@/lib/types";
import { Btn, Chip, Cover, Empty, Screen, TopBar, Tap, useAccent } from "@/ui/kit";
import { askText } from "@/ui/sheet";
import { C, F, R } from "@/ui/theme";

export default function EditInfo() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const song = useSong(id);
  if (!song) return <Screen><TopBar /><Empty icon="musical-note" title="That song isn't here anymore" /></Screen>;
  return <Form song={song} />;
}

function Form({ song }: { song: Song }) {
  const ins = useSafeAreaInsets();
  const accent = useAccent();
  const songs = useSongs();
  const eras = useMemo(() => erasOf(songs).map((e) => e.name), [songs]);
  const [f, setF] = useState({
    title: song.title, artist: song.artist, album: song.album ?? "", albumArtist: song.albumArtist ?? "", era: song.era ?? "",
    year: song.year ? String(song.year) : "", track: song.track ? String(song.track) : "",
  });
  const put = (k: keyof typeof f) => (v: string) => setF((x) => ({ ...x, [k]: v }));
  const save = () => {
    updateSong(song.id, {
      title: f.title.trim() || song.title, artist: f.artist.trim() || "Unknown Artist", album: f.album.trim() || undefined,
      albumArtist: f.albumArtist.trim() || undefined, era: f.era.trim() || undefined,
      year: parseInt(f.year, 10) || undefined, track: parseInt(f.track, 10) || undefined,
    });
    say("Saved");
    router.back();
  };
  const ids = [song.id];

  return (
    <Screen>
      <TopBar title="Edit info" solid right={<Tap onPress={save}><Text style={[F.body, { color: accent, fontWeight: "800", paddingHorizontal: 8 }]}>Save</Text></Tap>} />
      <KeyboardAvoidingView behavior={Platform.OS === "ios" ? "padding" : undefined} style={{ flex: 1 }}>
        <ScrollView contentContainerStyle={{ paddingTop: ins.top + 64, paddingBottom: ins.bottom + 40, paddingHorizontal: 20 }} keyboardDismissMode="on-drag">
          <View style={{ alignItems: "center" }}>
            <Cover uri={song.coverUri} size={180} radius={16} accent={song.accent} />
            <View style={es.coverBtns}>
              <Btn small label="Find a cover" icon="search" accent={accent} onPress={() => router.push({ pathname: "/covers", params: { ids: song.id, q: `${mainArtist(f.artist)} ${f.album || f.title}` } })} />
              <Btn small kind="soft" label="Photos" icon="images-outline" onPress={() => void coverFromPhotos(ids)} />
              <Btn small kind="soft" label="Files" icon="folder-outline" onPress={() => void coverFromFiles(ids)} />
            </View>
            {song.coverUri ? <Tap onPress={() => updateSong(song.id, { coverUri: undefined, accent: undefined })}><Text style={[F.small, { color: C.faint, marginTop: 10 }]}>Remove the cover</Text></Tap> : null}
          </View>

          <Field label="Title" value={f.title} onChange={put("title")} />
          <Field label="Artist" value={f.artist} onChange={put("artist")} />
          <Field label="Album" value={f.album} onChange={put("album")} />
          <Field label="Album artist" value={f.albumArtist} onChange={put("albumArtist")} placeholder={mainArtist(f.artist)} />
          <Field label="Era" value={f.era} onChange={put("era")} placeholder="Like: Goodbye & Good Riddance" />
          {eras.length ? (
            <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ marginTop: 8 }}>
              {eras.map((e) => <Chip key={e} label={e} on={f.era.trim().toLowerCase() === e.toLowerCase()} accent={accent} onPress={() => put("era")(f.era === e ? "" : e)} />)}
            </ScrollView>
          ) : null}
          <View style={{ flexDirection: "row", gap: 12 }}>
            <View style={{ flex: 1 }}><Field label="Year" value={f.year} onChange={put("year")} number /></View>
            <View style={{ flex: 1 }}><Field label="Track number" value={f.track} onChange={put("track")} number /></View>
          </View>

          <Text style={[F.tiny, { color: C.faint, marginTop: 28 }]}>LYRICS</Text>
          <Text style={[F.small, { color: C.sub, marginTop: 6 }]}>
            {song.lyrics ? `${song.lyrics.includes("[0") || song.lyrics.includes("[1") ? "Timed lyrics" : "Lyrics"}${song.lyricsFrom ? ` from ${song.lyricsFrom}` : ""}` : "None yet"}
          </Text>
          <View style={[es.coverBtns, { justifyContent: "flex-start" }]}>
            <Btn small label="Find lyrics" icon="search" kind="soft" onPress={() => router.push({ pathname: "/lyrics/[id]", params: { id: song.id } })} />
            <Btn small label={song.lyrics ? "Edit" : "Type them"} icon="create-outline" kind="soft" onPress={() => askText({ title: "Lyrics", sub: "Plain lines, or timed .lrc lines like [01:02.50] words", initial: song.lyrics ?? "", multiline: true, ok: "Save", onDone: (t) => updateSong(song.id, { lyrics: t.trim() || undefined, lyricOffset: 0, lyricsFrom: t.trim() ? "you" : undefined }) })} />
            {song.lyrics ? <Btn small label="Remove" icon="trash-outline" kind="danger" onPress={() => updateSong(song.id, { lyrics: undefined, lyricOffset: 0, lyricsFrom: undefined, lyricsChecked: Date.now() })} /> : null}
          </View>

          <View style={{ marginTop: 30 }}>
            <Btn label="Read the info from the file again" icon="refresh" kind="ghost" onPress={() => { void readTags([song.id], true).then(() => router.back()); }} />
          </View>
          <Text style={[F.small, { color: C.faint, marginTop: 12, textAlign: "center", lineHeight: 18 }]}>
            Changes are kept in AURA on this phone. The song file itself isn’t changed.
          </Text>
        </ScrollView>
      </KeyboardAvoidingView>
    </Screen>
  );
}

function Field({ label, value, onChange, placeholder, number }: { label: string; value: string; onChange: (v: string) => void; placeholder?: string; number?: boolean }) {
  return (
    <View style={{ marginTop: 16 }}>
      <Text style={[F.tiny, { color: C.faint, marginBottom: 7 }]}>{label.toUpperCase()}</Text>
      <TextInput value={value} onChangeText={onChange} placeholder={placeholder} placeholderTextColor={C.faint} style={es.input}
        keyboardType={number ? "number-pad" : "default"} keyboardAppearance="dark" selectionColor={C.accent} autoCorrect={false} />
    </View>
  );
}

const es = StyleSheet.create({
  coverBtns: { flexDirection: "row", flexWrap: "wrap", justifyContent: "center", gap: 8, marginTop: 16 },
  input: { height: 48, borderRadius: R.md, backgroundColor: C.surface, color: C.text, paddingHorizontal: 14, fontSize: 16, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
});
