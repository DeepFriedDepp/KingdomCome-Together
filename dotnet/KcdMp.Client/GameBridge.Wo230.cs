// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-230 (docs/WO-230-findings.md): a cutscene either player starts is a cutscene both play.
//
// Phase 1 (mp_w230_scene_both). The 0.66.5 field: the joiner's conversation step queued an in-game cutscene; the host's world was asked
// twice and refused twice -- the start through the handler found a handler whose cutscene is chosen by a node of the step itself (a
// Select: nothing to queue before it ran), and the replay of the step left the handler out as "a scene the replay would start for the
// host's Henry". The joiner's cutscene ran 358 s with nobody in it. Now:
//   the gate      (the DLL, wo200_rules.h decide) the replayed step's own scene handler runs in the host's world: its own handler, its own
//                 queue, the engine's main thread; what the scene does to the player's body reaches the host's Henry too
//   the start     (host) the partner's "my quest queued scene X" is answered from the replay's own enqueue: waited for before the
//                 handler is pulsed, and after a pulse that queued nothing (3 s in all), instead of "refused"
//   the leash     no hold cap against a player in a cutscene (LeashLogic.CutsceneUncapped)
// Log tags: W230-SCENE, W230-CFG, MP-W230-STATS.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w230On = new(StringComparer.Ordinal);
    // the bench twin wins over a console "on"
    private bool W230On(string name) => (_w230On.TryGetValue(name, out bool v) ? v : W230Switch.Default(name)) && !W230Switch.TwinOff(name);
    private long _w230ReplayFirst, _w230ReplayAfterPulse, _w230NoStart, _w230PulseStarted, _w230ActorSkips, _w230DressDeferred, _w230Waits;

    private Task Wo230TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W230Cfg then KCD2MP_W230Cfg(\"{string.Join(',', W230Switch.Names.Select(n => n + "=" + (W230On(n) ? "on" : "off")))}\") end");

    private void Wo230OnConnect(CancellationToken ct) => _ = Wo230TellModAsync();

    private string Wo230StatsLine() =>
        $"MP-W230-STATS {string.Join(' ', W230Switch.Names.Select(n => $"{n}={(W230On(n) ? "on" : "off")}"))} | host_start_by_replay_first={Interlocked.Read(ref _w230ReplayFirst)} host_start_by_replay_after_pulse={Interlocked.Read(ref _w230ReplayAfterPulse)} host_start_by_pulse={Interlocked.Read(ref _w230PulseStarted)} host_no_start={Interlocked.Read(ref _w230NoStart)} actor_touches_skipped={Interlocked.Read(ref _w230ActorSkips)} dress_deferred={Interlocked.Read(ref _w230DressDeferred)} answers_off_lane={Interlocked.Read(ref _w230Waits)} placed_with_partner={Interlocked.Read(ref _w230Placed)} place_refused={Interlocked.Read(ref _w230PlaceNot)} place_not_needed={Interlocked.Read(ref _w230PlaceNear)} card_nudges={Interlocked.Read(ref _w230CardNudges)} own_quest_plays_left={Interlocked.Read(ref _w230OwnPlayLeft)} binds_kept_at_scene_start={Interlocked.Read(ref _w230BindsKept)} listen_clock_stands={Interlocked.Read(ref _w230ListenStandsN)} holds_released_at_read={Interlocked.Read(ref _w230ReleasedAtRead)} nudges_not_asked={Interlocked.Read(ref _w230NudgesNotAsked)} clock_sets_after_scene={Interlocked.Read(ref _w230ClockSets)} follow_not_asked={Interlocked.Read(ref _w230FollowNotAsked)} scene_lane_frames={Interlocked.Read(ref _w230SceneLaneFrames)} scene_lane_max_wait_ms={Interlocked.Exchange(ref _w230SceneLaneMaxWaitMs, 0)}";

    /// <summary>The 4 Hz session tick: the switches to the script every 60 s, the stats every 30 s.</summary>
    private void Wo230Tick(long n)
    {
        if (n % 240 == 123) _ = Wo230TellModAsync();
        if (n % 120 == 101 && (W137Host || W137Joiner)) Console.WriteLine(Wo230StatsLine());
        Wo230ListenClock();
    }

    private bool _w230ListenStands;
    private long _w230ListenStandsN;

    /// <summary>Run p1e-on1: the conversation after the scene was the joiner's; his game holds its clock in a conversation (the game's own
    /// rule) and the host's ran on -- 31 game-seconds apart 2 s after the scene, 901 after a minute, 48 game-minutes at the conversation's
    /// end. A host who LISTENS to his partner's conversation is in it: his world's clock stands as it would in a conversation of his own
    /// (the lever the joiner's clock has stood by since WO-144, with its own 900 s end), and runs again when he stops listening for any
    /// reason. A host who does not listen keeps his clock running, as before.</summary>
    private void Wo230ListenClock()
    {
        bool want = W137Host && W230On("w230_scene_both") && _w3cListen is { Listening: true };
        if (want == _w230ListenStands) return;
        _w230ListenStands = want;
        if (want) Interlocked.Increment(ref _w230ListenStandsN);
        Console.WriteLine($"W230-SCENE host: {(want ? "listening to the partner's conversation -- this world's clock stands as in a conversation of the host's own" : "no longer listening -- this world's clock runs again")}");
        _ = ExecLuaAsync($"if KCD2MP_W144FollowHostClock then KCD2MP_W144FollowHostClock({(want ? "true" : "false")}, \"listening\") end");
    }

    private void Wo230OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w230_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W230Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W230 cfg refused: '{arg}'"); return; }
                _w230On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W230 cfg {arg}");
                _ = Wo228PushNativeAsync();   // the DLL's bits ride in WO-228's word
                _ = Wo230TellModAsync();
                return;
            }
            case "w230_status":
                Console.WriteLine(Wo230StatsLine());
                return;
        }
    }

    private string _w230RestScene = "";
    private long _w230RestSaidMs;

    /// <summary>Phase 1 item 3: while a scene plays on this game nothing of the mod's dresses a body (the field: an actor's copy was
    /// put back into the host's clothes twice during the cutscene). The kept sets are looked at again when the scene has ended.
    /// Counted; said once per scene.</summary>
    private bool Wo230SceneRests(string what, string? npc)
    {
        if (!W230On("w230_scene_both") || !(Wo228OwnScenePlays() || _localCutsceneActive)) return false;
        long n = Interlocked.Increment(ref _w230DressDeferred);
        string scene = _w194Own is { PlayMs: > 0, EndMs: 0 } o ? o.Name : _localCutsceneName;
        long now = Environment.TickCount64;
        if (scene != _w230RestScene || (npc is not null && now - _w230RestSaidMs > 5000))
        {
            _w230RestScene = scene; _w230RestSaidMs = now;
            Console.WriteLine($"W230-SCENE {what}{(npc is not null ? $" of npc={npc}" : "")} rests while '{scene}' plays here: a scene's people are the scene's (looked at again when it has ended) [n={n}]");
        }
        return true;
    }

    /// <summary>Phase 1: how long the host waits for the replayed step's own enqueue before it pulses the handler itself (the step
    /// and the scene's message travel on two lanes; the field's step came 16 ms after the message), and in all.</summary>
    private const int W230ReplayFirstMs = 700, W230StartBoundMs = 3000;

    /// <summary>Phase 1, the host: this game's own enqueue of the scene the partner named -- the replay of his step queued it through
    /// the step's own nodes. Looked for every 40 ms for at most <paramref name="waitMs"/>.</summary>
    private async Task<W194Own?> Wo230OwnEnqueueAsync(string name, int waitMs)
    {
        long t0 = Environment.TickCount64;
        while (true)
        {
            var o = _w194Own;
            if (o is not null && o.Name == name && o.EndMs == 0 && Environment.TickCount64 - o.EnqueueMs < 180_000) return o;
            if (_w194Enqueued.TryGetValue(name, out var e) && e.EndMs == 0 && Environment.TickCount64 - e.EnqueueMs < 180_000) return e;
            if (Environment.TickCount64 - t0 >= waitMs || W179NotInWorld) return null;
            await Task.Delay(40);   // the DLL's enqueue events come through the 10 Hz loop (one reader)
        }
    }

    // ================================================================ item 6: after a scene the partner's step started here (the host)

    private volatile string _w230PartnerScene = "";
    private long _w230PartnerScenePlayMs = -1, _w230PartnerSceneEndMs = -1;
    private long _w230Placed, _w230PlaceNot, _w230PlaceNear;

    private void Wo230OnPartnerScenePlay(W194Own o)
    {
        _w230PartnerScene = o.Name;
        Volatile.Write(ref _w230PartnerScenePlayMs, Environment.TickCount64);
        Volatile.Write(ref _w230PartnerSceneEndMs, -1);
    }

    /// <summary>The scene the partner's step started plays here or ended less than 20 s ago: what starts next by itself on his game (a
    /// conversation) is this player's to hear from its first line, wherever his body still stands (WO-228's "carried").</summary>
    private bool Wo230Carried(long now)
    {
        if (!W230On("w230_scene_both") || _w230PartnerScene.Length == 0) return false;
        long end = Volatile.Read(ref _w230PartnerSceneEndMs);
        return end < 0 ? now - Volatile.Read(ref _w230PartnerScenePlayMs) < 30 * 60_000 : now - end < Wo228Rules.CarriedAfterSceneMs;
    }

    /// <summary>The scene's end here (its positioning, or its release when it has none): this player stands where the scene leaves the
    /// player -- beside the partner whose step started it.</summary>
    private void Wo230OnPartnerSceneEnd(W194Own o)
    {
        if (!o.PartnerStep || o.PlaceAsked || o.PlayMs == 0) return;
        o.PlaceAsked = true;
        Volatile.Write(ref _w230PartnerSceneEndMs, Environment.TickCount64);
        if (!W230On("w230_scene_both")) return;
        _ = Wo230PlaceAtPartnerAsync(o.Partner, o.Name);
    }

    private async Task Wo230PlaceAtPartnerAsync(byte partner, string scene)
    {
        try
        {
            await Task.Delay(300);   // the game's own placement settles first
            if (W179NotInWorld || _jj is not null) return;
            if (!_ghostLastPos.TryGetValue(partner, out var pp))
            {
                Interlocked.Increment(ref _w230PlaceNot);
                Console.WriteLine($"W230-SCENE after '{scene}': not placed with the partner -- his position is not known here");
                return;
            }
            var pp0 = pp;   // where the partner stood at the scene's end
            var (mx, my, mz) = Wo230OwnPos();
            double d0 = Math.Sqrt(Math.Pow(Wo179Rules.Dist2D(mx, my, pp.X, pp.Y), 2) + (mz - pp.Z) * (mz - pp.Z));
            if (d0 <= Wo228Rules.WithHostM)
            {
                Interlocked.Increment(ref _w230PlaceNear);
                Console.WriteLine(FormattableString.Invariant($"W230-SCENE after '{scene}': this player stands {d0:F1} m from the partner -- where the scene left both; not moved"));
            }
            string placed = "NOT placed (the ground beside the partner refused)";
            long t0 = Environment.TickCount64;
            foreach (int waitMs in d0 <= Wo228Rules.WithHostM ? Array.Empty<int>() : new[] { 0, 1500, 3000 })
            {
                if (waitMs > 0) await Task.Delay(waitMs);
                if (W179NotInWorld || !_ghostLastPos.TryGetValue(partner, out pp)) break;
                _w179OwnMoveMs = Environment.TickCount64;
                Wo228NotePlaced();   // a scene's move: no trespass of his own (WO-233)
                var pr = await W229PlaceAsync(pp.X, pp.Y, pp.Z, 1.5f, $"after the partner's scene '{scene}'");
                Wo228NotePlaced();
                if (pr is { Ok: true })
                {
                    placed = FormattableString.Invariant($"placed beside him at ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1}) {(Environment.TickCount64 - t0) / 1000.0:F1} s after its end");
                    Interlocked.Increment(ref _w230Placed);
                    break;
                }
            }
            if (d0 > Wo228Rules.WithHostM)
            {
                if (!placed.StartsWith("placed", StringComparison.Ordinal)) Interlocked.Increment(ref _w230PlaceNot);
                Console.WriteLine(FormattableString.Invariant($"W230-SCENE after '{scene}': this player was {d0:F1} m from the partner whose step started it -- {placed}"));
            }
            await Task.Delay(3000);
            if (!_ghostLastPos.TryGetValue(partner, out pp)) return;
            (mx, my, mz) = Wo230OwnPos();
            double d1 = Math.Sqrt(Math.Pow(Wo179Rules.Dist2D(mx, my, pp.X, pp.Y), 2) + (mz - pp.Z) * (mz - pp.Z));
            Console.WriteLine(FormattableString.Invariant($"W230-SCENE after '{scene}': dist_to_partner_m={d1:F1} within_5m={(d1 <= Wo228Rules.WithHostM ? 1 : 0)}"));
            if (d1 <= Wo228Rules.WithHostM || W179NotInWorld) return;
            if (Wo179Rules.Dist2D(pp.X, pp.Y, pp0.X, pp0.Y) <= Wo228Rules.WithHostM) return;   // this player walked off himself: his own to do
            // what started next by itself (a conversation) moved the partner after this player was placed: once more, to where he stands now
            _w179OwnMoveMs = Environment.TickCount64;
            Wo228NotePlaced();
            var again = await W229PlaceAsync(pp.X, pp.Y, pp.Z, 1.5f, $"after the partner's scene '{scene}' (what started next moved him)");
            Wo228NotePlaced();
            if (again is { Ok: true }) Interlocked.Increment(ref _w230Placed); else Interlocked.Increment(ref _w230PlaceNot);
            await Task.Delay(2000);
            if (!_ghostLastPos.TryGetValue(partner, out pp)) return;
            (mx, my, mz) = Wo230OwnPos();
            double d2 = Math.Sqrt(Math.Pow(Wo179Rules.Dist2D(mx, my, pp.X, pp.Y), 2) + (mz - pp.Z) * (mz - pp.Z));
            Console.WriteLine(FormattableString.Invariant($"W230-SCENE after '{scene}': the partner had moved {d1:F1} m on (what started next took him) -- {(again is { Ok: true } ? "placed beside him again" : "NOT placed again (the ground refused)")}: dist_to_partner_m={d2:F1} within_5m={(d2 <= Wo228Rules.WithHostM ? 1 : 0)}"));
        }
        catch (Exception ex) { Console.WriteLine($"W230-SCENE the placement after '{scene}' failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    // ================================================================ item 2: the joiner's copy starts with the host's

    private long _w230ReleasedAtRead;

    /// <summary>The reader: the host's "my copy of this scene runs" (the scene bus's G) for the scene this joiner holds -- the hold is
    /// released as the message is read. Run p1b-on1: the queue behind the reader was 2-3 s behind (the joiner's game stood in the
    /// scene's precache, every outfit and profile frame waited on it), the message's turn came after the hold's own 3 s bound and the
    /// joiner's copy started 2.9 s after the host's. The message itself is handled in its turn as before (it finds the hold gone).</summary>
    /// <returns>true: the frame is one of the scene bus's (and the switch is on) -- it goes to the scene lane.</returns>
    private bool Wo230SceneBusAtRead(int type, byte[] payload)
    {
        if (type != Protocol.W164Down || !W230On("w230_scene_both")) return false;
        if (!SplitJoinDown(payload, out byte src, out _, out var body) || !LootMsg.TryDecode(body, out var m) || m.Kind != Protocol.W164SceneBus) return false;
        Wo230ReleaseAtRead(src, m.Text);
        return true;
    }

    private long _w230SceneLaneFrames, _w230SceneLaneMaxWaitMs;

    /// <summary>The scene bus in a lane of its own, in its own order. Runs p1b-on1 / p1b-be1: at a scene's start and end the joiner's one
    /// queue stood 2-4 s behind (its game loads the scene, then the conversation after it; every outfit and profile frame waits on a
    /// frame of that game) and the scene's own messages waited with them -- the host's "started", "runs" and "finished" were acted on
    /// seconds late (the copy started late; the joiner's input was held 4.7 s for a host's scene that was over).</summary>
    private async Task Wo230SceneLaneAsync(System.Threading.Channels.ChannelReader<InFrame> lane, CancellationToken ct)
    {
        try
        {
            await foreach (var f in lane.ReadAllAsync(ct))
            {
                if (Wo140DropSeparate(f.Type)) continue;   // WO-140: a joiner in its own world
                Interlocked.Increment(ref _w230SceneLaneFrames);
                long wait = (System.Diagnostics.Stopwatch.GetTimestamp() - f.Arrival) * 1000 / System.Diagnostics.Stopwatch.Frequency;
                if (wait > Interlocked.Read(ref _w230SceneLaneMaxWaitMs)) Interlocked.Exchange(ref _w230SceneLaneMaxWaitMs, wait);
                try { await Wo123OnFrameAsync(f.Type, f.Payload, ct); }
                catch (Exception ex) { Console.WriteLine($"MP-W230 scene lane: a frame failed: {ex.GetType().Name}: {ex.Message}"); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Wo230ReleaseAtRead(byte src, string text)
    {
        if (!W137Joiner) return;
        var own = _w194Own;
        if (own is not { Held: true, PlayMs: 0 }) return;
        if (!Wo194Rules.IsIngameOp(text) || !Wo194Rules.TryParse(text, out var b) || b.Op != 'G' || b.Name != own.Name) return;
        own.Held = false; own.Partner = src; own.HostPlayedIt = true;
        Interlocked.Increment(ref _w230ReleasedAtRead);
        long heldMs = Environment.TickCount64 - own.EnqueueMs;
        _ = Task.Run(async () =>
        {
            try
            {
                var n = await _combat.Wo194ReleaseAsync(own.Name, 1);
                Console.WriteLine($"WO194-HOLD '{own.Name}' released as the host's \"runs\" message was read ({heldMs} ms after this quest's enqueue; {n?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "no answer"} hold(s)) -- the host's copy runs");
            }
            catch (Exception ex) { Console.WriteLine($"MP-W230 the release at read failed: {ex.GetType().Name}: {ex.Message}"); }
        });
    }

    /// <summary>Item 3's count: the script counts the scene's own bodies and what of the mod's reaches them (one log line, read only).</summary>
    private void Wo230CountActors(string scene, string at, int delayMs)
    {
        if (!W230On("w230_scene_both")) return;
        _ = Task.Run(async () =>
        {
            try
            {
                if (delayMs > 0) await Task.Delay(delayMs);
                await ExecLuaAsync($"if KCD2MP_W230SceneCount then KCD2MP_W230SceneCount(\"{EscapeLua(scene)}\", \"{at}\") end");
            }
            catch { }
        });
    }

    private long _w230LastPosMs, _w230PollPosMs, _w230NudgesNotAsked, _w230FollowNotAsked;

    // ---- a scene's start is not a load (run p1c-on1) ----
    // The game stands for 1.5-3 s while it loads a cutscene. The mod's timers read that as a load of a save and gave every body the
    // host streams back ("off reload", 78 bodies), to bind it again a moment later. Between the two the DLL's rule for a body the host
    // does not stream hid each one, and the new bind SHOWED each one -- also the ones the game itself had just hidden for the scene:
    // on the joiner 72 of the world's people stood in the scene's picture, on the host none (hides 543 -> 621, shows 82 -> 160 at the
    // scene's start). A scene's start destroys no body, so its binds are kept: nothing is hidden and nothing is shown.
    private long _w230BindsKept, _w230BindsKeptSaidMs;
    private long _w230OwnPlayLeft;

    // ---- two Henrys on one spot after a fade or a card (run p1c-on1) ----
    // The fade after the scene's conversation ran in both games and each placed its Henry on the scene's tag point: 0.0 m apart, one
    // inside the other. WO-194's step off the shared spot was asked only after an in-game cutscene. The joiner's Henry steps off.
    private long _w230CardNudges;
    private async Task Wo230NudgeAfterCardAsync(string type, string name)
    {
        try
        {
            if (!W230On("w230_scene_both") || !_w194Nudge || W206Host || !W194Partnered) return;
            await Task.Delay(700);   // the game's own placement settles, and one position line of each player comes in
            // a scene of the same step may follow at once (run p1d-on1: no line at all here): each way out says why
            for (int i = 0; i < 10 && _localCutsceneActive && !W179NotInWorld && _jj is null; i++) await Task.Delay(300);
            if (W179NotInWorld || _jj is not null || _localCutsceneActive)
            {
                Console.WriteLine($"WO194-NUDGE '{name}' ({type}) not looked at: {(W179NotInWorld ? "not in the world" : _jj is not null ? "a join is under way" : "a scene still plays here")}");
                return;
            }
            // the host's Henry is placed by his own copy of the fade, a moment before or after this one: looked at for 3 s
            float x = 0, y = 0, z = 0; double d = -1;
            for (int i = 0; i < 7; i++)
            {
                if (i > 0) await Task.Delay(500);
                (x, y, z) = Wo230OwnPos();
                if (!_ghostLastPos.TryGetValue(Wo228HostId(), out var hp)) continue;
                // on the ground plan: run p1e-walk1 read 0.6 m between two Henrys on one tag point (their heights are read 0.6 m apart)
                d = Math.Abs(z - hp.Z) < 2.0 ? Wo179Rules.Dist2D(x, y, hp.X, hp.Y) : Math.Sqrt(Math.Pow(Wo179Rules.Dist2D(x, y, hp.X, hp.Y), 2) + (z - hp.Z) * (z - hp.Z));
                if (Wo230Rules.OnOneSpot(d)) break;
            }
            if (d < 0) { Console.WriteLine($"WO194-NUDGE '{name}' ({type}) not looked at: no position of the host's Henry yet"); return; }
            if (W179NotInWorld || _jj is not null || _localCutsceneActive) return;
            if (!Wo230Rules.OnOneSpot(d))
            {
                Console.WriteLine(FormattableString.Invariant($"WO194-NUDGE '{name}' ({type}) not moved: the host's Henry stands {d:F1} m from this one -- nothing to step off"));
                return;
            }
            _w179OwnMoveMs = Environment.TickCount64;
            var pr = await W229PlaceAsync(x, y, z, Wo194Rules.NudgeM, $"the step off after '{name}'");
            if (pr is not { Ok: true }) { Console.WriteLine($"WO194-NUDGE '{name}' ({type}) not moved (the placement refused)"); return; }
            Interlocked.Increment(ref _w230CardNudges);
            Console.WriteLine(FormattableString.Invariant(
                $"WO194-NUDGE '{name}' ({type}) put both Henrys on one spot ({d:F1} m apart): this Henry moved {Wo179Rules.Dist2D(x, y, pr.After[0], pr.After[1]):F1} m off it, to ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1})"));
        }
        catch (Exception ex) { Console.WriteLine($"WO194-NUDGE after '{name}' failed: {ex.GetType().Name}"); }
    }
    private (string Name, long Since) _w230OwnPlaySaid = ("", 0);
    private bool Wo230KeepBindAtSceneStart(string npc, string why)
    {
        if (why != "reload" || !W230On("w230_scene_both")) return false;
        var o = _w194Own;
        if (o is null || o.EndMs != 0) return false;
        long now = Environment.TickCount64;
        if (!Wo230Rules.SceneStartStall(now - o.EnqueueMs, o.PlayMs == 0 ? -1 : now - o.PlayMs)) return false;
        if (!_nativeBound.ContainsKey(npc)) return false;
        long n = Interlocked.Increment(ref _w230BindsKept);
        if (now - Interlocked.Read(ref _w230BindsKeptSaidMs) > 5000)
        {
            Interlocked.Exchange(ref _w230BindsKeptSaidMs, now);
            Console.WriteLine($"W230-SCENE the game stood still to load '{o.Name}' and the mod's timers took it for a load: the bodies the host streams stay bound " +
                              $"(first: {npc}) -- nothing is hidden or shown over the scene [n={n}]");
        }
        return true;
    }

    /// <summary>This game's newest reading of its own player's place: the position line or the DLL's poll, whichever came last.</summary>
    private (float X, float Y, float Z) Wo230OwnPos()
    {
        bool poll = _w179HavePos && Volatile.Read(ref _w230PollPosMs) >= Volatile.Read(ref _w230LastPosMs);
        return poll ? (_w179X, _w179Y, _w179Z) : (_lastX, _lastY, _lastZ);
    }

    // ================================================================ item 4: one clock after a scene both played

    private long _w230ClockSets;

    /// <summary>The joiner, at the release of a scene the host played too: the scene's own time of day was the host's to give (WO-194's
    /// time gate keeps this copy's own jump off), so this clock is read against the host's and set to it now, and once more 3 s later
    /// (a scene's own clock set may land a second after its end). Run p1b-on1: without this the two stood a night apart (-46,738
    /// game-seconds) until something else placed the joiner.</summary>
    private void Wo230ClockAfterScene(W194Own o)
    {
        if (!W137Joiner || o.ClockAsked || o.PlayMs == 0 || !o.HostPlayedIt || !W230On("w230_scene_both")) return;
        o.ClockAsked = true;
        _ = Task.Run(async () =>
        {
            try
            {
                foreach (int waitMs in new[] { 400, 3000 })
                {
                    await Task.Delay(waitMs);
                    if (W179NotInWorld || _jj is not null) return;
                    string clock = await Wo228ClockToHostAsync();
                    if (clock.Contains(" -- set ", StringComparison.Ordinal)) Interlocked.Increment(ref _w230ClockSets);
                    Console.WriteLine($"W230-SCENE after '{o.Name}' (the host played it too): {clock}");
                }
            }
            catch (Exception ex) { Console.WriteLine($"W230-SCENE the clock read after '{o.Name}' failed: {ex.GetType().Name}: {ex.Message}"); }
        });
    }
}
