// Offline inputs for the existing cover parser assertions. No local HTTP server required.
export const coverFixture: typeof fetch = async (input) => {
  const path = new URL(String(input)).pathname;
  if (path.startsWith("/itunes/search")) return Response.json({ results: [{ collectionName: "Night Drive", artworkUrl100: "https://a.invalid/100x100bb.jpg" }] });
  if (path.startsWith("/deezer/search")) return Response.json({ data: [{ title: "Night Drive", cover_xl: "https://d.invalid/cover.jpg" }] });
  if (path === "/yt/results") return new Response(JSON.stringify({ videoRenderer: { videoId: "Zx9_yW8-vU7", title: { runs: [{ text: "Juice Wrld - Night Drive & more (prod. Nick Mira)" }] } } }));
  if (path === "/bing/images/async") {
    const item = { murl: "https://img.invalid/cover", turl: "https://img.invalid/thumb", purl: "https://www.reddit.com/r/music", t: "Juice WRLD Night Drive cover art" };
    return new Response('<a m="' + JSON.stringify(item).replaceAll('"', "&quot;") + '"></a>');
  }
  if (path === "/lastfm/search/albums") {
    const card = (hash: string, title: string) => '<div class="album-result-inner"><img class="album-result-image" src="https://l.invalid/i/u/300x300/' + hash + '.jpg"><h3 class="album-result-heading"><a>' + title + '</a></h3></div>';
    return new Response(card("1234567890abcdef1234567890abcdef","Night Drive &amp; Chill") + card("2a96cbd8b46e442fc41c2b86b821562f","No cover"));
  }
  if (path === "/mb/ws/2/release-group") return Response.json({ "release-groups": [{ id: "recording", title: "Night Drive", score: 99 }] });
  throw new Error("Offline fixture has no response for " + path);
};
