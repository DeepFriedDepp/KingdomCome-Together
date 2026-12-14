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
    /// partner's figure on the winner's screen plays the loser's half, the game's own row (WO-197 did it for copies).</summary>
    public static readonly string[] Names = ["w232_duel_fast", "w232_duel_reach", "w232_duel_weapon", "w232_duel_clinch_idle", "w232_duel_half"];

    /// <summary>The DLL's bits: they ride in WO-228's native word (wo228.h kBitW232*), bits 22-26.</summary>
    public const uint NativeDuelFast = 1u << 22, NativeDuelReach = 1u << 23, NativeDuelWeapon = 1u << 24, NativeDuelClinchGap = 1u << 25,
        NativeDuelHalf = 1u << 26;

    public static readonly HashSet<string> DefaultOff = [];

    public static bool Default(string name) => !DefaultOff.Contains(name);

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    public static uint NativeBits(Func<string, bool> on) =>
        (on("w232_duel_fast") ? NativeDuelFast : 0) | (on("w232_duel_reach") ? NativeDuelReach : 0) | (on("w232_duel_weapon") ? NativeDuelWeapon : 0) |
        (on("w232_duel_clinch_idle") ? NativeDuelClinchGap : 0) | (on("w232_duel_half") ? NativeDuelHalf : 0);
}
