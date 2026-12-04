// The building blocks every screen uses, in AURA's look.
import { Ionicons } from "@expo/vector-icons";
import * as Haptics from "expo-haptics";
import { Image } from "expo-image";
import { LinearGradient } from "expo-linear-gradient";
import { router } from "expo-router";
import React, { ReactNode, useState } from "react";
import { Animated, Platform, Pressable, StyleProp, StyleSheet, Text, TextStyle, View, ViewStyle } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { usePlayer } from "@/lib/player";
import { useSettings } from "@/lib/store";
import { C, F, R, alpha, mix, onColor } from "./theme";

export type IconName = React.ComponentProps<typeof Ionicons>["name"];

export function Icon({ name, size = 22, color = C.text, style }: { name: IconName; size?: number; color?: string; style?: StyleProp<TextStyle> }) {
  return <Ionicons name={name} size={size} color={color} style={style} />;
}

// the color of the playing song's cover (or AURA blue)
export function useAccent(): string {
  const a = usePlayer((p) => p.now?.accent);
  const on = useSettings().coverColors;
  return on && a ? a : C.accent;
}

export function tapFeel() {
  if (Platform.OS === "ios") void Haptics.selectionAsync().catch(() => {});
}

// something you can press: shrinks a little while held
const APress = Animated.createAnimatedComponent(Pressable);
export function Tap({ onPress, onLongPress, children, style, disabled, feel = true, hitSlop, scale = 0.96 }: {
  onPress?: () => void; onLongPress?: () => void; children: ReactNode; style?: StyleProp<ViewStyle>; disabled?: boolean; feel?: boolean; hitSlop?: number; scale?: number;
}) {
  const [v] = useState(() => new Animated.Value(1));
  const to = (n: number) => Animated.spring(v, { toValue: n, useNativeDriver: Platform.OS !== "web", speed: 40, bounciness: 6 }).start();
  return (
    <APress
      disabled={disabled}
      hitSlop={hitSlop}
      onPressIn={() => to(scale)}
      onPressOut={() => to(1)}
      onPress={onPress ? () => { if (feel) tapFeel(); onPress(); } : undefined}
      onLongPress={onLongPress ? () => { if (Platform.OS === "ios") void Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium).catch(() => {}); onLongPress(); } : undefined}
      delayLongPress={350}
      style={[style, { transform: [{ scale: v }], opacity: disabled ? 0.45 : 1 }]}
    >
      {children}
    </APress>
  );
}

// a cover, or a soft placeholder with a note when there isn't one
export function Cover({ uri, size, radius = R.md, style, accent, round }: { uri?: string; size: number; radius?: number; style?: StyleProp<ViewStyle>; accent?: string; round?: boolean }) {
  const r = round ? size / 2 : radius;
  if (uri) {
    return <Image source={{ uri }} style={[{ width: size, height: size, borderRadius: r, backgroundColor: C.surface2 }, style as any]} contentFit="cover" transition={160} recyclingKey={uri} />;
  }
  const a = accent || C.accent;
  return (
    <LinearGradient colors={[mix(a, C.surface2, 0.55), mix(a, C.bg, 0.8)]} start={{ x: 0, y: 0 }} end={{ x: 1, y: 1 }} style={[{ width: size, height: size, borderRadius: r, alignItems: "center", justifyContent: "center" }, style]}>
      <Icon name="musical-notes" size={size * 0.38} color={alpha("#FFFFFF", 0.55)} />
    </LinearGradient>
  );
}

export function Btn({ label, icon, onPress, kind = "main", style, small, disabled, accent }: {
  label: string; icon?: IconName; onPress: () => void; kind?: "main" | "soft" | "ghost" | "danger"; style?: StyleProp<ViewStyle>; small?: boolean; disabled?: boolean; accent?: string;
}) {
  const a = accent ?? C.accent;
  const bg = kind === "main" ? a : kind === "soft" ? alpha("#FFFFFF", 0.08) : kind === "danger" ? alpha(C.danger, 0.16) : "transparent";
  const fg = kind === "main" ? onColor(a) : kind === "danger" ? C.danger : C.text;
  return (
    <Tap onPress={onPress} disabled={disabled} style={[st.btn, { backgroundColor: bg, height: small ? 36 : 48, paddingHorizontal: small ? 14 : 20 }, kind === "ghost" && { borderWidth: 1, borderColor: C.hair }, style]}>
      {icon ? <Icon name={icon} size={small ? 16 : 19} color={fg} style={{ marginRight: 7 }} /> : null}
      <Text style={[small ? F.small : F.body, { color: fg, fontWeight: "700" }]} numberOfLines={1}>{label}</Text>
    </Tap>
  );
}

export function IconBtn({ name, onPress, size = 22, color = C.text, bg, style, label }: { name: IconName; onPress: () => void; size?: number; color?: string; bg?: string; style?: StyleProp<ViewStyle>; label?: string }) {
  return (
    <Tap onPress={onPress} hitSlop={8} style={[{ width: size + 18, height: size + 18, borderRadius: (size + 18) / 2, alignItems: "center", justifyContent: "center", backgroundColor: bg }, style]}>
      <Icon name={name} size={size} color={color} />
      {label ? <Text style={{ position: "absolute", bottom: -14, fontSize: 10, color: C.sub }}>{label}</Text> : null}
    </Tap>
  );
}

