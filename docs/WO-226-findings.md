# WO-226 — 0.66.0: the 0.65.6 field fixes, work at a prop, and duels between the two players

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of the 0.65.6 test session, [bench] measured on the bench (two copies
of the game on the maintainer's PC, joined through our relay), [reasoned] an inference, said as one. "Shipped" is the build with
every switch on; "the twin" is the same build with the named switch (or every WO-226 switch: `KCDMP_TEST_W226_OFF=all`) off on both
machines. "Control" is `main` as the work order found it (0.65.6's code). Run names are the bench's own; their logs, frames and
ledgers are in the WO's notes.

Every new mechanism ships on, each with a console switch; `mp_w226_status` lists them with the DLL's own numbers.

| switch | what it is | where it acts |
|---|---|---|
| `mp_w226_seat_object` | fix 4: a copy that holds the object its host NPC's activity names is in its host's posture | joiner |
| `mp_w226_order_dress` | fix 1: a body's clothes reach a joiner at once, and are kept for a copy that is not there yet | both |
| `mp_w226_camp` | fix 1: no order for an object that does not exist in the joiner's game | joiner |
| `mp_w226_sched_quiet` | fix 5: a woken copy's scheduler does not run (no refused request, no log line) | joiner |
| `mp_w226_fight_over` | fix 2: an NPC out of combat mode is told as fighting nobody | host |
| `mp_w226_swing_sight` | fix 3: a swing of a copy no eye can see is not shown and not counted | joiner |
| `mp_w226_lane` | fix 7: the activity lane's slow rows are named in the log | both |
| `mp_w226_fly` | fix 6: the game's debug action map is off in a session (no flight, no overlay keys) | both |
| `mp_w226_kill` | fix 8: local fights are the host's world setting | joiner |
| `mp_w226_horses` | fix 9: a horse the host's game made stands in on the joiner | joiner |
| `mp_w226_work` | Phase 2: a copy works at the object its host NPC works at, or holds its tool | joiner |
| `mp_w226_seat_work` | Phase 2: a seated copy takes up and puts down what its host NPC takes up on the seat (a doze, a meal) | joiner |
| `mp_w226_pduel` | Phase 3: duels between the two players ("Duels between players" in the mod menu) | both, the host's setting |
| `mp_w226_pduel_lock`, `_pb`, `_clinch`, `_calm` | Phase 3's parts (5.3): the opponent lock, the perfect block by time, the one clinch, the watchers' mark | both; the watchers' mark on the host |

## 0. The schedule as it went

Hour 0 = 2026-12-03 21:40.

| phase | planned (hours) | started | ended | result |
|---|---|---|---|---|
| 0 — setup | 0–2 | 21:40 | 22:30 | saves backed up and hashed (1,143 files); the field bundles read; the control scoreboard |
| 1 — the 0.65.6 field fixes | 2–12 | 22:30 | 11:30 (Dec 4) | nine items, results in 3.10; 1 h 50 min over its box, taken from Phase 2's; the last owed runs waited behind the first duel builds |
| 2 — work at a prop | 12–22 | 11:30 (Dec 4) | 16:25 | the bar met (4.4); pushed |
| 3 — duels between the two players | 22–34 | 16:25 | 06:33 (Dec 5) | every bar met (5.5), the town duel on its fourth staging; stopped by the maintainer from 18:57 to 00:02 (section 1); pushed |
| 4 — the dice probe | 34–38 | read and written beside Phases 1–3; the two staged games 06:33–07:28 (Dec 5) | 07:40 | the answer in `docs/WO-226-dice-probe.md`: the game's table takes the partner's figure as the opponent, with named limits; nothing ships; pushed |
| 5 — the re-checks, the pull requests | 38–42 | 07:34 (Dec 5), four hours ahead of its box | 14:55 | the first pair of runs found one regression of Phase 2's rule, fixed the same morning (7.1); every bar read on the build with the fix (7.2–7.5); the pull requests not merged at hour 38; pushed |
| 6 — documents, gates, push | 42–48 | 14:55 (Dec 5) | about 15:40 (hour 42) | `VERSION` 0.66.0, the gates on the final tree, pushed; **no installer** (the maintainer's instruction, section 1) |

**What was cut.** The installer, its signing and the official check on it: by the maintainer's instruction (section 8). The
copies' lying at a road camp's bed (item 1) and local fights on by default (item 8) are written misses, not cuts (3.10). The
pull requests' measurements were not due: none was merged (7.4). Nothing else of the order was left out; the pause took about
five hours of Phase 3's box and Phase 1 ran 1 h 50 min over, both made up by Phase 4's reading having been done beside the
earlier phases.

## 1. Conduct

- **The field bundles.** The order names the three log bundles of the 0.65.6 test session as in the WO's notes; they were on the
  maintainer's desktop instead. They were copied (not moved) into the notes and unpacked there. They hold testers' handles and
  addresses: nothing of them is quoted here beyond counts, clock times and the game's own NPC names.
- **The bench's save list.** The rig refused to start a copy at 21:44: its own list of the real saves' hashes did not know seven
  saves the maintainer had made in the 0.65.6 session. The list was refreshed from this work order's verified start list (no file
  changed, none gone); every run since ends with "real saves hash list: MATCH".
- **Bench staging, said as such.** (a) The kill scene lowers an enemy's health to 25 at the start of its round and holds the camp's
  other bandits still; the killing blows are the joiner's own. (b) The work scenes put the joiner's player beside a workplace with
  his weapon away and crime sharing off: with a drawn weapon on private ground the host's game stopped him for trespass and the
  smith left his anvil to confront him (two runs lost to that). (c) The duel scenes give the challenge and the answer through the
  same script functions the menu action and the prompt call, and lower the loser's health before the challenge.
- **A bad build, caught on the bench.** Build p1d added a hands read (the game's item manager) to the per-body probe row; the
  joiner's main thread hung at the first sample after a join's load. Taken out the same hour (p1e); the read is kept to the points
  WO-143 already uses. It never left the bench.
- **The pause.** The maintainer stopped the work at 18:57 on Dec 4, in the middle of Phase 3, and let it go on at 00:02 on
  Dec 5. A run in flight was ended and is void. The order's clock was kept as written (hour 42 = 15:40 on Dec 5), so about five
  hours of Phase 3's box went to the pause.
- **The save list, a second time.** After the pause the rig refused to start again: 19 saves were gone from the real save folder
  and 19 new ones were there. They are the maintainer's own play during the pause (written 21:01–23:26 while the bench was
  stopped); the 19 gone are the oldest files of that playline, rotated out by the game's own cap, and all of them are in this work
  order's first backup. No file was changed. A second verified backup and a new list were made; the first of each is kept.
- **No installer.** The maintainer's instruction during the pause: no installer is built when this work order finishes. Phase 6's
  installer step was not run.
- **Bench staging that failed, said as such.** The duel in a town took four tries to stage: the first stood the two in an inn's
  yard (the joiner's trespass on private ground was counted), the second took a guard 1.5 km away, the third stood the host 3 m
  from a guard with the bench save's weapon already drawn — the guard called for his arrest and attacked before the duel had
  begun (the game's own law on drawn weapons). The fourth keeps weapons away until the duel runs (5.5).
- **A change after the first re-checks.** Phase 5's first two scoreboard runs showed a spinner and a scribe standing where 0.65.6
  sat them: Phase 2's order for a seated work, when the work is named before the copy sits (7.1). It was changed that morning
  (hour 35.5, before the hour-42 line), the re-checks were run again on the build with the change, and the two earlier runs are
  kept in the tables marked "before the last change".
- **Op numbers.** The first build registered WO-226's pipe ops on numbers a contributor's duel ops already hold; the switch word
  never reached the DLL in that build (run p1a-on). Moved to 248–251, and a failed registration now says so in the log.

## 2. Phase 0 — the control

One scoreboard run of `main` as found (ctl0): place 91.9 %, thing 80.3 %, step 1.00, slide 14, pulls 0.24, flips 0.005 per
body-minute, lane99 762 ms, cost95 10.9 ms; seated or lying bodies in place 99.4 %, on the same object 97.5 % (2,780 samples);
sit-downs within 3 s 18 of 20; host 48 fps (lowest minute 26), joiner 77 (50) [bench]. The numbers the field fixes are measured
against, same run [bench]:

| what | control |
|---|---|
| seat orders given again | 77 of 196 woken (39.3 %) |
| seat orders given up | 19 (9.7 %) |
| leaks (a copy acting on its own decision) | 0 |
| behaviour-tree errors in the joiner's game log, 14 minutes | 5,908 "Can't request change in NPC state" + 1,372 "Can't start NPC state change" |

## 3. Phase 1 — the 0.65.6 field fixes

Each item: what the field logs and the control show, the cause, the fix and its switch. The results against the order's bars are
in 3.10.

### 3.1 The dice camp (`mp_w226_order_dress`, `mp_w226_camp`)

Two different things were marked as "the dice camp".

**The naked dicer and the late clothes.** The host sent a body's worn set once — when it changed or when the body entered the host's
stream — reading ten bodies a second round-robin over every streamed body [code]. On the control a copy was dressed a median 10 s
after it was bound, 87 s at the 90th percentile, 255 s at worst (38 of 58 over 5 s) [bench]. Three more holes [code, field]: the
joiner dropped a set whose copy "is not here yet" and never looked again; a second joiner got nothing for bodies the first had been
sent; and a dress request that did not execute was never retried while the copy carried out a seat order (the tester's naked dicer:
the request read "exec 0", the copy was seated 0.6 s later, and the dress check is skipped for an ordered copy). In the second
join of the session 51 sets arrived in the tavern's first 30 s and 8 copies were dressed [field].
*Fix:* the host reads new bodies first (33 a second while any are new) and sends every body's set again 5 s and 30 s after a join is
complete; the joiner keeps every set, looks every 3 s for a copy that was not there, re-checks two kept sets a second and dresses
again a copy that no longer wears the host's set (twice per set at most: one item a copy cannot put on is left alone).

**The camp by the road.** The camp's five people are stand-ins on the joiner (the random event that makes the camp runs only in the
host's game), so the camp's objects — its bed, its dice table, its fireplace — do not exist in the joiner's game [field]. 0.65.6 woke
the copy for an order at an object that is not there, waited 8 s, gave up, and did it again every 6–48 s; the copy stood for 718 s
while the host's NPC lay [field].
*Fix:* no order is given for an object that is not in this game (one log line per object); such a copy is shown by the host's own
animation, as before WO-225.
*Not fixed:* lying or sitting at an object only the host's game has. The game's lying loop needs the bed; without it the copy plays
the host's animation rows with no bed under it. An object stand-in (the host's class and place, an alias for its id) would be the
cure; it was not built.

The "too many actions" lines of that camp are the game's own: the queue holds the engine's aim and look actions of an NPC with a
bow in an NPC-against-NPC fight, and the host's own NPC logs more of them (61, and 307 for the bandit leader) than its copy (29)
[field]. No fix.

### 3.2 A copy fighting the joiner aimed at him (`mp_w226_fight_over`)

The field's 90.9 % has exactly two wrong spells: one of 0.1 s, and one of 34.3 s that is all of the missing 9 % [field]. In that
one a fist fight ended: the host's NPC played its defeat for half a second and stood up, out of combat mode, but its row went on
naming the joiner's figure as its opponent — so the measure counted "the host's NPC fights you" for a body no longer fighting — and
the copy played its own defeat 7 s late, lost its bind, and lay as dead for 34 s while the host's NPC stood.
*Fix:* an NPC out of combat mode for 1 s is told as fighting nobody (host), and the copy gets up when its host NPC's fight with this
player is over.

### 3.3 The host's attacks on the joiner's screen (`mp_w226_swing_sight`)

The missing 17 % (18 of 109 swings not shown animated), named [field]: 13 in one 16-second stretch of caravan guards against bandits
whose copies stood about 215 m from the joiner; 2 at 276 m; 1 at 123 m; 1 by a host NPC that was dead at that moment; and one real
miss at 2 m (a fist fight with the joiner). So 16 of 18 were swings of copies 120–280 m away, where the engine does not animate a
body and nobody can see it.
*Fix:* a swing of a copy no eye can see is neither played nor counted; a dead body's swing is counted apart.

### 3.4 Seat churn (`mp_w226_seat_object`)

"The order again" had three causes [field, bench, code]:

- **Our own watchdog against our own order.** WO-210's posture watchdog released a copy seated by the order whenever the host's
  body played a fragment whose family is not "sitting" — eating is "working", a variation is "standing" — and the carry-out rule
  then ordered the seat again: four orders, a give-up, a cooldown, again. One mechanism went by the host's *object*, the other by
  the animation's *family*. The field's 247 re-orders are 14 village copies caught in exactly that loop.
  *Fix:* a copy whose own NPC state holds the object its host's activity names is in its host's posture.
- **The host's NPC really gets up.** Its stand-up reached the copy before the activity line changed; the rule read "seat loop
  ended" and gave the seat order again, 0.3 s before "stood up". *Fix:* a host body that is leaving (or already idle, or more than
  3.5 m from the seat) gets the stand-up order at once.
- **The engine cannot reach the ordered state.** Its own "couldn't reach the loaded state" line (153 in one scoreboard run), after
  which it clears the copy's posture and the copy stands. Named cases: a bench with two places is one entity — the order named the
  entity's first place while the copy's own brain had sat on the other (*fix:* at "seated", the order's state takes the place the
  copy took); a seat with a bowl or tankard in the hand; and the seated works (plucking a hen, weaving a basket), which are Phase
  2's subject.

A copy the rule gives up on was tried again after 6, 12, 24, 48 s for ever, standing at its seat between tries. *Fix:* it is given
up once per sitting and left to the host's own animation, and a placement held back by the two-second guard after a release is made
when the guard ends (it used to wait for a "next line" that never came: a copy stood 3.5 minutes while its host NPC sat).

### 3.5 The scheduler (`mp_w226_sched_quiet`)

The error line is the behaviour-tree node's own: it is written whenever a state-change request is refused, and the refusal was
ours — the carry-out gate refusing a woken copy's own schedule, 20,813 times in the field session [field, binary]. There is no
quiet refusal at that point in the game's code. *Fix:* the copy's scheduler is stopped one step earlier, at its own update
(`C_SchedulerSubbrain::Update`): for a woken copy it answers "done", so nothing asks and nothing is logged. Which scheduler belongs
to which NPC is confirmed at run time from the first refused requests; the gate's prologue is checked byte for byte before it goes
in and it fails closed.

### 3.6 Debug flight and overlays (`mp_w226_fly`)

Nothing of ours draws or flies. Under the developer mode a co-op session needs, the game's own "debug" action map is live: its
keys toggle flight, god mode and the AI and physics overlays [binary: the game's default action profile]. At every reset line in
the field the player really flew (10–80 m/s, climbing), never while riding and never at a swing; the lines come in bursts a second
apart — a key pressed again after each reset — and two long ones four a second (a key held) [field]. So flight was a key press,
and the mod's reset fought it, one line per press: 281 lines on the host, 357 on the joiner.
*Fix:* in a session, with `mp_allow_fly` off, the game's debug action map is turned off the game's own way, which takes the
overlay keys with it; the reset stays as the fallback and logs at most once per load.

### 3.7 Joiner queue spikes (`mp_w226_lane`)

The number in the field briefing is the age of the frame the activity lane is working on, not a queue length: 32 of 2,358 samples
at or over 1 s, 18 of them in the join's first 2.5 minutes [field]. The new lane line names every slow row [bench]: each is one
pipe request waiting for the game's main thread (the seat order's apply, or the hands request), 1.0–2.3 s, several bodies ending in
the same millisecond — at the join's load and at each jump of the game's clock or place. That is the game's own hitch: its main
thread does not serve the pipe during it, and our console calls cost 0 ms in those rows. Nothing in the lane itself was found to
shorten; what ships is the measure.

### 3.8 The joiner's killing blow (`mp_w226_kill`) and local fights

In the field session's host log 64 of the joiner's blows were judged; three killed, all before the session; inside the session
none of his blows was a killing one [field]. Nothing refused a kill: he did not land one.

Local fights (`mp_w225_duel`) had a fault of their own: in 0.65.6 each game read its *own* switch. A host who turned local fights
on changed nothing in his partner's game [code; bench: the host's switch word with the bit, the joiner's without, no local fight in
ten rounds]. *Fix:* local fights are the host's world setting, told to the joiner with the duel setting, with a mod menu item on
the Gameplay page ("Local fights"), locked on the joiner.

### 3.9 "Missing horses" and "odd"

**Missing horses** [field, code]: the mod never made a stand-in for a horse ("both worlds have the host's horses", WO-136). That is
false for a caravan the host's game spawned: the host streamed eleven caravan horses, the joiner's own game had four of them.
*Fix (`mp_w226_horses`):* a horse the host's game made stands in on the joiner with its own soul; the stand-in cap goes from 12 to
24. Bench: a horse only the host's game has is seen by the joiner at the host's place [bench].

**"Odd"** [field]: at the marked second the joiner was flying — from 10 m to 144 m up within the minute before, 17 fly resets in
the 50 s before, landing in a village 20 s later, where 26 copies bound as he arrived. No fight, death, dialogue or error burst at
that moment. Most likely what he saw was the reset fighting his flight (3.6) or the village's copies appearing as he landed; which
of the two is not proven.

### 3.10 Results against the bars

The control is 0.65.6 on the same bench and scene (section 2). "Final" is the build with every WO-226 switch on.

| # | Item | Bar | Control | Final build | Met |
|---|---|---|---|---|---|
| 1 | Clothes | dressed slot for slot | a copy dressed a median 10 s after it was bound, 255 s at worst | 3,207 checks of a copy against its host NPC's worn set, 4 differences, each dressed again | see below |
| 1 | The camp's activity | missing < 5 s | a copy stood 718 s while its host NPC lay (field) | no order at an object the joiner's game does not have; the lying itself is not shown | **no** |
| 2 | A copy fighting the joiner aimed at him | ≥ 98 % | 90.9 % (field) | 98.8 % (10,447 of 10,573 samples in a 19-minute run of ten fights; 12.3 s wrong in 11 spells) | yes |
| 3 | The host's attacks animated on the joiner's screen | ≥ 95 % | 83 % (field) | 98 of 98 swings at 40–173 m | yes |
| 4 | Seat orders given again | < 10 % | 39.3 % | 5.8 % (11 of 190) | yes |
| 4 | Give-ups | < 2 % | 9.7 % | 0.5 % (1 of 190) | yes |
| 4 | Leaks (a copy's own decision getting through) | 0 | 0 | 0 | yes |
| 5 | Scheduler errors in the joiner's log | 0 | 5,908 + 1,372 in 14 minutes | 0 + 0 | yes |
| 5 | Frame cost of the mod (95th percentile, host) | before / after | 10.9 ms | 10.0 ms (joiner 4.0 ms) | — |
| 6 | Flight reset lines | at most one per load | 281 and 357 in the field session | 0 in every bench run; the game's debug keys are off in a session | yes |
| 7 | Joiner queue over 1 s | < 0.2 % of the time | tavern 0 % | main queue 0 %; activity lane smithy 0.57 %, village 0 %, tavern 0.34 %, brawl 3.7 % | main queue yes; activity lane **no** |
| 7 | Joiner queue, worst | < 1.5 s | tavern 0.92 s | 1.41 s (smithy), 1.17 s (tavern), 1.25 s (brawl) | yes |
| 8 | Ten enemies killed by the joiner alone, local fights off | 10 of 10 dead on both screens, lying, lootable | — | 10 of 10 dead on both and 9 of 10 again on the last build (below) | yes, with one bench miss |
| 8 | The same with local fights on | 10 of 10 | — | 9 of 10; aimed at the joiner 67 % | **no** |
| 9 | A horse only the host's game has | seen by the joiner | not shown | shown at the host's place | yes |

**Item 1.** The time from a copy's appearing to its being dressed could not be measured in the bench's scenes: each of them sets the
clock first, which changes every outfit, and the outfit lines then are those changes. What the final build's own counters say in
the scoreboard run: 104 worn sets kept, none dropped for a copy that was not there yet; 3,207 re-checks of a kept set against what the copy wears, 4 of them found a difference and dressed the copy again; no copy was seen with nothing on. The camp by the road is a random event of the host's game; the bench has none, so the camp fix
(no order for an object that is not there) is checked by its code path only, and the lying at the camp's bed stays unshown — the
written miss of item 1.

**Item 4.** In the last scoreboard run 190 copies were woken for an order; 11 orders were given again (5.8 %), one copy was given up (0.5 %), no own decision of a copy got through. All 11 are a seated copy whose seat loop ended under its frozen brain while its host NPC still sat: 3 were seated again within 5 s, 8 followed their host NPC off the seat. The scoreboard's own line for the run: place 96.8 % within 0.5 m (control 91.9 %), the same activity 73.8 % (control 80.3 %), pulls 0.14 per body-minute (0.24). The lower "same activity" is three things of that run: two guests dozing at their seats whose copies sat without the doze (755 samples; Phase 2's subject), the cook (276), and a town guard that came for the bench's wanted player and fought the joiner through the tavern window.

**Item 7.** The bar is met by the agent's main queue everywhere (brawl: 82 samples, none over 1 s, worst 80 ms). The activity lane —
the number the field briefing shows — is over 1 s in one sample of 175 at the smithy (1.41 s) and one of 290 in the tavern (1.17 s), none of 352 in the village, and in the brawl in 3 of 82 samples (1.01, 1.01 and 1.25 s; worst
1.25 s). Each of those is one pipe request waiting for the game's own main thread (3.7); the lane itself was not made faster.

**Item 8, local fights off.** Two runs of ten rounds. The first: 10 of 10 dead on both screens; 1 died standing from a blow, 9 went
down first and were finished with the game's own finishing prompt on the joiner's screen (the host's world performs it, 4.5–5 s).
The second, on the last build: 9 of 9 dead on both, lying on both, loot offered at the first look; in the tenth round the bench's
swings landed one blow and nothing was killed. An enemy at a quarter of its health is dropped wounded by the game's own rule and
needs the finishing — that is the game, not the mod; the host's log reads `knockdown=yes dead=no` for those blows. Nothing between a
joiner's blow and the death was found to refuse it.

**Item 8, local fights on.** Until this build each game read its own switch, so a host who turned local fights on changed nothing
for his partner; they are now the host's world setting (3.8) and the joiner's game follows it [bench: the joiner's own engine judged
his blows — hit 10, perfect block 8, blocked 5]. Ten rounds: 9 dead on both screens (4 by a standing blow, 5 finished while down).
In the tenth the enemy went down, the host refused the finishing three times as "too far, 5.3 m", and the enemy got up again. Over
the whole run a copy fighting the joiner was aimed at him 67.0 % of the time (off: 98.8 %).
**Decision: local fights stay off by default**, as in 0.65.6. What ships is the host setting and its mod-menu item ("Local fights",
Gameplay page, locked on the joiner).

Bench staging and its artifacts, said as such: in one "on" round the dead body read as "not lying" on the joiner's screen because
the scene's own loot look had picked it up (the frame shows the carry prompt).

## 4. Phase 2 — work at a prop (`mp_w226_work`)

### 4.1 What 0.65.6 does, measured

A copy never asked the game's planner for work: the carry-out rule ordered seats and beds only, and a copy's work showed only where
the host's animation row could be played on it [code]. On the control build [bench]: the smith's heating and forging loops were
shown with empty hands (the host's smith holds the sword blank and the hammer); a seated basket weaver was ordered "the seat alone",
never sat, and stood idle; a cook stood idle while the host's cooked. In the field session the refused rows by kind were lying 68,
cooking 19, basket weaving 18, eating 12, sitting down 8 [field].

### 4.2 What the game's planner takes from a copy, and what it does not

The rule was built by asking the planner, on the bench, one question at a time (eight probe runs). What it answered [bench, binary]:

- **A seated work** (weaving a basket, plucking a hen, spinning): the full order — the seat, the work, the tool named in the hand —
  given once from standing is carried out. The tool is a real item in the hand, not part of the animation: without it the copy
  sits and weaves with empty hands.
- **A standing work that is not aligned to its object** (sweeping): the same order is carried out; the broom comes with it once the
  copy owns one.
- **A work aligned to a place at its object** (the forge, the hearth, the chopping block, the fence, the saw, the debarking
  trestle): the planner refuses, every way it was asked — "can't find a path from actions". Ruled out one by one: the tool not yet
  owned; the tool named by item or (as the game's own behaviour node asks) by its class with the work's hand items left open; the
  workplace's own world tool in place of a temporary one; the path-reachability test turned off; the object's availability (it
  reads "not available" on the host too); the save's leftover state on the copy; the object use alone with no hand at all; the
  game's own request call instead of the load path. The request call also turned out to reset the search state inside the call
  (the required state's own reset runs before the search restarts), so a "plain request" always asked for the body's base state —
  and an order written after the call is accepted and then leaves the copy with no work and its tool put away.
  What gates the way into an aligned work for a body whose own behaviour tree is not running was not found in the time given
  (WO-220 had found the same wall from the other side: the way into an object use is offered only while the body's own tree for
  that object runs).

### 4.3 The rule as built

For a copy whose host NPC works at an object, with every own decision blocked as for a seat:

1. **Seated and unaligned works:** the copy is woken, owns its tools first, gets one full order (that object, that work, its tools
   in hand), is frozen again when its hands and its work are the host's, and is re-checked each second while frozen.
2. **Aligned works:** the work itself is shown by the host's own animation through the stream (as in 0.65.6), and the copy takes
   its host NPC's *tool* by its own planner — an item of the class the host's NPC holds. Two full orders without the work, or a
   work two bodies already failed, go straight to the tools alone.
3. A work at an object that does not exist in the joiner's game is never ordered (3.1).

The copy's own NPC state does not hold an aligned work. That is the written miss of this phase: the forge and the hearth are
"the right animation with the right tool", not "the engine's own work at that object".

Two traps worth keeping [bench]: the workplaces' tools are the workplace's own world items, and the same items carry different ids
in the two games (matched by class and place, never by id); and a joiner's figure standing on private ground with a drawn weapon
makes the host's smith leave his anvil to confront it — two probe runs measured a crime scene, not a workplace (the work scenes now
put the weapon away and turn crime sharing off; said as staging in section 1).

Three causes found on the way to the bar, each named from the bench's own lines [bench, code]:

- **The smith's hammer never arrived.** The host's word for an NPC's hands was refused for every copy the animation owner holds —
  a rule written in WO-208 for the bench's one probe copy; since every copy near a player is the owner's, a copy kept the tools it
  held when it was first taken and nothing after (one three-minute run: 100 hand words refused, the smith's hands taken twice at
  the bind and never again). With `mp_w226_work` on the hands are taken for the owner's copies too.
- **The cook stood idle.** The owner tells a standing idle from a posture by the fragment's number, and the number that is the
  standing idle in the men's animation table is "Cooking" in the women's. Her cooking was installed as a standing idle, under the
  copy's own idle, and never started (installed eight times in a run, shown never). The idle is now told by its name in the body's
  own table. A third loop of that kind (a housekeeper at the spindle) is still not shown: written as a miss.
- **A tool order inside a transition moved the copy off its place.** An order wakes the brain for about a second. Given while the
  host's smith walked from the anvil to the fire, it cut the copy's own walk short: the copy heated 2.4 m from the fire for the
  rest of the loop (place 12 % in that run, 97–100 % without the orders), and nothing brought it back — a held body is left alone
  until it is 4 m off. Now a tool order waits for the host's loop (at most 8 s), and a working copy more than 0.35 m from its host
  NPC's place for 1.5 s is taken there by the position writer.

### 4.4 Results against the bar

The bar: at five workplaces by day — the same object and the same work within 5 s on at least 90 % of samples, the right prop in
hand on at least 90 %, leaks 0. Measured on the build this phase pushes, in two runs (one from 10:00, one from 13:00 — the weavers
sit down to their baskets after midday), one sample a second for 75 s a place, the host's game and the joiner's read side by side
[bench]:

| Workplace | Run | Samples | Same work | Same place (0.5 m) | Right prop | Shown by |
|---|---|---|---|---|---|---|
| Forge (the smith: forging, heating) | 10:00 | 70 | 100 % | 81 % | 88 % | the host's animation, the tool by order |
| Forge | 13:00 | 70 | 90 % | 83 % | 77 % | the same |
| Kitchen (a cook at the hearth) | 10:00 | 71 | 100 % | 100 % | 100 % | the host's animation, the tool by order |
| Basket weaver | 13:00 | 71 | 100 % | 100 % | 100 % | the copy's own work, ordered |
| A second basket weaver | 13:00 | 71 | 100 % | 100 % | 100 % | the copy's own work, ordered |
| Sweeper | 10:00 | 73 | 100 % | 100 % | 100 % | the copy's own work, ordered |
| Sweeper | 13:00 | 71 | 100 % | 100 % | 100 % | the host's animation, the broom by order |
| Fence repair (hammer) | 10:00 | 70 | 100 % | 100 % | 100 % | the host's animation, the tool by order |
| **All, 10:00** | | 284 | **100 %** | 95 % | **98 %** | |
| **All, 13:00** (with five samples at the fence) | | 288 | **98 %** | 96 % | **97 %** | |

Leaks (a copy deciding for itself while awake for an order): **0** in both runs. Empty hands where the host's NPC holds nothing:
20 of 20 samples. **The bar is met** over the five workplaces. One run on the build before it also saw a sawyer (75 samples, 100 %
work and prop) and a second cook (100 %).

The twin (same build, `mp_w226_work off`, the 10:00 list, 359 samples at five workplaces): the right prop in hand on **0 %** of 324
samples, the same work on 37 % (the smith and one sweeper move with the host's animation as before this WO; all three cooks stand
idle, 0 %), no order given. The twin fails the test, as it must.

What is not met, said plainly:

- **The smith's prop is under 90 % on its own (88 %, 77 %).** His tools change in the middle of his walks between the anvil and
  the fire. A tool order inside a walk cuts the walk (above), so the order waits for the loop: the copy carries the hammer to the
  fire and puts it away there, up to 16 s after the host's smith did. The game has no way known to us to change a copy's tool
  without waking it.
- **The smith's place is 81–83 %.** The walk between the anvil and the fire has more than one take, and each game picks its own:
  the copy can walk the long way round while the host's smith walks straight, and arrive up to 2.4 m off. It is taken to the
  right place within about five seconds of the loop's start. Carrying the host's pick of the take in the stream was not built.
- **A housekeeper at the spindle sits with empty hands** (0 % of 75 samples, both builds measured; when her work is named
  before her copy sits, the build of that day left the copy standing — found and changed in Phase 5, section 7.1). The seat is ordered before the
  host's NPC names the work; from the seat the planner refuses the spindle (and a scribe's writing, and a meal with a spoon), and
  the spindle's loop is one of the object loops that play nothing when installed from outside. Such a refusal now costs one try of
  6 s a session instead of three of 14 s at every sitting.
- The copy's own state holds the work only for the seated and unaligned works (4.2); at the forge, the hearth and the fence it is
  the host's animation with the right tool.

A loop's own variation (the animation's pick among its takes, named "…VAR") is counted as the loop: the first runs scored a cook
stirring one take while the host's stirred another as "not the same work" (80 %).

`mp_w226_seat_work` (on, its own switch): a seated copy takes up and puts down what its host NPC takes up on the seat after sitting
down — a doze, the sun — in 1.3–4.2 s awake each time (18 such orders in the three runs read; the refused ones as above).

Frames of every workplace, host and joiner side by side, are in the WO's notes (the forge with the blank in the tongs on both
screens; the weaver on her bench with the basket in her lap on both).

## 5. Phase 3 — duels between the two players (`mp_w226_pduel`)

Not to be mixed up with *local fights* (`mp_w225_duel`, 3.8): those are the joiner's fights with ordinary enemies. This section is
the two players fighting each other.

### 5.1 What a duel is

- **Asked and answered.** Either player challenges the other: the game's own interaction on the partner's figure ("Challenge to a
  duel"), the mod menu (Gameplay page) or `mp_duel`. The mod's own file checks that he may: on foot, his partner's figure within 4 m
  in front of him, no fight, conversation or scene, not wanted. The partner's game shows the prompt the sleep vote uses, for 15 s
  (F11 yes / F12 no, or `mp_duel_yes` / `mp_duel_no`); no answer is a no.
- **The host decides.** A duel runs from the host's "go" to the host's "end". It is the host's setting ("Duels between players" in
  the mod menu); a joiner's game follows it.
- **Nobody dies.** For the duel each player's floor is a knockout where he stands, and it is his *own* game that says he went down or
  yielded — so both screens name the same loser. A duel ends on a knockout or a yield, or is called off with no loser: the two more
  than 30 m apart, either in a real fight, a scene or a conversation, a load, the link gone, the host's switch turned off.
- **Nobody else minds.** For the duel both fighters carry the game's own sparring marks (the combat context that guards and
  bystanders do not react to, and the mark that keeps reputation as it is); they come off at the end.
