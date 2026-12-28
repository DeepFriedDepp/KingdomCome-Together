The bench stood still for the first hours: its save check found 25 saves in the real save folder that its list did not hold, and no run
starts until the maintainer has looked. They were the maintainer's own; the list was made anew (1,229 files) and the runs began.
A row says **bench** only where the fix was seen on two running games and its twin (the same games, the one switch off) failed.

# WO-236 — everything still open

Roles only: "the host", "the joiner", "the maintainer". Footing marks: [field] read in the last session's logs, [code] read in this
repository, [offline] checked by the project's tests, [bench] measured on two running games.

## 1. The list

State: **bench** = seen on two running games, twin failed. **offline** = the cause is known, the fix is written, offline tests pass, no
game has shown it. **open** = not done, with the reason.

| row | what a player sees | state |
|---|---|---|
| P1 | people stay frozen on the joiner's screen after his game stood still for some seconds | **bench** (`pipe_heal`): the connection cut on purpose: 73 people taken up again in 8 ms and walking; twin: 4 of 6 stand still. The field's own cause, a message too long for the pipe, is skipped and the connection stays |
| P2 | the joiner's arrest replayed in the host's world: a black screen that never ends | **bench** (`own_crime`): the field's own arrest step sent again: it stays with the joiner, the host runs nothing; twin: the host's game starts the arrest scene |
| P3 | a scene on the host's game that never gets its end signal | **bench** (`scene_end`): the wedding's guards' arrival, started with nobody to end it: ended 20.8 s after its content, the quest goes on to its next scene and the joiner with it; twin: the host sits in it for 110 s, until an older guard gives up. Not known: whether a quest sends its own signal later than 20 s |
| P4 | the host's Windows account and computer name inside the save sent to a joiner | offline: blanked in the copy that is sent; the host's file is not written |
| P5 | a name from the network could carry script into the other game | offline: letters, digits and underscores only; a row with another name is left out, the rows beside it are taken |
| P6 | uninstalling deleted the co-op characters | offline: kept, and the uninstaller says where |
| P7 | loot granted to a partner whose game then dropped out was lost | **bench** (`loot_back`): gone at 15 s, back at 40 s; twin: gone for good |
| P8 | a player's own save moved away as "a save of the host's world" | offline (`own_saves`) |
| P9 | both players dead: each woke into the same fight | **bench** (`both_dead`): one load, the joiner follows and stands beside the host (whoever died first); one player dead alone, or both 9 s apart: nothing loads; twin: nothing loads |
| S1 | the listener left 112 m from the conversation [field] | **bench** (`place`): 112 m -> 1.6 m within 3 s, he listens on; twin: 112 m away for the whole talk |
| S2 | the listener reported for trespass where the partner talks | offline (`own_crime`) |
| S3 | a crime of one player held against the other | offline: the shared crime mode is deleted |
| S4 | a recorded horse that is gone in the host's world, and the joiner not told | the game answers for a horse 900 m away by name and by id, and with nothing once it is gone [bench]: the joiner is told when his recorded horse is not in this world. The message itself: offline |
| C1 | the speaker pulled away during his talk | offline (`speaker`). On the bench a speaker pushed aside goes back to his place with the switch on and off alike, so the bench did not make the field's pull happen |
| C2 | riders on foot beside or in their horses | **bench** (`riders`): taken off his horse on the joiner's screen, up again within 2 s, the host's rider still sitting; twin: he stays on foot |
| C3 | a man lifted right after a choke hidden instead of carried | offline (`carry_again`). On the bench the joiner sees the man carried 3.7 s after the host lifts him, with the switch on and off alike: the field's refusal did not happen there |
| R1 | a bench run could pass while the players were apart, attacked for nothing, or left behind | done: `tools/rig/judge.py` judges every run; the last field session fails it, as it should |
| R2 | the no-input-capture gate passed when it had looked at nothing | done |
| R3 | a console command that logged key actions | deleted |
| R4 | the carried-body code read the weapon in hand from a name the game does not have | offline |
| R5 | documents that contradict each other | `docs/PROJECT-STATE.md` corrected; "Local fights" (section 4) is the maintainer's |
| R6 | the walking routes the game makes itself, never on | deleted |
| R7 | the host's frame rate | one cause measured (a tenth of the frames, section 5), kept because the bench cannot show it is safe to drop; the rest is open |
| R8 | the joiner's memory growth, the knock-out prompt, the follow option | open: not reached |
| R9 | the listener's keys dead for a whole conversation; quest states that differ; a join that hung once | open: seen on the bench, no cause found (`docs/KNOWN-ISSUES.md`) |
| — | 107 scenes that wait for a signal | open: `scene_end` covers the wait in general; none was played |

## 2. What a second reading found

Two fresh readers went through the work before it left this machine. Six faults of its own were found, checked in the code and fixed:

- **"Both dead" could load a save while a player lived.** The partner's "dead" mark outlived him: he dies, his game closes, he comes
  back under the same number, and the host's next death alone would have loaded the last save. A death counts only for two minutes now,
  a partner who leaves takes his mark with him, the load is made only at the end of that same death, and the save is the one that
  was the last when both died. A partner in his own world does not count.
- **A save written in the first seconds of a join** was taken for the player's own. The world being joined counts as well now.
- **One bad name dropped a whole message** about other people. It drops its own row.
- **A rider put back in his saddle** could be given up at once, because his first wait was still counted.
- **The uninstaller's sweep removed folders only** and left the mod's loose files.
- **The bench's judge** did not see a scene that never ended, and passed a record that stopped early.

## 3. What was deleted, and the count

