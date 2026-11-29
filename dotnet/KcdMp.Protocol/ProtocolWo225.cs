// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-225 (docs/WO-225-findings.md): a contributor's fixes (pull request #11), copies that sit and sleep, the local duel -- the switches.
namespace KcdMp.Wire;

public static partial class Protocol
{
    /// <summary>The DLL's ops (native/KCDMP/wo225.h): 230 Config [bits:4][role:1] -> [bits:4], 231 Status [page:1] -> text.</summary>
    public const byte Wo225OpConfig = 230, Wo225OpStatus = 231;
}

/// <summary>WO-225's switches: every one ships on (the duel and the carry-out included once their phase has built them), each a console
/// switch (mp_&lt;name&gt; on|off, mp_w225_status lists them); the bench's twin turns them off for one game (KCDMP_TEST_W225_OFF).</summary>
public static class W225Switch
{
    public const string EnvVar = "KCDMP_TEST_W225_OFF";

    /// <summary>The native word's bits (wo225.h), in order.</summary>
    public static readonly string[] NativeNames =
    [
        "w225_fidget", "w225_reinstall", "w225_tpose", "w225_learn_empty", "w225_trans_cut", "w225_combat_feet", "w225_walk_feet",
        "w225_swing_guard", "w225_block_pct", "w225_block_anim", "w225_seat_keep", "w225_space", "w225_hold_drift", "w225_block_first",
        "w225_torso", "w225_seat_engine", "w225_trans_bind", "w225_base_prio", "w225_late_stop", "w225_slide", "w225_queue_cap",
        "w225_anim_phase", "w225_victim_ca", "w225_duel", "w225_carry_out",
    ];

    /// <summary>The mod file's own (no native bit): PR11 41 a copy seated at its start keeps its seat, 41b no clip of the mod before the
    /// native bind, 11 the park stops the layer only under a clip of the mod, the native writer's patience, 24 far NPCs keep moving.</summary>
    public static readonly string[] LuaNames = ["w225_keep_seat", "w225_no_clip_bind", "w225_park", "w225_patience", "w225_far_npcs"];

    /// <summary>The agent's own: PR11 8 the local player's position read ahead in the pipe, the copies' control calls ahead (unnumbered),
    /// 9 a death's calls ahead and a second death route waiting for the first one's guard lift, 38 a quest opponent told it left combat.</summary>
    public static readonly string[] AgentNames = ["w225_pos_lane", "w225_copy_lane", "w225_death_wait", "w225_quest_combat"];

    public static readonly string[] Names = [.. NativeNames, .. LuaNames, .. AgentNames];

    /// <summary>Off until their phase has built them (a build of Phase 1 ships them off); the order's "ship on" applies once they exist.</summary>
    public static readonly HashSet<string> DefaultOff = ["w225_duel", "w225_carry_out"];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    public static uint NativeBits(Func<string, bool> on)
    {
        uint b = 0;
        for (int i = 0; i < NativeNames.Length; i++) if (on(NativeNames[i])) b |= 1u << i;
        return b;
    }
}
