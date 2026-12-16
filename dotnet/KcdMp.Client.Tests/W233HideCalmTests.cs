// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233 w233_hide_calm: the bystanders' list a listener's game hides changes at most once a second; the DLL's walk order is no
/// change. The names are the 0.67.0 field host's lists of 20:24:14-18 (game NPC names).</summary>
public class W233HideCalmTests
{
    [Fact]
    public void The_same_names_in_another_order_are_one_list()
    {
        string a = "ttro_katerina;ttro_man_25;ttro_man_22;ttro_man_61";
        string b = "ttro_man_61;ttro_man_22;ttro_katerina;ttro_man_25";
        Assert.Equal(Wo233Rules.SortedNames(a), Wo233Rules.SortedNames(b));
        Assert.Equal("", Wo233Rules.SortedNames(""));
        Assert.Equal("a;b", Wo233Rules.SortedNames("b;a;b;"));
        Assert.True(Wo228Rules.TryParseHide(Wo228Rules.HideText(387, Wo233Rules.SortedNames(a)), out int cid, out var names));
        Assert.Equal(387, cid);
        Assert.Equal(4, names.Length);
    }

    [Fact]
    public void A_changed_list_waits_a_second_and_a_new_talk_goes_at_once()
    {
        Assert.False(Wo233Rules.HideDue(false, true, 250));
        Assert.False(Wo233Rules.HideDue(false, true, 999));
        Assert.True(Wo233Rules.HideDue(false, true, 1_000));
        Assert.True(Wo233Rules.HideDue(true, true, 0));          // a new conversation or a new listener
        Assert.False(Wo233Rules.HideDue(false, false, 1_999));   // the same list: the 2 s repeat
        Assert.True(Wo233Rules.HideDue(false, false, 2_000));
    }

    [Fact]
    public void The_field_burst_becomes_at_most_one_list_a_second()
    {
        // the starter polls every 250 ms; the list changed at 0, 250, 500, 1400 ms (four lists in 1.4 s on 12-15)
        string[] at = ["a;b", "a;b;c", "b;a;c;d", "a;b;c;d;e"];
        long[] t = [0, 250, 500, 1_400];
        long sentAt = -10_000; string last = ""; var sent = new List<long>();
        for (long now = 0; now <= 4_000; now += 250)
        {
            int i = Array.FindLastIndex(t, x => x <= now);
            string names = Wo233Rules.SortedNames(at[i]);
            if (Wo233Rules.HideDue(sent.Count == 0, names != last, now - sentAt)) { sent.Add(now); sentAt = now; last = names; }
        }
        for (int i = 1; i < sent.Count; i++) Assert.True(sent[i] - sent[i - 1] >= Wo233Rules.HideCalmMs);
        Assert.Equal(Wo233Rules.SortedNames(at[^1]), last);   // the last list still arrives
    }

    [Fact]
    public void The_switch_is_listed() => Assert.Contains("w233_hide_calm", W233Switch.Names);
}
