// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;

namespace KcdMp.Client;

/// <summary>
/// WO-236 (docs/WO-236-findings.md): the switches and the pure rules. One console command for all of them: mp_w236 &lt;name&gt; on|off.
/// </summary>
public static class Wo236Rules
{
    /// <summary>
    /// pipe_heal: after a lost pipe (or when the DLL says it moves nobody while this agent believes it moves some) every body is bound again.
    /// own_crime: a player's arrest, fine and jail are his own -- never run in the host's world, and a listener is no trespasser.
    /// scene_end: a host's scene whose finish signal never comes is finished through its own input, as a joiner's is.
    /// place: one owner of "should this joiner stand beside the host": a blocked move waits, a listener left far is brought.
    /// speaker: a speaker of a talk this player listens to is not let go or left behind by the rules made for fights and activities.
    /// riders: an NPC rider's seat is asked of the game each second and he is put up again.
    /// </summary>
    public static readonly string[] Names = ["pipe_heal", "own_crime", "scene_end", "place", "speaker", "riders", "loot_back", "carry_again", "own_saves", "both_dead"];

    /// <summary>The bench's twin: KCDMP_TEST_W236_OFF=name,name (or all) wins over the console.</summary>
    public static bool TwinOff(string name)
    {
        string v = Environment.GetEnvironmentVariable("KCDMP_TEST_W236_OFF") ?? "";
        return v == "all" || v.Split(',', StringSplitOptions.TrimEntries).Contains(name);
    }

    public static bool TryParseCfg(string? arg, out string name, out bool on)
    {
        name = ""; on = false;
        var f = (arg ?? "").Split('=');
        if (f.Length != 2 || !Names.Contains(f[0]) || f[1] is not ("on" or "off")) return false;
        name = f[0]; on = f[1] == "on";
        return true;
    }

    // ---------------------------------------------------------------- the pipe

    /// <summary>The DLL's bound count and this agent's, once a second: the DLL moving nobody while the agent believes in more than two
    /// bodies for this many beats means the binds are gone (field 12-17: bound=0, lua_bound=118 for four minutes).</summary>
    public const int HealBeats = 3, HealMinBound = 3;

    public static bool HealDue(int dllBound, int agentBound, int beatsSoFar, out int beats)
    {
        beats = dllBound == 0 && agentBound >= HealMinBound ? beatsSoFar + 1 : 0;
        return beats >= HealBeats;
    }

    /// <summary>A native hold's length word: its top bit says "a speaker of a conversation" (native/KCDMP/wo236_rules.h).</summary>
    public static ushort HoldWord(ushort ms, bool talk) => (ushort)(Math.Min(ms, (ushort)0x7FFF) | (talk ? 0x8000 : 0));

    // ---------------------------------------------------------------- a player's own arrest

    /// <summary>A step of the game's punishment quest (arrest, fine, jail): its node lies in that module, whatever comes after it.</summary>
    public static bool IsPunishmentPath(string? path) => path is not null && path.Contains(".nextnextgenpunishment.", StringComparison.OrdinalIgnoreCase);

    public const string OwnCrimeVerdict = "refused-own-crime";

    // ---------------------------------------------------------------- the host's scene without its finish signal

    /// <summary>The host's scene: its content ended this long ago and it still waits for its finish signal. Longer than a joiner's (whose
    /// scene is over when the host's is): the host's own quest may still send it.</summary>
    public const long HostFinishAfterMs = 20_000;

    public static long FinishAfterMs(bool host) => host ? HostFinishAfterMs : Wo228Rules.FinishAfterMs;

    // ---------------------------------------------------------------- both dead

    /// <summary>The host's rule: he is dead and so is every partner, at the same moment. A knockout (a duel, a fist fight) is no death.</summary>
    public static bool BothDead(bool host, bool down, byte kind, IReadOnlyCollection<Wo155Rules.Body> partners) =>
        host && down && kind is Protocol.RespawnReasonDeath or Protocol.RespawnReasonExecution && host && down && partners.Count > 0
        && partners.All(b => b == Wo155Rules.Body.Death);

    /// <summary>A death counts for "at the same moment" this long after it began: longer than any waking, far shorter than a left-over flag.</summary>
    public const long JustDownMs = 120_000;

    public static bool JustDown(long nowMs, long downAtMs) => downAtMs >= 0 && nowMs - downAtMs <= JustDownMs;

    public static bool InHostsWorld(ushort leashFlags) => (leashFlags & Protocol.LeashFlagInWorld) != 0 && (leashFlags & Protocol.LeashFlagSeparate) == 0;

    /// <summary>The load is made at the end of that very death: never at a knockout's end, never at a later one's.</summary>
    public static bool LoadDue(byte reason, long sinceBothDeadMs) =>
        reason is Protocol.RespawnReasonDeath or Protocol.RespawnReasonExecution && sinceBothDeadMs is >= 0 and <= 300_000;

    // ---------------------------------------------------------------- saves, carried bodies

    /// <summary>Is a save written while joined one of the host's world? Only its own world number says so.</summary>
    public static bool IsSaveOfWorld(uint? fileSeed, string? worldTag) => fileSeed is uint s && worldTag is not null && WhsSave.SeedTag(s) == worldTag;

    /// <summary>The mod's answer to a partner's pick-up ("&lt;src&gt; grab &lt;body&gt; ok|refused|nottaken &lt;why&gt;"): shown here, or refused for
    /// a reason the host's stream can cure. null = nothing to do ("off", a pick-up the game did not take: its set-down lands the body).</summary>
    public static (string Body, bool Shown)? CarryAnswer(string? arg)
    {
        string[] f = (arg ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length < 4 || f[1] != "grab") return null;
        if (f[3] == "ok") return (f[2], true);
        return f[3] == "refused" && f.Length > 4 && f[4] is "alive" or "far" or "no-body" or "no-avatar" ? (f[2], false) : null;
    }

    // ---------------------------------------------------------------- one owner of the joiner's place

    public const float FarM = 30f, NearM = 10f;
    /// <summary>Far for this many of the owner's ticks (one a second) before he is moved: a single stale position is no reason.</summary>
    public const int FarTicks = 2;
    public const long AgainMs = 10_000, WantMaxMs = 180_000;

    public enum PlaceAct { None, Wait, Place, Drop }

    /// <summary>
    /// One tick. <paramref name="listening"/>: this player listens to the host's talk -- standing far away is always wrong then.
    /// <paramref name="wantAgeMs"/>: a move another path asked for and could not make (-1 = none). <paramref name="blocked"/>: why he may
    /// not be moved now (null = he may); a blocked move waits, it is never dropped while it is wanted.
    /// </summary>
    public static PlaceAct Decide(bool listening, long wantAgeMs, float distM, int farTicks, string? blocked, long sinceLastMs)
    {
        bool want = wantAgeMs >= 0;
        if (want && (distM <= NearM || wantAgeMs > WantMaxMs)) return PlaceAct.Drop;
        if (!want && !listening) return PlaceAct.None;
        if (distM <= FarM || farTicks < FarTicks) return PlaceAct.None;
        if (blocked is not null) return PlaceAct.Wait;
        return sinceLastMs >= 0 && sinceLastMs < AgainMs ? PlaceAct.Wait : PlaceAct.Place;
    }
}
