// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-226 Phase 3 (docs/WO-226-findings.md): a duel's blows -- one verdict per swing, the same on both screens, its damage once.
//
// The decision (the findings give the measurement): THE DEFENDER'S OWN GAME JUDGES. The attacker's game only says that his blow
// touched the partner's figure (the friendly-fire hit message of WO-121, with the damage his game computed -- the "claim"). The
// defender's game then runs that blow through its own hit processor with the partner's figure as the attacker (wo226_duel.cpp op 5
// on WO-165's replay): the engine reads this player's own block as it is on HIS screen at that moment (blocked, perfect block,
// broken block, hit, or out of reach = missed), computes the damage against his armour, applies it once and plays its reaction.
// The verdict goes back to the attacker (the duel's "vd" message), so both logs carry the same line for the same blow number.
// When this engine cannot judge a blow (no figure, the replay refused or applied nothing for a hit) the claim is applied once
// instead and the verdict says so (how=claim). A blow is never applied by both.
//   W226-PDUEL blow n=<k> dir=in|out verdict=<v> hp=<f> st=<f> how=engine|claim(<why>) claim=<hp>/<st> judge_ms=<n>
public partial class GameBridge
{
    private int _w226dBlowsOut, _w226dBlowsIn;
    private long _w226dBlowEngine, _w226dBlowClaim, _w226dVerdictsBack, _w226dVerdictsLate;
    private readonly long[] _w226dByVerdict = new long[8];
    private readonly ConcurrentDictionary<int, (long At, float Hp, float St)> _w226dPending = new();   // the attacker: claims waiting for a verdict

    /// <summary>Research: KCDMP_TEST_W226_DUEL_JUDGE=claim keeps 0.65.6's way inside a duel (the attacker's game judges).</summary>
    private static readonly bool W226DuelEngineJudge = Environment.GetEnvironmentVariable("KCDMP_TEST_W226_DUEL_JUDGE") != "claim";
    private static readonly bool W226DuelStrike = Environment.GetEnvironmentVariable("KCDMP_TEST_W226_DUEL_STRIKE") != "0";

    private void Wo226DuelBlowsReset()
    {
        _w226dBlowsOut = 0; _w226dBlowsIn = 0;
        _w226dPending.Clear();
    }

    private string Wo226DuelBlowsLine() => $"blows_out={_w226dBlowsOut} blows_in={_w226dBlowsIn} open={_w226dPending.Count}";

    private string Wo226DuelBlowStats() =>
        $" blows_engine={Interlocked.Read(ref _w226dBlowEngine)} blows_claim={Interlocked.Read(ref _w226dBlowClaim)} verdicts_back={Interlocked.Read(ref _w226dVerdictsBack)} verdicts_late={Interlocked.Read(ref _w226dVerdictsLate)} hit={_w226dByVerdict[1]} blocked={_w226dByVerdict[2]} missed={_w226dByVerdict[4]} pb={_w226dByVerdict[5]} broken={_w226dByVerdict[6]}";

    /// <summary>The attacker: his blow touched the partner's figure in a duel -- its number, and the wait for the defender's verdict.
    /// False always: the claim itself goes out as the friendly-fire hit message it has always been.</summary>
    private bool Wo226DuelOwnBlow(byte victim, float stamina, float health, byte flags, byte material)
    {
        int n = Interlocked.Increment(ref _w226dBlowsOut);
        Wo233DuelFought();
        _w226dPending[n] = (Environment.TickCount64, health, stamina);
        Wo226DuelLog(FormattableString.Invariant($"blow n={n} dir=out claim={health:F1}/{stamina:F1} unarmed={((flags & PlayerHitV8.FlagUnarmed) != 0 ? 1 : 0)} missile={((flags & PlayerHitV8.FlagMissile) != 0 ? 1 : 0)} -- sent, the partner's game judges it"));
        return false;
    }

