// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-231 (docs/WO-231-findings.md): whoever starts it leads it.
//
// Phase 1 (mp_w231_story_talk). The 0.66.6 field: the joiner's talk started the travels to Nebakov and back to Trosky; the story's next
// conversations (forced dialogues the travel's chain enqueues) ran on his game while the host was still in the travel's black, 106 m
// away, and in one case never brought at all. The rule (the maintainer's, 2026-12-13): the player whose step sets a story conversation
// off leads it -- his game runs it -- and the other is brought beside him and follows. Now:
//   the hold   (the DLL, wo200.cpp w231_hold) the talker's game keeps the forced dialogue's start back while this agent says the
//              partner is not beside him; it starts it on the engine's main thread when he is
//   the word   (here, 4 Hz) ready = the partner beside (5 m) and in the world, this game out of its own scene -- told to the DLL
//   the bring  a wait sends 'Y w x y z' on the scene bus; the partner, once out of his travel / fader / load, is placed beside the talker
//              (WO-229's placer); 5 s after the partner is free and still not beside, the start runs without him (counted)
//   the rest   nothing of the mod moves a player who is in a conversation or listens to one (the scene follow, WO-228's place-at-host)
// Log tags: W231-TALK, W231-CFG, MP-W231-STATS.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w231On = new(StringComparer.Ordinal);
    // the bench twin wins over a console "on"
    private bool W231On(string name) => (_w231On.TryGetValue(name, out bool v) ? v : W231Switch.Default(name)) && !W231Switch.TwinOff(name);

    private Task Wo231TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W231Cfg then KCD2MP_W231Cfg(\"{string.Join(',', W231Switch.Names.Select(n => n + "=" + (W231On(n) ? "on" : "off")))}\") end");

    private void Wo231OnConnect(CancellationToken ct) => _ = Wo231TellModAsync();

    private long _w231BringStale;
    private long _w231Waits, _w231StartedBeside, _w231GaveUp, _w231Brought, _w231BringRefused, _w231BringsAsked, _w231MovesSkipped, _w231FollowStale, _w231Arrests;
    private long _w231ReadyTold = -1, _w231ReadyToldMs;
    private long _w231WaitSinceMs, _w231PartnerFreeSinceMs, _w231WaitMaxMs;
    private string _w231WaitPath = "";
    private (float X, float Y, float Z, long AtMs, byte Src)? _w231BringTo;
    private int _w231Bringing;
    private bool _w231HostTravel;
    private long _w231HostTravelMs;

    private string Wo231StatsLine() =>
        $"MP-W231-STATS {string.Join(' ', W231Switch.Names.Select(n => $"{n}={(W231On(n) ? "on" : "off")}"))} | talk_waits={Interlocked.Read(ref _w231Waits)} started_beside={Interlocked.Read(ref _w231StartedBeside)} late_joins={Interlocked.Read(ref _w231GaveUp)} wait_max_ms={Interlocked.Read(ref _w231WaitMaxMs)} brought={Interlocked.Read(ref _w231Brought)} bring_stale={Interlocked.Read(ref _w231BringStale)} bring_refused={Interlocked.Read(ref _w231BringRefused)} brings_asked={Interlocked.Read(ref _w231BringsAsked)} moves_skipped_in_talk={Interlocked.Read(ref _w231MovesSkipped)} follows_stale={Interlocked.Read(ref _w231FollowStale)} arrests_seen={Interlocked.Read(ref _w231Arrests)} arrest_join_holds={Interlocked.Read(ref _w231ArrestHolds)} wait_resent={Interlocked.Read(ref _w231WaitResent)}{Wo231MoreStats()}{Wo231EntryStats()}{Wo231StepStats()}";

    /// <summary>The 4 Hz session tick: the switches to the script every 60 s, the stats every 30 s, the partner's word every tick.</summary>
    private void Wo231Tick(long n)
    {
        if (n % 240 == 131) _ = Wo231TellModAsync();
        if (n % 120 == 107 && (W137Host || W137Joiner)) Console.WriteLine(Wo231StatsLine());
        _ = Wo231TalkTickAsync(n);
        Wo231EntryTick(n);
        Wo231StepTick(n);
    }

    private void Wo231OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w231_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W231Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W231 cfg refused: '{arg}'"); return; }
                _w231On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W231 cfg {arg}");
                _ = Wo228PushNativeAsync();   // the DLL's bits ride in WO-228's word
                _ = Wo231TellModAsync();
                return;
            }
            case "w231_status":
                Console.WriteLine(Wo231StatsLine());
                _ = Wo231NativeStatusAsync();
                return;
        }
    }

    private async Task Wo231NativeStatusAsync()
    {
        var r = await _combat.Wo163Async(Protocol.Wo228Op, [W231Switch.Wo228SubTalk, (byte)(_w231ReadyTold == 0 ? 0 : 1)]);
        if (r is { Ok: true } rr) Console.WriteLine($"MP-W231-NATIVE {System.Text.Encoding.ASCII.GetString(rr.Payload)}");
    }

    // ---------------------------------------------------------------- Phase 1: the word, the bring

    private (float X, float Y, float Z) Wo231Me() => _w179HavePos ? (_w179X, _w179Y, _w179Z) : (_lastX, _lastY, _lastZ);

    /// <summary>A player in a conversation of his own here, or listening to his partner's.</summary>
    private bool Wo231InTalk()
    {
        bool d = LuaBusyFresh(out bool dialogue, out _) && dialogue;
        return d || _w3cListen is { Listening: true };
    }

    /// <summary>This game shows a scene of its own whose content has not ended (a travel, a fader, a card, a cutscene).</summary>
    private bool Wo231SelfInScene()
    {
        long now = Environment.TickCount64;
        foreach (var s in _w151Scenes.Values) if (s.EndAtMs == 0 && now - s.PlayAtMs < 10 * 60_000) return true;
        return false;
    }

    /// <summary>The partner (the host for a joiner; the joiners for the host): known, busy, how far.</summary>
    private (bool Known, bool Busy, float Dist, byte Id) Wo231Partner()
    {
        var me = Wo231Me();
        DateTime utc = DateTime.UtcNow;
        if (W137Joiner)
        {
            byte hid = Wo228HostId();
            if (!_ghostLastPos.TryGetValue(hid, out var hp) || (utc - hp.AtUtc).TotalMilliseconds > Wo231Rules.PosStaleMs) return (_joinedWorld, true, 9999f, hid);
            if (_w231HostTravel && Environment.TickCount64 - _w231HostTravelMs > 120_000) _w231HostTravel = false;   // a lost end
            bool busy = _w231HostTravel || _w228Host.Content(Environment.TickCount64) is not null;
            return (true, busy, Dist3(me, (hp.X, hp.Y, hp.Z)), hid);
        }
        if (W137Host)
        {
            bool any = false, busy = false; float worst = 0; byte id = 0;
            foreach (byte j in Wo134Peers())
            {
                any = true; id = j;
                bool has = _leashJoinerState.TryGetValue(j, out var st);
                bool b = !has || Wo231Rules.JoinerBusy(st.S.Flags);
                if (b && has && W232On("w232_scene_tail") && _w194Remote.TryGetValue(j, out var rs))
                {
                    long tnow = Environment.TickCount64;
                    if (rs.EndedMs > 0 && W232Switch.TailOnly(st.S.Flags, tnow - rs.EndedMs)) { b = false; W232NoteTail(j, rs.Name); }
                    else if (rs.EndedMs == 0 && rs.Name.Length > 0 && _w228Mine.Get(rs.Name, tnow) is { EndMs: > 0 } hr
                             && W232Switch.SameSceneBehind(st.S.Flags, true, tnow - hr.EndMs)) { b = false; W232NoteTail(j, rs.Name, behind: true); }
                }
                float d = _ghostLastPos.TryGetValue(j, out var gp) && (utc - gp.AtUtc).TotalMilliseconds <= Wo231Rules.PosStaleMs
                    ? Dist3(me, (gp.X, gp.Y, gp.Z)) : 9999f;
                busy |= b; worst = Math.Max(worst, d);
            }
            return (any, busy, worst, id);
        }
        return (false, false, 0f, 0);
    }

    private static float Dist3((float X, float Y, float Z) a, (float X, float Y, float Z) b) =>
        (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    private async Task Wo231TalkTickAsync(long n)
    {
        try
        {
            long now = Environment.TickCount64;
            if (!W231On("w231_story_talk") || !(W137Host || W137Joiner))
            {
                if (_w231ReadyTold != 1) await Wo231TellReadyAsync(1, "off or no session");
                return;
            }
            var p = Wo231Partner();
            bool selfBusy = Wo231SelfInScene();
            bool ready = Wo231Rules.Ready(p.Known, p.Busy, selfBusy, p.Dist)
                         || (W232On("w232_talk_near") && W232Switch.NearEnough(p.Known, p.Busy, selfBusy, p.Dist));   // WO-232: no wait for a free partner near
            // the talker's wait: the partner's free time, the give-up
            if (_w231WaitSinceMs > 0)
            {
                if (p.Busy || selfBusy) _w231PartnerFreeSinceMs = 0;
                else if (_w231PartnerFreeSinceMs == 0) _w231PartnerFreeSinceMs = now;
                if (ready)
                {
                    long kept = now - _w231WaitSinceMs;
                    InterlockedMax(ref _w231WaitMaxMs, kept);
                    Interlocked.Increment(ref _w231StartedBeside);
                    Console.WriteLine(FormattableString.Invariant($"W231-TALK the partner is beside this player ({p.Dist:F1} m): the story conversation '{_w231WaitPath}' starts ({kept / 1000.0:F1} s kept back)"));
                    _w231WaitSinceMs = 0;
                    _ = Wo179SendAsync(Wo231Rules.GoOp, W137Joiner ? Wo228HostId() : null);
                }
                else if (p.Known && !p.Busy && !selfBusy && _w231WaitResends < 3 && now - _w231WaitSentMs > 4000)
                {
                    // bench p1f-rm1: the wait was sent while the scene that follows the joiner's walk-in had not yet moved the host; the
                    // joiner was brought to that spot, the scene then put the host 84 m away, and the conversation after it started
                    // without the joiner. The partner is free and not beside: the talker's place now is sent again (3 times at most).
                    var me = Wo231Me();
                    _w231WaitResends++;
                    _w231WaitSentMs = now;
                    _w231PartnerFreeSinceMs = now;
                    Interlocked.Increment(ref _w231BringsAsked);
                    Interlocked.Increment(ref _w231WaitResent);
                    Console.WriteLine(FormattableString.Invariant($"W231-TALK the partner is free and {p.Dist:F1} m away: this player's place ({me.X:F1}, {me.Y:F1}, {me.Z:F1}) sent again (#{_w231WaitResends}) -- he is brought here"));
                    _ = Wo179SendAsync(Wo231Rules.WaitOp(me.X, me.Y, me.Z), W137Joiner ? Wo228HostId() : null);
                }
                else if (Wo231Rules.GiveUp(_w231WaitSinceMs, _w231PartnerFreeSinceMs, now))
                {
                    long kept = now - _w231WaitSinceMs;
                    InterlockedMax(ref _w231WaitMaxMs, kept);
                    Interlocked.Increment(ref _w231GaveUp);
                    Console.WriteLine(FormattableString.Invariant($"W231-TALK LATE JOIN: the partner was free {(now - _w231PartnerFreeSinceMs) / 1000.0:F1} s and is {p.Dist:F1} m away -- the story conversation '{_w231WaitPath}' starts without him ({kept / 1000.0:F1} s kept back); he listens from the line it has reached"));
                    _w231WaitSinceMs = 0;
                    await Wo231TellReadyAsync(2, "the partner could not be brought");
                    _ = Wo179SendAsync(Wo231Rules.GoOp, W137Joiner ? Wo228HostId() : null);
                }
            }
            int want = ready ? 1 : 0;
            if (want != _w231ReadyTold || now - _w231ReadyToldMs > 2000)
                await Wo231TellReadyAsync(want, ready ? "beside" : FormattableString.Invariant($"partner known={p.Known} busy={p.Busy} self_scene={selfBusy} dist={p.Dist:F1}"));
            // the partner's half: brought beside the talker once out of his own travel / fader / load
            if (_w231BringTo is { } bt) await Wo231BringTickAsync(bt, now, selfBusy);
        }
        catch (Exception ex) { Console.WriteLine($"MP-W231 tick failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private static void InterlockedMax(ref long slot, long v)
    {
        long cur;
        while (v > (cur = Interlocked.Read(ref slot)) && Interlocked.CompareExchange(ref slot, v, cur) != cur) { }
    }

    private async Task Wo231TellReadyAsync(int mode, string why)
    {
        long was = _w231ReadyTold;
        _w231ReadyToldMs = Environment.TickCount64;
        if (mode != 2) _w231ReadyTold = mode;
        var r = await _combat.Wo163Async(Protocol.Wo228Op, [W231Switch.Wo228SubTalk, (byte)mode]);
        if (mode == 2 || (was != mode && (W137Host || W137Joiner) && _w231WaitSinceMs > 0))
            Console.WriteLine($"W231-TALK told the DLL {(mode == 2 ? "run every waiting start now" : mode == 1 ? "the partner is beside" : "the partner is not beside")} ({why}){(r is { Ok: true } ? "" : " -- NO ANSWER from the DLL")}");
    }

    /// <summary>The DLL kept a story conversation's start back (event 7): ask the partner to come.</summary>
    private Task Wo231OnStoryWaitAsync(string port, string path)
    {
        // WO-232 Phase 4 item 1 (hf1): the joiner's own run of a step's out-port enqueues the step's conversation 18 ms after his replay
        // left, before the host's word on it. A replay of the same quest module still unanswered: the start waits for that word (up to
        // 2 s, off this event's thread). Refused as a step already taken in the host's world: the conversation is this game's leftover of
        // it -- it starts at once here and the host is not brought to it (hf1: he was brought 17.9 m into a talk he had had).
        if (W137Joiner && W231On("w231_step_once") && W232Switch.QuestModule(path) is { Length: > 0 } mod)
        {
            long now0 = W200Now();
            var pending = _w200Caps.Values.FirstOrDefault(c => c.Ack.Length == 0 && now0 - c.AtMs <= 5_000 && W232Switch.QuestModule(c.Path) == mod);
            if (pending is not null || W232Switch.LeftoverOfRefusedStep(path, _w232LeftoverPath, Environment.TickCount64 - Volatile.Read(ref _w232LeftoverAtMs)))
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        long t0 = Environment.TickCount64;
                        while (pending is not null && pending.Ack.Length == 0 && Environment.TickCount64 - t0 < 2_000) await Task.Delay(50);
                        await Task.Delay(30);
                        long la = Volatile.Read(ref _w232LeftoverAtMs);
                        if (la > 0 && W232Switch.LeftoverOfRefusedStep(path, _w232LeftoverPath, Environment.TickCount64 - la))
                        {
                            Interlocked.Increment(ref _w232LeftoverTalks);
                            Console.WriteLine(FormattableString.Invariant($"W232-STEP this player's conversation {path} :: {port} follows the step the host refused {(Environment.TickCount64 - la) / 1000.0:F1} s ago (taken in his world already) -- it starts at once here and the host is not brought to it"));
                            await Wo231TellReadyAsync(2, "a refused step's leftover");
                            return;
                        }
                        await Wo231StoryWaitCoreAsync(port, path);
                    }
                    catch (Exception ex) { Console.WriteLine($"W232-STEP the story start's wait failed: {ex.GetType().Name}: {ex.Message}"); }
                });
                return Task.CompletedTask;
            }
        }
        return Wo231StoryWaitCoreAsync(port, path);
    }

    private async Task Wo231StoryWaitCoreAsync(string port, string path)
    {
        // WO-232 (p2-m08_h3): the DLL kept a start back on its last word (told at most every 250 ms) while the partner was already free
        // and 0.5 m away: "waits for the partner", a bring asked, and the start 9 ms later. Ready now = it starts now, nothing is waited for.
        if (W232On("w232_talk_near") && (W137Host || W137Joiner))
        {
            var p0 = Wo231Partner();
            bool self0 = Wo231SelfInScene();
            long n0 = Environment.TickCount64;
            long ownEndAgo = _w228Mine.LastPlayed(n0, _ => true, 10_000) is { } ls && ls.Row.EndMs > 0 ? n0 - ls.Row.EndMs : -1;
            // WO-233 Phase 2: a conversation the joiner leads in the host's world waits until he is beside the host (not "near": the
            // 0.67.0 field had the two 9.9 m apart, and the people of the talk were then placed for one of them only)
            bool led233 = W137Host && Wo233LedPendingFor(path);
            if (Wo231Rules.Ready(p0.Known, p0.Busy, self0, p0.Dist) || (!led233 && (W232Switch.NearEnough(p0.Known, p0.Busy, self0, p0.Dist)
                || W232Switch.JustMovedByStory(p0.Known, p0.Busy, self0, ownEndAgo))))
            {
                Interlocked.Increment(ref _w232TalkAtOnce);
                Console.WriteLine(FormattableString.Invariant($"W232-TALK this player's story conversation {path} :: {port} starts at once -- the partner is free and {p0.Dist:F1} m away{(ownEndAgo >= 0 && ownEndAgo <= W232Switch.JustMovedMs && p0.Dist > W232Switch.NearM ? $" (read before the story moved this player {ownEndAgo / 1000.0:F1} s ago: the follow places him)" : "")} (he joins it as a listener)"));
                await Wo231TellReadyAsync(2, "the partner is free and near");   // run the start the DLL kept back now
                return;
            }
        }
        Interlocked.Increment(ref _w231Waits);
        long now = Environment.TickCount64;
        if (_w231WaitSinceMs == 0) { _w231WaitSinceMs = now; _w231PartnerFreeSinceMs = 0; _w231WaitResends = 0; }
        _w231WaitSentMs = now;
        _w231WaitPath = path.Length > 120 ? path[^120..] : path;
        var p = Wo231Partner();
        var me = Wo231Me();
        Console.WriteLine(FormattableString.Invariant($"W231-TALK this player's story conversation {path} :: {port} waits for the partner (known={p.Known} busy={p.Busy} {p.Dist:F1} m away) -- he is brought beside this player at ({me.X:F1}, {me.Y:F1}, {me.Z:F1})"));
        Interlocked.Increment(ref _w231BringsAsked);
        await Wo179SendAsync(Wo231Rules.WaitOp(me.X, me.Y, me.Z), W137Joiner ? Wo228HostId() : null);
    }

    /// <summary>WO-231 (w231_story_talk): the game's own arrest chat with this player began. A listener cannot answer it (his keys are the
    /// listen's) and the guard escalates the silence into a fight (the 0.66.6 field, 23:44:25; the bench, Trosky): the listen ends at once
    /// (KCD2MP_W231ArrestEnd) and he answers the guard himself.</summary>
    private void Wo231OnEngineLine(string line)
    {
        if (!line.StartsWith("New dialogue '", StringComparison.Ordinal) || !line.Contains(".arrestdialogue.straze__zatykaci_chat", StringComparison.Ordinal)
            || !line.Contains("Dude", StringComparison.Ordinal)) return;
        bool listening;
        lock (_w3cLock) listening = _w3cListen is { Listening: true };
        Interlocked.Increment(ref _w231Arrests);
        Console.WriteLine($"W231-ARREST the guard's arrest chat with this player began{(listening ? " while he listens: the listen ends, he answers the guard" : " (no listen)")}");
        if (listening && W231On("w231_story_talk")) _ = ExecLuaAsync("if KCD2MP_W231ArrestEnd then KCD2MP_W231ArrestEnd(\"the arrest chat\") end");
    }

    private long _w231WaitSentMs, _w231WaitResent;
    private int _w231WaitResends;
    private int _w231ArrestHeldCid = -1;
    private long _w231ArrestHolds;

    /// <summary>WO-231 (w231_story_talk): is the game's arrest of this player still going (a punishment line in the last 30 s, after an
    /// arrest chat with him began)? Then the mod does not listen in by itself: bench p1f-tj3 -- the listen the arrest had ended was
    /// followed 9 s later by the auto-join of the partner's next conversation while the guard still repeated his call; the guard's
    /// next step came 0.4 s into it and ended it "combat". The arrest is his to answer; the auto-join is asked again after it (WO-228's
    /// retry), and "Join conversation" by hand is never held.</summary>
    private bool Wo231ArrestPending(byte starter, int cid)
    {
        if (!W231On("w231_story_talk") || Interlocked.Read(ref _w231Arrests) == 0) return false;
        if (Environment.TickCount64 - Volatile.Read(ref _w183PunishDialogueMs) >= 30_000) return false;
        if (_w231ArrestHeldCid != cid)
        {
            _w231ArrestHeldCid = cid;
            Interlocked.Increment(ref _w231ArrestHolds);
            Console.WriteLine($"W231-ARREST conversation {cid} of partner {starter}: not joined by itself while the game's guard still deals with this player -- joined when he is done");
        }
        return true;
    }

    /// <summary>The scene bus's letter Y in.</summary>
    private void Wo231OnBus(byte src, string text)
    {
        Console.WriteLine($"WO179-BUS in from player {src}: '{text}'");
        if (text == Wo231Rules.GoOp) { _w231BringTo = null; return; }
        if (!Wo231Rules.TryParseWait(text, out float x, out float y, out float z)) { Interlocked.Increment(ref _w164Malformed); return; }
        if (!W231On("w231_story_talk")) { Console.WriteLine("W231-TALK the partner's story conversation waits for this player -- mp_w231_story_talk is off here: not brought"); return; }
        _w231BringTo = (x, y, z, Environment.TickCount64, src);
        Console.WriteLine(FormattableString.Invariant($"W231-TALK the partner's story conversation waits for this player at ({x:F1}, {y:F1}, {z:F1}) -- brought there when this game is out of its own travel, fader or load"));
    }

    private async Task Wo231BringTickAsync((float X, float Y, float Z, long AtMs, byte Src) bt, long now, bool selfBusy)
    {
        if (now - bt.AtMs > 60_000) { _w231BringTo = null; Console.WriteLine("W231-TALK the partner's wait is 60 s old: not brought any more"); return; }
        if (selfBusy || W179NotInWorld || _where is GameWhere.Loading or GameWhere.Menu) return;
        if (Interlocked.CompareExchange(ref _w231Bringing, 1, 0) != 0) return;
        try
        {
            // the talker where he stands now (his live position), else where his wait said
            var at = _ghostLastPos.TryGetValue(bt.Src, out var gp) && (DateTime.UtcNow - gp.AtUtc).TotalMilliseconds <= Wo231Rules.PosStaleMs
                ? (gp.X, gp.Y, gp.Z) : (bt.X, bt.Y, bt.Z);
            float d = Dist3(Wo231Me(), at);
            if (d <= Wo231Rules.BesideM - 1.5f) { _w231BringTo = null; Console.WriteLine(FormattableString.Invariant($"W231-TALK already beside the partner ({d:F1} m): not moved")); return; }
            // the 0.66.6 field: the listener arrived on his horse inside Trosky's walls, a guard's bark about riding there, then an arrest --
            // never placed beside a talk mounted (the leash's own dismount; the horse stays where it stood)
            LuaBusyFresh(out _, out bool mounted);
            if (mounted)
            {
                bool off = false;
                for (int i = 0; i < 6 && !off; i++)
                {
                    string r = await AskModAsync("KCD2MP_Wo114Dismount", 2000);
                    off = r.Contains("mounted=no");
                    if (!off) await Task.Delay(500);
                }
                Console.WriteLine($"W231-TALK dismounted before being brought to the partner's story conversation: {(off ? "yes" : "NO (not brought this tick)")}");
                if (!off) return;
                await Task.Delay(300);
            }
            _w179OwnMoveMs = Environment.TickCount64;
            Wo228NotePlaced();   // a scene's move: no trespass of his own (WO-233)
            // WO-233 (w233_join_first): bench p2-rr1 -- this placement's space test took 3 s; meanwhile the host said "go" and the led
            // conversation's own bring put this player beside the host; the stale spot (the host's place before the fade) won, 141 m off
            long began = Environment.TickCount64;
            string? Stale() => !W233On("w233_join_first") ? null
                : _w231BringTo is not { } cur || cur.AtMs != bt.AtMs ? "the partner's wait was ended or replaced while the spot was looked for"
                : Volatile.Read(ref _w233BringStartMs) >= began ? "the conversation this player leads brought him beside the host meanwhile" : null;
            var pr = await W229PlaceAsync(at.Item1, at.Item2, at.Item3, 1.5f, "the partner's story conversation (WO-231)", stale: Stale);
            Wo228NotePlaced();
            if (pr is null && Stale() is { } staleWhy)
            {
                Interlocked.Increment(ref _w231BringStale);
                if (_w231BringTo is { } still && still.AtMs == bt.AtMs) _w231BringTo = null;
                Console.WriteLine($"W231-TALK not brought to the partner's story conversation: {staleWhy}");
                return;
            }
            if (pr is { Ok: true })
            {
                Interlocked.Increment(ref _w231Brought);
                _w231BringTo = null;
                Console.WriteLine(FormattableString.Invariant($"W231-TALK brought beside the partner for his story conversation: {d:F1} m -> ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1})"));
            }
            else
            {
                Interlocked.Increment(ref _w231BringRefused);
                Console.WriteLine(FormattableString.Invariant($"W231-TALK NOT brought beside the partner ({d:F1} m): the ground there refused -- tried again next tick"));
            }
        }
        finally { Volatile.Write(ref _w231Bringing, 0); }
    }

    /// <summary>The joiner: the host's travel's start and end (WO-167's 's' and 'e').</summary>
    private void Wo231HostTravel(bool on)
    {
        _w231HostTravel = on;
        _w231HostTravelMs = Environment.TickCount64;
    }

    /// <summary>Item 4: nothing of the mod moves a player who is in a conversation or listens to one.</summary>
    private bool Wo231KeepStill(string what)
    {
        if (!W231On("w231_story_talk") || !Wo231InTalk()) return false;
        if (W236On("place"))
        {
            if (!Wo236Later(what)) return false;   // WO-236: a listener is moved; a talk of his own is waited for, the move is not dropped
            Interlocked.Increment(ref _w231MovesSkipped);
            return true;
        }
        Interlocked.Increment(ref _w231MovesSkipped);
        Console.WriteLine($"W231-TALK not moved: {what} -- this player is in a conversation or listens to one");
        return true;
    }

    /// <summary>Item 4: the host's scene's "over" came long after its content ended -- no follow (the board's row: its end's time).</summary>
    private bool Wo231FollowStale(string name, long now)
    {
        if (!W231On("w231_story_talk")) return false;
        if (_w228Host.Get(name, now) is not { } row || row.Stage != Wo228Rules.StageDone) return false;
        long endedMs = _w231HostEnded.TryGetValue(name, out long e) ? e : 0;
        if (endedMs == 0 || now - endedMs < Wo231Rules.FollowStaleMs) return false;
        Interlocked.Increment(ref _w231FollowStale);
        Console.WriteLine(FormattableString.Invariant($"W231-TALK no scene follow for the host's '{name}': its content ended {(now - endedMs) / 1000.0:F0} s before its \"over\" -- the players have gone on since"));
        return true;
    }

    private readonly ConcurrentDictionary<string, long> _w231HostEnded = new(StringComparer.Ordinal);

    /// <summary>The host's scene stages (WO-228's board feed): when each content ended.</summary>
    private void Wo231OnHostStage(char stage, string name, long now)
    {
        if (stage == Wo228Rules.StageEnded) _w231HostEnded[name] = now;
        else if (stage == Wo228Rules.StagePlays) _w231HostEnded.TryRemove(name, out _);
    }

    private string Wo231MoreStats() => $" {Wo231DiceStats()}";
}
