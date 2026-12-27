// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-228 (docs/WO-228-findings.md): the fixes from the long 0.65.6 session -- the switches' agent half and Phase 1, scenes on the joiner.
//
// Phase 1's rule: the joiner's screen is never black, frozen or stranded because of a scene the host's game has already finished, and
// when a scene moves the host the joiner ends up where the host is.
//   1 a scene closes when it ends (mp_w228_scene_close): one end edge per scene; a joiner's ended scene whose quest never sends its
//     finish signal is finished through its own node once the host's game is out of it; this agent's handlers leave with the session
//   2 the watchdog goes by the host's word (mp_w228_fader_host): a black is scene content only while a scene's content plays here
//   3 a scene the joiner only watches (mp_w228_scene_follow): the host tells every stage of its scenes; a scene ready here that the
//     host runs is played; where this game shows nothing the player is held with a plain line; a stretch where the host plays another
//     character holds him between its cutscenes and places him at the host's Henry at the switch back
//   5 a held, black or just-placed player is not reported for trespass (mp_w228_trespass)
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w228On = new(StringComparer.Ordinal);
    // the bench twin wins over a console "on"
    private bool W228On(string name) => (_w228On.TryGetValue(name, out bool v) ? v : W228Switch.Default(name)) && !W228Switch.TwinOff(name);
    private int _w228Pushing;
    private static readonly bool W228Test = Environment.GetEnvironmentVariable("KCDMP_TEST_W228") == "1";   // harness-only, never set by the launcher

    private async Task Wo228PushNativeAsync()
    {
        if (Interlocked.CompareExchange(ref _w228Pushing, 1, 0) != 0) return;
        try
        {
            var body = new byte[6];
            body[0] = Protocol.Wo228SubConfig;
            BitConverter.GetBytes(W228Switch.NativeBits(W228On) | W230Switch.NativeBits(W230On) | W231Switch.NativeBits(W231On) | W232Switch.NativeBits(W232On) | W233Switch.NativeBits(W233On)).CopyTo(body, 1);   // WO-230's, WO-231's and WO-232's bits ride here
            body[5] = Wo218Role();
            await _combat.Wo163Async(Protocol.Wo228Op, body);
        }
        catch (Exception ex) { Console.WriteLine($"MP-W228 the native word was not sent: {ex.Message}"); }
        finally { Interlocked.Exchange(ref _w228Pushing, 0); }
    }

    private async Task Wo228NativeStatusAsync()
    {
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo228Op, [Protocol.Wo228SubStatus]);
            if (r is { Ok: true } rr && rr.Payload.Length > 0) Console.WriteLine($"MP-W228-NATIVE {Encoding.ASCII.GetString(rr.Payload)}");
            var v = await _combat.Wo163Async(Protocol.Wo228Op, [Protocol.Wo228SubScene]);
            if (v is { Ok: true } vv && vv.Payload.Length > 0) Console.WriteLine($"MP-W228-NATIVE scene: {Encoding.ASCII.GetString(vv.Payload)}");
        }
        catch { }
    }

    private Task Wo228TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W228Cfg then KCD2MP_W228Cfg(\"{string.Join(',', W228Switch.Names.Select(n => n + "=" + (W228On(n) ? "on" : "off")))}\") end");

    // Phase 5 mark 5 (mp_w228_voice): lines whose body was given the dialogue's speech mode before it voiced them (GameBridge.Wo210Dialogue.cs)
    private long _w228VoiceModes;

    // Phase 5 mark 4 (mp_w228_body_watch): the field's "killed wolf disappeared" left no line in either log. A dead copy's body is
    // looked for by name (the dead-lay sweep's check op: a read) every ten seconds for ten minutes; one no longer here is told once.
    private readonly ConcurrentDictionary<string, long> _w228BodySeen = new(StringComparer.Ordinal);   // dead copy -> its last look (-1: told gone)
    private long _w228BodyWatches, _w228BodiesGone;

    private async Task Wo228BodyWatchAsync(string npc, long diedAt, long now)
    {
        bool had = _w228BodySeen.TryGetValue(npc, out long last);
        if (!Wo228Rules.BodyWatchDue(W228On("w228_body_watch"), now - diedAt, had && last >= 0 ? now - last : null, had && last < 0)) return;
        var nb = System.Text.Encoding.ASCII.GetBytes(npc);
        if (nb.Length == 0 || nb.Length > 63) return;
        var a = new byte[5 + nb.Length];   // by name: the body this game has under that name now, whatever its entity id
        a[4] = (byte)nb.Length; nb.CopyTo(a, 5);
        var r = await _combat.Wo163Async(Protocol.Wo195OpCheck, a);
        if (r is not { } x) return;   // no answer: nothing is known
        Interlocked.Increment(ref _w228BodyWatches);
        if (x.Ok || x.Reason != 2) { _w228BodySeen[npc] = now; return; }   // 2: no entity of that name
        _w228BodySeen[npc] = -1;
        long n = Interlocked.Increment(ref _w228BodiesGone);
        if (n <= 40)
            Console.WriteLine(FormattableString.Invariant(
                $"W228-BODY npc={npc} is no longer in this game {(now - diedAt) / 1000.0:F0} s after its death was applied here (no body of that name: this game took it away) [n={n}]"));
    }

    // ---------------------------------------------------------------- Phase 5 mark 2: the partner's dance (mp_w228_dance)

    private int _w228DanceIn, _w228DancePlayed, _w228DanceRefused, _w228DanceStops;

    /// <summary>
    /// The partner's own dance (a quest behaviour's fragment on his player, sent by his DLL as a one-shot named "@player"): his figure
    /// here plays it where it stands -- his partner's copy plays its half through its own one-shot. "-" ends it.
    /// </summary>
    private async Task Wo228OnPartnerShotAsync(byte src, ExtraRow r)
    {
        Interlocked.Increment(ref _w228DanceIn);
        string? what = Wo228Rules.PlayerShot(r.Fragment, W228On("w228_dance") && W141Active && _w143Minigames);
        if (what is null) return;
        string avatar = Wo141Rules.AvatarName(src);
        if (what == "stop")
        {
            bool ok = false;
            try { ok = await _combat.Wo143StopAsync(avatar); } catch { }
            Interlocked.Increment(ref _w228DanceStops);
            Console.WriteLine($"MP-W228 dance: player {src}'s dance is over -- his figure's fragment stops ({(ok ? "stopped" : "nothing to stop")})");
            return;
        }
        int? id = null;
        try { id = await _combat.Wo143OneShotAsync(avatar, r.Fragment, r.Tags, 0, 0); } catch { }
        if (id is >= 0) Interlocked.Increment(ref _w228DancePlayed); else Interlocked.Increment(ref _w228DanceRefused);
        Console.WriteLine($"MP-W228 dance: player {src} dances -- his figure plays '{r.Fragment}' tags '{r.Tags}' where it stands (request {id?.ToString(CultureInfo.InvariantCulture) ?? "no answer"})");
    }

    private string Wo228StatsLine() => FormattableString.Invariant(
        $"MP-W228-STATS {string.Join(' ', W228Switch.Names.Select(n => $"{n}={(W228On(n) ? "on" : "off")}"))} | listens={_w228Listens} listen_s={_w228ListenMsTotal / 1000} listen_retries={_w228ListenRetries} listen_placed={_w228ListenPlaced} listen_waited_scene={_w228ListenWaitedScene} listen_rejoins={_w228ListenRejoins} host_runs_told={_w228HostRuns} carried_tells={_w228CarriedTells} empty_outfits={_w228EmptyOutfits} cp_stale={Interlocked.Read(ref _w228CpStale)} cp_settled={Interlocked.Read(ref _w228CpSettled)} cp_dropped={Interlocked.Read(ref _w228CpDropped)} enqueue_records_found={_w228EnqueuedFound} clock_always={_w228ClockAlways} partner_by_clock={_w228PartnerByClock} apply_owed={_w228OwedNoted} apply_again={_w228OwedTries} apply_taken_late={_w228OwedTaken} apply_given_up={_w228OwedGivenUp} apply_moved_on={_w228OwedMovedOn} apply_open={_w228Owed.Count}seats_left={_w228SeatsLeft} seats_refused={_w228SeatsRefused} nudges_skipped={_w228NudgesSkipped} jumps_waited={_w228JumpsWaited} hold_lines={_w228HoldLines} scene_ends={_w228Ends} second_ends_dropped={_w228EndDupes} finishes={_w228Finishes} finish_refused={_w228FinishRefused} finish_waits={_w228FinishWaits} plays_owed={_w228PlaysOwed} cam_rows={_w228CamRows} cam_lines={_w228CamLines} cam_heads={_w228CamHeads} henry_repairs={_w228HenryRepairs} clock_asks={_w228ClockAsks} clock_answers={_w228ClockAnswers} clock_forward={_w228ClockForward} clock_back={_w228ClockBack} cards_waiting={_w228CardsWaiting} cards_freed={_w228CardsFreed} black_lifts={_w228BlackLifts} holds={_w228Holds} hold_s={_w228HoldMsTotal / 1000.0:F0} placed={_w228Placed} trespass_exempt={_w228TrespassExempt} host_stages_in={_w228StagesIn} host_stages_out={_w228StagesOut} held={(_w228Held ? 1 : 0)} other_character={(_w228Stretch ? 1 : 0)} dance_in={_w228DanceIn} dance_played={_w228DancePlayed} dance_refused={_w228DanceRefused} dance_stops={_w228DanceStops} voice_modes={Interlocked.Read(ref _w228VoiceModes)} bodies_watched={Interlocked.Read(ref _w228BodyWatches)} bodies_gone={Interlocked.Read(ref _w228BodiesGone)} | {Wo228JoinStats()}");

    /// <summary>The 4 Hz session tick: the native word every 2 s, the scene tick every second, the status and the stats every 30 s.</summary>
    private void Wo228Tick(long n)
    {
        if (n % 8 == 3) _ = Wo228PushNativeAsync();
        if (n % 4 == 1) _ = Wo228SceneTickAsync();
        if (n % 120 == 97 && (W137Host || W137Joiner)) { _ = Wo228NativeStatusAsync(); Console.WriteLine(Wo228StatsLine()); }
        if (n % 240 == 117) { _ = Wo228TellModAsync(); if (W228On("w228_listen_bark")) Wo200TellDialogKinds(); }
    }

    private void Wo228OnConnect(CancellationToken ct)
    {
        _ = Wo228TellModAsync(); _ = Wo228PushNativeAsync();
        if (W228On("w228_listen_bark")) Wo200TellDialogKinds();   // the script's listen gate knows from the start that no conversation of this player's is open
    }

    private void Wo228OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w228_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W228Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W228 cfg refused: '{arg}'"); return; }
                _w228On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W228 cfg {arg}");
                _ = Wo228PushNativeAsync();
                _ = Wo228TellModAsync();
                return;
            }
            case "w228_status":
                _ = Wo228NativeStatusAsync();
                Console.WriteLine(Wo228StatsLine());
                return;
            case "w228_load":   // Phase 2: the load gate's answer
                Wo228OnLoadAnswer(arg);
                return;
            case "w228_heads":   // Phase 4: the probe's head rows
                Wo228OnHeads(arg ?? "");
                return;
            case "w228_dof":   // Phase 4: this game's depth of field changed while a partner listens
                Wo228OnDofEvent(arg ?? "");
                return;
            case "w228_test":
                if (!W228Test) { Console.WriteLine("MP-W228 test refused: KCDMP_TEST_W228 is not set (the bench only)"); return; }
                _ = Task.Run(() => Wo228TestAsync(arg ?? ""));
                return;
        }
    }

    // ================================================================ Phase 1: the two boards

    private readonly Wo228Rules.Board _w228Mine = new();    // this game's scenes, from its own stage lines
    private readonly Wo228Rules.Board _w228Host = new();    // the host's, from the scene bus (a joiner)
    private volatile bool _w228HostSpeaks;                  // the host of this session sends its stages (an older host does not)
    private readonly ConcurrentDictionary<string, long> _w228Open = new(StringComparer.Ordinal);   // scenes whose start edge went out
    private readonly ConcurrentDictionary<string, (float X, float Y, float Z)> _w228HostAtPlay = new(StringComparer.Ordinal);
    private long _w228Ends, _w228EndDupes, _w228Finishes, _w228FinishRefused, _w228FinishWaits, _w228PlaysOwed, _w228BlackLifts, _w228Holds,
                 _w228HoldMsTotal, _w228Placed, _w228TrespassExempt, _w228StagesIn, _w228StagesOut;

    private byte Wo228HostId() => _leashHostId != 0xFF ? _leashHostId : _hostModeFrom;

    /// <summary>Every CutscenePlayer:: stage of this game (first in WO-151's feed).</summary>
    private void Wo228OnSceneStage(string stage, string type, string name)
    {
        if (Wo228Rules.StageCode(stage) is not char code) return;
        long now = Environment.TickCount64;
        _w228Mine.On(code, Wo228Rules.KindOf(type), name, now);
        if (code == Wo228Rules.StagePlays) _w228Open[name] = now;
        if (W137Host && Wo228Rules.IsSceneName(name))
        {
            Interlocked.Increment(ref _w228StagesOut);
            _ = Wo179SendAsync(Wo228Rules.StageText(code, type, name));
        }
    }

    /// <summary>Item 1: the end edge of a scene, once. True = send it (this is the scene's one end).</summary>
    private bool Wo228EndEdgeDue(string type, string name, string stage)
    {
        if (!W228On("w228_scene_close")) return true;
        if (_w228Open.TryRemove(name, out long at))
        {
            Interlocked.Increment(ref _w228Ends);
            Console.WriteLine(FormattableString.Invariant($"W228-CLOSE scene {type} '{name}' closed ({stage}) {(Environment.TickCount64 - at) / 1000.0:F1} s after its start -- its one end"));
            if (type != "Ingame") _ = Wo230NudgeAfterCardAsync(type, name);   // WO-230: a fade or card that put both Henrys on one spot
            return true;
        }
        long k = Interlocked.Increment(ref _w228EndDupes);
        if (k <= 40 || k % 100 == 0) Console.WriteLine($"W228-CLOSE scene {type} '{name}': {stage} with no open scene of that name (it never played here, or its end went out already) -- no second end [n={k}]");
        return false;
    }

    private long _w228HostRuns, _w228SeatsRefused, _w228SeatsLeft, _w228ClockAlways, _w228PartnerByClock;

    // ---- mp_w228_apply_again: an activity the DLL did not take is owed, and given again until it is taken ----
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (ActivityState A, int Tries, long NextMs)> _w228Owed = new();
    private long _w228OwedNoted, _w228OwedTaken, _w228OwedGivenUp, _w228OwedMovedOn, _w228OwedTries;

    /// <summary>The pipe's answer to one activity apply (null = not taken: not armed, or no answer).</summary>
    private void Wo228ApplyAnswered(string name, ActivityState a, bool? known)
    {
        if (!Wo228Rules.ApplyOwed(W228On("w228_apply_again"), known is not null, a.IsNone))
        {
            if (_w228Owed.TryRemove(name, out var was) && known is not null && !a.IsNone)
            {
                long k = Interlocked.Increment(ref _w228OwedTaken);
                if (k <= 60 || k % 50 == 0) Console.WriteLine($"W228-APPLY npc={name}: {a.Normalised()} taken now, after {was.Tries} more tr{(was.Tries == 1 ? "y" : "ies")} [n={k}]");
            }
            return;
        }
        long now = Environment.TickCount64;
        bool first = false;
        _w228Owed.AddOrUpdate(name,
            _ => { first = true; return (a, 0, now + Wo228Rules.ApplyAgainDelayMs(0)); },
            (_, o) => o.A == a ? (a, o.Tries, now + Wo228Rules.ApplyAgainDelayMs(o.Tries)) : (a, 0, now + Wo228Rules.ApplyAgainDelayMs(0)));
        if (first)
        {
            long k = Interlocked.Increment(ref _w228OwedNoted);
            if (k <= 40 || k % 50 == 0) Console.WriteLine($"W228-APPLY npc={name}: the DLL did not take {a.Normalised()} (its apply not armed, or no answer): owed, given again until it is taken [n={k}]");
        }
    }

    /// <summary>The row an owed apply was made for is still what the host says (a figure: what its player says).</summary>
    private bool Wo228RowStill(string name, ActivityState a)
    {
        if (name.StartsWith("kcd2mp_", StringComparison.Ordinal))
        {
            foreach (var (peer, row) in _w141PeerRows)
                if (Wo141Rules.AvatarName(peer) == name) return Wo141Rules.ForAvatar(row) == a;
            return false;
        }
        return W141Joiner && _w141HostRows.TryGetValue(name, out var cur) && cur == a;
    }

    /// <summary>Once a second while activities are live: the owed rows whose wait is over are given again, a dozen at most.</summary>
    private async Task Wo228ApplyOwedTickAsync()
    {
        if (_w228Owed.IsEmpty) return;
        long now = Environment.TickCount64;
        int given = 0;
        foreach (var (name, o) in _w228Owed.ToArray())
        {
            if (now < o.NextMs) continue;
            if (!Wo228RowStill(name, o.A)) { if (_w228Owed.TryRemove(name, out _)) Interlocked.Increment(ref _w228OwedMovedOn); continue; }   // the host's line moved on: its own apply came
            if (_w141Blocked.ContainsKey(name) || W151InFight(name)) { _w228Owed[name] = (o.A, o.Tries, now + 2000); continue; }   // a fight first
            if (!Wo228Rules.ApplyAgain(W228On("w228_apply_again"), o.Tries))
            {
                if (_w228Owed.TryRemove(name, out _))
                {
                    long k = Interlocked.Increment(ref _w228OwedGivenUp);
                    if (k <= 40 || k % 50 == 0) Console.WriteLine($"W228-APPLY npc={name}: {o.A.Normalised()} not taken in {o.Tries} tries -- given up (the body is not this DLL's to place) [n={k}]");
                }
                continue;
            }
            _w228Owed[name] = (o.A, o.Tries + 1, now + Wo228Rules.ApplyAgainDelayMs(o.Tries + 1));
            Interlocked.Increment(ref _w228OwedTries);
            await Wo141ApplyAsync(name, o.A, $"given again, try {o.Tries + 1}");
            if (++given >= Wo228Rules.ApplyAgainPerTick) break;
        }
    }
    private long _w228SeatLeftMs, _w228NudgesSkipped;

    /// <summary>This player's own story seated his Henry while the host plays another character: the seat is the other character's.
    /// Nothing of it goes to the host, and his Henry leaves it (the mod's own "let go of a seat", once in 10 s).</summary>
    private void Wo228OnSeatInStretch(ActivityState a)
    {
        long now = Environment.TickCount64;
        long n = Interlocked.Increment(ref _w228SeatsLeft);
        bool leave = now - _w228SeatLeftMs > 10_000;
        if (leave) _w228SeatLeftMs = now;
        if (n <= 20 || n % 50 == 0)
            Console.WriteLine($"W228-SEAT this player: {a} while the host plays another character -- the seat is the other character's: not sent{(leave ? ", and this Henry leaves it" : "")} [n={n}]");
        if (leave) _ = ExecLuaAsync("if KCD2MP_W228LeaveSeat then KCD2MP_W228LeaveSeat() end");
    }

    /// <summary>The host's copy of an in-game cutscene runs. WO-194 says so with its own "runs" message, but the host sends that only
    /// when it knew of a partner's copy at that instant (look run p1h-look1: never for the guards' arrival, and not for the scene
    /// after it): this player's copy then waited out its 3 s hold, started late, was no follower of the host's clock and stayed
    /// 12 s behind to its end. The host's own stage says it every time: the held copy is released now and follows the host's clock.</summary>
    private async Task Wo228HostRunsAsync(byte src, string name, long now)
    {
        try
        {
            var r = _w194Remote.GetOrAdd(src, _ => new W194Remote { Src = src, Seq = 0, Name = name, AtMs = now });
            if (r.Name != name) { r.Name = name; r.AtMs = now; r.EndedMs = 0; r.RunsAtMs = 0; }
            if (r.RunsAtMs != 0) return;   // WO-194's own message came first
            r.RunsAtMs = now;
            Interlocked.Increment(ref _w228HostRuns);
            await _combat.Wo194PartnerPlayingAsync(name, true);
            var own = _w194Own;
            string did = "its copy here has not started yet";
            if (own is not null && own.Name == name)
            {
                own.Partner = src; own.HostPlayedIt = true;
                did = own.PlayMs > 0 ? "this copy runs and follows the host's clock from now" : "this copy is not held";
                if (own.Held)
                {
                    own.Held = false;
                    var n = await _combat.Wo194ReleaseAsync(own.Name, 1);
                    did = $"this copy's hold is released ({n?.ToString(CultureInfo.InvariantCulture) ?? "no answer"} hold(s)) and it follows the host's clock";
                }
            }
            Console.WriteLine($"W228-FOLLOW the host's copy of '{name}' runs (told by the host's stage; no \"runs\" message came) -- {did}");
            for (int i = 0; i < 6 && _w228PlayTried.Item1 != name; i++)   // a copy here that waits for a play signal: played with the host's
            {
                await Wo228PlayOwedAsync(Environment.TickCount64);
                if (_w228PlayTried.Item1 == name || _w194Own is { PlayMs: > 0 } p && p.Name == name) break;
                await Task.Delay(250);
            }
        }
        catch (Exception ex) { Console.WriteLine($"MP-W228 host-runs failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    /// <summary>The scene bus, letter H: the host's stages (a joiner keeps them; anyone else ignores them).</summary>
    private void Wo228OnBus(byte src, string text)
    {
        if (text == Wo228Rules.ClockAsk) { if (W137Host) _ = Wo228AnswerClockAsync(); return; }
        if (Wo228Rules.TryParseClock(text, out uint hostClock))
        {
            if (W137Joiner && src == Wo228HostId()) { _w228HostClockT = hostClock; Volatile.Write(ref _w228HostClockAtMs, Environment.TickCount64); }
            return;
        }
        if (!Wo228Rules.TryParseStage(text, out char stage, out char kind, out string name)) { Interlocked.Increment(ref _w164Malformed); return; }
        if (!W137Joiner || src != Wo228HostId()) return;
        long now = Environment.TickCount64;
        Interlocked.Increment(ref _w228StagesIn);
        _w228HostSpeaks = true;
        _w228Host.On(stage, kind, name, now);
        Wo231OnHostStage(stage, name, now);   // WO-231: when the host's scene content ended (the stale follow)
        Console.WriteLine($"W228-HOST scene {Wo228Rules.KindName(kind)} '{name}' {StageWord(stage)} in the host's game");
        if (stage == Wo228Rules.StagePlays && _ghostLastPos.TryGetValue(src, out var hp)) _w228HostAtPlay[name] = (hp.X, hp.Y, hp.Z);
        if (stage == Wo228Rules.StagePlays && kind == 'I' && W228On("w228_scene_follow")) _ = Wo228HostRunsAsync(src, name, now);
        if (stage == Wo228Rules.StageDone)
        {
            _w228FinishTried.TryRemove(name, out _);
            // WO-231: the "over" of a scene whose content ended long before (the field: a travel's positioning took 87 s on the host) is no
            // follow -- it moved the joiner out of his own conversation 90 s after the travel
            if (W228On("w228_scene_follow") && _w228HostAtPlay.TryRemove(name, out var at0) && !Wo231FollowStale(name, now)) _ = Wo228AfterHostSceneAsync(name, kind, at0);
        }
        if (stage is Wo228Rules.StagePlays or Wo228Rules.StageDone) _ = Wo228SceneTickAsync();   // a follow or a release is not left to the next second
    }

    // ---- the two clocks, read for the moment (item 3: "the host's clock")
    private uint _w228HostClockT;
    private long _w228HostClockAtMs, _w228ClockAnsweredMs, _w228ClockAsks, _w228ClockAnswers, _w228ClockForward, _w228ClockBack;

    /// <summary>This game's clock read now (the mod's own report), not the last poll moved on; null when the game did not answer.</summary>
    private async Task<uint?> Wo228ReadClockAsync()
    {
        DateTime before = _lastPollUtc;
        await ExecLuaAsync("if KCD2MP_ReportWorldTime then KCD2MP_ReportWorldTime() end");
        for (int i = 0; i < 25 && _lastPollUtc == before; i++) await Task.Delay(80);
        return _lastPollUtc != before && _lastPolledWorldTime is uint t ? t : null;
    }

    /// <summary>The host: a joiner asked its clock.</summary>
    private async Task Wo228AnswerClockAsync()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Exchange(ref _w228ClockAnsweredMs, now) < 300) return;
        try
        {
            if (await Wo228ReadClockAsync() is uint t) { Interlocked.Increment(ref _w228ClockAnswers); await Wo179SendAsync(Wo228Rules.ClockText(t)); }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or ObjectDisposedException) { }
    }

    /// <summary>The joiner: both clocks as the two games read them within the same half second; null when either did not answer.</summary>
    private async Task<(uint Mine, uint Host)?> Wo228TrueClocksAsync()
    {
        long asked = Environment.TickCount64;
        Interlocked.Increment(ref _w228ClockAsks);
        await Wo179SendAsync(Wo228Rules.ClockAsk);
        uint? mine = await Wo228ReadClockAsync();
        for (int i = 0; i < 30 && Volatile.Read(ref _w228HostClockAtMs) < asked; i++) await Task.Delay(80);
        if (mine is not uint m || Volatile.Read(ref _w228HostClockAtMs) < asked) return null;
        return (m, _w228HostClockT);
    }

    /// <summary>This player's clock to the host's where the true gap is over two game-minutes; what was found, in words.</summary>
    private async Task<string> Wo228ClockToHostAsync()
    {
        if (await Wo228TrueClocksAsync() is not { } c) return "clock not read (the host's game or this one did not answer); left to the session's clock sync";
        double gap = (double)c.Mine - c.Host;
        string text = FormattableString.Invariant($"clock gap {gap:+0;-0} game-s (both read now)");
        switch (Wo228Rules.ClockAct(gap))
        {
            case -1:
                await ExecLuaAsync(string.Format(CultureInfo.InvariantCulture, "if KCD2MP_ApplyTimeSkip then KCD2MP_ApplyTimeSkip(\"the host's scene\",{0},{1},true) end", Protocol.TimeSkipKindUnknown, c.Host));
                Interlocked.Increment(ref _w228ClockForward);
                // WO-230 (run p1c-on1): 4 s after this set the session's fall-safe (WO-140) pulled this clock back 46,584 s to the
                // host's clock of BEFORE its scene's end -- its last report here was older than the jump -- and the conversation's
                // first seconds had last evening's light. Both clocks were just read side by side: that reading is the host's
                // clock, and the fall-safe rests until the host's newer reports are in.
                if (W230On("w230_scene_both"))
                {
                    _w140HostClock = c.Host; _w140HostClockUtc = DateTime.UtcNow;
                    _w140PullQuietUntilUtc = DateTime.UtcNow.AddSeconds(20);
                }
                return text + " -- set forward to the host's";
            case 1:
                var pulled = await _combat.Wo140PullAsync(c.Host, c.Host);
                if (pulled is { Result: 1 } own)
                {
                    _lastPolledWorldTime = own.After; _lastPollUtc = DateTime.UtcNow; _suppressJumpUntilUtc = DateTime.UtcNow.AddSeconds(30);   // this machine's own write (WO-210 H.5)
                    Interlocked.Increment(ref _w228ClockBack);
                    return text + FormattableString.Invariant($" -- set back to the host's ({own.Before} -> {own.After})");
                }
                return text + " -- AHEAD of the host's; the set back was not taken";
        }
        return text;
    }

    // ---- this game's own player (mp_w228_keep_henry keeps a joiner Henry; this is the check beside it)
    private long _w228HenryRepairs;

    /// <summary>The host plays Henry: does this game? If its own quest switched its player (the switch off, or a path the gate does not
    /// see), it is switched back with the game's own command and said so -- a repair, not the fix.</summary>
    private async Task Wo228HenryCheckAsync(string when)
    {
        int p = _w137HostPlayer;
        if (p == 0 || !W137JoinerSession) return;
        Interlocked.Increment(ref _w228HenryRepairs);
        Console.WriteLine($"W228-FOLLOW {when}: THIS game plays player {p}, not Henry (its own quest switched it and never switched back) -- switched back with the game's own wh_pl_SwitchPlayer 0");
        await ExecLuaAsync("pcall(function() System.ExecuteCommand(\"wh_pl_SwitchPlayer 0\") end)");
        for (int i = 0; i < 40 && _w137HostPlayer != 0; i++) await Task.Delay(100);
        Console.WriteLine(_w137HostPlayer == 0 ? "W228-FOLLOW this game plays Henry again (the repair took)"
                                               : $"W228-FOLLOW this game STILL plays player {_w137HostPlayer}: the repair did not take -- the quest sync stays held here until a load");
    }

    private static string StageWord(char stage) => stage switch { 'i' => "is ready", 'p' => "plays", 'e' => "content ended", _ => "is over" };

    private bool Wo228HostRuns(string name, long now)
    {
        if (_w228HostSpeaks) return _w228Host.Runs(name, now);
        return _peerCutscene.TryGetValue(Wo228HostId(), out var pc) && pc.Active && pc.Name == name;   // an older host: its start and end beats
    }

    private async Task<Wo228Rules.SceneView?> Wo228SceneReadAsync()
    {
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo228Op, [Protocol.Wo228SubScene]);
            if (r is { Ok: true } rr && Wo228Rules.TryParseView(Encoding.ASCII.GetString(rr.Payload), out var v)) return v;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or ObjectDisposedException) { }
        return null;
    }

    // ================================================================ the joiner's scene tick (1 Hz, and at once on the host's word)

    private int _w228Busy;
    private readonly ConcurrentDictionary<string, long> _w228FinishTried = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _w228WaitSaid = new(StringComparer.Ordinal);
    private (string Name, long Since) _w228PlayTried = ("", 0);

    // ================================================================ Phase 4: the camera's measure (mp_w228_cam_probe, off by default)

    private int _w228ProbeRun;
    private long _w228LaneArrivalMs;   // when the conversation lane's current frame came off the link (this machine's clock)
    private long _w228CamRows, _w228CamLines, _w228CamHeads;

    /// <summary>Who this machine's conversation is, for the probe's lines: (role, "starter:cid", the names whose heads are read).</summary>
    private (char Role, string Cid, string Names)? Wo228ProbeTalk()
    {
        lock (_w3cLock)
        {
            if (_w3cTalk is { } t)
            {
                var names = new List<string> { "@S=player" };
                foreach (byte p in t.Listeners) names.Add($"@L=kcd2mp_{p}");
                if (t.Anchor.Length > 0) names.Add(t.Anchor);
                foreach (string o in t.Others) if (o != t.Anchor && Wo228Rules.IsSceneName(o)) names.Add(o);
                return ('S', $"{_myGhostId}:{t.Cid}", string.Join(';', names.Take(6)));
            }
            if (_w3cListen is { Listening: true } l)
                return ('L', $"{l.Starter}:{l.Cid}", $"@S=kcd2mp_{l.Starter};@L=player{(l.Anchor.Length > 0 ? ";" + l.Anchor : "")}");
        }
        return null;
    }

    /// <summary>The probe: the DLL's rows of the rendered view to the log while a conversation is joined, and four times a second
    /// where the speakers' heads are in this game. Runs only while the switch is on.</summary>
    private async Task Wo228CamProbeLoopAsync()
    {
        try
        {
            long headsAt = 0;
            while (W228On("w228_cam_probe"))
            {
                var talk = Wo228ProbeTalk();
                if (talk is null) { await Task.Delay(500); continue; }
                var r = await W3cNativeAsync(Protocol.Wo203OpConvView, [10]);
                var rows = r is { Ok: true } x ? Wo228Rules.ParseCamRows(x.Payload) : [];
                foreach (var row in rows) { Interlocked.Increment(ref _w228CamRows); Console.WriteLine(Wo228Rules.CamLine(row, talk.Value.Cid)); }
                long now = Environment.TickCount64;
                if (now - headsAt >= 250)
                {
                    headsAt = now;
                    await ExecLuaAsync($"if KCD2MP_W228Heads then KCD2MP_W228Heads(\"{talk.Value.Role}\", \"{EscapeLua(talk.Value.Cid)}\", \"{EscapeLua(talk.Value.Names)}\") end");
                }
                await Task.Delay(rows.Count >= 16 ? 20 : 120);
            }
        }
        catch (Exception ex) { Console.WriteLine($"W228-CAM probe loop ended: {ex.GetType().Name}: {ex.Message}"); }
        finally { Volatile.Write(ref _w228ProbeRun, 0); }
    }

    /// <summary>The probe's head rows (the mod's event) and line rows (the conversation's own lines), on this machine's clock.</summary>
    private void Wo228OnHeads(string arg)
    {
        Interlocked.Increment(ref _w228CamHeads);
        Console.WriteLine($"W228-HEAD t={QpcMs()} {arg}");
    }

    private void Wo228ProbeLine(char role, int cid, byte starter, string speaker, int durMs, long ageMs)
    {
        if (!W228On("w228_cam_probe")) return;
        Interlocked.Increment(ref _w228CamLines);
        Console.WriteLine($"W228-CAMLINE r={role} cid={starter}:{cid} t={QpcMs() - ageMs} speaker={speaker} dur_ms={durMs}");
    }

    // ================================================================ Phase 4: the conversation's depth of field (mp_w228_cam_dof)
    // The game's dialogue sets the engine's "user" depth of field for each of its shots; a listener's game runs no dialogue of its
    // own, so his picture of the same shot was sharp where the starter's was blurred. The starter's game is asked for its values
    // five times a second while a partner listens (the mod answers with one event when a value changed, and every 2 s); they go to
    // the listeners on the conversation lane, and each listener's mod sets them for as long as he listens.

    private int _w228DofRun;
    private long _w228DofOut, _w228DofIn, _w228DofBad;

    private async Task Wo228DofLoopAsync()
    {
        try
        {
            while (W228On("w228_cam_dof"))
            {
                int? cid = null;
                lock (_w3cLock) if (_w3cTalk is { } t && t.Listeners.Count > 0) cid = t.Cid;
                if (cid is null) { await Task.Delay(400); continue; }
                await ExecLuaAsync(string.Create(CultureInfo.InvariantCulture, $"if KCD2MP_W228DofRead then KCD2MP_W228DofRead({cid.Value}) end"));
                await Task.Delay(200);
            }
        }
        catch (Exception ex) { Console.WriteLine($"W228-DOF loop ended: {ex.GetType().Name}: {ex.Message}"); }
        finally { Volatile.Write(ref _w228DofRun, 0); }
    }

    /// <summary>The starter: the mod's event with this game's values, on to every listener of that conversation.</summary>
    private void Wo228OnDofEvent(string arg)
    {
        if (Wo228Rules.DofText(arg) is not { } text || !Wo228Rules.TryParseDof(text, out int cid, out _, out _, out _, out _, out _))
        {
            if (Interlocked.Increment(ref _w228DofBad) <= 3) Console.WriteLine($"W228-DOF event refused: '{arg}'");
            return;
        }
        byte[] to;
        lock (_w3cLock) to = _w3cTalk is { } t && t.Cid == cid ? [.. t.Listeners] : [];
        if (to.Length == 0 || !W228On("w228_cam_dof")) return;
        foreach (byte p in to) _ = Wo203SendConvAsync(p, Protocol.ConvDof, text);
        if (Interlocked.Increment(ref _w228DofOut) <= 6) Console.WriteLine($"W228-DOF conversation {cid}: this game's depth of field to {to.Length} listener(s): {text}");
    }

    /// <summary>The listener: the starter's values, set by the mod while this player listens to that conversation.</summary>
    private void Wo228OnDofFrame(byte src, string text)
    {
        if (!Wo228Rules.TryParseDof(text, out int cid, out int active, out float focus, out float range, out float blur, out float blend)) { Interlocked.Increment(ref _w228DofBad); return; }
        bool mine;
        lock (_w3cLock) mine = _w3cListen is { Listening: true } l && l.Starter == src && l.Cid == cid;
        if (!mine || !W228On("w228_cam_dof")) return;
        if (Interlocked.Increment(ref _w228DofIn) <= 6) Console.WriteLine($"W228-DOF listening to {src}:{cid}: the starter's depth of field {text}");
        _ = ExecLuaAsync(Wo228Rules.DofLua(src, cid, active, focus, range, blur, blend));
    }

    // ================================================================ Phase 4: the bystanders (mp_w228_cam_hide)
    // The game's dialogue takes the people standing around a conversation out of the starter's picture (the entity's own invisible
    // state; they stay in the world). A listener's game runs no dialogue and showed them all. The starter's DLL lists them (op 94
    // cmd 11, asked four times a second while a partner listens -- no ask, no walk); a changed list, and every 2 s the same one,
    // goes to the listeners on the conversation lane; each listener's mod stops drawing them for as long as he listens.

    private int _w228HideRun;
    private long _w228HideOut, _w228HideIn, _w228HideBad;
    private string _w228HideLast = "";

    private async Task Wo228HideLoopAsync()
    {
        try
        {
            int lastCid = -1;
            string lastText = "";
            byte[] lastTo = [];
            long sentAt = 0;
            while (W228On("w228_cam_hide"))
            {
                int? cid = null;
                byte[] to = [];
                lock (_w3cLock) if (_w3cTalk is { } t && t.Listeners.Count > 0) { cid = t.Cid; to = [.. t.Listeners]; }
                if (cid is null) { lastCid = -1; await Task.Delay(400); continue; }
                var r = await W3cNativeAsync(Protocol.Wo203OpConvView, [11]);
                if (r is { Ok: true } x)
                {
                    if (Wo228Rules.ParseBystanders(x.Payload) is { } b)
                    {
                        long now = Environment.TickCount64;
                        // WO-233 w233_hide_calm: the same names in another order are no change, and a changed list waits 1 s after the last
                        bool calm = W233On("w233_hide_calm");
                        string names = calm ? Wo233Rules.SortedNames(b.Text) : b.Text;
                        bool newTalk = cid.Value != lastCid || !to.AsSpan().SequenceEqual(lastTo);
                        bool fresh = newTalk || names != lastText;
                        bool due = calm ? Wo233Rules.HideDue(newTalk, names != lastText, now - sentAt) : fresh || now - sentAt >= 2000;
                        if (due)
                        {
                            if (fresh && !newTalk) Wo233NoteHideChange(now - sentAt);
                            string text = Wo228Rules.HideText(cid.Value, names);
                            foreach (byte p in to) _ = Wo203SendConvAsync(p, Protocol.ConvHide, text);
                            if (fresh && (b.Count > 0 || lastText.Length > 0) && Interlocked.Increment(ref _w228HideOut) <= 10)
                                Console.WriteLine($"W228-HIDE conversation {cid}: {b.Count} bystander(s) out of this game's picture, told to {to.Length} listener(s): {names}");
                            lastCid = cid.Value; lastText = names; lastTo = to; sentAt = now;
                        }
                    }
                    else if (Interlocked.Increment(ref _w228HideBad) <= 3) Console.WriteLine($"W228-HIDE the DLL's list refused ({x.Payload.Length} bytes)");
                }
                await Task.Delay(250);
            }
        }
        catch (Exception ex) { Console.WriteLine($"W228-HIDE loop ended: {ex.GetType().Name}: {ex.Message}"); }
        finally { Volatile.Write(ref _w228HideRun, 0); }
    }

    /// <summary>The listener: the starter's list, to the mod while this player listens to that conversation.</summary>
    private void Wo228OnHideFrame(byte src, string text)
    {
        if (!Wo228Rules.TryParseHide(text, out int cid, out string[] names)) { Interlocked.Increment(ref _w228HideBad); return; }
        bool mine;
        lock (_w3cLock) mine = _w3cListen is { Listening: true } l && l.Starter == src && l.Cid == cid;
        if (!mine || !W228On("w228_cam_hide")) return;
        string key = $"{src}:{text}";
        // mp_w228_cam_self: this player's own figure among them = his own body is out of the starter's picture
        string[] others = Wo228Rules.HideWithoutSelf(names, _myGhostId, out bool self);
        bool selfOut = self && W228On("w228_cam_self");
        bool changedIn = key != Interlocked.Exchange(ref _w228HideLast, key);
        if (changedIn) Wo233NoteHideIn(src, cid, names.Length);   // WO-233: every changed list this listener's game draws, with the gap
        if (changedIn && Interlocked.Increment(ref _w228HideIn) <= 10)
            Console.WriteLine($"W228-HIDE listening to {src}:{cid}: {others.Length} bystander(s) out of the starter's picture: {string.Join(';', others)}" +
                              (self ? $" -- and this player's own figure (his own body is {(selfOut ? "not drawn here either" : "left drawn: mp_w228_cam_self is off")})" : ""));
        _ = ExecLuaAsync(Wo228Rules.HideLua(src, cid, others, selfOut));
    }

    // ---------------------------------------------------------------- Phase 4: where the speakers stand (mp_w228_cam_pose)
    private int _w228PoseRun;
    private long _w228PoseOut, _w228PoseIn, _w228PoseBad;
    private string _w228PoseLast = "";

    /// <summary>The starter: four times a second, while a partner listens to this game's conversation, the DLL's list of its
    /// dialogue's twins (the ask also keeps the DLL's walk going); a changed list, and every 2 s the same one, goes to the listeners.</summary>
    private async Task Wo228PoseLoopAsync()
    {
        try
        {
            int lastCid = -1;
            string lastText = "";
            byte[] lastTo = [];
            long sentAt = 0;
            while (W228On("w228_cam_pose"))
            {
                int? cid = null;
                byte[] to = [];
                lock (_w3cLock) if (_w3cTalk is { } t && t.Listeners.Count > 0) { cid = t.Cid; to = [.. t.Listeners]; }
                if (cid is null) { lastCid = -1; await Task.Delay(400); continue; }
                var r = await W3cNativeAsync(Protocol.Wo203OpConvView, [12]);
                if (r is { Ok: true } x)
                {
                    if (Wo228Rules.ParsePoses(x.Payload) is { } b)
                    {
                        long now = Environment.TickCount64;
                        int c0 = cid.Value;   // WO-233 Phase 4 D: each speaker's row carries its role's mood (a mood change alone is a change)
                        string rowsOut = W233On("w233_twin_anim") ? Wo228Rules.WithMoods(b.Text, name => Wo233MoodOf(c0, name)) : b.Text;
                        bool fresh = cid.Value != lastCid || rowsOut != lastText || !to.AsSpan().SequenceEqual(lastTo);
                        if (fresh || now - sentAt >= 2000)
                        {
                            string text = Wo228Rules.PoseText(cid.Value, rowsOut);
                            foreach (byte p in to) _ = Wo203SendConvAsync(p, Protocol.ConvPose, text);
                            if (fresh && (b.Count > 0 || lastText.Length > 0) && Interlocked.Increment(ref _w228PoseOut) <= 10)
                                Console.WriteLine($"W228-POSE conversation {cid}: this game's dialogue shows {b.Count} speaker(s) as twins, told to {to.Length} listener(s): {rowsOut}");
                            lastCid = cid.Value; lastText = rowsOut; lastTo = to; sentAt = now;
                        }
                    }
                    else if (Interlocked.Increment(ref _w228PoseBad) <= 3) Console.WriteLine($"W228-POSE the DLL's list refused ({x.Payload.Length} bytes)");
                }
                await Task.Delay(250);
            }
        }
        catch (Exception ex) { Console.WriteLine($"W228-POSE loop ended: {ex.GetType().Name}: {ex.Message}"); }
        finally { Volatile.Write(ref _w228PoseRun, 0); }
    }

    /// <summary>WO-233 Phase 4 D: the moods this player's own dialogue set, by (conversation, role); a speaker's role from the talk's map.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int Cid, string Role), string> _w233RoleMood = new();

    private string? Wo233MoodOf(int cid, string soul)
    {
        if (!_w204Roles.TryGetValue(cid, out var map)) return null;
        foreach (var kv in map) if (string.Equals(kv.Value, soul, StringComparison.Ordinal)) return _w233RoleMood.TryGetValue((cid, kv.Key), out var m) ? m : null;
        return null;
    }

    /// <summary>The listener: the starter's rows, to the mod while this player listens to that conversation.</summary>
    private void Wo228OnPoseFrame(byte src, string text)
    {
        if (!Wo228Rules.TryParsePose(text, out int cid, out var rows)) { Interlocked.Increment(ref _w228PoseBad); return; }
        bool mine;
        lock (_w3cLock) mine = _w3cListen is { Listening: true } l && l.Starter == src && l.Cid == cid;
        if (!mine || !W228On("w228_cam_pose")) return;
        string key = $"{src}:{text}";
        if (key != Interlocked.Exchange(ref _w228PoseLast, key) && Interlocked.Increment(ref _w228PoseIn) <= 10)
            Console.WriteLine($"W228-POSE listening to {src}:{cid}: {rows.Length} speaker(s) as the starter's dialogue shows them: {Wo228Rules.PoseRowsText(rows)}");
        _ = ExecLuaAsync(Wo228Rules.PoseLua(src, cid, rows));
        Wo233TwinFrame(rows);   // WO-233 Phase 4 D (mp_w233_twin_anim): the speakers' copies play what their twins play
    }

    private async Task Wo228SceneTickAsync()
    {
        if (W228On("w228_cam_hide") && Interlocked.CompareExchange(ref _w228HideRun, 1, 0) == 0) _ = Task.Run(Wo228HideLoopAsync);
        if (W228On("w228_cam_pose") && Interlocked.CompareExchange(ref _w228PoseRun, 1, 0) == 0) _ = Task.Run(Wo228PoseLoopAsync);
        if (W228On("w228_cam_probe") && Interlocked.CompareExchange(ref _w228ProbeRun, 1, 0) == 0) _ = Task.Run(Wo228CamProbeLoopAsync);
        if (W228On("w228_cam_dof") && Interlocked.CompareExchange(ref _w228DofRun, 1, 0) == 0) _ = Task.Run(Wo228DofLoopAsync);
        if (Interlocked.CompareExchange(ref _w228Busy, 1, 0) != 0) return;
        try
        {
            long now = Environment.TickCount64;
            if (!W137Joiner)
            {
                if (_w228Held) await Wo228HoldAsync(null, "this game is no joiner in a host's world");
                if (W137Host && W228On("w228_scene_close") && W236On("scene_end")) await Wo228FinishTickAsync(now);   // WO-236: the host's too
                if (W137Host && W230On("w230_scene_both"))
                {
                    // WO-230 (run p1b-on1): the host hears what his partner's scene leads into -- the listen is asked again while
                    // the offer stands, and the script is told when a scene the partner's step started carries this player
                    if (W228On("w228_listen")) await Wo228ListenTickAsync(now);
                    await Wo228CarriedTickAsync(now);
                }
                return;
            }
            if (W228On("w228_scene_close")) await Wo228FinishTickAsync(now);
            if (W228On("w228_scene_follow")) await Wo228PlayOwedAsync(now);
            if (W228On("w228_card_follow")) await Wo228CardOwedAsync(now);
            if (W228On("w228_listen")) await Wo228ListenTickAsync(Environment.TickCount64);
            await Wo228CarriedTickAsync(Environment.TickCount64);
            await Wo228HoldTickAsync(Environment.TickCount64);
        }
        catch (Exception ex) { Console.WriteLine($"MP-W228 scene tick failed: {ex.GetType().Name}: {ex.Message}"); }
        finally { Volatile.Write(ref _w228Busy, 0); }
    }

    /// <summary>Item 1: this game's oldest scene whose content has ended and which the engine has not released.</summary>
    private async Task Wo228FinishTickAsync(long now)
    {
        W151Scene? ended = null;
        foreach (var s in _w151Scenes.Values)
            if (s.EndAtMs > 0 && now - s.EndAtMs >= Wo236Rules.FinishAfterMs(W137Host) && (ended is null || s.EndAtMs < ended.EndAtMs)) ended = s;
        if (ended is null) return;
        if (_w228FinishTried.TryGetValue(ended.Name, out long last) && now - last < Wo228Rules.FinishRetryMs) return;
        if (await Wo228SceneReadAsync() is not { } v) return;
        bool hostRuns = !W137Host && Wo228HostRuns(ended.Name, now);   // WO-236: the host waits for nobody's game but his own
        var act = Wo228Rules.Finish(v.Active && v.Name == ended.Name, v, hostRuns);
        if (act == Wo228Rules.FinishAct.None) return;   // the engine is positioning or releasing it itself
        _w228FinishTried[ended.Name] = now;
        double since = (now - ended.EndAtMs) / 1000.0;
        if (act == Wo228Rules.FinishAct.Wait)
        {
            if (_w228WaitSaid.TryAdd(ended.Name, 1))
            {
                Interlocked.Increment(ref _w228FinishWaits);
                Console.WriteLine(FormattableString.Invariant($"W228-CLOSE '{ended.Name}' ended here {since:F1} s ago and waits for its finish signal (AutoFinish off); the host's game is still in it -- it closes with the host's"));
            }
            return;
        }
        _w228WaitSaid.TryRemove(ended.Name, out _);
        byte[] nb = Encoding.ASCII.GetBytes(ended.Name);
        if (nb.Length is 0 or > 80) return;
        var r = await _combat.Wo163Async(Protocol.Wo228Op, [Protocol.Wo228SubFinish, (byte)nb.Length, .. nb]);
        byte res = r is { Ok: true } rr && rr.Payload.Length >= 1 ? rr.Payload[0] : (byte)255;
        string how = r is { Ok: true } r2 && r2.Payload.Length > 1 ? Encoding.ASCII.GetString(r2.Payload, 1, r2.Payload.Length - 1) : "no answer from the DLL";
        if (res == 1) Interlocked.Increment(ref _w228Finishes); else Interlocked.Increment(ref _w228FinishRefused);
        bool hostHadIt = _w228Host.Get(ended.Name, now) is not null;
        Console.WriteLine(FormattableString.Invariant(
            $"W228-CLOSE '{ended.Name}' ended here {since:F1} s ago; its quest's finish signal never came{(W137Host ? "" : hostHadIt ? " and the host's game is out of that scene" : " and the host's game does not run it")} -- {(res == 1 ? "FINISHED through" : "NOT finished:")} {how} (handler={v.Handler} state={v.HandlerState})"));
    }

    /// <summary>Item 3: a scene ready here and waiting for a play signal that the host's game already runs (or ran) is played.</summary>
    private async Task Wo228PlayOwedAsync(long now)
    {
        string nm = _w189Cut.Name;
        long since = _w189Cut.SinceMs;
        if (since == 0 || nm.Length == 0 || _w228PlayTried == (nm, since)) return;
        bool runsNow = _w228Host.Get(nm, now) is { Stage: Wo228Rules.StagePlays }, held = _w194HeldNames.ContainsKey(nm);
        // WO-230 (run p1c-on1, the fader after the joiner's conversation): this game's copy was ready BEFORE the host's game had the
        // scene -- this player's own step queued it, and his own quest plays it. The mod played it 3.5 s after ready and the quest's
        // own Play followed 0.5 s later: two plays and two ends on the joiner. Its own quest is given its time.
        if (W230On("w230_scene_both") && _w228Host.Get(nm, now) is { ReadyMs: > 0 } hr0 && Wo230Rules.OwnQuestPlaysIt(since, hr0.ReadyMs, now))
        {
            if (_w230OwnPlaySaid != (nm, since))
            {
                _w230OwnPlaySaid = (nm, since);
                Interlocked.Increment(ref _w230OwnPlayLeft);
                Console.WriteLine(FormattableString.Invariant(
                    $"W228-FOLLOW '{nm}' was ready here {(hr0.ReadyMs - since) / 1000.0:F1} s before the host's game had it: this player's own step queued it and his own quest plays it -- not played by the mod (for {Wo230Rules.OwnPlayOwedAfterMs / 1000} s)"));
            }
            return;
        }
        // WO-230 (runs rc-res, rc-res2: the wedding's intermezzo): the host's copy was ready first, so the rule above did not hold, and
        // with the host's "runs" read at once (this order) the rule below played the joiner's copy 80 ms before his own quest did:
        // two PlayCutscene calls for one scene. The scene ended once; the game's cleanup manager kept the scene's cleanup area
        // ("Missing cleanup area proxy", every frame), and the joiner's next load of a world closed his game in that manager's
        // spawn sink (EntityModule+0x3e6142, 2 of 2). A copy this game's own quest queued is the quest's to play for 30 s after ready.
        if (W230On("w230_scene_both") && Wo230Rules.OwnQuestQueuedIt(_w194Enqueued.TryGetValue(nm, out var mineQ) && mineQ is { Mod: false, Replayed: false }, since, now))
        {
            if (_w230OwnPlaySaid != (nm, since))
            {
                _w230OwnPlaySaid = (nm, since);
                Interlocked.Increment(ref _w230OwnPlayLeft);
                Console.WriteLine(FormattableString.Invariant(
                    $"W228-FOLLOW '{nm}' is ready here and this game's own quest queued it: his own quest plays it -- not played by the mod (for {Wo230Rules.OwnQueuedPlayOwedAfterMs / 1000} s after ready; the host's game {(runsNow ? "runs it" : "does not run it yet")})"));
            }
            return;
        }
        if (now - since < (runsNow && !held ? Wo228Rules.PlayWithHostAfterMs : Wo228Rules.PlayOwedAfterMs)) return;
        if (!_w228Host.Played(nm, now)) return;
        if (await Wo228SceneReadAsync() is not { } v) return;
        if (!Wo228Rules.PlayOwedNow(v, nm, now - since, runsNow, held) && !Wo228Rules.PlayOwed(v, nm, now - since, true)) return;
        var st = await _combat.Wo189CutsceneAsync();
        if (st is not { Active: true, InProgress: false } s) return;
        _w228PlayTried = (nm, since);
        byte? r = await _combat.Wo189CutsceneReleaseAsync(1, s.Cfg);
        if (r == 1) Interlocked.Increment(ref _w228PlaysOwed);
        Console.WriteLine(FormattableString.Invariant(
            $"W228-FOLLOW '{nm}' was ready here {(now - since) / 1000.0:F1} s and waited for a play signal; the host's game {(_w228Host.Runs(nm, now) ? "runs" : "ran")} it -- {(r == 1 ? "played (C_CutscenePlayer::PlayCutscene, the call its node's own input makes)" : $"NOT played: result={(r?.ToString(CultureInfo.InvariantCulture) ?? "no answer")}")}"));
    }

    private (string Name, long PlayMs) _w228CardTried = ("", 0);
    private long _w228CardsWaiting, _w228CardsFreed;

    /// <summary>Item 4: a text card or fade the host's game plays, enqueued by this game's own quest and not started here: what is in
    /// its way (this player's own dialogue) is ended, so it runs with the host's. Asked once per play of the host's.</summary>
    private async Task Wo228CardOwedAsync(long now)
    {
        if (_w228Host.LastPlayed(now, k => k is 'T' or 'F', Wo228Rules.CardOwedWithinMs) is not { } hs) return;
        if (_w228CardTried == (hs.Name, hs.Row.PlayMs) || !Wo228Rules.CardOwed(hs.Row, _w228Mine.Get(hs.Name, now), now)) return;
        byte[] nb = Encoding.ASCII.GetBytes(hs.Name);
        if (nb.Length is 0 or > 80) return;
        var r = await _combat.Wo163Async(Protocol.Wo228Op, [Protocol.Wo228SubEnqueued, (byte)nb.Length, .. nb]);
        if (r is not { Ok: true } rr || !Wo228Rules.TryParseEnqueued(Encoding.ASCII.GetString(rr.Payload), out bool known, out long age)) return;
        if (!known || age < Wo228Rules.CardEnqueuedForMs || age > Wo228Rules.CardOwedWithinMs + 30_000) return;   // not enqueued here (yet): asked again
        _w228CardTried = (hs.Name, hs.Row.PlayMs);
        Interlocked.Increment(ref _w228CardsWaiting);
        string ans = await AskModAsync("KCD2MP_W228CardWay", 3000, $"\"{EscapeLua(hs.Name)}\"");
        if (ans.Contains("ended=interrupted", StringComparison.Ordinal)) Interlocked.Increment(ref _w228CardsFreed);
        Console.WriteLine(FormattableString.Invariant(
            $"W228-CARD the host's {Wo228Rules.KindName(hs.Row.Kind)} '{hs.Name}' began {(now - hs.Row.PlayMs) / 1000.0:F1} s ago; this game enqueued it {age / 1000.0:F1} s ago and has not started it -- {ans}"));
    }

    // ================================================================ item 2: what a black shows

    /// <summary>The content of this joiner's black by what plays here; null = it shows nothing and is lifted.</summary>
    private string? Wo228BlackContent()
    {
        long now = Environment.TickCount64;
        string? other = _w228Held ? "the hold for the partner's scene (its black is lifted)"
                        : _w179Remote.Values.Any(r => r.CopyPlaying) ? "the partner's video (its copy plays here)"
                        : Volatile.Read(ref _w179BringBusy) != 0 ? "a bring-along to the partner"
                        : null;
        return Wo228Rules.SceneContent(_w228Mine.Content(now), _w228Mine.Starting(now, Wo228Rules.StartingGraceMs), other)
               ?? Wo191Rules.FaderContent("-", Wo138PauseState(), _w167FtActive, W179NotInWorld, _sentDeathForThisLife);
    }

    private void Wo228NoteBlackLift(double heldS)
    {
        Interlocked.Increment(ref _w228BlackLifts);
        long now = Environment.TickCount64;
        var hs = _w228Host.Running(now);
        var open = _w151Scenes.Values.FirstOrDefault();
        Console.WriteLine(FormattableString.Invariant(
            $"W228-BLACK held {heldS:F1} s with no scene content here: lifted -- host_scene={(hs is { } h ? h.Name : "-")} here={(open is null ? "-" : $"{open.Type}:{open.Name}({(open.EndAtMs > 0 ? "ended, not released" : "open")})")} label_at_start={_w179FadeScene}"));
    }

    // ================================================================ item 3: the hold, the other-character stretch, the placement

    private volatile bool _w228Held, _w228Stretch;
    private long _w228HeldSince, _w228HoldToldMs, _w228PlacedMs = -1, _w228StretchSince, _w228StretchEndMs;
    private string _w228HoldWhy = "";
    private bool _w228HoldLineSaid;
    private long _w228HoldLines;
    private (float X, float Y, float Z)? _w228HostAtHold;

    // mp_w228_clear_view: the mod is told when the story moves this player with the host (on a change, and again each minute while it lasts)
    private bool _w228CarriedTold;
    private long _w228CarriedToldMs, _w228CarriedTells;
    private async Task Wo228CarriedTickAsync(long now)
    {
        bool carried = Wo228Rules.Carried(W228On("w228_clear_view"), _w228Stretch, _w228StretchEndMs > 0 ? now - _w228StretchEndMs : -1,
            _w228Host.Lately(now, k => k is 'I' or 'R', Wo228Rules.CarriedAfterSceneMs) || Wo230Carried(now));   // WO-230: or the partner's step's scene, on the host
        bool other = _w228Stretch;   // mp_w228_own_body: the host plays another character right now
        if (carried == _w228CarriedTold && other == _w228OtherTold && (!(carried || other) || now - _w228CarriedToldMs < 60_000)) return;
        _w228CarriedTold = carried; _w228OtherTold = other; _w228CarriedToldMs = now;
        Interlocked.Increment(ref _w228CarriedTells);
        await ExecLuaAsync($"if KCD2MP_W228Carried then KCD2MP_W228Carried({(carried ? 1 : 0)}, {(other ? 1 : 0)}) end");
    }

    // mp_w228_figure_as: the host's figure here has the body of the character the host plays (the game's one other player character)
    private bool _w228OtherTold;
    private int _w228ReadCount = -2, _w228EmptyReads;
    private long _w228EmptyOutfits;

    /// <summary>mp_w228_figure_as, the host's side: this read of the equipped set is empty and that is what the character wears.</summary>
    private bool Wo228EmptyOutfitWorn(int items)
    {
        if (items < 0) return false;                                           // no answer: not counted
        if (items > 0 || _w137HostPlayer == 0) { _w228EmptyReads = 0; return false; }
        _w228EmptyReads++;
        if (!Wo228Rules.EmptyOutfitWorn(W228On("w228_figure_as"), true, _w228EmptyReads)) return false;
        if (_w228EmptyReads == 2) { Interlocked.Increment(ref _w228EmptyOutfits); Console.WriteLine($"W228-FIGURE this game plays player {_w137HostPlayer} and he wears nothing (two empty reads in a row): the partner's figure of this player wears nothing either"); }
        return true;
    }

    // ---- mp_w228_cp_order: a checkpoint never sets a State back behind a change the host made after it was taken ----
    private uint _w228HostSeq;                                                   // host: the number of its newest change sent
    private readonly ConcurrentDictionary<string, uint> _w228PathSeq = new(StringComparer.Ordinal);   // joiner: the host's newest change per State
    private readonly ConcurrentDictionary<string, (QuestChange Fix, uint AsOf, long DueMs)> _w228CpWait = new(StringComparer.Ordinal);
    private long _w228CpStale, _w228CpSettled, _w228CpDropped;

    private void Wo228CheckpointReset() { _w228PathSeq.Clear(); _w228CpWait.Clear(); }

    /// <summary>Joiner: is this checkpoint entry older than a change of the same State the host sent since?</summary>
    private bool Wo228CheckpointStale(string path, uint asOf, int mine, int hosts, string when)
    {
        _w228PathSeq.TryGetValue(path, out uint last);
        if (!Wo228Rules.CheckpointEntryStale(W228On("w228_cp_order"), asOf, last)) return false;
        long n = Interlocked.Increment(ref _w228CpStale);
        if (n <= 30 || n % 50 == 0)
            Console.WriteLine(FormattableString.Invariant($"W228-QUEST checkpoint entry {path}: this copy {mine}, the checkpoint {hosts} -- but the checkpoint speaks up to the host's change #{asOf - 1} and the host changed this State in #{last}: older than the host's own word, not corrected ({when}) [n={n}]"));
        return true;
    }

    /// <summary>Joiner: a correction from a checkpoint that says its number waits out the settle time (true = taken to wait).</summary>
    private bool Wo228CheckpointSettles(QuestChange fix, uint asOf)
    {
        if (asOf == 0 || !W228On("w228_cp_order")) return false;
        _w228CpWait[fix.Path] = (fix, asOf, Environment.TickCount64 + Wo228Rules.CheckpointSettleMs);
        return true;
    }

    private void Wo228CheckpointSettleTick()
    {
        if (_w228CpWait.IsEmpty) return;
        long now = Environment.TickCount64;
        foreach (var kv in _w228CpWait)
        {
            if (now < kv.Value.DueMs || !_w228CpWait.TryRemove(kv.Key, out var w)) continue;
            if (Wo228CheckpointStale(kv.Key, w.AsOf, w.Fix.Old, w.Fix.New, "after the settle time")) { Interlocked.Increment(ref _w228CpDropped); continue; }
            Interlocked.Increment(ref _w228CpSettled);
            _w137Queue.EnqueueFront(w.Fix);   // the drain makes it only if this copy still differs (WO-147)
        }
    }

    /// <summary>mp_w228_scene_follow: which copy of a scene follows the other's clock (Wo228Rules.Follows).</summary>
    private bool Wo228Follows(W194Own o, byte src, long runsAt) =>
        Wo228Rules.Follows(W228On("w228_scene_follow"), W137Joiner && src == Wo228HostId(), W137Host, o.PlayMs, runsAt);

    private void Wo228OnHostMode(bool on, string why)
    {
        if (!on && why == "not-henry")
        {
            if (_w228Stretch) return;
            _w228Stretch = true;
            _w228StretchSince = Environment.TickCount64;
            Console.WriteLine($"W228-FOLLOW the host plays another character from now: its cutscenes and its conversations are shown here; where this game can show nothing this player is {(W228On("w228_scene_follow") ? "held" : "left as he is (mp_w228_scene_follow off)")}");
            _ = Wo228SceneTickAsync();
        }
        else if (on && _w228Stretch)
        {
            _w228Stretch = false;
            _w228StretchEndMs = Environment.TickCount64;
            Console.WriteLine(FormattableString.Invariant($"W228-FOLLOW the host plays Henry again after {(Environment.TickCount64 - _w228StretchSince) / 1000.0:F0} s"));
            if (W228On("w228_scene_follow")) _ = Task.Run(async () => { await Wo228HenryCheckAsync("the host is Henry again"); await Wo228PlaceAtHostAsync("the host is Henry again", force: true); });
            _ = Wo228SceneTickAsync();
        }
    }

    // ---- the maintainer's correction of item 3 (mp_w228_listen): the partner's self-started conversation is listened to ----
    // The 0.65.6 field: WO-208's auto-join asked ONCE, at the offer; the joiner was 879 m away at that instant (pulled 0.3 s later)
    // and never heard the conversation. Here: asked again every second while the offer stands and this player is not in it, and --
    // while the host plays another character -- a player out of range is placed at the host first.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<byte, (int Cid, long SinceMs, long AskedMs, bool Done, bool Placed, bool SceneSaid, int Rejoins)> _w228AutoOffers = new();
    private long _w228ListenWaitedScene, _w228ListenRejoins;
    private long _w228ListenRetries, _w228ListenPlaced, _w228Listens, _w228ListenMsTotal;

    private void Wo228OnOffer(byte src, int cid, bool auto)
    {
        if (auto) _w228AutoOffers[src] = (cid, Environment.TickCount64, 0, false, false, false, 0);
        else _w228AutoOffers.TryRemove(src, out _);
        // WO-233 (w233_join_first): a far listener the host's story moved away from is placed now, not at the next scene tick
        if (auto && W137Joiner && W228On("w228_listen") && W233On("w233_join_first") && Wo228FarAfterStory(src, Environment.TickCount64))
            _ = Wo228SceneTickAsync();
    }

    /// <summary>WO-233: the host's story (a scene, or the stretch) moved the host within the last moments and this player stands beyond the
    /// listening range -- the script's own 30 m rule will refuse the join, so the placement comes first.</summary>
    private bool Wo228FarAfterStory(byte starter, long now)
    {
        if (!W228On("w228_scene_follow") || !W137Joiner || starter != Wo228HostId() || !Wo228HostPlaceFor(starter, out var hp)) return false;
        float mx = _w179HavePos ? _w179X : _lastX, my = _w179HavePos ? _w179Y : _lastY;
        bool moved = _w228Stretch || (_w228StretchEndMs > 0 && now - _w228StretchEndMs < Wo228Rules.StoryMovedWindowMs) ||
                     _w228Host.LastPlayed(now, _ => true, Wo228Rules.StoryMovedWindowMs) is not null;
        return moved && Wo179Rules.Dist2D(mx, my, hp.X, hp.Y) > Wo228Rules.ListenRangeM;
    }

    /// <summary>WO-233 (w233_join_first): where the host stood when the offered conversation started, from its announce (false: not
    /// said, another conversation's, or the switch off). Bench p4-nh2 / p4-nx1: the host's figure here stood at its place before the fader for 7 s.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<byte, (int Cid, float X, float Y, float Z)> _w233OfferAt = new();
    private long _w233JoinHeldFar, _w233JoinPlacedNear, _w233OwnJumpMs, _w233AnnounceSettled, _w233AnnounceSettledMoved;

    private bool Wo233OfferPlace(byte starter, out (float X, float Y, float Z) at)
    {
        at = default;
        if (!W233On("w233_join_first") || !_w233OfferAt.TryGetValue(starter, out var p)) return false;
        lock (_w3cLock) { if (!_w3cOffers.TryGetValue(starter, out var off) || off.Cid != p.Cid) return false; }
        at = (p.X, p.Y, p.Z);
        return true;
    }

    /// <summary>The host's place for the listen: the announce's when it says one, else the host's figure's last known.</summary>
    private bool Wo228HostPlaceFor(byte starter, out (float X, float Y, float Z) hp)
    {
        if (Wo233OfferPlace(starter, out hp)) return true;
        if (_ghostLastPos.TryGetValue(starter, out var g)) { hp = (g.X, g.Y, g.Z); return true; }
        hp = default;
        return false;
    }

    /// <summary>WO-233 (w233_join_first): this player stands within the join range of the host's announced place (the script's own 30 m rule
    /// reads the host's figure, which a fader leaves at its old place for seconds).</summary>
    private bool Wo233NearOfferPlace(byte starter)
    {
        if (!Wo233OfferPlace(starter, out var ap)) return false;
        float mx = _w179HavePos ? _w179X : _lastX, my = _w179HavePos ? _w179Y : _lastY;
        return Wo179Rules.Dist2D(mx, my, ap.X, ap.Y) <= Wo228Rules.ListenRangeM;
    }

    /// <summary>WO-233 (w233_join_first): the script's own join of the host's conversation that started where the story took the host, far
    /// from this player, is held until this player is placed beside the host (the listen tick places, then asks). Bench p4-nh2: the script's
    /// 30 m rule read the host's figure at its old place and joined at once from 156 m; a listener is not moved (WO-231): the listening ran from there.</summary>
    private bool Wo233HoldsFarJoin(byte starter, int cid)
    {
        if (_w228Stretch || !W228On("w228_listen") || !Wo233OfferPlace(starter, out var ap)) return false;
        if (!_w228AutoOffers.TryGetValue(starter, out var o) || o.Cid != cid || o.Placed) return false;
        if (!Wo228FarAfterStory(starter, Environment.TickCount64)) return false;
        long n = Interlocked.Increment(ref _w233JoinHeldFar);
        float mx = _w179HavePos ? _w179X : _lastX, my = _w179HavePos ? _w179Y : _lastY;
        if (n <= 20 || n % 50 == 0)
            Console.WriteLine(FormattableString.Invariant($"W233-JOIN conversation {cid} of the host started {Wo179Rules.Dist2D(mx, my, ap.X, ap.Y):F0} m from this player, where the story took the host (the host's figure here may stand at its old place): the script's join is held -- placed beside the host first, then joined [n={n}]"));
        return true;
    }

    private void Wo228OnOfferGone(byte src, int cid)
    {
        if (_w228AutoOffers.TryGetValue(src, out var o) && o.Cid == cid) _w228AutoOffers.TryRemove(src, out _);
    }

    /// <summary>The join was asked (the mod's own try or a retry): not asked again for a moment (the answer is on its way).</summary>
    private void Wo228OnJoinAsked(byte starter, int cid)
    {
        if (_w228AutoOffers.TryGetValue(starter, out var o) && o.Cid == cid) _w228AutoOffers[starter] = o with { AskedMs = Environment.TickCount64 };
    }

    /// <summary>Look run p1h-look1: the joiner's own copy of the cutscene before the conversation still played (it ran 12 s behind the
    /// host's); the join asked in that moment was refused by the engine (the cutscene's camera owns the view: result 4) and was never
    /// asked again. A join is not asked while this player's own scene plays; it is asked when the scene has ended.</summary>
    private bool Wo228OwnScenePlays() => _w228Mine.Content(Environment.TickCount64) is not null || _w194Own is { PlayMs: > 0, EndMs: 0 };

    /// <summary>The mod's own first try (WO-208, at the offer): held back while this player's own scene plays.</summary>
    private bool Wo228HoldsJoin(byte starter, int cid, bool auto)
    {
        if (auto && Wo231ArrestPending(starter, cid)) return true;   // WO-231: the guard's arrest of this player first; asked again after it
        if (!auto || !W228On("w228_listen") || !Wo228OwnScenePlays()) return false;
        if (_w228AutoOffers.TryGetValue(starter, out var o) && o.Cid == cid && !o.SceneSaid)
        {
            _w228AutoOffers[starter] = o with { SceneSaid = true };
            Interlocked.Increment(ref _w228ListenWaitedScene);
            Console.WriteLine($"W228-LISTEN conversation {cid} of partner {starter}: not joined while this player's own scene plays (its camera owns the view) -- joined when the scene has ended");
        }
        return true;
    }

    /// <summary>Is a failed join of this conversation asked again (so no "could not be shown" is said)?</summary>
    private bool Wo228RetriesJoin(byte starter, int cid) =>
        W228On("w228_listen") && _w228AutoOffers.TryGetValue(starter, out var o) && o.Cid == cid && !o.Done;

    private async Task Wo228ListenTickAsync(long now)
    {
        if (_w3cListen is not null || !_w3cJoinOn) return;
        foreach (var kv in _w228AutoOffers)
        {
            var o = kv.Value;
            if (o.Done) continue;
            // WO-233 (w233_join_first): bench p2-rh1 -- the host's Fader moved him 145 m and his story conversation started 2 ms later; the
            // script's first try was refused ("farther than 30 m") and this placement waited for its second: joined after the first line
            bool atOnce = W233On("w233_join_first") && !o.Placed && Wo228FarAfterStory(kv.Key, now);
            if (!atOnce && (now - o.SinceMs < Wo228Rules.ListenRetryMs || now - o.AskedMs < Wo228Rules.ListenAskGapMs)) continue;
            bool known; string anchor = "";
            lock (_w3cLock) { known = _w3cOffers.TryGetValue(kv.Key, out var off) && off.Cid == o.Cid; if (known) anchor = off.Anchor; }
            if (!known) { _w228AutoOffers.TryRemove(kv.Key, out _); continue; }
            if (Wo228HoldsJoin(kv.Key, o.Cid, true)) continue;
            if (W228On("w228_scene_follow") && W137Joiner && kv.Key == Wo228HostId() && Wo228HostPlaceFor(kv.Key, out var hp))
            {
                float mx = _w179HavePos ? _w179X : _lastX, my = _w179HavePos ? _w179Y : _lastY;
                float d = Wo179Rules.Dist2D(mx, my, hp.X, hp.Y);
                bool moved = _w228Stretch || (_w228StretchEndMs > 0 && now - _w228StretchEndMs < Wo228Rules.StoryMovedWindowMs) ||
                             _w228Host.LastPlayed(now, _ => true, Wo228Rules.StoryMovedWindowMs) is not null;
                if (Wo228Rules.ListenPlaces(moved, o.Placed, now - o.SinceMs, d, atOnce))
                {
                    _w228AutoOffers[kv.Key] = o with { Placed = true };
                    Interlocked.Increment(ref _w228ListenPlaced);
                    Console.WriteLine(FormattableString.Invariant($"W228-LISTEN conversation {o.Cid} of the host stands and this player is {d:F0} m away {(_w228Stretch ? "while the host plays another character" : "after the story moved the host")} -- placed at the host{(atOnce ? " at the offer (WO-233)" : "")}"));
                    if (atOnce)
                    {
                        // placed first, then asked: the script's 30 m rule reads him where he now stands (the ask below)
                        Interlocked.Increment(ref _w233ListenAtOnce);
                        await Wo228PlaceAtHostAsync("the host's conversation, started where the story took him", force: true, quick: true,
                                                    at: Wo233OfferPlace(kv.Key, out var oat) ? ((float X, float Y, float Z)?)oat : null);
                        for (int w = 0; w < 4 && Wo233OfferPlace(kv.Key, out _) && !Wo233NearOfferPlace(kv.Key); w++) await Task.Delay(100);   // the 10 Hz read of the new place
                    }
                    else _ = Wo228PlaceAtHostAsync("the host's conversation, started where the story took him", force: true);   // not awaited: the next ask is a second away
                }
            }
            Interlocked.Increment(ref _w228ListenRetries);
            if (_w228AutoOffers.TryGetValue(kv.Key, out var cur) && cur.Cid == o.Cid) _w228AutoOffers[kv.Key] = cur with { AskedMs = now };   // one ask in flight
            // WO-233 (w233_join_first): placed at the host's announced place -- the script's 30 m rule is answered here (the host's figure may stand old)
            bool nearAnnounced = _w228AutoOffers.TryGetValue(kv.Key, out var po) && po.Cid == o.Cid && po.Placed && Wo233NearOfferPlace(kv.Key);
            if (nearAnnounced) Interlocked.Increment(ref _w233JoinPlacedNear);
            await ExecLuaAsync($"if KCD2MP_W228AutoJoin then KCD2MP_W228AutoJoin({kv.Key}, {o.Cid}, \"{EscapeLua(anchor)}\", {o.Rejoins}, {(nearAnnounced ? 1 : 0)}) end");
        }
    }

    /// <summary>What a listener got of the partner's conversation, once at its end (WO207-VOICE names only the first three lines).</summary>
    private void Wo228ListenOver(W203Listen l, string why)
    {
        Wo233TwinOver(why);   // WO-233 Phase 4 D: every copy played for this conversation is let go
        // the conversation's end or this player's own leave ends the retries; a fault or a scene of his own does not
        if (_w228AutoOffers.TryGetValue(l.Starter, out var ao) && ao.Cid == l.Cid)
        {
            bool again = Wo228Rules.ListenAgain(why, ao.Rejoins, W228On("w228_listen_bark"));
            _w228AutoOffers[l.Starter] = ao with { Done = !again, AskedMs = Environment.TickCount64, Rejoins = ao.Rejoins + (again ? 1 : 0) };
            if (again) { Interlocked.Increment(ref _w228ListenRejoins); Console.WriteLine($"W228-LISTEN conversation {l.Cid} of partner {l.Starter} was left by {(why == "own-talk" ? "a talk of this player's own at its start" : "a " + why)}, not by this player: joined again when it can be [time {ao.Rejoins + 1} of {Wo228Rules.ListenRejoinMax} at most]"); }
            else if (why is "fault" or "scene" or "silence" or "lost") Console.WriteLine($"W228-LISTEN conversation {l.Cid} of partner {l.Starter} was left by a {why} for the {ao.Rejoins + 1}th time: not joined again by itself (the player's own key still joins it)");
        }
        if (l.EnterMs == 0) return;
        long ms = Environment.TickCount64 - l.EnterMs;
        Interlocked.Increment(ref _w228Listens);
        Interlocked.Add(ref _w228ListenMsTotal, ms);
        Console.WriteLine(FormattableString.Invariant(
            $"W228-LISTEN conversation {l.Cid} of partner {l.Starter} over ({why}): listened {ms / 1000.0:F1} s, lines in={Interlocked.Read(ref l.LinesIn)} voiced={Interlocked.Read(ref l.Voiced)} not voiced={Interlocked.Read(ref l.VoiceRefused)}, decisions shown={Interlocked.Read(ref l.OptionsIn)}{(_w228Stretch ? " -- the host plays another character" : "")}"));
    }

    private async Task Wo228HoldTickAsync(long now)
    {
        // the maintainer's correction (mp_w228_listen): the partner's conversation this player listens to IS shown here -- no hold over it
        bool listens = W228On("w228_listen") && _w3cListen is { } wl && (wl.Listening || wl.Joining);
        bool content = listens || _w228Mine.Content(now) is not null || _w179Remote.Values.Any(r => r.CopyPlaying);
        bool starting = _w228Mine.Starting(now, Wo228Rules.StartingGraceMs) is not null;
        var hs = _w228Host.Running(now, k => k is 'I' or 'R');
        long blackFor = _w179Faded && _w179FadeOnAt > 0 ? now - _w179FadeOnAt : _w228Held && hs is not null ? long.MaxValue / 4 : 0;   // a hold keeps to its scene's end
        string? why = Wo228Rules.HoldWhy(W228On("w228_scene_follow"), _joinedWorld && !W179NotInWorld, _w228Stretch, content, starting, hs?.Name, blackFor);
        await Wo228HoldAsync(why, why is null ? (listens ? "this player listens to the partner's conversation" : content ? "a scene plays here" : starting ? "a scene starts here" : "the host's scene is over") : "");
    }

    private async Task Wo228HoldAsync(string? why, string offWhy)
    {
        long now = Environment.TickCount64;
        if (why is not null)
        {
            if (!_w228Held)
            {
                _w228Held = true; _w228HeldSince = now; _w228HoldWhy = why; _w228HoldToldMs = 0;
                _w228HostAtHold = _ghostLastPos.TryGetValue(Wo228HostId(), out var hp) ? (hp.X, hp.Y, hp.Z) : null;
                Interlocked.Increment(ref _w228Holds);
                _w228HoldLineSaid = false;
                Console.WriteLine($"W228-HOLD on: {why} and this game shows nothing of it -- the black is lifted, the input is held{(W228On("w228_listen") ? $"; no line for {Wo228Rules.HoldLineAfterMs / 1000} s" : $", the line \"{Wo228Rules.HoldLineOld}\" is on screen")}");
            }
            if (now - _w228HoldToldMs >= Wo228Rules.HoldRefreshMs)
            {
                _w228HoldToldMs = now;
                string hl = Wo228Rules.HoldLineAt(W228On("w228_listen"), now - _w228HeldSince);
                if (hl.Length > 0 && !_w228HoldLineSaid)
                {
                    _w228HoldLineSaid = true; Interlocked.Increment(ref _w228HoldLines);
                    Console.WriteLine(FormattableString.Invariant($"W228-HOLD line on screen after {(now - _w228HeldSince) / 1000.0:F1} s of nothing shown here: \"{hl}\""));
                }
                await ExecLuaAsync($"if KCD2MP_W228Hold then KCD2MP_W228Hold(true, \"{EscapeLua(hl)}\") end");
            }
            return;
        }
        if (!_w228Held) return;
        _w228Held = false;
        long held = now - _w228HeldSince;
        Interlocked.Add(ref _w228HoldMsTotal, held);
        Console.WriteLine(FormattableString.Invariant($"W228-HOLD off after {held / 1000.0:F1} s ({_w228HoldWhy}): {offWhy}"));
        await ExecLuaAsync("if KCD2MP_W228Hold then KCD2MP_W228Hold(false, \"\") end");
        var at0 = _w228HostAtHold;
        if (W228On("w228_scene_follow") && !_w228Stretch && at0 is { } a && _ghostLastPos.TryGetValue(Wo228HostId(), out var hp2)
            && Wo179Rules.Dist2D(a.X, a.Y, hp2.X, hp2.Y) > 10f) _ = Wo228PlaceAtHostAsync("the scene this player was held for moved the host");
    }

    /// <summary>The host's scene is over: where it moved the host and this player did not follow by his own copy, he is placed at the host.</summary>
    private async Task Wo228AfterHostSceneAsync(string name, char kind, (float X, float Y, float Z) hostAtPlay)
    {
        await Task.Delay(1500);   // this game's own copy ends and places its Henry first
        if (!W137Joiner || _w228Stretch || !_ghostLastPos.TryGetValue(Wo228HostId(), out var hp)) return;
        float moved = Wo179Rules.Dist2D(hostAtPlay.X, hostAtPlay.Y, hp.X, hp.Y);
        // WO-230 (runs p1e-walk1, p1f-walk2: the host walked into the scene's start, this player 85 m away): the host's "over" came 6 s
        // before his scene's own positioning moved him, so "moved 0 m" was read and this player was left where he stood -- 88 m from
        // the host through the conversation that followed. The host's place is watched for 8 s more; and after a cutscene this player
        // is put with the host whenever he stands elsewhere, whether or not the scene moved the host (one scene: both are where it
        // leaves the player).
        bool both = W230On("w230_scene_both") && kind == 'I';
        // WO-232 (p2-m08_h2): a Fader scene moved the host 101 m and his position came 7.3 s late (none is sent under the fader); read
        // 1.5 s after "over" it was still the old one -- "moved 0 m", this player was left 101 m away. Every kind waits for it (8 s).
        bool watch = both || W232On("w232_follow_wait");
        for (int i = 0; watch && i < 16 && moved <= 10f; i++)
        {
            await Task.Delay(500);
            if (!W137Joiner || _w228Stretch || !_ghostLastPos.TryGetValue(Wo228HostId(), out hp)) return;
            moved = Wo179Rules.Dist2D(hostAtPlay.X, hostAtPlay.Y, hp.X, hp.Y);
        }
        if (moved <= 10f && !both) return;
        if (W230On("w230_scene_both") && _w194Own is { Mod: false, PlayMs: > 0, Replayed: false } mine && mine.Name == name)
        {
            // WO-230 (run p1b-on1): the scene was this player's own step's and the host played it from where he stood; what moved the host
            // after it was the mod bringing him to this player. This player is not taken out of what his story started next.
            Interlocked.Increment(ref _w230FollowNotAsked);
            Console.WriteLine(FormattableString.Invariant($"W228-FOLLOW the host's {Wo228Rules.KindName(kind)} scene '{name}' was started by this player's own step: the host is brought to this player ({moved:F0} m), this player is not moved"));
            return;
        }
        for (int i = 0; i < 20 && _w228Mine.Content(Environment.TickCount64) is not null; i++) await Task.Delay(500);   // this game's copy still plays
        await Wo228PlaceAtHostAsync(moved > 10f ? FormattableString.Invariant($"the host's {Wo228Rules.KindName(kind)} scene '{name}' moved the host {moved:F0} m")
                                                : $"the host's {Wo228Rules.KindName(kind)} scene '{name}' is over");
    }

    private int _w228Placing;

    /// <summary>Item 3: this player beside the host's Henry (within 5 m), his clock the host's; then what is true is logged.</summary>
    /// <param name="quick">WO-233 (w233_join_first): the listen's placement at the offer -- back as soon as he stands beside the host (the
    /// clock and the look 3 s later are the scene follow's; the join is asked right after this).</param>
    /// <param name="at">WO-233 (w233_join_first): the host's place as the conversation's announce says it (the host's figure here may stand old).</param>
    private async Task Wo228PlaceAtHostAsync(string why, bool force = false, bool quick = false, (float X, float Y, float Z)? at = null)
    {
        if (Wo231KeepStill($"the scene follow ({why})")) return;   // WO-231 Phase 1 item 4
        if (Interlocked.CompareExchange(ref _w228Placing, 1, 0) != 0) return;
        try
        {
            byte hid = Wo228HostId();
            for (int i = 0; i < 30 && (W179NotInWorld || _w228Mine.Content(Environment.TickCount64) is not null); i++) await Task.Delay(500);
            (float X, float Y, float Z) hp;
            if (W137Joiner && at is { } a0) hp = a0;
            else if (W137Joiner && _ghostLastPos.TryGetValue(hid, out var g0)) hp = (g0.X, g0.Y, g0.Z);
            else { Console.WriteLine($"W228-FOLLOW not placed ({why}): the host's position is not known"); return; }
            float mx = _w179HavePos ? _w179X : _lastX, my = _w179HavePos ? _w179Y : _lastY, mz = _w179HavePos ? _w179Z : _lastZ;
            float d0 = (float)Math.Sqrt(Wo179Rules.Dist2D(mx, my, hp.X, hp.Y) * Wo179Rules.Dist2D(mx, my, hp.X, hp.Y) + (mz - hp.Z) * (mz - hp.Z));
            string placed = "already with the host";
            if (d0 > Wo228Rules.WithHostM || force && d0 > 2.5f)
            {
                placed = "NOT placed (the ground beside the host refused)";
                foreach (int waitMs in new[] { 0, 1500, 3000, 4000 })
                {
                    if (waitMs > 0) await Task.Delay(waitMs);
                    if (at is null) { if (!_ghostLastPos.TryGetValue(hid, out var g1)) break; hp = (g1.X, g1.Y, g1.Z); }
                    _w179OwnMoveMs = Environment.TickCount64;
                    Wo228NotePlaced();   // before the move too (WO-233, bench p2-rh2)
                    var pr = await W229PlaceAsync(hp.X, hp.Y, hp.Z, 1.5f, $"the scene follow ({why})");   // WO-229: where the body fits
                    if (pr is { Ok: true }) { placed = FormattableString.Invariant($"placed beside the host at ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1})"); Interlocked.Increment(ref _w228Placed); break; }
                }
                Volatile.Write(ref _w228PlacedMs, Environment.TickCount64);
            }
            if (quick) { Console.WriteLine(FormattableString.Invariant($"W228-FOLLOW {why}: this player was {d0:F1} m from the host -- {placed} (the listen's join is asked now)")); return; }
            string clock = await Wo228ClockToHostAsync();
            Console.WriteLine(FormattableString.Invariant($"W228-FOLLOW {why}: this player was {d0:F1} m from the host -- {placed}; {clock}"));
            await Task.Delay(3000);
            if (!_ghostLastPos.TryGetValue(hid, out var g2)) return;
            hp = (g2.X, g2.Y, g2.Z);
            mx = _w179HavePos ? _w179X : _lastX; my = _w179HavePos ? _w179Y : _lastY; mz = _w179HavePos ? _w179Z : _lastZ;
            double d1 = Math.Sqrt(Math.Pow(Wo179Rules.Dist2D(mx, my, hp.X, hp.Y), 2) + (mz - hp.Z) * (mz - hp.Z));
            // a scene's own clock set may land a second after its end (the prison: the night passes): read again, set again if it must
            string clock2 = await Wo228ClockToHostAsync();
            bool wrote = clock2.Contains(" -- set ", StringComparison.Ordinal);
            if (wrote) { Console.WriteLine($"W228-FOLLOW after ({why}): {clock2}"); await Task.Delay(500); }   // the host answers one ask in 300 ms
            string gap2 = wrote ? (await Wo228TrueClocksAsync() is { } c2 ? FormattableString.Invariant($"{(double)c2.Mine - c2.Host:+0;-0}") : "?")
                                : Wo228Rules.GapOf(clock2);
            Console.WriteLine(FormattableString.Invariant(
                $"W228-FOLLOW after ({why}): dist_to_host_m={d1:F1} within_5m={(d1 <= Wo228Rules.WithHostM ? 1 : 0)} clock_gap_game_s={gap2} held={(_w228Held ? 1 : 0)} black={(_w179Faded ? 1 : 0)} trespass_level={_w139TrespassLevel} this_player={_w137HostPlayer}"));
        }
        catch (Exception ex) { Console.WriteLine($"W228-FOLLOW placement failed: {ex.GetType().Name}: {ex.Message}"); }
        finally { Volatile.Write(ref _w228Placing, 0); }
    }

    private volatile bool _w228PutInside;

    /// <summary>A scene moves this player (the follow, the listen, a bring, the step beside the partner after his scene): noted BEFORE the move
    /// and again after it. Bench p2-rh2 (WO-233): the game's trespass edge came 1.1 s into the place call, before the old after-only note --
    /// reported, judged by the host's world, and a guard stopped him five minutes later for a scene's own placing.</summary>
    private void Wo228NotePlaced() => Volatile.Write(ref _w228PlacedMs, Environment.TickCount64);
    /// <summary>He has left the area (the trespass level fell): the next entry is judged as ever.</summary>
    private void Wo228TrespassLeft() => _w228PutInside = false;

    /// <summary>Item 5: is this joiner's trespass not reported now, and why (null = reported as ever).</summary>
    private string? Wo228TrespassExemptWhy()
    {
        long now = Environment.TickCount64;
        long placed = Volatile.Read(ref _w228PlacedMs);
        string? why = Wo228Rules.TrespassExempt(W228On("w228_trespass"), _w228Held, _w179Faded, placed < 0 ? -1 : now - placed, _w228Mine.Content(now) is not null, _w228PutInside,
                                                W236On("own_crime") && _w3cListen is { Listening: true });
        if (why is not null) Interlocked.Increment(ref _w228TrespassExempt);
        // a scene put him inside this area (placed, in his own copy of a scene, or black): his until he has left it
        if (why is not null && !why.StartsWith("held", StringComparison.Ordinal)) _w228PutInside = true;
        return why;
    }

    /// <summary>A load or the session's end.</summary>
    private void Wo228Reset(string why)
    {
        _w228FinishTried.Clear(); _w228WaitSaid.Clear();
        _w228PlayTried = ("", 0);
        if (why == "load")
        {
            // the load's own Interrupt / ReleaseScene lines close this game's scenes (one end each); what is still open 10 s later
            // had no such line and is closed here, so no scene of before the load counts as content after it
            long at = Environment.TickCount64;
            _ = Task.Run(async () =>
            {
                await Task.Delay(10_000);
                foreach (var kv in _w228Open.ToArray())
                    if (kv.Value < at && Wo228EndEdgeDue("?", kv.Key, "a load, no end line")) ApplyLocalCutsceneEdge(false, _w228Mine.Get(kv.Key, at) is { } r ? Wo228Rules.KindName(r.Kind) : "?", kv.Key);
                int n = _w228Mine.CloseBefore(at, Environment.TickCount64);
                if (n > 0) Console.WriteLine($"W228-CLOSE a load: {n} scene(s) of before it had no end line -- closed");
            });
        }
        else { _w228Host.Clear(); _w228Mine.Clear(); _w228Open.Clear(); _w228HostAtPlay.Clear(); _w228HostSpeaks = false; _w228Stretch = false; }
        if (_w228Held)
        {
            _w228Held = false;
            Console.WriteLine($"W228-HOLD off ({why})");
            _ = ExecLuaAsync("if KCD2MP_W228Hold then KCD2MP_W228Hold(false, \"\") end");
        }
    }

    // ================================================================ the bench's verbs (KCDMP_TEST_W228=1)

    private async Task Wo228TestAsync(string arg)
    {
        try
        {
            var p = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (p.Length > 0 ? p[0] : "")
            {
                case "pulse" or "pulsem" when p.Length == 3:   // one Set<Value> pulse on a quest State of this game (staging a quest step);
                {                                              // pulsem: a quest module's State too (WO-233: Bergov's streaming module)
                    var r = await _combat.Wo137ApplyAsync(0x22800001, p[1], p[2], benchModule: p[0] == "pulsem");
                    Console.WriteLine($"W228-TEST pulse {p[1]} {p[2]} -> {(r is { } x ? $"result={x.Result} old={(x.OldOk ? x.Old.ToString(CultureInfo.InvariantCulture) : "?")} new={(x.NewOk ? x.New.ToString(CultureInfo.InvariantCulture) : "?")} type={x.Type}" : "no answer")}");
                    break;
                }
                case "read" when p.Length == 2:   // a quest State's value (read only)
                {
                    var r = await _combat.Wo137ReadStatesAsync([p[1]]);
                    Console.WriteLine($"W228-TEST read {p[1]} -> {(r is { Count: 1 } ? (!r[0].Found ? "not found" : !r[0].Ok ? "unreadable" : r[0].Val.ToString(CultureInfo.InvariantCulture)) : "no answer")}");
                    break;
                }
                case "scene":
                {
                    var r = await _combat.Wo163Async(Protocol.Wo228Op, [Protocol.Wo228SubScene]);
                    Console.WriteLine($"W228-TEST scene {(r is { Ok: true } rr ? Encoding.ASCII.GetString(rr.Payload) : "no answer")}");
                    break;
                }
                case "state":
                {
                    long now = Environment.TickCount64;
                    var hs = _w228Host.Running(now);
                    Console.WriteLine($"W228-TEST state held={(_w228Held ? 1 : 0)} other_character={(_w228Stretch ? 1 : 0)} black={(_w179Faded ? 1 : 0)} content_here={_w228Mine.Content(now) ?? "-"} starting_here={_w228Mine.Starting(now, Wo228Rules.StartingGraceMs) ?? "-"} host_scene={(hs is { } h ? h.Name : "-")} open={string.Join(",", _w228Open.Keys)} w151={string.Join(",", _w151Scenes.Values.Select(s => s.Name + (s.EndAtMs > 0 ? ":ended" : ":open")))}");
                    Console.WriteLine(Wo228StatsLine());
                    break;
                }
                case "enqueue" when p.Length == 3:   // enqueue <handler path> <scene name>: a scene of any kind started through its quest's own handler (staging)
                {
                    var r = await _combat.Wo194StartAsync(p[1], p[2], true);
                    Console.WriteLine($"W228-TEST enqueue {p[2]} through {p[1]} -> {(r is { } x ? Wo194Rules.StartResultName(x.Result) + $" (state {x.State})" : "no answer")}");
                    break;
                }
                case "wake" when p.Length == 2:   // wake <node path>: every node of the path woken top down (the engine's own Wake; staging a hibernated quest part)
                {
                    var parts = p[1].Split('.');
                    for (int k = 3; k <= parts.Length; k++) await ExecLuaAsync($"KCD2MP_EmitEvent(\"w200_test\", \"wake {string.Join('.', parts[..k])}\")");
                    Console.WriteLine($"W228-TEST wake {p[1]} -> {parts.Length - 2} wake(s) asked (WO-200's research verb; needs KCDMP_TEST_W200)");
                    break;
                }
                case "place":
                    await Wo228PlaceAtHostAsync("the bench asked", force: true);
                    break;
                case "frag" when p.Length >= 3 && byte.TryParse(p[1], out byte fp):   // frag <peer> <fragment> [tags]: a fragment on that player's figure here ("-" stops)
                {
                    int? id = await _combat.Wo143OneShotAsync(Wo141Rules.AvatarName(fp), p[2] == "-" ? "" : p[2], p.Length > 3 ? p[3] : "", 0, 0);
                    Console.WriteLine($"W228-TEST frag figure {fp} '{p[2]}' tags='{(p.Length > 3 ? p[3] : "")}' -> request {id?.ToString(CultureInfo.InvariantCulture) ?? "no answer"}");
                    break;
                }
                default:
                    Console.WriteLine($"W228-TEST unknown: '{arg}' (pulse <path> <port> | read <path> | scene | state | place | enqueue <handler path> <scene> | wake <path> | frag <peer> <fragment> [tags])");
                    break;
            }
        }
        catch (Exception ex) { Console.WriteLine($"W228-TEST failed: {ex.GetType().Name}: {ex.Message}"); }
    }
}
