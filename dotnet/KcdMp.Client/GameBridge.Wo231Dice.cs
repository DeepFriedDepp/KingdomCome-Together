// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-231 H8 (w231_dice_own). NOTE: this file does NOT define W231On(string); it is provided by GameBridge.Wo231.cs.
using System.Collections.Concurrent;

namespace KcdMp.Client;

public partial class GameBridge
{
    private long _w231DiceNotSent, _w231DiceRefused;
    private readonly ConcurrentDictionary<uint, byte> _w231DiceLogged = new();

    private void Wo231DiceNotSent(uint closure, string path, string port)
    {
        Interlocked.Increment(ref _w231DiceNotSent);
        if (_w231DiceLogged.TryAdd(closure, 1))   // once per conversation
            Console.WriteLine($"W231-DICE joiner: {path} :: {port} -- a minigame this player starts is his own: not sent to the host's world");
        Wo232DiceStart(port);   // WO-232 3.A: the host's dice order for the copy at the table
    }

    private void Wo231DiceRefused(uint closure, string path, string port)
    {
        Interlocked.Increment(ref _w231DiceRefused);
        Console.WriteLine($"W231-DICE host: replay {closure:X8} {path} :: {port} refused -- the partner's minigame is his own; this world does the NPC's part only");
    }

    private string Wo231DiceStats() =>
        $"dice_not_sent={Interlocked.Read(ref _w231DiceNotSent)} dice_refused={Interlocked.Read(ref _w231DiceRefused)}";
}
