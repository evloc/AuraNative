# AURA Native 0.6.0

Start with [Smart Library](SMART-LIBRARY.md) for installation, audio identification, tag and artwork review, and sharing lyrics with AURA for iPhone 1.1.0. Both releases include the earlier stability and lyrics updates.

See [the lyrics update](LYRICS-UPDATE.md) for installation, rescanning and timing controls.

> **AURA for iPhone** is in the [`iphone`](iphone/) folder — its own app, built separately
> (tags `iphone-v…`), so it never touches the Windows app. See [iphone/README.md](iphone/README.md).

## What it does so far

- **Your music, where it is.** Reads MP3, M4A/AAC, FLAC, Ogg, Opus, WAV and
  AIFF straight from your folders (tags, covers and song lengths). Notices new,
  changed and deleted songs by itself.
- **Home** — Shuffle everything, quick picks (Favorites, playlists, albums),
  Made for you, Jump back in, Recently added, On repeat, New songs, Your artists.
- **Made for you** — mixes AURA makes from how you listen: a Daily Mix (your
  favorites and songs like them, new every day), Never played, High energy,
  Laid back, Deep cuts and Forgotten favorites. One version of each song.
- **Minecraft / local control API** — Settings → Minecraft / local control API.
  The AURA Minecraft mod (or another program on this PC) can see what's playing
  and play, pause, skip, go back or pick a song, and change the volume, shuffle
  and repeat. It can also show the cover and the current lyric line, seek, like
  the song, set the sleep timer, play playlists, list recent songs and add to
  Up next. It listens on 127.0.0.1 only
  (port 38917 unless you change it), is on by default, and can be turned off.
- **Listen together** — start a room (sidebar → Listen together) and give
  your friend its short code (like K7Q M2X), or join theirs by typing it. Everyone hears the same song at the
  same second, from anywhere. Anyone can add songs: from the host's library
  (Add songs) or their own (right-click → Send to the room); the host's PC
  plays them and friends' AURA fetches each song as it comes up. Play, pause
  and skip work for everyone; drag songs in the queue to move them. Room
  radio keeps it going with similar songs when the queue runs out. Now
  Playing, the lyrics, full screen and Discord follow the room's song, and
  Played in this room can be saved as a playlist. The heart favorites the
  room's song in your own library — and if you don't have it, saves it there
  first (your music folder → From Listen together). If AURA closes while you're
  in a friend's room, it rejoins by itself. Past rooms keeps every room with
  the songs that played. The code is looked up on ntfy.sh (free, no account). The link goes through
  Cloudflare's free quick tunnels (AURA downloads their helper, about 60 MB,
  the first time).
- **Song radio** — right-click a song → Start song radio (or press R): that
  song and 40 like it (same artist, album, era and tempo, and your favorites).
- **Songs** — sortable by title, artist, album, date added, length or most
  played; multi-select with Ctrl and Shift; right-click for everything.
- **Artists and Albums** — cover grids, and pages for each with their songs.
  An artist spelled two ways (Juice WRLD, JuiceWRLD) is one artist.
- **Playlists** — make, rename, delete, add songs from any right-click menu,
  drag songs to reorder. Export one as an .m3u8 file, or import .m3u files
  from other players (the + next to Playlists).
- **Favorites** — the heart on any song.
- **Up next** — Play next, Add to up next, drag to reorder, remove, clear.
- **Search** — songs, artists and albums, including file names — and a line
  of the lyrics finds its song. Narrow it down with `artist:`, `album:`,
  `era:`, `prod:`, `year:>=2019`, `bpm:>140`, `key:8A`, `rating:>=4`,
  `plays:>10`, `"an exact phrase"`, `-leave-this-out`, and `noart`,
  `nolyrics`, `unrated`, `fav`, `versioned`, `unplayed`.
- **Ratings and smart playlists** — 1–5 stars (keys 1–5, or the stars in Now
  Playing); Most played, Recently played, Recently added, Top rated, Never
  played and Forgotten favorites build themselves in the sidebar. Make your own
  with **+ → New smart playlist**: rules like "Artist contains…", "Plays is more
  than…", "Added in the last 30 days" or "Favorite: yes", matched all together or
  any one of them, sorted how you like, as many songs as you like.
