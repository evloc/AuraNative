import { router, useLocalSearchParams } from "expo-router";
import React, { useMemo } from "react";

import { SMART, describeSmart, runSmart, smartSongs } from "@/lib/smart";
import { useHistory, useSmartLists, useSongs } from "@/lib/store";
import { GroupPage, setMenu } from "@/ui/groupPage";
import { Empty } from "@/ui/kit";

// a built-in smart playlist ("most", "recent"…) or one you made (its id)
export default function SmartPage() {
  const { key } = useLocalSearchParams<{ key: string }>();
  const songs = useSongs();
  const history = useHistory();
  const mine = useSmartLists().find((x) => x.id === key);
  const info = SMART.find((x) => x.key === key);
  const list = useMemo(() => (mine ? runSmart(mine, songs) : smartSongs(key ?? "", songs, history)), [key, mine, songs, history]);
  if (!info && !mine) return <Empty icon="list" title="That list isn't here" />;
  const cover = list.find((s) => s.coverUri);
  if (mine)
    return (
      <GroupPage
        kind="Smart playlist" title={mine.name} sub={describeSmart(mine) + (mine.limit ? ` · at most ${mine.limit}` : "") + " · updates by itself"} cover={cover?.coverUri} accent={cover?.accent} songs={list}
        emptyText="No songs match these rules yet."
        menu={setMenu(list, [{ label: "Edit rules", icon: "options-outline", onPress: () => router.push({ pathname: "/smart-edit", params: { id: mine.id } }) }])}
      />
    );
  return (
    <GroupPage
      kind="Smart playlist" title={info!.name} sub={info!.about + " · updates by itself"} cover={cover?.coverUri} accent={cover?.accent} songs={list}
      emptyText={key === "never" ? "You've played every song. Nice." : key === "forgotten" ? "No forgotten favorites — you've played them all lately." : "Play some music and this fills up by itself."}
      menu={setMenu(list, [])}
    />
  );
}
