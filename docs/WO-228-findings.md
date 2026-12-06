# WO-228 — 0.66.3: the fixes from the long 0.65.6 session (scenes, the rejoin, conversations)

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of the 0.65.6 test session, [bench] measured on the bench (two copies
of the game on the maintainer's PC, joined through our relay), [frames] seen in frames of the two bench windows taken side by
side, [reasoned] an inference, said as one. "Shipped" is the build with every switch on; "the twin" is the same build with the
named switch (or every WO-228 switch: `KCDMP_TEST_W228_OFF=all`) off on both machines. "Control" is `main` as the work order found
it (0.66.0's code). Run names are the bench's own; their logs, frames and sheets are in the WO's notes.

Every new mechanism ships on, each with a console switch; `mp_w228_status` lists them with the agent's and the DLL's own numbers.

| switch | what it is | where it acts |
|---|---|---|
| `mp_w228_scene_close` | a scene closes when it ends: one end per scene, and the host's finish reaches a scene the joiner's own quest cannot finish | both |
| `mp_w228_fader_host` | the black-screen watchdog goes by what plays now, asked every second, not by the label at the fade's start | joiner |
| `mp_w228_scene_follow` | the host says every stage of every scene; the joiner's copy plays with it and follows its clock; after a scene that moved the host the joiner is placed at the host | both |
| `mp_w228_card_follow` | text cards and faders that move the host: the joiner's runs with the host's | both |
| `mp_w228_keep_henry` | the joiner's game never switches its own player to another character | joiner |
| `mp_w228_listen` | a conversation the host's story starts by itself is joined by itself, from its first line, and joined again when the view was cut short | joiner |
| `mp_w228_clear_view` | nothing of the mod's is drawn over a listened conversation (toasts, the name badge, the compass and bars) | joiner |
| `mp_w228_own_body` | while the story has moved the joiner to the host and he listens, his own Henry is not in the picture | joiner |
| `mp_w228_figure_as` | while the host plays another character, the host's figure wears what that character wears | joiner |
| `mp_w228_trespass` | a player who is held, black, or was put where he stands by a scene is not judged for trespass | both |
| `mp_w228_cp_order` | the host's regular quest comparison never sets a quest back behind a step the host made after it was taken | both |
| `mp_w228_blow_guard` | a blow that names an item with no weapon side goes to the game's own "no such item" exit instead of a crash | both |
| `mp_w228_apply_again` | what a person of the host's world does (a seat, a work) is given to the joiner's game again when it did not take it in a busy moment | joiner |
| `mp_w228_join_fight` | Phase 2: a rejoin after the host's load does not wait on a fight that is not the joiner's | both |
| `mp_w228_talk_open`, `mp_w228_talk_close` | Phase 3: a quest conversation only the host's story can open opens; a joined conversation lets go when it ends | both |
| `mp_w228_cam`, `mp_w228_cam_probe` (off) | Phase 4: the listener's camera; the probe that measures it | joiner |
| `mp_w228_bench_pose` | Phase 5: the partner at an alchemy bench or an anvil shows the work, not a rest pose | both |

## 0. The schedule as it went

Hour 0 = 2026-12-05 17:17.

| phase | box in the order | as it went |
|---|---|---|
| 0 — the field logs read, the bench made ready | hours 0–1.5 | 12-05 17:17–18:47 |
| 1 — scenes on the joiner | hours 1.5–8 | 12-05 18:47 – 12-06 08:15, with the maintainer's pause (20:17–23:00) and his correction of item 3 (section 2) inside it; about 6 hours over its box |
| 2 — the rejoin | hours 8–11 | 12-06 08:15–11:00; 50 min over its box (re-runs of three cases whose staging missed), taken from Phase 3's |
| 3 — conversations | hours 11–15.5 | from 12-06 11:00 (this document is completed as the phases end) |

The pause moved every later box by 2 h 43 min; the correction's work (the other-character stretch shown, not held) took the
rest. The hours came out of Phases 2–5, Phase 5's marks first (the dance and the partner's voice get findings only, agreed with
the maintainer); the last three hours (build, documents, push) were not touched.

## 1. Conduct

- **No input capture.** Nothing built or run here reads what a person types or clicks; `tools/Check-NoInputCapture.ps1` passed
  first and before every push. The bench's own scripts *send* keys (the dialogue's confirm key, a click for case (c) of the
  rejoin) through the rig's send-only helper, to the two bench windows only. The shipped mod takes no screenshot; the frames
  are the bench's, of its two windows only.
