// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

// WO-229 Phases 2-4 (docs/WO-229-findings.md): the parts after the wedge.
public partial class GameBridge
{
    // ---------------------------------------------------------------- Phase 2: the load gap (w229_load_gap)
    //
    // The field's crash: a join was thrown away, this game loaded its own save, and for the next 60 s (the own-world mode's quiet after
    // any join activity, WO-160) the host's NPC states were still applied into that solo world; 14 s into it the game fell over opening
    // the inventory. A leave knows where it goes: from its own load on, the host's world is not applied here -- the same frames the
    // own-world mode drops (WO-140), at the reader and the processor -- until a join starts or this game is in the host's world again.

    private volatile bool _w229HomeLoad;
    private long _w229HomeLoads;

    /// <summary>This joiner is not in the host's world: its own-world mode, or (w229_load_gap) a leave's own load and after.</summary>
    private bool W140Away => _w140Separate || (_w229HomeLoad && W229On("w229_load_gap"));

    private void Wo229HomeLoad(bool on, string why)
    {
        if (_w229HomeLoad == on) return;
        _w229HomeLoad = on;
        if (on) { Interlocked.Increment(ref _w229HomeLoads); if (W229On("w229_load_gap")) { _npcLua.Clear(); _ = Wo229ForgetHostRowsAsync(why); } }   // nothing already waiting either
        Console.WriteLine(on
            ? $"W229-HOME this game loads its own save ({why}) -- from now nothing of the host's world is applied here{(W229On("w229_load_gap") ? "" : " [w229_load_gap OFF: the host's world is still applied until the own-world mode starts]")}"
            : $"W229-HOME back with the host ({why}) -- the host's world is applied here again");
    }

    private long _w229ReapplyCuts, _w229Forgets, _w229DebugCleared;

    /// <summary>A re-apply loop (WO-141/143, after a load) stops at the row where this game left the host's world: the bench's twin
    /// crashed 6 s into its own load after one tick, started 40 ms before the leave, sent 80 activities and 24 hand/gait rows over
    /// the next 2.2 s -- the DLL bound and posed the host's people while the engine began to tear that world down.</summary>
    private bool Wo229ReapplyCut()
    {
        if (!(_w229HomeLoad && W229On("w229_load_gap")) && !_w140Separate) return false;
        Interlocked.Increment(ref _w229ReapplyCuts);
        return true;
    }

    /// <summary>The leave's own load: the DLL puts aside every activity, hand, gait and one-shot of the host's people at once (the same
    /// calls WO-136's load hold makes, run by the DLL on the engine's thread at its frame point), instead of when the load hold starts.</summary>
    private async Task Wo229ForgetHostRowsAsync(string why)
    {
        try
        {
            int? a = await _combat.Wo141ForgetAsync();
            int? g = await _combat.Wo143ForgetAsync();
            Interlocked.Increment(ref _w229Forgets);
            Console.WriteLine($"W229-HOME the DLL put aside {a ?? 0} activit(ies) and {g ?? 0} gait/one-shot record(s) of the host's people ({why})");
        }
        catch (Exception ex) { Console.WriteLine($"W229-HOME the DLL's put-aside failed: {ex.GetType().Name}"); }
    }

    // ---------------------------------------------------------------- Phase 2: a failed join keeps the session (w229_join_keep)
    //
    // The field's rescue: the join was refused after its load and this game went straight to the joiner's own save -- the session was
    // gone and the player never chose it. Now: the first failure after a load asks the host for its world again at once (the join's
    // Henry is chosen afresh: the snapshot paired with the host's newest save); a second one stops, both players are told, and this
    // player stays where he is, out of the host's world, until he answers the prompt: F11 try again, F12 load his own save.

    private int _w229KeepTries;
    private volatile bool _w229KeepAsked;
    private string _w229KeepWhy = "", _w229KeepMsg = "";
    private long _w229KeepRetries, _w229KeepPrompts;

    /// <summary>True = the failed join was kept (asked again, or the player is asked); false = leave as before.</summary>
    private async Task<bool> Wo229KeepSessionAsync(string why, string message)
    {
        if (!W229On("w229_join_keep") || !_joinedWorld) return false;
        _w229KeepWhy = why; _w229KeepMsg = message;
        Wo229HomeLoad(true, "the join failed after its load: held out of the host's world");
        if (_w229KeepTries++ < Wo229Rules.KeepRetries)
        {
            Interlocked.Increment(ref _w229KeepRetries);
            Console.WriteLine($"W229-KEEP the join failed after its load ({why}) -- the session stays; asking the host for its world again (try {_w229KeepTries} of {Wo229Rules.KeepRetries})");
            SetJoinUi("rejoin-retry", Wo229Rules.KeepRetryText(message));
            await ExecLuaAsync($"if KCD2MP_Wo124Msg then KCD2MP_Wo124Msg(\"{EscapeLua(Wo229Rules.KeepRetryText(message))}\") end");
            _ = Task.Run(async () =>
            {
                await Task.Delay(Wo229Rules.KeepRetryDelayMs);
                if (!_w229HomeLoad || _jj is not null || _joinRx is not null) return;   // something else moved on meanwhile
                await SendJoinRequestAsync();
            });
            return true;
        }
        Interlocked.Increment(ref _w229KeepPrompts);
        _w229KeepAsked = true;
        Console.WriteLine($"W229-KEEP the join failed again ({why}) -- the session stays; the player is asked (F11 try again / F12 load own save); nothing loads until he answers");
        SetJoinUi("rejoin-ask", Wo229Rules.KeepQuestion(message));
        await ExecLuaAsync($"if KCD2MP_W140Prompt then KCD2MP_W140Prompt({Wo229Rules.KeepPromptId}, \"{EscapeLua(Wo229Rules.KeepQuestion(message))}\", 3600) end");
        return true;
    }

    private async Task Wo229KeepAnsweredAsync(bool tryAgain)
    {
        if (!_w229KeepAsked) return;
        _w229KeepAsked = false;
        if (tryAgain)
        {
            Console.WriteLine("W229-KEEP the player said try again -- asking the host for its world");
            _w229KeepTries = Wo229Rules.KeepRetries;   // one more ask; a failure asks him again
            await SendJoinRequestAsync();
            return;
        }
        Console.WriteLine("W229-KEEP the player chose his own save -- leaving the host's world");
        _rejoinPending = false;   // the in-world rejoin of the host's reload is over: he chose his own save
        _w229KeepTries = 0;
        await LeaveSharedWorldAsync(_w229KeepWhy, _w229KeepMsg);
    }

    /// <summary>The bench's staged real loss (KCDMP_TEST_W229_LOSS=1 only, never set in a player's game): the live read shows one
    /// unit more money than the game has -- money decides the check (WO-144 1.4), so this is a loss the check must refuse.</summary>
    private static string Wo229TestLoss(string live)
    {
        // "1": every live read; any other value names a file, and the loss is staged only while that file exists (the bench
        // makes a normal join first, then stages the loss for one rescue at a time).
        string? v = Environment.GetEnvironmentVariable("KCDMP_TEST_W229_LOSS");
        if (string.IsNullOrEmpty(v) || (v != "1" && !File.Exists(v))) return live;
        var parts = live.Split(' ');
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].StartsWith("money=", StringComparison.Ordinal)
                && double.TryParse(parts[i][6..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double m))
            {
                parts[i] = "money=" + (m + 1.0).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                Console.WriteLine($"W229-TEST staged loss: the live read's money {m:F2} -> {m + 1.0:F2} (KCDMP_TEST_W229_LOSS)");
            }
        return string.Join(' ', parts);
    }

