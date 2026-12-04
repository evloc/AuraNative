import { useLocalSearchParams } from "expo-router";
import React, { useMemo } from "react";

import { albumsOf, artistGroup, erasOf, mainArtist, norm } from "@/lib/groups";
import { useSongs } from "@/lib/store";
import { GroupRow } from "@/ui/cards";
import { GroupPage, setMenu } from "@/ui/groupPage";
import { Empty, SectionTitle } from "@/ui/kit";

export default function ArtistPage() {
  const { key } = useLocalSearchParams<{ key: string }>();
  const songs = useSongs();
  const g = artistGroup(songs, key);
  // most played first, like the artist pages on the PC
  const list = useMemo(() => (g ? g.songs.slice().sort((a, b) => (b.plays || 0) - (a.plays || 0) || b.addedAt - a.addedAt) : []), [g]);
  const albums = useMemo(() => albumsOf(songs).filter((a) => g && a.songs.some((s) => norm(mainArtist(s.artist)) === g.key)), [songs, g]);
  const eras = useMemo(() => erasOf(songs).filter((e) => g && e.songs.some((s) => norm(mainArtist(s.artist)) === g.key)), [songs, g]);
  if (!g) return <Empty icon="person-outline" title="That artist isn't here anymore" />;
  return (
    <GroupPage
      kind="Artist" title={g.name} sub={g.plays ? `${g.plays} plays` : undefined} cover={g.cover} accent={g.accent} songs={list} round
      menu={setMenu(list)}
      extra={
        <>
          {eras.length ? <><SectionTitle title="Eras" /><GroupRow groups={eras} kind="era" /></> : null}
          {albums.length ? <><SectionTitle title="Albums" /><GroupRow groups={albums} kind="album" /></> : null}
          {eras.length || albums.length ? <SectionTitle title="Songs" /> : null}
        </>
      }
    />
  );
}
