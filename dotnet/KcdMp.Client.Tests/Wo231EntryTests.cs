// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Client;
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo231EntryTests
{
    [Fact]
    public void The_embedded_list_is_there_and_holds_the_named_places()
    {
        Assert.True(Wo231EntryRules.Count > 700, $"{Wo231EntryRules.Count} story places");
        // the healer's room's step (WO-230's field) and the race's finish (cesta_na_nebakov)
        Assert.True(Wo231EntryRules.IsStoryPlace("Barbora.trosecko.naTroskach.hibernovana_cast.u_tomase.areatrigger2", "OnEnter"));
        Assert.True(Wo231EntryRules.IsStoryPlace("Barbora.trosecko.nebakovPruzkum.trosky_a_cesta_na_nebakov.cesta_na_nebakov.zavod_s_ptackem.areatrigger1", "OnAllEnter"));
        // the same trigger, a port that is not its story port; and a trigger the sort could not place: each player's own
        Assert.False(Wo231EntryRules.IsStoryPlace("Barbora.trosecko.naTroskach.hibernovana_cast.u_tomase.areatrigger2", "OnLeave"));
        Assert.False(Wo231EntryRules.IsStoryPlace("Barbora.trosecko.hrac_v_lokaci.areatrigger2", "OnAllEnter"));
        Assert.False(Wo231EntryRules.IsStoryPlace(null, "OnEnter"));
        Assert.False(Wo231EntryRules.IsStoryPlace("Barbora.trosecko.naTroskach.hibernovana_cast.u_tomase.areatrigger2", "OnMatch"));
    }

    [Fact]
    public void Parse_reads_lines_and_skips_comments()
    {
        var d = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        Wo231EntryRules.Parse("# a comment\nbarbora.a.b.areatrigger1\tOnEnter,OnLeave\r\n\nbad line\n", d);
        Assert.Single(d);
        Assert.True(Wo231EntryRules.IsStoryPlace(d, "Barbora.A.b.areatrigger1", "onleave"));
        Assert.False(Wo231EntryRules.IsStoryPlace(d, "Barbora.A.b.areatrigger1", "OnAllEnter"));
    }

    [Fact]
    public void The_ask_round_trips_and_refuses_junk()
    {
        string t = Wo231EntryRules.AskText("OnEnter", "Barbora.trosecko.naTroskach.hibernovana_cast.u_tomase.areatrigger2");
        Assert.True(Wo231EntryRules.TryParseAsk(t, out var port, out var path));
        Assert.Equal("OnEnter", port);
        Assert.Equal("Barbora.trosecko.naTroskach.hibernovana_cast.u_tomase.areatrigger2", path);
        Assert.False(Wo231EntryRules.TryParseAsk("OnMatch Barbora.a.b", out _, out _));
        Assert.False(Wo231EntryRules.TryParseAsk("OnEnter not-a-path", out _, out _));
        Assert.False(Wo231EntryRules.TryParseAsk("reset", out _, out _));
        Assert.False(Wo231EntryRules.TryParseAsk(null, out _, out _));
    }

    [Fact]
    public void The_ask_kind_is_new_and_the_sub_is_seven()
    {
        byte[] used = [Protocol.QuestAskRequest, Protocol.QuestAskTalk, Protocol.QuestAskResync, Protocol.QuestAskOwnHorse, Protocol.QuestAskOutPortReplay,
                       Protocol.QuestAskHorseBags, Protocol.QuestAskBagAnswer, Protocol.QuestAskRouteUse];
        Assert.DoesNotContain(Wo231EntryRules.AskKind, used);
        Assert.Equal(7, W231Switch.Wo228SubEntry);
        Assert.NotEqual(W231Switch.Wo228SubTalk, W231Switch.Wo228SubEntry);
    }
}

public class Wo231StepTests
{
    [Fact]
    public void The_step_once_answer_never_counts_as_ran_and_stops_continuations()
    {
        Assert.Equal("refused-step-once", Wo231Rules.StepOnceVerdict);
        Assert.True(Wo200Rules.FallsBack(Wo231Rules.StepOnceVerdict));   // the continuation of that replay is not sent
        string ack = Wo200Rules.AckText(0x8000000Cu, Wo231Rules.StepOnceVerdict, -1, "Barbora.trosecko.nebakovPruzkum.raneni_a_devecka.devecka_klarka__prioritni_leceni");
        Assert.True(Wo200Rules.TryParseAckText(ack, out uint c, out string v, out _, out _));
        Assert.Equal(0x8000000Cu, c);
        Assert.Equal(Wo231Rules.StepOnceVerdict, v);
    }
}
