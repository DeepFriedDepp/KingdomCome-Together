// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-232 Phase 1 item 5: a duel's clinch in which neither player acts for 4 s is broken, the game's own way, by the HOST's game (the
// host decides); the leave word the host's DLL poll then says takes the joiner's game out of it (Wo197OnClinchInAsync -> Wo224OnClinchAsync's
// leave). Switch: w232_duel_clinch_idle. Research switch: KCDMP_TEST_W232_CLINCH_REFUSE=1 (the host's game will not mirror a joiner's own grab).
// Log tag: W232-CLINCH.
public partial class GameBridge
{
    private static readonly bool W232ClinchRefuseTest = Environment.GetEnvironmentVariable("KCDMP_TEST_W232_CLINCH_REFUSE") == "1";

    // times are Environment.TickCount64; 0 = no clinch held. The repeated "I am in it" enters (every second) are not actions.
    private long _w232ClinchSince, _w232ClinchLastAct, _w232LastStrike, _w232FirstRefusal, _w232AskBase, _w232IdleEndedAt;

    /// <summary>A duel clinch event of either player: "enter", "move" or "leave" (outbound = this player's own).</summary>
    private void Wo232ClinchEvent(byte phase, bool master, bool outbound)
    {
        long now = Environment.TickCount64;
        if (phase == Wo197Rules.ClinchEnter)
        {
            // an enter the host's own idle end has just undone, said again by the other game before it heard the leave, is not a new clinch
            if (Interlocked.Read(ref _w232ClinchSince) != 0 || now - Interlocked.Read(ref _w232IdleEndedAt) < 1500) return;
            Interlocked.Exchange(ref _w232ClinchSince, now); Interlocked.Exchange(ref _w232ClinchLastAct, 0); Interlocked.Exchange(ref _w232LastStrike, 0);
            Console.WriteLine($"W232-CLINCH start role={(master ? "master" : "slave")} t_ms={now}");
            // the joiner's own grab (the DLL let it through after the host's game started none): how long it asked for it
            long ask = Interlocked.Read(ref _w232AskBase);
            if (outbound && master && W137Joiner && ask != 0 && now - ask >= 2400)
                Console.WriteLine($"W232-CLINCH recover how=own-grab ms={now - ask} t_ms={now}");
        }
        else if (phase == Wo197Rules.ClinchMove) Wo232ClinchAct(false);
        else if (phase == Wo197Rules.ClinchLeave) Wo232ClinchLeave(Interlocked.Read(ref _w232LastStrike) != 0 && now - Interlocked.Read(ref _w232LastStrike) < 1500 ? "strike" : "other");
    }

    /// <summary>A player's action while a clinch holds (a clinch move, a sync attack, an attack) moves the idle clock.</summary>
    private void Wo232ClinchAct(bool strike)
    {
        if (Interlocked.Read(ref _w232ClinchSince) == 0) return;
        long now = Environment.TickCount64;
        Interlocked.Exchange(ref _w232ClinchLastAct, now);
        if (strike) Interlocked.Exchange(ref _w232LastStrike, now);
    }

    /// <summary>The clinch is over (leave, idle end, the duel's end); logs once per clinch. A push shows as "other" (no word of it here).</summary>
    private void Wo232ClinchLeave(string how)
    {
        long since = Interlocked.Exchange(ref _w232ClinchSince, 0);
        long now = Environment.TickCount64;
        Interlocked.Exchange(ref _w232AskBase, now);   // the joiner's own-grab clock: from the last clinch's end
        if (since == 0) return;
        Interlocked.Exchange(ref _w232ClinchLastAct, 0);
        Console.WriteLine($"W232-CLINCH leave how={how} held_ms={now - since} t_ms={now}");
    }

    /// <summary>The duel ends: a clinch it cut off is logged and the clocks reset (the 4 Hz tick starts the own-grab clock).</summary>
    private void Wo232DuelEdge(bool ended)
    {
        if (ended) Wo232ClinchLeave("duel-end");
        Interlocked.Exchange(ref _w232AskBase, 0);   // the next duel's tick sets it
    }

    /// <summary>The host's 4 Hz duel tick.</summary>
    private void Wo232ClinchTick(long now, byte partner)
    {
        long since = Interlocked.Read(ref _w232ClinchSince), last = Interlocked.Read(ref _w232ClinchLastAct);
        if (!W137Host || !W232DuelRules.ClinchIdle(since, last, now, W232DuelRules.ClinchIdleMs, W232On("w232_duel_clinch_idle"))) return;
        long idle = now - Math.Max(since, last);
        Interlocked.Exchange(ref _w232IdleEndedAt, now);
        Wo232ClinchLeave("idle");   // once: the state is cleared before the end is asked
        Console.WriteLine($"W232-CLINCH end=idle held_ms={now - since} idle_ms={idle} t_ms={now}");
        _ = Wo232ClinchEndAsync(partner);
    }

    private async Task Wo232ClinchEndAsync(byte partner)
    {
        try
        {
            if (!_ghostEntityIds.TryGetValue(partner.ToString(CultureInfo.InvariantCulture), out uint fe) || fe == 0) return;
            await _combat.Wo163Async(Protocol.Wo224OpClinchEnd, Wo224Pair(0, fe));
        }
        catch (Exception ex) { Console.WriteLine($"W232-CLINCH end failed: {ex.GetType().Name}"); }
    }

    /// <summary>Research switch: the host's game does not start the clinch a joiner's own grab asks for (the engine is not called).</summary>
    private bool Wo232RefuseMirror()
    {
        if (!W232ClinchRefuseTest || !W137Host) return false;
        long now = Environment.TickCount64;
        // p1f-rf: one line per session left the bench's later rounds blind; one line per refused grab, at most one a second
        long last = Interlocked.Read(ref _w232FirstRefusal);
        if (now - last >= 1000 && Interlocked.CompareExchange(ref _w232FirstRefusal, now, last) == last)
            Console.WriteLine($"W232-CLINCH refused (test) t_ms={now}");
        return true;
    }
}
