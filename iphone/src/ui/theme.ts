// AURA's colors and type, the same as AURA Native on the PC.
export const C = {
  bg: "#090B11",
  side: "#05070B",
  bar: "#0B0E15",
  surface: "#121721",
  surface2: "#1B212E",
  hair: "#1E2532",
  text: "#F4F6FA",
  sub: "#A3ACBA",
  faint: "#6B7585",
  accent: "#1688FF",
  danger: "#FF5A5F",
  gold: "#FFC94D",
};

export const R = { sm: 8, md: 12, lg: 18, xl: 26, pill: 999 };

export const F = {
  hero: { fontSize: 34, fontWeight: "800" as const, letterSpacing: -0.8 },
  h1: { fontSize: 28, fontWeight: "800" as const, letterSpacing: -0.5 },
  h2: { fontSize: 21, fontWeight: "700" as const, letterSpacing: -0.3 },
  h3: { fontSize: 17, fontWeight: "700" as const },
  body: { fontSize: 15, fontWeight: "500" as const },
  small: { fontSize: 13, fontWeight: "500" as const },
  tiny: { fontSize: 11, fontWeight: "700" as const, letterSpacing: 1.2 },
};

// ---- colors as numbers, for mixing
export function hexToRgb(hex: string): [number, number, number] {
  const h = hex.replace("#", "");
  const n = parseInt(h.length === 3 ? h.split("").map((c) => c + c).join("") : h.slice(0, 6), 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

export function rgbToHex(r: number, g: number, b: number): string {
  const c = (v: number) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, "0");
  return "#" + c(r) + c(g) + c(b);
}

export function alpha(hex: string, a: number): string {
  const [r, g, b] = hexToRgb(hex);
  return `rgba(${r},${g},${b},${a})`;
}

export function mix(a: string, b: string, t: number): string {
  const x = hexToRgb(a), y = hexToRgb(b);
  return rgbToHex(x[0] + (y[0] - x[0]) * t, x[1] + (y[1] - x[1]) * t, x[2] + (y[2] - x[2]) * t);
}

// text that reads on top of a color
export function onColor(hex: string): string {
  const [r, g, b] = hexToRgb(hex);
  return 0.299 * r + 0.587 * g + 0.114 * b > 186 ? "#0C0E12" : "#FFFFFF";
}
