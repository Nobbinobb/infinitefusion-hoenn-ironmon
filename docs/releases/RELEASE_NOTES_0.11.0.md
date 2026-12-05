# Ironmon 0.11.0

> [!WARNING]
> **Start a new Ironmon save. The updated tracker clears the old Run Archive on first launch.**
> The cutoff applies to the first build carrying fusion generator 3, including
> test builds. Runs from 0.10.2 and earlier, their starter checkpoints,
> seed tokens and exported history require their original game and tracker. If you want to
> revisit them, keep that installation. Close the game and tracker, then back
> up the game saves and the entire `%LOCALAPPDATA%\IronmonTracker` folder
> before opening the update. Separate game installs share this tracker folder.

**Ironmon 0.11.0 is a mutable test prerelease** for **Pokémon Infinite Fusion
2: Hoenn 1.3.2** (engine 6.9.1). Testing is still in progress. Its downloads may be
replaced while the displayed version stays the same.

## Installing or refreshing the test build

- **For a fresh install or an upgrade from 0.10.2 or earlier**, run signed
  Setup from the 0.11.0 release. Under **Advanced**, select **0.11.0 (Test
  release)**. The 0.10.2 tracker only discovers standalone updaters marked as
  prereleases, and the standalone updater is now stable.
- **For a replacement build of 0.11.0**, download the refreshed Setup and
  select 0.11.0 again, or reinstall the complete matching ZIP. The tracker
  offers automatic updates when the display version increases.
- This build uses stable standalone updaters by default. To try a newer
  prerelease of the updater itself, enable **Settings → Updates → Use test
  updater builds**. **Include test releases** controls game and tracker builds.
  Standalone updater 1.0.1 omits the sprite sheet and desktop shortcut options
  from tracker-launched update reviews.
