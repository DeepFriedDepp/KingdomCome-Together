// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-232 3.A (w232_dice_npc): the joiner's game of dice against an NPC.
//
// The 0.66.6 field session: the joiner talked to the seated dice player, took the dice rows, and no table opened. His copy of the NPC
// was awake for the conversation with its own schedule refused (WO-221 B, talk_hold, 0.65.0); the table's own behaviour tree asks
// as that schedule (".../(Base-SUBB)npc_basic_scheduler/(BT)use_challenger/(BT tmpl)world:so_dicetable_new.xml/...") and was refused
// 7,200 times. WO-144 3.2 (0.42) let the copy keep its brain for the game; WO-221 B, three months later, refused its schedule.
//
// Now (AGENTS.md rule 4, the host decides): at the dice dialogue's start the joiner asks the host for a dice order for that copy; the
// host gives it only for its own NPC held for that joiner's conversation (WO-137's talk hold: the NPC sits at its table in the host's
// world meanwhile). With the order, the DLL lets the table's own requests of that copy through (talk_hold.cpp, op 233) and keeps
// refusing every other request of its schedule; the order ends with the conversation's word (the Lua dice hold ends it 8 s after
// the minigame). The stake: the joiner's purse moves by his own game's table; the purse of the host's NPC is moved by the host, by
// the joiner's purse change over the game (the result message). Nothing of his game starts on the host's screen (WO-231 H8 stays).
// Log tags: W232-DICE.
public partial class GameBridge
{
    public const byte Wo232OpDiceOrder = 233;   // native talk_hold.h kOpDiceOrder

    private long _w232DiceAsks, _w232DiceOrders, _w232DiceRefusals, _w232DiceResults, _w232DiceSettled, _w232DiceAsksIn;
    private readonly object _w232DiceLock = new();
    private string? _w232DiceNpc;          // the joiner: the copy under the host's order now
    private double? _w232DiceMoney0;       // the joiner: his purse when the order came
    private long _w232DiceAskedAt;
    private string _w232DiceAskedNpc = "";
    // the host: the NPCs whose joiner's conversation became a game of dice under its order (its hold's safety waits 30 min, not 5)
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _w232DiceGiven = new(StringComparer.OrdinalIgnoreCase);
    private bool Wo232DiceGiven(string npc) => _w232DiceGiven.ContainsKey(npc);
    private void Wo232DiceGivenEnd(string npc) => _w232DiceGiven.TryRemove(npc, out _);

    private string Wo232DiceStats() =>
        $"dice_asks={Interlocked.Read(ref _w232DiceAsks)} dice_orders={Interlocked.Read(ref _w232DiceOrders)} dice_refused={Interlocked.Read(ref _w232DiceRefusals)} " +
        $"dice_results_sent={Interlocked.Read(ref _w232DiceResults)} host_asks_in={Interlocked.Read(ref _w232DiceAsksIn)} host_settled={Interlocked.Read(ref _w232DiceSettled)}";

    private static byte[] Wo232DiceBody(bool on, string npc)
    {
        byte[] n = Encoding.ASCII.GetBytes(npc);
        var b = new byte[2 + n.Length];
        b[0] = on ? (byte)1 : (byte)0; b[1] = (byte)n.Length;
        n.CopyTo(b, 2);
        return b;
    }

    /// <summary>The joiner: his dice dialogue reached its start (the WO-231 not-sent point): ask the host for the copy's dice order.</summary>
    private void Wo232DiceStart(string port)
    {
        if (!W137Joiner || !W232On("w232_dice_npc")) return;
        string? npc = _w141Talking.Keys.FirstOrDefault(Wo137Text.IsNpc);
        if (npc is null) { Console.WriteLine($"W232-DICE joiner: the dice dialogue's {port} with no copy in this player's conversation -- nothing asked"); return; }
        long now = Environment.TickCount64;
        lock (_w232DiceLock)
        {
            if (_w232DiceNpc == npc || (_w232DiceAskedNpc == npc && now - _w232DiceAskedAt < 20_000)) return;   // once per game (three ports)
            _w232DiceAskedNpc = npc; _w232DiceAskedAt = now;
        }
        Interlocked.Increment(ref _w232DiceAsks);
        Console.WriteLine($"W232-DICE joiner: the dice dialogue with {npc} starts its game ({port}) -- the host is asked for the copy's dice order");
        _ = Wo137SendAsync(Protocol.QuestAskUp, Protocol.JoinTargetHost, W232DiceRules.Kind, 0, W232DiceRules.AskText(npc));
    }

