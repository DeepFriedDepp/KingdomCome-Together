// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Client;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo231DiceTests
{
    private const string Dice = "open_world.minihry.kostky.kostky_pres_dialog_muz";

    [Theory]
    [InlineData(Dice, "startminigame")]
    [InlineData(Dice, "open_kodex_kostky")]
    [InlineData(Dice, "setgamelevel_beggar")]
    [InlineData("x.y", "SetGameLevel_Rich")]
    [InlineData("x.y", "STARTMINIGAME")]
    [InlineData("open_world.minihry.lockpicking.foo", "anything")]
    [InlineData("Open_World.Minihry.Kovareni", "anything")]
    public void MinigameStartsAreRecognised(string path, string port) => Assert.True(Wo231Rules.IsMinigameStart(path, port));

    [Theory]
    [InlineData("quests.story.scene", "fast_travel_na_trosky_z_dialogu")]
    [InlineData("quests.story.scene", "out")]
    [InlineData("quests.story.minihry_like", "out")]
    [InlineData("", "")]
    public void OrdinaryStoryPortsAreNot(string path, string port) => Assert.False(Wo231Rules.IsMinigameStart(path, port));

    [Fact]
    public void NullsAreNotMinigames() => Assert.False(Wo231Rules.IsMinigameStart(null, null));
}