    /// <summary>The 4 Hz tick while a duel runs: a claim no verdict came back for in 5 s is said once.</summary>
    private void Wo226DuelBlowsTick(long now)
    {
        foreach (var kv in _w226dPending)
            if (now - kv.Value.At > 5000 && _w226dPending.TryRemove(kv.Key, out _))
            {
                Interlocked.Increment(ref _w226dVerdictsLate);
                Wo226DuelLog($"blow n={kv.Key} dir=out verdict=? -- no verdict came back in 5 s");
            }
    }

    /// <summary>The defender: the partner's blow arrived (his claim) while a duel with him runs. This game judges it and applies it once.
    /// Never awaited by the receive loop (the judge reads the damage back 0.8 s later); the blow's number is taken before the first wait,
    /// so the numbers follow the order the claims came in.</summary>
    private void Wo226DuelJudge(byte attacker, PlayerHitV8 hit, CancellationToken ct)
    {
        uint id = _w226dId;
        int n = Interlocked.Increment(ref _w226dBlowsIn);
        Wo233DuelFought();
        _ = Task.Run(async () =>
        {
            try { await Wo226DuelJudgeAsync(attacker, hit, id, n, ct); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Wo226DuelLog($"blow n={n} dir=in the judge failed ({ex.GetType().Name}: {ex.Message})"); }
        });
    }

