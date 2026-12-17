// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

// WO-233 Phase 4 A (mp_w233_obj_either): an objective finished by either player counts for both (rules: Wo233Objective.cs).
// Joiner: the step is asked through the ordinary QuestAsk request (Wo137SendRequestAsync), past WO-201 V.1's receive-only veto.
// Host: the ordinary request judge (Wo137HostRequestAsync: already / apply / refused), the pulse with the joiner's old value as its guard.
public partial class GameBridge
{
    private long _w233ObjAsked, _w233ObjKept, _w233ObjHostApplied, _w233ObjHostAlready, _w233ObjHostRefused, _w233ObjLoadAsked, _w233ObjLoadKept;

    /// <summary>Joiner, as a join's load starts: the DLL keeps the objectives this world completes while detection is off (forgetting any
    /// kept before; taken as the mirror runs again). The bench's p4-oj1 and the 0.67.0 field: the join's load completed the herb objective from the joiner's own sage with
    /// nothing recorded, and the host's stayed open.</summary>
    private async Task Wo233ObjKeepAsync()
    {
        if (!W233On(W233ObjectiveRules.Switch)) return;
        try
        {
            await _combat.Wo137OfflineAsync(0);
            if (await _combat.Wo137OfflineAsync(1) is null) Console.WriteLine("W233-OBJ joiner: the DLL did not answer -- objectives this world completes while it loads are not kept");
        }
        catch (Exception ex) { Console.WriteLine($"W233-OBJ joiner: keep not sent: {ex.Message}"); }
    }

    /// <summary>Joiner, as the mirror runs again after a load (the join's, a reload): every objective this world completed while it loaded is
    /// asked of the host while it still stands here (the ordinary request: the host applies it only while its own value is still 1, else
    /// "already" or "refused"). Not after the catch-up: that waits up to 10 s for a host checkpoint (bench p4-jj1: completed by the load by
    /// 23:29:28.2, asked at the catch-up's end 23:29:38.7 -- the journals differed 10.6 s), and the host's own check already decides.</summary>
    private async Task Wo233ObjAfterLoadAsync()
    {
        try
        {
            if (!W233On(W233ObjectiveRules.Switch)) { await _combat.Wo137OfflineAsync(0); return; }
            if (!W137Joiner) return;
            var all = new List<W233ObjectiveRules.Offline>();
            for (int round = 0; round < 16; round++)
            {
                var got = await _combat.Wo137OfflineAsync(2);
                if (got is null) { Console.WriteLine("W233-OBJ joiner: the objectives completed while the world loaded could not be read (no answer)"); break; }
                if (got.Count == 0) break;
                all.AddRange(got);
            }
            Console.WriteLine(FormattableString.Invariant($"W233-OBJ joiner: the mirror runs -- {all.Count} objective(s) completed by this world while it loaded"));
            if (all.Count == 0) return;
            var reads = await _combat.Wo137ReadStatesAsync(all.Select(e => e.Path).ToList());
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                int? now = reads is not null && reads.Count == all.Count && reads[i].Found && reads[i].Ok ? reads[i].Val : null;
                string? veto = W233ObjectiveRules.OfflineAsksVeto(e, now);
                if (veto is not null) { Interlocked.Increment(ref _w233ObjLoadKept); Console.WriteLine(W233ObjectiveRules.OfflineKeptLine(e.Path, veto)); continue; }
                Interlocked.Increment(ref _w233ObjLoadAsked);
                Console.WriteLine(W233ObjectiveRules.OfflineAskedLine(e.Path));
                await Wo137SendRequestAsync(new QuestChange(0, QuestChange.FNotify, W233ObjectiveRules.Started, W233ObjectiveRules.Completed,
                    W233ObjectiveRules.CompletePort, e.Type, e.Path, e.QuestLen));
            }
        }
        catch (Exception ex) { Console.WriteLine($"W233-OBJ joiner: the loaded objectives were not asked: {ex.Message}"); }
    }

    /// <summary>Joiner: true = this local change is an objective this player's own world finished, and it is asked of the host (the
    /// receive-only veto does not hold it back). False = today's path decides.</summary>
    private bool Wo233ObjEitherAsks(QuestChange c)
    {
        if (!W233On(W233ObjectiveRules.Switch)) return false;
        string? veto = W233ObjectiveRules.AsksVeto(c, Wo147InOwnConversation());
        if (veto is not null)
        {
            if (ObjectiveOnly(c) && W233ObjectiveRules.WorthALine(veto) && Interlocked.Increment(ref _w233ObjKept) <= 40)
                Console.WriteLine(W233ObjectiveRules.KeptLine(c.Path, c.Old, c.New, veto));
            return false;
        }
        Interlocked.Increment(ref _w233ObjAsked);
        Console.WriteLine(W233ObjectiveRules.AskedLine(c.Path, c.Old, c.New));
        return true;
    }

    private static bool ObjectiveOnly(QuestChange c) => W233ObjectiveRules.ObjectiveTypes.Contains(c.Type) && c.Port == W233ObjectiveRules.CompletePort;

    /// <summary>Host: the guard for a joiner's objective completion (null = the request is not one, or the switch is off here).</summary>
    private int? Wo233ObjHostFrom(QuestChange req) =>
        W233On(W233ObjectiveRules.Switch) && W233ObjectiveRules.HostIfFrom(req.Port, req.Old, req.New) ? req.Old : null;

    /// <summary>Host: the verdict on a request that is an objective completion, as one W233-OBJ line (other requests: nothing).</summary>
    private void Wo233ObjHostNote(QuestChange req, string verdict, int hostNow, string why)
    {
        if (!W233On(W233ObjectiveRules.Switch) || !W233ObjectiveRules.HostIfFrom(req.Port, req.Old, req.New)) return;
        switch (verdict)
        {
            case "applied": Interlocked.Increment(ref _w233ObjHostApplied); break;
            case "already": Interlocked.Increment(ref _w233ObjHostAlready); break;
            default: Interlocked.Increment(ref _w233ObjHostRefused); break;
        }
        Console.WriteLine(W233ObjectiveRules.HostLine(verdict, req.Path, req.Old, req.New, hostNow, why));
    }
}
