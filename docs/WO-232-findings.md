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
`mp_w232_quest_step`, `mp_w232_scene_tail`, `mp_w232_follow_wait`, `mp_w232_talk_near`, `mp_w232_clock_stands`,
`mp_w232_video_own`, `mp_w232_null_target`.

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

### 2.2 "For Victory!" (M09) [bench] [code]

Runs `p2-m09_h` (the record as it is, build `p1o`), `p2-m09_hc` and `p2-m09_jc` (the record forgotten, build `p1p`; the second with the joiner as the bench's leader). The clock: 0.03–0.18 game minutes at every hand-off on `p1p` (both runs), 2–12 on `p1o` (the twin: the switch absent). The joiner-led run met the same three bench limits as the host-led ones; its checkpoint mismatches were the night's own three States (the joiner's game had finished the forced sleep, the host's had not), put back toward the host every two minutes.

| what the bench saw | cause | what was done |
|---|---|---|
| the two clocks 2–12 game minutes apart at every hand-off before the night (`p2-m09_h`) | at the quest's start the host's game holds its clock (one value, 94 readings over 20 minutes); the host's agent still told the joiner "running at 15", so the joiner's clock ran on and the mod's pull-back reset it once a minute | `mp_w232_clock_stands`: the host tells "ratio 0" while its game's fresh readings have not moved for 20 s; the joiner's clock stands at the host's value (set when more than 20 game s apart). `p2-m09_hc`: 0.18 min at the same hand-offs (the twin is `p2-m09_h`, the same steps without the mechanism) |
| no talk the bench asked for started on the host after the quest's start or the feast (Osina, Ptacek): "requested dialog", never started, the clock held | the quest's own forced talks wait their turn at those points | the bench lets the quest play them (scene steps) from the next run on |
| the host's game stuck in the quest's "stop crime" fader before the forced sleep (both runs): its content ended, its finish never came; the night's scene and the march waited behind it on the host's game, which the joiner played alone (pair 27 m, checkpoints put back) | the quest's stop-crime node waits for its "reactors"; the bench reaches the night by the quest's own triggers without the evening that comes before it [reasoned]; the mod holds nothing there (the scene's holder is the quest's) | known issue for the bench's staging; not seen in a played evening |
| `Game.SetWantedLevel` (in Warhorse's reference) | not registered in this build (nil) | the record stays the game's own: pay or serve |

### 2.3 Bohuta's stretch (M10) [bench], out of scope

Run `p2-m10_wc` (build `p1p`): the host plays Bohuta, the joiner watches. The order leaves the joiner in other-character stretches
out of scope; what the bench saw is written down, nothing was changed:

- the host's game spends minutes in Bohuta's forced talks (the Zelejov innkeeper; Zizka after the fight), and the quest's next scene
  waits behind each talk on the host's game; the joiner's game played those scenes alone, through its own copy of the quest, while
  the host's game was still in the talk (`bohutaNebakov`, `pistaRelease`; the first played on the host's game too, two minutes later);
- so the joiner's copy of Bohuta's story runs ahead: one of its timers ended there first and was dropped (`WO200-QUIET`, 1);
- the joiner's input was held twice (2.2 s, 0.5 s) while the host played Bohuta (the stretch's designed hold);
- the two clocks 0.00–0.45 game minutes apart; no checkpoint mismatch; no crash.

### 2.4 The defence of Nebakov, the evening and the night (M11) [bench] [code]

Runs `p2-m11_hc` (the host leads) and `p2-m11_jc` (the joiner leads), build `p1p`; `p2-m11_hq` (the host leads), build `p1q`.

