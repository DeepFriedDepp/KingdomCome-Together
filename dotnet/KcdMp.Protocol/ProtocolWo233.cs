// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-233 (docs/WO-233-findings.md): story conversations played by the host's world, duels that hold, the marks -- the switches.
namespace KcdMp.Wire;

/// <summary>WO-233's switches: each ships on with a console switch (mp_&lt;name&gt; on|off, mp_w233_status lists them); the bench's twin
/// turns them off for one game (KCDMP_TEST_W233_OFF=&lt;names&gt;|all).</summary>
public static class W233Switch
{
    public const string EnvVar = "KCDMP_TEST_W233_OFF";

    /// <summary>w233_clock_node -- a conversation the story forces on the player (the engine's "(ForceDialogNode)" start) opens the
    /// conversation clock: the engine logs every one of them "forced = false" (0.67.0 field logs: 13 of 13), so the clock never opened
    /// for Bergov's report or Klara's talk, and WO-167's stuck release ended the scene in the middle of the conversation.
    /// w233_mark_odd -- "mark_odd &lt;words&gt;" keeps the words as the mark's note, as "mark &lt;words&gt;" does.
    /// w233_hide_calm -- the bystanders a listener's game hides (the starter's list) change at most once a second, and the same names in
    /// another order are no change (0.67.0 field: four lists in 1.4 s while the engine was still dressing the bodies after the scene).</summary>
    public static readonly string[] Names = ["w233_clock_node", "w233_mark_odd", "w233_hide_calm"];

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    /// <summary>The DLL's bits (none yet): they ride in WO-228's native word.</summary>
    public static uint NativeBits(Func<string, bool> on) => 0;
}
