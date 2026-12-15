// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using Xunit;

namespace KcdMp.Client.Tests;

public class W232DiceTests
{
    [Fact] public void Words_round_trip()
    {
        Assert.True(W232DiceRules.TryParse(W232DiceRules.AskText("tneb_cverk"), out var v, out var n, out _));
        Assert.Equal(("ask", "tneb_cverk"), (v, n));
        Assert.True(W232DiceRules.TryParse(W232DiceRules.OrderText("tneb_cverk"), out v, out n, out _));
        Assert.Equal("order", v);
        Assert.True(W232DiceRules.TryParse(W232DiceRules.ResultText("tneb_cverk", -20), out v, out n, out var rest));
        Assert.Equal(("result", "-20"), (v, rest));
        Assert.True(W232DiceRules.TryParse(W232DiceRules.RefusedText("tneb_cverk", "off"), out v, out _, out rest));
        Assert.Equal(("refused", "off"), (v, rest));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ask")]
    [InlineData("ask|bad name")]
    [InlineData("ask|tneb_cverk|extra")]
    [InlineData("result|tneb_cverk|abc")]
    [InlineData("result|tneb_cverk|99999")]
    [InlineData("refused|tneb_cverk")]
    [InlineData("steal|tneb_cverk")]
    public void Bad_words_are_refused(string text) => Assert.False(W232DiceRules.TryParse(text, out _, out _, out _));

    [Fact] public void The_host_orders_only_its_held_npc_with_the_switch_on()
    {
        Assert.Null(W232DiceRules.Refusal(true, true));
        Assert.NotNull(W232DiceRules.Refusal(false, true));
        Assert.NotNull(W232DiceRules.Refusal(true, false));
    }

    [Fact] public void A_town_table_press_is_a_word_of_its_own()
    {
        Assert.True(W232DiceRules.TryParse(W232DiceRules.TableText("tzel_rowdy_3"), out string v, out string n, out _));
        Assert.Equal("table", v); Assert.Equal("tzel_rowdy_3", n);
        Assert.False(W232DiceRules.TryParse("table|tzel_rowdy_3|x", out _, out _, out _));
        Assert.Null(W232DiceRules.TableRefusal(true, false));
        Assert.NotNull(W232DiceRules.TableRefusal(false, false));
        Assert.NotNull(W232DiceRules.TableRefusal(true, true));
    }

    [Fact] public void A_game_of_dice_keeps_the_hosts_hold_past_five_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), W232DiceRules.HoldLimit(false));
        Assert.True(W232DiceRules.HoldLimit(true) >= TimeSpan.FromMinutes(20));
    }

    [Fact] public void The_stake_is_the_purse_change()
    {
        Assert.Equal(20.0, W232DiceRules.Settle(100, 120));
        Assert.Equal(-40.0, W232DiceRules.Settle(100, 60));
        Assert.Null(W232DiceRules.Settle(100, 100));
        Assert.Null(W232DiceRules.Settle(null, 100));
        Assert.Null(W232DiceRules.Settle(100, 100 + W232DiceRules.MaxDelta + 1));
    }
}
