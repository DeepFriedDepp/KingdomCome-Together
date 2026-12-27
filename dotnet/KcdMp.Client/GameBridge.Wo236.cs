// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-236 (docs/WO-236-findings.md): the switches (mp_w236 <name> on|off), the healed pipe, a player's own arrest, one owner of the
// joiner's place. The rules are Wo236Rules. Log tags: W236-PIPE, W236-CRIME, W236-PLACE, MP-W236-STATS.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w236On = new(StringComparer.Ordinal);
    private bool W236On(string name) => (!_w236On.TryGetValue(name, out bool v) || v) && !Wo236Rules.TwinOff(name);

    private long _w236Heals, _w236HealedBodies, _w236ArrestLocal, _w236ArrestRefused, _w236PlaceWaits, _w236Placed, _w236PlaceDropped, _w236CamSplits;

    private Task Wo236TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W236Cfg then KCD2MP_W236Cfg(\"{string.Join(',', Wo236Rules.Names.Select(n => n + "=" + (W236On(n) ? "on" : "off")))}\") end");

    private void Wo236OnConnect() => _ = Wo236TellModAsync();

    private string Wo236StatsLine() => FormattableString.Invariant(
        $"MP-W236-STATS {string.Join(' ', Wo236Rules.Names.Select(n => $"{n}={(W236On(n) ? "on" : "off")}"))} | pipe_heals={_w236Heals} healed_bodies={_w236HealedBodies} cam_splits={_w236CamSplits} | arrest_steps_kept_here={_w236ArrestLocal} arrest_steps_refused={_w236ArrestRefused} | place_waits={_w236PlaceWaits} placed={_w236Placed} place_no_longer_needed={_w236PlaceDropped} | both_dead_loads={_w236BothDeadLoads}");

    /// <summary>The 4 Hz session tick.</summary>
    private void Wo236Tick(long n)
    {
        if (n % 240 == 171) _ = Wo236TellModAsync();
        if (n % 120 == 113 && (W137Host || W137Joiner)) Console.WriteLine(Wo236StatsLine());
        if (n % 4 == 3) Wo236PlaceTick();
    }

    private void Wo236OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w236_status": Console.WriteLine(Wo236StatsLine()); return;
            case "w236_fault" when Environment.GetEnvironmentVariable("KCDMP_TEST_W221") == "1" && arg == "arrest" && W137Joiner:
            {   // the bench only: the step the field's joiner sent when a guard arrested him, through the same checks as a real one
                const string path = "Barbora.open_world.nextnextgenpunishment.arrestdialogue.straze__zatykaci_dialog", port = "normalarrestentered";
                uint closure = 0x8000FE00u + (uint)(Environment.TickCount64 / 1000 % 250);
                bool kept = Wo236OwnArrest(path, port, "not replayed");
                if (!kept) _ = Wo137SendAsync(Protocol.QuestAskUp, Protocol.JoinTargetHost, Protocol.QuestAskOutPortReplay, closure, Wo200Rules.ReplayText(closure, closure & 0x7FFFFFFF, port, path));
                Console.WriteLine($"W236-FAULT arrest: {(kept ? "kept here" : "sent to the host")}");
                return;
            }
            case "w236_fault" when Environment.GetEnvironmentVariable("KCDMP_TEST_W221") == "1" && arg is "long" or "drop":   // the bench only
                _ = Task.Run(async () => Console.WriteLine($"W236-FAULT {arg}: {await _combat.BenchFaultAsync(arg)}, {_nativeBound.Count} bodies believed bound"));
                return;
            case "w236_cfg":
                if (!Wo236Rules.TryParseCfg(arg, out string k, out bool on)) { Console.WriteLine($"MP-W236 cfg refused: '{arg}'"); return; }
                _w236On[k] = on;
                Console.WriteLine($"MP-W236 cfg {arg}");
                _ = Wo236TellModAsync();
                return;
        }
    }

    // ---------------------------------------------------------------- pipe_heal

    private int _w236Generation, _w236LostBeats;

    /// <summary>
    /// Once a second, with the DLL's own count: a new connection of a running session, or a DLL that moves nobody while this agent believes
    /// in many -- every belief about bound bodies is dropped here and in the script, which binds each of them again on its next tick.
    /// </summary>
    private async Task Wo236CheckBindsAsync(int dllBound)
    {
        if (!W236On("pipe_heal")) return;
        int gen = _combat.Generation, before = _w236Generation;
        _w236Generation = gen;
        bool again = before != 0 && gen != before;
        bool lost = Wo236Rules.HealDue(dllBound, _nativeBound.Count, _w236LostBeats, out _w236LostBeats);
        if (!again && !lost) return;
        _w236LostBeats = 0;
        int had = _nativeBound.Count;
        _nativeBound.Clear();
        Interlocked.Increment(ref _w236Heals);
        Interlocked.Add(ref _w236HealedBodies, had);
        Console.WriteLine($"W236-PIPE {(again ? "the connection to the game was made again" : $"the game moves nobody while {had} bodies are believed bound")}: every body is bound again ({had}), the native switches are sent again");
        bool on = _nativeWriteOn, sc = _nativeSenderClock;
        await _combat.NpcConfigAsync(on, sc, default, _w154BindFar);
        await ExecLuaAsync("if KCD2MP_W236Rebind then KCD2MP_W236Rebind() end");
        if (again) await Wo200PushConfigAsync();
    }

    // ---------------------------------------------------------------- own_crime

    /// <summary>The joiner: a step of his own arrest, fine or jail -- it stays in his game (never replayed, never asked of the host).</summary>
    private bool Wo236OwnArrest(string path, string port, string what)
    {
        if (!W236On("own_crime") || !Wo236Rules.IsPunishmentPath(path)) return false;
        long k = Interlocked.Increment(ref _w236ArrestLocal);
        if (k <= 40 || k % 50 == 0) Console.WriteLine($"W236-CRIME joiner: {path} :: {port} stays in this player's game ({what}): his arrest is his own");
        return true;
    }

    /// <summary>The host: a partner's arrest step (a partner whose switch is off, an older one) is not run in this world.</summary>
    private bool Wo236RefuseArrest(byte src, uint tok, uint closure, string path, string port)
    {
        if (!W236On("own_crime") || !Wo236Rules.IsPunishmentPath(path)) return false;
        Interlocked.Increment(ref _w236ArrestRefused);
        Console.WriteLine($"W236-CRIME host: ghost {src}'s arrest step {path} :: {port} is not run in this world (own_crime)");
        _ = Wo137SendAsync(Protocol.QuestHostUp, src, Protocol.QuestHostReplayAck, tok, Wo200Rules.AckText(closure, Wo236Rules.OwnCrimeVerdict, -1, path));
        return true;
    }

    // ---------------------------------------------------------------- place: one owner of "beside the host"

    private readonly object _w236PlaceLock = new();
    private (string Why, long AtMs)? _w236Want;
    private int _w236FarTicks, _w236Placing;
    private long _w236PlacedMs;
    private string _w236WaitSaid = "";

    /// <summary>This player listens to the host's conversation (his own talk is not that: he is never pulled out of it).</summary>
    private bool Wo236ListensToHost() => W137Joiner && _w3cListen is { Listening: true } l && l.Starter == Wo228HostId();

    /// <summary>
    /// A path wants this player beside the host while he talks or listens. With this switch: a listener may be moved (the picture is the
    /// host's camera, not his body), a talk of his own is waited for -- the wish is kept, not dropped. True = not now.
    /// </summary>
    private bool Wo236Later(string why)
    {
        bool own = LuaBusyFresh(out bool dialogue, out _) && dialogue;
        if (!own && Wo236ListensToHost()) return false;
        lock (_w236PlaceLock) _w236Want = (why, Environment.TickCount64);
        Console.WriteLine($"W236-PLACE waits: {why} -- this player is in a conversation of his own; he is brought when it is over, if he still stands far off");
        return true;
    }

    /// <summary>Once a second on the joiner: where should he be, may he be moved now, move.</summary>
    private void Wo236PlaceTick()
    {
        if (!W137Joiner || !W236On("place") || Volatile.Read(ref _w236Placing) != 0) return;
        long now = Environment.TickCount64;
        (string Why, long AtMs)? want;
        lock (_w236PlaceLock) want = _w236Want;
        bool listening = Wo236ListensToHost();
        if (want is null && !listening) { _w236FarTicks = 0; return; }
        if (!_ghostLastPos.TryGetValue(Wo228HostId(), out var hp) || W179NotInWorld) return;
        float mx = _w179HavePos ? _w179X : _lastX, my = _w179HavePos ? _w179Y : _lastY;
        float d = Wo179Rules.Dist2D(mx, my, hp.X, hp.Y);
        _w236FarTicks = d > Wo236Rules.FarM ? _w236FarTicks + 1 : 0;
        LuaBusyFresh(out bool talk, out bool mounted);
        string? blocked = talk && !listening ? "in a conversation of his own" : mounted ? "on a horse"
            : _w228Mine.Content(now) is { } c ? $"his own scene plays ({c})" : Wo231SelfInScene() ? "his own scene runs"
            : Volatile.Read(ref _w228Placing) != 0 ? "being placed" : null;
        long last = Volatile.Read(ref _w236PlacedMs);
        var act = Wo236Rules.Decide(listening, want is { } w ? now - w.AtMs : -1, d, _w236FarTicks, blocked, last == 0 ? -1 : now - last);
        switch (act)
        {
            case Wo236Rules.PlaceAct.Drop:
                lock (_w236PlaceLock) if (_w236Want == want) _w236Want = null;
                Interlocked.Increment(ref _w236PlaceDropped);
                Console.WriteLine(FormattableString.Invariant($"W236-PLACE no longer needed: {want?.Why} ({d:F1} m from the host)"));
                return;
            case Wo236Rules.PlaceAct.Wait:
                Interlocked.Increment(ref _w236PlaceWaits);
                if (blocked is not null && blocked != _w236WaitSaid)
                {
                    _w236WaitSaid = blocked;
                    Console.WriteLine(FormattableString.Invariant($"W236-PLACE {d:F0} m from the host and not moved yet: {blocked}"));
                }
                return;
            case Wo236Rules.PlaceAct.Place:
                break;
            default:
                return;
        }
        string why = want?.Why ?? "this player listens to the host's conversation from far away";
        lock (_w236PlaceLock) if (_w236Want == want) _w236Want = null;
        _w236WaitSaid = "";
        Volatile.Write(ref _w236PlacedMs, now);
        Volatile.Write(ref _w236Placing, 1);
        _ = Task.Run(async () =>
        {
            try
            {
                await Wo228PlaceAtHostAsync(why, force: true, quick: true);
                await Task.Delay(1000);   // the 10 Hz read of the new place
                if (!_ghostLastPos.TryGetValue(Wo228HostId(), out var h2) || !_w179HavePos) return;
                float after = Wo179Rules.Dist2D(_w179X, _w179Y, h2.X, h2.Y);
                Interlocked.Increment(ref _w236Placed);
                Console.WriteLine(FormattableString.Invariant($"W236-PLACE {why}: {d:F0} m -> {after:F1} m from the host, read a second later{(listening ? " (he listens on)" : "")}"));
            }
            catch (Exception ex) { Console.WriteLine($"W236-PLACE failed: {ex.GetType().Name}: {ex.Message}"); }
            finally { Volatile.Write(ref _w236Placing, 0); }
        });
    }

    // ---------------------------------------------------------------- both dead: the host's last save (the maintainer's rule)

    private readonly ConcurrentDictionary<byte, long> _w236PeerDownMs = new();   // when each partner went down (the edge, not the flag: a flag can outlive him)
    private long _w236DownMs = -1, _w236BothDeadMs = -1, _w236BothDeadLoads;
    private volatile string? _w236BothDeadSave;                                  // the save to load, read at the moment both were dead

    /// <summary>Either machine: this player went down or is up again.</summary>
    private void Wo236OnLocalDowned(bool on)
    {
        Volatile.Write(ref _w236DownMs, on ? Environment.TickCount64 : -1);
        if (!on) return;
        _w236BothDeadSave = null;   // a new death: an older one's load was never made and is not made now
        Wo236BothDeadCheck();
    }

    private void Wo236OnPeerDown(byte ghost)
    {
        _w236PeerDownMs[ghost] = Environment.TickCount64;
        Wo236BothDeadCheck();
    }

    /// <summary>A partner is gone, or the relay is: what he last said of himself is no news of whoever comes next under that number.</summary>
    private void Wo236ForgetPeer(byte? id)
    {
        if (id is byte p) { _w132PeerFlags.TryRemove(p, out _); _w236PeerDownMs.TryRemove(p, out _); }
        else { _w132PeerFlags.Clear(); _w236PeerDownMs.Clear(); }
    }

    /// <summary>Host, at either player's death: both down at the same moment is noted here, with the last save of that moment; the load is
    /// made when this player's own death is over (the mod's black, the grave), so nothing of it runs on in the loaded world.</summary>
    private void Wo236BothDeadCheck()
    {
        if (!W137Host || _w236BothDeadSave is not null || !W236On("both_dead")) return;
        long now = Environment.TickCount64;
        // a partner in his own world, or not in this one yet, neither dies with the host nor keeps him from it
        var partners = LivePartners().Where(p => !_leashJoinerState.TryGetValue(p, out var l) || Wo236Rules.InHostsWorld(l.S.Flags)).Select(p =>
            _w132PeerFlags.TryGetValue(p, out byte f) && Wo236Rules.JustDown(now, _w236PeerDownMs.TryGetValue(p, out long at) ? at : -1)
                ? Wo155Rules.BodyOf((f & Protocol.PlayerStateFlagUnconscious) != 0, (f & Protocol.PlayerStateFlagKnockedDown) != 0) : Wo155Rules.Body.Up).ToList();
        if (!Wo236Rules.BothDead(true, _localDowned && Wo236Rules.JustDown(now, Volatile.Read(ref _w236DownMs)), _localDownedKind, partners)) return;
        string? rel = null;
        if (BranchNewestFirst(1) is [var head]) lock (_branchGate) rel = BranchMap().TryGetValue(head, out var n) ? n.Name : null;
        Volatile.Write(ref _w236BothDeadMs, now);
        _w236BothDeadSave = rel;
        Console.WriteLine(rel is null ? "W236-WIPE both players are dead, and no save of this world is known here: each player wakes by himself, as before"
                                      : $"W236-WIPE both players are dead: the host's last save ({rel}) is loaded when this death is over");
    }

    /// <summary>Host, his death is over. True: the last save of this world is being loaded, and the joiner follows as after any load of the host's.</summary>
    private async Task<bool> Wo236BothDeadLoadAsync(byte reason)
    {
        string? rel = _w236BothDeadSave;
        _w236BothDeadSave = null;
        if (rel is null || !W137Host || !Wo236Rules.LoadDue(reason, Environment.TickCount64 - Volatile.Read(ref _w236BothDeadMs))) return false;
        if (WorldSaved.ParsePath(rel.Replace('/', Path.DirectorySeparatorChar)) is not { } id || (_savesDir ?? ResolveSavesDir()) is not string root
            || !File.Exists(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar))))
        {
            Console.WriteLine($"W236-WIPE the save {rel} is not there any more: each player wakes by himself, as before");
            return false;
        }
        if (!await Wo177WaitQuietAsync("both-dead")) { Console.WriteLine("W236-WIPE a fight never ended: not loaded"); return false; }
        await ExecLuaAsync("if KCD2MP_ShowInteractionMsg then KCD2MP_ShowInteractionMsg(\"You both died. Your last save is loaded.\") end");
        Interlocked.Increment(ref _w236BothDeadLoads);
        Console.WriteLine($"W236-WIPE loading {rel}");
        await ExecLuaAsync($"if KCD2MP_Wo124LoadGame then KCD2MP_Wo124LoadGame({id.Playline}, \"{Path.GetFileNameWithoutExtension(rel)}\", \"both-dead\") end");
        return true;
    }
}
