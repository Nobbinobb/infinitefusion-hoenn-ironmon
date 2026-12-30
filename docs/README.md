# Ironmon documentation

## Players

- [Full feature list](FEATURES.md): detailed gameplay, tracker, controls, and
  convenience features.
- [Mechanics manual](IRONMON_MECHANICS.html): the current rules and tracker behavior.
  Open it directly in a browser; no server is required.
- [Installation](guides/INSTALLATION.md): installation, updates, recovery, and removal.
- [Configuration](guides/CONFIGURATION.md): run settings, controls, and reset behavior.
- [Release notes](releases/): version-specific changes.

## Development and releases

- [Build a nickname provider](guides/NICKNAME_PROVIDER.md) with a working Python example, handshake test vector, JSON messages and single and double rerolls.
- [Development](guides/DEVELOPMENT.md): source workflow, builds, runtime validation,
  and diagnostic access.
- [Sprite validation](guides/SPRITE_VALIDATION.md): refreshing and validating sprite inputs.
- [Release automation](RELEASE_AUTOMATION.md): PR checks, release publication,
  input refreshes, and workflow recovery.
- [Updater release production](guides/UPDATER_RELEASES.md): packaging, metadata,
  history, and signing.
- [Updater acceptance and recovery](guides/UPDATER_ACCEPTANCE.md): local and
  clean-Windows checks, plus independent recovery.
- [Tools index](../tools/README.md): build, generation, and validation commands.
- [Tracker workspace](../tracker/README.md): project layout and .NET commands.

`DISTRIBUTION_README.md` is the player README copied into release archives.
Generated audit reports under ignored `audits/generated/` are build evidence,
not maintained guides. Their generators are listed in the tools index.

## Recent releases

- [0.12.0 test release](releases/RELEASE_NOTES_0.12.0.md) refines the redesigned tracker, adds per-target move details and shows installation progress in Setup.
- [0.11.0](releases/RELEASE_NOTES_0.11.0.md) introduces Experimental Doubles and a new fusion generator. Start a new save and back up old runs before upgrading from earlier versions.
- [0.10.2](releases/RELEASE_NOTES_0.10.2.md) updates Hoenn and .NET.
- [0.10.1](releases/RELEASE_NOTES_0.10.1.md): smoother speed-up, responsive preparation, adjusted fusion stats, and battle fixes.
- [0.10.0](releases/RELEASE_NOTES_0.10.0.md): fusion generation, wardrobe, achievements, and a native achievement overlay.
- [0.8.15](releases/RELEASE_NOTES_0.8.15.md): progress stays visible while update details scroll.
- [0.8.14](releases/RELEASE_NOTES_0.8.14.md): fresh startup checks, update version selection, and automatic updater closure.
- [0.8.13](releases/RELEASE_NOTES_0.8.13.md): stable Setup filename and verified historical version selection.
- [0.8.12](releases/RELEASE_NOTES_0.8.12.md): player-file preservation and installation recognition fixes.