- **Eras** — group songs by era or session (right-click → More → Set era, or
  Edit info); each era gets a page with its cover.
- **History** — every song you played, newest first.
- **Drag and drop** — drag songs onto a playlist, Favorites or Up next in the
  sidebar, or out to a folder.
- **A–Z** — long song lists sorted by name get a letter bar on the right.
- **Between songs** — a short gap, no gap, or a 3–10 second crossfade.
- **Sync** — Settings → Sync → Sign in with a name and password, and use the
  same ones in AURA on your iPhone (More → Your devices), or on other PCs.
  Favorites, playlists, your own smart playlists and play counts then stay the
  same everywhere while AURA is open. Playlists with the same name made on both
  before signing in become one. There's no account server: the name and password
  (stretched with PBKDF2-SHA256, 100,000 rounds) make the key, and the apps leave
  each other notes on ntfy.sh under a name only that key gives, locked with it
  (AES-256 + HMAC-SHA256). The key is kept locked to your Windows account (and in
  the iPhone's secure storage). A long password matters: anyone with the same
  name and password can join. iPhone 1.0.5 / PC 0.5.14 can still pair with a code.
- **Send to iPhone** — right-click a song, playlist or smart playlist → Send to
  iPhone (once the phone is signed in). The phone downloads it straight from
  this PC over your home Wi-Fi, or through a temporary Cloudflare link when it's
  away, checks each file's fingerprint and adds it. Only a phone with the key can
  get the address and the one-time pass; it stops after 10 minutes.
- **Equalizer** — 10 bands (31 Hz to 16 kHz) with presets (Bass boost, Bass
  reducer, Treble boost, Vocal, Hip-hop, Rock, Pop, Electronic, Acoustic, Late
  night) or your own: drag the sliders. Settings → Sound, or the speed button's
  menu. When it's off, nothing is added to the sound at all.
- **Even out loudness** — loud songs are turned down to match the rest.
- **Radio** — when Up next runs out, it keeps going with songs like the last
  one (same artist, era, tempo, and your favorites).
- **Sleep timer** — the moon in the player bar: stop in 15–90 minutes or at the
  end of the song (it fades out).
- **Speed** — 0.75× to 1.5× (Now Playing).
- **Bookmarks** — press B (or the Bookmark button) to mark a moment; they show
  on the waveform — click to jump, right-click to remove.
- **Discord status** — "Listening to" on your Discord profile, with the
  song's cover (Settings → Discord status; needs a free Discord app's
  Application ID). Turn on "Show my own covers" to see the covers from AURA
  itself: each one is uploaded once to catbox.moe so Discord can load it.
  Otherwise it's the Apple Music cover when it's the very same song and
  picture, or the AURA logo.
- **Years** — songs without a year get one looked up on MusicBrainz, Apple
  Music and Genius (only when the title and artist match; the earliest year
  wins). It's written into the file, and Undo puts it back. Settings → Years.
- **Undo** — Ctrl+Z puts back the last tag change, era or tracker import;
  Settings → Undo lists the last few.
- **Fan trackers** — Missing info → Import a fan tracker: a .csv, .xlsx or
  Google Sheets link. Matches songs by title (and their other names), shows
  what would change, then fills in titles, eras, years and notes (producer,
  recorded and leaked dates).
- **Now in full** — when a song you only had snippets of shows up in full,
  AURA says so (and Versions lists it).
- **Player** — shuffle, repeat all / repeat one, seek, volume, and the
  keyboard's media keys even when AURA isn't the window in front.
- **Colors follow the song** — the accent color comes from the playing cover.
- **Now Playing and lyrics** — click the cover in the player bar (or the
  microphone, or Ctrl+L). Timed lyrics follow the song and light up word by
  word when the song has word timings; click a line to jump there.
- **About the song** — the About tab on Now Playing shows who's on it (the
  main artist and anyone featured, from the artist tag and "(feat. …)" in the
  name), credits (producer from the tags or "(prod. …)" in the name, writer,
  engineer, label, studio, the full date, the comment, the file), the album and
  era with their play counts, and how you've listened to it.
