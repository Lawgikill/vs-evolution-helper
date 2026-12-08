<p align="center"><img src="src/App/Assets/app.png" width="96" alt=""></p>

<h1 align="center">VS Evolution Helper</h1>

<p align="center">Keeps track of evolutions in <b>Vampire Survivors</b> for you: what your build can still turn into, and which level-up choice gets you there.</p>

---

## What you get

- **On every level-up card in the game**, a line for each evolution that choice moves forward, written like the companion's formulas with the game's item icons:
  - `Whip 5/8 + Hollow Heart = Bloody Tear`: the result is gold when this choice gives you every ingredient, so only leveling is left.
  - `Spinach + Fire Wand · max = Hellfire`: what's still missing (red, with `· max` if it must be maxed), what you have (green) and what needs levels (yellow).
  - Only evolutions whose other items can still show up in this run (unlocked, not banished or sealed, allowed for this stage and character, with a slot free for them).
  - **Leveling what you hold glows green**, brighter and faster the better the pick:
    - Brightest: the level moves an evolution forward and you hold every piece of it (`Whip 5/8 + Hollow Heart`).
    - Softer: it moves an evolution forward, but a piece is still missing (leveling Fire Wand without Spinach).
    - Faint: a weapon whose level moves no evolution forward (its partner is locked, say).
    - A new item glows brightest only when taking it makes an evolution ready for the next chest: Hollow Heart once your Whip is at level 8 (but not a new Fire Wand while you hold Spinach: it still needs 8 levels). The second half of a union glows brightest too: a new Phiera Der Tuphello while you hold Eight The Sparrow (Phieraggi), or Ebony Wings with Peachone (Vandalier). That needs the union's passive (Tiragisú for Phieraggi) to be able to come: held, lying on the stage, or else not locked or banished and with a passive slot free for it.
    - While passives lie on the stage, every new passive glows by what it can evolve into; while weapons do, every new weapon (stage pickups don't need a slot, so fill your slots now and pick those up on top): brightest when every other piece of an evolution is in your inventory or on the stage (a new Hollow Heart with Whip in hand), softer when a piece is still missing but there's a slot for it, faint when no evolution can come of it. Arma Dio doesn't count. This comes before the page rules below: with such a card on the page, they don't apply.
    - Other new items, and anything else, look as the game draws them: another level of a weapon you hold comes first, unless the new item is a priority pick.
    - When nothing on a level-up (or the Arma Dio / Candybox grid) is better than that, the first of these that anything on the page matches glows faintly, and only those: new weapons that can still evolve this run (Cross, with Clover); else new passives whose weapon you hold (a new Pummarola with Garlic in hand); else new passives whose weapon is lying on the stage (Empty Tome with a Shuriken on the floor); else, once your passive slots are full, every new weapon. Another level of a passive you hold never lights up this way, and Arma Dio doesn't count as a weapon. A piece lying on the stage counts as one you have: leveling Fire Wand with a Spinach on the stage glows brightest.
  - **Priority picks** light up: the card turns a pulsing gold with a ★ in its name and a "★ PRIORITY PICK" line. Mark items (say, Crown) as priority picks in the companion: on the **Priorities** tab, on the Live tab under **Priority picks**, or by right-clicking any item anywhere in the app. A stage can have a profile of its own (say, The Bone Zone): on that stage its picks replace your default ones, and the mod switches when the run starts, also when the companion is closed. **Sealed items** get a warning: when something you sealed in the Collection keeps you from a priority pick (Crown sealed, or Laurel sealed for Crimson Shroud), or is a character's starting weapon. The character selection screen adds a red line under the character's description, a run starts with a short SEALED note, and the companion shows a red banner and marks those picks in red. Marking an evolution lights up its ingredients until you've made it. Arma Dio (choose a passive you don't have yet) lights up too whenever such a passive would light up if it were offered, even one for a priority pick there's no slot left for ("★ PRIORITY PICK for Crown"). A priority passive you already hold doesn't count.
  - When a card's hints don't fit, the cards get a little taller if the level-up panel has room.
  - **Items lying on the stage**: a card offering one as a new item says "ON THIS STAGE: pick it up there instead". Picked up on the stage, it doesn't use one of your slots, so the level-up can go to something else. Another level of a weapon or passive you hold gets a warning too when the copies lying on the stage would max it anyway (Spinach 3/5 with 2 on the floor): each one picked up is a level, and once it's maxed the rest vanish, so that level-up would be lost. Copies count however far away they are. Priority picks are exempt from both.
  - **Slots you still need**: you can only carry so many weapons and passives (6 of each, usually). When the free slots are down to what your priority picks still need (say, the last weapon slot, and Gorgeous Moon still needs Pentagram), any other new weapon says "LAST WEAPON SLOT: keep it for Pentagram (Gorgeous Moon)". The same goes for what the weapons and passives you hold, and those lying on the stage, need to evolve: with 6 weapons and no passives, every passive slot is spoken for, so a passive that evolves none of your weapons says "6 PASSIVE SLOTS LEFT: keep them for Hollow Heart, Empty Tome, Bracer +3 more"; with an Armor on the stage, a weapon slot is kept for Runetracer (NO FUTURE). Priority picks come first, and an item lying on the stage counts as one you have. The second half of a union never gets this warning: the union makes the two weapons one, so its slot comes back. An evolution only counts for a choice when what it still misses fits in the slots left after taking it: with one weapon slot left, a new Eight The Sparrow (neither half of Phieraggi held) shows no formula and doesn't light up, and neither does Metaglio Left on your last passive slot while Metaglio Right is still missing. Once a priority pick can't be made anymore, its ingredients stop lighting up. That includes picks that need something this run can't give: Metaglio Left and Right, Silver Ring and Gold Ring never come on level-ups, only lying on some stages, so elsewhere Crimson Shroud and Infinite Corridor are out of reach and Laurel or Clock Lancet stop lighting up for them (the Live tab strikes the pick through and says why).
  - **Cards with a warning** are greyed out and pulse red, so the warning is the one thing that stays sharp.
  - **The Arma Dio / Candybox grid** gets the same treatment: each item shows what it evolves into (`= Bloody Tear`, gold when it completes the recipe) and is coloured the same way: priority picks gold, another level of what you hold green, and items with a warning greyed out and pulsing red. The companion's Live tab lists every option with its full formulas, best first (the grid points you there while the companion is open).
  - **The merchant's shop** ("Fancy a new vizard?") does too: each weapon or passive on sale shows its priority line, warnings and evolution formulas under its description, and is coloured like a level-up card. Eggs, relics and sold-out items are left alone, and every card is judged again after you buy something.
