// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

// WO-233 Phase 4 A (mp_w233_obj_either): an objective finished by either player counts for both (rules: Wo233Objective.cs).
// Joiner: the step is asked through the ordinary QuestAsk request (Wo137SendRequestAsync), past WO-201 V.1's receive-only veto.
// Host: the ordinary request judge (Wo137HostRequestAsync: already / apply / refused), the pulse with the joiner's old value as its guard.
public partial class GameBridge
{
    private long _w233ObjAsked, _w233ObjKept, _w233ObjHostApplied, _w233ObjHostAlready, _w233ObjHostRefused;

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
