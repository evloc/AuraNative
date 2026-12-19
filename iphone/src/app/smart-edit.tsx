import { router, useLocalSearchParams } from "expo-router";
import React, { useMemo, useState } from "react";
import { Alert, Platform, ScrollView, StyleSheet, Text, TextInput, View } from "react-native";

import { listsChanged } from "@/lib/favSync";
import { say } from "@/lib/jobs";
import { FIELDS, LIMITS, MySmart, Rule, SORTS, kindOf, needsValue, opsFor, runSmart } from "@/lib/smart";
import { deleteSmart, newSmart, updateSmart, useSmartLists, useSongs } from "@/lib/store";
import { Chip, Icon, IconBtn, Tap, useAccent } from "@/ui/kit";
import { SheetHost, showSheet } from "@/ui/sheet";
import { C, F, R, alpha, onColor } from "@/ui/theme";

// Make or change a smart playlist: a name, some rules, how to sort and how many songs.
// The same rules as AURA on the PC; it syncs to your other devices.
export default function SmartEdit() {
  const { id } = useLocalSearchParams<{ id?: string }>();
  const lists = useSmartLists();
  const songs = useSongs();
  const accent = useAccent();
  const start = lists.find((l) => l.id === id);
  const [name, setName] = useState(start?.name ?? "");
  const [any, setAny] = useState(start?.any ?? false);
  const [rules, setRules] = useState<Rule[]>(start?.rules.length ? start.rules : [{ f: "artist", o: "contains", v: "" }]);
  const [sort, setSort] = useState(start?.sort ?? "added");
  const [limit, setLimit] = useState(start?.limit ?? 0);

  const built: Omit<MySmart, "id"> = { name: name.trim() || "Smart playlist", any, rules, sort, limit };
  const count = useMemo(() => runSmart({ ...built, id: "" }, songs).length, [songs, any, rules, sort, limit]); // eslint-disable-line react-hooks/exhaustive-deps

  const setRule = (i: number, r: Partial<Rule>) => setRules(rules.map((x, j) => (j === i ? { ...x, ...r } : x)));
  const pickField = (i: number) => showSheet({
    title: "What to look at",
    items: FIELDS.map((f) => ({ label: f.name, icon: "options-outline" as const, on: rules[i].f === f.key, onPress: () => setRule(i, { f: f.key, o: opsFor(f.kind)[0].key }) })),
  });
  const pickOp = (i: number) => showSheet({
    title: FIELDS.find((f) => f.key === rules[i].f)?.name ?? "",
    items: opsFor(kindOf(rules[i].f)).map((o) => ({ label: o.name, icon: "git-compare-outline" as const, on: rules[i].o === o.key, onPress: () => setRule(i, { o: o.key }) })),
  });
  const save = () => {
    if (start) updateSmart(start.id, built); else newSmart(built);
    listsChanged();
    say(start ? "Smart playlist saved" : `Made "${built.name}"`);
    router.back();
  };
  const remove = () => {
    if (!start) return;
    const doIt = () => { deleteSmart(start.id); listsChanged(); router.back(); };
    if (Platform.OS === "web") doIt();
    else Alert.alert("Delete this smart playlist?", "The songs stay in your library.", [{ text: "Cancel", style: "cancel" }, { text: "Delete", style: "destructive", onPress: doIt }]);
  };

  return (
    <View style={{ flex: 1, backgroundColor: C.bg }}>
      <View style={es.head}>
        <Text style={[F.h2, { color: C.text, flex: 1 }]}>{start ? "Edit smart playlist" : "New smart playlist"}</Text>
        <IconBtn name="close" onPress={() => router.back()} bg={alpha("#FFFFFF", 0.08)} />
      </View>
      <ScrollView contentContainerStyle={{ paddingHorizontal: 18, paddingBottom: 140 }} keyboardShouldPersistTaps="handled">
        <TextInput value={name} onChangeText={setName} placeholder="Name" placeholderTextColor={C.faint} keyboardAppearance="dark" selectionColor={accent} style={es.input} />
        <Text style={[F.tiny, { color: C.faint, marginTop: 18, marginBottom: 8 }]}>SONGS THAT MATCH</Text>
        <View style={{ flexDirection: "row" }}>
          <Chip label="All of these rules" on={!any} onPress={() => setAny(false)} accent={accent} />
          <Chip label="Any of them" on={any} onPress={() => setAny(true)} accent={accent} />
        </View>
        {rules.map((r, i) => (
          <View key={i} style={es.rule}>
            <View style={{ flexDirection: "row", alignItems: "center" }}>
              <Tap onPress={() => pickField(i)} style={es.pick}><Text style={[F.body, { color: C.text, fontWeight: "600" }]}>{FIELDS.find((f) => f.key === r.f)?.name}</Text><Icon name="chevron-down" size={14} color={C.sub} /></Tap>
              <Tap onPress={() => pickOp(i)} style={[es.pick, { marginLeft: 8, flexShrink: 1 }]}><Text style={[F.body, { color: C.text }]} numberOfLines={1}>{opsFor(kindOf(r.f)).find((o) => o.key === r.o)?.name}</Text><Icon name="chevron-down" size={14} color={C.sub} /></Tap>
              <View style={{ flex: 1 }} />
              <IconBtn name="close" size={18} color={C.sub} onPress={() => setRules(rules.length > 1 ? rules.filter((_, j) => j !== i) : [{ f: "artist", o: "contains", v: "" }])} />
            </View>
            {needsValue(r) ? (
              <TextInput value={r.v} onChangeText={(v) => setRule(i, { v })} placeholder={kindOf(r.f) === "days" ? "Days" : kindOf(r.f) === "number" ? "A number" : "Text"} keyboardType={kindOf(r.f) === "text" ? "default" : "numeric"} placeholderTextColor={C.faint} keyboardAppearance="dark" selectionColor={accent} autoCorrect={false} style={[es.input, { marginTop: 10, height: 40 }]} />
            ) : null}
          </View>
        ))}
        {rules.length < 12 ? (
          <Tap onPress={() => setRules([...rules, { f: "plays", o: "gt", v: "" }])} style={[es.pick, { alignSelf: "flex-start", marginTop: 10 }]}>
            <Icon name="add" size={16} color={accent} /><Text style={[F.body, { color: accent, fontWeight: "600", marginLeft: 4 }]}>Add a rule</Text>
          </Tap>
        ) : null}
        <Text style={[F.tiny, { color: C.faint, marginTop: 22, marginBottom: 8 }]}>SORT BY</Text>
        <View style={{ flexDirection: "row", flexWrap: "wrap" }}>
          {SORTS.map((s) => <View key={s.key} style={{ marginBottom: 8 }}><Chip label={s.name} on={sort === s.key} onPress={() => setSort(s.key)} accent={accent} /></View>)}
        </View>
        <Text style={[F.tiny, { color: C.faint, marginTop: 14, marginBottom: 8 }]}>HOW MANY SONGS</Text>
        <View style={{ flexDirection: "row", flexWrap: "wrap" }}>
          {LIMITS.map((n) => <View key={n} style={{ marginBottom: 8 }}><Chip label={n === 0 ? "All that match" : `${n}`} on={limit === n} onPress={() => setLimit(n)} accent={accent} /></View>)}
        </View>
        {start ? (
          <Tap onPress={remove} style={{ marginTop: 18 }}><Text style={[F.body, { color: C.danger, fontWeight: "600" }]}>Delete this smart playlist</Text></Tap>
        ) : null}
      </ScrollView>
      <View style={es.foot}>
        <Text style={[F.body, { color: count ? C.text : C.sub, flex: 1 }]}>{count ? `${count} song${count === 1 ? "" : "s"} match` : "No songs match yet"}</Text>
        <Tap onPress={save} style={[es.save, { backgroundColor: accent }]}><Text style={[F.body, { color: onColor(accent), fontWeight: "700" }]}>Save</Text></Tap>
      </View>
      <SheetHost />
    </View>
  );
}

const es = StyleSheet.create({
  head: { flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingTop: 14, paddingBottom: 10 },
  input: { backgroundColor: alpha("#FFFFFF", 0.06), borderRadius: R.md, paddingHorizontal: 14, height: 46, color: C.text, fontSize: 16 },
  rule: { backgroundColor: C.surface, borderRadius: R.md, padding: 12, marginTop: 10, borderWidth: StyleSheet.hairlineWidth, borderColor: C.hair },
  pick: { flexDirection: "row", alignItems: "center", gap: 4, backgroundColor: alpha("#FFFFFF", 0.07), borderRadius: 16, paddingHorizontal: 12, height: 32 },
  foot: { position: "absolute", left: 0, right: 0, bottom: 0, flexDirection: "row", alignItems: "center", paddingHorizontal: 18, paddingTop: 14, paddingBottom: 34, backgroundColor: C.surface, borderTopWidth: StyleSheet.hairlineWidth, borderTopColor: C.hair },
  save: { height: 44, paddingHorizontal: 28, borderRadius: 22, alignItems: "center", justifyContent: "center" },
});
