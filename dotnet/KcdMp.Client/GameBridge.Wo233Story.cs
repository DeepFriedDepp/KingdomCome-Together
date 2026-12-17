// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-233 Phase 2 (mp_w233_story_host): a story conversation the joiner's step starts is played by the host's world, and the joiner leads it.
//
// The 0.67.0 field (12-15, 20:24:11): the joiner's step "trialog_s_bergovem" was replayed in the host's world, the host's gate refused the
// forced report there (host-dialogue DialogueStarter), the joiner's own game played it with copies of Bergov and Ptacek, and the host
// listened to a talk whose people his own world did not have in place. Now:
//   the DLL (wo200.cpp)  the host's gate lets the forced dialogue of the joiner's replayed step run (W233-LED, event 10) and holds it until
//                        the joiner is beside the host (WO-231's hold); the joiner's gate holds his own copy (W233-HOLD, event 9)
//   this file, the host  tells the joiner which conversation his world plays (bus letter V); when it starts, the joiner's answers are the
//                        ones the host's game takes (wo233_dlg.cpp: the leader's pick through the game's own moves and confirm, the host's
//                        own confirm and skip held) until the leader has not answered for 30 s or does not listen
//   this file, the joiner drops his held copy when the host's word for it came, or plays it himself when no word came in 8 s
// Log tags: W233-STORY, W233-LEAD, W233-DLG.
public partial class GameBridge
{
    private sealed class W233Held { public string Path = ""; public uint Hash, Closure; public long AtMs; public int Told; }
    private readonly ConcurrentDictionary<uint, W233Held> _w233Held = new();
    private readonly ConcurrentDictionary<uint, long> _w233Notices = new();
    private long _w233LastHoldMs = -1, _w233LedChanges;
    private long _w233HoldsIn, _w233DropsAsked, _w233RunsAsked, _w233DoneDrop, _w233DoneRun, _w233NoticesIn, _w233NoticesOut, _w233LedEvents;

    private sealed class W233Led
    {
        public int Cid;
        public byte Leader;
        public string Path = "";
        public long StartMs;
        public bool NativeOn, HostMay;
        public int DecId = -1;
        public long DecAtMs = -1;
        public int PickRow = -1;
        public long PickAtMs;
        public long Picks, HostHeld, HostMays;
        public long EndMs = -1;
        public string[] Npcs = [];   // the talk's NPCs (its head line), for a chosen line's reputation in the leader's game
    }
    private long _w233RewardsCarried, _w233RewardsIn, _w233LinesCarried, _w233LinesIn, _w233LinesUnmapped, _w233LedNeverStarted;

    // ---- w233_scene_seat: a partner's new seat waits while this game's own scene plays or positions ----------------------------------
    private readonly ConcurrentDictionary<byte, ActivityState> _w233SeatWaiting = new();
    private long _w233SeatsWaited, _w233SeatsTaken;

    /// <summary>True: the row waits (kept for the scene's release). Called before the row is stored or applied.</summary>
    private bool Wo233SeatWaits(byte peer, ActivityState had, ActivityState want)
    {
        if (!Wo233Rules.SeatWaitsForScene(W233On("w233_scene_seat"), Wo233SceneHoldsSeats(), had, want))
        {
            _w233SeatWaiting.TryRemove(peer, out _);   // a later row that is no new seat, or no scene any more: it is the one that counts
            return false;
        }
        bool first = !_w233SeatWaiting.ContainsKey(peer);
        _w233SeatWaiting[peer] = want;
        if (first)
        {
            long n = Interlocked.Increment(ref _w233SeatsWaited);
            Console.WriteLine($"W233-SEAT player {peer}: {want} waits -- this game's own scene ({string.Join(", ", _w151Scenes.Keys)}) plays or positions; taken at its release [n={n}]");
        }
        return true;
    }

    /// <summary>A scene of this game plays (its content, up to <see cref="Wo233Rules.SeatSceneMaxMs"/>) or positions its people (content over,
    /// not positioned, up to the guard's give-up).</summary>
    private bool Wo233SceneHoldsSeats()
    {
        if (_w151Scenes.IsEmpty) return false;
        long now = Environment.TickCount64;
        foreach (var s in _w151Scenes.Values)
            if (s.EndAtMs == 0 ? now - s.PlayAtMs < Wo233Rules.SeatSceneMaxMs : !s.Positioned && now - s.EndAtMs < (long)(SceneMaxS * 1000)) return true;
        return false;
    }