- **A minimap** in the top-right corner while you play: a small copy of the pause screen's map, once you have the map (the Milky Way Map relic). Press **M** to show or hide it; its **+** and **−** buttons zoom. Its size, opacity and zoom are on the companion's **Minimap** tab.
- **A quick pause**: press **P** (or the Pause key) to freeze the run where it is, without the pause screen; press it again to carry on. The companion's Live tab has a **Pause game** button that does the same.
- **A companion window** you can keep next to the game (or on a second monitor):
  - **Live**: your current build, every evolution you can still make with what you hold or what's lying on the stage, and what's missing, and the choices on screen with what each one is worth: level-ups, a "Weapon Found!" pickup, and the Arma Dio / Candybox grid. Each choice pulses in the same colours as in the game (gold, three greens, red), and the grid's choices are sorted best first. **On this stage** lists the weapons and passives lying around the stage, with which way and how far (in screens) they are and what each is worth. A level-up (or Arma Dio) choice that's lying on the stage is marked **ON STAGE · SKIP**, and one that would take a slot your priority picks or your build still need **LAST SLOT · SKIP** (or **SLOTS · SKIP**); both are greyed out with a pulsing red border. Your build shows how many slots you've used (`Weapons 5/6`), and a priority pick that can't be made anymore is struck through.
  - **Priorities**: your default priority picks and your stage profiles. A new profile starts as a copy of the default picks; on its stage the Live tab edits it and says which list is in use.
  - **Grimoire**: every evolution and union you can make with what you've unlocked, searchable and filterable by DLC (tick **Show locked** to see the rest). Click an item to see everything it's part of. The **Weapons** and **Passives** pills list the items themselves: the ones you've unlocked, each with what it evolves into (what you can make first).
  - **Unlocks**: starts on any character and any stage; pick a character and a stage (or press **Use last run** for the ones you last chose in the game) to see which of your remaining unlocks that run can work on, split into the ones that need that particular character or stage (the reason to pick it) and the ones any run can do. Further down: what needs another character or stage, and what needs something unlocked first (with what that is). At the top, what to play: with a stage picked, your characters ranked for that stage (pick Mad Forest to see who can work on the most there); with only a character picked, your stages ranked for them; with neither, the character + stage combinations of yours that can work on the most. Progress counts (enemies defeated, items found) come from your save, and rewards that open an evolution you can't make yet are marked. The search box finds an unlock by its reward, what to do or what it needs ("yellow sign" finds the relic and everything that needs it first), opens every section while you search, and says which matching unlocks you've already done.
  - **Banished**: what you banished on level-ups in your last runs, with the stage, character and when, so you can banish the same things again. While you play, this run's banishes show at the top and the ones you've banished again turn green. **Most banished** counts how often you banished each item over your last 5, 10, 20 or 50 runs. The mod keeps your last 50 runs, even when the companion isn't open.
  - **Minimap**: show or hide the in-game minimap and set its size, opacity and zoom with sliders.
  - The game's own item icons and names throughout. Hover any item to see what it does, in the game's words.
  - **Setup**: one button to install, update, disable or remove the mod.

