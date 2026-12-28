# Known issues (0.67.3)

Plain words, for players and testers. Each line says what you may see, what to do about it if anything, and whether a switch changes
it. The work orders' findings (`docs/WO-215-findings.md` … `docs/WO-233-findings.md`) have the measurements.

**Which build is this?** The launcher's status line, the in-game mod menu and a bug report's first lines say "Official build
0.67.3" or "Unofficial build — not made by Kingdom Come: Together". An unofficial build is somebody else's (or a changed one): it
runs and connects, and its problems may not be on this list. `docs/OFFICIAL-BUILDS.md` explains it.

## People walking and working

- **Walking villagers walk on their own feet now, but not always in the same place.** On the joiner's screen a walking person is
  walked by the game towards where the host's person is (`mp_drive`, on). The steps are right and the feet slide less (not yet
  as little as the host's own); the place is the host's within half a metre about seven times in ten (with the old placed walk
  about eight and a half), and now and then a person is put back a step or more (on our bench about once in five minutes per
  person, a fifth as often as in 0.65.0). A person who falls far behind is put where the host's is in one go. `mp_drive off` gives 0.65.0's placed walk back.
- **When a village is in alarm** (a guard after a wanted player, villagers running to call for help), a running person can be put
  back many metres at once on the joiner's screen, and more than once. On our bench that happened to 2–7 people in five minutes
  of such an alarm with this build and to 0–4 with 0.65.6; the bench could not tell the two apart. Press `.` and say "alarm".
- **A person may still flicker or jerk between two places** — usually for seconds, now and then for minutes. It is nearly always
  someone the joiner's game itself holds somewhere else than the host's stream says (a guest it keeps on a seat, a worker at a
  spot). 0.65.2 leaves such a person where the game holds them after two tries (`mp_holders`, on), which makes it rarer, not gone
  (on our bench about once in half an hour per person, an eighth as often as with the switches off). The price: such a guest may
  sit on a different seat than on the host's screen. Press `.` when you see it and say who.
- **Activities.** Most of what villagers do (working, eating, sleeping) shows on the joiner's copy within a second.
- **People at work hold their tools now** (`mp_w226_work`, on): on our bench, at five kinds of workplace by day, the copy did the
  same work as the host's person 98–100 % of the time with the right tool in hand 97–98 %. What is not right yet:
  - **The smith** changes his tools in the middle of his walks between the anvil and the fire; his copy carries the hammer to the
    fire and puts it away there, up to 16 seconds after the host's smith did (the right tool 77–88 % of the time), and it can take
    the long way round and work up to 2.4 m off for a few seconds before it is put right (the right place 81–83 %).
  - **A housekeeper at the spindle, a scribe at his desk and a person eating with a spoon** sit with empty hands: the game refuses
    those from a seat a copy was put on.
- **A camp the game made up on the road** (a random event of the host's game): its beds, dice table and fireplace exist only in
  the host's game. People lying or sitting at them are shown by the host's animation with nothing under them on the joiner's
  screen, and can stand where the host's lie.
- **Seated guests** jump between seats much less than in 0.64.3, but not never. Press `.` when one jumps.
- **People who sit, eat or sleep** are now on the host's own seat or bed on the joiner's screen (`mp_w225_carry_out`, on): on our
  bench 96–98 % of the time (at night 92–98 %). The copy is woken for a moment to sit or lie down and frozen again, its own decisions
  switched off meanwhile. Still: **a bed or seat the joiner's game refuses** (rare on the bench) leaves the copy standing beside it;
  a copy whose seat loop will not hold is sat down again up to three times and then left where it is; a copy far from the joiner
  (beyond 80 m) is seated when he comes near. Press `.` and say who, when someone stands where the host's person sits or lies.
- **Villagers who sit down right after a brawl** may swing a fist from their seat on the joiner's screen for a moment: the joiner's
  copy still holds its fight stance from the brawl when it is woken to sit. Seen once on the bench (two neighbours after a village
  fist-fight). Press `.` and say "brawl" if you see it.
- **Horses of the animal care** (very long names) may still behave as the joiner's own horse (frozen) rather than the host's.

## Fights

- **The joiner plays the game's dice against its people since 0.67.0** (`mp_w232_dice_npc`, on): talk to a seated dice player and
  take the dice rows, or press "Play dice" at a town inn's table. The host's world holds that NPC for the joiner while the game
  runs (the host sees him seated across the table); the stake moves once on each side. On our bench: 5 of 5 games to their end at
  Nebakov and 3 of 3 at Zelejov's inn, the money right on both games every time. What is not the same as the host's game: **the
  game's badges were not tried** by the joiner, and **a quest's dice** (the knight in "For Victory!", Ptacek at Nebakov) were not
  played on our bench. If the table does not open, press `.` and say "dice" and with whom.
- **Dice between the two of you** at the game's own tables are **not in this build** (planned, cut for time). The mod's own dice
  (WO-6) work as before.
- **In the host's duel, the joiner's copy of the opponent can stand in a stiff pose for one to four seconds** now and then
  (once, after the fight, for 49 seconds on our bench); the mod puts the host's movement back each time. The blocks are shown
  since 0.66.9 (10 of 10 on our bench, within a seventh of a second).
- **A man the host chokes** should stay in the host's hold on the joiner's screen and fall when the host's body falls
  (`mp_w231_ko_body`, on, 0.66.9); still not shown on our bench: in 0.67.0's tries the bench could not make the host's own
  takedown happen (12 tries). **The joiner's own takedown** of a villager goes to the host's world and both bodies go down (on our
  bench, once), but **the prompt may not show on the joiner's screen** when he crouches behind the man; not shown either way.
  Press `.` and say "takedown" if you see it.

- **A town guard who kills one of you can go straight on to the other standing beside him.** On our bench (0.67.0's soak) a
  Trosky guard, called by a brawl nearby, found the host with his sword drawn, warned him and then killed him; the host's game then
  gave the guard the joiner's figure as his next opponent, and the guard's copy on the joiner's screen fought the joiner and killed
  him too. The host's game decides whom its guard fights (the mod's rule); both woke at the respawn place. Put weapons away in
  towns, and step away from your partner if a guard comes for him. Press `.` and say "guard" if a guard turns on the one of you
  who did nothing.

- **An enemy the joiner brings to a quarter of its health goes down wounded, alive** — the game's own rule — and needs the
  finishing blow: use the game's finishing prompt on it (the host's world performs it, about five seconds). On our bench the
  joiner, alone, killed 19 of 20 enemies this way or with a standing blow, dead and lootable on both screens. Press `.` and say
  "knocked down" if the prompt does not come or does nothing.
- **Local fights are off by default** ("Local fights" in the mod menu, Gameplay page; the host's setting since 0.66.0, console
  `mp_w225_duel`): the joiner's own game runs his fight with an ordinary enemy. On our bench the joiner killed 10 of 10 enemies
  alone with them off, and 9 of 10 with them on (one enemy went down, the host refused the finishing as "too far" three times, and
  it got up); with them on, an enemy fighting the joiner was aimed at him only two thirds of the time on his screen.
