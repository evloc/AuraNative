// The sleep timer's menu (Now Playing and More use the same one) and its countdown.
import React, { useEffect, useState } from "react";
import { StyleProp, Text, TextStyle } from "react-native";

import { clockOf, getPlayer, sleepIn, sleepLeft, usePlayer } from "@/lib/player";
import { showSheet } from "./sheet";

const CHOICES = [10, 15, 30, 45, 60, 120];
const label = (m: number) => (m >= 60 ? `${m / 60} hour${m === 60 ? "" : "s"}` : `${m} minutes`);

export function sleepMenu() {
  const at = getPlayer().sleepAt;
  showSheet({
    title: "Sleep timer",
    sub: at > 0 ? `Pausing at ${new Date(at).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })}` : at === -1 ? "Pausing at the end of this song" : "The music fades out, then pauses",
    items: [
      ...(at ? [{ label: "Turn off the timer", icon: "close-circle-outline" as const, onPress: () => sleepIn(null) }] : []),
      ...CHOICES.map((m) => ({ label: label(m), icon: "moon-outline" as const, onPress: () => sleepIn(m) })),
      { label: "At the end of this song", icon: "musical-note-outline", on: at === -1, onPress: () => sleepIn("end") },
    ],
  });
}

// "14:32" until the music pauses; nothing when there's no timer
export function SleepCountdown({ style }: { style?: StyleProp<TextStyle> }) {
  const sleepAt = usePlayer((p) => p.sleepAt);
  const time = usePlayer((p) => Math.floor(p.time));
  const duration = usePlayer((p) => p.duration);
  const [, tick] = useState(0);
  useEffect(() => {
    if (sleepAt <= 0) return;
    const t = setInterval(() => tick((x) => x + 1), 1000);
    return () => clearInterval(t);
  }, [sleepAt]);
  if (!sleepAt) return null;
  return <Text style={style}>{clockOf(sleepLeft({ sleepAt, time, duration }))}</Text>;
}
