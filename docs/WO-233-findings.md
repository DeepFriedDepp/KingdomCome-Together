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
