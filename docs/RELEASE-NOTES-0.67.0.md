# Kingdom Come: Together 0.67.0 beta

**Official repository: the project's own GitHub repository, KingdomCome-Together** — only builds made from it are this project's
releases; other repositories may carry the same name. Every build says which it is: the launcher's status line, the in-game mod
menu and a bug report's first lines read **"Official build 0.67.0"** or **"Unofficial build — not made by Kingdom Come: Together"**
(`docs/OFFICIAL-BUILDS.md`).

**This installer is a release candidate** (its build says "not for public release"): the frame-rate soak a public release needs did
not pass on our bench (`docs/WO-232-findings.md`, section 5): the host's frame rate with a joined partner was 25 % under the game
without the mod, as it was with 0.66.9's code under the same test, and the joiner's game grew to 19 GB of memory.

Unofficial and free. Not affiliated with or endorsed by Warhorse Studios or PLAION. Kingdom Come: Deliverance II, its assets and its
content belong to Warhorse Studios and PLAION; this project's copyright covers only its own code.

The installer is `KingdomComeTogether-Setup-0.67.0-<build id>.exe`. What to try together is in `docs/TESTER-SCRIPT-0.67.0.md`; the
story ahead, quest by quest, is in `docs/ROAD-AHEAD-0.67.0.md` (read it before you play on from the report to Bergov); what we
know is not right yet is in `docs/KNOWN-ISSUES.md`; the evidence is `docs/WO-232-findings.md` (this build's work) and the earlier
work orders' findings.

**Both players must install the same build.** Builds are told apart by their **build id** (the launcher's About shows it, and so does
the installer's name); a player on a different build is told so at the connection.

This build carries everything 0.66.9 had and, new: **duels between the two of you that judge every blow at once**, with the game's
own perfect block and riposte; **the joiner playing the game's dice against its people**; and **the road from the report to Bergov
through the siege of Nebakov**, played on our bench with its faults fixed or written down.

## New in 0.67.0

Everything below is **on** by default; `mp_w232_status` in the console lists the switches.

### Duels between the two of you

- **Every blow is judged at once.** Your partner's game judges your blow as soon as it lands and sends its verdict back at once:
  on our bench a seventh of a second in the middle (0.7 s at worst, when the link stalled), where it was about a second. A blow
  his game charged to stamina only is judged too (before, it was never judged), close blows are no longer merged, a blow your game
  saw land is not thrown away for a little distance, and a sword is not judged as a fist. On our bench 20 of 20 duels ended with
  the same loser on both screens, 143 blows judged, none missed. Switches: `mp_w232_duel_fast`, `mp_w232_duel_reach`,
  `mp_w232_duel_weapon`.
- **A clinch neither of you acts in breaks after 4 seconds**, and the mod's end of a clinch no longer lets the game grab again a
  moment later. On our bench 4.1–4.8 s, 15 of 15. Switch: `mp_w232_duel_clinch_idle`.
- **When one of you wins a clinch, the other's figure plays the game's losing half** on the winner's screen. Switch:
  `mp_w232_duel_half`.
- **The perfect block is the game's.** Your partner's swing now winds up as an NPC's does, so **the green shield** shows on your
  screen when you can block perfectly, and the game itself decides whether your block was perfect (its own window, a fifth to a
  third of a second; it was the mod's 0.6 s rule). **The riposte** after a perfect block is the game's riposte, and your partner
  sees the same move on his screen. On our bench the shield 30 of 30 and the riposte 15 of 15 over three runs; with the switch off,
  none. Switch: `mp_w232_duel_cue`.
- **Not yet:** fists at arm's length are still one grab after another (the game grabs by itself about five seconds after each
  clinch); a refused grab was not tried; our bench's duels had fewer blows a minute than we aim for (the bench swings slowly).

### The joiner plays the game's dice

- **The table opens for the joiner.** He talks to a seated dice player and takes the dice rows, or presses "Play dice" at a town
  inn's table. The host's world holds that NPC for him (the host sees his partner seated across the table) and gives the order;
  the joiner's copy of the NPC plays the table's game, every other decision of it blocked, and is frozen again when the game is
  over. The stake moves once on each side: the joiner's purse on his game, the NPC's on the host's. Nothing of the joiner's game
  shows on the host's screen. A quest's talk that goes on into the game's own dice dialogue opens the table at once.
- **On our bench:** 5 of 5 games to their end with a soldier at Nebakov, 3 of 3 at Zelejov's inn, the money right on both games
  every time; a game of six minutes held its NPC to the end. With the switch off no table opened. The host's own game against an
  NPC is as before.
- **Not tried:** the game's badges as the joiner, and the quests' own games of dice (the knight, Ptacek). Switch:
  `mp_w232_dice_npc`.
- **Dice between the two of you at the game's tables are not in this build** (planned; cut for time). The mod's own dice work as
  before.

### The road from the report to Bergov to the siege of Nebakov

We played "Necessary Evil", "For Victory!", the evening and night at Nebakov and the siege on our bench, from copies of a real
save, the quests led once by the host and once by the joiner, and checked every hand-off. `docs/ROAD-AHEAD-0.67.0.md` has it line by line.
Fixed on the way:

- **A quest step made twice on the joiner's game** (it put his quest one step ahead) — a step his own game already made is not
  made a second time (`mp_w232_quest_step`).
- **Story talks held back** by the tail of a cutscene or by a partner a few metres off — they start at once when the partner is
  free and near; he joins as a listener (`mp_w232_scene_tail`, `mp_w232_talk_near`).
- **The joiner left behind after a fade that moved the host** — he waits for the host's new place (`mp_w232_follow_wait`).
- **The joiner's clock 9 game minutes behind after the night at Nebakov** — his clock stands with the host's at the right time,
  also when a scene moves the time of day (`mp_w232_clock_stands`).
- **The enemy army's cutscene missing on the joiner's screen** when his own nightmare video had started first — the video his game
  already plays is not played over again, and the scene after it plays (`mp_w232_video_own`).
- **The joiner's game closing at the siege's start** where a fighter chose an opponent that has no fighting body on his game — such
  a fighter goes on without it (`mp_w232_null_target`). **A second place of the same kind can still close the joiner's game at the
  battle's start** (once in two runs on our bench): save before the battle; if it closes, he starts again and joins.
- **On our bench the siege went to its end** on both games in one run of two: the gate broken, the attackers inside killed, the same
  deaths on both games, no ally turning on a player, and the final cutscene on both screens within a tenth of a second.
- **Written down, not fixed:** a host wanted at Trosky is arrested after the talk with Ptacek (settle it first); Ptacek can be
  hidden on the joiner's screen during the escort; the card "preparing for the tour" shows to the talker only; the infirmary brawl
  after Klara's talk is the host's (the host starts that talk).

### WO-231's leftovers

- **A step the host refused as already taken** no longer brings the host into the joiner's leftover talk (on our bench, the
  healer's case of your 0.66.6 session: 3 of 3, the quest never went back, the host not moved).
- **The joiner's HUD after a talk that ends for want of a partner** is on his screen within 0.6 s (3 of 3; it was 1.3–1.5 s).
- **Not done** (cut for time, written down for the next build): the host's choked man on the joiner's screen and the joiner's own
  takedown prompt (the bench could not stage the host's takedown); the objective's mark while the objective moves (the bench could
  not move it); codex entries for both. The black screen marked "DARK" in your 0.66.6 session: the two screens' frames read the
  same brightness on our bench.

## From 0.66.9: whoever starts it leads it

Everything below is **on** by default; `mp_w231_status` in the console lists the switches.

### A story conversation the joiner started went on without the host

In your session the joiner's talk with Ptacek sent you both on the road to Nebakov, and later back to Trosky. Each time the story's
next conversation started on the joiner's screen the moment his ride ended — while the host was still riding, 1,400 metres away.
The host joined late from a distance, or not at all: he never heard Bergov's report.

- **Now whoever starts a story conversation leads it.** His game runs it, and **the other is brought next to him before its
  first line**: when the conversation is set off by a ride or a scene, it waits until the partner is out of his own ride, fade or
  load and stands beside the talker, then starts. On our bench (your Trosky ride, from a copy of the host's save) the conversation
  waited about four seconds after the joiner's own ride ended, the host was brought 1,500 metres to the joiner's side, and the
  host heard Bergov's report from its first line to its last (19 of 19 lines, both choices). The other way round — the host
  leads — works the same: the joiner was put beside the host half a second after the host's ride ended.
- **Nothing moves you while you are in a conversation or listening to one.**
- **If a guard of the place stops the one who listens** (the host was wanted at Trosky in his own world, in your session and in
  every one of our runs from that save), his listen ends at once and **he answers the guard himself**. In your session he could
  not: his keys were the listen's, the guard took the silence as a refusal, and it ended in a fight. The mod does not put him
  back into his partner's conversation by itself until the guard is done; "Join conversation" still works.
- The switch: `mp_w231_story_talk`.

### A place the joiner walks into counts for both

The story waits at many places for "the player" to arrive (the start of the race, a room, a yard). Until now only the host's
steps counted.

- **Now a story place counts as entered when either of you walks in.** The joiner's step runs once in the host's world, as if
  the host had walked in; when the host follows, nothing happens twice. Places that are each player's own (trespassing, private
  rooms, shops) stay each player's.
- **On our bench** the race started when the joiner rode in alone, both orders worked, and the room where the host's game closed
  in the 0.66.5 session played its scene for both when the joiner walked in first — with no crash, even with 0.66.6's fix for
  that crash switched off.
- The switch: `mp_w231_entry_counts`.

### A step taken twice sent the quest back

In your session the host had already been treated by the healer when the joiner talked to her: her conversation offered the same
step again, and taking it moved the host's quest back and played the healing card a second time.

- **Now a step the host's world has already taken is not taken again** from the partner's conversation; the joiner's game is
  given the host's quest state instead.
- **Not shown on our bench**: the healer would not offer that step again from the saves we have. The fix is checked by its
  tests and against your session's logs.
- The switch: `mp_w231_step_once`.

### The joiner's HUD gone after a conversation

- **Now the HUD is checked after every conversation, scene and listen** — whether it is really on screen, not only whether the
  setting says so — and brought back if it is not. On our bench it was found gone six times and came back each time.
- The switch: `mp_w231_hud_back`.

### The joiner's game of dice faded the host's screen

In your session the joiner sat down to dice at Nebakov: no table opened, and the host's screen went black for fifty seconds — the
joiner's start of the game had been run in the host's world as well.

- **Now a minigame the joiner starts is his own**: nothing of it is run in the host's world. On our bench (your seated dice
  player, from a copy of the host's save) the host's screen stayed as it was in every try; with the switch off it went black
  for 49.7 seconds, as in your session.
- **The table still does not open for the joiner** (see "What was not done").
- The switch: `mp_w231_dice_own`.

### The opponent's blocks in the host's duel

- **The joiner now sees the blocks and perfect blocks** of an opponent the host fights: in your session's duel the joiner's
  copy of the captain played his hits and his attacks but none of his 19 blocks. On our bench 10 of 10 blocks were shown, within
  a seventh of a second; with the switch off none of 14.
- **Not fixed: the copy's stiff pose** now and then in that fight (one to four seconds; once 49 seconds after the fight).
- The switch: `mp_w231_npc_defence`.

### A man the host chokes

- **The joiner's copy of a man the host chokes now stays in the host's hold** and falls when the host's body falls, instead of
  dropping at once and getting up again and again. **Not shown on our bench** (no villager to try it on); checked by its tests.
- The switch: `mp_w231_ko_body`.

### What was not done

- **The objective's place on the joiner's map** after the escort changed: in the game the objective is Ptacek himself, and the
  joiner's mark follows his copy of Ptacek; not changed in this build.
- **The joiner's game of dice opening its table** : the game's table is linked to the game's single player; opening it for the joiner through the host's
  order was the last part of the work order and was not done in the time.
- **The takedown prompt** the joiner did not get when he crouched by a choked man: not looked into in the time.
- **The black screen** a tester marked "DARK" after a shared wait: not looked into in the time.
- **The ride to Nebakov** could not be set up on our bench (no save stands at that moment); it works the same way as the ride
  back to Trosky, which was.
- **Codex entries** you unlock in a conversation still go to the one who talked only.

## From 0.66.6: a cutscene either of you starts plays for both

Everything below is **on** by default; `mp_w230_status` in the console lists the two switches.

### A cutscene the joiner started played for him alone

In your session the joiner talked to Tomas's sister, and the execution scene ran on his screen for six minutes with nobody in it.
The host, across the yard, saw nothing; afterwards nothing was right until the host passed time.

- **Why.** The scene belongs to the host's world: its people are the host's. The joiner's talk asked for the scene, and the
  host's game was told so twice — and said no twice, because a cutscene was never started in the host's world from the
  partner's story step. So the host's world never loaded the scene's people, and the joiner's game played the scene's camera
  over an empty yard.
- **Now there is one scene, and it is the host's world's.** Whoever's talk or step asks for it, the host's world starts it,
  with its people; **the host sees it from its start wherever he stands**, and the joiner's copy plays along with the host's.
- **Afterwards** the one who was somewhere else is put next to the other, and the clocks agree.
- **A conversation that starts by itself after a scene** (as after the execution): the partner listens from its first line.
- **While a scene plays, the mod leaves its people alone**: it no longer dresses an actor's copy back into the host's clothes
  in the middle of the scene, and the leash no longer counts down against a player who is in a cutscene.
- **A black fade or a text card** that the story shows each of you is shown once on each screen (the joiner used to get the
  fade twice). After a card that puts you both on one spot, the joiner steps off it.
- **On our bench** — the scene of your session, from a copy of the host's save — the scene played on both screens with its
  people in every run: started by the joiner's talk with the host 85 metres away, by the host's own talk, and by the host
  walking in. After its first ten seconds the two screens were within a second of each other. A card that passes time (the
  joiner buying a horse) played on both screens too.
- **Not right yet:** the joiner's copy of a scene starts two to three seconds after the host's and catches up. When the host
  starts a scene while the joiner is far away, the joiner gets his picture back up to seven seconds after the host, and is put
  next to him a few seconds after that. The black "some time later" screen comes up to four seconds apart on the two screens.
  `docs/KNOWN-ISSUES.md` has the list.
- The switch: `mp_w230_scene_both`.

### The host's game closing when he walked into the same scene's start

In your session the host's game closed twice when he walked into Tomas's room with the medicine.

- **What it was.** The fault is in the game's own quest log, and the game does it without the mod too when it is brought into
  the same state: we loaded a copy of your save into the game alone, walked in, and it closed in the same place. When one step
  into a room finishes **two** objectives of a quest at once, the quest log starts tidying up for the second while it is still
  in the middle of tidying up for the first, and trips over its own list.
- **Why your session reached that state.** In the game alone you enter that room long before you bring the medicine: one
  objective per visit. In your session the **joiner** went into the room and talked, and the story moved on from his talk —
  but the room only counts the **host's** body, so "get to Tomas" was still waiting for the host. When the host walked in with
  the medicine, both objectives finished in one step.
- **The fix.** When a story step arrives while the quest log is still busy with the step before it, the mod now holds it back
  for that moment and runs it right after — the order it would have had on two separate visits. Nothing of the game is changed.
- **On our bench**, at the door of your session: with the fix the host walked in five times; the scene started and played
  on both screens every time and no game closed. With the fix switched off, the host's game closed at the first try, in the
  same place as in your session. The game with no mod at all closed in two of three tries from a copy of your save.
- **What we could not check:** the story has about forty places of this kind. We tried the one you found.
- **Still open:** the joiner walking into a story place does not count as walking in for the story — only the host's body does.
  That is how the story got ahead of the room. It is safe now, but it is not changed; if a place "does nothing" for the joiner,
  the host has to walk in.
- The switch: `mp_w230_step_thread`.

### What our last checks of this build found — and fixed

We ran the older checks again on this build's code. One of them found a fault this build's own change had made:

- **The joiner's game closed when the host loaded a save after the wedding's chain of scenes** — two times of two. The
  cause: the mod now learns sooner that the host's copy of a scene runs, and in that chain it started one scene on the
  joiner's game a twelfth of a second before the game's own story did. A scene started twice leaves something behind in
  the game that makes the next load of a world fail.
- **Fixed before this build was made:** a scene the joiner's own story starts is left to the story. With the fix the same
  chain played twice on our bench with each scene started once, and the host's load after it passed three times of three.
- **What that costs:** in such a chain the joiner's copy of the second scene starts four to six seconds after the host's and
  catches up by playing a little faster — as it did in 0.66.5.
- **What we could not do in the time:** the fix came in the last hours. The duel check, the talk-and-trade check and the
  second "how alike are the two screens" run were not repeated on this build; the checks that did run are in the findings.

## From 0.66.5: the fixes from your session on the 0.66.3 test build

Everything below is **on** by default; `mp_w229_status` in the console lists every switch.

### Stuck after the prison scene

In your session, after the release from the cell the joiner was put a metre from the host and could not walk away for about 45
seconds: he walked on the spot, boxed in on every side.

- The mod used to look only at the ground when it put you somewhere. **Every place the mod puts you now is checked for room for
  your body** — walls, carts, crates, tables and people — and the next place is taken when there is none: after a scene, when the
  leash pulls you back, when a join puts you "beside the host", when you follow a scene. Each refused place is written in the log
  with the reason.
- **A second later it looks again**, and if you stand inside something after all, it moves you once more.
- `mp_unstuck` frees you from exactly this.
- On our bench: the release from the wedding's save, 5 runs, the joiner walked away every time; 10 more placements at the
  other hand-offs of that chain (the guards' arrival, the leash, a join, a scene), none inside anything; a joiner wedged on purpose
  was freed 3 of 3. We could not make the exact wedge of your session happen on the bench (the spot itself is free there), so the
  fix is the check of every place, not a change for that one spot.
- The switch: `mp_w229_place_free`.

### The rescue after the host loaded a save

In your session the host loaded a save after the release; the joiner's rejoin was refused ("different money") and he was sent
back to his own save.

- **Your game was not wrong, and neither was the host's.** The story dresses Henry in the prison's clothes after his arrest and
  keeps his own things and money under that outfit. The mod's check of your character saw three pieces of clothing and no money
  where your saved character had his whole kit, and called that a loss. **The check now knows the story's outfit**: such a
  rejoin goes ahead, with a line in the log saying why. On our bench: 5 rescues of 5 in that place, your inventory the same
  before and after.
- **A real difference no longer throws you out of the session.** The join is tried once more by itself; if it fails again you
  are asked: **F11 try again, F12 load your own save**. Nothing loads until you answer, and the host is told.
- **Going back to your own save no longer crashes.** In your session the joiner's game closed half a minute into loading his
  own save. The host's people were still being put into his game while it loaded. From the moment your game goes back to your
  own save, nothing of the host's world is applied any more, and what was still waiting is put aside. On our bench the old way
  crashed 6 seconds into that load; with the fix, 4 loads of your own save after a failed join, none crashed (we aimed for 5: the fifth run was lost to our bench
  before the join, not to the game).
- The switches: `mp_w229_henry_story`, `mp_w229_join_keep`, `mp_w229_load_gap`.

### The debug text over the joiner's screen

In your session lines of the game's own debug text covered the joiner's screen from the wedding's other-character cutscene on
— people's combat states on the left, an animation queue on the right — and `ai_DebugDraw 0` / `ca_DebugText 0` did not clear it.

- It is the game's **combat debug panel**. The game has its own keys for it, read straight from the keyboard and not through the
  key maps the mod turned off in 0.66.0: **Shift+I** (the person under your crosshair — in a cutscene the camera looks at the
  actors) and **Ctrl+Shift+I** (everyone). Nothing in the logs says which key was pressed; the logs only rule everything else out.
- **In a session the panel is now turned off again within half a second**, with a line in the log and a short notice.
  `mp_allow_fly on` (for testers) keeps it.
- On our bench: with the fix stood aside, Ctrl+Shift+I put the panel on the joiner's screen and it stayed — the panel of your
  session. With the fix, 9 key presses in 3 rounds: off again within 1.2 seconds every time, with the notice. Through the
  wedding's other-character cutscene, a picture of the joiner's screen every 5 seconds: no panel.
- The switch: `mp_w229_no_debug_draw`.

### What you marked

- **The duel's leftovers.** After a duel the HUD could stay hidden: it is now looked at three seconds after the end and shown
  again (on our bench it was hidden after 4 of 10 duel ends, and came back each time). **The red fight mark under the compass
  still stays after a duel**; we have not found what keeps it. Written in Known Issues.
- **"[in menu]" on your partner's name** when he was not in a menu: it showed for any pause of his game (the clock standing still
  in a scene, for one). It now shows only for a real menu or the inventory. On our bench: 3 of 3 right.
- **The blur that stayed** after you opened the pause menu during a conversation you listened to: the end of the listen put back
  the menu's blur. It now puts back a sharp picture, and closing the menu after a listen does too. We could not stage this on our
  bench (there Esc leaves the conversation you listen to): tell us if the blur still stays.
- **No HUD after a scene**: after a scene your game's HUD is looked at and shown again if the scene left it hidden.
- **The dance at the feast**: the one your partner dances with now leaves her seat on your screen when the dance starts.
  **Her half of the dance still does not play** there: the game gives it up after 15 seconds on the copy of her in your game.
  Written in Known Issues.
- **Flickering animations** (and the game's "animation queue" errors): a person or horse of the host's world now stops walking
  or running only once the stop holds for a moment, so a short stall of the stream no longer flips the clip back and forth. In
  your session most of those errors came from three horses of the wedding. A person standing in a fighting stance is not covered
  yet (written in Known Issues).
- **Two people in a rest pose for a third of a second** right after the join: the game's own repair caught both at once; no
  change.
- The switches: `mp_w229_duel_hud`, `mp_w229_menu_badge`, `mp_w229_menu_dof`, `mp_w229_hud_back`, `mp_w229_dance_stand`,
  `mp_w229_gait_settle`.

## From 0.66.3: the fixes from your long 0.65.6 session

Everything below is **on** by default; `mp_w228_status` in the console lists every switch.

### Scenes: the joiner sees what the host sees

In your session the joiner sat in front of a black screen for more than eight minutes at the wedding, was left behind when the
story moved the host, and was then reported for trespass where the story had put him.

- **A scene the host's story plays is shown on the joiner's screen with the host's**, and it ends when the host's ends. On our
  bench, through the whole chain of your session (the guards at the wedding, the cell, the release), the joiner's longest black
  screen with nothing playing on the host's was **1.9–4.9 seconds** in five runs; with this switched off it was black for more
  than eleven minutes and never came back.
- **While the host plays another character**, the joiner watches that cutscene and listens to that character's conversations
  from their first line — the lines, the voices, the host's choices — with nothing of the mod drawn over them. On our bench he
  listened for **96–99.6 %** of the host's conversation time in that stretch, and no "held" message was shown.
- **When the story moves the host** (a fade to another place, a text card, the cell), the joiner is put next to him, on the
  same time of day: 1 metre from the host at the release in every run.
- **The joiner stays Henry.** His own game no longer switches him into the other character.
- **No trespass for standing where a scene put you**: 14 reports in your session, none on our bench.
- **A scene's end is counted once** (your session's log had it up to three times; a scene that "never ended" kept the next one
  from starting).
- Two rare faults found on the way and fixed: **a quest that jumped back** and played its scenes a second time, and **a crash of
  the joiner's game a few seconds after the wedding brawl**.
- The switches: `mp_w228_scene_close`, `mp_w228_scene_follow`, `mp_w228_card_follow`, `mp_w228_fader_host`, `mp_w228_keep_henry`,
  `mp_w228_listen`, `mp_w228_clear_view`, `mp_w228_own_body`, `mp_w228_figure_as`, `mp_w228_trespass`, `mp_w228_cp_order`,
  `mp_w228_blow_guard`, `mp_w228_apply_again`.

### The rejoin after the host loads a save

- In your session the joiner waited **141 seconds** to come back after the host's load, behind a fight that was not his (two of
  the host's people brawling). **A rejoin no longer waits on somebody else's fight**: it ends what his own game holds of it and
  goes, 12 seconds at the most. On our bench the wait was under 2 seconds in all 16 runs — beside a brawl, in a real fight of
  his own, just after a hit, in the middle of a duel, and idle.
- While the partner's load does wait for a moment, **the host's line says on what** ("is ending a fight before loading"), not
  "loading (world)".
- A duel between the two of you is called off by a load, with no loser.
- The switch: `mp_w228_join_fight`.

### Conversations

- **The courtship at the wedding nobody could start.** One of you took the bailiff's son's bet; the girl then had nothing to say
  to the other. A quest conversation that your partner's step opens is now open for you too. On our bench: started by the
  joiner, the host can court the girl, 3 of 3; started by the host, the joiner can, 4 of 4; and twelve more quest conversations at the wedding that a step of one
  player opens, each started by the other, 12 of 12.
- **A talk the joiner started that took eight seconds and then opened strangely.** Now and then the joiner pressed talk on
  somebody, nothing happened for eight seconds, and then a conversation opened with no greeting and the haggling lines in
  it — and the host could not listen in. The mod had frozen the villager's copy again a moment after the talk woke it (its
  check for copies that are awake ran before the talk's exemption arrived), or had given it one of the host's orders in the
  middle of the talk. A copy you are talking to is now left alone until the talk is over: on our bench 1 of the joiner's 93
  talks since went the slow way, against 10 of 133 before. The switch:
  `mp_w228_talk_keep`.
- **A bark no longer keeps you out of your partner's conversation.** You do not listen in while you are in a talk of your
  own — but the mod took any bark for one: your own Henry saying he is hungry, a guard calling at you, a neighbour's
  greeting in passing. If that fell into the second in which your partner's conversation began, you were left out of it for
  as long as it went on. Found on our bench in this build's last checks (a whole conversation of the wedding's chain was
  lost to it); fixed: the mod now asks whether you are in a *conversation* of your own. On our bench, with your game saying
  "in dialogue" for no conversation just as your partner's began, you are let in every time (before: kept out 3 of 3), and
  the wedding's conversation that was lost is listened to from its first line (99.6 % of it). A real talk of your own still
  comes first. The switch: `mp_w228_listen_bark`.
- **A conversation you listened to lets you go when it ends.** In your session the joiner was left without his HUD, with scenes
  still open, after a conversation he had joined. Now the listener has his controls and his HUD back within a second of the
  starter's end: 30 of 30 conversations in this build's last bench runs, the slowest after 0.4 seconds (56 of 56 in the runs
  before). One took 1.2 seconds: in the crowded castle at the wedding's end, where both of our bench's games ran slowly.
- **The camera of a conversation you listen to.** You marked it in every joined conversation: not quite right, and always worse
  for the joiner. It was framed on the listener's own copy of the person spoken to, and that copy often stood or faced a little
  differently. The listener's camera now stands where the partner's stands: on our bench within 15 cm and 3° of it
  on 98–99 % of all moments, for the joiner and for the host alike (0.66.0, the host listening: 80.6 % and 86.5 %), and the
  person speaking is in your picture on 97–99 % of them. A cut reaches the listener's screen about 0.12 seconds after the
  partner saw it (0.66.0: 0.16–0.19 seconds, and up to a second). We wanted every cut inside 0.15 seconds and reach that for
  77 % of them with the joiner listening and 80 % with the host listening; what is left is the way between the two PCs (our
  bench plays your session's connection, with its short stalls) and the listener's own next frame.
- **Your partner's voice in a conversation you listen to** sounded unclear, like somebody talking in passing. It is played as a
  conversation's voice now. We could confirm on the bench that every line gets the conversation's sound setting; whether it
  *sounds* right we need you to tell us.
- **The same picture, not only the same camera.** With the camera in the right place the two screens still differed, and we
  found three more things the game's dialogue does on the starter's screen only. All three now reach the listener: **the blur**
  before and behind the speaker; **the bystanders** the game takes out of the picture (a guard a step from the lens filled a
  third of the listener's screen); and **how the speakers stand** — the game turns them to face each other, the listener saw
  one with his back to the other. A sword at the hip or a hammer in the belt goes with its wearer in all of this.
- **"Headless in cutscene."** It was the listener's own Henry: in a conversation you listen to, your own body stands in your
  partner's shots, and it was drawn without its head — at every distance, on the host's screen and the joiner's alike. The
  game hides its player's head for the first-person view and never showed it again for a camera that looks from outside; the
  switch the mod had been setting for that in earlier builds is one the game does not read in ordinary play. The mod now tells the
  body the game's own way, and takes it back when you have your own eyes again. On our bench the head is there at every
  distance, for the host and for the joiner; with the switch off it is gone again.
- The switches: `mp_w228_talk_open`, `mp_w228_talk_close`, `mp_w228_cam`, `mp_w228_cam_dof`, `mp_w228_cam_hide`,
  `mp_w228_cam_pose`, `mp_w228_cam_self`, `mp_w228_voice`, `mp_w228_head_keep`.

### Your partner's figure, and animals

- **At the alchemy bench and at the anvil** your partner's figure now shows the work (the apothecary's and the smith's own
  movements). Before, it stood in a rest pose for as long as he worked ("animation for alchemy not playing", and the 22:01
  "not synced animations", which was the anvil).
- **Dancing at a feast.** When your partner dances with someone, his figure dances, hands joined with the dancer's.
- **A wolf the joiner kills alone lies down and stays** on both screens. In your session it stood dead on the joiner's screen
  and was then gone; a dead animal left on its feet is now laid down, and if a body is ever taken away by the joiner's game the
  log says so.
- The switches: `mp_w228_bench_pose`, `mp_w228_dance`, `mp_w228_animal_lay`, `mp_w228_body_watch`.

### Stability: the joiner's game closing among people at work

- Found on our bench, not in your session's logs — but 0.66.0's "people at work" is what made it possible, so it is fixed
  here: **the joiner's game could close a moment after a villager's copy finished what the host's villager did** (sat down,
  took up a tool) and was frozen again. Twice in several thousand such moments on our bench.
- The cause is in how the game freezes a person: it takes apart whatever of that person's own behaviour was running. The mod
  kept the copy's day plan from running during such an order, but not its other behaviour, and it let go of the copy one frame
  before the game had really frozen it. Now **none of a copy's own behaviour is started while it carries out the host's
  order**, and the mod keeps hold of the copy until the game itself says it is frozen. On our bench, in a stress that wakes
  and freezes copies many times faster than play does: with 0.66.0's way a copy's own behaviour was run 73,676 times in
  1,885 freezes; with this build 0 times in 3,806, and 0 times in three ordinary runs among a tavern's people.
- **Not closed:** a villager's copy that a feature wakes whole without an order — a guard stopping the joiner, a talk, a
  horse being mounted, a copy whose villager died — is still frozen two minutes later the old way (as since 0.64). That
  happened 491 times on our bench in this round and 44 times in your 0.65.6 session's logs, and the game closed after none
  of them; it is the same step all the same, and it is written in Known Issues.
- The switches: `mp_w228_tree_quiet`, `mp_w228_freeze_hold` (and `mp_w228_ai_window`, an earlier attempt that turned out to
  change nothing; it is harmless and stays on).

### Performance

On our bench's fixed fourteen-minute measure (the smithy, the village, the tavern) this build costs no more than 0.66.0: the
mod's share of the host's frame is 9.2–9.7 ms at the 95th percentile (0.66.0: 10.6 ms), the host's game held 46–52 frames a
second (0.66.0: 47) and the joiner's 70–75 (0.66.0: 73). And the joiner's picture of the host's world is as close as before:
95 % of the people within half a metre of where the host's game has them (0.66.0: 91 %).

## From 0.66.0, in this installer for the first time

Everything below is **on** by default; `mp_w226_status` in the console lists every switch.

### Duels between the two players

You can fight each other properly — to a knockout or a yield. **Nobody dies in a duel**, nobody's reputation changes, no guard
or villager takes a side, and when it is over both of you have the health and stamina you started with.

- **How to start one.** Stand in front of your partner, within 4 metres, on foot, and use the prompt on him: **"Challenge to a
  duel"**. (The same is in the mod menu, Gameplay page: "Challenge your partner to a duel", and in the console: `mp_duel`.) Your
  partner sees a question for 15 seconds: **F11 yes, F12 no** (or `mp_duel_yes` / `mp_duel_no`). No answer is a no.
- **How it ends.** One of you is knocked out where he stands, or yields (mod menu "Yield the duel", or `mp_duel_yield`). It is
  called off with no loser if you walk more than 30 metres apart, if one of you gets into a real fight, a conversation or a scene,
  on a load, or if the connection drops.
- **Who decides whether a blow landed.** The defender's own game. Your partner's swing is on your screen before it lands, so your
  block is judged where you pressed it, and your partner's game shows that verdict.
- **Blocks and perfect blocks.** Hold block and his blow is blocked. Raise your block in the last 0.6 seconds before his blow
  lands and it is a perfect block, as against any enemy; you can answer with a riposte.
- **Lock-on, combos and the clinch work** against your partner as against any opponent. Walk into each other and you grab each
  other — the same clinch on both screens; it ends when one of you strikes or pushes.
- Swords, other weapons and fists all work; friendly fire does not have to be on.
- **In a town** the people around, guards included, do not mind your drawn weapons while the duel runs. When it is over, put
  them away: the law is back.
- The switches: "Duels between players" in the mod menu (the host's setting; console `mp_w226_pduel`), and for the parts
  `mp_w226_pduel_lock`, `mp_w226_pduel_pb`, `mp_w226_pduel_clinch`, `mp_w226_pduel_calm`.

### People at work hold their tools

- **A villager working on the host's screen works at the same place on the joiner's, with the tool in hand**: the smith with his
  hammer and tongs, the cook with her spoon, the basket weaver with the basket in her lap, the sweeper with the broom, the man
  mending the fence with his hammer. Before, most of them stood at their workplace with empty hands, or stood idle.
- The switch: `mp_w226_work` (and `mp_w226_seat_work` for what a seated person takes up).

### Other fixes that came with 0.66.0

- **The naked man at the dice camp, and people dressed late**: a person's clothes reach the joiner at once.
- **People standing where they should sit**: a seat order had to be given again for 39 % of the people before and for 6 % now.
- **An enemy lying "dead" for half a minute after a fist fight** while he stood on the host's screen: he gets up when the host's
  does.
- **Flying.** The game's own developer keys (flight, god mode, debug overlays) are off in a co-op session. (`mp_allow_fly on`
  brings them back.)
- **Thousands of error lines in the joiner's log**: gone. **A caravan's missing horses**: on the joiner's screen now.
- **Local fights** (the joiner's own game runs his fight with an ordinary enemy) are the **host's** setting — in the mod menu,
  Gameplay page, "Local fights". They stay **off** by default.

## Known in this build

The full list is `docs/KNOWN-ISSUES.md`. The ones you are most likely to meet:

- **The joiner's game can close at the start of the siege's battle** (once in two runs on our bench). Save before it.
- **The joiner's game takes much more memory after a big fight nearby** (on our bench 19 GB, against 8.5 GB for the game alone).
  If it slows down afterwards, save, restart it and join again.
- **If the host is wanted at Trosky**, settle it before "Necessary Evil": a guard arrests him after the talk with Ptacek.
- **Fists at arm's length in a duel** are still one grab after another; step back to punch.
- **In a duel, draw your weapon before you accept and stand in the open.** Started with the weapon away, or with something
  between you, your lock on your partner can drop and the mod may not put it back: press your lock-on key again.
- **Dice between the two of you** at the game's tables are not in this build.
- **If you are wanted somewhere and a guard stops you while you listen to your partner**, answer the guard yourself; then use
  "Join conversation" to hear the rest.
- **In the host's duel the joiner's copy of the opponent** can stand stiff for a second or more now and then.
- **A town guard who kills one of you can go on to the other** standing beside him. Put weapons away in towns, and step away
  if a guard comes for your partner.
- **If you are ever stuck where you stand**, type `mp_unstuck`: it frees you.
- **The game's own debug keys** with Ctrl+Shift and the number pad still change how fighters behave in a session; don't press them.
- **Stretches where the host walks and fights as another character** (Godwin) are not shared: the joiner sees that stretch's
  cutscenes and conversations only, and sees the character's body with his partner's face.
- **The joiner's game can still close by itself** now and then. Send the bug report right away: the crash report in it is what
  finds these.
- **The smith** carries his hammer to the fire a few seconds after the host's smith did, and can take the long way round.
- **The camp by the road:** people lying on the camp's own beds are shown on the ground on the joiner's screen.
