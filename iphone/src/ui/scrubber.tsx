// The song's progress line: drag it (or tap a spot) to jump there.
import React, { useRef, useState } from "react";
import { GestureResponderEvent, Text, View } from "react-native";

import { fmtTime } from "@/lib/groups";
import { C, alpha } from "./theme";

export function Scrubber({ time, duration, accent, onSeek, disabled }: { time: number; duration: number; accent: string; onSeek: (t: number) => void; disabled?: boolean }) {
  const ref = useRef<React.ComponentRef<typeof View>>(null);
  const box = useRef({ x: 0, w: 1 });
  const [drag, setDrag] = useState<number | null>(null);
  const frac = duration > 0 ? Math.max(0, Math.min(1, (drag ?? time) / duration)) : 0;
  const at = (e: GestureResponderEvent) => Math.max(0, Math.min(1, (e.nativeEvent.pageX - box.current.x) / box.current.w)) * duration;
  const measure = () => ref.current?.measureInWindow((x: number, _y: number, w: number) => { box.current = { x, w: Math.max(1, w) }; });
  return (
    <View>
      <View
        ref={ref}
        onLayout={measure}
        style={{ height: 30, justifyContent: "center" }}
        onStartShouldSetResponder={() => !disabled && duration > 0}
        onMoveShouldSetResponder={() => !disabled && duration > 0}
        onResponderTerminationRequest={() => false}
        onResponderGrant={(e) => { measure(); setDrag(at(e)); }}
        onResponderMove={(e) => setDrag(at(e))}
        onResponderRelease={(e) => { const t = at(e); setDrag(null); onSeek(t); }}
        onResponderTerminate={() => setDrag(null)}
      >
        <View pointerEvents="none" style={{ height: drag != null ? 7 : 5, borderRadius: 4, backgroundColor: alpha("#FFFFFF", 0.18), overflow: "hidden" }}>
          <View style={{ width: `${frac * 100}%`, height: "100%", backgroundColor: drag != null ? accent : "#FFFFFF", borderRadius: 4 }} />
        </View>
        {!disabled ? <View pointerEvents="none" style={{ position: "absolute", left: `${frac * 100}%`, marginLeft: -7, width: 14, height: 14, borderRadius: 7, backgroundColor: "#fff", opacity: drag != null ? 1 : 0.95 }} /> : null}
      </View>
      <View pointerEvents="none" style={{ flexDirection: "row", justifyContent: "space-between", marginTop: 2 }}>
        <Text style={{ color: drag != null ? C.text : alpha("#FFFFFF", 0.6), fontSize: 12, fontWeight: "600", fontVariant: ["tabular-nums"] }}>{fmtTime(drag ?? time)}</Text>
        <Text style={{ color: alpha("#FFFFFF", 0.6), fontSize: 12, fontWeight: "600", fontVariant: ["tabular-nums"] }}>-{fmtTime(Math.max(0, duration - (drag ?? time)))}</Text>
      </View>
    </View>
  );
}
