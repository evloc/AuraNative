import { DarkTheme, Stack, ThemeProvider } from "expo-router";
import * as SplashScreen from "expo-splash-screen";
import { StatusBar } from "expo-status-bar";
import { useEffect } from "react";
import { Alert, AppState, Platform } from "react-native";
import { GestureHandlerRootView } from "react-native-gesture-handler";

import { fillAccents, findLostFiles } from "@/lib/importer";
import { autoFind } from "@/lib/lyrics";
import { flushPlayback, getPlayer, restore, songsChanged } from "@/lib/player";
import { flushSaves, getState, load, subscribe, useReady } from "@/lib/store";
import { SheetHost } from "@/ui/sheet";
import { startSync } from "@/lib/favSync";
import { C } from "@/ui/theme";

SplashScreen.preventAutoHideAsync().catch(() => {});

const theme = { ...DarkTheme, colors: { ...DarkTheme.colors, background: C.bg, card: C.bg, primary: C.accent, text: C.text, border: C.hair } };

let started = false;
async function start() {
  if (started) return;
  started = true;
  if (Platform.OS === "web" && typeof location !== "undefined" && location.search.includes("demo")) {
    const { seedDemo } = await import("@/lib/demo");
    await seedDemo();
  } else {
    try { await load(); }
    catch (error) {
      console.warn("Library unavailable", error);
      started = false;
      await SplashScreen.hideAsync().catch(() => {});
      Alert.alert("Library unavailable", "AURA couldn't read your library or backup. No saved data has been replaced. Check storage and try again.",
        [{ text: "Retry", onPress: () => void start() }], { cancelable: false });
      return;
    }
    await restore();
  }
  subscribe(songsChanged);
  // songs whose file moved: found again if it's anywhere on the phone
  try { findLostFiles(); } catch {}
  // lyrics for each song as it plays (when that's turned on)
  let last = "";
  setInterval(() => {
    const id = getPlayer().now?.song?.id;
    if (id && id !== last) { last = id; if (getState().settings.autoLyrics) void autoFind(id); }
  }, 1500);
  setTimeout(() => void fillAccents(), 3000);
  // favorites sync with AURA on the PC (only once paired)
  void startSync();
  AppState.addEventListener("change", (s) => { if (s !== "active") { void flushSaves(); void flushPlayback(); } });
}

export default function Root() {
  const ready = useReady();
  useEffect(() => { void start(); }, []);
  useEffect(() => { if (ready) SplashScreen.hideAsync().catch(() => {}); }, [ready]);
  if (!ready) return null;
  return (
    <GestureHandlerRootView style={{ flex: 1, backgroundColor: C.bg }}>
      <ThemeProvider value={theme}>
        <StatusBar style="light" />
        <Stack screenOptions={{ headerShown: false, contentStyle: { backgroundColor: C.bg }, animation: "default" }}>
          <Stack.Screen name="(tabs)" />
          <Stack.Screen name="now-playing" options={{ presentation: "fullScreenModal", animation: "slide_from_bottom", gestureEnabled: true }} />
          {/* a plain sheet: the half-height kind came up blank over Now Playing */}
          <Stack.Screen name="queue" options={{ presentation: "modal", contentStyle: { backgroundColor: C.surface } }} />
          <Stack.Screen name="covers" options={{ presentation: "modal" }} />
          <Stack.Screen name="lyrics/[id]" options={{ presentation: "modal" }} />
          <Stack.Screen name="room-add" options={{ presentation: "modal" }} />
          <Stack.Screen name="account" options={{ presentation: "modal" }} />
          <Stack.Screen name="stats" />
          <Stack.Screen name="smart-library" />
          <Stack.Screen name="smart-edit" options={{ presentation: "modal" }} />
        </Stack>
        <SheetHost />
      </ThemeProvider>
    </GestureHandlerRootView>
  );
}
