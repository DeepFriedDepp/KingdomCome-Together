// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo229Tests
{
    [Fact]
    public void ThePlacementTriesThreeRingsOfEightStartingEast()
    {
        var c = Wo229Rules.Candidates(100f, 200f, 1.0f);
        Assert.Equal(24, c.Count);
        Assert.Equal(101f, c[0].X, 3); Assert.Equal(200f, c[0].Y, 3);         // the DLL's own first direction
        Assert.Equal(100f, c[2].X, 3); Assert.Equal(201f, c[2].Y, 3);         // a quarter turn on
        Assert.Equal(101.6f, c[8].X, 3);                                         // the second ring, 0.6 m further
        Assert.Equal(102.2f, c[16].X, 3);                                        // the third, 1.2 m further
    }

    [Fact]
    public void TheScriptsArgumentStaysShortAndInvariant()
    {
        var c = Wo229Rules.Candidates(2425.03f, 2655.08f, 1.0f);
        string a = Wo229Rules.CandidateArg(198.58f, c);
        Assert.StartsWith("198.58;2426.03,2655.08;", a);
        Assert.Equal(25, a.Split(';').Length);
        Assert.True(Uri.EscapeDataString(a).Length < 1200);   // far below the console's ~2,100 encoded characters
        Assert.DoesNotContain(" ", a);
    }

    [Fact]
    public void APickAnswerGivesTheFreeSpotsInOrderAndWhatIsElsewhere()
    {
        var (free, refused) = Wo229Rules.ParsePick("1=naTroskach_coalCart+geometry 2=free 3=fault 4=free bad x=free");
        Assert.Equal(new[] { 1, 3 }, free);
        Assert.Equal(2, refused.Count);
        Assert.Equal((0, "naTroskach_coalCart+geometry"), refused[0]);
        Assert.Equal((2, "fault"), refused[1]);
        var (f2, r2) = Wo229Rules.ParsePick("timeout");
        Assert.Empty(f2); Assert.Empty(r2);   // no answer: the caller takes the old way
    }

    [Fact]
    public void AHereAnswerSaysInsideOrFree()
    {
        Assert.True(Wo229Rules.TryParseHere("inside 2426.03 2655.08 198.65 cart+geometry", out bool inside, out float x, out _, out float z, out string what));
        Assert.True(inside); Assert.Equal(2426.03f, x, 2); Assert.Equal(198.65f, z, 2); Assert.Equal("cart+geometry", what);
        Assert.True(Wo229Rules.TryParseHere("free 1.00 2.00 3.00", out inside, out _, out _, out _, out what));
        Assert.False(inside); Assert.Equal("", what);
        Assert.False(Wo229Rules.TryParseHere("timeout", out _, out _, out _, out _, out _));
        Assert.False(Wo229Rules.TryParseHere("none", out _, out _, out _, out _, out _));
    }

    [Fact]
    public void TheHostsOwnSpotIsFreeOnlyOnceHeHasSteppedOff()
    {
        Assert.False(Wo229Rules.HostSpotFree(10f, 10f, 10.5f, 10.5f));
        Assert.True(Wo229Rules.HostSpotFree(10f, 10f, 11.5f, 10f));
    }
}

// WO-229 Phase 2: the Henry check knows the story's outfit override (the field's rescue: file 69 kinds / 1274 money, live 3 / 0).
public class Wo229HenryStoryTests
{
    private const string Money = GameBridge.MoneyClass;
    private const string Tunic = "850d6119-5d19-485d-b6d8-a6888afaadb0", Hose = "91056111-bb80-4db3-b63a-a3971129e53b", Shoes = "1149024d-72f5-405d-8edb-041d58b59f74";
    private const string Ovr = "Barbora.trosecko.jindrich.hracovo_vybaveni_.playeroutfitoverride2";

    private static WhsSave.PlayerSoul Geared(string? ovr, int kinds = 12)
    {
        var h = new WhsSave.PlayerSoul { HasItemList = true, OutfitOverride = ovr };
        h.Inventory.Add(new WhsSave.InvItem("m", 0, Money, "amount=12740"));
        for (int i = 0; i < kinds; i++) h.Inventory.Add(new WhsSave.InvItem("i" + i, 0, $"0b0b0b0b-0000-0000-0000-{i:x12}", ""));
        return h;
    }

    private const string PrisonLive = "money=0.00 items=" + Tunic + ":1;" + Hose + ":1;" + Shoes + ":1 skills=";

