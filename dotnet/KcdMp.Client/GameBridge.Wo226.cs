// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-226 (docs/WO-226-findings.md): the switches' agent half. The mod file's console switch (mp_w226_<name> on|off) comes here as a
// w226_cfg event; the native word goes to the DLL (op 248) every 2 s and at once on a change, and the mod file is told every state.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w226On = new(StringComparer.Ordinal);
    // the bench twin wins over a console or menu "on" (a remembered menu choice is pushed at every start)
    private bool W226On(string name) => (_w226On.TryGetValue(name, out bool v) ? v : W226Switch.Default(name)) && !W226Switch.TwinOff(name);
    private int _w226Pushing;

    private async Task Wo226PushNativeAsync()
    {
        if (Interlocked.CompareExchange(ref _w226Pushing, 1, 0) != 0) return;
        try
        {
            var body = new byte[5];
            BitConverter.GetBytes(W226Switch.NativeBits(W226On)).CopyTo(body, 0);
            body[4] = Wo218Role();
            await _combat.Wo163Async(Protocol.Wo226OpConfig, body);
        }
        catch (Exception ex) { Console.WriteLine($"MP-W226 the native word was not sent: {ex.Message}"); }
        finally { Interlocked.Exchange(ref _w226Pushing, 0); }
    }

    private async Task Wo226NativeStatusAsync()
    {
        try
        {
            for (byte page = 0; page < 30; page++)
            {
                var r = await _combat.Wo163Async(Protocol.Wo226OpStatus, [page]);
                if (r is not { Ok: true } rr || rr.Payload.Length == 0) break;
                Console.WriteLine($"MP-W226-NATIVE {Encoding.ASCII.GetString(rr.Payload)}");
            }
        }
        catch { }
    }

    private Task Wo226TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W226Cfg then KCD2MP_W226Cfg(\"{string.Join(',', W226Switch.Names.Select(n => n + "=" + (W226On(n) ? "on" : "off")))}\") end");

    private string Wo226StatsLine() =>
        $"MP-W226-STATS {string.Join(' ', W226Switch.Names.Select(n => $"{n}={(W226On(n) ? "on" : "off")}"))}{Wo226ItemStats()}{Wo226DuelStats()}";

    /// <summary>The 4 Hz session tick: the native word every 2 s, the status and the stats every 30 s, the mod told every minute.</summary>
    private void Wo226Tick(long n)
    {
        if (n % 8 == 7) _ = Wo226PushNativeAsync();
        Wo226OutfitTick(n);
        Wo226DuelTick(n);                                 // Phase 3: a duel's waits, the host's setting told to the joiners
        if (n % 120 == 95 && (W137Host || W137Joiner)) { _ = Wo226NativeStatusAsync(); Console.WriteLine(Wo226StatsLine()); }
        if (n % 240 == 115) _ = Wo226TellModAsync();
    }

    private void Wo226OnConnect(CancellationToken ct)
    {
        _ = Wo226TellModAsync(); _ = Wo226PushNativeAsync();
        Wo226DuelOnConnect();
    }

    private void Wo226OnEvent(string name, string? arg)
    {
        if (name.StartsWith("w226_d", StringComparison.Ordinal)) { Wo226DuelOnEvent(name, arg); return; }   // Phase 3: the duel
        switch (name)
        {
            case "w226_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W226Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W226 cfg refused: '{arg}'"); return; }
                _w226On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W226 cfg {arg}");
                _ = Wo226PushNativeAsync();
                _ = Wo226TellModAsync();
                return;
            }
            case "w226_probe":
            {
                // research: "<mode> <npc>" -> the DLL (op 250), its answer in this log
                var p = (arg ?? "").Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 2 || !byte.TryParse(p[0], out byte mode) || p[1].Length is 0 or > 63) { Console.WriteLine($"MP-W226 probe refused: '{arg}'"); return; }
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var r = await _combat.Wo163Async(Protocol.Wo226OpProbe, [mode, .. Encoding.ASCII.GetBytes(p[1])]);
                        Console.WriteLine(r is { Ok: true } rr ? $"W226-PROBE mode={mode} {Encoding.ASCII.GetString(rr.Payload)}" : $"W226-PROBE mode={mode} {p[1]}: no answer from the DLL");
                    }
                    catch (Exception ex) { Console.WriteLine($"W226-PROBE failed: {ex.Message}"); }
                });
                return;
            }
            case "w226_status":
                _ = Wo226NativeStatusAsync();
                Console.WriteLine(Wo226StatsLine());
                return;
        }
    }
}