    private void Wo229JoinReady()
    {
        if (_w229KeepTries != 0) Console.WriteLine($"W229-KEEP the join came through after {_w229KeepTries} failure(s)");
        _w229KeepTries = 0;
        _w229KeepAsked = false;
    }

    /// <summary>The host: a joiner's join failed after its load -- said on the host's screen too.</summary>
    private async Task Wo229HostToldAbortAsync(string partner, byte reason)
    {
        if (!W229On("w229_join_keep") || reason == Protocol.JoinAbortJoinerCancel) return;
        string text = Wo229Rules.HostAbortText(partner, Protocol.JoinAbortName(reason));
        Console.WriteLine($"W229-KEEP host: told -- {text}");
        try { await ExecLuaAsync($"if KCD2MP_ShowNativeToast then KCD2MP_ShowNativeToast(\"{EscapeLua(text)}\") end"); } catch { }
    }

    // ---------------------------------------------------------------- Phase 4: the "[in menu]" badge (w229_menu_badge)
    //
    // The field's mark (the joiner saw "[in menu]" on the host who was not in one): the badge was any nonzero pause state, and the
    // host's state carries more than menus -- "the clock stands" (a duel, a scene), a dialogue, a cutscene, a load. It now shows for
    // the ESC menu and the Apse screens (inventory, map, journal) only; the other reasons stay what they were for everything else.

    private bool Wo229BadgeMenu(byte state) => W229On("w229_menu_badge") ? Wo229Rules.BadgeIsMenu(state) : state != 0;

    private string Wo229MoreStats() => $" home_loads={Interlocked.Read(ref _w229HomeLoads)} home_now={On(_w229HomeLoad)} reapply_cuts={Interlocked.Read(ref _w229ReapplyCuts)} forgets={Interlocked.Read(ref _w229Forgets)} keep_retries={Interlocked.Read(ref _w229KeepRetries)} keep_prompts={Interlocked.Read(ref _w229KeepPrompts)} dance_stands={Interlocked.Read(ref _w229DanceStands)} debug_cleared={Interlocked.Read(ref _w229DebugCleared)}";

    // ---- Phase 4: the dancer out of her seat first (mp_w229_dance_stand)
    private long _w229DanceStands;

    /// <summary>A dance one-shot of the host's on a copy here: the copy leaves its activity first (WO-141's own leave: it stands up),
    /// then the dance is asked. The DLL keeps a copy's seat through a one-shot -- right for a meal or a tool, wrong for a dance.</summary>
    private async Task Wo229DanceStandAsync(string name, string fragment)
    {
        if (!W229On("w229_dance_stand") || !Wo229Rules.DanceShot(fragment)) return;
        bool? left = null;
        try { left = await _combat.Wo141LeaveAsync(name); } catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or ObjectDisposedException) { }
        Interlocked.Increment(ref _w229DanceStands);
        Console.WriteLine($"W229-DANCE {name}: out of its seat first for the host's '{fragment}' (leave {(left is null ? "no answer" : left.Value ? "taken" : "nothing to leave")})");
        await Task.Delay(Wo229Rules.DanceStandMs);
    }

    private void Wo229OnEventMore(string name, string? arg)
    {
        Console.WriteLine($"MP-W229 unknown event {name} '{arg}'");
    }
}
