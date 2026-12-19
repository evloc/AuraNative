# AURA stability update

Windows 0.5.16 and iPhone 1.0.7 • December 19, 2026

## Windows update

Close AURA. Make a copy of the existing AURA installation and of the data folder at `%APPDATA%\AURA Native` while AURA is closed. This preserves the current database, its sidecar files and settings together.

Extract the Windows update ZIP. Copy **AURA Native.exe** and **AURA Native.exe.config** into the current install folder, usually `%LOCALAPPDATA%\Programs\AURA Native`. Keep the existing speech DLLs and the `onnx` folder. Launch AURA and check What's New for 0.5.16. To revert the executable, close the app and restore the two original program files.

The Windows ZIP is an unsigned update for an existing installation. It includes the compiled .NET Framework 4.8 desktop app. The optional speech recognition and vocal separation libraries come from the original installation or a full build through the existing Windows workflow.

## Source project and iPhone build

The source ZIP contains both projects, their tests and GitHub workflows. It leaves out Git history, local dependencies and build products. Extract it into a fresh folder or merge the contents into a backed-up copy of the same revision. Keep your existing Git directory. If you've edited AURA since the original ZIP, compare the changes before overwriting those files.

To build the iPhone app through the project's existing GitHub workflow, put the updated project in your repository, including the hidden .github folder. In GitHub Actions select **Build AURA for iPhone** and choose **Run workflow** on the updated branch. Download the AURA-iphone-1.0.7 artifact and extract AURA.ipa. This manual run creates an unsigned build. Use your usual signing and sideloading setup, keeping the existing app identity and Apple account to preserve local data. Keep your original audio files backed up. Avoid uninstalling the existing app.

The manual **Release AURA Native** workflow builds the complete Windows package. Manual runs use the source version. Tag pushes follow the original publication process. No workflow was triggered and no release was published during this update.

## Changes

- Both players keep queued picks, play history and removals when shuffle changes. Manually skipping past the end with Repeat Off stops playback.
- Windows cancels a prepared crossfade or gapless transition if the queue changes. Saved queues no longer have a 5,000-song cutoff. Settings have a previous-save fallback.
- The iPhone queue now counts repeated Play Next requests correctly, drops deleted tracks and switches players when the active song is removed. A paused queue stays paused. Restore remembers the correct occurrence of a repeated song.
- iPhone imports compare file contents, preserve international filenames and distinguish different recordings with the same name. File checks use a full stored filename instead of guessing from a title. Missing files with a saved fingerprint can be reconnected after a rename. Older missing items can still match by a unique original filename.
- PC transfers use separate temporary files, check contents and report import failures. Different encodings or tags produce different file fingerprints.
- iPhone saves retry after a transient error and report failures. Each library section keeps a previous copy locally. The app can use it if a primary record is missing or malformed. If neither can be read, startup pauses and offers Retry.
- The iPhone More page and Windows What's New include a summary of the changes.

## Recovery copies

Windows checks for a backup at startup and every 15 minutes while running. For a nonempty library, AURA writes at most one verified SQLite snapshot per 24 hours and retains the previous snapshot. The default paths are `%APPDATA%\AURA Native\Backups\library.db` and `library.db.previous`. A previous settings file lives beside settings.json as settings.json.bak. Allow disk space for two snapshots and a temporary copy.

For manual database recovery, close AURA and make a separate copy of the full data folder. Move the current library.db, library.db-wal and library.db-shm files, if present, to a separate folder together. Copy the desired verified snapshot to the data folder as library.db. Reopen AURA and check playlists and favorites. Keep the original data until recovery is confirmed.

On iPhone the previous copies live inside the app alongside the current library. They cover song information, playlists, smart lists, listening history and preferences. They do not protect against uninstalling the app. Neither platform duplicates the original music files in these recovery copies.

## Verification

| Check | Result |
| --- | --- |
| Windows .NET Framework 4.8 release build with WPF | Passed, 0 warnings and 0 errors |
| Desktop player, settings and SQLite checks | 23 passed |
| Existing mobile logic assertions | 74 passed, including offline cover search fixtures |
| Additional iPhone stability checks | 29 passed |
| TypeScript and ESLint | Passed |
| iOS project generation and production JavaScript export | Passed |

The Windows executable was cross-compiled on Linux. Desktop checks use the real player, settings and database code with simulated audio and a temporary SQLite library. The mobile stability tests simulate device files, audio and transfers. Cover search uses local response examples. The iOS exporter reported a module resolution warning for @noble/hashes/crypto.js and successfully used its file fallback.

An actual Windows session, a signed iPhone build, lock screen controls, audible transitions, live artwork sites, Listen Together and live device sync still need device checks. Generating the iOS project and bundle does not produce an installable IPA.

### Synthetic queue benchmarks

| Songs | Desktop median, ms | Mobile logic median, ms |
| ---: | ---: | ---: |
| 1,000 | 2.7 | 0.92 |
| 5,000 | 11.0 | 1.94 |
| 10,000 | 24.3 | 6.78 |

Desktop timing covers playlist creation, toggling shuffle, saving and restoring settings over seven runs per size. Mobile timing covers enqueue, unshuffle and prune in Node over 21 runs per size. The workloads differ. These measurements exclude real audio, artwork, indexing, device storage and screen rendering.

### Run the checks again

From the project root with .NET 8 and SQLite available, run `dotnet run --project test/stability/Stability.csproj -c Release`. On Windows, use the .NET Framework 4.8 targeting pack and `dotnet build AuraNative.csproj -c Release` for the app.

From the iphone directory run `npm ci`, `npm run typecheck`, `npm run lint` and `npm run test:stability`. The broader `npm test` also uses Python 3 and Pillow for PNG samples and expects a Unix temporary directory. The existing PC room test skips when its host is unavailable. The new cover responses run in memory by default. Set AURA_COVER_SERVER to use the original local fixture server instead.
