**This build is a release candidate: the fair soak did not pass (section 8.3), so the installer was built by the release-candidate
path and says so itself.**

# WO-233 — the bench's save folder, story conversations led by their starter, duels that hold

**The save table disagrees with the order's section B on one point: no bench run wrote into the real save folder.** autosave411,
permanent412 and exit.whs (2026-12-12, 23:45–23:49) were written by the host's own game during the real two-player session of that
evening (its own log writes each of them, its agent logs each by name, size and checksum, and the files match), and save414–416
(2026-12-15, 19:52–19:56) by the maintainer's own first launch of 0.67.0. Nothing more is done about it, as the order says; the
bench is made unable to write there anyway (section 1).

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of an earlier session, [bench] measured on the bench (two copies of the
game on the maintainer's PC, joined through our relay), [frames] seen in frames of the two bench windows, [reasoned] an inference,
said as one. "Shipped" is a build with every switch on; "the twin" is the same build with the named switch off
(`KCDMP_TEST_W233_OFF`). Run names are the bench's own; their logs, frames and sheets are in the WO's notes. Every run loads a copy of
a save in the bench's throwaway slot; the real saves were only read.

Every WO-233 mechanism is **on** by default, each with a console switch; `mp_w233_status` lists them: `mp_w233_clock_node`,
`mp_w233_mark_odd`, `mp_w233_hide_calm`, `mp_w233_story_host`, `mp_w233_story_reward`, `mp_w233_story_memory`,
`mp_w233_profile_fast`, `mp_w233_host_ff`, `mp_w233_scene_seat`, `mp_w233_seat_host`, `mp_w233_talk_tail`, `mp_w233_join_first`,
`mp_w233_scan_jump`, `mp_w233_join_live`, `mp_w233_pose_smooth`, `mp_w233_duel_quiet`, `mp_w233_duel_lock`, `mp_w233_duel_ease`,
`mp_w233_duel_ledger`, `mp_w233_twin_anim`, `mp_w233_obj_either`, `mp_w233_scene_once`.

## 0. The schedule as it went

Hour 0 was 20:58 (2026-12-15, Pacific time). Times are the bench PC's clock.

| phase | latest end | what happened |
|---|---|---|
| 0 | 22:28 | the no-input-capture gate at hour 0 (PASS, 20:59); the saves backed up (1,204 files) and listed; the field bundles copied; the control run on `main`'s code 21:10–21:47 (scoreboard PASS, 12 steps); the marks typed again 21:56–22:09 |
| 1 | 00:28 (12-16) | the guard written beside Phase 0; its bars run 21:58–22:03 |
| 2 | 11:28 | the story rule (section 3): 37 runs on five builds, 22:54 (12-15) to 09:23; three fixes found by the last runs are measured in Phase 4 |
| 3 | 16:58 | duels that hold (section 4): 15 runs on six builds (`p34`-`p39`), 09:48 to 20:47, and the third passing run on the pushed build 21:08-22:13; item 4 (fists) cut by the order's cut order, its measure taken |
| 4 | 22:28 | started 22:20 (12-16), behind the duels' third run: the objectives (section 5) on three builds (`p40`-`p42`) 22:20 to 00:30 (12-17); items C and E cut by the order's cut order; B (seven runs) 00:37 to 02:58, D (two runs) 02:58 to 03:28 on `p42`; the fixes D and B found go into the closing's build |
| 5 | 05:28 (12-17) | 03:40 to 05:02 on `p42` (section 6): the siege twice (both found the joiner's crash at the gate's scene: cause found, fixed, measured in the closing), the memory twice (no growth from an allowed save), the lag read in the field logs; the siege's own cause (the soldiers' refused combat actors) cut by the order's cut order |
| 6 | 09:58 | the runs cut by the order's cut order (section 7); the page written |
| closing | 15:58 | 06:20 to 14:06 on one build (section 8): the re-checks, the siege, the duel set, the scoreboards, the soak; then the installer, the gates and the push |

## 1. The bench's save folder (Phase 1)

### 1.1 How it got there (item 1)

