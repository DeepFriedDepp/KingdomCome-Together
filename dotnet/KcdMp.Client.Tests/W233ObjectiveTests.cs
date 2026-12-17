// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233 Phase 4 A (w233_obj_either): an objective finished by either player counts for both. The case is the 0.67.0 field's herb
/// objective (an engine item trigger over the joiner's inventory: &gt;= 4 herb_salvia -> SetCompleted, State 1 -> 2): WO-201 V.1 kept it
/// on the joiner's game and the host held it open until the quest moved on.</summary>
public class W233ObjectiveTests
{
    private const string Herb = "Barbora.trosecko.nebakovPruzkum.na_nebakove.jindra_na_nebakove.raneni_a_devecka.sber_bylin_a_odevzdani.sbirani_kytek.sbirani_kvetin.sezenByliny";
    private const int Quest = 29;   // the quest root's prefix length: only needs to be positive

    private static QuestChange Local(string port = "SetCompleted", int old = 1, int nw = 2, string type = "ProgressFailableAbortable", byte flags = QuestChange.FNotify | QuestChange.FOldOk | QuestChange.FNewOk, uint closure = 0) =>
        new(0, flags, old, nw, port, type, Herb, Quest, closure);

    [Fact] public void The_herb_objective_the_joiners_world_completes_is_asked() =>
        Assert.Null(W233ObjectiveRules.AsksVeto(Local(), inOwnConversation: false));

    [Fact] public void A_mirror_of_the_hosts_change_is_never_asked_back() =>
        Assert.Equal("mirror", W233ObjectiveRules.AsksVeto(Local(flags: (byte)(QuestChange.FNotify | QuestChange.FMirror)), false));

    [Fact] public void A_cascade_is_the_graphs_own_and_not_asked() =>
        Assert.Equal("cascade", W233ObjectiveRules.AsksVeto(Local(flags: (byte)(QuestChange.FNotify | QuestChange.FCascade)), false));

    [Fact] public void A_step_inside_a_closure_is_left_to_the_replay()
    {
        // the field's conversation 133: "prinesByliny SetCompleted 1->2 not asked -- inside replay 80000001" (agent.log 20:10:20.945)
        Assert.Equal("closure", W233ObjectiveRules.AsksVeto(Local(flags: (byte)(QuestChange.FNotify | QuestChange.FClosure), closure: 0x80000001), false));
    }

    [Fact] public void A_step_of_this_players_own_conversation_is_asked_by_the_existing_path() =>
        Assert.Equal("own-conversation", W233ObjectiveRules.AsksVeto(Local(), inOwnConversation: true));

    [Fact] public void A_silent_change_is_not_asked() =>
        Assert.Equal("silent", W233ObjectiveRules.AsksVeto(Local(flags: 0), false));

    [Theory]
    [InlineData("SetStarted", 0, 1)]       // a start is not a completion
    [InlineData("SetAborted", 1, 4)]       // an abort is the host's (the field's cascade of the quest's phase change)
    [InlineData("SetFailed", 1, 3)]
    [InlineData("SetCompleted", 2, 1)]     // dropping below 4 herbs reopens it: not asked
    [InlineData("SetCompleted", 0, 2)]     // never started here: not a step of the objective
    [InlineData("SetCompleted", 4, 2)]
    public void Only_started_to_completed_is_asked(string port, int old, int nw) =>
        Assert.NotNull(W233ObjectiveRules.AsksVeto(Local(port, old, nw), false));

    [Theory]
    [InlineData("")]
    [InlineData("Streaming")]
    [InlineData("TorturingPrisoner")]
    [InlineData("DiceState")]
    public void Only_the_journal_objective_type_is_asked(string type) =>
        Assert.Equal("not-an-objective", W233ObjectiveRules.AsksVeto(Local(type: type), false));

    [Fact] public void A_completion_through_another_port_is_not_asked() =>
        Assert.Equal("not-a-completion", W233ObjectiveRules.AsksVeto(Local(port: "SetDone"), false));

