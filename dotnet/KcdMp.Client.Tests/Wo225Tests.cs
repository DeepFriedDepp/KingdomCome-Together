// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo225Tests
{
    /// <summary>The native word's order is wo225.h's: a bit moved on one side only would switch the wrong item.</summary>
    [Fact]
    public void TheNativeNamesFollowTheDllsBits()
    {
        Assert.Equal(25, W225Switch.NativeNames.Length);
        Assert.Equal("w225_fidget", W225Switch.NativeNames[0]);
        Assert.Equal("w225_seat_engine", W225Switch.NativeNames[15]);
        Assert.Equal("w225_base_prio", W225Switch.NativeNames[17]);
        Assert.Equal("w225_duel", W225Switch.NativeNames[23]);
        Assert.Equal("w225_carry_out", W225Switch.NativeNames[24]);
        Assert.Equal((1u << 25) - 1, W225Switch.NativeBits(_ => true));
        Assert.Equal(0u, W225Switch.NativeBits(_ => false));
        Assert.Equal(1u << 15, W225Switch.NativeBits(n => n == "w225_seat_engine"));
    }

    [Fact]
    public void EveryNameIsOnceAndAConsoleWord()
    {
        Assert.Equal(W225Switch.Names.Length, W225Switch.Names.Distinct().Count());
        Assert.All(W225Switch.Names, n => Assert.Matches("^w225_[a-z_]+$", n));
        Assert.Contains("w225_keep_seat", W225Switch.Names);
        Assert.Contains("w225_quest_combat", W225Switch.Names);
    }

    [Fact]
    public void TheTwinTurnsThemOff()
    {
        Assert.True(W225Switch.TwinOff("all", "w225_seat_engine"));
        Assert.True(W225Switch.TwinOff("w225_space, w225_tpose", "w225_tpose"));
        Assert.False(W225Switch.TwinOff("w225_space", "w225_tpose"));
        Assert.False(W225Switch.TwinOff(null, "w225_tpose"));
    }
}
