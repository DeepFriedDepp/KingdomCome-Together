// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Client;
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo230Tests
{
    [Fact]
    public void EverySwitchShipsOnAndTheTwinTurnsItOff()
    {
        foreach (var n in W230Switch.Names) Assert.True(W230Switch.Default(n));
        Assert.Contains("w230_scene_both", W230Switch.Names);
        Assert.Contains("w230_step_thread", W230Switch.Names);
        Assert.True(W230Switch.TwinOff("w230_scene_both", "w230_scene_both"));
        Assert.True(W230Switch.TwinOff("all", "w230_step_thread"));
        Assert.False(W230Switch.TwinOff("w230_step_thread", "w230_scene_both"));
        Assert.False(W230Switch.TwinOff(null, "w230_scene_both"));
    }

    [Fact]
    public void TheDllsBitsRideAboveWo228sWord()
    {
        Assert.Equal(W230Switch.NativeSceneBoth | W230Switch.NativeStepThread, W230Switch.NativeBits(_ => true));
        Assert.Equal(0u, W230Switch.NativeBits(_ => false));
        Assert.Equal(W230Switch.NativeSceneBoth, W230Switch.NativeBits(n => n == "w230_scene_both"));
        // WO-228's own bits end below bit 16: the two words never meet
        Assert.Equal(0u, W228Switch.NativeBits(_ => true) & (W230Switch.NativeSceneBoth | W230Switch.NativeStepThread));
    }

    [Fact]
    public void ACutsceneHoldIsNeverCappedWithTheSwitchOn()
    {
        // the 0.66.5 field: 60 s into a six-minute cutscene the joiner's hold was "over" and the pull was forced
        var hold = LeashLogic.Hold.JoinerCutscene;
        var off = new LeashLogic { CutsceneUncapped = false };
        var on = new LeashLogic { CutsceneUncapped = true };
        bool cappedOff = false, cappedOn = false;
        for (long t = 0; t <= 400_000; t += 1000)
        {
            cappedOff |= off.Tick(t, 85, hold).Any(a => a.Kind == LeashLogic.Act.HoldCapped);
            cappedOn |= on.Tick(t, 85, hold).Any(a => a.Kind == LeashLogic.Act.HoldCapped || a.Kind == LeashLogic.Act.Pull || a.Kind == LeashLogic.Act.Countdown);
        }
        Assert.True(cappedOff);
        Assert.False(cappedOn);
    }

    [Fact]
    public void TheNudgeIsAskedOnlyWhenBothHenrysStandOnOneSpot()
    {
        Assert.True(Wo230Rules.NudgeAsked(0));
        Assert.True(Wo230Rules.NudgeAsked(1.6));
        Assert.True(Wo230Rules.NudgeAsked(3.0));
        Assert.False(Wo230Rules.NudgeAsked(3.1));
        Assert.False(Wo230Rules.NudgeAsked(41));    // run p1b-on1: the conversation after the scene had moved the joiner 41 m
        Assert.False(Wo230Rules.NudgeAsked(-1));    // the host's place is not known: nothing is moved
    }
    [Fact]
    public void AStallIsASceneStartOnlyAroundTheScenesStart()
    {
        Assert.True(Wo230Rules.SceneStartStall(1200, -1));      // enqueued, not played yet
        Assert.True(Wo230Rules.SceneStartStall(4000, 1500));    // just played
        Assert.False(Wo230Rules.SceneStartStall(40000, -1));    // never played: not for ever
        Assert.False(Wo230Rules.SceneStartStall(60000, 55000)); // a load in the middle of a scene is a load
        Assert.False(Wo230Rules.SceneStartStall(-5, -1));
    }
    [Fact]
    public void ASceneReadyHereBeforeTheHostsIsPlayedByThisPlayersOwnQuest()
    {
        Assert.True(Wo230Rules.OwnQuestPlaysIt(1000, 1900, 4500));     // run p1c-on1: ready 0.9 s before the host's, 3.5 s ago
        Assert.False(Wo230Rules.OwnQuestPlaysIt(1000, 1900, 11000));   // its own Play never came: the mod's play is owed again
        Assert.False(Wo230Rules.OwnQuestPlaysIt(2500, 1900, 4500));    // the mod started this copy after the host's: as before
        Assert.False(Wo230Rules.OwnQuestPlaysIt(1000, 0, 4500));       // the host's "ready" is not known: as before
    }
    [Fact]
    public void ACopyThisGamesOwnQuestQueuedIsTheQuestsToPlay()
    {
        // runs rc-res, rc-res2 (the wedding's intermezzo): the host's copy ready first and running, this copy ready 4.0 s / 2.8 s --
        // the mod's play came 80 ms before the quest's own: two plays, a dead cleanup area, the next load closed the joiner's game
        Assert.True(Wo230Rules.OwnQuestQueuedIt(true, 1000, 5000));
        Assert.True(Wo230Rules.OwnQuestQueuedIt(true, 1000, 3800));
        Assert.True(Wo230Rules.OwnQuestQueuedIt(true, 1000, 8600));      // run fx-res1: the quest's own play 7.6 s after ready
        Assert.False(Wo230Rules.OwnQuestQueuedIt(true, 1000, 31000));    // the quest's own play never came: the mod's play is owed again
        Assert.False(Wo230Rules.OwnQuestQueuedIt(false, 1000, 5000));    // the mod or a replayed step queued it: as before
        Assert.False(Wo230Rules.OwnQuestQueuedIt(true, 0, 5000));        // not ready here
    }
    [Fact]
    public void AFollowersCopyBehindAtItsStartCatchesUpFaster()
    {
        Assert.Equal(1.35, Wo230Rules.EarlySpeedFor(2.3, 3.0, 1.1), 3);          // far behind: the early ceiling
        Assert.Equal(1.2, Wo230Rules.EarlySpeedFor(0.8, 6.0, 1.08), 3);          // 1 + 0.25 x drift
        Assert.Equal(1.02, Wo230Rules.EarlySpeedFor(0.2, 6.0, 1.02), 3);         // inside 0.3 s: the usual rule
        Assert.Equal(1.1, Wo230Rules.EarlySpeedFor(2.3, 25.0, 1.1), 3);          // after the first 20 s: the usual rule
        Assert.Equal(0.95, Wo230Rules.EarlySpeedFor(-0.5, 3.0, 0.95), 3);        // ahead: the usual rule slows it
        Assert.Equal(1.1, Wo230Rules.EarlySpeedFor(0.35, -1.0, 1.1), 3);         // no time read: the usual rule
    }

    [Fact]
    public void OnlyHenrysOnOneSpotAreSteppedApartAfterAFade()
    {
        Assert.True(Wo230Rules.OnOneSpot(0.0));     // run p1c-on1: the fade put both on (2448.03, 2628.25)
        Assert.True(Wo230Rules.OnOneSpot(0.5));
        Assert.False(Wo230Rules.OnOneSpot(1.6));    // side by side as the mod placed them: nothing to do
        Assert.False(Wo230Rules.OnOneSpot(-1));
    }
}