| | start | now |
|---|---|---|
| switch names | 405 | 397 |
| console command registrations | 496 | 493 |
| lines of code (agent, protocol, relay, native, the mod's script) | 211,350 | 209,643 |

Gone: the shared crime mode with its setting and wire field; the command that logged key actions; the game-made walking routes with
eight switches and commands, four native operations and two message types (their numbers are never used again); WO-229's eleven switches
(what they guarded stays on). New: ten switches under one command, `mp_w236 <name> on|off`.

## 4. For the maintainer to confirm or reverse

1. **Both dead loads the host's last save** (`both_dead`), at the moment the host's own death is over.
2. **A scene of the host's that waits for a signal is ended 20 seconds after its content** (`scene_end`).
3. **Loot nobody answered for goes back after 30 seconds** (`loot_back`).
4. **"Local fights"**: `AGENTS.md` rule 4 says the duel is on by default; the code has had it off since 0.66.0. Neither was changed.

## 5. The runs

Counts are runs on two live games; the twin is the same build with that one switch off.

| what | with the fix | twin |
|---|---|---|
| the joiner's connection cut (`pipe_heal`) | 3 of 3 walk again | 4 of 6 people stand still |
| a message too long for the pipe | 3 of 3: skipped, connection stays | (part of `pipe_heal`) |
| the joiner's arrest (`own_crime`) | 3 of 3 stay with him | the host's game starts the arrest scene |
| the listener 112 m off (`place`) | 3 of 3 beside the host within 4 s | 112 m for the whole talk |
| loot nobody answered for (`loot_back`) | 3 of 3 back at 40 s | gone |
| both dead (`both_dead`) | 3 of 3 | nothing loads |
| a scene nobody ends (`scene_end`) | 3 of 3 ended 20.8 s after their content, the quest goes on | the host sits in it for 110 s |
| a rider off his horse (`riders`) | 2 of 2 up again within 2 s | stays on foot |

The rider's scene needed three tries: a horse with a per-world name is never shared (by design), and a rider whose own brain runs gets
down after 4 seconds, his copy rightly with him.

**The smoke run against 0.67.2**: the same steps are red in both (two of them stage a fight and a body in an old way), one whole
conversation without the listener's votes in each, about 40 quest states different without a named reason in each. None is new.

**The host's frame rate.** 0.65.6 to 0.67.2 forced two of the game's settings while a partner plays: the AI of far people
(`ai_UpdateAllAlways`) and every skeleton in the world (`ca_ForceUpdateSkeletons`). By turns, three rounds each, both players in a town:

| | host fps |
|---|---|
| both (0.67.2) | 57.2 |
| neither | 63.6 |
| skeletons only | 57.5 |
| AI only | 64.7 |

So the skeletons cost the host a tenth of his frames, the AI nothing. **Nothing was changed**: they are forced because people near a
partner far from the host stood still in a field session (WO-225). On the bench, with the host 130 m and 220 m away, the people near the
joiner moved as much with both settings off (18 % and 15 % of the samples) as with both on (18 % and 14 %): the bench does not make
that fault, so it cannot show that the skeletons are not needed. Updating only the people near the partner won back half of it (69.5
against 66.0 and 73.1). `mp_w225_far_npcs off` on the host turns both off for a try in a real session.

**The scoreboard** (one run each; the earlier two of 0.67.2 beside them):

| | in place | same action | pulls a body-minute | the mod's time a host frame |
|---|---|---|---|---|
| 0.67.2, two earlier runs | 93.8 / 94.2 % | 87.4 / 87.0 % | 0.03 / 0.02 | 2.3 / 2.3 ms |
| 0.67.2, today | 95.4 % | 86.5 % | 0.03 | 2.2 ms |
| 0.67.3 | 93.6 % | 85.4 % | 0.00 | 2.8 ms |

The last row is not a fair pair: another program began a long build on the same PC a third of the way in. Until that minute the mod's two
dearest calls cost what they do in 0.67.2 (1.5 and 1.4 ms against 1.6 and 1.4), after it 2.4 and 2.1. In the smoke, talk and held runs of
this build, without that program, they cost 1.3 to 1.6 and 1.1 to 1.4. So no slowdown of our own was found; the small loss in "in
place" and "same action" was not measured again.

**One join hung** in 74 recorded loads: the joiner's game read every texture and its next step never came. No cause; known issue.

**Talk and trade by each player**, on the final code: a talk, a trade with its screen, and a talk the game forces, all by the host and
all by the joiner; five things dropped by one and taken by the other, none lost, none doubled (the host had no food to drop).

**What the bench judge flagged**: "one player moved alone" in the runs where the scene itself teleports one player. Nothing else.

No soak was run: the build is a release candidate by this project's own rule, for the maintainer and the testers, not for the public.

## 6. The installer

`tools/Build-Installer.ps1` runs the tests, a trial install and a live save round trip, checks that every assembly says the version, and
signs. It does **not** start a game on the files it has just packed: the round trip runs on whatever build the bench has up. So the
installer's own files were put on the bench by hand and the running games asked.

Two running games on the files of `KingdomComeTogether-Setup-0.67.3-418adc6-2612280453.exe` said, on both sides:

- `MP-BUILD version=0.67.3 build=418adc6-2612280453`
- `MP-OFFICIAL official=1 text="Official build 0.67.3" reason="signed by the project's key; every file as signed"`

On those files the join, the loot that comes back and the cut connection passed. One conversation did not begin: the game cancelled the
host's request ("timed out") soon after the load; the same person talked in the earlier runs of the same code.

The installer carries the notes as they were at its commit; this section and the scene's last two runs were written after it.

## 7. Hours and usage

Limits: twelve hours, closing from hour ten; 50 % of the week's usage, closing at 45 %. Used: a little under eleven hours, closing begun
in hour ten; the week's meter stood at 38 % at the start and 42 % at the end. Two fresh readers were the last helpers.