- **The joiner's game closed once** on our bench in WO-225 (in the village scene), with no report from the mod and no Windows
  error; earlier work orders' benches saw the same kind of close. Not reproduced since. Send the bug report if it happens.
- **The joiner's game can still close after people die near the joiner.** On our bench (a staged massacre: 40 deaths near the
  joiner, one every 15 seconds) 0.65.2's way closed the joiner's game in 2 runs of 7, each time about two seconds after the mod
  threw a dead body down itself, 2.5 seconds after its death. This build no longer does anything to a dead body for its first six
  seconds (`mp_w224_death`, on): 5 runs, 200 deaths, no close. That is fewer, **not proven gone**: what the game frees under the
  body in those seconds is not found. If a game closes during or after a fight, start it again and send the bug report at once:
  the crash report goes with it. `mp_w224_death off` gives 0.65.2's way back. WO-222's bench saw two more joiner closes in fights,
  in another place in the game's combat code, and one host close on the game's renderer thread after an hour of fights; neither
  was seen in this build's finals.
- **A dead copy the game does not lay down at once stands for six to ten seconds** (one that sat or knelt when it died, or one
  far from the joiner); in 0.65.2, three. In a fight next to the joiner the body lies about one second after the death.
- **Enemies notice the joiner now** (`mp_w223_perceive`, on). A hostile camp or patrol makes the joiner out as it would the
  host — by the game's own measure of how well he can be seen and heard, with his own crouch, light, noise and stealth skill — and
  fights him in a real fight of the host's game. What is not yet the same as for the host:
  - **The distance.** At a walk the joiner was noticed a few metres further out than the host on our bench, at a sprint a few
    metres nearer; every stage up to the draw came within a second of the host's at both
    paces. Crouched in the dark he gets nearer than the host does before anyone notices (his game reports him a little darker
    than the host's own).
  - **Now and then nobody notices him.** In one bench walk of eighteen the joiner reached the middle of a camp and stood there
    unnoticed: the one bandit facing him did not see him where he had stopped, two slept, two stood with their backs to him.
    If a camp ignores you although a bandit plainly looks at you, press `.` and say "ignored" — and whether it woke when you moved.
  - **A camp's warnings are not heard by the joiner.** A camp does not attack a crouched or unarmed visitor at once: it warns him
    for half a minute, then attacks (or at once when he walks up to one of them). The host hears "get out"; the joiner hears and
    sees nothing during that half minute, then the camp attacks. An armed joiner who stands on its ground is attacked at once,
    as an armed host is.
  - **Wolves and wild dogs.** The rule is in (an animal that hunts the host hunts the joiner); our bench could not stage a hunt,
    so it is not shown. Tell us what they did.
- **Both players at a camp** (`mp_w223_split`, on): when the camp's fight starts with the joiner and nobody is on the host, one
  bandit near the host is sent at him (the game's own attack call and "fight this one", for six seconds; then the game picks
  again). On our bench each player had an enemy on him within five seconds in 23 fights of 25 (3 of 5 with the switch off); in
  one of the two the host stood outside the camp's ground and every bandit took the joiner for over ten seconds.
  `mp_w223_split off` leaves it to the game.
- **An enemy fighting the joiner on the host's screen now fights him on his own** (`mp_w223_copy_target`, on): on our bench its
  copy was in his fight and aimed at him in 99.8 % of the time it should be, also when both players are on one bandit (before,
  such a copy could go on swinging at the host's figure for minutes). One bench scene, with a joiner who had lost his weapon,
  showed copies standing idle for a minute while their host NPCs came at him; press `.` and say "idle enemy" if you see that.
- **Some blows on the joiner are still the host's guess, not his own game's verdict.** On our bench, with this build: about 1 to 2
  blows in 100 in a camp fight and when a bandit swaps between the players, about 5 in 100 over a long session of scenes, and 2 to
  14 in 100 in a duel where the joiner dodges a lot (in the worst run, six of seven from one bandit that changed its weapon in the
  fight). The copy of an enemy now plays the same chain of swings as the host's enemy (`mp_w224_chains`, on); the guesses left come
  in bursts from a single copy that its own game would not let attack for a moment, after a combo finisher it did not reach, or
  on the first blow of a copy not yet in the joiner's fight. The host waits up to 3 s for his verdict, then sends its own. A blow
  you blocked or dodged on your screen is never charged on top of it: a late verdict of yours stands, and a host verdict already
  applied is given back (`mp_def_wait`). **Blows inside a grab** are judged by the host. Press `.` when you take a hit you did
  not see coming.
- **A combo's finisher** is sometimes a plain blow on the joiner's screen (when the copy's own combo had not counted the chain:
  on our bench about two finishers in five). **A chain goes on after you dodged its blow**, because on the host's screen it did.
- **A clean hit of the joiner's sometimes draws no flinch.** In a fight both players are in, his clean hits made the enemy
  flinch every time on our bench (16 of 16); in a fight he had alone, mostly (9 of 12). It can fail for a stretch — the host's
  game then reads the enemy "out of combat mode" and plays no hit reaction — on an enemy whose fight with him was broken off
  and taken up again: our bench's own duel scene, where the bandit's fight is stopped and started by the bench, had 14 of 27
  (16 of 17 before enemies noticed the joiner). The hit wounds and kills either way. Press `.` and say "no flinch", and what
  happened just before.
- **The joiner lands fewer blows than the host** on our bench (about one swing in five touched a body, the host's one in two): his
  attacks are cut short when he is struck, and the enemy blocks and dodges as the host's does. Every touch goes to the host and is
  judged there. The bug report now says, per swing, what it touched or why not (`W222-SWING`), and its briefing has one line for it.
- **An enemy that runs away (or begs for mercy) stays the joiner's enemy** (`mp_flee_live`): it runs on his screen and his blows on it
  count (on our bench every blow of his on a runner reached the host and landed). Our bench could make an enemy flee only now and
  then, and its joiner knocked a runner down but did not see one die: press `.` and say "runner" if one cannot be killed. A runner
  the joiner strikes may turn and fight him again.
- **A knocked-down copy stays down while its host NPC lies**; it may fall or get up a few tenths of a second after the host's, and
  on our bench one get-up in a handful was not shown.
- **Grabs** (`mp_w224_clinch`, on) play on both bodies on both screens and end on both: on our bench 19 of 20 of the host's grabs
  and all 23 of the joiner's showed on the other screen within 1.5 s. What is not the same yet: **the strike out of a grab** is
  a plain strike on the joiner's screen, not the paired one; **two grabs at once** (both players and one enemy) can break one of
  them early on one screen; and in one bench run a grab ended early on one screen and the other held on for 2.5 s. An enemy that
  **changes its weapon** fights with the new style at once on the joiner's screen, but its hands may show the old weapon for up to
  ten seconds.
- **The host's frame rate in fights** may drop a few frames a second with the fast fight updates of 0.64; `mp_npc_bands off` in the
  host's console brings back the old rates. Tell us if you see it.
- **The mod's own work on the host** costs about 1.9 ms of a frame on average and, in about one frame in twenty, 10 ms
  (our bench; 0.65.0: 2.8 and 13 ms). The target was 1.5 ms in that one frame in twenty. The bug report's recorders now write
  their files on their own thread; what is left is the reading of the game's state itself, which has to happen on the game's main thread. A stutter on the host you can feel: press `.`.

## Duels between the two players

New in 0.66.0 (`docs/WO-226-findings.md`, section 5). A duel goes to a knockout or a yield; nobody dies.

New in 0.67.0 (`docs/WO-232-findings.md`, section 1): the verdict at once, the clinch that ends by itself, the loser's half of a
clinch strike, the perfect block's cue and the riposte. Each has its own switch (`mp_w232_status` lists them).

New in 0.67.2 (`docs/WO-233-findings.md`, section 4): the lock that comes back, the end that sets both of you at ease, the duel
nobody fights that ends by itself. `mp_w233_status` lists the switches (`mp_w233_duel_lock`, `mp_w233_duel_ease`,
`mp_w233_duel_quiet`, `mp_w233_duel_ledger`). On our bench, in the three runs that passed (60 duels, half with swords and half
with fists, each player challenging half): the same loser on both screens 60 of 60, both of you out of the fight 3 seconds and a
minute after each end 60 of 60.

- **Your lock on your partner comes back by itself while you hold a weapon** (`mp_w233_duel_lock`): when the game drops it (you
  drew after accepting, "no weapon or no enemy", something between you, a hit), the mod starts your combat again and locks your
  partner. On our bench, in the sword duels of those three runs, 30 of 30 late draws were locked at once and 182 of 182 of the
  game's own drops again within 0.15 s. With nothing in hand nothing is forced: draw, and it locks. Press `.` and say "duel lock"
  if you have to turn to your partner yourself.
- **In a fist duel the lock is the game's own.** After a knockdown it can take about four seconds to come back (4.4 s once on our
  bench, after the knocked-down player got up). Press your lock-on key, or wait.
- **At the end both of you are out of the fight** (`mp_w233_duel_ease`): your partner's figure stands at ease and you can
  challenge, talk, trade and fight others again. If the red fight mark under the compass stays long after a duel, press `.` and
  say "after the duel".
- **A duel nobody fights ends by itself** after 30 seconds without a blow from either of you, with a warning 10 seconds before
  (`mp_w233_duel_quiet`). It ends "apart" only when you stay more than 30 m apart for 5 seconds: a jump or a fast travel is not
  apart. Our bench did not stage either; the mod's own tests cover them.
- **A blow that lands on a passer-by during a duel is an assault**, the game's own rule: a villager or a guard takes up the fight
  and the duel ends ("The duel is off: a real fight began."). In two of our bench's runs in the village, people walking into the
  fight ended four duels of 40. Duel away from people.
- **A blow that lands on your partner just after a duel's end** counts as a blow on a person: on our bench villagers then fought
  the joiner's figure on the host's screen. Put your weapons away when a duel ends.
- **The two of you do not push each other around.** Each player stands where that player's own game has them, so in a clinch your partner
  can look a step or two away. Since 0.67.0 the losing half of a clinch strike is played on the loser's figure on the winner's
  screen (`mp_w232_duel_half`).
- **A clinch neither of you acts in breaks after 4 seconds** (`mp_w232_duel_clinch_idle`; on our bench 4.1–4.8 s, 15 of 15).
- **Fists at arm's length are still one clinch after another.** The game grabs by itself at that distance: about five seconds after
  a clinch ends, the host's game starts the next one (it did so with the fix switched off too). Step back to throw a punch.
  Compared in 0.67.2 with the game's own fist fight against an NPC: 20.2 swings a minute there, 17.7 in our bench's fist duels; the
  grab at arm's length was not changed (`docs/WO-233-findings.md`, 4.4).
- **You see whether your blow counted almost at once** (`mp_w232_duel_fast`): on our bench a seventh of a second in the middle,
  and at worst 0.7 s when the link stalled. A blow the defender's game charged to stamina only is judged too; a blow your game saw
  land is not thrown away for a little distance (`mp_w232_duel_reach`); a sword is not judged as a fist (`mp_w232_duel_weapon`).
- **Our bench's duels had fewer blows a minute than we aim for** (8 to 12 in about half of them): every blow sent was judged, but the
  bench swings slowly. Tell us if a duel feels slow between real players.
- **A duel in a town ends when someone near draws a weapon** ("The duel is off: a real fight began."), as since 0.66.0. On our bench
  once, when a villager who had just come back into the host's range drew on the two of them. Put the weapons away and challenge
  again.
- **The perfect block shows the game's own cue and has the game's own window** since 0.67.0 (`mp_w232_duel_cue`): your partner's
  swing winds up as an NPC's does, the green shield shows on your screen, and the game itself decides whether your block was
  perfect. **The riposte** after it is the game's riposte on both screens. On our bench: the cue 30 of 30 and the riposte 15 of 15.
  If a riposte shows as an ordinary swing on your partner's screen, press `.` and say "riposte".
- **A refused grab** (one the other game would not start) was not tried on our bench: the host's game always started its own first.
- **A duel that will not go on.** In one bench duel with fists at arm's length neither game would start a clinch any more and
  the joiner's clicks did nothing for the rest of it. A fix is in (the joiner's own grab goes through after 2.5 s); the
  state did not come back in the twenty duels after. If no blow lands for many seconds: step apart, or yield and challenge
  again — and tell us.
- **A grab can show on the joiner's screen alone for a while.** When the joiner grabs again right after a strike out of a
  clinch, the joiner's game starts the new clinch at once and the host's game can be late with it: once on our bench by 17 seconds
  (of 38 clinches; the others were on both screens within a second or two). The fight goes on meanwhile.
- **After a duel in a town, put your weapons away.** While the duel runs the people around do not mind the drawn weapons;
  when it is over a guard who sees one says so, as the game does.
- **The host's game checks the people around every five seconds during a duel**; each check costs it one frame of about 10 ms
  in a town. `mp_w226_pduel_calm off` stops the check (and guards mind the weapons again).
- **Not tried:** duels on horseback (refused), with bows, and with more than two players.

## Horses

- **The joiner's horse may look bare on the host's screen** (no saddle), while it is saddled on the joiner's: the starting saddle is
  a gift to the buyer in the buyer's game only. The bags work all the same.
- **Host: do not buy a horse the joiner has already bought.** While the joiner's horse stands in the trader's yard, the trader
  offers it to the host as well (the game's rule for "for sale" is per player). If the host buys it, the horse stays the joiner's,
  the host keeps his own, a message says so — and **the price is gone** (the game takes it before the mod can step in).
- **Food dropped out of a horse's bags near the horse trader's stable may vanish** before the other player picks it up (an onion
  and an apple on our bench). 180 m away the joiner's food passed both runs; food out of the host's own horse is untested (our
  bench's script could not put food into it). Weapons, money and tools passed both ways.
  `mp_horse_drop off` turns the shared drop from a horse's inventory off.
- **A host who loads a save before the mod is connected** keeps the horse record of the running session, not that save's. It is
  right when the save is the newest one; after loading an older save this way, the joiner may be told a horse is his that he had
  not bought yet in that world. Loading from inside a session is not affected.
- **A horse ridden far from the other player may jump back on the other player's screen** for a moment (up to about 130 m on our
  bench, with the other player some 270 m away): there the ground is not loaded and the game's own fall-through rescue puts the
  horse back. Riding together it does not happen: over 24 stretches side by side the two horses were never more than 1.25 m apart
  between the two screens.
- **The first time a player mounts**, the game's own "Riding a horse" page opens and holds that player's game until it is closed.

## Items and the world

- **Chests are each player's own** (by design): a chest the host emptied is still full for the joiner, and the reverse.
- **Herbs picked from a patch** (the gathering, not a loose item) are each player's own.
- **Loose items lying in the world** (a sword on the ground, a coin purse) may not be the same for both players.
- **Carts** follow the host's carts on the joiner's screen about a metre off at most; the riders sit, the wheels turn, the horses
  pull. A rider's exact pose on the seat may differ a little from the host's.
- **Road encounters** (a robbery, a broken cart): what they leave — the dead, the props — is sent to the joiner, but our test bench
  could not start one on demand; the tester script's scene 6 is its test.
- **A dead body the joiner did not see die** lies down within a few seconds of the joiner coming near (up to about twenty for a body
  far from where it died); for that moment it may stand.
- **Stolen items:** an item's owner and stolen mark do not travel with it yet when it is looted or dropped: the mod sends them, but this
  game build gives scripts no way to set an item's owner (the call is not there), so the joiner's copy of the item is unmarked.

## Scenes the story plays

- **A cutscene your partner starts plays on your screen too since 0.66.6** (`mp_w230_scene_both`, on) — wherever you stand.
  What is not right yet:
  - **The joiner's copy of a scene starts one to three seconds after the host's** and catches up by playing a little faster
    for its first seconds (never more than a third faster); after that the two are within a second of each other
    (on our bench: within a second in every sample of the last five runs, a tenth of a second at the median).
  - **After a cutscene the host started while the joiner stood far away** (85 m on our bench) the joiner's screen is let go
    up to 7 seconds after the host's — the game waits for the world around the place he stood — and he is put next to the
    host 5 to 9 seconds after the host's scene ended. The black is lifted after about three seconds. If a conversation
    follows by itself, the joiner hears it from its first line, but **its picture can be empty for its first seconds** (the
    people in it arrive late on his screen).
  - **The black "some time later" screen a conversation ends with** is shown once on each screen, but not at one moment:
    one and a half to two and a half seconds apart when the joiner talked; when the host talked, the joiner's came four
    seconds after the host's and he could move seven seconds after the host could.
  - **A text card that passes time** (the joiner buying a horse from a groom) played on both screens in each of our tries —
    once on each, the host's two to three seconds before the joiner's; afterwards the two stood next to each other at the
    same time of day. If a card shows on one screen only, or the two of you are at different times of day after it, press
    `.` and say "card".
  - **In a chain of scenes that follow each other** (the wedding's) the joiner's copy of the second scene starts four to six
    seconds after the host's and catches up by playing a little faster, as in 0.66.5: his own story starts it, and the mod
    leaves it to the story (see "Crashes" for why).
  - **Checked with one cutscene** (the execution at Trosky and the conversation that follows it by itself), started from the
    joiner's conversation and from the host's walk. Another cutscene may behave differently: press `.` and say "scene".
- **A story place either of you walks into counts for both since 0.66.9** (`mp_w231_entry_counts`, on). What is not
  covered: the places were sorted from the game's quest files into story places (796, shared) and each player's own; a place
  the sort could not place stays each player's, as before 0.66.9. Checked on our bench at the race's start and at the room where
  the 0.66.5 session's host game closed. If the story waits after the joiner walked into a place the quest sent you to, let the
  host walk in too (it goes on from there), press `.` and say where.
- **Stuck where the mod put you** (walking on the spot after a scene): type `mp_unstuck`, it frees you. Every place the mod
  puts you is checked for room since 0.66.5, but the exact wedge of the 0.66.3 session after the prison scene could not be
  made to happen on our bench (the spot itself is free there), so we could not show that this case is gone. Press `.` and say
  "stuck" if it happens.
- **The debug text fix was watched through the wedding's other-character cutscene once with a picture every 5 seconds** (and
  four more times with one picture): no debug text. We aimed for three full series.
- **Stretches where the host walks and fights as another character** (the kind the game plays with Godwin) are not shared: the
  joiner does not see or play them. 0.66.3 covers such a stretch's cutscenes and conversations only.
- **While the host plays another character**, the joiner sees that character's body with **his partner's face** (the figure is
  the partner's, dressed as the character), and in that stretch's cutscene the character's part is played by the joiner's own
  Henry.
- **A short black screen at a scene's seams** is left: on our bench the joiner's longest black screen with nothing playing on
  the host's was 2 to 5 seconds through the wedding's whole chain. More than five seconds: press `.` and say "black".
- **In a place the joiner's game has just loaded** (the cell at the wedding's end) the person the host talks to can still be
  somewhere else in the joiner's game for that conversation: the camera stands where the host's stands, the lines and voices
  are there, and the speaker may be out of the picture.
- **A cutscene's first seconds can run up to five seconds behind** on the joiner's screen; it catches up by itself.
- **Arriving in a crowded place** (the castle at the wedding's end) the joiner's game is 10 to 30 seconds behind the host's for
  about half a minute. A conversation listened to there can lose its first seconds, or break off for a few seconds and come
  back.

## Conversations

New in 0.67.2 (`docs/WO-233-findings.md`, section 3): **a story conversation is played by the host's world, whoever starts it, and
the one who started it leads it** (`mp_w233_story_host`). The options are drawn on the leader's screen with the game's own timer
and the leader's answer is final; the other player follows (the host may mark another answer, and the host's screen shows the
leader's pick). After 30 seconds without the leader's answer the host may answer.

- **On the retail build a chosen line's own speech experience and reputation change go to the host's Henry**, also when the joiner
  chose the line: the route that gives them to the leader is armed on the Modding Tools build only (the log says `W233-LINE NOT
  armed`). Money, items, experience and reputation the conversation's script gives, and its codex entries, reach the leader on both
  builds (`mp_w233_story_reward`).
- **Copies placed just before the first line:** when the host's world re-places a speaker's copy on the listener's game right
  before the first line, the speaker can stand off for a moment (once in seven bench runs of the report: Bergov 28 m off at the
  first line and in his place 1.8 s later).
- **A story conversation that a ride or a scene sets off waits for the other player** since 0.66.9 (`mp_w231_story_talk`, on):
  the one whose game starts it leads it, and it starts once the partner stands beside him — on our bench about four seconds
  after the leader's ride ended, up to 25 seconds when the partner was still riding. If the partner is out of his own ride, fade or
  load and still cannot be brought beside the leader (the mod tries three more times, a few seconds apart), it starts without
  him, and he can still use "Join conversation".
- **If you are wanted in your own world and a guard stops you while you listen,** your listen ends and you answer the guard
  yourself; the mod does not put you back into your partner's conversation while the guard is at you. Use "Join conversation"
  afterwards: on our bench the listener then heard the rest from the fourth line on.
- **Checked with the ride back to Trosky** (both of you leading) and the wedding's chain. The ride to Nebakov works the same way,
  but no save of ours stood at that moment to try it.
- **A codex entry** an ordinary conversation unlocks goes to the one who talked only (a story conversation's go to both since
  0.67.2, above). A fix for the ordinary ones was written for 0.67.0 but could not be shown on our bench, so it is not in the build.
- **A step the host has already taken** is no longer taken again from the joiner's conversation (`mp_w231_step_once`, on). Since
  0.67.0 this is shown on our bench with the healer's own case (3 of 3: the host's world refused the joiner's second healing, the
  quest did not go back, and the host was not brought into a talk he had already had). If the quest seems to go back after the
  joiner's talk, press `.` and say who he talked to.
- **The joiner's HUD** is checked after every conversation, scene and listen and brought back if it is gone (`mp_w231_hud_back`,
  on). Since 0.67.0 it is read a quarter of a second after the end: on our bench it was back on his screen within 0.6 s of the
  end of a talk that ended for want of a partner, 3 of 3. If it stays gone, type `wh_ui_ShowHud 1`, press `.` and say "HUD".

- **The blur after the pause menu in a conversation you listened to** is fixed in 0.66.5 from the 0.66.3 session's logs, but
  we could not stage it on our bench. If the picture stays blurred after you close the menu, press `.` and say "blur".
- **A talk may not start at the first try** (about one in twelve on our bench: the request timed out). Talk to them again.
- **Some shopkeepers do not take every item** on the joiner's side that they take on the host's (two keepers on our bench never
  took an onion). Press `.` and say which shopkeeper and which item.
- **A conversation your partner's step should have opened:** a person offers an older open conversation first, in both
  games (the game's own order): finish or leave that one and talk again. If the person has *nothing* for you while your partner
  has just been sent to them, press `.` and say who.
- **A talk the joiner starts that opens late:** now and then the joiner pressed talk, nothing happened for eight seconds,
  and a conversation then opened without a greeting, with the haggling lines in it, and the partner could not listen in.
  The two causes found are fixed in 0.66.3 (`mp_w228_talk_keep`); one of the joiner's 93 talks on our bench since the fix
  still went that way, with neither cause in its log, and it is not explained. If it happens, press `.` and say "late talk".
- **Listening in, the camera:** a cut reaches the listener a little after the partner's screen: the way between the two
  PCs plus one or two frames of the listener's own game (on our bench 0.12 s at the median; within 0.15 s for 77 % of cuts
  with the joiner listening and 80 % with the host listening, on a bench that plays the 0.65.6 session's connection with its
  short stalls). Where
  the game's own shot leaves the speaker out of the picture on the starter's screen, it does so on the listener's too.
- **Listening in, the people in the picture:** the speakers are drawn where and how the starter's game shows them, and the
  bystanders his game hides are hidden. What is not carried: **faces** — where the speakers look, their expressions, and lip
  movement beyond what the voice drives — and a speaker who is more than 15 m from where the starter's game shows him is
  drawn where he really is. **Your partner's Henry can wear another hair or beard** in your picture than on his own screen.
  If a person is in the listener's picture and not in the starter's (or the other way round), press `.` and say "picture".
- **Let go a little late in a crowded place:** the listener gets his HUD and controls back within a second of the starter's
  end — except where both games run slowly: in the castle's crowd at the wedding's end it took 1.2 s on our bench (the end's
  word arrives late, and the mod's next look comes a frame later).
- **Listening to the host's torture conversation, the prisoner stands** on the joiner's screen, arms down and without blood, while
  he hangs in chains on the host's (the 0.67.0 session's mark; three of three runs on our bench in 0.67.2). Since 0.67.2 his gestures
  are his own and carry the conversation's mood, and Ptacek's are Ptacek's; the hanging itself is not carried yet.
- **Listening in, the voices:** your partner's Henry and the people he talks to are played as a conversation's voices since
  0.66.3. We could check that on the bench only by the sound setting, not by ear: if a voice still sounds far away or
  muffled, press `.` and say "voice".
- **Listening in on the partner's talk:** once in a while the listener's keys may stop working for that talk (seen on the host, about
  one listen in five in some sessions on our bench, not traced). The listen keys are re-asserted once a second; press `.` if it
  still happens and leave with Back.

## The story from the report to Bergov to the siege of Nebakov

New in 0.67.0; `docs/ROAD-AHEAD-0.67.2.md` goes through it from the report to Bergov to the burning of Semin, with what to do
(it corrects the 0.67.0 page: the burning comes at the end of the stay at Semin).

- **The battle at Nebakov on the joiner's game.** Some of the battle's soldiers get no fighting body from the joiner's game (none
  on the host's); since 0.67.0 a fighter's copy that takes one of them as its opponent goes on without it (`mp_w232_null_target`,
  on). In 0.67.2's bench runs the joiner's game lived through the battle's start every time (five of five), and the gate's scene no
  longer closes it (0.67.2, `mp_w233_scene_once`; it closed the joiner's game in both earlier runs that reached the gate).
  **The battle's last scene can wait on the joiner's game:** as the battle ends, another quest's scene (the prisoners' convoy at
  Trosky, the host's next quest) can start on the joiner's game first, and the battle's last scene then waits behind it. On our
  bench that happened in both runs that reached the battle's end: the host's game played the last scene at once; the joiner's
  started it only after the convoy and had not ended it when the run stopped (one run), or had not started it (the other).
  **The joiner can be up to a minute behind the host in the battle** (53 and 57 s in two of five runs; 4 to 6 s in the
  others). **The host's game** closed once in four of 0.67.0's runs as the battle started, in the game's own script. Save
  before the battle. If the joiner's game closes or stays in the battle's last scene, the joiner starts it again and joins; the
  battle goes on in the host's world.
- **If the host is wanted at Trosky** (our save's host was), a guard comes to arrest the host right after the talk with Ptacek
  and holds the host while the joiner's talks go on; the mod's "forget" does not stop it. Settle it first: pay the fine or serve
  the sentence.
- **Ptacek can be hidden on the joiner's screen** from the escort's start to the end of the raid (4 of 7 bench runs). The host's
  Ptacek is there. Follow the host.
- **The card "preparing for the tour"** shows on the screen of the one who talked to Ptacek only.
- **The burning of Semin's cutscene** did not load on the joiner's game once (1 of 7 in 0.67.0's runs: the run where the guard held
  the host); the joiner's game waited 30 seconds and went on.
- **The infirmary brawl after Klara's talk at Nebakov is the host's.** If the joiner starts Klara's talk, the brawl runs on the
  host's game against the host's own character and the joiner's quest is put back until it ends. **The host starts that talk.**
- **The optional fist fights in Nebakov's evening** (Bejk, Kecal) are the host's to fight.
- **The objective's mark on the joiner's map** was where the host's NPC stood up to 1,200 m away when it stood still; a moving
  one could not be tried on our bench. Press `.` and say "mark" if the joiner's mark lags.

## Crashes

- **The joiner's game can take much more memory than the game alone near a big fight.** On 0.67.0's bench, ten minutes beside a
  crowd and fights in Trosky from one save: the joiner's game grew from 7 to 19 GB and then stayed there (0.66.9's code under the
  same test: 8 to 13 GB; the game without the mod: 8.5 GB the whole time). On 0.67.2's bench the same test from another save stayed
  at 8 GB (two runs); the first save could not be used again, so the cause is not found. On a PC with 16 GB the joiner's game may
  slow or close after such a fight. Close other programs; if the joiner's game slows down after a fight, save, restart it and join
  again, and send the report.
- **The host's game closing as he walks into a story place** (the 0.66.5 session, twice at the same door) is a fault of the
  game's own that co-op makes likely: two quest steps finishing in the same stride. 0.66.6 keeps the second step back for
  the instant the first needs (`mp_w230_step_thread`, on): the host walked in five times, the scene played on both screens
  every time and no game closed, on our bench at that door, against a closed game in
  five of seven tries without it. The story has about forty places of this shape; one was tried. If the game closes as you
  walk into a place, send the report at once and say where.
- **A scene started twice in one game closes that game at the next load of a world.** Our own checks of this build found it:
  in the wedding's chain the mod started a scene on the joiner's game a twelfth of a second before the game's own story did,
  and when the host loaded a save afterwards the joiner's game closed while it loaded the host's world — two times of two.
  It was never in a build you had. Fixed before this build was made: a scene the joiner's own story starts is left to the
  story (the mod starts it only if the story has not after half a minute); with the fix the same chain played twice with
  one start of each scene, and the host's load after it passed three times of three on our bench. We checked the one chain
  where we found it. **If your game closes right when the host loads a save after story scenes, send the report (`.`)** —
  the cause would be this one again, in a place we have not tried.
- **Going back to your own save after a failed join** loaded four times of four on our bench without the crash of the 0.66.3
  session (we aimed for five; the fifth was lost to the bench). If it closes, send the report at once.
- **The joiner's game closing a moment after a villager's copy was frozen again** (twice on our bench, in several thousand of
  the same moments) has its cause found and fixed in 0.66.3 (`docs/WO-228-findings.md`, section 7.8). Two ways to the same
  fault are not closed. A copy that a feature wakes whole, **without** an order of the host's — a guard stopping the joiner,
  a talk, a horse being mounted, a copy whose NPC died — is frozen again two minutes later with its own behaviour running
  (491 times in 143 of this order's bench runs, 44 times in the 0.65.6 session's joiner logs, the game closing after none of
  them; the way is as old as 0.64). And whatever the game does with such copies when a session ends. If your game closes by itself, send the bug
  report as always — the crash report in it is what found this one.

## Your partner's figure

- **What the figure shows while your partner is busy:** the grindstone, the alchemy bench, the anvil, lockpicking, digging,
  herb picking and the dice table have a pose. **Reading a book** has none (he stands, or sits if he sat down to read), and
  neither have pickpocketing, stone throwing, archery contests and building a forge.
- **At the alchemy bench and the anvil** the figure shows the craftsman's work, not your partner's exact steps: it does not
  pick the herb he picks or strike when he strikes. At the anvil it starts forging where it stands, without the smith's
  step to the anvil (the game refuses that fragment on a figure).
- **At the feast's dance** the one your partner dances with stands up on your screen when the dance starts, but **her half of
  the dance does not play** there: the game gives it up after 15 seconds on the copy of her in your game (0.66.5 made her leave
  her seat; the dance itself needs a change in how such a copy takes the host's order).
- **An animal the joiner kills** lies down a second or so after its death on his screen. The 0.65.6 session's wolf that
  stood dead could not be made to stand on our bench (there the game lays it down by itself), so the fix for it rests on
  that session's own numbers: tell us what you see. Whether the joiner can skin it was not checked either (no key for it
  on the bench). In a bug report, the joiner's count of dead copies "still upright" is wrong for animals: it counts a lying
  one.

## The connection

- **The joiner's game can lag a second behind for a moment** when a lot of people sit down or pick up tools at once (a join, a jump
  of the clock, a fast travel): on our bench the joiner's activity updates were more than a second old in up to 4 samples in 100
  during a village brawl, 1.4 s at worst. It is the game's own hitch at that moment; nothing was found to shorten.
- **A short stall when something loads** (a trade screen, a conversation's scene): the joiner's game itself stops for a second or
  two, and what the host does in that moment arrives just after.
- **The host's memory climbs while the host waits alone:** join within a couple of minutes of the host loading.
- **When the host loads a save, the joiner's game is about 20 seconds behind** while it loads the host's world (the 0.67.0 session's
  22 s, twice): nothing the host does in that time reaches the joiner until the joiner's load ends; it catches up by itself.
- **The host's frame rate with a joined partner is well under the game's own** in 0.67.2's soak on our bench (a crowd at Trosky,
  fights from the third minute, both games on one PC): 57.5 frames a second in the first two minutes and 46.9 in the last two with
  the mod, 89.2 and 91.8 without it. 0.67.0's soak measured 25 % under; this one is 36 % and 49 % under, from another save, and it was
  not compared with 0.67.0's code on the same save, so whether 0.67.2 is slower is not known. That is why 0.67.2 is a release
  candidate. If your frame rate drops much in a fight, press `.` and say "fps".

## The game's own systems

- **The host's game may take twice its usual memory after it loads a save with a joiner in the session** (on our bench: 9 GB
  to 17.5 GB within a few minutes, then flat; about one session in twenty-five, also on 0.65.0). On a PC with 16 GB that ends in
  a slow or closed game. Restart the host's game and send the bug report if you see it.
