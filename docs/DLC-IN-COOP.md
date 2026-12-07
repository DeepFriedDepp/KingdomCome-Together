# DLC in co-op

Kingdom Come: Together. Unofficial; not affiliated with or endorsed by Warhorse Studios. Quest and State names are the
game's own IDs, cited, never quoted.

Evidence marks: **(observed)** seen in a real game, **(data)** read in the game's own files, **(code)** read in this
repository, **(unit)** a unit test, **(not live)** not yet tried in a session.

## 1. The player's own DLC is active (the launcher)

**Why it was missing.** The launcher starts the Modding Tools build directly, so the game belongs to Steam app 2429020
(Modding Tools). The game asks Steam for DLC ownership under the app it runs as, and 2429020 owns no DLC: every paid DLC
logs `active: N` in `kcd.log` (The Lion's Crest, Legacy of the Forge, Mysteria Ecclesiae, Brushes with Death, Season
Pass, Gold Edition), while the retail game on the same PC logs `active: Y` **(observed)**. The DLC's content is inside
the base paks, so this is entitlement, not missing files (`docs/WO-145-retail-census.md` 5.1, 5.2).

**What changed.** The game process is started with `SteamAppId` / `SteamGameId` = 1771300 (KCD2 retail, which every
player owns), the way `KcdMp.Steam` already picks its own app id (`KCDMP_launcher/Models/GameSteamApp.cs`). Only the game
process: the agent and relay keep `settings.SteamAppId`. No file is written. With it, `kcd.log` lists all nine DLC
`active: Y` and Steam initialises with the retail build id **(observed)**.

**Switch.** `GameUsesRetailSteamApp` in `settings.json`, the "Use my KCD2 DLC" checkbox in Settings; on by default.
The launcher logs `DLC-APP` on or off at each game start. Twin test: `GameSteamAppTests` **(unit, not run here)**.

## 2. DLC quests are shared like any quest (the agent)

**What WO-137 kept out.** Shared quests (`Wo137Rules`) leave out two things as DLC: three quest roots by name (the roots
the quest data marks `RequiredDLC`), and any State whose path has a segment starting with `dlc`.

**What that covers in the game's quest data** (Scripts.pak, Modding Tools 1.5.5; quest roots under `Quests/Final/Barbora`,
the owning DLC from the nearest `RequiredDLC` module) **(data)**:

| DLC | quest roots | already shared | kept out by name |
|---|---|---|---|
| The Lion's Crest (`QuestForValor`) | 1 (`preorder_bonus.bruncvikovaZbroj`) | 1 | 0 |
| Legacy of the Forge (`ForgeTycoon`) | 50 | 50 | 0 |
| Brushes with Death (`BanditCamps`) | 10 | 10 | 0 |
| Mysteria Ecclesiae | 15 | 14 | 1 (`navstevaLekare`, the way in) |
| Horse Racing (free) | 5 | 3 | 2 (`katuvSleh`, `zavodniPodkovy`) |

So nearly every DLC quest was already shared; the three named roots were the gap. States named `dlc*` that sit in a
quest: `DLCowned` (Lion's Crest: this player owns the DLC), `dlc1timelineListener` (sabotazLazni: the player's own
timeline listener) and `dlc3_good_end` (an activity's ending, set only by a haste trigger) **(data)**.

**What changed.** With `mp_quest_dlc` on (default), the three named roots are shared like any quest. A `dlc*` segment
stays per machine either way, so a player's DLC ownership is never copied to the other player.

**Switch.** `mp_quest_dlc on|off` (Lua console command, sent to the agent as `w154_cfg quest_dlc=`); off = WO-137's rule.
Twin tests: `Wo137Tests.Dlc_stays_out` (off) and `Dlc_quests_are_shared` (on) **(unit, not run here)**; the console
command in `tools/Test-WO154GameSynthetic.lua` E1 **(not run here)**.

## 3. What to know

* **Both players need the DLC active** (section 1) for a DLC quest to run in both worlds. A player without the DLC keeps
  its quests hibernated; a change written to a hibernated State is the engine's `changed-hibernated` (WO-166), the same
  as for every DLC quest that was already shared before this change. No ownership check between the two players exists
  yet: matching the two players' DLC sets (WO-145 5.2, point 2) is the next step.
* **Separate worlds** (`mp_shared_world off`): the catch-up prompts (WO-94/96) cover only the 32 main-story quests; DLC
  quests are not in that registry. Not changed here.
* **Not live yet:** neither part has been through a two-player session with a DLC quest. The live check: host and
  joiner both with the DLC active, start Mysteria Ecclesiae's way in (or a Horse Racing quest) on either side; the
  journal of the other must follow, and the agent's log shows the change sent, not `dlc`.

## 4. Facial animations in conversations (the launcher, this fork only)

**Why faces were still.** The Modding Tools build ships no `Data\Facials`. At start it looks for the facial pak of the
audio language, finds none, falls back to English and logs `Facial pak can't be opened 'data/facials/facials_english.pak'`;
no face moves while people talk **(observed)**. The retail install has `Data\Facials\Facials_<language>-partN.pak`
(about 5.6 GB for one language) **(observed)**. `docs/KNOWN-ISSUES.md` left this to the player.

**What changed.** Settings has an "Original KCD2 folder" field (BROWSE, or FIND: the `KingdomComeDeliverance2` folder in
the same Steam library) and, when the Modding Tools install has no facial data, a LINK FACIAL DATA button. After a
confirmation it creates `<Modding Tools>\Data\Facials` as a directory junction to the original game's folder: nothing is
copied, no administrator rights, and it follows the original game's updates. REMOVE LINK removes the junction only; a real
folder is never removed or linked over (`KCDMP_launcher/Models/FacialData.cs`, `RetailGamePath` in `settings.json`).
With the folder linked by hand the same way, faces move in conversations **(observed)**; the launcher's button itself
**(not live)**.

**The rule.** This is a written exception to `AGENTS.md` rule 2 for this fork: on the player's click only, never automatic.
Tests: `FacialDataTests` (the link and its removal run on Windows only) **(unit, not run here)**.
