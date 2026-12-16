import Constants from "expo-constants";
import React, { useMemo, useState } from "react";
import { Alert, Platform, ScrollView, StyleSheet, Switch, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { fileExists } from "@/lib/files";
import { artistsOf, fmtLong } from "@/lib/groups";
import { fillAccents, findLostFiles, pickAndImport, readTags } from "@/lib/importer";
import { autoFind } from "@/lib/lyrics";
import { say, setJob } from "@/lib/jobs";
import { cancelPairing, getSyncView, pair, syncNow, unpair, useSync } from "@/lib/favSync";
import { usePlayer } from "@/lib/player";
import { getState, setSettings, updateSongs, useHistory, useSettings, useSongs } from "@/lib/store";
import { Song } from "@/lib/types";
import { BAR_SPACE } from "@/ui/bar";
import { Icon, IconName, Screen, SectionTitle, Tap, useAccent } from "@/ui/kit";
import { askText, showSheet } from "@/ui/sheet";
import { sleepMenu } from "@/ui/sleep";
import { confirmRemove } from "@/ui/songs";
import { C, F, R } from "@/ui/theme";

export default function More() {
  const ins = useSafeAreaInsets();
  const songs = useSongs();
  const history = useHistory();
  const settings = useSettings();
  const accent = useAccent();
  const sleepAt = usePlayer((p) => p.sleepAt);
  const sync = useSync();

  const [opened] = useState(Date.now);
  const stats = useMemo(() => {
    const plays = songs.reduce((n, s) => n + (s.plays || 0), 0);
    const time = songs.reduce((n, s) => n + (s.plays || 0) * (s.duration || 0), 0);
    const week = history.filter((h) => opened - h.at < 7 * 86400000).length;
    const top = artistsOf(songs).slice().sort((a, b) => b.plays - a.plays)[0];
    return { plays, time, week, top };
  }, [songs, history, opened]);

  const lyricsForAll = async () => {
    const todo = getState().songs.filter((s) => !s.lyrics);
    if (!todo.length) { say("Every song has lyrics"); return; }
    let found = 0;
    for (let i = 0; i < todo.length; i++) {
      setJob({ label: "Finding lyrics", done: i, total: todo.length });
      await autoFind(todo[i].id);
      if (getState().byId.get(todo[i].id)?.lyrics) found++;
    }
    setJob(null);
    say(`Found lyrics for ${found} of ${todo.length} songs`);
  };

  // songs whose file isn't on the phone (they can't play)
  const checkFiles = () => {
    const { found } = findLostFiles();
    const all = getState().songs;
    const missing = all.filter((s) => !fileExists(s.uri));
    if (!missing.length) { say(found ? `Found the files for ${found} songs. All ${all.length} songs can play.` : `All ${all.length} songs have their files`); return; }
    showSheet({
      title: `${missing.length} of ${all.length} songs are missing their file`,
      sub: (found ? `Found ${found} on the phone. ` : "") + "Pick the same songs from Files to reconnect them — plays, favorites, playlists and lyrics stay.",
      items: [
        { label: "Pick the songs again (Files app)", icon: "add-circle-outline", onPress: () => void pickAndImport() },
        { label: `Remove the ${missing.length} missing songs`, icon: "trash-outline", danger: true, onPress: () => confirmRemove(missing) },
      ],
    });
  };

  const redoColors = () => {
    updateSongs(new Map(getState().songs.filter((s) => s.coverUri).map((s) => [s.id, { accent: undefined } as Partial<Song>])));
    void fillAccents();
  };

  return (
    <Screen>
      <ScrollView contentContainerStyle={{ paddingTop: ins.top + 10, paddingBottom: BAR_SPACE }}>
        <Text style={[F.hero, { color: C.text, paddingHorizontal: 20 }]}>More</Text>

        <View style={ms.stats}>
          <Stat n={String(songs.length)} label="songs" accent={accent} />
          <Stat n={String(stats.plays)} label="plays" accent={accent} />
          <Stat n={stats.time > 0 ? fmtLong(stats.time) : "0 min"} label="listened" accent={accent} />
        </View>
        {stats.top && stats.top.plays > 0 ? (
          <Text style={[F.small, { color: C.sub, paddingHorizontal: 20, marginTop: 10 }]}>
            Most played artist: <Text style={{ color: C.text, fontWeight: "700" }}>{stats.top.name}</Text> · {stats.week} plays this week
          </Text>
        ) : null}

        <SectionTitle title="Your music" />
        <View style={ms.group}>
          <Item icon="add-circle-outline" label="Add songs" sub="From the Files app or iCloud Drive (pick .lrc files too for lyrics)" onPress={() => void pickAndImport()} accent={accent} />
          <Item icon="checkmark-circle-outline" label="Check song files" sub="Finds songs whose file isn't on this phone (they can't play)" onPress={checkFiles} accent={accent} />
          <Item icon="refresh" label="Read song info again" sub="Titles, artists, albums and covers from inside the files" onPress={() => void readTags(getState().songs.map((s) => s.id), false)} accent={accent} />
          <Item icon="text-outline" label="Find lyrics for every song" sub="Looks each song up on LRCLIB" onPress={() => void lyricsForAll()} accent={accent} />
          <Item icon="color-palette-outline" label="Work out cover colors again" onPress={redoColors} accent={accent} last />
        </View>

        <SectionTitle title="Settings" />
        <View style={ms.group}>
          <View style={ms.item}>
            <Icon name="person-circle-outline" size={22} color={accent} style={{ width: 34 }} />
            <Text style={[F.body, { color: C.text, fontWeight: "600", flexShrink: 0 }]} numberOfLines={1}>Your name</Text>
            <TextInput value={settings.name} onChangeText={(name) => setSettings({ name })} placeholder="For rooms and greetings" placeholderTextColor={C.faint} style={ms.nameInput} keyboardAppearance="dark" selectionColor={accent} />
          </View>
          <Toggle icon="sparkles-outline" label="Find lyrics as songs play" value={settings.autoLyrics} onChange={(autoLyrics) => setSettings({ autoLyrics })} accent={accent} />
          <Toggle icon="color-fill-outline" label="Colors follow the cover" value={settings.coverColors} onChange={(coverColors) => { setSettings({ coverColors }); if (coverColors) void fillAccents(); }} accent={accent} />
          <Item icon={sleepAt ? "moon" : "moon-outline"} label="Sleep timer" sub={sleepAt > 0 ? `Pausing at ${new Date(sleepAt).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })}` : sleepAt === -1 ? "At the end of this song" : "Off"} accent={accent} last
            onPress={sleepMenu} />
        </View>

        <SectionTitle title="Your PC" />
        <View style={ms.group}>
          <Item icon={sync.paired ? "sync-circle" : "sync-circle-outline"} accent={accent} last
            label={sync.paired ? `Favorites sync with ${sync.peer || "your PC"}` : sync.pairing ? "Waiting for your PC…" : "Sync favorites with your PC"}
            sub={sync.error ? sync.error
              : sync.pairing ? "Click Allow on your PC. (AURA on the PC: Settings → iPhone favorites sync.)"
              : sync.paired ? (sync.busy ? "Syncing…" : sync.lastSync ? `Last synced ${ago(sync.lastSync)} · hearts go both ways while AURA is open` : "Syncing soon…")
              : "Hearts you give on the PC show up here and the other way round. Locked so only your PC and phone can read it."}
            onPress={syncMenu} />
        </View>

        <SectionTitle title="About" />
        <View style={ms.group}>
          <Item icon="information-circle-outline" label={`AURA for iPhone ${Constants.expoConfig?.version ?? ""}`} sub="Your songs live on this phone and play with no internet. Edits stay in AURA; your files aren't changed." accent={accent} last
            onPress={() => Platform.OS !== "web" && Alert.alert("AURA for iPhone", "Installed with Sideloadly. With a free Apple ID it needs installing again every 7 days — your songs and playlists stay.")} />
        </View>
      </ScrollView>
    </Screen>
  );
}

function Stat({ n, label, accent }: { n: string; label: string; accent: string }) {
  return (
    <View style={ms.stat}>
      <Text style={[F.h2, { color: C.text }]} numberOfLines={1} adjustsFontSizeToFit>{n}</Text>
      <Text style={[F.small, { color: accent, fontWeight: "700", marginTop: 2 }]}>{label}</Text>
    </View>
  );
}

function ago(t: number): string {
  const s = Math.max(0, (Date.now() - t) / 1000);
  return s < 60 ? "just now" : s < 3600 ? `${Math.floor(s / 60)} min ago` : s < 86400 ? `${Math.floor(s / 3600)} h ago` : new Date(t).toLocaleDateString();
}

function syncMenu() {
  const v = getSyncView();
  if (v.pairing) { showSheet({ title: "Waiting for your PC", sub: "Click Allow on the PC", items: [{ label: "Stop waiting", icon: "close-circle-outline", onPress: cancelPairing }] }); return; }
  if (v.paired) {
    showSheet({ title: `Synced with ${v.peer || "your PC"}`, sub: "Hearts go both ways while AURA is open on both", items: [
      { label: "Sync now", icon: "sync-outline", onPress: syncNow },
      { label: "Stop syncing (unpair)", icon: "unlink-outline", danger: true, onPress: () => Platform.OS === "web" ? void unpair() : Alert.alert("Stop syncing?", "Your favorites stay as they are on both. To sync again, pair again from the PC.", [{ text: "Cancel", style: "cancel" }, { text: "Stop syncing", style: "destructive", onPress: () => void unpair() }]) },
    ] });
    return;
  }
  askText({
    title: "Pair with your PC",
    sub: "On the PC: AURA → Settings → iPhone favorites sync → Pair. Type the code it shows.",
    placeholder: "K7QM-2XP9-RT", ok: "Pair",
    onDone: (t) => { void pair(t).then((err) => { if (err) say(err); else say("Now click Allow on your PC"); }); },
  });
}

function Item({ icon, label, sub, onPress, accent, last }: { icon: IconName; label: string; sub?: string; onPress: () => void; accent: string; last?: boolean }) {
  return (
    <Tap onPress={onPress} scale={0.985} style={[ms.item, !last && ms.line]}>
      <Icon name={icon} size={22} color={accent} style={{ width: 34 }} />
      <View style={{ flex: 1 }}>
        <Text style={[F.body, { color: C.text, fontWeight: "600" }]}>{label}</Text>
        {sub ? <Text style={[F.small, { color: C.sub, marginTop: 2, lineHeight: 17 }]}>{sub}</Text> : null}
      </View>
      <Icon name="chevron-forward" size={17} color={C.faint} />
    </Tap>
  );
}

function Toggle({ icon, label, value, onChange, accent }: { icon: IconName; label: string; value: boolean; onChange: (v: boolean) => void; accent: string }) {
  return (
    <View style={[ms.item, ms.line]}>
      <Icon name={icon} size={22} color={accent} style={{ width: 34 }} />
      <Text style={[F.body, { color: C.text, fontWeight: "600", flex: 1 }]}>{label}</Text>
      <Switch value={value} onValueChange={onChange} trackColor={{ true: accent, false: C.surface2 }} />
    </View>
  );
}

const ms = StyleSheet.create({
  stats: { flexDirection: "row", gap: 10, paddingHorizontal: 18, marginTop: 18 },
  stat: { flex: 1, padding: 14, borderRadius: R.lg, backgroundColor: C.surface, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  group: { marginHorizontal: 18, borderRadius: R.lg, backgroundColor: C.surface, overflow: "hidden", borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  item: { flexDirection: "row", alignItems: "center", paddingHorizontal: 14, paddingVertical: 14 },
  line: { borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: C.hair },
  nameInput: { flex: 1, textAlign: "right", color: C.text, fontSize: 16, marginLeft: 12 },
});