- **Lip-sync of conversation lines** depends on the game's facial data, which the Modding Tools build does not ship. The mod installs
  nothing outside its own folder; if you want lip-sync, the community's own instructions for adding the game's facial data to the
  Modding Tools install apply.
- **Weapons may pop in** for a moment when a person draws on the joiner's screen.
- **Playing far apart** (beyond the leash) is not supported: people near the far player may freeze or be missing.
- **Flying is off** in co-op (`mp_allow_fly on` for testers).
- **The game's combat debug keys** still work in a session when the game runs with developer mode (the Modding Tools build):
  Ctrl+Shift with a number-pad key forces fighters into attacks, blocks or zones. Only the debug **text** is turned off. Do not press them in co-op.

## Seen on the bench of 0.67.3, not solved

- **Once in 74 loads the joiner's game stood still while it loaded the host's world**: every texture was read (100 %) and the game's next
  step never came. The host's world went on by itself after four minutes. We found nothing of the mod's in that step, and no cause. If the
  loading screen stays for more than two minutes, close the joiner's game and join again.
- **Now and then the listener's keys do nothing for a whole conversation**: the options show, but no row can be chosen or voted for. In
  our smoke test it was one conversation in 0.67.2 and one in 0.67.3; the conversations after it were right. The mod switches its keys
  on again every second, so the cause is somewhere else. The one who talks is not held up by it. Press `.` when it happens.
