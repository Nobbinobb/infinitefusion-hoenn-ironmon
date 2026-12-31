# Ironmon 0.12.0

This is a mutable test release. Use it at your own risk and back up your saves.
Enable **Include test releases** in the tracker to receive replacement builds
of the same version. If you installed manually from a ZIP and the tracker
cannot verify the installed build, use Setup or reinstall the complete matching ZIP.

This distribution targets Pokémon Infinite Fusion 2: Hoenn 1.3.4 (engine 6.9.1).
Finish your active run before updating from an earlier Hoenn version.

**Upgrading from before 0.11.0 requires a new Ironmon save.** This build keeps
the fusion generator introduced in 0.11.0. On the first upgrade from an earlier
generator, the tracker clears the legacy Run Archive. Gameplay collection records
and achievements carry forward. Older Ironmon saves, checkpoints, seed tokens
and history exports require the earlier installation. To revisit a
legacy run, retain the matching installation and back up both the game saves
and tracker data before starting this build.

Copy the included `Data` directory into the game directory and merge it with
the existing `Data` directory. Ironmon's main Ruby scripts are installed beneath
`Data/Scripts/997_Ironmon`. Updater-enabled packages also install the early
`Data/Scripts/000_Ironmon_Guard.rb` and compatibility data under `Data/Ironmon`;
copy the complete archive so these files stay together.

Open **Ironmon Tracker** and choose **Play** to launch the game and open the
run menu. If the tracker remembers a save, you can choose **Continue** while
the game starts. The game checks the file before loading. Choose **New run**
to set up a fresh attempt. You can open **Settings** or **Run history** from
the start screen without launching the game.

Keep the tracker open while playing Ironmon. A lost connection pauses the
attempt until the tracker reconnects.

To connect an optional naming app, open **Settings → Features → Game session
→ Nickname provider**. The [nickname provider guide](https://github.com/Nobbinobb/infinitefusion-hoenn-ironmon/blob/v0.12.0/docs/guides/NICKNAME_PROVIDER.md)
explains how to pair an app or build one yourself.

Since version 0.8.8, Ironmon includes a standalone installer and signed updates
inside the tracker.
Setup can install the game and Ironmon together, optionally download sprite sheets,
and create a desktop shortcut. The tracker checks for updates at startup and
provides a manual check in Settings. Updates verify release content and preserve
recovery information before replacing installed files.
Choose **Update** in the tracker to review the release notes and open the
standalone updater. On 0.10.1 or earlier, use the new signed Setup once and point
it at the existing game folder.
Setup defaults to the newest stable Ironmon release and its matching game revision.
Its download is named `Ironmon-Setup-win-x64.exe`. Advanced selection offers older
signed releases when their game revision and required downloads remain available.
Published test releases are labeled **Test release** and require explicit selection.
Older versioned Setup downloads always select latest. Use this versioned archive
with its matching game for a historical release without supported installer metadata.
The player package contains no maintainer generator, release-data generator,
audit, or private signing-key material.

Ironmon is released in two equivalent Windows x64 distributions. The standard
`Ironmon-v<version>-win-x64.zip` archive includes the .NET runtime. The smaller
archive whose name ends in `win-x64-runtime-required` requires the Windows x64
.NET runtime matching the release. Both archives contain the same game scripts
and tracker features; install only one of them.

See the included `INSTALLATION.md` for complete installation, compatibility,
diagnostics, and removal instructions. Releases that include the standalone Setup
download also support installation without a preinstalled game or system Git.
Their tracker announces available updates at startup and offers a manual check
in Settings. Setup can be discarded after installation; updates continue inside
the tracker.

Ironmon's original source code and documentation are licensed under the MIT
License in `LICENSE`. Third-party components retain their own terms; see
`THIRD_PARTY_NOTICES.md` and `OPEN-SANS-LICENSE.txt`.
