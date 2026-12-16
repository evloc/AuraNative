import { useLocalSearchParams } from "expo-router";
import React, { useMemo } from "react";

import { SMART, smartSongs } from "@/lib/smart";
import { useHistory, useSongs } from "@/lib/store";
import { GroupPage, setMenu } from "@/ui/groupPage";
import { Empty } from "@/ui/kit";

export default function SmartPage() {
  const { key } = useLocalSearchParams<{ key: string }>();
  const songs = useSongs();
  const history = useHistory();
  const info = SMART.find((x) => x.key === key);
  const list = useMemo(() => smartSongs(key ?? "", songs, history), [key, songs, history]);
  if (!info) return <Empty icon="list" title="That list isn't here" />;
  const cover = list.find((s) => s.coverUri);
  return (
    <GroupPage
      kind="Smart playlist" title={info.name} sub={info.about + " · updates by itself"} cover={cover?.coverUri} accent={cover?.accent} songs={list}
      emptyText={key === "never" ? "You've played every song. Nice." : key === "forgotten" ? "No forgotten favorites — you've played them all lately." : "Play some music and this fills up by itself."}
      menu={setMenu(list, [])}
    />
  );
}
