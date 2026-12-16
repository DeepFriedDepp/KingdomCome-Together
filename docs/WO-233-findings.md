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
`mp_w233_mark_odd`, `mp_w233_hide_calm`, `mp_w233_story_host`.

## 0. The schedule as it went

Hour 0 was 20:58 (2026-12-15, Pacific time). Times are the bench PC's clock.

| phase | latest end | what happened |
|---|---|---|
| 0 | 22:28 | the no-input-capture gate at hour 0 (PASS, 20:59); the saves backed up (1,204 files) and listed; the field bundles copied; the control run on `main`'s code 21:10–21:47 (scoreboard PASS, 12 steps); the marks typed again 21:56–22:09 |
| 1 | 00:28 (12-16) | the guard written beside Phase 0; its bars run 21:58–22:03 |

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

The maintainer's rule of 2026-12-15: a story conversation is played by the host's world whoever starts it; the starter decides, his
answers are final, the other follows, and the host's world never takes the decision from him. `mp_w233_story_host` carries it, with
`mp_w233_story_reward`, `mp_w233_story_memory`, `mp_w233_profile_fast`, `mp_w233_host_ff`, `mp_w233_scene_seat`, `mp_w233_talk_tail`
and `mp_w233_seat_host` for what the bench found on the way.

### 3.1 What a joiner's step does now [code]

1. **Item 1.** The joiner's quest step is replayed in the host's world (WO-200), as before. When that replay reaches a forced or
   fader dialogue (the closure meets the dialogue's starter node), the host's world starts it with its own Henry and logs
   `W233-LEAD the host's world plays <dialogue> … the joiner leads`; the joiner's own copy of that dialogue is held at its start and
   dropped, so it never plays twice. The joiner listens to the host's world's dialogue (WO-228's listen), every line voiced on his
   game.
2. **Item 2.** When the host's Henry is moved by the dialogue's own fader (20 m or more), the leader is placed beside him before the
   first line (`V b`), inside the same black screen. Without it the leader stayed 129 m away for a whole report (`p2-rj1`).
3. **Item 3.** The options are drawn on the leader's screen with the game's own timer. The host's confirm and skip are held while the
   leader decides; the host may mark another answer (his screen shows the leader's pick), and his confirm takes the leader's row.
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
- **A harness fault, not the mod's**: in `p2-rj6` the bench voted 40 s late on the first decision (its position read of the joiner
  waited behind the joiner's queue), so the host's world answered after 30 s, as item 3 says it may. That decision is not counted.
