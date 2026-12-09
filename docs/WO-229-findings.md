# WO-229 — 0.66.5: the stuck joiner, the failed rescue and the text overlay (from the 0.66.3 session)

Roles only: "the host", "the joiner", "a tester", "the maintainer". Footing marks: [code] read in this repository, [binary] read in
the game's own code or data, [field] read in the log bundles of the 0.66.3 test session, [bench] measured on the bench (two copies
of the game on the maintainer's PC, joined through our relay), [frames] seen in frames of the two bench windows taken side by
side, [reasoned] an inference, said as one. "Shipped" is a build with every switch on; "the twin" is the same build with the
named switch off on both machines (`KCDMP_TEST_W229_OFF`). "Control" is `main` as the order found it (`f6b6a6a`, 0.66.3's code).
Run names are the bench's own; their logs, frames and sheets are in the WO's notes.

Every WO-229 mechanism is **on** by default, with a console switch; `mp_w229_status` lists them:
`mp_w229_place_free`, `mp_w229_henry_story`, `mp_w229_join_keep`, `mp_w229_load_gap`, `mp_w229_no_debug_draw`,
`mp_w229_duel_hud`, `mp_w229_menu_badge`, `mp_w229_menu_dof`, `mp_w229_hud_back`, `mp_w229_dance_stand`, `mp_w229_gait_settle`.

## 0. The schedule as it went

Hour 0 = 2026-12-08 20:18; hour 10 = 12-09 06:18 (no new work after it); end 08:18.

| phase | box | as it went | push |
|---|---|---|---|
| P0 setup | 20:18–21:18 | backups and save list, bundles copied and read (every quoted line confirmed; corrections below), control run `ctl1` on `main`; done 21:04 | — |
| P1 the wedge | 21:18–23:48 | done 23:37 | `be5299b` |
| P2 the rescue and the crash | –02:48 | done 01:40 (one bar, the abort path, 4 of 5: written) | `4f3284d` |
| P3 the overlay | –04:18 | cause named 03:10; the bench's frame series and key test ran 04:02–04:41 (overran 30 min, taken from P4) | `5b0fc38` (04:48) |
| P4 marks and re-checks | –06:18 | 04:48–06:15; the overrun cost the second scoreboard run and the wedding chain on the final build (section 6) | `5558dcf` (05:31) |
| P5 build, docs, push | 06:18–08:18 | 06:28–06:55: VERSION 0.66.5, the documents, the final gates, the installer (section 10) | `acd4f43`, then this line |

## 1. Conduct

- No agents were used. Keys and mouse were sent to the two bench windows only, by the bench's own tools (send only; nothing reads
  input). Every screenshot is of a bench window.
