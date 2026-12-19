# AURA for iPhone 1.1.0

Open **More → Smart Library** to review missing metadata and artwork. You can also identify local MP3 and PCM WAV recordings with an optional audio lookup. Use **Send lyrics to devices** from a song’s menu to share the words and timing. See the [update guide](../SMART-LIBRARY.md).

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
  themselves: Most played, Recently played, Recently added, Never played and Forgotten favorites —
  and **your own**: New smart playlist, then rules like "Artist contains Juice" and "Length is
  more than 3 minutes" (all of them or any of them), how to sort, and how many songs at most.
- **Now Playing** — big cover over a blurred copy of it, colors from the cover, drag to jump,
  shuffle, repeat (all / one), favorite, **sleep timer** (10 minutes to 2 hours or the end of the
  song; it counts down under the moon and fades the music out before it pauses), **Up next**
  (reorder, take songs out, press and hold for Play next / Move to the end, or Clear), and
  **lyrics** that light up line by line (tap a line to jump there).
- **Lock screen and Control Center** — the song and cover, previous / play-pause / next (and the
  next / previous buttons on headphones and in the car).
  When a song ends the next one starts, also with the screen locked.
- **Lyrics** — Find lyrics checks LRCLIB, LRCMux and lyrics.ovh. Filter results by source,
  preview matches and save timed or plain lyrics. Use More → Find missing lyrics to rescan.
  In Now Playing, tap Earlier or Later to adjust the lyrics. Tap the delay to reset it.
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
- **Your devices (sign-in sync)** — More → Your devices → sign in with an AURA name and password
  (the same ones on the PC and any other iPhone or iPad; nothing to sign up for). Then favorites,
  playlists, your own smart playlists and play counts go between all of them while AURA is open,
  and stats count the plays from every device. A song that isn't on the phone waits until you add
  it. Everything sent is locked with your password, so pick a good one: a long one you don't use
  anywhere else. Pairing with a code (1.0.5's way) still works.
- **Songs from the PC** — on the PC, right-click songs, a playlist or a smart playlist → Send to
  iPhone. The phone shows "(your PC) sent 3 songs" under More → Your devices; tap it, then Download. It uses
  your home Wi-Fi when the phone is on it, the internet otherwise, and checks every file arrived
  whole.
- **Your stats** — More → Your stats: this month, last month, this year or all time — minutes
  listened, top songs, top artists and the last 12 months, with plays from your other devices.
- **More** — stats (songs, plays, time listened), your name, read song info again, find lyrics for
  every song, cover colors on/off.

## Getting it on your iPhone (no Mac needed)

Push your updated source to a branch and choose **Actions → Build AURA for iPhone → Run workflow** for that branch. A manual build gives you a build in the run’s artifacts. Extract AURA.ipa and install it over your existing app using the same bundle identifier and signing account in Sideloadly. Keep a backup of your original music.

For a public release, the existing workflow also recognizes the tag `iphone-v1.1.0`.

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