    private async Task Wo226DuelJudgeAsync(byte attacker, PlayerHitV8 hit, uint id, int n, CancellationToken ct)
    {
        long t0 = Environment.TickCount64;
        bool missile = (hit.Flags & PlayerHitV8.FlagMissile) != 0;
        HitVerdict verdict = HitVerdict.Hit;
        float hp = hit.Health, st = hit.Stamina;
        string how = "claim(not-asked)";
        bool applied = false;
        if (W226DuelEngineJudge && !missile)
        {
            string gid = attacker.ToString(CultureInfo.InvariantCulture);
            long now = Environment.TickCount64;
            ActionRowCatalog.Row? last = _w173LastRow.TryGetValue(gid, out var lr) ? lr.Row : null;
            Wo166Rules.Strike f = (_w173LastRow.TryGetValue(gid, out var lr2) ? Wo173Rules.FieldsFor(lr2.Row, lr2.At, now) : null) ?? Wo210Rules.FallbackStrike(last);
            try
            {
                byte[] name = Encoding.ASCII.GetBytes("kcd2mp_" + gid);
                var body = new byte[10 + name.Length];
                body[0] = 5;
                body[1] = (byte)(Wo165Rules.FlagsFor(true) | Wo178Rules.ReplayFlagReact);
                // bit 0: the figure reads Striking for the call; bit 1: the perfect block's rule (the DLL: his block went up in the window)
                body[2] = (byte)((W226DuelStrike ? 1 : 0) | (W226On("w226_pduel_pb") ? 2 : 0));
                body[3] = unchecked((byte)f.Type); body[4] = unchecked((byte)f.Zone); body[5] = unchecked((byte)f.Hand);
                BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(6), f.Strength is > 0f and <= 4f ? f.Strength : 1.0f);
                name.CopyTo(body, 10);
                var r = await _combat.Wo163Async(Protocol.Wo226OpDuel, body, ct);
                string? text = r is { } rr && rr.Payload.Length > 0 ? Encoding.ASCII.GetString(rr.Payload) : null;
                if (Wo165Rules.TryParseReplay(text, out uint seq, out string engine, out string refused) && Wo165Rules.Outcome(engine) != HitVerdict.None)
                {
                    var outcome = Wo165Rules.Outcome(engine);
                    // WO-232 (mp_w232_duel_fast): the verdict is known now -- it goes back at once; its damage follows the read below
                    if (W232On("w232_duel_fast"))
                    {
                        Interlocked.Increment(ref _w232FirstSent);
                        _ = Wo226DuelSendAsync(attacker, Wo226DuelWire.Verdict, id, n.ToString(CultureInfo.InvariantCulture),
                                               $"{HitVerdictMsg.VerdictName(outcome)},-1,-1,first");
                        Wo226DuelLog(FormattableString.Invariant($"W232-JUDGE blow n={n} first={HitVerdictMsg.VerdictName(outcome)} judge_ms={Environment.TickCount64 - t0} -- sent at once"));
                    }
                    await Task.Delay(Wo165Rules.DamageReadMs, ct);
                    var d = await _combat.Wo165ReplayDamageAsync(seq, ct);
                    var call = Wo165Rules.Decide(outcome, d?.State ?? 0, d?.Health ?? 0, d?.Stamina ?? 0);
                    verdict = outcome;
                    if (call == Wo165Rules.DamageCall.FallbackApplyHost) how = "claim(engine-applied-nothing)";
                    else
                    {
                        applied = true; how = call == Wo165Rules.DamageCall.EngineMerged ? "engine(merged)" : "engine";
                        hp = d is { State: 2 } x ? x.Health : -1; st = d is { State: 2 } y ? y.Stamina : -1;
                    }
                }
                else if (refused == Wo178Rules.RefusedOutOfReach) { verdict = HitVerdict.Missed; hp = 0; st = 0; applied = true; how = "engine(out-of-reach)"; }
                else how = $"claim({(refused.Length > 0 ? refused : "engine-" + engine)})";
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { how = $"claim({ex.GetType().Name})"; }
        }
        else if (missile) how = "claim(missile)";
        if (!applied)
        {
            // the claim, once: the attacker's game computed it (0.65.6's friendly fire). Nothing if the duel ended while this one was judged.
            if (Wo226DuelPvpOpen(attacker) && _w226dId == id)
            {
                var r = await _combat.ApplyPvpHitAsync(hit.Stamina, hit.Health, Wo155PvpFlags(hit.Flags), attacker, ct);
                if (!r.Ok) how += "+FAILED";
            }
            else { how = "dropped(the duel was over)"; hp = 0; st = 0; verdict = HitVerdict.None; }
            Interlocked.Increment(ref _w226dBlowClaim);
        }
        else Interlocked.Increment(ref _w226dBlowEngine);
        if ((int)verdict is >= 0 and < 8) Interlocked.Increment(ref _w226dByVerdict[(int)verdict]);
        string vname = HitVerdictMsg.VerdictName(verdict);
        Wo226DuelLog(FormattableString.Invariant($"blow n={n} dir=in verdict={vname} hp={hp:F1} st={st:F1} how={how} claim={hit.Health:F1}/{hit.Stamina:F1} judge_ms={Environment.TickCount64 - t0}"));
        _ = Wo226DuelSendAsync(attacker, Wo226DuelWire.Verdict, id, n.ToString(CultureInfo.InvariantCulture),
                               FormattableString.Invariant($"{vname},{hp:F1},{st:F1},{(applied ? "engine" : "claim")}"));
    }

    /// <summary>The attacker: the defender's verdict on his blow number n.</summary>
    private void Wo226DuelOnBlowFrame(byte src, Wo226DuelWire.Msg d)
    {
        if (d.Verb != Wo226DuelWire.Verdict || d.Id != _w226dId || !int.TryParse(d.A, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) return;
        var f = d.B.Split(',');
        if (f.Length != 4) return;
        if (f[3] == "first")   // WO-232: the defender's engine judged it; the damage comes in the next word
        {
            long since = _w226dPending.TryGetValue(n, out var p0) ? Environment.TickCount64 - p0.At : -1;
            Wo232DuelShown(n, f[0], since);
            return;
        }
        Wo232DuelFinal(n, f[0]);
        Interlocked.Increment(ref _w226dVerdictsBack);
        long wait = _w226dPending.TryRemove(n, out var p) ? Environment.TickCount64 - p.At : -1;
        Wo226DuelLog($"blow n={n} dir=out verdict={f[0]} hp={f[1]} st={f[2]} how={f[3]} claim={(wait >= 0 ? FormattableString.Invariant($"{p.Hp:F1}/{p.St:F1}") : "?")} wait_ms={wait}");
    }
}