It did not get there from the bench. [field] The host's 12-12 game log opens with its user folder as the real one (a bench copy's
says `KingdomCome2_A` or `_B`), runs from the Modding Tools install (a bench copy runs from its own mirror), and writes
`InitiateSaveGame() type: AutoSave` at 23:45:44, `PermanentSave` at 23:48:59 and `ExitSave` at 23:49:32, each followed by "Saving
process ended with result: success", then quits by its own menu ("Quit requested by C_UISaveLoad::ExitGame()"). The host's agent
logged each file with its size and checksum; the files in the real folder have the same sizes and the same checksums. The
2026-12-15 first launch loaded exit.whs and wrote save414–416 (two of them the mod's own join saves for the joining tester).

No bench ran in that window: WO-230's last push was 12-12 13:04, WO-231's hour 0 was 12-13 00:23, and no file in the real folder
has a time inside any bench run of WO-230, WO-231 or WO-232. The one time a bench copy ever ran on the real folder was WO-206's first
try (a throwaway playline; the game's own save cap deleted three old saves, restored byte-equal then); since then every copy has
its own folder.

The table (the real folder's `playline0` from save409 on, read from the backup only):

| file | written | quest | Henry's items | written by |
|---|---|---|---|---|
| save409 | 12-12 23:32:19 | nebakovpruzkum | 93 | the host's own 12-12 game (quick-save key) |
| save410 | 12-12 23:33:27 | nebakovpruzkum | 93 | the same game (the join save) |
| autosave411 | 12-12 23:45:44 | nebakovpruzkum | 96 | the same game |
| permanent412 | 12-12 23:48:59 | semin | 0 | the same game |
| exit.whs | 12-12 23:49:32 | semin | 0 | the same game, its quit |
| save414 | 12-15 19:52:42 | semin | 0 | the maintainer's first 0.67.0 launch (a join save) |
| save415 | 12-15 19:52:45 | semin | 0 | the same launch |
| save416 | 12-15 19:56:35 | semin | 0 | the same launch (a join save) |
| save417–save428 | 12-15 20:05–20:44 | nebakovpruzkum, semin | 93 | the maintainer's second launch, played from save410 |

**The maintainer's own and whole saves** (the ones this order stages from): save409, save410 and save417–save428 (Henry carries
his 93 items, written by the maintainer's own games). Never staged: autosave411, permanent412, exit.whs, save414–416.

### 1.2 What makes it impossible now (item 2)

Two locks, both on what the **running game** says, not on what the bench asked it to use ([code] `tools/rig/saveguard.py`, called
by `pair.py up`, `rig.py`'s console and its take-down, the scenario tool's console sends and the input helper's keys):

1. A bench game goes on only once its save folder is read back from the game itself — the engine's own "User folder is" line and
   its `sys_user_folder` through its own console — and lies inside that copy's throwaway folder. Any other answer (the real
   folder, a folder inside or around it, no answer) stops that game at once by its recorded process: no quit, so the game never
   writes its quit save. Before a start, a copy whose `system.cfg` points at the real folder is not started at all.
2. A save or a quit — a console save, `System.Quit`, the quit command, the mod's quick-save key, Alt+F4 — goes only to a game
   recorded as verified and still running; anything else is refused with a line that says what and why.

### 1.3 What makes it seen (item 3)

Every file added, changed or gone in the real folder is printed by name after every run (a hash list of all 1,204 files, compared
with the list taken at hour 0), and the next run does not start while that list is not empty ([code] `pair.py savecheck`, the
bench's save gate).

### 1.4 The bars [bench]

| bar | result | run |
|---|---|---|
| a bench game pointed at the real folder on purpose refuses to start | 3/3 refused before its menu; its `system.cfg` put back byte-equal each time | `p1-cfg-1..3` |
| a running game whose folder reads back as "the real one" is stopped by its process | 3/3 (a throwaway folder named as the real one for the test) | `p1-decoy-1..3` |
| save and quit to an unverified game are refused | 9/9 refused (console save, `System.Quit`, the quick-save key, three rounds); the verified game was allowed and nothing was sent | `p0-marks` |
| a planted, a changed and a removed file in a COPY of the real folder are each caught | 3/3 each, by name | `p1-copy` |
| the real saves match the list after every run | 1,204 files, 0 changed, 0 gone, 0 added after every run of this order | every run |

### 1.5 Nothing put back (item 4)

Nothing in the real folder was changed, restored or removed by this order. The saves are as the table above lists them.

## 2. The marks (Phase 0)

`mark_odd <what you saw>` keeps the words as the mark's note, as `mark <what you saw>` does; a bare `mark_odd` still marks
(`mp_w233_mark_odd`). In 0.67.0 the 13 lines the two players typed on 12-15 ended in "Too many arguments" and no mark [field]: the
mark commands were registered without the typed rest of the line. They now take it inside a long bracket, so a typed quote or
backslash cannot break the command.

Bar [bench]: the 13 lines typed again into the two bench games' consoles — the host's nine into the host's, the joiner's four into
the joiner's — each became an `MP-MARK odd … note=…` line in that game's log and a mark with its note in that bundle's BRIEFING
(`p0-marks` for the host's nine, 12 of 12 with three edge cases: a bare `mark_odd`, `mark` with words, a quote and a backslash;
`p0-marks-b` for the joiner's four, 4 of 4). No "Too many arguments" line. The first joiner try lost three lines to the bench's own
console link while the joiner's game was still settling after its join (the command never reached the game); the re-run waits for
the console to answer and types a dropped line again. A unit test holds the command's form.

## 3. A story conversation is played by the host's world, and its starter leads it (Phase 2)

The maintainer's rule of 2026-12-15: a story conversation is played by the host's world whoever starts it; the starter decides, the
starter's answers are final, the other follows, and the host's world never takes the decision from the starter. `mp_w233_story_host` carries it, with
`mp_w233_story_reward`, `mp_w233_story_memory`, `mp_w233_profile_fast`, `mp_w233_host_ff`, `mp_w233_scene_seat`, `mp_w233_talk_tail`,
`mp_w233_seat_host`, `mp_w233_join_first`, `mp_w233_scan_jump` and `mp_w233_join_live` for what the bench found on the way.

### 3.1 What a joiner's step does now [code]

1. **Item 1.** The joiner's quest step is replayed in the host's world (WO-200), as before. When that replay reaches a forced or
   fader dialogue (the closure meets the dialogue's starter node), the host's world starts it with its own Henry and logs
   `W233-LEAD the host's world plays <dialogue> … the joiner leads`; the joiner's own copy of that dialogue is held at its start and
   dropped, so it never plays twice. The joiner listens to the host's world's dialogue (WO-228's listen), every line voiced on the joiner's
   game.
2. **Item 2.** When the host's Henry is moved by the dialogue's own fader (20 m or more), the leader is placed beside him before the
   first line (`V b`), inside the same black screen. Without it the leader stayed 129 m away for a whole report (`p2-rj1`).
3. **Item 3.** The options are drawn on the leader's screen with the game's own timer. The host's confirm and skip are held while the
   leader decides; the host may mark another answer (the host's screen shows the leader's pick), and the host's confirm takes the leader's row.
   After 30 s without the leader's answer the host may answer. The leader's skip is the game's own skip key while listening.
4. **Item 4.** The listener's hidden bystanders change at most once a second (`mp_w233_hide_calm`).
5. **Item 5.** Money, items, experience and reputation the dialogue gives go to the leader's game, not to the host's Henry
   (`mp_w233_story_reward`): the host's gate keeps each reward it refuses for its Henry and the leader's game gives it; codex entries are
   given on both. A chosen line's own speech experience and reputation change are kept from the host's Henry and given by the leader's
   game with its own copy of that line (the dialogue module's line object): on the **Modding Tools build only**; on the retail build that
   route is not armed and the host's Henry keeps them (section 3.4).
6. **Item 6.** While the host's world plays it, no step of the conversation is replayed one by one from the joiner's game: the
   joiner's game sends no quest request during the conversation (0 in every led run).
7. **Item 7.** An ordinary talk with a held NPC is unchanged: nothing above acts without a led start.
8. The choices the host's world used in the conversation are marked "used" in the joiner's game too (`mp_w233_story_memory`), so a
   later talk that asks "was this answer given?" reads the same in both games (Necessary Evil's start does: section 5).

### 3.2 What the bench found on the way, and the roots

- **Bergov is absent on the maintainer's saves of that stretch, with or without the mod** [bench]. The quest module that streams him
  in is in its debug-unstreamed state in every one of the maintainer's saves from save388 to save422 (state 5); only the tour's own
  cutscene step turns it on. The game alone on save422 (the mod's folder moved out, `p2-r1`) has the same: "ttro_bergov is missing an
  actor", the report stops on his first line until it is skipped, and the same trespass bark. The report runs of the bars stage the
  tour's own step on both games first (a bench-only verb); the field's 12-12 and 12-15 hosts both played the report without Bergov
  [field]. How the saves got there is not known (the session that played the tour left no logs here).
- **The rewards of a led conversation reached nobody** (`p2-rj5`, `p2-rj6`): refused for the host's Henry and never run in the leader's
  game. Fixed by item 5's route.
- **"Reputation gained" on the host's screen** at the report's first answer (`p2-rj5`, `p2-rj7`): the report's lines carry their own
  reputation change, applied by the dialogue to the player of the world that plays it. Fixed by the line route of item 5 (Modding Tools
  build).
- **The bus refused every quest-path message** [code]: the scene bus capped a text at 80 characters, and a reward, a line or a memory
  message carries a whole quest path (100–300). They would all have been dropped without a line in the log. They now go up to 600 (the
  wire's own limit is 1,400); a unit test holds it.
- **The joiner's game stopped for 10–15 s at the start of each story conversation** (`p2-rj5`..`rj7`, `p2-rh2`) [bench]. The root is
  the quest-layer operation that copies the host's world layers to the joiner (WO-189): every call first searched the game's entity
  module for the profile manager over 128 slots, testing each slot's memory, and that search never succeeds on this build; it then
  found the manager the other way. Measured per call on the game's main thread: 0.55–0.85 s on the joiner, 21–22 calls a report run
  (19–23 s of frames); the host's one list at the join 7.7–9.2 s, past the agent's wait, so 33 of 34 join catch-ups in WO-232's and
  WO-233's runs logged "the host's active profiles could not be read". The 12-15 field logs show the same calls: the first of each
  session 2.2–4.6 s, then 0.13–0.43 s each, and on the joiner 103 calls in 30 s at 23:21 (15.5 s of frames) [field]. Fixed by
  `mp_w233_profile_fast`: the manager is found by the route that finds it, and a layer change finds its profile by a name index built
  once per level instead of walking the level's profiles.
- **A trespass was judged in the host-led report** (`p2-rh2`, 01:04:23) [bench]: the listen placement put the joiner into Bergov's
  room, the trespass edge came during the placement call, and the placement's exemption was written only after the call. Fixed: the
  exemption is written before and after every scene placement.
- **Klara's after-talk never started** (`p2-kj1`, `p2-kj2`, `p2-kj3`: three of three) [bench]. The scene before it (a skipped hour) ends with the
  player sat on a ground spot. The joiner's game sat the joiner's Henry there first, its seat went to the host's world, and the host's
  world sat the joiner's figure on the same spot just before its own scene's content ended (`WO141-APPLY kcd2mp_1 … sitting
  obj=0864CD03D75DADFA owns=1`: 0.1, 0.5 and 0.65 s before in `p2-kj1`..`kj3`). The host's scene then had to put the host's Henry — its own player — on that spot,
  never finished its positioning ("not released 90 s after its content"), and the conversation queued behind it ("Player dialogues
  which are not launched from queue are not played during interactive scene") never started for either player. The joiner's game
  positioned in 0.1 s. Fixed by `mp_w233_scene_seat`: a partner's new seat waits while this game's own scene plays or positions, and is
  taken when it is positioned or released. `mp_w233_host_ff` is the host's watch on its own NPCs' end fast-forward: it logs one that
  runs past 5 s and cancels nothing (the host's NPCs are the real ones; a cancel would leave them short of their places).
- **Klara stood 36 m from her place at her after-talk's first line on the joiner's screen** (`p2-kj4`, the first run where that talk
  started) [bench]. Both games' own per-frame records: the host's Klara sat at 03:12:46.9; the joiner's copy, 0.14 s after the
  joiner's talk with her ended (03:12:46.8), was moved by her own schedule (her "wait for the player" routine ran a herb-picking action:
  `Execution of action PickingHerbsNPC_Out has failed` on that request) to 24.6 m at 47.3 and 36.2 m at 48.1. The talk hold had refused
  that same request 0.15 s before the end; WO-170 leaves a copy awake until its dialogue's scene ends, and nothing refused it in that
  window. Then the seat rule gave her no order for 8.3 s ("the copy stands over 3.5 m from that object: its host NPC is not at the seat
  yet" — read from the copy's place, not the host NPC's), and she was in place from 03:13:00, 7.4 s after the first line. Two fixes:
  `mp_w233_talk_tail` keeps a copy's own schedule refused for 10 s after its conversation on the joiner's game ends (the rule of the
  copies: its own decisions blocked), and `mp_w233_seat_host` gives the seat order when the host NPC's own newest place is at the seat,
  wherever the copy stands (its step brings the copy first).
- **The join still froze both games for 6–9 s** (`p2-rr1`, `p2-kj4`, `p2-rr2`) [bench]: `mp_w233_profile_fast`'s route needs the
  profile manager's place, and only the slow search set it. The place every bench search found (32 of 32) is now tried first, checked by
  the manager's own type, before any search.
- **The choices' memory never reached the joiner's game** (`p2-rr1`: the host's read of the report's five choices faulted five times)
  [bench, binary]. The game's own by-name finder of a dialogue's sequences takes a reference to the name (its predicate reads the
  characters through the argument: the Modding Tools DialogModule and the retail WHGame alike); the mod passed the characters. So the
  joiner's own talk with Ptacek after a report the host's world played offered only its first line, and Necessary Evil did not move on
  (the same thing the 0.67.0 field saw the other way round). Fixed: the finder is given the address of the name; the leader's line
  route, which uses the same finder, too.
- **The leader's line route kept no line** (`p2-rr1`..`rr3`, `p2-rh1`: 928–1,184 calls a run, 0 kept) [bench, binary]. The game calls
  the line hook on the dialogue module's worker threads as well as on its main thread, and the route searched the led conversation's
  sequences only on the main thread: every worker call went by untested. Now the main thread finds the led conversation's line
  container once per conversation, and a worker call searches that container with the game's own finder, which takes no lock and
  allocates nothing (its body read in both builds), under the fault guard; a line that matches is kept as before.
- **The joiner heard 52 of 53 lines in three report runs** (`p2-rr1`, `p2-rh1`, `p2-tw1`) [bench]. Not a counter: those are the runs in
  which the host sent "1 earlier line" when the joiner's listen joined, and an earlier line is shown, not voiced. The joiner joined after
  the first line had begun because the game's own 30 m rule refused the listener's first listen: in `p2-rr1` the listener had been brought beside the host
  (02:53:23.9) and was put back 141 m off 0.4 s later by WO-231's older placement, whose 3 s search for a free spot finished after the
  host's "go" and after the bring, at the host's place from before the fade; in `p2-rh1` the host's fader moved the host 145 m and the host's
  conversation started 2 ms after it, and the listen placement waited a second for the script's first try before moving the joiner.
  Fixed by `mp_w233_join_first`: a placement is not made once the wait it served has ended or the led conversation's bring has begun,
  and a listener the host's story moved more than 30 m away is placed at the offer and joins as soon as it stands there.
- **The leader's own stance never reached the leader's game** (`p2-rf1`) [bench, code]. After a report the joiner led, the joiner's talk with Ptacek
  offered its first row only (Necessary Evil did not move on), though the memory route ran: the host's world read 5 choices and sent
  one. The DLL answers the host's reads in one reply of at most 512 bytes and keeps the rest for the next take; each answer carries
  the dialogue's whole path (140 characters for the report), so one take holds three answers, and the host took once. The leader's
  stance (`henry_spis_mucit_nechce`, the second row of the second decision, the fourth name) was never answered, and a missing
  answer was not counted as unread. In the host-led run the host's own stance was the first row (the third name) and went through
  (`p2-rh3`: the joiner's Ptacek talk offered the next rows and both steps ran). Fixed: the host takes until every name it asked
  about is answered (16 takes at most), and a name without an answer is counted as not read. A unit test holds it.
- **Bergov stood 10 m off his place on the joiner's screen at the host-led report's first line** (`p2-rh3`) [bench]. The report's
  fader moved the host 164 m; the host's scan of the people near its players runs every 2 s and ran after the move, so Bergov's copy
  on the joiner was bound to the host's Bergov 3.3 s after the fader (1.1 s after the first line) and stood 9.95 m off until then;
  it was in place 1.7 s after the first line. Ptacek, who came with the host, was 0.00 m. Fixed by `mp_w233_scan_jump`: when the host's
  player moved more than 30 m since the last scan, the scan runs at once.
- **A line already begun when the listener's join landed was shown, not voiced** (`p2-rmt`, and with the older placement fault also
  `p2-rr1`, `p2-rh1`) [bench]. The join reached the host 0.4-0.5 s after the conversation's first line began (`p2-rmt`: started
  08:50:40.19, the join 08:50:40.66), and the host sent that line as an "earlier" one, which the listener shows as a subtitle only.
  Fixed by `mp_w233_join_live`: a line still being spoken when the join lands goes to the listener as a live line with its own start,
  and the listener's game's late-line rule (WO-213) voices it. A unit test holds the rule.
- **A harness fault, not the mod's**: in `p2-rj6` the bench voted 40 s late on the first decision (its position read of the joiner
  waited behind the joiner's queue), so the host's world answered after 30 s, as item 3 says it may. That decision is not counted.

### 3.3 The bars [bench]

Every number below is read from both games: the people's places from each game's own per-frame record of the bodies near its player
(the first line on the joiner's screen, then every sample to the decision), the lines and decisions from each game's log, the
judgements from the host's log. The frames are the bench's two game windows side by side every 5 s. Builds: `p2e` (the code before the
talk tail, the seat order, the profile place and the finder fixes), `p2f` (section 3.2 but its last three fixes, which came after it). All real saves matched their list
(1,204 files, nothing changed) after every run.

| run | build | who leads / what | played | people apart at the first line (both games) | lines voiced on the joiner | decisions | barks / fines / judged / stuck | result |
|---|---|---|---|---|---|---|---|---|
| `p2-rr1` | p2e | the joiner, the report (save422) | once, host's world | Bergov 0.00 m, Ptacek 0.00 m | 52 of 53 (none refused) | 2 of 2 the joiner's | 0 / 0 / 0 / 0 | pass but one line uncounted |
| `p2-rr2` | p2e | the joiner, the report; the host marks the other answer twice | once | 0.00 m, 0.00 m | 53 of 53 | 2 of 2 the joiner's (the host's marks did not count) | 0 / 0 / 0 / 0 | pass |
| `p2-rr3` | p2e | the joiner, the report | once | 0.02 m, 0.00 m | 53 of 53 | 2 of 2 the joiner's | 0 / 0 / 0 / 0 | pass |
| `p2-rh1` | p2e | the host, the report | once (the host's own) | 0.00 m, 0.00 m | 52 of 53 (none refused) | the host's | 0 / 0 / 0 / 0 | pass |
| `p2-rx1` | p2e | the host, the report; then the joiner talks to Ptacek | once | Ptacek 0.00 m; Bergov's first joiner sample 2.4 s late, then 0.00 m | 53 of 53 | the host's | 0 / 0 / 0 / 0 | pass (Necessary Evil: section 5) |
| `p2-kj4`..`kj6` | p2e | the joiner, Klara's after-talk (save419) | once | **Klara 36.1-36.3 m** | 12 of 12 | 1 of 1 the joiner's | 0 / 0 / 0 / 0 | **fail** (the root in 3.2) |
| `p2-pf2` | p2e | the joiner, Klara then Ptacek's forced talk after the ride | once each | Klara 0.04 m | 12 of 12, 8 of 8 | the joiner's | 0 / 0 / 0 / 0 | pass |
| `p2-kf1`..`kf3` | p2f | the joiner, Klara's after-talk (save419) | once | Klara 0.00 m | 12 of 12 | 1 of 1 the joiner's; its reward to the joiner | 0 / 0 / 0 / 0 | pass, 3 of 3 |
| `p2-rf1` | p2f | the joiner, the report; then the joiner talks to Ptacek | once | Bergov 0.00 m, Ptacek 0.00 m | 53 of 53 | 2 of 2 the joiner's; its rewards to the joiner, the codex on both | 0 / 0 / 0 / 0 | pass (the talk with Ptacek after it: its first row only -- the memory take, 3.2) |
| `p2-rh3` | p2f | the host, the report; then the joiner talks to Ptacek | once | Ptacek 0.00 m; **Bergov 9.95 m**, in place 1.7 s after the first line | 53 of 53 | the host's | 0 / 0 / 0 / 0 | lines pass; Bergov fails the 2 m bar (the scan, 3.2); the joiner's talk with Ptacek offered the host's stance row and both of Necessary Evil's steps ran |

The earlier chains, once each on `p2e`:

| run | what | result |
|---|---|---|
| `p2-rm1` | WO-230's walk-in: the joiner walks into Tomas's room first (save388) | the room's step ran in the host's world; the execution scene played on both; the talk after it (`bergov__co_dal`) played once, in the host's world, with its rows on the joiner's screen; pass |
| `p2-wed` | WO-229/231's wedding chain and the rescue (save363) | the wedding scenario passed: both released 1.1 m apart, the game clocks 4 game-seconds apart; pass |
| `p2-neb` | the Nebakov gate talk led by the joiner (save404) | not reached: Ptacek offered the branch where Henry did not ride with him (`ptacek_je_nasran_pote_co_dojel_sam_na_nebakov`), not the field's (`jp__nasrany_dialog_a_odjezd_na_nebakov`); none of the maintainer's whole saves stands between the race and the arrival, the same as in WO-231. The try ends (the 30-minute rule). The same shape -- a forced talk right after a fast travel that the joiner's talk started -- passed in `p2-pf2` |

**Correction (found in Phase 4): these three runs, and Phase 0's control, broke the order's staging rule.** The order stages only from
save409, save410 and save417-428; `p2-rm1` loaded a copy of save388, `p2-wed` of save363, `p2-neb` of save404, and Phase 0's
scoreboard control `c0-on-1` of save440 (the scoreboard's own default). Each loaded its copy in the bench's throwaway slot, the real
saves were only read, and the save check matched after each run; but their results are outside the order and count toward none of
its bars. The closing's scoreboard is therefore compared with a new control on 0.67.0's code from the same listed save, not with
`c0-on-1`. Every other WO-233 run was staged from a listed save (20 from save422, 17 from save410, 16 from save428, 13 from save419,
1 from save424, counted from the host's own load command in each run's log). Each bench copy is also seeded with the
rig's default start saves (the host's of its own playline, the joiner's an older autosave); they only fill the bench folder: the
host loads the staged save and the joiner loads the host's world.

The twins (the switch off; each must fail):

| run | switch(es) off | what failed, as it must |
|---|---|---|
| `p2-tw1` | `w233_story_reward`, `w233_story_memory`, `w233_profile_fast` | no reward reached the leader (all the host's); the joiner's game lost 23.2 s of frames to 22 layer calls (7 s with the switch); its queue fell 16.5 s behind and Ptacek stood 185 m off at the first line; Necessary Evil offered its first line only |
| `p2-tk1` (and `p2-kj1`..`kj3`, the code before it) | `w233_scene_seat` | the host's scene never finished its positioning ("not released 91 s after its content"); Klara's after-talk never started, 4 of 4 |
| `p2-kft` | `w233_talk_tail` | Klara's copy was moved 36.3 m by her own schedule right after the joiner's talk, as in `p2-kj4`; the seat order (`w233_seat_host`, on) brought her back 5.6 s before the first line, so the talk itself held (0.00 m) |
| `p2-rmt` | `w233_story_memory` | after a report the joiner led, the joiner's talk with Ptacek offered its first row only (08:59:18); Necessary Evil did not move on |
| `p2-rjt` | `w233_join_first` | **did not fail**: the host led, the joiner's listen was asked 0.2 s after the offer, and the joiner heard 53 of 53. The fault it fixes came in 2 of the 4 report runs before it (`p2-rr1`, `p2-rh1`); one run of the twin did not show it. Bergov stood 8.94 m off at the first line, as in `p2-rh3` |

Item 1 (played in the host's world, the joiner's copy never started): every led run logged one `W233-LEAD … starts in the host's world`
and the joiner's own copy held and dropped; WO167 stuck 0 and InterruptDialogs 0 in every run. Item 2: the leader was placed beside the
host inside the fade before the first line (`p2-rr2` 03:24:24.4 for a first line at 03:24:28.4; `p2-rr3` 03:56:52.6 for 03:56:53.8;
`p2-rh1`, the joiner 151 m away: 04:28:44.5 for 04:28:45.3). The trespass exemption was set before the first line in every report run
(`p2-rr3`: the joiner's trespass level 255 to 3 at 03:56:50.2). Item 4: the hidden bystanders changed at most once a second (smallest
gap 1,000-1,218 ms). Item 6: the joiner's game sent no quest request during any led conversation.

### 3.4 What is not done

- **The retail build keeps a chosen line's speech experience and reputation on the host's Henry** [code]. The route that gives them in
  the leader's game swaps one entry of the game's dialogue class, and on the retail build the RPG and dialogue code is not a module of
  its own, so the class is not found where the route looks; the route logs `W233-LINE NOT armed` and the host's Henry keeps them as
  before. The rewards of item 5 (money, items, experience, reputation the dialogue's script gives) and the choices' memory do not
  depend on it and work on both builds. The bench runs the Modding Tools build; the retail build's arming was read from the code, not
  measured.
- **The Nebakov gate talk was not played** (`p2-neb`): none of the maintainer's whole saves stands before it (3.3).
- **Bergov's absence on the maintainer's saves** (3.2) is the saves' own state; the report runs stage the tour's own step first.
- **The last three fixes of 3.2 were not measured in Phase 2**: the memory take, `mp_w233_scan_jump` and `mp_w233_join_live` came
  from `p2-rf1`, `p2-rh3` and `p2-rmt`, the last runs of the phase. Phase 4's Necessary Evil runs play the report first, led by each
  player, and are read for them (section 5).
- **One line of Ptacek's was not voiced in `p2-rmt`**: the joiner's voice call had no answer from the game in time (08:51:53.8). Once
  in the 13 runs of the `p2f` build.

## 4. Duels that hold (Phase 3)

`mp_w233_duel_quiet`, `mp_w233_duel_lock`, `mp_w233_duel_ease` and `mp_w233_duel_ledger` carry it.

### 4.1 What a duel does now [code]

1. **"Apart" is apart for 5 s in a row.** A duel ends "apart" only when the partner's figure stays more than 30 m away (or is not
   found within 70 m) for 5 s in a row; a jump, a fast travel or a figure late to stream is not apart.
2. **A duel nobody fights ends by itself.** When neither player is in combat and no blow lands either way for 30 s, the duel ends
   "quiet", with a warning 10 s before ("The duel ends in 10 s: nobody is fighting. Draw and fight to carry on."). Each game tells
   the other when its player is fighting (at most every 3 s), so "nobody" means both players.
3. **The lock comes back by itself.** While a duel runs and the player holds a weapon, that player's game starts its combat mode again and
   locks the partner's figure whenever the game dropped it ("no weapon or no enemy", "due to obstacles", a lock lost after a hit or a
   draw), at most every 0.25 s. With nothing in hand nothing is forced (the game would drop it again at once). In a menu or the pause
   the player's lock is left alone. A player knocked down cannot hold a lock; that break is counted from the moment the player is up. At the
   duel's end the guard request this start sets is withdrawn, so the game ends the player's combat by its own rules.
4. **At the end both are at ease.** The picker's "this figure may be attacked" is withdrawn at the end and both bodies' combat state is
   read then and 3 s later.
5. **The ledger.** A swing at the partner's figure in a duel that does not touch it is logged as `duel-figure-no-touch`, never as
   `not-hostile-here`.

### 4.2 What the bench found on the way, and the roots

- **The game has no "weapon in hand" property; the mod read one for months** [bench][code]. The duel lock's restore (4.1 item 3)
  acts only when the player holds a weapon, and the mod read that as the combat soul's property `HasWeaponInHand`. The game's
  debug interface lists `HasWeaponInHand` as a *method* that takes a weapon class; the properties are `IsUnarmed`,
  `HasMeleeWeapon` and `HasMissileWeapon`. Every read failed: `in_hand=-1` in all 88 lock reads of the first duel run on both games,
  so the restore never ran. Read live on the bench host through one sword duel, `IsUnarmed` was false exactly while the sword was
  drawn. The same dead read made every friendly-fire blow claim "armed" (36 of 36, fist duels included), so WO-121's rule "a
  partner's fist floors you, it does not kill you" never applied. Fixed: the weapon in hand is `IsUnarmed == false`, in the lock, the
  end reading and the blow's claim. Not changed in this order: the native NPC stream reads the same dead name for an NPC's drawn
  weapon (its fight rate is never used); changing it moves the joiner's NPC traffic and is left to a later order.
- **A started combat that never ended** [bench]. With the weapon read fixed and both players armed, the lock's restore ran, and after
  the first knockout both players stayed in combat with each other's figure (3 s after the end: `me cm=1` on both games); every later
  challenge was refused "You cannot duel while you are in a fight" (runs p3-e1, p3-f1). The restore starts the combat the way a
  copy's start does, with the guard-request flag on the player's combat model, and nothing withdrew it. In the run before (the restore
  never ran) both were out of combat 3 s after every end (`me cm=0`). The game's own StopFight at the end changed nothing (p3-f1).
  Fixed: the end withdraws the flag the restore set.
- **"Nobody is fighting" counted one player** [bench]. Two duels of the first run ended "quiet" 30 s after their start while the
  host was fighting: each was ended by the joiner's game, whose rule read only its own player's combat mode (the joiner had not swung yet).
  Fixed: each game tells the other when its player fights (4.1 item 2).
- **A knocked-down player's lock** [bench]. Of the host's 10 breaks in one sword duel, the first lasted 5.1 s: the host lay on the ground
  for 3.6 s of it. Such a break is now counted from the get-up (kind `down`).
- **The bench's own faults, fixed in the bench** [bench]: its script draw ("draw the last weapon") gave the host a sword before the
  first duel and never after the first holster, so most "sword" duels of two runs were the host's fists against a sword (the mod's own "holds
  a weapon" line: once on the host); the bench now draws the sword item it saw in each hand and reads both hands in every sword duel; it
  counted the game's own end of combat that the ease writes after the duel as
  a break that never came back, and timed the game's lines (which carry no clock) by when it read them -- now only the lines between the
  duel's start and end count, timed by the game's clock; the joiner's usual first-join Henry carries no weapon ("holds no weapon" in
  every run of this order until then; every "sword" duel was a sword against fists) -- the duel runs pin the armed Henry WO-232's
  duel runs used; the bench re-faced the pair after the duel's start (11 of the 25 s before the first key); it waited 10 s for a lock
  that cannot be on with nothing in hand before a late draw (now 3 s); it counted swings logged after the duel's end (the two
  "not-hostile-here" of the first run came 1.1 and 2.4 s after it).
- **The host's game closed 3 s after the mod started** [bench][code] (`p3-h1`, one of the bench's launches): an access violation
  executing address 0 on the game's main thread, returning into the mod's dialogue hook (`W233-DLG armed` logged the same
  millisecond). Eight of the mod's hooks published their way back to the game's own code only after the patch was live; a game thread
  that entered the hooked function in that moment jumped to nothing. Any player could have met it at the mod's start (once in the
  bench's launches of this order). Fixed: each hook publishes its way back before the patch goes in; the run after armed every hook
  on both games without a fault.
- **The bench left the swords drawn after a duel** [bench]: for the minute of readings after duel 0 of `p3-g1` the host's sword
  was out in the village; the bailiff's son told the host three times to put it away, the game's drawn-weapon crime made the host wanted, and
  an arrest began between later duels and escalated to an attack (one duel's 60 s reading found the host away from the partner, and
  one challenge was refused for want of a partner in front). The game's own rule (`docs/KNOWN-ISSUES.md`: after a duel in a town,
  put your weapons away); the bench now puts both away after the 3 s reading.
- **The game's own unlock "due to obstacles" leaves the target set** [bench]. It ends the player's combat ("requested end of
  combat due unlocking") but not the player's target, so the restore's lock line reads `had=1`; the bench first took that for a lock that
  never came back. In `p3-l1` the restore started the joiner's combat again 71 ms after the unlock, the host's figure still the target.
  The bench now counts a restore (`restore=1`) as the lock back, and re-judged the finished runs from their agent logs.
- **A duel at the town spot drew the owner's complaints** [bench]: at the bench's "wall" spot an NPC told the players four times to go
  away while their swords were out, and in one duel a guard then took the host as his opponent and the duel ended "a real fight
  began" -- the game's own rule for that place, which the duel's calm does not cover.
- **The bench's wall spot walked** [bench] (`p3-l2`). The spot was taken beside the innkeeper of the village, and she walks: the spot
  moved about 30 m over the run. In duel 0 she walked into the fight and took a sword blow; the game's assault rule followed (the
  witnesses ran to the guard, a villager took the host as his opponent) and the duel ended "a real fight began", on both games. In
  duel 8 the host's game refused the challenge, "no partner within 4 m in front", right after the bench's teleport to the moved spot.
  The bench then used one fixed spot by a wall in the village and faces the pair again for one more try when no challenge reached
  the partner.
- **Any spot in the village draws people into the blows** [bench] (`p3-l3`). At the fixed spot the innkeeper came to look at the
  noise (the game's reaction to a sound), took a sword blow, and the game's assault rule followed: the duel ended "a real fight
  began" (duel 8); a guard's arrest of the host went unanswered and became a fight with six villagers and guards, which the mod's
  amnesty stopped; both challenges of duel 13 were refused ("you are in a fight"); and duel 14 was fought where the host was after
  that fight, at the castle, where the game unlocked "due to obstacles" on every frame of both games for the duel's 52 s (the mod
  locked again 20 times within a second; something stood between the two, not identified). Every miss of the run's bars but two
  single breaks comes from that chain. The bench now finds its wall by rays at a place with nobody within 50 m (from the twin on).
- **A blow just after the end is a blow on a person** [bench] (`p3-l2` duel 13, fists, in the village). The bench's fighter swung
  twice more after the knockout; one punch landed on the joiner's figure on the host's game 1.06 s after the end (the mod's friendly-fire
  line). Two villagers then took the figure as their target, the figure went down on the host's screen, the mod's amnesty stopped them
  62 s after the end, and at the minute's reading the figure had left the host's game (its soul disconnected; the next duel, 3 min
  later, found it again). A village brawl event was running at the same place, so which of the two set the villagers on
  the figure is not settled [reasoned]. Not changed in this order; written in the known issues ("put your weapons away when it ends").
- **The fist measure counted the host's swings only** [bench]. In the duels the joiner fought the bench drives the joiner and the host
  stands, and the host's game counted 0 swings in each of them: the duels' rate came out at half. It now counts the swings of the
  side the bench drives (the ones after the end left out). The game's own fist fight with an NPC (the control) ran 75 s and swung
  8.8 times a minute in `p3-l1` and 23.9 in `p3-l2`: it is now run 180 s.

### 4.3 The bars [bench]

Build `p39` (every switch on; the code of this push but the read-only hands read and the bench's fixes, which came after it). Each run:
20 duels, 10 with swords and 10 with fists, each player challenging half, swords drawn late on purpose in half the sword duels, a
quarter by a wall, both moving; the readings 3 s and a minute after each end on both games; the lock read from both agents' logs and
both games' own lines. The table is re-judged from the agents' logs by the bench's final rules (`restore=1` is a lock back; only
the lines between a duel's start and end count). All real saves matched their list after every run (1,204 files, nothing changed).

| run | the wall | knockouts, the same loser on both | at ease 3 s and a minute after | not-hostile-here (swings in duels) | lock back within 1 s, sword duels: late draw / "no weapon or no enemy" / "obstacles" / lost after a hit | result |
|---|---|---|---|---|---|---|
| `p3-l1` | in the village, beside the innkeeper | 20 of 20 | 20 of 20 | 0 of 89 | 10/10 (0 ms) / 49/49 (worst 97 ms) / 1/1 (71 ms) / - | **pass** |
| `p3-l2` | the same; she walked off with the spot | 18 of 20 | 17 of 20 | 1 of 55: a swing with the innkeeper in front | 10/10 / 97/97 (129 ms) / - / - | fail: the village (4.2) |
| `p3-l3` | in the village, a fixed spot | 18 of 20 | 18 of 20 | 1 of 78: the same | 9/10 / 34/34 (54 ms) / 20 of 2,733, all in duel 14 at the castle / 8/8 (297 ms) | fail: the village (4.2) |
| `p3-l4` | a wall found by rays, nobody within 50 m | 20 of 20 | 20 of 20 | 0 of 87 | 10/10 (0 ms) / 76/76 (92 ms) / - / - | **pass** |
| `p3-l5` (build `p40`, this push) | the same wall | 20 of 20 | 20 of 20 | 0 of 99 | 10/10 (0 ms) / 56/56 (146 ms) / - / - | **pass** |

Every sword duel had a weapon in both hands (10/10, 9/9, 10/10, 10/10). The lock is judged in the sword duels: its return acts only
while the player holds a weapon (4.1 item 3); in the fist duels the lock is the game's own, and the bench shows it apart: 120 of 120
drops back within 1 s in `p3-l2`, 42 of 43 in `p3-l3` (and one lost lock back after 3.9 s), and in `p3-l4` the host's three breaks
in one fist duel back 4.4 s after the host got up from a knockdown (4.4). No duel ended "apart" (none of the bench's duels walks
apart; the rule is in 4.1 item 1). The twin (`p3-lt2`, the four `w233_duel_*` switches off, 8 duels, at the same wall as `p3-l4`): it fails, as it must, on
not-hostile-here (46 of 51 swings, 22 the host's and 24 the joiner's: the ledger off) and on the lock (late draws 1 of 4 back, worst
36 s: the return off). It does **not** fail at ease (8 of 8): without the lock's return no fight is started that the end must
withdraw, so the end's switch has nothing to do in the twin; the field's "always aggro" (the figure keeping the player as its
target) was not reproduced on the bench with the switch on or off. The "nobody is fighting" end is not staged by the bench (no
duel of it stands still for 30 s); its unit tests cover it. A first twin
(`p3-lt`) died before its first duel on a bench query too long for the console; it does not count.

**The third run** is `p3-l5`, on the build of the Phase 3 push (`p40`, the first run of Phase 4's queue): it carries two changes that
came after `p39` -- the weapon read takes the game's own class-from-hands first (the same answer as `IsUnarmed` wherever both were
read), and the guard request is withdrawn only when the lock's return had started a fight. It passed every bar: **three runs
meet the bars** (`p3-l1`, `p3-l4`, `p3-l5`).

### 4.4 What is not done

- **Fists as a boxing match (item 4) was cut** by the order's cut order, after the duel runs had overrun Phase 3's time. The measure
  WO-232 never took is taken: the game's own fist fight with an NPC (the host punching, the same clicks a second) swings 20.2 times
  a minute over three takes of 75-180 s, with 2 clinches in 330 s; the fist duels' driven fighter swings 17.7 times a minute over
  4.7 minutes of three runs (0.88 of it; 10.4 to 24.8 between runs), with no clinch at all. The grab at arm's length was not brought
  to the game's rate.
- **A blow just after the end, and a duel among people** (4.2): the game's own assault rules; written in the known issues.
- **The lock in a fist duel is the game's own**: after a knockdown it came back 4.4 s after the get-up (`p3-l4` duel 9), once 3.9 s
  after a lost lock (`p3-l3` duel 5). The mod's return acts with a weapon in hand only; written in the known issues.
- **The game's "obstacles" unlock was met once** in the bench's duels outside the castle (back in 71 ms, `p3-l1`): the order's 5 of 5
  for that break is not reached; the bench does not stage an obstacle between the two.
- **The castle duel's obstacle** (`p3-l3` duel 14): the game dropped the lock "due to obstacles" on every frame for 52 s; what stood
  between the two was not found.
- **The native NPC stream's read of an NPC's drawn weapon** uses the same dead name (4.2); left for a later order.

## 5. The 0.67.0 marks, and the story's next steps for either player (Phase 4)

Items C (crime notices) and E (the camera) were cut by the order's cut order (section 0). This section is A, B and D.

### 5.1 An objective finished by either player counts for both (item A) [code]

Two ways a joiner's own world finishes a journal objective, and both are now asked of the host (switch `w233_obj_either`, on):

1. **Live, during play.** An objective that the joiner's world completes by a world action (the herb objective "Finding Sage": the
   quest's item trigger over the local player's inventory, `>= 4` sage -> `SetCompleted`, State 1 -> 2). Before, WO-201's
   receive-only rule kept such a step on the joiner's game ("this game's own quest logic decided it") and the host's objective stayed
   open. Now the joiner asks the host with the ordinary quest request. The host applies it with its own pulse **only while its own
   value is still 1** (the check is made on the engine's thread with the pulse); a host already at 2 answers "already", any other
   value "refused" (and the joiner's copy goes back to the host's value, as for every refused step).
2. **While the joiner's world loads -- the field's case.** The bench's first run found what the field saw: the joiner joined holding 7
   sage (the joiner's own Henry), and **the joiner's game completed the objective while it loaded into the join**. At that moment the mod's change
   detector is off (a world loading), so no record was made, nothing was asked, and the host stayed at 1 for the rest of the run.
   The field's joiner log shows the same gap: no record of the objective after the 20:22 rejoin. The fix is at the root: the DLL's
   change hook still runs while detection is off, and now keeps every journal-objective completion made then (type
   `ProgressFailableAbortable`, 1 -> 2, not the mod's own apply; at most 64, one entry per objective). The joiner turns that keeping
   on as a join's load starts, and takes the list (DLL op 10) the moment its quest mirror runs again after the load; it reads each
   objective again and asks the host for every one that still stands -- the same request and the same host check as in 1. The
   keeping runs on the same thread and with the same reads as the detector itself; no new engine call. A first version asked at the
   end of the catch-up with the host, which waits up to 10 s for a host checkpoint: the two journals then differed 10.6 s and 11.2 s
   (`p4-jj1`, `p4-jj2`, build `p41`), over the order's 5 s. The host's own check already decides each ask, so it does not wait for
   the checkpoint any more: 0.29 s and 0.31 s (`p4-jk1`, `p4-jk2`, build `p42`).

Twins: the same switch off. The live twin keeps the completion on the joiner's game (`WO201-RECV kept`) and the host stays at 1; the
join twin asks nothing and the host stays at 1.

### 5.2 The bars [bench]

The order's bar: an objective finished by either player, three runs each way, the quest log the same on both games within 5 s.
Each run: a fresh pair from save410 (the herb objective started, Klara waiting), the finisher's game given the sage it lacks, both
games' State read every 2 s through the agent.

| run (build) | finisher | how | host | joiner | ask -> host applied | bar |
|---|---|---|---|---|---|---|
| `p4-oh1` (p40) | host | gathers 4 sage | 2 after 2.4 s | 2 (already: the join) | - | pass |
| `p4-oh2` (p40) | host | both lose their sage, the host gathers 4 | 2 after 2.3 s | 2 after 4.6 s (the host's change mirrored) | - | pass |
| `p4-oh3` (p40) | host | the same | 2 after 2.3 s | 2 after 4.5 s | - | pass |
| `p4-oj3` (p40) | joiner | both lose their sage, the joiner gathers 4 | 2 | 2 | 0.15 s (23:00:08.678 -> .828) | pass |
| `p4-otw` (p40, twin) | joiner | the same, switch off | **1** | 2 | none (`WO201-RECV kept`) | fails, as it must |
| `p4-oj1`, `p4-oj2` (p40) | joiner | joined holding 7 sage | **1** | 2 (completed by the load) | none: no record | fail -> the cause of 5.1 (2) |
| `p4-jj1`, `p4-jj2` (p41) | joiner | joined holding 7 sage; asked at the catch-up's end | 2 | 2 | 10.6 s and 11.2 s from the load's end | fail (over 5 s): the ask moved |
| `p4-jk1` (p42) | joiner | joined holding 7 sage | 2 | 2 (*) | 0.29 s from the load's end | pass |
| `p4-jk2` (p42) | joiner | the same | 2 | 2 | 0.31 s | pass |
| `p4-jk3` (p42) | joiner | the same | 2 | 2 | 0.35 s | pass |
| `p4-jkt` (p42, twin) | joiner | the same, switch off | **1**, and a minute later | 2 | nothing asked | fails, as it must |
| `p4-lk1` (p42) | joiner | both lose their sage, the joiner gathers 4 | 2 already (from the join) | 2 | - | no test of the live ask |

(The poll reads the host first and then the joiner, about 2 s a read; the agent clocks give the ask-to-apply time. In the join runs
"from the load's end" is from the joiner's quest sync coming back on to the host's apply line. Every join run also read both games
again a minute later: unchanged.) (*) In `p4-jk1` the bench's first read of the joiner's value came back empty; the joiner's own agent
read 2 when it asked (an ask is made only for a value read 2), the host's apply line gives its value 2, and both read 2 a minute
later.

So: **the host's way 3 of 3** (`p4-oh1`-`oh3`), **the joiner's way 3 of 3** through the join -- the field's case (`p4-jk1`-`jk3`,
under 0.4 s each), and the live ask once (`p4-oj3`, 0.15 s; its code is the same in `p42`). Each twin fails. Once the join had
completed the host's objective, the live runs on `p42` started with it complete and test nothing new (`p4-lk1`; the third was not run).

One thing seen on the way, not changed: when the joiner's sage was taken away after the objective was complete, the joiner's game set
the objective back to started (the quest's own "lost the herbs" edge) while the host's stayed complete. The host's world decides, as
everywhere: the joiner's journal shows it open until the joiner holds the herbs again.

### 5.3 Necessary Evil started by either player (item B) [bench]

The field: the host's own talk with Ptacek on the way to the torture hall offered only its first row and ended, because the report's
three stance answers (which the talk's stance row `dec8`, and with it Necessary Evil's next step, needs) lived in the dialogue memory of
the game that played the report -- in 0.67.0 the joiner's. Phase 2 moved the report into the host's world (`mp_w233_story_host`) and
carries the starter's answers into the other game's memory (`mp_w233_story_memory`, 3.1). Each run: a fresh pair from save422 (12-15
20:13, before the report), the report led by one player and played by the host's world, then one player's talk with Ptacek; both games
read. The order's bar: Necessary Evil started by each player, three runs each.

| run | report led by | talks to Ptacek | rows offered on the talker's game | step on host / joiner | Bergov at the report's first line (listener's game) | listener after the report | bar |
|---|---|---|---|---|---|---|---|
| `p4-nj1` | joiner | joiner | 5 (`dec1`, `dec8` x2, `dec4` x2) | 2 / 2 | 0.00 m | 1.6 m from the host | pass |
| `p4-nj2` | joiner | joiner | 5 | 2 / 2 | 0.00 m | 1.6 m | pass |
| `p4-nx1` | host | joiner (the joiner's game never played the report) | 5 | 2 / 2 | 28.6 m, in place 1.8 s later | **169 m** | pass (the step) |
| `p4-nh1` | host | host | 5 | 2 / 2 | 0.00 m | 1.6 m | pass |
| `p4-nh2` | host | host | 5 | 2 / 2 | 0.00 m | **162 m** | pass (the step) |
| `p4-nh3` | host | host | 5 | 2 / 2 | 0.00 m | 1.6 m | pass |
| `p4-nht` (twin: `mp_w233_scan_jump`, `mp_w233_join_live` off) | host | host | 5 | 2 / 2 | 0.00 m | 1.6 m | did NOT fail |

Necessary Evil started by each player three times: met (joiner `p4-nj1`, `p4-nj2`, `p4-nx1`; host `p4-nh1`, `p4-nh2`, `p4-nh3`); in
`p4-nx1` the joiner's game had never played the report and offered the stance from the host's answers (`W233-MEMORY joiner: the host's
world (player 0) used seq113 ... this game remembers it too`, 02:09:28). The memory's own twin is Phase 2's (3.1). Every listener heard
the report voiced: 51 to 53 of 53-54 lines in every run.

What Phase 2 left to be measured here (3.4):
- **`mp_w233_scan_jump`** fired in every host-led report (`W233-SCAN the host moved 156-174 m since the last NPC scan`, twice a run),
  and Bergov stood in place on the listener's game at the first line in five of six runs. Its twin did not fail: with the switch off
  Bergov was in place too (the 2 s scan happened to come in time). So the bench has not shown that it helps; it stays on (it only runs
  the scan earlier) and the release notes claim nothing for it. In `p4-nx1` Bergov's copy on the listener was bound 0.15 s before the
  first line and reached its place 1.8 s after it (Phase 2's `p2-rx1`: 2.4 s).
- **`mp_w233_join_live`**: 52, 53, 53, 53, 52 and 53 lines voiced with it on, 51 of 53 with it off (`p4-nht`). Not a clear difference.

**Found here: in two of the four host-led reports the listener was never brought beside the host** (`p4-nh2`, `p4-nx1`) [bench]. The
listening itself was whole (every line, the speakers in place: frame `t100-joiner` of `p4-nh2`), but the joiner's body stayed where it
stood, 156-163 m away, through the report and after it. The cause, read in the agent logs: the report's fader moved the host, and the host's
new position reached the joiner's game seven seconds later (none is sent under a fader: WO-232's own note); the conversation's offer
came first (`p4-nh2`: offer 01:44:12.272, the script's own join 01:44:12.384). The script's 30 m rule read the host's figure at its old
place and joined at once; the agent's placement at the offer (Phase 2's `mp_w233_join_first`) read the same old place and saw nothing
far; the scene follow came at 01:44:13.803 and was refused because a listener is not moved (WO-231). In `p4-nh1` and `p4-nh3` the
position came first and the joiner was placed before the first line. The fix (the host says where its conversation started) is in the closing's build and was measured there (5.5).

### 5.4 The joiner's two marks in the host's torture conversation (item D) [bench]

The field: the joiner marked "an NPC in an incorrect position" (20:31:06) and "strange and jittering" (20:32:47) while listening to the
host's torture conversation (2743). The bench played it from save424 (12-15 20:30:36, nine seconds before the field's conversation
began): the host's quest haste opens the conversation, the joiner listens, frames of both windows every 5 s (`p4-tl2`, all switches on;
`p4-tlt`, `mp_w233_twin_anim` and `mp_w233_pose_smooth` off). `p4-tl1` played only Ptacek's door greeting and counts for nothing.

- **Mark 1 is reproduced, and its cause found** (`p4-tl2`, frames at the first line, 13 s, 33 s and 54 s): on the host's screen the
  prisoner hangs in chains, arms up, his face bloody; on the joiner's he stands, arms down, his face clean. The conversation sets a
  mood for each role (the host's log: `DialogCommand-Mood: who=ZAJATEC_MUCIRNA_TROSKY, mood=tortureVictim` 42 times, `who=HENRY,
  mood=torturer` 38 times), and the game's own gesture database plays the prisoner's gestures in that mood as the hanging ones
  (`dlg_male_tortured_listen`, `..._yes_02`, `..._no_01` ...: 77 clips under the torture moods). The listener's copies play what the
  host's twins play (`mp_w233_twin_anim`: 182 plays in `p4-tl2`) but without the mood, so the game picks the plain standing ones.
- **Found with it: the conversation's roles were matched to the wrong people.** The dialogue's own file names its three roles
  (ZAJATEC_MUCIRNA_TROSKY, PTACEK, HENRY) without the people; the mod took the people in the file's order and gave the prisoner's role
  to Ptacek and Ptacek's to the prisoner (`WO204-CONV roles of conversation 407: ZAJATEC_MUCIRNA_TROSKY=tkop_ptacek,
  PTACEK=ttro_zajatec`, `p4-tl2` 03:03:21; the field host's log has the same line for 2743 at 20:30:45). The role path of WO-204 sends
  every gesture the host's dialogue plays by role to the listener's copy of that role: the prisoner's (agree, disagree, confusion,
  the pliers threat) went to Ptacek's copy and Ptacek's (a posture change, a threat) to the prisoner's, each one turning the copy
  toward the host's figure -- while the twin path played the right gestures on the same copies by name. Two different gestures on one
  body within a second is our reading of mark 2 [inferred: the field joiner's log names no gesture it played].
- The twin run (`p4-tlt`) shows the standing prisoner as well: the mood is missing on both paths, switch or no switch.
- The blood on the prisoner's face is the quest's own `AddBlood` on the host's prisoner (the torture's quest calls it twice); the
  listener's copy has none. Not changed.

The fixes are in the closing's build (5.5): the host adds each speaker's mood to the rows it sends (a seventh field, only a fragment tag
of the game's own: "neutral" is none), the listener's copy plays the twin's gesture with that tag; a role the file binds to nobody goes
to the one person whose name it carries (the order only when no name fits); and the role path no longer plays a copy the twin path
plays (`mp_w233_twin_anim`, already on, is their switch).

### 5.5 The fixes Phase 4 found, measured in the closing [bench]

**The listener brought beside the host before the first line** (`mp_w233_join_first`; the host-led report from save422, the joiner
standing beside the host when the report's fade takes the host 164 m away).

- The first fix (the host's offer says where its conversation started; a joiner far from that place is placed there before joining)
  was measured on `p44`: placed in `c44-rh1` and `c44-rh3` (1.6 m from the host), **not in `c44-rh2` (163.5 m)**. The cause, read in
  the host's two logs: the report's conversation began 52 ms before the game moved the host's Henry to its spot (the offer
  05:43:08.236, the move 05:43:08.288), so the offer said the old place, the joiner stood within 30 m of it, and nothing was held or
  placed. In the two runs that placed, the move came 168 ms and 229 ms before the offer.
- **The second fix:** after a scene of the host's own (in the last 3 s, or its screen faded), the offer waits until the host has
  been moved (more than 5 m) and says the new place, 600 ms at most; when the host was already moved in the last 2 s it goes at once.
- **On `p45`, three of three:** `cl-rh1`, `cl-rh2` and `cl-rh3` placed the listener 1.6 m from the host before the first line (`W228-LISTEN
  ... placed at the host at the offer`), every line voiced (53 of 53 in `cl-rh1`). In `cl-rh3` the race came again (the offer 64 ms
  after the move, before the host's own read of it): `W233-JOIN conversation 477: announced after 31 ms, ... moved 164 m` and the
  listener was placed. The twin is `c44-rh2`: the same code without the wait, and it failed.
- **The report led by the joiner** (`cl-rj1`, a re-check): played by the host's world, both decisions the joiner's, the pair 1.6 m
  apart, and the talk with Ptacek after it reached Necessary Evil's next step on both games.
- What the bench did not get: the joiner's own read of the speakers' places at the first line came back empty in these runs (the
  bench's console read timed out), so the first-line gap is measured on the host's side only.

**The host's torture conversation on the joiner's screen** (item D; `cl-tl1`, `cl-tl2` all on, `cl-tlt` with `mp_w233_twin_anim` off).

- **The roles are right now:** `WO204-CONV roles of conversation 495: ZAJATEC_MUCIRNA_TROSKY=ttro_zajatec, PTACEK=tkop_ptacek`
  (`cl-tl1`; `cl-tl2` the same): the role the file binds to nobody goes to the one person whose name it carries. The role path
  left alone the copies the pose path plays (`role_path_skipped=75` in each run), so a copy makes one person's gestures, not two.
  That removes the cause we read for mark 2; the bench cannot see "jittering" itself, so it is for the testers to say.
- **The mood is carried, and it does not make the prisoner hang.** The prisoner's rows carry `tortureVictim` (`ADLG_Listen`,
  `ADLG_Speak`, `ADLG_Confusion`, `ADLG_Disagree` with it), the listener's copy played them (184 and 185 plays, none refused), and
  in both runs' frames (the first line, 13 s and 34 s; 53 s in `cl-tl1`) the host's prisoner hangs in chains, arms up, while the joiner's stands,
  arms down. **Mark 1 is not fixed:** the hanging is not made by the gestures' mood (or the copy's one-shot does not use the tag:
  the bench does not tell which). It is in the known issues.
- The twin (`cl-tlt`, `mp_w233_twin_anim` off): no pose-path play, the role path plays every copy again, and the prisoner stands as
  in the shipped runs; the frames of the two look alike. The role match by name has no switch of its own: it corrects the order rule
  that swapped the roles (Phase 4's `p4-tl2`); in the twin the roles are right as well.

## 6. The siege, the joiner's memory and the joiner behind (Phase 5)

### 6.1 The siege of Nebakov (item A) [bench]

Two runs of the siege on `p42` (the code of Phase 4's push), from save424: the host's quest haste stages the battle (WO-232's
scenario, unchanged), `mp_w232_null_target` on. The order asked for the start five times and the battle to its end twice; the runs
stopped after two, because both found the same new fault, and the rest moved to the closing's build (section 8).

- **The battle's start: the joiner's game lived through it in both runs** (`p5-s1`, `p5-s2`; the battle begins about 4.5 minutes into
  the haste). The null-target guard was installed and on in both (`W232-NT installed at CombatModule.dll+0xDE657`).
- **In both runs the joiner's game closed about ten minutes later, when the gate is broken open**: `CrySystem.dll+0x14dc38`, an
  access violation on the game's main thread, no frame of the mod on the stack (`p5-s1` 03:58:39.790, up 15.8 minutes; `p5-s2`
  04:21:13.564, up 16.2 minutes). The host's game lived through both, and its world went on to the battle's end (`p5-s1`:
  `nebakovObrana_godFingerShorter`, 04:00:32). Both crash reports are kept.
- **The cause, the same in both runs, read in the joiner's logs.** The joiner's copy of the gate's scene (`nebakovObrana_gateOpen`)
  was held at its start, as every scene the host's world also plays (WO-194), released by the 3 s bound and played (`p5-s2`
  04:21:09.342). Its content ran and ended (04:21:13.036, `WO194-END 'nebakovObrana_gateOpen' positioned 0.05 s after its content`).
  The hold's re-check, 4 s after the release, found the scene still the player's active one and not in progress, which is how a scene
  reads after its end until the player clears it (the handler's state 5), and **played it a second time** (04:21:13.343, `WO194-HOLD
  re-check ... still initialized 4000 ms after the release (handler_state=5) -- played: C_CutscenePlayer::PlayCutscene`). The game
  closed 0.2 s later. `p5-s1` is the same to the step: release 03:58:35.712, end 03:58:39.258, re-check and second play 03:58:39.669,
  closed 03:58:39.790. The re-check was written for a copy that never started; the gate's scene (about 3 s of content) is the first held
  scene the bench has seen that ends before the re-check comes, and no other run of WO-230 to WO-233 has a re-check line at all.
- **The fix (`mp_w233_scene_once`, on):** the re-check plays only a copy that was never seen in progress since its release and whose
  handler has not gone past its Play (state 2 or below); one it keeps from playing is logged (`WO194-HOLD re-check ... NOT played
  again`, the counter `once_kept`). Off, the re-check is as before. Unit tests in `wo194_tests`; measured in the closing (section 8).
- **What the runs measured of the soldiers without a fighting body** (WO-232's open fault). The joiner's game logged `Combat actor
  init failed` 10,130 times for 46 soldiers (`p5-s1`) and 14,278 times for 47 (`p5-s2`); the host's game none. The mod's own read of
  each such soldier (`WO215-GHOST-LOOK`, a new read-only op) found the soldier's body, its actor and every link before its combat
  actor present in all of them (`null_link=whole`, 45 of 45 and 44 of 44): the combat actor is refused by the game's own later
  checks, not lost through a missing link, so the first reading of WO-232's notes is out. Finding that check was cut by the order's
  cut order (its last item, "the siege's cause").

### 6.2 The joiner's memory (item B) [bench]: measured, not fixed

- WO-232's figure (the joiner's working set from 6.7 to 19.2 GB) came from its soak on a save this order does not allow (save440).
  WO-232's own rows show the growth in the soak's first minutes, before its first fight, and the joiner's private bytes going on to
  26.7 GB while the PC's free memory fell to 0.1 GB: the 19.2 GB working set was the PC's ceiling, not the end of the growth.
- **From an allowed save (save410) the same soak scene on `p42` did not grow:** the joiner's working set 7.95 to 8.06 GB and private
  bytes 11.5 to 11.9 GB over 8 minutes of the crowd and three fight pairs (`p5-m1`); with every WO-232 switch off 7.99 to 8.02 GB
  (`p5-m2`). The host's game: 7.36 to 7.35 GB.
- With nothing growing there was nothing to split, so the two runs planned to split it (the copies' outfits off; the game without the
  mod) were not run; the closing's fair soak measures the game without the mod on the same save (section 8).
- So the growth is not reproduced from an allowed save. Whether it belongs to save440's place or to code changed since 0.67.0 is not
  known; it stays in the known issues as 0.67.0's measurement.

### 6.3 The joiner 22 s behind (item C) [field] [bench]

- **The field's 22 s is the joiner's queue shut while the joiner's game loads the host's world.** The field joiner's queue lag passed
  one second 42 times, all in four bursts (20:11, 20:20, 20:22, 20:24); the first two begin at the host's loads (`MP-W206 the host's
  world epoch is 8 now (load ...)` 20:11:15.759, epoch 9 at 20:20:23), the lag climbs one second a second with nothing consumed, and
  it ends when the new world's first states arrive (20:11:36.979). The link and the pipe were alive the whole time (pipe round trip
  94 ms at 20:11:29). It does not move with the memory: in WO-232's soak, with the joiner's memory growing from 7 to 19 GB, its
  queue lag stayed under 0.1 s.
- **On the bench**, after a long bring (a fade that moves the host far), the joiner's queue is 10 to 15 s behind while its game streams
  the new place (Phase 4's report runs); **in the siege** it was 57.6 s (`p5-s1`) and 53.0 s (`p5-s2`) behind at worst, during the
  battle, while the joiner's game logged the combat-actor refusals above.
- Not fixed: the time went to the siege's crash. It is in the known issues.

## 7. The road ahead (Phase 6) [code]

The runs were cut (the order's cut order: "P6 beyond the start of Necessary Evil"; the order's save for it, save428, is already past
that start). `docs/ROAD-AHEAD-0.67.2.md` is written from the quest data and Phase 4's runs: the debrief at Bergov, the wait at Trosky,
the ride to Semin and Semin's burning, each with who leads it and what the other player sees, and "bench: not yet played" where
nobody has played it with two players. It corrects 0.67.0's page: the burning of Semin comes at the end of the stay there.

## 8. The closing

Every closing run is on one build, `p45` (`ba72289-2612171419`, the pushed code's last commit; the relay and the agent of each run
from it), in two queues one after the other, 06:20 to 10:49 and 10:49 to 14:06. The first closing queue on `p44` (`39aa4bc`) was stopped at 06:00 when its second
report run showed the race of 5.5; its three report runs are kept as `c44-rh1`..`c44-rh3` (one of them is that fix's twin).

### 8.1 The re-checks [bench]

| re-check | run(s) | result |
|---|---|---|
| the report to Bergov led by the host, the listener brought beside the host | `cl-rh1`, `cl-rh2`, `cl-rh3` | placed 1.6 m from the host before the first line in each; every line voiced (5.5) |
| the report led by the joiner | `cl-rj1` | played by the host's world, both decisions the joiner's (`W233-LEAD the leader (player 1) answers row 1 of decision 1/2`), the rewards sent to the joiner's game, the pair 1.6 m apart |
| Necessary Evil after the report, either player | `cl-rh3` (the host), `cl-rj1` (the joiner) | the talk with Ptacek on the way reached the quest's next step on both games (step 2 of 2) |
| the host's torture conversation | `cl-tl1`, `cl-tl2`, twin `cl-tlt` | roles right; gestures each person's own; the prisoner stands on the joiner's screen (5.5) |
| the siege | `cl-f1`, `cl-s1`, `cl-st` | 8.2 |
| joining, talking and trading as each player, dropping items for each other | `cl-p02` (save410, WO-217's set) | **PASS**, 5 of 5 steps: the join (the host's world paused 64.5 s for it), the clock (10.2 and 10.32 game hours), the joiner's talk and trade, the host's, the drops (5 taken, 1 not seen by the bench) |
| the Trosky chain led by the host | `cl-trh2` | **as 0.67.0's**: the host's departure talk, the quest's travel, the forced talk and the report with Bergov's scene on the host; the joiner put beside the host after the travel (moved 1,536 m), heard the forced talk (6 of 6 lines voiced, its decision shown) and the report (19 of 19 voiced, 2 decisions shown), placed at the host at the report's offer (88 m away before it) |
| the Trosky chain led by the joiner | `cl-trj2` | the joiner's departure talk and the quest's travel on both; the forced talk after the travel **played by the host's world with the joiner leading** (`W233-LEAD ... the joiner leads it`), the joiner brought 1,523 m beside the host before its first line; then the chain stood at its first decision: the bench's script answers only options on the talker's own game, and under 0.67.2's rule they show on the host's (after 30 s the host's game let the host answer, as designed; the bench's host does not answer). **Not met on the bench.** A run with the bench answering as the leader (the leader's keys on the options the host's game shows, as in `cl-rj1`) was written and cut for time; the leader's answer through the host's world is what `cl-rj1` measured. |
| the game's dice against an NPC, as the joiner | `cl-dij` | **PASS** as 0.67.0's: the dice talk (three decisions, the joiner's), the game's own fader, the joiner's dice table open for the rest of the run (80 s) |
| a duel set (WO-226's: eight duels, sword and fist, each player challenging half, two late draws, two by a wall) | `p3-cld1` (save428) | every bar the duels can show held: **the same loser on both screens 8 of 8** (all knockouts), **both at ease 3 s and 60 s after every end** (8 of 8), both armed in the sword duels (4 of 4), no swing logged as a blow on someone not hostile (0 of 41), **the lock back within a second after every break**: 4 of 4 late draws (worst 0 ms), 15 of 15 of the game's "no weapon or no enemy" (worst 128 ms). The reader's own verdict is "not met" only because it wants five late draws and an eight-duel set has four. The fist duels' rate, measured only (item 4 cut): 20.8 swings a minute against 13.9 in the bench's fist fight with an NPC |
| the scoreboard against 0.67.0's code, both from save410 | `cl-sc1` (this build) vs `cl-sc0` (0.67.0's build, the new control) | **PASS 12 of 12, as the control's 12 of 12**: the smith's scene, no danger to either player (0 of 94 and 0 of 95 samples; the control 0 of 95 each); the village, one walker, one follow, no danger (0 of 201, 0 of 202; the control 0 of 202, 0 of 203); the tavern, 11 guests at the start (the control 9), the same wait (32 s), no danger. Phase 0's control `c0-on-1` was staged from a save outside the order's list (section 3.3), so the control was run again from save410 |
| the wedding's chain and the rescue | not run | no allowed save stands before them (the order allows save409, save410, save417-428; the chain's saves are older) |
| WO-230's walk-in | not run | the same: its saves are older than save409 |

Two runs are void, the bench's own fault: `cl-trj` and `cl-trh` were started without the test setting the Trosky chain's staging
needs (`staging on the host: None`: Ptacek never went to the stables and the talk was never offered; WO-232's first queue made the
same mistake). The queue was stopped after them and went on with the setting (`cl-trj2`, `cl-trh2`), on the same build.

### 8.2 The siege on the closing's build [bench]

Three runs from save424 (the haste stages the battle): `cl-f1` (900 s, to the end), `cl-s1` (600 s), `cl-st` (600 s, the twin of
`mp_w233_scene_once`). The second run to the end (`f2`) was cut for time.

- **The battle's start: five of five lived** in this order's runs (`p5-s1`, `p5-s2` on `p42`; `cl-f1`, `cl-s1`, `cl-st` on `p45`),
  with `mp_w232_null_target` on (`W232-NT` installed in each) and the joiner's "Combat actor init failed" 10,130 to 28,367 a run (the
  host's: 0). `GHOST-LOOK null_link=whole` in every sample of the five (44 to 52 a run).
- **The gate's scene:** on `p42` both runs closed the joiner's game 0.2-0.4 s after the hold's re-check played the ended scene again
  (6.1). On `p45` the joiner's game lived in all three. In `cl-f1` the scene was held and released as before (08:49:19.478, the 3 s
  bound, `handler_state=2`), and at the moment `p42` crashed the re-check logged `re-check 'nebakovObrana_gateOpen': NOT played again
  4016 ms after the release (handler_state=5, seen in progress since the release=1)` (08:49:23.489). In `cl-s1` and `cl-st` the
  scene came on the host's word and was not held, so no re-check ran.
- **The twin is not a twin:** `cl-st` ran with the switch off (`w233_scene_once=off` in its 35 status lines), but its battle did not
  reach the gate in 600 s; the gate's scene came only with the bench's fallback haste, unheld, so the condition never arose. The
  switch's proof is the pair above: the same moment of the same scene, crashing twice without it and logged and lived with it.
- **The battle's end:** the host's world reached it in `cl-f1` (the god-finger scene queued 08:49:57.560, about 726 s in) and in
  `cl-s1`, and played its last scene at once. **On the joiner's game the last scene waited behind another quest's** in both: the
  prisoners' convoy at Trosky (`vezniNaTroskach_prisonersConvoy_ingame`, the host's next quest, made active on the joiner by the
  host's word 08:49:58.189) was started by the joiner's own quest 104 ms before the host's word for the god-finger scene came
  (08:49:58.263 and 08:49:58.367); the host's game played the convoy after the god finger. In `cl-f1` the joiner's god finger
  began after the convoy and had not ended at the run's end (the cutscene player in progress at position 0 from 08:53:51 to
  08:55:25, its positioning never finished); in `cl-s1` it had not begun. The bench's road check therefore ended both runs with
  its fallback (`forced_end`). Not fixed in this order (a rebuild would have left the closing's re-checks on another build); in the
  known issues.
- **The joiner behind:** the queue's largest lag 4,050 ms (`cl-f1`), 4,265 ms (`cl-s1`), 6,363 ms (`cl-st`); on `p42` 57,620 and
  53,006 ms.

### 8.3 The fair soak [bench]: not passed, not a fair pair

`soakfair-c43`: the soak scene from save410 on this build, the host's game measured with the
joiner's game joined and running on the same PC; then the same scene without the mod (the mod's folder out of both game roots, no
DLL, no agent) with the second game running too. 13:36:58 to 13:48:04 with the mod, 13:55:32 to 14:06:00 without it.

| | first 2 minutes | last 2 minutes | rows | stat stack | FAULT lines |
|---|---|---|---|---|---|
| with the mod (the partner joined) | 57.5 FPS | 46.9 FPS | 24 | 0 | 0 |
| without the mod (the second game running) | 89.2 FPS | 91.8 FPS | 49 | 0 | 0 |

- **Not a fair pair:** every other fairness check passed (both games up in both halves, the joiner at low settings and the host's
  sword away in both, the same throwaway save, no health lost, the real saves unchanged, the mod put back), but the mod's half logged
  24 rows to the other's 49, under the soak's minimum. So no soak record was written; the verdict above is a side verdict, for
  reading only.
- **As measured, it fails each frame-rate test:** the mod's last two minutes 18 % under its first two, and 36 % and 49 % under the
  game without the mod. 0.67.0's soak (another save) measured 25 % under. The cause is not found, and this build was not soaked
  against 0.67.0's code on the same save: whether 0.67.2 is slower than 0.67.0 is not known. **Per the order, the installer is
  the release candidate's (8.4).** It is a blocker for a public release until it is explained.
- Memory in the same halves: the joiner's game 8.02 to 8.07 GB working set with the mod (11.7 to 12.0 GB private), 8.58 GB without
  it; the host's 7.51 to 7.55 GB, and 7.52 to 7.57 GB without the mod.

### 8.4 The installer [bench]

`tools/Build-Installer.ps1 -Version 0.67.2 -ReleaseCandidate` from a clean clone of `ba72289` (the start saves copied in and checked
against the source), signed with the project's key (set for that build's process only). **The release-candidate path**, because the
soak did not pass (8.3); the build says so itself: "not soak-tested: release candidate, not for public release". It was built at
14:07-14:25 after the bench's last run, and the bench was taken down after it (the real saves' hash list MATCH).

| | |
|---|---|
| file | `KingdomComeTogether-Setup-0.67.2-ba72289-2612172208.exe` |
| size | 108,699,717 bytes (103.7 MB) |
| SHA-256 | `aac2bb976583191fc1ac567339ffa2712ce89dfaa58499e897afc59eecb42340` |
| build id | `ba72289-2612172208` |
| official check | **"Official build 0.67.2 (signed by the project's key; every file as signed)"**, 13 files signed |
| the build's gates | the install tests 41/41; the client tests 2,453/2,453, the relay's 231/231, Setup's 77/77; the no-input-tooling gate (1,039 files, 0 hits), the no-screenshot gate (0 hits) and the no-input-capture gate (PASS) over the payload; the relay fault-mode gate 37/37; the live save round trip on the bench (PASS: the weapon drawn before and after a save and reload, the save healthy, 0 stuck fights); the real saves' hash list MATCH after it |
| where | on this PC only: no tag, no GitHub release, no announcement |

The launcher build warns NU1903 (System.Text.Json 10.0.0), as 0.67.0's did; not changed here.

### 8.5 README status for 0.67.2 (for the maintainer to paste)

`README.md` is the maintainer's and was not touched. The block below is WO-232's (section 8 of its findings) with this order's
changes; it replaces the README's release badge line, its "Where it's at" table and the "As of" line, and keeps the Known Issues
and releases links.

The badge (line 11 of the README), once the installer of 8.4 is given out (it is a release candidate, 8.3: the
maintainer's call): in its image address change `v0.67.0` to `v0.67.2`
(`https://img.shields.io/badge/latest%20release-v0.67.2-8a3324?style=flat-square`); its link stays as it is.

The table and the "As of" line under it (the two link lines after them stay as they are):

```markdown
| Works well | Works, but rough | Not yet |
|---|---|---|
| Joining a friend's world with your own character, or a new one | Joining each other's conversations: you listen in, vote on answers and see your partner's picture — camera, blur, who stands where; faces and lips are your own game's | Playing far apart (you are kept within about 650 m) |
| Seeing each other: walking, riding, clothes, weapons | Walking villagers walk on their own feet on the partner's screen, but not always in the same place | Shared chests and shop stock (each player has their own) |
| Villagers sit, eat and sleep on the same seat or bed on both screens | Duels between the two of you: every blow judged at once, with the game's perfect block and riposte; the lock on your partner comes back by itself, and both of you are at ease at the end; a fist duel is still one grab after another | Road encounters matching on both screens |
| Villagers at work hold their tools on both screens: the smith's hammer, the cook's spoon, the weaver's basket | A few works still show with empty hands (a spinner, a scribe, a meal with a spoon), and the smith's tool can lag behind | Stolen marks on shared items |
| Fighting the same enemies: hits, flinches, knockdowns and deaths show for both | An enemy the joiner beats goes down wounded and needs the game's finishing blow, which takes a few seconds to show | The regular (non-Modding-Tools) game |
| Enemies notice and fight both players | Grabs in fights: both of you are held and see it; the strike out of a grab is a plain one for the joiner | Dice against each other at the game's tables (not built) |
| Shared quests: either of you can move a quest forward, a conversation one of you opens is open for the other, and a story place either of you walks into or an objective either of you finishes counts for both | Enemy combos play as the same chain on both screens; a finisher is sometimes a plain blow, and some blows on the joiner are still the host's call | Stretches where the host walks and fights as another character (the joiner sees their cutscenes and conversations only) |
| Looting bodies and dropping items for each other | Story scenes and story conversations play for both, whoever starts them: the host's world plays a story conversation and the one who started it chooses the answers; the other player is brought along and listens from the first line; a black screen of a few seconds can be left at a scene's seams | |
| Sleeping together, one shared clock | Your partner at a craft: the alchemy bench and the anvil show, and your partner's half of a dance; reading and a few others do not | |
| Dice against the game's people, for either of you | The story from the report to Bergov to the siege plays for both; at the siege's end the joiner's last scene can wait behind the next quest's | |
| Crime: the host's guards judge both of you | The joiner's game can close now and then | |
| A horse for each player; trading as the partner | Bows and crossbows: the shot shows, the draw and aim don't | |
| Every build says whether it is official | Carts follow about a metre off; lip sync and voice chat are unpolished | |

<sub>As of release 0.67.2.</sub>

```

### 8.6 The audit: engine calls, threads, ports, hooks [code] [bench]

Every engine call this order added, read in the code from `c9fbe14` (0.67.0's push) to the closing's build; a helper's first reading,
each point below opened again by the main programmer.

- **On the engine's main thread:** every new pipe op goes through the main-thread post (`pipe_server.cpp` `run_sync_bounded` ->
  `main_thread::post`); per-frame work through `post_repeating` (the cutscene hold's tick and its re-check, `dllmain.cpp:291`); no op
  of this order is registered off the main thread. The agent's Lua runs through the console on the game's script thread.
- **One call that may come on a game worker:** the RPG-line hook (`wo200.cpp:2123`) receives dialogue lines from the main thread,
  the dialogue update and the quest workers; on a worker it calls the game's own by-name sequence finder (`:2162`) on a container
  found on the main thread, guarded and read-only, the mutex only tried (`:2133`). **It never ran off the main thread on the bench:**
  `off_main=0 off_main_kept=0` in all 32 runs of Phases 2 and 4, and every `W233-LINE` line logged says `thread=main` (162 of 162).
  Modding Tools build only.
- **The new hook on the dialogue instance's update** (`wo233_dlg.cpp:201`) assumes the engine's thread; its status records the
  caller: `thread=20560` in `p4-nj1`, the main thread of that game (the line hook logged `thread=main` from the same id).
- **Not port-aware, and failing closed** (not armed, nothing patched, nothing called on the retail game): the dialogue hook
  (`wo233_dlg.cpp:270`, needs DialogModule.dll), the RPG-line hook (`wo200.cpp:2203-2214`), the duel's combat start and guard release
  (`motion.cpp:2086`, `:2098`) and the hands' weapon class (`wo224.cpp:1331`). Port-aware: the swing ledger's finder and setter
  (`wo200.cpp:1857-1868`, per-image patterns) and the profile route (`wo189.cpp:441`, `:449`, vftable-checked). So on the retail game
  the duel lock's return, the duel end's ease, the led conversation's input hold and the line route do not arm [code; the retail game
  was not run on the bench].
- **Hook prologues:** none unchecked. Every inline detour compares its expected bytes (`inline_hook.cpp:192-193`) and ends on an
  instruction boundary (`:197-205`); the new dialogue hook's 14 bytes are `hook_prologues.h:152`; the vtable swap checks 18 bytes of
  its target (`wo200.cpp:2217-2222`). The startup fix publishes each original pointer before the patch (`inline_hook.cpp:224`, before
  the loop at `:231`).
- **The closing's four fixes add no engine call:** the twin's one-shot gains a tag argument (the DLL's deferred start, main thread);
  the auto-join gains one argument and the placement takes a given place (Lua, the script thread); the re-check of `mp_w233_scene_once`
  reads the cutscene player's two fields it read before (guarded) and leaves out a call; the offer's wait for the host's new place
  (`Wo203Cam.SettleWanted`/`SettleDone`) is the agent's own, on a pool thread, and reads the position the DLL's poll already has.

### 8.7 The real saves [bench]

The real save folder was only read. Its start list (1,204 files, written 2026-12-15 21:01 from the backup made at 21:00 and verified
byte-equal to the folder; the list's own SHA-256 `b12777b301a355ea3f9a586985636bdba8f96b2c0f64e006db4e118ad65a2b06`) matched
after every run of the order, the last at 14:26 on 2026-12-17, after the installer's bench run: "files 1204 changed 0 gone 0
added 0". That verified backup is kept. Every closing run loaded a copy of save410, save422, save424 or save428 in the bench's
throwaway slot; four earlier runs did not keep to the order's list (3.3).

### 8.8 The gates, the keylogger rule, disk and the pushes [code]

- **The no-input-capture gate** (`tools/Check-NoInputCapture.ps1`, the keylogger rule) at hour 0: its first line "no-input-capture
  gate (WO-203, the keylogger rule) -- 2026-12-15 20:59:17", its last "RESULT: PASS -- nothing checked can read what a person types
  or clicks" (13 binaries with 760 imports, 2,248 scripts). It ran first and last in every gate run of the order and by hand after
  every push; the order's last run of it is after this page's push, so its lines are in the hand-over, not here.
- **The offline gates on the final code** (`g6`, 14:27-14:32 on `ba72289`, the bench free): 105 of 105 exit 0, the no-input-capture
  gate first and last among them; the native build and its tests, the agent's tests 2,453/2,453, the relay's 231/231, Setup's 77/77,
  the Lua suites. The pak the gates rebuild was put back to the committed one after them.
- **The publishing gate** passed over the pending commits before each push.
- **Disk** at the last push: C: 231 GB free, D: 429 GB; this order's research 11 GB (finished bench bundles compressed).
- **The pushes to `origin/main`:**

| when | range | what |
|---|---|---|
| 2026-12-15, before 22:50 | `c9fbe14..fb3c1ee` | the bench's save rule (Phase 0 and 1) |
| 2026-12-16 09:36 | `fb3c1ee..b5bbd1f` | story conversations led by their starter (Phase 2) and their findings |
| 2026-12-16 21:06 | `b5bbd1f..3df215b` | duels that hold (Phase 3) |
| 2026-12-17 03:48 | `3df215b..ebdcd00` | objectives either player finishes, Necessary Evil and the torture marks (Phase 4) |
| 2026-12-17 05:17 | `ebdcd00..39aa4bc` | the siege's gate scene, the listener's place, the siege, memory and lag measured, the road ahead (Phases 4-6) |
| 2026-12-17, the closing | `39aa4bc..` this page's commit | the offer waiting for the host's new place (`ba72289`) and the closing's documents |