- The real saves were only read: every bench run loaded copies in a throwaway playline (section 8 has the hashes).
- No native code changed in this order (`git diff f6b6a6a -- native` is empty): every change is the agent (C#) and the mod's
  script (Lua). Section 7 is the thread and lock audit.
- The README was not touched (section 9 has the block for the maintainer).

## 2. A — the joiner stuck after the prison scene (`mp_w229_place_free`)

### 2.1 What the field session showed [field]

At the release from the cell (19:54:23) the mod's nudge put the joiner 1.0 m from the host at (2426.0, 2655.1, 198.6). The
placement asked the navigation mesh for a point and nothing else: there was no test for room for a body. From 19:55:39 his
position jittered in a circle of about 0.8 m with his facing fixed (pushing one way); at 19:56:03 the host's figure walked into
him (a ragdoll) and he walked off. About 45 s stuck. No tracked body was within 2 m of him from 19:55:35. Two of the host's
people (held copies) stood 1.7 and 1.9 m off; the courtyard's story layers (`naTroskach_coalCart`, `series_M06StuckWagon`) came
on in his game the second the listen ended.

### 2.2 What the bench showed [bench] [frames]

- The same chain from the wedding's save, to the release, five times: the nudge chose **the same spot** (within 0.1 m), and the
  joiner walked away every time. A joiner put on the field's exact spot by hand walked 18 m in 6 s. **The spot does not hold a
  body on the bench.** We could not make the field's wedge happen; the staging lacks what boxed him in (the field's own layer
  timing or the two held copies' exact places), and the order's "twin reproduces the wedge at the release" is **not met**.
- The fix therefore is the order's item 2, every placement: the mod's script samples the physics world
  (`Physics.SamplePhysEnvironment`) at three heights at the centre and in a ring of eight at 0.7 m (chest height). A spot where
  something solid is found, or 7–8 of the ring are blocked ("boxed in"), is refused with the reason logged, and the next
  candidate is taken (rings at the asked distance, +0.6 m, +1.2 m, eight bearings each; then the host's own spot once he has
  stepped off). One second later the place is looked at again, and a body found inside is moved once more. Placements covered:
  the nudge after a scene, the leash's pull, a join "beside the host", a scene's follow, the landing, `mp_unstuck`.
- An early build counted the physics answer wrongly (a list of triples, the first slot empty for level geometry) and was blind to
  walls; probed live and fixed before any bar was run.

### 2.3 Results against the bars [bench]

| bar | result |
|---|---|
| release from the wedding save ×5: the joiner walks 10 m within 5 s | **5 of 5** walked free (p1rel2–5 and p2res1); timed 1.2 and 3.3 s where the reads were fine-grained, 4.2 s on one walked by hand 108 s after the release, 9.0 and 9.3 s on two runs whose position reads were coarse (8.9 m at the first read) |
| 4 other hand-offs, 20 placements, 0 wedged | **10 placements** at the other hand-offs (join ×3, guards' arrival ×3, leash ×3, scene follow ×1), **0 inside**; 2 of 24 spots refused as geometry at the release each run. Bar 20: **10 of 20**, miss (the sixth chain was cut for the time) |
| twin reproduces the wedge | **not met** — no wedge on the bench at all (2.2) |
| `mp_unstuck` frees an on-purpose wedge 3/3 | **3 of 3** (moved about 1 m, then walked 13–14 m in about 4 s); twin 0 of 2 moved |

## 3. B and C — the failed rescue and the crash after it

### 3.1 Which side was right (item 1) [field] [bench] [binary]

**Both.** The story dresses Henry in the prison's clothes after his arrest and keeps his own things and money under it: the
Henry record carries the quest element `…hracovo_vybaveni_.playeroutfitoverride2`, and its item list was byte for byte the size of
the full kit. The host's own Henry in the save he loaded shows the same three pieces and no money. The splice put the right
Henry in the file; the game showed the story's outfit; the mod's check (money 1,274 in the file, 0 live; 69 kinds against 3)
called that a loss and aborted. Reproduced on the bench: the same save with the joiner's Henry spliced in reads 29 kinds in the
file and 3 live, money 0/0.

### 3.2 What was built [code]

- `mp_w229_henry_story`: the check reads the outfit override from the Henry record. Override named, live money 0, at most 8 live
  kinds and more kinds in the file = a warning with the reason in plain words, and the join goes ahead. Anything else is judged
  as before (a real loss is still refused).
- `mp_w229_join_keep`: a join that fails after a load no longer drops the joiner to his own save. It is tried once more by itself
  (5 s later, with the snapshot paired to the host's newest save); a second failure asks **F11 try again / F12 load your own
  save**, the host is told, and nothing loads until the joiner answers. The bench found one more bug here and it is fixed: the
  in-world rejoin asked the host for its world 0.1 s after the prompt went up; it now waits for the answer.
- `mp_w229_load_gap` (C): **the cause.** The joiner's game crashed in the inventory screen's 3D setup (GUIModule+0xc2a2f, a null
  read) 14 s into his own world, while the agent was still applying the host's people into it (the field's last statements are
  `KCD2MP_ApplyNpcState` for the host's `ttro_*` people). The bench's twin crashed the same family of way 6 s into the leave's
  load (0xC0000005 PlayerModule.dll+0x28914, main thread): the agent's once-a-second activity tick computed "active" 40 ms
  before the leave and re-sent 80 activities and 24 hand/gait rows over 2.2 s after it, and the DLL bound and posed about 30 of
  the host's people just before the engine tore the world down. Fix: from the moment a leave's own load starts, nothing of the
  host's world is applied (WO-140's own-world drops at the reader and the processor), the outbound stream is held, the script's
  queue of people is cleared, each re-apply loop stops at the row where the game left, and the DLL puts aside every activity and
  gait row at once (its existing forget call).

### 3.3 Results against the bars [bench]

| bar | result |
|---|---|
| the field's rescue staged, 5/5 back in the host's world with the story's items, nothing lost or doubled | **5 of 5** (p2res1, `rejoin e`, listed→go 50/65/65/69/99 ms); every check a warning with the outfit reason; inventory before = after on both games (money 0, 3 items, 3 kinds); the prison stash read 0/0 on both (the kit is under the override, not in the stash) |
| a real loss refused and the joiner kept with the prompt 3/3 | **met** (p2abort1–3: staged loss, first failure retried, second prompted, host told; answered in both directions) |
| the abort path's second load, 5 runs, no crash | **4 of 5**, none crashed (p2abort2 run 2, p2abort3 runs 1–3: own load, inventory opened 14 s in, alive). The fifth was lost to the bench (its join after the restart never started), not to the game. Miss written |
| the twin reproduces the abort | **met**: `mp_w229_join_keep` off crashed 6 s into the own load (the cause above; report kept) |
| WO-228's five ordinary rejoin cases | **5 of 5** (a–e, back=True, listed→go 65/77/102/43/57 ms) |

## 4. D — the text over the joiner's screen (`mp_w229_no_debug_draw`)

### 4.1 The cause [binary] [field] [bench]

- The text is the game's **combat debug panel** (CombatModule): a frame header, the per-person combat state on the left (guard
  type, opponent, combo manager, TIME_COP, OPPONENT_MANAGER) and the "Pending Action Queue" on the right. It is drawn while
  the setting `wh_cs_DebugInfo` is not empty ("1" = everyone, or one person's name).
- Its only writer outside the console is **CombatModule's own keyboard listener**, registered at the module's start with no
  check for a mode: **Shift+I** = the person under the crosshair (a ray from the camera; in a cutscene the camera looks at the
  actors), **Ctrl+Shift+I** = everyone, **Shift+P** = the AI automation drawing. It is not one of the game's key maps, so the
  WO-226 guard over the debug key map never covered it.
- `ai_DebugDraw` and `ca_DebugText`, which the tester typed, do not touch it — why "it did not clear". No game data, script or
  cutscene names the setting; the cutscene's own settings file holds none. Console sets are logged and none was; keys are not
  logged. So the logs rule everything else out and do not say which key was pressed [reasoned].
- On the bench the listener is live: with the fix stood aside, Ctrl+Shift+I set `wh_cs_DebugInfo` to "1" and the joiner's frame
  shows the panel's header ("Frame ID … Time … dt") [frames].
- The red lines at the top in the field's screenshot are the game's own on-screen errors at camera cuts ("camera observer moved
  … in a single frame"); the bench's frames show the same red lines at cuts with the panel off. The anim-queue overflow lines are only in the log (section 5.5).

### 4.2 What was built [code]

In a session (`mp_allow_fly` off), the mod's script reads the three drawing settings every half second and puts them back
(`wh_cs_DebugInfo` "", `wh_cs_AutomationAction_DebugDrawTarget` "", `wh_cs_AutomationAction_DebugDraw` 0), with one log line
per change, a count in the agent's status line and a short notice at most every 30 s. Settings only; no key is read.
`mp_allow_fly on` keeps the panel (testers) — that is also the bench's twin. This is the order's "watchdog beside a named
cause": the keys belong to the game's module and cannot be turned off from outside without a native change.

The Ctrl+Shift+number-pad keys of the same listener force AI zones, attacks and blocks (`wh_cs_ForceZone`, `ForceAttack`,
`ForceBlock`, `DisableScripts`). They change behaviour, not the screen: written in Known Issues, not fixed.

### 4.3 Results against the bars [bench] [frames]

| bar | result |
|---|---|
| the chain ×3, no debug drawing on either screen, frames every 5 s through the cutscene | **1 run with frames every 5 s** (p3d1: 22 joiner frames through the other-character cutscene, no panel) **and 4 runs with one frame 30 s into it** (p1rel3–5, p2res1, no panel). Bar: **1 of 3** with the 5 s series, miss written |
| the twin shows it | **met**: with the fix aside, Ctrl+Shift+I → the panel on the joiner's screen, still on 4.5 s later. With the fix, 3 rounds × 3 keys: **9 of 9** back to empty within 1.2 s, one log line a round, the notice on screen, no panel in the frames |

## 5. E — the marks

### 5.1 The duel's leftovers (`mp_w229_duel_hud`) [field] [code] [bench]

Field: the first duel ended at 19:15:03 by a knockout; "the pursuit notice" was marked 36 s later and "fighting" again; the host
logged "Soul 'kcd2mp_1' is not in any skirmish" twice after the end. The game logs no HUD notice, so the cause is
[reasoned]: the fight pair between the two Henrys outlived the duel in one game. Built: one second after a duel ends (not when
it turns into a real fight), the pair and the fight between this Henry and the partner's figure are ended in both games (the
existing WO-174 clean-up); three seconds after, combat mode and danger are read and the HUD is checked.

Bench (`rc-d`, the final build: WO-226's duel set, two sword and two fist duels and the town duel, all knockouts, frames of
both screens 3 s after each end): **the bar is not met.** Three seconds after the end, danger was off on both players every
time (no "pursuit"), and the HUD was on both screens every time — **hidden after 4 of the 10 ends and shown again by
`mp_w229_hud_back`** (the field's "no HUD" case, reproduced and repaired). But the game still had each Henry **in combat** after 9
of the 10 ends, and every frame shows **the red fight mark under the compass** on both screens. The clean-up found no fight pair
between the two Henrys to remove (0 of 10), so what keeps the combat state is something else, **not named**. Only knockouts
were run (yield, walk-away, a real fight and a load were not, for the time). Written in Known Issues.

### 5.2 The blur after the pause menu in a listened conversation (`mp_w229_menu_dof`) [field] [code] [bench]

Field: the listen (19:41) began with the pause menu open; the joiner's "own" depth of field was read at that moment = the
menu's blur; at the listen's end the mod put it back, and the blur stayed. Every other listen read "off". Built: a listener runs
no dialogue of his own, so the end of a listen sets his own depth of field off; and the menu's close within two minutes of a
listen sets it off again.

The bench found a second cause: the agent's menu edge is the game's music tag `sqc_ptag_menu`, which the game writes only when
its music re-evaluates. **The field joiner's five pause menus wrote no tag line at all**, while the menu's own sounds
(`MenuOpen` / `ui_menu_close`) paired five of five. So the close would never have reached the fix. The agent now also takes the
menu's close sound as the edge for this fix only (the pause state is unchanged); the script skips it in the player's own
conversation and sets it once more 0.6 s later. Bench: **the bar (×3) is not met** — the bench never staged the field's case.
During a listen, Esc is the listen's own leave key: the harness's press left the listen (`why=cancel`) instead of opening the
menu (p4ui1, p4ui2; frames). In the field the menu was already open when the listen began. Staging that — the menu open on
the joiner, then the host's talk — was not done for the time. What stands: the field's own lines (the menu's blur read at the
listen's start, put back at its end; no menu tag on any of the joiner's closes), the end of every bench listen putting the
picture sharp ("W228-DOF back … active=0 … w229_menu_dof"), and the gates. Written in Known Issues.

### 5.3 "[in menu]" on the partner's name (`mp_w229_menu_badge`) [field] [code] [bench]

Field (19:29:20): the host had opened his inventory twice for a second or two; after each close his pause state still carried
"clock" (the duel scene stands the clock still, WO-144), so the joiner's game kept the badge. Cause: the badge showed for any
pause reason. Built: the badge shows only for the menu or the inventory; the leash and the other users of the pause keep the old
meaning. Bench (p4ui1, p4ui2 on the final code): the host opened and closed his inventory and then talked to someone, 3
times a run: **3 of 3 PASS** on the final build ("ghost 0 paused, in a menu" while open, "running, not in a menu" after, no badge
for the talk); 2 of 2 on the build before (its third round lost to a window that would not come to the front).

### 5.4 The dance at the feast (`mp_w229_dance_stand`) [field] [bench]

WO-228 found the partner's dance plays on the host's figure on the joiner's screen, but not the woman's half. Built: the woman's
copy leaves her seat first (the WO-141 leave), then the dance is asked. Bench (p4-dance): the leave was taken, she stands; **her
one-shot still gives up after 15 s** ("on a paused body", result 255). The copy's brain is paused under the host's rule, and the
dance one-shot (unlike a meal's or a tool's) does not start on a paused body. Fixing it means waking the copy for the host's
order (the order rule of `AGENTS.md`), a native change — **not small; written**, the stand-up kept (closer to the host's picture).

### 5.5 T-poses and the animation-queue overflows (`mp_w229_gait_settle`) [field] [bench]

- **The two T-poses** (19:10:07.6 and 19:10:08.4): two people whose activity the join's replay changed showed the bind pose for
  309–314 ms until their next clip; WO-204's repair caught both at once. No change.
- **The overflows** (3,027 on the joiner; 1,996 the launch before; 0 on the host): tsem_horse_1/2/3 893/802/669, tsem_man_15 539,
  horseForSale_1 111. The same horses flipped gait 705/631/633 times (idle ↔ gallop every 0.4–2 s) on a bursty stream; on the
  bench the control shows the same (1,249 on ctl1's joiner, horses) — **not** WO-228's apply-again (no re-applied body among
  them). Built: a copy's stop (moving → idle) now holds 0.6 s before the clip changes; starts and pace changes stay immediate.
  A person in a combat idle (tsem_man_15) is not covered — written. The overflow lines are log lines only, not on the screen.

### 5.6 No HUD after a scene (`mp_w229_hud_back`) [field] [code] [bench]

Field (19:30:45): the joiner had no HUD 34 s after a text cutscene ended normally (no duel near it). Built: two seconds after the
last scene, listen, conversation or duel ends, the game's HUD is read and shown again if it is hidden (the WO-172 way). Bench:
the check ran after scenes and duels in every run; it found the HUD hidden and showed it 3 times (twice on a host after its own
conversation's scene, once after a duel), and found it there 4 times.

## 6. Re-checks on the final build

"The final build" is the bench's build `p3c` of the code pushed as `5558dcf`, every switch on (the commits after it change
documents and the version only).

| re-check | result |
|---|---|
| WO-226's duel set | **PASS**: 5 of 5 duels (two sword, two fist, the town duel), the same winner on both screens 5 of 5, 19 of 19 blows judged the same, 4 of 4 blocks counted, health as before 5 of 5, no death, crime or wanted line (`rc-d`) |
| one join, a talk and a trade by each player | **PASS** (`rc-p`): the join ready in one go, the clock the same on both (10.17 / 10.28 h), a talk and a trade by the joiner and by the host, five dropped items taken over, none lost or doubled (one not seen by the bench's read) |
| the wedding's chain once | on the build before the last change (`p3a`; the changes after it are the debug text's event route and the menu's close edge): **PASS**, the release 1.1 m from the host, the joiner free (`p3d1`) |
| one host save-and-load with the joiner idle | **cut** for the time. WO-228's five rejoin cases, the host's load among them (case e), passed 5 of 5 on `p2d` (section 3.3), and the five rescues of p2res1 are host loads |
| two scoreboard runs against the control | **cut**: the duel set and the join ran until hour 10, and no bench run starts after it. **Performance on this build is not measured against the control.** The order's changes that run every frame are two reads a second of three settings and a check of the HUD after a scene; the bench's runs of this build kept their frame rates in the control's range (the join's watch: host 37–62, joiner 37–73 fps; the control: host 44, joiner 63 on average) [reasoned, not a measurement against the control] |


## 7. The thread and lock audit

- **No native code changed.** Nothing new runs under our fault guard; no engine lock is taken by anything added here.
- **The new engine calls are all Lua, on the game's main thread** (the script's tick and its timers, or the agent's
  `ExecuteString`, which the game runs on its main thread): `Physics.SamplePhysEnvironment` (the space test), `System.GetCVar` /
  `SetCVar` (the debug panel's three settings), `System.Get/SetPostProcessFxParam` (depth of field, existing WO-228 pattern),
  `player.soul:IsInCombatMode` / `IsInCombatDanger` and `player.human:IsInDialog` (reads), `UIAction` (the HUD, existing WO-172
  pattern), `KCD2MP_W174Clean` (existing), `SetWorldPos` (placement, existing pattern), `Script.SetTimer` (one 0.6 s timer).
- **The agent** adds no engine call: its new edges are log-line reads (the menu's close sound), and its forget of the host's
  people on a leave uses the DLL's existing forget operation (WO-141/143), whose own audit stands.

## 8. Saves, gates, disk, pushes

- **Saves.** The real saves were only read. The order's hash list (1,143 files, written at hour 0 from the maintainer's saves
  folder and checked against a verified backup) against the folder after the last bench run (12-09 06:28): **1,143 files, 0
  changed, 0 gone, 0 added**. Every bench run's own take-down made the same comparison (the rig's "MATCH"); none reported a
  difference. One bench run's saves list was WO-228's (the maintainer had played since): the rig refused that run, and the list
  was replaced with this order's verified one before any bench run.
- **Gates.** On the final build (`gates.ps1`, 12-09 06:30, the bench free): **102 of 102 exit 0** — native 10,668 unit tests
  and 4,102 decoder vectors, the agent 2,269, the relay 231, the setup 77, the log bundle 112, every synthetic suite and static
  check; 102 of 102 before every push of this order. One gate run failed on the way (Phase 3: the new event `w229_debug` had no
  route in the agent; routed, and the gates run again before that push). The pak the gates rebuild was put back before every
  commit that did not change the script.
- **The no-input-capture gate** (first and last of every gate run; the final run): `no-input-capture gate (first) exit=0 …
  RESULT: PASS -- nothing checked can read what a person types or clicks`, and the same line for the last. The bench's key tools
  (`tools/dev-input/game_input.py`, the harness) send keys to a bench window only and read none.
- **Disk.** C: 312 GB free at the end (325 GB at the start). The order's research folder 13 GB (cap 15), its staged save copies
  1.8 GB, the dev builds 0.2 GB.
- **Pushes** (origin/main): `be5299b` (P1), `4f3284d` (P2), `5b0fc38` (P3), `5558dcf` (P4), then the version commit and the
  installer's line (P5).

## 9. README status for 0.66.5 (for the maintainer to paste)

`README.md` is the maintainer's and was not touched. The block below is WO-228's (section 10 of its findings) with this order's
changes; it replaces the README's release badge line, its "Where it's at" table and the "As of" line, and keeps the Known
Issues link.

The badge (line 11 of the README), once the installer of section 10 is given out:

```html
<a href="https://github.com/DeepFriedDepp/KingdomCome-Together/releases/latest"><img alt="Latest release" src="https://img.shields.io/badge/latest%20release-v0.66.5-8a3324?style=flat-square"></a>
```

The table and the two lines under it:

```markdown
| Works well | Works, but rough | Not yet |
|---|---|---|
| Joining a friend's world with your own character, or a new one | Joining each other's conversations: you listen in, vote on answers and see your partner's picture — camera, blur, who stands where; faces and lips are your own game's | Playing far apart (you are kept within about 650 m) |
| Seeing each other: walking, riding, clothes, weapons | Walking villagers walk on their own feet on the partner's screen, but not always in the same place | Shared chests and shop stock (each player has their own) |
| Villagers sit, eat and sleep on the same seat or bed on both screens | Duels between the two of you: swords work; a fist duel is one grab after another, and you see what your blow did about a second late | Road encounters matching on both screens |
| Villagers at work hold their tools on both screens: the smith's hammer, the cook's spoon, the weaver's basket | A few works still show with empty hands (a spinner, a scribe, a meal with a spoon), and the smith's tool can lag behind | Stolen marks on shared items |
| Fighting the same enemies: hits, flinches, knockdowns and deaths show for both | An enemy the joiner beats goes down wounded and needs the game's finishing blow, which takes a few seconds to show | The regular (non-Modding-Tools) game |
| Enemies notice and fight both players | Grabs in fights: both of you are held and see it; the strike out of a grab is a plain one for the joiner | Dice against each other (the game's table can take your partner; not built) |
| Shared quests: either of you can move a quest forward, and a conversation one of you opens is open for the other | Enemy combos play as the same chain on both screens; a finisher is sometimes a plain blow, and some blows on the joiner are still the host's call | Stretches where the host walks and fights as another character (the joiner sees their cutscenes and conversations only) |
| Looting bodies and dropping items for each other | Story scenes play for both and take the joiner along; a black screen of a few seconds can be left at a scene's seams | |
| Sleeping together, one shared clock | Your partner at a craft: the alchemy bench and the anvil show, and your partner's half of a dance; reading and a few others do not | |
| Crime: the host's guards judge both of you | The joiner's game can close now and then | |
| A horse for each player; trading as the partner | Bows and crossbows: the shot shows, the draw and aim don't | |
| Every build says whether it is official | Carts follow about a metre off; lip sync and voice chat are unpolished | |

<sub>As of release 0.66.5.</sub>

The full, current list lives in **[Known issues](docs/KNOWN-ISSUES.md)**. What changed in each build is on the
**[releases page](https://github.com/DeepFriedDepp/KingdomCome-Together/releases)**.
```

What changed against WO-228's block, and what backs it:

| line | backed by |
|---|---|
| the badge and "As of release 0.66.5" | the version of this order |
| Your partner at a craft: … your partner's half of a dance | section 5.4: the woman's half of the dance does not play on the joiner's screen; the line said "a dance shows" |

Every other line is WO-228's, unchanged by this order. "The joiner's game can close now and then" stays: this order closed the
crash on the way back to one's own save (section 3), and no session of people has run on this build yet.


## 10. The installer [bench]

- **`KingdomComeTogether-Setup-0.66.5-acd4f43-2612091436.exe`**, 108,559,487 bytes (103.5 MB), SHA-256
  `f4f28d6962ac6bba223b7d7ccc975b4a7214ed310a6a13aeb1129836aa34f0ac`. Build id `acd4f43-2612091436`.
- **Built** from a clean clone of commit `acd4f43` (the version and documents commit; the maintainer's uncommitted files and
  untracked folders not in it; the three start saves copied in, their hashes the same in the source and in the clone) by
  `tools/Build-Installer.ps1 -Version 0.66.5 -ReleaseCandidate`, with the project's signing key given to that one build process
  only.
- **Its own check reads:** the build signed its 13 files and read back **"Official build 0.66.5 (signed by the project's key;
  every file as signed)"**; the build's last lines: `official : Official build 0.66.5`. (Its `signed : NO` line is about a
  Windows code signature on the exe, which the project does not have; the official stamp is the project key's.)
- **A release candidate, not soak-tested** (the build says so: "not for public release"); the soak was waived by the order.
- **The build's own gates passed**: the setup cases 41 of 41, the relay's fault-mode gate (37 of 37), the no-input-tooling,
  no-screenshot and no-input-capture gates over 1,039 files, and the **live save round trip** on one bench copy (a throwaway
  save): PASS. The real saves' hash list was the same after it (MATCH; 1,143 files, 0 changed).
- **The last no-input-capture run**, after the installer, over the final build, the installer's payload, the bench's binaries
  and every script of the bench: `checked: 1027 binaries (7703 imports, 56 delay-load imports parsed), 2322 scripts … RESULT:
  PASS -- nothing checked can read what a person types or clicks`.
- **Kept local:** in the clone's own `release/` folder on the maintainer's PC. No tag, no GitHub release, nothing uploaded.
