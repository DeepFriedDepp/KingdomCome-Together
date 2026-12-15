// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-232 (docs/WO-232-findings.md): duels between the players finished, the road ahead, dice -- the switches.
namespace KcdMp.Wire;

/// <summary>WO-232's switches: each ships on with a console switch (mp_&lt;name&gt; on|off, mp_w232_status lists them); the bench's twin
/// turns them off for one game (KCDMP_TEST_W232_OFF=&lt;names&gt;|all).</summary>
public static class W232Switch
{
    public const string EnvVar = "KCDMP_TEST_W232_OFF";

    /// <summary>w232_duel_fast -- a duel blow's claim leaves as soon as it has landed (not after the 0.6 s measure), a blow that cost the
    /// figure nothing is still judged, two blows close together are two claims, and the defender's verdict goes back the moment his
    /// engine has judged it (its damage follows). w232_duel_reach -- the defender's reach test does not throw away a duel blow the
    /// attacker's own engine saw land (the two screens differ by the link). w232_duel_weapon -- the partner's figure's weapon is read
    /// again by its engine before it judges a duel blow (a stale weapon slot judges a sword as a fist). w232_duel_clinch_idle -- a
    /// clinch neither player acts in for 4 s is broken for both (the host decides). w232_duel_half -- the winner's clinch strike: the
    /// partner's figure on the winner's screen plays the loser's half, the game's own row (WO-197 did it for copies). w232_dice_npc -- the
    /// joiner's game of dice against an NPC: the host gives a dice order for the copy at the table; its table requests go through.</summary>
    public static readonly string[] Names = ["w232_duel_fast", "w232_duel_reach", "w232_duel_weapon", "w232_duel_clinch_idle", "w232_duel_half",
        "w232_dice_npc", "w232_quest_step", "w232_scene_tail", "w232_follow_wait", "w232_talk_near",
        "w232_clock_stands", "w232_video_own", "w232_null_target", "w232_duel_cue"];

    /// <summary>The DLL's bits: they ride in WO-228's native word (wo228.h kBitW232*), bits 22-27.</summary>
    public const uint NativeDuelFast = 1u << 22, NativeDuelReach = 1u << 23, NativeDuelWeapon = 1u << 24, NativeDuelClinchGap = 1u << 25,
        NativeDuelHalf = 1u << 26, NativeDiceNpc = 1u << 27;
    /// <summary>w232_null_target: the battle's guard (w232nt.cpp): a fighter's target with no combat actor goes on as no target.</summary>
    public const uint NativeNullTarget = 1u << 28;
    /// <summary>w232_duel_cue: a duel's perfect block is the engine's own against the figure's planned swing (wo226_duel.cpp op 5).</summary>
    public const uint NativeDuelCue = 1u << 29;

    public static readonly HashSet<string> DefaultOff = [];

    /// <summary>w232_quest_step -- a host quest change through a step port (Exec: "one state on") is not applied again on a copy that is on
    /// the host's new value already (the joiner's own world stepped it first; replaying the step put the escort one state ahead).
    /// A step port moves a State by one step from wherever it is (not a Set to one value).</summary>
    public static bool IsStepPort(string port) => port.Length > 0 && !port.StartsWith("Set", StringComparison.Ordinal);

    // w232_follow_wait -- after the host's scene of any kind (a Fader too, not only an Ingame scene) the joiner watches the host's place
    // for 8 s before he concludes it did not move the host (GameBridge.Wo228.cs).

    /// <summary>w232_talk_near -- a story conversation starts at once for a partner who is free (in the world, no load, menu, travel or
    /// scene) and within <see cref="NearM"/>: he joins it as a listener (WO-228's auto-join, placed at the talker after a story move)
    /// instead of the talker waiting until he is brought beside (p2-m08_h2: Hasek's talk waited 2.1 s for a partner 10.5 m off).</summary>
    public const float NearM = 12f;

    public static bool NearEnough(bool partnerKnown, bool partnerBusy, bool selfBusy, float dist) =>
        partnerKnown && !partnerBusy && !selfBusy && dist <= NearM;

    /// <summary>w232_scene_tail -- a story conversation the host starts is not kept back for a joiner whose only business is the tail
    /// of a scene whose content has ended on his game (its end edge came in the last <see cref="TailMs"/>): the engine's release after
    /// the content took 7.8 s on the joiner's game against 3.1 s on the host's (p2-m08_h, Semin: the talk with Hasek waited 7.3 s). The
    /// joiner's game already treats the host this way (busy = a scene's content). The listen begins when his game has released it.</summary>
    public const long TailMs = 20_000;

    public static bool TailOnly(ushort flags, long contentEndedAgoMs) =>
        (flags & Protocol.LeashFlagInWorld) != 0 &&
        (flags & (Protocol.LeashFlagLoading | Protocol.LeashFlagMenu | Protocol.LeashFlagTravelling)) == 0 &&
        (flags & Protocol.LeashFlagCutscene) != 0 && contentEndedAgoMs >= 0 && contentEndedAgoMs <= TailMs;