- **Some quest states differ between the two games** without a reason we can name yet (about 40 at the end of an hour's smoke test, the
  same in 0.67.2). We have not seen a player stopped by them.
- **About a tenth of the host's frame rate goes into one setting**: while a partner plays, the mod has the game animate every person in
  the world, so that the people around a partner far away keep walking. The host can try without it: `mp_w225_far_npcs off` in the
  console. If the people around the joiner then stand still, turn it on again and press `.`.

## Fixed in 0.67.3

"Seen" = made to happen on our two-game bench, with the fix on and with it off. The rest rests on the last session's logs and offline tests.

- **People frozen on the joiner's screen after his game stood still for some seconds** (`mp_w236 pipe_heal`; seen).
- **The joiner's arrest played in the host's world too**, which could leave the host on a black screen (`own_crime`; seen).
- **Both players dead woke one by one into the same fight**: the host's last save loads and the joiner follows (`both_dead`; seen). One
  player dead alone wakes as before.
- **A partner's loot lost when his game dropped out between the asking and the getting** (`loot_back`; seen).
- **The listener left up to 112 m away from the conversation he listens to** (`place`; seen).
- **A scene on the host's game waiting for ever for its end signal** (`scene_end`; seen).
- **A speaker pulled back and forth while he talks**
  (`speaker`), **a man lifted right after a choke hidden instead of carried** (`carry_again`): written from the logs and the code;
  press `.` if you see one of them.
