# WO-230 — 0.66.6: a cutscene either player starts is a cutscene both play (and the crash at a scene's start)

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of the 0.66.5 session, [bench] measured on the bench (two copies of
the game on the maintainer's PC, joined through our relay), [frames] seen in frames of the two bench windows taken side by side,
[reasoned] an inference, said as one. "Shipped" is a build with every switch on; "the twin" is the same build with the named
switch off (`KCDMP_TEST_W230_OFF`). "Control" is `main` as the order found it (`baee96e`, 0.66.5's code). Run names are the
bench's own; their logs, frames and sheets are in the WO's notes.

Both WO-230 mechanisms are **on** by default, each with a console switch; `mp_w230_status` lists them:
`mp_w230_scene_both`, `mp_w230_step_thread`.

## 0. The schedule as it went

Hour 0 = 2026-12-12 00:10; hour 12 = 12:10 (no new work after it); end 14:10.

| phase | box | as it went | push |
|---|---|---|---|
| P0 setup | 00:10–01:10 | the verified backup and the save list (1,171 files), the session's five bundles copied and read (every line the order quotes confirmed), the host's save of the second crash staged; crash B's first one-copy checks (00:20–00:32); the control scoreboard run on `main` (done 01:08) | — |
| P1 a cutscene either starts | 01:10–06:40 | the twin first (01:16), then seven working builds, each fixing what the last one's run showed; the tool stood still 03:27–03:35 (a usage limit). The last two faults (the listening host's clock; the joiner left behind after a scene the host walked into) were fixed at 04:58 and 06:44. Gates and push at 06:52 — **12 minutes over the box** | `ef2ddc8` |
| P2 the crash | –09:40 | its question was answered inside P1's hours, while the bench ran P1's scenes: the game alone (01:46), the two probes (03:06, 03:36); the fix was built at 04:16. Walk-ins 04:16–08:33, the twin 07:45 | the findings so far (this document, sections 0–3) |
| P3 the chain, the look ahead, the re-checks | –12:10 | to come | — |
| P4 build, documents, push | 12:10–14:10 | to come | — |

**What was cut or fell short**, each written where it belongs: written with the last push.

**No gate run was made at hour 0.** The order asks for the no-input-capture gate "first and last": the first full gate run of
this order (with that gate first and last in it) was the one before the first push, 06:44. Nothing was built into a pushed or
shipped state before it; the bench's tools between hour 0 and then were WO-229's, gated in that order, plus this order's
harness scripts, which the 06:44 run checked.

## 1. Conduct

- No agents were used. Keys and mouse were sent to the two bench windows only, by the bench's own tools (send only; nothing reads
  input). Every screenshot is of a bench window, host and joiner side by side.
- The field bundles were read for counts, clock times and the game's own names; nothing of them is quoted that names a person.
- Real saves were only read. One verified backup was made at the start; after every bench run the real saves were compared with
  the start list (section 8).
- **Reports to the game's maker.** Two of the checks of crash B ran the game without our DLL, on purpose, from a copy of the
  host's save (`nomod1`, `bv-none2`); the game crashed both times and its own crash reporter sent its report each time. Two
  reports, no more.

## 2. A — a cutscene the joiner starts (`mp_w230_scene_both`)

### 2.1 What the field session showed, and why [field] [binary] [code]

Every line the order quotes was found in the bundles as quoted (the joiner's clock is about 5 s ahead of the host's). The cause,
from the quest's own data:

- The scene's quest module (`…cin_m0620t_natroskach__ptacek_execution`) has two inputs. Each goes through a **Select** node that
  puts the scene's name into the cutscene handler's holder and then pulses the handler's enqueue. The handler has `AutoPlay`
  off: before the play the quest moves the world's time to 18:00, sets the weather and loads the scene's people; after it, time
  to 07:00, the weather, the healing and the conversation that follows.
- The joiner's conversation step (`pustit_cs_pozdeji`) ran that module on his game. Two things reached the host's game:
  1. WO-194's "start my scene on your side" pulsed the handler's enqueue input **directly**. The Select had never run in the
     host's world, the holder was empty: `fired, no enqueue followed (handler state 0)`, then `refused … a bystander`.
  2. The replay of the joiner's step ran the Select in the host's world — the holder now right — and then the node gate left the
     handler itself out (`host-scene SceneStarter - target=unknown`: a scene handler was never run from a partner's replayed
     step).
