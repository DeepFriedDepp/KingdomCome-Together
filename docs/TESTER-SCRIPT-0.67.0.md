# Kingdom Come: Together 0.67.0 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark sceneA` (then `sceneB`, …): the bug reports
line up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.67.0 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

**Before you start:** the launcher's status line (bottom, after the version) must say **"Official build 0.67.0"** on both machines.
If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

**If you are stuck where you stand, type `mp_unstuck` first** — it frees you — then press `.` and say "stuck".

Every new mechanism has a switch (`mp_w232_status` in the console lists them); leave them all on. Read
`docs/ROAD-AHEAD-0.67.0.md` before Scene D.

## Scene A — a sword duel (10 minutes) · `mark sceneA`

Somewhere quiet, swords drawn, challenge each other (mod menu, or `mp_duel`). Fight it out to a knockout or a yield.

- **Both:** when your blow lands, do you see what it did (flinch, block, stagger) **at once**? Press `.` and say "late" if one came
  a second after.
- **Both:** block your partner's swing just before it lands. Does **the green shield** show? After a perfect block, attack: is it
  **the game's riposte** (the quick counter), and does your partner see the same move on his screen? Say "no shield" or
  "riposte" with `.` if not.
- **Both:** the same loser on both screens at the end.

## Scene B — a fist duel (10 minutes) · `mark sceneB`

The same with fists. Close in and you will grab each other (the game does that by itself at arm's length).

- **Both:** a clinch neither of you acts in should break by itself after about 4 seconds. When one of you wins a clinch, the other's
  figure on the winner's screen should play the losing half. Say "clinch" with `.` if a clinch holds on, or shows on one screen only.
- **Both:** does it feel like a fist fight, or like one grab after another? One line on it at the end.

## Scene C — dice against an NPC, as the joiner (15 minutes) · `mark sceneC`

**The joiner** plays the game's dice: talk to a seated dice player in a tavern and take the dice rows, **and** once at a town inn's
table with "Play dice". The host stands in the same room.

- **Joiner:** does the table open, and can you play the game to its end? Is the money right afterwards?
- **Host:** your screen stays as it is (no fade, no table). Do you see your partner seated across the NPC? Is the NPC's money right in
  your world afterwards (the same as the joiner's)?
- Dice **between the two of you** at the game's tables are **not in this build**. The mod's own dice work as before.

## Scene D — the first two quests of the road (40 minutes) · `mark sceneD`, then `mark sceneE` at the second quest

From the report to Bergov: "Necessary Evil", then "For Victory!" (`docs/ROAD-AHEAD-0.67.0.md`). **If the host is wanted at
Trosky, settle it first** (pay the fine or serve the sentence). **The joiner leads one of the two quests** (he starts its talks and
walks in first); the host leads the other.

- **For every conversation, cutscene, card or black screen, say three things** (press `.` and say them, or write them down): **who
  started it**, **what the other one saw and heard**, and **where each of you stood afterwards**.
- **Joiner:** is your HUD there after each card and talk? Is your clock the host's (the same time of day)?
- **Both:** a quest step that has been taken should never come back. If the quest log shows an objective you had already done,
  press `.` and say "back".
- Write next to each line of the road page what you saw ("both saw it", "the joiner saw nothing", or the time of anything odd).

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**: the reports carry the
  numbers these scenes are measured by, and they line up by your `mark scene…` lines.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- One line from each of you: **did the duels feel like the game's own fights, and did the story go on with both of you there?**
