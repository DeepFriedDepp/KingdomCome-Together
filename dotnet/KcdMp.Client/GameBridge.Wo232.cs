// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-232 (docs/WO-232-findings.md): the switches, and the duel's numbers.
//
// Phase 1 (duels between the players, finished). The 0.66.6 field duel: seven blows judged in 96 s, five took no health, two read
// "missed", every verdict 0.84-0.91 s after its claim. The causes, read in the code and the field logs:
//   the claim waited 0.6 s   the attacker's game measured the figure's loss for 0.6 s before the claim left (hits.cpp kWatchS), and a
//                            blow that cost the figure nothing was never sent at all; two blows inside the 0.6 s were one claim
//   the verdict waited 0.8 s the defender's game knew hit / blocked / perfect block the moment its engine judged, and then waited for
//                            the damage read (Wo165Rules.DamageReadMs) before it said anything
//   "missed"                 the defender's reach test ran on the claim's arrival, 0.6 s and a link later, against where the figure
//                            stood then (2.63 m against a 2.00 m limit) -- a blow the attacker's own engine had seen land
// Log tags: W232-CFG, W232-SHOWN, W232-CORRECT, W232-JUDGE, MP-W232-STATS.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w232On = new(StringComparer.Ordinal);
    // the bench twin wins over a console "on"
    private bool W232On(string name) => (_w232On.TryGetValue(name, out bool v) ? v : W232Switch.Default(name)) && !W232Switch.TwinOff(name);

    private long _w232Shown, _w232Corrected, _w232ShownMsSum, _w232ShownMsMax, _w232FirstSent, _w232ZeroClaims;
    private readonly ConcurrentDictionary<int, string> _w232FirstVerdict = new();   // the attacker: blow n -> the verdict first shown

    private Task Wo232TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W232Cfg then KCD2MP_W232Cfg(\"{string.Join(',', W232Switch.Names.Select(n => n + "=" + (W232On(n) ? "on" : "off")))}\") end");

    private void Wo232OnConnect(CancellationToken ct) => _ = Wo232TellModAsync();

    private string Wo232StatsLine()
    {
        long shown = Interlocked.Read(ref _w232Shown);
        return $"MP-W232-STATS {string.Join(' ', W232Switch.Names.Select(n => $"{n}={(W232On(n) ? "on" : "off")}"))} | duel_first_verdicts_sent={Interlocked.Read(ref _w232FirstSent)} " +
               $"duel_shown={shown} duel_corrected={Interlocked.Read(ref _w232Corrected)} duel_shown_mean_ms={(shown > 0 ? Interlocked.Read(ref _w232ShownMsSum) / shown : -1)} " +
               $"duel_shown_max_ms={Interlocked.Read(ref _w232ShownMsMax)} duel_zero_claims_sent={Interlocked.Read(ref _w232ZeroClaims)} " +
               $"duel_half_asked={Interlocked.Read(ref _w232HalfAsked)} played={Interlocked.Read(ref _w232HalfPlayed)} no_row={Interlocked.Read(ref _w232HalfNoRow)} refused={Interlocked.Read(ref _w232HalfRefused)} | {Wo232DiceStats()} | quest_steps_not_replayed={Interlocked.Read(ref _w232StepSkipped)} scene_tails_free={Interlocked.Read(ref _w232TailFree)} talks_at_once={Interlocked.Read(ref _w232TalkAtOnce)} clock_stands_told={Interlocked.Read(ref _w232StandTold)} clock_stand_sets={Interlocked.Read(ref _w232StandSets)} video_own={Interlocked.Read(ref _w232VideoOwn)} step_leftover_talks={Interlocked.Read(ref _w232LeftoverTalks)} duel_cue_strikes={Interlocked.Read(ref _w232CueStrikes)}";
    }

    /// <summary>The 4 Hz session tick: the switches to the script every 60 s, the stats every 30 s.</summary>
    private void Wo232Tick(long n)
    {
        if (n % 240 == 137) _ = Wo232TellModAsync();
        if (n % 120 == 113 && (W137Host || W137Joiner)) Console.WriteLine(Wo232StatsLine());
    }

    private void Wo232OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w232_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W232Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W232 cfg refused: '{arg}'"); return; }
                _w232On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W232 cfg {arg}");
                _ = Wo228PushNativeAsync();   // the DLL's bits ride in WO-228's word
                _ = Wo232TellModAsync();
                return;
            }
            case "w232_status":
                Console.WriteLine(Wo232StatsLine());
                return;
            case "w232_dtable":   // 3.A: the joiner's "Play dice" at a town table (the seated copy's name)
                Wo232DiceTable(arg ?? "");
                return;
        }
    }

    /// <summary>The attacker: the defender's first word on blow n (his engine's verdict, before its damage is read) -- what this
    /// player's screen is told first. Counted with the time since the claim left.</summary>
    // ---- item 4 (mp_w232_duel_half): the winner's clinch strike -- the loser's half on the partner's figure on the winner's screen.
    // The winner's own engine plays his half; the figure is the partner's stream and played nothing (WO-197's victim half is for inbound
    // rows and copies; on the winner's screen the row is his own outbound one). The game's own victim row of the strike (the tables'
    // sync_attack -> sync_hit mirror, the figure's weapon) is played on the figure, never on a local player's body (the DLL refuses it).
    private const byte Wo232PairVictimOnly = 0x02;
    private long _w232HalfAsked, _w232HalfPlayed, _w232HalfNoRow, _w232HalfRefused;

    private async Task Wo232DuelHalfAsync(Guid rowGuid)
    {
        if (!W232On("w232_duel_half") || !Wo226DuelRunning) return;
        if (!_rowCatalog.IsCompletedSuccessfully || _rowCatalog.Result is not { } cat || !cat.TryGet(rowGuid, out var row) || row.Table != "combat_action_sync_attack") return;
        string gid = _w226dPartner.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!_ghostEntityIds.TryGetValue(gid, out uint fe) || fe == 0) return;
        Interlocked.Increment(ref _w232HalfAsked);
        var (hands, handTags) = await Wo190HandsAsync(fe);
        IReadOnlyList<string>? weapon = hands is Wo190Rules.HandsArmed or Wo190Rules.HandsBare && handTags.Length > 0 ? handTags.Split('+', StringSplitOptions.RemoveEmptyEntries) : null;
        var vr = cat.VictimRow(row, weapon, Wo197Rules.ManClass);
        if (vr is null)
        {
            Interlocked.Increment(ref _w232HalfNoRow);
            Wo226DuelLog($"W232-CLINCH half=none row=\"{row.Spec}\" -- the game's tables have no loser's row for this strike");
            return;
        }
        var r = await Wo197PairOpAsync(0, fe, Wo232PairVictimOnly, "", vr.Value.Row.Spec, CancellationToken.None);
        bool ok = r is { Ok: true, Payload.Length: >= 7 } p && p.Payload[4] == 0;
        Interlocked.Increment(ref ok ? ref _w232HalfPlayed : ref _w232HalfRefused);
        Wo226DuelLog($"W232-CLINCH half={(ok ? "played" : "refused")} figure=kcd2mp_{gid} row=\"{row.Spec}\" victim_row=\"{vr.Value.Row.Spec}\" " +
                     $"result={(r is null ? "no-answer" : r.Value.Ok ? r.Value.Payload[4].ToString(System.Globalization.CultureInfo.InvariantCulture) : "reason-" + r.Value.Reason)}");
    }

    // a costless contact 0.25 s after a blow that cost something is the same swing's second contact (bench p1b-du: every fist blow sent
    // one at +250 ms, "landed at frame -1"); it is not a blow of its own
    private long _w232LastDuelClaimMs = long.MinValue / 2;
    private bool Wo232ZeroClaimIsOwnBlow() => Environment.TickCount64 - Interlocked.Read(ref _w232LastDuelClaimMs) > W232SameSwingMs;
    private const int W232SameSwingMs = 400;

    private void Wo232DuelShown(int n, string verdict, long sinceClaimMs)
    {
        Interlocked.Increment(ref _w232Shown);
        if (sinceClaimMs >= 0)
        {
            Interlocked.Add(ref _w232ShownMsSum, sinceClaimMs);
            long m;
            while (sinceClaimMs > (m = Interlocked.Read(ref _w232ShownMsMax)) && Interlocked.CompareExchange(ref _w232ShownMsMax, sinceClaimMs, m) != m) { }
        }
        _w232FirstVerdict[n] = verdict;
        Wo226DuelLog($"W232-SHOWN blow n={n} verdict={verdict} ms={sinceClaimMs} -- the defender's engine judged it; its damage follows");
    }

    /// <summary>The attacker: the final verdict of a blow whose first word was already shown. A different verdict is a correction.</summary>
    private void Wo232DuelFinal(int n, string verdict)
    {
        if (!_w232FirstVerdict.TryRemove(n, out var first) || first == verdict) return;
        Interlocked.Increment(ref _w232Corrected);
        Wo226DuelLog($"W232-CORRECT blow n={n} first={first} final={verdict}");
    }

    private long _w232StepSkipped;
    private readonly ConcurrentDictionary<string, long> _w232OwnStep = new(StringComparer.Ordinal);

    /// <summary>The host has set this State (a host change reached this copy) and this copy's own world has not moved it since.</summary>
    private bool W232HostValueStands(string path) =>
        _w232HostRecent.TryGetValue(path, out var h) && (!_w232OwnStep.TryGetValue(path, out long own) || own < h.AtMs);

    /// <summary>w232_quest_step: this copy's own world moved a State (the joiner's own change, before any veto).</summary>
    private void W232NoteOwnStep(QuestChange c)
    {
        if (c.Old == c.New) return;
        if (_w232OwnStep.Count > 4096) _w232OwnStep.Clear();
        _w232OwnStep[c.Path] = Environment.TickCount64;
    }

    /// <summary>w232_quest_step: true = this copy is on the host's new value already (the step is not replayed).</summary>
    private async Task<bool> W232StepAlreadyThereAsync(QuestChange c)
    {
        try
        {
            var r = await _combat.Wo137ReadStatesAsync([c.Path]);
            if (r is not { Count: 1 } || !r[0].Found || !r[0].Ok) return false;
            int here = r[0].Val;
            long ago = _w232OwnStep.TryGetValue(c.Path, out long at) ? Environment.TickCount64 - at : -1;
            if (!W232Switch.StepNotReplayed(c.Port, c.Old, c.New, here, ago)) return false;
            Interlocked.Increment(ref _w232StepSkipped);
            Interlocked.Increment(ref _w137Unchanged);
            Console.WriteLine(FormattableString.Invariant(
                $"W232-STEP host change #{c.Seq} {c.Path} {c.Port} {c.Old}->{c.New} not replayed: this copy is on {here}{(here == c.New ? " already" : $", where its own world moved it {ago / 1000.0:F1} s ago")} (its own world stepped it)"));
            return true;
        }
        catch { return false; }
    }

    private long _w232TailFree, _w232TalkAtOnce;
    private string _w232TailLast = "";

    /// <summary>w232_scene_tail: the joiner counts as free for a story conversation in his scene's tail (logged once a scene).</summary>
    private void W232NoteTail(byte j, string scene, bool behind = false)
    {
        string key = $"{j}:{scene}";
        if (key == _w232TailLast) return;
        _w232TailLast = key;
        Interlocked.Increment(ref _w232TailFree);
        Console.WriteLine(behind
            ? $"W232-TAIL joiner {j}: his copy of '{scene}' plays on a moment after its content ended here -- it does not keep a story conversation back (he joins it as a listener when it ends)"
            : $"W232-TAIL joiner {j}: the content of '{scene}' has ended on his game -- its tail does not keep a story conversation back");
    }
    // ---------------------------------------------------------------- w232_clock_stands (p2-m09_h)

    private uint _w232StandT;
    private DateTime _w232StandSinceUtc = DateTime.MinValue;
    private long _w232StandTold, _w232StandSets, _w232VideoOwn;
    private bool _w232StandLogged;

    /// <summary>The host: the ratio its clock message tells -- 0 while its own game holds the clock (fresh readings that have not moved
    /// for 20 s: a quest's held time, a talk), else the game's ratio as before.</summary>
    private double W232HostClockRatio(uint t)
    {
        var now = DateTime.UtcNow;
        if (t != _w232StandT || _w232StandSinceUtc == DateTime.MinValue) { _w232StandT = t; _w232StandSinceUtc = now; }
        bool stands = W232On("w232_clock_stands") &&
                      W232Switch.ClockStands((long)(now - _w232StandSinceUtc).TotalMilliseconds, (long)(now - _lastPollUtc).TotalMilliseconds);
        if (stands != _w232StandLogged)
        {
            _w232StandLogged = stands;
            if (stands) Interlocked.Increment(ref _w232StandTold);
            Console.WriteLine(FormattableString.Invariant($"W232-CLOCK host: this game's clock {(stands ? $"stands at {t} (no move in {(now - _w232StandSinceUtc).TotalSeconds:F0} s) -- the joiner's clock is told to stand with it" : "runs again -- the joiner's follows at the game's ratio")}"));
        }
        return stands ? 0.0 : WorldTimeRatio;
    }

    /// <summary>The joiner: the host's clock stands -- this clock stands too (ratio 0), set to the host's when they are apart.</summary>
    private async Task W232ClockStandsAsync(uint host, uint mine)
    {
        // standing with the host already (WO-144): the clock is held at 0 by the mod's own follow, which keeps its ratio to give back
        if (!_w144Following) await Wo200RatioAsync(0.0, "the host's clock stands");
        double myNow = mine + (DateTime.UtcNow - _lastPollUtc).TotalSeconds * (_w144Following || double.IsNaN(_w200Ratio) ? 0 : _w200Ratio);
        double err = myNow - host;
        if (!W232Switch.StandSet(err) || DateTime.UtcNow < _w232StandSetQuietUtc) return;
        _w232StandSetQuietUtc = DateTime.UtcNow.AddSeconds(10);
        long k = Interlocked.Increment(ref _w232StandSets);
        if (err > 0)
        {
            var r = await _combat.Wo140PullAsync(mine, host);
            if (r is { Result: 1 } ok) { _lastPolledWorldTime = ok.After; _lastPollUtc = DateTime.UtcNow; _suppressJumpUntilUtc = DateTime.UtcNow.AddSeconds(30); }
            Console.WriteLine(FormattableString.Invariant($"W232-CLOCK joiner: the host's clock stands at {host}; this one was {err:+0;-0} game s from it -- {(r is { Result: 1 } o ? $"set {o.Before} -> {o.After}" : "the pull did not land")} [n={k}]"));
        }
        else
        {
            _suppressJumpUntilUtc = DateTime.UtcNow.AddSeconds(30);
            await ExecLuaAsync(FormattableString.Invariant($"pcall(function() Calendar.SetWorldTime({host}) end)"));
            _lastPolledWorldTime = host; _lastPollUtc = DateTime.UtcNow;
            Console.WriteLine(FormattableString.Invariant($"W232-CLOCK joiner: the host's clock stands at {host}; this one was {err:+0;-0} game s from it -- set forward to it [n={k}]"));
        }
    }

    private DateTime _w232StandSetQuietUtc = DateTime.MinValue;
}
