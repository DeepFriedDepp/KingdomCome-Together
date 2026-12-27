// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Globalization;

namespace KcdMp.Client;

/// <summary>WO-228 (docs/WO-228-findings.md): the pure rules of the fixes from the long 0.65.6 session.</summary>
public static class Wo228Rules
{
    // ---------------------------------------------------------------- Phase 1: scenes on the joiner

    /// <summary>A joiner's ended scene gets this long for its own quest's finish signal before the host's word is asked.</summary>
    public const long FinishAfterMs = 300;
    public const long FinishRetryMs = 5000;
    /// <summary>A black that shows nothing is lifted after this long, and again this long after a lift that did not end it.</summary>
    public const long BlackBoundMs = 3000, BlackAgainMs = 3000;
    /// <summary>A scene that became ready here this short a time ago is "starting": its black is its own.</summary>
    public const long StartingGraceMs = 8000;
    /// <summary>A scene ready here that the host already runs is played after this long (its own quest's signal comes first).
    /// Run p1a-on1: at 1.1 s a scene with AutoPlay ON was still precaching its render data (the engine plays such a scene itself,
    /// 2.9 s after it is ready in the twin); played by hand then, the joiner's game crashed 3 s later. So: never a scene the engine
    /// plays itself (PlayOwed), and never before its precache has had this long.</summary>
    public const long PlayOwedAfterMs = 3500;

    /// <summary>A follower's copy of a cutscene is not jumped forward in its first seconds: its drift is closed by speed until then.
    /// Bench run p1i-look1: the joiner's copy of the scene that ends the wedding brawl was jumped 2.0 -> 4.7 s while NPC copies
    /// still traded the brawl's last blows; 0.6 s later the engine crashed applying one of those blows to a body the scene had
    /// taken over (the same crash as in run p1a-on1, where that copy was started early). In the eight runs where the copy ran
    /// from its start without a jump there was no crash. The scene's first seconds are where it takes its people over.</summary>
    public const double JumpAfterS = 8.0;
    public static bool JumpTooEarly(bool followOn, double ownT) => followOn && ownT < JumpAfterS;
    /// <summary>Is a play owed here? Only a scene that waits for a play signal its quest sends (AutoPlay off), ready long enough,
    /// that the host's game has played.</summary>
    public static bool PlayOwed(SceneView v, string name, long readyMs, bool hostPlayed) =>
        hostPlayed && v.WaitsForPlay && v.Name == name && readyMs >= PlayOwedAfterMs;

    /// <summary>The same scene while the host's own copy runs right now (its stage said "plays"): played as soon as it has been
    /// ready this long -- the host's game gave its own copy no longer. Runs p1j/p1k: played 3.5 s after ready it started 4-5 s
    /// behind the host's and, where voices left no gap for a jump, ended 8 s behind. Never a scene the mod itself holds back.</summary>
    public const long PlayWithHostAfterMs = 1000;
    public static bool PlayOwedNow(SceneView v, string name, long readyMs, bool hostRunsNow, bool heldByMod) =>
        hostRunsNow && !heldByMod && v.WaitsForPlay && v.Name == name && readyMs >= PlayWithHostAfterMs;
    /// <summary>Item 4: a text card or fade the host's game began this long ago, enqueued here at least this long ago and not
    /// started here, waits behind something of this player's own (the 0.65.6 field: a dialogue, 20 s).</summary>
    public const long CardOwedAfterMs = 2000, CardOwedWithinMs = 90_000, CardEnqueuedForMs = 1500;
    /// <summary>Is the host's card owed here? The host began it, this game has shown no stage of it since.</summary>
    public static bool CardOwed(Board.Row host, Board.Row? mine, long now) =>
        host.PlayMs > 0 && now - host.PlayMs >= CardOwedAfterMs && now - host.PlayMs <= CardOwedWithinMs
        && !(mine is { } m && m.AtMs >= host.PlayMs - 10_000);
    public static bool TryParseEnqueued(string? text, out bool known, out long ageMs)
    {
        known = false; ageMs = 0;
        if (text is null) return false;
        var m = System.Text.RegularExpressions.Regex.Match(text, @"^known=([01]) age_ms=(\d+)$");
        if (!m.Success) return false;
        known = m.Groups[1].Value == "1";
        return long.TryParse(m.Groups[2].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ageMs);
    }
    /// <summary>The host in a scene this player's game does not run: held after this long, the hold told to the game this often.</summary>
    public const long HoldAfterMs = 2000, HoldRefreshMs = 2000;
    /// <summary>The hold says nothing for this long (a gap between two scenes of a stretch is not a message); after it the line
    /// says what happens. With mp_w228_listen off the line is said at once, as the order first had it.</summary>
    public const long HoldLineAfterMs = 12_000;
    public static string HoldLineAt(bool listenOn, long heldMs) => !listenOn ? HoldLineOld : heldMs >= HoldLineAfterMs ? HoldLine : "";
    /// <summary>The auto-join asked again this often while the partner's self-started conversation stands and this player is not in it.</summary>
    public const long ListenRetryMs = 1000, ListenAskGapMs = 1500;
    /// <summary>... and, while the host plays another character, a player farther than the join range for this long is placed at the host.</summary>
    public const long ListenPlaceAfterMs = 1000;

    /// <summary>mp_w228_listen: is a listening that ended this way joined again while the conversation stands? Not the
    /// conversation's own end and not this player's own leave (his key, a fight, a hit, a menu, a load); a view that ended itself
    /// (three seconds without a camera sample: run p1o-look1, the host's game stood for 3 s), a fault, a scene of his own. Bounded:
    /// a view that keeps ending is not put up for ever. mp_w228_listen_bark: "own-talk" too -- the game's script refused the listen
    /// at its last gate for a talk of this player's own; the retry's own gate waits for that talk to be over (and a bark that the
    /// script took for a talk before the agent's word on it arrived is over in a second or two).</summary>
    public static bool ListenAgain(string why, int rejoinsSoFar, bool ownTalkToo = false) =>
        (why is "fault" or "scene" or "silence" or "lost" || (ownTalkToo && why == "own-talk")) && rejoinsSoFar < ListenRejoinMax;
    public const int ListenRejoinMax = 8;
    /// <summary>The story has just moved the host: he plays another character, or did until this long ago, or a scene of his
    /// (a cutscene, a card, a fade) played this long ago. In that window a conversation of his that starts by itself far from this
    /// player is one this player is brought to (run p1h-look1: the prison's first talk began 577 m away; the pull came 7 s later).</summary>
    public const long StoryMovedWindowMs = 30_000;

