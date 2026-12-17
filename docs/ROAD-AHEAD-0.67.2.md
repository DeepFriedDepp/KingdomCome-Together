# The road ahead from the save of 2026-12-15 20:44: the debrief at Bergov, the rest of "Necessary Evil", the burning of Semin

Version: 0.67.2

This page is for you to read BEFORE you play on from the last save of 2026-12-15 (20:44, at Trosky: the torture and the talk with
Ptacek after it are behind you). It covers three stops: (1) the debrief at Bergov, (2) the wait at Trosky and the ride to Semin,
(3) Semin and its burning. For the quests after the burning ("For Victory!" and on), read `docs/ROAD-AHEAD-0.67.0.md`.

Every stop says what the game does, who leads it, what the other player sees or must do, and ends with what our bench saw
("bench: ...") or "bench: not yet played". Nothing here is a promise. A stop that says "bench: not yet played" is one nobody has
tried with two players. The bench of this version did not play this road (it was cut for time); what it did play is listed under
"What the bench of 0.67.2 played on this stretch" at the end.

Words used here:
- **Leads:** the player whose choices count. Since 0.67.2 a story conversation is played by the host's world, whoever starts it:
  the starter leads (the starter's answers are the ones taken), the other player is brought beside the host before the first line and
  listens, every line voiced.
- **Host-bound:** the quest reads the host's Henry only; the joiner is a bystander.
- **Mark:** type `mark_odd` and a few words of what you saw (for example `mark_odd Bergov missing`). Your words are kept with the
  mark and the clock time.

## 0. Where the save stands

The objective on screen is "Tell Bergov the result of the interrogation". Ptacek has walked back from the torture hall. The
debrief itself has not started: the game was quit a minute after Ptacek reached his place. So the first thing ahead of you is the
debrief, not the report that started "Necessary Evil" (that one is behind you).

## 1. The debrief at Bergov

What the game does:
- Bergov waits in his rooms with Hasek and Ptacek. The talk starts at Bergov (in the lower or the upper room, wherever Bergov and
  Hasek stand). If Bergov or Hasek is not in the hall, the game plays a short forced line instead and waits.
- The talk has Henry, Bergov, Ptacek and Hasek. It has **a timed choice of 5 seconds**, a "impress" skill check (medium) and a
  "persuade" skill check (extremely hard) against Bergov, and changes your reputation with Bergov.
- **One answer decides the raid.** What you tell Bergov decides whether the raid on Semin goes ahead (with many men or few), or
  whether the household does not ride to Semin at all. The objective ends as "the raid granted" or "the raid refused", and the
  quest has a whole set of talks for the case where Semin is not burned. We did not follow the refused way to its end.
- The talk reads your earlier answers: those of the report that started "Necessary Evil" and those of the torture.

Two players:
- Whoever starts it leads; the host's world plays it with the host's Henry. The other player is brought beside the host and
  listens. The leader's screen shows the answers and the game's own timer. If the joiner leads, the host's confirm waits while
  the joiner decides; after 30 s without an answer the host may answer.
- **The skill checks are judged on the host's Henry's skills**, whoever leads.
- The money, items, experience, reputation and remembered answers of the leader's lines go to the leader. On the game bought in
  the shop (not the Modding Tools build) the speech experience and reputation of a chosen line stay on the host's Henry
  (Known Issues).
- The objective and its autosave are the host's. The joiner's journal follows the host's.

Risks: on the maintainer's saves of this stretch Bergov is sometimes not where the talk wants him (the game alone does this too);
a talk with him can then stall on its first line. A host wanted by the guards at Trosky is arrested after a talk, and the
joiner's talks wait (see Known Issues).

Do this: **agree before the talk who answers, and what to answer on the raid** (it changes the whole stay at Semin). The leader
starts the talk; the other listens and presses nothing. The host saves first.
Mark (`mark_odd debrief ...`): a line with no voice, Bergov missing, the answers not on the leader's screen, or the listener not
beside the host at the first line.
bench: not yet played.

## 2. The wait at Trosky and the ride to Semin

### 2.1 Waiting for the soldiers ("Wait until Hasek's men are ready")
The game: Ptacek stands at the stables and offers to wait with you ("Shall we set out for Semin?"). Waiting with him plays a short
scene, **sets the clock to 16:50** and changes the weather. Without it, the wait ends by itself between 15:00 and 15:30, and the
soldiers ride out two hours after the wait began.
Two players: whoever starts the talk with Ptacek leads it. The clock moves for both (since 0.67.0 the joiner's clock stands with
the host's).
Do this: the host starts the wait; the joiner stays beside the host. Mark `mark_odd clock` if your two clocks are more than a few
minutes apart after it.
bench (0.67.0): the talk with Ptacek here was led three times by each player, the quest the same on both games at its end.

### 2.2 The ride to Semin
The game: Ptacek, Hasek and the soldiers ride a path that follows the host's Henry. If Henry is late, the soldiers ride on after
two hours, enter Semin some hours later, and burn it without him ("Catch up with the party"). The quest saves on the way. Fast
travel is offered.
Two players: the riders follow the host's body only; nothing makes them wait for the joiner. When the story moves the host, the
joiner is put beside the host; with fast travel the joiner sees "Travelling with your partner".
Do this: the host leads the ride; the joiner stays close behind. If the joiner falls back, the joiner waits at the next stop.
Mark `mark_odd person` if a soldier or Ptacek is missing on the joiner's screen (known: Ptacek can stay hidden on the joiner's
game for the whole ride; he still talks and fights).
bench (0.67.0): not played; the bench put both players at Semin.

### 2.3 Walking into Semin
Walking into Semin counts for either player. The arrival plays a cutscene.
bench (0.67.0): both orders, the two of you within 2 m; both saw the cutscene once.

## 3. Semin and its burning

### 3.1 The arrival talk (Hasek and old Semin)
The game: a forced talk in one of two shapes, "come to punish" (the raid was granted) or "come to look into it". It has **five
timed choices (6, 6, 6, 5 and 5 seconds)**. The answers that put Henry on Semin's side ("I'll stop this!", "Nothing will be
burned!") cost reputation with Hasek; those for the soldiers cost it with Semin. The side you take changes what follows.
Two players: led by whoever starts it (the story starts it at once after the cutscene: the host's game leads then); the other
listens from the first line. The timed choices are the leader's.
Do this: agree the side before the talk. The leader picks within the timer.
bench (0.67.0): the joiner listened to the whole talk, all five choices shown.

### 3.2 The fight, the search and the duel
The game: by the side taken, "Defeat Semin and his men!" or "Kill the soldiers!"; then "Talk to the castellan", "Talk to Semin",
"Search the fortress and find Oldrich", "Defeat Hasek in a duel!", "Get rid of Hasek's men!". The search has forced scenes with
soldiers and villagers and forced talks with timed choices (6 s and 5 s). Their order depends on the side taken; we did not
settle it from the game's data.
Two players: the fights are the game's soldiers and both of you fight them. **The duel with Hasek is the host's Henry's**: the
duel rule of the mod (the joiner's game runs a fight between the joiner and an ordinary hostile) is not for this story duel.
Talks are led by whoever starts them.
Do this: the host fights the duel; the joiner stands back and hits no one in it. Mark `mark_odd duel` for anything odd.
bench (0.67.0): the fight started on both screens when the arrival talk ended; Hasek died on both. The search, the duel and its
talks: not yet played.

### 3.3 The talk with both Semins
A long talk after the fight; it ends with a promised reward and "the cutscene starts in a moment".
Two players: led by whoever starts it. The story moves the host with a short fade; the joiner is put beside the host and listens.
bench (0.67.0): the joiner placed 3 s after the host; listened.

### 3.4 The burning of Semin
The game: the burning comes **at the end of the stay**, after the search and the talks above (the page of 0.67.0 put the search
and the talks after it: that was wrong). It has two versions, with and without the soldiers. Before it plays, the quest **sets
the clock to 22:30**, heals Ptacek and puts the riders on their horses; after it, **Henry is put on his horse at a fixed spot**.
Then the ride home starts, and in the morning (7:00 to 10:00) "Report to Bergov in the morning" follows.
Two players: both see the cutscene; the clock moves ahead for both. The quest's horse move is the host's Henry's: the joiner's
own horse may be left where it was.
Do this: stay within 5 m of each other before the last talk starts; do not mount or ride off during the talk.
Mark `mark_odd burn` plus what you saw (no cutscene, wrong place, clocks apart, missing horse).
bench (0.67.0): both saw it once, on one clock, within 2 m, in six of seven runs; in one run the joiner's game never loaded the
cutscene, the joiner could not move for 30 s and was then put beside the host.

## What the bench of 0.67.2 played on this stretch

The bench played the stretch just before your save, from the save of 20:13 (before the report that starts "Necessary Evil"),
six times: the report to Bergov, then a talk with Ptacek on the way to the torture hall, led by the joiner three times (in one
of them the host had led the report, so the joiner's game had never played it) and by the host three times. Every time the talk with Ptacek offered all its rows on the talker's game (the first row and
the "stance" row that needs the report's answers) and "Necessary Evil" reached its next step on both games. In 0.67.0 the host's
talk offered only its first row, because the report's answers lived only in the game that played it. Bergov and Ptacek stood
in the same place on both games when the report's first line was spoken (in one run Bergov reached his place on the joiner's game
about 2 s after it).

## Before you go on

- **A host wanted at Trosky:** settle it before any talk there (see `docs/ROAD-AHEAD-0.67.0.md` and Known Issues).
- **The build matters:** the experience and reputation of a chosen line go to the leader on the Modding Tools build only.
- **Write down what you saw:** after each stop, next to its "bench: ...", write "both saw it", "the joiner saw nothing", or the
  clock time of anything odd. `mark_odd <words>` keeps your words.
