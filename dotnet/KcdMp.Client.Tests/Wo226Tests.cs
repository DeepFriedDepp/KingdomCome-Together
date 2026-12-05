// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo226Tests
{
    /// <summary>The native word's order is wo226.h's: a bit moved on one side only would switch the wrong item.</summary>
    [Fact]
    public void TheNativeNamesFollowTheDllsBits()
    {
        Assert.Equal(9, W226Switch.NativeNames.Length);
        Assert.Equal("w226_seat_object", W226Switch.NativeNames[0]);
        Assert.Equal("w226_sched_quiet", W226Switch.NativeNames[2]);
        Assert.Equal("w226_work", W226Switch.NativeNames[5]);
        Assert.Equal("w226_pduel", W226Switch.NativeNames[6]);
        Assert.Equal("w226_camp", W226Switch.NativeNames[7]);
        Assert.Equal("w226_seat_work", W226Switch.NativeNames[8]);
        Assert.Equal((1u << 9) - 1, W226Switch.NativeBits(_ => true));
        Assert.Equal(0u, W226Switch.NativeBits(_ => false));
        Assert.Equal(1u << 5, W226Switch.NativeBits(n => n == "w226_work"));
    }

    [Fact]
    public void EveryNameIsOnceAndAConsoleWord()
    {
        Assert.Equal(W226Switch.Names.Length, W226Switch.Names.Distinct().Count());
        Assert.All(W226Switch.Names, n => Assert.Matches("^w226_[a-z_]+$", n));
        Assert.Contains("w226_fly", W226Switch.Names);
        Assert.Contains("w226_swing_sight", W226Switch.Names);
        Assert.All(W226Switch.Names, n => Assert.True(W226Switch.Default(n)));   // every one ships on
    }

    [Fact]
    public void TheTwinTurnsThemOff()
    {
        Assert.True(W226Switch.TwinOff("all", "w226_work"));
        Assert.True(W226Switch.TwinOff("w226_fly, w226_lane", "w226_lane"));
        Assert.False(W226Switch.TwinOff("w226_fly", "w226_lane"));
        Assert.False(W226Switch.TwinOff(null, "w226_lane"));
    }

    /// <summary>Field fix 3: a swing the watch found not animated counts against this screen only where the player could see it.</summary>
    [Fact]
    public void ASwingOutOfSightIsNotThisScreensMiss()
    {
        Assert.Equal(W226Rules.OffScreen.Far, W226Rules.SwingOffScreen(215f, false, false));   // the field's caravan fight
        Assert.Equal(W226Rules.OffScreen.Far, W226Rules.SwingOffScreen(215f, false, true));    // shown or not: not on this screen
        Assert.Equal(W226Rules.OffScreen.No, W226Rules.SwingOffScreen(2.2f, false, false));    // the fist fight beside him: a real miss
        Assert.Equal(W226Rules.OffScreen.Dead, W226Rules.SwingOffScreen(7.3f, true, false));   // the leader who died as he swung
        Assert.Equal(W226Rules.OffScreen.No, W226Rules.SwingOffScreen(7.3f, true, true));
        Assert.Equal(W226Rules.OffScreen.No, W226Rules.SwingOffScreen(-1f, false, false));     // unknown distance: counted as before
    }

    // ---------------------------------------------------------------- Phase 3: duels between the two players

    [Fact]
    public void ADuelMessageGoesThereAndBack()
    {
        string t = Wo226DuelWire.Text(Wo226DuelWire.End, 1234567, Wo226DuelWire.Knockout, "2");
        Assert.Equal("v1|end|1234567|knockout|2", t);
        Assert.True(Wo226DuelWire.TryParse(t, out var m));
        Assert.Equal((Wo226DuelWire.End, 1234567u, "knockout", "2"), (m.Verb, m.Id, m.A, m.B));
        Assert.True(Wo226DuelWire.TryParse(Wo226DuelWire.Text(Wo226DuelWire.Verdict, 7, "3", "blocked,0.0,12.5,engine"), out var v));
        Assert.Equal("blocked,0.0,12.5,engine", v.B);
        Assert.All(Wo226DuelWire.Verbs, verb => Assert.True(Wo226DuelWire.TryParse(Wo226DuelWire.Text(verb, 1), out _)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v2|ask|1||")]
    [InlineData("v1|shout|1||")]
    [InlineData("v1|ask|-1||")]
    [InlineData("v1|ask|x||")]
    [InlineData("v1|ask|1|")]
    [InlineData("v1|ask|1||\"); System.Exit()")]
    public void AMalformedDuelMessageIsRefused(string? text) => Assert.False(Wo226DuelWire.TryParse(text, out _));

    [Fact]
    public void OnlyAKnockoutOrAYieldHasALoser()
    {
        Assert.True(Wo226DuelWire.HasLoser(Wo226DuelWire.Knockout));
        Assert.True(Wo226DuelWire.HasLoser(Wo226DuelWire.Yielded));
        // the two too far apart, a real fight, a scene, a conversation, a load, the link gone: called off, nobody lost
        foreach (string r in new[] { Wo226DuelWire.Apart, Wo226DuelWire.Fight, Wo226DuelWire.Scene, Wo226DuelWire.Talk, Wo226DuelWire.Load, Wo226DuelWire.Link, Wo226DuelWire.Off, Wo226DuelWire.Mounted })
        {
            Assert.Contains(r, Wo226DuelWire.Reasons);
            Assert.False(Wo226DuelWire.HasLoser(r));
        }
        Assert.Equal(15, Wo226DuelWire.AnswerSeconds);
        Assert.Equal((4f, 30f), (Wo226DuelWire.AskRangeM, Wo226DuelWire.LeaveRangeM));
    }

    [Fact]
    public void TheDuelsOwnNumbersAndTexts()
    {
        Assert.Equal(14, Protocol.W203PlayerDuel);
        Assert.Equal("player-duel", Protocol.W203KindName(Protocol.W203PlayerDuel));
        Assert.Equal(251, Protocol.Wo226OpDuel);
        Assert.Contains("w226_pduel", W226Switch.NativeNames);
        var doc = new System.Xml.XmlDocument();
        doc.LoadXml(Wo226DuelText.LocXml);
        var cells = doc.SelectNodes("/Table/Row/Cell")!;
        Assert.Equal(3, cells.Count);
        Assert.Equal("ui_hud_kct_duel", cells[0]!.InnerText);
        Assert.Equal("Challenge to a duel", cells[1]!.InnerText);
        Assert.Contains(Wo154MenuRules.Settings, s => s.Key == "PlayerDuels" && s.HostOwned);
    }
}
