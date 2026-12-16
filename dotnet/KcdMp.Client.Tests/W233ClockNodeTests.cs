// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233 w233_clock_node: the story's forced conversations (the engine's "(ForceDialogNode)" starts) open the conversation clock.
/// The lines are the 0.67.0 field joiner's own (12-15, conversation 387 at 20:24:12.254 and 187), cut after the souls and the flags: the
/// engine writes "forced = false" for every one of them, so the clock never opened and WO-167's stuck release ended the scene mid-talk.</summary>
public class W233ClockNodeTests
{
    private const string Report387 = "New dialogue 'Barbora.trosecko.nebakovPruzkum.zpatky_na_troskach.bergov__report_z_nebakovske_mise_a_start_m08.bergov__report_z_nebakovske_mise_a_start_m08 (normal - Id: 387) (ForceDialogNode)' is starting. Params: souls = 'Ex: Dude; Ex: tkop_ptacek; Ex: ttro_bergov' forced = false, forced decision = none";
    private const string Klara187 = "New dialogue 'Barbora.trosecko.nebakovPruzkum.na_nebakove.jindra_na_nebakove.raneni_a_devecka.sex_a_potom.devecka_klara__dialog_po_sexu.devecka_klara__dialog_po_sexu (normal - Id: 187) (ForceDialogNode)' is starting. Params: souls = 'Ex: Dude; Ex: tneb_klara' forced = false, forced decision = none";
    private const string Request381 = "New dialogue 'Barbora.trosecko.nebakovPruzkum.zpatky_na_troskach.jp__konec_cesty_a_report_bergovi (normal - Id: 381) (Actor::RequestDialog)' is starting. Params: souls = 'Ex: Dude; Ex: tkop_ptacek' forced = false, forced decision = none";
    private const string Greeting328 = "New dialogue 'Barbora.open_world.pozdravy.pozdravy_npc_muzmuz (ingame - Id: 328) (AI::RequestDialog)' is starting. Params: souls = 'Ex: Dude; Ex: ttro_man_25' forced = false, forced decision = none";
    private const string Monolog330 = "New dialogue 'Barbora.open_world.samomluva_obecna.remeslnik_samomluva_pri_prachi (ingame monolog - Id: 330) (AI::DoMonologue)' is starting. Params: souls = 'Ex: ttro_man_3' forced = true, forced decision = none";
    private const string NodeNoHenry = "New dialogue 'Barbora.trosecko.x.y (normal - Id: 400) (ForceDialogNode)' is starting. Params: souls = 'Ex: ttro_bergov; Ex: tkop_ptacek' forced = false, forced decision = none";
    private const string End387 = "[ID: 387] Dialog ending [Ex0: Dude Ex1: tkop_ptacek Ex2: ttro_bergov state: CLEANUP flags: 2114325]";

    [Fact]
    public void The_field_lines_parse_as_the_storys_forced_starts()
    {
        foreach (var l in new[] { Report387, Klara187 })
        {
            var d = Wo184Rules.Parse(l);
            Assert.Equal(Wo184Rules.DialogKind.Start, d.Kind);
            Assert.True(d.Dude);
            Assert.True(d.Node);
            Assert.False(d.Forced);   // the engine's own flag says false: the reason the clock never opened
            Assert.False(d.Monolog);
            Assert.False(d.Bark);
        }
        Assert.False(Wo184Rules.Parse(Request381).Node);
        Assert.False(Wo184Rules.Parse(Greeting328).Node);
    }

    [Fact]
    public void A_ForceDialogNode_start_opens_the_clock_and_its_end_closes_it()
    {
        var c = new Wo184Rules.ConversationClock();
        var e = c.Feed(Wo184Rules.Parse(Report387), 1_000, nodeStarts: true);
        Assert.True(e.Started);
        Assert.True(c.Running);
        Assert.Contains("ForceDialogNode", e.Why);
        Assert.False(c.Tick(1_000 + Wo184Rules.ConversationClock.NoStartMs + 1).Any);   // confirmed: no 5 s "no start" close
        var end = c.Feed(Wo184Rules.Parse(End387), 60_000, nodeStarts: true);
        Assert.True(end.Ended);
        Assert.False(c.Running);
    }

    [Fact]
    public void The_twin_switch_off_leaves_the_clock_shut_as_in_0_67_0()
    {
        var c = new Wo184Rules.ConversationClock();
        Assert.False(c.Feed(Wo184Rules.Parse(Report387), 1_000, nodeStarts: false).Any);
        Assert.False(c.Feed(Wo184Rules.Parse(Klara187), 2_000).Any);   // the default (old callers) is off
        Assert.False(c.Running);
    }

    [Fact]
    public void Greetings_monologues_and_conversations_without_Henry_never_open_it()
    {
        var c = new Wo184Rules.ConversationClock();
        foreach (var l in new[] { Greeting328, Monolog330, NodeNoHenry, Request381 })
            Assert.False(c.Feed(Wo184Rules.Parse(l), 1_000, nodeStarts: true).Started);
        Assert.False(c.Running);
    }

    [Fact]
    public void A_talk_already_open_is_confirmed_by_the_node_start_not_reopened()
    {
        var c = new Wo184Rules.ConversationClock();
        Assert.True(c.Ask("tkop_ptacek", 0).Started);
        var e = c.Feed(Wo184Rules.Parse(Report387), 500, nodeStarts: true);
        Assert.False(e.Any);
        Assert.True(c.Running);
        Assert.False(c.Tick(500 + Wo184Rules.ConversationClock.NoStartMs + 1).Any);
    }

    [Fact]
    public void The_switch_is_listed_on_by_default_and_the_twin_turns_it_off()
    {
        Assert.Contains("w233_clock_node", W233Switch.Names);
        Assert.True(W233Switch.Default("w233_clock_node"));
        Assert.True(W233Switch.TwinOff("w233_clock_node,w233_mark_odd", "w233_clock_node"));
        Assert.True(W233Switch.TwinOff("all", "w233_clock_node"));
        Assert.False(W233Switch.TwinOff("w233_mark_odd", "w233_clock_node"));
        Assert.False(W233Switch.TwinOff(null, "w233_clock_node"));
    }

    [Fact]
    public void The_bridge_feeds_the_clock_through_the_switch()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "AGENTS.md"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        string src = File.ReadAllText(Path.Combine(dir!, "dotnet", "KcdMp.Client", "GameBridge.Wo184.cs"));
        Assert.DoesNotContain("_w184Clock.Feed(", src);
        Assert.Equal(2, src.Split("Wo233ClockFeed(").Length - 1);
        // the script lists every switch the agent knows (mp_w233_status), each with its console switch
        string lua = File.ReadAllText(Path.Combine(dir!, "kdcmp", "Data", "Scripts", "Startup", "kdcmp.lua"));
        int help = lua.IndexOf("W233.HELP = {", StringComparison.Ordinal);
        Assert.True(help > 0);
        string table = lua[help..lua.IndexOf("    }", help, StringComparison.Ordinal)];
        foreach (string n in W233Switch.Names) Assert.Contains("        " + n + " = \"", table);
        Assert.Equal(W233Switch.Names.Length, table.Split(" = \"").Length - 1);
        Assert.Contains("System.AddCCommand(\"mp_w233_status\"", lua);
    }
}