    /// <summary>w232_scene_tail (p2-m08_j3): the joiner still plays his copy of the scene whose content has just ended on the host
    /// (his copy runs up to a few seconds behind): the host's story conversation starts; he joins it as a listener when his copy ends.</summary>
    public const long SameSceneBehindMs = 3_000;

    /// <summary>w232_talk_near (p2-m08_h4): this player's own scene or fader ended at most 3 s ago -- the story has just moved him (124 m at
    /// Semin) and the follow places his partner beside him; the partner's distance read then is from before the move. A story
    /// conversation starts at once; the partner joins it as a listener when he is placed.</summary>
    public const long JustMovedMs = 3_000;

    public static bool JustMovedByStory(bool known, bool busy, bool selfBusy, long ownSceneEndedAgoMs) =>
        known && !busy && !selfBusy && ownSceneEndedAgoMs >= 0 && ownSceneEndedAgoMs <= JustMovedMs;

    /// <summary>WO-232 Phase 4 item 1 (hf1), with WO-231's w231_step_once: the host refused the joiner's replay of a step already taken in
    /// his world, but the joiner's own game had run the step's out-port already and its leftovers follow there -- the step's card and a
    /// forced conversation of the same quest module (Klara's dialog_o_rane after the healing). That conversation is no story talk of the
    /// two players: the host had it in his own world. It starts at once on the joiner's game and the host is not brought to it (hf1: he was
    /// brought 17.9 m). True when the story conversation is in the refused step's module (its path less the dialogue's two last parts)
    /// and the refusal came at most <see cref="StepLeftoverMs"/> ago.</summary>
    public const long StepLeftoverMs = 60_000;

    public static string QuestModule(string path)
    {
        int b = path.LastIndexOf('.');
        if (b <= 0) return "";
        int a = path.LastIndexOf('.', b - 1);
        return a <= 0 ? "" : path[..a];
    }

    public static bool LeftoverOfRefusedStep(string storyPath, string refusedPath, long refusedAgoMs) =>
        refusedAgoMs >= 0 && refusedAgoMs <= StepLeftoverMs && QuestModule(storyPath) is { Length: > 0 } m
        && string.Equals(m, QuestModule(refusedPath), StringComparison.Ordinal);

    public static bool SameSceneBehind(ushort flags, bool sameScene, long hostContentEndedAgoMs) =>
        sameScene && TailOnly(flags, 0) && hostContentEndedAgoMs >= 0 && hostContentEndedAgoMs <= SameSceneBehindMs;

    /// <summary>w232_clock_stands (p2-m09_h): the host's game held its clock at one value (the quest's start of "For Victory!", 94 readings
    /// over 20 minutes) while its agent kept telling the joiner "running at 15": the joiner's clock ran on and was pulled back once a
    /// minute (up to 12 game minutes apart at a hand-off). The host's clock stands when its readings, fresh, have not moved for
    /// <see cref="StandMs"/>; it tells the ratio 0, and the joiner's clock stands at the host's value.</summary>
    public const long StandMs = 20_000, StandPollFreshMs = 30_000;

    /// <summary>w232_clock_stands: a standing joiner's clock is set to the host's when the two are further apart than this (game s).</summary>
    public const double StandSetS = 20;

    public static bool ClockStands(long sameForMs, long lastPollAgoMs) => sameForMs >= StandMs && lastPollAgoMs >= 0 && lastPollAgoMs <= StandPollFreshMs;

    public static bool StandSet(double errGameS) => System.Math.Abs(errGameS) > StandSetS;

    /// <summary>w232_quest_step: a live host change (old -> new) is not applied on a copy already on new, when its port steps.</summary>
    public static bool StepAlreadyThere(string port, int hostOld, int hostNew, int here) => IsStepPort(port) && hostOld != hostNew && here == hostNew;

    /// <summary>w232_quest_step: how long this copy's own move of a State keeps a host step off it.</summary>
    public const long OwnStepMs = 30_000;

    /// <summary>w232_quest_step: a live host step is not replayed -- the copy is on the host's new value, or its own world moved it off the
    /// host's start in the last <see cref="OwnStepMs"/> (p2-m08_h2: "Exec 3->4" reached a copy its own world had put on 5: 5->6).</summary>
    public static bool StepNotReplayed(string port, int hostOld, int hostNew, int here, long ownStepAgoMs) =>
        IsStepPort(port) && hostOld != hostNew && (here == hostNew || (here != hostOld && ownStepAgoMs >= 0 && ownStepAgoMs <= OwnStepMs));

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    public static uint NativeBits(Func<string, bool> on) =>
        (on("w232_duel_fast") ? NativeDuelFast : 0) | (on("w232_duel_reach") ? NativeDuelReach : 0) | (on("w232_duel_weapon") ? NativeDuelWeapon : 0) |
        (on("w232_duel_clinch_idle") ? NativeDuelClinchGap : 0) | (on("w232_duel_half") ? NativeDuelHalf : 0) | (on("w232_null_target") ? NativeNullTarget : 0) |
        (on("w232_dice_npc") ? NativeDiceNpc : 0) | (on("w232_duel_cue") ? NativeDuelCue : 0);
}
