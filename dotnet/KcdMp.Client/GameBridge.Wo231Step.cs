// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-231 Phase 3.A (mp_w231_step_once): a quest step is taken once in the host's world.
//
// The 0.66.6 field (the WO's B): the host took the healer's step in his own conversation (23:22:25: the step's State SetActive 0->1,
// SetDone 1->2, the herb objectives). Seven minutes later the joiner talked to the same healer; his game's dialogue offered the step again
// -- the dialogue reads its own memory of the sequence (ThisSequenceUsed), which lives in each game and is not part of the quest's States
// the host mirrors -- and his replay of that out-port ran in the host's world: the State went back 2->1->2, the quest's card played
// again and the host was moved 172 m. Now the host remembers every conversation out-port whose step ran in his world (his own
// conversations and the replays he ran) until his world loads; a replay of one of those whose closure holds a quest State is refused
// ("refused-step-once"). The joiner then keeps none of his local copy of the step (it is never asked again as requests) and asks the
// host for a checkpoint, which puts the host's values back in his world.
// Log tags: MP-W231 step.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, long> _w231StepsTaken = new(StringComparer.Ordinal);
    private long _w231StepRefused, _w231StepNoted, _w231StepResync, _w231StepCleared;

    private string Wo231StepStats() =>
        $" | step_once: taken={_w231StepsTaken.Count} noted={Interlocked.Read(ref _w231StepNoted)} refused={Interlocked.Read(ref _w231StepRefused)} resyncs={Interlocked.Read(ref _w231StepResync)} cleared={Interlocked.Read(ref _w231StepCleared)}";

    private static string Wo231StepKey(string path, string port) => path + "::" + port;

    /// <summary>The host: a conversation out-port ran in this world (his own capture, or a replay that ran).</summary>
    private void Wo231NoteStep(string path, string port)
    {
        if (!W137Host || path.Length == 0 || port.Length == 0) return;
        if (_w231StepsTaken.TryAdd(Wo231StepKey(path, port), Environment.TickCount64)) Interlocked.Increment(ref _w231StepNoted);
        if (_w231StepsTaken.Count > 4096) _w231StepsTaken.Clear();
    }

    /// <summary>The host: true = refuse this replay (its step already ran in this world and it holds a quest State).</summary>
    private bool Wo231StepTakenAlready(string path, string port, out long agoMs, out int states)
    {
        agoMs = 0; states = 0;
        if (!W231On("w231_step_once") || !_w231StepsTaken.TryGetValue(Wo231StepKey(path, port), out long at)) return false;
        agoMs = Environment.TickCount64 - at;
        var g = Wo200Graph();
        if (g is not null) { try { states = g.Of(path, port).States.Count; } catch { states = 0; } }
        return states > 0;   // an out-port with no quest State (a trade, a bark) may run again
    }

    private bool Wo231StepRefuse(byte src, uint tok, uint closure, string path, string port)
    {
        if (!Wo231StepTakenAlready(path, port, out long ago, out int states)) return false;
        Interlocked.Increment(ref _w231StepRefused);
        Console.WriteLine(FormattableString.Invariant(
            $"MP-W231 step host: replay {closure:X8} from ghost {src} ({path} :: {port}) REFUSED -- this step already ran in this world {ago / 1000} s ago ({states} quest State(s) in it): a step is taken once; the joiner gets this world's values back"));
        _ = Wo137SendAsync(Protocol.QuestHostUp, src, Protocol.QuestHostReplayAck, tok, Wo200Rules.AckText(closure, Wo231Rules.StepOnceVerdict, -1, path));
        return true;
    }

    /// <summary>The joiner: the host refused his replay as a step already taken -- his local copy of it is dropped and the host's values
    /// asked for (a checkpoint).</summary>
    private string _w232LeftoverPath = "";
    private long _w232LeftoverAtMs, _w232LeftoverTalks, _w232CueStrikes;

    private async Task Wo231OnStepRefusedAsync(uint closure, string path, int held)
    {
        Interlocked.Increment(ref _w231StepResync);
        _w232LeftoverPath = path; Volatile.Write(ref _w232LeftoverAtMs, Environment.TickCount64);
        Console.WriteLine(FormattableString.Invariant(
            $"MP-W231 step joiner: replay {closure:X8} ({path}) was a step already taken in the host's world -- its {held} local step(s) are not asked; the host's values are asked for (checkpoint)"));
        await Wo137SendAsync(Protocol.QuestAskUp, Protocol.JoinTargetHost, Protocol.QuestAskResync, 0, "step-once");
    }

    /// <summary>1 Hz on the host: his world loading forgets every step (the loaded world has its own).</summary>
    private void Wo231StepTick(long n)
    {
        if (n % 4 != 1 || !Wo136Holding || _w231StepsTaken.IsEmpty) return;
        int k = _w231StepsTaken.Count;
        _w231StepsTaken.Clear();
        Interlocked.Increment(ref _w231StepCleared);
        Console.WriteLine($"MP-W231 step host: this world loads -- the {k} step(s) it remembered are forgotten");
    }
}