- **Privacy.** Nothing committed names a person, a handle, an address or a user path; the field bundles were quoted only by
  counts, clock times and the game's own names.
- **Saves.** Every test ran on copies in the bench's throwaway slot; the real saves were only read, and the bench's save guard
  compared them before and after each run (no file changed).
- **The maintainer's pause.** On "pause until further notice" (12-05 20:17) everything of the bench was stopped by hand and
  nothing ran until his "Go ahead" (23:00): 2 h 43 min, moved onto the later boxes. During the pause the order's Phase 1 item 3
  was corrected with him (section 2).
- **The model.** When this session's weekly allowance for its first model ran out (12-06 06:30), it went on with the next model,
  as the maintainer had asked.
- **Disk.** Bench bundles were trimmed of the animation probe's raw file (310 MB of a 370 MB bundle) for the runs that do not
  read it; free space never went under the 50 GB floor.
- **Crashes** of bench games were kept with their reports (section 3.2: two in the brawl, one in an early build of the scene
  follow, all in bench runs) and the run went on.
- The README was not touched; nothing outside the mod's own install was changed.

## 2. The correction to the order (the other-character stretch)

The order's Phase 1, item 3 said: while the host plays another character, the joiner is shown the host's cutscenes and "between
them he is held with that plain line". During the run the maintainer saw that line on a bench screen, asked what it was, and
corrected the order: a generic wait message is not a fix. The goal he set, and the one this section is measured against:

> while the host plays the other character, the partner's screen shows what the host's shows, in step with it, and when the host
> becomes Henry again the partner is standing next to him with control, never having seen a black screen or a "held" message.

Three targets: (1) the cutscene starts with the host's and has its people; (2) the joiner is inside each conversation of the
stretch from its first line, with nothing drawn over it; (3) the hand-backs (the switch back to Henry, the prison's start, the
release) leave him placed at the host, on the host's clock, with no trespass. The "held" line stays in the code only for a moment
where his game truly can show nothing; in this chain its count must be zero. The proof he asked for is frames of both screens
side by side through the whole stretch.

**Agreed out of this order:** stretches where the host *walks and fights* as another character (the kind the game plays with
Godwin). Nothing here makes the joiner see or share those. That is not done, and it is said here so that nobody reads this
section as covering it.

## 3. Phase 1 — scenes on the joiner

### 3.1 What the field session showed, and why [field] [binary]

The chain in the session was: the guards' arrival at the wedding (an in-game cutscene) → a scene in which the host plays another
character → a conversation as that character → Henry again → the prison's start (a fader that moves the host) → a conversation
in the cell → the release (a cutscene). On the joiner's screen: black for 502 s in all, 196 s of it with no scene running on the
host; his own guards' arrival counted one start and three ends; 14 trespass lines after he was left behind.

- **A scene that never closed.** The game's cutscene handler has three inputs: enqueue, play and finish. A scene whose quest
  set "auto finish" off stays open, with its end fade up, until the quest sends *finish* [binary: the handler's execute function
  takes the finish input only in its state 4 with auto finish off]. On the joiner the quest that would send it was no longer
  his: quest sync had gone off ("not Henry") 0.7 s before his copy's content ended. Nothing ever finished it; the next scene
  could not start behind it; the mod's record waited its 90 s and gave up.
- **Ends logged two and three times.** Two causes [code]: six event subscriptions were added at every connect and never removed
  (one reconnect in an agent's life = every scene stage handled twice), and a load prints both "interrupt" and "release" for a
  scene, each of which sent an end with no check that a record was open.
- **The watchdog.** It asked once, three seconds into a black, "does this fade show a scene?", by the label the fade *started*
  with, and then left the black alone for good.

### 3.2 What was built

**The scene's own end (`mp_w228_scene_close`).** The subscriptions are removed at a session's end. One end per open record: an
interrupt and a release are one end; an end with no open record is logged and dropped. And the host's finish is forwarded: when
the joiner's copy has ended and been positioned, its handler waits in state 4 with auto finish off, and the host's play of that
scene has ended (or the host does not play it), the DLL pulses the handler's own finish input — the same input the quest
would have used, on the engine's thread, through the node's own execute. Log: `W228-CLOSE`.

**The watchdog by what plays now (`mp_w228_fader_host`).** Asked again every second. "It shows scene X" holds only while X
runs in the host's game or its content still plays here; a black with neither is lifted the way the watchdog already lifts one.

**The host's word (`mp_w228_scene_follow`).** The host says every stage of every scene on the scene bus (a new, appended
letter): initialized, plays, content ended, finished; for cutscenes, faders, text cards and skip-time alike. The joiner keeps a
board of them. From it:

- a copy of the host's scene that waits for a play signal here is played with the host's "plays";
- a joiner's copy follows the host's clock whoever began first, and the host's follows no one. (Before: the copy that knew of
  the partner's before it began was the follower. With the joiner's queue seconds behind while a world streams in, the host's
  "runs" message arrived after the joiner's own copy had begun, so neither took itself for the follower and the joiner's ran
  8 s behind to its end.) In a copy's first 8 s the gap is closed by speed only; after that by one jump, between two lines;
- the host's scene clock goes out for every scene the host announced, whatever the joiner answered when it was claimed (found
  in the fourth bar run: the host's claim reached the joiner 0.1 s before the joiner's own quest queued the scene; the answer
  was "a bystander"; the joiner's quest then played it, no clock ever went out, and the copy ran 4.5 s behind to its end);
- when a scene or a fader moved the host, the joiner is placed at the host, and both clocks are read fresh, at that moment,
  over the bus (the periodic clock samples stand still in scenes and dialogues: an early build wrote +256 game-seconds over a
  true gap of −5).

**The joiner stays Henry (`mp_w228_keep_henry`).** His own quest ran its player switch too: his game became the other
character and never came back. The switch node is not run on a joiner (the WO-200 gate, a new verdict). While the host plays
the other character, the joiner's own story still seats *his* Henry in that character's seat; the seat is not sent to the host
(the host's own positioning waited for ever on a seat the partner's figure "owned"), and his Henry leaves it.

**Listening from the first line (`mp_w228_listen`).** A conversation the host's story starts by itself is offered and joined
by itself. Before, the join was tried once, at the offer, and refused when the partner was farther than 30 m — which he
always is at the instant the story has just moved the host. Now it is asked every second while the offer stands; while the
story carries the joiner with the host the 30 m rule is not asked at all (he hears the first line; his body follows); and a
listening that ended without the conversation ending and without his leaving (the view's own three-second silence rule, a
fault, a scene of his own) is joined again, eight times at most. No "you left the conversation" is shown for an end he did
not make.

