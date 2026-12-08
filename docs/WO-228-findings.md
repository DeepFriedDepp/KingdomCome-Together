# WO-228 — 0.66.3: the fixes from the long 0.65.6 session (scenes, the rejoin, conversations)

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of the 0.65.6 test session, [bench] measured on the bench (two copies
of the game on the maintainer's PC, joined through our relay), [frames] seen in frames of the two bench windows taken side by
side, [reasoned] an inference, said as one. "Shipped" is the build with every switch on; "the twin" is the same build with the
named switch (or every WO-228 switch: `KCDMP_TEST_W228_OFF=all`) off on both machines. "Control" is `main` as the work order found
it (0.66.0's code). Run names are the bench's own; their logs, frames and sheets are in the WO's notes.

**"The final build"** is the bench's build of the order's last code commit (`259614c`), every switch on: the bars of Phases 3
and 4 and every re-check of section 7.7 were run on it. **"The build before"** is the bench's build of the commit before it
(`aaaeacb`). The one commit between the two adds the bark rule of section 5.5, with its change to when a listener's own
dialogue is closed, and a correction of the bench's own conversation check — nothing else. The twins and the marks' runs that
were made on the build before are named so where they stand and were not repeated.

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
| `mp_w228_cam`, `mp_w228_cam_probe` (off) | Phase 4: the listener's camera; the probe that measures it | the listener |
| `mp_w228_cam_dof` | Phase 4: the conversation's depth of field — the blur before and behind the speaker — is the starter's | the listener |
| `mp_w228_cam_hide` | Phase 4: the bystanders the game takes out of the starter's picture are not drawn in the listener's either | the listener |
| `mp_w228_cam_pose` | Phase 4: the speakers stand and face as the starter's dialogue shows them (the game turns them to each other, and may move them) | the listener |
| `mp_w228_cam_self` | Phase 4 / mark 3: when the game takes the listener's figure out of the starter's picture, his own body is not drawn in his either | the listener |
| `mp_w228_ai_window` | the orders to a copy's brain (wake, freeze) are given only between two updates of the game's AI. Measured: the two never met, so it changes nothing (section 7.8); kept, it costs one free lock an update | joiner |
| `mp_w228_tree_quiet` | stability: while a copy carries out the host's order, none of its own behaviour is resumed — not only its day plan (section 7.8) | joiner |
| `mp_w228_freeze_hold` | stability: a copy frozen after an order keeps its own decisions blocked until the game has really suspended it (section 7.8) | joiner |
| `mp_w228_talk_keep` | Phase 3: a copy the joiner is talking to is not frozen again nor given an order of the host's in the middle of the talk (section 5.4) | joiner |
| `mp_w228_listen_bark` | Phase 3: a bark — the player's own Henry's, or somebody's at him — is no talk of his own and does not keep him out of his partner's conversation; a listen refused at its last gate is asked again (section 5.5) | both |
| `mp_w228_bench_pose` | Phase 5: the partner at an alchemy bench or an anvil shows the work, not a rest pose | both |
| `mp_w228_dance` | Phase 5: the partner's dance with someone at a feast is shown on his figure, beside the dancer | both |
| `mp_w228_voice` | Phase 5: the voices of a joined conversation — the partner's Henry too — sound as a conversation's, not as a passer-by's | the listener |
| `mp_w228_animal_lay` | Phase 5: a dead animal left on its feet is laid down (its lying is measured at an animal's height, not a person's) | joiner |
| `mp_w228_body_watch` | Phase 5: a dead person's or animal's body that leaves the joiner's game within ten minutes of its death is written to the log | joiner |
| `mp_w228_head_keep` | Phase 5: a listener's own Henry keeps his head in the pictures of a conversation he listens to (his body is told "not first person" the game's own way for the listen) | the listener |

## 0. The schedule as it went

Hour 0 = 2026-12-05 17:17.

| phase | box in the order | as it went |
|---|---|---|
| 0 — the field logs read, the bench made ready | hours 0–1.5 | 12-05 17:17–18:47 |
| 1 — scenes on the joiner | hours 1.5–8 | 12-05 18:47 – 12-06 08:15, with the maintainer's pause (20:17–23:00) and his correction of item 3 (section 2) inside it; about 6 hours over its box |
| 2 — the rejoin | hours 8–11 | 12-06 08:15–11:00; 50 min over its box (re-runs of three cases whose staging missed), taken from Phase 3's |
| 3 — conversations | hours 11–15.5 | 12-06 11:00–12:21, then from 16:17 (the maintainer's second pause between); pushed with Phases 4 and 5 on 12-07 08:26. Two faults found after that were fixed and pushed as commits of their own: the joiner's talk (section 5.4) 12-07 14:12, the bark (section 5.5) 12-07 23:39. The bars read again on the final build 12-07 23:50 – 12-08 04:51 |
| 4 — the conversation camera | hours 15.5–18.5 | measured 12-06 11:30 inside Phase 3's talks; the fix built 16:19; its other parts (the depth of field, the bystanders, the speakers' pose, the listener's own figure) built and measured through the night; pushed 12-07 08:26; measured again on the final build 12-08 00:00–04:51 |
| 5 — the marks and the re-checks | hours 18.5–21 | from 12-06 16:17, on the bench between Phase 3's and 4's runs; the marks pushed 12-07 08:26; the joiner's crash found in those runs, reproduced, fixed and pushed 12-07 11:24 (section 7.8). The re-checks ran first on the build before (12-07 14:30–22:00) and found the bark fault; they were run again, all of them, on the final build (12-07 23:50 – 12-08 04:51), and the duel set and the join once more after that (section 7.7) |
| 6 — build, documents, push | hours 21–24 | 12-08 09:20–10:05: the gates (102 of 102), the version and documents commit, pushed 09:40; the installer built 09:50; its record pushed after it (section 11) |

The first pause moved every later box by 2 h 43 min; the correction's work (the other-character stretch shown, not held) took
the rest of Phase 1's overrun. **The boxes ended at the second pause.** The maintainer paused the run again on 12-06 from 12:21
to 16:17 and, because work had been added to the order, reset its clock with his "Go ahead": every item is to be completed,
none cut or left as findings only for lack of time. So nothing below was dropped for time — the dance and the partner's voice,
first planned as findings only, were worked to fixes — and from 16:17 Phases 3, 4 and 5 shared the bench, each pushed when its
own bars were read. What is not done is not done for a reason said where it stands, never for the clock.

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
  follow, all in bench runs) and the run went on. **One more kind, late, twice** (12-07 01:13 and 06:16, in bench runs of
  Phases 3 and 4): the joiner's game went down in the game's own code for people's behaviour, a frame or two after the mod had
  frozen again a copy that had been awake for the host's order. The first write-up of this order left it at "seen once,
  nothing changed"; the second read it as the game's AI update overlapping the mod's command and built a lock against that
  (`mp_w228_ai_window`) — **that reading was wrong**, by the lock's own counters. The crash was then made to happen on demand,
  its cause read in the game's code and in a memory dump, and fixed with two more switches (`mp_w228_tree_quiet`,
  `mp_w228_freeze_hold`). All of it — the wrong turn too — is section 7.8.
- **The bench's keys.** Twice a whole run's conversations had no spoken line: Windows refused the bench's long-running script
  the right to bring its own game window to the front, and the rig sends no key to a window that is not in front. A freshly
  started process is granted the same request, so the rig's helper now asks once more from one (for the rig's own window only,
  as before). Those two runs are not counted anywhere.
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

## 5. Phase 3 — conversations

### 5.1 What the field session showed [field]

- **The courtship nobody could start.** The joiner took the bailiff's son's bet in his own conversation; on the host, the replay
  of that step left out the step's conversation nodes (the gate "not run here (host-dialogue …)", twice), and those nodes
  include the one that **opens** the courtship on the girl. When the host then spoke to her, his talk was refused: the
  conversation "is not loaded" (`refused-notloaded`, twice). Whole host log: two such gates, two such refusals.
- **A listener held after the conversation.** The joiner auto-joined the host's conversation; six seconds later his game's
  clock rule noted "a forced dialogue with Henry started" (by our reading [reasoned]: the joined conversation's own stand-in
  dialogue on his side, which the clock rule counts as a new conversation); after the conversation's end, four interactive
  scenes were still open on his side and his HUD stayed hidden — inside the wedding's scene stretch that Phase 1 rebuilt.

### 5.2 What was built [code]

