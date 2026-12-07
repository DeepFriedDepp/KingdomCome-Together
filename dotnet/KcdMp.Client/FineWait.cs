// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Runtime.InteropServices;

namespace KcdMp.Client;

/// <summary>
/// WO-228 Phase 4 (mp_w228_cam): a wait of a few milliseconds that really is a few milliseconds. <c>Task.Delay(10)</c> on Windows ends
/// on the system's timer tick -- 15.6 ms unless some program asked for a finer one, and Windows 11 may not grant a background
/// program's request at all. This is Windows' own high-resolution waitable timer (Windows 10 1803 and later), one handle per user,
/// waited on a pool thread; where it cannot be made (an older Windows, another system) the wait is <c>Task.Delay</c> as before.
/// A timer and a wait: nothing here reads a key, the mouse or another program.
/// </summary>
public sealed class FineWait : IDisposable
{
    private const uint HighResolution = 0x2, TimerModifyState = 0x0002, Synchronize = 0x00100000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr routine, IntPtr arg, [MarshalAs(UnmanagedType.Bool)] bool resume);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    private IntPtr _timer;

    /// <summary>True when the wait is the high-resolution timer's; false: <c>Task.Delay</c>.</summary>
    public bool Fine => _timer != IntPtr.Zero;

    public FineWait(bool want)
    {
        if (!want || !OperatingSystem.IsWindows()) return;
        try { _timer = CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, TimerModifyState | Synchronize); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { _timer = IntPtr.Zero; }
    }

    /// <summary>Waits <paramref name="ms"/> milliseconds (or until cancelled: then it throws like <c>Task.Delay</c>).</summary>
    public async Task DelayAsync(int ms, CancellationToken ct)
    {
        IntPtr h = _timer;
        if (h == IntPtr.Zero || ms <= 0) { await Task.Delay(ms, ct); return; }
        long due = -(long)ms * 10_000;   // relative, in 100 ns
        if (!SetWaitableTimer(h, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) { await Task.Delay(ms, ct); return; }
        await Task.Run(() => WaitForSingleObject(h, (uint)ms + 100), CancellationToken.None);
        ct.ThrowIfCancellationRequested();
    }

    public void Dispose()
    {
        IntPtr h = Interlocked.Exchange(ref _timer, IntPtr.Zero);
        if (h != IntPtr.Zero) CloseHandle(h);
    }
}
