// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo232SwitchTests
{
    [Fact] public void Every_switch_ships_on() => Assert.All(W232Switch.Names, n => Assert.True(W232Switch.Default(n)));

    [Fact] public void Native_bits_follow_the_switches()
    {
        Assert.Equal(W232Switch.NativeDuelFast | W232Switch.NativeDuelReach | W232Switch.NativeDuelWeapon | W232Switch.NativeDuelClinchGap | W232Switch.NativeNullTarget |
                     W232Switch.NativeDuelHalf | W232Switch.NativeDiceNpc | W232Switch.NativeDuelCue, W232Switch.NativeBits(_ => true));
        Assert.Equal(0u, W232Switch.NativeBits(_ => false));
        Assert.Equal(W232Switch.NativeDuelReach, W232Switch.NativeBits(n => n == "w232_duel_reach"));
    }

    [Fact] public void Native_bits_are_22_to_27() =>
        Assert.Equal(new uint[] { 1u << 22, 1u << 23, 1u << 24, 1u << 25, 1u << 26, 1u << 27 },
                     new[] { W232Switch.NativeDuelFast, W232Switch.NativeDuelReach, W232Switch.NativeDuelWeapon, W232Switch.NativeDuelClinchGap,
                             W232Switch.NativeDuelHalf, W232Switch.NativeDiceNpc });

    [Fact] public void Quest_step_is_not_replayed_on_a_copy_already_there()
    {
        // p2-m08_h: the host's "tourToSemin Exec 3->4" reached a copy on 4 already: it went 4->5, one state ahead
        Assert.True(W232Switch.StepAlreadyThere("Exec", 3, 4, 4));
        Assert.False(W232Switch.StepAlreadyThere("Exec", 3, 4, 3));                // behind: the step is applied
        Assert.False(W232Switch.StepAlreadyThere("SetDone", 12, 11, 11));          // a Set to one value goes its own way
        Assert.False(W232Switch.StepAlreadyThere("Exec", 4, 4, 4));                // a host change that moved nothing
        Assert.False(W232Switch.StepAlreadyThere("", 3, 4, 4));
        Assert.True(W232Switch.StepNotReplayed("Exec", 3, 4, 5, 2_000));            // p2-m08_h2: its own world put it on 5
        Assert.False(W232Switch.StepNotReplayed("Exec", 3, 4, 5, -1));              // off the host's start, not by its own world: applied
        Assert.False(W232Switch.StepNotReplayed("Exec", 3, 4, 5, W232Switch.OwnStepMs + 1));
        Assert.False(W232Switch.StepNotReplayed("Exec", 3, 4, 3, 2_000));            // on the host's start: the step is replayed
        Assert.True(W232Switch.StepNotReplayed("Exec", 3, 4, 4, -1));
        Assert.False(W232Switch.StepNotReplayed("SetDone", 3, 4, 5, 2_000));
        Assert.True(W232Switch.IsStepPort("Exec"));
        Assert.False(W232Switch.IsStepPort("SetRidingToFieldsOutsideCastleWithChat"));
    }

    [Fact] public void A_scene_tail_does_not_keep_a_story_talk_back()
    {
        ushort tail = (ushort)(Protocol.LeashFlagInWorld | Protocol.LeashFlagCutscene);
        Assert.True(W232Switch.TailOnly(tail, 5_000));                    // p2-m08_h: content ended 0.7 s before the talk, released 7.8 s after
        Assert.False(W232Switch.TailOnly(tail, -1));                      // no end edge: the scene plays
        Assert.False(W232Switch.TailOnly(tail, W232Switch.TailMs + 1));   // an old end: another scene
        Assert.False(W232Switch.TailOnly((ushort)(tail | Protocol.LeashFlagLoading), 1_000));
        Assert.False(W232Switch.TailOnly((ushort)(tail | Protocol.LeashFlagTravelling), 1_000));
        Assert.False(W232Switch.TailOnly(Protocol.LeashFlagCutscene, 1_000));   // not in the world
        Assert.False(W232Switch.TailOnly(Protocol.LeashFlagInWorld, 1_000));    // no scene at all: nothing to free (JoinerBusy says free)
    }

    [Fact] public void The_partners_copy_of_the_same_scene_a_moment_behind_does_not_hold_a_story_talk()
    {
        ushort sc = (ushort)(Protocol.LeashFlagInWorld | Protocol.LeashFlagCutscene);
        Assert.True(W232Switch.SameSceneBehind(sc, true, 500));            // p2-m08_j3: his copy of the arrival ended 0.5 s after the host's
        Assert.False(W232Switch.SameSceneBehind(sc, false, 500));          // another scene of his: he is busy
        Assert.False(W232Switch.SameSceneBehind(sc, true, W232Switch.SameSceneBehindMs + 1));   // far behind: wait as before
        Assert.False(W232Switch.SameSceneBehind(sc, true, -1));
        Assert.False(W232Switch.SameSceneBehind((ushort)(sc | Protocol.LeashFlagLoading), true, 500));
    }

    [Fact] public void A_talk_right_after_the_story_moved_this_player_does_not_wait_for_the_old_distance()
    {
        Assert.True(W232Switch.JustMovedByStory(true, false, false, 300));     // p2-m08_h4: the fader moved the host 124 m, the talk 0.3 s later
        Assert.False(W232Switch.JustMovedByStory(true, true, false, 300));     // the partner is busy
        Assert.False(W232Switch.JustMovedByStory(true, false, true, 300));     // this player is in a scene
        Assert.False(W232Switch.JustMovedByStory(false, false, false, 300));   // no partner known
        Assert.False(W232Switch.JustMovedByStory(true, false, false, -1));     // no scene of his
        Assert.False(W232Switch.JustMovedByStory(true, false, false, W232Switch.JustMovedMs + 1));
    }

    [Fact] public void A_refused_steps_own_conversation_is_not_a_story_talk_of_both()
    {
        const string q = "Barbora.trosecko.nebakovPruzkum.na_nebakove.jindra_na_nebakove.raneni_a_devecka.pozvanka_na_prochazku.";
        string step = q + "devecka_klarka__prioritni_leceni.devecka_klarka__prioritni_leceni";
        string talk = q + "devecka_klara__dialog_o_rane.devecka_klara__dialog_o_ranenyc";
        Assert.Equal(q.TrimEnd('.'), W232Switch.QuestModule(step));
        Assert.True(W232Switch.LeftoverOfRefusedStep(talk, step, 4_000));          // hf1: the forced talk 4 s after the refusal
        Assert.False(W232Switch.LeftoverOfRefusedStep(talk, step, W232Switch.StepLeftoverMs + 1));
        Assert.False(W232Switch.LeftoverOfRefusedStep(talk, step, -1));
        Assert.False(W232Switch.LeftoverOfRefusedStep("Barbora.other.module.dlg.dlg", step, 4_000));
        Assert.False(W232Switch.LeftoverOfRefusedStep(talk, "", 4_000));
        Assert.Equal("", W232Switch.QuestModule("a.b"));
    }

    [Fact] public void A_free_partner_near_does_not_hold_a_story_talk()
    {
        Assert.True(W232Switch.NearEnough(true, false, false, 10.5f));    // p2-m08_h2: Hasek's talk, partner 10.5 m off
        Assert.False(W232Switch.NearEnough(true, false, false, W232Switch.NearM + 0.1f));
        Assert.False(W232Switch.NearEnough(true, true, false, 2f));        // busy: the wait and the bring stay
        Assert.False(W232Switch.NearEnough(true, false, true, 2f));
        Assert.False(W232Switch.NearEnough(false, false, false, 2f));      // no partner: WO-231's Ready answers that
    }

    [Fact] public void Twin_turns_off_named_or_all()
    {
        Assert.True(W232Switch.TwinOff("w232_duel_fast, w232_duel_reach", "w232_duel_reach"));
        Assert.True(W232Switch.TwinOff("all", "w232_duel_clinch_idle"));
        Assert.False(W232Switch.TwinOff("w232_duel_fast", "w232_duel_weapon"));
        Assert.False(W232Switch.TwinOff(null, "w232_duel_fast"));
        Assert.False(W232Switch.TwinOff("  ", "w232_duel_fast"));
    }
    [Fact]
    public void The_hosts_clock_stands_only_on_fresh_readings_that_have_not_moved_for_20_seconds()
    {
        Assert.True(W232Switch.ClockStands(25_000, 5_000));     // p2-m09_h: 94 readings of 1627206, every ~13 s
        Assert.False(W232Switch.ClockStands(13_000, 5_000));    // one reading apart: a running clock moves ~195 game s between readings
        Assert.False(W232Switch.ClockStands(120_000, 45_000));  // no fresh reading (a menu halts the mod's timers): not told as standing
        Assert.True(W232Switch.StandSet(169));                  // p2-m09_h: the joiner's clock stood 169 game s past the host's
        Assert.False(W232Switch.StandSet(-12));
        Assert.Contains("w232_clock_stands", W232Switch.Names);
        Assert.Contains("w232_video_own", W232Switch.Names);
        Assert.Contains("w232_null_target", W232Switch.Names);
        Assert.Contains("w232_duel_cue", W232Switch.Names);
        Assert.True(W232Switch.Default("w232_duel_cue"));
        Assert.Equal(1u << 29, W232Switch.NativeBits(n => n == "w232_duel_cue"));   // wo228.h kBitW232DuelCue
        Assert.Equal(1u << 28, W232Switch.NativeNullTarget);
    }
}