- **`mp_w228_talk_open` (the host's DLL):** inside the replay of a step that came from the joiner's conversation, a
  conversation's *wrapper* — the node whose run opens the conversation on its NPC — runs in the host's world; the conversation
  nodes inside it, the ones that would start a conversation for the host's own player, stay left out as before. The host's
  log says each: "a conversation's wrapper opens here, it starts none". The other direction needs nothing new: a step of
  the host's is the world's, and the joiner's game receives the host's state.
- **`mp_w228_talk_close` (the listener's Lua):** when the starter's conversation ends, the listener's view ends with it, any
  dialogue his own game opened beside it while he listened is interrupted (only one opened after the listen began: what he
  had at its start is his), his HUD is restored, and 0.1–3 s later a check logs whether he is free: no dialogue, the three
  HUD parts visible, no scene running (`W228-TALK check … -- free`).

### 5.3 Results against the bars [bench]

**The courtship**, from a copy of the field session's own autosave taken before the bet (so the bet is taken in a real
conversation with the bailiff's son, played with the keys — the path the field's fault was on):

| started by | the other player talks to the girl | the host's log |
|---|---|---|
| the joiner (three clean runs; a fourth was staged mid-conversation and is not counted) | **the host: 3 of 3** — his conversation with her started and ran 148 s each time; his copy of the courtship opened 4.4–4.6 s after the joiner's step | 2 wrappers opened in the replay each time (the courtship's, the son's), gates 0, refusals 0 |
| the host | **the joiner: 4 of 4** — his conversation with her ran 157.6 s, 155.8 s, 152.4 s and, on the final build, 148.0 s (his copy of the courtship opened 5.4 s after the host's step) | 2 gates each: the joiner's own conversation with the girl, replayed on the host, leaves out the two nodes that would start a conversation for the *host's* player (as designed); 1 wrapper opened |
| the joiner, `mp_w228_talk_open` off (the twin) | the host: **0 of 1, as it must** — his copy of the courtship still closed after 24 s, the girl had nothing for him | the two wrappers gated, as in the field |

One host-started run is not counted: the bench's joiner Henry wore nothing (its save holds a weapon only) and the girl answered
him with her lines for a naked Henry. The bench dresses him in the host Henry's clothes since.

**More quest conversations a step of the other player opens.** On a copy of the field session's save at the wedding, in the
quest's own order. The step is made in the starter's game; the other player then walks up to the person and starts the
conversation himself (the game's own talk), and the row counts when the conversation the step opened is the one he gets.

| the host's step → **the joiner starts** | person | |
|---|---|---|
| the smith's lost sword taken on → `s_ptackem_a_konkubinou` | `tvez_concubine` | started |
| the capon found → `se_synem_rychtare_o_meci` | `ttkc_bailiffSon` | started |
| the huntsman found drunk → `s_hajneho_zenou_o_tom_kde_je_hajny` | `tvid_huntsmansWife` | started |
| help promised to the huntsman → `jindra_nese_hajnemu_vyvar` | `tvid_huntsman` | started (offered only to a Henry who carries the quest's broth: the quest's own trigger gave it to him) |
| the settlement with Jakeš → `s_bozenou_po_vyreseni_jakese` | `tvez_bozena` | started (three open conversations of hers in one talk, as the game joins them) |
| the feast's table emptied → `s_kucharkou_o_prazdnem_stole` | `tsem_woman_1` | started (after her first greeting, which leads into it) |
| the clumsy dancer's turn → `nesikovna_divka_bali_jindru` | `tsla_woman_2` | started |

**7 named, 7 started** (the wrapper open in the joiner's game 4.4–5.5 s after the host's step). Three more steps were tried and
are **not tests**, each for a reason seen in the *starter's own* game, which the bench now asks as a control: the huntsman's
happy end was offered by neither game after its step; the cook's daughter's later conversation did not open in the starter's
own game from that step alone; the drunk girl's conversation was open, and both games' girl offered her other open
conversation first.

| the joiner's step → **the host starts** | person | |
|---|---|---|
| the smith's lost sword taken on → `s_ptackem_a_konkubinou` | `tvez_concubine` | started |
| the capon found → `se_synem_rychtare_o_meci` | `ttkc_bailiffSon` | started |
| the huntsman found drunk → `s_hajneho_zenou_o_tom_kde_je_hajny` | `tvid_huntsmansWife` | started |
| help promised to the huntsman → `jindra_nese_hajnemu_vyvar` | `tvid_huntsman` | started |
| the settlement with Jakeš → `s_bozenou_po_vyreseni_jakese` | `tvez_bozena` | started |

**5 named, 5 started** (open on the host 4.4–5.0 s after the joiner's step). **Twelve conversations, both ways, where ten were
asked.**

**What these staged rows do not test, said plainly.** A joiner's step reaches the host on two paths. A step made *inside the
joiner's own conversation* goes as a replay: the host runs the step's whole consequence on its own node — and there the
conversation wrappers were left out (the field's fault; `mp_w228_talk_open` acts here). A step made any other way travels as
the plain change of a quest value, and the host's own graph opens the wrapper. The bench makes a step by firing its out-port,
*outside* a conversation — none of these steps' own conversations is offered at this point of the save, the bench asked each —
so all five joiner rows above travelled on the second path, and their twin (the switch off) reads the same 4 of 7 as the run
with it on. They show that a partner's step opens the conversation for the other player; they do not show the fix.

**The fix is shown by the real conversations:** the courtship above, and a second chain made for it —

| the joiner really talks to the wedding's drunk girl (`s_opilou_divkou`), played through with the keys; its own step fires | with the fix | the twin (`mp_w228_talk_open` off) |
|---|---|---|
| the host's log | the replay ran; **5 wrappers run in it, gates 0** | the replay ran; **the same 5 wrappers gated, 0 run** |
| the host's copy of the girl's conversation with her mother (which the step opens) | **open** 9 s after | closed |
| the host's copy of the drunk girl's own conversation (which the step closes) | closed | **still open — the host's girl still offers it** |
| in the host's world | the girl and her mother **have their conversation** | nothing |
| the joiner's own game | mother's open, the girl's closed | the same: the two games now disagree |

**`refused-notloaded` for a node that exists in the host's world: 0** in every run of this phase, and in every one of the order's 197 bench runs (the final build's among them), against 2 in
the field's host log.

**"Not run here (host-dialogue …)" and `refused-notloaded`, counted by quest.** The field's host log: 2 gates and 2 refusals,
all in the wedding (`Barbora.trosecko.svatba`). The bench with the fix: gates 6, all in the wedding and all of the designed
kind (the three host-started courtships, 2 each: nodes that would start a conversation for the host's own player), refusals 0;
wrappers opened inside replays 29 — the wedding 23 (the joiner-started courtships 2+2+2+2, the host-started 1+1+1, the drunk
girl's chain 5, the run of ordered steps 7) and the gunpowder mill's quest 6 (`Barbora.trosecko.pracharna`, in a run of ten
ordinary joined conversations: the bailiff's and the miller's talks, whose steps open others). The twins: 2 + 5 gates,
on exactly the wrappers the fix opens. (Counted over the runs up to the build before; the final build's courtship run is not in
these sums.)

**A joined conversation lets go.** On the final build, every joined conversation of its runs outside the wedding's chain
counted (the camera's, the voice's, the bark's and the choice check's; `mp_w228_talk_close` on in all): **30 conversations
stayed joined to the starter's end — 12 started by the host, 18 by the joiner — and in 30 of 30 the listener was free within
1 s** (no dialogue, the three HUD parts visible, no scene running; the slowest 0.37 s, most 0.2–0.3 s). **Interactive scenes
left open: 0.** The bar asks for twenty. The build before read the same over more runs: 56 of 56 (29 and 27; the slowest
0.55 s).

Not in that count, each for its reason: two conversations left by the listener's own cancel (the choice check below does that
on purpose); two that the bench's host did not join because he was in a conversation of his own — a guard's arrest
conversation: the bench's save has the host's weapon drawn, and a player's own talk comes first, as the rule is; the dance's
conversation, which is never joined. And the conversations of the wedding's chain (section 7.7), which are the story's own
and end into scenes: **its first conversation let the joiner go 1.15 s after the host's end — over the second asked, and
written here as not reached for that one.** The end's word reached the joiner's game 0.55 s after the host's end and the mod's
first look that found him free came 0.60 s after that, in the castle's crowd, where the two bench games run at 7–20 frames a
second; the chain runs of the builds before read 1.48–1.93 s at the same place. The chain's second conversation ends into the
next cutscene, where the HUD is away as it should be, and has no check of this kind.

On the builds before, the bench's host left listen after listen as "own talk", and this write-up first read that as "the host
was arrested". Mostly he was in no conversation at all: section 5.5.

**The dialogue choice still stands for both** (the WO-201/203 checks, unchanged; the final build): the host starts four
conversations and the joiner three, all seven listened to by the other. The ten cases, 10 of 10 right: a pick the starter
changes shows "Your pick" on the changed row; a pick he clears shows "Their pick" and the listener stays; a listener's pick
the starter does not follow reads "Their pick", one he follows "Your pick"; a listener's leave is a cancel, the starter is
told and goes on alone. Lines: with the host starting the listener received 10 and voiced 8; with the joiner starting 22 and
21. **The vote's mark on the starter's row: within 0.3 s in 9 of 10 (137–203 ms); one took 576 ms**, and the bench's step
is marked failed for that one alone. Over this check's four runs on the last three builds: 46 votes, 42 within 0.3 s; the
four over it (483–658 ms) each fell into a stall of the bench's link — the bench's relay plays the field session's link on the
joiner's side, with two stalls a minute of 0.3 to 0.9 s (section 6.3). A vote is one small reliable message; nothing of the
mod's waits in those half-seconds.

**The twin of `mp_w228_talk_close`, and the field's own state on the bench.** In the bench's ordinary joined conversations
no dialogue of the listener's own opens beside the listen, so the switch has nothing to do and its twin reads the same (3 of 3
free). The field's fault needs a request of the listener's own that is still open while he listens. Two presses in the field's
order do not make that state on today's build, in four tries of the order and the timing: a press on a person the host
already talks to is answered "They're busy with your partner" and makes no request; a press that lands before the
conversation is announced starts his own dialogue 0.3 s later, which cannot run on a person the host talks to and is released
after 3 s — and only then he listens. So the state was made directly: three seconds into the listen the bench sends the
listener's game one talk press on *another* of the bench's people (a player's own keys are locked while he listens; in the
field it was his earlier press, still open).

| the listener's own request, open while he listens | with the fix | the twin (`mp_w228_talk_close` off) |
|---|---|---|
| at its retry time, 4 s after the press | **withdrawn** ("own request … withdrawn (its retry was due)", the engine's request cancelled), twice in two | **retried**: the press is made again, and a dialogue of his own game opens under the listening view, twice in two |
| when the starter's conversation ends | no dialogue of his own; **free 0.18–0.20 s after** | his own dialogue still open ("own_dialog=true (at start false)"); the check 3.1 s after: in a dialogue, a scene running — **NOT FREE**, twice in two |

That is the field's fault, and the field's fix. One row of the run with the fix reads as a failure and is none: that listen
lasted 8 s and ended 2.8 s after the staged press, so the press was still open and not yet due; the listener was free 0.15 s
after the end, and the retry then started the conversation he had asked for — after the listen, not under it. The second
action of the switch — a dialogue of his own that is open when the listen ends is ended with it — was seen twice by itself
in earlier runs (a guard's arrest dialogue on a bench staging fault, and a dialogue on the host's side), each time "free".

### 5.4 A joiner's talk that was "not taken" [bench] [code] (`mp_w228_talk_keep`)

Not a mark of the field session by name, and found late — in the runs of the build that was then to ship (the crash
fix's), when both of a run's two conversations started by the joiner failed. The logs of this order had been showing it all along and it had been read as
bench noise; it is not.

- **Seen.** The joiner presses talk on one of the tavern's people. Nothing happens for eight seconds. Then a conversation
  opens that is not the ordinary one: the game's "forced" kind, with the person's haggle and bribe lines in it and no
  greeting, waiting for a key — and the partner is never told, so he cannot listen in. The mod's own line for it:
  "the request and its retry were not taken: the conversation is started the game's own forced way" (WO-221's last resort).
  Over this order's bench runs before the fix: **10 of the joiner's 133 talks (7.5 %), in 9 of 40 runs.**
- **Cause** [code]. The joiner's talk wakes the copy's whole brain: the game's own dialogue needs it. The DLL is told so with
  the talk's ask ("is in a conversation here"), and since 0.65.0 the lanes that show the host NPC's day on the copy stand
  down for that word. Two lanes did not read it:
  - **The brain census** (0.64). It freezes any copy it finds running that is not exempt. The exemption of a copy woken for
    a talk is told by the script, and it arrives some frames *after* the wake; a census sample that falls between the two
    froze the copy again under the talk's ask — 40 to 80 ms after the talk's word, in **6 of the 10**.
  - **The order rules** (0.65.6, 0.66.0). An order of the host's blocks the copy's own decisions, holds its behaviour parts
    back — the dialogue one among them — and ends in a freeze. A seated copy that the talk made stand up was "ordered
    again" (its seat loop had ended), and a copy whose host NPC sat down in that second was given the seat order: woken
    and frozen 0.1 to 1.7 s after the talk's word, in **2 of the 10**.
  - The other 2 of the 10 have neither in their logs (in one the host's NPC was walking off at a run and the copy was
    following it). They are not explained.
- **Fix.** Both lanes read the conversation's word now. The census leaves a copy in a conversation awake (logged and
  counted). The order rules give it no order; an order it is under is **given up without a freeze** — its decisions
  unblocked, its behaviour parts let run, a pause that was queued and not yet given taken back — and a copy frozen a
  moment before, whose guards are still kept (section 7.8), has them taken off at once. When the conversation ends the copy
  is like any other again: the seat rule seats it, the census freezes it when its two minutes are over.
- **Measured** [bench]. On the builds with the fix (the bench's last four builds, the final one among them): **the joiner
  asked 93 talks in 24 runs and 1 went the forced way (1.1 %)**, against 10 of 133 (7.5 %) before. The final build alone: 26
  talks in 8 runs, none forced. The one: a woman of the tavern, while a fight around the bench's host had the tavern's
  people running for the guards; neither of the two causes is in its log. The lanes' own counters over those runs: a copy
  in a conversation left awake by the census 311 times; an order given up for a conversation 23 times; a frozen copy's kept
  guards taken off for a conversation 0 times (that moment did not come up). Both games alive at the end of every run.
- **What stays.** The talks with neither cause (2 of the 133) are not explained, and a talk that does go the forced way is
  still not told to the partner. A copy woken for a talk is a whole awake brain, frozen again two minutes later the old
  way — the way section 7.8 names as not closed.

### 5.5 A listen refused for a bark [bench] [code] (`mp_w228_listen_bark`)

Found by the re-checks themselves, on the build that was to ship: the run of the wedding's chain failed its own bars — the
joiner listened to 45.9 % of the host's conversation time where 95 % is asked, and the "held" line was shown once.

- **Seen.** The host plays the other character and that character's conversation starts by itself (210 s long). The joiner's
  game is asked to listen, as in every run before, and 0.7 s later it leaves: "own talk". For the 210 s the joiner stands
  held, and after 13 s the line "Your partner is in a part of the story your game cannot show" is on his screen. The joiner
  was in no conversation. **His own Henry had said that he is hungry** — the game's bark, 20 ms before the listen began.
- **The same fault had another face on the bench,** read wrongly until then. The bench's host stands in the village with his
  weapon drawn; the bailiff calls on him to give himself up, again and again. Every time the host was to listen to the
  joiner's conversation in such a moment he left at once, "own talk" — ten times in a row in one run. This write-up first
  called that "the host was arrested: his own conversation is his". He was in no conversation either: the bailiff's call is a
  bark *at* him.
- **Cause** [code]. A player in a talk of his own does not listen to his partner's (an older rule: his own talk's keys and
  the listen's would both be live). The three gates that ask "is he in a talk of his own?" — the auto-join, its retry, and the
  last one when the listen's view comes on — asked the game's own flag, `IsInDialog`. That flag is also true while the
  player's own Henry barks (hunger, a grunt, a shout) and while somebody near barks at him or beside him: a guard's call, a
  neighbour's greeting, a villager muttering on his way to bed. (The mod has known this of the flag for a long time — the
  leash's rule and the duel's both look for a real conversation instead; the listen's gates never did.) And the last gate's refusal was
  final: it was told to the partner as this player's own leave, so the join was never asked again, however long the
  conversation went on.
- **How often** [bench]. In all of this order's bench runs a listen was refused or left as "own talk" **20 times. In 18 of
  the 20 no conversation with the player among its speakers was open** by the engine's own lines (in 2 one was: a trade, a
  talk). The engine's dialogue line just before the refusal: the bailiff's repeated call (3), a neighbour's greeting (3), a
  villager's own monologue (2), the player's hunger bark (1), none within four seconds (9). The three joiner logs of the
  0.65.6 field session have no such refusal — it needs a bark in the same second as a listen's start — so this is a bench
  finding, and one a session of people would meet sooner or later: a greeting in passing is the commonest line in the game.
- **Fix.** The three gates ask for a *conversation* of the player's own: the agent reads the engine's own lines for every
  dialogue that starts and ends (as it already does for the rule "a save does not wait for Henry's stomach"), keeps the
  count of those with the player among their speakers that are no monologue and no bark, and tells the script — at every
  change, at each connection and once a minute. The gate refuses when that count is above zero, or when the engine's
  conversation stand-in for the player exists; a script that was never told goes by `IsInDialog` alone, as before. Two things
  for the moments the agent's word is some frames behind the game: a conversation of his own that began together with the
  listen is seen in the listen's first second and a half, and his own talk comes first then (as the rule always meant); and
  a refusal at the last gate is no longer final for a conversation that started by itself — the join is asked again once a
  second while it stands (eight times at most), and the retry's own gate waits for a real talk of his to be over.
- **Measured** [bench]. A run made for it: before each join is asked, the listener's game is brought to say "in dialogue"
  with no conversation of his own open. The real bark was tried first — the listener's hunger set low and the game's own
  flag waited for — and did not come within the 25 s the run gives it; so the run's stand-in raised the flag (the listener's
  own script answers "in dialogue" for 7 s; nothing of the engine is touched). Three conversations each:
  - the joiner listening, the fix on: **let through 3 of 3, refused 0**, the listen on 2.4–2.5 s after the ask;
  - the same with `mp_w228_listen_bark` off: **refused 3 of 3** — two of the three were never listened to, the third only
    after the bench's own ask 5.7 s later (a player has no such second ask);
  - the host listening, the fix on: let through 2 of 2 (the third conversation was lost to a fight of the bench's host).
    That run found a gap: with a bark let through at the listen's start, the rule that ends a dialogue of the listener's own
    under the listen read the bark as "his own dialogue was open at the start" and stood aside — a guard's arrest
    conversation then opened under the listen and stayed open at its end. The rule asks the same question as the gates now.
  - **The final build**, the host listening: let through 2 of 2, the listener free 0.22 s and 0.27 s after the starter's
    end (the rule's "open at the start" read false); the third conversation was **refused, rightly**: the host was in a
    guard's real arrest conversation (the engine's own line names it; the agent's count read one conversation of his).
  - **The wedding's chain on the final build** (section 7.7): the joiner listened to **99.6 %** of the host's
    self-started conversation time (397.0 of 398.5 s) where the build before read 45.9 %; the "held" line 0 times.
- **What stays.** A bark is heard under the listen (Henry says he is hungry while the partner's conversation plays): nothing
  is done about that. A conversation that the game forces on a listening player in the middle of a listen (a guard who
  really arrests him) is not ended by the mod and is dealt with when the listen ends, as before.

## 6. Phase 4 — the conversation camera

### 6.1 The measure first [bench]

Built (`mp_w228_cam_probe`, off by default, listed by `mp_w228_status`): for a joined conversation, on both machines, the frame's
rendered view (place, direction, field of view) on the DLL's clock — one clock on the bench, where both games run on one PC — at
most every 50 ms and at every jump; where the current speaker's head is on each screen; who speaks. The bench's reader pairs the
listener's view with the starter's at the same moment of the conversation and measures place, direction, how late a cut
arrives, whether the speaker's head is in the frame, and how far the listener's copy of the conversation's NPC (the shot's
anchor) stands and faces from the starter's.

Measured before any change, eight conversations the host started with one of the bench save's people, the joiner listening
(two more had his probe off: a console call the bench sent was dropped):

| | the joiner listening (before) | bar |
|---|---|---|
| camera place within 0.15 m of the host's | 29.1 % of 4,200 samples | 90 % |
| direction within 3° | 30.1 % | 90 % |
| a cut shown within 150 ms | 31.4 % (median 143–190 ms per conversation) | — |
| the speaker's head in the frame | 85.8 % (on the host's own screen 99.8 %) | 95 % |

**What differs, and why it is worse for the joiner** (the candidates of the order, each ruled in or out by the numbers):

- **The anchor NPC's copy standing or turned differently — ruled in, the largest.** The listener's shot was framed on his own
  copy of the NPC. In seven of the eight conversations that copy stood 0.7 m off the host's NPC and turned 54–81° from it (the
  90th percentile), once 22 m off and turned 138°; there place and direction were within the bar on 0–31 % of samples, while the
  pose *relative to the anchor* arrived right on 50–99 %. In the one conversation where the copy stood exactly where the host's
  NPC stood, the joiner's camera was within the bar on **99.3 %** of samples in place and in direction. The same cause in the
  wedding's prison (section 3.4): the copy of that conversation's NPC stood 1,367 m away, so the joiner's camera stood in
  another place.
- **The cut's timing — ruled in.** A cut reached the joiner's screen 143–190 ms after the host's (median per conversation): the
  listener's play-out runs 100 ms behind the starter's clock by design (to interpolate between samples), plus the way.
- **The field of view — ruled out:** equal on every sample. **The sample rate and what happens between samples — ruled out** as a
  cause of the misses: away from the cuts the numbers are the same as overall (place 30.3 %, direction 30.4 %).
- **The depth of field not being sent — ruled in, by the frames.** The probe measures where the camera stands, not what the
  picture looks like. With the camera right, the first frames side by side showed the same shot blurred on the starter's screen
  — the game's dialogue focuses on the speaker and blurs what is before and behind him — and sharp from the grass at the lens
  to the horizon on the listener's. The game's dialogue sets the engine's own "user" depth of field for each of its shots (the
  post-effect parameters `Dof_User_Active`, `Dof_User_FocusDistance`, `Dof_User_FocusRange`, `Dof_User_BlurAmount`, and
  `Dof_BlendSpeed`); a listener's game runs no dialogue, so nothing set them there. Read on both games every 2 s through three
  conversations: the starter's switch on, focus at 2.7 m, 1.0 m or 32–34 m by shot, range 1.5, blur 0.4–0.8, blend 1,000; the
  listener's switch off throughout.
- **The bystanders — not on the order's list, found in the frames, ruled in.** In a conversation with people standing by, the
  listener's screen showed them and the starter's did not: once four guards, one of them a few metres before the lens and
  filling a third of the listener's picture, where the starter saw the open road to the man he spoke to. The game's dialogue
  takes the people around a conversation out of the starter's picture while they stay in the world (its own parameter
  `HideNearbyNPCs`), and shows the speakers as twins of themselves (`DialogTwin_<name>`) with their own bodies taken out the
  same way. It does this with the entity's "invisible" state — bit 18 of the entity's bit word — not with the hidden state a
  script can read (`IsHidden` said false for every one of them). Made visible with a second probe line (`W228-VIS`: every 2 s
  each game writes every person within 45 m of its camera with that bit word): of 133 words that differed between the two
  games for the same person, all 133 differed in bit 18 alone — the four guards and the man spoken to, set on the starter's
  game, clear on the listener's.
- **The anchor NPC's copy *posed* differently — ruled in, by the frames.** With the camera, the blur and the bystanders right,
  the frames side by side still differed in the people themselves: on the starter's screen the two speakers face each other,
  on the listener's each stood as his body stands in the world — one with his back to the other, or a step aside. The game's
  dialogue does not show the speakers' bodies at all: it shows a twin of each (`DialogTwin_<name>`), turned to the other
  speaker and sometimes moved, and takes the body out of the picture. The listener's game has no dialogue and no twins; it
  drew the bodies. Measured from the starter's twins against the listener's bodies: turned by up to 179°, moved by up to
  2.3 m.
- **The listener's own figure in the shot — ruled in, twice.** (1) His own body, drawn from outside by the starter's camera,
  had no head (mark 3, section 7.5: the game's first-person state of the body). (2) Where the starter's game took the
  listener's figure out of its picture as a bystander, the listener's game still drew his own body there.
- **The speakers' look, head poses and lip movement on copies** — the head's place is measured (the head misses, 85.8 %,
  follow the framing misses above); lip movement and the look of the eyes are not measured by anything here. Seen in the
  frames and not pursued: the partner's figure may wear another hair and beard than the same Henry on his own screen (the
  figure's look is taken from the join, his own from his save).

### 6.2 What was built [code] (`mp_w228_cam`)

- **The shot is framed where the starter's camera stands, in the world.** The listener's camera was placed relative to his own
  copy of the conversation's NPC. Now it is placed relative to that copy only while the copy stands where the starter's NPC
  stands — within the bar's own tolerance, 0.15 m and 3° (and it goes back onto the copy only when the copy is within 0.10 m and
  2° again, so it does not flip at the edge) — and otherwise at the starter's camera itself: his place, direction and field of
  view as sent. The DLL logs each change of footing (`W228-CAMFRAME`), and `mp_w228_status` counts the frames on each.
- **A cut is shown when it arrives.** The play-out runs 100 ms behind the starter's clock to move smoothly between samples. A
  sample that is a cut (flagged by the starter, or a jump in place or direction) no longer waits out those 100 ms: the play-out
  holds the cut's time until the clock has caught up with it.
- **The starter's samples are passed on every 5 ms** instead of every 33 (the agent's pump, only while the switch is on), and
  the wait is a real one. A first build asked for 10 ms with the runtime's ordinary delay: that ends on Windows' timer tick,
  15.6 ms, so the pump ran every 16–31 ms. The wait is now Windows' own high-resolution timer (a timer and a wait, nothing
  else; where the system has none, the ordinary delay as before), and the pump's question to its game is a priority call at
  the pipe's gate: it waits for the one call in flight at most, not behind the ordinary line. Each pump writes its real
  period into the agent's log when the conversation ends.
- **Where a cut's time goes can be read** (with the probe on): the agents write a row for each cut at each stage — drawn on
  the starter's screen, asked for by his agent, answered, handed to the link, taken off the link by the listener's agent, read,
  handed to his game — and the listener's DLL the frame that showed it.
- With the switch off the listener's camera is 0.66.0's: on the copy, every sample 100 ms late.
- **Where a cut's last stage goes can be read too** (with the probe on): the listener's DLL writes, for each cut, at which of
  its frames after the sample's arrival the cut was played and how long that frame and the one that drew it took
  (`W228-CUTPLAY`).

**The depth of field (`mp_w228_cam_dof`).** While a partner listens, the starter's agent asks its game five times a second for
the five values; the mod answers with one event when a value changed (and every 2 s); they go to the listeners on the
conversation's own lane (a new kind, 15, appended; numbers only, checked on both agents before anything reaches the other
game's script), and the listener's mod sets them for as long as he listens. A value set there stays — his game takes nothing
back by itself, measured — so his own five values are remembered at the first set and put back on every way out of the
listen. With the switch off nothing is asked, sent or set.

**The bystanders (`mp_w228_cam_hide`).** The starter's DLL lists the people its own dialogue has taken out of its picture:
four times a second it walks the people within 45 m of its camera (the leash recorder's read-only walk, on the engine's
thread, at the point in the frame the camera is sampled) and reads each one's bit word — only while this game samples a
conversation's camera for a partner and its agent has asked within the last 2 s (the switch off: no ask, no walk). A speaker —
anybody with a twin of his name — is left out of the list (on the listener's screen the speaker's copy *is* the speaker), and
so is any name that is not plain letters, digits, `_`, `-` and `.`, or a partner's figure's own name (the name goes into the
other game's script call; the rule is checked in the DLL and again on both agents). The list is served to the pipe from its own
lock, off the engine's thread. A changed list, and every 2 s the same one, goes to the listeners (conversation kind 16,
appended); the listener's mod stops drawing those people — the script API's own draw slot, the means the mod already uses
for the player's own body: the picture only, nothing of a body's place, physics or state — together with what they carry as
entities of their own (a copy's held tool is a prop of the mod's; the first bench frame showed the man gone and his tool in
the air), and draws every one again when the list drops him and on every way out of the listen. Tried first and ruled out:
the view-distance ratio set to 0 does not take a person out of the picture. A fault in the walk turns the walk off for the
session and leaves the camera's own sampling alone. With the switch off the listener's picture keeps everybody, as before.

**The speakers' pose (`mp_w228_cam_pose`).** The same walk reads where each twin stands and faces (twins are listed from up to
150 m: a conversation begun 52 m apart had one twin at a time within the bystanders' 45 m) and the starter's agent sends the
rows with the bystanders' list (conversation kind 17, appended; a name and four numbers a row, checked on both agents). The
listener's mod draws each speaker's *picture* at the twin's place and heading: the script API's draw slot can be moved and
turned against its body — proven on the bench first, on both games: the picture turns and moves on screen, the body, its
physics and its state stay where they are. "The starter's own player" is, on the listener's screen, the starter's figure. The
starter's body turns with every cut of his camera, so the listener's mod keeps the twin's pose *in the world* and works the
picture's offset out again from where the body is now, sixteen times a second, on a short timer chain of its own that ends
with the listen; every picture is put back on its body when the starter's list drops it and on every way out. A body more than
15 m from its twin is left alone (it is somewhere else altogether). With the switch off the bodies are drawn as they stand.

**What a person wears as things of its own.** A sword at the hip, a hammer in the belt, a shield on the back are entities of
their own in this game, not parts of the body's picture: the first frames with a bystander taken out showed his weapons
hanging in the air, and a turned speaker's sword stayed where his body was. Which things are *worn* was read from the game
on the bench: the item's owner (the game's item manager) is the person, and the item says it is in use — a thing lying two
metres from its owner says it is not. The listener's mod un-draws a hidden bystander's worn things with him (and draws them
again first), gives a posed speaker's worn things the same turn and move as his picture, and treats the listener's own worn
things like his own body.

**The listener's own figure (`mp_w228_cam_self`).** The bystanders' list names a partner's figure when the starter's game has
taken it out of its picture; the listener's agent finds its own figure in the list, takes it out (a player's own body is not
a copy to un-draw by name) and tells the mod, which does not draw the listener's own body for as long as the list has it. His
own head: section 7.5.

### 6.3 Results against the bar [bench] [frames]

**On the final build**, every switch on, the probe on for the measure. Both games run on one PC and are joined through the
relay. **The bench's relay plays the field session's link** on the joiner's side, in both directions: 30 ms of delay with
20 ms of jitter, half a percent of loss, and two stalls a minute of 0.3 to 0.9 s. Every number below has that link in it (the
joiner's own `ping` reads 94 ms there, the host's 0), and a cut that falls into a stall is late by the stall.

| | the joiner listening | the host listening | the bar |
|---|---:|---:|---|
| conversations (samples) | 6 (2,822) | 11 (4,659) | six each way |
| the camera's place within 0.15 m of the starter's | **99.1 %** | **98.4 %** | 90 % — reached both ways |
| its direction within 3° | **99.2 %** | **99.0 %** | 90 % — reached both ways |
| the same, away from cuts | 99.8 % / 99.9 % | 99.2 % / 99.7 % | |
| conversations with 90 % of their own samples inside both | 6 of 6 (lowest 97.4 %) | 11 of 11 (lowest 96.3 %) | |
| a cut: drawn on the starter's screen → shown on the listener's, p50 / p90 / max | 116 / 235 / 490 ms | 115 / 181 / 844 ms | |
| cuts shown within 150 ms | **26 of 34 = 76.5 %** | **49 of 61 = 80.3 %** | "within 150 ms" — **not reached** |
| the current speaker's head in the frame, the listener's screen | **99.1 %** | **96.6 %** | 95 % — reached both ways |
| the same on the starter's own screen | 91.6 % | 79.1 % | |

(Four more conversations had fewer than 20 samples and are not counted.)

**The joiner's numbers against the host's.** Place 0.7 points higher, direction 0.2 higher, the head 2.5 higher; cuts within
150 ms **3.8 points lower** (the median the same, 116 against 115 ms; the 90th percentile 235 against 181 ms). So the joiner's
are no worse in three of the four and worse in the count of cuts — by one or two cuts of 34, in the listener's own frames
(the last row of the next table), not in anything the mod does differently for him.

**A cut within 150 ms: not reached — 76.5 % and 80.3 %; the median cut is shown 115–116 ms after the starter saw it.** Where
the time goes, stage by stage (p50 / p90 / max ms):

| | the joiner listening | the host listening |
|---|---:|---:|
| the starter's agent reads the sample from his game | 5 / 6 / 9 | 4 / 8 / 28 |
| the link (agent → relay → agent) | 47 / 61 / 429 | 51 / 66 / 807 |
| drawn on the starter's screen → in the listener's game | 51 / 68 / 435 | 59 / 84 / 814 |
| in the listener's game → on his screen | 55 / 132 / 357 | 55 / 100 / 125 |

The mod's own share is the first row. The second is the link, its stalls in the maximum. The last is the listener's own
frames: a cut is played at the first frame after it arrives (116 of 116 cuts followed — nothing is left there); that frame
starts 17–18 ms later at the median and takes 35–38 ms to draw (the 90th percentile 63–81 ms, the slowest 93–147 ms), because
each bench game runs with its twin on the same PC. A cut cannot be shown sooner than the link plus one frame; with this link
and these frames that sum is 110–120 ms at the median, and a stall or a slow frame puts it over 150. Each of the 20 cuts over
150 ms was one or the other: a stall of the link (318–807 ms) or a slow frame of the listener's (105–357 ms from arrival to
screen). On a link without stalls and a PC that runs one game the same arithmetic stays under the bar [reasoned]; that was
not measured here, so the bar stands as **not reached, with these numbers.** Against 0.66.0's camera (the twin,
`mp_w228_cam` off, on the build before): 37.9 % and 21.3 % of cuts within 150 ms (median 161 and 190 ms, the slowest 967 ms).
The build before read 71.4 % and 83.6 % with the same code: the count moves by a few cuts from run to run.

