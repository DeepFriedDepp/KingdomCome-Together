// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Client;
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo231TalkTests
{
    [Fact]
    public void Ready_needs_the_partner_beside_and_free()
    {
        Assert.True(Wo231Rules.Ready(partnerKnown: false, partnerBusy: true, selfBusy: true, dist: 9999));   // no partner: nothing waits
        Assert.True(Wo231Rules.Ready(true, false, false, 1.5f));
        Assert.True(Wo231Rules.Ready(true, false, false, 5f));
        Assert.False(Wo231Rules.Ready(true, false, false, 5.1f));
        Assert.False(Wo231Rules.Ready(true, true, false, 1f));    // the field: the host still in the travel
        Assert.False(Wo231Rules.Ready(true, false, true, 1f));    // this game still in its own scene
    }

    [Fact]
    public void Joiner_busy_flags()
    {
        Assert.True(Wo231Rules.JoinerBusy(0));   // not in the host's world
        Assert.False(Wo231Rules.JoinerBusy(Protocol.LeashFlagInWorld));
        Assert.False(Wo231Rules.JoinerBusy(Protocol.LeashFlagInWorld | Protocol.LeashFlagDialogue | Protocol.LeashFlagMounted));
        Assert.True(Wo231Rules.JoinerBusy(Protocol.LeashFlagInWorld | Protocol.LeashFlagTravelling));
        Assert.True(Wo231Rules.JoinerBusy(Protocol.LeashFlagInWorld | Protocol.LeashFlagLoading));
        Assert.True(Wo231Rules.JoinerBusy(Protocol.LeashFlagInWorld | Protocol.LeashFlagMenu));
        Assert.True(Wo231Rules.JoinerBusy(Protocol.LeashFlagInWorld | Protocol.LeashFlagCutscene));
    }

    [Fact]
    public void Give_up_five_seconds_after_the_partner_is_free()
    {
        Assert.False(Wo231Rules.GiveUp(1000, 0, 100_000));       // still busy: no give-up
        Assert.False(Wo231Rules.GiveUp(1000, 20_000, 24_999));
        Assert.True(Wo231Rules.GiveUp(1000, 20_000, 25_000));
        Assert.False(Wo231Rules.GiveUp(30_000, 20_000, 34_000)); // free before the wait: counted from the wait
        Assert.True(Wo231Rules.GiveUp(30_000, 20_000, 35_000));
        Assert.False(Wo231Rules.GiveUp(0, 20_000, 99_000));      // no wait
    }

    [Fact]
    public void Bus_letter_round_trip()
    {
        string w = Wo231Rules.WaitOp(2526.6f, 2604.73f, 178.5f);
        Assert.Equal("Y w 2526.6 2604.7 178.5", w);
        Assert.True(Wo231Rules.IsTalkOp(w));
        Assert.True(Wo231Rules.IsTalkOp(Wo231Rules.GoOp));
        Assert.True(Wo231Rules.TryParseWait(w, out float x, out float y, out float z));
        Assert.Equal(2526.6f, x, 1);
        Assert.Equal(2604.7f, y, 1);
        Assert.Equal(178.5f, z, 1);
        Assert.False(Wo231Rules.TryParseWait(Wo231Rules.GoOp, out _, out _, out _));
        Assert.False(Wo231Rules.IsTalkOp("T w 1 2 3"));   // WO-179's letter T is not this
        Assert.False(Wo194Rules.IsIngameOp(w));
        Assert.False(Wo228Rules.IsStageOp(w));
    }

    [Fact]
    public void Switches_and_native_bits()
    {
        Assert.Contains("w231_story_talk", W231Switch.Names);
        Assert.True(W231Switch.Default("w231_story_talk"));
        Assert.True(W231Switch.TwinOff("w231_story_talk,w231_step_once", "w231_story_talk"));
        Assert.True(W231Switch.TwinOff("all", "w231_entry_counts"));
        Assert.False(W231Switch.TwinOff("", "w231_story_talk"));
        Assert.Equal(W231Switch.NativeStoryTalk | W231Switch.NativeEntryCounts | W231Switch.NativeStepOnce | W231Switch.NativeDiceOwn,
                     W231Switch.NativeBits(_ => true));
        Assert.Equal(0u, W231Switch.NativeBits(_ => false));
        Assert.Equal(1u << 18, W231Switch.NativeStoryTalk);
    }
}
