// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-225 (docs/WO-225-findings.md): the switches' agent half. The mod file's console switch (mp_w225_<name> on|off) comes here as a
// w225_cfg event; the native word goes to the DLL (op 230) every 2 s and at once on a change, and the mod file is told every state.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w225On = new(StringComparer.Ordinal);
    private bool W225On(string name) => _w225On.TryGetValue(name, out bool v) ? v : (W225Switch.Default(name) && !W225Switch.TwinOff(name));
    private int _w225Pushing;

    private void Wo225ApplyAgentFlags()
    {
        // the pipe lanes (Wo207Trace) are static: one agent per process
        Wo207Trace.PosPipeFirst = W225On("w225_pos_lane");
        Wo207Trace.CopyPipeFirst = W225On("w225_copy_lane");
        Wo207Trace.DeathPipeFirst = W225On("w225_death_wait");
    }

    private async Task Wo225PushNativeAsync()
    {
        Wo225ApplyAgentFlags();
        if (Interlocked.CompareExchange(ref _w225Pushing, 1, 0) != 0) return;
        try
        {
            var body = new byte[5];
            BitConverter.GetBytes(W225Switch.NativeBits(W225On) | W233Switch.Native225Bits(W233On)).CopyTo(body, 0);   // WO-233: w233_seat_host rides here
            body[4] = Wo218Role();
            await _combat.Wo163Async(Protocol.Wo225OpConfig, body);
        }
        catch (Exception ex) { Console.WriteLine($"MP-W225 the native word was not sent: {ex.Message}"); }
        finally { Interlocked.Exchange(ref _w225Pushing, 0); }
    }

    private async Task Wo225NativeStatusAsync()
    {
        try
        {
            for (byte page = 0; page < 30; page++)
            {
                var r = await _combat.Wo163Async(Protocol.Wo225OpStatus, [page]);
                if (r is not { Ok: true } rr || rr.Payload.Length == 0) break;
                Console.WriteLine($"MP-W225-NATIVE {Encoding.ASCII.GetString(rr.Payload)}");
            }
        }
        catch { }
    }

    private Task Wo225TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W225Cfg then KCD2MP_W225Cfg(\"{string.Join(',', W225Switch.Names.Select(n => n + "=" + (W225On(n) ? "on" : "off")))}\") end");

    private string Wo225StatsLine() =>
        $"MP-W225-STATS {string.Join(' ', W225Switch.Names.Select(n => $"{n}={(W225On(n) ? "on" : "off")}"))}" +
        $" | death routes waited for a guard lift={Interlocked.Read(ref _pr11GuardOffWaits)}";

    /// <summary>The 4 Hz session tick: the native word every 2 s, the status and the stats every 30 s, the mod told every minute.</summary>
    private void Wo225Tick(long n)
    {
        if (n % 8 == 5) _ = Wo225PushNativeAsync();
        if (n % 120 == 85 && (W137Host || W137Joiner)) { _ = Wo225NativeStatusAsync(); Console.WriteLine(Wo225StatsLine()); }
        if (n % 240 == 105) _ = Wo225TellModAsync();
    }

    private void Wo225OnConnect(CancellationToken ct)
    {
        _ = Wo225TellModAsync(); _ = Wo225PushNativeAsync();
    }

    private void Wo225OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w225_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W225Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W225 cfg refused: '{arg}'"); return; }
                _w225On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W225 cfg {arg}");
                _ = Wo225PushNativeAsync();
                _ = Wo225TellModAsync();
                return;
            }
            case "w225_status":
                _ = Wo225NativeStatusAsync();
                Console.WriteLine(Wo225StatsLine());
                return;
        }
    }
}
