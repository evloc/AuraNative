# AURA for iPhone

AURA on your phone: your own songs, played right from the phone (no internet needed), with
AURA's look — the colors follow the cover, a big Now Playing screen with timed lyrics, and pages
for artists, albums, eras and playlists. It can also join a Listen together room that AURA on a
PC is hosting.

It lives in this folder so it shares the AuraNative repo without mixing with the Windows app.
Nothing here changes the Windows app or its releases.

## What it does

- **Your songs** — Library → **+** (or More → Add songs) picks songs from the Files app or iCloud
  Drive (MP3, M4A, FLAC, WAV…). They're copied onto the phone, then their title, artist, album,
  number, year and cover are read from the files. Pick `.lrc` files along with them for timed
  lyrics. Songs from the first iPhone AURA (AuraClean) come over by themselves.
- **Home** — Shuffle everything, Jump back in, On repeat (most played), eras, artists, albums,
  recently added.
- **Library** — search everything; Songs (sort by recently added, title, artist or most played),
  Artists, Albums, Eras, Playlists and Favorites. Playlists also has **smart playlists** that fill
  themselves: Most played, Recently played, Recently added, Never played and Forgotten favorites.
- **Now Playing** — big cover over a blurred copy of it, colors from the cover, drag to jump,
  shuffle, repeat (all / one), favorite, **sleep timer** (10 minutes to 2 hours or the end of the
  song; it counts down under the moon and fades the music out before it pauses), **Up next**
  (reorder, take songs out, press and hold for Play next / Move to the end, or Clear), and
  **lyrics** that light up line by line (tap a line to jump there).
- **Lock screen and Control Center** — the song and cover, previous / play-pause / next (and the
  next / previous buttons on headphones and in the car).
  When a song ends the next one starts, also with the screen locked.
- **Lyrics** — found on LRCLIB as songs play (More → settings), or Find lyrics from a song's
  menu, or type / paste your own (plain or timed `[01:02.50]` lines).
- **Edit info** — title, artist, album, album artist, era, year, track number, lyrics.
  Album pages can put a whole album in an era or rename it.
- **Find a cover** — Apple Music, Deezer, YouTube (black bars cut off), the web, Last.fm, Genius
  and MusicBrainz, with a button per site; or Photos, Files, or Google (press and hold a picture
  → Save to Photos, then tap Photos). Works for one song, an album or an era.
- **Listen together** — type the 6-letter room code from AURA on the PC (or paste the link) and
  hear the same song at the same second. Pause / play / skip for everyone, add the host's songs,
  send songs from your phone, room radio, Up next, Played in this room, and the host's lyrics.
  The heart favorites the room's song in your phone's library — or saves it onto the phone first
  if you don't have it.
  Rooms are started on the PC.
- **Favorites sync with the PC** — More → Sync favorites with your PC, type the code AURA on the
  PC shows (Settings → iPhone favorites sync → Pair your iPhone) and click Allow on the PC. Hearts
  then go both ways while AURA is open on both; a heart for a song that isn't on the phone waits
  until you add it. Everything sent is locked so only your PC and phone can read it.
- **More** — stats (songs, plays, time listened), your name, read song info again, find lyrics for
  every song, cover colors on/off.

## Getting it on your iPhone (no Mac needed)

GitHub builds it on one of its Macs:

```
git tag iphone-v1.0.5
git push origin iphone-v1.0.5
```

When the "Build AURA for iPhone" run finishes (about 15–25 minutes, see the Actions tab), the
release **AURA for iPhone 1.0.5** has **AURA.ipa**. Install it with **Sideloadly**: plug in the
iPhone, drag AURA.ipa in, sign in with your Apple ID, press Start. On the phone: Settings →
General → VPN & Device Management → trust your Apple ID, and turn on Developer Mode if asked.

With a free Apple ID the app stops opening after 7 days; install it again the same way (your
songs and playlists stay). A paid Apple developer account ($99/year) makes it last a year.

For each new version, use a new tag (`iphone-v1.0.1`, …). Windows releases keep using `v…` tags;
iPhone releases are marked "pre-release", so the Windows app's update check never sees them.

## For changing the code

It's an Expo (React Native) app — `src/app` has the screens, `src/lib` the workings, `src/ui` the
shared pieces.

```
npm install
npm run typecheck
npm run lint
npm test          # lyrics, cover colors, cover sites and Listen together checks (on a computer)
npx expo start --web     # the screens in a web browser; add ?demo to the address for sample songs
```
