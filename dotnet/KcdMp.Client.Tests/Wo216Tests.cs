// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Text;
using KcdMp.Client;
using KcdMp.Wire;

namespace KcdMp.Client.Tests;

/// <summary>WO-216: the agent's pure rules and the switch word, each check with the case that must not pass.</summary>
public class Wo216Tests
{
    [Fact]
    public void Every_switch_ships_on_and_the_twin_names_turn_one_off()
    {
        Assert.All(W216Switch.Names, n => Assert.False(W216Switch.TwinOff(null, n)));
        Assert.True(W216Switch.TwinOff("no_brains", "no_brains"));
        Assert.False(W216Switch.TwinOff("no_brains", "outfits"));
        Assert.All(W216Switch.Names, n => Assert.True(W216Switch.TwinOff("all", n)));
        Assert.False(W216Switch.TwinOff("ladder", "no_brains"));   // WO-215's names are not WO-216's
    }

    [Fact]
    public void The_native_word_has_the_dlls_bit_order()
    {
        // wo216_rules.h: no_brains 2, activity_line 4, outfits 8, riders 16, poses 32, npc_fights 64; 1 is retired
        Assert.Equal(0x7Eu, W216Switch.NativeBits(_ => true));
        Assert.Equal(0x02u, W216Switch.NativeBits(n => n == "no_brains"));
        Assert.Equal(0x40u, W216Switch.NativeBits(n => n == "npc_fights"));
    }

    private static byte[] AnimBody(string name, params byte[][] recs)
    {
        var b = new List<byte> { 1, (byte)name.Length };
        b.AddRange(Encoding.ASCII.GetBytes(name));
        b.Add(0); b.Add((byte)recs.Length);
        foreach (var r in recs) b.AddRange(r);
        return [.. b];
    }

    private static byte[] Rec(byte id, Action<byte[]>? fill = null)
    {
        var r = new byte[Protocol.NpcAnimScopeLen];
        r[0] = id;
        fill?.Invoke(r);
        return r;
    }

    [Fact]
    public void The_activity_line_rides_the_npc_anim_body_and_the_dll_gets_the_scopes_only()
    {
        var act = new ActivityState(ActivityState.Sitting, 0, 0x1122334455667788UL, ActivityState.NoUnstance, 0, ActivityState.NoMinigame, 0, 0);
        var body = AnimBody("ttkc_smith", Rec(0), Rec(1), Rec(Protocol.NpcAnimLineActivity, r => act.Write(r.AsSpan(1))),
                            Rec(Protocol.NpcAnimLineHands, r => { r[1] = 0xAB; r[17] = 0xCD; }));
        Assert.True(Wo216Rules.TryReadLines(body, out var lines));
        var ln = Assert.Single(lines);
        Assert.Equal("ttkc_smith", ln.Name);
        Assert.Equal(ActivityState.Sitting, ln.Activity!.Value.Stance);
        Assert.Equal(0x1122334455667788UL, ln.Activity!.Value.StanceObj);
        Assert.Equal((byte)0xAB, ln.Hands!.Left[0]);
        Assert.Equal((byte)0xCD, ln.Hands!.Right[0]);
        // the DLL's owner: two scopes, the line's records left out
        Assert.True(Wo208Rules.TryRekeyNpcAnim(body, _ => 7u, out var op, out int known, out _));
        Assert.Equal(1, known);
        Assert.Equal(2, op[1 + 4 + 1]);   // [n][eid:4][cm][nsc]
        Assert.Equal(1 + 4 + 2 + 2 * Protocol.NpcAnimScopeLen, op.Length);
        // a body without the line's records: no line, the scopes as before
        var plain = AnimBody("ttkc_man_1", Rec(0));
        Assert.True(Wo216Rules.TryReadLines(plain, out var none));
        Assert.Empty(none);
        Assert.True(Wo208Rules.TryRekeyNpcAnim(plain, _ => 7u, out var op2, out _, out _));
        Assert.Equal(1 + 4 + 2 + Protocol.NpcAnimScopeLen, op2.Length);
        // five records: refused
        Assert.False(Wo216Rules.TryReadLines(AnimBody("x", Rec(0), Rec(1), Rec(0xA1), Rec(0xA2), Rec(0xA2)), out _));
    }

    [Fact]
    public void An_exemption_parses_and_refuses_what_it_should()
    {
        Assert.True(Wo216Rules.TryParseExempt("tkop_guard_3 on 120", out var n, out bool on, out ushort s));
        Assert.Equal("tkop_guard_3", n); Assert.True(on); Assert.Equal((ushort)120, s);
        Assert.True(Wo216Rules.TryParseExempt("horse_7 off 30", out _, out bool off, out _));
        Assert.False(off);
        Assert.False(Wo216Rules.TryParseExempt("a b on 5", out _, out _, out _));         // two names
        Assert.False(Wo216Rules.TryParseExempt("x maybe 5", out _, out _, out _));        // neither on nor off
        Assert.False(Wo216Rules.TryParseExempt("x on 0", out _, out _, out _));           // no time
        Assert.False(Wo216Rules.TryParseExempt("x on 4000", out _, out _, out _));        // over an hour
        Assert.False(Wo216Rules.TryParseExempt("x;rm on 5", out _, out _, out _));        // a name the console could misread
        Assert.False(Wo216Rules.TryParseExempt(null, out _, out _, out _));
    }
}
