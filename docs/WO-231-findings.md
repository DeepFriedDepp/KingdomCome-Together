# WO-231 — 0.66.9: whoever starts it leads it (story conversations, places walked into, and the marks of the 0.66.6 session)

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of the 0.66.6 session (2026-12-12, 21:02–23:49), [bench] measured on
the bench (two copies of the game on the maintainer's PC, joined through our relay), [frames] seen in frames of the two bench
windows, [reasoned] an inference, said as one. "Shipped" is a build with every switch on; "the twin" is the same build with the
named switch off (`KCDMP_TEST_W231_OFF`). "Control" is `main` as the order found it (`d3482a9`, 0.66.6's code). Run names are the
bench's own; their logs, frames and sheets are in the WO's notes. The host's saves of the field session were only read; every run
loads a copy of one in the bench's throwaway slot.

Every WO-231 mechanism is **on** by default, each with a console switch; `mp_w231_status` lists them:
`mp_w231_story_talk`, `mp_w231_entry_counts`, `mp_w231_step_once`, `mp_w231_hud_back`, `mp_w231_dice_own`,
`mp_w231_npc_defence`, `mp_w231_ko_body`.

## 0. The schedule as it went

_To come with the work order's last push._

## 1. Conduct

- **Helpers** (Sonnet 5.5, eleven briefs, each opening with the two absolute rules and "roles only"): H1 checked every line of the
  order's "Why" against the two field bundles (all confirmed; nine read differently, listed in the sections below); H2 read the
  quest data of the field's stretch (the escort, the race, the healer, the report); H3 mapped the code each phase touches; H4 wrote
  the bench scenarios (eleven: the Trosky and Nebakov talks by each player, the healer, dice by each player, the host's duel and
  choke, the walk-ins); H5 sorted the game's area triggers into story places and own places (section 7); H6 read the dice chain
  and the takedown (sections 5 and 6); H7, H8 and H9 drafted the HUD return (Lua and agent), the dice rule (agent) and the NPC's
  blocks (DLL and agent) — each draft was read line by line and merged by the main programmer, who built and tested everything;
  H10 read the objective's place (section 8, its notes were lost with its worktree; the facts are in the WO's notes); H11 traced
  the choked man (section 6). No helper compiled, ran a gate, touched the bench, a game or a save, committed or pushed, or used a
  keyboard or mouse tool.
- Keys were sent to the two bench windows only, by the bench's own tools (send only; nothing reads input). Every screenshot is of
  a bench window.
- The field bundles were read for counts, clock times and the game's own names; nothing of them is quoted that names a person.
- Real saves were only read: one verified backup at the start (1,170 files), each run's copies in the bench's throwaway slot, and
  after every bench run the real saves against the start list (section 11).

## 2. A — story conversations the joiner started (`mp_w231_story_talk`)

### 2.1 What the field session showed, and why [field] [code]

Every line the order quotes is in the bundles as quoted (the gate lines are in the host's log). What they add up to:

- The joiner's talk with Ptacek set off a **travel** (to Nebakov at 23:09:54, back to Trosky at 23:43:46). The travel's chain then
  **enqueued the story's next conversation by itself** (a forced dialogue: the welcome at Nebakov's gate; `ptacekforcepo_ft` and
  Bergov's report at Trosky). On the joiner's game that conversation started the moment his copy of the travel closed — 5 s
  (Nebakov) and 8 s (Trosky) before the host's travel had ended, while the host stood in the travel's black 1,400 m away. In the
  host's world the same start was refused (`host-dialogue DialogueStarter`: a conversation is its talker's, and the host's world
  never takes the joiner's), which is right, so the host could only listen in — late, from 106 m, or not at all (the report:
  offered, never joined; the joiner was 106 m from the host in a line that moved the talker).
- At Trosky the host was **wanted in his own world** (the game's bark `npc_vidi_hledaneho_hrace_vytrznosti`). A guard opened the
  game's arrest chat on him at 23:44:25 while he listened; a listener's keys are the listen's, the chat went unanswered, the guard
  escalated, and a fight followed (`MP-DMG` 23:45:09).

### 2.2 What was built [code]

The rule (the maintainer's, 2026-12-13): **whoever's step starts a story conversation leads it; the other is brought beside him and
follows.**

- **The hold** (the DLL, on the talker's game). A forced or fader dialogue of a story module (not `open_world`: barks, crime,
  minigames never wait), started through its input port on the talker's own game, is kept back while the agent says the partner is
  not beside him (in a travel, a fader, a load, or more than 5 m away). It is started by the DLL itself on the engine's main thread,
  through the node's own port, when he is — with the quest context it was asked in (its closure; run `p1b-tj3` showed a start
  released without it being refused as a stray bark). At most 45 s; the agent can let it go sooner.
- **The bring** (the agent). The talker's game sends its place; the partner's game, once out of its own travel, fader or load, puts
  him beside the talker (WO-229's placer, off a horse first). If the partner is free and still not beside, the talker sends his
  place again, 4 s apart, three times at most (run `p1f-rm1`: a scene moved the talker 84 m after the first send); after that the
  conversation starts without him and he listens from where it is.
- **Nothing of the mod moves a player** who is in a conversation or listens to one (the scene follow and WO-228's place-at-host
  wait for its end).
- **A guard who stops the listener** (the game's arrest chat with him begins): his listen ends at once, without a toast, and he
  answers the guard himself; the partner's conversation goes on. The mod does not join him to a conversation by itself while the
  guard still deals with him (a punishment line in the last 30 s); "Join conversation" by hand is never held. Tried first and
  dropped (builds `p1c`–`p1e`): making the people around a listener not perceive him — a guard who had recognised the host before
  the listen arrested him all the same (section 2.3), and it would have hidden a player's own crimes.
- **One clock**: a host who listens holds his world's clock as in a talk of his own (WO-230's rule, unchanged).
- **Codex entries for both**: not done (no single line carries them; the order allowed it only as a single line).

### 2.3 Results against the bars [bench]

The scenario is the field's own: the pair from a copy of the host's save of that evening (`save410`, 23:33), the quest staged to
the departure talk (one State of the quest pulsed in the host's world, as the field's Klara scene did), Ptacek waiting at the
stables; the talker talks to him, the other stands 30–100 m away. The host of that save is wanted at Trosky in his own world, so
every run meets the field's guard.

| run | build | leads | what happened |
|---|---|---|---|
| `p1f-tj1` | p1f | joiner | travel on both; the forced talk kept back 24.0 s (until the host had arrived beside him), then the report via Bergov's fader on both. The guard's arrest chat began 6.9 s into the host's first listen (4 lines in, 3 voiced): the listen ended at once ("arrest"), no escalation, no hit. The host then stood in the guard's chat (the bench answers nobody), so he did not listen to the report. |
| `p1f-tj2` | p1f | joiner | kept back 21.7 s, the host brought 1,523 m to 0.0 m; arrest chat at listen 1's start → ended "arrest"; the guard's chat ended by itself, and the host listened to the **whole report: 85.9 s, 19 of 19 lines voiced, 2 decisions**. HUD back. |
| `p1f-tj3` | p1f | joiner | kept back 20.6 s; listen 1 ended "arrest" at 6.2 s; **9.5 s later the mod joined the host to the report by itself while the guard still called him, and the guard's next step ended that listen after 0.4 s ("combat")** — fixed in `p1g` (no auto-join while the guard deals with him). |
| `p1g-tj1` | p1g | joiner | kept back 21.2 s; listen 1 ended "arrest" at 6.9 s; the report's auto-join was **held while the guard still called him** and asked again 22 s later, when he had fallen silent: the host heard the report from its fourth line — 76.5 s, 16 of 19 lines voiced, both decisions — and the pair ended 1.1 m apart. No escalation, no hit. |
| `p1f-th1` | p1f | host | the host's departure talk waited 24.9 s for the joiner (brought 18.9 m → 1.6 m); the joiner listened to both: 9.0 s (6 lines, 4 voiced, 1 decision) and the report 88.2 s (19 of 19, 2 decisions); the host's travel moved him 1,536 m and the joiner was put beside him 0.5 s after its end (3.1 m, clocks 10 game-s apart); the fader's 86 m follow placed him 1.6 m away; HUD back each time. |
| `p1f-tjT` | p1f, **twin** | joiner | **fails, as it must**: the forced talk started at once with the host 1,500 m away in the travel, the host was never brought (87.6 m at the end), heard 23.5 s of the first talk and none of the report; the guard's chat escalated. |

Earlier builds (`p1c`–`p1e`, five runs) ran the same chain joiner-led each time (the host heard the report whole in four of them:
19 of 19 lines); they are where the guard was found and the perception approach dropped (p1c: escalation and fight; p1d: chat
but no escalation once, escalation the next run; p1e: escalation with the people not perceiving him).

- **No arrest or fight against a listener:** on `p1f`–`p1g` every arrest chat met a listen that then ended at once; no listen
  had a hit; `MP-DMG` 0 in every listen of those runs; the one listen a fight ended (`p1f-tj3`) was the auto-join during an arrest, closed in `p1g` (`p1g-tj1`). **After** the conversations, two runs (`p1f-tj2`, `th1`) show the game's own crime on the wanted host:
  Bergov attacked him when the report was over (the next quest opens with the player in Bergov's private chamber) and the game
  moved him 100 m. That is the save's crime, not a listener's fight; a player who answers the guard does not meet it.
- **The Nebakov arrival**: **not reproduced** (two runs, `p1f-nj1`, `nh1`). From the host's save before the race the staging puts
  the quest on the branch where the player did not ride with Ptacek (he offers "angry after riding alone"), not the field's; the
  field's state lies between two saves (22:44 and 23:12). The try ended after 30 minutes; the mechanism is the Trosky case's.
- **WO-230's field case** (the joiner's talk in Tomas's room, `save388`): run as the walk-in, section 7 (`p1f-rm1`, `p1g-rm1`).
- **The wedding chain and WO-229's rescue**: `p1g-wed` (the copy of the host's save before the wedding's brawl; the brawl staged, the chain of scenes played through to the prison's end): **PASS** — every scene once on each game, the joiner put back as Henry when the host was Henry again, released 1.1 m from the host with the clocks 4 game-s apart; the joiner's longest black with no scene on the host's screen 2.2 s in the chain (the measure's 49.1 s is the joiner's load of the host's world inside the rescue below); five scenes, five starts, five ends; then WO-229's rescue (`rejoin e`: the host saves and loads, the joiner's game comes back into the host's world by itself): **PASS**, back, 51 ms from listed to go. No game closed.

## 3. B — a step taken a second time sent the quest back (`mp_w231_step_once`)

**Why** [field]: the host took the healer's step in his own conversation (23:22:25). Seven minutes later the joiner talked to the
same healer; his game's dialogue offered the step again — the dialogue reads its own memory of the line it has used, which lives in
each game and is not one of the quest's States the host mirrors — and his replay of that out-port ran in the host's world: the
State went back and forward again, the card played again and moved the host 172 m. The host's own step and the joiner's replay
came from **the same out-port** (`devecka_klarka__prioritni_leceni :: umejt_z_jindry_a_jeho_odevu_krev_a_spinu`).

**Built** [code]: the host remembers every conversation out-port whose step ran in his world (his own talks and the replays he ran)
until his world loads; a replay of one of those whose closure holds a quest State is refused (`refused-step-once`); the joiner then
drops his local copy of the step and asks the host for a checkpoint, which puts the host's values back in his world. The field's
replay is exactly such a repeat.

**Bars** [bench]: **not reproduced on the bench.** The healer offered the herbs talk, not the healing step (`p1b-hl1`, from the
copy of the host's save at 23:23): the step's offer needs the duel's end pulse, which a load does not replay. The try ended after
30 minutes. What stands: the unit tests of the refusal and the joiner's handling (agent 2,309 tests, new ones included) and the
reading of the field above. **Ships on**: it refuses nothing but a replay of an out-port that already ran in the host's world.

## 4. C — the joiner's HUD gone after a conversation (`mp_w231_hud_back`)

**Why** [field]: the joiner's conversation that started by itself was ended by the mod (no dialogue twin in 3.5 s, ended the game's
own way) at 23:29:27 and again at 23:32:06. WO-229's HUD return did act both times, 2 s after each end, and logged "shown again";
the HUD was still gone: the cvar stood at 1 while the HUD's parts stayed hidden (the tester's `wh_ui_ShowHud 1` read back 1).

**Built** [code]: after every conversation end, scene end, listen end and rejoin, the script reads the HUD itself — the cvar *and*
whether its parts are visible — one second later, and again up to four times; a hidden HUD is shown (cvar and parts). It does not
touch the HUD while a scene, a conversation or a listen runs (their own end looks again).

**Bars** [bench]: in the eleven runs of build `p1f` the script was asked to look 54 times (after a conversation, a scene, a listen
or a rejoin). 30 looks read the HUD and ended with it shown; 13 found a scene, a conversation or a listen still running and left it
to that one's own end; the rest were replaced by a newer end within the second. Six times it found the HUD hidden (the cvar at 1,
0 of 3 parts — the field's state) and brought it back on its next try. No end left the HUD hidden (the one run whose last look
found it hidden had a listen running to the run's end, where the HUD is hidden on purpose).
The field's exact end (a conversation ended for want of a twin) was not met on the bench. **Ships on.**

## 5. D — the joiner's game of dice (`mp_w231_dice_own`)

**Why** [field] [binary]: the joiner talked to the dice player three times. The first talk went through the story's front door
(the soldier's own dialogue, which goes on into the minigame's): his game played the minigame's pre-fade alone, no table, and
nothing reached the host. The **second and third talks** opened the minigame's own dialogue at once (the player sat at his table):
its out-ports were the joiner's own conversation's, so the mod replayed them in the host's world — the codex page, the level,
and **`startminigame`**, which in the host's world queued the pre-fade and sent the game's start message to the host's dice
player: the host's screen faded for 49.7 s (the fade's own 50 s limit), and no table opened anywhere. A game of dice is played by
the game's single player at a table the game links to him; the host's world cannot play the joiner's game.

**Built** [code] (item 1, never cut): a minigame the joiner starts is his own — the joiner's agent sends none of the minigame
dialogue's start out-ports to the host (`W231-DICE … not sent to the host's world`), and the host's agent refuses such a replay
if one arrives (`refused-minigame`). **Item 2** (the joiner's table opened through the host's order to the copy): **cut**, third on
the order's list.

**Bars** [bench], from the copy of the host's save at 23:33 (`save410`), the joiner talking to the seated dice player and the host
in the same yard, 20 m away:

| run | what happened |
|---|---|
| `p1b-dj1`, `p1g-dj2` | the story's front door only (the field's first talk): the joiner's fade alone, the host's screen untouched — but nothing would have been sent with the switch off either; **not counted** |
| `p1g-dj3` | the front door, then **the second talk: the minigame's own dialogue, as in the field** — its three start out-ports `not sent` (codex, level, start); the joiner's own fade played; **the host: no replay, no fade, no scene** |
| `p1g-dj4`, `p1g-dj5` | to come with the last push |
| `p1g-djT` (**twin**) | **fails, as it must**: the second talk's start replayed in the host's world, **the host's screen faded for 49.7 s** — the field's number |

The table did not open on the joiner in any run (item 2). **Ships on.**

## 6. E — fights: the NPC's blocks (`mp_w231_npc_defence`), the choked man (`mp_w231_ko_body`), the takedown (cut)

### 6.1 The NPC's blocks in the host's duel (`mp_w231_npc_defence`, 5.A)

**Why** [field]: in the host's duel with the camp's captain (25 blows: 6 hits, 8 blocked, 11 perfect blocks) the joiner's copy of the
captain played the 6 hits and the captain's own 12 attacks — and none of its 19 blocks: a block is not an action the capture sees
(all of them had no follow-up action), it is the host's engine's verdict on the host's blow. The copy also stood 12.8 m off at the
start, and its body went empty (no base animation layer) for 0.5–4.2 s again and again.

**Built** [code]: the host's verdict of each of his blows on a host NPC that the NPC blocked or perfectly blocked goes to the
joiner as one more frame of an existing kind (an NpcHit row with no row and the verdict in its flags — no new message, an older
joiner drops it); the joiner's copy plays the block or the perfect block of that zone through the combat-action path WO-226
built. A riposte after a perfect block is the NPC's own attack, already sent.

**Bars** [bench], the host's duel with the captain from the copy of the host's save at 23:13 (`save406`), the joiner watching:

| run | host's blows on the captain | blocked or perfect | shown on the joiner | within 300 ms | delay (median / max) | empty body over 500 ms (the captain's copy) |
|---|---|---|---|---|---|---|
| `p1g-du1` | 2 (the duel began after the scenario had stopped waiting for it) | 1 | 1 | 1 | 55 / 55 ms | 2 (longest 1.3 s) — not counted |
| `p1g-du2` | 7 | 6 | 6 | 6 | 78 / 138 ms | 6 (longest 1.6 s) |
| `p1g-du3` | 3 | 3 | 3 | 3 | 63 / 67 ms | 10 in the fight (0.8–3.7 s), and 49.1 s right after it |
| `p1g-duT` (**twin**) | 20 | 14 | **0** | — | — | 11 (longest 5.0 s) |

- **Blocks shown: 10 of 10 within 300 ms** in the runs with the switch on (the bar: 95 %), none dropped, none unplayed; the twin
  shows none of 14 — it fails, as it must. The samples are small: the bench's scripted host strikes blindly, and the captain
  blocked only a few of them in two runs.
- **"No empty body over 500 ms": not met.** The captain's copy loses its base layer in the fight as in the field (the mod's watch
  finds it after half a second and puts the host's state back; the copy's body is back 0.8–3.7 s after it went empty, and once,
  after the fight, 49 s and 13 repairs). Nothing in this build changes that; it is a Known Issue.
- **Ships on.**

### 6.2 The choked man (`mp_w231_ko_body`, 5.B)

**Why** [field] (H11 traced it in the logs and the code): the host choked a villager (a stealth kill) at 21:24:25. The host's
"unconscious" bit reached the joiner about 11 s before the host's body went limp; on that bit the joiner's mod let the copy go and
knocked it out on the spot; the clinch that the host's game plays then could not start on the joiner (24 refusals: the copy was
already down), and when the host's body fell the copy was laid down and stood up again by its own game twelve times.

**Built** [code] (the joiner's script): while the partner's figure is within 1.2 m of the copy — the clinch — the host's
"unconscious" bit is kept back, for 15 s at most from its arrival: the copy stays on the host's stream (clinch and fall come from
the host's game) and falls when the host's body falls.

**Bars** [bench]: **not shown.** The one bench run (`p1g-ko1`, the host's save at the camp) found no villager near the host to
take down; there was no time for another place. The rule is checked by its tests only. It changes nothing unless the host's bit
arrives while the partner is in the clinch, and lets go after 15 s at most, so it **ships on**, with the bar unmet.

### 6.3 The takedown prompt (`mp_w231_ko_own`, 5.C): cut

Cut second on the order's list. The field's line is the tester's observation only (no log line; H1).

## 7. F — a story place the joiner walks into (`mp_w231_entry_counts`)

**Why** [field]: the joiner's game keeps the quest triggers that watch the player quiet (the host's world decides, WO-208); the
host's world never heard of his entry, so the story waited for the host's own steps: eleven such lines in the session, among them
the race's start (22:41:49) and the duel's ring (23:19:48).

**Built** [code]:

- **The sort** (H5): every area trigger of the game's quest files was sorted by what its entry or leave runs — **796 story places**
  (a quest State, a reward, a conversation, a scene) and the rest **own** (trespass, crime, shops, tutorials, distance and leash
  triggers, and every trigger the sort could not place). The list ships inside the agent; nothing outside it changes.
- **The joiner**: the entry or leave of a story place goes to the host as a quest ask; its quiet line says "entry-shared".
- **The host**: the DLL runs it on the next frame, on the main thread, in his world — **once for the party**: not when the host is
  already inside, and the host's own later entry is not run again while the joiner is inside. Every place is forgotten at a load,
  a join and a leave. Distance triggers keep WO-204's reading.

**Bars** [bench]:

| run | build | what happened |
|---|---|---|
| `p1b-rjh` (race, joiner first) | p1b | the joiner's entry ran in the host's world 16 ms after it arrived, on the main thread; the race's result State changed (0→1) and came back to the joiner; the host's own entry 77 s later was not run ("the party walked in once") |
| `p1c-rhj` (race, host first) | p1c | the host's entry ran his world's step; the joiner's later entry not run ("the host is inside") |
| `p1f-ej1` (race, joiner alone) | p1f | entry-shared; the step 97 ms later in the host's world; applied on the joiner |
| `p1f-rm1` (0.66.5's room, `save388`, step thread **on**) | p1f | the joiner walked into Tomas's room first: its two triggers ran in the host's world (16 ms, main thread), the execution scene played on **both**; the host walked in during it (not run again); no crash. Fault (fixed in `p1g`): the talk after the scene began without the joiner, 84 m away (section 2.2, the bring) |
| `p1f-rmS` (the room, step thread **off**) | p1f | the same: entry in the host's world, the scene on both, **no crash** — WO-230's twin had the host's game close 0.5 s after his walk-in with that switch off; with the entry counted, the step no longer runs inside the quest log's telling |
| `p1g-rm1` | p1g | to come with the last push |
| `p1f-rjT` (race, **twin**) | p1f | **fails, as it must**: the joiner's entry dropped (`WO200-QUIET host-differs`, 28 States), the step came only with the host's own walk-in 46 s later, on the engine's worker thread |
| a private area | p1b, p1f | the player-location trigger `hrac_v_lokaci.areatrigger2` (own) stayed each player's in every run |

**`WO200-QUIET host-differs` for story triggers: 0** in every shipped run of `p1f` (eleven runs; the twin's one is its race
trigger). The remaining host-differs lines are two repeating NPC timers and a time-of-day watch (23) and the private area (3).
**Ships on.**

## 8. G — the objective's place, and "DARK" (both cut)

- **The objective's place** (`mp_w231_objective_place`, 3.B, cut fourth on the order's list). What was read [binary] [code]: both
  objectives of the escort (before and after the change at 22:02:02) carry the same marker, Ptacek himself, so the change does not
  move the place on the host's map either; the joiner's mark follows his copy of Ptacek, which stands still while that copy is not
  streamed. No script call refreshes a graph objective (only numeric-id start/move/complete, which change quest state).
  Not built.
- **"DARK"** (22:01:39, 57 s after a shared wait): cut first; not looked into.

## 9. The re-checks, on the final code [bench]

_To come with the work order's last push._

## 10. The thread and lock audit

- **The hold** (the node gate, any thread): one more rule in its decision; the kept-back start goes into a list under our own
  mutex (no engine call under it; the release of the node's reference for a full list was moved out of it while auditing, before
  `p1c`). The start is the DLL's per-frame task on the engine's main thread: the input port's own Trigger (CanTrigger, then
  `C_Node::Execute`, the call the graph makes), with the quest context the start was asked in restored around it.
- **The entry** (host): the joiner's entry is queued by the pipe thread under our own mutex and run by the same per-frame task:
  the trigger's own out-port, as the game pulses it. The host's own pulse of a trigger the joiner is inside is dropped in the tap
  (the existing hook on a trigger port's output), with the node's reference released as the tap already did.
- **Both graph pulses run inside the per-frame task's fault guard** — the same shape as WO-200's replay of a partner's step, which
  calls the same out-port function inside an explicit guard on the main thread and has done so since WO-200. The engine may take
  its own locks inside; a fault there would be caught with such a lock possibly held. Two comments that called these calls
  "unguarded" were wrong and were corrected (comment only, at hour 7).
- **The agent** adds no engine call of its own. Its new orders are Lua through the game's own `ExecuteString` on the main thread:
  the HUD's read and return (`UIAction.IsVisible`/`SetVisible`, the cvar), the listen's end on an arrest, WO-229's placer for the
  bring, the joiner's stand-in kept at the host's figure for the choke (no engine call: one bit not applied for up to 15 s).
- **The NPC's blocks** (DLL, `blow_ledger`): the host's blow verdict, already read on the thread that reads it, is also written as one
  more frame to the agent (no new engine call); the joiner plays it through the combat-action path WO-226 audited (main thread).
- **Dice** (agent): two decisions, no engine call.

## 11. Saves, gates, disk, pushes

_To come with the work order's last push._

## 12. README status for 0.66.9 (for the maintainer to paste)

_To come with the work order's last push._

## 13. The installer [bench]

_To come with the work order's last push._

