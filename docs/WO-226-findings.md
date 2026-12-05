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
| `mp_w226_pduel` | Phase 3: duels between the two players ("Duels between players" in the mod menu) | both, the host's setting |

## 0. The schedule as it went

Hour 0 = 2026-12-03 21:40.

| phase | planned (hours) | started | ended | result |
|---|---|---|---|---|
| 0 — setup | 0–2 | 21:40 | 22:30 | saves backed up and hashed (1,143 files); the field bundles read; the control scoreboard |
| 1 — the 0.65.6 field fixes | 2–12 | 22:30 | 11:30 (Dec 4) | nine items, results in 3.10; 1 h 50 min over its box, taken from Phase 2's; the last owed runs waited behind the first duel builds |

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
- **A housekeeper at the spindle sits with empty hands** (0 % of 75 samples, both builds measured). The seat is ordered before the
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

*The duel's code is in the tree from the Phase 1 push on, and on by default; its bench and its results against the bars are written
at the close of Phase 3.* What is measured so far, in four smoke duels on the bench: a partner's swing is on the defender's screen a
median 0.9 s before it lands (39 blows; the shortest 0.27 s, one punch), so **the defender's own game judges every swing** and the
attacker's game shows that verdict; all 39 verdicts read the same on both screens, nobody died, and both players had their health
back after each duel.
