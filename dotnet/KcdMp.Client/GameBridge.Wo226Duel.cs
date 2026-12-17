// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-226 Phase 3 (docs/WO-226-findings.md): a duel between the two players -- the agent's half (mp_w226_pduel, on).
//
// The host decides: a duel runs from the host's "go" to the host's "end". Either player asks (the mod file checked that he may: on
// foot, his partner's figure within 4 m in front of him, no fight, conversation or scene, not wanted); the partner's game shows the
// prompt the sleep vote uses (15 s, no answer = no). While a duel runs
//   * the pair's blows count whatever friendly fire is set to (outside it friendly fire is as set);
//   * each player's floor is a knockout where he stands (respawn.cpp: nobody dies in a duel), and it is his OWN game that says he
//     went down or yielded -- so both screens name the same loser;
//   * it ends on a knockout or a yield (a loser), or is called off with no loser: the two more than 30 m apart, either in a real
//     fight, a scene or a conversation, a load, the link gone, the host's switch turned off;
//   * afterwards both get back the health and stamina they had when it began, the duel's bleeding and injuries are cured.
// Messages: the WO-203 side channel, kind W203PlayerDuel (Wo226DuelWire). Nothing here reads a key: the challenge is the game's own
// interaction on the partner's figure, a mod menu action or the console; the answer is the mod's own prompt actions or the console.
//   W226-PDUEL ask|asked|answer|start|end ... t_ms=<this PC's tick count>      MP-W226-STATS ... pduel=...
public partial class GameBridge
{
    private enum W226DuelPhase { Idle, AskedOut, AskedIn, AwaitGo, Running }

    private readonly object _w226dLock = new();
    private W226DuelPhase _w226dPhase = W226DuelPhase.Idle;
    private uint _w226dId;
    private byte _w226dPartner;
    private long _w226dAt, _w226dYesAt, _w226dStartAt, _w226dEndAskedAt;
    private bool? _w226dHostOn;        // a joiner: the host's setting as last heard
    private bool _w226dCfgSent, _w226dCfgSentValue;
    private long _w226dAsks, _w226dAsked, _w226dYes, _w226dNo, _w226dStarts, _w226dEnds, _w226dKnockouts, _w226dYields, _w226dCancels, _w226dRefused;

    private const int W226DuelGoWaitMs = 4000, W226DuelEndWaitMs = 4000;

    /// <summary>The session's setting: the host's switch (a joiner: the host's as last heard, and his own build's).</summary>
    private bool Wo226DuelOn() => W226On("w226_pduel") && (W137Host || (_w226dHostOn ?? true));

    /// <summary>A duel with this ghost runs: the pair's blows count whatever friendly fire is set to.</summary>
    private bool Wo226DuelPvpOpen(byte ghost) => _w226dPhase == W226DuelPhase.Running && _w226dPartner == ghost;

    private bool Wo226DuelRunning => _w226dPhase == W226DuelPhase.Running;

    /// <summary>The peace after a duel (bench c24: the winner's swing in flight landed on the loser 14 s after the knockout as an ordinary
    /// friendly-fire hit, 18 health): for this long after a duel between them ends, a blow of this player on that partner's figure is not
    /// passed on -- the loser gets up, and both keep the health they were given back.</summary>
    public const int Wo226DuelPeaceMs = 10_000;
    private long _w226dEndedAt = long.MinValue / 2;
    private byte _w226dEndedWith;
    private int _w226dPeaceDrops;
    private bool Wo226DuelPeace(byte ghost) =>
        ghost == _w226dEndedWith && Environment.TickCount64 - Interlocked.Read(ref _w226dEndedAt) < Wo226DuelPeaceMs && W226On("w226_pduel");

    private byte Wo226DuelTarget(byte partner) => W137Host ? partner : Protocol.JoinTargetHost;

    private Task Wo226DuelSendAsync(byte partner, string verb, uint id, string a = "", string b = "") =>
        Wo203SendSideAsync(Wo226DuelTarget(partner), Protocol.W203PlayerDuel, Wo226DuelWire.Text(verb, id, a, b));

    private static string W226dLua(string fn, string args) => $"if {fn} then {fn}({args}) end";

    private void Wo226DuelLog(string what) => Console.WriteLine($"W226-PDUEL {what} t_ms={Environment.TickCount64}");

    // ---------------------------------------------------------------- the mod file's events