export function SectionTitle({ title, action, onAction }: { title: string; action?: string; onAction?: () => void }) {
  return (
    <View style={st.section}>
      <Text style={[F.h2, { color: C.text }]}>{title}</Text>
      {action ? (
        <Tap onPress={onAction!}><Text style={[F.small, { color: C.sub, fontWeight: "700" }]}>{action}</Text></Tap>
      ) : null}
    </View>
  );
}

// the page background: AURA's dark blue-black with a soft glow of the song's color at the top
export function Screen({ children, glow = true, style }: { children: ReactNode; glow?: boolean; style?: StyleProp<ViewStyle> }) {
  const a = useAccent();
  return (
    <View style={[{ flex: 1, backgroundColor: C.bg }, style]}>
      {glow ? <LinearGradient pointerEvents="none" colors={[alpha(a, 0.22), alpha(a, 0.06), "transparent"]} locations={[0, 0.45, 1]} style={st.glow} /> : null}
      {children}
    </View>
  );
}

// a page's top bar: back, a title that fades in, and a button on the right
export function TopBar({ title, right, onBack, solid }: { title?: string; right?: ReactNode; onBack?: () => void; solid?: boolean }) {
  const ins = useSafeAreaInsets();
  return (
    <View style={[st.topbar, { paddingTop: ins.top + 4, backgroundColor: solid ? alpha(C.bg, 0.92) : "transparent" }]}>
      <IconBtn name="chevron-back" onPress={onBack ?? (() => (router.canGoBack() ? router.back() : router.replace("/")))} bg={alpha("#000000", 0.35)} size={22} />
      <Text style={[F.h3, { color: C.text, flex: 1, textAlign: "center", marginHorizontal: 8 }]} numberOfLines={1}>{title ?? ""}</Text>
      <View style={{ minWidth: 40, alignItems: "flex-end" }}>{right}</View>
    </View>
  );
}

// little bars that bounce while a song plays
export function PlayingBars({ color, playing, size = 14 }: { color: string; playing: boolean; size?: number }) {
  const [bars] = useState(() => [new Animated.Value(0.4), new Animated.Value(0.8), new Animated.Value(0.55)]);
  React.useEffect(() => {
    if (!playing) { bars.forEach((b) => b.setValue(0.35)); return; }
    const loops = bars.map((b, i) => Animated.loop(Animated.sequence([
      Animated.timing(b, { toValue: 1, duration: 300 + i * 90, useNativeDriver: Platform.OS !== "web" }),
      Animated.timing(b, { toValue: 0.25, duration: 300 + i * 70, useNativeDriver: Platform.OS !== "web" }),
    ])));
    loops.forEach((l) => l.start());
    return () => loops.forEach((l) => l.stop());
  }, [playing, bars]);
  return (
    <View style={{ flexDirection: "row", alignItems: "flex-end", height: size, gap: 2 }}>
      {bars.map((b, i) => <Animated.View key={i} style={{ width: 3, height: size, borderRadius: 2, backgroundColor: color, transform: [{ scaleY: b }] }} />)}
    </View>
  );
}

export function Chip({ label, on, onPress, accent }: { label: string; on: boolean; onPress: () => void; accent?: string }) {
  const a = accent ?? C.accent;
  return (
    <Tap onPress={onPress} style={[st.chip, on ? { backgroundColor: a, borderColor: a } : null]}>
      <Text style={[F.small, { color: on ? onColor(a) : C.text, fontWeight: "700" }]}>{label}</Text>
    </Tap>
  );
}

export function Empty({ icon, title, sub, children }: { icon: IconName; title: string; sub?: string; children?: ReactNode }) {
  return (
    <View style={{ alignItems: "center", paddingVertical: 60, paddingHorizontal: 30 }}>
      <View style={{ width: 84, height: 84, borderRadius: 42, backgroundColor: C.surface, alignItems: "center", justifyContent: "center", marginBottom: 18 }}>
        <Icon name={icon} size={36} color={C.sub} />
      </View>
      <Text style={[F.h2, { color: C.text, textAlign: "center" }]}>{title}</Text>
      {sub ? <Text style={[F.body, { color: C.sub, textAlign: "center", marginTop: 8, lineHeight: 21 }]}>{sub}</Text> : null}
      {children ? <View style={{ marginTop: 22 }}>{children}</View> : null}
    </View>
  );
}

export const st = StyleSheet.create({
  btn: { flexDirection: "row", alignItems: "center", justifyContent: "center", borderRadius: R.pill },
  section: { flexDirection: "row", alignItems: "flex-end", justifyContent: "space-between", paddingHorizontal: 20, marginTop: 28, marginBottom: 12 },
  glow: { position: "absolute", left: 0, right: 0, top: 0, height: 420 },
  topbar: { position: "absolute", top: 0, left: 0, right: 0, zIndex: 10, flexDirection: "row", alignItems: "center", paddingHorizontal: 12, paddingBottom: 8 },
  chip: { height: 34, paddingHorizontal: 14, borderRadius: R.pill, borderWidth: 1, borderColor: C.hair, backgroundColor: C.surface, alignItems: "center", justifyContent: "center", marginRight: 8 },
});
