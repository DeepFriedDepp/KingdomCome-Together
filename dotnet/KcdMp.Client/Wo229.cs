// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;
using System.Text;

namespace KcdMp.Client;

/// <summary>WO-229's pure rules (docs/WO-229-findings.md), unit-tested in Wo229Tests.</summary>
public static class Wo229Rules
{
    /// <summary>Phase 1: the rings a placement tries around the point it was given, in this order: the ring the caller asked for, then
    /// 0.6 m and 1.2 m further out; 8 directions each, the first at the caller's own direction (east, as the DLL's ground search).</summary>
    public static readonly float[] RingSteps = [0f, 0.6f, 1.2f];

    public static List<(float X, float Y)> Candidates(float x, float y, float dist)
    {
        var l = new List<(float, float)>();
        foreach (float step in RingSteps)
        {
            float r = dist + step;
            for (int k = 0; k < 8; k++)
            {
                double a = Math.PI / 4 * k;
                l.Add(((float)(x + r * Math.Cos(a)), (float)(y + r * Math.Sin(a))));
            }
        }
        return l;
    }

    /// <summary>The script's argument: "z;x,y;x,y;..." (invariant, 2 decimals) -- 24 spots stay far below the console's ceiling.</summary>
    public static string CandidateArg(float z, IReadOnlyList<(float X, float Y)> c)
    {
        var sb = new StringBuilder(z.ToString("F2", CultureInfo.InvariantCulture));
        foreach (var (x, y) in c) sb.Append(';').Append(x.ToString("F2", CultureInfo.InvariantCulture)).Append(',').Append(y.ToString("F2", CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>The script's answer to a pick: space-separated "i=free" or "i=what+what" (1-based, in the candidates' order).
    /// Returns the free indices (0-based, in order) and the refused ones with what is there.</summary>
    public static (List<int> Free, List<(int I, string What)> Refused) ParsePick(string answer)
    {
        var free = new List<int>();
        var refused = new List<(int, string)>();
        foreach (var tok in (answer ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = tok.IndexOf('=');
            if (eq <= 0 || !int.TryParse(tok[..eq], NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) || i < 1) continue;
            string what = tok[(eq + 1)..];
            if (what == "free") free.Add(i - 1); else refused.Add((i - 1, what));
        }
        return (free, refused);
    }

    /// <summary>The script's answer to "is this player's body free where it stands": "free x y z" or "inside x y z what+what".</summary>
    public static bool TryParseHere(string answer, out bool inside, out float x, out float y, out float z, out string what)
    {
        inside = false; x = y = z = 0; what = "";
        var p = (answer ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length < 4 || p[0] is not ("free" or "inside")) return false;
        if (!float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
            || !float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
            || !float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return false;
        inside = p[0] == "inside";
        what = p.Length > 4 ? p[4] : "";
        return true;
    }

    /// <summary>The host's own spot is a candidate only once the host has stepped off it (1.2 m: a body's width and a margin).</summary>
    public static bool HostSpotFree(float spotX, float spotY, float hostX, float hostY) =>
        Math.Sqrt((spotX - hostX) * (spotX - hostX) + (spotY - hostY) * (spotY - hostY)) >= 1.2;

    /// <summary>The wait before the second look (Phase 1 item 3): layers that load with the placement's second are in by then.</summary>
    public const int LookAgainMs = 1000;

    /// <summary>
    /// Phase 2 (w229_henry_story): the live read shows only the story's outfit -- the record names an outfit override, the live
    /// money is 0 and the live inventory is a handful of kinds (an outfit), while the file has more. Returns the plain reason, or
    /// null when this is not that case (a real difference: still judged as one).
    /// </summary>
    public static string? StoryOutfit(WhsSave.PlayerSoul file, string live)
    {
        if (file.OutfitOverride is not string ovr) return null;
        string? money = null, items = null;
        foreach (var part in live.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("money=", StringComparison.Ordinal)) money = part[6..];
            else if (part.StartsWith("items=", StringComparison.Ordinal)) items = part[6..];
        }
        if (money is null || !double.TryParse(money, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double m) || m != 0) return null;
        var kinds = (items ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split(':')[0]).Distinct().Count();
        if (kinds > MaxOutfitKinds) return null;
        int fileKinds = file.Inventory.Select(i => i.Class).Distinct().Count();
        if (fileKinds <= kinds) return null;
        string name = ovr.Length > 90 ? ovr[^90..] : ovr;
        return $"the story's outfit override is on ({name}): the game shows its outfit ({kinds} kind(s), no money) and keeps this character's own {fileKinds} kind(s) of items and money under it -- the world's story, not a loss";
    }

    /// <summary>Phase 1: how long a look-again waits for the script's answer (a busy queue after a load or a scene).</summary>
    public const int LookAnswerMs = 8000;

    /// <summary>Phase 4 (mp_w229_dance_stand): a one-shot of the host's that is a dance (the feast's pair dance). The field: the dancer's
    /// copy on the joiner still sat in her chair and her half "never played" (the DLL keeps a copy's seat through a one-shot).</summary>
    public static bool DanceShot(string? fragment) => fragment is not null && fragment.StartsWith("Party_Dancing", StringComparison.Ordinal);

    /// <summary>The wait between the copy's leave of its seat and the dance's start (the stand-up's first frames).</summary>
    public const int DanceStandMs = 700;

    /// <summary>Phase 2 (w229_join_keep): a join that fails after its load is asked again this many times before the player chooses.</summary>
    public const int KeepRetries = 1;
    public const int KeepRetryDelayMs = 5000;
    /// <summary>The F11/F12 prompt's id (WO-140's prompt; its answer is routed to the kept session).</summary>
    public const uint KeepPromptId = 9229;

    public static string KeepRetryText(string message) => $"{message} Asking your host for the world once more...";

    public static string KeepQuestion(string message) =>
        $"{message} You stay here for now. F11: try joining again. F12: load your own save.";

    public static string HostAbortText(string partner, string reason) =>
        $"{(string.IsNullOrEmpty(partner) ? "Your partner" : partner)}'s join did not complete ({reason}). Your game goes on; they are asked again or choose.";

    /// <summary>Phase 4 (w229_menu_badge): a partner's pause state shows "[in menu]" only for the ESC menu or an Apse screen.</summary>
    public static bool BadgeIsMenu(byte state) => (state & (Wo138Codec.ReasonMenu | Wo138Codec.ReasonInventory)) != 0;

    /// <summary>An outfit is a few pieces of clothing: more live kinds than this is an inventory, not an outfit.</summary>
    public const int MaxOutfitKinds = 8;
}
