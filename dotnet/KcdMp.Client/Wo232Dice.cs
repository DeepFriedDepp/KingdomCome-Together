// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;
using KcdMp.Wire;

namespace KcdMp.Client;

/// <summary>WO-232 3.A (w232_dice_npc): the joiner's game of dice against an NPC -- the words between the two agents, pure.</summary>
public static class W232DiceRules
{
    /// <summary>The QuestAsk kind (joiner -> host: "ask|npc", "result|npc|delta") and the QuestHost kind (host -> joiner: "order|npc",
    /// "refused|npc|why"). Kinds 1-10 of both are taken (WO-137, WO-200, WO-221, WO-231).</summary>
    public const byte Kind = 11;

    /// <summary>The largest stake a game of the game's own tables moves (the highest game level's bet, the emperor's, is 300 groschen:
    /// ScriptParams dice_gameLevelBetSize_*; badges are not money). A result past it is not settled.</summary>
    public const double MaxDelta = 2000.0;

    public static string AskText(string npc) => "ask|" + npc;
    public static string ResultText(string npc, double delta) => FormattableString.Invariant($"result|{npc}|{delta:0.##}");
    public static string OrderText(string npc) => "order|" + npc;
    /// <summary>The joiner's "Play dice" at a town table whose seated player is this copy (dkz1): the host holds its NPC for him and
    /// gives the order before any dialogue, so the copy can take its seat's own requests and the table can ask it to play.</summary>
    public static string TableText(string npc) => "table|" + npc;
    public static string RefusedText(string npc, string why) => $"refused|{npc}|{why}";

    /// <summary>"ask|npc", "order|npc", "refused|npc|why", "result|npc|delta" -> its parts; false on anything else.</summary>
    public static bool TryParse(string? text, out string verb, out string npc, out string rest)
    {
        verb = npc = rest = "";
        if (string.IsNullOrEmpty(text)) return false;
        var p = text.Split('|', 3);
        if (p.Length < 2 || !Wo137Text.IsNpc(p[1])) return false;
        verb = p[0]; npc = p[1]; rest = p.Length > 2 ? p[2] : "";
        return verb switch
        {
            "ask" or "order" or "table" => p.Length == 2,
            "refused" => p.Length == 3 && rest.Length is > 0 and <= 80,
            "result" => p.Length == 3 && double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && Math.Abs(d) <= MaxDelta,
            _ => false,
        };
    }

    /// <summary>The host's word on a joiner's ask: null = the order is given; else why not. The host's real NPC must be held for that
    /// joiner's own conversation (WO-137's talk hold: the NPC sits at its table in this world while the joiner plays it there).</summary>
    /// <summary>The host's word on a joiner's "Play dice" at a town table: null = it holds its NPC for him and gives the order.</summary>
    public static string? TableRefusal(bool switchOn, bool heldForAnother) =>
        !switchOn ? "w232_dice_npc is off on the host" : heldForAnother ? "the host's NPC is in another conversation" : null;

    /// <summary>How long the host keeps a joiner's conversation hold before its safety lets the NPC go: 5 minutes for a talk; 30 for a talk that
    /// became a game of dice under the host's order (dkzw1, dkcb, dkcd: a game runs 5-6 minutes, and the 5-minute safety freed the host's
    /// NPC 10 s before the joiner's game ended). The talk's end releases it at once either way.</summary>
    public static TimeSpan HoldLimit(bool diceGame) => TimeSpan.FromMinutes(diceGame ? 30 : 5);

    public static string? Refusal(bool switchOn, bool heldForThatJoiner) =>
        !switchOn ? "w232_dice_npc is off on the host" : !heldForThatJoiner ? "the host's NPC is not held for this joiner's conversation" : null;

    /// <summary>The stake as the joiner's purse moved over the game: what the host's NPC pays (positive: the joiner won) or takes.
    /// Null when nothing is to be settled (no change, unknown, or past the largest stake).</summary>
    public static double? Settle(double? before, double? after)
    {
        if (before is not double b || after is not double a) return null;
        double d = Math.Round(a - b, 2);
        return Math.Abs(d) < 0.01 || Math.Abs(d) > MaxDelta ? null : d;
    }
}