- **Riders on foot beside their horses** on the joiner's screen (`riders`; seen).
- **A save of your own moved away as "a save of the host's world"** (`own_saves`).
- **Your co-op characters deleted by the uninstaller.**
- **The host's Windows account and computer name inside the world a joiner receives.**

## Fixed in 0.67.2

- **A story conversation the joiner started played on the joiner's game only** (or the host's world played its own copy as well),
  and the host never learned the joiner's answers: it is played by the host's world now, and its starter leads it.
- **The duel lock that dropped and did not come back** (0.67.0's last checks, 2 of 3 town duels): the mod read the weapon in hand from a
  name the game does not have, so its restore never ran; and once it ran, both players stayed in combat after the end.
- **A fist blow between the two of you was claimed as an armed blow** (the same dead read): WO-121's "a partner's fist floors you, it
  does not kill you" applies again.
- **An objective the joiner finished stayed open in the host's journal**, also when the joiner's game finished it while loading in.
- **Necessary Evil's talk with Ptacek offered only its first row** to the player whose game had not played the report to Bergov.
- **The joiner heard the host's report to Bergov from about 160 m away**: the report's fade moved the host, and the joiner was not
  brought along before the first line.
- **In the host's torture conversation, Ptacek's copy could make the prisoner's gestures** on the joiner's screen (the roles read in
  the wrong order), and a copy could be moved by two of the mod's paths at once.
- **The joiner's game closing at the siege's gate scene**: the mod's check after a held scene played the ended scene a second time.
- **The game could close a few seconds after the mod started** (an access violation in the mod's dialogue hook; once in the bench's
  launches of this order): eight hooks published their way back to the game only after the patch was live.

## Fixed in 0.67.0

- **A duel blow that cost only stamina was never judged**, the verdict came about a second late, close blows were thrown away or
  merged, and a sword could be judged as a fist — each blow is judged at once (a seventh of a second on our bench).
- **A clinch that held until somebody acted**, and the re-grab 17 ms after the mod ended one — a clinch nobody acts in breaks after
  4 s, and the duel's pause starts at once.
- **The perfect block had no cue and the riposte was an ordinary swing** — the game's cue, window and riposte.
- **The joiner could not play the game's dice** (the table did not open) — it opens, at a seated player's talk and at a town table.
- **On the road from Trosky to Semin**: a quest step made twice on the joiner's game (one step ahead), story talks held back by
  the tail of a scene, the joiner left behind after a fade, the HUD's parts gone after a card.
- **The joiner's clock 9 game minutes behind after the night at Nebakov**, and **the enemy army's scene missing** on the joiner's
  screen when the joiner's own nightmare had started first.
- **The joiner's game closing at the siege's start** where a fighter chose an opponent with no fighting body (one place of two;
  see above).
- **The host brought into a talk he had already had** after the joiner's replay of a step the host refused.

## Fixed in 0.66.9

- **A story conversation the joiner's ride set off went on without the host** (the host heard Bergov's report late, from a
  distance, or not at all) — whoever starts it leads it, and the partner is brought beside him before its first line.