    [Fact] public void Only_the_reasons_worth_a_line_are_logged()
    {
        Assert.True(W233ObjectiveRules.WorthALine("closure"));
        Assert.True(W233ObjectiveRules.WorthALine("own-conversation"));
        Assert.True(W233ObjectiveRules.WorthALine("not-started-to-completed"));
        Assert.False(W233ObjectiveRules.WorthALine("mirror"));
        Assert.False(W233ObjectiveRules.WorthALine("cascade"));
        Assert.False(W233ObjectiveRules.WorthALine("not-an-objective"));
    }

    [Fact] public void The_hosts_guard_is_the_joiners_old_value_for_a_completion_only()
    {
        Assert.True(W233ObjectiveRules.HostIfFrom("SetCompleted", 1, 2));
        Assert.False(W233ObjectiveRules.HostIfFrom("SetCompleted", 0, 2));
        Assert.False(W233ObjectiveRules.HostIfFrom("SetCompleted", 1, 1));
        Assert.False(W233ObjectiveRules.HostIfFrom("SetDone", 1, 2));
        Assert.False(W233ObjectiveRules.HostIfFrom("Exec", 1, 2));
        Assert.False(W233ObjectiveRules.HostIfFrom("", 1, 2));
    }

    [Fact] public void The_request_text_round_trips_and_the_host_reads_the_same_completion()
    {
        var c = Local();
        string text = Wo137Rules.RequestText(c);
        Assert.True(Wo137Rules.TryParseRequestText(text, out var back));
        Assert.Equal(Herb, back.Path);
        Assert.Equal("SetCompleted", back.Port);
        Assert.Equal(1, back.Old);
        Assert.Equal(2, back.New);
        Assert.Equal(Quest, back.QuestLen);
        Assert.True(W233ObjectiveRules.HostIfFrom(back.Port, back.Old, back.New));
        // the joiner sends the closure bit cleared and no request is a mirror or a cascade: the ordinary judge applies
        Assert.False(back.Mirror);
        Assert.False(back.Cascade);
    }

    [Fact] public void The_host_judge_applies_a_joiner_that_is_where_the_host_is_and_refuses_otherwise()
    {
        // the field: the host kept the objective open (value 1) while the joiner went 1 -> 2
        Assert.Equal(Wo137Rules.Verdict.Apply, Wo137Rules.Judge(true, 1, 1, 2));
        Assert.Equal(Wo137Rules.Verdict.Already, Wo137Rules.Judge(true, 2, 1, 2));    // the host's own world finished it first
        Assert.Equal(Wo137Rules.Verdict.Refused, Wo137Rules.Judge(true, 4, 1, 2));    // the quest moved on (aborted)
        Assert.Equal(Wo137Rules.Verdict.Refused, Wo137Rules.Judge(true, 0, 1, 2));    // not started there
    }

    [Fact] public void Only_the_new_switch_lets_the_step_past_the_receive_only_rule()
    {
        // twin: the receive-only rule (WO-201 V.1) holds this step back; only the new switch lets it through
        Assert.False(Wo201Rules.ReceiveOnlyAsks(fromOwnConversation: false, Herb));
        Assert.Null(W233ObjectiveRules.AsksVeto(Local(), false));
    }

    [Fact] public void The_switch_ships_on_and_is_listed()
    {
        Assert.Contains(W233ObjectiveRules.Switch, W233Switch.Names);
        Assert.True(W233Switch.Default(W233ObjectiveRules.Switch));
        Assert.True(W233Switch.TwinOff("w233_obj_either,w233_hide_calm", "w233_obj_either"));
        Assert.False(W233Switch.TwinOff("w233_hide_calm", "w233_obj_either"));
    }

    [Fact] public void The_log_lines_carry_the_tag_the_state_and_the_reason()
    {
        string a = W233ObjectiveRules.AskedLine(Herb, 1, 2);
        Assert.StartsWith("W233-OBJ joiner asked:", a);
        Assert.Contains("sezenByliny SetCompleted 1->2", a);
        Assert.StartsWith("W233-OBJ joiner kept:", W233ObjectiveRules.KeptLine(Herb, 1, 2, "closure"));
        string h = W233ObjectiveRules.HostLine("refused", Herb, 1, 2, 4, "the quest moved on");
        Assert.StartsWith("W233-OBJ host refused:", h);
        Assert.Contains("(host value 4)", h);
    }

