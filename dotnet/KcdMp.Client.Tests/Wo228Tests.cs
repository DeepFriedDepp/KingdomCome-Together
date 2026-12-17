// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo228Tests
{
    [Fact]
    public void TheNativeNamesFollowTheDllsBits()
    {
        Assert.Equal(["w228_scene_close", "w228_talk_open", "w228_keep_henry", "w228_blow_guard", "w228_cam", "w228_dance", "w228_ai_window", "w228_head_keep", "w228_freeze_hold", "w228_tree_quiet", "w228_talk_keep"], W228Switch.NativeNames);   // wo228.h: kBitSceneClose 1<<0, kBitTalkOpen 1<<1, kBitKeepHenry 1<<2, kBitBlowGuard 1<<3, kBitCam 1<<4
        Assert.DoesNotContain("w228_cam", W228Switch.AgentNames);   // Phase 4: the listener's framing is the DLL's
        Assert.Equal(2047u, W228Switch.NativeBits(_ => true));   // eleven bits: wo228.h kBitsAll
        Assert.Equal(1024u, W228Switch.NativeBits(n => n == "w228_talk_keep"));   // a copy in a conversation here is not frozen again nor given an order
        Assert.True(W228Switch.Default("w228_talk_keep"));
        Assert.Equal(512u, W228Switch.NativeBits(n => n == "w228_tree_quiet"));   // a woken copy's own behaviour trees are not run
        Assert.True(W228Switch.Default("w228_tree_quiet"));
        Assert.Equal(256u, W228Switch.NativeBits(n => n == "w228_freeze_hold"));   // a frozen copy keeps its guards until its pause has been given
        Assert.True(W228Switch.Default("w228_freeze_hold"));
        Assert.Equal(128u, W228Switch.NativeBits(n => n == "w228_head_keep"));   // mark 3: the listener's own head
        Assert.Equal(64u, W228Switch.NativeBits(n => n == "w228_ai_window"));   // the freeze and wake commands outside the AI update
        Assert.True(W228Switch.Default("w228_ai_window"));
        Assert.Equal(16u, W228Switch.NativeBits(n => n == "w228_cam"));
        Assert.Equal(32u, W228Switch.NativeBits(n => n == "w228_dance"));
        Assert.Equal(8u, W228Switch.NativeBits(n => n == "w228_blow_guard"));
        Assert.Equal(4u, W228Switch.NativeBits(n => n == "w228_keep_henry"));
        Assert.Equal(2u, W228Switch.NativeBits(n => n == "w228_talk_open"));
        Assert.Equal(0u, W228Switch.NativeBits(_ => false));
    }

    [Fact]
    public void EveryNameIsOnceAndAConsoleWordAndOnlyTheProbeShipsOff()
    {
        Assert.Equal(W228Switch.Names.Length, W228Switch.Names.Distinct().Count());
        Assert.All(W228Switch.Names, n => Assert.Matches("^w228_[a-z_]+$", n));
        foreach (string n in new[] { "w228_scene_close", "w228_scene_follow", "w228_join_fight", "w228_talk_open", "w228_talk_close", "w228_cam", "w228_cam_probe" })
            Assert.Contains(n, W228Switch.Names);   // the order's own names
        Assert.All(W228Switch.Names, n => Assert.Equal(n != "w228_cam_probe", W228Switch.Default(n)));
    }

    [Fact]
    public void TheTwinTurnsThemOff()
    {
        Assert.True(W228Switch.TwinOff("all", "w228_scene_close"));
        Assert.True(W228Switch.TwinOff("w228_cam, w228_scene_follow", "w228_scene_follow"));
        Assert.False(W228Switch.TwinOff("w228_cam", "w228_scene_follow"));
        Assert.False(W228Switch.TwinOff(null, "w228_scene_follow"));
    }

    // ---------------------------------------------------------------- Phase 1: scenes on the joiner

    [Fact]
    public void AStageGoesOverTheBusAndBack()
    {
        string t = Wo228Rules.StageText(Wo228Rules.StagePlays, "Ingame", "svatba_guardsArrival");
        Assert.Equal("H p I svatba_guardsArrival", t);
        Assert.True(Wo228Rules.IsStageOp(t));
        Assert.True(Wo228Rules.TryParseStage(t, out char st, out char kind, out string name));
        Assert.Equal(('p', 'I', "svatba_guardsArrival"), (st, kind, name));
        Assert.Equal('f', Wo228Rules.StageCode("ReleaseScene"));
        Assert.Equal('f', Wo228Rules.StageCode("Interrupt"));
        Assert.Equal('e', Wo228Rules.StageCode("OnCutsceneEnd"));
        Assert.Null(Wo228Rules.StageCode("OnPositioningFinished"));
        foreach (string type in new[] { "Ingame", "Rendered", "Fader", "Text", "SkipTime" })
            Assert.Equal(type, Wo228Rules.KindName(Wo228Rules.KindOf(type)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("H p I")]
    [InlineData("H z I scene")]
    [InlineData("H p Q scene")]
    [InlineData("H p I a b")]
    [InlineData("H p I a\"); os.exit()")]
    [InlineData("G 4 svatba_guardsArrival")]
    public void ABadStageIsRefused(string? text) => Assert.False(Wo228Rules.TryParseStage(text, out _, out _, out _));

    [Fact]
    public void TheOlderLettersAreNotThisOne()
    {
        // the bus's other letters (WO-179: S R E K L T W; WO-194: C Q A G P J X Z) must not read as a stage
        foreach (char c in "SREKLTWCQAGPJXZ") Assert.False(Wo228Rules.IsStageOp($"{c} 4 some_scene"));
        Assert.False(Wo194Rules.IsIngameOp("H p I some_scene"));
    }

    [Fact]
    public void ABoardKnowsWhatRuns()
    {
        var b = new Wo228Rules.Board();
        long t = 1_000_000;
        Assert.False(b.Runs("a", t));
        b.On('i', 'I', "a", t);
        Assert.Equal("a", b.Starting(t + 1000, Wo228Rules.StartingGraceMs));
        Assert.Null(b.Starting(t + 9000, Wo228Rules.StartingGraceMs));   // ready for 9 s and never played: no longer "starting"
        Assert.False(b.Runs("a", t + 1000));
        Assert.False(b.Played("a", t + 1000));
        b.On('p', 'I', "a", t + 2000);
        Assert.True(b.Runs("a", t + 3000));
        Assert.Equal("a", b.Content(t + 3000));
        b.On('e', 'I', "a", t + 60_000);
        Assert.True(b.Runs("a", t + 61_000));      // ended, not released: the machine is still in it
        Assert.Null(b.Content(t + 61_000));        // but nothing of it plays
        Assert.Equal("a", b.Running(t + 61_000)!.Value.Name);
        b.On('f', 'I', "a", t + 70_000);
        Assert.False(b.Runs("a", t + 71_000));
        Assert.True(b.Played("a", t + 71_000));    // "the host ran it" holds after its end
        Assert.Null(b.Running(t + 71_000));
        b.On('i', 'I', "a", t + 80_000);           // a second play of the same scene is a new row
        Assert.False(b.Played("a", t + 81_000));
    }

    [Fact]
    public void ALoadClosesWhatHadNoEndLine()
    {
        var b = new Wo228Rules.Board();
        b.On('p', 'I', "a", 1000);
        b.On('p', 'F', "b", 5000);
        Assert.Equal(1, b.CloseBefore(3000, 9000));
        Assert.False(b.Runs("a", 9000));
        Assert.True(b.Runs("b", 9000));
    }

    [Fact]
    public void AScenesPlayIsOwedOnlyWhenItWaitsForASignal()
    {
        // run p1a-on1: a scene the engine plays itself (AutoPlay on) was played by hand while it precached -- the joiner's game crashed
        Assert.True(Wo228Rules.TryParseView("active=1 name=a hstate=2 holds=1 autoplay=1 autofinish=0 pstate=1 play=0 pos=0 finish=0 handler=q.h known=1", out var auto));
        Assert.False(Wo228Rules.PlayOwed(auto, "a", 60_000, true));
        Assert.True(Wo228Rules.TryParseView("active=1 name=a hstate=2 holds=1 autoplay=0 autofinish=0 pstate=1 play=0 pos=0 finish=0 handler=q.h known=1", out var waits));
        Assert.True(Wo228Rules.PlayOwed(waits, "a", Wo228Rules.PlayOwedAfterMs, true));
        Assert.False(Wo228Rules.PlayOwed(waits, "a", Wo228Rules.PlayOwedAfterMs - 1, true));   // its precache has had no time
        Assert.False(Wo228Rules.PlayOwed(waits, "a", 60_000, false));                          // the host has not played it
        Assert.False(Wo228Rules.PlayOwed(waits, "b", 60_000, true));                           // another scene
        // while the host's own copy runs: as soon as it has been ready a second -- never a scene the mod itself holds back
        Assert.True(Wo228Rules.PlayOwedNow(waits, "a", Wo228Rules.PlayWithHostAfterMs, true, false));
        Assert.False(Wo228Rules.PlayOwedNow(waits, "a", Wo228Rules.PlayWithHostAfterMs - 1, true, false));
        Assert.False(Wo228Rules.PlayOwedNow(waits, "a", 60_000, false, false));
        Assert.False(Wo228Rules.PlayOwedNow(waits, "a", 60_000, true, true));
        Assert.False(Wo228Rules.PlayOwedNow(auto, "a", 60_000, true, false));
    }

    [Fact]
    public void AHostsCardIsOwedHereOnlyWhileThisGameHasNotStartedIt()
    {
        var host = new Wo228Rules.Board();
        host.On(Wo228Rules.StageReady, 'T', "card", 1000);
        host.On(Wo228Rules.StagePlays, 'T', "card", 1100);
        var h = host.LastPlayed(4000, k => k is 'T' or 'F', Wo228Rules.CardOwedWithinMs);
        Assert.NotNull(h);
        Assert.Equal("card", h!.Value.Name);
        Assert.False(Wo228Rules.CardOwed(h.Value.Row, null, 1100 + Wo228Rules.CardOwedAfterMs - 1));   // the host's began a moment ago
        Assert.True(Wo228Rules.CardOwed(h.Value.Row, null, 1100 + Wo228Rules.CardOwedAfterMs));
        var mine = new Wo228Rules.Board();
        mine.On(Wo228Rules.StageReady, 'T', "card", 1500);
        Assert.False(Wo228Rules.CardOwed(h.Value.Row, mine.Get("card", 4000), 4000));                 // it started here
        var old = new Wo228Rules.Board();
        old.On(Wo228Rules.StageReady, 'T', "card", 1);
        old.On(Wo228Rules.StageDone, 'T', "card", 2);
        var late = new Wo228Rules.Board();
        late.On(Wo228Rules.StagePlays, 'T', "card", 60_000);
        var l = late.LastPlayed(63_000, k => k is 'T', Wo228Rules.CardOwedWithinMs)!.Value;
        Assert.True(Wo228Rules.CardOwed(l.Row, old.Get("card", 63_000), 63_000));                    // an earlier play of it here does not count
        Assert.Null(host.LastPlayed(4000, k => k is 'I', Wo228Rules.CardOwedWithinMs));               // no in-game scene is a card
        Assert.True(Wo228Rules.TryParseEnqueued("known=1 age_ms=20500", out bool known, out long age));
        Assert.True(known);
        Assert.Equal(20500, age);
        Assert.True(Wo228Rules.TryParseEnqueued("known=0 age_ms=0", out known, out _));
        Assert.False(known);
        Assert.False(Wo228Rules.TryParseEnqueued("active=0", out _, out _));
    }

    [Fact]
    public void TheDllsSceneReadParses()
    {
        Assert.True(Wo228Rules.TryParseView("active=1 name=svatba_guardsArrival hstate=4 holds=1 autoplay=1 autofinish=0 pstate=2 play=1 pos=0 finish=0 handler=Barbora.a.b.cutscenehandler1 known=3", out var v));
        Assert.True(v.Active);
        Assert.Equal("svatba_guardsArrival", v.Name);
        Assert.True(v.WaitsForFinish);
        Assert.False(v.WaitsForPlay);
        Assert.Equal("Barbora.a.b.cutscenehandler1", v.Handler);
        Assert.True(Wo228Rules.TryParseView("active=0 name=- hstate=-1 holds=0 autoplay=255 autofinish=255 pstate=-1 play=255 pos=255 finish=255 handler=- known=0", out var none));
        Assert.False(none.Active);
        Assert.False(none.WaitsForFinish);
        Assert.False(Wo228Rules.TryParseView("", out _));
        Assert.False(Wo228Rules.TryParseView("nothing here", out _));
    }

    /// <summary>The field's fault: the guards' arrival ended on the joiner, waited for a finish signal for 502 s, and the host's game had
    /// long finished it. It is finished here only when the engine waits and the host is out of it.</summary>
    [Fact]
    public void AnEndedSceneIsFinishedOnlyWhenTheHostIsOutOfIt()
    {
        Wo228Rules.TryParseView("active=1 name=x hstate=4 holds=1 autoplay=1 autofinish=0 pstate=2 play=1 pos=0 finish=0 handler=p known=1", out var waits);
        Wo228Rules.TryParseView("active=1 name=x hstate=4 holds=1 autoplay=1 autofinish=1 pstate=2 play=1 pos=0 finish=0 handler=p known=1", out var auto);
        Wo228Rules.TryParseView("active=1 name=x hstate=3 holds=1 autoplay=1 autofinish=0 pstate=1 play=1 pos=0 finish=0 handler=p known=1", out var plays);
        Wo228Rules.TryParseView("active=1 name=x hstate=4 holds=0 autoplay=1 autofinish=0 pstate=2 play=1 pos=0 finish=0 handler=- known=0", out var unknown);
        Assert.Equal(Wo228Rules.FinishAct.Finish, Wo228Rules.Finish(true, waits, hostRunsIt: false));
        Assert.Equal(Wo228Rules.FinishAct.Wait, Wo228Rules.Finish(true, waits, hostRunsIt: true));
        Assert.Equal(Wo228Rules.FinishAct.None, Wo228Rules.Finish(false, waits, false));    // another scene is the active one
        Assert.Equal(Wo228Rules.FinishAct.None, Wo228Rules.Finish(true, auto, false));      // the game finishes it itself
        Assert.Equal(Wo228Rules.FinishAct.None, Wo228Rules.Finish(true, plays, false));     // its content still plays
        Assert.Equal(Wo228Rules.FinishAct.None, Wo228Rules.Finish(true, unknown, false));   // its quest node is not known: nothing is pulsed
    }

    /// <summary>Item 2: a label is no content. The field's watchdog said "left alone: it shows scene Ingame:svatba_guardsArrival" of a
    /// scene whose content had ended eight minutes before.</summary>
    [Fact]
    public void ABlackIsSceneContentOnlyWhileASceneShowsHere()
    {
        Assert.Null(Wo228Rules.SceneContent(null, null, null));
        Assert.StartsWith("scene a", Wo228Rules.SceneContent("a", null, null));
        Assert.StartsWith("scene b (it starts", Wo228Rules.SceneContent(null, "b", null));
        Assert.Equal("the partner's video", Wo228Rules.SceneContent(null, null, "the partner's video"));
    }

    [Fact]
    public void TheHoldIsForASceneThisGameDoesNotShow()
    {
        // the other-character stretch: held between its cutscenes, never during one this game shows
        Assert.NotNull(Wo228Rules.HoldWhy(true, true, true, false, false, null, 0));
        Assert.Null(Wo228Rules.HoldWhy(true, true, true, contentHere: true, false, null, 0));
        Assert.Null(Wo228Rules.HoldWhy(true, true, true, false, startingHere: true, null, 0));
        // the host's scene and a black here for 2 s
        Assert.Null(Wo228Rules.HoldWhy(true, true, false, false, false, "s", 1500));
        Assert.NotNull(Wo228Rules.HoldWhy(true, true, false, false, false, "s", 2000));
        Assert.Null(Wo228Rules.HoldWhy(true, true, false, false, false, null, 60_000));   // no scene on the host: a black is lifted, nobody is held
        // off, or not in the host's world
        Assert.Null(Wo228Rules.HoldWhy(false, true, true, false, false, "s", 9000));
        Assert.Null(Wo228Rules.HoldWhy(true, false, true, false, false, "s", 9000));
    }

    [Fact]
    public void AHeldBlackOrJustPlacedPlayerIsNotJudgedForTrespass()
    {
        Assert.Null(Wo228Rules.TrespassExempt(true, false, false, -1, false));
        Assert.Null(Wo228Rules.TrespassExempt(true, false, false, 10_000, false));
        Assert.NotNull(Wo228Rules.TrespassExempt(true, false, false, 9_999, false));
        Assert.NotNull(Wo228Rules.TrespassExempt(true, true, false, -1, false));
        Assert.NotNull(Wo228Rules.TrespassExempt(true, false, true, -1, false));
        Assert.NotNull(Wo228Rules.TrespassExempt(true, false, false, -1, true));
        Assert.Null(Wo228Rules.TrespassExempt(false, true, true, 0, true));   // the switch off: judged as ever
        // bench p1b-on1: the prison cell a scene put him in -- his until he has left it
        Assert.NotNull(Wo228Rules.TrespassExempt(true, false, false, 60_000, false, putHere: true));
        Assert.Null(Wo228Rules.TrespassExempt(false, false, false, 60_000, false, putHere: true));
    }

    [Fact]
    public void ThePartnerAtTheBenchShowsTheCraftsmansWorkNotTheRestPose()
    {
        var alch = Wo143Rules.ShowFor(3, false);
        var on = Wo228Rules.BenchShow(alch, true)!;
        Assert.Equal(("ApothecaryAlchemyIn", "", false, Wo143Rules.PhaseEntry), Wo143Rules.FirstStep(on, 0xC0FFEE));   // never aligned at the object
        Assert.Equal("ApothecaryAlchemy", on.Loop);
        Assert.Equal("ApothecaryAlchemyOut", on.Out);
        Assert.Same(alch, Wo228Rules.BenchShow(alch, false));   // the twin: the player's idle fragment, as before
        var smith = Wo228Rules.BenchShow(Wo143Rules.ShowFor(12, false), true)!;
        Assert.Equal(("BlacksmithBehaviorForgingIn", "", false, Wo143Rules.PhaseEntry), Wo143Rules.FirstStep(smith, 0xC0FFEE));
        Assert.Equal("BlacksmithBehaviorForgingLoop", smith.Loop);
        var grind = Wo143Rules.ShowFor(1, false);
        Assert.Same(grind, Wo228Rules.BenchShow(grind, true));   // every other kind is untouched
        Assert.Null(Wo228Rules.BenchShow(null, true));
        Assert.Contains("w228_bench_pose", W228Switch.AgentNames);
        Assert.True(W228Switch.Default("w228_bench_pose"));
        Assert.StartsWith("none", Wo228Rules.MinigamePose(2, true));
        Assert.NotEqual(Wo228Rules.MinigamePose(3, true), Wo228Rules.MinigamePose(3, false));
    }

    [Fact]
    public void ThePartnersDanceIsPlayedOnHisFigureAndStopped()
    {
        Assert.Equal("play", Wo228Rules.PlayerShot("Party_DancingPlayerWithFemale_Player", true));
        Assert.Equal("stop", Wo228Rules.PlayerShot(Wo228Rules.PlayerShotStop, true));
        Assert.Null(Wo228Rules.PlayerShot("AlchemyIdle", true));   // a minigame has its own row
        Assert.Null(Wo228Rules.PlayerShot("Party_DancingPlayerWithFemale_Player", false));   // the twin
        Assert.Equal("@player", Wo228Rules.PlayerShotName);   // native wo143_rules.h kPlayerShotName
        Assert.Contains("w228_dance", W228Switch.NativeNames);
        Assert.True(W228Switch.Default("w228_dance"));
    }

    [Fact]
    public void TheBodyThatVoicesAJoinedLineGetsTheConversationsSpeechModeFirst()
    {
        Assert.Equal("kcd2mp_0", Wo228Rules.VoiceBody("@", 0, true));   // the starter's Henry speaks from his figure
        Assert.Equal("kcd2mp_1", Wo228Rules.VoiceBody("@", 1, true));
        Assert.Equal("tsla_woman_2", Wo228Rules.VoiceBody("tsla_woman_2", 0, true));
        Assert.Null(Wo228Rules.VoiceBody("tsla_woman_2", 0, false));   // the twin
        Assert.Null(Wo228Rules.VoiceBody("", 0, true));
        Assert.Null(Wo228Rules.VoiceBody("a\") os.exit() --", 0, true));   // never Lua: plain entity names only
        Assert.Null(Wo228Rules.VoiceBody(new string('a', 65), 0, true));
        Assert.Equal("", Wo228Rules.VoiceModeLua(null));
        Assert.Equal("; if KCD2MP_W228VoiceMode then KCD2MP_W228VoiceMode(\"kcd2mp_0\") end", Wo228Rules.VoiceModeLua("kcd2mp_0"));
        Assert.Contains("w228_voice", W228Switch.AgentNames);
        Assert.Contains("w228_animal_lay", W228Switch.AgentNames);   // mark 4: the Lua's switch, listed and twinned like the rest
        Assert.True(W228Switch.Default("w228_animal_lay"));
        Assert.Equal(5, Wo228Rules.CamPumpMs(true));     // Phase 4: a cut leaves the starter sooner
        Assert.Equal(33, Wo228Rules.CamPumpMs(false));   // the twin: WO-207's pump
        Assert.True(W228Switch.Default("w228_voice"));
    }

    [Fact]
    public void ADeadCopysBodyIsLookedForEveryTenSecondsForTenMinutesAndToldGoneOnce()
    {
        Assert.False(Wo228Rules.BodyWatchDue(true, 5999, null, false));    // not before the sweep's own first look
        Assert.True(Wo228Rules.BodyWatchDue(true, 6000, null, false));
        Assert.False(Wo228Rules.BodyWatchDue(true, 20_000, 9_999, false)); // every ten seconds
        Assert.True(Wo228Rules.BodyWatchDue(true, 20_000, 10_000, false));
        Assert.True(Wo228Rules.BodyWatchDue(true, 600_000, 10_000, false));
        Assert.False(Wo228Rules.BodyWatchDue(true, 600_001, 10_000, false));   // ten minutes
        Assert.False(Wo228Rules.BodyWatchDue(true, 20_000, null, true));   // told once
        Assert.False(Wo228Rules.BodyWatchDue(false, 20_000, null, false)); // the twin
        Assert.Contains("w228_body_watch", W228Switch.AgentNames);
        Assert.Equal(7, Array.IndexOf(W228Switch.NativeNames, "w228_head_keep"));   // mark 3: wo228.h kBitHead = 1 << 7 (the DLL calls the body's first-person method; the Lua keeps the game's switch)
        Assert.True(W228Switch.Default("w228_head_keep"));
        Assert.Contains("w228_cam_dof", W228Switch.AgentNames);   // Phase 4: the depth of field, listed and twinned like the rest
        Assert.True(W228Switch.Default("w228_cam_dof"));
        Assert.Contains("w228_cam_pose", W228Switch.AgentNames);   // Phase 4: where the speakers stand, listed and twinned like the rest
        Assert.True(W228Switch.Default("w228_cam_pose"));
        Assert.Contains("w228_cam_hide", W228Switch.AgentNames);   // Phase 4: the bystanders, listed and twinned like the rest
        Assert.True(W228Switch.Default("w228_cam_hide"));
        Assert.True(W228Switch.Default("w228_body_watch"));
    }

    [Fact]
    public void TheTwoClocksAreAskedAndAnsweredOnTheScenesOwnLetter()
    {
        Assert.True(Wo228Rules.IsStageOp(Wo228Rules.ClockAsk));
        Assert.Equal("H c 0001234827", Wo228Rules.ClockText(1234827));
        Assert.True(Wo228Rules.IsStageOp(Wo228Rules.ClockText(5)));   // short numbers too: the letter's own length rule
        Assert.True(Wo228Rules.TryParseClock(Wo228Rules.ClockText(1234827), out uint t) && t == 1234827);
        Assert.True(Wo228Rules.TryParseClock(Wo228Rules.ClockText(uint.MaxValue), out t) && t == uint.MaxValue);
        Assert.False(Wo228Rules.TryParseClock("H c 12348270", out _));
        Assert.False(Wo228Rules.TryParseClock("H c -000001234", out _));
        Assert.False(Wo228Rules.TryParseClock("H p I some_scene", out _));
        Assert.False(Wo228Rules.TryParseStage(Wo228Rules.ClockText(7), out _, out _, out _));   // a clock is no scene stage
        Assert.False(Wo228Rules.TryParseStage(Wo228Rules.ClockAsk, out _, out _, out _));
        // bench p1b-on1: the true gap was -5 game-s; the moved-on polls said -155 and the set wrote +256
        Assert.Equal(0, Wo228Rules.ClockAct(-5));
        Assert.Equal(0, Wo228Rules.ClockAct(120));
        Assert.Equal(-1, Wo228Rules.ClockAct(-121));
        Assert.Equal(1, Wo228Rules.ClockAct(124));
    }

    // ---------------------------------------------------------------- Phase 2: the rejoin

    private static Wo228Rules.LoadView View(string s)
    {
        Assert.True(Wo228Rules.TryParseLoad("join " + s, out string why, out var v));
        Assert.Equal("join", why);
        return v;
    }

    [Fact]
    public void TheGatesAnswerParses()
    {
        var v = View("world=1 m=0 d=1 figs=0,2 hit=-1 fighit=3200");
        Assert.True(v.World);
        Assert.False(v.SelfMode);
        Assert.True(v.SelfDanger);
        Assert.True(v.SelfFight);
        Assert.True(v.FigureFight);
        Assert.False(v.SelfHitFresh);
        Assert.True(v.HitFresh);            // a figure was hit 3.2 s ago
        Assert.False(View("world=1 m=0 d=0 figs=- hit=10000 fighit=-1").HitFresh);   // the gate's own 10 s
        Assert.True(View("world=1 m=0 d=0 figs=- hit=9999 fighit=-1").SelfHitFresh);
        Assert.True(Wo228Rules.TryParseLoad("exit-to-menu world=0 m=0 d=0 figs=- hit=-1 fighit=-1", out string w2, out var none));
        Assert.Equal("exit-to-menu", w2);
        Assert.False(none.World);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("join ok")]
    [InlineData("join world=1 m=0 d=0 figs=- hit=-1")]
    [InlineData("join world=2 m=0 d=0 figs=- hit=-1 fighit=-1")]
    [InlineData("join world=1 m=0 d=0 figs=x hit=-1 fighit=-1")]
    [InlineData("join world=1 m=0 d=0 figs=- hit=-2 fighit=-1")]
    [InlineData("jo\"in world=1 m=0 d=0 figs=- hit=-1 fighit=-1")]
    public void ABadGateAnswerIsRefused(string? arg) => Assert.False(Wo228Rules.TryParseLoad(arg, out _, out _));

    /// <summary>The field: two of the host's NPCs fought each other, their copies stood in the joiner's skirmish, the host held the world
    /// for the join -- the gate waited 141 s for a fight that could not end.</summary>
    [Fact]
    public void AJoinNeverWaitsOnAFightThatCannotEnd()
    {
        var fight = View("world=1 m=0 d=1 figs=- hit=-1 fighit=-1");
        var quiet = View("world=1 m=0 d=0 figs=- hit=-1 fighit=-1");
        // it is ended here, once; then the flags are waited out, 12 s at the most
        Assert.Equal(Wo228Rules.LoadAct.EndFights, Wo228Rules.LoadStep(true, fight, mine: false, ended: false, 0, 0).Act);
        Assert.Equal(Wo228Rules.LoadAct.Wait, Wo228Rules.LoadStep(true, fight, false, ended: true, 300, 300).Act);
        Assert.Equal(Wo228Rules.LoadAct.Go, Wo228Rules.LoadStep(true, quiet, false, true, 800, 800).Act);
        Assert.Equal(Wo228Rules.LoadAct.GoBound, Wo228Rules.LoadStep(true, fight, false, true, 11_700, Wo228Rules.JoinFightBoundMs).Act);
        // a real fight of his own ends the same way for a join: the world it is in is the one the host replaced
        Assert.Equal(Wo228Rules.LoadAct.EndFights, Wo228Rules.LoadStep(true, fight, mine: true, false, 0, 0).Act);
        // never a give-up for a join
        Assert.NotEqual(Wo228Rules.LoadAct.GiveUp, Wo228Rules.LoadStep(true, fight, true, true, 400_000, 400_000).Act);
        Assert.True(Wo228Rules.JoinFightBoundMs < 15_000);   // the bar: "listed" to the load's start under 15 s
    }

    [Fact]
    public void AHitIsWaitedOutAndAJoinIsBounded()
    {
        var hit2 = View("world=1 m=0 d=0 figs=- hit=2000 fighit=-1");
        Assert.Equal(Wo228Rules.LoadAct.Wait, Wo228Rules.LoadStep(true, hit2, false, false, 0, 0).Act);          // nothing to end: the quiet is waited
        Assert.Equal(Wo228Rules.LoadAct.Go, Wo228Rules.LoadStep(true, View("world=1 m=0 d=0 figs=- hit=10000 fighit=-1"), false, false, 0, 8000).Act);
        Assert.Equal(Wo228Rules.LoadAct.GoBound, Wo228Rules.LoadStep(true, hit2, false, false, 0, 12_000).Act);
    }

    [Fact]
    public void AnotherLoadStillWaitsForThisPlayersOwnFight()
    {
        var fight = View("world=1 m=1 d=1 figs=- hit=-1 fighit=-1");
        var figure = View("world=1 m=0 d=0 figs=0 hit=-1 fighit=-1");
        // his own fight: the gate as it was (three minutes, then nothing is loaded)
        Assert.Equal(Wo228Rules.LoadAct.Wait, Wo228Rules.LoadStep(false, fight, mine: true, false, 0, 5000).Act);
        Assert.Equal(Wo228Rules.LoadAct.GiveUp, Wo228Rules.LoadStep(false, fight, true, false, 0, Wo177Rules.MaxWaitMs).Act);
        // a hit on him a moment ago makes the fight his
        Assert.Equal(Wo228Rules.LoadAct.Wait, Wo228Rules.LoadStep(false, View("world=1 m=0 d=1 figs=- hit=1500 fighit=-1"), mine: false, false, 0, 0).Act);
        // not his: ended here, the flags waited out for 6 s at the most
        Assert.Equal(Wo228Rules.LoadAct.EndFights, Wo228Rules.LoadStep(false, fight, mine: false, false, 0, 0).Act);
        Assert.Equal(Wo228Rules.LoadAct.EndFights, Wo228Rules.LoadStep(false, figure, false, false, 0, 0).Act);   // the partner's figure fights someone
        Assert.Equal(Wo228Rules.LoadAct.Wait, Wo228Rules.LoadStep(false, fight, false, true, 1000, 1300).Act);
        Assert.Equal(Wo228Rules.LoadAct.GoBound, Wo228Rules.LoadStep(false, fight, false, true, Wo228Rules.NotMineBoundMs, 6300).Act);
        // no world: no fight is possible
        Assert.Equal(Wo228Rules.LoadAct.Go, Wo228Rules.LoadStep(false, View("world=0 m=0 d=0 figs=- hit=-1 fighit=-1"), true, false, 0, 0).Act);
    }

    [Fact]
    public void TheHostsLineSaysWhatThePartnerWaitsOn()
    {
        Assert.Contains("ending a fight", Wo228Rules.WaitingOnText(Wo228Rules.WhereEndsFight, 4));
        Assert.Contains("hit a moment ago", Wo228Rules.WaitingOnText(Wo228Rules.WhereAfterHit, 4));
        Assert.Null(Wo228Rules.WaitingOnText("world", 4));
        Assert.Null(Wo228Rules.WaitingOnText("loading", 4));
        // W203's join progress takes a word of letters, 16 at the most
        foreach (string w in new[] { Wo228Rules.WhereEndsFight, Wo228Rules.WhereAfterHit })
        {
            Assert.True(Wo204Rules.TryParseJoinProgress(Wo204Rules.JoinProgressText(0x1234abcd, w, 7), out uint jid, out string where, out int secs));
            Assert.Equal((0x1234abcdu, w, 7), (jid, where, secs));
        }
    }

    [Fact]
    public void AJoinersCopyOfASceneFollowsTheHostsWhoeverBeganFirst()
    {
        // run p1m-look1: the joiner's copy began at 26.097, the host's "runs" message arrived at 26.870 (sent at 19.667)
        Assert.False(Wo194Rules.IsFollower(26_097, 26_870));                       // WO-194's rule: not the follower
        Assert.True(Wo228Rules.Follows(true, true, false, 26_097, 26_870));        // the joiner hears the host: it follows
        Assert.True(Wo228Rules.Follows(true, true, false, 26_097, 0));             // a clock sample came before the "runs" message
        Assert.False(Wo228Rules.Follows(true, false, true, 19_667, 19_000));       // the host follows no one
        Assert.False(Wo228Rules.Follows(false, true, false, 26_097, 26_870));      // the switch off: WO-194's rule as it was
        Assert.True(Wo228Rules.Follows(false, false, true, 19_667, 19_000));
        Assert.True(Wo228Rules.Follows(true, false, false, 5000, 4000));           // two players, neither the other's host: as it was
    }

    [Fact]
    public void TheOtherCharactersEmptyOutfitIsWhatHeWears()
    {
        Assert.False(Wo228Rules.EmptyOutfitWorn(true, true, 1));    // one empty read may be a failed one
        Assert.True(Wo228Rules.EmptyOutfitWorn(true, true, 2));
        Assert.False(Wo228Rules.EmptyOutfitWorn(true, false, 5));   // Henry: an empty read is never an outfit (WO-59)
        Assert.False(Wo228Rules.EmptyOutfitWorn(false, true, 5));   // the switch off
    }

    [Fact]
    public void TheHostsSceneClockGoesOutWhateverTheJoinerAnswered()
    {
        Assert.True(Wo228Rules.ClockAlways(true, true, true));        // run p1r-run4: the joiner answered "a bystander", then played it
        Assert.False(Wo228Rules.ClockAlways(false, true, true));      // the switch off: WO-194's rule as it was
        Assert.False(Wo228Rules.ClockAlways(true, false, true));      // a joiner's clock goes only to a partner known to play it
        Assert.False(Wo228Rules.ClockAlways(true, true, false));      // a scene never announced (a crime scene, no partner)
        Assert.True(Wo228Rules.PartnerByClock(true, true, 1000, 0, 255));
        Assert.False(Wo228Rules.PartnerByClock(false, true, 1000, 0, 255));
        Assert.False(Wo228Rules.PartnerByClock(true, false, 1000, 0, 255));   // a sample for another scene
        Assert.False(Wo228Rules.PartnerByClock(true, true, 0, 0, 255));       // this copy has not begun
        Assert.False(Wo228Rules.PartnerByClock(true, true, 1000, 2000, 255)); // or is over
        Assert.False(Wo228Rules.PartnerByClock(true, true, 1000, 0, 1));      // the partner is known already
    }

    [Fact]
    public void AListeningCutShortIsJoinedAgainWhileTheConversationStands()
    {
        Assert.True(Wo228Rules.ListenAgain("silence", 0));     // run p1o-look1: the host's game stood for 3 s
        Assert.True(Wo228Rules.ListenAgain("fault", 0));
        Assert.True(Wo228Rules.ListenAgain("scene", 3));
        Assert.True(Wo228Rules.ListenAgain("lost", 0));
        Assert.False(Wo228Rules.ListenAgain("end", 0));        // the conversation's own end
        Assert.False(Wo228Rules.ListenAgain("cancel", 0));     // this player's own key
        Assert.False(Wo228Rules.ListenAgain("combat", 0));
        Assert.False(Wo228Rules.ListenAgain("menu", 0));
        Assert.False(Wo228Rules.ListenAgain("load", 0));
        Assert.False(Wo228Rules.ListenAgain("silence", Wo228Rules.ListenRejoinMax));   // bounded
        // mp_w228_listen_bark: the script's last gate refused the listen for a talk of this player's own (the final build's chain run:
        // a hunger bark 20 ms before the listen cost the whole 210 s conversation) -- asked again; the retry's gate waits for a real talk
        Assert.False(Wo228Rules.ListenAgain("own-talk", 0));
        Assert.True(Wo228Rules.ListenAgain("own-talk", 0, ownTalkToo: true));
        Assert.False(Wo228Rules.ListenAgain("own-talk", Wo228Rules.ListenRejoinMax, ownTalkToo: true));
        Assert.False(Wo228Rules.ListenAgain("cancel", 0, ownTalkToo: true));
        Assert.Contains("w228_listen_bark", W228Switch.AgentNames);
        Assert.True(W228Switch.Default("w228_listen_bark"));
    }

    [Fact]
    public void AnActivityTheDllDidNotTakeIsOwedAndGivenAgain()
    {
        Assert.Contains("w228_apply_again", W228Switch.AgentNames);
        // runs p1r-run2 / p1r-run4: "sitting@060C276130075A97" answered "not armed" as the joiner arrived at the prison, never given again
        Assert.True(Wo228Rules.ApplyOwed(true, taken: false, rowIsNone: false));
        Assert.False(Wo228Rules.ApplyOwed(true, taken: true, rowIsNone: false));    // taken: nothing owed
        Assert.False(Wo228Rules.ApplyOwed(true, taken: false, rowIsNone: true));    // no activity: a DLL that took nothing holds nothing
        Assert.False(Wo228Rules.ApplyOwed(false, taken: false, rowIsNone: false));  // the twin: lost, as 0.66.0
        Assert.True(Wo228Rules.ApplyAgain(true, 0));
        Assert.True(Wo228Rules.ApplyAgain(true, Wo228Rules.ApplyAgainMax - 1));
        Assert.False(Wo228Rules.ApplyAgain(true, Wo228Rules.ApplyAgainMax));        // bounded: a body that is not the DLL's to place
        Assert.False(Wo228Rules.ApplyAgain(false, 0));
        int total = 0;
        for (int i = 0; i < Wo228Rules.ApplyAgainMax; i++) total += Wo228Rules.ApplyAgainDelayMs(i);
        Assert.InRange(total, 60_000, 120_000);   // the bench: the joiner's game stood 10-30 s behind for half a minute at the prison
        Assert.Equal(1000, Wo228Rules.ApplyAgainDelayMs(0));
    }

    [Fact]
    public void ACheckpointNeverOverrulesAChangeTheHostMadeAfterIt()
    {
        Assert.Contains("w228_cp_order", W228Switch.AgentNames);
        Assert.Contains("w228_own_body", W228Switch.AgentNames);
        // run p1n-look1: the checkpoint was taken after the host's change #14 (sent as 15); the host changed waitForBergov in #15
        Assert.True(Wo228Rules.CheckpointEntryStale(true, 15, 15));
        Assert.True(Wo228Rules.CheckpointEntryStale(true, 15, 22));
        Assert.False(Wo228Rules.CheckpointEntryStale(true, 15, 14));    // changed before the checkpoint: the checkpoint knows it
        Assert.False(Wo228Rules.CheckpointEntryStale(true, 15, 0));     // the host never sent a change of it
        Assert.False(Wo228Rules.CheckpointEntryStale(true, 0, 15));     // a host that does not say where its checkpoint stands: as it was
        Assert.False(Wo228Rules.CheckpointEntryStale(false, 15, 15));   // the switch off: the field's fault (corrected back to 8)
        Assert.True(Wo228Rules.CheckpointSettleMs >= 2000);
    }

    [Fact]
    public void TheModsOwnLinesStayOffWhileTheStoryMovesThePlayer()
    {
        Assert.Contains("w228_clear_view", W228Switch.AgentNames);
        Assert.Contains("w228_figure_as", W228Switch.AgentNames);
        Assert.True(Wo228Rules.Carried(true, true, -1, false));          // the host plays another character
        Assert.True(Wo228Rules.Carried(true, false, 12_000, false));     // he did until 12 s ago
        Assert.False(Wo228Rules.Carried(true, false, 31_000, false));
        Assert.True(Wo228Rules.Carried(true, false, -1, true));          // a cutscene of the host's ran lately
        Assert.False(Wo228Rules.Carried(true, false, -1, false));        // ordinary play: the mod's toasts are drawn
        Assert.False(Wo228Rules.Carried(false, true, 0, true));          // the switch off: as it was

        var b = new Wo228Rules.Board();
        Assert.False(b.Lately(1000, k => k == 'I', 20_000));
        b.On(Wo228Rules.StagePlays, 'I', "s1", 1000);
        Assert.True(b.Lately(90_000, k => k == 'I', 20_000));            // it still runs
        Assert.False(b.Lately(90_000, k => k == 'F', 20_000));           // a fader is no cutscene
        b.On(Wo228Rules.StageEnded, 'I', "s1", 100_000);
        b.On(Wo228Rules.StageDone, 'I', "s1", 101_000);
        Assert.True(b.Lately(115_000, k => k == 'I', 20_000));           // over for 14 s
        Assert.False(b.Lately(125_000, k => k == 'I', 20_000));          // over for 24 s
    }

    [Fact]
    public void TheListenerIsBroughtToAConversationTheStoryMovedTheHostTo()
    {
        Assert.True(Wo228Rules.ListenPlaces(true, false, 1000, 577f));    // run p1h-look1: the prison's first talk, 577 m away
        Assert.False(Wo228Rules.ListenPlaces(false, false, 5000, 577f));  // an everyday talk of the host far away: this player stays where he is
        Assert.False(Wo228Rules.ListenPlaces(true, true, 5000, 577f));    // once per conversation
        Assert.False(Wo228Rules.ListenPlaces(true, false, 900, 577f));    // the mod's own first try has its second
        Assert.False(Wo228Rules.ListenPlaces(true, false, 5000, 20f));    // near enough to listen from where he stands
    }

    [Fact]
    public void WhileTheHostPlaysAnotherCharacterHenryTakesNoSeat()
    {
        var sit = ActivityState.None with { Stance = ActivityState.Sitting, StanceObj = 0x0D33C6E6531E801C };   // run p1j-look1: the other character's seat
        Assert.True(Wo228Rules.SeatInStretch(true, true, sit).IsNone);
        Assert.Equal(sit, Wo228Rules.SeatInStretch(true, false, sit));    // Henry's own seat on any other day
        Assert.Equal(sit, Wo228Rules.SeatInStretch(false, true, sit));    // the switch off: as it was (the host's story stood still)
        var crouch = ActivityState.None with { Stance = ActivityState.Crouch };
        Assert.Equal(crouch, Wo228Rules.SeatInStretch(true, true, crouch));   // no seat: nothing changed
        Assert.True(Wo228Rules.SeatInStretch(true, true, ActivityState.None).IsNone);
    }

    [Fact]
    public void AFollowersCopyIsNotJumpedInItsFirstSeconds()
    {
        Assert.True(Wo228Rules.JumpTooEarly(true, 2.0));     // run p1i-look1: the jump at 2.0 s
        Assert.True(Wo228Rules.JumpTooEarly(true, 7.9));
        Assert.False(Wo228Rules.JumpTooEarly(true, 8.0));
        Assert.False(Wo228Rules.JumpTooEarly(false, 2.0));   // the switch off: the rule as it was
    }

    [Fact]
    public void TheHoldSaysNothingForItsFirstSecondsAndThenWhatHappens()
    {
        // the maintainer's correction: a gap between two scenes of a stretch is not a message
        Assert.Equal("", Wo228Rules.HoldLineAt(true, 0));
        Assert.Equal("", Wo228Rules.HoldLineAt(true, Wo228Rules.HoldLineAfterMs - 1));
        Assert.Equal(Wo228Rules.HoldLine, Wo228Rules.HoldLineAt(true, Wo228Rules.HoldLineAfterMs));
        Assert.DoesNotContain("held", Wo228Rules.HoldLine, StringComparison.OrdinalIgnoreCase);
        // the twin (mp_w228_listen off): the order's first line, at once
        Assert.Equal(Wo228Rules.HoldLineOld, Wo228Rules.HoldLineAt(false, 0));
        Assert.Contains("w228_listen", W228Switch.AgentNames);
        Assert.True(W228Switch.Default("w228_listen"));
    }

    [Fact]
    public void Phase4_The_conversations_depth_of_field_goes_to_the_listener_as_numbers_only()
    {
        // the starter's mod: "cid active focus_m range blur blend"
        Assert.Equal("v1|348|1|2.35|0.8|1|1000", Wo228Rules.DofText("348 1 2.35 0.80 1.00 1000.00"));
        Assert.Equal("v1|348|0|0|0|0|1", Wo228Rules.DofText("348 0 0.00 0.00 0.00 1.00"));
        Assert.Null(Wo228Rules.DofText("348 1 2.35 0.80 1.00"));                 // a field short
        Assert.Null(Wo228Rules.DofText("348 2 2.35 0.80 1.00 1.00"));            // the switch is 0 or 1
        Assert.Null(Wo228Rules.DofText("348 1 nan 0.80 1.00 1.00"));
        Assert.Null(Wo228Rules.DofText("348 1 -1 0.80 1.00 1.00"));
        Assert.Null(Wo228Rules.DofText("348 1 2.35 0.80 1.00 1.00) os.exit("));  // nothing but numbers ever reaches the other game's Lua
        Assert.Null(Wo228Rules.DofText(null));
        // the lane's text, and the listener's call
        Assert.True(Wo228Rules.TryParseDof("v1|348|1|2.35|0.8|1|1000", out int cid, out int active, out float focus, out float range, out float blur, out float blend));
        Assert.Equal((348, 1, 2.35f, 0.8f, 1f, 1000f), (cid, active, focus, range, blur, blend));
        Assert.False(Wo228Rules.TryParseDof("v1|348|1|2.35|0.8|1", out _, out _, out _, out _, out _, out _));
        Assert.False(Wo228Rules.TryParseDof("v2|348|1|2.35|0.8|1|1", out _, out _, out _, out _, out _, out _));
        Assert.False(Wo228Rules.TryParseDof("v1|348|1|x|0.8|1|1", out _, out _, out _, out _, out _, out _));
        Assert.False(Wo228Rules.TryParseDof("v1|348|1|2.35|0.8|1e9|1", out _, out _, out _, out _, out _, out _));
        Assert.Equal("if KCD2MP_W228Dof then KCD2MP_W228Dof(1, 348, 1, 2.35, 0.8, 1, 1000) end", Wo228Rules.DofLua(1, 348, 1, 2.35f, 0.8f, 1f, 1000f));
        Assert.Equal("dof", Protocol.ConvKindName(Protocol.ConvDof));
        Assert.Equal(15, Protocol.ConvDof);
    }

    [Fact]
    public void Phase4_The_speakers_places_in_the_starters_picture_go_to_the_listener_as_checked_rows()
    {
        Assert.Equal(17, Protocol.ConvPose);   // appended after the bystanders' kind
        Assert.Equal("pose", Protocol.ConvKindName(Protocol.ConvPose));
        // the DLL's answer (op 94 cmd 12): [seq:u32][count:u8][len:u16][text]
        static byte[] Answer(uint seq, int count, string text)
        {
            var b = new byte[7 + text.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b, seq);
            b[4] = (byte)count;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(5), (ushort)text.Length);
            System.Text.Encoding.ASCII.GetBytes(text, b.AsSpan(7));
            return b;
        }
        const string two = "Dude,2248.91,2025.03,105.90,2.069;ttkc_drozd,2240.34,2020.37,105.06,-1.073";
        var got = Wo228Rules.ParsePoses(Answer(7, 2, two));
        Assert.NotNull(got);
        Assert.Equal((7u, 2, two), got!.Value);
        Assert.Equal((1u, 0, ""), Wo228Rules.ParsePoses(Answer(1, 0, ""))!.Value);   // no twin: the empty list
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, two)));                        // the count does not fit the rows
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "kcd2mp_1,1.00,2.00,3.00,0.000")));          // never a player's figure by name
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "a\"b,1.00,2.00,3.00,0.000")));              // plain names only: it goes into a script call
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "ttkc_drozd,1.00,2.00,3.00")));              // five fields
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "ttkc_drozd,1e9,2.00,3.00,0.000")));         // digits, dot and minus only
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "ttkc_drozd,1.00,2.00,3.00,9.000")));        // a heading is an angle
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 2, "ttkc_drozd,1.00,2.00,3.00,0.000;ttkc_drozd,1.00,2.00,3.00,0.000")));   // one row a speaker
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 5, "a,1,2,3,0;b,1,2,3,0;c,1,2,3,0;d,1,2,3,0;e,1,2,3,0")));               // four speakers at most
        Assert.Null(Wo228Rules.ParsePoses([1, 2, 3]));
        // the lane's text and back; the listener's call is written out again by his own agent
        string text = Wo228Rules.PoseText(193, two);
        Assert.Equal("v1|193|" + two, text);
        Assert.True(Wo228Rules.TryParsePose(text, out int cid, out var rows));
        Assert.Equal(193, cid);
        Assert.Equal(2, rows.Length);
        Assert.Equal("ttkc_drozd", rows[1].Name);
        Assert.Equal(-1.073f, rows[1].Yaw, 3);
        Assert.Equal("if KCD2MP_W228Pose then KCD2MP_W228Pose(0, 193, \"" + two + "\") end", Wo228Rules.PoseLua(0, 193, rows));
        Assert.False(Wo228Rules.TryParsePose("v1|193|x\") os.exit() --,1,2,3,0", out _, out _));
        Assert.False(Wo228Rules.TryParsePose("v9|193|" + two, out _, out _));
        Assert.True(Wo228Rules.TryParsePose("v1|193|", out _, out var none) && none.Length == 0);
        // WO-233 Phase 4 D: the twin's whole-body fragment as a sixth field; the lane says v2 then; the script's call keeps five
        const string withFrag = "Dude,2248.91,2025.03,105.90,2.069,ADLG_Torturer_In;ttkc_drozd,2240.34,2020.37,105.06,-1.073";
        Assert.Equal((3u, 2, withFrag), Wo228Rules.ParsePoses(Answer(3, 2, withFrag))!.Value);
        string t2 = Wo228Rules.PoseText(5, withFrag);
        Assert.Equal("v2|5|" + withFrag, t2);
        Assert.True(Wo228Rules.TryParsePose(t2, out _, out var r2));
        Assert.Equal("ADLG_Torturer_In", r2[0].Frag);
        Assert.Equal("", r2[1].Frag);
        Assert.Equal("if KCD2MP_W228Pose then KCD2MP_W228Pose(0, 5, \"" + two + "\") end", Wo228Rules.PoseLua(0, 5, r2));
        Assert.False(Wo228Rules.TryParsePose("v1|5|" + withFrag, out _, out _));                       // a fragment is a v2 row
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "ttkc_drozd,1.00,2.00,3.00,0.000,a\"b")));      // plain fragment names only
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "ttkc_drozd,1.00,2.00,3.00,0.000,")));          // no empty sixth field
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "ttkc_drozd,1.00,2.00,3.00,0.000,A,B")));       // seven fields
        // WO-233 Phase 4 D (p4-tl2): the role's mood as a seventh field (the host adds it); the lane says v3 then; the script's call keeps five
        string withMood = Wo228Rules.WithMoods(withFrag, n => n == "Dude" ? "torturer" : n == "ttkc_drozd" ? "tortureVictim" : null);
        Assert.Equal("Dude,2248.91,2025.03,105.90,2.069,ADLG_Torturer_In,torturer;ttkc_drozd,2240.34,2020.37,105.06,-1.073", withMood);   // no fragment: no mood
        string t3 = Wo228Rules.PoseText(5, withMood);
        Assert.Equal("v3|5|" + withMood, t3);
        Assert.True(Wo228Rules.TryParsePose(t3, out _, out var r3));
        Assert.Equal(("ADLG_Torturer_In", "torturer"), (r3[0].Frag, r3[0].Mood));
        Assert.Equal(("", ""), (r3[1].Frag, r3[1].Mood));
        Assert.Equal("if KCD2MP_W228Pose then KCD2MP_W228Pose(0, 5, \"" + two + "\") end", Wo228Rules.PoseLua(0, 5, r3));
        Assert.False(Wo228Rules.TryParsePose("v2|5|" + withMood, out _, out _));                       // a mood is a v3 row
        Assert.Equal(withFrag, Wo228Rules.WithMoods(withFrag, _ => "neutral"));                         // no tag: nothing carried
        Assert.Equal(withFrag, Wo228Rules.WithMoods(withFrag, _ => "a\"b"));
        Assert.Null(Wo228Rules.ParsePoses(Answer(1, 1, "ttkc_drozd,1.00,2.00,3.00,0.000,ADLG_Listen,tortureVictim")));   // the DLL's: six at most
    }

    [Fact]
    public void Phase4_The_bystanders_out_of_the_starters_picture_go_to_the_listener_as_plain_names()
    {
        static byte[] Reply(uint seq, byte count, string text)
        {
            var b = new byte[7 + text.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b, seq);
            b[4] = count;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(5), (ushort)text.Length);
            System.Text.Encoding.ASCII.GetBytes(text, b.AsSpan(7));
            return b;
        }
        // the DLL's answer
        Assert.Equal((7u, 2, "extraGuards_trosky_soldiers_guards_2;ttkc_man_13"), Wo228Rules.ParseBystanders(Reply(7, 2, "extraGuards_trosky_soldiers_guards_2;ttkc_man_13")));
        Assert.Equal((8u, 0, ""), Wo228Rules.ParseBystanders(Reply(8, 0, "")));
        Assert.Null(Wo228Rules.ParseBystanders(Reply(9, 1, "a;b")));                       // the count is the names'
        Assert.Null(Wo228Rules.ParseBystanders(Reply(9, 1, "a\") os.exit(\"")));          // plain characters only
        Assert.Equal((9u, 1, "kcd2mp_1"), Wo228Rules.ParseBystanders(Reply(9, 1, "kcd2mp_1")));   // a partner's figure is a bystander too (mp_w228_cam_self)
        Assert.Null(Wo228Rules.ParseBystanders(Reply(9, 1, "kcd2mp_x")));                  // nothing else that begins like one
        Assert.Null(Wo228Rules.ParseBystanders(Reply(9, 1, "kcd2mp_1234")));
        Assert.Null(Wo228Rules.ParseBystanders(Reply(9, 1, "kcd2mp_")));
        Assert.Null(Wo228Rules.ParseBystanders(Reply(9, 1, "DialogTwin_ttkc_drozd")));     // never a twin
        Assert.Null(Wo228Rules.ParseBystanders(Reply(9, 2, "a;a")));                       // a name once
        Assert.Null(Wo228Rules.ParseBystanders([1, 2, 3]));
        Assert.Null(Wo228Rules.ParseBystanders(null));
        var cut = Reply(9, 1, "abc");
        Assert.Null(Wo228Rules.ParseBystanders(cut[..^1]));                                // a cut answer
        // the lane's text and the listener's call
        Assert.Equal("v1|348|a;b", Wo228Rules.HideText(348, "a;b"));
        Assert.True(Wo228Rules.TryParseHide("v1|348|extraGuards_trosky_soldiers_guards_2;ttkc_man_13", out int cid, out string[] names));
        Assert.Equal((348, 2, "ttkc_man_13"), (cid, names.Length, names[1]));
        Assert.True(Wo228Rules.TryParseHide("v1|348|", out _, out names));                 // nobody: everybody is drawn again
        Assert.Empty(names);
        Assert.False(Wo228Rules.TryParseHide("v2|348|a", out _, out _));
        Assert.False(Wo228Rules.TryParseHide("v1|x|a", out _, out _));
        Assert.False(Wo228Rules.TryParseHide("v1|348|a b", out _, out _));
        Assert.False(Wo228Rules.TryParseHide("v1|348|a\"); os.exit(\"", out _, out _));
        Assert.False(Wo228Rules.TryParseHide("v1|348|" + string.Join(';', Enumerable.Range(0, 25).Select(i => "n" + i)), out _, out _));   // 24 at most
        Assert.False(Wo228Rules.TryParseHide("v1|348|" + new string('a', 64), out _, out _));
        Assert.True(Wo228Rules.HideNameOk(new string('a', 63)));
        Assert.Equal("if KCD2MP_W228Hide then KCD2MP_W228Hide(1, 348, \"a;b\", 0) end", Wo228Rules.HideLua(1, 348, ["a", "b"]));
        Assert.Equal("if KCD2MP_W228Hide then KCD2MP_W228Hide(1, 348, \"\", 0) end", Wo228Rules.HideLua(1, 348, []));
        // mp_w228_cam_self: the listener's own figure in the starter's list = his own body is out of the starter's picture
        Assert.Equal(["a", "b"], Wo228Rules.HideWithoutSelf(["a", "kcd2mp_0", "b"], 0, out bool self));
        Assert.True(self);
        Assert.Equal(["a", "kcd2mp_0", "b"], Wo228Rules.HideWithoutSelf(["a", "kcd2mp_0", "b"], 1, out self));   // another player's figure stays a bystander
        Assert.False(self);
        Assert.Equal("if KCD2MP_W228Hide then KCD2MP_W228Hide(1, 348, \"a\", 1) end", Wo228Rules.HideLua(1, 348, ["a"], true));
        Assert.True(Wo228Rules.FigureNameOk("kcd2mp_255"));
        Assert.False(Wo228Rules.FigureNameOk("kcd2mp_1\") os.exit(\""));
        Assert.Contains("w228_cam_self", W228Switch.AgentNames);
        Assert.True(W228Switch.Default("w228_cam_self"));
        Assert.Equal("hide", Protocol.ConvKindName(Protocol.ConvHide));
        Assert.Equal(16, Protocol.ConvHide);
    }
}