Colours used everywhere: **green** = you have it, **yellow** = you have it but it needs more levels (e.g. `Whip 5/8`), **red** = you're missing it, **blue** = you're missing it but it's lying on this stage (pick it up there; a choice whose missing ingredients are all on the stage is marked **Stage**), **gold** = ready to evolve (open a chest).

All recipes are read from the game itself, so every DLC you own is included and they stay correct after game updates.

## Install (about 5 minutes, Steam on Windows)

1. **[Download VSEvolutionHelper.exe](https://github.com/Lawgikill/vs-evolution-helper/releases/latest/download/VSEvolutionHelper.exe)** and put it somewhere you'll find it again, like your Desktop.
2. Run it. The first time, Windows may say **"Windows protected your PC"** because the app isn't from a big publisher. Click **More info → Run anyway**.
3. On the **Setup** tab, click **Install**.
4. Click **▶ Play**. The very first start shows a black MelonLoader window for 1–3 minutes while it sets itself up. That's normal, and later starts are quick.

From then on, start Vampire Survivors however you like (from Steam is fine). The app opens next to the game by itself, without taking focus, and closes again when you quit the game. Both can be switched off on the Setup tab.

**Updates:** the app checks for a new version when it starts and every 2 hours while it's open. When it finds one, a popup shows what's new. Click **Update now**, or, if you're in the middle of a run, **Update when I close the game**. To skip the popup and always update right away, tick **Install updates without asking** on the Setup tab.

## If something goes wrong

- **The game won't start after a game update:** open the app, go to **Setup**, click **Disable mod**. The game then starts normally, and you can enable the mod again once an update arrives.
- **To remove everything:** **Setup → Uninstall**. Your saves are never touched.
- The **Troubleshooting log** at the bottom of Setup shows what the app did.

## How it works

- **The mod** (`EvolutionHelper.dll`) runs inside the game through [MelonLoader](https://github.com/LavaGang/MelonLoader). It reads the game's weapon data, adds hints to the level-up cards, and sends your current build to the companion over a local connection on your PC. Nothing is sent over the internet.
- **The app** (`VSEvolutionHelper.exe`) installs and updates MelonLoader and the mod from this repository's [releases](https://github.com/Lawgikill/vs-evolution-helper/releases), and shows the companion window.
- **About MelonLoader:** the latest official release (0.7.3) crashes current Vampire Survivors at startup ([LavaGang/MelonLoader#1159](https://github.com/LavaGang/MelonLoader/issues/1159)), so the app installs MelonLoader's development build 0.7.4-ci.2682, which works. It will switch to an official release once one includes the fix. MelonLoader is Apache-2.0 licensed; its license is included in the download.

<details>
<summary><b>For developers</b></summary>

### Layout
| Path | What |
|---|---|
| `src/Shared` | Pipe protocol and evolution logic, compiled into both the mod and the app |
| `src/Mod` | MelonLoader mod (net6.0): catalog from game data, level-up card and pick-screen hints, minimap (M), quick pause (P), pipe client, companion commands |
| `src/App` | Companion + installer (WPF, .NET Framework 4.8, so the release is a single small exe) |
| `tools/release.ps1` | Builds both, writes `dist/v<version>/` + `manifest.json`, publishes the GitHub release |

### Build
Requires the .NET 8 SDK and the game with MelonLoader installed and started once (the mod compiles against MelonLoader's generated assemblies).
```
dotnet build src/Mod/EvolutionHelper.Mod.csproj -c Release -p:Deploy=true   # also copies the mod into the game
dotnet build src/App/VSEvolutionHelper.App.csproj -c Release
```
Pass `-p:GamePath="D:\...\Vampire Survivors"` if the game isn't in the default Steam folder.

### Testing in the game
Create one of these files in the game's `UserData` folder while it runs (the mod picks it up within a second and deletes it):
| File | Does |
|---|---|
| `EvolutionHelper.preview` | Draws sample level-up cards with hints and saves `EvolutionHelper_preview.png`. May contain a hint line height in % to try, or `tall` for grown cards |
| `EvolutionHelper.shot` | Saves a screenshot as `EvolutionHelper_shot.png` |
| `EvolutionHelper.layout` | Logs how the open level-up page (or Arma Dio / Candybox grid) lays out its cards (`MelonLoader\Latest.log`) |
| `EvolutionHelper.selection` | In a run: draws cells of the Arma Dio / Candybox grid with their hints and saves `EvolutionHelper_selection.png` (the game's own screen isn't opened) |
| `EvolutionHelper.map` | Logs how the pause map and the HUD are laid out, and the minimap's state |
| `EvolutionHelper.minimap` | `in` / `out` press the minimap's zoom buttons; `hit` checks that a click on them lands on them |
| `EvolutionHelper.pause` | Same as pressing P: pauses or resumes the run without the pause screen |
| `EvolutionHelper.unlocks` | Writes the game's raw unlock, stage, character and item data plus your save's progress to `EvolutionHelper_*.json/.txt` |

### Release
1. Bump `<Version>` in `Directory.Build.props`. Add the game's Steam build id to `tools/tested-builds.txt` once you've played on it.
2. `powershell -ExecutionPolicy Bypass -File tools\release.ps1 -DryRun`, then test with
   `dist\v<version>\VSEvolutionHelper.exe --cli install --manifest dist\v<version>\manifest.local.json`
3. `powershell -ExecutionPolicy Bypass -File tools\release.ps1 -Notes "what changed"`

The app checks `releases/latest/download/manifest.json` at startup. Assets are verified by SHA-256.

### App command line
`--cli status|check|install|uninstall|enable|disable` (headless; output in `%LOCALAPPDATA%\VSEvolutionHelper\app.log`),
`--manifest <url|path>`, `--game <dir>`, `--demo` (made-up run; `--demo-pick` / `--demo-found` / `--demo-floor` show the Arma Dio grid / a "Weapon Found!" screen / items on the stage), `--snapshot <dir>` (saves each tab as PNG).
</details>
