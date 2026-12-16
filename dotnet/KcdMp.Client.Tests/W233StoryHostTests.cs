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
