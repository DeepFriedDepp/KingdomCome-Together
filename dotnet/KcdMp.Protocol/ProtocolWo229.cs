// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-229 (docs/WO-229-findings.md): the stuck joiner, the failed rescue and the text overlay (the 0.66.3 session) -- the switches.
namespace KcdMp.Wire;

/// <summary>WO-229's switches: every one ships on, each a console switch (mp_&lt;name&gt; on|off, mp_w229_status lists them); the
/// bench's twin turns them off for one game (KCDMP_TEST_W229_OFF). All of them are the agent's and the script's (no DLL bit).</summary>
public static class W229Switch
{
    public const string EnvVar = "KCDMP_TEST_W229_OFF";

    /// <summary>Phase 1: w229_place_free -- every placement of the mod checks that the player's body fits where it puts him (the
    /// engine's own physics), and looks again a second later. Phase 2: w229_henry_story -- a rejoin whose Henry differs from the
    /// snapshot because the host's story holds his items goes through; w229_join_keep -- a join that fails after its load keeps the
    /// session (asked again once, then the player chooses); w229_load_gap -- from a leave's own load on, nothing of the host's world is
    /// applied in the joiner's own world (the 60 s gap before the own-world mode, where the field's crash fell).
    /// Phase 3: w229_no_debug_draw. Phase 4: w229_duel_hud, w229_menu_badge (the nameplate's "[in menu]" only for a menu),
    /// w229_menu_dof (a listener's depth of field off after the listen, and again when his menu closes), w229_gait_settle (a copy's
    /// walk / run / rest clip changes only once the change holds 0.6 s: a burst-fed stream flipped it twice a second).</summary>
    public static readonly string[] Names =
    [
        "w229_place_free", "w229_henry_story", "w229_join_keep", "w229_load_gap", "w229_no_debug_draw", "w229_duel_hud", "w229_menu_badge", "w229_menu_dof",
        "w229_gait_settle", "w229_dance_stand", "w229_hud_back",
    ];

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");
}
