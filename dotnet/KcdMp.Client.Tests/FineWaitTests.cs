// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using Xunit;

namespace KcdMp.Client.Tests;

// WO-228 Phase 4 (mp_w228_cam): the camera pump's wait. A timing test: it runs alone (the other classes' tests keep the thread pool
// busy, and a wait's continuation then queues behind them -- 118 ms a wait in the parallel run, 5-6 ms alone).
[CollectionDefinition("timing", DisableParallelization = true)]
public class TimingCollection { }

[Collection("timing")]
public class FineWaitTests
{
    [Fact]
    public async Task TheCameraPumpsWaitIsAFewMillisecondsNotATimerTick()
    {
        using var plain = new FineWait(false);
        Assert.False(plain.Fine);                        // the twin: Task.Delay as before
        using var fine = new FineWait(true);
        if (!OperatingSystem.IsWindows()) { Assert.False(fine.Fine); return; }
        Assert.True(fine.Fine);                          // Windows 10 1803 and later: the high-resolution timer
        var best = double.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await fine.DelayAsync(5, CancellationToken.None);
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
        }
        Assert.InRange(best, 4.5, 14.0);                 // Task.Delay(5) ends on the 15.6 ms tick; the best of twenty, so a busy PC does not fail it
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fine.DelayAsync(5, cts.Token));
    }
}
