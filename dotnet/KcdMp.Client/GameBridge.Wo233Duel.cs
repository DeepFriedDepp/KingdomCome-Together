// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-233 Phase 3 (docs/WO-233-findings.md): duels that hold.
//   w233_duel_lock  -- the lock watch: when the game dropped this player's lock on the partner's figure, and when it was back. A break is
//                      stamped by what this game shows: its own log line ("... no weapon or no enemy", "Unlocking from opponent due to
//                      obstacles"), the weapon coming into the player's hand during the duel (a late draw), or the lock read gone. The DLL
//                      (op 251 cmd 7) puts the player back in combat and locked when his weapon is in hand. Log: W233-LOCK.
//   w233_duel_ease  -- at the end the picker's yes for the figure is withdrawn and both bodies' combat state read, then again 3 s later. Log: W233-EASE.
//   w233_duel_quiet -- the Lua rule (kdcmp.lua KCD2MP_W226DuelFrame); this file tells it when a blow went out or came in, and when the
//                      partner's game said its player is fighting (the duel word "act": nobody is fighting = neither player).
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using KcdMp.Wire;

namespace KcdMp.Client;

public sealed partial class GameBridge
{
    private readonly object _w233LockMx = new();
    private readonly Dictionary<string, long> _w233LockBreaks = new(StringComparer.Ordinal);   // kind -> when it was stamped (TickCount64)
    private bool _w233LockWas;
    private int _w233InHandWas = -1;
    private SemaphoreSlim _w233LockWake = new(0, 1);
    private long _w233LockBreaksN, _w233LockBacksN, _w233LockBackSlowN, _w233LockNotBackN, _w233EasesN, _w233ActOutN, _w233ActInN;
    private static readonly Regex Wo233InHandRe = new(@" in_hand=(-?\d+)", RegexOptions.CultureInvariant);

    /// <summary>Thresholds of the lock watch: fast reads while a break is open (but not for ever: a player who keeps his weapon away is not
    /// read ten times a second for the rest of the duel).</summary>
    internal const int W233LockFastMs = 100, W233LockSlowMs = 500, W233LockFastForMs = 10_000;

    private void Wo233DuelLockBegin()
    {
        lock (_w233LockMx) { _w233LockBreaks.Clear(); _w233LockWas = false; _w233InHandWas = -1; }
    }

