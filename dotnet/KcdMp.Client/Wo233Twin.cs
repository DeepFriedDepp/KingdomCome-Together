// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

/// <summary>WO-233 Phase 4 D (mp_w233_twin_anim): the speakers' posture for a listener.
/// The 0.67.0 field (the host's torture conversation, the joiner listening, 20:30:49-20:33): the host's game showed each speaker as his
/// dialogue twin, whose whole body played the conversation's own animations ("ADLG_Listen", "ADLG_PliersClamp_Twist", ...; 274 changes in
/// about ten minutes over three twins, one every 2-6 s), while the joiner's copies of the same people stood in their idle the whole time:
/// the pose rows carried only a place and a heading. The starter's DLL now reads the twin's whole-body fragment into the row; the
/// listener's copy plays it as an order of the host's (the WO-143 one-shot), and is let go when the conversation ends for him.</summary>
public static class Wo233TwinRules
{
    /// <summary>The conversation's own animations: only these are played on a listener's copy (the twin's idle between them is not).</summary>
    public const string DialogPrefix = "ADLG_";

    /// <summary>A play's text: the twin's conversation fragment, and after a '+' its role's mood (WO-233 Phase 4 D) -- "ADLG_Listen" or
    /// "ADLG_Listen+tortureVictim".</summary>
    public static bool PlayOk(string? play)
    {
        if (play is null) return false;
        int p = play.IndexOf('+');
        string frag = p < 0 ? play : play[..p];
        return frag.StartsWith(DialogPrefix, StringComparison.Ordinal) && Wo228Rules.FragOk(frag) && (p < 0 || Wo228Rules.MoodOk(play[(p + 1)..]));
    }

    /// <summary>A play's fragment and tags for the DLL's one-shot (the mood is a fragment tag of the game's gesture database).</summary>
    public static (string Frag, string Tags) Split(string play)
    {
        int p = play.IndexOf('+');
        return p < 0 ? (play, "") : (play[..p], play[(p + 1)..]);
    }

    /// <summary>A play (Frag set) or a let-go (Frag empty) of one copy.</summary>
    public readonly record struct Step(string Name, string Frag);

    /// <summary>What the listener does with one frame of rows: a speaker whose twin plays a conversation animation other than the one last
    /// played on his copy gets it; a speaker played before whose twin no longer plays one, or who is no longer listed, is let go.
    /// Nothing is played when the switch is off or this game is not the joiner's (the host's people are no copies: its own game plays
    /// them), and everything played is let go then. The starter's own player ("Dude") is his figure here, never played.</summary>
    public static List<Step> Plan(IReadOnlyDictionary<string, string> played, IEnumerable<(string Name, string Frag)> rows, bool on, bool joiner)
    {
        var steps = new List<Step>();
        var want = new Dictionary<string, string>(StringComparer.Ordinal);
        if (on && joiner)
            foreach (var (name, frag) in rows)
            {
                if (string.IsNullOrEmpty(name) || name == "Dude" || name.StartsWith("kcd2mp_", StringComparison.Ordinal) || want.ContainsKey(name)) continue;
                want[name] = PlayOk(frag) ? frag! : "";
            }
        foreach (var (name, frag) in want)
            if (frag.Length > 0 && (!played.TryGetValue(name, out var was) || was != frag)) steps.Add(new Step(name, frag));
        foreach (var name in played.Keys)
            if (!want.TryGetValue(name, out var f) || f.Length == 0) steps.Add(new Step(name, ""));
        return steps;
    }
}
