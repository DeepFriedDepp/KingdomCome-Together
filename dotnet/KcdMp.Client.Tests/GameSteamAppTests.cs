// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Diagnostics;
using KCDMP_launcher.Models;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>DLC in co-op: the game process runs as KCD2 retail on Steam (KCDMP_launcher/Models/GameSteamApp.cs).</summary>
public sealed class GameSteamAppTests
{
    private static ProcessStartInfo Game() => new() { FileName = "KingdomCome.exe", UseShellExecute = false };

    [Fact]
    public void Switch_on_the_game_runs_as_KCD2_retail()
    {
        var psi = Game();
        Assert.True(GameSteamApp.Apply(psi, useRetailApp: true));
        Assert.Equal("1771300", psi.Environment["SteamAppId"]);
        Assert.Equal("1771300", psi.Environment["SteamGameId"]);
    }

    // The twin: with the switch off the first test's checks fail, the game's environment is untouched.
    [Fact]
    public void Switch_off_the_game_is_left_as_it_was()
    {
        var psi = Game();
        string? before = psi.Environment.TryGetValue("SteamAppId", out var v) ? v : null;
        Assert.False(GameSteamApp.Apply(psi, useRetailApp: false));
        Assert.Equal(before, psi.Environment.TryGetValue("SteamAppId", out var after) ? after : null);
    }

    [Fact]
    public void The_setting_is_on_by_default()
    {
        Assert.True(new AppSettings().GameUsesRetailSteamApp);
    }
}
