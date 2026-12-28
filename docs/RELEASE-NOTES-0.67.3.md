# Kingdom Come: Together 0.67.3 beta

**Official repository: the project's own GitHub repository, KingdomCome-Together** — only builds made from it are this project's
releases. Every build says which it is: the launcher's status line, the in-game mod menu and a bug report's first lines read
**"Official build 0.67.3"** or **"Unofficial build — not made by Kingdom Come: Together"** (`docs/OFFICIAL-BUILDS.md`).

Unofficial and free. Not affiliated with or endorsed by Warhorse Studios or PLAION. Kingdom Come: Deliverance II, its assets and its
content belong to Warhorse Studios and PLAION; this project's copyright covers only its own code.

**What was tried on two running games, and what was not.** The points marked (seen) were made to happen on our two-game bench, with the
fix on and with it off. The others rest on your last session's logs, the code and the project's offline tests. Save before you play,
and press `.` when something looks wrong. `docs/WO-236-findings.md` says for each one what was checked.

**This installer is a release candidate** (its build says "not for public release"): the long frame-rate run a public release needs was
not made for it. The host's frame rate with a partner is still well under the game's own; about a tenth of it goes into one setting, which
the host can switch off for a try: `mp_w225_far_npcs off` (`docs/KNOWN-ISSUES.md` says what to look for).

**Both players must install the same build.**

## New in 0.67.3

Everything below is **on** by default; `mp_w236_status` lists the switches and `mp_w236 <name> off` turns one off.

### You no longer get stuck, and nothing of yours is lost

- **People frozen on the joiner's screen after a stutter** (seen)**.** When the joiner's game stood still for some seconds, the mod's line to it
  was dropped and the people it had been moving stayed where they were. The line now survives the stutter, and if it is ever made
  again, everyone is taken up again (`pipe_heal`).
- **Both of you dead at the same moment** (seen)**:** the host's last save loads and the joiner follows. Before, each woke by himself into the
  same fight (`both_dead`). One of you dying alone is as before.
- **A scene on the host's game that never ends** because its end signal got lost is ended by the mod after 20 seconds (`scene_end`; seen).
- **Loot a partner asked for but never got** (seen), because his game dropped out, goes back into the body after half a minute (`loot_back`).
- **Your own saves are never moved.** The clean-up of saves of the host's world now touches only those that carry the host's world
  in them (`own_saves`).
- **Uninstalling keeps your co-op characters** and tells you where they are.
- **The joiner is told when his horse is not in this world**: "Your horse is not in this world now. A whistle will not bring it."

### Each of you answers for his own crimes

- **The joiner's arrest, fine or jail stays in his game** (seen)**.** It was replayed in the host's world, where it could leave the host on a
  black screen (`own_crime`).
- **The shared crime mode is gone**, with its setting. It put one player's crime on the other.
- **A partner who listens to your talk is not reported as a trespasser** where you talk.

### Conversations and scenes

- **A listener far away is brought beside the host** (seen), also when he was busy at the moment the talk began: the wish is kept until it can
  be done (`place`).
- **The one who speaks stays where he stands** while the talk runs, on both screens (`speaker`).
- **Riders sit on their horses** (seen) on the joiner's screen, also when the first mount did not hold (`riders`).
- **A man lifted right after he was choked** is carried, not hidden (`carry_again`).

### Privacy

- **The world sent to a joining player no longer carries the host's Windows account and computer name.** The game writes them into every
  save; the copy that goes over the network has them blanked. Your own file is not touched.
- **A name that comes over the network can only be a name**: letters, digits, underscores.
- **The console command that logged key actions is gone.**

### Less in the build

- The shared crime mode, the walking routes the game makes itself (never on), and nineteen old switches whose feature simply stays
  on: about 1,700 lines fewer than 0.67.2.

## Not done

What is known not to be right is in `docs/KNOWN-ISSUES.md`.