- **Afterwards** both get back the health and stamina they had when it began, the duel's bleeding and injuries are cured, and for
  10 s a blow of one on the other's figure is not passed on (a swing still in flight landed 14 s after a knockout in an early run).
- It works whatever friendly fire is set to: inside a duel the pair's blows count; outside it friendly fire is as set.

### 5.2 Who judges a blow, and why

**The defender's own game judges every swing; the attacker's game shows that verdict.**

Why [bench]: the partner's swing is on the defender's screen a median 0.9 s before it lands (39 blows in the first smoke duels; the
shortest 0.27 s, one punch). So the defender sees the blow coming on his own screen and blocks it there — and only his game knows
whether his block was up, where his body stood and which way he faced at the moment the blow arrived *for him*. Judged on the
attacker's game, a block the defender made in time on his screen would count only if it had also crossed the link in time: every
block would be late by the link's delay. Judged by the host for both, the joiner would be the one who always blocks late. Judged by
the defender, both players fight under the same rule: what you saw is what counted.

How [code]: the attacker's game sends each blow as a claim (weapon, attack, zone, the damage his own game computed). The defender's
game runs the claim through the game's own hit processor against the local player — block, perfect block, armour, stamina and
health are the engine's — and answers with the verdict (hit, blocked, perfect block, broken, missed) and the health it left. The
attacker's game shows the verdict. A claim the defender's engine does not judge within its time is applied once as claimed, so no
blow is lost and none counts twice.

