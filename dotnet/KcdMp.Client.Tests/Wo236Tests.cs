// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Text;
using KcdMp.Client;
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo236Tests
{
    private static Wo203CamRules.CamSample Cam(int i) => new(i, i, 1, 2, 3, 0, 0, 0, 1, 1f, false, 0, 0, 0, 0);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(17, 1)]
    [InlineData(18, 2)]
    [InlineData(32, 2)]
    [InlineData(48, 3)]
    [InlineData(500, 3)]   // a long stall: the DLL's ring keeps the newest 48
    public void A_stall_of_the_listeners_game_never_makes_a_message_too_long(int waiting, int calls)
    {
        var all = Enumerable.Range(0, waiting).Select(i => ((long)i, Cam(i))).ToList();
        var cut = Wo203CamRules.Calls(all);
        Assert.Equal(calls, cut.Count);
        foreach (var c in cut) Assert.True(1 + Wo203CamRules.EncodeSamples(c).Length <= 1024);   // with the op's own byte
        Assert.Equal(all.TakeLast(48).Select(x => x.Item1), cut.SelectMany(c => c).Select(x => x.Item1));   // none lost, in order
    }

    [Fact]
    public void The_twin_the_old_cap_is_over_the_pipes_limit()
    {
        var cut = Wo203CamRules.Calls(Enumerable.Range(0, 32).Select(i => ((long)i, Cam(i))).ToList(), 32);
        Assert.True(Wo203CamRules.EncodeSamples(Assert.Single(cut)).Length > 1024);
    }

    [Fact]
    public void Bodies_are_bound_again_when_the_game_moves_nobody()
    {
        int beats = 0;
        Assert.False(Wo236Rules.HealDue(0, 118, beats, out beats));
        Assert.False(Wo236Rules.HealDue(0, 118, beats, out beats));
        Assert.True(Wo236Rules.HealDue(0, 118, beats, out beats));
        Assert.False(Wo236Rules.HealDue(136, 136, 2, out beats));
        Assert.Equal(0, beats);
        Assert.False(Wo236Rules.HealDue(0, 1, 9, out _));   // one body: a bind on its way is no loss
    }

    [Theory]
    [InlineData("Barbora.open_world.nextnextgenpunishment.arrestdialogue.straze__zatykaci_dialog", true)]
    [InlineData("Barbora.open_world.nextnextgenpunishment.second_arrest_before_new_punishment.cutscenehandler3", true)]
    [InlineData("Barbora.trosecko.cesta_na_semin.tour_na_semin.samotny_tour", false)]
    [InlineData("Barbora.open_world.shop.nextnextgenpunishment_x", false)]
    [InlineData(null, false)]
    public void An_arrest_is_known_by_its_quest_module(string? path, bool arrest) => Assert.Equal(arrest, Wo236Rules.IsPunishmentPath(path));

    [Fact]
    public void A_refused_arrest_step_is_never_asked_again_as_a_request()
    {
        Assert.False(Wo200Rules.FallsBack(Wo236Rules.OwnCrimeVerdict));
        Assert.Contains(Wo236Rules.OwnCrimeVerdict, Wo200Rules.AckVerdicts);
        Assert.True(Wo200Rules.FallsBack("refused-noport"));   // the twin: any other refusal goes out as requests
    }

    [Fact]
    public void A_listener_is_no_trespasser()
    {
        Assert.NotNull(Wo228Rules.TrespassExempt(true, false, false, 60_000, false, listening: true));
        Assert.Null(Wo228Rules.TrespassExempt(true, false, false, 60_000, false, listening: false));
    }

    [Fact]
    public void The_host_waits_longer_for_his_own_quests_finish_signal()
    {
        Assert.Equal(Wo228Rules.FinishAfterMs, Wo236Rules.FinishAfterMs(host: false));
        Assert.Equal(20_000, Wo236Rules.FinishAfterMs(host: true));
    }

    [Fact]
    public void A_listener_left_far_away_is_brought()
    {
        // field 12-17 18:50:08: 112 m from the host for 321 s, listening, nothing wanted any more (the one follow had been refused)
        Assert.Equal(Wo236Rules.PlaceAct.None, Wo236Rules.Decide(true, -1, 112, 1, null, -1));    // one tick: it may be a stale position
        Assert.Equal(Wo236Rules.PlaceAct.Place, Wo236Rules.Decide(true, -1, 112, 2, null, -1));
        Assert.Equal(Wo236Rules.PlaceAct.Wait, Wo236Rules.Decide(true, -1, 112, 9, null, 4000));   // just placed
        Assert.Equal(Wo236Rules.PlaceAct.None, Wo236Rules.Decide(true, -1, 12, 0, null, -1));
        Assert.Equal(Wo236Rules.PlaceAct.None, Wo236Rules.Decide(false, -1, 900, 99, null, -1));   // nobody asked, no talk: he is free
    }

    [Fact]
    public void A_blocked_move_waits_and_is_made_when_it_may()
    {
        Assert.Equal(Wo236Rules.PlaceAct.Wait, Wo236Rules.Decide(false, 5_000, 111, 5, "in a conversation of his own", -1));
        Assert.Equal(Wo236Rules.PlaceAct.Place, Wo236Rules.Decide(false, 60_000, 111, 60, null, -1));
        Assert.Equal(Wo236Rules.PlaceAct.Drop, Wo236Rules.Decide(false, 60_000, 6, 0, null, -1));    // he walked there himself
        Assert.Equal(Wo236Rules.PlaceAct.Drop, Wo236Rules.Decide(false, 200_000, 111, 99, null, -1)); // long ago: the players have gone on
    }

    [Theory]
    [InlineData("ttro_bergov", true)]
    [InlineData("a\");os.exit()--", false)]
    [InlineData("a b", false)]
    public void A_name_from_the_network_is_letters_digits_and_underscores(string name, bool ok)
    {
        byte[] n = Encoding.ASCII.GetBytes(name);
        byte[] body = [Protocol.ExtraKindMount, 1, (byte)n.Length, .. n, 0];
        Assert.True(ExtraCodec.TryDecode(body, out _, out var rows));
        Assert.Equal(ok ? 1 : 0, rows.Count);
        byte[] horse = [Protocol.ExtraKindMount, 1, 1, (byte)'a', (byte)n.Length, .. n];
        Assert.True(ExtraCodec.TryDecode(horse, out _, out rows));
        Assert.Equal(ok ? 1 : 0, rows.Count);
        byte[] two = [Protocol.ExtraKindMount, 2, (byte)n.Length, .. n, 0, 1, (byte)'b', 0];   // one bad name never takes the others with it
        Assert.True(ExtraCodec.TryDecode(two, out _, out rows));
        Assert.Contains(rows, r => r.Name == "b");
    }

    [Fact]
    public void Only_a_save_of_the_hosts_world_is_moved_out()
    {
        string host = WhsSave.SeedTag(1234);
        Assert.True(Wo236Rules.IsSaveOfWorld(1234, host));
        Assert.False(Wo236Rules.IsSaveOfWorld(99, host));     // the player's own playthrough
        Assert.False(Wo236Rules.IsSaveOfWorld(null, host));   // not readable: never touched
        Assert.False(Wo236Rules.IsSaveOfWorld(1234, null));
    }

    [Theory]
    [InlineData("1 grab man_3 refused alive", false)]
    [InlineData("1 grab man_3 refused far", false)]
    [InlineData("1 grab man_3 ok -", true)]
    [InlineData("1 grab man_3 refused off", null)]
    [InlineData("1 grab man_3 nottaken -", null)]
    [InlineData("1 put man_3 ok -", null)]
    [InlineData("alive", null)]
    [InlineData(null, null)]
    public void A_refused_pick_up_gives_the_body_back_to_the_stream(string? answer, bool? shown)
    {
        var a = Wo236Rules.CarryAnswer(answer);
        Assert.Equal(shown, a?.Shown);
        if (a is { } x) Assert.Equal("man_3", x.Body);
    }

    [Fact]
    public void A_left_over_death_loads_nothing()
    {
        Assert.True(Wo236Rules.JustDown(50_000, 40_000));
        Assert.False(Wo236Rules.JustDown(50_000, -1));            // never seen to go down (a partner who came back under the same number)
        Assert.False(Wo236Rules.JustDown(500_000, 40_000));       // a flag that stayed after its player was gone
        Assert.True(Wo236Rules.LoadDue(Protocol.RespawnReasonDeath, 9_000));
        Assert.True(Wo236Rules.LoadDue(Protocol.RespawnReasonExecution, 9_000));
        Assert.False(Wo236Rules.LoadDue(Protocol.RespawnReasonKnockdown, 9_000));   // a fist fight's end, whenever it comes
        Assert.False(Wo236Rules.LoadDue(Protocol.RespawnReasonDeath, 3_600_000));
        Assert.True(Wo236Rules.InHostsWorld(Protocol.LeashFlagInWorld | Protocol.LeashFlagDowned));
        Assert.False(Wo236Rules.InHostsWorld(Protocol.LeashFlagInWorld | Protocol.LeashFlagSeparate));
        Assert.False(Wo236Rules.InHostsWorld(Protocol.LeashFlagDowned));
    }

    [Fact]
    public void Both_dead_is_both_dead_at_the_same_moment()
    {
        var dead = Wo155Rules.Body.Death;
        Assert.True(Wo236Rules.BothDead(true, true, Protocol.RespawnReasonDeath, [dead]));
        Assert.True(Wo236Rules.BothDead(true, true, Protocol.RespawnReasonExecution, [dead, dead]));
        Assert.False(Wo236Rules.BothDead(true, true, Protocol.RespawnReasonDeath, [dead, Wo155Rules.Body.Up]));
        Assert.False(Wo236Rules.BothDead(true, true, Protocol.RespawnReasonDeath, [Wo155Rules.Body.Knocked]));   // a knockout is no death
        Assert.False(Wo236Rules.BothDead(true, true, Protocol.RespawnReasonKnockdown, [dead]));
        Assert.False(Wo236Rules.BothDead(true, false, Protocol.RespawnReasonDeath, [dead]));   // he is up again
        Assert.False(Wo236Rules.BothDead(false, true, Protocol.RespawnReasonDeath, [dead]));   // the joiner never loads for the host
        Assert.False(Wo236Rules.BothDead(true, true, Protocol.RespawnReasonDeath, []));        // alone
    }

    [Fact]
    public void A_speakers_hold_says_so_in_its_top_bit()
    {
        Assert.Equal(2000, Wo236Rules.HoldWord(2000, false));
        Assert.Equal(0x8000 | 2000, Wo236Rules.HoldWord(2000, true));
        Assert.Equal(0x7FFF, Wo236Rules.HoldWord(60_000, false));
    }

    [Theory]
    [InlineData("place=off", true)]
    [InlineData("place=maybe", false)]
    [InlineData("other=on", false)]
    [InlineData(null, false)]
    public void The_switches_are_checked(string? arg, bool ok) => Assert.Equal(ok, Wo236Rules.TryParseCfg(arg, out _, out _));
}
