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
| 1 — the compatible fixes | 1–8 | 09:43 | 11:55 | every item judged (§3); the proof's counts 0 and 0 (the twin 10 and 84); committed and pushed |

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
