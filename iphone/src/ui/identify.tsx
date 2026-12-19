import { File, FileMode } from "expo-file-system";
import { fetch } from "expo/fetch";
import React, { useEffect, useRef, useState } from "react";
import { Alert, Platform, Text, View } from "react-native";

import { audioClip } from "@/lib/audioClip";
import { rebase } from "@/lib/files";
import { auddMatch, auddRequest } from "@/lib/recognition";
import type { SmartMatch } from "@/lib/smartLibrary";
import type { Song } from "@/lib/types";
import { Btn } from "./kit";
import { C, F } from "./theme";

async function sample(uri?: string) {
  const path = rebase(uri);
  if (!path?.startsWith("file:")) return null;
  const file = new File(path);
  if (!file.exists) return null;
  const handle = file.open(FileMode.ReadOnly);
  try {
    return await audioClip((offset, length) => {
      handle.offset = offset;
      return handle.readBytes(length);
    }, file.size);
  } finally { handle.close(); }
}

type Props = { song: Song; onMatch: (match: SmartMatch) => void };

export function Identify(props: Props) {
  if (Platform.OS !== "ios" || !props.song.uri) return null;
  return <SongLookup key={props.song.id + props.song.uri} {...props} />;
}

function SongLookup({ song, onMatch }: Props) {
  const [found, setFound] = useState<SmartMatch | null>(null);
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState("");
  const running = useRef<AbortController | null>(null);
  const mounted = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; running.current?.abort(); };
  }, []);

  const run = async (token = "") => {
    if (!mounted.current || running.current) return;
    const ctl = new AbortController();
    running.current = ctl;
    setBusy(true); setFound(null); setNotice("");
    const timeout = setTimeout(() => ctl.abort(), 22000);
    try {
      const clip = await sample(song.uri).catch(() => null);
      if (!mounted.current) return;
      if (!clip) {
        setNotice("No clip sent. Choose a local MP3 or PCM WAV with at least five seconds of audio, or search by title.");
        return;
      }
      const result = await fetch("https://api.audd.io/", {
        method: "POST", ...auddRequest(clip, token), redirect: "error", credentials: "omit", signal: ctl.signal,
      });
      if (!result.ok) throw new Error("Lookup failed");
      const match = auddMatch(await result.json());
      if (!mounted.current) return;
      if (match) setFound(match);
      else setNotice("AudD didn’t recognize this clip. Try a title or artist search.");
    } catch {
      if (mounted.current) setNotice(ctl.signal.aborted ? "AudD timed out. Try again." :
        "Couldn’t identify the song. Check your connection or token. The public demo has a usage limit.");
    } finally {
      clearTimeout(timeout);
      running.current = null;
      if (mounted.current) setBusy(false);
    }
  };

  const confirm = () => Alert.prompt("Identify with AudD?",
    "Send up to 12 seconds of audio from “" + (song.title || "this song") + "” to AudD? Works with MP3 and PCM WAV.\n\nLeave the token blank for the limited public demo. Your own AudD token may incur charges. AURA won’t save it.",
    [{ text: "Cancel", style: "cancel" }, { text: "Send clip", onPress: value => void run(value) }],
    "secure-text", "", "ascii-capable");

  return <View style={{ gap: 8 }}>
    <Btn kind="soft" icon="pulse" label={busy ? "Identifying…" : "Identify online"} onPress={confirm} disabled={busy} />
    {!!notice && <Text style={[F.small, { color: C.sub }]}>{notice}</Text>}
    {found && <>
      <Text style={[F.body, { color: C.text }]}>{found.artist} · {found.title}</Text>
      <Btn kind="ghost" small label="Preview AudD match" onPress={() => { onMatch(found); setFound(null); }} />
    </>}
  </View>;
}