    [Fact]
    public void The_outfit_override_turns_the_rescue_mismatch_into_a_warning()
    {
        var (v, why) = GameBridge.JudgeHenry(Geared(Ovr), PrisonLive, storyAware: true);
        Assert.Equal(GameBridge.HenryVerdict.Warning, v);
        Assert.Contains("outfit override is on", why);
        Assert.Contains("not a loss", why);
    }

    [Fact]
    public void The_switch_off_keeps_the_old_mismatch()
    {
        Assert.Equal(GameBridge.HenryVerdict.Mismatch, GameBridge.JudgeHenry(Geared(Ovr), PrisonLive, storyAware: false).Verdict);
    }

    [Fact]
    public void A_real_loss_still_refuses()
    {
        // no override named: everything gone is a loss
        Assert.Equal(GameBridge.HenryVerdict.Mismatch, GameBridge.JudgeHenry(Geared(null), PrisonLive, storyAware: true).Verdict);
        // money left live: not the outfit (the override hides the money too)
        Assert.Equal(GameBridge.HenryVerdict.Mismatch, GameBridge.JudgeHenry(Geared(Ovr), "money=3.00 items=" + Tunic + ":1 skills=", storyAware: true).Verdict);
        // many kinds live: an inventory, not an outfit
        string many = "money=0.00 items=" + string.Join(";", Enumerable.Range(0, 10).Select(i => $"0d0d0d0d-0000-0000-0000-{i:x12}:1")) + " skills=";
        Assert.Equal(GameBridge.HenryVerdict.Mismatch, GameBridge.JudgeHenry(Geared(Ovr, 20), many, storyAware: true).Verdict);
        // an unreadable live Henry is never excused
        Assert.Equal(GameBridge.HenryVerdict.Mismatch, GameBridge.JudgeHenry(Geared(Ovr), "timeout", storyAware: true).Verdict);
    }

    [Fact]
    public void The_override_name_is_read_from_the_record_field()
    {
        var b = new List<byte> { 0x01, 0x00, 0x00, 0x00 };
        b.AddRange(System.Text.Encoding.ASCII.GetBytes("<INVALID>")); b.Add(0);
        b.AddRange(System.Text.Encoding.ASCII.GetBytes(Ovr)); b.Add(0); b.AddRange(new byte[] { 0xff, 0x10 });
        Assert.Equal(Ovr, WhsSave.OutfitOverrideName(b.ToArray()));
        Assert.Null(WhsSave.OutfitOverrideName(System.Text.Encoding.ASCII.GetBytes("Barbora.some.other.element\0")));
    }
}

// WO-229 Phase 4: the "[in menu]" badge says a menu, not any pause reason (the field: the host's clock stood after a duel).
public class Wo229BadgeTests
{
    [Fact]
    public void Only_the_menu_and_the_apse_screens_are_a_menu()
    {
        Assert.True(Wo229Rules.BadgeIsMenu(Wo138Codec.ReasonMenu));
        Assert.True(Wo229Rules.BadgeIsMenu(Wo138Codec.ReasonInventory | Wo138Codec.ReasonClock));
        Assert.False(Wo229Rules.BadgeIsMenu(Wo138Codec.ReasonClock));
        Assert.False(Wo229Rules.BadgeIsMenu(Wo138Codec.ReasonDialogue | Wo138Codec.ReasonCutscene));
        Assert.False(Wo229Rules.BadgeIsMenu(Wo138Codec.ReasonLoad | Wo138Codec.ReasonSkipTime | Wo138Codec.ReasonFrozen));
        Assert.False(Wo229Rules.BadgeIsMenu(0));
    }
}

// WO-229 Phase 4: the dancer out of her seat 
public class Wo229Phase4Tests
{
    [Fact]
    public void Only_a_dance_takes_the_copy_out_of_its_seat()
    {
        Assert.True(Wo229Rules.DanceShot("Party_DancingPlayerWithFemale_Female"));
        Assert.True(Wo229Rules.DanceShot("Party_DancingPlayerWithFemale_Player"));
        Assert.False(Wo229Rules.DanceShot("EatingMash"));
        Assert.False(Wo229Rules.DanceShot("CarryItemPickup"));
        Assert.False(Wo229Rules.DanceShot(""));
        Assert.False(Wo229Rules.DanceShot(null));
        Assert.True(Wo229Rules.DanceStandMs is > 0 and < 2000);
    }
}
