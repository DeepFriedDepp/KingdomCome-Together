// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-230 (docs/WO-230-findings.md): a cutscene either player starts is a cutscene both play -- the switches.
namespace KcdMp.Wire;

/// <summary>WO-230's switches: both ship on, each a console switch (mp_&lt;name&gt; on|off, mp_w230_status lists them); the bench's
/// twin turns them off for one game (KCDMP_TEST_W230_OFF).</summary>
public static class W230Switch
{
    public const string EnvVar = "KCDMP_TEST_W230_OFF";

    /// <summary>Phase 1: w230_scene_both -- a cutscene, fader, text card or skip of time that a step of the joiner's would start is
    /// started by the host's world (the replayed step's own scene handler runs there), the joiner's copy plays with the host's, nothing
    /// of the mod's touches the scene's people while it plays, and no leash countdown runs against a player in a scene.
    /// Phase 2: w230_step_thread -- a quest step that starts a scene from a trigger on a worker thread.</summary>
    public static readonly string[] Names = ["w230_scene_both", "w230_step_thread"];

    /// <summary>The DLL's bits: they ride in WO-228's native word (wo228.h kBitW230*), bits 16 and 17.</summary>
    public const uint NativeSceneBoth = 1u << 16, NativeStepThread = 1u << 17;

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    public static uint NativeBits(Func<string, bool> on) =>
        (on("w230_scene_both") ? NativeSceneBoth : 0) | (on("w230_step_thread") ? NativeStepThread : 0);
}
