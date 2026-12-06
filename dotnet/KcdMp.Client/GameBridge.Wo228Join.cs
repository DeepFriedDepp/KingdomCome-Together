// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Diagnostics;

namespace KcdMp.Client;

// WO-228 Phase 2 (docs/WO-228-findings.md): the rejoin. The rules are Wo228Rules.LoadStep (Wo228.cs); the Lua half is KCD2MP_W228LoadWhat.
//
// MP-W177's gate asked "is a fight on?" and waited. The field's join waited 141 s on a fight between two of the host's NPCs whose copies
// the mirror kept in the joiner's skirmish, in a world the host held for that very join. With mp_w228_join_fight on (the default) the
// gate asks whose fight it is and ends what cannot end by itself:
//   * a join: this game's fights end the mod's way (the game's own StopFight on this Henry, every copy let go, a duel between the players
//     called off), no copy is taken into this player's fight again until the load, and the load starts when this game's own combat flags
//     are down -- 12 s at the most, the length written here;
//   * any other load: the same for a fight that is not this player's (6 s at the most); a real fight of his own holds the load as before;
//   * the joiner's progress word tells the host what it waits on.
//     W228-JOIN gate why=<w> ends this game's fights (<what>): <what was done> | <the flags>
//     W228-JOIN gate why=<w> go after <ms> ms (<what it waited for>; fights ended here: yes|no) | <the flags>
//     W228-JOIN gate why=<w> GO AT THE BOUND after <ms> ms: still <what> | <the flags>
//     MP-W177 load why=<w> waiting reason=... / go after ... : the older lines, kept in their shape
public partial class GameBridge
{
    private TaskCompletionSource<Wo228Rules.LoadView>? _w228LoadProbe;
    private long _w228JoinQuietUntil;        // no copy is taken into this player's fight before this tick (a join's gate, until its load)
    private volatile string _w228JoinWaitWord = "";
    private string _w228JoinWaitSent = "";
    private long _w228Gates, _w228GateEnded, _w228GateBound, _w228GateGaveUp, _w228GateIgnored, _w228GateMaxMs, _w228GateLastMs = -1;

    /// <summary>A join's gate runs, or its load has just been issued: host combat frames do not take copies into this player's fight.</summary>
    private bool Wo228JoinQuiet()
    {
        if (Environment.TickCount64 >= Interlocked.Read(ref _w228JoinQuietUntil)) return false;
        Interlocked.Increment(ref _w228GateIgnored);
        return true;
    }

    private void Wo228OnLoadAnswer(string? arg)
    {
        if (Wo228Rules.TryParseLoad(arg, out _, out var v)) _w228LoadProbe?.TrySetResult(v);
        else Console.WriteLine($"W228-JOIN gate: an answer that does not read: '{arg}'");
    }

    private async Task<Wo228Rules.LoadView?> Wo228LoadProbeAsync(string why)
    {
        var tcs = new TaskCompletionSource<Wo228Rules.LoadView>(TaskCreationOptions.RunContinuationsAsynchronously);
        _w228LoadProbe = tcs;
        try
        {
            await ExecLuaAsync($"if KCD2MP_W228LoadWhat then KCD2MP_W228LoadWhat(\"{EscapeLua(why)}\") end");
            var done = await Task.WhenAny(tcs.Task, Task.Delay(Wo177Rules.ProbeTimeoutMs));
            return done == tcs.Task ? tcs.Task.Result : null;
        }
        catch { return null; }
        finally { if (ReferenceEquals(_w228LoadProbe, tcs)) _w228LoadProbe = null; }
    }

    /// <summary>Whose fight: what makes a fight in this game this player's own. Null = none of it.</summary>
    private string? Wo228MyFightWhy()
    {
        if (_w226dPhase == W226DuelPhase.Running) return "a duel with the partner";
        if (!_w147Local.IsEmpty) return $"{_w147Local.Count} hostile cop(ies) this game fights itself";
        string opp = Wo217OpponentNames();
        if (opp.Length > 0) return "the host's world has " + opp + " fighting this player";
        return null;
    }

