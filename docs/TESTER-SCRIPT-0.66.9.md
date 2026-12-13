# Kingdom Come: Together 0.66.9 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark sceneA` (then `sceneB`, …): the bug reports
line up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.66.9 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

Six scenes, about 75 minutes, mostly in the story. They follow what went wrong in your session on 0.66.6: **a story conversation the
joiner started went on without the host**, **a step the quest had already taken was taken again and sent the quest back**, **the
joiner's HUD was gone after a conversation**, **the joiner's game of dice faded the host's screen**, **a place the joiner walked into
did not count**, and two fights (**blocks you did not see**, **a choked man who fell on the spot**). Every mechanism has a switch
(`mp_w231_status`, `mp_w230_status`, `mp_w229_status` and `mp_w228_status` in the console list them); leave them all on.

**Before you start:** look at the launcher's status line (bottom, after the version). It must say **"Official build 0.66.9"** on
both machines. If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

**For every conversation, cutscene, card or black screen in these scenes, say three things** (press `.` and say them, or write them
down): **who started it** (whose talk, or who walked in), **what the other one saw and heard**, and **where each of you stood
afterwards** (next to each other, or how far apart).

**If you are stuck where you stand, type `mp_unstuck` first** — it frees you — then press `.` and say "stuck".

## Scene A — a story conversation the joiner starts (15 minutes) · `mark sceneA`

Carry on with the story from your newest save. At the next person the story sends you to, **the joiner talks**, and the host
stands somewhere else — 30 to 100 metres away, not in a conversation.

- **Host:** before the first line, does your game bring you next to the joiner? Do you see every person who speaks, hear every line,
  and get each choice to vote on? If the talk leads into a ride or a walk somewhere ("let's go"), do you arrive there with him?
- **Joiner:** does the talk wait a moment for your partner and then run? Does it carry on into the next scene with nobody going
  missing?
- **Both:** while the talk runs, does anything move either of you? If a guard of the place stops one of you (that player's own
  crime, if he has one there), that player leaves the conversation at once and answers the guard himself: say who and when.
- **Joiner:** when it is all over, is your HUD there (health, the compass)?

## Scene B — a story conversation the host starts (10 minutes) · `mark sceneB`

The same, the other way round: at the next person, **the host talks** and the joiner stands away.

- **Joiner:** brought next to the host before the first line? Every speaker, every line, every choice? Your HUD back at the end?

## Scene C — a place you walk into (10 minutes) · `mark sceneC`

When the story sends you **to a place** (go and see someone, ride to a spot) rather than to a talk:

- **Joiner first, once:** the joiner walks into the place alone, the host stays outside. The quest should move on for both of you
  as if the host had walked in. Then **the host walks in**: nothing should happen twice.
- **Host first, once:** the other order, at the next such place.
- **Both:** a quest step that has been taken should never come back. If the quest log shows an objective you had already done,
  press `.` and say "back".

## Scene D — a game of dice (10 minutes) · `mark sceneD`

**The joiner** asks someone in a tavern for a game of dice; the host stands in the same room.

- **Host:** does your screen stay as it is (no fade to black, no table)?
- **Joiner:** the table is known not to open for you yet (a short fade, then nothing). Say if anything else happens.

## Scene E — a fight (15 minutes) · `mark sceneE`

Find an ordinary armed hostile (bandits on a road) and fight it, **the host first**, the joiner watching from a few metres.

- **Joiner:** do you see the hostile block and parry the host's blows, as the host sees it? Say if a blow went through on your screen
  that the host saw blocked.
- **Host:** choke one from behind if you can. **Joiner:** does he fall where the host lets him fall, not first where he stood?

## Scene F — save, load and which build (10 minutes) · `mark sceneF`

- **Host:** save, then load that save. **Joiner:** your game loads the host's world again and you stand next to him.
- Both: open the mod menu. The line under its title must read **"Official build 0.66.9"**. Say what yours reads.

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**: the reports carry
  the numbers these scenes are measured by, and they line up by your `mark scene…` lines.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- The switches, only if asked: `mp_w231_status` lists this build's; each can be turned off live in the console to compare.
- One line from each of you on the thing this build is about: **when one of you started a story conversation or walked into a story
  place, did it count for both of you, with both of you there?**