- **A wanted listener stopped by a guard ended in a fight** — his listen ends and he answers the guard himself.
- **Only the host's steps into a story place counted** (the race's start waited for him) — either player's step counts.
- **The healer's step taken a second time sent the host's quest back** and played her card again — refused.
- **The joiner's HUD gone after a conversation** although the setting said it was on — brought back.
- **The joiner's game of dice faded the host's screen for fifty seconds** — a minigame the joiner starts is his own.
- **A host NPC's blocks in the host's duel were not shown on the joiner's screen** — they are (`mp_w231_npc_defence`, on).

## Fixed in 0.66.6

- **A cutscene the joiner started played for him alone, with nobody in it, and the host saw nothing** — the host's world
  now plays the scene the partner's step starts, the joiner's copy plays with it with its people, and afterwards both stand
  in one place at one time of day (`mp_w230_scene_both`, on).
- **The host's game closing when he walked into that scene's start** — see "Crashes" (`mp_w230_step_thread`, on).
- **The joiner left where he stood after a cutscene the host walked into** (89 m away on our bench, through the conversation
  that followed) — he is put with the host at the scene's end.
- **The host's clock running on through a conversation he only listened to** (a quarter of an hour of game time ahead of the
  joiner's after three minutes) — it stands, as in a conversation of his own.

