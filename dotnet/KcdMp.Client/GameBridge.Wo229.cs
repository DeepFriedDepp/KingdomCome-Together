// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using System.Globalization;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-229 (docs/WO-229-findings.md): the stuck joiner, the failed rescue and the text overlay -- the switches' agent half and Phase 1.
//
// Phase 1 (mp_w229_place_free): every placement of the mod -- a scene's nudge, the leash's pull, a join's "beside the host", a scene
// follow, mp_unstuck's "beside the partner" -- puts the player only where his body fits: the script asks the engine's own physics
// (Physics.SamplePhysEnvironment: everything solid within a body's spheres, walls, carts, crates, people) at each candidate; a refused
// spot is logged with what is there; the next one is tried (the rings around the point, then the host's own spot once he has stepped
// off it, then the old ground search). A second later the space is looked at again (a layer that loads in that second) and the player
// re-placed once if his body is inside something; the same look follows a layer the host's world switches on here and the end of a
// listened conversation (the field: the outer courtyard's coal cart appeared on the joiner the second his listen ended).
// Log tags: W229-PLACE, W229-LOOK, W229-CFG, W229-STATS.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w229On = new(StringComparer.Ordinal);
    // the bench twin wins over a console "on"
    private bool W229On(string name) => (_w229On.TryGetValue(name, out bool v) ? v : W229Switch.Default(name)) && !W229Switch.TwinOff(name);
    private long _w229Places, _w229PlacedFree, _w229SpotsRefused, _w229SnapRefused, _w229HostSpot, _w229OldWay, _w229Looks, _w229LookInside, _w229LookReplaced, _w229Unstuck, _w229LookNoAnswer;

    private Task Wo229TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W229Cfg then KCD2MP_W229Cfg(\"{string.Join(',', W229Switch.Names.Select(n => n + "=" + (W229On(n) ? "on" : "off")))}\") end");

    private void Wo229OnConnect(CancellationToken ct) => _ = Wo229TellModAsync();

    private string Wo229StatsLine() =>
        $"MP-W229-STATS {string.Join(' ', W229Switch.Names.Select(n => $"{n}={(W229On(n) ? "on" : "off")}"))} | places={Interlocked.Read(ref _w229Places)} placed_free={Interlocked.Read(ref _w229PlacedFree)} spots_refused={Interlocked.Read(ref _w229SpotsRefused)} snapped_refused={Interlocked.Read(ref _w229SnapRefused)} host_spot={Interlocked.Read(ref _w229HostSpot)} old_way={Interlocked.Read(ref _w229OldWay)} looks={Interlocked.Read(ref _w229Looks)} look_inside={Interlocked.Read(ref _w229LookInside)} look_replaced={Interlocked.Read(ref _w229LookReplaced)} look_no_answer={Interlocked.Read(ref _w229LookNoAnswer)} unstuck_freed={Interlocked.Read(ref _w229Unstuck)}{Wo229MoreStats()}";

    /// <summary>The 4 Hz session tick: the switches to the script every 60 s, the stats every 30 s.</summary>
    private void Wo229Tick(long n)
    {
        if (n % 240 == 119) _ = Wo229TellModAsync();
        if (n % 120 == 99 && (W137Host || W137Joiner)) Console.WriteLine(Wo229StatsLine());
    }

    private void Wo229OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w229_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W229Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W229 cfg refused: '{arg}'"); return; }
                _w229On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W229 cfg {arg}");
                _ = Wo229TellModAsync();
                return;
            }
            case "w229_status":
                Console.WriteLine(Wo229StatsLine());
                return;
            case "w229_debug":    // D: the game's combat debug drawing was on in a session (its own Shift+I keys) and the script put it back
                Interlocked.Increment(ref _w229DebugCleared);
                Console.WriteLine($"MP-W229 the game's combat debug drawing was turned off again in this session ({arg} cvar(s); its own Shift+I / Ctrl+Shift+I / Shift+P keys)");
                return;
            case "w229_inside":   // the script found this player's body inside something solid (mp_unstuck, a listen's end): freed here
                _ = Wo229FreeHereAsync(arg ?? "script", false);
                return;
            default:
                Wo229OnEventMore(name, arg);
                return;
        }
    }

    /// <summary>Phase 1: a placement beside (hx, hy, hz) at about <paramref name="dist"/> m where the player's body fits. dist &lt;= 0 (an
    /// exact spot: the leash's fallback onto a spot the host stood on) and the switch off take the old way unchanged.</summary>
    private async Task<CombatPipe.JoinPlaceReport?> W229PlaceAsync(float hx, float hy, float hz, float dist, string why, bool lookAgain = true,
        Func<string?>? stale = null)
    {
        // WO-233 (w233_join_first): the caller's placement may stop being wanted while the script looks for a spot (bench p2-rr1: a 3 s
        // space test) -- asked before every write; null = not placed
        bool Gone()
        {
            if (stale?.Invoke() is not { } no) return false;
            Console.WriteLine($"W229-PLACE {why}: not placed -- {no}");
            return true;
        }
        if (!W229On("w229_place_free") || !(dist > 0)) return Gone() ? null : await _combat.JoinPlaceAsync(hx, hy, hz, dist);
        Interlocked.Increment(ref _w229Places);
        var cands = Wo229Rules.Candidates(hx, hy, dist);
        string ans = await AskModAsync("KCD2MP_W229Pick", 3000, "\"" + Wo229Rules.CandidateArg(hz, cands) + "\"");
        var (free, refused) = Wo229Rules.ParsePick(ans);
        if (free.Count == 0 && refused.Count == 0)
        {
            Interlocked.Increment(ref _w229OldWay);
            Console.WriteLine($"W229-PLACE {why}: the script did not answer the space test ('{ans}') -- placed the old way (ground only)");
            return Gone() ? null : await _combat.JoinPlaceAsync(hx, hy, hz, dist);
        }
        Interlocked.Add(ref _w229SpotsRefused, refused.Count);
        if (refused.Count > 0)
            Console.WriteLine(FormattableString.Invariant($"W229-PLACE {why}: {refused.Count} of {cands.Count} spot(s) around ({hx:F1}, {hy:F1}, {hz:F1}) refused -- {string.Join("; ", refused.Take(12).Select(r => $"({cands[r.I].X:F1}, {cands[r.I].Y:F1}) {r.What}"))}{(refused.Count > 12 ? "; ..." : "")}"));
        foreach (int i in free)
        {
            if (Gone()) return null;
            _w179OwnMoveMs = Environment.TickCount64;
            var pr = await _combat.JoinPlaceAsync(cands[i].X, cands[i].Y, hz, 0.05f);   // the DLL's ground snap of this spot
            if (pr is not { Ok: true }) continue;
            string here = await AskModAsync("KCD2MP_W229Here", 2000);
            if (Wo229Rules.TryParseHere(here, out bool inside, out _, out _, out _, out string what) && inside)
            {
                Interlocked.Increment(ref _w229SnapRefused);
                Console.WriteLine(FormattableString.Invariant($"W229-PLACE {why}: the ground snap of ({cands[i].X:F1}, {cands[i].Y:F1}) put the body at ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1}) inside {what} -- next spot"));
                continue;
            }
            Interlocked.Increment(ref _w229PlacedFree);
            Console.WriteLine(FormattableString.Invariant($"W229-PLACE {why}: placed at ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1}), {Wo179Rules.Dist2D(hx, hy, pr.After[0], pr.After[1]):F1} m from ({hx:F1}, {hy:F1}) -- the body fits (spot {i + 1} of {cands.Count})"));
            if (lookAgain) _ = Wo229LookAgainAsync(why);
            return pr;
        }
        // the host's own spot, once he has stepped off it
        byte hid = _leashHostId != 0xFF ? _leashHostId : _hostModeFrom;
        if (W137Joiner && hid != 0xFF && _ghostLastPos.TryGetValue(hid, out var hp) && Wo229Rules.HostSpotFree(hx, hy, hp.X, hp.Y))
        {
            string a2 = await AskModAsync("KCD2MP_W229Pick", 2000, "\"" + Wo229Rules.CandidateArg(hz, [(hx, hy)]) + "\"");
            if (Wo229Rules.ParsePick(a2).Free.Count == 1 && !Gone())
            {
                _w179OwnMoveMs = Environment.TickCount64;
                var pr = await _combat.JoinPlaceAsync(hx, hy, hz, 0.05f);
                if (pr is { Ok: true })
                {
                    Interlocked.Increment(ref _w229HostSpot);
                    Console.WriteLine(FormattableString.Invariant($"W229-PLACE {why}: no spot around fits -- placed on the host's own spot ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1}), the host stands {Wo179Rules.Dist2D(hx, hy, hp.X, hp.Y):F1} m off it"));
                    if (lookAgain) _ = Wo229LookAgainAsync(why);
                    return pr;
                }
            }
        }
        Interlocked.Increment(ref _w229OldWay);
        Console.WriteLine($"W229-PLACE {why}: no spot within {dist + Wo229Rules.RingSteps[^1]:F1} m fits the body -- the nearest walkable point (the old ground search)");
        if (Gone()) return null;
        var last = await _combat.JoinPlaceAsync(hx, hy, hz, dist);
        if (lookAgain && last is { Ok: true }) _ = Wo229LookAgainAsync(why);
        return last;
    }

    /// <summary>Phase 1 item 3: a second after a placement (or a layer of the host's switched on here, or a listen's end) the body's space
    /// is looked at again; inside something solid, the player is placed once more, around where he stands.</summary>
    private async Task Wo229LookAgainAsync(string why)
    {
        if (!W229On("w229_place_free")) return;
        await Task.Delay(Wo229Rules.LookAgainMs);
        if (W179NotInWorld) return;
        await Wo229FreeHereAsync(why + ", 1 s later", true);
    }

    private async Task Wo229FreeHereAsync(string why, bool look)
    {
        if (!W229On("w229_place_free")) return;
        if (look) Interlocked.Increment(ref _w229Looks);
        // a look comes in the busy second after a placement or a layer: the joiner's queue can be seconds behind (the bench: 10 of 19
        // looks at 2 s had no answer, all in a scene's or a layer's load) -- the look waits longer than an answer a player waits for
        string here = await AskModAsync("KCD2MP_W229Here", look ? Wo229Rules.LookAnswerMs : 2000);
        if (!Wo229Rules.TryParseHere(here, out bool inside, out float x, out float y, out float z, out string what))
        {
            if (look) Interlocked.Increment(ref _w229LookNoAnswer);
            Console.WriteLine($"W229-LOOK {why}: no answer from the script ('{here}')");
            return;
        }
        if (!inside)
        {
            Console.WriteLine(FormattableString.Invariant($"W229-LOOK {why}: the body is free at ({x:F1}, {y:F1}, {z:F1})"));
            return;
        }
        Interlocked.Increment(ref _w229LookInside);
        Console.WriteLine(FormattableString.Invariant($"W229-LOOK {why}: the body at ({x:F1}, {y:F1}, {z:F1}) is inside {what} -- placed again"));
        string crime = W183CrimeProcess();
        if (crime != "") { Console.WriteLine($"W229-LOOK {why}: not moved -- crime: {crime} (a player in an arrest is never moved)"); return; }
        var pr = await W229PlaceAsync(x, y, z, 1.0f, why + " (again)", lookAgain: false);
        if (pr is { Ok: true })
        {
            Interlocked.Increment(ref _w229LookReplaced);
            if (why.StartsWith("mp_unstuck", StringComparison.Ordinal)) Interlocked.Increment(ref _w229Unstuck);
        }
    }

    /// <summary>A layer of the host's world switched on in this game (WO-189): the space looked at a second later.</summary>
    private void Wo229OnHostLayer(string profile)
    {
        if (W137Joiner && W229On("w229_place_free")) _ = Wo229LookAgainAsync($"the host's layer '{profile}'");
    }
}
