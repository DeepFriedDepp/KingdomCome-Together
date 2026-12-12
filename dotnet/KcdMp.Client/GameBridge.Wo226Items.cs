// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-226 (docs/WO-226-findings.md): the field fixes' agent halves.
public partial class GameBridge
{
    private string Wo226ItemStats() =>
        FormattableString.Invariant($" | swings out of sight={Interlocked.Read(ref _w226SwingFar)} (shown anyway {Interlocked.Read(ref _w226SwingFarShown)}) by a body dead here={Interlocked.Read(ref _w226SwingDead)} sight_m={W226Rules.SwingSightM:F0}")
        + $" | lane rows over 500 ms: handled={Interlocked.Read(ref _w226LaneSlow)} waited={Interlocked.Read(ref _w226LaneSlowWait)} worst_ms={Interlocked.Exchange(ref _w226LaneWorstMs, 0)}"
        + $" | outfits kept={_w226Outfit.Count} not_here_yet={_w226OutfitWant.Count} checked_again={Interlocked.Read(ref _w226OutfitRechecks)} dressed_when_it_appeared={Interlocked.Read(ref _w226OutfitLate)} dressed_again_after_its_own_change={Interlocked.Read(ref _w226OutfitRedress)} sent_again_for_a_joiner={Interlocked.Read(ref _w226OutfitResends)}";

    // ---------------------------------------------------------------- field fix 1: a copy is dressed when it is there, and stays so
    // The host sends a body's worn set once: when it changes or the body enters the stream. 0.65.6 dropped the row when the copy was not
    // there yet (a stand-in the host's game spawned: the dice camp's people), never looked again when the copy changed its own clothes
    // (its own night undress), and sent nothing to a second joiner for bodies the first one had been sent.
    private readonly ConcurrentDictionary<string, ExtraRow> _w226Outfit = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (long First, long Last)> _w226OutfitWant = new(StringComparer.Ordinal);
    private readonly HashSet<byte> _w226OutfitPeers = [];
    private bool _w226OutfitBacklog;
    private long _w226OutfitRechecks, _w226OutfitLate, _w226OutfitRedress, _w226OutfitResends;
    private string[] _w226OutfitRound = [];
    private int _w226OutfitAt, _w226OutfitBusy;

    /// <summary>The host: the read's size byte -- with its high bit when a joiner is new (the DLL then hands every body out again).</summary>
    // when every streamed body's worn set is to be sent again (ms, TickCount64): 5 s and 30 s after a joiner's join completed. The
    // bench (run p1b-on): sent when the joiner CONNECTED, 75 s before he was in the world, the rows were lost as in the field.
    private readonly ConcurrentQueue<long> _w226OutfitResendAt = new();

    /// <summary>The host: a joiner's join has completed (he is in the world, his copies bind now).</summary>
    private void Wo226JoinerInTheWorld()
    {
        long now = Environment.TickCount64;
        _w226OutfitResendAt.Enqueue(now + 5_000);
        _w226OutfitResendAt.Enqueue(now + 30_000);
    }

    private long _w226HeldBackRetries, _w226OutfitGivenUp;
    private readonly ConcurrentDictionary<string, (string Diff, int Tries)> _w226OutfitTries = new(StringComparer.Ordinal);

