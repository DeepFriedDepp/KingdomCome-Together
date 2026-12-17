// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233 Phase 2 (w233_story_host): the host's word to the joiner (bus letter V), the joiner's held copy, the leader's answer.
/// The path is the 0.67.0 field's forced report (the game's own quest node names).</summary>
public class W233StoryHostTests
{
    private const string Report = "Barbora.trosecko.nebakovPruzkum.zpatky_na_troskach.bergov__report_z_nebakovske_mise_a_start_m08.bergov__report_z_nebakovske_mise_a_start_m08";

    [Fact]
    public void The_hosts_word_fits_the_bus_and_reads_back()
    {
        string t = Wo233Rules.LedText(Report, 0x01000009);
        Assert.True(t.Length <= Protocol.W164TextMax, t);
        Assert.True(Wo233Rules.IsStoryOp(t));
        Assert.True(Wo233Rules.TryParseLed(t, out uint h, out uint cl, out string tail));
        Assert.Equal(Wo233Rules.PathHash(Report), h);
        Assert.Equal(0x01000009u, cl);
        Assert.StartsWith("bergov__report", tail);
        Assert.False(Wo233Rules.TryParseLed("V x 1 2", out _, out _, out _));
        Assert.False(Wo233Rules.TryParseLed("V l 12 01000009 x", out _, out _, out _));
        Assert.False(Wo233Rules.IsStoryOp("Y w 1.0 2.0 3.0"));
        Assert.False(Wo231Rules.IsTalkOp(t));
        Assert.False(Wo228Rules.IsStageOp(t));
        Assert.False(Wo194Rules.IsIngameOp(t));
    }

    [Fact]
    public void Another_path_is_another_hash()
    {
        Assert.NotEqual(Wo233Rules.PathHash(Report), Wo233Rules.PathHash(Report + "x"));
        Assert.Equal(Wo233Rules.PathHash(Report), Wo233Rules.PathHash(string.Concat(Report)));
    }

    [Fact]
    public void The_joiners_held_copy_drops_on_the_word_and_plays_without_it()
    {
        Assert.False(Wo233Rules.HeldFate(0, 750));                       // the word came first (the field: 0.75 s before his fader ended)
        Assert.False(Wo233Rules.HeldFate(3_000, 10));                    // the word came while it was held
        Assert.Null(Wo233Rules.HeldFate(3_000, -1));                     // still waiting
        Assert.True(Wo233Rules.HeldFate(Wo233Rules.JoinerWaitMs, -1));   // no word: his own game plays it (as before 0.67.2)
        Assert.True(Wo233Rules.HeldFate(Wo233Rules.JoinerWaitMs, Wo233Rules.NoticeKeepMs + 1));   // an old word for the same talk is no word
    }

    [Fact]
    public void The_bodies_match_the_dlls_layout()
    {
        var b = Wo233Rules.HostedBody(W233Switch.Wo228SubHosted, 0, Report);
        Assert.Equal(9, b[0]);
        Assert.Equal(0, b[1]);
        Assert.Equal(Report.Length, BitConverter.ToUInt16(b, 2));
        Assert.Equal(4 + Report.Length, b.Length);   // the DLL: len (with the op byte) == 5 + pathLen
        var d = Wo233Rules.DlgBody(W233Switch.Wo228SubDlg, W233Switch.DlgPick, 2);
        Assert.Equal(new byte[] { 8, 3, 2, 0, 0, 0 }, d);   // the DLL: len (with the op byte) == 7
        Assert.Equal(400 + 4, Wo233Rules.HostedBody(9, 1, new string('a', 500)).Length);
    }