    /// <summary>The joiner: "Play dice" at a town table (dkz1). The table asks its seated player to play only after that player has taken
    /// its seat's requests (so_dicetable_new.xml's use_challenger), which the copy may not make without the host's order -- so the host
    /// is asked first, before any dialogue: it holds its NPC for this joiner and gives the order (the press follows it, kdcmp.lua).</summary>
    private void Wo232DiceTable(string npc)
    {
        if (!W137Joiner || !W232On("w232_dice_npc") || !Wo137Text.IsNpc(npc)) return;
        long now = Environment.TickCount64;
        lock (_w232DiceLock)
        {
            if (_w232DiceNpc == npc || (_w232DiceAskedNpc == npc && now - _w232DiceAskedAt < 20_000)) return;
            _w232DiceAskedNpc = npc; _w232DiceAskedAt = now;
        }
        Interlocked.Increment(ref _w232DiceAsks);
        Console.WriteLine($"W232-DICE joiner: \"Play dice\" at the table of {npc} -- the host is asked to hold its NPC and give the copy's dice order");
        _ = Wo137SendAsync(Protocol.QuestAskUp, Protocol.JoinTargetHost, W232DiceRules.Kind, 0, W232DiceRules.TableText(npc));
    }

    /// <summary>The host: a joiner's dice ask, or his game's result.</summary>
    private void Wo232DiceOnAsk(byte src, string text)
    {
        if (!W232DiceRules.TryParse(text, out string verb, out string npc, out string rest)) { Console.WriteLine($"W232-DICE host: ghost {src} sent an unreadable dice word -- refused"); return; }
        if (verb == "ask")
        {
            Interlocked.Increment(ref _w232DiceAsksIn);
            bool held = _w137TalkHolds.TryGetValue(npc, out var h) && h.Peer == src;
            string? why = W232DiceRules.Refusal(W232On("w232_dice_npc"), held);
            if (why is null) _w232DiceGiven[npc] = DateTime.UtcNow;
            if (why is null) Console.WriteLine($"W232-DICE host: ghost {src}'s game of dice with {npc} -- the dice order is given (the NPC stays held at its table here; its purse settles at the end)");
            else Console.WriteLine($"W232-DICE host: ghost {src}'s game of dice with {npc} -- refused: {why}");
            _ = Wo137SendAsync(Protocol.QuestHostUp, src, W232DiceRules.Kind, 0, why is null ? W232DiceRules.OrderText(npc) : W232DiceRules.RefusedText(npc, why));
            return;
        }
        if (verb == "table")
        {
            Interlocked.Increment(ref _w232DiceAsksIn);
            bool other = _w137TalkHolds.TryGetValue(npc, out var h0) && h0.Peer != src;
            string? why = W232DiceRules.TableRefusal(W232On("w232_dice_npc"), other);
            if (why is not null)
            {
                Console.WriteLine($"W232-DICE host: ghost {src}'s \"Play dice\" at the table of {npc} -- refused: {why}");
                _ = Wo137SendAsync(Protocol.QuestHostUp, src, W232DiceRules.Kind, 0, W232DiceRules.RefusedText(npc, why));
                return;
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    if (!_w137TalkHolds.ContainsKey(npc)) await Wo137HostTalkAsync(src, 0, true, npc);
                    var since = _w137TalkHolds.TryGetValue(npc, out var h1) ? h1.Since : default;
                    _w232DiceGiven[npc] = DateTime.UtcNow;
                    Console.WriteLine($"W232-DICE host: ghost {src}'s \"Play dice\" at the table of {npc} -- its NPC is held here for him and the dice order is given");
                    await Wo137SendAsync(Protocol.QuestHostUp, src, W232DiceRules.Kind, 0, W232DiceRules.OrderText(npc));
                    // no conversation came of it in 40 s (his own talk's hold replaces this one): the NPC is free again
                    await Task.Delay(40_000);
                    if (_w137TalkHolds.TryGetValue(npc, out var h2) && h2.Peer == src && h2.Since == since)
                    {
                        Console.WriteLine($"W232-DICE host: no conversation of ghost {src} with {npc} came of his \"Play dice\" in 40 s -- the NPC is released");
                        await Wo137HostTalkAsync(src, 0, false, npc);
                    }
                }
                catch (Exception ex) { Console.WriteLine($"W232-DICE host: the table's hold of {npc} failed: {ex.Message}"); }
            });
            return;
        }
        if (verb == "result" && double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out double delta))
        {
            Interlocked.Increment(ref _w232DiceSettled);   // the hold's long safety stays until the conversation's own end (dkn1: the 5-min one fired between the result and the end)
            Console.WriteLine(FormattableString.Invariant($"W232-DICE host: ghost {src}'s game with {npc} is over: the joiner {(delta > 0 ? "won" : "lost")} {Math.Abs(delta):0.##} -- the NPC here {(delta > 0 ? "pays" : "takes")} it"));
            _ = ExecLuaAsync(FormattableString.Invariant($"if KCD2MP_W232DiceSettle then KCD2MP_W232DiceSettle(\"{npc}\", {delta:0.##}) end"));
            return;
        }
        Console.WriteLine($"W232-DICE host: ghost {src}'s dice word '{verb}' refused");
    }

    /// <summary>The joiner: the host's answer to his ask.</summary>
    private void Wo232DiceOnHost(string text)
    {
        if (!W137Joiner || !W232DiceRules.TryParse(text, out string verb, out string npc, out string rest)) return;
        if (verb == "refused") { Interlocked.Increment(ref _w232DiceRefusals); Console.WriteLine($"W232-DICE joiner: the host refused the dice order for {npc}: {rest}"); return; }
        if (verb != "order") return;
        _ = Task.Run(async () =>
        {
            try
            {
                var r = await _combat.Wo163Async(Wo232OpDiceOrder, Wo232DiceBody(true, npc));
                byte code = r is { Ok: true } rr && rr.Payload.Length >= 1 ? rr.Payload[0] : (byte)0;
                if (code != 5) { Console.WriteLine($"W232-DICE joiner: the host's dice order for {npc} not taken by the DLL (code {code}: 3 not in a conversation, 4 off)"); return; }
                Interlocked.Increment(ref _w232DiceOrders);
                _ = ExecLuaAsync($"if KCD2MP_W232DiceHold then KCD2MP_W232DiceHold(\"{npc}\", true) end");
                double? m0 = Wo232DiceParseMoney(await AskModAsync("KCD2MP_W232DiceMoney", 3000));
                lock (_w232DiceLock) { _w232DiceNpc = npc; _w232DiceMoney0 = m0; }
                Console.WriteLine(FormattableString.Invariant($"W232-DICE joiner: the host's dice order for {npc} -- the table's own requests of the copy go through (purse {m0?.ToString("0.##", CultureInfo.InvariantCulture) ?? "unread"})"));
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException or TimeoutException)
            {
                Console.WriteLine($"W232-DICE joiner: the dice order for {npc} not passed to the DLL: {e.GetType().Name}");
            }
        });
    }

    private static double? Wo232DiceParseMoney(string? s) =>
        double.TryParse(s?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= 0 ? v : null;

    /// <summary>The joiner: this player's minigame on or off (the DLL's player row). Off with an order held: the game is over --
    /// the purse's change goes to the host, the order ends in the DLL (its talk word ends it too).</summary>
    private void Wo232DiceMinigame(bool on)
    {
        if (on || !W137Joiner) return;
        string? npc; double? m0;
        lock (_w232DiceLock) { npc = _w232DiceNpc; m0 = _w232DiceMoney0; _w232DiceNpc = null; _w232DiceMoney0 = null; }
        if (npc is null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                double? m1 = Wo232DiceParseMoney(await AskModAsync("KCD2MP_W232DiceMoney", 3000));
                double? d = W232DiceRules.Settle(m0, m1);
                Console.WriteLine(FormattableString.Invariant($"W232-DICE joiner: the game with {npc} is over (purse {m0?.ToString("0.##", CultureInfo.InvariantCulture) ?? "?"} -> {m1?.ToString("0.##", CultureInfo.InvariantCulture) ?? "?"}) -- {(d is double x ? $"the host's NPC {(x > 0 ? "pays" : "takes")} {Math.Abs(x):0.##}" : "nothing to settle")}"));
                if (d is double dd)
                {
                    Interlocked.Increment(ref _w232DiceResults);
                    await Wo137SendAsync(Protocol.QuestAskUp, Protocol.JoinTargetHost, W232DiceRules.Kind, 0, W232DiceRules.ResultText(npc, dd));
                }
                await _combat.Wo163Async(Wo232OpDiceOrder, Wo232DiceBody(false, npc));
                await ExecLuaAsync($"if KCD2MP_W232DiceHold then KCD2MP_W232DiceHold(\"{npc}\", false) end");
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException or TimeoutException) { }
        });
    }
}
