// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-232 Phase 1: a duel's clinch that nobody acts in ends by itself.
namespace KcdMp.Wire;

public static class W232DuelRules
{
    /// <summary>How long a clinch may hold with neither player acting before the host's game breaks it.</summary>
    public const int ClinchIdleMs = 4000;

    /// <summary>The same clinch is a start the repeated "I am in it" words never move: only a real action (a move, a strike) refreshes
    /// <paramref name="lastAct"/>. since &lt;= 0 = no clinch held. Switch off = never ends (the twin).</summary>
    public static bool ClinchIdle(long since, long lastAct, long now, int idleMs = ClinchIdleMs, bool on = true) =>
        on && since > 0 && now - Math.Max(since, lastAct) > idleMs;
}
