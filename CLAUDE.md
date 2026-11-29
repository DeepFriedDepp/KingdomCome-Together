# For Claude Code

Read `AGENTS.md` in this folder first: it holds this project's hard rules for any AI tool, and they apply to every change.

Then, for the area you touch: `docs/PROJECT-STATE.md` (what exists), `docs/KNOWN-ISSUES.md` (what is known not to work),
`docs/WO-TEMPLATE.md` (how work is specified, tested and reported here), `docs/OFFICIAL-BUILDS.md` (official and unofficial
builds).

The two rules for NPC copies on the joiner (`AGENTS.md`, rule 4; the maintainer's decision of 2026-11-28):

1. **The host decides. A copy on the joiner may carry out an order from the host** -- its brain awake only for that, with every one of
   its own decisions blocked -- **and is frozen again when the order is done.**
2. **One written exception, the duel:** for an ordinary hostile fighting only the joiner, the joiner's game runs that fight; the host
   keeps the final word on the death, the body and the loot. It is on by default and has its own switch.