    [Fact]
    public void The_hosts_own_confirm_is_no_choice_while_the_leader_decides()
    {
        Assert.True(Wo233Rules.SelectedIsChoice(false, false, -1, -1, 1));    // not led: as before
        Assert.False(Wo233Rules.SelectedIsChoice(true, false, -1, -1, 1));    // led, no pick: the host's own (held)
        Assert.False(Wo233Rules.SelectedIsChoice(true, false, 0, 200, 1));    // led, the leader picked another row
        Assert.True(Wo233Rules.SelectedIsChoice(true, false, 1, 200, 1));     // the leader's pick taken
        Assert.False(Wo233Rules.SelectedIsChoice(true, false, 1, 25_000, 1)); // a stale pick
        Assert.True(Wo233Rules.SelectedIsChoice(true, true, -1, -1, 2));      // the host may answer
    }

    [Fact]
    public void The_host_may_answer_after_30_s_or_when_the_leader_is_not_there()
    {
        Assert.False(Wo233Rules.HostMay(29_999, true, 60_000));
        Assert.True(Wo233Rules.HostMay(W233Switch.HostMayMs, true, 60_000));
        Assert.False(Wo233Rules.HostMay(-1, true, 600_000));                  // no options up
        Assert.False(Wo233Rules.HostMay(-1, false, Wo233Rules.LeaderAbsentMs - 1));
        Assert.True(Wo233Rules.HostMay(-1, false, Wo233Rules.LeaderAbsentMs));
    }