**The speaker's head in the frame: 99.1 % and 96.6 % — reached both ways.** Three things about this number, said plainly.
The build before read 88.6 % and 94.5 % with the same camera code: the number moves with which conversations a run had and
which shots the game chose — the game's dialogue cuts to the listener's reaction, shows a speaker from behind, frames two
people with one outside — so it is reached in these runs and is not something the mod holds; nothing was built to "improve"
on the starter's picture. The measure reads where a *body's* head is: with `mp_w228_cam_pose` a speaker's picture can stand
off its body (a turn, and a step where the game moved the speaker for the conversation), so for those speakers the number is
the body's and the frames below are the check of the picture. And the starter's own row (91.6 % and 79.1 %) is no bar to
compare with: on the starter's screen the game draws a stand-in of his own Henry for the conversation, and the measure reads
the body the stand-in replaced [reasoned].

**The twin (`mp_w228_cam` off, on the build before):** the joiner listening, 6 conversations — place 99.2 %, direction 99.4 %,
cuts within 150 ms 11 of 29; the host listening, 3 conversations — **place 80.6 %, direction 86.5 %**, 1 conversation of 3
over 90 %, cuts within 150 ms 13 of 61. (The other three conversations of that twin were left by the bench's host for a
fight.)

**Frames of four conversations, starter and listener side by side** [frames; the WO's notes, sheet `rc7-cam-four`; the final
build]: two started by the host, two by the joiner, each pair taken at one moment. In all four the two screens show the same
shot — the same person from the same side at the same size, the same blur before and behind him, the same people in the
background (in the second, a guard standing behind the speaker on both). What differs, seen in the frames:
- the listener's subtitle sits inside the picture where the starter's sits in the black bar under it, and the listener has
  the mod's "Listening in" / "Their pick" lines;
