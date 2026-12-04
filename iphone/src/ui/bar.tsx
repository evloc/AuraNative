// The bottom of the app: the song that's playing (tap it for Now Playing) above the tabs.
import { BottomTabBarProps } from "expo-router/tabs";
import { BlurView } from "expo-blur";
import { router } from "expo-router";
import React from "react";
import { StyleSheet, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { useJob, useToast } from "@/lib/jobs";
import { next, toggle, usePlayer } from "@/lib/player";
import { useRoom } from "@/lib/room";
import { Cover, Icon, IconName, Tap, useAccent } from "./kit";
import { C, F, R, alpha, mix } from "./theme";

const TABS: Record<string, { label: string; icon: IconName; on: IconName }> = {
  index: { label: "Home", icon: "home-outline", on: "home" },
  library: { label: "Library", icon: "albums-outline", on: "albums" },
  together: { label: "Together", icon: "people-outline", on: "people" },
  more: { label: "More", icon: "ellipsis-horizontal-circle-outline", on: "ellipsis-horizontal-circle" },
};

export const BAR_SPACE = 150;     // room to leave at the bottom of a list, under the player and tabs

export function TabBar({ state, navigateToTab }: BottomTabBarProps) {
  const ins = useSafeAreaInsets();
  const accent = useAccent();
  const room = useRoom();
  return (
    <View style={[bs.wrap, { paddingBottom: Math.max(ins.bottom, 10) }]} pointerEvents="box-none">
      <Banner />
      <Mini />
      <View style={bs.tabs}>
        <BlurView intensity={50} tint="dark" style={StyleSheet.absoluteFill} />
        <View style={[StyleSheet.absoluteFill, { backgroundColor: alpha(C.bar, 0.72) }]} />
        {state.routes.map((r, i) => {
          const t = TABS[r.name];
          if (!t) return null;
          const on = state.index === i;
          return (
            <Tap key={r.key} style={bs.tab} onPress={() => { if (!on) navigateToTab(r.key); }}>
              <View>
                <Icon name={on ? t.on : t.icon} size={23} color={on ? accent : C.faint} />
                {r.name === "together" && room.client ? <View style={[bs.dot, { backgroundColor: accent }]} /> : null}
              </View>
              <Text style={[bs.tabLabel, { color: on ? C.text : C.faint }]}>{t.label}</Text>
            </Tap>
          );
        })}
      </View>
    </View>
  );
}

function Mini() {
  const now = usePlayer((p) => p.now);
  const playing = usePlayer((p) => p.playing);
  const room = usePlayer((p) => p.room);
  const frac = usePlayer((p) => (p.duration > 0 ? Math.min(1, p.time / p.duration) : 0));
  const waiting = useRoom().waiting;
  const accent = useAccent();
  if (!now) return null;
  return (
    <Tap onPress={() => router.push("/now-playing")} scale={0.98} feel={false} style={bs.mini}>
      <BlurView intensity={55} tint="dark" style={StyleSheet.absoluteFill} />
      <View style={[StyleSheet.absoluteFill, { backgroundColor: alpha(mix(accent, C.surface, 0.72), 0.82) }]} />
      <Cover uri={now.coverUri} size={44} radius={9} accent={now.accent} />
      <View style={{ flex: 1, marginLeft: 12 }}>
        <Text style={[F.body, { color: C.text, fontWeight: "700" }]} numberOfLines={1}>{now.title}</Text>
        <Text style={[F.small, { color: alpha(C.text, 0.7), marginTop: 1 }]} numberOfLines={1}>
          {room ? (waiting ? "On its way from the room…" : "In the room · " + now.artist) : now.artist}
        </Text>
      </View>
      <Tap onPress={toggle} hitSlop={10} style={bs.miniBtn}><Icon name={playing ? "pause" : "play"} size={26} /></Tap>
      <Tap onPress={next} hitSlop={10} style={bs.miniBtn}><Icon name="play-forward" size={22} /></Tap>
      <View style={bs.track}><View style={[bs.fill, { width: `${frac * 100}%`, backgroundColor: accent }]} /></View>
    </Tap>
  );
}

// "Adding songs 12 of 40" and short messages ("Added to the queue")
function Banner() {
  const job = useJob();
  const toast = useToast();
  if (!job && !toast) return null;
  return (
    <View style={bs.banner} pointerEvents="none">
      <BlurView intensity={40} tint="dark" style={StyleSheet.absoluteFill} />
      <Text style={[F.small, { color: C.text, fontWeight: "700" }]} numberOfLines={2}>
        {toast ? toast.text : `${job!.label}… ${job!.done} of ${job!.total}`}
      </Text>
    </View>
  );
}

const bs = StyleSheet.create({
  wrap: { position: "absolute", left: 0, right: 0, bottom: 0, paddingHorizontal: 10 },
  tabs: { flexDirection: "row", height: 62, borderRadius: R.xl, overflow: "hidden", borderWidth: StyleSheet.hairlineWidth, borderColor: alpha("#FFFFFF", 0.1) },
  tab: { flex: 1, alignItems: "center", justifyContent: "center", height: 62 },
  tabLabel: { fontSize: 10.5, fontWeight: "700", marginTop: 3 },
  dot: { position: "absolute", right: -4, top: -2, width: 8, height: 8, borderRadius: 4 },
  mini: { flexDirection: "row", alignItems: "center", height: 62, borderRadius: R.lg, overflow: "hidden", paddingHorizontal: 9, marginBottom: 8, borderWidth: StyleSheet.hairlineWidth, borderColor: alpha("#FFFFFF", 0.12) },
  miniBtn: { width: 40, height: 44, alignItems: "center", justifyContent: "center" },
  track: { position: "absolute", left: 14, right: 14, bottom: 4, height: 2.5, borderRadius: 2, backgroundColor: alpha("#FFFFFF", 0.14), overflow: "hidden" },
  fill: { height: 2.5, borderRadius: 2 },
  banner: { alignSelf: "center", marginBottom: 8, paddingHorizontal: 16, paddingVertical: 9, borderRadius: R.pill, overflow: "hidden", backgroundColor: alpha(C.surface2, 0.9), maxWidth: "92%" },
});
