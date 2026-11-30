# WO-225 — 0.65.6: a contributor's fixes, copies that sit and sleep, and the duel

Roles only: "the host", "the joiner", "a tester", "a contributor", "the maintainer". Footing marks: [code] read in this repository,
[binary] read in the game's own code or data, [bench] measured on the bench (two copies of the game on the maintainer's PC, joined
through our relay), [reasoned] an inference, said as one. "Shipped" is the build with every switch on; "the twin" is the same build
with the named switch (or every WO-225 switch: `KCDMP_TEST_W225_OFF=all`) off on both machines. "Control" is today's `main` (0.65.5's
code). Run names are the bench's own; their logs, frames and ledgers are in the WO's notes.

The pull request this work order adopts numbers its changes; the code carries those numbers as `PR11 <n>` and this document calls
them "item <n>".

## 0. The schedule as it went

The session opened 2026-11-29 00:31. Its first check found the system drive with 29 GB free, under the order's 50 GB floor, so it
stopped before any bench run and asked the maintainer, who chose to delete three finished work orders' run folders (66 GB). The bench
was usable from 09:30; **hour 0 = 09:30** (the stop is not counted against the schedule; nothing was built or run in it).

| phase | planned (hours) | started | ended | result |
|---|---|---|---|---|
| 0 — setup | 0–1 | 09:30 | 10:15 | saves backed up and hashed (1,136 files); the control scoreboard run of `main` |
| 1 — the compatible fixes | 1–8 | 09:43 | 11:44 | every item judged (§3); the proof's counts 0 and 0 (the twin 10 and 84); committed and pushed |
| 2 — copies carry out the host's seat order | 8–12 | 11:45 | 21:25 | the bar met day and night (§4.2); paused 16:02–17:25 by the maintainer; committed and pushed |
| 3 — the local duel | 12–15 | 21:27 | 00:20 | left out: no kill reached in nine smoke runs (§5); the scene committed and pushed |
| 4 — the re-checks | 15–19 | 00:26 | 04:58 | seats and beds hold (96–98 % against 0.5–5 %); the brawl case found; the host frame-rate reading looked into (§6) |
| 5 — the build, the documents, the push | 19–20 | 04:58 | 05:30 | VERSION 0.65.6; gates 103 of 103; the signed release-candidate installer reads "Official build 0.65.6", its live save round trip PASS; pushed |

## 1. Conduct

- **The disk floor.** 00:33: 29 GB free on the system drive, under the order's 50 GB. Stopped and asked; the maintainer chose to delete
  the run folders of WO-220, WO-221 and WO-222 (their numbers are in their findings). 95 GB free afterwards.
- **Rule numbering.** The order says to update `AGENTS.md` rule 3 to the two new rules; the rule about NPC brains on the joiner is
  number 4 in `AGENTS.md` (rule 3 is save safety). Rule 4 was rewritten; rule 3 is unchanged.

## 2. Phase 0 — the control

One scoreboard run of today's `main` (ctl0, its own build of `main`, the scoreboard's link shape): place 71.4 %, thing 71.9 %,
slide 17, pulls 0.17, flips 0.032 per body-minute, lane99 953 ms, cost95 11.6 ms. Split by what the host's body does [bench]:

| | day (smithy, village) | night (tavern) | all |
|---|---|---|---|
| seated or lying: within 0.5 m | 69.7 % (2,366 samples) | 50.6 % (1,765) | 61.6 % (4,131) |
| everything else: within 0.5 m | 78.8 % (4,446) | 67.6 % (1,114) | |

"The same seat or bed" needs a measure the probe did not have: the bench's probe now records, for every body, the seat or bed object
its own NPC state holds (the object's level GUID, the same on both machines). ctl0 predates it; a second control run on `main` plus
that read-only field (ctl1) gives the same-object number (§6).

Our own reset stood 16 seated copies up in ctl0's scenes (MP-DETACH: a seat or bed state before, a standing one after).

## 3. Phase 1 — pull request #11, item by item

Pull request #11's two commits number their changes; the code carries them as `PR11 <n>` (the label the pull request gave each change,
without its handle). Every item has one verdict. "Taken" items keep a switch each (§3.1).

