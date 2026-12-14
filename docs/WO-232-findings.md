# WO-232 — duels, the road through the siege, dice (findings so far)

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of an earlier session, [bench] measured on the bench (two copies of the
game on the maintainer's PC, joined through our relay with the field224 link plan: delay, jitter and two short stalls a minute),
[frames] seen in frames of the two bench windows, [reasoned] an inference, said as one. "Shipped" is a build with every switch on;
"the twin" is the same build with the named switch off (`KCDMP_TEST_W232_OFF`). Run names are the bench's own; their logs, frames
and sheets are in the WO's notes. Every run loads a copy of a save in the bench's throwaway slot; the real saves were only read.

This file grows phase by phase; the version line and the closing sections come with Phase 6.

Every WO-232 mechanism is **on** by default, each with a console switch; `mp_w232_status` lists them:
`mp_w232_duel_fast`, `mp_w232_duel_reach`, `mp_w232_duel_weapon`, `mp_w232_duel_clinch_idle`, `mp_w232_duel_half`.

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