- **Quick search** — Ctrl+K anywhere: songs, artists, albums and lines of
  lyrics. Picking a line starts the song right where it's sung. Enter plays,
  Shift+Enter adds to Up next.
- **Performance mode** — P, Ctrl+P or the lightning button: no glow or moving
  effects, fewer frames, and the background work (listening, timing lyrics)
  waits until it's off.
- **What's new** — the first time a new version opens, a short list of what
  changed (Settings → Performance → What's new shows it again).
- **Full screen** — made after Abyss: a black hole in the middle with a
  glowing ring of dust in the cover's colors that spins and swells with the
  music, stars flying toward you, the cover on a tilted glass card, the line
  being sung over the hole (lit word by word when the song has word timings),
  the queue leaning in on the left (click a song to play it) and a small
  player bar with round buttons: show or hide the lyrics or the queue,
  performance mode, and leave. The eye (or H) hides the buttons. Everything
  leans a little with the mouse. F11 or K to open; Esc to leave; Space, ←/→,
  ↑/↓ (volume), N/P work there, and scrolling changes the volume.
- **Smooth** — the lyrics (in Now Playing and full screen) and the space scene
  are drawn by the graphics card (WPF, built into Windows), so they glide
  instead of stuttering. If that can't start, AURA falls back to its older
  drawing by itself. Covers are prepared once per size, so lists scroll smoothly.
- **Lyrics from everywhere** — lyrics already in your songs (including the
  timings and word timings the first AURA saves), a `.lrc` file next to the
  song, or found online. AURA checks LRCLIB, LRCMux, Genius and lyrics.ovh for songs
  without lyrics and only keeps a match when the title and artist both agree;
  **Find lyrics** lets you search and pick yourself. Found lyrics are saved in
  AURA — your music files aren't changed.
- **Edit info** — right-click songs → Edit info to change the title, artist,
  album, album artist, year, genre, track number and cover, for one song or
  many at once (only the boxes you change are saved). Works for MP3, FLAC,
  Ogg, Opus, M4A, WAV and AIFF. AURA writes a new copy, reads it back to check
  it, and only then swaps it in, so a failed save never damages a song. A song
  that's playing keeps playing.
- **Find a cover** — searches Apple Music, Deezer, YouTube (fan uploads of
  unreleased songs; the black bars are cut off), pictures from across the web,
  Last.fm, Genius and MusicBrainz, with a button per site to narrow it down. Use
  it for one song or the whole album. Or press Google Images, right-click a
  picture there → Copy image, and press Paste picture (dragging a picture or
  file onto the window works too), or choose a picture file.
- **Fill in blanks from file and folder names** — Music/Artist/Album (2020)/05 -
  Song.mp3 fills in the artist, album, year, number and title. Also: "03 - Juice WRLD - Robbery (v2).mp3"
  gives track 3, artist and title. Only empty boxes are filled.
- **Rename files** — from a pattern like {artist} - {title}; plays, playlists
  and favorites stay with each song.
- **Missing info** — songs with no artist, title, cover, album, year or lyrics.
- **Versions** — songs that come in more than one version (v2, CDQ, snippet…);
  "maybe versions" with the artist written differently to group in one click;
  right-click one to write clear titles (Song (v2), Song (Snippet)) or to split
  it up. Select songs → More → Group as versions to group them by hand.
  side by side; switch versions in Now Playing without losing your place.
- **Listens to your songs** — once, slowly, in the background (lowest
  priority; it can be turned off in Settings). From that it draws each song's
  **waveform** in Now Playing, finds its **tempo (BPM)** and **key** (with the
  Camelot number), lines up **versions** so switching between them lands on
  the same part of the song (even when one has a longer intro), and spots
  duplicates that have different names.
- **Waveform and A–B loop** — in Now Playing, click the waveform to jump, or
  drag across it to loop a part (or use the A and B buttons).
- **Duplicates** — finds the same song saved more than once: exact copies,
  the same song in another file (WAV and MP3, CDQ and LQ…), and copies that
  sound the same whatever they're called. AURA keeps the best copy (best
  sound, then the most complete tags — you can pick another) and moves the
  others into a `_duplicates` folder next to them. Nothing is deleted, and the
  plays, playlists and favorites of the extra copies move to the one that's
  kept. Different versions (v1, v2, snippets, remixes, sped up…) never count.
