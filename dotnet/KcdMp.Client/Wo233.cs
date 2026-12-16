// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

/// <summary>WO-233's pure rules (docs/WO-233-findings.md).</summary>
public static class Wo233Rules
{
    // ---------------------------------------------------------------- w233_hide_calm (Phase 2 item 4)
    // The 0.67.0 field (host listening to the joiner's conversation 387, 20:24:14-18): the starter's list of bystanders out of the picture
    // went to the listener four times in 1.4 s -- the engine hides and shows the bodies it is still dressing after the scene, and the DLL's
    // walk gives the same names in another order -- and the listener's game hid and drew them again with each list.

    /// <summary>The shortest time between two changed lists sent to a listener.</summary>
    public const long HideCalmMs = 1_000;

    /// <summary>The list's names in one order (the DLL's walk order is no change).</summary>
    public static string SortedNames(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var n = text.Split(';', StringSplitOptions.RemoveEmptyEntries);
        Array.Sort(n, StringComparer.Ordinal);
        return string.Join(';', n.Distinct(StringComparer.Ordinal));
    }

    /// <summary>May a list go to the listeners now? A new conversation or new listeners: at once. A changed list: not sooner than
    /// <see cref="HideCalmMs"/> after the last one sent. The same list: every <paramref name="repeatMs"/> (the listener's game is asked
    /// again, as before).</summary>
    public static bool HideDue(bool newTalkOrListeners, bool changed, long sinceSentMs, long repeatMs = 2_000) =>
        newTalkOrListeners || (changed ? sinceSentMs >= HideCalmMs : sinceSentMs >= repeatMs);
}
