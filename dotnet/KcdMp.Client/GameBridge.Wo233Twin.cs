// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;

namespace KcdMp.Client;

// WO-233 Phase 4 D (mp_w233_twin_anim; Wo233TwinRules): the listener's copies play what the starter's dialogue twins play.
// Log tags: W233-TWINANIM.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, string> _w233TwinPlayed = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _w233TwinGate = new(1, 1);
    private long _w233TwinPlays, _w233TwinRefused, _w233TwinLetGo, _w233TwinQuiet;

    /// <summary>The listener, at each pose frame of the conversation he listens to (after the places went to the script).</summary>
    private void Wo233TwinFrame(Wo228Rules.PoseRow[] rows)
    {
        if (W233On("w233_twin_anim") && W141Joiner)
            foreach (var r in rows) if (r.Name.Length > 0 && r.Name != "Dude" && !r.Name.StartsWith("kcd2mp_", StringComparison.Ordinal)) _w233TwinSeen[r.Name] = 0;
        _ = Wo233TwinApplyAsync(rows.Select(r => (r.Name, r.Mood.Length > 0 && r.Frag.Length > 0 ? r.Frag + "+" + r.Mood : r.Frag)).ToArray(), "frame");
    }

    /// <summary>WO-233 Phase 4 D: the role path (WO-203/204's gestures by role) is not played on a copy the twin path plays -- a speaker
    /// in the starter's twin rows of the conversation this player listens to (p4-tl2: two different gestures on one body within a
    /// second, the twin's by name and the role's on the swapped body). Forgotten when the conversation is over for this listener.</summary>
    private bool Wo233TwinOwns(string body) => W233On("w233_twin_anim") && W141Joiner && _w233TwinSeen.ContainsKey(body);
    private readonly ConcurrentDictionary<string, byte> _w233TwinSeen = new(StringComparer.Ordinal);
    private long _w233TwinRoleSkipped, _w233TwinMoodRefused;

    /// <summary>The conversation is over for this listener: every copy played is let go.</summary>
    private void Wo233TwinOver(string why) { _w233TwinSeen.Clear(); if (!_w233TwinPlayed.IsEmpty) _ = Wo233TwinApplyAsync([], "over:" + why); }

    private async Task Wo233TwinApplyAsync((string Name, string Frag)[] rows, string why)
    {
        await _w233TwinGate.WaitAsync();
        try
        {
            var steps = Wo233TwinRules.Plan(_w233TwinPlayed, rows, W233On("w233_twin_anim"), W141Joiner);
            foreach (var s in steps)
            {
                if (s.Frag.Length == 0)
                {
                    _w233TwinPlayed.TryRemove(s.Name, out _);
                    bool ok = await _combat.Wo143StopAsync(s.Name);
                    long k = Interlocked.Increment(ref _w233TwinLetGo);
                    if (k <= 20 || k % 200 == 0) Console.WriteLine($"W233-TWINANIM {s.Name} let go ({why}): its conversation animation ended {(ok ? "" : "-- the DLL did not take the stop")} [n={k}]");
                    continue;
                }
                if (!W141Active || !_w143Shots || Wo143Rules.Quiet(_w141Blocked.GetValueOrDefault(s.Name)))
                {
                    long q = Interlocked.Increment(ref _w233TwinQuiet);
                    if (q <= 10) Console.WriteLine($"W233-TWINANIM {s.Name} not played {s.Frag}: {(!W141Active ? "the copies are not active" : !_w143Shots ? "one-shots off" : "the copy is busy (" + _w141Blocked.GetValueOrDefault(s.Name) + ")")}");
                    continue;
                }
                var (frag, tags) = Wo233TwinRules.Split(s.Frag);   // WO-233 Phase 4 D: the role's mood is the play's tag
                var id = await _combat.Wo143OneShotAsync(s.Name, frag, tags, 0, 0);
                if (id is not >= 0 && tags.Length > 0)   // a mood this body's gesture database may not know: the gesture without it
                {
                    long mr = Interlocked.Increment(ref _w233TwinMoodRefused);
                    if (mr <= 10) Console.WriteLine($"W233-TWINANIM {s.Name} {frag} with the mood '{tags}' refused by the DLL -- played without it [n={mr}]");
                    id = await _combat.Wo143OneShotAsync(s.Name, frag, "", 0, 0);
                }
                if (id is >= 0)
                {
                    _w233TwinPlayed[s.Name] = s.Frag;
                    long n = Interlocked.Increment(ref _w233TwinPlays);
                    if (n <= 30 || n % 200 == 0) Console.WriteLine($"W233-TWINANIM {s.Name} plays {s.Frag} as the starter's dialogue twin does (request {id}) [n={n}]");
                }
                else
                {
                    _w233TwinPlayed.TryRemove(s.Name, out _);
                    long r = Interlocked.Increment(ref _w233TwinRefused);
                    if (r <= 20 || r % 200 == 0) Console.WriteLine($"W233-TWINANIM {s.Name} {s.Frag} refused by the DLL ({(id is null ? "no answer" : "id " + id)}) [n={r}]");
                }
            }
        }
        catch (Exception ex) { Console.WriteLine($"W233-TWINANIM {why}: {ex.GetType().Name}: {ex.Message}"); }
        finally { _w233TwinGate.Release(); }
    }

    private string Wo233TwinStats() =>
        $"twin_anim plays={Interlocked.Read(ref _w233TwinPlays)} refused={Interlocked.Read(ref _w233TwinRefused)} let_go={Interlocked.Read(ref _w233TwinLetGo)} quiet={Interlocked.Read(ref _w233TwinQuiet)} now={_w233TwinPlayed.Count} role_path_skipped={Interlocked.Read(ref _w233TwinRoleSkipped)} mood_refused={Interlocked.Read(ref _w233TwinMoodRefused)}";
}
