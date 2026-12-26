# Ironmon 0.12.0

This Windows x64 test release brings a redesigned tracker and Setup to
Pokémon Infinite Fusion 2: Hoenn 1.3.4 (engine 6.9.1). We may replace the
downloads during testing without changing the displayed version.

## Changes in this test build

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
- **For a fresh installation or an upgrade from 0.10.2 or earlier**, download
  `Ironmon-Setup-win-x64.exe`. Expand **Ironmon version** on the first screen
  and choose **0.12.0 (Test release)**. Setup defaults to the stable release.
- **For a manual installation**, use one complete ZIP. The standard ZIP
  includes the runtime. The smaller runtime-required ZIP needs the
  [Windows x64 .NET 11 Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/11.0#runtime-11.0.0).
- **For a replacement build of 0.12.0**, download the latest Setup and
  select 0.12.0 again, or reinstall the complete matching ZIP. Automatic
  tracker updates require a higher display version.