    /// <summary>This game's fights end the mod's way (mp_unstuck's step, without the ask to the host: the world there is another one now,
    /// or the fight was never this player's).</summary>
    private async Task<string> Wo228EndFightsForLoadAsync(bool join)
    {
        var did = new List<string>();
        if (join && _w226dPhase != W226DuelPhase.Idle)
        {
            await Wo226DuelFinishAsync(Wo226DuelWire.Load, Wo226DuelWire.NoLoser);
            did.Add("the duel between the players called off");
        }
        var (ok, reason) = await _combat.Wo131StopFightAsync(0);
        did.Add(ok ? "the game's own StopFight on this Henry" : $"StopFight FAILED (reason {reason})");
        int released = 0;
        foreach (var (name, e) in _w132Engaged.ToArray())
            if (_w132Engaged.TryRemove(name, out _)) { released++; await _combat.Wo132EngageAsync(false, e.Eid, default); }
        int hostile = _w147Local.Count;
        if (hostile > 0) await Wo147ReleaseAllAsync("a load");
        did.Add($"{released} cop(ies) let go of this player's fight" + (hostile > 0 ? $", {hostile} hostile cop(ies) released" : ""));
        return string.Join("; ", did);
    }

    /// <summary>The load gate with mp_w228_join_fight on. true = the load may be issued.</summary>
    private async Task<bool> Wo228WaitQuietAsync(string why)
    {
        var sw = Stopwatch.StartNew();
        bool join = why == "join";
        bool ended = false;
        long endedAt = 0, noAnswerSince = -1;
        string? told = null;
        Wo228Rules.LoadView last = default;
        Interlocked.Increment(ref _w228Gates);
        try
        {
            while (true)
            {
                if (Wo177NoWorldLoaded())
                {
                    Console.WriteLine($"MP-W177 load why={why} go: no world loaded (no fight possible)");
                    return true;
                }
                if (join) Interlocked.Exchange(ref _w228JoinQuietUntil, Environment.TickCount64 + 30_000);
                var probe = await Wo228LoadProbeAsync(why);
                long t = sw.ElapsedMilliseconds;
                if (probe is not { } v)
                {
                    Interlocked.Increment(ref _w177Unanswered);
                    if (noAnswerSince < 0) noAnswerSince = t;
                    if (t - noAnswerSince >= Wo177Rules.NoAnswerGoMs)
                    {
                        Console.WriteLine($"MP-W177 load why={why} go after {Wo177Rules.NoAnswerGoMs / 1000} s with no answer (the script did not reply)");
                        return true;
                    }
                    await Task.Delay(Wo177Rules.PollMs);
                    continue;
                }
                noAnswerSince = -1;
                last = v;
                string? mine = Wo228MyFightWhy();
                var (act, what) = Wo228Rules.LoadStep(join, v, mine is not null, ended, ended ? Environment.TickCount64 - endedAt : 0, t);
                switch (act)
                {
                    case Wo228Rules.LoadAct.Go:
                        if (told is not null)
                        {
                            Console.WriteLine($"MP-W177 load why={why} go after {t} ms (it was waiting for: {told})");
                            Console.WriteLine($"W228-JOIN gate why={why} go after {t} ms ({told}; fights ended here: {(ended ? "yes" : "no")}) | {v.Text}");
                        }
                        else Console.WriteLine($"W228-JOIN gate why={why} go at once ({what}) | {v.Text}");
                        return true;
                    case Wo228Rules.LoadAct.EndFights:
                    {
                        ended = true; endedAt = Environment.TickCount64;
                        Interlocked.Increment(ref _w228GateEnded);
                        if (told is null)
                        {
                            told = what;
                            Interlocked.Increment(ref _w177Waits);
                            Console.WriteLine($"MP-W177 load why={why} waiting reason=fight -- {what}{(mine is null ? "" : " (" + mine + ")")}: it is ended here, the load waits for this game's combat flags");
                        }
                        _w228JoinWaitWord = Wo228Rules.WhereEndsFight;
                        string did = await Wo228EndFightsForLoadAsync(join);
                        Console.WriteLine($"W228-JOIN gate why={why} ends this game's fights ({what}): {did} | {v.Text}");
                        await Task.Delay(300);
                        continue;
                    }
                    case Wo228Rules.LoadAct.GoBound:
                        Interlocked.Increment(ref _w228GateBound);
                        Console.WriteLine($"MP-W177 load why={why} go after {t} ms (it was waiting for: {told ?? what})");
                        Console.WriteLine($"W228-JOIN gate why={why} GO AT THE BOUND after {t} ms: still {what} | {v.Text}");
                        return true;
                    case Wo228Rules.LoadAct.GiveUp:
                        Interlocked.Increment(ref _w177Gaveup);
                        Interlocked.Increment(ref _w228GateGaveUp);
                        Console.WriteLine($"MP-W177 load why={why} NOT issued: still {what} after {t / 1000} s | {v.Text}");
                        try { await ExecLuaAsync($"if KCD2MP_Wo124Msg then KCD2MP_Wo124Msg(\"{EscapeLua(Wo177Rules.GaveUpText)}\") end"); } catch { }
                        return false;
                    default:
                        if (told is null)
                        {
                            told = what;
                            Interlocked.Increment(ref _w177Waits);
                            Console.WriteLine($"MP-W177 load why={why} waiting reason={(v.EngineFight ? "fight" : "hit")} -- {what}{(mine is null ? "" : " (" + mine + ")")} | {v.Text}");
                            string say = v.EngineFight ? Wo177Rules.WaitText(Wo177Rules.ReasonFight) : Wo177Rules.WaitText(Wo177Rules.ReasonHit);
                            try { await ExecLuaAsync($"if KCD2MP_ShowNativeToast then KCD2MP_ShowNativeToast(\"{EscapeLua(say)}\") end"); } catch { }
                        }
                        _w228JoinWaitWord = v.EngineFight ? Wo228Rules.WhereEndsFight : Wo228Rules.WhereAfterHit;
                        break;
                }
                await Task.Delay(500);
            }
        }
        finally
        {
            long ms = sw.ElapsedMilliseconds;
            _w228JoinWaitWord = "";
            Interlocked.Exchange(ref _w228GateLastMs, ms);
            if (ms > Interlocked.Read(ref _w228GateMaxMs)) Interlocked.Exchange(ref _w228GateMaxMs, ms);
            // the load follows at once: nothing is taken into a fight in the seconds before the engine starts it
            if (join) Interlocked.Exchange(ref _w228JoinQuietUntil, Environment.TickCount64 + 20_000);
        }
    }