- So the host's world never queued the scene, never loaded its people and never played it; the joiner's game played its own copy
  with nobody in it for 358 s, his clock stood (a cutscene holds the clock) while the host's ran on, and the leash's hold ran out
  after 60 s.

### 2.2 What was built [code]

One rule: **the scene is the host's world's.** Whoever's step asks for it, the host's world queues it, loads its people and plays
it; the joiner's copy plays with the host's.

- **The gate** (the DLL): a scene handler reached by the partner's replayed step runs in the host's world — its own handler, its
  own queue, the engine's own thread. Everything else of the replay is gated as before.
- **The start** (the host's agent): the partner's "my quest queued scene X" is answered from the replay's own enqueue. The DLL
  marks an enqueue that ran inside a replayed step, so it is known as the partner's whichever arrives first, the enqueue or his
  message (run `p1d-on1`: the enqueue came first, the host was not placed and did not listen; fixed, `p1e-on1`).
- **The joiner's copy** is held at its start until the host's copy runs (the hold WO-194 had for self-playing scenes, now for
  every scene the host's world plays), then follows the host's copy by speed; a copy that starts behind runs up to 1.35× for its
  first 20 s (it used to close at 1.1× at most).
- **The people.** While a scene plays, the mod writes nothing to the scene's own bodies on either game: no stream, no dressing
  (`W226-DRESS` waits for the scene's end), no hide or show of the world's people that the scene took over.
- **The leash** has no hold cap against a player in a cutscene.
- **After the scene** the player who was elsewhere is put beside the one the scene left in place (checked for room, WO-229's
  placer), the clocks are read against each other, and control comes back with the scene's own release.
- **The conversation that starts by itself** after the scene: the partner listens from its first line. A host who listens to his
  partner's conversation holds his world's clock as in a conversation of his own (the talker's game holds its clock by the game's
  own rule; before, the host's ran on — 15 game-minutes in the first minute, `p1e-on1`).
- **Faders and cards.** A fader or a text card that each player's own quest shows is shown once on each game by that game's own
  quest; the mod no longer adds a second play on the joiner (`p1c-on1`: two plays of the fader on the joiner). After a card that
  puts both players on one spot, the joiner's Henry steps off it.

### 2.3 Results against the bars [bench] [frames]

The bench scenario is the field's own: the pair from the copy of the host's save of that evening; the joiner in the room, given
the medicine, talks to the woman and takes the field's row; the host 85.7 m away ("field"), beside him ("beside"), or the host
starts the scene himself — by the same conversation ("host") or by walking into the room with the medicine ("walk", section 3).
Builds `p1a`…`p1g` are this order's working builds; `p1g` is the code as shipped. A fault found in a run and fixed in the next
build is in the table as found.

**The twin** (`p1a-twin1`, `mp_w230_scene_both` off) is the field line for line: the joiner's quest queues the scene, the
host's game answers `fired, no enqueue followed (handler state 0)` and `refused … a bystander`, the gate leaves the handler out
(`host-scene SceneStarter - target=unknown`), the joiner's game plays the scene for 359 s with the host in the store room, and
the conversation that follows starts without the host. **It fails, as it must.** One part of the field it does not show: the
bench joiner's scene has its people (the scene's own cast loads on the joiner's game in the twin too; the field joiner's log has
the same loads), so "nobody in it" is not reproduced on the bench and is not claimed fixed from frames of the twin.

| run | build | who starts it, where the other is | the host's start after the joiner's step | in step after 10 s (median / worst, samples over 1 s) | one play, one end on each | the other placed after | clocks after (+2 … +60 s, game-seconds) | the conversation that follows: the partner listens |
|---|---|---|---|---|---|---|---|---|
| `p1a-on1` | p1a | joiner's talk, host 100 m | **4.07 s** (the answer waited on the lane the replay arrives on; fixed in p1b) | 0.04 / 0.41, 0 | plays yes; the run ended mid-scene (the bench window was refused the foreground for 3 min) | — | — | — |
| `p1b-on1` | p1b | joiner's talk, host 85.7 m | 1.42 s | 0.07 / 0.42, 0 | yes | host placed 0.2 s after the end; **the joiner then put back 49 m** by two faults of the end (fixed in p1c): 49.4 m at +2 s, 1.5 m from +10 s | **+46,880 at +2 s** (a night apart until set; fixed in p1c), then +72 … +819 | **not listened** (asked a second before the host was placed; fixed in p1c) |
| `p1b-be1` | p1b | joiner's talk, host beside him in the room | 1.26 s | 0.11 / 0.55, 0 | yes | 1.5 m (the same two faults for 8 s) | +46,880 at +2 s, then +89 … +841 | **not listened**; one "held" line on the joiner, 4.7 s (the scene bus stood behind the joiner's one queue; fixed in p1c) |
| `p1c-on1` | p1c | joiner's talk, host 85.7 m | 1.13 s | 0.09 / 0.53, 0 | yes | host 1.6 m, 0.2 s after the end | +28 … +903 (as above) | from 0.36 s, 100 % of 187 s |
| `p1c-host1` | p1c | host's talk, joiner 52.5 m | — | 0.06 / 0.58, 0 | yes | **joiner not placed: 52.5 m** (fixed in p1g) | 0 | from 0.24 s, 100 % |
| `p1d-on1` | p1d | joiner's talk, host 85.7 m | 0.45 s | 0.06 / 1.10, **1** | yes | **host not placed: 85.7 m** (the replay's enqueue came before the partner's message; fixed in p1e) | +71 … +892 | not listened (the same cause) |
| `p1e-on1` | p1e | joiner's talk, host 85.7 m | 1.35 s | 0.03 / 0.36, 0 | yes | host 1.6 m, 0.2 s | +31 … +901 (fixed in p1f) | from 0.41 s, 100 % of 192 s |
| `p1e-walk1` | p1e | host walks in, joiner 85 m | — | 0.09 / 1.30, **2** (catch-up raised to 1.35×, p1f) | yes | **joiner not placed: 89.2 m** (fixed in p1g) | −22 | from 1.21 s, 99 % of 191 s |
| `p1f-on2` | p1f | joiner's talk, host 85.7 m | 1.44 s | 0.05 / 0.45, 0 | yes | host 1.6 m, 0.3 s | **−1 at all four** | from 0.36 s, 100 % of 189 s |
| `p1f-walk2` | p1f | host walks in, joiner 85 m | — | 0.08 / 0.68, 0 | yes | **joiner not placed: 89.2 m** (fixed in p1g) | 0 | from 1.11 s, 99 % |
| `p1g-walk3` | p1g | host walks in, joiner 85 m | — | 0.09 / 0.58, 0 | yes | joiner 1.6 m, 2.7 s after his copy's end | −5 | from 0.49 s, 100 % of 195 s |
| `p1g-walk4` | p1g | host walks in, joiner 85 m | — | 0.06 / 0.66, 0 | yes | joiner 1.6 m, 6.2 s after the host's scene ended | −25 | from 0.60 s, 99 % |
| `p1g-walk5` | p1g | host walks in, joiner 85 m | — | 0.09 / 0.93, 0 | yes | joiner 1.6 m, 8.4 s after the host's scene ended | a night apart for 6.4 s (the first read of the two clocks got no answer; set at the second), then 0 | from 1.39 s, 99 % |

In every run: `W226-DRESS` lines inside the scene 0 on each game (the mod touching the scene's bodies: 0), leash pulls 0, `no
entity of that name here` 0, "held" or "your partner is in a scene" lines 0 from p1c on (one each in `p1a-on1` and `p1b-be1`), crashes 0. Frames of the two windows
side by side every 10 s (36–40 pairs a run): the same shot with its people on both.

Against the order's counts:

| bar | asked | got |
|---|---|---|
| field: the joiner's talk starts it, the host 85 m away | 5 | 6 runs over six builds (the table); each of the first five showed a fault that the next build fixed, and the sixth, `p1f-on2`, met every bar. On the final code: not run yet at this push. |
| the host beside the joiner | 3 | 1, on an early build with that build's faults (`p1b-be1`). On the final code: not run yet at this push. |
| started by the host | 3 | 6: by his own talk once (`p1c-host1`), by walking in five times (`p1e-walk1`, `p1f-walk2`, `p1g-walk3`, `p1g-walk4`, `p1g-walk5`); the last three on the final code, with the joiner put next to the host afterwards |
| a fader started by the joiner's step | 3 | 3 on the last three builds (`p1d-on1`, `p1e-on1`, `p1f-on2`): shown once on each game, the two 1.4–2.3 s apart. A fourth, `p1c-on1`, showed it twice on the joiner (the fault the later builds fix) |
| a text or skip-time card started by the joiner's step | 3 | 2 (`p1g-card4`, `p1g-card5`): the joiner buys a horse from the groom at Semin and the card `horseBuying_skipTime_transaction_groom` plays once on each game, the host's 2–3 s before the joiner's (the joiner's own conversation ends first); the host is put on the joiner's spot by the card and the joiner steps 1.1 m off; the time the card passes (about an hour and a half) is passed on both, the clocks 4–18 game-seconds apart three seconds after it; no black, no "held" line. The field's own card (`…_transaction_sedivka`) is another branch of the same purchase that the bench's path did not take; three earlier tries did not reach any card (the bench's joiner had no money) |
| the twin fails | yes | yes |

What the runs show that is **not right yet**, as measured:

- **The joiner's copy starts 2.0–2.8 s after the host's** (its own load of the scene's people) and catches up by speed, never
  above 1.35×; within the first 10 s of a scene the two can be more than a second apart. After that: within 1 s in every sample
  of the last four runs.
- **A far joiner's copy of a scene the host started is let go 5–7 s after the host's** (`p1e-walk1` 5.3 s, `p1f-walk2` 7.0 s,
  `p1g-walk3` 6.4 s). It is the game's own wait: after the scene its camera goes back to the joiner's Henry, 90 m off, and the game
  waits for the world there (`Readiness observer 'InteractiveScenePlayer' … started async waiting`, 6.7 s on the bench; the host's
  game has no such line). The mod lifts the black 3.2 s in (WO-228's watchdog); the joiner is put with the host 2–3 s after his
  copy's end. In `p1g-walk4` the game's wait was short (the joiner's copy ended 0.55 s after the host's) and the joiner was put with the host 6.2 s after the host's scene ended; in `p1g-walk5` 8.4 s, and his clock stood a night behind for 6.4 s. Both wait behind the same thing: when the host's scene ends, the host's game sends its 81 people again and the joiner's game works through those rows for 5–6 s (`MP-W207-Q lag_ms=6484 waiting=191`). A conversation that starts by itself is heard from its first line through this, but its picture on the joiner's screen is empty for its first seconds (frames of `p1g-walk4`: the hall without its four people 6 s in, right 13 s in).
- **The fader after the conversation** is shown once on each screen, but not at one time: 1.4–2.3 s apart when the joiner
  talked, 4.3 s when the host talked (`p1g-walk3`: the joiner's black from 0.8 s after the host's ended, for 4.0 s, and his
  control 7 s after the host's — the joiner's copy of the fader waits 2 s for a positioning that does not come).
- **The talker's clock.** The game holds the clock of the player who talks. A listening host's clock now stands with it
  (`p1f-on2`: −1 game-second at +2, +10, +30 and +60 s; before: +901 at +60 s).

## 3. B — the crash when the host walked into the scene's start (`mp_w230_step_thread`)

### 3.1 The question the order asks first [field] [binary] [bench]

**What is the tree, and who removes an entry while it is walked?** The tree belongs to the game's quest log (`C_UIQuestLog`): for
every quest, one entry per objective that has a mark on the compass. When an objective changes, the quest log's listener
(`GUIModule+0x61b60` in this build) walks the quest's entries and takes the changed objective's marks off the compass.
**The quest log removes the entry itself, on the same thread, from a second walk nested inside the first.** Read from a bench
probe that logged every listener call with its call chain (run `p1d-probe1`; one worker thread for all of it), innermost first:

    the listener, for 'dones_lek_zpatky_tomasovi'            (the second objective change)
      < QuestModule < ConceptModule (the whole step of hledani_leku.areatrigger17) < RPGModule+0x26c995 < +0x26c139
      < XGenAIModule+0x1ca7340 … +0x1c6d408                  (the AI module looks at the areas again)
      < GUIModule+0xbec6c < GUIModule+0x25feae               (C_UICompass: taking one mark off the compass)
      < GUIModule+0x63cf4 < +0x63b5b < +0x61ba5              (the walk of the FIRST listener call, for 'dostan_se_k_tomasovi')
      < QuestModule < ConceptModule (the step of u_tomase.areatrigger2) < RPGModule+0x26c995 < +0x26c139
      < XGenAIModule+0x1ca7340 … < an AI job on a worker thread

Taking a mark off the compass calls into the AI module, which delivers the player's entry into the room to the **next** trigger
watching that room; that trigger's whole step — objective done, reward, the scene queued — runs inside the first walk; its own
walk erases the quest's entries; the first walk then steps to an entry that is gone (`GUIModule+0x63d2f`, a read of freed
memory: whether it faults depends on what took the memory since).

**Is it ours?** The code that faults is the game's, and so is every frame of the chain; our two hooks in it (the trigger tap
and the node gate) pass through.

| run | what ran | result |
|---|---|---|
| field, twice | 0.66.5, the host walks in | crash at `GUIModule+0x63d2f`, worker thread |
| `one1` | the mod and its agent hosting, no joiner; the copy of save388 | crash, the same address |
| `nomod1` | our DLL not loaded, no agent; the mod's files in the game's folder | crash, the same instruction (the game's own report) |
| `nomod2` | no mod file at all | no crash, the scene played |
| `bv-none2` | no mod file at all | crash, the same instruction; the game's own dump shows the same chain without our hooks |
| `p1c-probe1` | the mod with the probe | crash; the probe's lines show the nested walk |
| `p1d-probe1` | the mod with the probe | the same nested walk, no fault, the scene played |

So from this save the game faults with or without the mod (4 of these 6 bench runs, 2 of 2 in the field; the twin of section
3.3 makes it 5 of 7).

**Does the unmodded game run a trigger-started step on a worker thread?** Yes. The AI module delivers area entries inside its
jobs, and the trigger's step runs there (the game's own dump of `bv-none2`: the main thread waits for the AI jobs, the step is on
a worker). The thread is not the fault: both walks are on the one thread.

**What is ours is the state the save is in.** In the game alone the player enters the room (trigger `u_tomase.areatrigger2`,
objective 'dostan_se_k_tomasovi') long before he can bring the medicine (`hledani_leku.areatrigger17`): one trigger has work per
entry. In the session the **joiner** entered the room and talked. His own room trigger is not run on his game (WO-208: "the
host's world decides") and the host's world never ran it, because the host's body had not entered: the joiner's log says so five
times between 22:14 and 22:46 (`WO200-QUIET host-differs: …u_tomase.areatrigger2 :: OnEnter dropped here; nothing of its closure
… came from the host in 30 s`). His conversation, replayed in the host's world, moved the quest on all the same. When the host's
body then entered with the medicine, **both** triggers had an objective to finish in one entry — a state the game alone does not
reach, and the one in which its quest log walks into itself.

### 3.2 What was built [code]

`mp_w230_step_thread` (on): the DLL finds the quest log's listener by its own bytes (61 of them, two operands left open; exactly
one match or no hook) and counts its calls on the calling thread. A quest step — a trigger's output pulse — that arrives while
the quest log is telling an objective's change on that thread **waits**, and is run by the same thread as soon as that telling
and the step it belongs to are done: the order two separate entries would have had. Nothing of the game is patched around; the
listener runs as it is. With the switch off the step runs at once, as the game runs it (the twin).

    W230-STEP …hledani_leku.areatrigger17 :: OnEnter arrived inside the quest log's telling of an objective's change (thread N): it waits until that is done
    W230-STEP …hledani_leku.areatrigger17 :: OnEnter runs now: the quest log's telling it arrived in is done

**Open, not changed here (the maintainer's call).** The joiner's own entry into a quest area is still not an entry of the shared
world: a trigger that watches the player is run by the host's body only. That is what let the quest get ahead of the host's
triggers. The fix above makes the catch-up safe; it does not make the joiner's entry count. Until then: what avoids the state in
play is the host entering such a place first, or the partner starting the step from a conversation (as in the session).

### 3.3 Results against the bars [bench] [frames]

The walk-in is the field's: the pair from the copy of the host's save, the joiner in the room without the medicine, the host
85 m off with the medicine in his bag, walked through the door by the bench's keys.

| run | build | `mp_w230_step_thread` | at the door | the scene |
|---|---|---|---|---|
| `p1e-walk1` | p1e | on | `…areatrigger17 :: OnEnter arrived inside the quest log's telling … it waits`, `runs now` 2 ms later, the same thread | played on both screens with its people, to its end; no crash |
| `p1f-walk2` | p1f | on | waits, runs 2 ms later, the same thread | played on both, to its end; no crash |
| `p1g-walk3` | p1g | on | waits, runs, the same thread | played on both, to its end; no crash; the conversation, the fader and the walk after it (section 4) |
| `p1g-walk4` | p1g | on | waits, runs, the same thread | played on both, to its end; no crash |
| `p1g-walk5` | p1g | on | waits, runs, the same thread | played on both, to its end; no crash; the conversation, the fader and the walk after it |
| `p1g-walkT` | p1g | **off (the twin)** | `a quest step arrived inside the quest log's telling … and runs at once, as the game runs it: mp_w230_step_thread is off` | **the host's game closed 0.5 s later: access violation at `GUIModule+0x63d2f`, the thread of that step** — the field's address |

| bar | asked | got |
|---|---|---|
| the host walks to the spot, the scene starts and plays on both screens with its people, no crash | 5 of 5 | **5 of 5** (`p1e-walk1`, `p1f-walk2`, `p1g-walk3`, `p1g-walk4`, `p1g-walk5`; the step-order code is the same in the three builds). In each the step waited and ran on the same thread, the scene played on both screens to its end (36–38 frame pairs a run, the same shots with their people), and no game closed |
| the twin crashes, or the findings say why there is none | | **it crashes** (`p1g-walkT`), at the field's address, on the first try |
| one more scene started by the host walking into a trigger, from the newest save | 3 of 3 | **not reached at this push.** The only walk-in scene on the story's way from the newest save is the arrival at Nebakov, which the story starts after a ride with an escort; a bench probe of that place is still to run |
| the map pin: related or not, from evidence | | not related (section 3.5); nothing changed |

Without the fix the game closed at this door in 5 of 7 bench tries (with the mod 3 of 4, the game alone 2 of 3) and 2 of 2 in
the field; with it, in 0 of 5.

What this does **not** show: the fix was tried at one of the story's forty places of this shape (section 3.4), the one the
session found. It acts on the shape, not on the place — any step that arrives inside the quest log's telling waits — but no
second place was walked into on the bench.

### 3.4 How common the shape is [binary]

From the game's quest data (21,649 graphs): 1,717 triggers a body walks into have a wired output; the step of 813 of them writes
the quest log (an objective's state or a reward), of 52 queues a cutscene, of **40 does both** — crash B's shape, 37 of them with
the player among the watched. The field's own trigger is one of the 40.

### 3.5 The map pin [field] [code] [bench]

`WO171-MARK pin … (the mark is made again)` is written when the pin's **picture** changes — the partner's heading, in eight
directions — or its label. The 1,780 such lines in the host's bundle are 1,780 turns of the partner, not a rebuild of an
unchanged pin once a second. It is not related to the crash: the game alone faults from this save with no pin anywhere; the tree
that is walked is the quest log's own, of objectives' marks; and the walk that frees the entry is on the faulting thread itself.
No fault of its own was found; nothing was changed.

## 4–10. To follow

The chain, the look ahead, the re-checks on the final build, the thread and lock audit, the saves, gates, disk and pushes, the
README block and the installer are written with Phases 3 and 4 of this order.
