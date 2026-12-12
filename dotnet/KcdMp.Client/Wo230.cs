// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

/// <summary>WO-230's pure rules (docs/WO-230-findings.md), unit-tested in Wo230Tests.</summary>
public static class Wo230Rules
{
    /// <summary>The nudge after a shared scene steps this Henry off the spot both were placed on. It is asked only when the host's
    /// Henry stands this near (m); a scene that placed nobody leaves the two apart and there is nothing to step off.</summary>
    public const double NudgeWithinM = 3.0;

    /// <summary><paramref name="distToHostM"/>: this Henry's distance to the host's, negative when the host's place is not known.</summary>
    public static bool NudgeAsked(double distToHostM) => distToHostM >= 0 && distToHostM <= NudgeWithinM;

    /// <summary>Two Henrys a fade or card placed on one tag point stand (nearly) inside each other.</summary>
    /// <summary>The follower's copy of a scene starts when its own quest asks for its Play: 1.6-2.3 s after the host's on the bench
    /// (runs p1c-on1, p1d-on1). No jump is made in a scene's first seconds (WO-228), and the usual speed rule (1 + 0.1 x drift, 1.1 at
    /// most) closed 1.8 s to 1.1 s only by the 10th second (run p1d-on1). In the scene's first <see cref="EarlyCatchUpS"/> seconds a
    /// copy that is behind runs at 1 + 0.25 x drift, 1.35 at most (run p1e-walk1, 1.25 at most: 2.8 s behind was 1.0 s behind 7.4 s later,
    /// ten seconds after the host's start -- on the bar's edge): 2.8 s is under 1 s after 5 s. Never slower than the usual rule says.</summary>
    public const double EarlyCatchUpS = 20.0, EarlyGainPerS = 0.25, EarlySpeedMax = 1.35, EarlyOverS = 0.3;
    public static double EarlySpeedFor(double driftS, double ownT, double usual) =>
        ownT >= 0 && ownT < EarlyCatchUpS && driftS > EarlyOverS ? Math.Max(usual, Math.Min(EarlySpeedMax, 1.0 + EarlyGainPerS * driftS)) : usual;
    public const double OneSpotM = 0.6;
    public static bool OnOneSpot(double distM) => distM >= 0 && distM <= OneSpotM;

    /// <summary>A scene that was ready in this game before the host's game had it comes from this player's own step: his own quest
    /// plays it (the field: 2 s after ready; the bench: 4.5 s). The mod plays it for him only when that has not come for this long.</summary>
    public const long OwnPlayOwedAfterMs = 10_000;
    public static bool OwnQuestPlaysIt(long readyHereMs, long hostReadyMs, long now) =>
        readyHereMs > 0 && hostReadyMs > 0 && readyHereMs <= hostReadyMs && now - readyHereMs < OwnPlayOwedAfterMs;

    /// <summary>A copy this game's own quest queued (not the mod, not a replayed step of the partner's) is the quest's to play, whichever
    /// game was ready first: the wedding's intermezzo is played by the joiner's own quest 4 s after it is ready, the host's copy
    /// already running. A second play call for a playing scene leaves the game's cleanup manager with a dead cleanup area, and the
    /// next load of a world closes that game. The mod plays it only when the quest's own play has not come for this long: the
    /// quest's own play came 2.9 s, 4.1 s and 7.6 s after ready in the bench's three runs, so the bound is wide -- a late play by
    /// the mod costs seconds of a scene, a second play costs the game at the next load.</summary>
    public const long OwnQueuedPlayOwedAfterMs = 30_000;
    public static bool OwnQuestQueuedIt(bool queuedByOwnQuest, long readyHereMs, long now) =>
        queuedByOwnQuest && readyHereMs > 0 && now - readyHereMs < OwnQueuedPlayOwedAfterMs;

    /// <summary>Is a "load" the mod's timers saw the stall of a cutscene's start? From the scene's enqueue to 10 s after its Play
    /// (half a minute at most without a Play): the game stands still while it loads the scene and destroys no body.</summary>
    public static bool SceneStartStall(long sinceEnqueueMs, long sincePlayMs) =>
        sinceEnqueueMs >= 0 && (sincePlayMs < 0 ? sinceEnqueueMs <= 30000 : sincePlayMs <= 10000);
}
