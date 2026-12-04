import { LinearGradient } from "expo-linear-gradient";
import { router } from "expo-router";
import React, { useState } from "react";
import { ActivityIndicator, ScrollView, StyleSheet, Switch, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { toggle, usePlayer } from "@/lib/player";
import { itemOf, join, leave, roomFavorite, roomMine, useRoom } from "@/lib/room";
import { RoomSong, showCode } from "@/lib/roomCore";
import { setSettings, useSettings, useSongs } from "@/lib/store";
import { BAR_SPACE } from "@/ui/bar";
import { Btn, Cover, Icon, IconBtn, Screen, SectionTitle, Tap, useAccent } from "@/ui/kit";
import { C, F, R, alpha, mix, onColor } from "@/ui/theme";

export default function Together() {
  const room = useRoom();
  return room.client ? <InRoom /> : <Lobby />;
}

function Lobby() {
  const ins = useSafeAreaInsets();
  const settings = useSettings();
  const accent = useAccent();
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState("");
  const [opened] = useState(Date.now);
  const recent = settings.lastRoomCode && opened - settings.lastRoomAt < 12 * 3600000 ? settings.lastRoomCode : "";

  const go = async (text: string) => {
    setBusy(true); setErr("");
    const e = await join(text);
    setBusy(false);
    if (e) setErr(e);
  };
  // "k7qm2x" shows as "K7Q M2X" while you type
  const typed = (t: string) => {
    if (/https?:/i.test(t)) { setCode(t); return; }
    const c = t.toUpperCase().replace(/[^A-Z0-9]/g, "").slice(0, 6);
    setCode(c.length > 3 ? c.slice(0, 3) + " " + c.slice(3) : c);
  };

  return (
    <Screen>
      <ScrollView contentContainerStyle={{ paddingTop: ins.top + 10, paddingBottom: BAR_SPACE }} keyboardShouldPersistTaps="handled">
        <Text style={[F.hero, { color: C.text, paddingHorizontal: 20 }]}>Listen together</Text>
        <Text style={[F.body, { color: C.sub, paddingHorizontal: 20, marginTop: 8, lineHeight: 21 }]}>
          Join a friend’s room and hear the same song at the same second, wherever you both are. Add songs to the room, from their library or yours.
        </Text>

        <LinearGradient colors={[mix(accent, C.surface, 0.55), C.surface]} start={{ x: 0, y: 0 }} end={{ x: 1, y: 1 }} style={ts.card}>
          <Text style={[F.tiny, { color: alpha("#FFFFFF", 0.7) }]}>ROOM CODE</Text>
          <TextInput
            value={code} onChangeText={typed} placeholder="K7Q M2X" placeholderTextColor={alpha("#FFFFFF", 0.25)} autoCapitalize="characters" autoCorrect={false}
            style={ts.code} keyboardAppearance="dark" selectionColor={accent} returnKeyType="go" onSubmitEditing={() => void go(code)}
          />
          {err ? <Text style={[F.small, { color: "#FFB4B4", marginBottom: 10 }]}>{err}</Text> : null}
          <Btn label={busy ? "Joining…" : "Join the room"} icon="enter-outline" accent={accent} disabled={busy || code.replace(/\s/g, "").length < 6} onPress={() => void go(code)} />
          {recent ? (
            <Tap onPress={() => void go(recent)} style={{ marginTop: 14, alignSelf: "center" }}>
              <Text style={[F.small, { color: C.text, fontWeight: "700" }]}>Go back to the last room{recent.length === 6 ? ` (${showCode(recent)})` : ""}</Text>
            </Tap>
          ) : null}
        </LinearGradient>

        <View style={ts.nameBox}>
          <Text style={[F.tiny, { color: C.faint }]}>YOUR NAME IN ROOMS</Text>
          <TextInput value={settings.name} onChangeText={(name) => setSettings({ name })} placeholder="Like: Evan" placeholderTextColor={C.faint} style={ts.name} keyboardAppearance="dark" selectionColor={accent} />
        </View>

        <SectionTitle title="How it works" />
        {[
          ["desktop-outline", "Rooms start on AURA on a PC", "On the PC: Listen together → Start a room. It shows a 6-letter code."],
          ["keypad-outline", "Type the code here", "Your phone finds the room and starts playing what everyone hears."],
          ["add-circle-outline", "Add songs", "Search the host's songs, or send one from your phone (a song's menu → Send to the room)."],
        ].map(([icon, title, sub]) => (
          <View key={title} style={ts.how}>
            <View style={[ts.howIcon, { backgroundColor: alpha(accent, 0.16) }]}><Icon name={icon as any} size={20} color={accent} /></View>
            <View style={{ flex: 1, marginLeft: 14 }}>
              <Text style={[F.body, { color: C.text, fontWeight: "700" }]}>{title}</Text>
              <Text style={[F.small, { color: C.sub, marginTop: 2, lineHeight: 18 }]}>{sub}</Text>
            </View>
          </View>
        ))}
      </ScrollView>
    </Screen>
  );
}

function InRoom() {
  const ins = useSafeAreaInsets();
  const room = useRoom();
  const accent = useAccent();
  const playing = usePlayer((p) => p.playing);
  useSongs();      // the heart follows your library
  const c = room.client!;
  const st = c.state;
  const now = st?.Now ?? null;
  const item = now ? itemOf(now) : null;

  return (
    <Screen>
      <ScrollView contentContainerStyle={{ paddingTop: ins.top + 10, paddingBottom: BAR_SPACE }}>
        <View style={{ flexDirection: "row", alignItems: "center", paddingHorizontal: 20 }}>
          <View style={{ flex: 1 }}>
            <Text style={[F.tiny, { color: accent }]}>LISTENING TOGETHER</Text>
            <Text style={[F.h1, { color: C.text, marginTop: 4 }]} numberOfLines={1}>{st?.Host ? `${st.Host}'s room` : "The room"}</Text>
          </View>
          <Btn small kind="danger" label="Leave" icon="exit-outline" onPress={() => leave()} />
        </View>

        {c.status ? (
          <View style={ts.status}>
            {!c.joined ? <ActivityIndicator color={C.sub} style={{ marginRight: 10 }} /> : <Icon name="warning-outline" size={18} color={C.gold} style={{ marginRight: 10 }} />}
            <Text style={[F.small, { color: C.text, flex: 1 }]}>{c.status}</Text>
          </View>
        ) : null}

        <View style={ts.people}>
          {room.code ? <View style={[ts.codePill, { borderColor: alpha(accent, 0.5) }]}><Text style={[F.small, { color: C.text, fontWeight: "800", letterSpacing: 1.5 }]}>{showCode(room.code)}</Text></View> : null}
          {(st?.People ?? []).map((p) => (
            <View key={p} style={ts.person}>
              <View style={[ts.avatar, { backgroundColor: mix(accent, C.surface2, 0.5) }]}><Text style={{ color: "#fff", fontWeight: "800", fontSize: 12 }}>{p.slice(0, 1).toUpperCase()}</Text></View>
              <Text style={[F.small, { color: C.text, fontWeight: "600" }]}>{p}</Text>
            </View>
          ))}
        </View>

        {/* what's playing for everyone */}
        <Tap onPress={() => item && router.push("/now-playing")} scale={0.985} style={ts.nowCard}>
          <Cover uri={item?.coverUri} size={76} radius={12} accent={item?.accent} />
          <View style={{ flex: 1, marginLeft: 14 }}>
            <Text style={[F.tiny, { color: C.faint }]}>{now ? (room.waiting ? "ON ITS WAY TO YOUR PHONE…" : st?.Playing ? "PLAYING" : "PAUSED") : "NOTHING PLAYING"}</Text>
            <Text style={[F.h3, { color: C.text, marginTop: 3 }]} numberOfLines={1}>{now?.Title || "Add a song to start"}</Text>
            {now ? <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{now.Artist}{now.By ? ` · added by ${now.By}` : ""}{now.Radio ? " · radio" : ""}</Text> : null}
          </View>
          {now ? <IconBtn name={roomMine(now.Qid)?.favorite ? "heart" : "heart-outline"} size={22} color={roomMine(now.Qid)?.favorite ? accent : C.text} onPress={() => roomFavorite(now.Qid)} style={{ marginRight: 4 }} /> : null}
          <IconBtn name={st?.Playing && playing ? "pause" : "play"} size={24} bg={accent} color={onColor(accent)} onPress={toggle} />
          <IconBtn name="play-forward" size={22} onPress={() => void c.skip()} style={{ marginLeft: 4 }} />
        </Tap>

        <View style={{ flexDirection: "row", gap: 10, paddingHorizontal: 18, marginTop: 14 }}>
          <Btn label="Add songs" icon="add" accent={accent} onPress={() => router.push("/room-add")} style={{ flex: 1 }} />
        </View>

        <View style={ts.radio}>
          <Icon name="radio-outline" size={22} color={st?.RadioOn ? accent : C.sub} />
          <View style={{ flex: 1, marginLeft: 12 }}>
            <Text style={[F.body, { color: C.text, fontWeight: "700" }]}>Room radio</Text>
            <Text style={[F.small, { color: C.sub, marginTop: 1 }]}>When the queue runs out, keep going with songs like the last ones</Text>
          </View>
          <Switch value={!!st?.RadioOn} onValueChange={(on) => void c.setRadio(on)} trackColor={{ true: accent, false: C.surface2 }} />
        </View>

        <SectionTitle title="Up next" />
        {st?.Queue.length ? st.Queue.map((s, i) => <RoomRow key={s.Qid} s={s} onRemove={() => void c.remove(s.Qid)} onUp={i > 0 ? () => void c.move(s.Qid, i - 1) : undefined} />)
          : <Text style={[F.small, { color: C.sub, paddingHorizontal: 20 }]}>{st?.RadioOn ? "The room radio picks the next songs." : "Nothing yet. Add songs!"}</Text>}

        {st?.Played.length ? (
          <>
            <SectionTitle title="Played in this room" />
            {st.Played.slice(0, 30).map((s) => <RoomRow key={"p" + s.Qid} s={s} faded />)}
          </>
        ) : null}
      </ScrollView>
    </Screen>
  );
}

function RoomRow({ s, onRemove, onUp, faded }: { s: RoomSong; onRemove?: () => void; onUp?: () => void; faded?: boolean }) {
  const it = itemOf(s);
  return (
    <View style={[ts.row, faded && { opacity: 0.6 }]}>
      <Cover uri={it.coverUri} size={44} radius={8} accent={it.accent} />
      <View style={{ flex: 1, marginLeft: 12 }}>
        <Text style={[F.body, { color: C.text, fontWeight: "600" }]} numberOfLines={1}>{s.Title}</Text>
        <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{s.Artist}{s.By ? ` · ${s.By}` : ""}{s.Radio ? " · radio" : ""}</Text>
      </View>
      {onUp ? <IconBtn name="chevron-up" size={18} color={C.sub} onPress={onUp} /> : null}
      {onRemove ? <IconBtn name="close" size={18} color={C.sub} onPress={onRemove} /> : null}
    </View>
  );
}

const ts = StyleSheet.create({
  card: { margin: 18, marginTop: 22, padding: 20, borderRadius: R.xl, borderWidth: StyleSheet.hairlineWidth, borderColor: alpha("#FFFFFF", 0.1) },
  code: { color: C.text, fontSize: 40, fontWeight: "800", letterSpacing: 6, marginVertical: 12, paddingVertical: 4 },
  nameBox: { marginHorizontal: 18, padding: 16, borderRadius: R.lg, backgroundColor: C.surface, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  name: { color: C.text, fontSize: 18, fontWeight: "700", marginTop: 6, height: 34 },
  how: { flexDirection: "row", alignItems: "center", paddingHorizontal: 20, paddingVertical: 9 },
  howIcon: { width: 42, height: 42, borderRadius: 12, alignItems: "center", justifyContent: "center" },
  status: { flexDirection: "row", alignItems: "center", marginHorizontal: 18, marginTop: 14, padding: 12, borderRadius: R.md, backgroundColor: C.surface },
  people: { flexDirection: "row", flexWrap: "wrap", gap: 8, paddingHorizontal: 18, marginTop: 16 },
  codePill: { height: 32, paddingHorizontal: 12, borderRadius: 16, borderWidth: 1, alignItems: "center", justifyContent: "center" },
  person: { flexDirection: "row", alignItems: "center", height: 32, paddingRight: 12, paddingLeft: 4, borderRadius: 16, backgroundColor: C.surface, gap: 7 },
  avatar: { width: 24, height: 24, borderRadius: 12, alignItems: "center", justifyContent: "center" },
  nowCard: { flexDirection: "row", alignItems: "center", marginHorizontal: 18, marginTop: 16, padding: 12, borderRadius: R.lg, backgroundColor: C.surface, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  radio: { flexDirection: "row", alignItems: "center", marginHorizontal: 18, marginTop: 14, padding: 14, borderRadius: R.lg, backgroundColor: C.surface },
  row: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingVertical: 6 },
});
