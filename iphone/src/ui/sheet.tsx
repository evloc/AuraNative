// Menus that slide up from the bottom (a song's options, picking a playlist) and a box for
// typing a name. One of each lives at the top of the app; any screen can open them.
import { BlurView } from "expo-blur";
import React, { useEffect, useRef, useState, useSyncExternalStore } from "react";
import { Animated, KeyboardAvoidingView, Modal, Platform, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { Cover, Icon, IconName, Tap } from "./kit";
import { C, F, R, alpha } from "./theme";

export type SheetItem = { label: string; icon: IconName; onPress: () => void; danger?: boolean; on?: boolean; sub?: string };
export type SheetSpec = { title?: string; sub?: string; cover?: string; accent?: string; round?: boolean; items: SheetItem[] };
type AskSpec = { title: string; sub?: string; placeholder?: string; initial?: string; ok?: string; multiline?: boolean; onDone: (text: string) => void };

let sheet: SheetSpec | null = null;
let ask: AskSpec | null = null;
const ls = new Set<() => void>();
const emit = () => ls.forEach((l) => l());
const sub = (l: () => void) => { ls.add(l); return () => { ls.delete(l); }; };

export function showSheet(s: SheetSpec) { sheet = s; emit(); }
export function closeSheet() { sheet = null; emit(); }
export function askText(a: AskSpec) { sheet = null; ask = a; emit(); }

// Menus are drawn by a host. iOS can't show one on top of a screen that slides up over the app
// (Now Playing, Up next) from the app underneath, so those screens have a host of their own; only
// the newest host that's still open draws the menu.
let hosts: number[] = [];
let nextHost = 0;
const getHosts = () => hosts;

export function SheetHost() {
  const [me] = useState(() => ++nextHost);
  useEffect(() => {
    hosts = [...hosts, me]; emit();
    return () => { hosts = hosts.filter((h) => h !== me); emit(); };
  }, [me]);
  const top = useSyncExternalStore(sub, getHosts, getHosts);
  const s = useSyncExternalStore(sub, () => sheet, () => sheet);
  const a = useSyncExternalStore(sub, () => ask, () => ask);
  if (top[top.length - 1] !== me) return null;
  return (
    <>
      <MenuSheet spec={s} />
      <AskBox spec={a} />
    </>
  );
}

function MenuSheet({ spec }: { spec: SheetSpec | null }) {
  const ins = useSafeAreaInsets();
  const [y] = useState(() => new Animated.Value(400));
  const [shown, setShown] = useState<SheetSpec | null>(null);
  const pending = useRef<(() => void) | null>(null);
  const finish = () => {
    const action = pending.current;
    pending.current = null;
    if (!sheet) action?.();
  };
  useEffect(() => {
    // kept on screen until the slide-down finishes
    // eslint-disable-next-line react-hooks/set-state-in-effect
    if (spec) { pending.current = null; setShown(spec); y.setValue(400); Animated.spring(y, { toValue: 0, useNativeDriver: Platform.OS !== "web", bounciness: 4, speed: 18 }).start(); }
    else if (shown) Animated.timing(y, { toValue: 600, duration: 180, useNativeDriver: Platform.OS !== "web" }).start(({ finished }) => {
      if (!finished || sheet) return;
      setShown(null);
      if (Platform.OS !== "ios") finish();
    });
  }, [spec]); // eslint-disable-line react-hooks/exhaustive-deps
  // On iOS wait for the native sheet to dismiss before opening an alert or route.
  // Keep Modal mounted while visible changes to false so onDismiss can fire.
  const pick = (it: SheetItem) => {
    if (pending.current || !sheet || sheet !== shown) return;
    pending.current = it.onPress;
    closeSheet();
  };
  return (
    <Modal transparent visible={!!shown} animationType="fade" onRequestClose={closeSheet} onDismiss={finish} statusBarTranslucent>
      {shown && <>
        <Pressable style={StyleSheet.absoluteFill} onPress={closeSheet}>
          <View style={[StyleSheet.absoluteFill, { backgroundColor: "rgba(0,0,0,0.55)" }]} />
        </Pressable>
        <Animated.View style={[ss.sheet, { paddingBottom: ins.bottom + 10, transform: [{ translateY: y }] }]}>
          <BlurView intensity={40} tint="dark" style={StyleSheet.absoluteFill} />
          <View style={ss.handle} />
          {shown.title ? (
            <View style={ss.head}>
              {shown.cover !== undefined ? <Cover uri={shown.cover || undefined} size={52} radius={10} accent={shown.accent} round={shown.round} style={{ marginRight: 14 }} /> : null}
              <View style={{ flex: 1 }}>
                <Text style={[F.h3, { color: C.text }]} numberOfLines={1}>{shown.title}</Text>
                {shown.sub ? <Text style={[F.small, { color: C.sub, marginTop: 2 }]} numberOfLines={1}>{shown.sub}</Text> : null}
              </View>
            </View>
          ) : null}
          <ScrollView style={{ maxHeight: 460 }} bounces={false}>
            {shown.items.map((it, i) => (
              <Tap key={i} onPress={() => pick(it)} scale={0.98} style={ss.item}>
                <Icon name={it.icon} size={21} color={it.danger ? C.danger : it.on ? (shown.accent || C.accent) : C.text} style={{ width: 30 }} />
                <View style={{ flex: 1 }}>
                  <Text style={[F.body, { color: it.danger ? C.danger : C.text, fontSize: 16 }]}>{it.label}</Text>
                  {it.sub ? <Text style={[F.small, { color: C.faint, marginTop: 1 }]}>{it.sub}</Text> : null}
                </View>
                {it.on ? <Icon name="checkmark" size={20} color={shown.accent || C.accent} /> : null}
              </Tap>
            ))}
          </ScrollView>
        </Animated.View>
      </>}
    </Modal>
  );
}

function AskBox({ spec }: { spec: AskSpec | null }) {
  const [text, setText] = useState("");
  // eslint-disable-next-line react-hooks/set-state-in-effect
  useEffect(() => { if (spec) setText(spec.initial ?? ""); }, [spec]);
  if (!spec) return null;
  const close = () => { ask = null; emit(); };
  const done = () => { const t = text; close(); spec.onDone(t); };
  return (
    <Modal transparent visible animationType="fade" onRequestClose={close}>
      <KeyboardAvoidingView behavior={Platform.OS === "ios" ? "padding" : undefined} style={{ flex: 1, backgroundColor: "rgba(0,0,0,0.6)", justifyContent: "center", padding: 24 }}>
        <View style={ss.ask}>
          <Text style={[F.h2, { color: C.text }]}>{spec.title}</Text>
          {spec.sub ? <Text style={[F.small, { color: C.sub, marginTop: 6, lineHeight: 18 }]}>{spec.sub}</Text> : null}
          <TextInput
            value={text} onChangeText={setText} autoFocus placeholder={spec.placeholder} placeholderTextColor={C.faint}
            style={[ss.input, spec.multiline && { height: 220, textAlignVertical: "top", paddingTop: 12 }]} selectionColor={C.accent}
            multiline={spec.multiline} returnKeyType={spec.multiline ? "default" : "done"} onSubmitEditing={spec.multiline ? undefined : done} keyboardAppearance="dark"
          />
          <View style={{ flexDirection: "row", justifyContent: "flex-end", marginTop: 18, gap: 10 }}>
            <Tap onPress={close} style={[ss.askBtn, { backgroundColor: alpha("#FFFFFF", 0.08) }]}><Text style={[F.body, { color: C.text, fontWeight: "700" }]}>Cancel</Text></Tap>
            <Tap onPress={done} style={[ss.askBtn, { backgroundColor: C.accent }]}><Text style={[F.body, { color: "#fff", fontWeight: "700" }]}>{spec.ok ?? "Done"}</Text></Tap>
          </View>
        </View>
      </KeyboardAvoidingView>
    </Modal>
  );
}

const ss = StyleSheet.create({
  sheet: { position: "absolute", left: 8, right: 8, bottom: 8, borderRadius: R.xl, overflow: "hidden", backgroundColor: alpha(C.surface, 0.94), borderWidth: StyleSheet.hairlineWidth, borderColor: alpha("#FFFFFF", 0.1) },
  handle: { alignSelf: "center", width: 38, height: 5, borderRadius: 3, backgroundColor: alpha("#FFFFFF", 0.22), marginTop: 8, marginBottom: 4 },
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingVertical: 12, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: C.hair },
  item: { flexDirection: "row", alignItems: "center", paddingHorizontal: 20, paddingVertical: 14 },
  ask: { backgroundColor: C.surface, borderRadius: R.xl, padding: 22, borderWidth: StyleSheet.hairlineWidth, borderColor: alpha("#FFFFFF", 0.1) },
  input: { marginTop: 16, height: 48, borderRadius: R.md, backgroundColor: C.surface2, color: C.text, paddingHorizontal: 14, fontSize: 16, borderWidth: 1, borderColor: C.hair },
  askBtn: { height: 42, paddingHorizontal: 20, borderRadius: R.pill, alignItems: "center", justifyContent: "center" },
});
