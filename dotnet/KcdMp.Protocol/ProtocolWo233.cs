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
    /// w233_story_reward -- the rewards of a conversation the joiner leads in the host's world (experience, reputation, money, items) are
    /// given in the leader's game, not to the host's Henry; codex entries go to both (bench p2-rj5: refused for the host and reached by
    /// nobody, the dialogue's out-ports never run in the leader's game). A chosen line's own speech experience and reputation change too
    /// (bench p2-rj5/rj7: "Reputation gained" on the host's screen): the host's world keeps them from the host's Henry and the leader's game
    /// gives them with its own copy of that line (the RPG module's dialog object, Modding Tools build).
    /// w233_story_memory -- the choices a story conversation in the host's world used are remembered by the joiner's game too (each game
    /// keeps "this answer was used" in its own dialogue nodes; Necessary Evil's start reads the report's stance from it).
    /// w233_profile_fast -- the quest-layer op (WO-189 op 48) finds the game's profile manager by the route it found it on (bench p2-rh2: each
    /// call re-ran a 128-slot search with a VirtualQuery a slot first -- 0.5-0.9 s of the joiner's frame a layer change, 19-23 s a report
    /// run, and the host's join catch-up 6-9 s, past the agent's wait: 33 of 34 catch-ups of WO-232/233's runs were never read).
    /// w233_host_ff -- the host watches its own NPCs' end fast-forward (a scene's skipped hour, a sleep): 5 s into an episode and every 15 s
    /// after, how long it has run and how many NPCs it still counts. A watch: it cancels nothing, the host's NPCs are the real ones (bench
    /// p2-kj1/kj2: the Klara scene the joiner's step started in the host's world held its positioning 90 s; the root was w233_scene_seat's).
    /// w233_twin_anim -- the joiner listening to a host's conversation: each speaker's copy plays the conversation animation the host's
    /// dialogue twin of him plays (the DLL reads the twin's whole-body fragment into the pose row; WO-143's one-shot); let go at the end.
    /// Agent only (no native bit). The 0.67.0 field: the torture conversation's copies stood in their idle the whole time.
    /// w233_scene_seat -- a partner's new seat waits while this game's own scene plays or positions, and is taken at the scene's release
    /// (bench p2-kj1/kj2: the host's world sat the joiner's figure on the ground spot where the Klara scene ends, 0.5 s before its own
    /// content ended; the scene never placed the host's Henry there, and the conversation queued behind it never started).
    /// w233_duel_quiet -- a duel ends "apart" only when the partner's figure stays more than 30 m away for 5 s, and a duel nobody fights
    /// any more ends with its own reason ("nobody is fighting"), warned 10 s before (the 0.67.0 field: 66 s of a dead duel, then "apart").
    /// w233_duel_lock -- the duel's lock watch reads the game's combat state (combat mode, the player's opponent), not only its own record,
    /// and logs when the lock went and when it came back (W233-LOCK).
    /// w233_duel_ease -- at a duel's end the picker's yes for the figure is withdrawn at once, and 3 s later both the player's and the
    /// figure's combat state are read (W233-EASE).
    /// w233_duel_ledger -- a swing at the duel's figure is a duel blow in the swing ledger (its defender judges it), never "not hostile here".
    /// w233_seat_host -- a copy whose host NPC sits is given the seat order when the host NPC's own newest sample is at the seat, wherever
    /// the copy stands (bench p2-kj4: Klara's copy stood 36 m off, the rule read "the copy is far, so its host NPC is not there yet" and
    /// gave no order for 8.3 s -- the copy far from her place at the after-talk's first line). Rides in WO-225's native word.
    /// w233_talk_tail -- a copy whose conversation on the joiner's game ended keeps its own schedule refused for 10 s more (WO-170 leaves it
    /// awake while its dialogue's scene ends; bench p2-kj4: 0.14 s after Klara's talk ended her own schedule's herb picking moved her copy
    /// 36 m, and she stood there at the after-talk's first line). Rides in WO-225's native word.
    /// w233_pose_smooth -- a listener's game eases each of the starter's pose rows in over the time the last row took (0.1-0.5 s; a cut of over
    /// 1.5 m or 90 degrees at once): the rows come at 4 Hz, and a twin the starter's dialogue turned was drawn in 0.3-0.6 rad steps (the 0.67.0
    /// field's torture talk, 20:32:16-17). The script's own (no DLL bit).
    /// w233_obj_either -- an objective finished by either player counts for both: a journal objective the joiner's own world completes (an engine
    /// item trigger over his inventory: the herb objectives) is asked of the host, which pulses the same completion while its State still has
    /// the joiner's old value (Phase 4 A).
    /// w233_join_first -- the listener is beside the host and listening before a story conversation's first line: (a) a WO-231 placement
    /// whose wait was ended (the host's "go") or overtaken by the led conversation's own bring while its spot was looked for is not made
    /// (bench p2-rr1: a 3 s space test finished after both and put the leader back 141 m off, at the host's place before the fade; the
    /// listen's first try was refused, "farther than 30 m", and the joiner heard the first line as a subtitle only); (b) a listener the
    /// host's story moved away from (more than 30 m) is placed at the offer and joins at once, not a second later (bench p2-rh1: placed
    /// 2.2 s after the offer, joined after the first line had begun). The agent's own (no DLL bit).
    /// w233_scan_jump -- the host's NPC scan runs at once when the host's player moved more than 30 m since the last scan (a scene's fade, a
    /// fast travel), not up to 2 s later (bench p2-rh3: the report's fader moved the host 164 m, Bergov's copy on the joiner was bound 3.3 s
    /// after it and stood 9.95 m off his place at the first line). The script's own (no DLL bit).
    /// w233_join_live -- a line still being spoken when a listener's join reaches the starter goes to him as a live line with its own start,
    /// so his game's late-line rule voices it; before, it went as an "earlier" line, shown and never voiced (bench p2-rr1, p2-rh1, p2-rmt:
    /// the join came 0.4-0.5 s after the first line began, 52 of 53 voiced). The agent's own (no DLL bit).</summary>
    public static readonly string[] Names = ["w233_clock_node", "w233_mark_odd", "w233_hide_calm", "w233_story_host",
        "w233_story_reward", "w233_story_memory", "w233_profile_fast", "w233_host_ff", "w233_scene_seat",
        "w233_duel_quiet", "w233_duel_lock", "w233_duel_ease", "w233_duel_ledger", "w233_seat_host", "w233_pose_smooth", "w233_talk_tail",
        "w233_twin_anim", "w233_obj_either", "w233_join_first", "w233_scan_jump", "w233_join_live", "w233_scene_once"];

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    /// <summary>wo228.h kBitW233StoryHost.</summary>
    public const uint NativeStoryHost = 1u << 30;
    /// <summary>wo228.h kBitW233StoryReward.</summary>
    public const uint NativeStoryReward = 1u << 15;
    /// <summary>wo228.h kBitW233ProfileFast.</summary>
    public const uint NativeProfileFast = 1u << 31;
    /// <summary>wo228.h kBitW233HostFF.</summary>
    public const uint NativeHostFF = 1u << 11;

    /// <summary>wo228.h kBitW233DuelLock / kBitW233DuelEase / kBitW233DuelLedger.</summary>
    public const uint NativeDuelLock = 1u << 12, NativeDuelEase = 1u << 13, NativeDuelLedger = 1u << 14;

    /// <summary>wo225.h kBitW233SeatHost: WO-228's word is full, so this one rides in WO-225's.</summary>
    public const uint Native225SeatHost = 1u << 25;
    /// <summary>wo225.h kBitW233TalkTail.</summary>
    public const uint Native225TalkTail = 1u << 26;
    /// <summary>wo225.h kBitW233SceneOnce: the cutscene hold's re-check never plays a scene that has played (bench p5-s1, p5-s2).</summary>
    public const uint Native225SceneOnce = 1u << 27;

    /// <summary>The bits of WO-225's native word that are WO-233's (the agent ORs them into that word).</summary>
    public static uint Native225Bits(Func<string, bool> on) =>
        (on("w233_seat_host") ? Native225SeatHost : 0) | (on("w233_talk_tail") ? Native225TalkTail : 0) | (on("w233_scene_once") ? Native225SceneOnce : 0);

    /// <summary>The DLL's bits: they ride in WO-228's native word.</summary>
    public static uint NativeBits(Func<string, bool> on) =>
        (on("w233_story_host") ? NativeStoryHost : 0) | (on("w233_story_reward") ? NativeStoryReward : 0) | (on("w233_profile_fast") ? NativeProfileFast : 0)
        | (on("w233_host_ff") ? NativeHostFF : 0) | (on("w233_duel_lock") ? NativeDuelLock : 0) | (on("w233_duel_ease") ? NativeDuelEase : 0)
        | (on("w233_duel_ledger") ? NativeDuelLedger : 0);

    /// <summary>The op-252 sub-ops (wo228.h): the leader's answer (kSubW233Dlg), the joiner's held copy (kSubW233Hosted), the leader's
    /// rewards (kSubW233Reward: 0 = the host takes the refused paths, 1 = the leader's game gives one).</summary>
    public const byte Wo228SubDlg = 8, Wo228SubHosted = 9, Wo228SubReward = 10;
    /// <summary>wo233_dlg.h kCmd*.</summary>
    public const byte DlgStatus = 0, DlgLedOn = 1, DlgLedOff = 2, DlgPick = 3, DlgSkip = 4, DlgHostMay = 5, DlgHostNot = 6, DlgWatch = 7;
    /// <summary>After this long with options up and no answer from the leader, the host may answer (the order's 30 s).</summary>
    public const long HostMayMs = 30_000;
}
