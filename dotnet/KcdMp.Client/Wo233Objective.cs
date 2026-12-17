// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Buffers.Binary;
using System.Text;

namespace KcdMp.Client;

/// <summary>
/// WO-233 Phase 4 A (w233_obj_either): an objective finished by either player counts for both. The pure rules; the bridge half is
/// GameBridge.Wo233Objective.cs. The joiner's own world finishes an objective by a world action (the field: the herb objective
/// "sezenByliny", an engine item trigger over the local player's inventory, &gt;= 4 herb_salvia -> SetCompleted) -- WO-201 V.1 keeps such a
/// root step off the host ("this game's own quest logic decided it"). With this switch on the joiner ASKS the host (the ordinary
/// QuestAsk request, judged by the host against its own value), and the host applies it with its own pulse only while the State still
/// has the joiner's old value. The host decides; its change mirrors back as usual.
/// </summary>
public static class W233ObjectiveRules
{
    public const string Switch = "w233_obj_either";

    /// <summary>The State type of a journal objective (the game's data: every "Finding ..." objective is one).</summary>
    public static readonly HashSet<string> ObjectiveTypes = new(StringComparer.Ordinal) { "ProgressFailableAbortable" };

    /// <summary>The completing port of that type.</summary>
    public const string CompletePort = "SetCompleted";

    /// <summary>The State's values (seen in the field logs: SetStarted -> 1, SetCompleted -> 2, SetAborted -> 4).</summary>
    public const int Started = 1, Completed = 2;

    /// <summary>
    /// Joiner: is this local change an objective finished by this player's own world, to be asked of the host although WO-201 V.1 keeps
    /// the joiner's own quest logic off it? null = yes; otherwise the reason it is not (the caller leaves it to the existing path).
    /// Never: a mirror (the host's own change applied here), a cascade (another State's consumers), a step inside a closure (a
    /// conversation's out-port or a replay: WO-200 handles it), a step of this player's own conversation (asked today), a silent change.
    /// </summary>
    public static string? AsksVeto(QuestChange c, bool inOwnConversation)
    {
        if (c.Mirror) return "mirror";
        if (c.Cascade) return "cascade";
        if (c.InClosure) return "closure";
        if (!c.Notify) return "silent";
        if (inOwnConversation) return "own-conversation";
        if (!ObjectiveTypes.Contains(c.Type)) return "not-an-objective";
        if (c.Port != CompletePort) return "not-a-completion";
        if (c.Old != Started || c.New != Completed) return "not-started-to-completed";
        return null;
    }

    /// <summary>Joiner: should the line "kept" be written for a veto (an objective the joiner finished that is not asked)? Only the ones
    /// that are objectives' own completions with a reason worth a line; every other change is none of this switch's business.</summary>
    public static bool WorthALine(string veto) => veto is "closure" or "own-conversation" or "not-started-to-completed";

    /// <summary>Host: the request is an objective completion (port and values alone: the request text carries no type), so its pulse is made only
    /// while the State still has the joiner's old value (the DLL checks it on the engine thread with the pulse: wo137.h kApplyIfFrom).</summary>
    public static bool HostIfFrom(string port, int old, int nw) => port == CompletePort && old == Started && nw == Completed;

    // ---- the completions this world made while the world loaded (DLL op 10) ----

    /// <summary>One completion the DLL kept while detection was off (a world loading: the join's load re-evaluates an item trigger over the
    /// player's inventory -- bench p4-oj1 22:24, the 0.67.0 field's 20:22 rejoin: no record, the host stayed at 1).</summary>
    public readonly record struct Offline(int Old, int New, int QuestLen, byte Flags, string Type, string Path);

    /// <summary>op 10's reply: [n]([old:4][new:4][questLen:2][flags][typeLen][type][pathLen:2][path])*. Null = a malformed reply.</summary>
    public static List<Offline>? ParseOffline(byte[] b)
    {
        if (b.Length < 1) return null;
        int n = b[0], o = 1;
        var list = new List<Offline>(n);
        for (int k = 0; k < n; k++)
        {
            if (o + 12 > b.Length) return null;
            int old = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o)); o += 4;
            int nw = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o)); o += 4;
            int ql = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o)); o += 2;
            byte fl = b[o++];
            int tl = b[o++];
            if (o + tl + 2 > b.Length) return null;
            string type = Encoding.ASCII.GetString(b, o, tl); o += tl;
            int pl = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o)); o += 2;
            if (pl == 0 || o + pl > b.Length) return null;
            list.Add(new Offline(old, nw, ql, fl, type, Encoding.ASCII.GetString(b, o, pl))); o += pl;
        }
        return o == b.Length ? list : null;
    }

    /// <summary>Joiner, as its mirror runs again after a load: is a completion its world made while the world loaded asked of the host? null = yes. It must be
    /// an objective's own 1 -> 2, and still stand now (the catch-up or the host's mirror may have put this copy elsewhere since).</summary>
    public static string? OfflineAsksVeto(Offline e, int? nowVal)
    {
        if (!ObjectiveTypes.Contains(e.Type)) return "not-an-objective";
        if (e.Old != Started || e.New != Completed) return "not-started-to-completed";
        if (nowVal is not { } v) return "unread now";
        if (v != Completed) return FormattableString.Invariant($"no longer stands here (value {v})");
        return null;
    }

    public static string OfflineAskedLine(string path) =>
        FormattableString.Invariant($"W233-OBJ joiner asked: {path} {CompletePort} {Started}->{Completed} -- this player's own world finished the objective while the world loaded (nothing is recorded then); the host's world decides (applied only while it is still {Started})");

    public static string OfflineKeptLine(string path, string why) =>
        FormattableString.Invariant($"W233-OBJ joiner kept: {path} {CompletePort} {Started}->{Completed} made while the world loaded, not asked ({why})");

    // ---- the log lines (both sides, tag W233-OBJ) ----

    public static string AskedLine(string path, int old, int nw) =>
        FormattableString.Invariant($"W233-OBJ joiner asked: {path} {CompletePort} {old}->{nw} -- this player's own world finished the objective; the host's world decides (applied only while it is still at {old})");

    public static string KeptLine(string path, int old, int nw, string why) =>
        FormattableString.Invariant($"W233-OBJ joiner kept: {path} {CompletePort} {old}->{nw} not asked ({why})");

    public static string HostLine(string verdict, string path, int old, int nw, int hostNow, string why) =>
        FormattableString.Invariant($"W233-OBJ host {verdict}: {path} {CompletePort} {old}->{nw} (host value {hostNow}) -- {why}");
}
