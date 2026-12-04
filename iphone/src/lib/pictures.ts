// A cover from your own pictures: Photos (cropped square) or the Files app.
import * as DocumentPicker from "expo-document-picker";
import * as ImagePicker from "expo-image-picker";

import { savePicked } from "./covers";
import { fillAccents } from "./importer";
import { say } from "./jobs";
import { updateSong } from "./store";

export async function coverFromPhotos(ids: string[]) {
  const r = await ImagePicker.launchImageLibraryAsync({ mediaTypes: ["images"], allowsEditing: true, aspect: [1, 1], quality: 1 });
  if (r.canceled || !r.assets?.[0]) return;
  await applyCover(ids, r.assets[0].uri);
}

export async function coverFromFiles(ids: string[]) {
  const r = await DocumentPicker.getDocumentAsync({ type: ["image/*"], copyToCacheDirectory: true });
  if (r.canceled || !r.assets?.[0]) return;
  await applyCover(ids, r.assets[0].uri);
}

async function applyCover(ids: string[], uri: string) {
  try {
    const saved = await savePicked(uri);
    for (const id of ids) updateSong(id, { coverUri: saved, accent: undefined });
    void fillAccents();
    say(ids.length === 1 ? "New cover" : `New cover for ${ids.length} songs`);
  } catch (e: any) { say("Couldn't use that picture: " + (e?.message ?? e)); }
}