    // ---- the completions this world made while the world loaded (DLL op 10): bench p4-oj1, the field's 20:22 rejoin ----

    private static byte[] Reply(params (int Old, int New, int QuestLen, byte Flags, string Type, string Path)[] es)
    {
        var b = new List<byte> { (byte)es.Length };
        foreach (var e in es)
        {
            b.AddRange(BitConverter.GetBytes(e.Old)); b.AddRange(BitConverter.GetBytes(e.New));
            b.AddRange(BitConverter.GetBytes((ushort)e.QuestLen)); b.Add(e.Flags);
            b.Add((byte)e.Type.Length); b.AddRange(System.Text.Encoding.ASCII.GetBytes(e.Type));
            b.AddRange(BitConverter.GetBytes((ushort)e.Path.Length)); b.AddRange(System.Text.Encoding.ASCII.GetBytes(e.Path));
        }
        return b.ToArray();
    }

    [Fact]
    public void The_dlls_reply_is_read_entry_by_entry()
    {
        var l = W233ObjectiveRules.ParseOffline(Reply((1, 2, Quest, 1, "ProgressFailableAbortable", Herb), (1, 2, 12, 0, "ProgressFailableAbortable", "Barbora.x.y")));
        Assert.NotNull(l);
        Assert.Equal(2, l!.Count);
        Assert.Equal(new W233ObjectiveRules.Offline(1, 2, Quest, 1, "ProgressFailableAbortable", Herb), l[0]);
        Assert.Equal("Barbora.x.y", l[1].Path);
        Assert.Equal(12, l[1].QuestLen);
    }

    [Fact] public void An_empty_reply_is_no_objective() => Assert.Empty(W233ObjectiveRules.ParseOffline([0])!);

    [Fact]
    public void A_cut_or_overlong_reply_is_refused()
    {
        var full = Reply((1, 2, Quest, 1, "ProgressFailableAbortable", Herb));
        Assert.Null(W233ObjectiveRules.ParseOffline(full[..^3]));
        Assert.Null(W233ObjectiveRules.ParseOffline([.. full, 7]));
        Assert.Null(W233ObjectiveRules.ParseOffline([]));
    }

    private static W233ObjectiveRules.Offline Loaded(int old = 1, int nw = 2, string type = "ProgressFailableAbortable") => new(old, nw, Quest, 1, type, Herb);

    [Fact] public void The_herb_objective_the_join_completed_is_asked_while_it_stands() =>
        Assert.Null(W233ObjectiveRules.OfflineAsksVeto(Loaded(), 2));

    [Fact] public void One_the_catch_up_put_back_is_not_asked() =>
        Assert.Equal("no longer stands here (value 1)", W233ObjectiveRules.OfflineAsksVeto(Loaded(), 1));

    [Fact] public void One_that_cannot_be_read_now_is_not_asked() =>
        Assert.Equal("unread now", W233ObjectiveRules.OfflineAsksVeto(Loaded(), null));

    [Fact]
    public void Only_an_objectives_own_start_to_completion_is_asked()
    {
        Assert.Equal("not-an-objective", W233ObjectiveRules.OfflineAsksVeto(Loaded(type: "int"), 2));
        Assert.Equal("not-started-to-completed", W233ObjectiveRules.OfflineAsksVeto(Loaded(old: 0), 2));
        Assert.Equal("not-started-to-completed", W233ObjectiveRules.OfflineAsksVeto(Loaded(nw: 4), 2));
    }

    [Fact]
    public void The_lines_say_what_was_asked_and_why_not()
    {
        Assert.StartsWith("W233-OBJ joiner asked: " + Herb + " SetCompleted 1->2", W233ObjectiveRules.OfflineAskedLine(Herb));
        Assert.Contains("while the world loaded", W233ObjectiveRules.OfflineAskedLine(Herb));
        Assert.EndsWith("not asked (unread now)", W233ObjectiveRules.OfflineKeptLine(Herb, "unread now"));
    }
}
