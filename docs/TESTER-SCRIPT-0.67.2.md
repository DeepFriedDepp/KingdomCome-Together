# Kingdom Come: Together 0.67.2 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark sceneA` (then `sceneB`, …): the bug reports
line up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.67.2 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

**Before you start:** the launcher's status line (bottom, after the version) must say **"Official build 0.67.2"** on both machines.
If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

**If you are stuck where you stand, type `mp_unstuck` first** — it frees you — then press `.` and say "stuck".

Every new mechanism has a switch (`mp_w233_status` in the console lists them); leave them all on. Read
`docs/ROAD-AHEAD-0.67.2.md` before Scene E.

## Scene A — a sword duel (10 minutes) · `mark sceneA`

Somewhere quiet, **outside a town and away from people** (a guard treats a drawn sword in a town as the game always does, people
come to look at the noise, and a blow that hits one of them is an assault: the duel ends "a real fight began"). Challenge each other (mod
menu, or `mp_duel`), and **draw your swords only after the duel has begun** in one of the duels. Fight to a knockout or a yield.
Put your swords away afterwards.

- **Both:** does your view stay on your partner the whole duel — after a late draw, after you were knocked down, after the game let
  go of your partner by itself? Press `.` and say "lock" if you had to turn to your partner yourself for more than a second.
- **Both:** the same loser on both screens at the end, and **3 seconds later** neither of you in a fighting stance, your partner's
  figure at ease on your screen. Challenge again at once: the new duel must start (no "you cannot duel while you are in a fight").
- **Both:** walk away from each other during one duel: it ends "apart" only after you have been more than 30 m apart for 5
  seconds; standing still and not fighting for 30 seconds ends it "nobody is fighting" (with a warning 10 seconds before).

## Scene B — a fist duel (10 minutes) · `mark sceneB`

The same with fists.

- **Both:** does it feel like the game's own fist fight? One line on it at the end.
- **Both:** a blow of your fist knocks your partner down; it never kills your partner.

## Scene C — a story conversation the joiner starts (20 minutes) · `mark sceneC`

**The joiner** starts a story conversation (the report to Bergov, or the talk with Ptacek after it); the host stands by. Then the
host starts one and the joiner stands by.

- **Both:** the one who started it chooses the answers; the other hears every line voiced on their own game and sees the speakers
  move.
- **Joiner:** when the host's conversation moves the host's Henry (the report's fade), you are brought beside the host before the
  first line. Say "far" with `.` if you heard it from where you stood.
- **Both:** the rewards and remembered answers belong to the one who led it; afterwards the story goes on the same on both screens.
- Say who started it, what the other one saw and heard, and where each of you stood afterwards.

## Scene D — an objective either of you finishes (15 minutes) · `mark sceneD`

"Finding Sage": **the joiner** picks the herbs once, **the host** once (on a fresh start of that step).

- **Both:** the objective is ticked off on **both** quest logs within a few seconds, whoever picked them.

## Scene E — Necessary Evil (30 minutes) · `mark sceneE`

From the report to Bergov on (`docs/ROAD-AHEAD-0.67.2.md`). **The joiner starts Necessary Evil** (the joiner's talk with Ptacek); the host
follows. **If the host is wanted at Trosky, settle it first.**

- **Both:** the quest starts on both quest logs, and every conversation and cutscene of it plays for both of you.
- **Joiner:** listen to the host's torture conversation: Ptacek and the prisoner each make their own gestures (before 0.67.2 each
  could make the other's). **Known:** the prisoner stands on your screen while he hangs in chains on the host's. Say "gesture" with
  `.` if a person makes another's gesture, or jitters.

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- One line from each of you: **did the duels hold to their end, and did the story go on the same for both of you?**
