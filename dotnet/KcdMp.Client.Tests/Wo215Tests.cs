// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Client;
using KcdMp.Wire;

namespace KcdMp.Client.Tests;

/// <summary>WO-215: the agent's pure rules and the switch word, each check with the case (or the twin) that must not pass.</summary>
public class Wo215Tests
{
    [Fact]
    public void Every_switch_ships_on_and_the_twin_names_turn_one_off()
    {
        Assert.All(W215Switch.Names, n => Assert.False(W215Switch.TwinOff(null, n)));
        Assert.True(W215Switch.TwinOff("ladder", "ladder"));
        Assert.False(W215Switch.TwinOff("ladder", "dormant"));
        Assert.All(W215Switch.Names, n => Assert.True(W215Switch.TwinOff("all", n)));
        Assert.False(W215Switch.TwinOff("one_bind", "ladder"));   // WO-214's names are not WO-215's
    }

    [Fact]
    public void The_native_word_has_the_dlls_bit_order()
    {
        // wo215_rules.h: ladder 4, letgo_cull 8, activity_line 16, dormant 32, ghost_fight 64, probe_all 128; 1 and 2 are retired
        Assert.Equal(0xFCu, W215Switch.NativeBits(_ => true));
        Assert.Equal(0x04u, W215Switch.NativeBits(n => n == "ladder"));
        Assert.Equal(0x20u, W215Switch.NativeBits(n => n == "dormant"));
        Assert.Equal(0x80u, W215Switch.NativeBits(n => n == "probe_all"));
        Assert.Equal(W215Switch.NativeNames.Length, W215Switch.Names.Length);   // every WO-215 switch is the DLL's
    }

    [Fact]
    public void The_engines_ghost_line_names_its_actor()
    {
        Assert.Equal("dummyWanderer_cuman_3", Wo215Rules.GhostActor("[Error] Combat actor init failed for actor 'dummyWanderer_cuman_3'"));
        Assert.Null(Wo215Rules.GhostActor("[Error] Combat actor init failed for actor ''"));
        Assert.Null(Wo215Rules.GhostActor("[Error] something else 'x'"));
        Assert.Null(Wo215Rules.GhostActor("[Error] Combat actor init failed for actor 'a b'"));   // never a name with a space (a Lua string's own)
        Assert.Null(Wo215Rules.GhostActor(null));
    }
}