    private void Wo226DuelOnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w226_dloc":   // the game has the challenge's text (the load is asked again until it says so)
                if (!_w226dLocOk) { _w226dLocOk = true; Wo226DuelLog($"the challenge's text is loaded in the game (asked {_w226dLocAsks} time(s))"); }
                return;
            case "w226_dask":
                if (byte.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out byte ghost)) Wo226DuelAsk(ghost);
                else Wo226DuelLog($"ask refused: '{arg}'");
                return;
            case "w226_danswer":
            {
                var p = (arg ?? "").Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2 || !uint.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint id) || p[1] is not ("yes" or "no"))
                { Wo226DuelLog($"answer refused: '{arg}'"); return; }
                Wo226DuelAnswer(id, p[1] == "yes", p.Length > 2 ? p[2] : "");
                return;
            }
            case "w226_dyield": Wo226DuelLocalEnd(Wo226DuelWire.Yielded); return;
            case "w226_dstop":
                if (arg is string r && Wo226DuelWire.Reasons.Contains(r) && !Wo226DuelWire.HasLoser(r)) Wo226DuelLocalEnd(r);
                else Wo226DuelLog($"stop refused: '{arg}'");
                return;
        }
    }

    private void Wo226DuelAsk(byte ghost)
    {
        string? refuse = null;
        uint id = 0;
        lock (_w226dLock)
        {
            if (!(W137Host || W137Joiner)) refuse = "You are not in a shared world.";
            else if (!Wo226DuelOn()) refuse = "Duels between players are turned off by the host.";
            else if (_w226dPhase != W226DuelPhase.Idle) refuse = "A duel is already asked for or running.";
            else
            {
                // below 2^23: the id goes through the mod file and back, and the game's Lua numbers are single precision (the first bench
                // duel: 1836405225 came back as 1836405248 and the answer was dropped)
                id = _w226dId = (uint)Random.Shared.Next(1, 1 << 23);
                _w226dPartner = ghost; _w226dPhase = W226DuelPhase.AskedOut; _w226dAt = Environment.TickCount64;
            }
        }
        if (refuse is not null)
        {
            Interlocked.Increment(ref _w226dRefused);
            Wo226DuelLog($"ask refused: {refuse}");
            _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelNote", $"\"{EscapeLua(refuse)}\""));
            return;
        }
        Interlocked.Increment(ref _w226dAsks);
        Wo226DuelLog($"ask id={id} partner={ghost} role={(W137Host ? "host" : "joiner")}");
        _ = Wo226DuelSendAsync(ghost, Wo226DuelWire.Ask, id, ghost.ToString(CultureInfo.InvariantCulture));
        _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelWaiting", $"{id}, {Wo226DuelWire.AnswerSeconds}"));
    }

    private void Wo226DuelAnswer(uint id, bool yes, string why)
    {
        byte partner; bool host = W137Host;
        lock (_w226dLock)
        {
            if (_w226dPhase != W226DuelPhase.AskedIn || _w226dId != id) { Wo226DuelLog($"answer for id={id} came when none was asked (phase {_w226dPhase})"); return; }
            partner = _w226dPartner;
            if (!yes) _w226dPhase = W226DuelPhase.Idle;
            else { _w226dYesAt = Environment.TickCount64; _w226dPhase = host ? W226DuelPhase.Running : W226DuelPhase.AwaitGo; _w226dAt = _w226dYesAt; }
        }
        Wo226DuelLog($"answer id={id} {(yes ? "yes" : "no")}{(why.Length > 0 ? " why=" + why : "")}");
        if (!yes)
        {
            Interlocked.Increment(ref _w226dNo);
            _ = Wo226DuelSendAsync(partner, Wo226DuelWire.Answer, id, "0", Wo226DuelClean(why));
            return;
        }
        Interlocked.Increment(ref _w226dYes);
        if (host) { _ = Wo226DuelSendAsync(partner, Wo226DuelWire.Go, id); _ = Wo226DuelRunAsync(id, partner); }
        else _ = Wo226DuelSendAsync(partner, Wo226DuelWire.Answer, id, "1");
    }

    private static string Wo226DuelClean(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s) if (sb.Length < 60 && (char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_')) sb.Append(c);
        return sb.ToString();
    }

    // ---------------------------------------------------------------- the partner's messages

    private void Wo226DuelOnFrame(byte src, LootMsg m)
    {
        if (!Wo226DuelWire.TryParse(m.Text, out var d)) { Wo226DuelLog($"a malformed message from {src}"); return; }
        switch (d.Verb)
        {
            case Wo226DuelWire.Cfg:
                if (W137Host) return;
                _w226dHostOn = d.A == "1";
                _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelHost", (_w226dHostOn == true ? "true" : "false") + (d.B is "0" or "1" && W226On("w226_kill") ? (d.B == "1" ? ", true" : ", false") : "")));
                if (d.B is "0" or "1") Wo226HostLocalFights(d.B == "1");
                return;
            case Wo226DuelWire.Ask:
            {
                string? no = null;
                lock (_w226dLock)
                {
                    if (W137Host && d.A != _myGhostId.ToString(CultureInfo.InvariantCulture)) no = "other";   // two joiners' duel: not built
                    else if (!Wo226DuelOn()) no = Wo226DuelWire.Off;
                    else if (_w226dPhase != W226DuelPhase.Idle) no = "busy";
                    else { _w226dId = d.Id; _w226dPartner = src; _w226dPhase = W226DuelPhase.AskedIn; _w226dAt = Environment.TickCount64; }
                }
                if (no is not null) { Interlocked.Increment(ref _w226dRefused); Wo226DuelLog($"asked id={d.Id} by={src} refused={no}"); _ = Wo226DuelSendAsync(src, Wo226DuelWire.Answer, d.Id, "0", no); return; }
                Interlocked.Increment(ref _w226dAsked);
                Wo226DuelLog($"asked id={d.Id} by={src}");
                _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelAsked", $"{d.Id}, {src}, {Wo226DuelWire.AnswerSeconds}"));
                return;
            }
            case Wo226DuelWire.Answer:
            {
                bool yes = d.A == "1", go = false;
                lock (_w226dLock)
                {
                    if (_w226dPhase != W226DuelPhase.AskedOut || _w226dId != d.Id) return;
                    if (yes && W137Host) { _w226dPhase = W226DuelPhase.Running; _w226dYesAt = Environment.TickCount64; go = true; }
                    else if (!yes) _w226dPhase = W226DuelPhase.Idle;
                }
                Wo226DuelLog($"answered id={d.Id} by={src} {(yes ? "yes" : "no")}{(d.B.Length > 0 ? " why=" + d.B : "")}");
                if (go) { _ = Wo226DuelSendAsync(src, Wo226DuelWire.Go, d.Id); _ = Wo226DuelRunAsync(d.Id, src); }
                else if (!yes) _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelIdle", $"{d.Id}, \"{EscapeLua(d.B.Length > 0 ? d.B : "no")}\""));
                return;
            }
            case Wo226DuelWire.Go:
            {
                if (W137Host) return;
                lock (_w226dLock)
                {
                    if (_w226dId != d.Id || _w226dPhase is not (W226DuelPhase.AskedOut or W226DuelPhase.AwaitGo)) return;
                    if (_w226dPhase == W226DuelPhase.AskedOut) _w226dYesAt = Environment.TickCount64;
                    _w226dPhase = W226DuelPhase.Running; _w226dPartner = src;
                }
                _ = Wo226DuelRunAsync(d.Id, src);
                return;
            }
            case Wo226DuelWire.Down: case Wo226DuelWire.Yield: case Wo226DuelWire.Stop:
            {
                if (!W137Host) return;
                lock (_w226dLock) { if (_w226dPhase != W226DuelPhase.Running || _w226dId != d.Id || _w226dPartner != src) return; }
                string reason = d.Verb == Wo226DuelWire.Down ? Wo226DuelWire.Knockout : d.Verb == Wo226DuelWire.Yield ? Wo226DuelWire.Yielded
                              : Wo226DuelWire.Reasons.Contains(d.A) && !Wo226DuelWire.HasLoser(d.A) ? d.A : Wo226DuelWire.Link;
                Wo226DuelHostEnd(reason, Wo226DuelWire.HasLoser(reason) ? src : Wo226DuelWire.NoLoser);
                return;
            }
            case Wo226DuelWire.End:
            {
                if (W137Host) return;
                lock (_w226dLock) { if (_w226dId != d.Id || _w226dPhase == W226DuelPhase.Idle) return; }
                byte loser = byte.TryParse(d.B, NumberStyles.None, CultureInfo.InvariantCulture, out byte l) ? l : Wo226DuelWire.NoLoser;
                _ = Wo226DuelFinishAsync(Wo226DuelWire.Reasons.Contains(d.A) ? d.A : Wo226DuelWire.Link, loser);
                return;
            }
            case Wo226DuelWire.Swing: case Wo226DuelWire.Verdict:
                Wo226DuelOnBlowFrame(src, d);
                return;
            case Wo226DuelWire.Act:   // WO-233 (w233_duel_quiet)
                Wo233DuelActIn(src, d.Id);
                return;
            case Wo226DuelWire.ClinchNo:
                lock (_w226dLock) { if (_w226dPhase != W226DuelPhase.Running || _w226dId != d.Id || _w226dPartner != src) return; }
                _ = Wo226DuelClinchRefusedInAsync(src, d.Id);
                return;
        }
    }

    // ---------------------------------------------------------------- start and end

    private async Task Wo226DuelRunAsync(uint id, byte partner)
    {
        long now = Environment.TickCount64;
        _w226dStartAt = now; _w226dEndAskedAt = 0;
        Interlocked.Increment(ref _w226dStarts);
        string native = "no answer from the DLL";
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo226OpDuel, [Protocol.Wo226DuelStart]);
            if (r is { Ok: true } rr) native = Encoding.ASCII.GetString(rr.Payload);
        }
        catch (Exception ex) { native = "failed: " + ex.Message; }
        native += " | " + await Wo226DuelSparAsync(partner, true);
        _ = Wo226DuelLockLoopAsync(id, partner);
        _ = PushWo121ConfigAsync(_wo121Ct);   // the pair's blows count now
        Wo226DuelBlowsReset();
        Wo226DuelLog($"start id={id} role={(W137Host ? "host" : "joiner")} partner={partner} after_yes_ms={now - _w226dYesAt} native=\"{native}\"");
        await ExecLuaAsync(W226dLua("KCD2MP_W226DuelRun", $"{id}, {partner}"));
    }

    /// <summary>This player's own game ends the duel: he went down, he yields, or his side calls it off (a real fight, a scene, a
    /// conversation, a load, the two too far apart). The host decides at once; a joiner asks the host and waits for its "end".</summary>
    private void Wo226DuelLocalEnd(string reason)
    {
        uint id; byte partner;
        lock (_w226dLock)
        {
            if (_w226dPhase != W226DuelPhase.Running) { if (reason == Wo226DuelWire.Yielded) _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelNote", "\"No duel is running.\"")); return; }
            id = _w226dId; partner = _w226dPartner;
            if (!W137Host) { if (_w226dEndAskedAt != 0) return; _w226dEndAskedAt = Environment.TickCount64; }
        }
        if (W137Host) { Wo226DuelHostEnd(reason, Wo226DuelWire.HasLoser(reason) ? _myGhostId : Wo226DuelWire.NoLoser); return; }
        Wo226DuelLog($"end asked id={id} reason={reason}");
        string verb = reason == Wo226DuelWire.Knockout ? Wo226DuelWire.Down : reason == Wo226DuelWire.Yielded ? Wo226DuelWire.Yield : Wo226DuelWire.Stop;
        _ = Wo226DuelSendAsync(partner, verb, id, reason);
    }

    /// <summary>The partner's figure as this player's opponent (the DLL's op 251 cmd 7), asked twice a second while this duel runs; one
    /// read 3 s after its end says what the player's model holds then. The switch: w226_pduel_lock.</summary>
    private async Task Wo226DuelLockLoopAsync(uint id, byte partner)
    {
        if (!W226On("w226_pduel_lock")) return;
        byte[] name = Encoding.ASCII.GetBytes("kcd2mp_" + partner.ToString(CultureInfo.InvariantCulture));
        var body = new byte[2 + name.Length];
        // bit 0 the player's own target; bit 1 the figure offered to his opponent picker; bit 2 the figure's own target = this player;
        // bit 3 his own grab of the figure is the engine's (w226_pduel_clinch). Research: KCDMP_TEST_W226_DUEL_LOCK=<bits>.
        byte bits = (byte)(7 | (W226On("w226_pduel_clinch") ? 8 : 0));
        if (int.TryParse(Environment.GetEnvironmentVariable("KCDMP_TEST_W226_DUEL_LOCK"), NumberStyles.None, CultureInfo.InvariantCulture, out int tb) && tb is > 0 and < 16) bits = (byte)(tb | 1);
        body[0] = Protocol.Wo226DuelLock; body[1] = bits;
        name.CopyTo(body, 2);
        string last = "";
        // the people around the duel (the host's game runs their minds): they do not mind a drawn weapon while it runs
        bool calm = W137Host && W226On("w226_pduel_calm");
        int turn = 0;
        long calmAt = 0;
        Wo233DuelLockBegin();
        try
        {
            while (true)
            {
                lock (_w226dLock) { if (_w226dPhase != W226DuelPhase.Running || _w226dId != id) break; }
                if (calm && Environment.TickCount64 - calmAt >= 5000)   // every 5 s: the walk costs the host's frame 7-10 ms (c65)
                {
                    calmAt = Environment.TickCount64; turn++;
                    var c = await _combat.Wo163Async(Protocol.Wo226OpDuel, [Protocol.Wo226DuelCalm, 1]);
                    string cs = c is { Ok: true } cr ? Encoding.ASCII.GetString(cr.Payload) : "watchers: no answer from the DLL";
                    if (turn == 1 || cs.Contains("refused", StringComparison.Ordinal) || !cs.Contains(" set=0 ", StringComparison.Ordinal)) Wo226DuelLog($"watchers id={id} {cs}");
                }
                // WO-233 (w233_duel_lock): in a menu, a load or the pause the player's own lock is left alone (the DLL would start his combat
                // mode again behind the menu): the figure is still offered to his picker, read only
                bool away = W233On("w233_duel_lock") && (_localAutoPaused || _localManualPaused || _where is GameWhere.Menu or GameWhere.Loading);
                body[1] = away ? (byte)(bits & ~1) : bits;
                var r = await _combat.Wo163Async(Protocol.Wo226OpDuel, body);
                string s = r is { Ok: true } rr ? Encoding.ASCII.GetString(rr.Payload) : "no answer from the DLL";
                if (s != last) { last = s; Wo226DuelLog($"opponent id={id} {s}"); }
                // WO-233 (w233_duel_lock): when the lock went and when it came back; every 0.1 s while it is away, else every 0.5 s (a break the
                // game logs wakes the loop at once)
                await Wo233DuelLockWaitAsync(Wo233DuelLockSeen(partner, s));
            }
            Wo233DuelLockEnd(id);
            // a clinch with his figure still held here when the duel is over is ended (the DLL: both bodies back to the plain guard)
            if (_ghostEntityIds.TryGetValue(partner.ToString(CultureInfo.InvariantCulture), out uint fe) && fe != 0)
            {
                var ce = await _combat.Wo163Async(Protocol.Wo224OpClinchEnd, Wo224Pair(0, fe));
                if (ce is { Ok: true, Payload.Length: >= 1 } cx && cx.Payload[0] > 0) Wo226DuelLog($"clinch id={id} still held at the duel's end: ended here (bodies={cx.Payload[0]})");
            }
            bool ease = W233On("w233_duel_ease");
            // w233_duel_lock's own clean-up (bit 0x20): the guard request its restore set is withdrawn, so the game ends the player's combat
            // mode by its own rules (bench p3-e1/p3-f1: left set, both stayed in combat and every later challenge was refused)
            byte endBits = (byte)((ease ? 0x10 : 0) | (W233On("w233_duel_lock") ? 0x20 : 0));
            if (endBits != 0) await Wo233DuelEaseAsync(id, name, "at the end", endBits);
            await Task.Delay(3000);
            body[1] = 0;
            var e = await _combat.Wo163Async(Protocol.Wo226OpDuel, body);
            Wo226DuelLog($"opponent id={id} 3 s after the end: {(e is { Ok: true } er ? Encoding.ASCII.GetString(er.Payload) : "no answer from the DLL")}");
            if (ease) await Wo233DuelEaseAsync(id, name, "3 s after the end", 0x10);
        }
        catch (Exception ex) { Wo226DuelLog($"opponent id={id} failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private long _w226dClinchEcho, _w226dClinchIn, _w226dClinchNoOut, _w226dClinchNoIn, _w226dClinchFailRun, _w226dClinchOwnNotMirrored;

    /// <summary>The partner's game could not start the clinch this game started with his figure: ended here (never one screen only).</summary>
    private async Task Wo226DuelClinchRefusedInAsync(byte partner, uint id)
    {
        Interlocked.Increment(ref _w226dClinchNoIn);
        if (!_ghostEntityIds.TryGetValue(partner.ToString(CultureInfo.InvariantCulture), out uint fe) || fe == 0) return;
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo224OpClinchEnd, Wo224Pair(0, fe));
            Wo226DuelLog($"clinch id={id} the partner's game did not start it: ended here (bodies={(r is { Ok: true, Payload.Length: >= 1 } x ? x.Payload[0].ToString(CultureInfo.InvariantCulture) : "?")})");
        }
        catch (Exception ex) { Wo226DuelLog($"clinch id={id} end failed: {ex.GetType().Name}"); }
    }

    /// <summary>This game could not start the clinch the partner's game started on this player: he is told, his game ends its own.</summary>
    private Task Wo226DuelClinchRefusedOutAsync(byte partner)
    {
        uint id;
        lock (_w226dLock) { if (_w226dPhase != W226DuelPhase.Running || _w226dPartner != partner) return Task.CompletedTask; id = _w226dId; }
        Interlocked.Increment(ref _w226dClinchNoOut);
        Wo226DuelLog($"clinch id={id} the engine here did not start the partner's clinch: he is told");
        return Wo226DuelSendAsync(partner, Wo226DuelWire.ClinchNo, id);
    }

    /// <summary>The game's own sparring rule on the two fighters (the DLL's op 251 cmd 6), on for the duel and off at its end.</summary>
    private async Task<string> Wo226DuelSparAsync(byte partner, bool on)
    {
        try
        {
            byte[] name = Encoding.ASCII.GetBytes("kcd2mp_" + partner.ToString(CultureInfo.InvariantCulture));
            var body = new byte[2 + name.Length];
            body[0] = Protocol.Wo226DuelSpar; body[1] = (byte)(on ? 1 : 0);
            name.CopyTo(body, 2);
            var r = await _combat.Wo163Async(Protocol.Wo226OpDuel, body);
            return r is { Ok: true } rr ? Encoding.ASCII.GetString(rr.Payload) : "spar: no answer from the DLL";
        }
        catch (Exception ex) { return "spar failed: " + ex.Message; }
    }

    private void Wo226DuelHostEnd(string reason, byte loser)
    {
        uint id; byte partner;
        lock (_w226dLock)
        {
            if (_w226dPhase != W226DuelPhase.Running) return;
            id = _w226dId; partner = _w226dPartner;
        }
        _ = Wo226DuelSendAsync(partner, Wo226DuelWire.End, id, reason, loser.ToString(CultureInfo.InvariantCulture));
        _ = Wo226DuelFinishAsync(reason, loser);
    }

    private async Task Wo226DuelFinishAsync(string reason, byte loser)
    {
        uint id; byte partner; W226DuelPhase was;
        lock (_w226dLock)
        {
            was = _w226dPhase;
            if (was == W226DuelPhase.Idle) return;
            id = _w226dId; partner = _w226dPartner;
            _w226dPhase = W226DuelPhase.Idle;
            if (was == W226DuelPhase.Running) { Wo232DuelEdge(true); _w226dEndedWith = partner; Interlocked.Exchange(ref _w226dEndedAt, Environment.TickCount64); }
        }
        if (was != W226DuelPhase.Running)
        {
            Wo226DuelLog($"dropped id={id} phase={was} reason={reason}");
            await ExecLuaAsync(W226dLua("KCD2MP_W226DuelIdle", $"{id}, \"{EscapeLua(reason)}\""));
            return;
        }
        Interlocked.Increment(ref _w226dEnds);
        if (reason == Wo226DuelWire.Knockout) Interlocked.Increment(ref _w226dKnockouts);
        else if (reason == Wo226DuelWire.Yielded) Interlocked.Increment(ref _w226dYields);
        else Interlocked.Increment(ref _w226dCancels);
        string native = "no answer from the DLL";
        string spar = await Wo226DuelSparAsync(partner, false);
        try
        {
            // a load put the save's own state back: nothing of the duel is written over it
            var r = await _combat.Wo163Async(Protocol.Wo226OpDuel, [reason == Wo226DuelWire.Load ? Protocol.Wo226DuelEndPlain : Protocol.Wo226DuelEndRestore]);
            if (r is { Ok: true } rr) native = Encoding.ASCII.GetString(rr.Payload);
        }
        catch (Exception ex) { native = "failed: " + ex.Message; }
        native += " | " + spar;
        _ = PushWo121ConfigAsync(_wo121Ct);   // friendly fire is as set again
        string outcome = loser == Wo226DuelWire.NoLoser ? "none" : loser == _myGhostId ? "lost" : "won";
        Wo226DuelLog($"end id={id} role={(W137Host ? "host" : "joiner")} partner={partner} reason={reason} loser={(loser == Wo226DuelWire.NoLoser ? "none" : loser.ToString(CultureInfo.InvariantCulture))} outcome={outcome} ran_ms={Environment.TickCount64 - _w226dStartAt} {Wo226DuelBlowsLine()} native=\"{native}\"");
        await ExecLuaAsync(W226dLua("KCD2MP_W226DuelOver", $"{id}, \"{EscapeLua(reason)}\", \"{outcome}\""));
    }

    // ---------------------------------------------------------------- the session's hooks

    /// <summary>The DLL: this player went down (or is back up). In a duel his floor is the knockout that ends it.</summary>
    private void Wo226DuelOnLocalDowned(bool on)
    {
        if (on && Wo226DuelRunning) Wo226DuelLocalEnd(Wo226DuelWire.Knockout);
    }

    /// <summary>The host: an NPC of its world shouted its combat shout at a partner's figure. If that partner is in a duel, a real fight
    /// has begun: the duel is called off, nobody lost.</summary>
    private void Wo226DuelOnNpcAggro(string npc, int ghost)
    {
        if (!W137Host || !Wo226DuelRunning || ghost != _w226dPartner) return;
        if (npc == "Dude") return;   // the host's own Henry shouts at his opponent (c40: the lock made the figure his real opponent) -- no NPC
        Wo226DuelLog($"an NPC ({npc}) took the duelling partner's figure on: a real fight");
        Wo226DuelHostEnd(Wo226DuelWire.Fight, Wo226DuelWire.NoLoser);
    }

    private void Wo226DuelOnPeerGone(byte ghost)
    {
        if (_w226dPhase != W226DuelPhase.Idle && _w226dPartner == ghost) _ = Wo226DuelFinishAsync(Wo226DuelWire.Link, Wo226DuelWire.NoLoser);
    }

    private void Wo226DuelOnDisconnect()
    {
        _w226dHostOn = null; _w226dCfgSent = false;
        if (_w226dPhase != W226DuelPhase.Idle) _ = Wo226DuelFinishAsync(Wo226DuelWire.Link, Wo226DuelWire.NoLoser);
    }

    /// <summary>The 4 Hz tick: an ask nobody answered, a "go" or an "end" that never came, the host's setting told to every joiner.</summary>
    private void Wo226DuelTick(long n)
    {
        long now = Environment.TickCount64;
        // the challenge's text: the call at connect reached a joiner's game before it could take it (bench c29: the host's prompt had
        // the line, the joiner's never) -- asked again every 10 s until the game says it has it
        if (!_w226dLocOk && _w226dLocFile && n % 40 == 21 && _w226dLocAsks < 60) Wo226DuelAskLoc();
        W226DuelPhase ph = _w226dPhase;
        uint id = _w226dId; byte partner = _w226dPartner;
        if (ph == W226DuelPhase.AskedOut && now - _w226dAt > (Wo226DuelWire.AnswerSeconds + 2) * 1000L)
        {
            lock (_w226dLock) { if (_w226dPhase != W226DuelPhase.AskedOut || _w226dId != id) return; _w226dPhase = W226DuelPhase.Idle; }
            Wo226DuelLog($"no answer id={id}");
            _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelIdle", $"{id}, \"timeout\""));
        }
        else if (ph == W226DuelPhase.AskedIn && now - _w226dAt > (Wo226DuelWire.AnswerSeconds + 1) * 1000L)
        {
            lock (_w226dLock) { if (_w226dPhase != W226DuelPhase.AskedIn || _w226dId != id) return; _w226dPhase = W226DuelPhase.Idle; }
            Interlocked.Increment(ref _w226dNo);
            Wo226DuelLog($"answer id={id} no why=timeout");
            _ = Wo226DuelSendAsync(partner, Wo226DuelWire.Answer, id, "0", "timeout");
            _ = ExecLuaAsync(W226dLua("KCD2MP_W226DuelIdle", $"{id}, \"timeout\""));
        }
        else if (ph == W226DuelPhase.AwaitGo && now - _w226dAt > W226DuelGoWaitMs)
            _ = Wo226DuelFinishAsync(Wo226DuelWire.Link, Wo226DuelWire.NoLoser);
        else if (ph == W226DuelPhase.Running && !W137Host && _w226dEndAskedAt != 0 && now - _w226dEndAskedAt > W226DuelEndWaitMs)
            _ = Wo226DuelFinishAsync(Wo226DuelWire.Link, Wo226DuelWire.NoLoser);   // the host never answered: the duel is off here
        else if (ph == W226DuelPhase.Running && W137Host && !Wo226DuelOn())
            Wo226DuelHostEnd(Wo226DuelWire.Off, Wo226DuelWire.NoLoser);
        else if (ph != W226DuelPhase.Idle && !(W137Host || W137Joiner))
            _ = Wo226DuelFinishAsync(Wo226DuelWire.Link, Wo226DuelWire.NoLoser);
        if (W137Host)
        {
            bool on = W226On("w226_pduel");
            bool local = W225On("w225_duel");   // field fix 8: local fights are the host's world setting, told with the duels'
            if (!_w226dCfgSent || _w226dCfgSentValue != on || _w226dCfgSentLocal != local || n % 40 == 3)
            {
                _w226dCfgSent = true; _w226dCfgSentValue = on; _w226dCfgSentLocal = local;
                foreach (byte j in Wo134Peers()) _ = Wo226DuelSendAsync(j, Wo226DuelWire.Cfg, 0, on ? "1" : "0", local ? "1" : "0");
            }
        }
        if (ph == W226DuelPhase.Running)
        {
            Interlocked.CompareExchange(ref _w232AskBase, now, 0);
            if (W137Host) Wo232ClinchTick(now, partner);   // WO-232: the host breaks a clinch nobody acts in for 4 s
            Wo226DuelBlowsTick(now);
        }
    }

    private bool _w226dCfgSentLocal;

    /// <summary>The joiner (field fix 8): local fights -- a joiner's fight with an ordinary enemy run by his own game, WO-225's
    /// mp_w225_duel -- are the HOST's world setting. 0.65.6 read each game's own switch: a host who turned them on changed nothing on
    /// his partner's game (bench run c7-on: the host on, the joiner's DLL bit off, no local fight in ten rounds). The twin
    /// (w226_kill off) keeps each game's own switch.</summary>
    private void Wo226HostLocalFights(bool on)
    {
        if (!W226On("w226_kill")) return;
        bool want = on && !W225Switch.TwinOff("w225_duel");
        bool cur = W225On("w225_duel");
        _w225On["w225_duel"] = want;
        if (cur == want) return;
        Console.WriteLine($"W226-KILL local fights are {(want ? "on" : "off")} here: the host's world setting");
        _ = Wo225PushNativeAsync(); _ = Wo225TellModAsync();
    }

    private void Wo226DuelOnConnect()
    {
        // the challenge's text on the partner's figure: a localization key of the mod's own (WO-203B's way)
        try
        {
            if (KcdLogLocator.Find() is not string log || Path.GetDirectoryName(log) is not string root) return;
            string dir = Path.Combine(root, "Mods", "kdcmp", "Localization"), file = Path.Combine(dir, Wo226DuelText.LocFileName);
            Directory.CreateDirectory(dir);
            if (!File.Exists(file) || File.ReadAllText(file) != Wo226DuelText.LocXml)
                File.WriteAllText(file, Wo226DuelText.LocXml, new UTF8Encoding(false));
            _w226dLocFile = true; _w226dLocOk = false; _w226dLocAsks = 0;
            Wo226DuelAskLoc();
        }
        catch (Exception ex) { Console.WriteLine($"W226-PDUEL the challenge's text file was not written ({ex.GetType().Name}): the challenge is in the mod menu and the console only"); }
    }

    private volatile bool _w226dLocOk, _w226dLocFile;
    private int _w226dLocAsks;
    private void Wo226DuelAskLoc()
    {
        _w226dLocAsks++;
        _ = ExecLuaAsync($"if KCD2MP_W226DuelLoadLoc then KCD2MP_W226DuelLoadLoc(\"Mods/kdcmp/Localization/{Wo226DuelText.LocFileName}\") end");
    }

    private string Wo226DuelStats() =>
        $" pduel={(Wo226DuelOn() ? "on" : "off")} phase={_w226dPhase} asks={_w226dAsks} asked={_w226dAsked} yes={_w226dYes} no={_w226dNo} starts={_w226dStarts} ends={_w226dEnds} knockouts={_w226dKnockouts} yields={_w226dYields} called_off={_w226dCancels} refused={_w226dRefused} clinch_in={_w226dClinchIn} clinch_echo={_w226dClinchEcho} clinch_not_started_here={_w226dClinchNoOut} clinch_not_started_there={_w226dClinchNoIn} own_grab_not_mirrored={_w226dClinchOwnNotMirrored}{Wo226DuelBlowStats()}";
}

/// <summary>The challenge's prompt text: one localization key of the mod's own, in its own file.</summary>
public static class Wo226DuelText
{
    public const string LocFileName = "kct_duel.xml";
    public const string ChallengeKey = "ui_hud_kct_duel";
    public const string LocXml = "<Table>\n<Row><Cell>" + ChallengeKey + "</Cell><Cell>Challenge to a duel</Cell><Cell>Challenge to a duel</Cell></Row>\n</Table>\n";
}
