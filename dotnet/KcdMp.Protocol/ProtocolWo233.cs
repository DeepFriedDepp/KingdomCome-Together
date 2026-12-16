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
    /// w233_duel_quiet -- a duel ends "apart" only when the partner's figure stays more than 30 m away for 5 s, and a duel nobody fights
    /// any more ends with its own reason ("nobody is fighting"), warned 10 s before (the 0.67.0 field: 66 s of a dead duel, then "apart").
    /// w233_duel_lock -- the duel's lock watch reads the game's combat state (combat mode, the player's opponent), not only its own record,
    /// and logs when the lock went and when it came back (W233-LOCK).
    /// w233_duel_ease -- at a duel's end the picker's yes for the figure is withdrawn at once, and 3 s later both the player's and the
    /// figure's combat state are read (W233-EASE).
    /// w233_duel_ledger -- a swing at the duel's figure is a duel blow in the swing ledger (its defender judges it), never "not hostile here".</summary>
    public static readonly string[] Names = ["w233_clock_node", "w233_mark_odd", "w233_hide_calm", "w233_story_host", "w233_duel_quiet", "w233_duel_lock",
                                             "w233_duel_ease", "w233_duel_ledger"];

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    /// <summary>wo228.h kBitW233StoryHost.</summary>
    public const uint NativeStoryHost = 1u << 30;

    /// <summary>wo228.h kBitW233DuelLock / kBitW233DuelEase / kBitW233DuelLedger.</summary>
    public const uint NativeDuelLock = 1u << 12, NativeDuelEase = 1u << 13, NativeDuelLedger = 1u << 14;

    /// <summary>The DLL's bits: they ride in WO-228's native word.</summary>
    public static uint NativeBits(Func<string, bool> on) => (on("w233_story_host") ? NativeStoryHost : 0) | (on("w233_duel_lock") ? NativeDuelLock : 0) |
                                                         (on("w233_duel_ease") ? NativeDuelEase : 0) | (on("w233_duel_ledger") ? NativeDuelLedger : 0);

    /// <summary>The op-252 sub-ops (wo228.h): the leader's answer (kSubW233Dlg) and the joiner's held copy (kSubW233Hosted).</summary>
    public const byte Wo228SubDlg = 8, Wo228SubHosted = 9;
    /// <summary>wo233_dlg.h kCmd*.</summary>
    public const byte DlgStatus = 0, DlgLedOn = 1, DlgLedOff = 2, DlgPick = 3, DlgSkip = 4, DlgHostMay = 5, DlgHostNot = 6, DlgWatch = 7;
    /// <summary>After this long with options up and no answer from the leader, the host may answer (the order's 30 s).</summary>
    public const long HostMayMs = 30_000;
}
