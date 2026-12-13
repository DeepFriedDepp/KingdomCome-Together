// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Client;
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-231 Phase 5.A (w231_npc_defence): the flags of an NpcHit row that says "the host NPC blocked this blow".</summary>
public class Wo231DefenceTests
{
    [Theory]
    [InlineData(HitVerdict.Blocked, 0)]
    [InlineData(HitVerdict.Blocked, 5)]
    [InlineData(HitVerdict.PerfectBlock, 3)]
    [InlineData(HitVerdict.PerfectBlock, -1)]
    public void Pack_and_read_back(HitVerdict v, int zone)
    {
        byte f = Wo231DefenceRules.Pack(v, zone);
        Assert.True(Wo231DefenceRules.IsDefence(f));
        Assert.Equal(v, Wo231DefenceRules.Verdict(f));
        Assert.Equal(zone, Wo231DefenceRules.Zone(f));
        Assert.Equal(f, Wo231DefenceRules.WireFlags(f));
    }

    [Fact]
    public void An_ordinary_hit_row_is_not_defence()
    {
        Assert.False(Wo231DefenceRules.IsDefence(0));
        Assert.Equal(HitVerdict.None, Wo231DefenceRules.Verdict(0));
        Assert.Equal(-1, Wo231DefenceRules.ActionFor(0));
    }

    [Fact]
    public void Perfect_wins_and_picks_its_row_type()
    {
        byte both = Wo231DefenceRules.FlagBlocked | Wo231DefenceRules.FlagPerfect;
        Assert.Equal(HitVerdict.PerfectBlock, Wo231DefenceRules.Verdict(both));
        Assert.Equal(ActionRowCatalog.ActionPerfectBlock, Wo231DefenceRules.ActionFor(both));
        Assert.Equal(ActionRowCatalog.ActionBlock, Wo231DefenceRules.ActionFor(Wo231DefenceRules.FlagBlocked));
    }

    [Fact]
    public void Wire_flags_drop_every_other_native_bit()
    {
        Assert.Equal(Wo231DefenceRules.FlagBlocked, Wo231DefenceRules.WireFlags(0xC2));
    }

    [Fact]
    public void Round_trips_through_the_NpcHit_RowEvent_payload()
    {
        byte f = Wo231DefenceRules.Pack(HitVerdict.PerfectBlock, 2);
        var bytes = new RowEvent(1234, f, Guid.Empty, "tneb_michal").ToBytes();
        Assert.True(Wo231DefenceRules.IsDefencePayload(bytes));
        Assert.True(RowEvent.TryFromBytes(bytes, out var e));
        Assert.Equal(f, e.Flags);
        Assert.Equal(Guid.Empty, e.Row);
        Assert.Equal("tneb_michal", e.Name);
        Assert.False(Wo231DefenceRules.IsDefencePayload(new RowEvent(1, 0, Guid.NewGuid(), "x").ToBytes()));   // the ordinary row
        Assert.False(Wo231DefenceRules.IsDefencePayload(new byte[3]));
    }

    [Fact]
    public void Out_refusals_are_named_in_order()
    {
        Assert.Null(Wo231DefenceRules.WhyNotOut(true, true, true, true));
        Assert.Equal("switch-off", Wo231DefenceRules.WhyNotOut(false, false, false, false));
        Assert.Equal("npc-rows-off", Wo231DefenceRules.WhyNotOut(true, false, false, false));
        Assert.Equal("not-the-authority", Wo231DefenceRules.WhyNotOut(true, true, false, false));
        Assert.Equal("not-a-synced-name", Wo231DefenceRules.WhyNotOut(true, true, true, false));
    }
}
