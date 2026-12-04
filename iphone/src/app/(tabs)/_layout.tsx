import { Tabs } from "expo-router/tabs";

import { TabBar } from "@/ui/bar";
import { C } from "@/ui/theme";

export default function TabsLayout() {
  return (
    <Tabs tabBar={(p) => <TabBar {...p} />} screenOptions={{ headerShown: false, sceneStyle: { backgroundColor: C.bg } }}>
      <Tabs.Screen name="index" />
      <Tabs.Screen name="library" />
      <Tabs.Screen name="together" />
      <Tabs.Screen name="more" />
    </Tabs>
  );
}
