# WO-226 Phase 4 — the dice probe

**Question.** Can the game's own dice table seat the second player in place of the NPC opponent?

**This is a probe: it measures, nothing ships.** Sources are marked `[binary]` (the game's code, Modding Tools build 1.5.5),
`[data]` (the game's own behaviour trees and tables), `[docs]` (Warhorse's script bind documentation), `[bench]` (two staged games
on the two-copy bench) and `[code]` (this mod).

## Answer

**The table takes a second player, with named limits.** The opponent's seat is a full player model inside the minigame, its
choices are made by one replaceable object, and every choice it can make is a call the game exposes. What the game does *not*
give is a second *person* at the table: the minigame lives in one game (the one whose player sat down), the opponent's body is an
NPC entity the table's behaviour tree owns, and the wager is paid by that tree from the NPC's purse.

**What the staged games showed [bench].** Two games on the two-copy bench, each started on the host's game by the script call
`Minigame.StartDice(table, player, opponent)` from outside the table's behaviour tree (so no wager was set up or paid):

- **With the partner's figure named as the opponent the game's own dice game started.** The "can use a minigame" check said
  yes, the call returned true, the host's player went into the minigame state, and after the game's tutorial page was closed
  with its own key the table went through its dice-choice page, built its model with two players, checked the passive badges,
  made the first throw and stood at the host's turn: the game's own table view, six dice thrown, the board reading "Henry /
  Goal 1500 / Opponent" and the game's prompts (hold die, score and continue, pass, give up). Nobody played the turn, by design;
  the table waited for 55 s and was still waiting when the run ended.
- **The same call with an ordinary NPC** (the control, in the first run) started the same way.
- **The partner is shown as "Opponent"**, not by a name.
- **The throw and score calls** (`Dice.OverrideNextThrow` for either seat, `Dice.SetAIRiskTaking`, `Dice.SetScore`) were
  accepted without an error while the game was up. Their effect was **not seen**: the first throw had been made before the
  override was set and no second throw came, and the board still read 0 fifteen seconds after the score call (its argument
  order is not verified).
- **There is no script call to stop a game in this build.** The stop the script documentation names is not in the 1.5.5
  binaries; what exists is a behaviour-tree node and the minigame manager's own function. A game started by the mod would be
  ended by that function (an engine call, to be audited) or by the player's own "Give up".
- **One game at a time:** a second start while a game is up is refused (the check says no, the call returns false).
- **On the partner's screen there is nothing of the game.** His own game is not in a minigame; the host's figure does not
  take the seated dice pose there (the animation request fails on a figure), and no dice, score or turn is shown.
- **Not answered by the staging:** whether the figure's body sits at the table on the host's screen (the game's camera looks
  at the table top), what the opponent's seat does on its own turn with a figure in it, and anything about a wager.

## 1. How a dice game is started, and who owns its state

- The table is an entity of class `DiceInteractor`. Its script offers the prompt and, when used, sends the table's smart object
  the message `dice:init`. [data]
- The table's behaviour tree does everything around the game: it checks that both sides can pay, fixes the bet by the game's
  level, sits the NPC, and then calls `Minigame.StartDice(table, player, opponent NPC[, {badge type, game type, badge subtype}])`.
  While the game runs the table carries two links (to the NPC it plays with, and "closed to other NPCs") and the player is held
  in the actor state "minigame". [data, docs]
- The game itself is in the player module: a dice minigame object, a **game model** (two player models, the dice, the current
  state object, the opponent's difficulty) and sixteen state objects (turn start, throwing, the player's turn, passing, bust,
  the end...). All of it exists only in the game that started it. Nothing of it is written to the link by the game or by this
  mod. [binary]

**Owner: the game whose player sat down.** There is no shared or server-side state to join.

## 2. Where the opponent's choices are made, and whether they can come from outside

- When the model is set up, player model 0 (the human) gets no decision maker; player model 1 **always** gets a new "simple dice
  AI" object, built from the opponent's difficulty. [binary]
- That object has one job: once per update, if the current state says it is its player's turn, it makes **one** request to the
  model — hold a die, roll on, or pass and bank — plus the badge uses. Its plan for a throw is made in one function; the requests
  themselves are three plain calls on the model (hold die *n*; roll; pass). [binary]
- The state objects accept those requests from whoever asks: the "player's turn" state checks only *whose turn it is*, not who
  is calling. [binary]
- Script binds exist for most of it: `Dice.HoldDie`, `Dice.ToggleHoldDie`, `Dice.RollDie`, `Dice.OverrideNextThrow(player
  index, values)`, `Dice.SetScore`, `Dice.SetAIDifficulty`, `Dice.SetAIRiskTaking`, `Dice.SetAdvantage`. [docs]

**So the opponent's choices can be supplied from outside**, two ways:

1. *Replace the decision maker* of player model 1 with an object of our own that answers "nothing yet" until the partner's
   choice has arrived, and then makes exactly that request. This is the clean way: the game's own turn order, timing, sounds
   and animations stay as they are.
2. *Hold the game's AI off* (same slot, emptied) and make the three model calls ourselves when the partner's choice arrives.

And the dice themselves: the partner's throw must be the *same* throw on both screens. `Dice.OverrideNextThrow` sets the values of
a player's next throw, so one game can roll and the other show the same faces. [docs]

## 3. Whether the opponent's seat can show the partner's figure, dice and badges

- **The figure.** `Minigame.StartDice` takes any NPC entity as the opponent. The partner's figure in the host's game is a
  soul-backed NPC entity, so it can be named. The staged game says the start and the camera work with it; whether the figure's body
  sits is not seen (the answer above). [docs, bench]
- **Dice.** Each player model carries its own dice set; the NPC's comes from its own inventory or the table's default. The
  figure owns none: it would play with the default set unless the mod gives the figure the partner's dice items first. [binary,
  data]
