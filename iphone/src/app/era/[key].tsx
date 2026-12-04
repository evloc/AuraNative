import { router, useLocalSearchParams } from "expo-router";
import React, { useMemo } from "react";

import { eraGroup } from "@/lib/groups";
import { updateSongs, useSongs } from "@/lib/store";
import { GroupPage, setMenu } from "@/ui/groupPage";
import { Empty } from "@/ui/kit";
import { askText } from "@/ui/sheet";

export default function EraPage() {
  const { key } = useLocalSearchParams<{ key: string }>();
  const songs = useSongs();
  const g = eraGroup(songs, key);
  const list = useMemo(() => (g ? g.songs.slice().sort((a, b) => (a.year || 9999) - (b.year || 9999) || (b.plays || 0) - (a.plays || 0)) : []), [g]);
  if (!g) return <Empty icon="time-outline" title="That era isn't here anymore" />;
  const ids = list.map((s) => s.id);
  return (
    <GroupPage
      kind="Era" title={g.name} sub={g.year ? String(g.year) : undefined} cover={g.cover} accent={g.accent} songs={list}
      menu={setMenu(list, [
        { label: "Rename the era", icon: "create-outline", onPress: () => askText({ title: "Era name", initial: g.name, onDone: (n) => { if (n.trim()) { updateSongs(new Map(ids.map((id) => [id, { era: n.trim() }]))); router.back(); } } }) },
        { label: "Find a cover for the era", icon: "image-outline", onPress: () => router.push({ pathname: "/covers", params: { ids: ids.join(","), q: `${list[0]?.artist ?? ""} ${g.name}` } }) },
        { label: "Take every song out of the era", icon: "remove-circle-outline", danger: true, onPress: () => { updateSongs(new Map(ids.map((id) => [id, { era: undefined }]))); router.back(); } },
      ])}
    />
  );
}
