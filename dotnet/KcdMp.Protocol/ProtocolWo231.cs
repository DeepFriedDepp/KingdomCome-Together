// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-231 (docs/WO-231-findings.md): whoever starts it leads it -- the switches.
namespace KcdMp.Wire;

/// <summary>WO-231's switches: each ships on with a console switch (mp_&lt;name&gt; on|off, mp_w231_status lists them); the bench's twin
/// turns them off for one game (KCDMP_TEST_W231_OFF=&lt;names&gt;|all).</summary>
public static class W231Switch
{
    public const string EnvVar = "KCDMP_TEST_W231_OFF";

    /// <summary>w231_story_talk -- the player whose step starts a story conversation leads it; the other is brought beside him before
    /// its first line (his game keeps the start back while the partner travels or stands away, and brings him), nothing moves either of
    /// them while it runs. w231_entry_counts -- the joiner walking into a place the story watches counts in the host's world.
    /// w231_step_once -- a replay never takes a finished quest step back. w231_hud_back -- the HUD comes back at every exit of a
    /// conversation, scene or listen. w231_dice_own -- a minigame a player starts is his own (never started in the partner's world).
    /// w231_npc_defence -- an NPC's blocks and perfect blocks are shown on the partner's screen. w231_ko_body -- (joiner) an NPC the
    /// host chokes keeps its body (the unconscious bit is kept back while a player's body holds it, at most 15 s).</summary>
    public static readonly string[] Names = ["w231_story_talk", "w231_entry_counts", "w231_step_once", "w231_hud_back", "w231_dice_own", "w231_npc_defence", "w231_ko_body"];

    /// <summary>The DLL's bits: they ride in WO-228's native word (wo228.h kBitW231*), bits 18-21.</summary>
    public const uint NativeStoryTalk = 1u << 18, NativeEntryCounts = 1u << 19, NativeStepOnce = 1u << 20, NativeDiceOwn = 1u << 21;

    /// <summary>The agent's word on the partner to the DLL (WO-228's op, sub 6): [mode] 0 = not beside, 1 = beside or none, 2 = run now.</summary>
    public const byte Wo228SubTalk = 6;

    /// <summary>WO-231 Phase 2, the host: a joiner's entry into a story place (WO-228's op, sub 7): [kind][pathLen u16][path][portLen][port],
    /// kind 0 = forget every place.</summary>
    public const byte Wo228SubEntry = 7;

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    public static uint NativeBits(Func<string, bool> on) =>
        (on("w231_story_talk") ? NativeStoryTalk : 0) | (on("w231_entry_counts") ? NativeEntryCounts : 0) |
        (on("w231_step_once") ? NativeStepOnce : 0) | (on("w231_dice_own") ? NativeDiceOwn : 0);
}