    /// <summary>A scene positioned, released or given up: the seats that waited for it are taken now, once no scene of this game holds them.</summary>
    private async Task Wo233SeatsAfterSceneAsync()
    {
        if (_w233SeatWaiting.IsEmpty || Wo233SceneHoldsSeats()) return;
        foreach (var (peer, a) in _w233SeatWaiting.ToArray())
        {
            if (!_w233SeatWaiting.TryRemove(peer, out _)) continue;
            Interlocked.Increment(ref _w233SeatsTaken);
            Console.WriteLine($"W233-SEAT player {peer}: {a} taken now -- this game's scene was released");
            var row = new List<ActivityRow> { new(peer, "", a) };
            try
            {
                if (W141Host) await Wo141OnRowsAsync(Protocol.ActivityPeerDown, peer, Protocol.ActivityKindPlayer, row);
                else if (W141Joiner) await Wo141OnRowsAsync(Protocol.ActivityHostDown, 0, Protocol.ActivityKindPlayer, row);
            }
            catch (Exception ex) { Console.WriteLine($"W233-SEAT player {peer}: not taken after the scene: {ex.Message}"); }
        }
    }

    /// <summary>Item 5 (the host): the rewards its gate refused for the host's Henry in the conversation the joiner leads go to the leader's
    /// game -- taken from the DLL every second while it plays and for <see cref="Wo233Rules.RewardTailMs"/> after its end.</summary>
    private async Task Wo233CarryRewardsAsync(W233Led led)
    {
        if (!W233On("w233_story_reward")) return;
        while (true)
        {
            await Task.Delay(1000);
            long end;
            lock (_w233Lock) end = led.EndMs;
            string? reply = null;
            try
            {
                var r = await _combat.Wo163Async(Protocol.Wo228Op, new byte[] { W233Switch.Wo228SubReward, 0 });
                reply = r is { Ok: true } x ? Encoding.ASCII.GetString(x.Payload) : null;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or ObjectDisposedException) { }
            foreach (string path in Wo233Rules.RewardPaths(reply))
            {
                if (Wo233Rules.TryParseLineRecord(path, out string dlg, out string seq, out string role))
                {
                    // a chosen line's speech XP and reputation (the DLL kept them from the host's Henry): the role's NPC from the talk's map
                    _w204Roles.TryGetValue(led.Cid, out var roles);
                    var (target, npcs) = Wo233Rules.LineTarget(role, roles, led.Npcs);
                    if (target == "?" && role != "?") Interlocked.Increment(ref _w233LinesUnmapped);
                    Interlocked.Increment(ref _w233LinesCarried);
                    Console.WriteLine($"W233-REWARD host: line {seq} of {dlg} (reputation to role {role} = {target}) is the leader's (player {led.Leader}) -- sent to his game");
                    await Wo179SendAsync(Wo233Rules.LineText(dlg, seq, target, npcs), led.Leader == 0xFF ? null : led.Leader);
                    continue;
                }
                Interlocked.Increment(ref _w233RewardsCarried);
                Console.WriteLine($"W233-REWARD host: {path} is the leader's (player {led.Leader}) -- sent to his game");
                await Wo179SendAsync(Wo233Rules.RewardText(path), led.Leader == 0xFF ? null : led.Leader);
            }
            if (end >= 0 && Environment.TickCount64 - end > Wo233Rules.RewardTailMs) return;
            if (Environment.TickCount64 - led.StartMs > 30 * 60_000) return;   // a bound: no conversation plays half an hour
        }
    }

