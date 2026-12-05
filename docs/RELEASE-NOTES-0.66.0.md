# Kingdom Come: Together 0.66.0 beta

**Official repository: the project's own GitHub repository, KingdomCome-Together** — only builds made from it are this project's
releases; other repositories may carry the same name. Every build says which it is: the launcher's status line, the in-game mod
menu and a bug report's first lines read **"Official build 0.66.0"** or **"Unofficial build — not made by Kingdom Come: Together"**
(`docs/OFFICIAL-BUILDS.md`).

Unofficial and free. Not affiliated with or endorsed by Warhorse Studios or PLAION. Kingdom Come: Deliverance II, its assets and its
content belong to Warhorse Studios and PLAION; this project's copyright covers only its own code.

The installer is `KingdomComeTogether-Setup-0.66.0-<build id>.exe`. What to try together is in `docs/TESTER-SCRIPT-0.66.0.md`; what
we know is not right yet is in `docs/KNOWN-ISSUES.md`; the evidence is `docs/WO-226-findings.md`.

**Both players must install the same build.** Builds are told apart by their **build id** (the launcher's About shows it, and so does
the installer's name); a player on a different build is told so at the connection.

## This build: duels between the two of you, people at work, and the fixes from your 0.65.6 session

Everything below is **on** by default; `mp_w226_status` in the console lists every switch.

### Duels between the two players

You can now fight each other properly — to a knockout or a yield. **Nobody dies in a duel**, nobody's reputation changes, no guard
or villager takes a side, and when it is over both of you have the health and stamina you started with.

- **How to start one.** Stand in front of your partner, within 4 metres, on foot, and use the prompt on him: **"Challenge to a
  duel"**. (The same is in the mod menu, Gameplay page: "Challenge your partner to a duel", and in the console: `mp_duel`.) Your
  partner sees a question for 15 seconds: **F11 yes, F12 no** (or `mp_duel_yes` / `mp_duel_no`). No answer is a no.
- **How it ends.** One of you is knocked out where he stands, or yields (mod menu "Yield the duel", or `mp_duel_yield`). It is
  called off with no loser if you walk more than 30 metres apart, if one of you gets into a real fight, a conversation or a scene,
  on a load, or if the connection drops.
- **Who decides whether a blow landed.** The defender's own game. Your partner's swing is on your screen before it lands, so your
  block is judged where you pressed it, and your partner's game shows that verdict. On our bench every judged blow read the same
  on both screens.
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
- **On our bench**, at five kinds of workplace by day: the same work **98–100 %** of the time and the right tool in hand
  **97–98 %** (with this switched off: the right tool 0 %).
- A working copy decides nothing of its own while it is awake to pick up its tool: nothing got through in any run.
- The switch: `mp_w226_work` (and `mp_w226_seat_work` for what a seated person takes up).

### The fixes from the 0.65.6 session

- **The naked man at the dice camp, and people dressed late.** A person's clothes now reach the joiner at once and are kept for
  people who appear later; a person found wearing something else is dressed again. Before, a person was dressed a median 10
  seconds after appearing, and one in ten more than a minute late.
- **People standing where they should sit ("the order again").** Three causes found and fixed; a seat order had to be given again
  for 39 % of the people before and for 6 % now, and people given up on went from 10 % to 0.5 %.
- **An enemy lying "dead" for half a minute after a fist fight** while he stood on the host's screen: he gets up when the host's
  does.
- **Flying.** The game's own developer keys (flight, god mode, debug overlays) were live in a co-op session, and the mod fought
  them. They are off in a session now. (`mp_allow_fly on` brings them back.)
- **Thousands of error lines in the joiner's log** (the "scheduler" lines): gone. They were the mod refusing what a woken person
  wanted to do; it now stops the question instead.
- **Missing horses.** A caravan's horses that only the host's game had are now on the joiner's screen.
- **Attacks you could not see.** Swings of people too far away to be drawn are no longer counted as "not shown".
- **Local fights** (the joiner's own game runs his fight with an ordinary enemy) are now the **host's** setting — in the mod
  menu, Gameplay page, "Local fights". They stay **off** by default: on our bench the joiner killed 10 of 10 enemies with them
  off and 9 of 10 with them on.

### Performance

Nothing in this build was found to cost frames: on our bench the final build held the same frame rate as 0.65.6 in the same
scenes. The mod's own share of a frame is 10.6–10.8 ms at the 95th percentile on the host (0.65.6 on the same day: 10.1–11.2 ms)
and 5.0 ms on the joiner (0.65.6: 3.6 ms; the average is 2.4 ms on both).

## Known in this build

The full list is `docs/KNOWN-ISSUES.md`. The ones you are most likely to meet:

- **In a duel, the two of you do not push each other around.** Each of you stands where his own game has him, so in a clinch your
  partner can look a step or two away, and the losing half of a clinch strike is not played on the loser's body on the other
  screen.
- **A clinch lasts until one of you strikes or pushes**; it does not end by itself. With fists at arm's length the game grabs
  by itself, again and again: step back to throw a punch.
- **The smith** carries his hammer to the fire and puts it away there a few seconds after the host's smith did, and can take the
  long way round between anvil and fire.
- **A housekeeper at the spindle sits with empty hands**, and so does a scribe at his desk.
- **A grab in a duel can show on the joiner's screen alone for a while** before the host's screen shows it (once on our bench,
  by 17 seconds, of 38 clinches).
- **The camp by the road:** people lying on the camp's own beds are still shown standing or lying on the ground on the joiner's
  screen (the camp's furniture exists only in the host's game).
