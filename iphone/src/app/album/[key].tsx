import { router, useLocalSearchParams } from "expo-router";
import React from "react";

import { albumGroup } from "@/lib/groups";
import { updateSongs, useSongs } from "@/lib/store";
import { Song } from "@/lib/types";
import { GroupPage, setMenu } from "@/ui/groupPage";
import { Empty } from "@/ui/kit";
import { askText } from "@/ui/sheet";

export default function AlbumPage() {
  const { key } = useLocalSearchParams<{ key: string }>();
  const songs = useSongs();
  const g = albumGroup(songs, key);
  if (!g) return <Empty icon="disc-outline" title="That album isn't here anymore" />;
  const ids = g.songs.map((s) => s.id);
  const all = (f: Partial<Song>) => updateSongs(new Map(ids.map((id) => [id, f])));
  return (
    <GroupPage
      kind="Album" title={g.name} sub={[g.sub, g.year].filter(Boolean).join(" · ")} cover={g.cover} accent={g.accent} songs={g.songs} numbered
      menu={setMenu(g.songs, [
        { label: "Find a cover for the album", icon: "image-outline", onPress: () => router.push({ pathname: "/covers", params: { ids: ids.join(","), q: `${g.sub} ${g.name}` } }) },
        { label: "Put the album in an era", icon: "time-outline", onPress: () => askText({ title: "Era", sub: `Every song on ${g.name} goes in this era. Leave it empty to take them out.`, initial: g.songs[0].era ?? "", placeholder: "Like: Death Race for Love", onDone: (era) => all({ era: era.trim() || undefined }) }) },
        { label: "Rename the album", icon: "create-outline", onPress: () => askText({ title: "Album name", initial: g.name, onDone: (album) => { if (album.trim()) all({ album: album.trim() }); } }) },
        { label: "Set the year", icon: "calendar-outline", onPress: () => askText({ title: "Year", initial: g.year ? String(g.year) : "", placeholder: "2019", onDone: (y) => all({ year: parseInt(y, 10) || undefined }) }) },
      ])}
    />
  );
}
