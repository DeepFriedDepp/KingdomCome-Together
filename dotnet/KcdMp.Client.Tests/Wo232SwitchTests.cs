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
        Assert.Equal(W232Switch.NativeDuelFast | W232Switch.NativeDuelReach | W232Switch.NativeDuelWeapon | W232Switch.NativeDuelClinchGap |
                     W232Switch.NativeDuelHalf, W232Switch.NativeBits(_ => true));
        Assert.Equal(0u, W232Switch.NativeBits(_ => false));
        Assert.Equal(W232Switch.NativeDuelReach, W232Switch.NativeBits(n => n == "w232_duel_reach"));
    }

    [Fact] public void Native_bits_are_22_to_26() =>
        Assert.Equal(new uint[] { 1u << 22, 1u << 23, 1u << 24, 1u << 25, 1u << 26 },
                     new[] { W232Switch.NativeDuelFast, W232Switch.NativeDuelReach, W232Switch.NativeDuelWeapon, W232Switch.NativeDuelClinchGap,
                             W232Switch.NativeDuelHalf });

    [Fact] public void Twin_turns_off_named_or_all()
    {
        Assert.True(W232Switch.TwinOff("w232_duel_fast, w232_duel_reach", "w232_duel_reach"));
        Assert.True(W232Switch.TwinOff("all", "w232_duel_clinch_idle"));
        Assert.False(W232Switch.TwinOff("w232_duel_fast", "w232_duel_weapon"));
        Assert.False(W232Switch.TwinOff(null, "w232_duel_fast"));
        Assert.False(W232Switch.TwinOff("  ", "w232_duel_fast"));
    }
}
