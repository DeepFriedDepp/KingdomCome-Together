// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

/// <summary>WO-215 (docs/WO-215-findings.md): the agent's pure rules. KcdMp.Client.Tests/Wo215Tests.cs checks them.</summary>
public static class Wo215Rules
{
    /// <summary>D.1/E: the engine's own line for a body whose combat actor it could not set up ("[Error] Combat actor init failed for actor 'X'").</summary>
    public const string GhostMarker = "Combat actor init failed for actor '";

    /// <summary>The actor named in a <see cref="GhostMarker"/> line, or null.</summary>
    public static string? GhostActor(string? line)
    {
        if (line is null) return null;
        int i = line.IndexOf(GhostMarker, StringComparison.Ordinal);
        if (i < 0) return null;
        int s = i + GhostMarker.Length, e = line.IndexOf('\'', s);
        if (e <= s || e - s > 63) return null;
        string n = line[s..e];
        foreach (char c in n) if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.')) return null;
        return n;
    }

    /// <summary>A ghost is told to the mod at most this often per body (the field: 1,606 lines for one Cuman).</summary>
    public const int GhostTellEveryMs = 5_000;
}