**Nothing over it (`mp_w228_clear_view`, `mp_w228_own_body`, `mp_w228_figure_as`).** Kept off the screen while he listens: the
mod's time and fast-travel toasts, the host's name badge, "Listening in", "The conversation ended", the compass and the bars
(hidden whenever they show, not only at the listening's start), the trespass, crime and wanted marks. "Their pick" is drawn:
it is part of the conversation. His own Henry, standing where the story put him (in the other character's seat, or beside the
host in the cell), is not drawn while he listens (only the body's draw slot; nothing of his place, physics or state). The
host's figure wears what the other character wears (in this stretch: nothing — the story strips him), read from the host's
outfit as "empty twice in a row" instead of the last non-empty outfit.

**Trespass (`mp_w228_trespass`).** A player who is held, under a black, or was placed by a scene in the last 10 s is not
judged; and neither is one whom a scene put where he stands and who has not left it (the cell). Still needed with everything
else in place: in an early build the joiner, correctly placed in the cell, reported trespass every 8 s once the 10 s were over.

**Two faults older than this order, found by the chain and fixed.**

- *A quest set back by the host's own comparison (`mp_w228_cp_order`).* In one run the joiner's game played the wedding's
  scenes a second time, over the host's prison conversation. Root: the host takes a regular checkpoint of its quest values; in
  that run it took one 68 ms before it changed one of those values itself. The joiner compared the checkpoint 1.7 s later,
  already stood on the new value, and "corrected toward the host" — backwards. The next checkpoint pushed it forward again and
  his own quest replayed the scenes. Now the checkpoint carries the number of the host's newest change; an entry whose value
  the host changed after the checkpoint is not corrected, and every correction waits 3 s and is checked again before it is made.
- *A crash of the joiner's game in a brawl (`mp_w228_blow_guard`).* Twice in about ten early chain runs the joiner's game
  crashed 5–6 s after the wedding brawl's end [bench: both dumps kept]. Both dumps fault at the same read in the game's blow
  handling: the blow names an item, the game asks the item for its weapon side, gets none, and reads through the null. Both
  attackers were wedding guests' copies that carry something that is no weapon. The guard is a first-chance handler that looks
  at that one address and, for that one null read, continues at the game's own "no such item" exit one instruction earlier;
  nothing in the game's code is patched. **The root is open:** why a copy's bump or blow names a non-weapon item at all.
- *A seated speaker who stood (`mp_w228_apply_again`).* In two of seven chain runs the prison conversation's seated speaker
  stood on the joiner's screen through the whole conversation, the camera aimed at a seated man's head (section 3.4). The logs
  were blind to why, so first they were made to see: every quiet way out of the seat rule now says itself once per copy
  (`W228-SEATWHY`), and the bench read the copy's state during the conversation. Root: the joiner's arrival at the prison closes
  the agent's line to the DLL for a moment; the DLL forgets every activity it was given and does not take new ones until the
  agent configures it again. In those seconds 115–178 activities a run were answered "not taken" — and nothing gave them again,
  because the host sends a person's line only when it changes. The speaker's "sitting" was among them in exactly the two runs
  in which he stood; in the five others it landed, the copy was woken for the host's order, sat, and was frozen again. Now an
  activity the DLL did not take is owed: it is given again after 1, 2 and 4 s and then every 8 s (14 tries at most, a dozen a
  second), and dropped as soon as the host's line for that person moves on. Log: `W228-APPLY`.

### 3.3 Results against the bars [bench] [frames]

Staged: the host loads a copy of the field session's own save from just before the guards' arrival (in the bench's throwaway
slot; the real saves are only read), the joiner joins, and the chain is started by one pulse of the wedding quest's brawl step
on the host. The host's decisions as the other character are made by the bench.

| bar | result |
|---|---|
| the chain, five runs: the joiner's longest black with no scene on the host under 5 s | 4.9 / 2.5 / 1.9 / 2.0 / 2.1 s — **met**, 5 of 5 |
| at the release within 5 m of the host | 1.0 m in each — **met** |
| clocks within two game-minutes | within 39 game-seconds in each — **met** |
| trespass reports against him in the 60 s after | 0 in each — **met** |
| every scene end logged exactly once | one end per start in each run — **met** |
| the maintainer's: he listens for at least 95 % of the host's conversation time in the stretch | 99.0 / 99.1 / 98.3 / 97.9 / 96.0 % — **met** |
| the maintainer's: zero "held" lines while anything is shown | 0 in each — **met** |
| no scene played on the joiner more often than on the host | 0 in each — **met** |
| ten other scenes of at least four kinds: no black over 5 s after the host's end | **not met: 3 scenes of 2 kinds**, all three pass (a wedding text card that moves both players: no black, 0 m apart, same clock; a shared sleep and a shared wait: no black, clocks within 39 game-seconds). The fifteen in-game cutscenes of other quests that the bench tried to start on its own save could not be started: their handlers sleep with their quests ("hibernated") and the bench's start verb does not wake them. Inside the chain itself, three in-game cutscenes and two faders were checked in each of the eleven chain runs above (one end each, no black over 5 s). |
| the twin with every switch off reproduces the long black | black 815 s, 711 s of it with no scene on the host, still black at the run's end; 9 trespass lines — it **fails, as it must** |
| each switch's twin (one chain run each, the named switches off) | `clear_view`, `figure_as`, `trespass`, `own_body`, `scene_follow` off: the joiner joined the conversations 6 and 23 s late, listened 91.6 %, a scene of his own game cut in — **fails**. `listen` off: a "held" line on his screen — **fails**. `keep_henry` off: his game played the other character for five minutes, until the agent's repair switched it back — **fails** its own test (the measures above pass: the listening covers it). `scene_close` off: **passes** — with `keep_henry` on, the joiner's own quest stays his and finishes its scenes itself; the forwarded finish was not needed in any run on the final code (0 fired), and stays as the fallback that the every-switch-off twin shows is needed. `cp_order`, `blow_guard`, `apply_again`: their faults came in one or two runs of seven and cannot be forced on the bench; their twins are unit tests. |

The five runs are on the build before the last change of 3.2 (the host's clock for every announced scene). One more run on
the build with it: it passes all of the above (listened 98.2 %, longest black with no scene on the host 2.3 s, released 1.0 m
from the host with the clocks 4 game-seconds apart, 0 trespass reports, no scene played more often than on the host). The
race that change closes did not come up in that run; its proof is the unit test. And one run on the build with every change of
3.2 (`mp_w228_apply_again` included): it passes (listened 95.5 % — the prison conversation 91.2 %, its first 13 s lost while the
joiner's game loaded the prison at 7 frames a second; longest black 2.7 s; released 1.0 m from the host, 57 game-seconds apart;
0 trespass reports; 0 "held" lines).

### 3.4 What the frames show, and what is not right, said plainly [frames]

The sheets (host left, joiner right, one row every 12 s through the whole stretch of the second bar run) are in the WO's notes.

- **The cutscene** is on both screens in step from about its tenth second, shot for shot, same subtitle. Two things are not
  as the host's: its first seconds run up to 5 s behind (closed by speed, then one jump); and in the joiner's copy **the other
  character's part is played by the joiner's own Henry** — his game keeps Henry as its player, and the scene puts "the player"
  in that part. Target 1's "has its people" is met for everyone but that one part.
- **The first conversation** is on the joiner's screen from its first line to its last, with its lines, voices, the host's
  choices and "Their pick", and nothing of the mod drawn over it. The shots are mostly the host's. Where the host's screen
  shows the other character, the joiner's shows the host's figure: seated, stripped like him, **with the partner's own face**.
  A few shots differ (an outdoor backdrop behind a speaker in the first seconds, the camera inside a board once, twice a
  different speaker than the host's shot); those belong to Phase 4's camera.
- **The prison conversation was not right in two of the seven runs, and is only partly right now.** Its lines, subtitles and
  choices are all there, from 1.4–7 s after its start, and that is what the 96–99 % above measures. But in those two runs the
  picture was for most of it **a standing body's legs or hand in the dark**: on the joiner's screen the seated speaker stood,
  in front of a camera aimed at a seated man's head. The cause and its fix are in section 3.2 (`mp_w228_apply_again`). In the
  run on the build with that fix the speaker's seat was owed, given again and taken 20 s later; he was woken for the host's
  order and sat, and the frames show the host's shot of him on the joiner's screen. What the frames still show is **not**
  right, said plainly: in about half of that conversation's shots the joiner's camera looks at another place than the host's
  (an over-the-shoulder shot of a different man, a dark wall where the host's shows the guards at the cell door). That is the
  camera of Phase 4 (section 6), not the seat.
- Before the prison listening begins, for 1.4–7 s, the joiner's screen shows the castle streaming in under the game's own
  "discovered" and "quest completed" cards. Those cards are the game's.
- **The release** is in step shot for shot; the joiner's copy ended 2–4 s after the host's in the runs, one black frame.
- On arriving at the prison the joiner's game stands 10–30 s behind the host's stream for about half a minute (a new, crowded
  place streaming in). In one of the five runs that cost two short breaks in the listening (the view ended itself after 3 s
  without a camera sample and was joined again 2–9 s later). The backlog itself is not chased in this order.

**Not done, for the maintainer to decide on:**

1. *The other character's face on the host's figure.* The game gives that character his head, hair and body through one of
   its own appearance rules, bound to the player-as-him or to his own story soul. Looked at: the soul calls that override a
   head or a body part are in the modding reference but not in this build; spawning the figure from his story soul was
   rejected (a unique story soul — the figure's outfit sync would change that character's own inventory in the joiner's game);
   a rule of the mod's own would mean shipping a changed copy of the game's master list of rule files, a new mechanism with
   its own risks, not tried.
2. *Henry in the other character's part of the cutscene* on the joiner's screen (above).
3. *The prison conversation's camera* (above): the seated speaker is in the picture now; half of the joiner's shots still
   look elsewhere (Phase 4).
4. *Stretches where the host walks and fights as another character:* out of this order, agreed (section 2).

## 4. Phase 2 — the rejoin after the host's load

### 4.1 What the field session showed [field]

The host loaded a save; the joiner's join was listed at once, and then his game waited **141 s** at the load gate of WO-177
("no load while a fight is running"), while the host's line said only "loading (world)". The fight it waited on was not his:
two of the host's people were brawling, and the joiner's game had kept one of them as **his own opponent** (WO-209's
"keep" of an opponent). The host's world was held for that very join, so the brawl could never end: the wait had no way out.

### 4.2 What was built [code] (`mp_w228_join_fight`)

The gate keeps what it protects (a load never starts while this game runs a fight: a load in the middle of one once locked a
weapon) and drops the wait that cannot end.

- **A join** ends this game's fights the mod's way (the game's own fight stop on this Henry, every copy let go, a duel
  between the players called off), takes no copy into this player's fight until the load, and starts the load when this
  game's own combat flags are down — **12 s at the most**, the length written in the log (`W228-JOIN gate ... go after <ms>`
  or `GO AT THE BOUND`).
- **Any other load:** a fight that is not this player's is ended the same way (6 s at the most); a real fight of his own
  still holds the load, as before.
- **The truth on the host's screen:** while the partner's gate waits, the host's line says what on ("is ending a fight before
  loading", "was hit a moment ago, their load starts in a few seconds"), not "loading (world)".
- **A duel between the players** is called off by the load (WO-226's "load" ending: no loser, both back to the health and
  stamina they started with), and the rejoin loads.

### 4.3 Results against the bars [bench]

The host saves and loads a copy of the bench's save in the throwaway slot; the joiner's game is listed, loads and is back in the
host's world. Measured per run: back or not, the time from "listed" to the load's start, the joiner's combat flags 30 s after
(the WO-177 check), both games alive.

| case (three runs each) | back in the host's world | "listed" → the load's start | combat flags 30 s after | crash |
|---|---|---|---|---|
| (a) beside two of the host's people fighting each other (set on each other with the game's own attack message; on the joiner's screen their copies fought in the second run and the re-run, not in the first) | 3 of 3 (and a fourth, whose after-check got no answer from the bench's console) | 86 / 69 / 52 ms | down | none |
| (b) in a real fight of his own (a bandit of the camp by the road on him; his flags up when staged) | 3 of 3 | 69 / 1,696 / 78 ms (the second waited out the gate's 10 s quiet after a hit 8.8 s old) | down, down; in the second run **up — a new fight**: the host had saved beside the camp, and a bandit struck the joiner again after the load (a new hit and a new engagement in his log within the minute); down again before the next run | none |
| (c) hit by the host two seconds before the host's save | 4 of 4 | 95 / 70 / 67 / 77 ms | down | none |
| (d) in the middle of a duel between the players (lock-on, both in combat mode) | 3 of 3 | 74 / 65 / 34 ms | down; the duel ended "load", no loser, both at the health and stamina they started with | none |
| (e) idle | 3 of 3 | 75 / 72 / 64 ms | down | none |

**Every bar is met on the bench, but for one staging: back in all 16 counted runs (15 asked), the longest wait from "listed" to the load 1.7 s, no flag left up by the load,
no crash** (with the runs that did not count — three of case (b) whose staging found no bandit, the twin's three — every one of
25 rejoins was back). **The staging of case (c) is the miss:** the host's blow landed (the joiner's health 100 → 88, 100 → 82) in
two of its four runs. The bench strikes with the host's own mouse button; a held button (a charged blow) landed, a short click
at 0.9 m did not (the fourth run sent three clicks, the joiner kept his health), and no third landed run was made in the box.
In both runs with the blow the joiner was back and his flags down.

**The twin does not hang on the bench, and that is said plainly.** With `mp_w228_join_fight` off, case (a) three times: the
joiner was back each time and the old gate loaded at once. In none of the six runs of case (a), with the switch on or off, did
the joiner's game take the two brawlers' fight as his own: his combat flags stayed down beside them, and both gates read only
those flags. The field's wait came from his game keeping one brawler as **his own** opponent (its "keep" line is in the field
log); the bench's staging does not make that happen, and the twin's failure was not reproduced. What the fix does in that case —
end this game's fights, then go within 12 s — is the gate's rule, tested by the unit tests, and its waiting branch ran in case
(b) above.

Two more things the runs showed, not bars:

- **The host's save-and-load takes about 70 s on the bench.** A hit "two seconds before" the host's save is 71–75 s old when the
  joiner's join is listed, so the gate's quiet after a hit is long over in case (c).
- Every join prints "the loaded save is not known here" (WO-175's check runs after the join file is gone). It is the old check's
  wording, not a fault: the join's own after-check (the WO-177 check) reads healthy.