    /// <summary>
    /// Field fix 4 (the bench, run p1b-on: a guest's copy stood 3.5 min while its host NPC sat). WO-211 holds back a placement into the
    /// seat a copy was released from under 2 s ago, "the next apply places it" -- but the host sends a line only when it changes, so a
    /// host NPC that got up and sat down again inside the guard was never placed until it moved on. The held-back placement is made
    /// once the guard has passed, when the host's line is still that one.
    /// </summary>
    private void Wo226RetryHeldBack(string name, ActivityState a)
    {
        if (!W226On("w226_seat_object")) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay((int)Wo211Rules.ReseatAfterReleaseMs + 300);
                if (!W141Joiner || !_w141HostRows.TryGetValue(name, out var cur) || cur != a) return;   // the host's line moved on: its own apply came
                if (_w141Blocked.ContainsKey(name) || W151InFight(name)) return;
                long k = Interlocked.Increment(ref _w226HeldBackRetries);
                if (k <= 40 || k % 50 == 0) Console.WriteLine($"W226-SEAT npc={name}: the placement held back after its release is made now (the host's line is still {a.Normalised()}) [n={k}]");
                await Wo141ApplyAsync(name, a, "held back after a release");
            }
            catch { }
        });
    }

    private byte Wo226OutfitAsk(List<byte> peers)
    {
        bool fresh = peers.Any(p => !_w226OutfitPeers.Contains(p));   // a partner the join protocol did not announce (a reconnect)
        _w226OutfitPeers.Clear();
        foreach (byte p in peers) _w226OutfitPeers.Add(p);
        if (!W226On("w226_order_dress")) return 12;
        long now = Environment.TickCount64;
        string why = fresh ? "a partner is new on the link" : "";
        while (_w226OutfitResendAt.TryPeek(out long at) && at <= now) { _w226OutfitResendAt.TryDequeue(out _); fresh = true; why = "a joiner's join has completed"; }
        if (fresh) { Interlocked.Increment(ref _w226OutfitResends); Console.WriteLine($"W226-DRESS {why}: every streamed body's worn set is sent again"); }
        return (byte)(fresh ? 24 | 0x80 : 24);
    }

    private void Wo226NoteOutfit(ExtraRow r) { if (W226On("w226_order_dress")) _w226Outfit[r.Name] = r; }

    private void Wo226OutfitNotHere(string name)
    {
        if (!W226On("w226_order_dress")) return;
        long now = Environment.TickCount64;
        _w226OutfitWant.AddOrUpdate(name, _ => (now, now), (_, v) => (v.First, now));
    }

    /// <summary>The joiner, four times a second: one kept set is compared with what its copy wears now. A copy that was not there when
    /// its row came is looked for every 3 s (3 minutes long); the others in turn, two a second, while the host streams them.</summary>
    private void Wo226OutfitTick(long n)
    {
        if (!W137Joiner || !W216On("outfits") || !W226On("w226_order_dress") || _w226Outfit.IsEmpty) return;
        if (Wo230SceneRests("the dress check", null)) return;   // WO-230: nothing of the mod's dresses a body while a scene plays here
        if (Interlocked.CompareExchange(ref _w226OutfitBusy, 1, 0) != 0) return;
        long now = Environment.TickCount64;
        string? pick = null; bool late = false;
        foreach (var kv in _w226OutfitWant)
        {
            if (now - kv.Value.First > 180_000) { _w226OutfitWant.TryRemove(kv.Key, out _); continue; }
            if (now - kv.Value.Last >= 3000) { pick = kv.Key; late = true; break; }
        }
        if (pick is null && n % 2 == 0)
        {
            long stamp = W147StampMs(System.Diagnostics.Stopwatch.GetTimestamp());
            for (int tries = 0; tries < 40 && pick is null; tries++)
            {
                if (_w226OutfitAt >= _w226OutfitRound.Length) { _w226OutfitRound = [.. _w226Outfit.Keys]; _w226OutfitAt = 0; if (_w226OutfitRound.Length == 0) break; }
                string c = _w226OutfitRound[_w226OutfitAt++];
                if (_w226OutfitWant.ContainsKey(c)) continue;
                if (_w187Stream.TryGetValue(c, out var s) && stamp - s.ReadMs < 5000) pick = c;   // streamed now: its copy is on this screen
            }
        }
        if (pick is null || !_w226Outfit.TryGetValue(pick, out var row)) { Interlocked.Exchange(ref _w226OutfitBusy, 0); return; }
        string name = pick; bool wasLate = late;
        _ = Task.Run(async () =>
        {
            try
            {
                Interlocked.Increment(ref _w226OutfitRechecks);
                var mine = await Wo216OutfitOfAsync(name);
                if (mine is null) { if (wasLate) Wo226OutfitNotHere(name); return; }
                _w226OutfitWant.TryRemove(name, out _);
                var (add, rem) = Wo216Rules.OutfitDiff(row.Worn, mine);
                if (add.Count == 0 && rem.Count == 0) { _w226OutfitTries.TryRemove(name, out _); return; }
                // the same difference dressed twice and still there: an item its copy cannot put on (the bench, run p1b-on: one body
                // dressed seven times in a row for one missing item) -- left as it is until the host's set or the difference changes
                string diff = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData([.. add.SelectMany(x => x), 0xFF, .. rem.SelectMany(x => x)]));
                var t = _w226OutfitTries.AddOrUpdate(name, _ => (diff, 1), (_, o) => o.Diff == diff ? (diff, o.Tries + 1) : (diff, 1));
                if (t.Tries > 2)
                {
                    if (t.Tries == 3) { long g = Interlocked.Increment(ref _w226OutfitGivenUp); Console.WriteLine($"W226-DRESS npc={name} dressed twice, its copy still differs from the host's set (put_on={add.Count} take_off={rem.Count}): left as it is until the set changes [n={g}]"); }
                    return;
                }
                long k = wasLate ? Interlocked.Increment(ref _w226OutfitLate) : Interlocked.Increment(ref _w226OutfitRedress);
                if (k <= 80 || k % 50 == 0)
                    Console.WriteLine($"W226-DRESS npc={name} {(wasLate ? "its copy was not here when the host's set came: dressed now" : "its copy no longer wears the host's set: dressed again")} (host={row.Worn.Count} copy={mine.Count} put_on={add.Count} take_off={rem.Count}) [n={k}]");
                await Wo216OnOutfitAsync(row, again: true);
            }
            catch (Exception ex) { Console.WriteLine($"MP-W226 outfit check failed: {ex.GetType().Name}: {ex.Message}"); }
            finally { Interlocked.Exchange(ref _w226OutfitBusy, 0); }
        });
    }

    // ---------------------------------------------------------------- field fix 3: a host NPC's swing this player cannot see
    private long _w226SwingFar, _w226SwingFarShown, _w226SwingDead, _w226SwingLines;

    /// <summary>This player's distance to the host's last sample of <paramref name="npc"/> (metres on the ground); -1 when unknown.</summary>
    private float Wo226CopyDistM(string npc) =>
        _w187Stream.TryGetValue(npc, out var s) && (_lastX != 0 || _lastY != 0) ? Wo187Rules.Dist2D(s.X, s.Y, _lastX, _lastY) : -1f;

    /// <summary>The swing watch's verdict on a host NPC's swing (WO-167 C3), judged for what this player can see. The field (0.65.6):
    /// 16 of the 18 swings "never animated" were by copies 120-280 m from the joiner (a fight beside the host; this game does not
    /// animate a body that far) and one by a body already dead here. True: counted apart, not as a swing this screen failed to show.</summary>
    private bool Wo226SwingNotThisScreens(string npc, bool shown)
    {
        float d = Wo226CopyDistM(npc);
        long k = Interlocked.Increment(ref _w226SwingLines);
        if (k <= 400 || k % 100 == 0)
            Console.WriteLine(FormattableString.Invariant($"W226-SWING npc={npc} d_m={d:F0} seen={(shown ? "shown" : "no-anim")} [n={k}]"));
        if (!W226On("w226_swing_sight")) return false;
        var why = W226Rules.SwingOffScreen(d, _w172Dead.ContainsKey(npc), shown);
        if (why == W226Rules.OffScreen.No) return false;
        if (why == W226Rules.OffScreen.Dead) Interlocked.Increment(ref _w226SwingDead);
        else if (shown) Interlocked.Increment(ref _w226SwingFarShown);
        else Interlocked.Increment(ref _w226SwingFar);
        return true;
    }

    // ---------------------------------------------------------------- field fix 7: what the lane's age is made of
    private long _w226LaneSlow, _w226LaneSlowWait, _w226LaneWorstMs;

    /// <summary>One activity row handled (its body's own queue): a row that waited or took over half a second is named -- the body, the
    /// frame type and row kind, how long it waited for its turn and how long its handler took. The briefing's "queue" (act_lag_ms) is
    /// the age of the oldest such row.</summary>
    private void Wo226NoteLaneRow(string body, int type, byte kind, long waitMs, long tookMs, long[] parts)
    {
        if (tookMs > Interlocked.Read(ref _w226LaneWorstMs)) Interlocked.Exchange(ref _w226LaneWorstMs, tookMs);
        if (tookMs < 500 && waitMs < 500) return;
        long k = tookMs >= 500 ? Interlocked.Increment(ref _w226LaneSlow) : Interlocked.Increment(ref _w226LaneSlowWait);
        if (k <= 300 || k % 50 == 0)
            Console.WriteLine($"W226-LANE body={body} type=0x{type:X2} kind={kind} waited_ms={waitMs} took_ms={tookMs} of it: console_calls={parts[2]} {parts[0]} ms, pipe_requests={parts[3]} {parts[1]} ms (slowest op 0x{parts[5]:X4} {parts[4]} ms), other {Math.Max(0, tookMs - parts[0] - parts[1])} ms [n={k}]");
    }
}

/// <summary>WO-226's pure rules (tested: Wo226Tests).</summary>
public static class W226Rules
{
    /// <summary>Field fix 3: beyond this a copy's swing is not on this player's screen (the engine stops animating a far body; the bench
    /// measured where).</summary>
    public const float SwingSightM = 100f;

    public enum OffScreen { No, Far, Dead }

    /// <summary>A swing the watch looked at: is it one this screen could not show at all (the copy out of sight, or dead here)? An unknown
    /// distance (-1) is on screen (counted as before); a shown swing by a dead body is counted as shown.</summary>
    public static OffScreen SwingOffScreen(float distM, bool deadHere, bool shown)
    {
        if (distM > SwingSightM) return OffScreen.Far;
        if (deadHere && !shown) return OffScreen.Dead;
        return OffScreen.No;
    }
}
