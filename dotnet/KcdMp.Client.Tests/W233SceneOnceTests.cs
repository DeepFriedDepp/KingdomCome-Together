// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233 Phase 5 A (w233_scene_once): the cutscene hold's re-check never plays a scene that has played (bench p5-s1, p5-s2:
/// the siege's gate scene played twice on the joiner and the game closed). The switch rides in WO-225's native word, bit 27.</summary>
public class W233SceneOnceTests
{
    [Fact]
    public void The_switch_is_listed_and_on_by_default()
    {
        Assert.Contains("w233_scene_once", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_scene_once"));
    }

    [Fact]
    public void It_rides_bit_27_of_the_WO225_word_and_nothing_else_does()
    {
        Assert.Equal(1u << 27, W233Switch.Native225SceneOnce);
        Assert.Equal(W233Switch.Native225SceneOnce, W233Switch.Native225Bits(n => n == "w233_scene_once"));
        Assert.Equal(0u, W233Switch.Native225Bits(n => n != "w233_scene_once") & W233Switch.Native225SceneOnce);
        Assert.Equal(0u, W225Switch.NativeBits(_ => true) & W233Switch.Native225SceneOnce);   // WO-225's own bits stop at 24
        Assert.Equal(0u, W233Switch.Native225Bits(_ => false));
    }
}