    [Fact]
    public void The_switch_is_listed_and_rides_in_the_native_word()
    {
        Assert.Contains("w233_story_host", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_story_host"));
        Assert.Equal(1u << 30, W233Switch.NativeBits(n => n == "w233_story_host"));
        Assert.Equal(0u, W233Switch.NativeBits(_ => false));
        Assert.Equal(0u, W233Switch.NativeBits(n => n != "w233_story_host") & W233Switch.NativeStoryHost);   // Phase 3's duel bits ride there too
    }

    [Fact]
    public void The_reward_switch_is_listed_and_rides_in_its_own_bit()
    {
        Assert.Contains("w233_story_reward", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_story_reward"));
        Assert.Equal(1u << 15, W233Switch.NativeBits(n => n == "w233_story_reward"));
        Assert.Equal(0u, W233Switch.NativeStoryReward & W233Switch.NativeStoryHost);
        Assert.True(W233Switch.TwinOff("w233_story_reward", "w233_story_reward"));
        Assert.Equal((byte)10, W233Switch.Wo228SubReward);
    }

    [Fact]
    public void The_profile_switch_is_listed_on_and_rides_in_the_words_last_free_bit()
    {
        Assert.Contains("w233_profile_fast", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_profile_fast"));
        Assert.Equal(1u << 31, W233Switch.NativeBits(n => n == "w233_profile_fast"));
        // no other WO-233 bit, and none of WO-232's (22-29) or WO-233 P3's (12-14)
        Assert.Equal(0u, W233Switch.NativeProfileFast & (W233Switch.NativeStoryHost | W233Switch.NativeStoryReward | 0x3FC0_7000u));
        Assert.True(W233Switch.TwinOff("w233_profile_fast", "w233_profile_fast"));
    }

    [Fact]
    public void The_host_ff_switch_is_listed_on_and_rides_outside_wo228s_own_bits()
    {
        Assert.Contains("w233_host_ff", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_host_ff"));
        Assert.Equal(1u << 11, W233Switch.NativeBits(n => n == "w233_host_ff"));
        Assert.Equal(0u, W233Switch.NativeHostFF & ((1u << 11) - 1));   // wo228.h kBitsAll: KCDMP_TEST_W228_OFF=all leaves it alone
        Assert.Equal(0u, W233Switch.NativeHostFF & (W233Switch.NativeProfileFast | W233Switch.NativeStoryHost | W233Switch.NativeStoryReward | 0x3FC0_7000u));
    }

    [Fact]
    public void A_partners_new_seat_waits_for_this_games_scene_and_nothing_else_does()
    {
        // bench p2-kj2, the host at 01:39:07.571: kcd2mp_1 -> sitting obj=0864CD03D75DADFA owns=1, 0.5 s before the host's content ended
        var spot = new ActivityState(ActivityState.Sitting, 0, 0x0864CD03D75DADFAul, ActivityState.NoUnstance, 0, ActivityState.NoMinigame, 0, ActivityState.FlagOwnsPos);
        var bench = spot with { StanceObj = 0x1111 };
        var getUp = ActivityState.None with { Unstance = 5, UnstanceObj = 0x2222 };
        Assert.True(Wo233Rules.SeatWaitsForScene(true, true, ActivityState.None, spot));     // the Klara case
        Assert.True(Wo233Rules.SeatWaitsForScene(true, true, bench, spot));                  // another seat is a new seat too
        Assert.True(Wo233Rules.SeatWaitsForScene(true, true, ActivityState.None, getUp));    // an unstance owns a spot as well
        Assert.False(Wo233Rules.SeatWaitsForScene(true, true, spot, spot));                  // the seat the figure has stays
        Assert.False(Wo233Rules.SeatWaitsForScene(true, true, spot, ActivityState.None));    // standing up never waits
        Assert.False(Wo233Rules.SeatWaitsForScene(true, false, ActivityState.None, spot));   // no scene of this game: as before
        Assert.False(Wo233Rules.SeatWaitsForScene(false, true, ActivityState.None, spot));   // the twin: as before
        Assert.Contains("w233_scene_seat", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_scene_seat"));
        Assert.Equal(0u, W233Switch.NativeBits(n => n == "w233_scene_seat"));   // the agent's own rule: no DLL bit
    }

    [Fact]
    public void The_seat_order_switch_rides_in_the_wo225_word()
    {
        // bench p2-kj4: Klara's copy got no seat order for 8.3 s while her host NPC sat -- w233_seat_host, bit 25 of WO-225's word (wo225.h
        // kBitW233SeatHost): WO-228's word has no free bit, and W225Switch's own bits stop at 24
        Assert.Contains("w233_seat_host", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_seat_host"));
        Assert.Equal(1u << 25, W233Switch.Native225Bits(n => n == "w233_seat_host"));
        Assert.Equal(0u, W233Switch.Native225Bits(_ => false));
        Assert.Equal(0u, W233Switch.NativeBits(n => n == "w233_seat_host"));      // not in WO-228's word
        Assert.Equal(0u, W225Switch.NativeBits(_ => true) & W233Switch.Native225Bits(_ => true));   // no WO-225 bit taken twice
        Assert.True(W233Switch.TwinOff("w233_seat_host,w233_scene_seat", "w233_seat_host"));
    }

    [Fact]
    public void The_talk_tail_switch_rides_in_the_wo225_word()
    {
        // bench p2-kj4: Klara's own schedule moved her copy 36 m 0.14 s after her talk here ended -- w233_talk_tail, bit 26 of WO-225's word
        Assert.Contains("w233_talk_tail", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_talk_tail"));
        Assert.Equal(1u << 26, W233Switch.Native225Bits(n => n == "w233_talk_tail"));
        Assert.Equal((1u << 25) | (1u << 26) | (1u << 27), W233Switch.Native225Bits(_ => true));   // 27: w233_scene_once (Phase 5 A)
        Assert.Equal(0u, W233Switch.NativeBits(n => n == "w233_talk_tail"));
        Assert.Equal(0u, W225Switch.NativeBits(_ => true) & W233Switch.Native225Bits(_ => true));
    }

    [Fact]
    public void The_join_first_switch_is_the_agents_own()
    {
        // bench p2-rr1 (a stale WO-231 placement put the leader back 141 m off) and p2-rh1 (placed 2.2 s after the offer): w233_join_first
        Assert.Contains("w233_join_first", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_join_first"));
        Assert.Equal(0u, W233Switch.NativeBits(n => n == "w233_join_first"));
        Assert.Equal(0u, W233Switch.Native225Bits(n => n == "w233_join_first"));
        Assert.True(W233Switch.TwinOff("w233_join_first", "w233_join_first"));
    }

    [Fact]
    public void A_listener_the_story_moved_far_from_is_placed_at_the_offer()
    {
        // bench p2-rh1: the host's Fader moved him 145 m, his story conversation started 2 ms later; this player stood 151 m off
        Assert.True(Wo228Rules.ListenPlaces(true, false, 0, 151f, atOnce: true));     // w233_join_first: at the offer
        Assert.False(Wo228Rules.ListenPlaces(true, false, 0, 151f));                  // the old rule: the script's first try has its second
        Assert.False(Wo228Rules.ListenPlaces(true, false, 400, 27f, atOnce: true));   // within the script's 30 m: its own try may succeed
        Assert.True(Wo228Rules.ListenPlaces(true, false, 1000, 27f, atOnce: true));   // ... and after its second the old rule places him
        Assert.False(Wo228Rules.ListenPlaces(false, false, 0, 577f, atOnce: true));   // an everyday talk of the host far away: he stays
        Assert.False(Wo228Rules.ListenPlaces(true, true, 0, 577f, atOnce: true));     // once per conversation
    }

    [Theory]
    [InlineData("Barbora.trosecko.nebakovPruzkum.storyProgressReward")]
    [InlineData("Barbora.trosecko.nebakovPruzkum.zpatky_na_troskach.bergov__report_z_nebakovske_mise_a_start_m08.malePodezdreni")]
    public void A_reward_path_goes_over_the_bus_and_back(string path)
    {
        string text = Wo233Rules.RewardText(path);
        Assert.True(Wo233Rules.IsStoryOp(text));
        Assert.True(Wo233Rules.TryParseReward(text, out string back));
        Assert.Equal(path, back);
        Assert.False(Wo233Rules.TryParseSkip(text, out _));
        Assert.False(Wo233Rules.TryParseLed(text, out _, out _, out _));
        Assert.False(Wo233Rules.TryParseBring(text, out _, out _, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("V r ")]
    [InlineData("V r nodots")]
    [InlineData("V r a.b c.d")]
    [InlineData("V s 12")]
    public void A_bad_reward_text_is_refused(string? text) => Assert.False(Wo233Rules.TryParseReward(text, out _));

    [Fact]
    public void The_hosts_take_is_one_path_a_line()
    {
        Assert.Empty(Wo233Rules.RewardPaths(null));
        Assert.Empty(Wo233Rules.RewardPaths(""));
        Assert.Equal(new[] { "a.b.c", "d.e" }, Wo233Rules.RewardPaths("a.b.c\nd.e\n"));
        Assert.True(Wo233Rules.RewardTailMs >= 10_000);
    }

    [Fact]
    public void A_kept_line_is_read_from_the_hosts_take()
    {
        const string dlg = "Barbora.trosecko.nebakovPruzkum.zpatky_na_troskach.bergov__report_z_nebakovske_mise_a_start_m08";
        var lines = Wo233Rules.RewardPaths($"{dlg}.codexKat\nS {dlg} seq126 OTA_Z_BERGOVA\n");
        Assert.False(Wo233Rules.TryParseLineRecord(lines[0], out _, out _, out _));
        Assert.True(Wo233Rules.TryParseLineRecord(lines[1], out string d, out string s, out string r));
        Assert.Equal((dlg, "seq126", "OTA_Z_BERGOVA"), (d, s, r));
        Assert.False(Wo233Rules.TryParseReward("V r S x", out _));
        Assert.False(Wo233Rules.TryParseLineRecord("S a.b c", out _, out _, out _));
        Assert.False(Wo233Rules.TryParseLineRecord("S ab c d", out _, out _, out _));
        Assert.False(Wo233Rules.TryParseLineRecord("S a.b c.d e", out _, out _, out _));
    }

    [Fact]
    public void A_lines_reputation_goes_to_its_roles_npc_in_the_leaders_game()
    {
        var roles = new Dictionary<string, string> { ["OTA_Z_BERGOVA"] = "ttro_bergov", ["PTACEK"] = "tkop_ptacek" };
        string[] npcs = ["tkop_ptacek", "ttro_bergov"];
        Assert.Equal(("ttro_bergov", "tkop_ptacek,ttro_bergov"), Wo233Rules.LineTarget("OTA_Z_BERGOVA", roles, npcs));
        Assert.Equal(("-", "tkop_ptacek,ttro_bergov"), Wo233Rules.LineTarget("-", roles, npcs));          // no role: every NPC, as the host's
        Assert.Equal(("?", "tkop_ptacek,ttro_bergov"), Wo233Rules.LineTarget("ZAJATEC", roles, npcs));    // not known: the XP only
        Assert.Equal(("?", "tkop_ptacek,ttro_bergov"), Wo233Rules.LineTarget("OTA_Z_BERGOVA", null, npcs));
        Assert.Equal(("tkop_ptacek", "tkop_ptacek"), Wo233Rules.LineTarget("PTACEK", null, ["tkop_ptacek"]));   // one NPC needs no map
        Assert.Equal(("?", "-"), Wo233Rules.LineTarget("PTACEK", null, []));
    }

    [Fact]
    public void The_path_letters_are_let_past_the_bus_budget_and_nothing_else_is()
    {
        string reward = Wo233Rules.RewardText(Report[..Report.LastIndexOf('.')] + ".codexKat");
        string line = Wo233Rules.LineText(Report[..Report.LastIndexOf('.')], "henry_chce_vyslech_po_zlym", "ttro_bergov", "tkop_ptacek,ttro_bergov");
        string mem = Wo233Memory.Text(Report, "henry_chce_vyslech_po_zlym");
        foreach (string t in new[] { reward, line, mem })
        {
            Assert.True(t.Length > Protocol.W164TextMax, t);   // why the budget had to move: 0.67.2's first build refused these
            Assert.True(Wo233Rules.IsLongText(t) && t.Length <= Wo233Rules.LongTextMax && Wo233Rules.LongTextMax <= Protocol.W164WireTextMax, t);
        }
        Assert.False(Wo233Rules.IsLongText(Wo233Rules.LedText(Report, 1)));
        Assert.False(Wo233Rules.IsLongText(Wo233Rules.SkipText(4)));
    }

    [Fact]
    public void A_line_goes_over_the_bus_and_back()
    {
        string text = Wo233Rules.LineText("a.b.c", "seq4", "ttro_bergov", "tkop_ptacek,ttro_bergov");
        Assert.Equal("V q a.b.c seq4 ttro_bergov tkop_ptacek,ttro_bergov", text);
        Assert.True(Wo233Rules.TryParseLine(text, out string job));
        Assert.Equal("a.b.c seq4 ttro_bergov tkop_ptacek,ttro_bergov", job);
        Assert.False(Wo233Rules.TryParseLine("V q a.b.c seq4 x", out _));
        Assert.False(Wo233Rules.TryParseLine("V q a.b.c seq4  x y", out _));
        Assert.False(Wo233Rules.TryParseLine("V q abc seq4 x y", out _));
        Assert.False(Wo233Rules.TryParseLine("V r a.b.c", out _));
        Assert.False(Wo233Rules.TryParseLine(null, out _));
        Assert.False(Wo233Rules.TryParseReward(text, out _));
        Assert.False(Wo233Memory.TryParse(text, out _, out _));
    }

    [Fact]
    public void The_led_conversations_changes_are_the_leaders()
    {
        const uint led = 0xC000_0012u, own = 0x8000_0012u, replay = 0x0100_0009u;
        Assert.True(Wo233Rules.IsLedClosure(led));
        Assert.False(Wo233Rules.IsLedClosure(own));
        Assert.False(Wo233Rules.IsLedClosure(replay));
        Assert.False(Wo233Rules.IsLedClosure(0x4000_0001u));   // the mark rides only on a local capture
        Assert.True(Wo233Rules.LedChangeIsMine(true, true, true, led, 60_000));
        Assert.False(Wo233Rules.LedChangeIsMine(false, true, true, led, 60_000));   // the host
        Assert.False(Wo233Rules.LedChangeIsMine(true, false, true, led, 60_000));   // the twin
        Assert.False(Wo233Rules.LedChangeIsMine(true, true, false, led, 60_000));   // not a conversation's change
        Assert.False(Wo233Rules.LedChangeIsMine(true, true, true, own, 60_000));    // the host's own talk
        Assert.False(Wo233Rules.LedChangeIsMine(true, true, true, led, -1));        // this joiner held no copy: not his
        Assert.False(Wo233Rules.LedChangeIsMine(true, true, true, led, Wo233Rules.LeaderKeepMs + 1));
    }

    [Fact]
    public void The_leaders_skip_is_a_bus_letter_with_the_conversation()
    {
        string t = Wo233Rules.SkipText(387);
        Assert.Equal("V s 387", t);
        Assert.True(Wo233Rules.IsStoryOp(t));
        Assert.True(Wo233Rules.TryParseSkip(t, out int cid));
        Assert.Equal(387, cid);
        Assert.False(Wo233Rules.TryParseLed(t, out _, out _, out _));
        Assert.False(Wo233Rules.TryParseSkip("V s -1", out _));
        Assert.False(Wo233Rules.TryParseSkip("V s x", out _));
        Assert.False(Wo233Rules.TryParseSkip(Wo233Rules.LedText("a.b.c", 1), out _));
    }

    [Fact]
    public void The_leader_is_brought_to_the_place_the_hosts_fader_put_him()
    {
        string t = Wo233Rules.BringText(2443.47f, 2627.01f, 222.61f);
        Assert.Equal("V b 2443.47 2627.01 222.61", t);
        Assert.True(Wo233Rules.IsStoryOp(t));
        Assert.True(Wo233Rules.TryParseBring(t, out float x, out float y, out float z));
        Assert.Equal(2443.47f, x, 2);
        Assert.Equal(2627.01f, y, 2);
        Assert.Equal(222.61f, z, 2);
        // not a skip, not a notice; the other letters are not a bring
        Assert.False(Wo233Rules.TryParseSkip(t, out _));
        Assert.False(Wo233Rules.TryParseLed(t, out _, out _, out _));
        Assert.False(Wo233Rules.TryParseBring(Wo233Rules.SkipText(3), out _, out _, out _));
        Assert.False(Wo233Rules.TryParseBring("V b 1 2", out _, out _, out _));
        Assert.False(Wo233Rules.TryParseBring("V b 1 2 NaN", out _, out _, out _));
        Assert.False(Wo233Rules.TryParseBring("V b 1 2 3 4", out _, out _, out _));
        // the twin: a host walk is not a fader's jump
        Assert.True(Wo233Rules.BringJumpM > 10f);
    }

    [Fact]
    public void The_leaders_skip_lives_in_the_games_own_skip_superaction()
    {
        const string supers = "<keybinds>\r\n" +
            "\t<superaction name=\"skip_dialog\" ui_group=\"general\" keyboard=\"writeable\">\r\n\t\t<action name=\"cutscene_skip\" map=\"cutscene\" />\r\n" +
            "\t\t<action name=\"dialog_skip\" map=\"dialog\" />\r\n\t\t<control input=\"space\" controller=\"keyboard\" />\r\n\t</superaction>\r\n</keybinds>\r\n";
        string? m = supers;
        foreach (var (sup, act) in KeybindPak.ListenSkipActions)
        {
            m = KeybindPak.MergeIntoSuperaction(m!, sup, KeybindPak.ListenLine(act, sup), [act], out string why);
            Assert.True(m is not null, sup + ": " + why);
        }
        var doc = new System.Xml.XmlDocument();
        doc.LoadXml(m!);
        Assert.NotNull(doc.SelectSingleNode("//superaction[@name='skip_dialog']/action[@name='kcd2mp_listen_skip'][@map='kcd2mp_listen']"));
        Assert.NotNull(doc.SelectSingleNode("//superaction[@name='skip_dialog']/action[@name='kcd2mp_listen_skip'][@map='dialog']"));
        Assert.Equal(1, doc.SelectNodes("//control")!.Count);   // the key stays the game's
        Assert.Contains("kcd2mp_listen_skip", KeybindPak.DialogActions);
    }
}

public class W233JoinLiveTests
{
    [Fact]
    public void A_line_still_spoken_when_the_listener_joins_goes_live_and_a_finished_one_does_not()
    {
        // p2-rmt: the first line began at 40.193, the join landed at 40.664 (471 ms later); a report line lasts seconds
        Assert.True(Wo233Rules.LiveAtJoin(40_664, 40_193, 3_500));
        Assert.False(Wo233Rules.LiveAtJoin(44_000, 40_193, 3_500));   // over before the join
        Assert.False(Wo233Rules.LiveAtJoin(40_664, 0, 3_500));        // no start known: an earlier line, as before
        Assert.False(Wo233Rules.LiveAtJoin(40_664, 40_193, 0));
        Assert.True(Wo233Rules.LiveAtJoin(40_000, 41_000, 3_500));    // a clock a second off still counts as spoken
        Assert.False(Wo233Rules.LiveAtJoin(30_000, 41_000, 3_500));   // a start far ahead of now is a bad stamp
    }
}

public class W233MemoryTests
{
    private const string Head = "Barbora.trosecko.nebakovPruzkum.zpatky_na_troskach.bergov__report_z_nebakovske_mise_a_start_m08.bergov__report_z_nebakovske_mise_a_start_m08";

    [Fact]
    public void The_engines_choice_row_gives_its_conversation_and_sequence()
    {
        // p2-rj5's host kcd.log, conversation 436's second decision
        var r = Wo233Memory.ParseChoiceRow($"[ID: 436] 3) {Head}.dec34.henry_mucit_nechce [used=false][priority=0]");
        Assert.NotNull(r);
        Assert.Equal(436, r!.Value.Cid);
        Assert.Equal($"{Head}.dec34.henry_mucit_nechce", r.Value.SeqPath);
        Assert.Equal("henry_mucit_nechce", Wo233Memory.SeqName(r.Value.SeqPath));
        Assert.StartsWith(Head + ".", r.Value.SeqPath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("[ID: 436] Dialog ending [Ex0: Dude]")]
    [InlineData("[ID: 436] DialogCommand-Cut: dialogId=436, who=HENRY")]
    [InlineData("[ID: x] 1) a.b [used=false]")]
    [InlineData("[ID: 436] a) a.b [used=false]")]
    [InlineData("[ID: 436] 1) nodots [used=false]")]
    [InlineData("Topic index '1' selected.")]
    public void Other_lines_are_not_choice_rows(string? line) => Assert.Null(Wo233Memory.ParseChoiceRow(line));

    /// <summary>p2-rf1: the DLL's take answers what fits in its 512-byte reply (the native side cuts there and keeps the rest). Five
    /// choices of the report: one take holds three; the leader's stance, the fourth, was never answered.</summary>
    [Fact]
    public void A_reply_of_512_bytes_holds_three_answers_and_the_host_takes_again_for_the_rest()
    {
        string[] names = { "seq113", "seq114", "henry_chce_vyslech_po_zlym", "henry_spis_mucit_nechce", "henry_mucit_nechce" };
        int[] res = { 0, 1, 0, 1, 0 };
        var lines = new List<string>();
        for (int i = 0; i < names.Length; i++) lines.Add($"{res[i]} {Head}|{names[i]}");
        // the DLL's take (wo200.cpp w233_ledger mode 2): whole lines while line + 2 bytes fit in the reply's 512
        static (string Reply, int Used) Take(List<string> q)
        {
            var sb = new System.Text.StringBuilder();
            int used = 0;
            for (; used < q.Count; used++) { if (sb.Length + q[used].Length + 2 >= 512) break; sb.Append(q[used]).Append('\n'); }
            return (sb.ToString(), used);
        }
        var first = Take(lines);
        Assert.Equal(3, first.Used);
        var answers = Wo233Memory.ParseAnswers(first.Reply);
        Assert.Equal(new[] { "henry_spis_mucit_nechce", "henry_mucit_nechce" }, Wo233Memory.Unanswered(names, Head, answers));
        var second = Take(lines.GetRange(first.Used, lines.Count - first.Used));
        answers.AddRange(Wo233Memory.ParseAnswers(second.Reply));
        Assert.Empty(Wo233Memory.Unanswered(names, Head, answers));
        Assert.Contains(answers, a => a.Name == "henry_spis_mucit_nechce" && a.Result == 1);
        // an answer of another dialogue's path is not an answer of this one
        Assert.Equal(new[] { "seq113" }, Wo233Memory.Unanswered(new[] { "seq113" }, Head, new[] { (1, "a.b.c", "seq113") }));
        Assert.True(Wo233Memory.MaxTakes >= 5);
    }

    [Fact]
    public void A_mark_goes_over_the_bus_and_back()
    {
        string t = Wo233Memory.Text(Head, "henry_chce_vyslech_po_zlym");
        Assert.True(Wo233Rules.IsStoryOp(t));
        Assert.True(Wo233Memory.TryParse(t, out string p, out string n));
        Assert.Equal(Head, p);
        Assert.Equal("henry_chce_vyslech_po_zlym", n);
        Assert.False(Wo233Rules.TryParseReward(t, out _));
        Assert.False(Wo233Rules.TryParseSkip(t, out _));
        Assert.False(Wo233Memory.TryParse("V u nodots name", out _, out _));
        Assert.False(Wo233Memory.TryParse("V u a.b c.d", out _, out _));
        Assert.False(Wo233Memory.TryParse("V u a.b", out _, out _));
        Assert.False(Wo233Memory.TryParse("V r a.b", out _, out _));
    }

    [Fact]
    public void The_body_is_the_dlls_layout()
    {
        var b = Wo233Memory.Body(Wo233Memory.ModeMark, "a.b", "seq1");
        Assert.Equal(new byte[] { 11, 1, 3, 0, (byte)'a', (byte)'.', (byte)'b', 4, (byte)'s', (byte)'e', (byte)'q', (byte)'1' }, b);
    }

    [Fact]
    public void The_reads_are_parsed_and_bad_lines_skipped()
    {
        var a = Wo233Memory.ParseAnswers($"1 {Head}|henry_chce_vyslech_po_zlym\n0 {Head}|henry_mucit_nechce\n-1 a.b|x\nbad\n2\n");
        Assert.Equal(3, a.Count);
        Assert.Equal((1, Head, "henry_chce_vyslech_po_zlym"), a[0]);
        Assert.Equal(0, a[1].Result);
        Assert.Equal(-1, a[2].Result);
        Assert.Empty(Wo233Memory.ParseAnswers(null));
    }

    [Fact]
    public void Open_world_talks_stay_each_games_own()
    {
        Assert.True(Wo233Memory.IsStory(Head));
        Assert.False(Wo233Memory.IsStory("Barbora.open_world.minihry.kostky.dialog"));
        Assert.False(Wo233Memory.IsStory(""));
        Assert.Contains(Wo233Memory.Switch, W233Switch.Names);
        Assert.True(W233Switch.Default(Wo233Memory.Switch));
    }
}
