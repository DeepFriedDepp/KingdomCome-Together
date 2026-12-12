# Kingdom Come: Together 0.66.6 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark scene1` (then `scene2`, …): the bug reports line
up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.66.6 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

Five scenes, about 60 minutes, all in the story. They follow what went wrong in your session on 0.66.5: **a cutscene the joiner
started played for him alone, with nobody in it**, and **the host's game closed when he walked into the same scene's start**.
Every mechanism has a switch (`mp_w230_status`, `mp_w229_status` and `mp_w228_status` in the console list them); leave them all
on.

**Before you start:** look at the launcher's status line (bottom, after the version). It must say **"Official build 0.66.6"** on
both machines. If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

**For every cutscene, card or black screen in these scenes, say three things** (press `.` and say them, or write them down):
**who started it** (whose talk, or who walked in), **what the other one saw** (the same scene with its people? nothing? a black
screen?), and **where each of you stood afterwards** (next to each other, or how far apart).

**If you are stuck where you stand, type `mp_unstuck` first** — it frees you — then press `.` and say "stuck".

## Scene A — a story step the joiner starts (15 minutes) · `mark sceneA`

Carry on with the story from your newest save. At the next person the story sends you to, **the joiner talks**, and the host
stands somewhere else — across the yard, 50 to 100 metres away, not in a conversation.

- **Host:** when the joiner's talk leads into a cutscene, do you get the cutscene too, from its start, with its people in it? Are
  you next to the joiner when it is over?
- **Joiner:** are the people of the cutscene there, in their own clothes?
- **Both:** if a conversation starts by itself after the cutscene, the one who did not start it should be listening from its
  first line. Say if you were not.

## Scene B — a story step the host starts (10 minutes) · `mark sceneB`

The same, the other way round: at the next person, **the host talks** and the joiner stands away.

- **Joiner:** the cutscene on your screen, from its start? Next to the host afterwards? Could you walk away at once?

## Scene C — a scene you walk into (10 minutes) · `mark sceneC`

When the story sends you **to a place** (bring something back, go and see someone) rather than to a talk:

- **Joiner first, once:** the joiner walks into the place alone, the host stays outside. Nothing should start for the joiner
  alone. Then **the host walks in**. This is where the host's game closed in your session.
- **Host:** did your game stay open? Did the scene start, for both of you?
- If a game closes: start it again and send the bug report **at once**, and say who had been in the place before.

## Scene D — three scenes in a row (15 minutes) · `mark sceneD`

Play on without stopping through the next cutscene, the conversation after it, and whatever card or black screen follows.

- **Both:** count the black screens longer than five seconds while nothing plays. Say after which scene.
- **Both:** after each one, are you next to each other? Do your clocks show the same time of day (look at the sun, or sleep
  menu)? Can you move within two seconds?
- **A card that skips time** ("some time later" — the joiner buying a horse from a groom shows one): did both of you get it? Do
  you stand in each other afterwards?

- **Host, at the end of this scene: save, then load that save.** Joiner: your game loads the host's world again and you
  stand next to him. In our last checks a joiner's game closed in exactly this load before a late fix: if yours does, send the
  bug report at once and say "closed after the host's load".

## Scene E — which build (1 minute) · `mark sceneE`

- Both: open the mod menu. The line under its title must read **"Official build 0.66.6"**. Say what yours reads.

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**: the reports carry
  the numbers these scenes are measured by, and they line up by your `mark scene…` lines.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- The switches, only if asked: `mp_w230_status` lists this build's two; each can be turned off live in the console to compare.
- One line from each of you on the thing this build is about: **did every cutscene play for both of you, with its people — and
  did the host's game stay open when he walked into one?**