    /// <summary>One read of op 7 (the DLL's answer text): stamps a break, or says the lock is back. Returns the wait before the next read (ms).</summary>
    private int Wo233DuelLockSeen(byte partner, string s)
    {
        if (!W233On("w233_duel_lock")) return W233LockSlowMs;
        bool locked = s.Contains($" my_opponent=kcd2mp_{partner.ToString(CultureInfo.InvariantCulture)} ", StringComparison.Ordinal) &&
                      s.Contains(" combat_mode=1 ", StringComparison.Ordinal);
        var m = Wo233InHandRe.Match(s);
        int inHand = m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int ih) ? ih : -1;
        // the DLL's down=1: this player lies knocked down -- no lock holds then; a break is measured from the get-up (bench p3-d1 g04:
        // the host's 3.6 s on the ground counted as a lock 5.1 s late)
        bool down = s.Contains(" down=1", StringComparison.Ordinal);
        long now = Environment.TickCount64;
        var backs = new List<(string Kind, long Ms)>();
        bool fast;
        lock (_w233LockMx)
        {
            if (inHand == 1 && _w233InHandWas == 0) Wo233StampLocked("late-draw", now);   // the weapon came into his hand during the duel
            if (inHand >= 0) _w233InHandWas = inHand;
            if (!locked && _w233LockWas) Wo233StampLocked(down ? "down" : "lock-lost", now);
            if (down)
            {
                if (_w233LockBreaks.Remove("lock-lost")) Wo233StampLocked("down", now);
                foreach (string k in _w233LockBreaks.Keys.ToList()) _w233LockBreaks[k] = now;
            }
            if (locked && _w233LockBreaks.Count > 0)
            {
                foreach (var kv in _w233LockBreaks) backs.Add((kv.Key, now - kv.Value));
                _w233LockBreaks.Clear();
            }
            _w233LockWas = locked;
            fast = _w233LockBreaks.Count > 0 && now - _w233LockBreaks.Values.Min() < W233LockFastForMs;
        }
        foreach (var (kind, ms) in backs)
        {
            Interlocked.Increment(ref _w233LockBacksN);
            if (ms > 1000) Interlocked.Increment(ref _w233LockBackSlowN);
            Wo226DuelLog($"W233-LOCK back after_ms={ms} break={kind}");
        }
        return fast ? W233LockFastMs : W233LockSlowMs;
    }

    private void Wo233StampLocked(string kind, long now)
    {
        if (_w233LockBreaks.ContainsKey(kind)) return;
        _w233LockBreaks[kind] = now;
        Interlocked.Increment(ref _w233LockBreaksN);
        Wo226DuelLog($"W233-LOCK lost break={kind}");
    }

    private async Task Wo233DuelLockWaitAsync(int ms)
    {
        try { await _w233LockWake.WaitAsync(ms); } catch (ObjectDisposedException) { await Task.Delay(ms); }
    }

    /// <summary>The duel is over: a break still open is said (never back).</summary>
    private void Wo233DuelLockEnd(uint id)
    {
        List<(string, long)> open;
        long now = Environment.TickCount64;
        lock (_w233LockMx) { open = _w233LockBreaks.Select(kv => (kv.Key, now - kv.Value)).ToList(); _w233LockBreaks.Clear(); }
        foreach (var (kind, ms) in open)
        {
            Interlocked.Increment(ref _w233LockNotBackN);
            Wo226DuelLog($"W233-LOCK not back at the duel's end id={id} break={kind} open_ms={ms}");
        }
    }

    /// <summary>The game's own unlock lines (this player's controller) while a duel runs: a break of that kind, and the watch reads at once.</summary>
    private void Wo233DuelOnEngineLine(string line)
    {
        if (_w226dPhase != W226DuelPhase.Running || !W233On("w233_duel_lock")) return;
        string? kind = Wo233Rules.DuelBreakKind(line);
        if (kind is null) return;
        lock (_w233LockMx) Wo233StampLocked(kind, Environment.TickCount64);
        try { if (_w233LockWake.CurrentCount == 0) _w233LockWake.Release(); } catch (SemaphoreFullException) { } catch (ObjectDisposedException) { }
    }

    /// <summary>op 251 cmd 7 with bit 0x10: the picker's yes for the figure withdrawn, and both bodies' combat state read; bit 0x20: the
    /// guard request the lock's restore set in this duel is withdrawn.</summary>
    private async Task Wo233DuelEaseAsync(uint id, byte[] figureName, string when, byte bits)
    {
        var b = new byte[2 + figureName.Length];
        b[0] = Protocol.Wo226DuelLock; b[1] = bits;
        figureName.CopyTo(b, 2);
        var r = await _combat.Wo163Async(Protocol.Wo226OpDuel, b);
        Interlocked.Increment(ref _w233EasesN);
        Wo226DuelLog($"W233-EASE id={id} {when}: {(r is { Ok: true } rr ? Encoding.ASCII.GetString(rr.Payload) : "no answer from the DLL")}");
    }

    /// <summary>The Lua's w233_duel_act: this player is in combat in the running duel <paramref name="arg"/> -- the partner's game is told,
    /// so its "nobody is fighting" clock starts again (bench p3-d1, duels g02/g03: the joiner stood out of combat while the host fought,
    /// and the joiner's game ended the duel "quiet" 30 s after its start).</summary>
    private void Wo233DuelActOut(string? arg)
    {
        if (!W233On("w233_duel_quiet")) return;
        uint id; byte partner;
        lock (_w226dLock)
        {
            if (_w226dPhase != W226DuelPhase.Running) return;
            id = _w226dId; partner = _w226dPartner;
        }
        if (uint.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out uint said) && said != id) return;
        if (Interlocked.Increment(ref _w233ActOutN) <= 5) Wo226DuelLog($"W233-ACT id={id} this player is fighting: the partner's game is told");
        _ = Wo226DuelSendAsync(partner, Wo226DuelWire.Act, id);
    }

    /// <summary>The partner's game said its player is fighting in this duel: this game's "nobody is fighting" clock starts again.</summary>
    private void Wo233DuelActIn(byte src, uint id)
    {
        lock (_w226dLock) { if (_w226dPhase != W226DuelPhase.Running || _w226dId != id || _w226dPartner != src) return; }
        if (Interlocked.Increment(ref _w233ActInN) <= 5) Wo226DuelLog($"W233-ACT id={id} the partner is fighting: the quiet clock starts again");
        Wo233DuelFought();
    }

    /// <summary>A duel blow went out or came in: the Lua's "nobody is fighting" clock starts again.</summary>
    private void Wo233DuelFought()
    {
        if (W233On("w233_duel_quiet")) _ = ExecLuaAsync("if KCD2MP_W233DuelBlow then KCD2MP_W233DuelBlow() end");
    }

    private string Wo233DuelStats() =>
        $" | duel_lock breaks={Interlocked.Read(ref _w233LockBreaksN)} backs={Interlocked.Read(ref _w233LockBacksN)} backs_over_1s={Interlocked.Read(ref _w233LockBackSlowN)} not_back={Interlocked.Read(ref _w233LockNotBackN)} eases={Interlocked.Read(ref _w233EasesN)} acts_out={Interlocked.Read(ref _w233ActOutN)} acts_in={Interlocked.Read(ref _w233ActInN)}";
}
