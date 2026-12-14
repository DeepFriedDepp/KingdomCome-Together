# WO-232 — duels, the road through the siege, dice (findings so far)

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of an earlier session, [bench] measured on the bench (two copies of the
game on the maintainer's PC, joined through our relay with the field224 link plan: delay, jitter and two short stalls a minute),
[frames] seen in frames of the two bench windows, [reasoned] an inference, said as one. "Shipped" is a build with every switch on;
"the twin" is the same build with the named switch off (`KCDMP_TEST_W232_OFF`). Run names are the bench's own; their logs, frames
and sheets are in the WO's notes. Every run loads a copy of a save in the bench's throwaway slot; the real saves were only read.

This file grows phase by phase; the version line and the closing sections come with Phase 6.

Every WO-232 mechanism is **on** by default, each with a console switch; `mp_w232_status` lists them:
`mp_w232_duel_fast`, `mp_w232_duel_reach`, `mp_w232_duel_weapon`, `mp_w232_duel_clinch_idle`, `mp_w232_duel_half`,
`mp_w232_quest_step`, `mp_w232_scene_tail`, `mp_w232_follow_wait`, `mp_w232_talk_near`.

## 0. The schedule as it went

Hour 0 was 16:49 (2026-12-13, Pacific time). Times are the bench PC's clock.

| phase | latest end | what happened |
|---|---|---|
| 0 | 18:19 | the no-input-capture gate at hour 0 (PASS, 16:50); the saves backed up and listed; the control run on `main`'s code (scoreboard 12 of 12) 16:54–17:33; the helpers' first briefs. Ended 17:34 |
| 1 | 22:19 | built from 17:08 (`p1a`–`p1i`); the bench's own faults (input, armour, pace) cost most of the phase; the last duel set ended 02:29, **4 h 10 min past the phase's end**, and the gates and push followed |

## 1. Phase 1 — duels

### 1.1 What was wrong, and why [field] [bench] [code]

- **Blows that did not count.** The attacker's game sent its claim only after a 0.6 s measure and only when the blow had cost
  health ("no damage, nothing sent"); a blow the engine charged to stamina first (both engines do, until stamina runs out) was never
  judged. The defender's game then waited 800 ms to read the damage before it sent its verdict back.
- **The verdict late.** That 800 ms wait plus the link: about a second before the attacker saw what his blow did.
- **Blows thrown away.** The defender's reach test dropped a blow the attacker's engine had seen land when the two figures stood a
  little further apart on the defender's screen.
- **A sword judged as a fist.** The figure's weapon slot was read stale on the defender's game (WeaponClasses).
- **Fists were one grab after another.** The game grabs automatically under ~1.1 m; a clinch the mod ended was re-grabbed 17 ms
  later, because the duel's pause began only at the next poll.
- **The clinch's strike.** The winner's strike out of a clinch played on his own screen; his partner's figure there did not play
  the loser's half.

### 1.2 What was built [code]

- **`mp_w232_duel_fast`**: the claim leaves as soon as the blow has landed (two frames, at most 0.25 s), a blow that cost nothing is
  still judged, close blows are not merged into one; the defender's first verdict goes back at once (`W232-JUDGE`/`W232-SHOWN`), and
  the damage read follows as before (a different final verdict is a `W232-CORRECT`).
- **`mp_w232_duel_reach`**: a duel blow the attacker's engine saw land is kept by the defender's reach test (limit 3.4 m).
- **`mp_w232_duel_weapon`**: the figure's weapon slot is read again by its engine before a duel blow is judged.
- **`mp_w232_duel_clinch_idle`**: a clinch neither player acts in for 4 s is broken for both, and a clinch the mod ends starts the
  duel's pause at once (no re-grab 17 ms later).
- **`mp_w232_duel_half`**: when a player wins a clinch, his partner's figure on his own screen plays the game's own loser's half
  (the engine's pair call with the figure as victim only, in a duel only).

### 1.3 Results against the bars [bench]

Staging: the pair from the field's saves; both players dressed in the same villager clothing before each duel (the host's save wears
plate, and the game's own armour rule makes the joiner's blows cost stamina only: run `p1d-du`, frames in the notes); health set
low after the duel begins so it ends by knockout in 1–2 minutes. Sword at 1.6 m, fists at 0.9 m.

| bar | result | |
|---|---|---|
| 10 sword + 10 fist duels, challenge from each side in turn | 20 of 20 ran (`p1j-du`), 20 knockouts | met |
| the same loser on both screens | 20 of 20 (and 20 of 20 in `p1f-du`) | met |
| unblocked connecting blows take health | 96.4 % (`p1j-du`), 97.2 % (`p1f-du`) | met (≥ 90 %) |
| blows missed | 0 of 143 | met (< 5 %) |
| verdict median ≤ 300 ms, worst ≤ 500 ms, ≥ 60 blows | median 141 ms, worst 703 ms (143 blows) | **worst not met raw** — see below |
| corrected first verdicts | 0 of 143 | met (< 5 %) |
| ≥ 12 judged blows a minute in every duel | 11 of 20 duels; lowest 8.0 | **not met** — the bench's pace, see below |
| 12 clinches (6 each way) within 0.5 m with the loser's half and frames | host 13, joiner 13 over `p1e-cl`, `p1f-cl`, `p1h-cl`; the gap between each player and his figure on the other screen 0.00 m in every round | met |
| a clinch ends within 5 s of no action, 6 of 6 | 4.1–4.8 s, 15 of 15 over `p1e`–`p1i` | met |
| a refused grab recovers within 3 s, 3 of 3 | not staged — see below | **not shown** |
| fists: punches and clinches a minute within a quarter of the game's own NPC fist fight | the NPC fight measure did not land (see below) | **not shown yet** |
| WO-226's bars | same loser, knockout and yield ends, no one hurt outside the duel: held in every run | met |
| the twins fail | duel twin (all W232 off, `p1e-td`): verdict median 1,000 ms, worst 1,078 ms, no first verdict; clinch twin (`p1e-tc`): clinches held 10–23 s | met |

- **The two slow verdicts** both crossed one of the link plan's stalls: in duel 7 the verdict left the joiner's game 16 ms after
  the blow and reached the host's 620 ms later; in duel 14 the joiner's blow reached the host's game 600 ms after its claim. Without
  the stalls the worst is 500 ms (`p1f-du`: 562 ms, one blow, the same cause).
- **Blows a minute** is the bench's pace, not the mod's: every blow the bench sent was judged (missed 0), and the bench's turn takes
  1.8–3.8 s (bring a window to the front, step, swing, hold a block). The duels under 12 lost 20–30 s once to the bench re-facing the
  pair (it waited on two agent replies while the host's agent was busy). Fixed in the bench (the pair's places are read beside the
  fighting); the duel set is run again with Phase 5's re-checks.
- **The forced refusal** could not be staged: at clinch range the host's own engine starts a clinch with the joiner's figure about
  5 s after each one ends (every ~9 s, in the twin too: the game's), so the joiner's grab always lands inside an engine clinch.
- **The NPC fist fight**: the first try's bandit never came to the host (65 punches at a rock); the measure is run again against a
  villager at arm's length with the next build.
- **Items 6–7** (the perfect-block cue, the riposte) are not built yet: Phase 1 ended 4 h past its time and Phases 2 and 3.A come
  first. If the hours run short they go fifth in the order's cut order, after "DARK", the codex entries, the objective's place and
  the joiner's own knock-out.

## 2. Phase 2 — the road through the siege

The bench plays each quest from the maintainer's permanent save (a copy in the throwaway slot), staged step by step with the game's own
quest triggers, and checks every hand-off (pair within 5 m, one clock within 2 game minutes, every actor of the step with a body on
both screens within 60 m, each scene once on each game, the HUD back, no hold line, no checkpoint mismatch, no host-differs
drop, no backward progress, no crash). The product is `docs/ROAD-AHEAD-0.67.0.md`.

### 2.1 "Necessary Evil" (M08) [bench] [code]

Runs `p2-m08_h` … `p2-m08_h5` (host leads) and `p2-m08_j` … `p2-m08_j4` (the joiner leads the talk and the walk-in).

| what the bench saw | cause | what was done |
|---|---|---|
| the joiner's `tourToSemin` one state ahead of the host's, put back at each checkpoint | the joiner's own world stepped it 2→3, then the host's `Exec 2→3` arrived and stepped it again (3→4); in one run the two came 150 ms apart, between the agent's read and its pulse | `mp_w232_quest_step`: a host step is not made on a copy already past it (its own world stepped it in the last 30 s, or it is on the host's new value); the DLL checks the host's old value on the engine thread together with the pulse (apply flag 2) |
| the story talk with Hasek kept back 0.5–7 s (a hold line) | the talk waited for the end of the joiner's copy of the arrival cutscene, for a partner 10 m off, or for one whose distance was read before the story moved the host 124 m | `mp_w232_scene_tail` (the tail of a scene whose content ended, or the joiner's copy of the same scene up to 3 s behind, does not hold it), `mp_w232_talk_near` (a free partner within 12 m, or right after the story moved this player, does not hold it): the talk starts, the partner joins as a listener |
| the joiner left 101 m behind after the opening fade | the host sends no position under a fade (7.3 s); the follow read the old place and saw no move | `mp_w232_follow_wait`: after any scene that moved the host the joiner waits up to 8 s for the host's new place |
| a quest timer of the joiner's dropped with no host change in 30 s ("host-differs") | the host had set the same State 2.5 min earlier and the joiner held that value | counted as agreed when every State of the drop still holds the host's value |
| the joiner's HUD hidden for 6.5 min after a card and the talk that followed it on his game (setting on, element shown, 0 of 3 parts) | the game's talk hid the parts; the give-back set only the setting and the element | the give-back shows the parts the HUD had at its last good read (as the listen's end already did) |
| the card "preparing for the tour" on one screen only | it belongs to the Ptacek talk's own branch on the talker's game; the mod shares cutscenes, not a card a talk starts | known issue, with advice in the road document |
| the joiner's Ptacek hidden (`IsHidden`) from the escort's start to the end of the raid, 4 of 7 runs; the host's shown | no hide of the mod's is logged for him; the escort hides its riders and shows them again in the host's world; the NPC stream carries no hidden bit, so the showing never reaches the joiner's copy [reasoned] | known issue: a hidden bit in the NPC stream is the fix (about 2 h with its checks), over the order's two hours for one fault |
| the joiner's game never loaded the burning cutscene (1 of 7: the run where the guard held the wanted host and the joiner's escort timers went their own way); held 30 s, then placed | its layer was never switched on in his world (in the other runs the game activates the scene's profile first) | known issue |
| the host's guard arrest right after the Ptacek talk (the host is wanted at Trosky in this save): the pair 106 m (`p2-m08_h4`) and 20 m (`p2-m08_j4`) apart at the hand-off | the game's own punishment system (`arrestdialogue.straze__zatykaci_chat`, then louder barks) | the order's twice: as is (4 runs) and "cleared" with the game's own forgetting to 122 people within 400 m (`p2-m08_h5`): the guard came anyway, so the forgetting does not clear a warrant; the advice is to pay or serve the sentence first (not played on the bench) |
| two crime-stop States put back by a checkpoint 12 s after the host's changes reached the joiner | the joiner's node woke up for the host's change and reset itself [reasoned] | corrected by the checkpoint; nothing a player sees |


**M08 on the last build (`p1o`, `p2-m08_h5`, host leads):** every hand-off met except the opening (the bench's own staging
fader, played on the host only) and the last (Ptacek hidden on the joiner, a known issue above): held 0, mismatch 0, host-differs
0, the pair 0.0–1.7 m, one clock, no crash. The joiner-led order on the last build is `p2-m08_j4` (`p1n`, which lacks only the
"just moved" rule): held 0 and mismatch 0 at every hand-off; its fails are the guard (pair 20 m), the joiner's own escort timer
while the host was held (one host-differs) and the burning not loaded (known issue).
