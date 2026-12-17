// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-226 (docs/WO-226-findings.md): the 0.65.6 field fixes, work at a prop, duels between the two players -- the switches.
namespace KcdMp.Wire;

public static partial class Protocol
{
    /// <summary>The DLL's ops (native/KCDMP/wo226.h): 248 Config [bits:4][role:1] -> [bits:4], 249 Status [page:1] -> text.</summary>
    public const byte Wo226OpConfig = 248, Wo226OpStatus = 249;
    /// <summary>Research (mp_w226_probe): [mode][npc name] -> the DLL's text (one copy woken, ordered and read by hand).</summary>
    public const byte Wo226OpProbe = 250;
    /// <summary>Phase 3, a duel between the two players (native/KCDMP/wo226_duel.cpp): [cmd:1] -> text. 1 start (the player's health
    /// and stamina are remembered, his floor is a knockout), 2 end and give both back, 3 end without giving back, 4 read.</summary>
    public const byte Wo226OpDuel = 251;
    public const byte Wo226DuelStart = 1, Wo226DuelEndRestore = 2, Wo226DuelEndPlain = 3, Wo226DuelRead = 4;
    /// <summary>[6][on:1][figure name]: the game's own sparring rule (the entity context its camp friendly fights set) on this player
    /// and the partner's figure while the duel runs -- no crime, no bystander, no hit reaction between the two.</summary>
    public const byte Wo226DuelSpar = 6;
    /// <summary>[7][on:1][figure name]: this player's combat actor takes the partner's figure as its opponent the engine's own way (so a
    /// combo's chain and a clinch can start); asked twice a second while the duel runs. on = 0 only reads.</summary>
    public const byte Wo226DuelLock = 7;
    /// <summary>[8][on:1]: on the host's game, the people within 45 m of the player do not mind his drawn weapon while the duel runs (the
    /// game's own per-NPC mark); asked every 5 s. on = 0 takes it off those it was written on (the duel's end does that too).</summary>
    public const byte Wo226DuelCalm = 8;
}

/// <summary>Phase 3: the duel's messages between the two games, on the WO-203 side channel (kind <see cref="Protocol.W203PlayerDuel"/>):
/// <c>v1|&lt;verb&gt;|&lt;duel id&gt;|&lt;a&gt;|&lt;b&gt;</c>. The host decides: a duel runs from its <c>go</c> to its <c>end</c>.</summary>
public static class Wo226DuelWire
{
    public const string Ask = "ask", Answer = "ans", Go = "go", Down = "down", Yield = "yield", Stop = "stop", End = "end", Cfg = "cfg",
                        Swing = "sw", Verdict = "vd",
                        ClinchNo = "cno",   // this game's engine would not start the clinch the partner's game started: his game ends its own
                        Act = "act";        // WO-233 (w233_duel_quiet): this player is fighting (in combat), at most every 3 s -- the partner's
                                            // "nobody is fighting" clock starts again (bench p3-d1: the joiner's game ended two duels the host fought)
    public static readonly string[] Verbs = [Ask, Answer, Go, Down, Yield, Stop, End, Cfg, Swing, Verdict, ClinchNo, Act];

    /// <summary>Why a duel ended. The first two have a loser; the rest cancel it with none.</summary>
    public const string Knockout = "knockout", Yielded = "yield", Apart = "apart", Fight = "fight", Scene = "scene", Talk = "talk",
                        Load = "load", Link = "link", Off = "off", Mounted = "mounted";
    /// <summary>WO-233 (w233_duel_quiet): nobody is fighting -- no blow either way and the player out of combat for 30 s.</summary>
    public const string Quiet = "quiet";
    public static readonly string[] Reasons = [Knockout, Yielded, Apart, Fight, Scene, Talk, Load, Link, Off, Mounted, Quiet];
    public static bool HasLoser(string reason) => reason is Knockout or Yielded;

    public const int AnswerSeconds = 15;
    public const float AskRangeM = 4f, LeaveRangeM = 30f;
    public const byte NoLoser = 255;

    public sealed record Msg(string Verb, uint Id, string A, string B);

    public static string Text(string verb, uint id, string a = "", string b = "") =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"v1|{verb}|{id}|{a}|{b}");

    private static bool Clean(string s) => s.Length <= 96 && s.All(c => c is >= ' ' and <= '~' and not '|' and not '"' and not '\\');

    public static bool TryParse(string? text, out Msg m)
    {
        m = new Msg("", 0, "", "");
        var f = (text ?? "").Split('|');
        if (f.Length != 5 || f[0] != "v1" || !Verbs.Contains(f[1]) || !Clean(f[3]) || !Clean(f[4])) return false;
        if (!uint.TryParse(f[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint id)) return false;
        m = new Msg(f[1], id, f[3], f[4]);
        return true;
    }
}

/// <summary>WO-226's switches: every one ships on, each a console switch (mp_&lt;name&gt; on|off, mp_w226_status lists them); the
/// bench's twin turns them off for one game (KCDMP_TEST_W226_OFF).</summary>
public static class W226Switch
{
    public const string EnvVar = "KCDMP_TEST_W226_OFF";

    /// <summary>The native word's bits (wo226.h), in order.</summary>
    public static readonly string[] NativeNames =
    [
        "w226_seat_object", "w226_order_dress", "w226_sched_quiet", "w226_fight_over", "w226_kill", "w226_work", "w226_pduel", "w226_camp",
        "w226_seat_work",
    ];

    /// <summary>The mod file's own (no native bit): field fix 6, debug flight is refused where it is asked for; field fix 9, a horse the
    /// host's game spawned stands in on the joiner.</summary>
    public static readonly string[] LuaNames = ["w226_fly", "w226_horses"];

    /// <summary>The agent's own: field fix 3 a host NPC's swing is watched (and its row played) only on a copy this player can see;
    /// field fix 7 the activity lane never waits inside one frame.</summary>
    public static readonly string[] AgentNames = ["w226_swing_sight", "w226_lane", "w226_pduel_lock", "w226_pduel_pb", "w226_pduel_clinch", "w226_pduel_calm"];

    public static readonly string[] Names = [.. NativeNames, .. LuaNames, .. AgentNames];

    public static readonly HashSet<string> DefaultOff = [];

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
