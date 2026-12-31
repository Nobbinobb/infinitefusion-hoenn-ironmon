# Ironmon 0.12.0

This Windows x64 test release brings a redesigned tracker and Setup to
Pokémon Infinite Fusion 2: Hoenn 1.3.4 (engine 6.9.1). We may replace the
downloads during testing without changing the displayed version.

**Upgrading from 0.12.0 build 35 or earlier?** Back up your saves, close the game and tracker,
then [download the current Setup](https://github.com/Nobbinobb/infinitefusion-hoenn-ironmon/releases/download/v0.12.0/Ironmon-Setup-win-x64.exe).
Choose your existing game folder, expand **Ironmon version**, select
**0.12.0 (Test release)** again and review the changes. Setup keeps your
package type. This one-time manual update adds support for future test builds
with the same version number.

## Changes in this test build

- Background preparation gets more work done between battles.
- Automatic resets after a loss skip the remaining story scene, including the
  second rival's dialogue in Rustboro. The archive builds future rival and
  Wally teams when you look them up.
- The move counter tracks how far your current species has progressed through
  its level-up moves, including starting levels and moves you declined.

## Earlier changes in 0.12.0

- With **Include test releases** enabled, the tracker now offers newer signed
  builds of the same version and shows both build numbers before you update.
  **Use test updater builds** remains optional.
- If **Continue** fails, dismiss the error in the game to return to Ironmon
  standby. Retry the save or choose a different run in the tracker. If the
  tracker disconnected, the game waits for it to reconnect.
- Connect an optional nickname app under **Settings → Features → Game session
  → Nickname provider**. Choose what to share, review or automatically apply
  suggestions, and save corrections. In Doubles you can reroll either name
  or the pair. The [nickname provider guide](https://github.com/Nobbinobb/infinitefusion-hoenn-ironmon/blob/v0.12.0/docs/guides/NICKNAME_PROVIDER.md)
  includes a working example for anyone building an app.
- Customize nickname controls for keyboard, Xbox and PlayStation. Type names
  directly with the keyboard while editing. General, Controls, Speed and
  Maintenance now use more compact spacing.

## Earlier improvements in 0.12.0

- Open the tracker to browse **Run history**, **Achievements** or **Settings**
  with the game closed. Choose **Play** to launch the game and open the run
  menu. Tracker launches skip the intro after any first-run prompts.
- Choose **Continue** as soon as your saved run appears, or set up rules
  for a **New run** while the game starts. Before loading a save, the
  tracker checks that the file still matches the preview you selected.
- Trainer battles show which party slots are healthy, damaged or defeated
  without revealing the identities of Pokémon waiting to enter battle.
- In **Lookup**, amber marks explain when getting a Pokémon requires
  fusion, reversal or unfusion. The **Evolutions** tab lets you follow
  known paths back to the previous stage. Selected paths stay visible
  above the rest of the graph.

- The tracker has clearer headings, revised icons and more room for names
  and numbers across run setup, battle cards, the bag, Lookup, Run history
  and Settings. Dialogs and navigation use more consistent spacing.
- In Experimental Doubles, open **Grass Knot**, **Low Kick**, **Heat Crash**
  or **Heavy Slam** to compare power and weight in kilograms for each visible
  target. The preview keeps hidden abilities and held items private.
- In **Lookup → Type Coverage**, select a row to see how its percentage
  is calculated. For mixed trainer encounters, the tracker averages the
  percentages for normal Pokémon and custom fusions because the game picks
  each pool half the time.
- Wardrobe thumbnails show hairstyles without hats and each accessory on
  its own. Your equipped look stays the same.
- Setup shows each installation step and keeps one overall progress bar.
  The [Get Started guide](https://ironmon-infinitefusion.com/get-started/)
  has separate control diagrams for keyboard, Xbox and PlayStation.

## Other changes since 0.11.0

- The tracker has new layouts for starting and continuing runs, comparing
  your Pokémon with opponents, choosing items, browsing encounters and
  reviewing past runs. The wardrobe and settings use the same design.
- Player and Enemy show battle stages alongside the fusion stats. In Doubles,
  switch between opponents to see each one's observed PP. The Defense view
  sorts attacks by maximum damage and lets you change the display unit.
- Optional **Encounter controls** are off by default. Enable them under
  **Settings → Features → Game session**. In **Lookup → Encounters**, you can
  favor or exclude Pokémon you have seen in the current run. Sightings made
  before installing this build need to be recorded again.
- Setup shows the destination, package type and version before installation.
  The [Get Started page](https://ironmon-infinitefusion.com/get-started/)
  puts installation steps beside the controls and lets you filter ZIPs by
  the version of Hoenn you have installed.

## Before updating

**Finish your active run before updating from Hoenn 1.3.2.** Setup and the
updater install the matching game version. For manual ZIP installs, use
Hoenn 1.3.4.

Back up your game saves and `%LOCALAPPDATA%\IronmonTracker`. This release
keeps the run format introduced in 0.11.0. If you are upgrading from 0.10.2
or earlier, start a new Ironmon save. The first launch clears the legacy
Run Archive. Keep the old installation and backups to revisit those runs.

## How to test

- **From 0.11.0**, enable **Include test releases** in the tracker and check
  for updates. To try the redesigned standalone updater as well, enable
  **Use test updater builds** under **Settings → Updates** before starting
  the update. These two settings are independent.
- **For later builds of 0.12.0**, keep **Include test releases** enabled.
  The tracker now shows both build numbers when a newer signed test build
  supports your game. If your tracker predates this change, use the latest
  Setup once and select **0.12.0 (Test release)** again.
- **For a fresh installation or an upgrade from 0.10.2 or earlier**, download
  `Ironmon-Setup-win-x64.exe`. Expand **Ironmon version** on the first screen
  and choose **0.12.0 (Test release)**. Setup defaults to the stable release.
- **For a manual installation**, use one complete ZIP. The standard ZIP
  includes the runtime. The smaller runtime-required ZIP needs the
  [Windows x64 .NET 11 Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/11.0#runtime-11.0.0).
- **For a manual refresh of 0.12.0**, reinstall the complete matching ZIP.