- **Convert to MP3** — right-click → More → Convert to MP3, with Windows' own
  MP3 encoder (128–320 kbps). Tags, cover and lyrics (with their timings) come
  along, the song keeps its plays, playlists and favorite, and the original
  goes into an `_originals` folder next to it.
- **Lyrics in time** — right-click → More → Write lyrics in time (or the
  waveform button in Now Playing): **auto-sync** times the lyrics a song has
  to the music, word by word; **transcribe** writes them down by listening.
  It uses Whisper (whisper.cpp) on your PC — nothing is uploaded. The model
  downloads once (base 148 MB, small 488 MB, or bigger). It can **take the
  vocals out first** (the same MDX-Net model as the first AURA, run with
  onnxruntime; 65 MB, downloads once), which hears much better over loud
  beats. After writing lyrics down it **looks online for the real words** and
  times those instead. Check the result before saving: click a line to hear
  it, − / + to move it, double-click to fix the words. Settings can also
  **time every song by itself** in the background.
- **Lyrics by hand** — right-click → Edit lyrics, or Time the lyrics by hand
  (press Space as each line starts).
- **Windows media controls** — the pop-up that shows with the volume keys
  and the lock screen show the song and cover, with play/pause, next and
  previous.
- **Taskbar buttons** — previous, play/pause and next under AURA's taskbar
  thumbnail.
- **Mini player** — a small window that stays on top (Ctrl+M or the button
  next to the microphone).
- **Stats** — a Wrapped banner, listening time, plays by day or month, top
  songs and artists, for this week, this month, last month, this year or all
  time, counting plays on your other devices too.
- **Themes** — Midnight, Neon, Sunset, Ocean, Light and Mono, or Match
  Windows (Light when Windows is set to light).
- **Plays with Windows' own Media Foundation engine** (the one behind Edge and
  the Media Player app), with Windows Media Player's engine and MCI as backups
  — so it doesn't need the old Windows Media Player installed.
- **Plays awkward files** — songs whose path is very long or has a folder
  ending in a space; files that are really M4A, Opus, FLAC or WAV but named
  .mp3 (right-click → More → Fix file type renames them properly); and if
  Windows' main player engine can't open a song, a second engine tries.
- **Follows converted songs** — when song.wav becomes song.mp3 (the first
  AURA's converter), it stays the same song with its plays and playlists.
- **Updates itself** — when a new version is on GitHub, an Update button shows
  at the top; AURA installs it and opens again.
- **Speech runs on its own** — the speech model (timing and writing down lyrics) runs in a separate helper, so if it ever crashes on a song, only the helper closes; the music keeps playing and that song is skipped from then on.
- **Notes what went wrong** — if AURA ever closes without warning, the next start says so, and Settings → Performance → Copy report includes what it was doing at that moment (the song, the player engine, background work) and the error Windows gave.
- **Picks up where you left off** — same song, same place, same queue.
- **Brings over your first AURA** — on first start it takes your music
  folders, playlists, favorites and play counts from the first AURA
  (matched by file path; the first AURA is not changed).

Not here yet: an equalizer.

## Keys

| Key | Does |
| --- | --- |
| Space | play / pause |
| Ctrl+→ / Ctrl+← | next / previous song |
| Shift+→ / Shift+← | jump 10 seconds |
| Ctrl+↑ / Ctrl+↓ | volume |
| N or Ctrl+L | Now Playing |
| K or F11 | full-screen lyrics |
| M or Ctrl+M | mini player |
| Ctrl+K | quick search |
| P or Ctrl+P | performance mode |
| R | song radio from the song that's playing |
| ? | all the keyboard shortcuts |
| H (full screen) | hide or show the buttons |
| Q | Up next |
| F | favorite the song that's playing |
| 1–5, 0 | rate it, clear the rating |
| B | bookmark this moment |
| [ ] \\ | loop start, loop end, loop off |
| / or Ctrl+F | search |
| Ctrl+Z | undo the last change |
| Alt+← / Alt+→ | back / forward |
| Enter | play the selected song |
| Delete | remove from a playlist or Up next |

The single-letter keys work when you're not typing in a box.
