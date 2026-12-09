# Kingdom Come: Together 0.66.5 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark scene1` (then `scene2`, …): the bug reports line
up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.66.5 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

Seven scenes, about 60 minutes. They follow what went wrong in your session on the 0.66.3 test build: **stuck after the prison
scene**, **the rescue after the host's load**, **the crash going back to your own save**, **the debug text**, and the things you
marked. Scene G is **which build this is**. Every mechanism has a switch (`mp_w229_status`, `mp_w228_status` and `mp_w226_status`
in the console list them); leave them all on. Everything from the 0.66.3 test build's own script still applies if you have time
left: `docs/TESTER-SCRIPT-0.66.3.md`.

**Before you start:** look at the launcher's status line (bottom, after the version). It must say **"Official build 0.66.5"** on
both machines. If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

## Scene A — the wedding to the release (20 minutes) · `mark sceneA`

If you still have the save from before the guards arrive at the wedding, play from there to the release from the cell.

- **Joiner:** after every scene, when you are put next to the host, **walk away at once** in a straight line. **If you are stuck,
  type `mp_unstuck` first** (it frees you), then press `.` and say "stuck" and whether it worked.
- **Joiner:** during the other character's cutscene, keep your hands off the keyboard except to skip. If lines of grey debug
  text appear over your screen, press `.` and say "debug text" — and say which keys you had just pressed, if any.
- **Both:** a cutscene that plays twice, or one that only one of you gets: press `.` and say which.

## Scene B — the host loads a save after the release (8 minutes) · `mark sceneB`

- **Host:** right after the release (the joiner in his prison clothes), save, walk a few steps, and load that save.
- **Joiner:** you should be taken back into the host's world by yourself, still in the prison clothes. Count the seconds. If you
  are asked "F11 try again / F12 load your own save" instead, press `.`, say "asked", and press **F11**.
- **Joiner, afterwards:** open your inventory. Are your things and your money the same as before the load? Say what you see.

## Scene C — going back to your own save (6 minutes) · `mark sceneC`

Only if Scene B asked you (or at the end): when the question "F11 try again / F12 load your own save" is on your screen, press
**F12**. Your own save loads. **Joiner:** does it load all the way, and can you open your inventory and walk? If your game closes,
start it again and send the report right away.

## Scene D — duels (10 minutes) · `mark sceneD`

Four duels, each ended a different way: a knockout, a yield (`mp_duel_yield`), walking more than 30 metres apart, and a load by
the host. **Both, three seconds after each end:** is there a "pursuit" notice, a fight mark on your screen, fight music, or is your
HUD missing? Press `.` and say which.

## Scene E — menus and conversations (8 minutes) · `mark sceneE`

- **Host:** open your inventory for a few seconds and close it; then your pause menu (`Esc`, close it with **Resume**); then talk
  to somebody. **Joiner:** your partner's name should read "[in menu]" only while his inventory or his pause menu is open — not
  during his talk, a scene or a dance. Say when it did.
- **Host** talks to someone, the **joiner** listens in, and while listening opens his pause menu (`Esc`) for a few seconds and
  closes it with **Resume**. **Joiner:** after the conversation ends, is your picture sharp? A blur that stays: press `.` and
  say "blur".

## Scene F — the feast's dance (5 minutes) · `mark sceneF`

If you reach a feast where people dance: the **host** asks someone to dance. **Joiner:** do you see both of them dancing, hand in
hand? One of them sitting, or standing still: press `.` and say "dance".

## Scene G — which build (1 minute) · `mark sceneG`

- Both: open the mod menu. The line under its title must read **"Official build 0.66.5"**. Say what yours reads.

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**: the reports carry
  the numbers these scenes are measured by, and they line up by your `mark scene…` lines.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- The switches, only if asked: `mp_w229_status` lists this build's; each can be turned off live in the console to compare.
- One line from each of you on the thing this build is about: **joiner — after the prison and after the host's load, could you
  walk away, and did you stay in the host's world with your own things?**