    /// <summary>mp_w228_clear_view, the joiner's: the story moves this player with the host -- the host plays another character, did
    /// until half a minute ago, or a cutscene of the host's runs or ran within the last twenty seconds. The mod's own toasts and lines
    /// are not drawn then (run p1k-look1: "passed time to 8:59 AM" and "Your host fast-travelled." over the stretch); all are logged.</summary>
    public const long CarriedAfterSceneMs = 20_000;

    /// <summary>mp_w228_cp_order: a checkpoint entry is older than the host's own word on that State -- the host sent a change of it
    /// with a number above the one the checkpoint speaks up to (sent as that number + 1; 0 = a host that does not say).</summary>
    public static bool CheckpointEntryStale(bool on, uint asOfPlus1, uint lastHostChangeOfPath) =>
        on && asOfPlus1 != 0 && lastHostChangeOfPath >= asOfPlus1;

    /// <summary>mp_w228_cp_order: a correction from a checkpoint waits this long before it is made -- a change the host made right
    /// after the checkpoint is still on its way (the joiner's own game may have taken the same step by itself already).</summary>
    public const long CheckpointSettleMs = 3000;

    /// <summary>Which copy of a shared scene follows the other's clock. WO-194's rule: the copy that knew of the partner's before it
    /// began. Run p1m-look1: the host's "runs" message reached the joiner 7 s late (its queue stood behind a world streaming in), after
    /// its own copy had begun -- so neither copy took itself for the follower and the joiner's ran 8 s behind to its end. With the
    /// switch on the host decides: a joiner's copy follows the host's whoever began first, and the host's follows no one.</summary>
    /// <summary>mp_w228_scene_follow: does this copy's scene clock go out although no partner is known to play the scene? WO-194
    /// sends it only to a partner that answered "started"/"my own already" or said "runs". Run p1r-run4: the host's claim reached
    /// the joiner 0.1 s before the joiner's own quest queued the scene -- the answer was "a bystander", the joiner's quest played
    /// it 3 s later, no clock went out and its copy ran 4.5 s behind to its end. The host's clock of a scene it announced goes out
    /// every time: a joiner with a copy follows it, a joiner without one ignores it (one short message a second).</summary>
    public static bool ClockAlways(bool followOn, bool thisIsHost, bool announced) => followOn && thisIsHost && announced;

    /// <summary>mp_w228_apply_again: an activity the DLL did not take (its apply was not armed after the pipe closed, or the pipe gave
    /// no answer) is owed and given again -- after 1, 2, 4 and then every 8 s, at most <see cref="ApplyAgainMax"/> times (95 s), a
    /// dozen a second. A row of no activity is never owed: the DLL that took nothing holds nothing.</summary>
    public const int ApplyAgainMax = 14, ApplyAgainPerTick = 12;
    public static bool ApplyOwed(bool on, bool taken, bool rowIsNone) => on && !taken && !rowIsNone;
    public static bool ApplyAgain(bool on, int tries) => on && tries < ApplyAgainMax;
    public static int ApplyAgainDelayMs(int tries) => tries <= 0 ? 1000 : tries == 1 ? 2000 : tries == 2 ? 4000 : 8000;

    /// <summary>mp_w228_scene_follow: a clock sample of the partner for the scene this copy plays shows the partner plays it too,
    /// whatever was answered when it was claimed (the other half of run p1r-run4: the joiner's samples reached the host, which
    /// knew of no partner copy).</summary>
    public static bool PartnerByClock(bool followOn, bool mine, long ownPlayMs, long ownEndMs, byte partnerNow) =>
        followOn && mine && ownPlayMs > 0 && ownEndMs == 0 && partnerNow == 255;

    public static bool Follows(bool followOn, bool joinerHearsHost, bool thisIsHost, long ownPlayMs, long partnerRunsArrivedMs) =>
        followOn && joinerHearsHost ? true
        : followOn && thisIsHost ? false
        : Wo194Rules.IsFollower(ownPlayMs, partnerRunsArrivedMs);

    /// <summary>mp_w228_figure_as: an empty outfit read is normally a failed read and never sent (WO-59). While this game plays the
    /// other character it is the truth after two in a row (the story strips him; run p1m-look1 read 0 item classes for the whole
    /// stretch and the partner kept seeing the clothes of before).</summary>
    public static bool EmptyOutfitWorn(bool on, bool otherCharacter, int emptyReadsInARow) => on && otherCharacter && emptyReadsInARow >= 2;
    public static bool Carried(bool on, bool otherCharacter, long sinceStretchEndMs, bool hostCutsceneLately) =>
        on && (otherCharacter || (sinceStretchEndMs >= 0 && sinceStretchEndMs < StoryMovedWindowMs) || hostCutsceneLately);

    /// <summary>While the host plays another character, a seat, bed or work place is the other character's: this player's Henry
    /// takes none of them in the host's game. Run p1j-look1: the joiner's own story seated his Henry in the other character's
    /// seat; his figure owned that seat in the host's game and the host's own placement waited for it -- the story stood still.
    /// What goes out (the joiner) and what is applied (the host) is "nothing".</summary>
    public static ActivityState SeatInStretch(bool keepOn, bool otherCharacter, ActivityState a) =>
        keepOn && otherCharacter && (ActivityState.ObjectStance(a.Stance) || a.Unstance != ActivityState.NoUnstance) ? ActivityState.None : a;
    public static bool ListenPlaces(bool storyMoved, bool placedAlready, long sinceOfferMs, float distM, bool atOnce = false) =>
        storyMoved && !placedAlready && distM > ListenRangeM - 5f && (sinceOfferMs >= ListenPlaceAfterMs || atOnce && distM > ListenRangeM);
    public const float ListenRangeM = 30f;
    public const long BoardTtlMs = 30 * 60_000;
    /// <summary>A player placed by a scene is not judged for trespass this long.</summary>
    public const long PlacedExemptMs = 10_000;
    /// <summary>The host's scene holds a joiner who stood this near the host when it began.</summary>
    public const float HoldNearM = 60f;
    public const float WithHostM = 5f;
    public const double ClockWithinGameS = 120;