| what the bench saw | cause | what was done |
|---|---|---|
| the two clocks 9.3 game minutes apart after the night, both runs on `p1p` | the enemy army's scene sets the time of day (559 game s on) on the host's game while its clock stands for the scene; the joiner's game rightly leaves the setting to the host's clock, but stood with the host's pause, and the old rule "no correction while it stands" also kept out the new set to the host's value | `w232_clock_stands`: the set to the standing host's value goes before that rule (a set, never a running ratio); `p2-m11_hq` (`p1q`): 0.00 game minutes after the night, the joiner set 562 game s on to the host's value; twin = the two `p1p` runs (9.32, 9.37) |
| the joiner's game never played the enemy army's scene (2 of 3 runs, `p2-m11_jc` and `p2-m11_hq`) | the joiner's own story started the nightmare video 21 s before the host's; the mod looks for "this game's own copy" only 10 s either side of the host's start, so it played a second copy over the joiner's own and ended it on the host's beat; the game's own video then never ended, and the scene its story queued behind it waited for good (in `p2-m11_hc` the host's start came first: fine) | `w232_video_own`: a video of that name still playing here is this game's copy `p2-m11_hr` (`p1r`): the joiner's own video had played 20.7 s when the host's began; no copy over it; it ended its own way and the enemy army's scene played on both games, the night's hand-off passed every check; twin = `p2-m11_jc` (`p1p`) and `p2-m11_hq` (`p1q`), the switch absent |
| the hospital brawl after Klara's talk, the host leading: the joiner's copy of the quest called the brawl over 34 s before the host's game did (one checkpoint put it back, then the host's steps followed) | the copy's own logic, with nobody of its game in the brawl | written down; nothing shown on the joiner's screen |
| the same brawl, the joiner leading Klara's talk: the brawl ran on the host's game against the host's own character (two minutes; the bench's host stood and lost), while on the joiner's game it ended at once; every checkpoint put the joiner's quest back until the host's brawl ended | the quest's brawl is with "the player", and the host's game runs the quest | Known Issue (a fight the joiner should have needs the duel exception's path; past this run's two-hour rule): the host starts Klara's talk |
| the host's game closed once at the battle's start trigger (`p2-m11_hc`, 11:36): the game's own Lua "attempt to concatenate a nil value", fatal, on an AI thread, while the battle's ground was switched in | not found: the game's own Lua, on a thread that is not the main one; no frame of the mod in the stack | the same trigger in three more runs (`p2-m11_jc`, `p2-m11_hq`, `p2-m11_hr`): no crash of the host's game; the report kept |
| the joiner's game closed at the battle's start in all three runs that reached it (`p2-m11_jc`, `p2-m11_hq`, `p2-m11_hr`; one stack, `CombatModule.dll+0xcedb1`, the main thread) | the battle's soldiers are frozen as copies at once on the joiner's game; for 27 of them the engine could not set up their combat actor there (none on the host's game); a defender's copy chose one of them as its target by itself (on the host's game the same defender fought another), and the game's own code takes a branch on such a target that uses the missing actor (`CombatModule.dll+0xde655`) | `w232_null_target` (`w232nt.cpp`): the game's own branch for "no target", one byte of that jump, the bytes around it checked first (another build is left alone); see 2.5 |

### 2.5 The siege (M11, the battle) [bench] [code]

Runs `p2-siege1` and `p2-siege2`, build `p1s` (`w232_null_target` on), the save before the battle (`permanent412`), the bench's two
players standing in the fortress and fighting nobody; measured over the battle.

| | `p2-siege1` | `p2-siege2` |
|---|---|---|
| played to its end | **yes**: the gate broken, the attackers inside killed (8 → 0), the fortress's objective done; the god-finger scene played and ended on both games (host 13:57:01.3, joiner 13:57:01.4), 13 minutes after the battle began | **no**: the joiner's game closed 10 s after the battle began (below) |
| the same outcome on both games | yes (every quest State of the battle the same; the deaths the same at every 30 s compare, none on one game only) | — |
| frame rate (host / joiner) | 29–30 / 30 | 29 / 30 until the crash |
| the joiner's queue (`MP-W207-Q`, the worst of lag, Lua and pipe) | p50 0, p95 0.5 s, p99 6.4 s, max 9.6 s | at most 5.6 s until the crash |
| allies attacking a player | none on either game; only the attackers chose a player (22 host, 28 joiner) | — |
| soldiers whose combat actor the joiner's engine could not set up | 34 (the copies parked, `WO215-GHOST`) | 11, nearly all archers and crossbowmen of the ranged groups |
| a crash | none | the joiner's game: `CombatModule.dll+0x15ab4c`, the main thread, a null read |

**The battle's crash on the joiner, a second place.** The first place (`+0xde655`, 3 of 3 runs before the guard) did not come back in
either run. In `p2-siege2` the joiner's game closed at another place of the same kind: the aim of a ranged soldier's copy is worked out
from a part of a combat actor the engine never set up on that game (`+0x15ab38` tests it for null and reads it anyway). The cause is the
same: battle soldiers whose combat actors the joiner's engine fails to set up (on the host's game none fail). Why they fail on the
joiner's game only was not found in this run's two hours for this fault; it is in Known Issues. With the guard the joiner's game
survived the battle's start once in two runs; without it, none of three.

**The leash, falls, people streamed.** The two players stood 1.5–2.2 m apart all through both runs; no fall; the bench measured the
NPC rows per stats line but not who was on screen, and empty bodies and T-poses were not counted (out of scope for this order).


## 3. Phase 3 — dice

### 3.1 The joiner's game against an NPC (`mp_w232_dice_npc`) [field] [bench] [code]

**What was wrong.** In the 0.66.6 field session the joiner talked to a seated dice player, took the dice rows, and no table opened. His
copy of the NPC was awake for the conversation with its own schedule refused (WO-221 B, 0.65.0), and the table's own behaviour asks
the copy to sit and play *as that schedule*; the refusal turned it down thousands of times.

**What changed since the earlier work order.** WO-144 (0.42) let a copy keep its brain for the game. WO-221 B, months later, refused
every request of a copy's schedule during a conversation, and the table's requests are such requests. Now the host decides (AGENTS.md
rule 4). When the dice dialogue on the joiner's game reaches the game's start, the joiner asks the host for a dice order for that copy.
The host gives the order only for its own NPC, held for that joiner's conversation; meanwhile the NPC sits at its table in the host's
world. With the order, the mod lets the table's own requests of the copy through, and every other decision of the copy stays blocked.
The order ends with the conversation. A second fault came up on the bench and was fixed: when a quest's talk (the Nebakov soldier's)
goes on into the game's own dice dialogue, that dialogue's game start went unseen, and only a second talk opened the table. The stake:
the joiner's purse moves by his own game's table, and the host moves the purse of its NPC by the same amount, once.