## Fixed in 0.66.5

- **The joiner stuck next to the host after the prison scene** — every place the mod puts a player is checked for room for the
  body, looked at again a second later, and `mp_unstuck` frees such a wedge.
- **The rescue after the host's load refused for "different money"** while the story had Henry in the prison's clothes; **a failed join throwing the joiner out of the session** — tried again, then F11/F12.
- **The joiner's game closing on the way back to his own save** — nothing of the host's world is applied once that load
  starts.
- **The game's combat debug text over the joiner's screen** (its own Shift+I keys) — turned off again in a session.
- **No HUD after a duel or a scene**, **"[in menu]" when the partner was not in a menu**, **the blur after the pause menu in a listened
  conversation**, **horses flickering between walk and stand**. A person in a fighting stance can
  still flicker.

## Fixed in 0.66.3

- **The joiner in front of a black screen through the wedding's scenes, left behind when the story moved the host, and
  reported for trespass where a scene had put him** (`mp_w228_scene_follow`, `mp_w228_card_follow`, `mp_w228_scene_close`,
  `mp_w228_fader_host`, `mp_w228_trespass`, on).
- **The joiner "held" and blind while the host plays another character** (`mp_w228_listen`, `mp_w228_keep_henry`,
  `mp_w228_clear_view`, `mp_w228_own_body`, `mp_w228_figure_as`, on): he watches that cutscene and listens to those
  conversations.
