import { router } from "expo-router";
import React, { useState } from "react";
import { ActivityIndicator, Alert, Platform, ScrollView, StyleSheet, Text, TextInput, View } from "react-native";

import { download, pair, signIn, syncNow, unpair, useSync } from "@/lib/favSync";
import { say } from "@/lib/jobs";
import { dismiss, useOffers } from "@/lib/receive";
import { Icon, IconBtn, Tap, useAccent } from "@/ui/kit";
import { SheetHost, askText } from "@/ui/sheet";
import { C, F, R, alpha, onColor } from "@/ui/theme";

// Your AURA account: sign in with a name and password (the same on every device) and your
// favorites, plays, playlists and smart playlists sync. Also songs your PC sent.
export default function Account() {
  const sync = useSync();
  const offers = useOffers().filter((o) => o.state !== "dismissed");
  const accent = useAccent();
  const [name, setName] = useState("");
  const [pw, setPw] = useState("");
  const [show, setShow] = useState(false);
  const [err, setErr] = useState<string | null>(null);

  const go = async () => {
    setErr(null);
    const e = await signIn(name, pw);
    if (e) setErr(e); else { setPw(""); say("Signed in — syncing now"); }
  };
  const signOut = () => {
    const doIt = () => { void unpair(); };
    if (Platform.OS === "web") doIt();
    else Alert.alert("Sign out?", "Syncing stops on this phone. Your songs, favorites and playlists stay here.", [{ text: "Cancel", style: "cancel" }, { text: "Sign out", style: "destructive", onPress: doIt }]);
  };

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <View style={as.head}>
        <Text style={[F.h2, { color: C.text, flex: 1 }]}>Your devices</Text>
        <IconBtn name="close" onPress={() => router.back()} bg={alpha("#FFFFFF", 0.08)} />
      </View>
      <ScrollView contentContainerStyle={{ paddingHorizontal: 18, paddingBottom: 60 }} keyboardShouldPersistTaps="handled">
        {offers.map((o) => (
          <View key={o.id} style={[as.card, { borderColor: alpha(accent, 0.5) }]}>
            <Text style={[F.body, { color: C.text, fontWeight: "700", fontSize: 16 }]}>{o.fromName} sent {o.songs.length === 1 ? `"${o.songs[0].title}"` : `${o.songs.length} songs`}</Text>
            <Text style={[F.small, { color: C.sub, marginTop: 4 }]} numberOfLines={3}>{o.songs.slice(0, 6).map((s) => s.title).join(" · ")}{o.songs.length > 6 ? ` · +${o.songs.length - 6} more` : ""}</Text>
            {o.error ? <Text style={[F.small, { color: C.danger, marginTop: 8 }]}>{o.error}</Text> : null}
            {o.state === "getting" ? (
              <View style={{ flexDirection: "row", alignItems: "center", marginTop: 12 }}>
                <ActivityIndicator color={accent} />
                <Text style={[F.small, { color: C.sub, marginLeft: 10 }]}>Getting {o.got + o.failed + 1 > o.songs.length ? o.songs.length : o.got + o.failed + 1} of {o.songs.length}{o.via ? (o.via === "wifi" ? " · over Wi-Fi" : " · over the internet") : ""}…</Text>
              </View>
            ) : o.state === "done" ? (
              <Text style={[F.small, { color: C.sub, marginTop: 10 }]}>Got {o.got} of {o.songs.length}{o.failed ? ` · ${o.failed} didn't come through` : ""}. They’re in your library.</Text>
            ) : (
              <View style={{ flexDirection: "row", marginTop: 12 }}>
                <Tap onPress={() => void download(o.id)} style={[as.btn, { backgroundColor: accent }]}><Text style={[F.body, { color: onColor(accent), fontWeight: "700" }]}>Download</Text></Tap>
                <Tap onPress={() => dismiss(o.id)} style={[as.btn, { backgroundColor: alpha("#FFFFFF", 0.08), marginLeft: 10 }]}><Text style={[F.body, { color: C.text, fontWeight: "600" }]}>Not now</Text></Tap>
              </View>
            )}
          </View>
        ))}

        {sync.paired ? (
          <>
            <View style={as.card}>
              <View style={{ flexDirection: "row", alignItems: "center" }}>
                <Icon name="checkmark-circle" size={22} color={accent} />
                <Text style={[F.body, { color: C.text, fontWeight: "700", fontSize: 16, marginLeft: 8, flex: 1 }]} numberOfLines={1}>
                  {sync.account ? `Signed in as ${sync.account}` : `Paired with ${sync.peer || "your PC"}`}
                </Text>
              </View>
              <Text style={[F.small, { color: C.sub, marginTop: 8 }]}>
                Favorites, plays, playlists and smart playlists sync with your other devices while AURA is open. {sync.busy ? "Syncing…" : sync.lastSync ? `Last synced ${ago(sync.lastSync)}.` : "Syncing soon…"}
              </Text>
              <Text style={[F.small, { color: C.sub, marginTop: 8 }]}>
                To share lyrics and timing, open a song’s menu and choose Send lyrics to devices. Review the change on your other device.
              </Text>
              {sync.error ? <Text style={[F.small, { color: C.danger, marginTop: 6 }]}>{sync.error}</Text> : null}
              {sync.peers.length ? (
                <View style={{ marginTop: 12 }}>
                  {sync.peers.map((p) => (
                    <View key={p} style={{ flexDirection: "row", alignItems: "center", paddingVertical: 5 }}>
                      <Icon name={/iphone|ipad|phone/i.test(p) ? "phone-portrait-outline" : "desktop-outline"} size={17} color={C.sub} />
                      <Text style={[F.body, { color: C.text, marginLeft: 10 }]}>{p}</Text>
                    </View>
                  ))}
                </View>
              ) : <Text style={[F.small, { color: C.faint, marginTop: 10 }]}>No other devices seen yet. Sign in with the same name and password on your PC.</Text>}
              <View style={{ flexDirection: "row", marginTop: 14 }}>
                <Tap onPress={syncNow} style={[as.btn, { backgroundColor: alpha("#FFFFFF", 0.08) }]}><Text style={[F.body, { color: C.text, fontWeight: "600" }]}>Sync now</Text></Tap>
                <Tap onPress={signOut} style={[as.btn, { backgroundColor: alpha("#FFFFFF", 0.08), marginLeft: 10 }]}><Text style={[F.body, { color: C.danger, fontWeight: "600" }]}>Sign out</Text></Tap>
              </View>
            </View>
            {!sync.account ? <Text style={[F.small, { color: C.faint, marginTop: 4 }]}>Paired with a code. To use an AURA name and password instead (for more devices), sign out and sign in.</Text> : null}
          </>
        ) : (
          <View style={as.card}>
            <Text style={[F.body, { color: C.text, fontWeight: "700", fontSize: 17 }]}>Sign in to sync</Text>
            <Text style={[F.small, { color: C.sub, marginTop: 6 }]}>
              Pick a name and a password, and use the same ones in AURA on your PC (Settings → Sync). There’s no account to make: signing in the first time makes it. Your favorites, plays, playlists and smart playlists then sync between every device signed in.
            </Text>
            <TextInput value={name} onChangeText={setName} placeholder="AURA name" placeholderTextColor={C.faint} autoCapitalize="none" autoCorrect={false} keyboardAppearance="dark" selectionColor={accent} style={[as.input, { marginTop: 14 }]} />
            <View>
              <TextInput value={pw} onChangeText={setPw} placeholder="Password (8 or more characters)" placeholderTextColor={C.faint} secureTextEntry={!show} autoCapitalize="none" autoCorrect={false} keyboardAppearance="dark" selectionColor={accent} style={[as.input, { marginTop: 10, paddingRight: 46 }]} onSubmitEditing={() => void go()} />
              <Tap onPress={() => setShow(!show)} style={as.eye} hitSlop={8}><Icon name={show ? "eye-off-outline" : "eye-outline"} size={19} color={C.sub} /></Tap>
            </View>
            {err ? <Text style={[F.small, { color: C.danger, marginTop: 8 }]}>{err}</Text> : null}
            <Tap onPress={() => void go()} style={[as.btn, { backgroundColor: accent, marginTop: 14, alignSelf: "stretch" }]}>
              {sync.signingIn ? <ActivityIndicator color={onColor(accent)} /> : <Text style={[F.body, { color: onColor(accent), fontWeight: "700" }]}>Sign in</Text>}
            </Tap>
            {sync.signingIn ? <Text style={[F.small, { color: C.faint, marginTop: 8, textAlign: "center" }]}>This takes a few seconds — it makes your password slow to guess.</Text> : null}
            <Text style={[F.small, { color: C.faint, marginTop: 14 }]}>
              Use a password you don’t use anywhere else: it’s what locks your data, so only your devices can read it. AURA can’t get it back if you forget it — then sign in everywhere with a new one (your music stays).
            </Text>
            <Tap onPress={() => askText({ title: "Pair with a code", sub: "AURA 0.5.14 on the PC: Settings → iPhone favorites sync → Pair. Type the code it shows.", placeholder: "K7QM-2XP9-RT", ok: "Pair", onDone: (t) => { void pair(t).then((e) => say(e ?? "Now click Allow on your PC")); } })} style={{ marginTop: 14 }}>
              <Text style={[F.small, { color: accent, fontWeight: "600" }]}>Pair with a code instead</Text>
            </Tap>
          </View>
        )}
      </ScrollView>
      <SheetHost />
    </View>
  );
}

function ago(t: number): string {
  const s = Math.max(0, (Date.now() - t) / 1000);
  return s < 60 ? "just now" : s < 3600 ? `${Math.floor(s / 60)} min ago` : s < 86400 ? `${Math.floor(s / 3600)} h ago` : new Date(t).toLocaleDateString();
}

const as = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingTop: 14, paddingBottom: 10 },
  card: { backgroundColor: C.surface, borderRadius: R.lg, padding: 16, marginBottom: 14, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  input: { backgroundColor: alpha("#FFFFFF", 0.06), borderRadius: R.md, paddingHorizontal: 14, height: 46, color: C.text, fontSize: 16 },
  eye: { position: "absolute", right: 12, top: 23 },
  btn: { height: 42, paddingHorizontal: 18, borderRadius: 21, alignItems: "center", justifyContent: "center" },
});