    /// <summary>The scene bus letter of this order: <c>H &lt;stage&gt; &lt;kind&gt; &lt;name&gt;</c> -- the host tells every stage of every
    /// scene of its game. Stage i ready (initialized), p plays, e content ended, f released or interrupted. Kind I in-game, R rendered,
    /// F fader, T text card, S skip-time.</summary>
    public const char StageReady = 'i', StagePlays = 'p', StageEnded = 'e', StageDone = 'f';

    public static char? StageCode(string engineStage) => engineStage switch
    {
        "OnCutsceneInitialized" => StageReady,
        "PlayCutscene" => StagePlays,
        "OnCutsceneEnd" => StageEnded,
        "ReleaseScene" or "Interrupt" => StageDone,
        _ => null,
    };

    public static char KindOf(string type) => type switch { "Ingame" => 'I', "Rendered" => 'R', "Fader" => 'F', "Text" => 'T', "SkipTime" => 'S', _ => '?' };
    public static string KindName(char k) => k switch { 'I' => "Ingame", 'R' => "Rendered", 'F' => "Fader", 'T' => "Text", 'S' => "SkipTime", _ => "?" };

    public static bool IsSceneName(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 96) return false;
        foreach (char c in s) if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')) return false;
        return true;
    }

    public static string StageText(char stage, string type, string name) => $"H {stage} {KindOf(type)} {name}";

    public static bool IsStageOp(string? text) => text is { Length: >= 7 } t && t[0] == 'H' && t[1] == ' ';

    /// <summary>The same letter: a joiner asks the host's clock ("H q clock"), the host answers with a reading made for it
    /// ("H c &lt;world seconds, ten digits&gt;"). The 2 s clock message moves a 10 s poll on by the ratio, which overstates a clock
    /// that stands in a scene or a dialogue (bench p1b-on1: by 105 to 250 game-s).</summary>
    public const string ClockAsk = "H q clock";
    public static string ClockText(uint t) => FormattableString.Invariant($"H c {t:D10}");
    public static bool TryParseClock(string? text, out uint t)
    {
        t = 0;
        return text is { Length: 14 } s && s.StartsWith("H c ", StringComparison.Ordinal)
            && uint.TryParse(s.AsSpan(4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out t);
    }
    /// <summary>What a true gap (this clock minus the host's, game-s) asks: -1 set forward, +1 set back, 0 leave.</summary>
    /// <summary>The gap out of a "clock gap +N game-s ..." text ("?" when the clocks were not read).</summary>
    public static string GapOf(string clockText)
    {
        var m = System.Text.RegularExpressions.Regex.Match(clockText ?? "", @"^clock gap ([+-]?\d+) game-s");
        return m.Success ? m.Groups[1].Value : "?";
    }
    public static int ClockAct(double gap) => gap < -ClockWithinGameS ? -1 : gap > ClockWithinGameS ? 1 : 0;

    public static bool TryParseStage(string? text, out char stage, out char kind, out string name)
    {
        stage = kind = '?'; name = "";
        if (!IsStageOp(text)) return false;
        var f = text!.Split(' ');
        if (f.Length != 4 || f[1].Length != 1 || f[2].Length != 1 || !IsSceneName(f[3])) return false;
        if (f[1][0] is not (StageReady or StagePlays or StageEnded or StageDone) || f[2][0] is not ('I' or 'R' or 'F' or 'T' or 'S' or '?')) return false;
        stage = f[1][0]; kind = f[2][0]; name = f[3];
        return true;
    }

    /// <summary>One machine's scenes by name, from its stages: this game's own (the log) or the host's (the bus).</summary>
    public sealed class Board
    {
        public readonly record struct Row(char Kind, char Stage, long AtMs, long ReadyMs, long PlayMs, long EndMs, long DoneMs);
        private readonly Dictionary<string, Row> _m = new(StringComparer.Ordinal);
        private readonly object _l = new();

        public void On(char stage, char kind, string name, long now)
        {
            lock (_l)
            {
                _m.TryGetValue(name, out Row r);
                bool fresh = stage == StageReady || r.Stage == StageDone || r.AtMs == 0;   // a new play of the same scene starts a new row
                if (fresh) r = new Row(kind, stage, now, 0, 0, 0, 0);
                r = stage switch
                {
                    StageReady => r with { Kind = kind, Stage = stage, AtMs = now, ReadyMs = now },
                    StagePlays => r with { Kind = kind, Stage = stage, AtMs = now, PlayMs = now },
                    StageEnded => r with { Kind = kind, Stage = stage, AtMs = now, EndMs = now, PlayMs = r.PlayMs == 0 ? now : r.PlayMs },
                    _ => r with { Kind = kind, Stage = StageDone, AtMs = now, DoneMs = now },
                };
                _m[name] = r;
                if (_m.Count > 64) foreach (var k in _m.Where(kv => now - kv.Value.AtMs > BoardTtlMs).Select(kv => kv.Key).ToList()) _m.Remove(k);
            }
        }

        public Row? Get(string name, long now)
        {
            lock (_l) return _m.TryGetValue(name, out Row r) && now - r.AtMs <= BoardTtlMs ? r : null;
        }

        /// <summary>Plays, or has ended and is not released yet.</summary>
        public bool Runs(string name, long now) => Get(name, now) is { Stage: StagePlays or StageEnded };
        /// <summary>Plays or played (this play of it).</summary>
        public bool Played(string name, long now) => Get(name, now) is { PlayMs: > 0 };

        /// <summary>The scene that runs (plays, or ended and not released), the one that began last; null with none.</summary>
        public (string Name, Row Row)? Running(long now, Func<char, bool>? kind = null)
        {
            lock (_l)
            {
                (string, Row)? best = null;
                foreach (var kv in _m)
                    if (kv.Value.Stage is StagePlays or StageEnded && now - kv.Value.AtMs <= BoardTtlMs && (kind is null || kind(kv.Value.Kind))
                        && (best is null || kv.Value.PlayMs > best.Value.Item2.PlayMs)) best = (kv.Key, kv.Value);
                return best;
            }
        }

        /// <summary>A scene of these kinds runs, or one began or ended within <paramref name="withinMs"/>.</summary>
        public bool Lately(long now, Func<char, bool> kind, long withinMs)
        {
            lock (_l)
            {
                foreach (var kv in _m)
                {
                    Row r = kv.Value;
                    if (now - r.AtMs > BoardTtlMs || !kind(r.Kind)) continue;
                    if (r.Stage is StagePlays or StageEnded) return true;
                    if ((r.PlayMs > 0 && now - r.PlayMs <= withinMs) || (r.EndMs > 0 && now - r.EndMs <= withinMs) || (r.DoneMs > 0 && now - r.DoneMs <= withinMs)) return true;
                }
                return false;
            }
        }

        /// <summary>The scene of these kinds whose play began last, running or over, within <paramref name="withinMs"/>.</summary>
        public (string Name, Row Row)? LastPlayed(long now, Func<char, bool> kind, long withinMs)
        {
            lock (_l)
            {
                (string, Row)? best = null;
                foreach (var kv in _m)
                    if (kv.Value.PlayMs > 0 && now - kv.Value.PlayMs <= withinMs && kind(kv.Value.Kind)
                        && (best is null || kv.Value.PlayMs > best.Value.Item2.PlayMs)) best = (kv.Key, kv.Value);
                return best;
            }
        }

        /// <summary>A scene whose content plays now (not ended).</summary>
        public string? Content(long now)
        {
            lock (_l) foreach (var kv in _m) if (kv.Value.Stage == StagePlays && now - kv.Value.AtMs <= BoardTtlMs) return kv.Key;
            return null;
        }

        /// <summary>A scene that became ready less than <paramref name="withinMs"/> ago and has not played.</summary>
        public string? Starting(long now, long withinMs)
        {
            lock (_l) foreach (var kv in _m) if (kv.Value.Stage == StageReady && now - kv.Value.AtMs < withinMs) return kv.Key;
            return null;
        }

        /// <summary>Every scene that still runs and whose last stage is older than <paramref name="beforeMs"/> is over (a load).</summary>
        public int CloseBefore(long beforeMs, long now)
        {
            lock (_l)
            {
                var ks = _m.Where(kv => kv.Value.Stage != StageDone && kv.Value.AtMs < beforeMs).Select(kv => kv.Key).ToList();
                foreach (var k in ks) _m[k] = _m[k] with { Stage = StageDone, AtMs = now, DoneMs = now };
                return ks.Count;
            }
        }

        public void Clear() { lock (_l) _m.Clear(); }
        public int Count { get { lock (_l) return _m.Count; } }
    }

    /// <summary>The DLL's read of the cutscene player's active scene (wo228.h, sub 3).</summary>
    public readonly record struct SceneView(bool Active, string Name, int HandlerState, bool Holds, int AutoPlay, int AutoFinish, int PlayerState, int FinishSignal, string Handler)
    {
        /// <summary>Ended, and waiting for a finish signal only its quest sends (C_CutsceneHandler state 4, AutoFinish off).</summary>
        public bool WaitsForFinish => Active && Holds && HandlerState == 4 && AutoFinish == 0;
        /// <summary>Ready, and waiting for a play signal only its quest sends (state 2, AutoPlay off).</summary>
        public bool WaitsForPlay => Active && Holds && HandlerState == 2 && AutoPlay == 0;
    }

    public static bool TryParseView(string? text, out SceneView v)
    {
        v = default;
        if (string.IsNullOrEmpty(text)) return false;
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = kv.IndexOf('=');
            if (eq > 0) d[kv[..eq]] = kv[(eq + 1)..];
        }
        if (!d.TryGetValue("active", out var a)) return false;
        int I(string k) => d.TryGetValue(k, out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : -1;
        v = new SceneView(a == "1", d.GetValueOrDefault("name", "-"), I("hstate"), I("holds") == 1, I("autoplay"), I("autofinish"), I("pstate"), I("finish"),
                          d.GetValueOrDefault("handler", "-"));
        return true;
    }

    public enum FinishAct { None, Wait, Finish }

    /// <summary>Item 1: a joiner's scene whose content ended. It is finished here only when the engine waits for a finish signal and the
    /// host's game is no longer in that scene (it finished it, or never ran it).</summary>
    public static FinishAct Finish(bool itIsTheActiveScene, SceneView v, bool hostRunsIt) =>
        !itIsTheActiveScene || !v.WaitsForFinish ? FinishAct.None : hostRunsIt ? FinishAct.Wait : FinishAct.Finish;

    /// <summary>Item 2: what a joiner's black shows of a scene, by what plays here -- never by a label alone. Null = no scene content.</summary>
    public static string? SceneContent(string? contentPlaysHere, string? startingHere, string? otherContent) =>
        contentPlaysHere is not null ? $"scene {contentPlaysHere} (its content plays here)"
        : startingHere is not null ? $"scene {startingHere} (it starts here)"
        : otherContent;

    /// <summary>Item 3: why this joiner is held with the plain line; null = not held. A scene this game shows (or is about to) is never a hold.</summary>
    public static string? HoldWhy(bool on, bool inHostWorld, bool otherCharacter, bool contentHere, bool startingHere, string? hostSceneNear, long hostSceneForMs)
    {
        if (!on || !inHostWorld || contentHere || startingHere) return null;
        if (otherCharacter) return "the host plays another character";
        if (hostSceneNear is not null && hostSceneForMs >= HoldAfterMs) return "the host's scene " + hostSceneNear;
        return null;
    }

    /// <summary>Item 5: a held, black or just-placed player is not judged for trespass; null = judged as ever.</summary>
    public static string? TrespassExempt(bool on, bool held, bool black, long sincePlacedMs, bool sceneHere, bool putHere = false, bool listening = false)
    {
        if (!on) return null;
        if (held) return "held for the partner's scene";
        if (sceneHere) return "in a scene";
        if (listening) return "listening to the partner's conversation";   // WO-236 (field 12-17 19:18: reported, and the arrest took him out of it)
        if (black) return "the screen is black";
        if (sincePlacedMs >= 0 && sincePlacedMs < PlacedExemptMs) return FormattableString.Invariant($"placed by a scene {sincePlacedMs / 1000.0:F1} s ago");
        // bench p1b-on1: the prison -- the scene put him in the cell beside the host; ten seconds later he was reported every 8 s
        if (putHere) return "a scene put him here and he has not left";
        return null;
    }

    // ---------------------------------------------------------------- Phase 5 mark 1: the partner at the bench (mp_w228_bench_pose)

    /// <summary>
    /// What the partner's figure plays while its player works at the alchemy bench or the anvil. The player's own idle fragments
    /// (AlchemyIdle, BlacksmithingAnvilIdle) are a first-person minigame's rest pose -- the work itself is the minigame's steps, which
    /// are not sent -- so the figure stood still for the whole stay (the field: AlchemyIdle held 447 s, the mark "animation for
    /// alchemy not playing"; the anvil's idle 189 s, "not synced animations"). The craftsman NPCs' own fragments of the same male
    /// database show the work: the apothecary at his bench, the smith forging. Never aligned at an object (WO-151 4.2): played where
    /// the figure stands, which is where its player stands. Off: the player's idle fragment, as before.
    /// </summary>
    public static Wo143Rules.MinigameShow? BenchShow(Wo143Rules.MinigameShow? show, bool on) => !on ? show : show switch
    {
        { Type: 3 } => new(3, "alchemy", "ApothecaryAlchemyIn", "", false, "ApothecaryAlchemy", "", false, "ApothecaryAlchemyOut", ""),
        { Type: 12 } => new(12, "smithing", "BlacksmithBehaviorForgingIn", "", false, "BlacksmithBehaviorForgingLoop", "", false, null, ""),
        _ => show,
    };

    /// <summary>Which of a player's minigame kinds show a body on his partner's figure, and what (the findings' list).</summary>
    public static string MinigamePose(byte type, bool benchPose) => type switch
    {
        1 => "the grindstone's own loop",
        2 => "none: the book's fragment needs the book object the figure does not hold",
        3 => benchPose ? "the apothecary's work at the bench" : "the player's rest pose only",
        4 => "a plain bend-and-pick clip",
        5 => "the lockpicking loop",
        6 => "the digging loop",
        7 => "seated at the table",
        12 => benchPose ? "the smith's forging" : "the player's rest pose only",
        8 or 9 or 10 or 11 or 13 => "none: no body loop of its own",
        _ => "none",
    };

    // ---------------------------------------------------------------- Phase 5 mark 2: the partner's dance (mp_w228_dance)

    /// <summary>A one-shot row of this name is the sending player's own fragment, for his figure here (native wo143_rules.h).</summary>
    public const string PlayerShotName = "@player";
    public const string PlayerShotStop = "-";

    /// <summary>
    /// What a "@player" row does here: "play" the fragment on the sender's figure (only the dances -- the rule the sender's DLL sends by),
    /// "stop" the figure's fragment, or null (the switch off, or a fragment this build does not show on a figure).
    /// </summary>
    public static string? PlayerShot(string fragment, bool on) =>
        !on ? null : fragment == PlayerShotStop ? "stop" : fragment.StartsWith("Party_Dancing", StringComparison.Ordinal) ? "play" : null;

    // ---------------------------------------------------------------- Phase 4: the starter's camera pump (mp_w228_cam)

    /// <summary>The wait between two polls of the starter's camera samples: 5 ms with the switch on (a cut travels sooner; the wait is
    /// <see cref="FineWait"/>'s, a real 5 ms), 33 ms as before.</summary>
    public static int CamPumpMs(bool on) => on ? 5 : 33;

    // ---------------------------------------------------------------- Phase 5 mark 4: a dead copy's body (mp_w228_body_watch)

    public const long BodyWatchFromMs = 6000, BodyWatchToMs = 600_000, BodyWatchEveryMs = 10_000;

    /// <summary>
    /// Whether a dead copy's body is looked for now: from six seconds after its death was applied here (the sweep's own first look)
    /// to ten minutes after, every ten seconds, until it was once told gone. A look only -- the check op reads.
    /// </summary>
    public static bool BodyWatchDue(bool on, long sinceDeathMs, long? sinceLastMs, bool toldGone) =>
        on && !toldGone && sinceDeathMs >= BodyWatchFromMs && sinceDeathMs <= BodyWatchToMs && (sinceLastMs is null || sinceLastMs >= BodyWatchEveryMs);

    // ---------------------------------------------------------------- Phase 5 mark 5: the partner's voice (mp_w228_voice)

    /// <summary>
    /// The entity that voices a joined conversation's line on this machine: the starter's figure for his own Henry ("@"), else the
    /// person of that name (the copy, or the host's own). Null: the switch off, or a name that is no plain entity name (never sent on).
    /// </summary>
    public static string? VoiceBody(string? speaker, byte starter, bool on)
    {
        if (!on || string.IsNullOrEmpty(speaker)) return null;
        if (speaker == "@") return Wo141Rules.AvatarName(starter);
        if (speaker.Length > 64) return null;
        foreach (char c in speaker) if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-' || c == '.')) return null;
        return speaker;
    }

    /// <summary>The Lua that follows the line's own call in the same console call ("" = nothing): the body's speech mode first, then the voice.</summary>
    public static string VoiceModeLua(string? body) =>
        body is null ? "" : $"; if KCD2MP_W228VoiceMode then KCD2MP_W228VoiceMode(\"{body}\") end";

    // ---------------------------------------------------------------- Phase 4: the conversation's depth of field (mp_w228_cam_dof)

    /// <summary>The mod's event "w228_dof" ("cid active focus_m range blur blend", the starter's game) as the conversation lane's text
    /// ("v1|cid|active|focus_m|range|blur|blend"); null = not such an event (nothing is sent).</summary>
    public static string? DofText(string? evt)
    {
        var f = (evt ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length != 6 || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cid) || f[1] is not ("0" or "1")) return null;
        if (!DofNumber(f[2], 100000f, out float d) || !DofNumber(f[3], 100000f, out float r) || !DofNumber(f[4], 1000f, out float b) || !DofNumber(f[5], 100000f, out float s)) return null;
        return string.Create(CultureInfo.InvariantCulture, $"v1|{cid}|{f[1]}|{d:0.##}|{r:0.##}|{b:0.##}|{s:0.##}");
    }

    public static bool TryParseDof(string? text, out int cid, out int active, out float focus, out float range, out float blur, out float blend)
    {
        cid = 0; active = 0; focus = 0; range = 0; blur = 0; blend = 0;
        var f = (text ?? "").Split('|');
        return f.Length == 7 && f[0] == "v1" && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cid) &&
               f[2] is "0" or "1" && int.TryParse(f[2], out active) && DofNumber(f[3], 100000f, out focus) && DofNumber(f[4], 100000f, out range) &&
               DofNumber(f[5], 1000f, out blur) && DofNumber(f[6], 100000f, out blend);
    }

    private static bool DofNumber(string s, float max, out float v) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && float.IsFinite(v) && v >= 0f && v <= max;

    /// <summary>The listener's call: the starter's depth of field for the shot his camera shows (numbers only, checked above).</summary>
    public static string DofLua(byte starter, int cid, int active, float focus, float range, float blur, float blend) =>
        string.Create(CultureInfo.InvariantCulture, $"if KCD2MP_W228Dof then KCD2MP_W228Dof({starter}, {cid}, {active}, {focus:0.##}, {range:0.##}, {blur:0.##}, {blend:0.##}) end");

    // ---------------------------------------------------------------- Phase 4: the bystanders (mp_w228_cam_hide)

    public const int HideMax = 24, HideNameMax = 63;

    /// <summary>A name that may go into the listener's script call: an NPC's own name in plain characters, never one of the mod's
    /// figures of the players and never a dialogue twin (the DLL's rule, checked again on both agents).</summary>
    public static bool HideNameOk(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > HideNameMax || s.StartsWith("kcd2mp_", StringComparison.Ordinal) || s.StartsWith("DialogTwin_", StringComparison.Ordinal)) return false;
        foreach (char c in s)
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.')) return false;
        return true;
    }

    /// <summary>A partner's figure in the starter's game: "kcd2mp_&lt;n&gt;", one to three digits (mp_w228_cam_self).</summary>
    public static bool FigureNameOk(string? s)
    {
        if (s is null || s.Length < 8 || s.Length > 10 || !s.StartsWith("kcd2mp_", StringComparison.Ordinal)) return false;
        for (int i = 7; i < s.Length; i++) if (s[i] < '0' || s[i] > '9') return false;
        return true;
    }

    private static bool HideNames(string text, out string[] names)
    {
        names = text.Length == 0 ? [] : text.Split(';');
        if (names.Length > HideMax || names.Distinct(StringComparer.Ordinal).Count() != names.Length) return false;
        foreach (string n in names) if (!HideNameOk(n) && !FigureNameOk(n)) return false;
        return true;
    }

    /// <summary>The listener's half of mp_w228_cam_self: his own figure's name taken out of the starter's list (in his own game
    /// that figure does not exist -- it is his own body); `self` says it was there.</summary>
    public static string[] HideWithoutSelf(string[] names, byte me, out bool self)
    {
        string mine = string.Create(CultureInfo.InvariantCulture, $"kcd2mp_{me}");
        self = Array.IndexOf(names, mine) >= 0;
        return self ? [.. names.Where(n => n != mine)] : names;
    }

    /// <summary>The DLL's answer to op 94 cmd 11: [seq:u32][count:u8][len:u16][text "name;name"]; null = not such an answer.</summary>
    public static (uint Seq, int Count, string Text)? ParseBystanders(byte[]? p)
    {
        if (p is null || p.Length < 7) return null;
        int len = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(5, 2));
        if (p.Length != 7 + len) return null;
        string text = System.Text.Encoding.ASCII.GetString(p, 7, len);
        if (!HideNames(text, out var names) || names.Length != p[4]) return null;
        return (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(0, 4)), names.Length, text);
    }

    /// <summary>The conversation lane's text: "v1|cid|name;name" (no name = everybody is in the starter's picture).</summary>
    public static string HideText(int cid, string names) => string.Create(CultureInfo.InvariantCulture, $"v1|{cid}|{names}");

    public static bool TryParseHide(string? text, out int cid, out string[] names)
    {
        cid = 0; names = [];
        var f = (text ?? "").Split('|');
        return f.Length == 3 && f[0] == "v1" && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cid) && cid >= 0 && HideNames(f[2], out names);
    }

    /// <summary>The listener's call: the names, checked above, as one plain string.</summary>
    public static string HideLua(byte starter, int cid, string[] names, bool selfOut = false) =>
        string.Create(CultureInfo.InvariantCulture, $"if KCD2MP_W228Hide then KCD2MP_W228Hide({starter}, {cid}, \"{string.Join(';', names)}\", {(selfOut ? 1 : 0)}) end");

    // ---------------------------------------------------------------- Phase 4: where the speakers stand (mp_w228_cam_pose)

    public const int PoseMax = 4;

    /// <summary>One speaker as the starter's dialogue shows him: the twin's place and heading under the speaker's own name ("Dude" =
    /// the starter's own player).</summary>
    public readonly record struct PoseRow(string Name, float X, float Y, float Z, float Yaw, string Frag = "", string Mood = "");

    /// <summary>WO-233 Phase 4 D: the mood the starter's dialogue set for the speaker's role ("tortureVictim": the game's own gesture variants
    /// of a prisoner hanging in chains), a fragment tag; "neutral" and the like are no tag and are not carried.</summary>
    public static bool MoodOk(string? s) => FragOk(s) && s!.Length <= 31 && s is not ("neutral" or "default" or "none");

    /// <summary>The host: each row with a fragment gets the mood of its speaker's role, when the dialogue set one.</summary>
    public static string WithMoods(string wire, Func<string, string?> moodOf)
    {
        if (!PoseRows(wire, out var rows) || rows.Length == 0) return wire;
        bool any = false;
        for (int i = 0; i < rows.Length; i++)
            if (FragOk(rows[i].Frag) && moodOf(rows[i].Name) is { } m && MoodOk(m)) { rows[i] = rows[i] with { Mood = m }; any = true; }
        return any ? PoseRowsWire(rows) : wire;
    }

    /// <summary>WO-233 Phase 4 D (mp_w233_twin_anim): the twin's whole-body fragment as the game names it ("ADLG_Listen"): letters,
    /// digits and the underscore, 1..47 (the DLL's wo203cam::frag_ok).</summary>
    public static bool FragOk(string? s) =>
        s is { Length: >= 1 and <= 47 } && s.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_');

    private static bool PoseNumber(string s, float lim, out float v)
    {
        v = 0;
        if (s.Length == 0 || s.Length > 14) return false;
        foreach (char c in s) if (!((c >= '0' && c <= '9') || c == '.' || c == '-')) return false;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && float.IsFinite(v) && MathF.Abs(v) <= lim;
    }

    private static bool PoseRows(string text, out PoseRow[] rows)
    {
        rows = [];
        if (text.Length == 0) return true;
        var parts = text.Split(';');
        if (parts.Length > PoseMax) return false;
        var list = new List<PoseRow>(parts.Length);
        foreach (string part in parts)
        {
            var f = part.Split(',');
            if ((f.Length is < 5 or > 7) || !HideNameOk(f[0])) return false;
            if (f.Length >= 6 && !FragOk(f[5])) return false;   // WO-233: the sixth field, the twin's fragment, a plain name or no field
            if (f.Length == 7 && !MoodOk(f[6])) return false;   // WO-233 Phase 4 D: the seventh, its role's mood
            foreach (var r in list) if (r.Name == f[0]) return false;
            if (!PoseNumber(f[1], 1e6f, out float x) || !PoseNumber(f[2], 1e6f, out float y) || !PoseNumber(f[3], 1e5f, out float z) || !PoseNumber(f[4], 7f, out float yaw)) return false;
            list.Add(new PoseRow(f[0], x, y, z, yaw, f.Length >= 6 ? f[5] : "", f.Length == 7 ? f[6] : ""));
        }
        rows = [.. list];
        return true;
    }

    public static string PoseRowsText(PoseRow[] rows) =>
        string.Join(';', rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Name},{r.X:0.00},{r.Y:0.00},{r.Z:0.00},{r.Yaw:0.000}")));

    /// <summary>WO-233: the rows as the lane carries them -- a row with the twin's fragment read has it as its sixth field.</summary>
    public static string PoseRowsWire(PoseRow[] rows) =>
        string.Join(';', rows.Select(r => string.Create(CultureInfo.InvariantCulture,
            $"{r.Name},{r.X:0.00},{r.Y:0.00},{r.Z:0.00},{r.Yaw:0.000}{(FragOk(r.Frag) ? "," + r.Frag + (MoodOk(r.Mood) ? "," + r.Mood : "") : "")}")));

    /// <summary>The DLL's answer to op 94 cmd 12: [seq:u32][count:u8][len:u16][text "name,x,y,z,yaw;..."]; null = not such an answer.</summary>
    public static (uint Seq, int Count, string Text)? ParsePoses(byte[]? p)
    {
        if (p is null || p.Length < 7) return null;
        int len = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(5, 2));
        if (p.Length != 7 + len) return null;
        string text = System.Text.Encoding.ASCII.GetString(p, 7, len);
        if (!PoseRows(text, out var rows) || rows.Length != p[4] || rows.Any(r => r.Mood.Length > 0)) return null;   // the DLL's rows: six fields at most
        return (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(0, 4)), rows.Length, PoseRowsWire(rows));
    }

    /// <summary>The conversation lane's text: "v1|cid|name,x,y,z,yaw;..." (no row = no twin stands in the starter's game); "v2|..." when a
    /// row carries the twin's fragment as a sixth field (WO-233 Phase 4 D).</summary>
    public static string PoseText(int cid, string rows) =>
        string.Create(CultureInfo.InvariantCulture, $"{(rows.Split(';').Any(r => r.Count(c => c == ',') == 6) ? "v3" : rows.Split(';').Any(r => r.Count(c => c == ',') == 5) ? "v2" : "v1")}|{cid}|{rows}");

    public static bool TryParsePose(string? text, out int cid, out PoseRow[] rows)
    {
        cid = 0; rows = [];
        var f = (text ?? "").Split('|');
        return f.Length == 3 && f[0] is "v1" or "v2" or "v3" && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cid) && cid >= 0 && PoseRows(f[2], out rows)
               && (f[0] != "v1" || rows.All(r => r.Frag.Length == 0)) && (f[0] == "v3" || rows.All(r => r.Mood.Length == 0));
    }

    /// <summary>The listener's call: the rows, every name and number checked above, written out again by this agent.</summary>
    public static string PoseLua(byte starter, int cid, PoseRow[] rows) =>
        string.Create(CultureInfo.InvariantCulture, $"if KCD2MP_W228Pose then KCD2MP_W228Pose({starter}, {cid}, \"{PoseRowsText(rows)}\") end");

    // ---------------------------------------------------------------- Phase 4: the conversation camera's measure (mp_w228_cam_probe)

    /// <summary>One row of the DLL's probe (op 94 cmd 10): the frame's rendered view on that machine's own clock (QPC ms).</summary>
    public readonly record struct CamRow(long T, byte Role, byte Flags, float X, float Y, float Z, float Qx, float Qy, float Qz, float Qw, float Fov,
                                         float Ax, float Ay, float Az, float Yaw);
    public const int CamRowBytes = 8 + 2 + 12 * 4;

    public static List<CamRow> ParseCamRows(byte[] p)
    {
        var rows = new List<CamRow>();
        if (p.Length < 1 || p.Length != 1 + p[0] * CamRowBytes) return rows;
        for (int i = 0, o = 1; i < p[0]; i++, o += CamRowBytes)
        {
            int at = o;
            float F(int k) => System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(p.AsSpan(at + 10 + 4 * k, 4));
            rows.Add(new CamRow(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(p.AsSpan(o, 8)), p[o + 8], p[o + 9],
                                F(0), F(1), F(2), F(3), F(4), F(5), F(6), F(7), F(8), F(9), F(10), F(11)));
        }
        return rows;
    }

    /// <summary>The row as the log keeps it: one line a reader and tools/ scripts both parse.</summary>
    public static string CamLine(CamRow r, string cid) => FormattableString.Invariant(
        $"W228-CAM r={(r.Role == 1 ? 'S' : 'L')} cid={cid} t={r.T} f={r.Flags} p={r.X:F3},{r.Y:F3},{r.Z:F3} q={r.Qx:F5},{r.Qy:F5},{r.Qz:F5},{r.Qw:F5} fov={r.Fov:F4} a={r.Ax:F3},{r.Ay:F3},{r.Az:F3} yaw={r.Yaw:F4}");

    public const string HoldLineOld = "Your partner is in a scene. You are held until it ends.";
    public const string HoldLine = "Your partner is in a part of the story your game cannot show. You are brought to them when it ends.";

    // ---------------------------------------------------------------- Phase 2: the rejoin (mp_w228_join_fight)
    //
    // The field: the host loaded a save; the joiner's join waited 141 s on "fight" -- two of the host's NPCs fought each other, the mirror
    // kept their copies in the joiner's skirmish, and the host's world was held for the join, so that fight could never end. MP-W177's gate
    // protects a load from a fight that is still running in this game (a load in the middle of one once locked a weapon); what it needs is
    // that no fight runs HERE when the load starts. So: a fight that is not this player's is ended here the mod's way (as mp_unstuck does)
    // and the load goes when this game's own combat flags are down; a join does that for every fight, because the world it leaves is the
    // one the host has already replaced. A real fight of this player's still holds any other load, as before.

    /// <summary>A join's wait at the gate is never longer than this (the bar: "listed" to the load's start under 15 s).</summary>
    public const int JoinFightBoundMs = 12_000;
    /// <summary>Another load's wait for a fight that is not this player's, after it was ended here.</summary>
    public const int NotMineBoundMs = 6_000;
    /// <summary>The gate's own quiet after a hit (Wo177Rules.QuietAfterHitS).</summary>
    public const int HitQuietMs = 10_000;

    /// <summary>The Lua's answer in full (KCD2MP_W228LoadWhat): what this game's own combat flags say, and whose.</summary>
    public readonly record struct LoadView(bool World, bool SelfMode, bool SelfDanger, string Figures, long HitMs, long FigureHitMs)
    {
        public bool SelfFight => SelfMode || SelfDanger;
        public bool FigureFight => Figures != "-";
        public bool EngineFight => SelfFight || FigureFight;
        public bool SelfHitFresh => HitMs >= 0 && HitMs < HitQuietMs;
        public bool HitFresh => SelfHitFresh || (FigureHitMs >= 0 && FigureHitMs < HitQuietMs);
        public string Text => FormattableString.Invariant($"self_mode={(SelfMode ? 1 : 0)} self_danger={(SelfDanger ? 1 : 0)} figures={Figures} hit_ms={HitMs} figure_hit_ms={FigureHitMs}");
    }

    /// <summary>"&lt;why&gt; world=0|1 m=0|1 d=0|1 figs=-|0,2 hit=&lt;ms|-1&gt; fighit=&lt;ms|-1&gt;".</summary>
    public static bool TryParseLoad(string? arg, out string why, out LoadView v)
    {
        why = ""; v = default;
        var f = (arg ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length != 7) return false;
        static bool Bit(string s, string key, out bool b) { b = false; if (s.Length != key.Length + 2 || !s.StartsWith(key + "=", StringComparison.Ordinal) || s[^1] is not ('0' or '1')) return false; b = s[^1] == '1'; return true; }
        static bool Num(string s, string key, out long n) { n = -1; return s.StartsWith(key + "=", StringComparison.Ordinal) && long.TryParse(s.AsSpan(key.Length + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) && n >= -1; }
        if (f[0].Length is 0 or > 24 || !f[0].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return false;
        if (!Bit(f[1], "world", out bool world) || !Bit(f[2], "m", out bool m) || !Bit(f[3], "d", out bool d)) return false;
        if (!f[4].StartsWith("figs=", StringComparison.Ordinal)) return false;
        string figs = f[4][5..];
        if (figs.Length is 0 or > 20 || !(figs == "-" || figs.All(c => char.IsAsciiDigit(c) || c == ','))) return false;
        if (!Num(f[5], "hit", out long hit) || !Num(f[6], "fighit", out long fighit)) return false;
        why = f[0]; v = new LoadView(world, m, d, figs, hit, fighit);
        return true;
    }

    public enum LoadAct
    {
        /// <summary>Nothing runs here: the load is issued.</summary>
        Go,
        /// <summary>This game's fights end the mod's way now (once), then the flags are waited out.</summary>
        EndFights,
        Wait,
        /// <summary>The bounded wait is over: the load is issued, with what was still up written down.</summary>
        GoBound,
        /// <summary>A real fight of this player's that never ended: nothing is loaded (WO-177's three minutes).</summary>
        GiveUp,
    }

    /// <summary>
    /// One turn of the gate. <paramref name="mine"/>: the host's world says an NPC fights this player, a duel runs, or this game runs a
    /// hostile's fight itself. A hit on this player within the gate's quiet makes any fight his.
    /// </summary>
    public static (LoadAct Act, string What) LoadStep(bool join, LoadView v, bool mine, bool ended, long sinceEndedMs, long waitedMs)
    {
        if (!v.World) return (LoadAct.Go, "no world");
        bool fight = v.EngineFight, hit = v.HitFresh;
        if (!fight && !hit) return (LoadAct.Go, "nothing runs here");
        bool my = mine || v.SelfHitFresh;
        string what = fight ? (my ? "this player's own fight" : "a fight that is not this player's") : "a hit a moment ago";
        if (join)
        {
            if (fight && !ended) return (LoadAct.EndFights, what);
            if (waitedMs >= JoinFightBoundMs) return (LoadAct.GoBound, what);
            return (LoadAct.Wait, fight ? what + " (ended here, its flags are still up)" : what);
        }
        if (fight && !my)
        {
            if (!ended) return (LoadAct.EndFights, what);
            if (sinceEndedMs >= NotMineBoundMs) return (LoadAct.GoBound, what);
            return (LoadAct.Wait, what + " (ended here, its flags are still up)");
        }
        if (waitedMs >= Wo177Rules.MaxWaitMs) return (LoadAct.GiveUp, what);
        return (LoadAct.Wait, what);
    }

    /// <summary>The word the host's line shows while its partner's join waits at the gate (letters only: W203's join progress takes a word).</summary>
    public const string WhereEndsFight = "endsfight", WhereAfterHit = "afterhit";

    /// <summary>The host's line for a joiner's progress word; null = the older words (menu, world, loading ...).</summary>
    public static string? WaitingOnText(string where, int secs) => where switch
    {
        WhereEndsFight => FormattableString.Invariant($"is ending a fight in the world they are leaving ({secs} s) -- their load starts when it is over"),
        WhereAfterHit => FormattableString.Invariant($"was hit a moment ago ({secs} s) -- their load starts in a few seconds"),
        _ => null,
    };
}