- **A quest that jumped back and played its scenes again; a crash of the joiner's game after the wedding brawl**
  (`mp_w228_cp_order`, `mp_w228_blow_guard`, on).
- **A rejoin after the host's load that waited minutes on somebody else's fight** (`mp_w228_join_fight`, on).
- **A quest conversation your partner's step opened that the person would not have with you** — the courtship at the wedding
  (`mp_w228_talk_open`, on).
- **A listener left without HUD or controls after the conversation he listened to** (`mp_w228_talk_close`, on).
- **A talk the joiner started that opened eight seconds late, the "forced" way, because the mod froze the villager's copy
  again under it or gave it an order of the host's** (`mp_w228_talk_keep`, on; `docs/WO-228-findings.md`, section 5.4).
- **A partner's conversation you were left out of because your own Henry barked, or somebody called or greeted you, in the
  second it began** (`mp_w228_listen_bark`, on; found on our bench — `docs/WO-228-findings.md`, section 5.5).
- **"Headless in cutscene": a listening player's own Henry drawn without his head in the partner's shots**
  (`mp_w228_head_keep`, on; the cause was found in the game's own code — `docs/WO-228-findings.md`, section 7.5).
- **The listener's camera looking somewhere else than the partner's** (`mp_w228_cam`, on) **and his picture differing from
  the partner's**: no blur around the speaker, bystanders the partner did not see, speakers with their backs to each other,
  weapons hanging in the air (`mp_w228_cam_dof`, `mp_w228_cam_hide`, `mp_w228_cam_pose`, `mp_w228_cam_self`, on).
- **The partner's voice in a joined conversation sounding like a passer-by's** (`mp_w228_voice`, on; by the sound setting —
  see Conversations).
- **A partner standing still at the alchemy bench and at the anvil; a partner not dancing at a feast** (`mp_w228_bench_pose`,
  `mp_w228_dance`, on).
- **A wolf the joiner killed standing dead** (`mp_w228_animal_lay`, on; `mp_w228_body_watch` writes a body that leaves the
  joiner's game to the log).
- **The joiner's game closing a moment after a villager's copy finished the host's order** (`mp_w228_tree_quiet`,
  `mp_w228_freeze_hold`, on; found on our bench, the cause read in the game's own code — `docs/WO-228-findings.md`,
  section 7.8).

## Fixed in 0.66.0

- **A naked person at the dice camp, and people dressed late** (`mp_w226_order_dress`, on).
- **People standing where they should sit, the seat order given again and again** (`mp_w226_seat_object`, on).
- **An enemy lying as dead for half a minute after a fist fight while the host's stood** (`mp_w226_fight_over`, on).
- **Flying and debug overlays from the game's own developer keys** (`mp_w226_fly`, on).
- **Thousands of scheduler error lines in the joiner's log** (`mp_w226_sched_quiet`, on).
- **A caravan's horses missing on the joiner's screen** (`mp_w226_horses`, on).
- **Working people with empty hands** (`mp_w226_work`, on).
- **A host who turned local fights on changed nothing for his partner**: they are the host's setting now (`mp_w226_kill`, on).

## Fixed in 0.65.6

- **Copies standing (or in a T-pose) where the host's people sit, eat or sleep** (`mp_w225_carry_out`, and the contributor's
  `mp_w225_seat_engine`, `mp_w225_tpose`, `mp_w225_keep_seat`, on).
- **Guests stood up by the mod when the joiner arrived; the mod's animation stopping a seated person's own** (`mp_w225_keep_seat`,
  `mp_w225_no_clip_bind`, on).
- **Moonwalking feet in fights and walks** (`mp_w225_combat_feet`, `mp_w225_walk_feet`, on).
- **A quest opponent still attacking on the joiner's screen after the fight ended** (`mp_w225_quest_combat`, on).

## Fixed in 0.65.5

- **Grabs leaving a bandit stuck, and the joiner standing free while his figure was held** (`mp_w224_clinch`, on).
- **Enemies' swings on the joiner's screen coming from the mirrored side and falling behind; combo finishers never shown**
  (`mp_w224_chains`, on).
- **An enemy fighting unarmed on the joiner's screen after it changed its weapon** (`mp_w224_clinch`, on).
- **Dead copies standing frozen for three seconds** next to the joiner (`mp_w224_death`, on): they lie after about one.

## Fixed in 0.65.2

- **The joiner's game closing when a fighting person is taken away mid-swing** (`mp_combat_action_end`, on). The crash after
  many deaths near the joiner is not fixed (Fights, above); `mp_ragdoll_once` (on) lays a fresh body down only once.
- **The joiner's trade failing** — no shop screen with a shopkeeper at work, a talk with a busy person never starting, a talk ended
  by the mod while the joiner was choosing (`mp_shop_keeper`, `mp_talk_hold`, `mp_talk_force`, on).
- **Sliding feet and slow steps** of walking people on the joiner's screen (`mp_drive`, on).
- **A joiner's bought horse lost at the next join; a whistle that fetched instead of called** (`mp_own_horse`, on).
- **Dead bodies standing or in the bind pose** when the joiner had not seen them die (`mp_corpse_look`, on).
- **Cart riders standing, wheels not turning, cart horses missing** (`mp_cart_seat`, `mp_cart_wheels`, on).
