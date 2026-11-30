# Kingdom Come: Together 0.65.6 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark scene1` (then `scene2`, …): the bug reports line
up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.65.6 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

Seven scenes, about 50 minutes. Scenes A to D are about **people who sit, eat and sleep** (this build's main change); E and F about
**a contributor's fixes** on fights and walks; G about **which build this is**. Every mechanism has a switch (`mp_w225_status` in the
console lists them); leave them all on.

**Before you start:** look at the launcher's status line (bottom, after the version). It must say **"Official build 0.65.6"** on
both machines. If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

## Scene A — the tavern at night (10 minutes) · `mark sceneA`
- Both players go into a tavern in the evening (after 20:00), when it is full. Stand together near the bar for a few minutes, then
  walk around the tables.
- **Joiner, watch the guests:** every guest who sits on the host's screen must sit **on the same bench or chair** on yours, eat and
  drink there, and not stand beside it. Ask the host now and then: "the man at the corner table — is he sitting?". A guest who
  **stands where the host's sits**, sits on a different seat, or stands in a T-pose (arms out): press `.` and say who and where.
- **Both, watch guests sit down and get up:** when a guest walks to a seat and sits on the host's screen, the joiner's copy should
  sit within two or three seconds; when it gets up, it should get up on both. Say if one sits much later, or never.

## Scene B — sleepers at night (8 minutes) · `mark sceneB`
- After midnight, walk into a house where people sleep (a village house with several beds is best; mind the crime: do not wake or
  rob anyone, and if a guard comes, leave).
- **Joiner, look at each bed:** the sleeper must lie in the same bed as on the host's screen, not stand beside it. A sleeper
  standing next to its bed, or lying in another bed: press `.` and say "bed" and who.
- **Joiner, also:** while you stand there, does any sleeper suddenly get up and walk off on your screen while the host's still
  sleeps? That is the bug this build is careful about: press `.` and say "walked off".

## Scene C — eating at home and benches by day (6 minutes) · `mark sceneC`
- In the daytime, find villagers sitting outside (benches, a fire, a meal at home). Watch them for a few minutes from close up.
- Same as Scene A: same seat, sitting down and getting up on both screens. Press `.` and say who when it differs.

## Scene D — the joiner arrives late (5 minutes) · `mark sceneD`
- The host goes into the tavern alone while the joiner waits outside, 100 m away, for two minutes. Then the joiner walks in.
- **Joiner, watch as you come in:** guests who sat while you were away should already be sitting (or sit down within a few seconds
  as you come near), and none should stand up as you arrive. A guest the mod stands up when you come in: press `.` and say
  "stood up".

## Scene E — fights: feet and guards (6 minutes) · `mark sceneE`
- One bandit or a small camp, the host and the joiner together.
- **Both, watch the enemies' feet** on your screen while they move in a fight: they should step, not slide or moonwalk. Press `.` and
  say "moonwalk" when one slides.
- **Host, watch the enemy the joiner swings at:** it should raise its guard and sometimes block his blows, as it does yours. One that
  never guards against the joiner: press `.` and say "no guard".
- **Joiner, watch for T-poses** (an enemy or a villager with its arms straight out): press `.` at once.
- Note: an enemy knocked down by the joiner may stay down, alive (Known Issues). If you meet one, try to finish it with a stab on
  the ground and tell us whether it worked.

## Scene F — walking in the village (5 minutes) · `mark sceneF`
- Walk through a village by day side by side, then apart (30 m), for a few minutes.
- **Joiner, watch the villagers:** do their feet step with their walk? Does anyone walk right through you, or stand inside you? A
  person placed inside your body is the bug: press `.` and say "inside".
- **Both, watch your partner's figure:** it should keep up with the other player's moves without jumps, also when there is a lot
  going on.

## Scene G — which build (1 minute) · `mark sceneG`
- Both: open the mod menu. The line under its title must read **"Official build 0.65.6"**. Say what yours reads.

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**: the reports carry
  the numbers these scenes are measured by (which copies sat down and when, what a woken copy's own schedule asked for and was
  refused), and they line up by your `mark scene…` lines.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- The switches, only if asked: `mp_w225_status` lists this build's; each can be turned off live in the console to compare
  (`mp_w225_carry_out off` gives 0.65.5's standing copies back).
- One line from each of you on the thing this build is about: **did the people on the joiner's screen sit and sleep where the host's
  did**.