    /// <summary>Item 5 (the leader): a line he chose in the host's world -- his own game gives its speech XP and reputation change.</summary>
    private async Task Wo233GiveLineAsync(byte src, string job)
    {
        if (!W137Joiner || !W233On("w233_story_reward")) return;
        Interlocked.Increment(ref _w233LinesIn);
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo228Op, Wo233Rules.HostedBody(W233Switch.Wo228SubReward, 2, job));
            Console.WriteLine($"W233-REWARD leader: line {job} from player {src}'s world is this player's -- {(r is { Ok: true } ? "given here on the game's next frame (the DLL's W233-REWARD leader line says how)" : "NOT given: no answer from the DLL")}");
        }
        catch (Exception ex) { Console.WriteLine($"W233-REWARD leader: line {job} not given: {ex.Message}"); }
    }

    /// <summary>Item 5 (the leader): a reward of the conversation this player led in the host's world -- his own game gives it.</summary>
    private async Task Wo233GiveRewardAsync(byte src, string path)
    {
        if (!W137Joiner || !W233On("w233_story_reward")) return;
        Interlocked.Increment(ref _w233RewardsIn);
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo228Op, Wo233Rules.HostedBody(W233Switch.Wo228SubReward, 1, path));
            Console.WriteLine($"W233-REWARD leader: {path} from player {src}'s world is this player's -- {(r is { Ok: true } ? "given here (on the game's next frame)" : "NOT given: no answer from the DLL")}");
        }
        catch (Exception ex) { Console.WriteLine($"W233-REWARD leader: {path} not given: {ex.Message}"); }
    }
    private readonly object _w233Lock = new();
    private (string Path, uint Closure, long AtMs)? _w233LedPending;
    private W233Led? _w233Led;
    private long _w233LedTalks, _w233LedPicks, _w233LedHostHeld, _w233LedHostMays, _w233LedSkips, _w233SkipsIgnored, _w233SkipsSent;
    private long _w233BringsSent, _w233BringsIn, _w233Brought, _w233BringRefused;
    private int _w233Bringing;
    private long _w233BringStartMs, _w233ListenAtOnce;

    private bool W233StoryOn => W233On("w233_story_host");

    // ================================================================ the joiner

    /// <summary>Event 9: this joiner's copy of the story conversation his step started is held in his game.</summary>
    private async Task Wo233OnHoldAsync(uint closure, string port, string path)
    {
        Interlocked.Increment(ref _w233HoldsIn);
        Volatile.Write(ref _w233LastHoldMs, Environment.TickCount64);
        uint h = Wo233Rules.PathHash(path);
        var held = new W233Held { Path = path, Hash = h, Closure = closure, AtMs = Environment.TickCount64 };
        _w233Held[h] = held;
        long noticeAgo = _w233Notices.TryGetValue(h, out long at) ? Environment.TickCount64 - at : -1;
        Console.WriteLine(FormattableString.Invariant($"W233-STORY this joiner's copy of {path} :: {port} is held (closure {closure:X8}){(noticeAgo >= 0 ? $" -- the host's word for it came {noticeAgo / 1000.0:F1} s ago" : " -- waiting for the host's word")}"));
        // item 2: he will be brought beside the host inside the host's fade (~9 s). Off the horse NOW, not when the bring comes: the 0.67.2
        // bench (p2-rj2) took 8.5 s to dismount after the bring and placed him 2 s after the first line.
        if (W233StoryOn) _ = Task.Run(Wo233DismountAsync);
        await Wo233DecideHeldAsync(held);
    }

    private int _w233Dismounting;

    /// <summary>Item 2: the leader off his horse (the game's own dismount, WO-114). True = not mounted (any more).</summary>
    private async Task<bool> Wo233DismountAsync()
    {
        bool fresh = LuaBusyFresh(out _, out bool mounted);
        if (!mounted) return true;
        if (Interlocked.CompareExchange(ref _w233Dismounting, 1, 0) != 0)
        {
            for (int i = 0; i < 40 && Volatile.Read(ref _w233Dismounting) != 0; i++) await Task.Delay(100);   // the other call's result
            LuaBusyFresh(out _, out bool still);
            return !still;
        }
        try
        {
            long t0 = Environment.TickCount64;
            bool off = false, answered = false;
            // p2-rj2: the "mounted" the agent held was stale (his ride had ended 4 s before; the busy frames were late) and the joiner's
            // console answered each ask late: 8.5 s of asks for a player on foot. One ask (it also starts the game's own dismount); no answer
            // with stale data = on foot as far as anything fresh says; a "yes" is asked again while the dismount plays (at most 8 s).
            for (int i = 0; i < 16 && !off && Environment.TickCount64 - t0 < 8000; i++)
            {
                string r = await AskModAsync("KCD2MP_Wo114Dismount", 1500);
                if (r.Contains("mounted=", StringComparison.Ordinal)) answered = true;
                off = r.Contains("mounted=no", StringComparison.Ordinal);
                if (!answered && !fresh) { off = true; break; }
                if (!off) await Task.Delay(250);
            }
            Console.WriteLine($"W233-BRING dismounted for the conversation this joiner leads: {(off ? answered ? "yes" : "assumed (no answer, nothing fresh says mounted)" : "NO")} ({Environment.TickCount64 - t0} ms)");
            return off;
        }
        finally { Volatile.Write(ref _w233Dismounting, 0); }
    }

    private async Task Wo233DecideHeldAsync(W233Held held)
    {
        long now = Environment.TickCount64;
        long noticeAgo = _w233Notices.TryGetValue(held.Hash, out long at) ? now - at : -1;
        bool? run = W233StoryOn ? Wo233Rules.HeldFate(now - held.AtMs, noticeAgo) : true;
        if (run is null || Interlocked.CompareExchange(ref held.Told, 1, 0) != 0) return;
        byte mode = run.Value ? (byte)1 : (byte)0;
        Interlocked.Increment(ref (run.Value ? ref _w233RunsAsked : ref _w233DropsAsked));
        var r = await _combat.Wo163Async(Protocol.Wo228Op, Wo233Rules.HostedBody(W233Switch.Wo228SubHosted, mode, held.Path));
        string reply = r is { Ok: true } x ? Encoding.ASCII.GetString(x.Payload) : "NO ANSWER from the DLL";
        Console.WriteLine(FormattableString.Invariant($"W233-STORY {(run.Value ? "plays this joiner's own copy" : "drops this joiner's copy -- the host's world plays it")}: {held.Path} ({(now - held.AtMs) / 1000.0:F1} s held{(run.Value ? (W233StoryOn ? ", no word from the host" : ", mp_w233_story_host is off") : "")}) [{reply}]"));
    }

    /// <summary>The scene bus's letter V in (the joiner): the host's world plays this conversation.</summary>
    private void Wo233OnBus(byte src, string text)
    {
        if (Wo233Rules.TryParseSkip(text, out int skipCid)) { Wo233OnLeaderSkip(src, skipCid); return; }
        if (Wo233Rules.TryParseReward(text, out string rewardPath)) { _ = Wo233GiveRewardAsync(src, rewardPath); return; }
        if (Wo233Rules.TryParseLine(text, out string lineJob)) { _ = Wo233GiveLineAsync(src, lineJob); return; }
        if (Wo233Memory.TryParse(text, out string memPath, out string memName)) { _ = Wo233MemoryOnBusAsync(src, memPath, memName); return; }
        if (Wo233Rules.TryParseBring(text, out float bx, out float by, out float bz)) { Wo233OnBring(src, bx, by, bz); return; }
        if (!Wo233Rules.TryParseLed(text, out uint hash, out uint closure, out string tail)) { Interlocked.Increment(ref _w164Malformed); return; }
        Interlocked.Increment(ref _w233NoticesIn);
        long now = Environment.TickCount64;
        _w233Notices[hash] = now;
        foreach (var kv in _w233Notices) if (now - kv.Value > 2 * Wo233Rules.NoticeKeepMs) _w233Notices.TryRemove(kv.Key, out _);
        bool held = _w233Held.TryGetValue(hash, out var h);
        Console.WriteLine(FormattableString.Invariant($"W233-STORY the host's world plays the conversation {tail} (closure {closure:X8}, from player {src}){(held ? " -- this joiner's held copy is dropped" : " -- this joiner's copy is dropped when it comes")}"));
        if (held) _ = Wo233DecideHeldAsync(h!);
    }

    /// <summary>Item 2 (the joiner): the host's Henry stands where the conversation this joiner leads plays -- this player is put beside him
    /// now, inside its fade and before its first line (bench p2-rj1: the scene follow came 5 s after the first line, when this player
    /// already listened, and WO-231's "nothing moves a player in a conversation" kept him 129 m away for the whole report).</summary>
    private void Wo233OnBring(byte src, float x, float y, float z)
    {
        if (!W137Joiner) return;
        Interlocked.Increment(ref _w233BringsIn);
        if (!W233StoryOn) { Console.WriteLine("W233-BRING the host's world plays the conversation this joiner leads -- mp_w233_story_host is off here: not brought"); return; }
        if (W233On("w233_join_first"))
        {
            // the host's word carries his place after the fade; WO-231's wait for the same conversation named his place before it
            Volatile.Write(ref _w233BringStartMs, Environment.TickCount64);
            if (_w231BringTo is not null) { _w231BringTo = null; Console.WriteLine("W233-BRING the partner's WO-231 wait is superseded: this bring places beside the host"); }
        }
        _ = Task.Run(async () =>
        {
            if (Interlocked.CompareExchange(ref _w233Bringing, 1, 0) != 0) return;
            try
            {
                for (int i = 0; i < 40 && (W179NotInWorld || _where is GameWhere.Loading or GameWhere.Menu); i++) await Task.Delay(250);
                float d = Dist3(Wo231Me(), (x, y, z));
                if (d <= 3f) { Console.WriteLine(FormattableString.Invariant($"W233-BRING already beside the host ({d:F1} m) for the conversation this joiner leads: not moved")); return; }
                if (!await Wo233DismountAsync()) Console.WriteLine("W233-BRING still mounted: brought anyway");
                foreach (int waitMs in new[] { 0, 1000, 2000 })
                {
                    if (waitMs > 0) await Task.Delay(waitMs);
                    _w179OwnMoveMs = Environment.TickCount64;
                    Wo228NotePlaced();   // bench p2-rj5..7 were saved from a trespass only by the black screen
                    var pr = await W229PlaceAsync(x, y, z, 1.5f, "the conversation this joiner leads in the host's world (WO-233)");
                    Wo228NotePlaced();
                    if (pr is { Ok: true })
                    {
                        Interlocked.Increment(ref _w233Brought);
                        Console.WriteLine(FormattableString.Invariant($"W233-BRING brought beside the host for the conversation this joiner leads: {d:F0} m -> ({pr.After[0]:F1}, {pr.After[1]:F1}, {pr.After[2]:F1}) (from player {src})"));
                        return;
                    }
                }
                Interlocked.Increment(ref _w233BringRefused);
                Console.WriteLine(FormattableString.Invariant($"W233-BRING NOT brought beside the host ({d:F0} m): the ground at ({x:F1}, {y:F1}, {z:F1}) refused three times"));
            }
            catch (Exception ex) { Console.WriteLine($"W233-BRING failed: {ex.GetType().Name}: {ex.Message}"); }
            finally { Volatile.Write(ref _w233Bringing, 0); }
        });
    }

    /// <summary>Event 11 (the joiner): his held copy was dropped or played (a = "drop" | "run off|bound|word").</summary>
    private void Wo233OnHeldDone(uint closure, string a, string path)
    {
        uint h = Wo233Rules.PathHash(path);
        _w233Held.TryRemove(h, out var held);
        Interlocked.Increment(ref (a == "drop" ? ref _w233DoneDrop : ref _w233DoneRun));
        Console.WriteLine(FormattableString.Invariant($"W233-STORY the DLL {(a == "drop" ? "dropped" : "played")} this joiner's copy of {path} ({a}){(held is not null ? $", {(Environment.TickCount64 - held.AtMs) / 1000.0:F1} s after its hold" : "")}"));
    }

    /// <summary>Item 5 (the joiner): a host change made by the conversation this joiner leads in the host's world -- its rewards and money
    /// are given in this game (the DLL's mirror-led apply).</summary>
    private bool Wo233LedChange(QuestChange c)
    {
        long held = Volatile.Read(ref _w233LastHoldMs);
        bool mine = Wo233Rules.LedChangeIsMine(W137Joiner, W233StoryOn, c.InClosure, c.Closure, held < 0 ? -1 : Environment.TickCount64 - held);
        if (mine && Interlocked.Increment(ref _w233LedChanges) <= 40)
            Console.WriteLine(FormattableString.Invariant($"W233-REWARD host change #{c.Seq} {c.Path} :: {c.Port} came from the conversation this joiner leads (closure {c.Closure:X8}): its rewards are his here"));
        return mine;
    }

    // ================================================================ the host

    /// <summary>Event 10 (the host): his gate let the forced conversation of the joiner's replayed step run in his world.</summary>
    private async Task Wo233OnLedAsync(uint closure, string a, string path)
    {
        Interlocked.Increment(ref _w233LedEvents);
        lock (_w233Lock) _w233LedPending = (path, closure, Environment.TickCount64);
        string text = Wo233Rules.LedText(path, closure);
        Console.WriteLine(FormattableString.Invariant($"W233-LEAD the host's world plays {path} (closure {closure:X8}, {a}) -- the joiner leads it; told to the joiner"));
        Interlocked.Increment(ref _w233NoticesOut);
        await Wo179SendAsync(text);
    }

    /// <summary>Item 2 (the host): his Henry jumped while a conversation the joiner leads waits for its start in his world -- its own fader
    /// put him where it plays. The leader is told the place at once (bus letter V b), so he stands there before the first line.</summary>
    private void Wo233OnHostJump(float fx, float fy, float tx, float ty, float tz)
    {
        if (!W137Host || !W233StoryOn) return;
        (string Path, uint Closure, long AtMs)? pend;
        lock (_w233Lock) pend = _w233LedPending;
        if (pend is not { } p || Environment.TickCount64 - p.AtMs > Wo233Rules.LedStartMs) return;
        float d = Wo179Rules.Dist2D(fx, fy, tx, ty);
        if (d < Wo233Rules.BringJumpM) return;
        byte leader = Wo233LeaderOf(p.Closure);
        Interlocked.Increment(ref _w233BringsSent);
        Console.WriteLine(FormattableString.Invariant($"W233-BRING the host's Henry was moved {d:F0} m ({(_w179Faded ? "under a fader" : "no fader")}) while the conversation the joiner leads waits for its start: player {leader} is brought to ({tx:F1}, {ty:F1}, {tz:F1})"));
        _ = Wo179SendAsync(Wo233Rules.BringText(tx, ty, tz), leader == 0xFF ? null : leader);
    }

    /// <summary>Is a led conversation waiting for its start in this host's world (WO-231's bring: the leader beside the host, not "near").</summary>
    private bool Wo233LedPendingFor(string path)
    {
        lock (_w233Lock)
            return W233StoryOn && _w233LedPending is { } p && p.Path == path && Environment.TickCount64 - p.AtMs <= Wo233Rules.LedStartMs;
    }

    private byte Wo233LeaderOf(uint closure)
    {
        var peers = Wo134Peers();
        byte hi = (byte)(closure >> 24);
        if (peers.Contains(hi)) return hi;
        return peers.Count > 0 ? peers[0] : (byte)0xFF;
    }

    /// <summary>The forwarded engine lines (the host): a led conversation starts or ends.</summary>
    private void Wo233OnEngineLine(string line)
    {
        if (!W137Host) return;
        if (line.StartsWith("New dialogue '", StringComparison.Ordinal))
        {
            (string Path, uint Closure, long AtMs)? pend;
            lock (_w233Lock) pend = _w233LedPending;
            if (pend is not { } p || Environment.TickCount64 - p.AtMs > Wo233Rules.LedStartMs) return;
            if (Wo204Rules.ParseDialogueHead(line) is not { } head || head.Path != p.Path || Wo203CamRules.ParseTalk(line) is not { } t) return;
            var led = new W233Led { Cid = t.Cid, Leader = Wo233LeaderOf(p.Closure), Path = p.Path, StartMs = Environment.TickCount64,
                                    Npcs = Wo203ConvRules.ParseOwnConversation(line) is { } own ? own.Others : [] };
            lock (_w233Lock) { _w233Led = led; _w233LedPending = null; }
            Interlocked.Increment(ref _w233LedTalks);
            Console.WriteLine(FormattableString.Invariant($"W233-LEAD conversation {t.Cid} ({p.Path}) starts in the host's world {(Environment.TickCount64 - p.AtMs) / 1000.0:F1} s after the gate let it run -- player {led.Leader} leads it: his answers are taken, the host's own confirm and skip wait"));
            _ = Wo233DlgAsync(W233Switch.DlgLedOn, 0, "the led conversation started");
            _ = Wo233CarryRewardsAsync(led);
            lock (_w233Lock) led.NativeOn = true;
            return;
        }
        int end = Wo203ConvRules.ParseEnd(line);
        if (end < 0) return;
        W233Led? l;
        lock (_w233Lock) { l = _w233Led; if (l is null || l.Cid != end) return; _w233Led = null; }
        Console.WriteLine(FormattableString.Invariant($"W233-LEAD conversation {l.Cid} ended after {(Environment.TickCount64 - l.StartMs) / 1000.0:F1} s: the leader's picks {l.Picks}, the host's own confirms held {l.HostHeld}, the host allowed to answer {l.HostMays} time(s)"));
        lock (_w233Lock) l.EndMs = Environment.TickCount64;
        // item 5: its later lines are the host's own again (the DLL's line window closes)
        _ = _combat.Wo163Async(Protocol.Wo228Op, new byte[] { W233Switch.Wo228SubReward, 3 });
        if (l.NativeOn) _ = Wo233DlgAsync(W233Switch.DlgLedOff, 0, "the led conversation ended");
    }

    /// <summary>The leader's vote on the host's options (WO-204's ConvVote): his pick, taken by the host's game.</summary>
    private void Wo233OnLeaderVote(byte src, int cid, int decId, int index)
    {
        W233Led? l;
        lock (_w233Lock) l = _w233Led;
        if (l is null || l.Cid != cid || index < 0) return;
        if (src != l.Leader) { Console.WriteLine($"W233-LEAD player {src} votes row {index} in conversation {cid}: not the leader ({l.Leader}) -- shown only"); return; }
        lock (_w233Lock) { l.PickRow = index; l.PickAtMs = Environment.TickCount64; l.Picks++; }
        Interlocked.Increment(ref _w233LedPicks);
        Console.WriteLine($"W233-LEAD the leader (player {src}) answers row {index} of decision {decId} in conversation {cid} -- the host's game takes it");
        _ = Wo233DlgAsync(W233Switch.DlgPick, index, "the leader's answer");
    }

    /// <summary>The leader's skip key (bus "V s cid", the host): the line he hears is skipped in the host's world.</summary>
    private void Wo233OnLeaderSkip(byte src, int cid)
    {
        W233Led? l;
        lock (_w233Lock) l = _w233Led;
        if (!W137Host || l is null || l.Cid != cid || !l.NativeOn) { Interlocked.Increment(ref _w233SkipsIgnored); return; }
        if (src != l.Leader) { Interlocked.Increment(ref _w233SkipsIgnored); Console.WriteLine($"W233-LEAD player {src} pressed skip in conversation {cid}: not the leader ({l.Leader})"); return; }
        Interlocked.Increment(ref _w233LedSkips);
        Console.WriteLine($"W233-LEAD the leader (player {src}) skips the line in conversation {cid}");
        _ = Wo233DlgAsync(W233Switch.DlgSkip, 0, "the leader's skip key");
    }

    /// <summary>Lua's w233_skip (the listener's skip key): told to the starter's game.</summary>
    private void Wo233OnSkipKey(string? arg)
    {
        var f = (arg ?? "").Trim().Trim('"').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length < 2 || !int.TryParse(f[1], out int cid) || cid < 0) return;
        if (!W233StoryOn) return;
        Interlocked.Increment(ref _w233SkipsSent);
        _ = Wo179SendAsync(Wo233Rules.SkipText(cid));
    }

    /// <summary>"Topic index N selected." on the host: a choice only when it is the leader's pick, or when the host may decide. The host's own
    /// confirm is held by the DLL while the leader decides (the engine prints the line before it looks).</summary>
    private bool Wo233SelectedIsChoice(int index)
    {
        W233Led? l;
        lock (_w233Lock) l = _w233Led;
        if (l is null || !W233StoryOn) return true;
        bool choice;
        lock (_w233Lock) choice = Wo233Rules.SelectedIsChoice(l.NativeOn, l.HostMay, l.PickRow, l.PickRow >= 0 ? Environment.TickCount64 - l.PickAtMs : -1, index);
        if (choice) { lock (_w233Lock) l.PickRow = -1; return true; }
        lock (_w233Lock) l.HostHeld++;
        Interlocked.Increment(ref _w233LedHostHeld);
        Console.WriteLine($"W233-LEAD the host's own confirm of row {index} in conversation {l.Cid} waits: player {l.Leader} answers it");
        return false;
    }

    /// <summary>The 4 Hz tick: the joiner's held copies past their wait; the host's 30 s and the leader's absence.</summary>
    private void Wo233StoryTick(long n)
    {
        if (W137Joiner && !_w233Held.IsEmpty)
            foreach (var h in _w233Held.Values) if (Volatile.Read(ref h.Told) == 0) _ = Wo233DecideHeldAsync(h);
        if (!W137Host) return;
        // a led start that never came: the joiner's own copy was dropped for it, so it is said (bench p2-kj1..kj3: the Klara after-talk
        // waited behind a scene that never positioned, and nothing said so)
        (string Path, uint Closure, long AtMs)? gone = null;
        lock (_w233Lock)
            if (_w233LedPending is { } pp && Environment.TickCount64 - pp.AtMs > Wo233Rules.LedStartMs) { gone = pp; _w233LedPending = null; }
        if (gone is { } g)
        {
            Interlocked.Increment(ref _w233LedNeverStarted);
            Console.WriteLine(FormattableString.Invariant($"W233-LEAD {g.Path} (closure {g.Closure:X8}) never started in the host's world within {Wo233Rules.LedStartMs / 1000} s of its gate -- the joiner's own copy was dropped for it; this game's scenes: {(_w151Scenes.IsEmpty ? "none" : string.Join(", ", _w151Scenes.Keys))}"));
        }
        W233Led? l;
        lock (_w233Lock) l = _w233Led;
        if (l is null) return;
        if (!W233StoryOn)
        {
            bool was;
            lock (_w233Lock) { was = l.NativeOn; l.NativeOn = false; }
            if (was) { Console.WriteLine($"W233-LEAD mp_w233_story_host was switched off: the host decides conversation {l.Cid}"); _ = Wo233DlgAsync(W233Switch.DlgLedOff, 0, "switched off"); }
            return;
        }
        long now = Environment.TickCount64;
        bool listens;
        lock (_w3cLock) listens = _w3cTalk is { } t && t.Cid == l.Cid && t.Listeners.Contains(l.Leader);
        bool open = false; int dec = -1;
        var c = _w204Conv;
        if (c is not null) lock (c) { if (c.Cid == l.Cid) { open = c.Open; dec = c.DecId; } }
        bool may;
        string why;
        lock (_w233Lock)
        {
            if (open && dec != l.DecId) { l.DecId = dec; l.DecAtMs = now; l.HostMay = false; }
            long optAgo = open && l.DecAtMs >= 0 ? now - l.DecAtMs : -1;
            may = !l.HostMay && Wo233Rules.HostMay(optAgo, listens, now - l.StartMs);
            why = !listens ? $"player {l.Leader} does not listen ({(now - l.StartMs) / 1000} s into it)" : $"player {l.Leader} has not answered decision {dec} in {optAgo / 1000} s";
            if (may) { l.HostMay = true; l.HostMays++; }
        }
        if (!may) return;
        Interlocked.Increment(ref _w233LedHostMays);
        Console.WriteLine($"W233-LEAD the host may answer conversation {l.Cid} now: {why}");
        _ = Wo233DlgAsync(W233Switch.DlgHostMay, 0, why);
    }

    private async Task Wo233DlgAsync(byte cmd, int arg, string why)
    {
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo228Op, Wo233Rules.DlgBody(W233Switch.Wo228SubDlg, cmd, arg));
            string reply = r is { Ok: true } x ? Encoding.ASCII.GetString(x.Payload) : "NO ANSWER from the DLL";
            Console.WriteLine($"W233-DLG cmd {cmd} arg {arg} ({why}): {reply}");
        }
        catch (Exception ex) { Console.WriteLine($"W233-DLG cmd {cmd} not sent: {ex.Message}"); }
    }

    /// <summary>mp_w233_dlg (the bench's probe): status|led|unled|pick N|skip|hostmay|hostnot|watch [0|1].</summary>
    private void Wo233OnDlgCommand(string? arg)
    {
        var f = (arg ?? "").Trim().Trim('"').Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string verb = f.Length > 0 ? f[0].ToLowerInvariant() : "status";
        int n = f.Length > 1 && int.TryParse(f[1], out int v) ? v : (verb == "watch" ? 1 : 0);
        byte? cmd = verb switch
        {
            "status" => W233Switch.DlgStatus, "led" => W233Switch.DlgLedOn, "unled" => W233Switch.DlgLedOff, "pick" => W233Switch.DlgPick,
            "skip" => W233Switch.DlgSkip, "hostmay" => W233Switch.DlgHostMay, "hostnot" => W233Switch.DlgHostNot, "watch" => W233Switch.DlgWatch,
            _ => null,
        };
        if (cmd is null) { Console.WriteLine($"W233-DLG unknown: '{arg}'"); return; }
        _ = Wo233DlgAsync(cmd.Value, n, "by hand");
    }

    private string Wo233StoryStats() =>
        $"story_holds={Interlocked.Read(ref _w233HoldsIn)} story_drops_asked={Interlocked.Read(ref _w233DropsAsked)} story_runs_asked={Interlocked.Read(ref _w233RunsAsked)} " +
        $"story_dropped={Interlocked.Read(ref _w233DoneDrop)} story_played={Interlocked.Read(ref _w233DoneRun)} story_words_in={Interlocked.Read(ref _w233NoticesIn)} " +
        $"story_words_out={Interlocked.Read(ref _w233NoticesOut)} led_gate={Interlocked.Read(ref _w233LedEvents)} led_talks={Interlocked.Read(ref _w233LedTalks)} " +
        $"led_picks={Interlocked.Read(ref _w233LedPicks)} led_host_held={Interlocked.Read(ref _w233LedHostHeld)} led_host_may={Interlocked.Read(ref _w233LedHostMays)} " +
        $"led_skips={Interlocked.Read(ref _w233LedSkips)} skips_ignored={Interlocked.Read(ref _w233SkipsIgnored)} skips_sent={Interlocked.Read(ref _w233SkipsSent)} " +
        $"led_changes={Interlocked.Read(ref _w233LedChanges)} brings_sent={Interlocked.Read(ref _w233BringsSent)} brings_in={Interlocked.Read(ref _w233BringsIn)} " +
        $"brought={Interlocked.Read(ref _w233Brought)} bring_refused={Interlocked.Read(ref _w233BringRefused)} listen_placed_at_once={Interlocked.Read(ref _w233ListenAtOnce)} join_held_far={Interlocked.Read(ref _w233JoinHeldFar)} join_placed_near={Interlocked.Read(ref _w233JoinPlacedNear)} announce_settled={Interlocked.Read(ref _w233AnnounceSettled)} announce_settled_moved={Interlocked.Read(ref _w233AnnounceSettledMoved)} " +
        $"rewards_carried={Interlocked.Read(ref _w233RewardsCarried)} rewards_in={Interlocked.Read(ref _w233RewardsIn)} lines_carried={Interlocked.Read(ref _w233LinesCarried)} lines_in={Interlocked.Read(ref _w233LinesIn)} lines_unmapped={Interlocked.Read(ref _w233LinesUnmapped)} led_never_started={Interlocked.Read(ref _w233LedNeverStarted)} seats_waited={Interlocked.Read(ref _w233SeatsWaited)} seats_taken_after={Interlocked.Read(ref _w233SeatsTaken)} " + Wo233MemoryStats();
}
