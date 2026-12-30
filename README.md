# Ironmon for Pokémon Infinite Fusion 2

Ironmon is a seeded, fusion-aware challenge mode for **Pokémon Infinite Fusion
2: Hoenn**, with Singles, Experimental Doubles and a companion tracker.

> [!IMPORTANT]
> The [Ironmon 0.12.0 test release](docs/releases/RELEASE_NOTES_0.12.0.md)
> targets **Pokémon Infinite Fusion 2: Hoenn 1.3.4** (engine 6.9.1).
> Finish your active run before updating from Hoenn 1.3.2.
> The tracker requires Windows x64. To try this build, expand **Ironmon version**
> in Setup and select **0.12.0 (Test release)**. Setup defaults to the latest stable release.

This README describes the current source tree. Published downloads may contain
fewer features; see the [release notes](docs/releases/) for each version.

> [!WARNING]
> **Upgrading from before 0.11.0 requires a new save.** On its first launch the
> updated tracker clears the legacy Run Archive. Gameplay collection records, achievements
> and settings carry forward. Earlier Ironmon saves, starter checkpoints, seed
> tokens and history exports cannot be opened with the new generator. To revisit an earlier run,
> keep its matching game and tracker and back up their data **before launching
> the update**.
> [0.11.0 release notes, including Experimental Doubles](docs/releases/RELEASE_NOTES_0.11.0.md)

The current Alpha challenge ends after defeating Wattson in his normal Hoenn
Gym battle.

## Features

- Shareable seeded runs with randomized Pokémon, abilities, stats, moves,
  evolutions, and items.
- Fusion-aware encounters, concealed pivot choices, and fast challenge resets.
- A companion tracker with live battle information, world and Pokémon lookup,
  run history, and persistent achievements.
- Configurable keyboard and controller controls, speed profiles, and battle
  item shortcuts.
- A shared cosmetic wardrobe with unlockable appearances.

## AI usage disclosure

**Ironmon contains AI-generated code and AI-generated assets.** AI tools have
been used to generate and modify code and create mod artwork, including
achievement icons and detail artwork.

Existing credits for Pokémon Infinite Fusion, community sprites, and
third-party components remain in place.

## Tracker required

Open **Ironmon Tracker**, then choose **Play** to start Infinite Fusion and
open the run menu. You can choose **Continue** as soon as a saved run appears.
The tracker checks the selected file against the game before loading it.
Choose **New run** to set up a fresh attempt.

The start screen menu gives you access to **Settings** and **Run history**
with the game closed. Keep the tracker connected during Ironmon play. If the
connection drops, your attempt pauses until the tracker reconnects. Ordinary
non-Ironmon play remains available without the tracker.

## Download

Get Setup or browse version-specific ZIP downloads on the
[Get started](https://nobbinobb.github.io/infinitefusion-hoenn-ironmon/get-started/).
Setup defaults to the [latest stable release](https://github.com/Nobbinobb/infinitefusion-hoenn-ironmon/releases/latest)
and lets you choose another supported version under **Advanced**.
Choose **one** download:

| Package | Use |
| --- | --- |
| `Ironmon-Setup-win-x64.exe` | Recommended. Downloads and installs the game and Ironmon, or updates a supported existing installation. |
| `Ironmon-vX.Y.Z-win-x64.zip` | Manual installation into an existing game folder; includes the required .NET runtime. |
| `Ironmon-vX.Y.Z-win-x64-runtime-required.zip` | Smaller manual package. Install the Windows x64 .NET Runtime listed in that release's notes. |

New builds use .NET 11. Install the [.NET 11 Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/11.0#runtime-11.0.0)
before updating a runtime-required installation to one of these builds. The
Ironmon 0.10.0 and 0.10.1 runtime-required packages use .NET 10.

## Installation

### Recommended: use the installer

1. Download and open `Ironmon-Setup-win-x64.exe`.
2. Choose an installation folder or a supported existing game folder. Back up
   existing saves before making changes.
3. Optionally select sprite-sheet downloads and a desktop tracker shortcut.
   Keep **Runtime included** unless the required .NET Runtime is
   already installed.
4. Save and close any running game, review the installation, then choose
   **Install**.
5. Open **Ironmon Tracker** when Setup finishes, then use **Play** to create or
   continue a run.

Setup does not require Git and offers to install WebView2 when needed.
Advanced options can select an available older Ironmon release with its
matching game revision. Sprite sheets can also be downloaded later from
**Settings > General > Custom sprite library**.

### Manual installation

1. Install the supported Pokémon Infinite Fusion 2 version, close the game,
   and back up existing saves.
2. Extract one complete Ironmon ZIP into the folder containing
   `InfiniteFusion2.exe`. Merge the `Data` folders and keep the supplied tracker
   and scripts together.
3. Open `Ironmon Tracker/Ironmon Tracker.exe`, then use **Play** to create or
   continue an Ironmon run.

Use matching Ironmon and game versions. See the
[installation guide](docs/guides/INSTALLATION.md) for compatibility, older
releases, recovery, and troubleshooting.

## Updating

The tracker checks for updates at startup. Choose **Update** when offered, or
use **Check for updates** beside the Settings heading. The tracker shows the
release notes and opens the standalone updater for review and installation.

Save your game before applying an update. If the update requires a finished
Ironmon run, complete that run first; closing the game does not finish it.
If you are on 0.10.1 or earlier, download the new Setup once and point it at
your existing game folder. Future updates start from the tracker.

## Documentation

- [Full feature list](docs/FEATURES.md): detailed gameplay and tracker features.
- [Mechanics manual](docs/IRONMON_MECHANICS.html): complete gameplay rules and tracker features.
- [Configuration guide](docs/guides/CONFIGURATION.md): run settings and controls.
- [Nickname provider guide](docs/guides/NICKNAME_PROVIDER.md) covers pairing your own app, the JSON protocol and a working Python example.
- [Installation guide](docs/guides/INSTALLATION.md): setup, updates, and troubleshooting.
- [Development guide](docs/guides/DEVELOPMENT.md): source builds and validation.
- [Release notes](docs/releases/): changes included in each release.
- [Documentation index](docs/README.md): all guides and maintainer references.

## License

Ironmon's original source code and documentation use the [MIT License](LICENSE).
Third-party components retain their respective licenses; see
[Third-Party Notices](THIRD_PARTY_NOTICES.md).

## Disclaimer

Ironmon is an independent, unofficial add-on and is not affiliated with or
endorsed by The Pokémon Company, Nintendo, Game Freak, Creatures Inc., or the
Pokémon Infinite Fusion project. Pokémon and related properties belong to
their respective owners. This repository does not distribute the base game
or its proprietary assets.