- Both Windows packages require an x64 CPU supported by .NET 11.
  **Runtime included** bundles .NET. For **Runtime required**, install the
  Windows x64 .NET 11 Runtime. [Download the .NET 11 Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/11.0#runtime-11.0.0)

## Latest test build

- New runs use a trainer level ramp through Route 102. The lab rival is Lv. 6,
  and Allen brings one Lv. 4 and one Lv. 6 Pokémon. Grass encounters on
  Routes 101, 103, 102, and 104 South and in Petalburg Woods roll within
  Lv. 5–8. The tracker shows the levels for the selected run’s generation
  profile, including when browsing saved runs.
- The tracker handles reverse-fusion recipes that previously failed to
  allocate, and checks for cancellation during long pairing repairs.
- Doom Desire and Future Sight can resolve while a Pokémon is locked into
  another move.
- The starter rescue and first rival losses return safely to starter selection,
  including after replaying an archived seed. Singles prepares the next attempt's
  fusion recipes during the opening menus to shorten the reset.
- Seed imports and failed-reset recovery use the correct saved or installed
  generation profile, so changes to local sprite files do not affect replay.
- Gameplay Options now defaults **Overworld Encounters** to **Off** and
  **Speed Up** to **Toggle** for new settings.
- The tracker shows Hidden Power's calculated power and type and credits custom
  fusion art in the enlarged sprite viewer when the local credit is available.
- Battle status labels sit below the HP bars in Singles and Doubles.

## Experimental Doubles

Choose **Run format → Experimental Doubles** when starting a new Ironmon run
to play with two Pokémon. Singles remains the default. Seed exports record the
format so another player can replay the same pairings. A supported Singles
checkpoint can start a Doubles seed, and a Doubles checkpoint can start a
Singles seed.

- **Starters and partners.** Open a starter ball to see the starter in the
  game and both Pokémon with their base stat totals (BSTs) on the tracker.
  You receive both before Birch’s rescue. Catching either member of a pair
  gives you the other. Each seed pairs normal species with normal species and
  eligible fusions with fusions. It first tries to pair everyone within 40 BST
  with no shared types, then widens to 70. If that still leaves a species
  without a partner, it retries from 40, allowing one shared type between
  different type sets, and widens as needed. Evolution stage plays no part.
- **Battles.** Both runners enter ordinary wild battles. Most are 2v1,
  including Birch’s rescue. Naturally occurring groups can be 2v2 or 2v3.
  Ordinary trainer battles use two active slots. Trainers keep their
  randomized teams, and an eligible trainer with a lone Pokémon gets its
  partner at the scaled battle level with its own moves for that level.
  Trainer lookup shows the partner’s equipped moves in slot order when revealed,
  including when you open an archived run while playing a different seed.
  Scripted fights that require one entrant, including the grunt fights with
  Simon, Cedric and Vic, keep their single opponent in battle and in lookup.
  In a Type Expert exhibition, the eligible runner can enter while its partner
  stays in reserve.
- **Fainting.** If one runner faints, the survivor gives it half its remaining
  HP after battle, rounded down and capped at the recipient’s maximum. At
  1 HP, the survivor keeps its point and its partner comes back with 1 HP.
  Losing both ends the attempt, even if an NPC ally can still battle.
- **Catches and pivots.** Choose which runner to swap for a catch. You can
  also fuse an unfused catch with either eligible runner. The runner supplies
  the body and the catch supplies the head. Caught fusions keep their usual
  reversal and unfusion options. You make the pivot decision on the field
  after the battle. The result takes the chosen slot and brings its partner
  into the other. With **Prompt Nicknames** enabled, you can name both
  runners after Birch’s rescue and after a pivot.
- **Evolution.** The game checks the runners in party order. Cancel the first
  evolution and the second runner can still evolve. Accept one and its new
  partner replaces the other runner, ending evolution for that battle. The
  replacement gets the higher of the evolved runner’s and outgoing partner’s
  levels. It comes with its own moves and carries over the outgoing partner’s
  held item, status and proportion of HP.
- **Adaptive Machines (AMs).** Each Doubles run starts with five seeded sets
  of four moves. After choosing your starter, browse them under
  **Player → AM Sets**. Before claiming the Woods reward, you can replace one
  set after a pivot with the outgoing partner’s current moves in slot order.
  A partner with three moves creates a three-move set. Highlight a set in the
  game or tracker to preview it in both, then confirm in the game. Closing the
  replacement menu returns the tracker to the Player card.
- **Petalburg Woods reward.** After handing over the randomized story item,
  the Devon employee lets you choose one set and gives you one AM per move in
  it. Choosing a set returns the tracker to the Player card, hides the live
  AM Sets button, and ends replacement offers for the rest of the run. Find
  AMs alongside TMs and HMs in **Bag → Machines**, or filter to **AM**.
  Select a machine to see which runner can learn its move. Compatibility is
  fixed for the seed, with a 75% chance for a matching type and 50% otherwise,
  subject to move restrictions. Teaching a move uses one AM. Cancelling keeps it.

### Following both Pokémon in the tracker

- Press the **Player** or **Enemy** shortcut again to cycle through that
  side’s Pokémon. The player selector shows each runner’s portrait, level
  and HP. Move effectiveness icons show the matchup against each target
  in the same left-to-right order as the battle screen, including in
  multi-Pokémon fights in Singles. Open a move for the target names and
  matchup labels. Select a portrait to inspect the Pokémon and its fusion
  components. Either runner can use the quick item menu. Throwing a Poké
  Ball uses the team’s turn.
- In **Type coverage**, select **Both Pokémon** to combine their damaging
  move types. With the relevant lookup access, **Partner on catch** shows
  whom a catch brings along. Search results, Pokémon details and the evolution
  graph mark species obtainable **Via partner only**. Follow **Obtain through
  partner** to open that partner’s graph in the same window. The graph keeps
  the focused Pokémon in place as more branches load. Use **Via partner
  only** in the graph footer to cycle through matching Pokémon already loaded.
- Run history shows each runner’s pivots and evolutions separately. Late
  history records sync on reconnect and refresh the archived list.
  **Archive → Summary → AM Sets** shows the starting and final sets, swaps
  newest first, and the Woods reward. The **AM** tab in Pokémon lookup and
  the archive lists that species’ compatible moves. Search by AM number,
  move, type, or damage category, including
  **physical**, **special**, and **status**. With diagnostic access, select
  either runner to heal it, change its level or replace it.
- Background lookup finishes sooner in Singles and Doubles. The tracker now
  checks wild fusion recipes and their unfusion materials together, and the
  game builds the route descriptions when you view them. Opening lookup
  during Birch’s rescue or the rival fight can complete a large calculation.
  Graph requests wait until an encounter transition finishes.
  You can also open an archive from the title screen and then start or reset
  a run without getting stuck waiting for the collection journal.

## Battle controls and lookup

- Heavy Slam, Heat Crash, Low Kick, and Grass Knot show one power value
  for the active target based on visible weight information. In Doubles
  with multiple opponents, they show **`???`** until you highlight a target.
- In the fight menu, press **R** on a keyboard or **Select / Back** on a
  controller to mark a move. Highlight its new slot and confirm to swap, or
  cancel to clear the selection. Reordering keeps you in the fight menu
  and costs no turn.
  You can rebind **Reorder battle moves** in the tracker’s Battle controls.
- When you first meet May or Brendan, the naming screen now shows the
  rival’s own colors even if you dyed your outfit or changed your hair.
- Wild Pokémon get their starting moves at their final Ironmon level.
  Standard and visible overworld encounters of the same species and level
  start with the same moves. Touching a visible Pokémon keeps the moves it
  received when it spawned.
- Scripted trainer teams, including the rival and Wally, now select their
  randomized moves at their final battle level, just like regular trainers.
  Trainer lookup shows those moves in battle slot order. Archives also
  resolve fusion species written with a slash in the original trainer data
  before applying the run’s randomization. Previewing the rival’s future
  team leaves the player’s saved fusion discoveries untouched.
- In **Lookup → Encounters**, expand a discovered Pokémon to see its starting
  moves. Choose a level when the moves differ. Each set shows up to four
  moves in battle slot order. In ordinary play, each unseen ability is marked
  **Unrevealed** until you observe it on that species. Catching and keeping a
  wild pair in Doubles unlocks its partner preview. The catch partner learns
  its own moves at the scaled catch level. The archive shows that run’s
  partner, moves and possible abilities even while a different seed is loaded.
  The arrow beside either Pokémon opens its details.
- The stat table and both bar views now use the same **H** and **B** markers
  for fusion head and body. In **IVs**, open **?** for the range. The selector
  appears when you have records for multiple individuals of that species.
- If an unfused Pokémon’s selected alternate sprite is blank, the starter
  preview, battle and tracker fall back to its main sprite.

## Why the run format changes

Earlier generators chose each material pair's result independently. Several
pairs could select the same fusion while another fusion could appear as a
starter, encounter or evolution without any ingredients that produced it.
Caught unfusion could also return the species shown in the sprite instead of
materials that actually made the fusion. Replaying an old seed under the new
rules can give different encounters, evolution routes and materials. The
tracker removes old run recipes and their lookup caches. Reconnecting or
importing an old run cannot put it back in the Run Archive. Your gameplay
collection carries forward, including ownership records, recorded stats and
achievement progress. Pending collection events can still sync. Tracker
settings also carry forward.
Opening an older Ironmon save or its backup displays an explanation and
returns you to the load menu. The game leaves the files on disk. Ordinary
Hoenn saves can still be loaded.

## How fusion recipes work

1. Each seed builds a table for every ordered pair of normal Pokémon. Each
   resulting fusion keeps its own generated stats. The BST difference between
   the ingredients determines the target interval. The game rolls inside it
   and scores a fusion and its reverse by their combined distance from that
   roll. Close ingredients (within 40 BST) start with the stronger
   ingredient’s BST as the floor. A wider gap permits a weaker result. Both
   orientations must share a type with at least one ingredient.
2. The game ships seven precomputed lists of material pairs by BST difference
   (0–40, 41–100, 101–150, 151–200, 201–250, 251–300 and 301 or more). The
   0–40 group goes first. The seed shuffles the other six groups and the
   order within each group. On an exact BST score tie an unused
   playable result gets priority. The seed breaks any remaining ties.
3. If the closest result already has a recipe, the base chances to reuse it
   are 100%, 35%, 18%, 12%, 8%, 4% and 2%, in order of increasing BST gap.
   When a group seeks an unused alternative, its second search can widen the
   interval by five BST and raises the reuse chance by 20 percentage points.
   If there is no legal alternative, the original pick stands.
4. Reversing two different ingredients yields the paired reverse fusion.
   With identical ingredients there is only one playable order, so the
   generator also checks that a real recipe supplies the reverse. An extra
   pass lets two ingredients at or below 300 BST roll from the stronger
   ingredient's BST through 400, provided the displaced results retain
   another recipe. At the high extreme, when both ingredients have at least
   650 BST, the generator can use a 600-BST floor if the ordinary bands
   cannot supply a legal reverse pair.
5. Only fusions with playable recipes can enter a run as starters, encounters,
   trainer Pokémon, doubles partners or evolution results. A fusion can still
   appear in lookup as unobtainable for that seed and have a recipe in another.
   Unfusing a catch uses the playable material pair that needed the least
   BST widening. The ordered material IDs break ties, so the same fusion
   uses the same pair throughout the run. The run's unfusion setting decides
   which ingredient the player keeps. The displayed components still
   determine the fusion's appearance and generated stats.

Fusion lookup checks whether you can acquire the head while holding a body
with its transformation action available. Unfusion spends that action for the
retained Pokémon and, in Experimental Doubles, its partner. They can still
evolve, and a replacement partner inherits the spent action. A fresh catch of
the same species can fuse. Search, Pokémon details and the evolution graph
use these rules when marking a fusion obtainable.

## Gameplay corrections in Singles and Doubles

- A fusion keeps the selected runner’s remaining HP percentage, with at least
  1 HP for a living runner. Either shiny ingredient makes the result shiny.
  The result’s Pokédex entry and inherited moves belong to the completed pivot.
- The Party, PC and Bag enforce Ironmon’s splicer and reverser restrictions.
- When a trainer’s Pokémon changes species during randomization, its authored
  level determines battle scaling and the moves it enters battle with.
- A chance fusion from a standard wild encounter now enters battle as the
  species rolled for that encounter. Area lookup also includes fusions between
  two visible overworld spawns of the same species.
- Nincada-style evolution produces one randomized result and keeps the Poké
  Ball. Lookup and the evolution graph count the remaining ways to obtain
  the species that previously appeared as a bonus. In Doubles, the usual
  partner replacement still happens.
- If a species has no legal evolution assignment, lookup leaves its outgoing
  routes empty and continues calculating the rest of the run.
- Alternate forms with their own species IDs are separate Pokémon in Ironmon. Relic Song
  remains a battle move and cannot be used to switch forms in the overworld.

## Loading, resets and updates

- Continuing a Doubles save at the starter bag prepares its partners during
  the load screen. During play, idle time before the bag and in the opening
  battle menus helps prepare the next reset. A manual reset or opening loss
  returns you to the starter map sooner. If you open the bag while partners
  are still being prepared, you can back out and reopen it.
- If you restart the tracker during the opening sequence, the game stays
  paused while it prepares any missing recipes for the rival’s lab fusion.
  Both windows show **Preparing fusion recipes** during that step. Early
  resets retain the starter choices and the rival’s lab decision so the
  archive can reconstruct its team when you open the preview.
- **Settings → Updates** shows the running tracker and local Hoenn versions
  even when you start the tracker from Visual Studio. You can check for a
  release there and open the installed tracker to apply it.
- The new **Get started** page brings Setup, installation instructions,
  controls, manual ZIPs and each version’s release notes together. Expand
  a version under **Manual ZIP downloads** to check its save compatibility
  before you install it. [Ironmon Get started](https://ironmon-infinitefusion.com/get-started/)
