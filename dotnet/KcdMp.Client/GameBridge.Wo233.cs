// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-233 (docs/WO-233-findings.md): the switches and their numbers.
//
// w233_clock_node: the 0.67.0 field (joiner, 12-15): the talk with Ptacek ended 20:24:11.448 (the clock closed), the story's forced report
// with Bergov (conversation 387, "(ForceDialogNode)", logged "forced = false") started 20:24:12.254 and did not open the clock, so the
// "a conversation just ended and its scene still runs" rule of WO-167 released the scene at 20:24:15.921, in the middle of the report.
// Log tags: W233-CFG, MP-W233-STATS.
public partial class GameBridge
{
    private readonly ConcurrentDictionary<string, bool> _w233On = new(StringComparer.Ordinal);
    // the bench twin wins over a console "on"
    private bool W233On(string name) => (_w233On.TryGetValue(name, out bool v) ? v : W233Switch.Default(name)) && !W233Switch.TwinOff(name);

    private long _w233NodeOpens;

    private Task Wo233TellModAsync() =>
        ExecLuaAsync($"if KCD2MP_W233Cfg then KCD2MP_W233Cfg(\"{string.Join(',', W233Switch.Names.Select(n => n + "=" + (W233On(n) ? "on" : "off")))}\") end");

    private void Wo233OnConnect(CancellationToken ct) => _ = Wo233TellModAsync();

    private string Wo233StatsLine() =>
        $"MP-W233-STATS {string.Join(' ', W233Switch.Names.Select(n => $"{n}={(W233On(n) ? "on" : "off")}"))} | clock_node_opens={Interlocked.Read(ref _w233NodeOpens)} | {Wo233HideStats()} | {Wo233StoryStats()}{Wo233DuelStats()} | {Wo233TwinStats()}";

    /// <summary>The 4 Hz session tick: the switches to the script every 60 s, the stats every 30 s.</summary>
    private void Wo233Tick(long n)
    {
        if (n % 240 == 157) _ = Wo233TellModAsync();
        if (n % 120 == 101 && (W137Host || W137Joiner)) Console.WriteLine(Wo233StatsLine());
        Wo233StoryTick(n);
    }

    private void Wo233OnEvent(string name, string? arg)
    {
        switch (name)
        {
            case "w233_cfg":
            {
                int eq = (arg ?? "").IndexOf('=');
                if (eq <= 0 || arg![(eq + 1)..] is not ("on" or "off") || !W233Switch.Names.Contains(arg[..eq])) { Console.WriteLine($"MP-W233 cfg refused: '{arg}'"); return; }
                _w233On[arg[..eq]] = arg[(eq + 1)..] == "on";
                Console.WriteLine($"MP-W233 cfg {arg}");
                _ = Wo228PushNativeAsync();   // the DLL's bits ride in WO-228's word
                _ = Wo225PushNativeAsync();   // ... and w233_seat_host in WO-225's (WO-228's is full)
                _ = Wo233TellModAsync();
                return;
            }
            case "w233_status":
                Console.WriteLine(Wo233StatsLine());
                _ = Wo233DlgAsync(W233Switch.DlgStatus, 0, "mp_w233_status");
                return;
            case "w233_dlg":
                Wo233OnDlgCommand(arg);
                return;
            case "w233_skip":
                Wo233OnSkipKey(arg);
                return;
            case "w233_duel_act":
                Wo233DuelActOut(arg);
                return;
        }
    }

    // ---------------------------------------------------------------- w233_hide_calm: the bystanders' list, measured on both sides
    private long _w233HideSent, _w233HideSentFast, _w233HideIn, _w233HideInFast, _w233HideInLastMs;
    private long _w233HideSentMinGap = long.MaxValue, _w233HideInMinGap = long.MaxValue;

    /// <summary>The starter: a changed list sent, <paramref name="gapMs"/> after the one before.</summary>
    private void Wo233NoteHideChange(long gapMs)
    {
        long n = Interlocked.Increment(ref _w233HideSent);
        if (gapMs < Wo233Rules.HideCalmMs) Interlocked.Increment(ref _w233HideSentFast);
        long m;
        while (gapMs < (m = Interlocked.Read(ref _w233HideSentMinGap)) && Interlocked.CompareExchange(ref _w233HideSentMinGap, gapMs, m) != m) { }
        if (n <= 400) Console.WriteLine($"W233-HIDE sent a changed list {gapMs} ms after the last (n={n})");
    }

    /// <summary>The listener: a changed list drawn by this game.</summary>
    private void Wo233NoteHideIn(byte src, int cid, int names)
    {
        long now = Environment.TickCount64;
        long last = Interlocked.Exchange(ref _w233HideInLastMs, now);
        long gap = last > 0 ? now - last : -1;
        long n = Interlocked.Increment(ref _w233HideIn);
        if (gap >= 0 && gap < Wo233Rules.HideCalmMs) Interlocked.Increment(ref _w233HideInFast);
        long m;
        while (gap >= 0 && gap < (m = Interlocked.Read(ref _w233HideInMinGap)) && Interlocked.CompareExchange(ref _w233HideInMinGap, gap, m) != m) { }
        if (n <= 400) Console.WriteLine($"W233-HIDE listening to {src}:{cid}: a changed list of {names} drawn, {(gap >= 0 ? gap + " ms after the last" : "the first")} (n={n})");
    }

    private string Wo233HideStats() =>
        $"hide_sent_changed={Interlocked.Read(ref _w233HideSent)} hide_sent_under_1s={Interlocked.Read(ref _w233HideSentFast)} " +
        $"hide_sent_min_gap_ms={(Interlocked.Read(ref _w233HideSentMinGap) == long.MaxValue ? -1 : Interlocked.Read(ref _w233HideSentMinGap))} " +
        $"hide_drawn_changed={Interlocked.Read(ref _w233HideIn)} hide_drawn_under_1s={Interlocked.Read(ref _w233HideInFast)} " +
        $"hide_drawn_min_gap_ms={(Interlocked.Read(ref _w233HideInMinGap) == long.MaxValue ? -1 : Interlocked.Read(ref _w233HideInMinGap))}";

    /// <summary>w233_clock_node: the clock's feed, with the switch (an opened conversation of the story's is counted).</summary>
    private Wo184Rules.Edge Wo233ClockFeed(Wo184Rules.DialogLine d, long now)
    {
        bool node = W233On("w233_clock_node");
        var e = _w184Clock.Feed(d, now, node);
        if (e.Started && d.Node && !d.Forced) Interlocked.Increment(ref _w233NodeOpens);
        return e;
    }
}
