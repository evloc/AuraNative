import { Image } from "expo-image";
import { LinearGradient } from "expo-linear-gradient";
import { router } from "expo-router";
import React, { useEffect, useMemo, useState } from "react";
import { Animated, Platform, StyleSheet, Text, useWindowDimensions, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

import { mainArtist, norm } from "@/lib/groups";
import { parse } from "@/lib/lyrics";
import { cycleRepeat, next, prev, seek, setShuffle, sleepIn, toggle, usePlayer } from "@/lib/player";
import { roomFavorite, roomLyrics, roomMine, useRoom } from "@/lib/room";
import { toggleFavorite, useSong, useSongs } from "@/lib/store";
import { Cover, Icon, IconBtn, Tap, useAccent } from "@/ui/kit";
import { LyricsView } from "@/ui/lyricsView";
import { Scrubber } from "@/ui/scrubber";
import { showSheet } from "@/ui/sheet";
import { songMenu } from "@/ui/songs";
import { C, F, alpha, mix, onColor } from "@/ui/theme";

export default function NowPlaying() {
  const ins = useSafeAreaInsets();
  const { width, height } = useWindowDimensions();
  const now = usePlayer((p) => p.now);
  const playing = usePlayer((p) => p.playing);
  const time = usePlayer((p) => p.time);
  const duration = usePlayer((p) => p.duration || p.now?.duration || 0);
  const shuffle = usePlayer((p) => p.shuffle);
  const repeat = usePlayer((p) => p.repeat);
  const inRoom = usePlayer((p) => p.room);
  const sleepAt = usePlayer((p) => p.sleepAt);
  const room = useRoom();
  const song = useSong(now?.song?.id);
  const songs = useSongs();
  // in a room: your own copy of the room's song, if you have it
  const roomSong = useMemo(() => (now?.key.startsWith("room:") ? roomMine(now.key.slice(5)) : undefined), [now?.key, songs, room.version]); // eslint-disable-line react-hooks/exhaustive-deps
  const accent = useAccent();
  const [showLyrics, setShowLyrics] = useState(false);

  // a room song's lyrics come from the host
  const lyrics = useMemo(() => {
    if (!now) return null;
    if (now.key.startsWith("room:")) return parse(roomLyrics(now.key.slice(5)), "the room");
    return parse(song?.lyrics, song?.lyricsFrom);
  }, [now, song?.lyrics, song?.lyricsFrom, room.version]); // eslint-disable-line react-hooks/exhaustive-deps

  // the cover leans back a little while paused
  const [scale] = useState(() => new Animated.Value(playing ? 1 : 0.86));
  useEffect(() => {
    Animated.spring(scale, { toValue: playing ? 1 : 0.86, useNativeDriver: Platform.OS !== "web", bounciness: 8, speed: 10 }).start();
  }, [playing, scale]);

  useEffect(() => { if (!now) router.back(); }, [now]);
  if (!now) return <View style={{ flex: 1, backgroundColor: C.bg }} />;

  const mid = Math.max(220, height - ins.top - ins.bottom - 400);
  const art = Math.min(width - 56, mid - 20);
  const queueOrRoom = () => (inRoom ? router.push("/(tabs)/together") : router.push("/queue"));

  const more = () => {
    if (song) { songMenu(song); return; }
    showSheet({ title: now.title, sub: now.artist, cover: now.coverUri ?? "", accent: now.accent, items: [
      { label: "Room page", icon: "people-outline", onPress: () => { router.back(); router.push("/(tabs)/together"); } },
    ] });
  };
  const sleep = () => showSheet({
    title: "Sleep timer", sub: sleepAt > 0 ? `Pausing at ${new Date(sleepAt).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })}` : sleepAt === -1 ? "Pausing at the end of this song" : "Pause the music after a while",
    items: [
      ...[15, 30, 45, 60, 90].map((m) => ({ label: `${m} minutes`, icon: "moon-outline" as const, onPress: () => sleepIn(m) })),
      { label: "At the end of this song", icon: "musical-note-outline", onPress: () => sleepIn("end") },
      ...(sleepAt ? [{ label: "Turn off the timer", icon: "close-circle-outline" as const, onPress: () => sleepIn(null) }] : []),
    ],
  });

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      {/* the cover, blurred, behind everything */}
      {now.coverUri ? <Image source={{ uri: now.coverUri }} style={StyleSheet.absoluteFill} blurRadius={90} contentFit="cover" transition={400} /> : null}
      <LinearGradient colors={[alpha(mix(accent, "#000000", 0.35), 0.72), alpha("#05060A", 0.78), alpha("#05060A", 0.94)]} locations={[0, 0.55, 1]} style={StyleSheet.absoluteFill} />

      <View style={[ns.top, { paddingTop: ins.top + 6 }]}>
        <IconBtn name="chevron-down" onPress={() => router.back()} size={26} bg={alpha("#FFFFFF", 0.08)} />
        <View style={{ flex: 1, alignItems: "center" }}>
          <Text style={[F.tiny, { color: alpha("#FFFFFF", 0.65) }]}>{inRoom ? "LISTENING TOGETHER" : "NOW PLAYING"}</Text>
          <Text style={[F.small, { color: C.text, fontWeight: "700", marginTop: 2 }]} numberOfLines={1}>
            {inRoom ? `${room.client?.state?.Host ?? "The"}'s room${room.client?.state?.People?.length ? ` · ${room.client.state.People.length} here` : ""}` : now.album || mainArtist(now.artist)}
          </Text>
        </View>
        <IconBtn name="ellipsis-horizontal" onPress={more} size={22} bg={alpha("#FFFFFF", 0.08)} />
      </View>

      <View style={{ height: mid, justifyContent: "center", paddingHorizontal: 28, overflow: showLyrics ? "hidden" : "visible", marginTop: 10 }}>
        {showLyrics && lyrics ? (
          <LyricsView lyrics={lyrics} time={time} height={mid} onSeek={inRoom ? undefined : seek} />
        ) : showLyrics ? (
          <View style={{ alignItems: "center" }}>
            <Icon name="text" size={40} color={alpha("#FFFFFF", 0.4)} />
            <Text style={[F.h3, { color: C.text, marginTop: 12 }]}>No lyrics yet</Text>
            {song ? (
              <Tap onPress={() => router.push({ pathname: "/lyrics/[id]", params: { id: song.id } })} style={[ns.pill, { backgroundColor: alpha("#FFFFFF", 0.14), marginTop: 16 }]}>
                <Text style={[F.body, { color: C.text, fontWeight: "700" }]}>Find lyrics</Text>
              </Tap>
            ) : <Text style={[F.small, { color: C.sub, marginTop: 6 }]}>The host’s AURA doesn’t have lyrics for this one.</Text>}
          </View>
        ) : (
          <Tap onPress={toggle} feel={false} scale={0.98} style={{ alignItems: "center" }}>
            <Animated.View style={[ns.artShadow, { transform: [{ scale }] }]}>
              <Cover uri={now.coverUri} size={art} radius={18} accent={now.accent} />
            </Animated.View>
          </Tap>
        )}
      </View>

      <View style={{ paddingHorizontal: 28, paddingBottom: ins.bottom + 16, flex: 1, justifyContent: "flex-end" }}>
        <View style={ns.titleRow}>
          <Tap style={{ flex: 1 }} feel={false} scale={0.99} onPress={() => { if (song) { router.back(); router.push({ pathname: "/artist/[key]", params: { key: norm(mainArtist(song.artist)) } }); } }}>
            <Text style={[F.h1, { color: C.text, fontSize: 25 }]} numberOfLines={1}>{now.title}</Text>
            <Text style={[F.body, { color: alpha("#FFFFFF", 0.7), fontSize: 17, marginTop: 3 }]} numberOfLines={1}>
              {now.artist}{inRoom && room.client?.state?.Now?.By ? ` · added by ${room.client.state.Now.By}` : ""}
            </Text>
          </Tap>
          {song ? <IconBtn name={song.favorite ? "heart" : "heart-outline"} color={song.favorite ? accent : C.text} size={26} onPress={() => toggleFavorite(song.id)} /> : null}
          {inRoom && now.key.startsWith("room:") ? (
            <IconBtn name={roomSong?.favorite ? "heart" : "heart-outline"} color={roomSong?.favorite ? accent : C.text} size={26} onPress={() => roomFavorite(now.key.slice(5))} />
          ) : null}
        </View>

        <View style={{ marginTop: 18 }}>
          <Scrubber time={time} duration={duration} accent={accent} onSeek={seek} disabled={inRoom} />
        </View>

        <View style={ns.controls}>
          <IconBtn name="shuffle" size={24} color={shuffle ? accent : alpha("#FFFFFF", inRoom ? 0.25 : 0.75)} onPress={() => !inRoom && setShuffle(!shuffle)} />
          <IconBtn name="play-back" size={34} onPress={prev} color={inRoom ? alpha("#FFFFFF", 0.25) : C.text} />
          <Tap onPress={toggle} style={[ns.play, { backgroundColor: accent }]}>
            {room.waiting && inRoom ? <Icon name="cloud-download-outline" size={30} color={onColor(accent)} /> :
              <Icon name={playing ? "pause" : "play"} size={36} color={onColor(accent)} style={{ marginLeft: playing ? 0 : 4 }} />}
          </Tap>
          <IconBtn name="play-forward" size={34} onPress={next} />
          <IconBtn name={repeat === "one" ? "repeat" : "repeat"} size={24} color={repeat !== "off" ? accent : alpha("#FFFFFF", inRoom ? 0.25 : 0.75)} onPress={() => !inRoom && cycleRepeat()} />
          {repeat === "one" ? <View style={[ns.one, { backgroundColor: accent }]}><Text style={{ color: onColor(accent), fontSize: 9, fontWeight: "900" }}>1</Text></View> : null}
        </View>

        <View style={ns.bottom}>
          <IconBtn name={showLyrics ? "chatbox-ellipses" : "chatbox-ellipses-outline"} size={23} color={showLyrics ? accent : alpha("#FFFFFF", 0.8)} onPress={() => setShowLyrics((x) => !x)} />
          <IconBtn name={sleepAt ? "moon" : "moon-outline"} size={22} color={sleepAt ? accent : alpha("#FFFFFF", 0.8)} onPress={sleep} />
          <IconBtn name={inRoom ? "people-outline" : "list"} size={24} color={alpha("#FFFFFF", 0.8)} onPress={queueOrRoom} />
        </View>
      </View>
    </View>
  );
}

const ns = StyleSheet.create({
  top: { flexDirection: "row", alignItems: "center", paddingHorizontal: 16 },
  artShadow: { shadowColor: "#000", shadowOpacity: 0.6, shadowRadius: 30, shadowOffset: { width: 0, height: 18 }, elevation: 16, borderRadius: 18 },
  titleRow: { flexDirection: "row", alignItems: "center" },
  controls: { flexDirection: "row", alignItems: "center", justifyContent: "space-between", marginTop: 12 },
  play: { width: 78, height: 78, borderRadius: 39, alignItems: "center", justifyContent: "center", shadowColor: "#000", shadowOpacity: 0.35, shadowRadius: 16, shadowOffset: { width: 0, height: 8 } },
  one: { position: "absolute", right: 6, top: 14, width: 14, height: 14, borderRadius: 7, alignItems: "center", justifyContent: "center" },
  bottom: { flexDirection: "row", justifyContent: "space-between", marginTop: 22, paddingHorizontal: 18 },
  pill: { height: 40, paddingHorizontal: 18, borderRadius: 20, alignItems: "center", justifyContent: "center" },
});