The cost, said plainly: the attacker learns the verdict about a second after his blow landed on his own screen (the claim's way
there is about 60 ms; the verdict's way back was a median 0.95 s on the bench, most of it the wait for the game's own frame).

### 5.3 What had to be built so that it is a fight

Each found on the bench with a duel held open and the game's own keys pressed [bench]:

- **The opponent.** A partner's figure is not hostile, so the game would not lock on to it, chain a combo against it or grab it:
  the swing log read "not hostile here" on every blow and the lock never held. For the duel the game's own "is hostile to" test
  answers yes for the partner's figure (one row in the table the existing detour reads), and the figure's own target is set to the
  local player. From then on the lock holds, combos chain and the two can grab each other (`mp_w226_pduel_lock`).
- **The perfect block.** The engine opens no perfect-block window against a figure (a figure's swing is a played animation: it is
  never in the engine's "striking" state): thirty timed blocks, raised 0.2–1.0 s before the blow, all read "hit". The window is
  therefore given by time on the defender's game: a block raised in the last **0.6 s** before the blow is judged, after at least
  0.5 s without a block, is a perfect block — written to the defender's own perfect-block state for the hit processor's call, so
  the engine does the rest (no damage, the attacker's opening, the riposte) (`mp_w226_pduel_pb`).
- **The clinch.** Left alone, each game started its own clinch with its own player as the leader: two clinches with different
  roles, lasting 50–130 s, and swings at arm's length were hardly judged (1 of 12 and 3 of 12). The rule now: **one clinch, and the
  host's game says when** — its player leads; the joiner's own start is held back and his game starts the same clinch with the
  host's figure leading; after each clinch a pause of 5 s, or two fighters at arm's length would do nothing but grab. When the
  host's game starts none for 2.5 s while the joiner's game asks for one every frame, the joiner's own grab goes through (below).
  A clinch ends when one of them strikes or pushes; the strike is a blow like any other and is judged by the defender's game
  (`mp_w226_pduel_clinch`).
- **A duel ended "conversation" in the middle of a fight.** The game's "is in a dialogue" is true during the player's own shouts,
  grunts and hunger remarks. The duel now asks for a real conversation (the engine's dialogue stand-in exists).
- **A challenge answered "no" by itself.** The same trap at the challenge: a player in the middle of a remark of his own was "in a
  conversation" and his game refused the challenge for him. It asks for a real conversation now.
- **The people around, and the drawn weapons** (`mp_w226_pduel_calm`). The sparring mark hides the *fight* from bystanders, not
  the drawn weapon. In the first town duel staged beside a guard, the guard told the host to put his sword away 30 s into the
  duel, called for his arrest at 62 s and attacked at 104 s; the duel was called off as a real fight and both players died to
  him [bench]. The game has its own per-person mark for this ("ignores the player's drawn weapon" — its arranged fights use the
  world-wide twin of it). While a duel runs, the host's game now puts that mark on everybody within 45 m of the host's player,
  again every few seconds for people walking in, and takes it off exactly those at the duel's end. Only the host's game does
  it: the people's minds run there. The walk over the world's entities costs the host one frame of 7–10 ms each time [bench].
- **"Rob" on the partner's figure.** The game offered its own "Rob" on a partner's figure (at low health, and in a duel); its
  pockets are a copy, so a take would have copied the item. A partner's figure no longer offers it.

### 5.4 The moves, measured in a duel held open

One run on the build before the last two (the clinch rule and the 0.6 s window are in it; the builds after it change only what
happens when a clinch cannot start, and the "Rob" prompt), each player the attacker in turn, the bench pressing the game's own keys
[bench]:

| Move | Host attacking | Joiner attacking |
|---|---|---|
| A chain of swings at 0.9 m | 6 blows judged, 6 the same on both screens | 6 judged, 6 the same |
| Swings from 1.6 m | 6 of 6 judged, the same | 4 of 4 judged, the same |
| A held block | blocked, on both screens | blocked, on both screens |
| The clinch, six walk-ins | 6 clinches, each on both screens at once with matching roles, each ended by a strike judged "hit" on both | the same, 6 of 6 |

All **60 judged blows** of that run read the same verdict on both screens (hit 51, perfect block 9).

**Timed blocks.** The bench raises the defender's block a set time after the attacker's click; the blow arrives about 1.3–1.45 s
after the click. A block that comes up less than 0.6 s before the blow arrives is inside the window:

| Block raised after the click | Host attacking | Joiner attacking |
|---|---|---|
| 0.7 s (too early) | hit, hit, hit | hit, hit, hit |
| 0.9 s | perfect block, hit (one not judged) | perfect block, perfect block (one not judged) |
| 1.1 s | perfect block ×3 | perfect block (two not judged) |
| 1.3 s | perfect block ×2 (one not judged) | hit, hit — the block came up after the blow had arrived |

Where a perfect block was judged, both screens read it, and the riposte that followed was an ordinary swing judged by the other
side. "Not judged" is a swing the attacker's game did not throw, or threw into a clinch.

**The clinch** is on both screens at the same moment with the same roles (the frames show the crossed weapons and the game's
"Push" prompt on both), and it ends on both within a second of the strike or push. It lasts until one of the two acts: the bench's
clinches stood 47–54 s, until its click.

### 5.5 Results against the bars

The bar set (twenty duels: ten for each side to win, swords and fists alternating, the challenge from each side in turn; then the
extras). The twenty and the extras in the open ran four small builds before the shipped one, the link drop three before it, the town duel
and the reload on the one before it, the twin on the shipped one. What those builds add, in order: the "Rob" prompt's removal, the
watchers' mark (5.3), the challenge's conversation test, and the watchers' walk every 5 s instead of 2. The loser's health is set low by the bench before each duel so that three or
four blows end it; the winner's blows are the game's own swings, the loser blocks some of them [bench].

| Bar | Wanted | Measured | Met |
|---|---|---|---|
| Duels ended by a knockout, the same winner on both screens | 20 of 20 | **20 of 20** (and a 21st with friendly fire off) | yes |
| Started within 3 s of "yes" | 20 of 20 | 25 of 25 starts: 63–422 ms after the answer reached the agent (median 110 ms); 2.1–2.5 s after the bench sent the answer | yes |
| The same verdict on both screens, per swing | ≥ 98 % | **76 of 76** (hit 68, blocked 8); 85 of 85 in the run on the build before | yes |
| Damage once | 100 % | 76 of 76 judged once by the defender's engine; none applied as a claim, none twice | yes |
| A block held in time counts | ≥ 95 % | 8 of 8 (and 8 of 8 in the run before) | yes |
| Deaths | 0 | 0 | yes |
| Crimes, reputation, NPCs joining | 0 | 0 crimes, nobody wanted, no NPC fighting at any sample, in the twenty and every extra in the open; in the town duel: no crime line, nobody wanted, 0 of 11 people fighting, no arrest call | yes |
| Health as before | 20 of 20 | 21 of 21 knockout duels, and after every extra; both back at their health and stamina 6.7–7.8 s after the end | yes |
| Two yields | the yielder loses on both screens | 2 of 2 | yes |
| One walk-away | called off, no loser | called off "apart" on both, no loser | yes |
| One NPC attack mid-duel | called off | called off "fight" on both, no loser, 17 s after the start | yes |
| One with friendly fire off | a duel all the same | knockout, 4 blows judged, the same on both | yes |
| One in a town square with guards | no crime, nobody joins | a duel of 135 s with swords, 6 m from a town guard and among 11 people: knockout, the same loser on both screens, 4 blows judged the same, no crime, nobody wanted, nobody fighting, both back at their health. **Before the watchers' mark the same duel failed** (5.3). Again on the shipped build (the walk every 5 s): the same duel, 120 s, knockout, no crime, nobody wanted, nobody fighting | yes, on the fourth staging |
| One link drop | called off, both healthy | the link cut in a running duel: both games called it off ("link", no loser), both at the health they had | yes |
| A host save and reload after | both there and healthy | the host saved after the town duel and loaded that save: both there, healthy, nobody wanted; a duel after the load began 156 ms after the "yes" and ended by a yield, the same loser on both screens (twice, on two builds) | yes |
| No crash | 0 | 0 in every duel run | yes |
| The twin (`mp_w226_pduel off`) fails | must fail | the partner's figure offers no challenge on either screen, the console's challenge reaches nobody: 0 of 2 duels began | yes (it fails) |

**On the shipped build**, a last short set (a sword duel, a fist duel, the town duel): 3 of 3 started inside 3 s and named the same
winner, 11 of 11 blows read the same verdict, no death, no crime, both at their health after each [bench].

Time from a blow landing on the attacker's screen to the claim's arrival on the defender's: median 47 ms (90th percentile 63 ms).
The verdict back on the attacker's screen: median 0.97 s after that (90th percentile 1.05 s, worst 1.5 s).

Frames in the WO's notes: the challenge prompt on the challenged player's screen ("Your partner challenges you to a duel.
Accept?", F11 yes / F12 no, with its countdown); a clinch on both screens; the knockout's end on both ("You won the duel." /
"You lost the duel."; the loser's own screen is black for the moment he is down, the game's own knockout).

### 5.6 What is not right, said plainly

- **One duel in the run before the last builds got stuck** (a fist duel, the two standing 0.6 m apart): the host's game began a
  clinch one second into the duel, the joiner's engine refused to start the same clinch six times in 0.6 s, the host's game was
  told and ended its own — and from then on neither engine started a clinch again (the host's own engine refused its own start
  12,000 times in 150 s, both bodies in guard at arm's length), while the joiner's clicks did nothing at all: at that distance
  the engine turns his attack into a clinch start, and that start was the one our rule holds back. No blow in 150 s. Two changes
  went in: "could not start it" is told only after three of the partner's tries in a row failed (about 3 s), and when the host's
  game starts no clinch for 2.5 s while the joiner's game asks for one every frame, the joiner's own grab goes through (the host's
  game mirrors it with his figure leading; where its engine will not, the joiner keeps his). **In the twenty duels on the build
  with these changes the stuck state did not come back — and so the second change was not exercised there. It ran once in
  Phase 5's moves run (7.3): the joiner's grab went through, and the host's screen showed that clinch 17 s late.** Why
  the engine refuses a clinch between two bodies in that state is not found.
- **Fists at arm's length are one clinch after another.** At 0.6 m the game grabs by itself; every "punch" of the bench's fist
  duels was a strike out of a clinch. A fist fight between two players will feel like a wrestling match with pauses.
- **The two bodies are not pushed around by each other.** Each player stands where his own game has him; in a clinch the partner
  can look a step or two away, and the loser's half of a clinch strike is not played on his figure on the winner's screen (the
  game's paired animation needs a body of its own kind as the victim).
- **A clinch does not end by itself.** Against an ordinary enemy the enemy acts within a second or two; a partner who does nothing
  holds the clinch until one of the two strikes or pushes.
- **The attacker sees the verdict about a second late** (5.2): his blow lands on his screen, and the partner's flinch, block
  or perfect-block answer follows a second after.
- **The perfect block is a time rule, not the game's own window**: it has no cue of its own on the screen, and the window (0.6 s)
  is not the one the game opens against an NPC.
- **A riposte after a perfect block is an ordinary swing**, judged like any other.
- **The walk for the watchers' mark costs the host a frame.** 7–10 ms on the bench each time (37,000 entities in a town); it was
  every 2 s in the measured build and is every 5 s in the shipped one. Only while a duel runs, only on the host.
- **After a duel in a town, the law is back.** The mark comes off at the duel's end: a guard who sees a drawn weapon then says
  so, as the game does. Put the weapons away.
- **Bench notes.** The duel after the host's reload was not started by the bench in two earlier runs (its answer came 25 s late;
  its place was wrong) and ran in the last two. After the last one the bench's own read-back of the joiner's health did not
  answer; both games' end lines read the health each had at the start.

## 6. Phase 4 — the dice probe

A probe: it measures, nothing ships. The whole of it is `docs/WO-226-dice-probe.md`. In short:

- **Can the game's own dice table seat the second player in place of the NPC opponent? Yes, with named limits.** The start call
  takes the partner's figure as the opponent: on the bench the game's own dice game came up on the host with the figure in the
  opponent's seat — the dice-choice page, the model with two players, the first throw, the host's turn with the game's own board and
  prompts [bench]. The opponent's choices are made by one replaceable object, and each choice is a call the game exposes [binary,
  docs].
- **What the game does not give:** one game for two people. The minigame lives in the game of the player who sat down; the
  partner's game shows nothing of it (and the host's figure does not take the seated dice pose there); the wager is paid by the
  table's own behaviour tree from the NPC's purse, which a figure does not have. A two-player game is two minigames kept in step by
  messages, with the host's table as the truth.
- **Not shown on the bench:** the effect of the throw and score calls (accepted, effect not seen), the opponent's seat taking its
  own turn with a figure in it, and whether the figure's body sits. There is no script call to stop a game in this build; ending one
  from outside is an engine call.
- **Size:** two to three work orders for a game at the game's own table; four or more for a table of the mod's own.


## 7. Phase 5 — the re-checks, and the pull requests

### 7.1 What the first pair of runs found, and the last change [bench]

The re-checks began on the build Phase 3 and Phase 4 were pushed from. Its first two scoreboard runs read the seated and lying
bodies on the host's own object **94.5 % and 95.0 %** of the time, under the control's 97.5 %. One body carried each shortfall: a
housekeeper at her spindle in the first run (0 % of 204 samples; 62 % in the control), the scribe at his desk in the second (0 % of
105). Both **stood** at their seat for the whole sitting where 0.65.6 sat them down with empty hands.

Cause: Phase 2's order for a work done sitting is one order — the seat, the work and its tools. The joiner's game refuses the
spindle and the scribe's writing with their seat (section 4.4); when the host's person had named the work **before** the copy sat,
the order was asked four times, timed out after 14 s, and the seat was given up for that sitting. Phase 2's own scenes only met the
other order of events (seated first, the work named after), where the copy sits and the refusal leaves it sitting.

The change (the same switch, `mp_w226_work`): an order of seat and work that has not seated the copy in 14 s goes on, in the same
wake, as **the seat alone** — 0.65.6's order. Once seated, the work is asked from the seat once (the rule Phase 2 already has; a
refusal there ends that work on a seat for the session), and a work's second such timeout ends it for the session too. One audit
row; no new engine call (the seat order is WO-225's).

On the build with it (the build this work order ships; every number below is that build unless it says "before the last change"):
seated and lying on the same object **97.8 %** and **99.8 %** in the two scoreboard runs, 99.5 % in the night scene (7.3). The
rule ran five times in those three runs (the spinner, the scribe, a housekeeper at the cream, two people at a meal): each copy sat
down within the next 8 s, was asked for its work from the seat, and was left sitting when the game refused it.

### 7.2 The scoreboards [bench]

The scoreboard's own plan and settings (the smithy, the village, the tavern at night; low settings on both copies), one run after
another on one bench: the control is 0.65.6 as found (`main` before this work order).

| run | build | place | thing | slide | pulls | flips | lane99 | cost95 (host) | the host held | the joiner held |
|---|---|---|---|---|---|---|---|---|---|---|
| ctl0 (Dec 3) | control | 91.9 % | 80.3 % | 14 | 0.24 | 0.005 | 762 ms | 10.9 ms | 48 fps (lowest minute 26) | 77 fps (50) |
| on-1 | before the last change | 93.1 % | 85.8 % | 11 | 0.10 | 0.016 | 852 ms | 10.6 ms | 44 fps (32) | 62 fps (50) |
| ctl-1 | control | 95.4 % | 89.7 % | 12 | 0.06 | 0.000 | 831 ms | 10.1 ms | 46 fps (29) | 80 fps (53) |
| on-2 | before the last change | 91.7 % | 89.4 % | 18 | 0.10 | 0.007 | 694 ms | 11.1 ms | 42 fps (27) | 63 fps (49) |
| **on-3** | **shipped** | 91.6 % | 87.0 % | 11 | 0.22 | 0.019 | 829 ms | 10.8 ms | 42 fps (30) | 63 fps (51) |
| ctl-2 | control | 90.7 % | 79.7 % | 15 | 0.14 | 0.019 | 794 ms | 11.2 ms | 40 fps (27) | 60 fps (48) |
| **on-4** | **shipped** | 91.7 % | 86.2 % | 14 | 0.18 | 0.043 | 848 ms | 10.6 ms | 49 fps (27) | 77 fps (50) |

Seated and lying:

| run | build | same object (day / night) | within 0.5 m | sit-downs within 3 s | seat orders given again | given up | leaks |
|---|---|---|---|---|---|---|---|
| ctl0 | control | 97.5 % | 99.4 % | 18 of 20 | 39.3 % | 19 | 0 |
| on-1 | before the last change | 94.5 % (93.2 / 97.6) | 99.7 % | 41 of 43 | 9.8 % | 4 | 0 |
| ctl-1 | control | 97.5 % (day only: nobody was in its tavern) | 100.0 % | 8 of 8 | 56.3 % | 0 | 0 |
| on-2 | before the last change | 95.0 % (95.2 / 94.8) | 98.2 % | 49 of 51 | 5.5 % | 8 | 0 (one walk-off, frozen at once) |
| **on-3** | **shipped** | **97.8 %** (97.6 / 98.2) | 99.3 % | 52 of 57 | 7.9 % | 3 | 0 |
| ctl-2 | control | 96.3 % (96.2 / 96.3) | 99.3 % | 48 of 52 | 53.0 % | 4 | 0 (one walk-off, frozen at once) |
| **on-4** | **shipped** | **99.8 %** (day only: nobody was in its tavern) | 99.9 % | 17 of 18 | 5.2 % | 0 | 0 (one walk-off, frozen at once) |

The runs are not alike, and two things of the bench decide most of the spread:

- **The tavern.** The scene goes where the innkeeper is; in three of the seven runs nobody else was there (ctl0, ctl-1, on-4:
  5 to 63 windows against 680–990), in the other four it held 10–16 guests. A run without the tavern's guests reads a higher
  place, fewer pulls and a faster joiner (77–80 fps against 60–63).
- **The alarm.** The bench save's player is wanted. In six of the seven runs a guard came for him in the village and the
  villagers ran (a fight on a player was ended at 25 to 131 of about 210 checks); in ctl-1 nobody came (0 of 204). Every "flip"
  read in these runs is a villager or a guard running in that alarm whom the game put back (WO-221's rule for a body the engine
  holds): 0 windows in ctl-1, 1 in ctl0, 6 in ctl-2; 4, 2, 5 and 7 on the runs of this work order's builds.

Scene by scene (place within 0.5 m / the same activity):

| run | build | the smithy | the village | the tavern | the alarm (village, host) |
|---|---|---|---|---|---|
| ctl0 | control | 94.5 / 80.3 | 90.5 / 80.3 | empty | 131 of 222 |
| ctl-1 | control | 92.5 / 84.0 | 97.0 / 92.9 | empty | 0 of 204 |
| ctl-2 | control | 90.5 / 84.6 | 91.1 / 76.7 | 90.4 / 78.5 | 78 of 204 |
| on-1 | before the last change | 95.3 / 89.8 | 93.2 / 82.0 | 90.6 / 89.0 | 25 of 206 |
| on-2 | before the last change | 96.2 / 91.4 | 91.2 / 84.6 | 87.8 / 93.6 | 104 of 222 |
| **on-3** | **shipped** | 97.2 / 88.4 | 91.1 / 86.6 | 86.8 / 86.5 | 34 of 200 |
| **on-4** | **shipped** | 96.4 / 89.4 | 88.1 / 83.6 | empty | 77 of 222 |

Against the order's bar ("place, pulls, flips, works not worse; seated and lying at least the control's"):

- **Place: not worse.** 91.6 and 91.7 % shipped against 90.7, 91.9 and 95.4 % (the 95.4 % is the run with neither the tavern's
  guests nor the alarm). In the smithy, the one scene alike in every run, the shipped build reads 96–97 % against 90–95 %.
- **The same activity: better.** 86–87 % shipped against 80, 80 and 90 % (smithy 88–89 % against 80–85 %): the tools of Phase 2.
- **Pulls: level.** 0.18 and 0.22 a body-minute against 0.06, 0.14 and 0.24; they follow the alarm (in the village 29 and 44
  windows shipped, 3, 22 and 41 on the controls).
- **Flips: not shown worse, and not shown level.** 0.019 and 0.043 shipped against 0.000, 0.005 and 0.019. The 0.043 is seven
  windows of a run whose tavern was empty (fewer body-minutes under the same count); the control's run with the alarm and a full
  tavern has six. Every window traced is the alarm's (above). Over the four runs of this work order's builds the village had
  2–7 such windows, over the three controls 0–4: with one alarm-free control in three, the bench does not separate them. It is in
  Known Issues as it reads.
- **Seated and lying: at least the control's**, after the last change: 97.8 and 99.8 % on the same object against 96.3, 97.5
  and 97.5 %; within half a metre 99.3–99.9 % against 99.3–100 %. Seat orders given again 5–8 % against 39–56 %.
- **Works**: 7.5.
- **The frame rate: level.** The joiner (the window in front, the comparable reading) held 63 fps on the shipped run with a full
  tavern against the control's 60, and 77 against 77 and 80 with an empty one; per scene 83–85 fps in the smithy and 49–56 in the
  village on every run. The host's reading (42–49 against 40–48) is the bench's unfocused window, as in WO-225. Our own
  main-thread time: the host's 95th percentile 10.6–10.8 ms against 10.1–11.2; the joiner's mean 2.4 ms on both builds with a
  full tavern, its 95th percentile 5.0 ms against 3.6 (the woken copies' orders).
- **One read fault, caught, on the host of on-4** (32 counts at one site during the join's save): WO-189's guarded search for the
  game's profile manager, older code, seen in 9 of this work order's 69 runs and in WO-225's. Nothing of this work order's faulted
  in any run.

### 7.3 The scenes [bench]

Each on the shipped build, its own session, the armed joiner where the scene fights.

| scene | measure | this build | the bar or the earlier reading |
|---|---|---|---|
| the defence scene (two bandits on the joiner, WO-222) | NPC blows on the joiner judged by his own game | **56 of 56**, no guess of the host's; his verdict back at the host after 156 ms (median), 375 ms (95th) | ≤ 1 % guesses (WO-224) |
| the reference scene (clean hits make the enemy flinch, WO-222) | the joiner's clean hits the enemy reacts to | **5 of 5** (the host's own 6 of 7); the host's reactions shown on the copies 14 of 14 | 41 of 47 (87 %) and 84 of 84 (WO-224's finals) |
| the two-player camp (WO-223) | each player has an enemy on him within 5 s | **1 fight of 1**; 17 of 17 blows on the joiner judged by his own game | 5 of 5 fights (WO-224's finals) |
| the grab drill (the host, 20 grabs, WO-224) | shown on the partner's screen within 1.5 s | **19 of 20**; none left on one screen over 1 s | 18 of 20; none stuck |
| the chains (one bandit on a standing joiner, WO-224) | the copy plays the host's row | **88 %** of 51 plain attacks (the same guard side 100 %, the same attack zone 94 %); 56 of 57 blows judged by his own game, 1 guess (1.8 %); 38 chain inputs made by the copy, none dropped | 76–86 % the same row; guesses ≤ 1 % |
| the duel's moves (5.4), each player the attacker in turn | the same verdict on both screens; a clinch on both screens | **51 of 51** judged blows the same (chains at 0.9 m 13 of 13, swings from 1.6 m 15 of 15, timed blocks 20 of 20, held blocks 3 of 3); **38 of 38 clinches on both screens** with matching roles, both at once for 807 of 827 s | 60 of 60 and 12 of 12 on the build of 5.4 |
| seats and beds by night (the tavern at 21:00, a house of eleven sleepers at 23:30, WO-225) | the same seat or bed | **99.5 %** of 4,818 samples (within 0.5 m 99.9 %); sit-downs within 3 s 17 of 18; leaks 0 | 98.4 % (WO-225, Phase 2); at night ≥ 95 % |

- **The chains' one guess** (1 of 57, over the 1 % bar by that one blow): the second swing of a chain whose copy started its swing
  more than 400 ms after the host's row. WO-224's own finals read 0.8–2.1 % in its fight scenes.
- **In the grab drill the joiner was grabbed twice by a bandit's copy of its own accord.** The host's world refused both and his
  screen let go after 1.0 and 1.1 s — WO-224's rule for a grab the host's game does not have, at its limit of one second.
- **The duel's clinches, read by time.** The drill's own counter read "0 of 6" and "4 of 6" in this run: its clinches began
  before its counting window (the two were already at arm's length). Paired by their times in both games' logs: every one of the
  host's 17 clinch spans and the joiner's 21 is on the other screen as well, the host's game leading by 0.1–0.2 s (1.1 s where
  the joiner's game began it). **One stretch of 17 s was on the joiner's screen alone**: he grabbed again 0.2 s before a
  strike ended the clinch before, the host's end word was older than his new clinch and was rightly not taken, and the host's
  game started its half 17 s later. That is the 2.5 s rule of 5.6 at work for the first time on the bench — the joiner is not
  stuck, and the host's screen is late. Three more stretches of 1.1–1.6 s on one screen. In Known Issues.
- **The timed blocks on this build** (5.4's table again): raised 0.7 s after the click — hit ×3 with the host attacking, hit ×2
  and one perfect block with the joiner attacking; 0.9 s — perfect block 2 of 3 and 3 of 3; 1.1 s — 3 of 3 and 1 of 1 judged;
  1.3 s — 2 of 2 and 2 of 2 judged. Each judged one reads the same on both screens. Of the three held blocks one let a blow
  through (a hit, read as a hit on both).
- **The final tree's own build** (`VERSION` 0.66.0; the same code as the build above) ran one more session after its gates: two
  duels and the town duel — 3 of 3 started within 3 s and ended with the same winner on both screens, 11 of 11 blows the same
  verdict, no death, no crime line, nobody wanted, both at their health after.
- No game of this work order's builds faulted or closed in any run of this phase (the control's joiner closed once, 7.5); every
  run ended with the real saves' hashes unchanged.

### 7.4 The pull requests

**Not merged at hour 38.** At 11:47 on Dec 5 (hour 38.1) and again before the last push, `origin/main` held this work order's own
commits on top of the commit it started from and nothing else: pull requests #12, #13 and #14 were open, none merged. Nothing of
them was built or measured here.

### 7.5 The works-at-all checks [bench]

The scoreboard's ten works-at-all checks, one run each:

| check | shipped | control |
|---|---|---|
| the join | yes | yes |
| a talk to its choices | yes | yes |
| a trade screen | **no** (no shop screen from two shopkeepers) | **no** (the same) |
| a forced dialogue | yes | yes |
| a loot take | yes | not reached |
| a door use | yes, the same on both screens | yes |
| a drop picked up by the other | 2 of 2 | 2 of 2 |
| a knockdown and get-up | 2 of 2 falls shown, 2 get-ups | not reached |
| a mount | yes | yes |
| a sleep vote | yes | yes, then the joiner's game closed |
| **in all** | **9 of 10** | **7 of 10** |

- **Not worse.** Both builds miss the trade screen on this bench (its player is wanted; no shopkeeper opened a shop for him).
- **The control's joiner closed** in the step after the sleep vote: an access violation in the game's own entity code on its main
  thread, no mod code on the stack (the crash report is in the WO's notes). That is 0.65.6, and the kind Known Issues already
  names ("the joiner's game can close now and then"); the shipped build's run went through the same steps without it. One run
  each proves nothing about how often.


## 8. The installer

**Not built.** The order's Phase 6 asks for `tools/Build-Installer.ps1 -Version 0.66.0 -ReleaseCandidate`. The maintainer's
instruction during the pause (section 1) was that no installer is built when this work order finishes, so that step, the signing and
the official check on a payload were not run. There is no file name, size or hash to report. `VERSION` reads 0.66.0, the order's own
string; the tree builds, and every offline gate passes on it (section 10). An installer of this commit is one command away when
the maintainer wants it; the frame-rate note of section 7.2 and the open points of `docs/KNOWN-ISSUES.md` are what to read first.


## 9. README status for 0.66.0 (for the maintainer to paste)

`README.md` is the maintainer's and was not touched. The block below is WO-225's proposed block (section 8 of its findings) with
this work order's changes; it replaces the README's release badge line, its "Where it's at" table and the "As of" line, and keeps
the Known Issues link. The badge should change only when an installer of 0.66.0 is out: none was built here (section 8).

The badge (line 11 of the README), for that day:

```html
<a href="https://github.com/DeepFriedDepp/KingdomCome-Together/releases/latest"><img alt="Latest release" src="https://img.shields.io/badge/latest%20release-v0.66.0-8a3324?style=flat-square"></a>
```

The table and the two lines under it:

```markdown
| Works well | Works, but rough | Not yet |
|---|---|---|
| Joining a friend's world with your own character, or a new one | Joining each other's conversations: you listen in and vote on answers, but the camera and keys can misbehave | Playing far apart (you are kept within about 650 m) |
| Seeing each other: walking, riding, clothes, weapons | Walking villagers walk on their own feet on the partner's screen, but not always in the same place | Shared chests and shop stock (each player has their own) |
| Villagers sit, eat and sleep on the same seat or bed on both screens | Duels between the two of you: swords work; a fist duel is one grab after another, and you see what your blow did about a second late | Road encounters matching on both screens |
| Villagers at work hold their tools on both screens: the smith's hammer, the cook's spoon, the weaver's basket | A few works still show with empty hands (a spinner, a scribe, a meal with a spoon), and the smith's tool can lag behind | Stolen marks on shared items |
| Fighting the same enemies: hits, flinches, knockdowns and deaths show for both | An enemy the joiner beats goes down wounded and needs the game's finishing blow, which takes a few seconds to show | The regular (non-Modding-Tools) game |
| Enemies notice and fight both players | Grabs in fights: both of you are held and see it; the strike out of a grab is a plain one for the joiner | Dice against each other (the game's table can take your partner; not built) |
| Shared quests: either of you can move a quest forward | Enemy combos play as the same chain on both screens; a finisher is sometimes a plain blow, and some blows on the joiner are still the host's call | |
| Looting bodies and dropping items for each other | Cutscenes play for both, but one can leave the partner on a black screen for a while | |
| Sleeping together, one shared clock | The joiner's game can close now and then | |
| Crime: the host's guards judge both of you | Bows and crossbows: the shot shows, the draw and aim don't | |
| A horse for each player; trading as the partner | Carts follow about a metre off; lip sync and voice chat are unpolished | |
| Every build says whether it is official | | |

<sub>As of release 0.66.0.</sub>

The full, current list lives in **[Known issues](docs/KNOWN-ISSUES.md)**. What changed in each build is on the
**[releases page](https://github.com/DeepFriedDepp/KingdomCome-Together/releases)**.
```

What backs each changed line (the others are carried over from WO-225's block and its backing, unchanged by this work order):

| line | backed by |
|---|---|
| Villagers at work hold their tools | section 4.4: at five workplaces the same work on 98–100 % of samples and the right prop on 97–98 %, against 0 % with the switch off |
| A few works still show with empty hands; the smith's tool can lag | section 4.4, "what is not met": the spindle, the scribe and the spoon are refused by the game's planner from a seat; the smith's prop alone is 77–88 % |
| Duels between the two of you | section 5.5 (every bar met on the bench) and 5.6 (fists at arm's length are clinches; the verdict a second late). In "rough" and not in "works well" because no person has played one yet |
| An enemy the joiner beats goes down wounded and needs the finishing blow | section 3.10, item 8: 10 of 10 and 9 of 9 dead on both screens with local fights off, 9 of the first ten by the finishing prompt, performed by the host's world in 4.5–5 s. It replaces "may stay down, alive"; it stays in "rough" until a field session says the same |
| Dice against each other (not built) | section 6 and `docs/WO-226-dice-probe.md`: the game's own table takes the partner's figure as the opponent, with named limits; nothing ships. "Dice between players" leaves the "unpolished" line for that reason |


## 10. The audit, the saves, the gates, the disk

**Thread and lock audit.** Every engine call or read this work order added is one row of the audit in the WO's notes: 38 rows for
what ships (the field fixes, work at a prop, the duels) and five research rows that run only when a bench probe asks. In short:

- **Everything that enters an engine function does so on the game's main thread, at the DLL's own frame point** (the pipe's
  dispatch and its tick), where the NPC-state calls of every earlier work order already run: the work order's seat and tool orders,
  the duel's start, end, blow, sparring marks, lock and the walk for the watchers' mark.
- **Two additions run on other threads, and neither enters an engine function**: the gate at the scheduler's update (the engine's
  AI worker threads; two atomics and three guarded words, it returns "done" for a woken copy) and its learner (the thread a refused
  request arrives on; guarded words). The duel's rows at the hit processor and at the clinch checks are tables the existing detours
  of WO-165, WO-178 and WO-224 read; no call was added there.
- **No engine lock is taken under the mod's fault guard** by anything added: a guarded read reads memory words, it does not call.
- **One read was taken out again**: a hands read through the game's item manager in the per-body probe row hung the joiner's main
  thread after a join's load (build p1d, the bench only; section 1).
- **Nothing added reads a key or a click.** The challenge is a line of the game's own interaction prompt on the partner's figure, a
  mod-menu action or the console; the answer is the game's own prompt keys, as the sleep vote uses them, or the console.
- **The shipped mod takes no screenshot.** The frames in the WO's notes are the bench's own, of the two bench windows.

**The saves.** The real save folder was backed up and hashed before the first run (1,143 files; the list's own SHA-256 begins
`b9939466`), and again after the maintainer's play during the pause (the list's begins `6606b4c7`; section 1). Both backups and both
lists are kept outside the repository. Every bench run ends with its own comparison against the list: **319 runs read "real saves
hash list: MATCH"**; 13 reads at the two moments named in section 1 read "differs" with **0 files changed** (7 saves added by the
0.65.6 field session before hour 0; 19 added and 19 rotated out by the maintainer's own play during the pause) and the rig refused
to start until the list was renewed. No save of the maintainer's was written, changed or deleted by this work order.

**The gates** on the final tree (`VERSION` 0.66.0, the last change in), with the bench idle, 14:56–15:01 on Dec 5: **102 of 102
pass** — the native tests 10,578 passed and 0 failed (the instruction decoder's 4,102 vectors agree), the relay's round trips 231,
the agent's tests 2,199, the setup's 77, the log bundle's 112, the 83 synthetic suites, four static checks, the relay's message
table and fault-mode gates, the digest analyzer's and the rig's own tests (57), the save tools' tests, the script pak rebuilt
from its sources, and the no-input-capture gate first and last. The same set passed on the build before the last change (06:07–06:12) and before each push.

**The no-input-capture gate**, first and last in that run, both times:
`RESULT: PASS -- nothing checked can read what a person types or clicks` (checked: 10 binaries with 474 imports, 2,141 scripts —
the built DLL, agent, relay and tools, and every script in the repository and in the WO's notes).

**The publishing gate** (no name, handle, address or user path in anything pushed) passed on the pending commits before every
push of this work order.

**Disk.** 80 GB free at the end (81 GB at hour 0; the lowest read was 68 GB, the floor is 50). The WO's notes hold the bench's
runs (about 0.3 GB each): they passed the order's 15 GB line during Phase 5's runs and stood at 20 GB when the last run ended;
the runs' animation traces (756 files) were then compressed in place, which brought the notes to 7.7 GB. Nothing was deleted. The
save backups (two, outside the repository) are kept.
