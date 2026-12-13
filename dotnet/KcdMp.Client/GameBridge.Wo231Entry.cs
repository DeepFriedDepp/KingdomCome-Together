// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-231 Phase 2 (mp_w231_entry_counts): a story place counts as entered when either player walks in.
//   the joiner  his game keeps a player-watching area trigger quiet (WO-208: the host's world decides); its entry or leave now comes to
//               this agent (the DLL's event 8), and when the trigger is a story place (Wo231EntryRules) it goes to the host as a quest
//               ask ("<port> <path>"). Its quiet line is then not reported as a difference: it was sent.
//   the host    the DLL runs it on the next frame, on the main thread, in his world -- once for the party: not when the host is already
//               inside (and the host's own pulse of a trigger the joiner is inside is not run either). Every place is forgotten at a
//               connect, a change of partners and a joiner's reset (his load).
// Log tags: W231-ENTRY (the DLL), MP-W231 entry.
public partial class GameBridge
{
    private long _w231EntSent, _w231EntOwn, _w231EntRan, _w231EntParty, _w231EntDup, _w231EntNoNode, _w231EntHostNotRun, _w231EntRefused, _w231EntQuietAnswered;
    private readonly ConcurrentDictionary<string, long> _w231EntSentAt = new(StringComparer.Ordinal);
    private int _w231EntPeers = -1;

    private string Wo231EntryStats() =>
        $" | entry: sent={Interlocked.Read(ref _w231EntSent)} own={Interlocked.Read(ref _w231EntOwn)} quiet_answered={Interlocked.Read(ref _w231EntQuietAnswered)} ran={Interlocked.Read(ref _w231EntRan)} party_already={Interlocked.Read(ref _w231EntParty)} dup={Interlocked.Read(ref _w231EntDup)} no_node={Interlocked.Read(ref _w231EntNoNode)} host_not_run={Interlocked.Read(ref _w231EntHostNotRun)} refused={Interlocked.Read(ref _w231EntRefused)} places={Wo231EntryRules.Count}";

    /// <summary>The DLL's event 8: joiner -- closure 0, an entry to send; host -- 5 his own pulse not run, 10+r a joiner entry's result.</summary>
    private async Task Wo231OnEntryEventAsync(uint closure, string port, string path)
    {
        if (closure == 5) { Interlocked.Increment(ref _w231EntHostNotRun); return; }
        if (closure >= 10)
        {
            int r = (int)closure - 10;
            switch (r)
            {
                case 1: Interlocked.Increment(ref _w231EntRan); break;
                case 2: Interlocked.Increment(ref _w231EntParty); break;
                case 3: Interlocked.Increment(ref _w231EntDup); break;
                default: Interlocked.Increment(ref _w231EntNoNode); break;
            }
            Console.WriteLine($"MP-W231 entry host: the joiner's {path} :: {port} -> {Wo231EntryRules.Result(r)}");
            return;
        }
        if (!W137Joiner || !W231On("w231_entry_counts")) return;
        if (!Wo231EntryRules.IsStoryPlace(path, port))
        {
            if (Interlocked.Increment(ref _w231EntOwn) <= 40) Console.WriteLine($"MP-W231 entry joiner: {path} :: {port} stays this player's own (not a story place)");
            return;
        }
        if (!Wo137Text.IsPath(path)) { Interlocked.Increment(ref _w231EntRefused); return; }
        _w231EntSentAt[path + "::" + port] = Environment.TickCount64;
        Interlocked.Increment(ref _w231EntSent);
        Console.WriteLine($"MP-W231 entry joiner: {path} :: {port} -- a story place: sent to the host's world (it counts for both)");
        await Wo137SendAsync(Protocol.QuestAskUp, Protocol.JoinTargetHost, Wo231EntryRules.AskKind, 0, Wo231EntryRules.AskText(port, path));
    }

    /// <summary>The joiner's quiet line of a trigger whose entry was sent: not a difference (the host's world was told).</summary>
    private bool Wo231EntryAnswersQuiet(string clock, string port)
    {
        if (!_w231EntSentAt.TryGetValue(clock + "::" + port, out long at) || Environment.TickCount64 - at > Wo231EntryRules.SentAnswersMs) return false;
        Interlocked.Increment(ref _w231EntQuietAnswered);
        Console.WriteLine($"WO200-QUIET entry-shared: {clock} :: {port} dropped here; the entry went to the host's world (WO-231 Phase 2)");
        return true;
    }

    /// <summary>The host: a joiner's entry or his reset.</summary>
    private void Wo231OnEntryAsk(byte src, string text)
    {
        if (text == "reset") { _ = Wo231EntryResetAsync($"the joiner {src} reloaded or joined"); return; }
        if (!W231On("w231_entry_counts")) { Interlocked.Increment(ref _w231EntRefused); Console.WriteLine($"MP-W231 entry host: refused from {src} (mp_w231_entry_counts is off here)"); return; }
        if (!Wo231EntryRules.TryParseAsk(text, out string port, out string path) || !Wo231EntryRules.IsStoryPlace(path, port))
        {
            Interlocked.Increment(ref _w231EntRefused);
            Console.WriteLine($"MP-W231 entry host: refused from {src} ('{text}' is not a story place's entry)");
            return;
        }
        _ = Wo231EntryToDllAsync(port, path);
    }

    private async Task Wo231EntryToDllAsync(string port, string path)
    {
        var pb = System.Text.Encoding.ASCII.GetBytes(path);
        var qb = System.Text.Encoding.ASCII.GetBytes(port);
        var a = new byte[5 + pb.Length + qb.Length];
        a[0] = W231Switch.Wo228SubEntry; a[1] = 1;
        a[2] = (byte)(pb.Length & 0xFF); a[3] = (byte)(pb.Length >> 8);
        pb.CopyTo(a, 4);
        a[4 + pb.Length] = (byte)qb.Length;
        qb.CopyTo(a, 5 + pb.Length);
        var r = await _combat.Wo163Async(Protocol.Wo228Op, a);
        if (r is not { Ok: true }) Console.WriteLine($"MP-W231 entry host: {path} :: {port} not queued (the DLL did not answer)");
    }

    private async Task Wo231EntryResetAsync(string why)
    {
        var r = await _combat.Wo163Async(Protocol.Wo228Op, [W231Switch.Wo228SubEntry, 0]);
        Console.WriteLine($"MP-W231 entry: the party's places forgotten ({why}){(r is { Ok: true } x ? " -- " + System.Text.Encoding.ASCII.GetString(x.Payload) : " -- the DLL did not answer")}");
    }

    /// <summary>1 Hz: the host forgets every place when his partners change; a joiner tells the host to when he (re)joins -- his world
    /// was loaded again, and nothing of the old one is inside anything.</summary>
    private void Wo231EntryTick(long n)
    {
        if (n % 4 != 3) return;
        long now = Environment.TickCount64;
        foreach (var k in _w231EntSentAt.Where(kv => now - kv.Value > 10 * Wo231EntryRules.SentAnswersMs).Select(kv => kv.Key).ToList())
            _w231EntSentAt.TryRemove(k, out _);
        int role = W137Host ? 1 : W137Joiner ? 2 : 0;
        int peers = role == 1 ? Wo134Peers().Count : 0;
        int key = role * 1000 + peers;
        if (key == _w231EntPeers) return;
        _w231EntPeers = key;
        if (role == 2) _ = Wo137SendAsync(Protocol.QuestAskUp, Protocol.JoinTargetHost, Wo231EntryRules.AskKind, 0, "reset");
        else if (role == 1) _ = Wo231EntryResetAsync($"this game is the host, partners now {peers}");
    }
}
