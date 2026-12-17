// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233 Phase 4 D (w233_twin_anim): the listener's copies play the starter's dialogue twins' animations. The names are the
/// 0.67.0 field's torture conversation's (the host's twins' own fragments in its anim trace).</summary>
public class W233TwinAnimTests
{
    private static Dictionary<string, string> Played(params (string, string)[] p) => p.ToDictionary(x => x.Item1, x => x.Item2);
    private static Wo233TwinRules.Step[] S(params (string, string)[] x) => x.Select(t => new Wo233TwinRules.Step(t.Item1, t.Item2)).ToArray();

    [Fact]
    public void A_new_conversation_animation_is_played_once_and_a_changed_one_again()
    {
        var rows = new[] { ("tkop_ptacek", "ADLG_Listen"), ("ttro_zajatec", "ADLG_Confusion"), ("Dude", "ADLG_Torturer_In") };
        var s = Wo233TwinRules.Plan(Played(), rows, on: true, joiner: true);
        Assert.Equal(S(("tkop_ptacek", "ADLG_Listen"), ("ttro_zajatec", "ADLG_Confusion")), (s).ToArray());   // the starter's own player is his figure: never
        Assert.Empty(Wo233TwinRules.Plan(Played(("tkop_ptacek", "ADLG_Listen"), ("ttro_zajatec", "ADLG_Confusion")), rows, true, true));   // the same: nothing
        var s2 = Wo233TwinRules.Plan(Played(("tkop_ptacek", "ADLG_Listen"), ("ttro_zajatec", "ADLG_Confusion")),
                                     new[] { ("tkop_ptacek", "ADLG_PliersClamp_Twist"), ("ttro_zajatec", "ADLG_Confusion") }, true, true);
        Assert.Equal(S(("tkop_ptacek", "ADLG_PliersClamp_Twist")), (s2).ToArray());
    }

    [Fact]
    public void The_roles_mood_goes_with_the_play_as_its_tag()   // p4-tl2: the host's prisoner hangs in chains under "tortureVictim"
    {
        var rows = new[] { ("ttro_zajatec", "ADLG_Listen+tortureVictim"), ("tkop_ptacek", "ADLG_Listen") };
        var s = Wo233TwinRules.Plan(Played(("ttro_zajatec", "ADLG_Listen")), rows, true, true);
        Assert.Equal(S(("ttro_zajatec", "ADLG_Listen+tortureVictim"), ("tkop_ptacek", "ADLG_Listen")), s.ToArray());   // a new mood is a new play
        Assert.Equal(("ADLG_Listen", "tortureVictim"), Wo233TwinRules.Split("ADLG_Listen+tortureVictim"));
        Assert.Equal(("ADLG_Listen", ""), Wo233TwinRules.Split("ADLG_Listen"));
        Assert.True(Wo233TwinRules.PlayOk("ADLG_Confusion+tortureVictim"));
        Assert.False(Wo233TwinRules.PlayOk("ADLG_Listen+neutral"));
        Assert.False(Wo233TwinRules.PlayOk("ADLG_Listen+a+b"));
        Assert.False(Wo233TwinRules.PlayOk("MotionIdle+tortureVictim"));
        Assert.False(Wo233TwinRules.PlayOk(null));
    }

    [Fact]
    public void A_speaker_whose_twin_stops_or_who_leaves_the_rows_is_let_go()
    {
        var played = Played(("tkop_ptacek", "ADLG_Listen"), ("ttro_zajatec", "ADLG_Confusion"));
        var s = Wo233TwinRules.Plan(played, new[] { ("tkop_ptacek", "MotionIdle"), ("ttro_zajatec", "") }, true, true);
        Assert.Equal(S(("tkop_ptacek", ""), ("ttro_zajatec", "")), (s).ToArray());
        Assert.Equal(S(("ttro_zajatec", "")), (Wo233TwinRules.Plan(played, new[] { ("tkop_ptacek", "ADLG_Listen") }, true, true)).ToArray());
        Assert.Equal(2, Wo233TwinRules.Plan(played, [], true, true).Count(x => x.Frag == ""));   // the conversation over: all let go
    }

    [Fact]
    public void The_twin_never_plays_with_the_switch_off_or_on_the_host()
    {
        var rows = new[] { ("tkop_ptacek", "ADLG_Listen") };
        Assert.Empty(Wo233TwinRules.Plan(Played(), rows, on: false, joiner: true));   // the twin: the copies stand as 0.67.0
        Assert.Empty(Wo233TwinRules.Plan(Played(), rows, on: true, joiner: false));   // the host's people are its own game's
        Assert.Equal(S(("tkop_ptacek", "")), (Wo233TwinRules.Plan(Played(("tkop_ptacek", "ADLG_Listen")), rows, on: false, joiner: true)).ToArray());   // switched off: let go
    }

    [Fact]
    public void Only_plain_conversation_fragments_of_copies_are_played()
    {
        var rows = new[] { ("kcd2mp_1", "ADLG_Listen"), ("a", "ADLG_x\")"), ("b", "Guest_DrinkWine"), ("c", "ADLG_Speak"), ("c", "ADLG_Laugh") };
        Assert.Equal(S(("c", "ADLG_Speak")), (Wo233TwinRules.Plan(Played(), rows, true, true)).ToArray());   // the first row of a name counts
        Assert.True(Wo228Rules.FragOk("ADLG_TorturerPliers_Out"));
        Assert.False(Wo228Rules.FragOk(new string('A', 48)));
    }

    [Fact]
    public void The_twin_anim_switch_is_on_by_default_and_agent_only()
    {
        Assert.Contains("w233_twin_anim", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_twin_anim"));
        Assert.Equal(0u, W233Switch.NativeBits(n => n == "w233_twin_anim"));
        Assert.True(W233Switch.TwinOff("w233_twin_anim", "w233_twin_anim"));
    }
}
