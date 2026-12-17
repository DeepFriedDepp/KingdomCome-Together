# Kingdom Come: Together 0.67.2 beta

**Official repository: the project's own GitHub repository, KingdomCome-Together** — only builds made from it are this project's
releases; other repositories may carry the same name. Every build says which it is: the launcher's status line, the in-game mod
menu and a bug report's first lines read **"Official build 0.67.2"** or **"Unofficial build — not made by Kingdom Come: Together"**
(`docs/OFFICIAL-BUILDS.md`).

**This installer is a release candidate** (its build says "not for public release"): the frame-rate soak a public release needs did
not pass on our bench (`docs/WO-233-findings.md`, section 8.3): the host's frame rate with a joined partner was 36 % under the game
without the mod in the soak's first two minutes and 49 % under in its last two, and the soak's two halves were too uneven to count
as a record. Whether 0.67.2 is slower than 0.67.0 was not measured.

Unofficial and free. Not affiliated with or endorsed by Warhorse Studios or PLAION. Kingdom Come: Deliverance II, its assets and its
content belong to Warhorse Studios and PLAION; this project's copyright covers only its own code.

The installer is `KingdomComeTogether-Setup-0.67.2-<build id>.exe`. What to try together is in `docs/TESTER-SCRIPT-0.67.2.md`; the
story ahead is in `docs/ROAD-AHEAD-0.67.2.md`; what we know is not right yet is in `docs/KNOWN-ISSUES.md`; the evidence is
`docs/WO-233-findings.md` (this build's work) and the earlier work orders' findings.

**Both players must install the same build.** Builds are told apart by their **build id** (the launcher's About shows it, and so does
the installer's name); a player on a different build is told so at the connection.

This build carries everything 0.67.0 had and, new: **a story conversation is played by the host's world whoever starts it, and the one
who started it decides**; **duels between the two of you hold to their end** — the lock on your partner comes back by itself, both of
you are out of the fight when it ends, and a duel nobody fights ends by itself; **an objective either of you finishes counts for both**;
**"Necessary Evil" starts for either of you**; the joiner who listens to the host's story conversation is **brought beside the
host before its first line**; and the joiner's game **no longer closes at the gate of Nebakov**.

## New in 0.67.2

Everything below is **on** by default; `mp_w233_status` in the console lists the switches.

### A story conversation is played by the host's world, and its starter leads it

In your 0.67.0 session the joiner's talks with Ptacek and Bergov played on the joiner's game while the host's world played its own copy, or
none: the two games went apart, and the host never heard what the joiner chose.

- **Now a story conversation either of you starts is played once, by the host's world.** The one who started it leads: the options
  are drawn on the leader's screen with the game's own timer, the leader's answer is final, and the other follows (the host may mark
  another answer; the host's screen shows the leader's pick). After 30 seconds without the leader's answer the host may answer. Switch: `mp_w233_story_host`.
- **The leader is brought next to the host** inside the conversation's own fade before the first line, when the conversation moves the
  host's Henry (it moved Henry 129 m on our bench, and the joiner heard the report from there).
- **What the conversation gives goes to its leader**: money, items, experience and reputation the joiner's choices earn are the
  joiner's, not the host's Henry's; codex entries are given on both (`mp_w233_story_reward`). The speech experience of a chosen line
  itself goes to the leader on the Modding Tools build only; on the retail build the host's Henry keeps it (`docs/KNOWN-ISSUES.md`).
- **The answers count for later talks in both games** (`mp_w233_story_memory`): after a report the joiner led, the joiner's next talk
  with Ptacek offers every row it should (it offered only its first one), and Necessary Evil starts.
- **The one who listens is brought beside the host too** when the host's conversation moves the host's Henry (the report's fade
  moves him 164 m): in your 0.67.0 session the joiner heard the report from about 160 m away. The host's offer now says the host's
  new place, read after the move; on our bench the listener stood 1.6 m from the host at the first line in 3 runs of 3 on this
  build (`mp_w233_join_first`).
- **On our bench:** the report to Bergov led by the joiner, three runs: played once, in the host's world, Bergov and Ptacek within
  0.02 m of their places on both games at the first line, 53 of 53 lines voiced on the joiner's game, both decisions the joiner's;
  led by the host the same. Klara's after-talk at the infirmary led by the joiner, 3 of 3. Nothing played twice, no one stuck in a talk.
- Fixed on the way: a listener's hidden bystanders flickering (`mp_w233_hide_calm`); a scene's positioning never finishing when the
  host's world played it (`mp_w233_scene_seat`); the talk's NPC carried off by her own schedule right after a talk
  (`mp_w233_talk_tail`, `mp_w233_seat_host`); a line already begun when the partner joins a talk is now heard
  (`mp_w233_join_first`, `mp_w233_join_live`); the joiner's game losing seconds of frames when a talk changed the player's profile
  (`mp_w233_profile_fast`).

### Duels between the two of you hold to their end

In your 0.67.0 session the game dropped the duel's lock on the partner and never gave it back, the fight stopped, the duel went on a
minute with nobody fighting and ended "apart" when the joiner walked off to gather herbs; and after it the joiner's figure on the
host's screen kept the host as its target ("always aggro on me").

- **The lock comes back by itself.** While a duel runs and you hold your weapon, your game locks your partner's figure again whenever
  it dropped it — after a late draw, the game's "no weapon or no enemy", its "obstacles", a lock lost after a hit — at most a quarter of
  a second later. With nothing in hand nothing is forced (in a fist duel the lock is the game's own). On our bench, in the sword duels
  of the three runs that passed, 30 of 30 late draws and 182 of 182 of the game's drops locked again within 0.15 s. Switch:
  `mp_w233_duel_lock`.
- **At the end both of you are at ease.** The fight the duel's lock started is ended on both games when it ends, so your partner's
  figure stands at ease and you can challenge, talk, trade and fight others again: 3 seconds after and a minute after each of those
  60 duels' ends. Switch: `mp_w233_duel_ease`.
- **A duel nobody fights ends by itself** after 30 seconds without a blow from either of you, with a warning 10 seconds before; a duel
  ends "apart" only when you stay more than 30 m apart for 5 seconds (a jump or a fast travel is not apart). Switch:
  `mp_w233_duel_quiet`.
- **The same loser on both screens** in 60 of 60 duels of those three runs, by knockout, half with swords and half with fists, each
  player challenging half (in two more runs in the village, 36 of 40: people walking into the fight ended four). A swing at your
  partner's figure that does not touch it is no longer logged as a blow on someone not hostile (`mp_w233_duel_ledger`).
- **The weapon in your hand is read right.** The mod read a property the game does not have, so it never knew you held a weapon: the
  lock could never come back, and a partner's fist blow outside a duel was taken for a weapon's (the rule "a partner's fist floors you,
  it does not kill you" never applied). Both read the game's own way now.
- **Not changed:** in a town, a blow that lands on a passer-by during a duel is an assault in the game's eyes, and the duel ends "a real
  fight began"; a blow that lands on your partner just after the duel's end counts as a blow on a person (on our bench villagers then
  fought the joiner's figure on the host's screen); and in a fist duel, after a knockdown, the lock can take about four seconds to come back.
  Duel outside the town, away from people, and put your weapons away when it ends.

### An objective either of you finishes counts for both

- **The joiner's own objective counts in the host's journal too** (`mp_w233_obj_either`): when the joiner gathers the four sage for
  "Finding Sage", the joiner's game asks the host's, which completes the objective there as well, as long as it still stands open
  there (on our bench 0.15 s after the joiner's last herb). Before, it stayed open in the host's journal.
- **Also when the joiner's game finishes it while it loads.** A joiner who comes into the game already holding the herbs had the
  objective completed by the joiner's own game during the load, where the mod sees nothing -- the 0.67.0 field's case, after a rejoin. The mod now keeps
  such completions during the load and asks the host the moment the joiner's game is up: both journals agreed within 0.35 s on our
  bench (three joins).

### "Necessary Evil" starts for either of you

- **The talk with Ptacek on the way to the torture hall offers its rows to either of you.** Its second step needs the answers given
  to Bergov in the report that starts the quest. In 0.67.0 those answers lived only in the game that played the report, so the
  other player's talk with Ptacek offered its first row and ended (the 0.67.0 field's case: the host's talk). Now the host's world
  plays the report and the other game remembers the starter's answers too: on our bench the talk offered all five rows and the
  quest reached its next step on both games six times out of six, three when the joiner talked to Ptacek (once after a report
  the host had led) and three when the host did.

### The host's torture conversation on the joiner's screen

- **Ptacek and the prisoner each make their own gestures** on the joiner's screen. In your 0.67.0 session the roles could be read in
  the wrong order (the prisoner's gestures on Ptacek), and a copy could be moved by two of the mod's paths at once; now a role goes
  to the person whose name it carries, one path moves each copy, and the prisoner's gestures carry the conversation's mood.
- **Not fixed:** the prisoner still stands on the joiner's screen while he hangs in chains on the host's (three runs of three on our
  bench). It is in the known issues.

### The siege of Nebakov on the joiner's game

- **The joiner's game no longer closes at the gate's scene.** After a held scene the mod checks it again, and it played the gate's
  scene a second time after the scene had ended: the game closed, in both of our first two runs. A scene that has played is never
  played again by that check now (`mp_w233_scene_once`); in the three runs after it the joiner's game lived through the gate.
- **The battle's start:** the joiner's game lived through it in five runs of five on our bench.
- **Known:** as the battle ends, the joiner's game can start the next quest's scene (the prisoners' convoy at Trosky) before the
  battle's last scene, which then waits behind it (both runs that reached the end); the joiner can be up to a minute behind the host
  in the battle; 0.67.0's joiner memory growth near a big fight did not come back from the saves we may use, so its cause is not
  found; and when the host loads a save, the joiner is about 20 s behind while loading the host's world, and catches up by itself.
  All in the known issues.

### The game no longer may close a few seconds after the mod starts

Eight of the mod's hooks made their way back to the game's own code known only after the hook was live; a game thread that entered
the hooked function in that moment jumped to nothing (once in the bench's launches of this build, the host's game, 3 s after the mod
started). Each hook now makes its way back known first.

### What was not done

- Cut for time, in the order's own order: the camera's angle in a conversation (a 0.67.0 mark), the crime notice after a paid fine
  (a 0.67.0 mark), playing the story beyond the start of Necessary Evil on our bench (`docs/ROAD-AHEAD-0.67.2.md` is written from
  the quest data instead), the cause of the joiner's memory growth, the cause of the battle's soldiers without a fighting body on the
  joiner's game, and a second run of the siege to its end. Fist duels: measured, not changed (17.7 swings a minute on our bench; the
  game's own fist fight against an NPC: 20.2).
- The prisoner's chains in the torture conversation and the battle's last scene on the joiner's game (above).
- The retail build keeps a chosen line's own speech experience on the host's Henry (above).
- The Nebakov gate talk led by the joiner was not played on our bench: none of the maintainer's whole saves stands before it.