- in the fourth (the joiner starts, the host listens) the man in the shot is the listener's own Henry: on his own screen he
  has his head (section 7.5) but stands bent and looks down, where the starter's figure of him stands upright and faces the
  lens — a body's stance and face are each game's own, only place and turn are carried;
- an earlier sheet of the same build (`rc7-cam-a`) shows the partner's figure with another hair and beard than his real
  Henry (the figure is built from what the mod sends of him, and hair is not in it — in Known Issues);
- the first listener's frame carries the engine's red development line about a camera that "moved 33 m in a single
  frame": the bench's games run in the developer mode, which prints it when the listener's view jumps to the starter's
  camera; a player's game does not show it.

**The other parts.**
- *Depth of field (`mp_w228_cam_dof`):* in the final build's frames the listener's background is blurred as the starter's.
  The twin (off, on the build before, 3 of 3 joined): the starter's background is blurred and the listener's is sharp to the
  horizon [frames].
- *Bystanders (`mp_w228_cam_hide`), the final build:* with the host starting, 3 conversations had bystanders the starter's
  game took out: 10 names told, taken out of the listener's picture 9 times and drawn again 9 times, faults 0; one name was
  not taken out by name — the listener's own figure, which goes by the next switch. With the joiner starting: 6
  conversations, 8 names, 7 times taken out and 7 times drawn again, faults 0; the listener's own figure was among the names
  twice. The first list of a conversation reached the listener 40–62 ms after the starter's game made it.
- *The listener's own figure (`mp_w228_cam_self`):* the starter's game took the listening partner's figure out of its picture
  in 3 lists of the final build's runs (6 on the build before); each time the listener's agent found its own figure in the
  list and his own body was not drawn. The twin's three conversations (the build before) had no such list — the starter's
  game did not take the figure out in any — so the twin shows no difference in its runs; the difference is in the frames of
  the run that found it.
- *The speakers' pose (`mp_w228_cam_pose`):* the speakers face each other in the frame pairs; the twin (off, on the build
  before, 3 of 3 joined) shows a speaker turned side-on to the camera where the starter sees him from the front [frames].
- *A walk fault:* 0 in every run (a fault would turn the walk off for the session and say so).

## 7. Phase 5 — the marks, and the re-checks

### 7.1 The alchemy bench, and the anvil (marks 1 and 6, "animation for alchemy not playing", "not synced animations") [field] [code] [bench]

