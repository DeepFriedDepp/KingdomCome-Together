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
    /// another order are no change (0.67.0 field: four lists in 1.4 s while the engine was still dressing the bodies after the scene).
    /// w233_story_host -- a story conversation the joiner's step starts (the forced or fader dialogue its replay reaches in the host's world)
    /// is played by the host's world, with the joiner brought beside the host first; the joiner's own copy never starts, and the joiner
    /// decides it: his answer is the one the host's game takes (the host's own confirm and skip are held while he decides; after 30 s
    /// without his answer the host may answer).
    /// w233_obj_either -- an objective finished by either player counts for both: a journal objective the joiner's own world completes (an engine
    /// item trigger over his inventory: the herb objectives) is asked of the host, which pulses the same completion while its State still has
    /// the joiner's old value (Phase 4 A).</summary>
    public static readonly string[] Names = ["w233_clock_node", "w233_mark_odd", "w233_hide_calm", "w233_story_host",
        "w233_obj_either"];

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    /// <summary>wo228.h kBitW233StoryHost.</summary>
    public const uint NativeStoryHost = 1u << 30;

    /// <summary>The DLL's bits: they ride in WO-228's native word.</summary>
    public static uint NativeBits(Func<string, bool> on) => on("w233_story_host") ? NativeStoryHost : 0;

    /// <summary>The op-252 sub-ops (wo228.h): the leader's answer (kSubW233Dlg) and the joiner's held copy (kSubW233Hosted).</summary>
    public const byte Wo228SubDlg = 8, Wo228SubHosted = 9;
    /// <summary>wo233_dlg.h kCmd*.</summary>
    public const byte DlgStatus = 0, DlgLedOn = 1, DlgLedOff = 2, DlgPick = 3, DlgSkip = 4, DlgHostMay = 5, DlgHostNot = 6, DlgWatch = 7;
    /// <summary>After this long with options up and no answer from the leader, the host may answer (the order's 30 s).</summary>
    public const long HostMayMs = 30_000;
}