    /// <summary>The joiner's progress word for the host (Wo204Tick): what the join waits on at the gate, or null = where the game is.</summary>
    private string? Wo228JoinWaitWord(out bool changed)
    {
        string w = _w228JoinWaitWord;
        changed = w != _w228JoinWaitSent;
        _w228JoinWaitSent = w;
        return w.Length > 0 ? w : null;
    }

    /// <summary>The host: the partner's word says what their join waits on -- the line and the bar say it.</summary>
    private bool Wo228HostJoinWaits(uint jid, string partner, string where, int secs)
    {
        if (!W228On("w228_join_fight") || Wo228Rules.WaitingOnText(where, secs) is not string text) return false;
        Console.WriteLine($"MP-JOIN host: join 0x{jid:x8}: {partner} {text}");
        string bar = where == Wo228Rules.WhereEndsFight ? "is ending a fight before loading" : "was hit a moment ago, their load starts in a few seconds";
        _ = ExecLuaAsync($"if KCD2MP_W228JoinWaits then KCD2MP_W228JoinWaits(\"{EscapeLua(partner)}\", \"{bar}\") end");
        return true;
    }

    /// <summary>A load starts in this game while a duel between the players runs: the duel is called off (the load put the save's own
    /// state back; nothing of the duel is written over it).</summary>
    private void Wo228DuelOffForLoad()
    {
        if (!W228On("w228_join_fight") || _w226dPhase == W226DuelPhase.Idle) return;
        Console.WriteLine($"W228-JOIN a load in the middle of a duel between the players ({(W137Host ? "host" : "joiner")}): the duel is called off");
        if (W137Host && _w226dPhase == W226DuelPhase.Running) Wo226DuelHostEnd(Wo226DuelWire.Load, Wo226DuelWire.NoLoser);
        else _ = Wo226DuelFinishAsync(Wo226DuelWire.Load, Wo226DuelWire.NoLoser);
    }

    private string Wo228JoinStats() => FormattableString.Invariant(
        $"gates={Interlocked.Read(ref _w228Gates)} gate_ended_fights={Interlocked.Read(ref _w228GateEnded)} gate_bound={Interlocked.Read(ref _w228GateBound)} gate_gaveup={Interlocked.Read(ref _w228GateGaveUp)} gate_last_ms={Interlocked.Read(ref _w228GateLastMs)} gate_max_ms={Interlocked.Read(ref _w228GateMaxMs)} combat_frames_ignored_at_a_join={Interlocked.Read(ref _w228GateIgnored)}");
}
