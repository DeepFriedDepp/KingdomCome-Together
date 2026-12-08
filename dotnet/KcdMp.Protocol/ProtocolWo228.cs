// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-228 (docs/WO-228-findings.md): the fixes from the long 0.65.6 session (scenes, the rejoin, conversations) -- the switches.
namespace KcdMp.Wire;

public static partial class Protocol
{
    /// <summary>The DLL's one op (native/KCDMP/wo228.h): [sub:1]... -- 1 Config [bits:4][role:1] -> [bits:4]; 2 Status -> text;
    /// 3 Scene -> text (the cutscene player's active scene and its quest node's state, read only); 4 Finish [len:1][name] ->
    /// [result:1][text] (a joiner's ended scene that waits for its finish signal is finished through its own node's input).</summary>
    public const byte Wo228Op = 252;
    public const byte Wo228SubConfig = 1, Wo228SubStatus = 2, Wo228SubScene = 3, Wo228SubFinish = 4, Wo228SubEnqueued = 5;
}

/// <summary>WO-228's switches: every one ships on but the probe, each a console switch (mp_&lt;name&gt; on|off, mp_w228_status lists
/// them); the bench's twin turns them off for one game (KCDMP_TEST_W228_OFF).</summary>
public static class W228Switch
{
    public const string EnvVar = "KCDMP_TEST_W228_OFF";

    /// <summary>The native word's bits (wo228.h), in order.</summary>
    public static readonly string[] NativeNames = ["w228_scene_close", "w228_talk_open", "w228_keep_henry", "w228_blow_guard", "w228_cam", "w228_dance", "w228_ai_window", "w228_head_keep", "w228_freeze_hold", "w228_tree_quiet", "w228_talk_keep"];

    /// <summary>The agent's own. Phase 1: the watchdog goes by the host's word; a scene the joiner only watches; text cards and faders
    /// that move the host; no trespass for a held or just-placed player. Phase 2: the rejoin. Phase 3: conversations. Phase 4: the
    /// conversation camera and its measure. Phase 5: the partner at the alchemy bench and the anvil. w228_listen (the
    /// maintainer's correction of Phase 1 item 3): the partner's conversation that started by itself is listened to whenever it can be,
    /// not only if this player stood near at its first instant, and nothing is held or said over it. w228_head_keep (Phase 5 mark 3)
    /// is the DLL's since the cause was found (wo228.h kBitHead): the listener's own body is told "not first person" the game's own way.</summary>
    public static readonly string[] AgentNames =
    [
        "w228_fader_host", "w228_scene_follow", "w228_card_follow", "w228_trespass", "w228_join_fight", "w228_talk_close",
        "w228_cam_probe", "w228_bench_pose", "w228_listen", "w228_clear_view", "w228_figure_as",
        "w228_cp_order", "w228_own_body", "w228_apply_again", "w228_voice", "w228_animal_lay", "w228_body_watch", "w228_cam_dof", "w228_cam_hide", "w228_cam_pose", "w228_cam_self", "w228_listen_bark",
    ];

    public static readonly string[] Names = [.. NativeNames, .. AgentNames];

    public static readonly HashSet<string> DefaultOff = ["w228_cam_probe"];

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
