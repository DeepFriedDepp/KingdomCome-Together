// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;
using KcdMp.Wire;

namespace KcdMp.Client;

/// <summary>WO-231 Phase 1 (mp_w231_story_talk): the pure rules -- is the partner beside the talker, when the talker stops waiting,
/// the scene bus's two letters.</summary>
public static partial class Wo231Rules
{
    /// <summary>"Beside": the partner within this of the talker (3-D), as WO-229's placer leaves him (1.5 m).</summary>
    public const float BesideM = 5f;
    /// <summary>Once the partner is out of his travel, fader, load or menu, he is placed within this; past it the conversation starts
    /// without him (counted: the bar's "late join").</summary>
    public const long GiveUpAfterFreeMs = 5000;
    /// <summary>A partner position older than this is not known.</summary>
    public const long PosStaleMs = 3000;

    /// <summary>The DLL's word: the partner is ready (beside, in the world) -- or there is no partner to wait for.</summary>
    public static bool Ready(bool partnerKnown, bool partnerBusy, bool selfBusy, float dist) =>
        !partnerKnown || (!partnerBusy && !selfBusy && dist <= BesideM);

    /// <summary>The host's reading of a joiner's state flags: he cannot be brought now (out of the world, a load, a menu, his own run
    /// of the travel, a scene of his own).</summary>
    public static bool JoinerBusy(ushort flags) =>
        (flags & Protocol.LeashFlagInWorld) == 0 ||
        (flags & (Protocol.LeashFlagLoading | Protocol.LeashFlagMenu | Protocol.LeashFlagTravelling | Protocol.LeashFlagCutscene)) != 0;

    /// <summary>The talker stops waiting: the partner has been free for <see cref="GiveUpAfterFreeMs"/> since the wait began (or since
    /// he became free) and is still not beside.</summary>
    public static bool GiveUp(long waitSinceMs, long partnerFreeSinceMs, long nowMs) =>
        waitSinceMs > 0 && partnerFreeSinceMs > 0 && nowMs - Math.Max(waitSinceMs, partnerFreeSinceMs) >= GiveUpAfterFreeMs;

    /// <summary>The bus letter 'Y' (free: WO-179 has E K L R S T W, WO-194 A C G J P Q X Z, WO-228 H): "Y w x y z" = the talker's story conversation waits for you at (x, y, z); "Y g" = it started.</summary>
    public static bool IsTalkOp(string? text) => text is { Length: >= 3 } t && t[0] == 'Y' && t[1] == ' ';

    public static string WaitOp(float x, float y, float z) => FormattableString.Invariant($"Y w {x:F1} {y:F1} {z:F1}");
    public const string GoOp = "Y g";

    public static bool TryParseWait(string text, out float x, out float y, out float z)
    {
        x = y = z = 0;
        var p = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return p.Length == 5 && p[0] == "Y" && p[1] == "w" &&
               float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x) &&
               float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out y) &&
               float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out z);
    }

    /// <summary>A scene follow (W228-FOLLOW) for a scene whose content ended this long before its "over" is not one: the travel the
    /// field's follow answered had ended 90 s before (its positioning took 87 s on the host) and moved a talker out of his conversation.</summary>
    public const long FollowStaleMs = 15_000;
}
