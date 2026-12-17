// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233 Phase 3: duels that hold -- the switches, the end reason "quiet", the game's own unlock lines.</summary>
public class W233DuelTests
{
    [Fact]
    public void The_fighting_word_goes_both_ways_and_an_old_verb_list_is_unchanged()
    {
        // p3-d1 g02/g03: the joiner's game ended the duel "quiet" while the host fought -- each game now tells the other it fights
        Assert.Contains(Wo226DuelWire.Act, Wo226DuelWire.Verbs);
        string t = Wo226DuelWire.Text(Wo226DuelWire.Act, 5589181);
        Assert.Equal("v1|act|5589181||", t);
        Assert.True(Wo226DuelWire.TryParse(t, out var m));
        Assert.Equal(Wo226DuelWire.Act, m.Verb);
        Assert.Equal(5589181u, m.Id);
        Assert.False(Wo226DuelWire.TryParse("v1|acting|1||", out _));
        foreach (string v in new[] { "ask", "ans", "go", "down", "yield", "stop", "end", "cfg", "sw", "vd", "cno" }) Assert.Contains(v, Wo226DuelWire.Verbs);
    }

    [Fact]
    public void The_duel_switches_ship_on_and_ride_the_native_word()
    {
        foreach (var n in new[] { "w233_duel_quiet", "w233_duel_lock", "w233_duel_ease", "w233_duel_ledger" })
        {
            Assert.Contains(n, W233Switch.Names);
            Assert.True(W233Switch.Default(n));
        }
        uint all = W233Switch.NativeBits(_ => true);
        uint want = W233Switch.NativeStoryHost | W233Switch.NativeStoryReward | W233Switch.NativeProfileFast | W233Switch.NativeHostFF
            | W233Switch.NativeDuelLock | W233Switch.NativeDuelEase | W233Switch.NativeDuelLedger;
        Assert.Equal(want, all);
        Assert.Equal(7, System.Numerics.BitOperations.PopCount(all));   // no two WO-233 switches share a bit
        Assert.Equal(0u, W233Switch.NativeBits(_ => false));
        Assert.Equal(W233Switch.NativeDuelLock, W233Switch.NativeBits(n => n == "w233_duel_lock"));
        // the bits are free in WO-228's word (bits 0-11 and 16-30 are taken there)
        foreach (uint b in new[] { W233Switch.NativeDuelLock, W233Switch.NativeDuelEase, W233Switch.NativeDuelLedger })
            Assert.True(b is (1u << 12) or (1u << 13) or (1u << 14));
        // the twin turns them off one by one
        Assert.True(W233Switch.TwinOff("w233_duel_lock,w233_duel_quiet", "w233_duel_quiet"));
        Assert.False(W233Switch.TwinOff("w233_duel_lock", "w233_duel_quiet"));
    }

    [Fact]
    public void Nobody_is_fighting_is_an_end_without_a_loser()
    {
        Assert.Contains(Wo226DuelWire.Quiet, Wo226DuelWire.Reasons);
        Assert.False(Wo226DuelWire.HasLoser(Wo226DuelWire.Quiet));
        Assert.True(Wo226DuelWire.HasLoser(Wo226DuelWire.Knockout));
    }

    [Fact]
    public void The_games_own_unlock_lines_name_their_break()
    {
        Assert.Equal("no-weapon-no-enemy", Wo233Rules.DuelBreakKind("<12:03:04> Player: Combat player controller requested end of combat due no weapon or no enemy."));
        Assert.Equal("obstacles", Wo233Rules.DuelBreakKind("Player: Unlocking from opponent due to obstacles"));
        Assert.Null(Wo233Rules.DuelBreakKind("Player: Combat player controller requested end of combat due unlocking."));
        Assert.Null(Wo233Rules.DuelBreakKind("[Warning] utokNaNebakov_valley_obstacleDagger_1 layer"));
        Assert.Null(Wo233Rules.DuelBreakKind(""));
        Assert.Null(Wo233Rules.DuelBreakKind(null));
    }
}
