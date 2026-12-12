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
| P2 the crash | –09:40 | its question was answered inside P1's hours, while the bench ran P1's scenes: the game alone (01:46), the two probes (03:06, 03:36); the fix was built at 04:16. Walk-ins 04:16–08:33, the twin 07:45 | `e8a031d` |
| P3 the chain, the look ahead, the re-checks | –12:10 | the chain's own runs were made inside P1's and P2's hours (the walk-ins and `p1g-on3`, section 4). The re-checks from 09:17: the wedding's chain and the rescue (the joiner's game closed, 09:39), four rejoins (09:50–10:14), one scoreboard run (10:14–10:48), the chain and rescue again (the same closed game, 11:10); its cause read from the dump, the binary and the logs by 11:19; the fix built 11:20 and checked 11:22–11:55, built again with a wider bound and checked 11:56–12:26 (started before hour 12). Gates 12:27, push 12:34 — **after the box's end and after hour 12**; nothing new was started after 12:10 | `34d0525` |
| P4 build, documents, push | 12:10–14:10 | VERSION set to 0.66.6, the documents written, gates 12:35–12:40, push 12:42; the installer built from that commit 12:43–12:57 by the release-candidate path and signed (section 10); the last no-input-capture run 12:58; this document's last lines and a last push | `35af6ca`, `b2239db`, and a one-sentence correction |

**What was cut or fell short**, each written where it belongs: the card started by the joiner's step **2 of 3** (the third try not run); the field scene by the joiner's talk **2 runs clean of the 5 asked** on the last code (six more on earlier builds, each with a fault the next build fixed) and the host beside **1 of 3**; the second walked-into scene of Phase 2 **not reached**; the chain's last link, the chamberlain's tour, **not walked** (his place was read in both games, section 4); the look ahead: the ride and the siege **not played**, the probe at Nebakov's gate **not run** (section 5); of the re-checks: the duel, the second scoreboard run and the talk-and-trade check **not run** — their bench time went to the closed game the re-checks found (section 6.1); the control run and the twin run for that fault **not run** (its cause was read from the logs instead). Phase 1's push was 12 minutes over its box and Phase 3's push came after its box and after hour 12 (the fix of section 6.1 and its two checks)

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
Builds `p1a`…`p1g` are this order's working builds; `p1g` is the code pushed as `ef2ddc8`. **The shipped code is `p1g` plus one rule in the agent**, made at hour 11 after the
re-checks found a fault (section 6.1); "the final code" in sections 2 to 4 means `p1g`, and none of their runs was repeated
after that rule. The rule only keeps the mod from playing a copy that the game's own quest queued less than 30 s before; in
the logs of the `p1e`–`p1g` runs of these sections the mod's play fired for no such copy. A fault found in a run and fixed in the next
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
| `p1g-on3` | p1g | joiner's talk, host 85.7 m | 1.35 s | 0.06 / 0.47, 0 | yes | host 1.6 m, 0.2 s | **0 at all four** | from 0.33 s, 100 % of 194 s |
| `p1g-be1` | p1g | joiner's talk, host beside him in the room | 1.34 s | 0.04 / 0.43, 0 | yes | host 1.6 m, 0.2 s (the scene had left him 51.8 m off) | +11 at +2 s, then 0 | from 0.51 s, 100 % |

In every run: `W226-DRESS` lines inside the scene 0 on each game (the mod touching the scene's bodies: 0), leash pulls 0, `no
entity of that name here` 0, "held" or "your partner is in a scene" lines 0 from p1c on (one each in `p1a-on1` and `p1b-be1`), crashes 0. Frames of the two windows
side by side every 10 s (36–40 pairs a run): the same shot with its people on both.

Against the order's counts:

| bar | asked | got |
|---|---|---|
| field: the joiner's talk starts it, the host 85 m away | 5 | 6 runs over six builds (the table); each of the first five showed a fault that the next build fixed, and the sixth, `p1f-on2`, met every bar. On the final code: `p1g-on3`, every bar met: the host's copy started 1.35 s after the joiner's step, in step within 0.47 s after the first ten seconds, the host put beside the joiner 0.2 s after the end, the clocks the same at +2, +10, +30 and +60 s, the conversation listened to from 0.33 s. **Two runs met every bar (`p1f-on2`, `p1g-on3`); five were asked** |
| the host beside the joiner | 3 | 1, on an early build with that build's faults (`p1b-be1`). On the final code: `p1g-be1`, every bar met (in step within 0.43 s, the host beside the joiner 0.2 s after the end, the clocks 11 game-seconds apart at +2 s and the same from +10 s, the conversation listened to from 0.51 s). **One run met every bar; three were asked** |
| started by the host | 3 | 6: by his own talk once (`p1c-host1`), by walking in five times (`p1e-walk1`, `p1f-walk2`, `p1g-walk3`, `p1g-walk4`, `p1g-walk5`); the last three on the final code, with the joiner put next to the host afterwards |
| a fader started by the joiner's step | 3 | 4 on the last four builds (`p1d-on1`, `p1e-on1`, `p1f-on2`, `p1g-on3`): shown once on each game, the two 0.3–2.3 s apart. A fourth, `p1c-on1`, showed it twice on the joiner (the fault the later builds fix) |
| a text or skip-time card started by the joiner's step | 3 | 2 (`p1g-card4`, `p1g-card5`): the joiner buys a horse from the groom at Semin and the card `horseBuying_skipTime_transaction_groom` plays once on each game, the host's 2–3 s before the joiner's (the joiner's own conversation ends first); the host is put on the joiner's spot by the card and the joiner steps 1.1 m off; the time the card passes (about an hour and a half) is passed on both, the clocks 4–18 game-seconds apart three seconds after it; no black, no "held" line. The field's own card (`…_transaction_sedivka`) is another branch of the same purchase that the bench's path did not take; three earlier tries did not reach any card (the bench's joiner had no money) |
| the twin fails | yes | yes |

What the runs show that is **not right yet**, as measured:

- **The joiner's copy starts 2.0–2.8 s after the host's** (its own load of the scene's people) and catches up by speed, never
  above 1.35×; within the first 10 s of a scene the two can be more than a second apart. After that: within 1 s in every sample
  of the six runs of the last two builds (0.05–0.09 s at the median, 0.93 s the worst).
- **After a scene the host started, a far joiner is free and beside the host 6–9 s after the host** (`p1g-walk3` 9.0 s,
  `p1g-walk4` 6.2 s, `p1g-walk5` 8.4 s). Two things add up, each measured:
  1. *The game's own wait.* After the scene the joiner's camera goes back to his Henry, 90 m off, and the game waits for the
     world there before it lets his copy go (`Readiness observer 'InteractiveScenePlayer' … started async waiting`): 0.5–7 s on
     the bench (`p1e-walk1` 5.3 s, `p1f-walk2` 7.0 s, `p1g-walk3` 6.4 s, `p1g-walk4` 0.55 s, `p1g-walk5` 1.4 s after the
     host's). A host who stands far from a scene the joiner started has the same wait, about 0.8 s. The mod lifts a black
     that stays 3.2 s (WO-228's watchdog).
  2. *The joiner's one queue.* When the host's scene ends, the host's game sends its 81 people again and the joiner's game
     works through those rows for 5–6 s (`MP-W207-Q lag_ms=6484 waiting=191`); the host's new place and the answer to the
     clock read arrive behind them. So the joiner is put with the host 2.7–7 s after his own copy's end, and in `p1g-walk5`
     his clock stood a night behind for 6.4 s (the first read of the two clocks got no answer; set at the second).
  A conversation that starts by itself is heard from its first line through this, but **its picture on the joiner's screen
  is empty for its first seconds** (frames of `p1g-walk4`: the hall without its four people 6 s in, right 13 s in).
- **The fader after the conversation** is shown once on each screen, but not at one time: 0.3–2.3 s apart when the joiner
  talked, 4.3 s when the host talked (`p1g-walk3`: the joiner's black from 0.8 s after the host's ended, for 4.0 s, and his
  control 7 s after the host's — the joiner's copy of the fader waits 2 s for a positioning that does not come).
- **The talker's clock.** The game holds the clock of the player who talks. A listening host's clock now stands with it
  (`p1f-on2`: −1 game-second at +2, +10, +30 and +60 s, `p1g-on3`: 0; before: +901 at +60 s).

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
| one more scene started by the host walking into a trigger, from the newest save | 3 of 3 | **not reached: 0 of 3.** The only walk-in scene on the story's way from the newest save is the arrival at Nebakov, which the story starts after a ride with an escort; the bench cannot ride that road, and the probe of that place was not run (section 5) |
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

## 4. The chain [bench] [frames]

The chain is the field's: the scene of section 2 (started by the joiner's talk, or by the host walking in), the conversation
with the lord of the castle that starts by itself when the scene ends, the fader `nebakovPruzkum_questStart` the conversation
ends with, and what follows it. Each run is one pair from the copy of the host's save, played to the fader and on to the
run's end. "Black" is the joiner's screen black with no scene running on the host (WO-228's measure; the bar is under 5 s).

| run | build | started by | the scene: one start, one end on each | after the scene: apart, clocks (game-s) | control after the scene | the conversation: the other listens | the fader: once on each, apart | after the fader: apart, clocks | longest black | "held" lines, trespass reports at the hand-offs, crashes |
|---|---|---|---|---|---|---|---|---|---|---|
| `p1e-on1` | p1e | the joiner's talk | yes | 1.6 m; +31 … +901 (the host's clock ran on while he listened; fixed in p1f) | host placed 0.2 s after the end | from 0.41 s, 100 % of 192 s | yes, 1.4 s | one spot, the joiner steps 1.1 m off | 1.3 s | 0, 0, 0 |
| `p1e-walk1` | p1e | the host walking in | yes | **89.2 m** (the joiner not placed; fixed in p1g); −22 | the joiner's copy let go 5.3 s after the host's | from 1.21 s, 99 % of 191 s | yes | one spot (the step-off read heights; fixed in p1f) | 2.7 s | 0, 0, 0 |
| `p1f-on2` | p1f | the joiner's talk | yes | 1.6 m; −1 | host placed 0.3 s after the end | from 0.36 s, 100 % of 189 s | yes, 2.3 s | 1.1 m; 39 game-s | 3.0 s | 0, 0, 0 |
| `p1g-walk3` | p1g | the host walking in | yes | 1.6 m; −5 | **the joiner's copy let go 6.4 s after the host's, placed 9.0 s after** | from 0.49 s, 100 % of 195 s | yes, **4.3 s; the joiner's control 7 s after the host's** | 1.0 m; 40 game-s | 4.0 s | 0, 0, 0 |
| `p1g-walk5` | p1g | the host walking in | yes | 1.6 m; **a night apart for 6.4 s**, then 0 | **the joiner's copy let go 1.4 s after the host's, placed 8.4 s after** | from 1.39 s, 99 % of 189 s | yes; **the joiner's control about 5 s after the host's** | 1.0 m; 36 game-s | 3.2 s | 0, 0, 0 |
| `p1g-on3` | p1g | the joiner's talk | yes | 1.6 m; 0 | host placed 0.2 s after the end | from 0.33 s, 100 % of 194 s | yes, 0.3 s | 1.0 m; 37 game-s | 0.8 s (the host's own: 3.8 s) | 0, 0, 0 |

**Against the bar** (three runs end to end, one started by the joiner's conversation and two by the host's trigger; at every
hand-off both within 5 m, one clock within two game-minutes, control within 2 s, the longest black under 5 s, one start and
one end per scene per game, "held" lines 0, trespass reports 0, no crash): three runs of the final code played it end to end to the fader — `p1g-on3` (the joiner's conversation), `p1g-walk3` and `p1g-walk5` (the host's trigger). **`p1g-on3` met every bar; the two host-started runs missed "control within 2 s", and one of them "one clock" for 6.4 s.** The tour after the fader was not walked.

- **Met in every run of the final code:** both within 5 m at every hand-off once placed (1.0–1.6 m); one start and one end of
  every scene and fader on each game; the longest black under 5 s (3.2–4.0 s; each is the fader's, lifted by WO-228's
  watchdog); "held" lines 0; no crash. Trespass reports at the hand-offs 0 (one line in `p1g-walk5` at the join, two minutes
  before the scene, "nobody saw it: no crime": the bench joiner's join spot is inside the castle).
- **Not met: control within 2 s.** When the host starts the scene and the joiner stands far away, the joiner is free and
  beside the host 8–9 s after the host; after the fader, 5–7 s after the host (section 2.3 has both causes as measured). When
  the joiner starts it, the host is beside him 0.2–0.3 s after the scene and the faders are 1.4–2.3 s apart.
- **Not met once: one clock.** In `p1g-walk5` the joiner's clock stood a night behind the host's for the 6.4 s between the
  scene's end and the mod's second read of the two clocks (the first read got no answer from the joiner's game, busy with the
  rows of the host's 81 people). In every other reading of the final code the two are within 40 game-seconds.

**The walk the fader sets off — the chamberlain's tour — was not walked.** The bench's two players stand where the fader
leaves them; nothing on the bench follows a walking guide. In `p1g-walk5` the chamberlain was read in both games 15 and 30 s
after the conversation: at the same spot in both (11 m from the players), shown in both, not walking. What comes after the
tour was not reached. This is the part of the field's evening the bench did not play.

## 5. The look ahead from the newest save [bench] [binary]

Not a bar. From a copy of the newest save of the session (the host at Semin):

- **The horse card** — the joiner buys a horse from the groom there — is in section 2.3: the card played on both games in
  2 of 2 tries that reached the purchase.
- **The way to the siege**, from the game's quest data: the next story scene a body walks into is the arrival at Nebakov
  (`cesta_na_nebakov.areatrigger37`, one of the forty places of section 3.4), which the story starts at the end of a ride with
  an escort. The probe that reads those places in both games at Nebakov's gate **was not run** (its bench slot went to section 6.1); what is known of that place is from the quest data only.
- **Not played:** the ride, the arrival, the siege. The bench cannot ride an escorted road; no stretch toward the siege was
  played in the 45 minutes the order allows, and nothing is claimed about it.

## 6. The re-checks, and what they found [bench] [binary]

The re-checks began on the bench's build `p1g` — the code pushed as `ef2ddc8`, every switch on. The first of them found a fault of this order's own making (6.1). It was fixed in the agent at hour 11, and **the final build is `p1i`: `p1g`'s code plus one rule in the agent** (the DLL's and the script's sources are the same; the commit that first carries this section). Each row says which build it ran on. The rows that ran on `p1g` were not repeated on `p1i`.

| re-check | result |
|---|---|
| the wedding's chain once (WO-228's bars) | **on `p1g`: PASS by the scenario, with the fault of 6.1** (`rc-res`: the joiner released 1.1 m from the host as Henry, clocks 23 game-seconds apart, longest black with no scene on the host 2.7 s, listening 97.8 %, "held" lines 0, trespass 0 — and one scene started twice on the joiner, 5 scenes / 6 starts / 5 ends; `rc-res2`: PASS by the scenario, 1.1 m, clocks 4 game-seconds apart, the same scene started twice). **On the fix: PASS, every bar** (`fx-res1`, build `p1h`: released 1.1 m from the host as Henry, clocks 84 game-seconds apart, longest black with no scene on the host 2.9 s, listening 98.4 % of 498 s, "held" lines 0, trespass 0, **5 scenes / 5 starts / 5 ends**); `fx-res2` (`p1i`, the final code): the same line with the 30 s bound, one play call (the joiner's own, 4.8 s after the host's), 0 cleanup lines, the chain PASS — released 1.1 m from the host as Henry, clocks 19 game-seconds apart, longest black with no scene on the host 1.8 s, listening 99.0 % of 503 s, "held" lines 0, trespass 0, 5 scenes / 5 starts / 5 ends — and the rescue PASS (12:21) |
| WO-229's rescue once, and one host save-and-load with a rejoin | **on `p1g`: the joiner's game closed, 2 of 2, in the rescue after the chain** (6.1); from the chain's start save, without the chain, four host save-and-loads with a rejoin in a row passed 4 of 4 (`rc-rj`). **On the fix: 2 of 2 after the chain** (`fx-res1`: the joiner back in the host's world at 11:46 and 11:50, the save list handed over in 93 and 85 ms) **and 1 of 1 on the final code** (`fx-res2`, 12:21, 74 ms). WO-229's bars for the rescue (the joiner back as Henry beside the host, his things on him) are the scenario's own PASS; they were not re-read by hand |
| one join, a talk and a trade by each player | **the join: yes; the talk and the trade: not run.** Every run of this section joined (five joins, each "ready" in the host's log) and the rejoin after a host's load came back 4 of 4 from the chain's start save (`rc-rj`) and 3 of 3 after the chain with the fix (`fx-res1`, `fx-res2`); the run with a talk and a trade by each player (WO-229's `p02`) was cut for section 6.1 |
| one duel | **not run** — cut at 10:15 for the second run of the wedding's chain with three rescues (the closed game outranked it). Nothing in this order's code touches a fight; that is a reading of the change, not a check |
| two scoreboard runs against Phase 0's control | **one run, not two** (`rc-on-1` against Phase 0's `ctl1`, one run each, so no spread): final build `place=92.3 thing=91.1 step=1.00 slide=9 pulls=0.10 flips=0.008 lane99=780 cost95=9.9`; control (0.66.5's code) `place=88.3 thing=68.8 step=1.00 slide=23 pulls=0.17 flips=0.019 lane99=735 cost95=10.9`. The host held 45 fps (lowest minute 31; control 44 and 28), the joiner 63 (50; the same). Faults 0. Nothing is worse than the control except the activity lane's 99th percentile (+45 ms). The second run was cut for a second run of the wedding's chain with three rescues |

### 6.1 What the re-checks found: the joiner's game closed when the host loaded a save after the chain — ours, fixed [bench] [binary]

**What happened.** After the wedding's chain the host saves and loads (WO-229's rescue), and the joiner loads the host's world again. On `p1g` the joiner's game closed 16–17 s into that load, **2 of 2** (`rc-res` 09:39:40, `rc-res2` 11:10:32): an access violation reading address 0 at `EntityModule+0x3e6142`, the game's main thread, no frame of the mod on the stack. 0.66.5's code did this step 5 of 5 (WO-229). Both reports are kept.

**What the fault is, read from the binary and the dump.** The stack is the game's cleanup manager (`wh::framework::C_CleanupManager`) in its entity-spawn sink: for an entity the load spawns it walks its cleanup holders and "restores" the entity — it asks the actor for its soul behind a null check, then for its clothing manager with none. The actor was a cow of the game's animal spawner being built by the load; its soul (`C_Actor+0x700`) was not set yet, and the clothing manager's constructor seeds a random generator through it. The game's own code on the game's own entity — but the cleanup holder that made the manager look at that cow should not have been there.

**Why it was there.** The joiner's game log of both runs has 19,899 and 17,105 lines `Missing cleanup area proxy for entity … skipping spatial check and cleaning everything`, from 17 lines after one scene's end (`svatba_intermezzoBohuta_uncensored`) to the log's last line. No other game log of this order has one (70 logs read), nor WO-229's. That scene had got **two play calls** on the joiner, 80 ms apart, and one end: the scene's cleanup area stayed registered after the scene had taken its entity away.

**Why two play calls.** The joiner's own quest queues that scene and plays it itself — 6.4 to 8.7 s after the scene before it, in 0.66.5's runs and in this order's alike; the host's game plays it after 3.2–3.6 s. WO-228 has a rule: a copy ready here that the host's game already runs is played by the mod. In 0.66.5 the joiner's agent read the host's "my copy runs" 4.3 s late (after the joiner's own play), so the rule never fired in this chain — WO-229's logs call the two starts "0.47 s apart" for the same reason, and they were 4.8 s apart. This order reads that message at once (section 2), the rule fired, and the quest's own play followed 80 ms later. **The rule is WO-228's; what set it off is this order's.**

**The fix** (agent only, on by default under `mp_w230_scene_both`): a copy this game's own quest queued — not the mod, not a replayed step of the partner's — is the quest's to play; the mod plays it only if the quest has not for 30 s after it was ready. The first build of the fix (`p1h`) used 10 s; in its run the quest's own play came 7.6 s after ready, too near, and the bound was widened (`p1i`) — a late play by the mod costs seconds of a scene, a second play costs the game at the next load. A unit test holds the rule.

**With the fix:** `fx-res1` (`p1h`): the line `… this game's own quest queued it: his own quest plays it -- not played by the mod`, **one** play call in the joiner's game log, 0 cleanup lines, the chain PASS, both rescues PASS; `fx-res2` (`p1i`, the final code): the same line with the 30 s bound, one play call (the joiner's own, 4.8 s after the host's), 0 cleanup lines, the chain PASS — released 1.1 m from the host as Henry, clocks 19 game-seconds apart, longest black with no scene on the host 1.8 s, listening 99.0 % of 503 s, "held" lines 0, trespass 0, 5 scenes / 5 starts / 5 ends — and the rescue PASS (12:21).

**What it costs.** In such a chain the joiner's copy of the second scene starts with his own quest — 5.7 s after the host's in `fx-res1` — is black until then, runs faster and is set to the host's time after 8 s (WO-228's follow). That is what 0.66.5 did; this order's "in step within 1 s" is **not met for a scene the joiner's own quest starts second in a chain**.

**What is not done.** The real cure is in the DLL: a play request for a scene that already plays should be dropped, whoever sends it; then the mod could start the copy with the host's at once. Not made (hour 11). And the fix is checked with this one chain: any other path to two play calls would end the same way, at the next load — `Missing cleanup area proxy` in a game's log is the sign, and the log bundle carries the log.

**What was cut for it:** the duel, the second scoreboard run, the talk-and-trade run and the look-ahead probe; a control run on 0.66.5's code and a run with the switch off were planned and dropped when the logs gave the cause.

## 7. The thread and lock audit

- **One new inline hook** (the 28th; `native/KCDMP/hook_prologues.h`, checked against this build's bytes by the hook-boundary
  test): the quest log's objective listener in GUIModule. It is found by its own 61 bytes (two operands left open), hooked only on
  exactly one match, and its detour is a **pass-through**: it counts the call on the calling thread, calls the game's own
  function unguarded, counts down. Nothing runs under our fault guard there, no engine call is added, no lock is taken. The way
  to the original is written before the patch goes in.
- **The trigger tap** (the existing hook on a trigger port's output, any thread): a pulse that arrives while the listener is on
  the same thread's stack is put in a thread-local row (16 at most; a 17th runs at once, as the game runs it) and run by the
  same thread, through the same code path as before, when the listener and the step it interrupted have returned. The node that
  owns the port is held by the game's own reference for that time and released after (the two calls the tap already made per
  pulse, under the guard WO-200 audited). No state is shared between threads; no pulse changes thread.
- **The node gate** (existing hook): one more rule in its decision — a scene handler reached by a partner's replayed step runs in
  the host's world. It runs where the replay ran before: the engine's main thread, inside the frame's script step.
- **The enqueue note** (existing detour of the cutscene queue): one more word in its event text. No new call.
- **The agent** adds no engine call of its own. Its new orders are Lua through the game's own `ExecuteString` on the main
  thread: `KCD2MP_W144FollowHostClock` (the WO-144 lever: `Calendar.SetWorldTimeRatio`, now also for a host who listens; ended by
  the listen's end, and by the lever's own 900 s limit), WO-229's placer (`SetWorldPos` after its room check), and a read-only
  count of bodies around the player at a scene's fifth second and end (`System.GetEntitiesInSphere`, names, hidden flags).
- **The script** adds reads only (the scene flag for the name badge and the ping line) and the two switches.
- **The rule of section 6.1** (the agent, hour 11) adds no call: it keeps one from being made — the mod's
  `C_CutscenePlayer::PlayCutscene` for a copy the game's own quest queued less than 30 s before. The fault it answers was a
  second call of that function on the engine's main thread for a scene already playing; nothing took a lock, the engine kept a
  cleanup area it then tripped over at the next load.

## 8. Saves, gates, disk, pushes

- **Saves.** The real saves were only read. The order's hash list (1,171 files, written at hour 0 from the maintainer's saves
  folder and checked against a verified backup) against the folder after the last bench run (12:26, and again after the installer's own bench step, 12:57): **1,171 files,
  0 changed, 0 gone, 0 added**. The same comparison was made after every bench run; none reported a difference.
- **Gates.** `gates.ps1` with the bench free: **102 of 102 exit 0** before each push (06:44, 08:31, 12:27, and 12:35 with the version set) —
  native 10,704 unit tests, the agent 2,277 (2,278 from the third run on, with the test of section 6.1's rule), the relay, the setup, the log bundle, every synthetic suite and static
  check. The pak the gates rebuild was put back before every commit that did not change the script.
- **The no-input-capture gate** (first and last of every gate run; the final run): `no-input-capture gate (first) exit=0 …
  RESULT: PASS -- nothing checked can read what a person types or clicks`, and the same line for the last. No gate run was made
  at hour 0 (section 0). The bench's key tools send keys to a bench window only and read none.
- **Disk.** C: 291 GB free at the end (313 GB at the start). The order's research folder (cap 15 GB):
  **it stood at 16 GB at 12:05, over the cap**, with the last run already under way. After that run five probe runs' folders (2.9 GB) were moved to the research drive — copied, compared file for file, then removed here; nothing was deleted — and it is 14 GB at the end.
- **Pushes** (origin/main, which stood at `baee96e`): `ef2ddc8` (P1, 06:52), `e8a031d` (P2, 08:40), `34d0525` (P3, 12:34: the fix of section 6.1 and sections 4 to 8), `35af6ca` (P4, 12:42: the version and the documents), `b2239db` (13:01: section 10's name, size and hash), and one more that corrects a sentence of section 3.3 (documents only). No tag, no release; before each push origin had not moved, so no rebase was needed.

## 9. README status for 0.66.6 (for the maintainer to paste)

`README.md` is the maintainer's and was not touched. The block below is WO-229's (section 9 of its findings) with this order's
changes; it replaces the README's release badge line, its "Where it's at" table and the "As of" line, and keeps the Known
Issues link.

The badge (line 11 of the README), once the installer of section 10 is given out:

```html
<a href="https://github.com/DeepFriedDepp/KingdomCome-Together/releases/latest"><img alt="Latest release" src="https://img.shields.io/badge/latest%20release-v0.66.6-8a3324?style=flat-square"></a>
```

The table and the two lines under it:

```markdown
| Works well | Works, but rough | Not yet |
|---|---|---|
| Joining a friend's world with your own character, or a new one | Joining each other's conversations: you listen in, vote on answers and see your partner's picture — camera, blur, who stands where; faces and lips are your own game's | Playing far apart (you are kept within about 650 m) |
| Seeing each other: walking, riding, clothes, weapons | Walking villagers walk on their own feet on the partner's screen, but not always in the same place | Shared chests and shop stock (each player has their own) |
| Villagers sit, eat and sleep on the same seat or bed on both screens | Duels between the two of you: swords work; a fist duel is one grab after another, and you see what your blow did about a second late | Road encounters matching on both screens |
| Villagers at work hold their tools on both screens: the smith's hammer, the cook's spoon, the weaver's basket | A few works still show with empty hands (a spinner, a scribe, a meal with a spoon), and the smith's tool can lag behind | Stolen marks on shared items |
| Fighting the same enemies: hits, flinches, knockdowns and deaths show for both | An enemy the joiner beats goes down wounded and needs the game's finishing blow, which takes a few seconds to show | The regular (non-Modding-Tools) game |
| Enemies notice and fight both players | Grabs in fights: both of you are held and see it; the strike out of a grab is a plain one for the joiner | Dice against each other (the game's table can take your partner; not built) |
| Shared quests: either of you can move a quest forward, and a conversation one of you opens is open for the other | Enemy combos play as the same chain on both screens; a finisher is sometimes a plain blow, and some blows on the joiner are still the host's call | Stretches where the host walks and fights as another character (the joiner sees their cutscenes and conversations only) |
| Looting bodies and dropping items for each other | Story scenes play for both, whoever starts them, and take the other player along; a black screen of a few seconds can be left at a scene's seams | |
| Sleeping together, one shared clock | Your partner at a craft: the alchemy bench and the anvil show, and your partner's half of a dance; reading and a few others do not | |
| Crime: the host's guards judge both of you | The joiner's game can close now and then | |
| A horse for each player; trading as the partner | Bows and crossbows: the shot shows, the draw and aim don't | |
| Every build says whether it is official | Carts follow about a metre off; lip sync and voice chat are unpolished | |

<sub>As of release 0.66.6.</sub>

The full, current list lives in **[Known issues](docs/KNOWN-ISSUES.md)**. What changed in each build is on the
**[releases page](https://github.com/DeepFriedDepp/KingdomCome-Together/releases)**.
```

What changed against WO-229's block, and what backs it:

| line | backed by |
|---|---|
| the badge and "As of release 0.66.6" | the version of this order |
| Story scenes play for both, whoever starts them, and take the other player along; a black screen of a few seconds … | section 2.3: a scene the joiner's conversation starts plays on the host's screen from its start with the host 85 m away, and the host is put with the joiner after it; a scene the host walks into plays on the joiner's and the joiner is put with the host. The seams: the joiner's black with nothing playing on the host's 1.3–4.0 s in the chain runs (section 4) |

Every other line is WO-229's, unchanged by this order. "The joiner's game can close now and then" stays: this order closed one
way the **host's** game closed (section 3), at the one place it was tried, and no session of people has run on this build yet.

## 10. The installer [bench]

- **`KingdomComeTogether-Setup-0.66.6-35af6ca-2612122044.exe`**, 108,580,937 bytes (103.6 MB), SHA-256
  `d71e633e988e8c8ba78f9277e0d1e21549f941e211a9157390f8c7e1325c8650`. Build id `35af6ca-2612122044`.
- **Built** from a clean clone of commit `35af6ca` (the version and documents commit; the maintainer's uncommitted files and
  untracked folders not in it; the three start saves copied in, their hashes the same in the source and in the clone) by
  `tools/Build-Installer.ps1 -Version 0.66.6 -ReleaseCandidate`, with the project's signing key given to that one build process
  only.
- **Its own check reads:** the build signed its 13 files and read back **"Official build 0.66.6 (signed by the project's key;
  every file as signed)"**; the build's last lines: `official : Official build 0.66.6`. (Its "Code signing: OFF … UNSIGNED" line
  is about a Windows code signature on the exe, which the project does not have; the official stamp is the project key's.)
- **A release candidate, not soak-tested** (the build says so: "not for public release"); the soak was waived by the order.
- **The build's own gates passed**: the setup cases 41 of 41, the relay's fault-mode gate (37 of 37), the no-input-tooling,
  no-screenshot and no-input-capture gates over 1,039 files, its publishing gate, and the **live save round trip** on one bench
  copy (a throwaway save): PASS. The real saves' hash list was the same after it (MATCH, 12:57).
- **The last no-input-capture run** (12:58), after the installer, over the final build (`p1i`), the installer and its payload,
  the native build and every script of the bench and of this order: `checked: 1024 binaries (7182 imports, 50 delay-load
  imports parsed), 2394 scripts … RESULT: PASS -- nothing checked can read what a person types or clicks`. (The bench's own
  two run folders were already taken down; their binaries are the final build's.)
- **Kept local:** in the clone's own `release/` folder on the maintainer's PC. No tag, no GitHub release, nothing uploaded.