- **Badges.** The start call's options carry one badge type and subtype for the game, and the opponent's badge uses are requests
  like its other choices. A partner's own badges would again have to be given to the figure. [docs, binary]

## 4. How the wager is paid

**By the table's behaviour tree, not by the minigame.** The tree checks both purses before the game, fixes the bet from the
game's level, and at the end moves the money item from the loser to the winner — a plain item move between the opponent *entity*
and the player (the same for a badge stake). The minigame only reports the result. [data]

For a second player this means: a game started by the mod (not through the table's tree) pays nothing by itself, which is what a
two-player game wants — the mod moves the stake between the two *players'* purses, each in his own game, on the host's word.
A game started through the table's tree would pay from the figure's purse, which is empty and is not the partner's.

## 5. Whether the watching partner can see a game today

No. [code, bench] While one player plays dice with an NPC his partner sees him seated (the activity is shared) and the NPC
across the table; the dice, the score and the turns are not sent. A joiner can play dice with an NPC copy today because that
copy keeps its own brain for it (an earlier work order); that game is his own, and the host sees him sit.

## 6. What a two-player game at the game's table would take

In the order it would be built, each step with its own risk:

1. **The seat.** Start the game in *both* games — each with its own player in seat 0 and the partner's figure in seat 1 — so
   each player sees the table from his own side, with the game's own camera, sounds and interface.
2. **The opponent's choices.** In each game the decision maker of seat 1 is the mod's: it waits for the partner's choice from the
   link (hold die *n*, roll, pass, badge) and makes that request. The partner's game sends each choice as he makes it — read from
   the model's requests, never from his keys.
3. **The dice.** The game whose player throws rolls; its faces go over the link and are set as seat 1's next throw in the
   other game before the throw is shown.
4. **The turn order.** Both games must agree who starts. The game decides it inside the model; the mod would have to set it (the
   score/advantage binds, or the model's own field) from the host's word.
5. **The wager.** Agreed before the game by the vote prompt, moved between the two players by the mod at the end on the host's
   word; never through the table's tree.
6. **The ends.** Leaving the table, a link drop, a load: the other game's minigame is stopped — by the minigame manager's own stop function (an engine call: the script documentation's debug stop is not in this build).

**Named limits.**
- Two minigames kept in step by messages, not one shared game: every state the model can reach must be reached in both, in the
  same order. A missed message leaves the two tables showing different games; a digest of the score and the held dice after each
  turn, with the host's table as the truth, is needed.
- The figure plays with the default dice and no badges unless they are given to it.
- Seat 1's decision maker is replaced by a write into the game's own object — a pointer in a player model, set after the model
  is built and before the first turn. It is a small, checkable write, but it is engine memory, on the engine's thread, and needs
  the same audit as every other one.
- The Modding Tools build was read; the retail build's offsets are a second pass.

**The other road, sized.** The mod already has a dice game of its own: the rules engine, relay-authoritative turns and an
in-game display from the first work orders (console-driven, plain text). Giving *that* a proper table — the game's dice models
on the table, both figures seated, a HUD in the game's own interface layer — is larger than the six steps above (the whole
presentation would be the mod's), but touches no engine object. Estimate: the game's-table road two to three work orders
(seat and choices; dice, order and wager; ends and recovery), the own-table road four or more.
