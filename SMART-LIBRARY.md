# AURA Smart Library

Windows 0.6.0 and iPhone 1.1.0 · December 19, 2026

These releases include the previous [lyrics](LYRICS-UPDATE.md) and [stability](STABILITY.md) updates. Install both new versions to share lyrics. Current library folders and app identifiers are unchanged.

## Update Windows

1. Close AURA. Back up your program folder, `%APPDATA%\AURA Native`, and any original recordings you plan to tag.
2. Extract the Windows update ZIP. Copy **AURA Native.exe** and **AURA Native.exe.config** into the folder where you currently run AURA. The default is `%LOCALAPPDATA%\Programs\AURA Native`. Leave your existing speech DLLs and the **onnx** folder in place.
3. Start AURA. Check **Settings → What's new** for 0.6.0. This is an unsigned application update for an existing installation. The source ZIP also includes the Windows release workflow for building the installer and speech components.

## Update iPhone

1. Back up your music. Merge the source ZIP into a branch of your existing repository, keeping your Git history and any newer local changes. Include the hidden **.github** directory. The archive contains both platforms and excludes generated builds and installed packages.
2. Push the branch. In GitHub, choose **Actions → Build AURA for iPhone → Run workflow** and select the branch. A manual run creates a build artifact. Pushing a release tag would also publish a release.
3. Extract **AURA.ipa** from the artifact. Install it over your current copy with the same signing account and bundle identifier as before. Avoid deleting the existing app. Check **More → About** for 1.1.0.

The source ZIP requires a native build and signing. No changes have been pushed, published or installed for you.

## Find missing tags and covers

| Task | Windows | iPhone |
| --- | --- | --- |
| Review your collection | Settings → Smart Library → Review library | More → Smart Library |
| Review one song | Right-click → Smart Library | Tap … → Smart Library |
| Find a recording by name | Search catalog checks MusicBrainz, then iTunes if needed | Search iTunes |
| Identify by sound | Match on this PC or Identify online | Identify online for MP3 and PCM WAV |
| Choose artwork | Review the suggested cover or use Find cover | Review a matching album cover or use Find artwork |
| Save | Apply selected for one song, or Queue & next and Save for a batch | Switch on the fields you want, then save |

The scan runs locally. Check the artist, album, track number and duration before accepting a match, especially for live, alternate or unreleased recordings. AURA suggests missing fields and leaves existing metadata unchecked. You can apply just one field or just the artwork.

**Windows writes approved edits into supported music files.** Undo covers text tags only. Keep an original copy before replacing a cover. The iPhone saves changes in AURA’s library. It leaves the original file in Files untouched. These edits do not automatically change the other device’s tags.

**Match on this PC** compares a recording with audio AURA has already analyzed in your library. Check **Settings → Listening** if the index is incomplete. No audio is sent for this option. Catalog and artwork searches send search terms to the listed services. They can return different releases or be temporarily unavailable.

**Identify online** asks before sending up to 12 seconds of audio to AudD. The request omits the song path, original file name, cover and tag fields. Leave the token blank to try the limited public demo. An optional personal token uses your own account and may incur charges. AURA does not save it. See the [AudD documentation](https://docs.audd.io/) for current access and limits. No audio is sent by the Smart Library scan. Use a name search for short clips, unsupported formats or songs outside the recognition catalog.

## Share lyrics and timing

1. Open AURA on both devices. Sign in to the same AURA account or use your existing pairing. Make sure both devices already have the recording.
2. On Windows, right-click the song and choose **More → Send lyrics to devices**. On iPhone, choose **… → Send lyrics to devices** on a song that has lyrics.
3. Confirm the send. Approve or decline the preview on the other device. If no prompt appears, compare the title and main artist, check for duplicates and open the sync screen. Identical lyrics and timing need no prompt.

A transfer contains one song’s saved text or timed lines, its display adjustment, and matching information. The receiver skips ambiguous matches and rejects known durations more than three seconds apart. It accepts up to 16,000 characters and timing adjustments up to 15 seconds in either direction. PC word-by-word timing data stays local. When only the adjustment changes, the existing words and local timings are kept. Use the separate song transfer feature if the recording itself is missing.

## Verification

- The Windows .NET Framework 4.8 release with WPF cross-compiled without errors or warnings. The three desktop suites passed 68 stability and lyric checks, 34 recognition checks and 14 Smart Library checks.
- The iPhone checks passed for TypeScript, ESLint, logic (74), stability (29), lyrics (31), lyric transfer (35), smart suggestions and audio clips. Expo iOS prebuild and production bundle export succeeded. Metro reported an existing package export fallback for `@noble/hashes/crypto.js`.
- Seven generated MP3 and WAV recordings were used for offline media checks. Clips decoded within 12 seconds. After desktop metadata and artwork edits, all seven recordings decoded to exactly the same audio samples as before.
- Both catalog parsers read a live iTunes example. MusicBrainz returned HTTP 403 from the test environment. Its parser and the AudD integration were checked with fixtures. No personal files were sent to recognition services.
- The sync transport was exercised in memory. Native Windows and iPhone interaction, live device-to-device sync, live AudD recognition and Xcode signing still need device verification.

For desktop tests with .NET 8, run each project below from the repository root.

```sh
dotnet run --project test/stability/Stability.csproj -c Release
dotnet run --project test/recognition/Recognition.csproj -c Release
dotnet run --project test/smartwin/SmartWin.csproj -c Release
```

In the **iphone** folder, run `npm ci`, `npm run typecheck`, `npm run lint` and `npm run test:smart`. The full `npm test` also runs the older fixtures that use Python and Pillow on a Unix system.