- **Cause.** For a partner's minigame the figure played the player's own idle fragment of that minigame. At the alchemy bench
  and at the anvil that fragment is a first-person minigame's rest pose; the work itself is the minigame's steps, which are not
  sent. So the figure stood still for the whole stay: in the field the alchemy idle was held 447 s (the 21:12 mark) and the
  anvil's 189 s (the 22:01 mark — the host was smithing; its own snapshot reads the anvil's idle).
- **Fix (`mp_w228_bench_pose`).** The figure plays the craftsmen's own fragments of the same animation database: the apothecary
  stepping to his bench and working at it, the smith forging. Played where the figure stands (which is where its player
  stands), never aligned at an object.
- **Every player minigame kind, and what the partner's figure shows** (the game's own thirteen kinds):

| kind | on the figure |
|---|---|
| 1 grindstone | the grindstone's own entry and loop |
| 2 reading | **nothing: he stands** (seated: he sits). The book's fragment is refused at once on a figure — it needs the book object the figure does not hold |
| 3 alchemy | the apothecary's work at the bench (was: the rest pose) |
| 4 herb gathering | a plain bend-and-pick clip (the game's own herb fragment is a player-only one) |
| 5 lockpicking | the lockpicking entry and loop |
| 6 grave digging | the digging loop |
| 7 dice | seated at the table, the dice player's idle |
| 8 pickpocketing, 10 battle archery, 11 distract, 13 forge building | nothing: these have no body loop of their own |
| 9 stone throwing | nothing: the game refuses its fragment on a figure |
| 12 smithing | the smith's forging (was: the rest pose at the anvil) |

- **Seen on the bench** (the build before; each fragment asked on the host's figure in the joiner's game, a frame of each
  [frames]): the apothecary's step to the bench, his cooking and his mortar play on the figure and are still running four
  seconds on — the frames show the figure reaching and working with its arms; his loop at the bench plays and ended by
  itself after 3.7 s (the mod asks for it again while the partner brews); the smith's forging loop plays, the figure bent
  to its work; the grindstone's loop plays, crouched. Refused at once, both: the book's fragment (as written above), and the
  smith's *entry* fragment — so a figure's smithing begins with the loop, without the step to the anvil. The two rest poses
  of 0.66.0 play as before (the twin's picture). Both games alive at the end.

### 7.2 The dance (mark 2, "non dancing") [field] [code] [bench] [frames]

- **Cause.** The dance is a quest behaviour on the player and on the dancer. The dancer is one of the host's people: her half
  reached the joiner as that person's own animation. The player's half is a fragment the behaviour plays on the *player*, and
  nothing of a player's own fragments was sent — on the joiner's screen the woman danced alone beside a standing figure. (The
  gate line the order quotes — the behaviour "not run here" on the joiner — is right and stays: a copy runs no behaviour of
  its own.)
- **Fix (`mp_w228_dance`).** The dancing player's DLL catches the dance fragment requested on its own player (the game's party
  dances only) and sends it as a one-shot for his figure; the other machine plays it on the figure, where the figure stands,
  with the variant the pair dances. A second way in reads the player's full-body fragment twice a second, for a dance no
  request announced. The end is read from the player's body and told to the figure.
- **Bench** (a copy of the field session's save at the feast, the host dances with the girl of the 23:05 mark): the host's DLL
  sent the dance (`Party_DancingPlayerWithFemale_Player`, variant 2), the joiner's game played it on the host's figure for 50.7 s
  beside the girl, and stopped it when the host's was over (50.9 s). The frame of the joiner's screen shows the two dancing
  with joined hands. **The twin** (`mp_w228_dance` off, on the build before): nothing is sent, the figure stands beside the
  dancing girl for the whole dance, and the bench's check fails as it must. **On the final build** the run reads as before:
  the fragment sent by the host's DLL, played on the figure for 50.7 s and stopped at the dance's end; the check passes.
- **Not right, seen in the frame:** the name over the dancing figure reads "[in menu]" (the dance holds the player in the
  game's own activity state, which the name badge reads as a menu). Known Issues has it.

### 7.3 The wolf (mark 4, "animals not synced, killed wolf disappeared") [field] [code] [bench]

- **What the field log shows, read again.** The wolf died by the host's word; on the joiner's side the copy's soul was dead but
  its body stayed upright: the engine's own request to lay it down stood unanswered through three tries, and the script
  fallback **refused each time — "it lies already (head 0.69 m up)"**. The lying test was a person's (head at most 0.9 m above
  the feet); a wolf on its feet holds its head 0.7 m up. So the joiner saw a dead wolf standing. The copy was *not* removed by
  the mod: its stream went on for 17 minutes, until the players were 106 m away. What made it vanish from the screen is not in
  the log.
- **Fix.** `mp_w228_animal_lay`: for an animal the lying test is an animal's (0.3 m), so a dead animal left on its feet is
  laid down by the fallback. `mp_w228_body_watch`: a dead person's or animal's body that leaves the joiner's game within ten
  minutes of its death is written to the log (`W228-BODY`), looked for every ten seconds — the next "disappeared" will have a
  line.
- **Bench: the joiner kills a wolf alone** (a spawned wolf of the bench save; the host 30 m off; the joiner's blow is the
  mod's own stand-in for a landed blow, because a level sword swing passes over a wolf that does not fight): asleep, and awake
  on its feet for 8 s first — in both runs it was dead on both screens, lay within 0.9–1.1 s on the joiner's (head 0.00–0.16 m
  up), was not hidden, and was there for the 180 s watched, at the same place within 2.1 m.
- **The same on the build before with the dying copy's path of 0.65.6** (the later order's engine request for a dying copy
  switched off for the run, as the field's build had it): the wolf, on its feet for 8 s first (head 0.59–0.70 m up), was dead
  on both screens, lay on the joiner's (head 0.16 m up) and was there for the 150 s watched, 0.1 m from the host's.
- **The twin does not show the fault, said plainly.** With `mp_w228_animal_lay` off as well, the wolf lay too (head 0.05 m
  up). On the bench the game's own death lays a wolf down, so the fallback had nothing to do in either run: it was asked four
  times in each and refused "it lies already" at 0.16 m and at 0.05 m — right under an animal's measure and under a person's.
  The bench did not get a dead wolf to stay on its feet as the field's did. So the new measure rests on the field's own
  numbers (a head 0.69 m up is "lying" to a person's 0.9 m and "standing" to an animal's 0.3 m), not on a bench difference,
  and **whether the field's wolf now lies is for the testers' scene E to say.**
- **Seen on the way, not fixed:** the agent's check "a dead copy found standing" read these lying wolves as upright (three
  tries each, in both runs): the state it reads says "upright" for an animal on the ground. It did nothing wrong here — its
  fallback measures the head and refused — but its count of "still upright" is not to be trusted for animals. In Known
  Issues.
- **Not checked:** skinning by the joiner (the bench has no key for it); the tester script's scene E asks for it.

### 7.4 The partner's voice (mark 5, "other players voice is not clear") [field] [code] [bench]

- **Which lines play, from where** (measured with the camera probe: the view carries the game's sound listener, so the camera
  is the ear). In ten joined conversations (the joiner starting, the host listening, final code) the starters spoke 72 lines;
  the listeners received 72 and voiced 71 (one conversation ended before its second line). For every line the speaker's head
  was as far from the listener's camera as from the starter's own: within 0.5 m on 100 % of 71 lines (90th percentile
  0.15 m). 27 of them were lines of the partner's Henry, at the same distances. In the field conversation of the mark every
  line was voiced too, and all three stood within a metre. **So no line is missing and none comes from the wrong place.**
- **How loud cannot be read.** This game build's sound layer writes no line for a played voice file, also with its logging
  switched on (the bench tried: only validator warnings). Nothing built here records sound.
- **Cause [code].** Before the game voices a line of a player's own conversation, its dialogue sets a sound switch on every
  participant — the "purpose" of the voice file — to *dialogue*; the switch picks the sound event the file plays with (a
  conversation's, or a bark's with a bark's range and mix). A listener's game runs no dialogue of its own for a joined
  conversation, so each body voiced the line with whatever its switch last was. The partner's figure never had a conversation
  in the listener's game: its lines played as a passer-by's bark — the mark's own words. In a conversation the camera, the
  ear, often stands metres from the speaker (on the bench 1.6 to 21 m), where a bark is thin and a conversation's voice is
  not [reasoned].
- **Fix (`mp_w228_voice`).** With each line of a joined conversation, before the voice, the listener's game sets the
  conversation's speech mode on the speaking body — the partner's figure and the people's copies alike.
- **Bench.** The mode was set before every voiced line (the agent's count equals the voiced lines; refused 0, body not found
  0), on the partner's figure and on the NPC's copy.
- **The final build.** The host starting, the joiner listening: 3 conversations, 11 lines spoken, 11 received, 10 voiced and
  none refused, the mode set before each voiced line (the agent's count 10; refused 0, body not found 0); the speaker as far
  from the listener's ear as from the starter's within 0.5 m on 10 of 10 lines (90th percentile 0.13 m); 5 of them lines of
  the partner's Henry. The joiner starting, the host listening: 3 conversations, 11 spoken, 11 received, 10 voiced, the mode
  set before each, refused 0, body not found 0. The ear's gap there is within 0.5 m on 4 of 10 lines only, and the six over
  it are the bench's staging, not the voice: one conversation was started across 18 m (the bench's talk press works at any
  distance, a player's does not), where the joiner's copy of the bailiff stood 2.3 m from the host's bailiff — its five
  lines of his read a gap of 1.67 m, at 17 m from the ear; and one line was spoken before the host's view was the
  conversation's.
- **What is not proven:** that it *sounds* right. The tester script asks the listener directly (scene C).

### 7.5 A figure headless in a conversation's camera (mark 3, "headless in cutscene") [field] [binary] [code] [bench] [frames]

- **What the mark is.** Typed on the joiner's machine at 21:39, at the end of a conversation of the host's that he had joined
  and listened to for 15.6 s. **It was his own Henry.** A listener's camera is the starter's; his own body stands in the
  starter's shots and is drawn from outside — and it was drawn without its head.
- **Reproduced, both ways.** The bench put the listener on his own screen's line of sight, 1.5, 3, 5, 8 and 12 m before the
  lens, a frame at each: on the host's screen and on the joiner's alike his own body has **no head at any distance**, with the
  game's switch for it (`wh_pl_ShowHead`) reading 1 the whole time [frames: runs `p2g-a-hdist-j`, `p2g-a-hdist-h`]. (An earlier
  frame of this order, one metre before the lens, had shown the listener with his head, helmet and hood, and the first write-up
  of this mark took that frame for the rule. It was the exception. Why that one listen had the head is not established; the
  likeliest reason is that the body's parts were built again during it — the bench's joiner is dressed by the bench when he
  joins — which runs the method of the cause below [reasoned].)
- **Cause, read in the game's own code [binary].** The game hides the player's head with a state of the body — "first-person
  view" — that one method of the human body sets (it keeps what it was told in two bytes of the body and sets the body's
  "FirstPersonView" tag, which the head's and the hair's parts obey). The switch `wh_pl_ShowHead` has exactly **one reader in
  the whole game: that method.** When the method runs with the switch above 0, it takes "not first person" (or, at 2, "first
  person") instead of what it was told. And the method runs only when the game's camera code finds that the state it wants
  differs from the state the body has — at a change of view — or when the body's parts are built again. In ordinary
  first-person play the wanted state and the body's state are both "first person", so nothing calls it: **the switch is set
  and never read.** Since WO-208 the mod set the switch to 1 when a listen began (`mp_listen_show_head`) and this order's first
  fix read it five times a second and set it again — both wrote a number nothing looked at.
- **Fix (`mp_w228_head_keep`, now the DLL's).** While a player listens (his view is the mod's conversation view), his DLL looks
  ten times a second at his own body's state; if it is "first person", it calls the body's own method with "not first person"
  — the call the game's camera code makes at a change of view, on the same thread. When the listen is over and his own view is
  back, the mod's script puts the switch back and the game's own camera code returns the body to first person (the switch's
  change makes it compare again); if it does not within a tenth of a second, the DLL calls the method with "first person"
  itself, and tries for five seconds. If a scene of the game's own took the camera, the body is left to the game. The call is
  made only if the body's method table holds, at that place, a function inside the game's own module that begins as this
  version's method begins (29 bytes compared); on any other version nothing is called and the log says so once.
- **Bench, the build before** [frames; the WO's notes, sheets `rc5-head` and `rc5-head2`]: the listener put 1.5, 3, 5, 8 and
  12 m before the lens, a frame at each. **The host listening** (one conversation): his own body has its head — helmet and
  hood — in every frame it is in (1.5, 3, 5 and 8 m; at 12 m he is not in the shot). **The joiner listening** (one conversation;
  the run's other one was not joined — the bench's asks did not reach the joiner's game, a staging miss): his own body has
  its head and hair at 1.5, 3, 8 and 12 m (at 5 m he is not in the shot). The DLL's lines: at the start of
  each listen the body was in its first-person state, the method was called once (the joiner: twice, 0.15 s apart) and the
  state read "not first person" after; when the listen ended the body was back in first person "by the game's own doing"
  both times.
- **The twin** (`mp_w228_head_keep` off, the same build): the joiner listening — his body **without a head** at 1.5, 3 and
  8 m (one conversation; in the other he was in no shot). And the host, live: the switch turned off in the console after his
  first conversation of the run above — in the second his body stands **without head and helmet** at 1.5 and 3 m, the same
  body that had both a minute before.
- **Also built for this mark (`mp_w228_cam_self`).** A second way a listener's own body can spoil the picture was found on the
  way: when the *starter's* game takes the listener's figure out of its picture as a bystander (it does that to people near a
  conversation, a partner's figure among them — seen in one of three conversations of a run), the listener's game still drew
  his own body there. The bystanders' list now names a partner's figure too; the listener's agent finds his own figure in it
  and his own body is not drawn for as long as the list has it. That happened in 6 lists of three runs on the build before
  and in 3 lists of three runs on the final build, and each time the listener's own body was taken out with it; the twin's
  three conversations had no such list, so the twin shows no difference in its runs (section 6.3).

### 7.6 "Strange cutscene" (mark 6, the second half, 22:27) [field] [bench]

- **What it was.** The mark was typed on the joiner's machine at 22:27. Seventeen seconds before it the host's game ran one of
  its own faders — the black the game lays over a jump of the player, here the wedding quest's fast travel to the feast
  (`svatba_fastTravelToWedding`, 4.8 s of black on the host's screen). The host's log has the fader; the joiner's log has **no
  scene event at all** for it: his game was told nothing, his partner's figure vanished from beside him and stood somewhere
  else, his clock was 12 game-seconds off the host's, and he was left where he stood. That is the same fault as Phase 1's
  item 4 (a scene of the host's game that moves the host and tells the joiner nothing), in its smallest form.
- **Gone with Phase 1's item 4 — from a run, of the same kind, not of the same fader.** No save of the field session lies
  before that fast travel (the session's saves on the bench are all later), so that fader itself cannot be run. The dance run
  (section 7.2) has the wedding's next host-only fader, `svatba_danceWithDoubravkaPlaceholder`, and the joiner's log of that
  run reads, in order: the host's fader is ready, plays, its content ended, it is over in the host's game; "the host's Fader
  scene moved the host 26 m: this player was 27.5 m from the host — placed beside the host"; and the check after it: 1.7 m
  from the host, clock gap 0 game-seconds, not held, not black, trespass level 0. So a host-only fader now reaches the
  joiner as an event, he is told on screen that the host is in a scene, and he is brought along when it moved the host.
- **Not shown:** the 22:27 fader itself, for the reason above. The tester script's scene B has the players ride to the feast
  together.

### 7.7 The re-checks on the final build [bench]

All on the final build (the bench's build of commit `259614c`, every switch on). They were first run on the build before;
that round's chain run failed its own bars and found the fault of section 5.5, whose fix is the one commit between the two
builds; so every re-check was run again on the final build, and those are the numbers here.

**The scoreboard** (WO-220's fixed measure: how far the joiner's screen is from the host's over 14 minutes at the smithy, in the
village and in the tavern), two runs against the control line of hour 0 (0.66.0's code):

| run | the same place within 0.5 m | the same activity | step | foot slide | pulls | flips | activity lane p99 | the mod's main-thread time, p95 | works |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| control (0.66.0) | 91.4 % | 84.6 % | 1.00 | 16 % | 0.16 | 0.072 | 3,106 ms | 10.6 ms | 1/10 |
| the final build, run 1 | 94.5 % | 83.1 % | 1.00 | 11 % | 0.10 | 0.026 | 783 ms | 9.7 ms | 1/10 |
| the final build, run 2 | 95.0 % | 85.7 % | 1.61 | 21 % | 0.12 | 0.020 | 765 ms | 9.2 ms | 1/10 |
| the final build, mean of two | 94.8 % | 84.4 % | | 16 % | 0.11 | 0.023 | 774 ms | 9.5 ms | |
| the build before, run 1 | 93.9 % | 86.9 % | 1.00 | 17 % | 0.14 | 0.004 | 783 ms | 10.4 ms | 1/10 |
| the build before, run 2 | 94.1 % | 88.9 % | 1.00 | 14 % | 0.17 | 0.025 | 890 ms | 9.2 ms | 1/10 |

("works 1/10" is the scoreboard's own list of ten checks, of which this scenario runs only the join; the other nine are run by
the checks below.) **Place: 94.8 % against the control's 91.4 %; the same activity 84.4 % against 84.6 %** — both inside what
this measure spreads between runs of one build (11 points of place and 7 of activity, WO-220's base line: "a difference inside
it is not a result"); the build before read 94.0 % and 87.9 %. By scene, within 0.5 m: the smithy 96.8 % and 95.8 %, the
village 90.5 % and 96.9 %, the tavern 100.0 % and 91.9 %. Run 2's step (1.61) is three bodies — a dog and two villagers walked
on the host while the sampler watched — and not a measure of the walk; run 1's 24 bodies read 1.00. The fps cost: the mod's
main-thread time at the 95th percentile 9.7 and 9.2 ms on the host against the control's 10.6 ms; the host's game held 46
and 52 fps, the joiner's 70 and 75.

The gates of section 7.8 — which keep a copy's own behaviour from running during an order — cost nothing that this measure
can see on seats and work: "the host's NPC does anything else" (seats, work, meals) is in place 99.4 % in both runs and in the
same activity 83.7 % and 85.4 %, against 96.4 % and 88.4 % in the control. Of a copy's own behaviour under an order, nothing
ran: a woken copy's behaviour updates held back 34,130 and 44,733 times, run 0; behaviour running right after a freeze 0 and
0. The AI window: 132,163 and 130,553 AI updates, the update waited for the main thread 0 times in both.

Two things of these runs, said so they are not read wrongly. Run 1's host log has 32 caught faults, all at once and all at
one place: a guarded read of the WO-189 lane (a person's state read for the activity stream) met an address that was no
longer mapped, 32 times in the same 0.1 s; the guard counted them and the lane went on (it is a "counted, never switched off"
read). That read has faulted so before (0.61: up to 269 a session) and in one run of the build before (30); it is not new
code. And in run 2 the bench's own keeper found the joiner "in combat" at every one of its checks in the village and the
tavern (203 of 203, 155 of 155) and sent its end-of-fight message around him every 2 s; no fight is in either game's log,
the joiner's place numbers there are not lower, and what held his flag was not read — a bench state, written here because
the scoreboard prints it.

**WO-226's duel set** (two sword duels, two fist duels, the town duel): **passed on its second run.** Five duels, all
started within 3 s, the same winner on both machines 5 of 5; 18 blows, all 18 judged the same on both sides (18 by the
engine, none by claim, none dropped); blocks held 5, counted 5; deaths 0, crime lines 0, wanted 0, no person of the world
drawn into a duel; health as before all five. The first run of the set on the final build failed on the town duel alone
("no end in 150 s"): the bench sent the attacker's clicks to the joiner's window twenty times and the game took none of them
(the game's own log has no swing, his combat mode never read on) — the other four duels of that run passed, 14 of 14 blows the
same. The bench's input, not the duel: the second run's town duel ran as every duel before it.

**One join with a talk and a trade by each player:** passed — the join (the host's pause 69.7 s), a talk to its choices and
a trade screen by the joiner (a merchant of the village, 6.9 s) and by the host (3.5 s); the same passed again in a second
run. The run's extra — things each player drops for the other — read 3 right, 1 "lost" and 2 "not seen" in the first run
and 4 right and 2 "not seen" in the second (the build before: 6 right), every miss on a thing the *joiner* dropped. Read in
the logs, the drops themselves arrived: the bench's save has the host wanted by the game (its own bark names a murder: a
villager of the save lies dead in it), and in both runs, while the joiner dropped his things, a villager of the village
recognised the host and tried a citizen's arrest, a guard's arrest followed, and the game moved the host about 275 m away
(his partner's figure followed him there, as the scene rule asks). A dropped thing is put on the ground in a player's game
only within 70 m of him (placed farther, it fell through ground not yet loaded — the old rule), so the joiner's drops waited
and were put down 67–70 s later, when the host was back — after the bench's 60 s look. The one "lost" mace was picked up
by the host and his game took it straight into his hands, so the bench's count of it in his bag read 0. One row is not
explained: in the first run the joiner's 25 groschen were never dropped — the bench's own place call answered "no such
item" and no drop line followed — and yet they were gone from his bag; where they went is not in either log. On the build
before the same villager did not pass the host.

**One host save-and-load with the joiner idle:** passed — the joiner was back, on the host's list and moving, 62 ms after
the host's world listed him; the flags after it clean (no menu, no dialogue, no figure left over).

**One run of the wedding's chain:** passed, every bar of it. The joiner's longest black with no scene on the host:
2.0 s (the bar: under 5 s). Scenes: 5 on the host, 5 started on the joiner and 5 ended, one end per start. Trespass lines 0.
**The host's other character's conversations, started by the story itself: the joiner listened to 99.6 %** of their time
(397.0 of 398.5 s; the bar 95 %): the first joined 0.1 s after its start and listened to the end (35 lines received, 35
voiced, 5 choices shown), the second joined 1.5 s after its start (43 lines, 42 voiced, 6 choices). **The "held" line on
the joiner's screen: 0 times.** The joiner was let go 1.0 m from the host when the story handed him back. The let-go at the
first conversation's end took 1.15 s (section 5.3). The same run on the build before: 45.9 % listened and the "held" line
once — the bark of section 5.5.

**The joiner's game closing:** in the final build's twenty bench runs (the camera's, the voices', the marks', the bark's,
the choice check, the courtship, the two scoreboard runs, the two duel sets, the two joins, the rejoin, the chain and a
last camera run for the frames) neither game
closed by itself: no crash report, no "copy exited" line, and every run's take-down read both games alive, the real saves'
hash list the same (MATCH) and the mirror roots clean. That is the bench; the field's two reports (section 7.8) had their
cause found and closed, and what is not closed there is said there.

### 7.8 The joiner's game closing a moment after a copy was frozen [bench] [binary] [code]

Not a mark of the field session: found on this order's bench, late, and fixed here because 0.66.0's "people at work" is what
makes it possible. It is the likeliest single cause of "the joiner's game can close now and then" that this order met.

- **Seen.** Twice in this order's ordinary bench runs (12-07 01:13 and 06:16) the joiner's game went down in the game's own
  code for people's behaviour, on one of its worker threads, one or two frames after the mod had frozen again a copy that had
  been awake for the host's order (a woman at her work, her tools in hand, awake 5.7 s; a tavern guest, seated, awake 1.7 s).
  None of the mod's code was on the faulting stack.
- **The first explanation, built and then refuted.** The game updates its people's brains as a job on a worker thread, so the
  two reports were first read as that job overlapping the main thread's freeze command, and `mp_w228_ai_window` was built: a
  lock that keeps the mod's wake and freeze commands out of the game's AI update. Its own counters refute the reading: in
  49,278 frames in which the mod gave such commands (71,376 commands, 20 runs), the main thread found the update running
  **0** times and the update found the main thread at it **0** times. The game's main thread waits for that job at a
  fixed point of its frame, and the mod's tick is not inside it. The window was never needed. It stays in the build — it costs one uncontended lock an
  update, and the command it guards queues a request into a list the game's update reads without a lock — and its status
  line says what it counted.
- **Made to happen on demand.** A bench-only stress (a variable of the bench's; nothing of it runs in a session) wakes and
  freezes 24 copies over and over **without** the guards an order puts on a copy. The joiner's game went down within two
  seconds of its start in two runs of three, with the window on and with it off, on the same stack as the two reports (the
  third run ended by itself after four minutes, without a report). One of those gave a memory dump.
- **The cause, read in the game's code and in that dump** [binary]. The game's command for freezing a person only queues a
  request. The game's AI update carries it out: the brain is marked, each of its behaviour parts is told to stop, and each
  part's next update suspends its behaviour tree — it takes the tree's running stack apart. The crash is that step, walking
  into bookkeeping of *another* tree: the dump shows the node at the fault owned by a different tree's updater. The tree was
  already wrong before the freeze; it is put together wrongly when a tree that the mod's freeze had suspended is **resumed**
  — rebuilt — after the mod's wake, and the next freeze is the first thing that walks all of it. (Two places in the game's
  resume code can leave such a node behind; which of them did it was not settled, and need not be for the fix.) A tree is
  resumed in exactly one place: inside its own part's update while that part is in its running state.
- **Why a copy under an order got there.** Since 0.66.0 a woken copy's day plan (its scheduler) is not run while it carries
  out the order, so its tree stays suspended. But (1) the copy's other behaviour parts — the plain tree ones — were run
  for the whole order: resumed at the wake and taken apart at the freeze, every time; both reports' stacks are in such a part.
  And (2) the freeze dropped the copy's guards in the same frame in which it only *queued* the pause; the pause is given a
  frame later. In between, the day plan was run again, and with a frame more its tree was resumed too — one update before
  the pause took it apart.
- **Fix, two switches, both on.**
  - **`mp_w228_tree_quiet`**: the gate that keeps a woken copy's day plan from running now stands at the update of the plain
    tree parts as well (also the dialogue, dog-companion and switching ones — one function in the game), and at both it holds
    back the **running state only**. The two other states go through: the one in which the game starts a part (no tree is
    touched in it) and the one in which it carries out a pause (a tree that was never resumed is left as it is). So nothing of
    a copy's own behaviour is resumed while it is under an order, and the game can still finish freezing it under the guards.
  - **`mp_w228_freeze_hold`**: a frozen copy keeps its guards (its own decisions blocked, its behaviour parts not run, its
    requests refused) until the freeze is **in effect** — the pause given, the game's own state for the copy reading
    "suspended", half a second and twelve of the game's AI updates gone since — and no longer drops them in the frame in which
    the pause was only queued. Ten seconds after the freeze at the latest (counted and logged, never kept for good); taken
    over by the next order if the copy is woken again before that.
  With both, none of a copy's trees is resumed between its wake and the moment the game has it suspended again, so the freeze
  has nothing to take apart. The order itself is not a tree's work: it is the state the mod puts on the copy, which the
  person's own update plays.
  A first build of the pair still let 183 resumes through in about 3,600 stress cycles: the day plan's gate then held
  back every state, so a guarded copy could not finish suspending, and a wake that came in that time left its resume queued
  behind the pause — carried out after the guards had gone. That is why the gates now pass the two harmless states and the
  hold waits for the game's own word.
- **Measured** [bench]. Crashes are too rare to count in the guarded path (two in several thousand freezes), so the DLL
  counts the thing itself: every update of one of a copy's behaviour parts **in its running state** while the copy is awake
  for an order, and in the two seconds after its freeze and after its guards go — each one a tree resumed that the next
  freeze takes apart. The stress here wakes and freezes copies *with* an order's guards (8 at a time, 45 frames awake), many
  times the rate of play; "normal" is nine minutes among the tavern's people with nothing but the host's own orders.

  | build | switches | freezes | a woken copy's parts updated running: run / held back | running right after a freeze: day plan / other parts | joiner's game |
  |---|---|---|---|---|---|
  | stress, the twin (0.66.0's way) | both off | 1,885 | 73,676 / 0 | 12 / 966 | lived |
  | stress | hold only | 4,068 | 90,804 / 0 | 806 / 806 | lived |
  | stress, the pair's first build | both on | 3,913 | 0 / 158,234 | 183 / 183 | lived |
  | stress, the final rule, list of 16 | both on | 4,300 | 0 / 174,661 | 385 / 385 | lived |
  | **stress, as shipped** | both on | 3,806 | **0** / 159,860 | **0 / 0** | lived |
  | **normal, as shipped** (three runs) | both on | 127 | **0** / 18,858 | **0 / 0** | lived |

  Three things in it. The hold alone does not help (806): with the day plan's gate holding every state back, the copy cannot
  finish suspending and the guards only move the moment. The pair's first build left 183 for the reason given above. And the
  fourth row found a hole that was in 0.66.0 too: the mod's list of copies under an order had **16 places**; when it was
  full a woken copy silently got no guard at all (in the stress about one freeze in ten, now that a frozen copy keeps its
  place for half a second longer). The list has 96 places now, and a full list is counted and logged
  (`guarded_list_full` in `mp_w225_status`): 0 in every run since.
- **A copy the game keeps "suspending".** In each normal run one copy (a woman in bed in three runs, the innkeeper in one —
  each right after a seat order it had taken) did not read "suspended" within the ten seconds. The log was made to see it:
  the game's state for the copy stays "suspending"; its day plan's part is updated in the pause-asked state, update after
  update; its other part is suspended. Read in the game's code [binary]: in that state the day plan's part runs its own
  step, and a pending **drop** of the copy's own activity outranks the suspend (the seat order replaces what its day plan
  had it doing) — the game then *halts* that activity's tree instead of leaving it suspended, and waits for the tree's
  answer. **The log of the build before does not bear the "halt" out.** It names the day plan's activity by the game's own state
  names, and on every such copy it reads "TreeSuspending": the tree was told to suspend and the activity waits for it,
  update after update — never "TreeHalting". Seen in 6 of the build before's 21 camera-and-marks runs, three to seven times
  a run: the woman in bed in all six, the innkeeper in two (and on the final build one woman of the village, eight
  times in one scoreboard run). So the copy is at the step every freeze passes through, and
  stays there; what keeps that one tree from finishing its suspend is not found.
  **It does not come from the guards**: six seconds after they went the copy was still "suspending" (1 of 1 watched), and
  no part of it changed state in between. Nothing of such a copy is in the running state meanwhile (the counters above: 0),
  and later orders to the same copy were carried out. Its guards go at ten seconds, counted
  (`pause_not_in_effect_in_time`, `still_suspending` in `mp_w225_status`). Not measured: when the game ends that state by
  itself, and whether 0.66.0 left such copies in it too (0.66.0 never read the state; the same seat order and the same
  drop were there).
- **What stays.** The game's own line "Node status inconsistency. Can't update suspended node!" is still written about
  once per freeze: the day plan's part, told to stop while its tree is still suspended, ticks that tree once (the game's own
  code; the node refuses the tick and says so). It was there in the same numbers before — 419 and 1,275 lines in the two joiner logs of the 0.65.6 field session, 516
  in a bench run of 0.66.0, 165 to 240 in a normal bench run of this order, 190 in one with the fix — and is not the crash. **Not closed by this fix: a copy awake without an order.** The fix guards the wake an *order* makes. Since 0.64 some
  features wake a copy's whole brain on purpose, with no guard, because they need the copy's own behaviour: a guard who stops
  the joiner, a talk, a horse being mounted (the copy is left alone for 120 s, a ridden horse for 30 s), and a copy whose NPC
  died on the host (left alone for good: the game's own death needs its brain). When the 120 s end, the mod's census finds
  the copy running and freezes it — a freeze of a copy whose trees were resumed, the step this section is about. In this
  order's 143 bench runs that happened 491 times (1,304 such wakes, 99 of them deaths; against 39,739 freezes after an
  order), and 44 times in the three joiner logs of the 0.65.6 field session; none of them was followed by the crash, and both
  reports seen here were on the order's path. A scoreboard run of the crash fix's own build (`ba5f63c`) shows the death case in
  the new counters: 109 running-state updates "right after a freeze", all of one copy whose NPC died half a second after an
  order's freeze (the final build's two scoreboard runs: 0 and 0). So
  this way is rarer per freeze than the order's was, but it is the same step and is not zero by design. Closing it means
  giving each of those features an order of its own in place of a whole awake brain — a change to how guards, talks and
  horses work on the joiner, not made in this order. A copy the mod finds awake with **no** reason at all (counted as a
  leak) was 0 in every run that read the counter. What the game's update does with a copy when the session ends was not
  looked at.

## 8. The thread and lock audit [code]

Every call into the game's engine that this order added, read once more at the end by a second reader that had not written the
code (it read the whole difference to 0.66.0, DLL and script, and followed each call to the place it is registered). 21 places in
the DLL call, hook, read or write the engine; 31 kinds of script call are new or newly used. What it found wrong was fixed before
the last build and is said at the end.

**On the game's main thread** (the mod's own tick inside the game's module update, or a pipe request handed to it), each engine
call under the fault guard:

| what | when | changes the game? |
|---|---|---|
| the ended scene's state read; the scene's own "finish" input pulsed | the joiner's agent asks, a scene ended and waiting | yes: the game's own finish of that scene |
| the local player's animation scopes read | 2–4 times a second with `mp_w228_dance` | no |
| the listener's view: the active view read at the way out | each end of a listen | no |
| the bystanders' walk: the camera, the entity list within 150 m, each one's bit word, each twin's place | 4 times a second while this game's conversation has a listener | no |
| the camera probe's reads | only with `mp_w228_cam_probe` (off) | no |
| the player's body found (the game's exported getter); its method table's slot checked against this version's bytes; the body's "first-person view" method called | 10 times a second while listening: a read; the call once per listen and once after it | yes: the body's own state, the game's own method (section 7.5) |
| the copies' brain commands (freeze, wake, give up a seat) — existing calls, now inside the AI window | when a copy's order begins or ends | yes, as before |
| the freeze hold: a just-frozen copy's state read from its brain object (one byte, a guarded read — the read 0.66.0 already made before a wake); its blocked decisions un-blocked later than before (the same existing call) | every frame while a copy is held, at most 0.5–10 s after each freeze | no new call; the un-block is the one 0.66.0 made, at a later moment |

**On other threads:**

| what | thread | note |
|---|---|---|
| the game's AI update runs inside the mod's detour, under the window's lock | the game's AI worker | the engine's own function, called as the game calls it; the route's own requests run before the lock is taken |
| the gate at the update of a copy's plain behaviour parts (`mp_w228_tree_quiet`), beside 0.66.0's gate at the day plan's: the part's state and its owner's id read (guarded reads), then the update either runs as the game wrote it or is not run for this copy this frame | the game's AI workers, inside the AI update | nothing is called; the function returns what it always returns (1, which its caller does not read); the mod's side is three atomic reads and takes no lock. With no copy under an order and none just frozen it is two atomic reads |
| the game's AI updates counted (one atomic add at the update's entry) | the game's AI worker | the hold's rule counts by it |
| a quest node's name read when the game queues a cutscene | whichever thread the game queues on | reads only, each guarded |
| the node gate: the player-switch node not run on a joiner (`mp_w228_keep_henry`); a conversation's wrapper let run on the host inside a replayed step (`mp_w228_talk_open`) | the thread the game runs its quest graph on | the gate existed; two verdicts are new |
| the blow guard: one fault at one address is sent to the game's own exit of that function | the thread that faulted | nothing is called; the thread's own instruction pointer is set |
| the scans at the start, and the AI update's hook | the DLL's start thread | the hook is written with the other threads held, as every hook of the mod's |
| the pipe's reader thread | — | **no engine call was added there**: the three new requests it serves (probe rows, bystanders, twins' poses) copy the mod's own buffers under the mod's own locks |

**Locks added: four.** Three guard only the mod's own buffers (the last cutscene enqueues; the bystanders' and twins' text; the
probe's rows), and no engine call is made while one is held. The fourth is the AI window (`mp_w228_ai_window`), built to keep
two engine paths apart and so held across engine code on both sides, on purpose: by the AI worker across the game's whole AI
update, by the main thread across a frame's brain commands (at most 24). Neither waits without end: the update waits at most
50 ms for the main thread and then runs anyway (counted); the main thread tries for 2 ms and otherwise leaves its commands for
the next frame, and after 30 such frames runs them as 0.66.0 did (counted). **Measured, the two sides never met** (section
7.8): the game's main thread waits for the AI update at a fixed point of its frame and the mod's tick is not inside it, so
the lock was free every time it was asked for. It is the one lock of the mod's held across engine code, and it is never
contended. The tree gate and the freeze hold added **no lock**.

**The script** runs on the main thread, where the game runs it. New calls that change the game: a person's or a thing's draw
slot switched off and on, moved and turned (`DrawSlot`, `SetSlotPos`, `SetSlotAngles` — the picture only); the five
depth-of-field parameters set and put back; a body's sound switch set to the conversation's before a voiced line; the head's
switch (`wh_pl_ShowHead`) set and put back. New calls that only read: the entities in a sphere, an item's owner and whether it
is in use, slot poses, post-effect parameters, the sound switch's ids. Everything that changes the game is inside a protected
call; each has its way back on every way out of a listen (the listen's own restore). The picture's ways back (the draw slots,
the depth of field, the head) write what they put back to the log at the listen's end; the sound switch is put back by the
next line the game itself voices and is not counted.

**Found by the audit and fixed in the last build:**

- The AI window's lock was given back by a plain call after the brain commands. A fault inside one of those commands — caught
  further up by the task's guard — would have skipped it and left the lock with the main thread, and every AI update after that
  would have waited its 50 ms. The commands now run under a guard of their own and the lock is given back whatever happened.
- Two reads of an entity's bit word inside the walks were bare; a fault there would have left the walk without its own release.
  They are guarded reads now.
- The blow guard stored its two addresses after registering its handler, the read address first; they are stored first now,
  the exit before the read address.

**Found and left, said plainly:**

- The joiner's "leave the other character's seat" (Phase 1; once, when the story hands him back) resets his own player's seat
  state with the same kind of console command the window now holds back for copies, from the script, outside the window. It
  acts on the player, not on a copy, and no fault was seen there; it was not moved into the window.
- Which thread the game queues cutscenes and runs its quest graph on was not determined by reading; the mod's code there only
  reads, each read guarded.
- That the AI update never runs on the main thread is the code's own statement (a job on a worker) and what the window's
  counters saw in every run; that it can never do so in a build of the game other than 1.5.5 was not proved.
- The tree gate decides by a copy's id in the mod's own list of copies under an order, read on the AI workers while the main
  thread writes it: each entry is one atomic word, so a worker sees a copy either listed or not, never half. A copy listed a
  frame late or dropped a frame early is exactly what the freeze hold is for.
- A copy found awake **without** an order (the mod's census re-freezes it) has no guards and is not held by either gate.
- `mp_w228_talk_keep` adds no engine call and no lock. Its two reads of the conversation's word are on the main thread (the
  census and the order rules both run in the mod's tick; the word is the main thread's own map). Giving an order up writes the
  copy's decision contexts back with the call the order rules already use, on the main thread, and takes an id out of the
  mod's own queue of pauses not yet given; the list the tree gate reads on the AI workers loses the copy's id by one atomic
  write, as at any order's end.
- `mp_w228_listen_bark` adds no engine call, no native code and no lock: the script's gate reads the game's own
  `IsInDialog` as before and two values the agent tells it, and the agent's count is its own reading of the engine's log
  lines (kept under the lock it already had; the script is told from inside it, a queued call, nothing awaited).

## 9. The installer [bench]

- **`KingdomComeTogether-Setup-0.66.3-31e40c7-2612081736.exe`**, 108,551,454 bytes (103.5 MB), SHA-256
  `f9ad971c0c057287983cf173ce733e979aa604b21779179bd57b54d111aa1587`. Build id `31e40c7-2612081736`.
- **Built** from a clean clone of commit `31e40c7` (the version and documents commit; the maintainer's uncommitted files and
  untracked folders not in it; the three start saves copied in, their hashes the same in the source and in the clone) by
  `tools/Build-Installer.ps1 -Version 0.66.3 -ReleaseCandidate`, with the project's signing key given to that one build process
  only.
- **Its own check reads:** the build signed its 13 files and read back **"Official build 0.66.3 (signed by the project's key;
  every file as signed)"**; the build's last lines: `official : Official build 0.66.3`.
- **A release candidate, not soak-tested** (the build says so: "not for public release").
- **The build's own gates passed**: the setup cases 41 of 41, the relay's tests and its fault-mode gate (37 of 37), the
  no-input-tooling, no-screenshot and no-input-capture gates over 1,039 files, and the **live save round trip** on one bench
  copy (a throwaway save): PASS. The real saves' hash list was the same after it (MATCH).
- **Kept local:** in the clone's own `release/` folder on the maintainer's PC. No tag, no GitHub release, nothing uploaded.

## 10. README status for 0.66.3 (for the maintainer to paste)

`README.md` is the maintainer's and was not touched. The block below is WO-226's proposed block (section 9 of its findings) with
this work order's changes; it replaces the README's release badge line, its "Where it's at" table and the "As of" line, and keeps
the Known Issues link.

The badge (line 11 of the README), once the installer of section 9 is given out:

```html
<a href="https://github.com/DeepFriedDepp/KingdomCome-Together/releases/latest"><img alt="Latest release" src="https://img.shields.io/badge/latest%20release-v0.66.3-8a3324?style=flat-square"></a>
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
| Looting bodies and dropping items for each other | Story scenes play for both and take the joiner along; a black screen of a few seconds can be left at a scene's seams | |
| Sleeping together, one shared clock | Your partner at a craft: the alchemy bench, the anvil and a dance show; reading and a few others do not | |
| Crime: the host's guards judge both of you | The joiner's game can close now and then | |
| A horse for each player; trading as the partner | Bows and crossbows: the shot shows, the draw and aim don't | |
| Every build says whether it is official | Carts follow about a metre off; lip sync and voice chat are unpolished | |

<sub>As of release 0.66.3.</sub>

The full, current list lives in **[Known issues](docs/KNOWN-ISSUES.md)**. What changed in each build is on the
**[releases page](https://github.com/DeepFriedDepp/KingdomCome-Together/releases)**.
```

What backs each changed line (the others are carried over from WO-226's block and its backing, unchanged by this work order):

| line | backed by |
|---|---|
| Joining each other's conversations … you see your partner's picture | sections 6.3 and 7.5: on the final build the listener's camera is within 0.15 m and 3° of the starter's on 98–99 % of samples both ways, the blur, the bystanders and the speakers' pose are carried, and the listener's own figure has its head; a cut is shown within 150 ms on 77 % (the joiner listening) and 80 % (the host listening) of cuts. It stays in "rough" because no person has listened on this build yet, and because faces, the look of the eyes and lips are not carried |
| a conversation one of you opens is open for the other | section 5.3: the courtship 3 of 3 started by the joiner and 4 of 4 started by the host, twelve more quest conversations 12 of 12 |
| Story scenes play for both and take the joiner along; a black screen of a few seconds | section 3.3: the joiner's longest black screen with nothing playing on the host's 1.9–4.9 s through the wedding's chain in five runs; placed at the host after every scene that moved him. It replaces "one can leave the partner on a black screen for a while" |
| Stretches where the host walks and fights as another character (Not yet) | section 2: agreed out of this order with the maintainer |
| Your partner at a craft | section 7.1 (the table of the thirteen minigame kinds) and 7.2 |
| The joiner's game can close now and then | carried over. Section 7.8 has this order's late crash, its cause and its fix; the line stays until a session of people has run without it |

## 11. Saves, gates, disk, pushes

- **Saves.** The real saves were only read. The order's hash list (1,143 files, written at hour 0 from the maintainer's saves
  folder, equal to WO-226's verified backup) against the folder at the end: **1,143 files, 0 changed, 0 gone, 0 added** (`saves_guard.py check`, 12-08, after the last
  bench run). Every bench run's own take-down made
  the same comparison (the rig's "MATCH"); no run reported a difference.
- **Gates.** On the final build (`gates.ps1`, 12-08, the bench free): **102 of 102 exit 0** — native 10,668 unit tests and
  4,102 decoder vectors, the agent 2,256, the relay 231, the setup 77, the log bundle 112, the relay's fault mode 37, the
  digest 62, the rig 57, every synthetic suite and static check; the same 102 of 102 before every push of this order. The pak the gates rebuild was put back before every commit.
- **The no-input-capture gate's output** (first and last gate of every gate run; the last run before the final push):
  `no-input-capture gate (first) exit=0 … RESULT: PASS -- nothing checked can read what a person types or clicks` and the
  same line for the last gate of the run. The order's very last run of it, after the installer, over the final build's
  binaries, the installer's payload and every script of the bench: `checked: 1023 binaries (7032 imports, 47 delay-load
  imports parsed), 2418 scripts … RESULT: PASS -- nothing checked can read what a person types or clicks`. The real saves'
  hash list after the installer: 1,143 files, 0 changed, 0 gone, 0 added
- **The publishing gate** before every push: PASS each time (it scans the pending commits over `origin/main`; run after
  the commit and before the push).
- **Disk.** C: never went under the order's 50 GB floor (the lowest read: 51 GB, 12-08 05:17; the bench's plans stop
  themselves under 52). The research folder reached 16 GB on 12-08, over the order's 15 GB; the Phase 1–2 runs (101 run
  folders) were copied to a research folder on the PC's second drive, each copy checked against its original by bytes and
  file count, and only then taken off C:. This order's research folder on C: is 11.3 GB after it; C: had 56 GB free before the
  installer's build. One verified save backup (WO-226's) the whole time.
- **Pushes of this order, all to `origin/main`:**

  | commit | title |
  |---|---|
  | `63c115d` | Scenes on the partner's screen: the other-character stretch is shown in step, no long black, no "held" line |
  | `ed1fdb2` | The rejoin after the host's load: never stuck on a fight that is not yours |
  | `3aba5da` | Conversations: both can court the girl, a joined conversation lets go, and the listener sees the starter's picture |
  | `ba5f63c` | The joiner's game no longer closes a moment after a villager's copy finished the host's order |
  | `aaaeacb` | A talk the joiner starts opens at once: the villager's copy is no longer frozen again under it |
  | `259614c` | A bark no longer keeps you out of your partner's conversation |
  | `31e40c7` | 0.66.3: the fixes from your long 0.65.6 session — scenes, the rejoin and conversations |
  | the last | The 0.66.3 installer's name, size and hash in the findings |

  The order asks for a push after every phase. Phases 1 and 2 were pushed as their bars were read; **Phases 3, 4 and 5 went
  out in one commit** (`3aba5da`), because from the second pause on they shared the bench and one build, and a phase's code
  could not be cut out of that build and gated by itself; the crash fix of section 7.8, the talk fix of section 5.4
  and the bark fix of section 5.5 followed as commits of their own; the version and the documents last, then the
  installer's record.
  `origin/main` is left at the last of these, the installer's record (its hash is in the final reply of this order).
