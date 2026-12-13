// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;

namespace KcdMp.Client;

/// <summary>
/// WO-231 Phase 5.A (switch w231_npc_defence): the pure rules of "a host NPC's block shows on its copy". The host's engine judges every blow
/// of its own player on a host NPC (blocked / perfect block); that verdict -- not an action the capture hook sees: the field's 27 blocked
/// and perfect-block blows all had next=none -- goes to the joiner as an NpcHit row whose Row is empty and whose flags say what happened.
/// No new message: the kind, the relay allow-list, the stale gate and the version are NpcHit's. A joiner without this code drops it as an
/// unknown (empty) row. The native half is native/KCDMP/blow_ledger.cpp (emit_defence); the bits below are blow_ledger.h's kDef*.
/// A riposte after a perfect block is the NPC's own master strike: the capture already sends it as NpcAttack (WO-163 A2), nothing added.
/// </summary>
public static class Wo231DefenceRules
{
    /// <summary>The NPC blocked the blow.</summary>
    public const byte FlagBlocked = 0x02;
    /// <summary>The NPC perfectly blocked the blow (wins over FlagBlocked if both are set).</summary>
    public const byte FlagPerfect = 0x04;
    /// <summary>Bits 3-5: the blow's attack zone + 1 (0 = not known).</summary>
    public const int ZoneShift = 3;
    public const byte ZoneMask = 0x38;
    public const byte KindMask = FlagBlocked | FlagPerfect;

    /// <summary>An NpcHit frame's flags say "defence" (any kind bit). Ordinary NpcHit rows go out with flags 0.</summary>
    public static bool IsDefence(byte flags) => (flags & KindMask) != 0;

    /// <summary>The wire flags for a native frame's flags: only the defence bits survive.</summary>
    public static byte WireFlags(byte nativeFlags) => (byte)(nativeFlags & (KindMask | ZoneMask));

    /// <summary>An NpcHit payload (RowEvent: ms 4, flags 1, row 16, name) that says defence.</summary>
    public static bool IsDefencePayload(ReadOnlySpan<byte> payload) => payload.Length > 4 && IsDefence(payload[4]);

    /// <summary>The verdict the flags name; None when they name none.</summary>
    public static HitVerdict Verdict(byte flags) =>
        (flags & FlagPerfect) != 0 ? HitVerdict.PerfectBlock : (flags & FlagBlocked) != 0 ? HitVerdict.Blocked : HitVerdict.None;

    /// <summary>The blow's zone (0-5), -1 when not known.</summary>
    public static int Zone(byte flags) => ((flags & ZoneMask) >> ZoneShift) - 1;

    public static byte Pack(HitVerdict v, int zone) =>
        (byte)((v == HitVerdict.PerfectBlock ? FlagPerfect : v == HitVerdict.Blocked ? FlagBlocked : 0)
               | ((zone is >= 0 and <= 6 ? zone + 1 : 0) << ZoneShift));

    /// <summary>The block row's action type the copy plays: 14 for a perfect block, 6 for a block; -1 when the flags name neither.</summary>
    public static int ActionFor(byte flags) => Verdict(flags) switch
    {
        HitVerdict.PerfectBlock => ActionRowCatalog.ActionPerfectBlock,
        HitVerdict.Blocked => ActionRowCatalog.ActionBlock,
        _ => -1,
    };

    /// <summary>Why a host will not send the row (null = send). Order = the order the log names them.</summary>
    public static string? WhyNotOut(bool on, bool npcRows, bool authority, bool syncedName) =>
        !on ? "switch-off" : !npcRows ? "npc-rows-off" : !authority ? "not-the-authority" : !syncedName ? "not-a-synced-name" : null;
}
