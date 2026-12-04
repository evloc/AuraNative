// Lyrics in Now Playing: timed ones light up line by line and scroll along with the song
// (tap a line to jump there); plain ones scroll by hand.
import React, { useEffect, useMemo, useRef, useState } from "react";
import { LayoutChangeEvent, ScrollView, Text, View } from "react-native";

import { Lyrics, lineAt } from "@/lib/lyrics";
import { Tap } from "./kit";
import { alpha } from "./theme";

export function LyricsView({ lyrics, time, onSeek, height }: { lyrics: Lyrics; time: number; onSeek?: (t: number) => void; height: number }) {
  const scroll = useRef<React.ComponentRef<typeof ScrollView>>(null);
  const ys = useRef<number[]>([]);
  const [held, setHeld] = useState(0);          // when you last scrolled by hand (it waits a moment before following again)
  const cur = useMemo(() => (lyrics.timed ? lineAt(lyrics, time) : -1), [lyrics, time]);

  useEffect(() => {
    if (!lyrics.timed || cur < 0 || Date.now() - held < 3500) return;
    const y = ys.current[cur];
    if (y != null) scroll.current?.scrollTo({ y: Math.max(0, y - height * 0.3), animated: true });
  }, [cur, lyrics.timed, height, held]);

  if (!lyrics.timed) {
    return (
      <ScrollView style={{ height }} contentContainerStyle={{ paddingVertical: 20 }} showsVerticalScrollIndicator={false}>
        {lyrics.lines.map((l, i) => (
          <Text key={i} style={{ color: alpha("#FFFFFF", 0.88), fontSize: 22, fontWeight: "700", lineHeight: 32, minHeight: l.text ? undefined : 16 }}>{l.text}</Text>
        ))}
      </ScrollView>
    );
  }
  return (
    <ScrollView
      ref={scroll} style={{ height }} showsVerticalScrollIndicator={false}
      contentContainerStyle={{ paddingTop: height * 0.25, paddingBottom: height * 0.6 }}
      onScrollBeginDrag={() => setHeld(Date.now())}
    >
      {lyrics.lines.map((l, i) => {
        const on = i === cur, past = i < cur;
        return (
          <View key={i} onLayout={(e: LayoutChangeEvent) => { ys.current[i] = e.nativeEvent.layout.y; }}>
          <Tap feel={false} scale={0.98} onPress={onSeek ? () => { setHeld(0); onSeek(l.t); } : undefined}>
            <View style={{ paddingVertical: 7 }}>
              <Text style={{
                color: on ? "#FFFFFF" : alpha("#FFFFFF", past ? 0.38 : 0.5),
                fontSize: on ? 27 : 24, fontWeight: "800", lineHeight: on ? 34 : 31, letterSpacing: -0.3,
              }}>
                {l.text || "♪"}
              </Text>
            </View>
          </Tap>
          </View>
        );
      })}
    </ScrollView>
  );
}