| item | what it does | verdict | switch |
|---|---|---|---|
| 8 | the local player's position read goes first in the agent's pipe (the source of his figure on the other machine) | taken | `mp_w225_pos_lane` |
| 9 | (a) a second death route waits for the first one's guard lift; a death's own pipe calls go first | taken | `mp_w225_death_wait` |
| 9 | (b) a dead copy found still upright is read again each second and thrown into the physics fall; "already dead" no longer ends the finish | **already covered by WO-224 D** (the dead-body rule: the engine's own ragdoll request near the player, the mod's 2.5 s script-ragdoll step taken out because it was the crash after deaths) -- not ported | -- |
| 10a | a copy's work fidget (GuardVAR, SellerLoop_VAR ...) counts as its work, not a missing posture (no reseat storm) | taken | `mp_w225_fidget` |
| 10b | "ours plays it" only while ours holds the full body; otherwise the host's state is installed anew | taken | `mp_w225_reinstall` |
| 11 | a copy whose skeleton plays nothing on layer 0 (the T-pose) is seen and repaired; the Lua park stops the layer only under a clip of the mod | taken | `mp_w225_tpose`, `mp_w225_park` |
| 12 | a clip of ours seen playing nothing on a copy is learned and never installed again | taken | `mp_w225_learn_empty` |
| 13 | a walk transition (IdleToMove / MoveToIdle) held past 0.9 s on a moving copy is cut | taken | `mp_w225_trans_cut` |
| 14 | a copy whose host NPC flees or cowers is released from the local fight | **not taken** (the maintainer's verdict): it undoes WO-222 D's fix for unkillable runners -- a fleeing enemy must stay a live, hittable enemy on the joiner | -- |
| 16 | a fighting copy's feet get its rendered speed and angle (no moonwalk in fights) | taken | `mp_w225_combat_feet` |
| 17 | the same for an ordinary walking copy | taken | `mp_w225_walk_feet` |
| 18 | a standing copy of a seated host NPC is released for WO-160 to seat it again | **not taken**: off in the contributor's own build since his field test of 16.11 ("no copy sat in two sessions" with it) | -- |
| 19 | (host) an NPC fighting a partner's figure may block his blow (the engine never saw a block before) | taken | `mp_w225_block_pct` |
| 20 | the main thread waits up to 20 % of every frame (6 ms at most) for the agent's next pipe command | **not taken**: it spends frame time on the main thread whenever the agent talks, and this project's rule is that an unexplained frame-time cost blocks a release; the urgent calls already have lanes (items 8 and 9 and the copies' lane, below) and WO-203B's off-main serving. A later work order can measure it on its own | -- |
| 21 | (host) that block plays the NPC's own block animation instead of a hit reaction | taken | `mp_w225_block_anim` |
| 22 | a copy seated by its own engine keeps its own seat loop (the host's next seated loop is not installed over it) | taken | `mp_w225_seat_keep` |
| 23 | (host) an NPC a partner's figure swings at raises its guard (23b-d: automation handed over for the window, 1.5 s window, 1.2 s rest, no hold through a combo) | taken | `mp_w225_swing_guard` |
| 24 | (host) NPCs far from the host's camera keep moving while a partner plays (ai_UpdateAllAlways, ca_ForceUpdateSkeletons; the player's own values back when the session ends) | taken | `mp_w225_far_npcs` |
| 25 | (host) the partner's figure gets the host player's stats and combat skills, so the joiner's blows do more damage | **not taken**: it changes the damage of the joiner's blows, and this work order keeps damage as today; it also uses the HOST's numbers for the joiner (the contributor's own note: the joiner's numbers would need a wire field). WO-222 measured the same low damage (§5 there) and changed nothing; a later work order with the joiner's own stats on the wire | -- |
| 26 | a written copy is never placed inside the local player (65 cm personal space) | taken | `mp_w225_space` |
| 27 | the host NPC's block goes on its copy over the copy's own attack (it arrived up to 2 s late) | taken | `mp_w225_block_first` |
| 28 | a swing hold ends as soon as the host's NPC has moved 80 cm on | taken | `mp_w225_hold_drift` |
| 29 | a stuck arms overlay (a TorsoDetail combat one-shot held over 3 s) is stopped | taken | `mp_w225_torso` |
| 30-37, 39 | the local duel | Phase 3 (§5) | `mp_w225_duel` |
| 32b | NPC worn sets asked for and dressed | **already covered by WO-216 D** (outfits; the contributor's own note turns it off for the same reason) -- not ported | -- |
| 38 | (host) when the host stops watching an NPC's fight (weapon away) while the joiners' last word says it fights, they are told it left combat (the quest duel opponent who kept attacking on the joiner's screen) | taken | `mp_w225_quest_combat` |
| 40, 40b, 40c | a seat, bed or object loop goes as ours only on a copy its own engine has seated (as ours on a standing copy it plays nothing: the T-pose) | taken | `mp_w225_seat_engine` |
| 41 | a copy seated or lying at its puppet start keeps its seat (no WO-118 reset) | taken | `mp_w225_keep_seat` |
| 41b | no clip of the mod is started on a copy while its native bind is asked (the park after it stopped the engine's seat clip) | taken | `mp_w225_no_clip_bind` |
| 42, 42b | a standing copy of a seated host NPC gets its whole brain for 12 s to sit itself | **not taken as written** (the maintainer's verdict): Phase 2 rebuilds it on rule 1 (§4) | -- |
| 43 | a walk transition of ours in the bind pose for 0.3 s is cut at once | taken | `mp_w225_trans_bind` |
| 45 | the owner's base for an empty body goes in at priority 2 (at 1 it never started behind the default facial expression) | taken | `mp_w225_base_prio` |
| patience | the native writer's heartbeat and bind wait out a slow pipe; a late beat is logged | taken in part: the 8 s bind re-send and the log; the 10 s stale limit was WO-214 B's (`one_bind`) already | `mp_w225_patience` |
| unnumbered | the late stop: an animation of ours let go unfinished is followed until it ends (it stayed in the queue for good) | taken, merged with WO-224 D's checked stop (§3.1) | `mp_w225_late_stop` |
| unnumbered | the moonwalk reseat: a dragged copy with a gesture or work clip on its full body is a breach the watchdog reseats | taken | `mp_w225_slide` |
| unnumbered | the queue cap counts the owner's own actions only (any six queued stopped the owner before) | taken | `mp_w225_queue_cap` |
| unnumbered | the animation phase: a copy's animations wait its own position lag instead of a fixed delay | taken | `mp_w225_anim_phase` |
| unnumbered | (host) a partner's blow on an NPC not yet in a fight gets the NPC a combat actor the engine's own way (it was refused) | taken | `mp_w225_victim_ca` |
| unnumbered | the copies' own control calls (binds, holds, the heartbeat) go first in the pipe | taken | `mp_w225_copy_lane` |
| unnumbered | (host) a stale opponent: an NPC out of combat mode for 2 s is told as fighting nobody | **not taken**: like item 14 it can stop a fleeing enemy's copy fighting (combat mode drops when it runs) and so undo WO-222 D; not measured here | -- |
| unnumbered | the main thread's own posts wait for the next frame (part of item 20) | not taken with item 20 | -- |

### 3.1 How it went in

The pull request's two commits were applied onto 0.65.5 by hand (`git cherry-pick`, six conflicts), committed as the contributor
wrote them with him as the commit's author, and adapted in the commits after it. The conflicts with WO-224, and how both sides'
intent survives [code]:

- **The owner's let-go (wo208).** WO-224 D stops or lowers an action of ours only while its block is still that action
  (`stop_ours`); the pull request follows every action of ours let go unfinished until it ends (the late stop). Both are kept: the
  let-go uses WO-224's checked stop and hands living bodies' actions to the late stop, and the late stop's own delayed stop is the
  checked stop too. The empty-body base at priority 2 (item 45) replaces its old base with WO-224's checked stop.
- **A copy's weapon (kdcmp.lua).** `KCD2MP_W167Weapon` takes WO-224's left hand and the duel's forced draw: `(name, cls, why, left, force)`.
- **The side frames (GameBridge.Wo203).** WO-223's stealth frame and the duel's side frames are both routed.

**Who owns a seated copy.** Several writers can act on one seated copy: the host's activity placement (WO-141/WO-160), the owner's
fragments (wo208), the puppet start's reset (WO-118, Lua), the Lua clip and its park, and the duel. One owns it: **the copy's own
seat** -- in WO-221's holder table a seated copy's position is the seat's (`Holder::Seat`), and with this phase its posture is the
seat's too: the owner never installs a seat or bed loop as ours (item 40) nor anything over the engine's own seat loop (item 22),
the reset leaves a seated copy alone (item 41), and no clip of the mod is started on it (item 41b, widened here: see 3.2). The duel
never takes a seated copy (it needs a copy engaged in the joiner's fight).

**The labels.** The pull request named its items after its author's handle; the code carries them as `PR11 <n>` and the documents
say "a contributor". The contributor is credited in the git history (the commit's author, `Co-authored-by` on the adapted commits)
and in `AUTHORS`.

**The switches.** Every taken item keeps a switch (the table above). The pull request's switches were environment variables read
once at start; they are WO-225's console switches now -- a native word of 25 bits (ops 230/231 in the WO-163 family), the agent's
`W225Switch` set and the mod file's `W225` block -- `mp_w225_<name> on|off`, all listed by `mp_w225_status`; the bench's twin is
`KCDMP_TEST_W225_OFF=<names>|all`. Duel and carry-out are off in Phase 1's build (their phases build them).

### 3.2 The proof: the tavern and a house at night

Scene `w225seat` (tools/rig/scen225.py): the tavern at 21:00 with its guests (the scoreboard's own scene, 5 minutes) and, at 23:30,
the house near the tavern with the most sleepers in its beds (4 minutes); a framed pair of a seated guest and of a sleeper. Counts
from the joiner's own log [bench]:

| run | build | stood up by our reset | seat clip stopped by our park | seated copies the reset left alone |
|---|---|---|---|---|
| p1-seat1 | Phase 1, first build | 13 (all eating at a table: item 41's seat words had no "Eating") | 97 (each under a clip of ours started on the seated copy) | 33 |
| **p1b-seat2** | Phase 1 as committed | **0** | **0** | 70 |
| p1btw-seat2tw | the same, every WO-225 switch off (the twin) | 10 | 84 | 0 |

Two fixes came from the first run: the seated table loops (EatingMash, a guest's calls) count as a seat for item 41, and no clip of
the mod is started on a copy its own engine has in a seat or bed state (item 41b's rule, widened; it rides on `mp_w225_no_clip_bind`).

The twin fails where the shipped build passes. On the same object (the copy's own NPC state on its host NPC's seat or bed): shipped
17.8 %, the twin 0.5 %.

What the phase does NOT do yet: a copy whose host NPC sits or sleeps but whose own engine has not seated it stands where it should sit
or lie -- no T-pose any more, but not seated either. In p1b-seat2 the house's three sleepers' copies stood beside their beds the
whole window (same seat or bed 0 %), and in the tavern 34.5 % of the seated samples had the copy on the host's seat (63.0 % within
0.5 m). That is Phase 2's work.

## 4. Phase 2 — the seat wake on the new rule (`mp_w225_carry_out`)

Rule 1 (`AGENTS.md`, rule 4): the host decides; a copy on the joiner may carry out an order from the host, its brain awake only for
that order with every one of its own decisions blocked, and frozen again when the order is done. The pull request's item 42 woke a
standing copy's whole brain for 12 s; this phase rebuilds it on that rule (`native/KCDMP/carry_out.cpp`).

### 4.1 How it works [code]

- **The order.** When the host's NPC sits, lies or sleeps at a smart object, the host's activity line names that object (WO-141: the
  stance and the object's level GUID). WO-141 already puts the copy's NPC state on that object the game's own way (the loaded-state
  change). What a frozen copy cannot do is play the seat's own loop -- and the game's planner refuses a seat to a suspended body (it
  is asked again only paced). The copy gets that one order: that exact object. WO-141's apply is asked again 0.3 s after the wake
  (and at 3 s), while the brain is up.
- **A hidden local body holding the seat.** A body this machine hid (WO-216: not streamed by the host) whose own NPC state still holds
  the same object gives it up first: its Stance element is reset the game's own way (`wh_ai_NPCStateResetElement <name> Stance`).
- **Awake only for the order -- its own decisions blocked at their source, before its brain runs a frame:**
  - *its scheduler and quest jobs*: every NPC-state request its own brain makes (a requester under its `(NPC)` name: the scheduler's
    `npc_basic_scheduler` jobs, quest behaviours) is refused at the request's entry, the engine's own refusal (WO-143's detour, the
    way WO-221 B holds a talking copy's schedule). Requests that are not its brain's (the mod's own one-shots) pass and are counted;
  - *perception*: the soul's own script contexts `switch_disabledPerceptionReaction`, `switch_disabledHearingReaction`,
    `switch_disabledInformationReaction`, `switch_disabledNearMissReaction`, `crime_ignorePlayerPerception`;
  - *combat entry*: `crime_doNotReactToEnemiesOnSight`, `combat_indifference`, `crime_ignoreCombat`, `crime_ignoreCombatSounds`,
    `switch_disabledHitBehavioralReaction`;
  - *crime and assault*: `crime_disableReport`, `crime_disableCrimeInformationEmit`, `crime_suppressBehavioralReaction`,
    `crime_ignoreThefts`, `crime_ignoreCorpses`, `crime_ignoreUnconsciousBodies`, `crime_ignorePlayersDrawnWeapon`,
    `switch_disabledPickpocketReaction`, `crime_ignoreNPCHitVolumes`, `crime_disableHitFromPlayerReaction`, `crime_ignorePlayersSounds`;
  - *its own barks*: `crime_dontGreetPlayer`, `crime_suppressAllPlayerCollisionBarks`, `combat_disableAllSkirmishBarks`,
    `crime_dontCommentPlayersHorse`, `crime_dontCommentPlayersDog`, `crime_suppressFightStartBark`.
  The contexts are the game's own (`Libs/Tables/ai/ScriptContext.xml` [binary]); the same setter PR11 33's duel uses (WO-68). Only
  the ones this wrote are put back at the freeze.
- **The wake** is WO-216 B's own console path (`wh_ai_ResumeNPC`), and the copy is exempt from B's census as *ordered* (counted apart).
- **Frozen again** once its own NPC state holds that object and its own seat or bed loop has played 1 s (`wh_ai_PauseNPC`, B's path).
  If the loop does not hold under the frozen brain (its full body empty or back in standing motion), **the same order is given
  again** -- woken, sat down, frozen -- at most three times; then the copy is left frozen and the writer places it. (A first build held
  such a copy awake, decisions blocked, until its host NPC stood: its brain still walked it off -- 2 minutes, 25 m, another guest's
  part played -- so holding awake was dropped.)
- **A woken copy walking away from its seat or bed** (2 m farther than the nearest it has been while woken) is its own brain -- an
  in-flight walk it took up again at the wake -- and is frozen at once; the count is reported (`walked_off`).
- **A dinner bowl in the hand.** A copy frozen at its supper keeps the bowl in its own NPC state after its host NPC put it down; the
  planner finds no way into a bed (or some seats) with it ("Couldn't find actions to get NPC into game loaded state", the bowl in the
  required state: 1,022 of 1,025 lie requests in one run). A refused order is asked once more with empty hands, and the planner then
  puts the bowl down its own way.
- **The stand-up is an order too**: the host's NPC leaves the object -- the copy is woken the same way until its own NPC state has
  left the object, then frozen.
- **The census.** WO-216's once-a-second census counts these copies apart (`ordered_running`); a copy it finds awake whose order
  ended over 2 s before is the named failure `W225-LEAK` (and is suspended as any other).
- **The order itself is delivered by this phase.** WO-141 applies the host's activity to a copy only through its neutral rule
  (WO-200 II.4), which never asks the planner anything for a copy of a host NPC: the copy keeps what its body is. So the order calls
  WO-141's own apply for that one copy (`wo141::order_apply`) 0.3 s after the wake and then every 0.8 s, up to 7 times; WO-141's neutral
  pass skips a copy under an order.
- **A copy far from its seat or bed** (over 2.5 m from a seat, 2.0 m from a bed, in 3D -- a bed upstairs) is first brought to its host
  NPC (WO-141's activity hold lifted so the writer places it), up to 4 s, then given the order. A seat with the host's dialogue pose
  is taken alone when the pose is refused.
- **A stand-up waits 1 s** of the host's activity off the object (a guest's activity flickers between its drinks).
- Sitting and sleeping only; within 80 m of the joiner; at most 8 copies awake at once; a copy not seated in
  8 s is frozen and left alone for 6 s, doubling at each further miss of the same copy.

**Calls audit** (the work order's rule: on the engine's thread, at the engine's point; no lock-taking call under our fault guard):
the wake, the freeze and a holder's release are console commands on the main thread through `IConsole::ExecuteString`, outside the
fault guard (they may take an engine lock), as WO-216 B issues them; the contexts are WO-68's setter, main thread. The order
itself (`wo141::order_apply`, from carry-out's main-thread tick) builds the loaded state as WO-141's apply does (its memory reads and
the state's own element calls, guarded as WO-141 has always done them) and then calls the planner's execute
(`C_NPCContext::ExecuteStateChangeIntoLoadedState`) **directly, not under the fault guard** -- it may take the NPC manager's locks; the
context is read the same frame for a bound copy. WO-141's own tick is unchanged. The request gate answers inside the engine's own
request entry on whatever thread asks, reading two atomics and counting -- no engine call. Positions and the object lookup
(`entity_by_guid`, `entity_world_pos`) are reads on the main thread.

### 4.2 Results [bench]

The order's bar: where the host's NPC sits or lies, its copy on the same object in at least 95 % of samples and within 0.5 m in at
least 90 %, by day and at night; the copy seated within 3 s of its host NPC in at least 90 % of sit-downs; no decision of a woken copy
leaked, counted per kind (the tools in the WO's notes: the same-object split and the carry-out counter).

| run | build | scene | seated or lying: same object | within 0.5 m | sit-downs within 3 s | leaks (requests / combat / walk-off / awake without order) |
|---|---|---|---|---|---|---|
| ctl0 | `main` | scoreboard | not measurable (no field) | 61.6 % (day 69.7, night 50.6) | -- | -- |
| p1b-seat2 | Phase 1 | `w225seat` | 34.5 % (tavern) | 63.0 % | -- | -- |
| p2c-seat5 | Phase 2, the order first delivered | `w225seat` | 42.4 % | | 16 of 21 (76.2 %) | 0 / 0 / -- / 0 |
| p2l-seat12 | + the stand-up settle | `w225seat`, the eight-sleeper house | 41.1 % | 61.5 % | 11 of 19 (57.9 %) | 0 / 0 / 9 / 0 |
| p2ltw-seat12tw | the same, **carry-out off (the twin)** | `w225seat` | **14.6 %** | 49.5 % | **0 of 18** | -- |
| p2m2-seat14 | + empty hands | the eight-sleeper house | 93.4 % | 96.5 % | 15 of 18 (83.3 %) | 0 / 0 / 10 / 0 |
| p2n-seat15 | + the order again, never held awake | the eight-sleeper house | 99.4 % | 99.6 % | 18 of 19 (94.7 %) | 0 / 0 / 1 / 0 |
| p2o-seat16 | + the walk-off guard | the eight-sleeper house | 99.0 % | 99.7 % | 12 of 13 (92.3 %) | 0 / 0 / 0 / 0 |
| **p2s3** | **as committed** | **scoreboard, day** | **98.4 %** | **99.5 %** | | |
| **p2s3** | | **scoreboard, night** | **98.3 %** | **99.6 %** | | |
| **p2s3** | | **both** | **98.4 %** (4,738 samples) | **99.5 %** | **65 of 69 (94.2 %)** | **0 / 0 / 0 / 0** |

p2s3's scoreboard line: place 92.7 %, thing 83.8 %, slide 16, pulls 0.15, flips 0.004 per body-minute, lane99 756 ms, cost95 10.4 ms
(ctl0, `main`: 71.4 %, 71.9 %, 17, 0.17, 0.032, 953 ms, 11.6 ms). The frame cost did not rise. In p2s3 the woken copies' own brains
asked for 77 state changes (their schedules: a bed, a tavern customer's job); the gate refused all 77, and no woken copy entered
combat, walked off or stayed awake without an order (385 woken spans).

The bar is met by day and at night on the committed build; the twin (carry-out off, Phase 1 alone) fails it.

What the runs found on the way:
- **The order was never delivered** in the first two builds (WO-200's neutral rule, §4.1): same object 12 % and 28 %.
- **A dangling `else`** in the census patch suspended each ordered copy within a second of its wake (p2a).
- **The dinner bowl** (§4.1): in the house with eight sleepers, 1,022 of 1,025 lie requests carried a bowl from supper in the copy's
  hand; with empty hands asked again, all eight lay in their own beds.
- **Held awake, a copy walked off.** A copy whose seat loop ended under the frozen brain (its own engine stood it up 5-40 s after the
  freeze while its host NPC stayed seated) was first held awake with its decisions blocked: its brain still walked it 25 m in 2
  minutes and played another guest's part. Since p2n it gets the same order again instead (at most three times), and since p2o a woken
  copy walking away from its seat is frozen at once.
- **One game exit** (p2s2, on p2o, the joiner's game in the village window): no report from the mod's DLL, no Windows error event, 40
  ms after carry-out froze a seated copy. WO-223's runs have exits of the same kind on builds without carry-out. Not reproduced in p2s3
  (the committed build, the same scoreboard, 28 minutes) or in the seat runs since; it stays open and goes on this build's known-issues list.
- The wander count's own false hit: a copy's path to its seat around a table walks it away from the seat first (p2s2, the innkeeper,
  seated at 5.1 s); the walk-off guard measures from the nearest point and did not fire.

## 5. Phase 3 — the local duel (`mp_w225_duel`): left out

**Verdict: the duel is left out of 0.65.6.** It stays as Phase 1 put it in: the pull request's code (items 30-37 and 39) is in the
build, switched **off** by default (`mp_w225_duel`, off; no menu item). The order's rule: a crash or an unkillable enemy not fixed in
the phase leaves the duel out. No duel run crashed, but in nine smoke runs no bandit in a duel was killed: every one the joiner's
blows brought down stayed down, alive, and could not be finished on the bench. The same happens with the duel off (the twin, below),
so it is not the duel's own fault -- but the duel could not be shown to end in a kill, and its rule is exactly that the host keeps the
final word on the death, the body and the loot.

### 5.1 What was built for it [code]

Written and built (p3a), kept out of the commit, in the WO's notes as a patch for a later work order:
- the host's world setting on the mod menu's Gameplay page, near the top: "Local duels (joiner fights run on the joiner's game)",
  host-only, locked on the joiner, remembered (`mod-settings.json` `LocalDuel`), sent to the joiner as a session setting;
- turned off during a fight, a running duel ends at once and the stream takes the copy back;
- never a duel: a quest's arranged fight, a quest skirmish or practice fight, quest mercy or surrender, a scripted scene's body (the
  host refuses the start and the joiner's game holds that enemy off for 60 s); an enemy the host's player also fights was already
  taken back by item 32.

### 5.2 The smoke test [bench]

Scene `w225duel` (tools/rig/scen225.py): a bandit camp set on the joiner's figure, the host 40 m off; the joiner swings (keys, his
window in front) with his weapon kept drawn; rounds by duel, a round passing when any bandit of the camp dies on the host; one round
the host joins midway, one where the enemy is brought low to break, one where the host turns local duels off, and a save and reload
after the last kill.

| run | what changed | duels started on the joiner / shown on the host | blows judged on the host | kills | game exits |
|---|---|---|---|---|---|
| duel1 | the first scene (host 12 m off) | 5 / 4 | 15 (of 165 swings) | 0 | 0 |
| duel2-6 | the scene fixed step by step (host 40 m off; the camp's health lowered; weapon kept drawn; the right camp) | 5-10 / 5-12 a run | 5-23 a run | 0 | 0 |
| duel7 | | 8 / 5 | 18 (bandit 7: 100 -> 10.6 health) | 0 -- three bandits down with health left | 0 |
| duel7tw | **the twin: the duel off** | **0 / 0** | 14 | **0 -- a bandit down with health left** | 0 |
| duel8 | the camp's stamina kept up on the host | 1 / 1 | 2 | 0 -- down after one hit | 0 |
| duel9 | health and stamina set on both copies | 7 / 7 | 13 | 0 -- two down | 0 |

What the logs show: when the joiner's blow brings a bandit low, the joiner's game judges it a **knockdown with no health damage**
(`joiner_said=hp0.00 knockdown=yes`); the host follows the joiner's verdict and takes its own damage back (WO-173's correction,
`retired(-4.74)`); the bandit lies down with health left, out of the fight, and the bench's swinger strikes over a body on the ground
("nothing in front"). A Lua kill on the host does not kill either (`actor:Kill` has no binding; health 0 leaves the body alive). With
the duel off the same knockdown with health left came up (duel7tw). What the smoke test did show: duels start on the joiner's game for
every bandit fighting him, the host shows each one (its moves, guard and place from the joiner's copy), the joiner's blows are judged
on the host, an enemy that also sees the host is handed back to the host (item 32), and no game closed in the ten runs.

Not run: the host joining midway, the break, the off switch and the reload after a kill -- each needed a round to reach a kill.

## 6. Phase 4 — the re-checks

Four scoreboard runs on one bench, one after another (the scoreboard's link plan: the smithy, the village, the tavern at night, low
settings on both copies): the shipped build (`p4`, the pushed 5e12b21), the control (`ctli`: 0.65.5's code with only the bench's
seat field added), the shipped build again, the control again. Then WO-223's camp and WO-224's grab drill on the shipped build.

### 6.1 The scoreboards [bench]

| run | build | place | thing | slide | pulls | flips | lane99 | cost95 (host) | the host held | the joiner held |
|---|---|---|---|---|---|---|---|---|---|---|
| p4s1 | shipped | 90.2 % | 81.8 % | 14 | 0.22 | 0.015 | 749 ms | 10.55 ms | 42 fps (lowest minute 29) | 64 fps |
| ctl1 | control | 83.1 % | 63.4 % | 11 | 0.18 | 0.024 | 865 ms | 7.60 ms | 62 fps (41) | 70 fps |
| p4s2 | shipped | 90.7 % | 82.1 % | 13 | 0.18 | 0.018 | 869 ms | 8.32 ms | 53 fps (39) | 59 fps |
| ctl2 | control | 80.7 % | 78.9 % | 12 | 0.17 | 0.021 | 807 ms | 7.43 ms | 61 fps (42) | 63 fps |

Seated and lying (the same split as §4.2):

| run | build | same object (day / night) | within 0.5 m | sit-downs within 3 s | leaks (requests / combat / walk-off / awake without order) |
|---|---|---|---|---|---|
| p4s1 | shipped | **97.6 %** (99.0 / 94.6) | 99.1 % | 63 of 68 (92.6 %) | 0 / 7 / 2 / 0 |
| ctl1 | control | 5.0 % (day only: no one sat in its tavern) | 71.7 % | -- | -- |
| p4s2 | shipped | **96.0 %** (98.2 / 91.5) | 99.0 % | 64 of 67 (95.5 %) | 0 / 0 / 1 / 0 |
| ctl2 | control | 0.5 % (1.0 / 0.0) | 60.5 % | -- | -- |

- **Seats and beds hold** on both shipped runs: same object 97.6 % and 96.0 % against the control's 5.0 % and 0.5 %; within half a
  metre 99 % against 72 % and 61 %. At night the same object was 94.6 % and 91.5 %, under Phase 2's 95 %: two bodies in each run carry
  the shortfall (p4s2: the scribe at 15.6 %, a guest at 9.1 %; p4s1: a guest at 23.1 %, the woodworker at 36.1 %); the other sleepers
  and guests were at 80-100 %, most at 100 %.
- **Place and thing** rose on both shipped runs (90.2 / 90.7 % against 83.1 / 80.7 %; thing 82 % against 63 / 79 %). Slide,
  pulls and flips are level.
- **The woken copies' own requests**: 73 and 64 asked for (their schedules), all refused by the gate. No copy awake without an
  order (W225-LEAK 0). Walk-offs: 2 and 1, each frozen by the walk-off guard within a second (4.4 s awake).
- **Combat, 7 in p4s1: the brawl.** Two villagers fought a fist-fight on the host (an ordinary village brawl, 4 s) and sat down 20 s
  later. On the joiner, their copies' combat mode -- held for the host's fight since WO-187 -- was not let go when the host's fight
  ended; the carry-out then woke them to sit with combat mode still on, and one played an attack row from its seat 1.3 s after its
  freeze. Its host NPC was not fighting then. This is a combat decision under a woken copy, so it counts against the "0 leaked" rule:
  the carry-out should not wake a copy whose combat mode is still held (or should drop the hold first). Not fixed in this build; it
  goes on the known-issues list. p4s2 had a brawl of three as well and no such span.
- **One context fails to write** on every wake (`crime_ignoreCombat`, in every run since Phase 2, p2s3 included); the other 26 are
  written. Its sibling `crime_ignoreCombatSounds` is written.

### 6.2 The frame rate [bench]

The scoreboard line above reads the host's frame rate lower on the shipped build (42 and 53 fps) than on tonight's controls (62 and
61). Split by scene (the DLL's FRAME lines inside each scene; fps / our main-thread time a frame):

| run | build | host: smithy | village | tavern | joiner: smithy | village | tavern |
|---|---|---|---|---|---|---|---|
| ctl0 (morning) | control, 0.65.5 | 66 / 1.48 ms | 30 / 3.00 | 34 / 2.81 | 89 / 1.34 | 59 / 2.08 | 66 / 2.01 |
| p2s3 | Phase 2 | 65 / 1.46 | 28 / 3.20 | 42 / 2.18 | 88 / 1.43 | 53 / 2.37 | 67 / 2.45 |
| p4s1 | shipped | 63 / 1.49 | 30 / 3.04 | 37 / 2.48 | 87 / 1.46 | 52 / 2.44 | 61 / 2.42 |
| ctl1 | control | 85 / 1.15 | 44 / 1.97 | 63 / 1.40 | 85 / 1.36 | 49 / 2.27 | 79 / 1.29 |
| p4s2 | shipped | 77 / 1.27 | 40 / 2.26 | 51 / 1.80 | 80 / 1.49 | 47 / 2.39 | 56 / 2.47 |
| ctl2 | control | 85 / 1.14 | 47 / 1.80 | 58 / 1.59 | 85 / 1.35 | 50 / 2.42 | 62 / 2.11 |
| p4co | shipped, carry-out off | 66 / 1.44 | 31 / 2.76 | 47 / 1.98 | 90 / 1.42 | 55 / 2.42 | 94 / 1.18 |
| p4tw | **the twin: every WO-225 switch off** | 70 / 1.37 | 46 / 1.80 | 41 / 2.23 | 90 / 1.31 | 85 / 1.05 | 69 / 1.89 |

- **Not the carry-out, and not WO-225's switches**: with the carry-out off (p4co) the host read 47 fps, with every WO-225 switch off
  (p4tw) 51 fps; in both the host trails the in-front joiner in the smithy (66 and 70 against 90).
- **0.65.5 reads as low** in the morning control (ctl0: 66 / 30 / 34), the same code as tonight's controls (85 / 44-47 / 58-63)
  but for the bench's seat field.
- **Not our main-thread time**: the host's own mod time differs by about 1 ms a frame between the slow and the fast runs; the frames
  differ by 10-11 ms in the village and the tavern. Our time grows by about the same factor as the frame (a slower game, not more
  work of ours).
- **The host's window [reasoned]**: the bench keeps the joiner's window in front, and the game slows an unfocused window. In every
  slow run the host is well under the in-front joiner in the quiet smithy (63-77 against 80-90 fps); in the fast runs (ctl1, ctl2)
  the two read the same (85 and 85). Which state a run lands in is not logged; it came up with 0.65.5 as with this build.
- **The joiner's game** -- the window in front, the comparable reading -- is level across the runs in the smithy (80-90 fps) and the
  village (47-59). In the tavern it is lower with carry-out on (56-67 against 62-79 for the controls; 94 with carry-out off, where no
  one sat at night): the joiner's game now animates the guests who sit and the sleepers instead of holding them frozen, as a
  single-player game does with its own tavern.

Verdict: no frame-rate regression is shown by a reading that compares like with like; the host's low readings are a bench state that
0.65.5 shows as well, not attributed to a cause. The maintainer decides before the installer goes to testers.

### 6.3 The fight and grab scenes [bench]

| run | scene | result | why |
|---|---|---|---|
| p4sc-camp | WO-223's camp (`w223camp`, 5 runs, 12 s) | **not run**: 0 fights in 5 | the bench could not bring the joiner's window to the front ("refused by the window manager", five times from 02:55); the scene's swings are keys, sent only to a window in front |
| p4sc-grab | WO-224's grab drill (`w224grab`, the host, 20 grabs) | **not run**: no clinch | the same: the grab is a key |

Windows refused every focus change from 02:55 on (the bench PC, unattended in the night); the earlier scoreboard runs need no keys.
The camp's and the grab's re-check is left to the testers (the tester script's scene E) and to the next bench session with a window
that can come to the front. WO-222's and WO-223's scoreboard scenes (the smithy, the village, the tavern) ran in all four runs above.

## 7. The installer, and the official check on it

Built from a clean clone of the release commit (`d00eeab`; the maintainer's uncommitted files and untracked folders not in it, the
start saves copied in), by `tools/Build-Installer.ps1 -Version 0.65.6 -ReleaseCandidate`, with the project's signing key given to
that one build process only. Local only: no tag, no GitHub release.

- **`KingdomComeTogether-Setup-0.65.6-d00eeab-2611301309.exe`**, 108,369,093 bytes (103.3 MB), SHA-256
  `d4d0ddedd6cfe30db53b119fef008ac121f728ce9e20ba85f5a9662f9347fc80`. Build id `d00eeab-2611301309`.
- **A release candidate, not soak-tested** (the build log and the installer's verify file say so).
- **Every gate of the build passed**: the setup cases 41 of 41, the relay's tests, the relay fault-mode gate (37 of 37), the
  no-input-tooling, no-screenshot and no-input-capture gates over 1,039 files, the script pak rebuilt from its sources, and the **live
  save round trip** on one bench copy (a throwaway save; drawn before, drawn after a save and a reload, the save's health ok, no stuck
  fight): PASS. The real saves' hashes were unchanged after it. The offline gates on the release tree before the commit: 103 of 103.
- **The official check on the release payload** (the build's own step, then again by hand with the checker's own command): the build
  signed its 13 files and read back **"Official build 0.65.6 (signed by the project's key; every file as signed)"**. The same payload
  asked as another build id reads "Unofficial build — not made by Kingdom Come: Together (the signature is for 0.65.6 build
  d00eeab-2611301309, this is 0.65.6 build 0000000-0000000000)".
- **Before it goes to testers**: the host's frame-rate reading on the bench (section 6.2) is the maintainer's call; the installer
  was built as the order says, with it stated here and in the release notes.


## 8. README status for 0.65.6 (for the maintainer to paste)

`README.md` is the maintainer's and was not touched. The block below is WO-224's proposed block (section 10 of its findings) with
this work order's changes; it replaces the README's release badge line, its "Where it's at" table and the "As of" line, and keeps the
Known Issues link.

The badge (line 11 of the README):

```html
<a href="https://github.com/DeepFriedDepp/KingdomCome-Together/releases/latest"><img alt="Latest release" src="https://img.shields.io/badge/latest%20release-v0.65.6-8a3324?style=flat-square"></a>
```

The table and the two lines under it:

```markdown
| Works well | Works, but rough | Not yet |
|---|---|---|
| Joining a friend's world with your own character, or a new one | Joining each other's conversations: you listen in and vote on answers, but the camera and keys can misbehave | Playing far apart (you are kept within about 650 m) |
| Seeing each other: walking, riding, clothes, weapons | Walking villagers walk on their own feet on the partner's screen, but not always in the same place | Shared chests and shop stock (each player has their own) |
| Villagers sit, eat and sleep on the same seat or bed on both screens | Some villagers stand idle, or work without their tools, where the host sees them busy | Road encounters matching on both screens |
| Fighting the same enemies: hits, flinches, knockdowns and deaths show for both | An enemy the joiner knocks down may stay down, alive | Stolen marks on shared items |
| Enemies notice and fight both players | Grabs in fights: both of you are held and see it; the strike out of a grab is a plain one for the joiner | The regular (non-Modding-Tools) game |
| Shared quests: either of you can move a quest forward | Enemy combos play as the same chain on both screens; a finisher is sometimes a plain blow, and some blows on the joiner are still the host's call | |
| Looting bodies and dropping items for each other | Cutscenes play for both, but one can leave the partner on a black screen for a while | |
| Sleeping together, one shared clock | The joiner's game can close now and then | |
| Crime: the host's guards judge both of you | Bows and crossbows: the shot shows, the draw and aim don't | |
| A horse for each player; trading as the partner | Carts follow about a metre off; lip sync, voice chat and dice between players are unpolished | |
| Every build says whether it is official | | |

<sub>As of release 0.65.6.</sub>

The full, current list lives in **[Known issues](docs/KNOWN-ISSUES.md)**. What changed in each build is on the
**[releases page](https://github.com/DeepFriedDepp/KingdomCome-Together/releases)**.
```

What backs each changed line (the others are carried over from WO-224's block and its backing, unchanged by this work order):

| line | backed by |
|---|---|
| Villagers sit, eat and sleep on the same seat or bed | section 4.2: on the committed build 98.4 % of seated and lying samples on the same object, 99.5 % within 0.5 m, day and night; the twin 14.6 %; section 6's scoreboard runs |
| Walking villagers, not always in the same place | section 6's scoreboard runs: "the rest" (not seated or lying) within 0.5 m on the final build beside the control |
| An enemy the joiner knocks down may stay down, alive | section 5.2 (and the twin there: also with the duel off) |
| The joiner's game can close now and then | section 4.2 (one close in p2s2; WO-223's runs had the same kind); "after people die near him" dropped: no such close was seen here |
