# Kingdom Come: Together 0.66.0 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark scene1` (then `scene2`, …): the bug reports line
up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.66.0 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

Six scenes, about 50 minutes. Scene A is about **duels between the two of you** (this build's main change); B about **people at
work**; C and D about **the fixes from your 0.65.6 session**; E about the keys that used to make you fly; F about **which build this
is**. Every mechanism has a switch (`mp_w226_status` in the console lists them); leave them all on.

**Before you start:** look at the launcher's status line (bottom, after the version). It must say **"Official build 0.66.0"** on
both machines. If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

## Scene A — duels (15 minutes) · `mark sceneA`

A duel goes to a knockout or a yield. Nobody dies, and afterwards both of you have the health you started with.

- **To challenge:** stand in front of your partner, within 4 m, on foot, and use the prompt on him, **"Challenge to a duel"** (or
  the mod menu, Gameplay page, or `mp_duel` in the console). **To answer:** F11 yes, F12 no, within 15 seconds.
- **Five duels with the host challenging, then five with the joiner challenging.** In each direction: two with swords, two with
  fists (weapons away), and one where the challenged player **yields** half-way (mod menu "Yield the duel", or `mp_duel_yield`).
  Do **one of the ten in a town**, in the square, with guards and people about.
- **Both, after every duel, say aloud who won.** It must be the same on both screens. If you disagree: press `.` and say "winner".
- **Both, watch your blows.** A blow you saw land should hurt your partner, a blow he blocked should not. A blow that landed on
  your screen and "did nothing", or one that hurt you though you blocked it in time: press `.` and say "blow".
- **Try a perfect block** (raise your block just before his blow lands) and a riposte, a combo, and **the clinch** (walk into each
  other; strike or push to end it). Say whether each felt like it does against an ordinary enemy. A clinch only one of you sees:
  press `.` and say "clinch".
- **After each duel:** is your health what it was before? Did anyone die, did a guard or a villager attack either of you, did your
  reputation drop, were you reported for a crime? Any of these: press `.` and say which.
- **One duel:** walk away from each other (more than 30 m). It should be called off with no loser, on both screens.
- **In the town duel:** nobody should mind your drawn weapons while it runs; put them away when it is over. **Host:** save
  afterwards, load that save, and tell us that both of you are still there and healthy.

## Scene B — people at work (10 minutes) · `mark sceneB`

- By day (10:00 to 16:00), visit **a forge**, **a kitchen** (a cook at the hearth, in a tavern or a house) and **a basket weaver**
  (after midday, on a bench outside) — and anyone else you find working with a tool: a sweeper, a man mending a fence, a sawyer.
- **Joiner, at each one:** does the person work at the same place as on the host's screen, and **hold the tool** — the smith his
  hammer and tongs, the cook her spoon, the weaver her basket? Ask the host what he sees. Empty hands where the host sees a tool,
  a person standing idle at a workplace, or a T-pose: press `.` and say who and where.
- **At the forge, both:** watch the smith go between the anvil and the fire two or three times. Known: he may take another way
  round on the joiner's screen and put his hammer away a few seconds late. Anything worse — he stays away from the fire, or works
  in the air: press `.` and say "smith".

## Scene C — the dice camp (8 minutes) · `mark sceneC`

- Go back to a camp by the road where people play dice, sit and sleep (the one from the 0.65.6 session, or any roadside camp).
- **Joiner:** is everyone **dressed**, at once, as on the host's screen? A naked person, or one dressed more than a few seconds
  after he appears: press `.` and say "clothes".
- **Joiner:** do the people who sit on the host's screen sit on yours? Known: at a camp the game made up on the road, people lying
  on the camp's own beds can still stand or lie on the ground on your screen. Say what you see.
- **Both:** if there are horses (a caravan), count them and compare. A horse only the host sees: press `.` and say "horse".

## Scene D — the joiner clears a camp alone (8 minutes) · `mark sceneD`

- A small bandit camp. **The host stays 30 m back and only watches; the joiner fights alone** and kills everyone.
- **Both:** every enemy the joiner kills must die on both screens, lie on the ground on both, and offer its loot. One that stays
  standing, gets up again, or lies "dead" on one screen and stands on the other: press `.` and say "kill".
- An enemy that goes down wounded but alive needs a finishing blow (that is the game's own rule): do it and tell us whether the
  prompt worked.
- **Joiner:** while they fight you, do they face and aim at **you** on your screen? One that fights the air or faces the host:
  press `.` and say "aim".
- Only if asked: the host can turn on **"Local fights"** (mod menu, Gameplay page) and you repeat the scene at another camp. They
  are off by default.

## Scene E — no more flying (2 minutes) · `mark sceneE`

- Both, in the open: play normally for two minutes, including whatever keys you pressed when you flew in the 0.65.6 session.
- You should not fly, and no debug text or wireframe should come up. If you do fly: press `.` and say "fly".

## Scene F — which build (1 minute) · `mark sceneF`
- Both: open the mod menu. The line under its title must read **"Official build 0.66.0"**. Say what yours reads.

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**: the reports carry
  the numbers these scenes are measured by (every duel's blows and verdicts on both machines, which people held which tool), and
  they line up by your `mark scene…` lines.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- The switches, only if asked: `mp_w226_status` lists this build's; each can be turned off live in the console to compare
  (`mp_w226_work off` gives 0.65.6's empty hands back; "Duels between players" in the mod menu turns duels off).
- One line from each of you on the thing this build is about: **did a duel feel like a fight against a real opponent, and did you
  both see the same fight**.
