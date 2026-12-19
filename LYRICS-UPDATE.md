# AURA lyrics update

Windows 0.5.17 and iPhone 1.0.8 · December 19, 2026

## Windows

1. Close AURA and copy your current install folder and `%APPDATA%\AURA Native` somewhere safe.
2. Extract the Windows update ZIP. Copy `AURA Native.exe` and `AURA Native.exe.config` into the current program folder. The default is `%LOCALAPPDATA%\Programs\AURA Native`. Leave the existing speech DLLs and onnx folder in place.
3. Start AURA and check that What's New shows 0.5.17. This unsigned update uses your existing installation.
4. To retry songs that previously had no match, open **Settings → Lyrics**. Enable **Look for lyrics by itself** and choose **Look again for all**.
5. For a single track, use **Now Playing → Find lyrics** or **Other lyrics**. Select a source, preview a result, then click **Use these lyrics**. Choose **Timing** above timed lyrics to shift the words or reset them.

The Windows app uses LRCLIB, LRCMux, lyrics.ovh and Genius. Lyrics embedded in files, nearby LRC files and your own choices remain available. A provider may refuse a request or have no match for a recording. Try another tab when this happens.

## iPhone

The source ZIP includes both updated projects and the existing GitHub Actions workflows. It excludes dependencies, generated builds and Git history. Compare changes if you have edited AURA since 0.5.16 and 1.0.7. Keep your existing Git folder. Copy the updated source, including .github, to a new branch of your repository and push the branch. Under **Actions → Build AURA for iPhone → Run workflow**, choose that branch. Extract AURA.ipa from the artifact after the macOS build. Use the same signing identity and bundle identifier to update your app. Keep backups of the originals and avoid uninstalling the existing app. No code was pushed or published as part of this delivery.

- **More → Find missing lyrics** checks songs without lyrics, including earlier misses. Tap again to stop after the current song. The scanner skips saved lyrics.
- **Find lyrics** shows source filters and previews. Pick timed lyrics for scrolling or **Words only** to ignore the timestamps. Replacing saved lyrics requires confirmation.
- **Now Playing → Lyrics** shows the source. Tap that source to search again. **Earlier** and **Later** shift the display by a quarter second. Tap the signed time value to reset it. The adjustment stays on that device.
- **More → Find lyrics as songs play** controls automatic searches. The app can use LRCLIB and LRCMux for timed results and lyrics.ovh for plain words.

## Matching and privacy

Use **Artist - Title** to correct a search without editing the song file. If a song is a demo, a live recording or a different mix, preview the lyrics before choosing. Automatic timing matches require a known recording duration within 2.5 seconds. In some cases AURA keeps just the words. Some plain-text sources do not return independent track metadata, so check unusual recordings by hand.

Online lookup sends search terms or track metadata such as artist, title, album and duration to the relevant providers. This feature does not send audio files. An LRCMux result may also show the name of its upstream provider. The source buttons filter returned matches. They do not disable requests. Saved lyrics and timing adjustments live in AURA. This update does not synchronize lyric choices across devices.

## Verification

| Check | Result |
| --- | --- |
| Windows .NET Framework 4.8 release build with WPF | Passed, no compiler warnings or errors |
| Desktop automated checks | 55 passed |
| Mobile logic checks | 74 passed |
| iPhone stability checks | 29 passed |
| New iPhone lyric checks | 31 passed |
| TypeScript, ESLint, Expo iOS prebuild and production bundle export | Passed |

A live search using the mobile parser with an HTTP test adapter returned results from all three mobile sources for Coldplay's Yellow. The timed responses came from LRCLIB and LRCMux. Other searches and Genius availability can vary.

The desktop tests simulate audio and lyric responses and use a temporary SQLite library. Mobile tests use fixtures for sources, storage and transfers. The Windows executable was cross-compiled. The mobile exporter logged a pre-existing fallback resolving @noble/hashes/crypto.js. The bundle completed. No physical Windows or iPhone UI testing, live room test or live device sync was performed. A native iPhone build still needs Xcode.

To repeat the desktop checks, use `dotnet run --project test/stability/Stability.csproj -c Release` with .NET 8 and SQLite. In the iphone directory, use `npm ci`, `npm run typecheck`, `npm run lint` and `npm run test:lyrics`. The full `npm test` includes the previous checks and requires Python with Pillow on a Unix system. See STABILITY.md for the previous update and backup information.
