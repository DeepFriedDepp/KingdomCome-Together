# Kingdom Come: Together 0.66.3 — tester script

**The mark key is the period key (`.`). Press it the moment something looks wrong.** It writes a mark into both players' bug reports
at that moment. At the **start of each scene**, open the console (`~`) and type `mark scene1` (then `scene2`, …): the bug reports line
up the two machines by these marks.

Two players, one host and one joiner, on the **same 0.66.3 build** (the launcher's About shows the build id), over the internet with
the launcher's default Steam route. Steam must be running before either game starts. Do not alt-tab away for long.

Nine scenes, about 75 minutes. Scenes A to E are about **the fixes from your long 0.65.6 session** (scenes you watch together, the
rejoin after a load, conversations, your partner's figure, animals). Scenes F and G are the two things 0.66.0 brought and that you
have not had in your hands yet: **duels between the two of you** and **people at work**. H is a short look back at the dice camp,
I is **which build this is**. Every mechanism has a switch (`mp_w228_status` and `mp_w226_status` in the console list them);
leave them all on.

**Before you start:** look at the launcher's status line (bottom, after the version). It must say **"Official build 0.66.3"** on
both machines. If it says "Unofficial build — not made by Kingdom Come: Together", stop and tell us where the installer came from.

## Scene A — a scene you watch together (10 minutes) · `mark sceneA`

Any part of the story where the host's game plays a cutscene, fades to another place, or shows a text card ("three days later").
If you still have a save from before the guards arrive at the wedding, that stretch is the one we rebuilt: use it.

- **Joiner:** when the host's cutscene starts, does yours start too, and show the same thing? Say aloud what you see, the host
  says what he sees. A black screen for more than five seconds while the host is not in a scene: press `.` and say "black".
- **Joiner:** when it is over, are you standing next to the host, at the same time of day, with your controls? Left behind, or
  somewhere else: press `.` and say "left behind".
- **Joiner:** were you reported for trespass, or told to leave, in the minute after a scene put you somewhere? Press `.` and say
  "trespass".
- **If the host plays another character for a while** (the game does this in a few places): the joiner should see that
  cutscene and hear that character's conversations from the first line. Known: he sees that character with the host's face, and
  the parts where the host *walks or fights* as that character are not shared at all. A message that you are "held", or a black
  screen while the host talks: press `.` and say "held".
- **Both:** a cutscene that plays twice, or one that only one of you gets: press `.` and say which.

## Scene B — the host loads a save (8 minutes) · `mark sceneB`

- **Host:** save. Then find two people fighting each other, or start a tavern brawl between two of them, with the joiner standing
  beside it — or let the joiner pick a fist fight of his own. **Then load your save.**
- **Joiner:** you are taken back into the host's world by yourself. **Count the seconds** from the host's loading screen to
  your own. More than twenty: press `.` when you are back and say "slow rejoin" and the number.
- **Host:** while the joiner comes back, read the line about him on your screen. It should say what he is doing ("is ending a
  fight before loading"), not only "loading". Say what it said.
- **Joiner, afterwards:** can you draw and put away your weapon, block, and talk to someone? Anything stuck: press `.` and say what.
- Do it twice: once beside somebody else's fight, once with nothing going on.

## Scene C — conversations (15 minutes) · `mark sceneC`

- **A conversation one of you opens for the other.** Pick a small quest where a talk with one person sends you to talk to another
  (at the wedding: take the bailiff's son's bet, then the girl). One of you does the first talk, **the other** goes to the second
  person. He should get that conversation. "Nothing to say", or a different talk than the one the quest wants: press `.` and say
  who you talked to. Then swap roles on another such pair.
- **Joiner, starting a talk.** Talk to six or more people in a tavern or a village, one after the other — the innkeeper, the
  guests at the tables, people at their work. Each conversation should open within a second or two of your key, with a
  greeting. If nothing happens for several seconds and then a conversation opens without a greeting, with haggling lines in
  it: press `.` and say "late talk". (That happened in about one talk in thirteen on our bench before this build.)
- **Listening.** The host talks to someone (a trader, an innkeeper, a quest giver), the joiner stands within a few steps and
  listens in. Then the other way round. Three conversations each way, at least one of them a long one.
  - **Listener, getting in:** you should be taken into the conversation (or offered it) every time, also when your own
    Henry has just said something to himself, or a guard or a neighbour has just called to you. Standing beside your partner,
    in no talk of your own, and not taken in: press `.` and say "left out".
  - **Listener, the camera:** is each shot the same picture your partner describes — the same person, from the same side? A shot
    of a wall, of somebody's back, or of a different person: press `.` and say "camera".
  - **Listener, the voices:** does your partner's Henry sound like he does in your own conversations — clear, at a speaking
    distance? Muffled, far away, or missing: press `.` and say "voice". **This is the one thing here we could not measure on the
    bench: please tell us either way.**
  - **Listener, the people:** stand where your partner's camera will see you (beside the person he talks to). Your own Henry
    should be in his shots **with his head** — that was "headless in cutscene", and we found and fixed it. The two speakers
    should face each other, as on your partner's screen, with their weapons at their belts and not in the air; nobody should
    stand in front of the lens whom your partner does not see. No head, a back turned, a floating sword, a stranger in the
    way: press `.` and say "headless", "turned", "weapon" or "bystander". When the conversation is over, look down at your own
    body and hands: they should look as they always do.
  - **Listener, at the end:** when your partner's conversation ends, do you have your controls, your compass and your bars back
    at once? Count if it takes more than two seconds, press `.` and say "stuck after talk".

## Scene D — your partner's figure (8 minutes) · `mark sceneD`

- **The alchemy bench:** the host brews a potion, the joiner stands beside him and watches his figure. It should work at the
  bench the way an apothecary does. Then the joiner brews and the host watches.
- **The anvil:** the same at a forge, if one of you can smith.
- **A grindstone, a book, a lock:** sharpen a sword, read a book, pick a lock, each with the other watching. The grindstone
  and the lock have a pose. Known: reading has none — the figure stands, or sits if your partner sat down to read. Tell us
  what you see for each.
- **A dance:** if you are at a feast where Henry can dance with someone, one of you dances and the other watches. The figure
  should dance with the dancer. Known: the name over a dancing figure can read "[in menu]".
- A figure standing stiff with its arms down while your partner works: press `.` and say which work.

## Scene E — the joiner kills an animal alone (6 minutes) · `mark sceneE`

- Find a wolf, a wild dog or a boar. **The host stays 30 m back and only watches; the joiner kills it alone.**
- **Both:** it must die on both screens and **lie** on both. Go to it together and look. One that stands dead, one that is gone
  within a few minutes without being skinned, or one that lies in different places for the two of you: press `.` and say
  "animal".
- **Joiner:** skin it. Tell us whether the prompt came.

## Scene F — duels (12 minutes) · `mark sceneF`

A duel goes to a knockout or a yield. Nobody dies, and afterwards both of you have the health you started with.

- **To challenge:** stand in front of your partner, within 4 m, on foot, and use the prompt on him, **"Challenge to a duel"** (or
  the mod menu, Gameplay page, or `mp_duel` in the console). **To answer:** F11 yes, F12 no, within 15 seconds.
- **Three duels with the host challenging, then three with the joiner challenging:** one with swords, one with fists (weapons
  away), and one where the challenged player **yields** half-way (mod menu "Yield the duel", or `mp_duel_yield`). Do **one of the
  six in a town**, in the square, with guards and people about.
- **Both, after every duel, say aloud who won.** It must be the same on both screens. If you disagree: press `.` and say "winner".
- **Both, watch your blows.** A blow that landed on your screen and "did nothing", or one that hurt you though you blocked it in
  time: press `.` and say "blow".
- **Try a perfect block** (raise your block just before his blow lands) and a riposte, a combo, and **the clinch** (walk into each
  other; strike or push to end it). A clinch only one of you sees: press `.` and say "clinch".
- **After each duel:** is your health what it was before? Did anyone die, did a guard or a villager attack either of you, did your
  reputation drop? Any of these: press `.` and say which.
- **One duel:** the host loads a save in the middle of it. It should be called off with no loser, and the joiner should be back
  within seconds (scene B's fix).

## Scene G — people at work (8 minutes) · `mark sceneG`

- By day (10:00 to 16:00), visit **a forge**, **a kitchen** (a cook at the hearth) and anyone else you find working with a tool:
  a basket weaver, a sweeper, a man mending a fence.
- **Joiner, at each one:** does the person work at the same place as on the host's screen, and **hold the tool** — the smith his
  hammer and tongs, the cook her spoon, the weaver her basket? Empty hands where the host sees a tool, a person standing idle at
  a workplace, or a T-pose: press `.` and say who and where.

## Scene H — the dice camp again (5 minutes) · `mark sceneH`

- A camp by the road where people play dice, sit and sleep.
- **Joiner:** is everyone **dressed**, at once? Do the people who sit on the host's screen sit on yours? A naked person, or one
  standing where the host's sits: press `.` and say "clothes" or "seat".
- **Both, for two minutes:** play normally, including whatever keys you pressed when you flew in the 0.65.6 session. You should
  not fly. If you do: press `.` and say "fly".

## Scene I — which build (1 minute) · `mark sceneI`

- Both: open the mod menu. The line under its title must read **"Official build 0.66.3"**. Say what yours reads.

## At the end — both bug reports

- **Both players:** in the launcher, **REPORT A BUG**, then **COLLECT LOGS**, and send the file it makes — the host's and the
  joiner's, each named so we can tell them apart. Send them **right away**, and **even if nothing went wrong**: the reports carry
  the numbers these scenes are measured by, and they line up by your `mark scene…` lines.
- If a game closed at any point: start it again, and send the report at once — the crash report goes with it. Say what was
  happening.
- The switches, only if asked: `mp_w228_status` lists this build's; each can be turned off live in the console to compare.
- One line from each of you on the thing this build is about: **joiner — did you see what the host saw, all the way through a
  scene and a conversation, and were you still next to him afterwards?**
