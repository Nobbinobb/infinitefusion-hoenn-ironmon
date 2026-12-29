# Ironmon configuration

Use the menu on the tracker start screen to open **Settings**, **Run history**
or **Achievements** while the game is closed. The
[mechanics manual](../IRONMON_MECHANICS.html) explains how the rules affect gameplay.

## Start or continue a run

Choose **Play** to open the run menu and launch Infinite Fusion. A game
started this way waits on the Ironmon screen for your selection. Complete
any first-run prompts in the game window. If the game is already running,
the tracker reuses it. Return to the game's title screen or main menu before
switching runs.

If you see **Last known save**, you can choose **Continue** immediately.
Choose **Cancel** to withdraw the request while the tracker waits for the
game. When the game is ready, the tracker checks that the selected file still
matches the preview before loading it. If the file changed or disappeared,
review the refreshed list and choose again. Without a cached preview, the
tracker waits for the game's save list.

If the game fails to open, choose **Retry game launch**. After a retry, choose
**Continue** again to load a save. If the Ironmon screen in the game cannot
connect to the tracker, press **Back** there to open the usual title screen.

Choose **New run** to create a save. While the game is starting you can set up
your rules first. Once the game is ready, the wizard can start with file selection.

- **Save** lets you select **File A–H**. Replacing an occupied normal or
  Ironmon file requires separate confirmation. The game keeps its usual backup.
- **Rules** lets you choose a profile or set the rules below.
- **Review** shows the file and rules before you start.

Loading an Ironmon save through the game's own menus also requires a compatible
connected tracker.

## Saved run rules

| Setting | Choices | Default |
| --- | --- | --- |
| Wild Pokémon | Mixed; Custom fusions only; Normal only | Mixed |
| Trainer Pokémon | Mixed; Custom fusions only; Normal only | Mixed |
| Unfusion | Random component; Player choice | Random component |

Wild and trainer policies are independent. **Random component** commits the
unfusion before revealing the seed-derived component you keep. **Player choice**
shows the two component identities and lets you choose without opening their
summaries. See the [pivot rules](../IRONMON_MECHANICS.html#pivot-system).

Profiles are reusable tracker-local templates. Save a new name to keep another
profile, or reuse a name to update it. Starting a run copies its rules into the
save; later profile edits do not change existing runs. F7 and automatic resets
retain those rules and generate a fresh seed.

## Tracker preferences

Changes in Settings are saved locally and apply automatically. They are separate
from saved run rules and shared seed identities.

**Game session**

- **Automatic reset after a loss:** on by default and changeable during play.
  A loss or draw is archived, then reset after battle and map-event cleanup.
  Wins never reset automatically. A failed reset leaves the completed run locked
  and shows an error rather than silently starting another attempt.

Closing the tracker leaves the game open. Active Ironmon play pauses until
reconnection. After closing the game, choose **Play** again to reopen it.

**Starter selection**

- **Autoselect starter:** reveals all three starters and selects the Random Pick,
  or offers a choice when favorites qualify.
- **Maximum starter BST:** an inclusive limit for manual and automatic selection;
  leave it empty for no limit. Autoselect resets when no starter qualifies, and
  those attempts still count.
- **Favorite Clause:** manage your favorite normal species. A fusion qualifies
  when either component is a favorite.

**Evolution graph** controls expansion depth and maximum nodes per row.
**Custom sprite library** reviews and downloads missing or changed sprite sheets;
keep the game closed during synchronization. See [installation](INSTALLATION.md).

## Controls

Under **Settings > Controls**, choose Keyboard or a controller profile, then
select an action's binding. Press and release the desired key, button or
combination and choose **Use binding**. Each action has two binding slots.
**Clear binding** removes one; **Restore profile defaults** resets the selected
profile. Review any displayed conflict warnings before using the bindings.

## Shared seeds

Use the separate **Seeded runs** header action to export or import tokens. Import
requires an active Ironmon attempt and confirmation before replacing it. F7 and
automatic resets generate fresh seeds rather than replaying an imported seed.
See [sharing a seeded run](INSTALLATION.md#share-a-seeded-run).
