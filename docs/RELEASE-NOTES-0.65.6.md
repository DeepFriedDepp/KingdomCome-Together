# Kingdom Come: Together 0.65.6 beta

**Official repository: the project's own GitHub repository, KingdomCome-Together** — only builds made from it are this project's
releases; other repositories may carry the same name. Every build says which it is: the launcher's status line, the in-game mod
menu and a bug report's first lines read **"Official build 0.65.6"** or **"Unofficial build — not made by Kingdom Come: Together"**
(`docs/OFFICIAL-BUILDS.md`).

Unofficial and free. Not affiliated with or endorsed by Warhorse Studios or PLAION. Kingdom Come: Deliverance II, its assets and its
content belong to Warhorse Studios and PLAION; this project's copyright covers only its own code.

The installer is `KingdomComeTogether-Setup-0.65.6-<build id>.exe`. What to try together is in `docs/TESTER-SCRIPT-0.65.6.md`; what
we know is not right yet is in `docs/KNOWN-ISSUES.md`; the evidence is `docs/WO-225-findings.md`.

**Both players must install the same build.** Builds are told apart by their **build id** (the launcher's About shows it, and so does
the installer's name); a player on a different build is told so at the connection.

## This build: people who sit and sleep, and a contributor's fixes

A contributor sent a long list of fixes for the villagers and enemies on the joiner's screen. Most of them are in this build, each
with its own switch, and the rest are explained below. On top of them, the people on the joiner's screen now sit, eat and sleep where
the host's do. Everything below is **on** by default; `mp_w225_status` in the console lists every switch.

### People sit and sleep where they should

- **A villager who sits, eats or sleeps on the host's screen does it on the same seat or bed on the joiner's.** Before, the
  joiner's copy often stood beside the bench or the bed — or stood in a T-pose — because the joiner's game holds its villagers
  frozen and a frozen person cannot sit down. Now the copy is woken just long enough to sit down or lie down on the host's own
  seat or bed, and frozen again. Getting up again works the same way.
- **On our bench**, by day and at night (the smithy, the village, the tavern, a house of sleepers): the copy was on the same seat or
  bed as the host's person **96–98 %** of the time (0.65.5: 0.5–5 %), within half a metre **99 %** of the time (0.65.5: 61–72 %),
  and sat down within 3 seconds of the host's person in **93–95 %** of the sit-downs.
- **Woken, it decides nothing of its own.** While it sits down, everything it would do by itself is switched off — its daily
  schedule, noticing you, crimes, fights, its own chatter — and switched on again when it is frozen. On our bench, in over a
  thousand wake-ups: every request of its own schedule was refused, none stayed awake, and the three that started to walk off were
  frozen again at once. Two villagers who sat down right after a brawl still held their fight stance (Known, below).
- **People who sit keep sitting.** A guest seated when the joiner arrives is no longer stood up by the mod, and the mod no longer
  plays its own animation over a seated person.
- The switch: `mp_w225_carry_out` (off: the copy is placed where it should be, standing, as in 0.65.5).

### The contributor's fixes

- **No more T-poses** on copies the mod had asked to play something they could not (a seat, a work loop, an empty animation): the
  mod sees it and puts the copy right, and remembers animations that play nothing.
- **Feet move with the body** in fights and on walks (less moonwalking), and a walk start or stop held too long is cut.
- **Enemies on the host fight the joiner better**: they block his blows and raise their guard when he swings, and a quest
  opponent that has stopped fighting on the host's screen stops on the joiner's too.
- **Villagers far from the host keep moving** while a partner plays.
- **A copy is never placed inside you** (it keeps a little personal space).
- **Your own position goes first** to the other player, and so does a death, so they arrive sooner when a lot is going on.
- Plus a number of smaller fixes to how the copies' animations start and stop. `docs/WO-225-findings.md` section 3 lists every
  one.

**Not taken from the contributor's list**, and why: releasing a fleeing enemy from the fight (it made runners unkillable again),
a wait on the game's main thread every frame (it costs frame time), using the host's stats for the joiner's blows (this build keeps
damage as it was), and a few that later work already did. The contributor's **local duel** (the joiner's own game runs his fight
with an ordinary enemy) is in the build but **off**: on our bench no duel could be brought to a kill, so it is left for a later
build. Testers who want to try it can type `mp_w225_duel on` on both machines, at their own risk.

### Performance

On our bench the joiner's game ran as fast as with 0.65.5 in the village and at the forge. In a full tavern it runs a few frames a
second slower, because it now animates the guests who sit and the people who sleep, as the game does for its own player, instead of
holding them frozen. The host's frame rate on our bench (two games on one PC) varied between runs of 0.65.5 as much as against
this build; `docs/WO-225-findings.md` section 6 has the numbers. Tell us if the host's game feels slower than in 0.65.5.

## Known

`docs/KNOWN-ISSUES.md` is the full list. The ones you are most likely to meet:

- **An enemy knocked down by the joiner may stay down, alive.** When the joiner's blows bring an enemy low, his game may knock it
  down instead of wounding it, and it lies there out of the fight; the mod's bench could not finish such an enemy. Press `.` and
  say "knocked down" if you meet one.
- **The joiner's game can still close now and then**, with nothing in the logs. Start the game again and send the bug report.
- **A person whose seat or bed the joiner's game cannot have** (rare: a bed the game refuses) stands beside it.
- **Villagers who sit down right after a brawl** may swing a fist from their seat on the joiner's screen for a moment.

## Switches

`mp_w225_status` lists this build's: `mp_w225_carry_out` (sitting and sleeping) and one switch for each of the contributor's fixes
(`mp_w225_tpose`, `mp_w225_keep_seat`, `mp_w225_combat_feet` ...). Each defaults to on except `mp_w225_duel`; `<switch> off` in the
console gives the earlier behaviour back for that part. `mp_w224_status`, `mp_w223_status` and `mp_w222_status` list the earlier
ones.

## Thanks

Credit: Kuba3k <Kuba3k@users.noreply.github.com>, for the fixes in pull request #11.
