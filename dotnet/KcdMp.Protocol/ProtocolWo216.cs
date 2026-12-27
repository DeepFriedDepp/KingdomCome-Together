// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Wire;

// ---------------------------------------------------------------------------
// WO-216 -- the rest of the body (docs/WO-216-findings.md): no brain runs on the joiner (B), one activity line from the host (C), outfits (D), riders on their horses (E), every pose through the one owner (F),
// fights the players are not in (G).
//
// Ops 162 and 163 and message types 0x84 / 0x85 are retired and never used again.
// ---------------------------------------------------------------------------

public static partial class Protocol
{
    /// <summary>The DLL's ops (native/KCDMP/wo216.h): 160 Config [bits:4][role:1] -> [bits:4], 161 Status -> text, 164 Brains -> text, 165 Exempt [on:1][secs:2][nameLen:1][name].</summary>
    public const byte Wo216OpConfig = 160, Wo216OpStatus = 161, Wo216OpBrains = 164, Wo216OpExempt = 165,
                      Wo216OpOutfitRead = 166, Wo216OpOutfitOf = 167;

    /// <summary>D: the host's NPC's worn items (ActivityExtra kind 7, one body a frame, an event): row = [nameLen][name][n:1] n x [class:16].</summary>
    public const byte ExtraKindOutfit = 7;
    public const int OutfitMaxItems = 40;

}

/// <summary>
/// WO-216's switches. Every one ships on (`mp_w216 &lt;name&gt; on|off` in the game's console); the bench's twin turns one off for a run
/// through <see cref="EnvVar"/> -- read by both agents and both DLLs (the rig's KCDMP_RIG_TEST_ENV reaches them all).
/// </summary>
public static class W216Switch
{
    public const string EnvVar = "KCDMP_TEST_W216_OFF";

    /// <summary>The native half's bits (wo216_rules.h), in order from <see cref="FirstBit"/>.</summary>
    public static readonly string[] NativeNames = ["no_brains", "activity_line", "outfits", "riders", "poses", "npc_fights"];
    private const int FirstBit = 1;   // bit 0x001 is retired

    /// <summary>Every switch: the native ones, then the agent's and the mod's own.</summary>
    public static readonly string[] Names = [.. NativeNames];

    public static bool TwinOff(string name) => TwinOff(Environment.GetEnvironmentVariable(EnvVar), name);

    public static bool TwinOff(string? env, string name) =>
        !string.IsNullOrWhiteSpace(env) && env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == name || x == "all");

    /// <summary>The native word for the switch states <paramref name="on"/> gives.</summary>
    public static uint NativeBits(Func<string, bool> on)
    {
        uint b = 0;
        for (int i = 0; i < NativeNames.Length; i++) if (on(NativeNames[i])) b |= 1u << (FirstBit + i);
        return b;
    }
}