Runs at `tneb_cverk` (the copy of `save410`). The bench plays with its keys and forces the throws to six 1s.

| run | build | the table after the game's start | the whole game | the stake | the host's screen | the NPC after |
|---|---|---|---|---|---|---|
| `dkb9` | `p1t` | the same second | to its end | the joiner lost 5 (6000 → 5995), **the host's NPC not paid**: the money call failed on an NPC | no scene, no fade | free 1 s after |
| `dkca` | `p1u` | the same second | to its end | the joiner won 5 (6000 → 6005); the host's NPC paid 5 (416.30 → 411.30) | no scene | free; then the joiner's game closed on the **bench's own** dice-forcing call, sent as the game was ending (the mod never makes that call) |
| `dkcb` | `p1u` | the same second | to its end | the joiner won 5 (6000 → 6005); the host's NPC paid 5 (416.30 → 411.30; both games read 411) | no scene, his HUD up; he sees his partner seated across the soldier | free 1 s after |
| `dkcc` | `p1u` | the same second | to its end | the joiner won 5 (6000 → 6005); the host's NPC paid 5 (416.30 → 411.30; both games read 411) | no scene | free 1 s after |
| `dkcd` | `p1u` | the same second | to its end | the joiner won 5 (6000 → 6005); the host's NPC paid 5 (416.30 → 411.30; both games read 411) | no scene | free 1 s after |
| twin `dkbtw` | `p1t`, switch off | **no table** on either of two talks; the table's requests of the copy refused | — | no money moved | no scene | — |

**The host's own game against an NPC** (`dkch2`, `p1u`): as before. The host took "without a badge" and the beggar's game: the table
opened, the game was played to its end, he lost 3 (6471 → 6468) and the NPC took it in his world (416 → 419); the joiner's screen
showed nothing of it. (The first try, `dkch`, chose "with a badge"; the host's Henry has none, and the game's own dialogue asks
"do you have such a badge?" and goes back to the choice, again and again. That was the bench's choice, not the mod's.)

