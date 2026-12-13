// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-231 Phase 5.A (switch w231_npc_defence): a host NPC's block / perfect block on its copy. Rules: Wo231DefenceRules (Wo231Defence.cs).
//   host:   W231-DEF dir=out npc=<n> verdict=blocked|pb zone=<z> send_ms=<ms from the frame's handling to the wire> result=sent
//           (the frame comes one native tick, about 16 ms, after the blow; the blow's own line is W222-BLOW ... by=host)
//   joiner: W231-DEF dir=in npc=<n> verdict=<v> ms=<ms since arrival> row="<spec>" result=<tag>
public partial class GameBridge
{
    private long _w231DefOut, _w231DefOutDropped, _w231DefIn, _w231DefPlayed, _w231DefNone, _w231DefBlock, _w231DefPerfect;

    private string Wo231DefenceStats() =>
        $"w231_npc_defence out={Interlocked.Read(ref _w231DefOut)} out_dropped={Interlocked.Read(ref _w231DefOutDropped)} in={Interlocked.Read(ref _w231DefIn)} played={Interlocked.Read(ref _w231DefPlayed)} none={Interlocked.Read(ref _w231DefNone)} blocks={Interlocked.Read(ref _w231DefBlock)} perfect={Interlocked.Read(ref _w231DefPerfect)}";

    /// <summary>Host: the DLL says its player's blow was blocked / perfectly blocked by this NPC (an NpcHit frame with defence flags).</summary>
    private async Task Wo231DefenceOutAsync(LocalActionFrame f, uint ms, Stream s)
    {
        long t0 = Environment.TickCount64;
        var verdict = Wo231DefenceRules.Verdict(f.Flags);
        string? why = Wo231DefenceRules.WhyNotOut(W231On("w231_npc_defence"), _npcRows, _isDamageAuthority,
                                                  NpcNamePattern.IsMatch(f.Name) && !Protocol.IsNeverSyncedNpcName(f.Name));
        if (why is not null)
        {
            Interlocked.Increment(ref _w231DefOutDropped);
            if (why != "switch-off") Console.WriteLine($"W231-DEF dir=out npc={f.Name} verdict={HitVerdictMsg.VerdictName(verdict)} result=dropped why={why}");
            return;
        }
        var pkt = _actionOut.Build(ActionKind.NpcHit, ActionPhase.Commit, new RowEvent(ms, Wo231DefenceRules.WireFlags(f.Flags), Guid.Empty, f.Name).ToBytes());
        await WritePacketAsync(s, pkt, _wo121Ct);
        _w121EvOut++;
        Interlocked.Increment(ref _w231DefOut);
        Console.WriteLine(FormattableString.Invariant(
            $"W231-DEF dir=out npc={f.Name} verdict={HitVerdictMsg.VerdictName(verdict)} zone={Wo231DefenceRules.Zone(f.Flags)} send_ms={Environment.TickCount64 - t0} result=sent"));
    }

    /// <summary>Joiner: the host NPC blocked the host's blow -- its copy plays its own block / perfect-block row (the one owner: the host's verdict).</summary>
    private async Task Wo231DefenceInAsync(InboundAction a, ActionRowCatalog? catalog, CancellationToken ct)
    {
        long arrived = Environment.TickCount64;
        if (!RowEvent.TryFromBytes(a.Payload, out var ne) || ne.Name.Length == 0) return;
        var verdict = Wo231DefenceRules.Verdict(ne.Flags);
        Interlocked.Increment(ref _w231DefIn);
        string result, spec = "none";
        if (!W231On("w231_npc_defence")) result = "dropped-switch-off";
        else if (!_npcRows) result = "dropped-npc-rows-off";
        else if (Wo172RowOnDead(ne.Name)) result = "dropped-dead";
        else if (!_npcEntityIds.TryGetValue(ne.Name, out uint neid)) { result = "dropped-no-entity"; Wo191AskBody(ne.Name, "defence-row-no-body"); }
        else if (catalog is null) result = "dropped-no-catalog";
        else
        {
            // the copy's weapon: the last row it played, else the hands' tags (the hit fallback's way)
            ActionRowCatalog.Row? body = (_w165LastRow.TryGetValue(ne.Name, out var lg) || _w187FigureRow.TryGetValue(ne.Name, out lg)) && catalog.TryGet(lg, out var sr) ? sr : null;
            if (body is null)
            {
                var (hands, handTags) = await Wo190HandsAsync(neid);
                body = Wo190Rules.BodyFromHands(hands, handTags);
            }
            var br = body is { } b ? catalog.BlockRow(b, Wo231DefenceRules.ActionFor(ne.Flags), Wo231DefenceRules.Zone(ne.Flags)) : null;
            if (body is null) result = "no-weapon-known";
            else if (br is null) result = "no-row-for-this-weapon";
            else
            {
                Wo151NoteFight(ne.Name, "the host's NPC blocked a blow");
                _ = _combat.NpcHoldAsync(ne.Name, 900, ct);
                var r = await _combat.GhostSwingForResultAsync(neid, br.Value.Spec, ct);
                result = r.ReasonTag;
                if (r.Ok) { spec = br.Value.Spec; Interlocked.Increment(ref _w231DefPlayed); }
            }
            if (spec == "none") Interlocked.Increment(ref _w231DefNone);
        }
        if (verdict == HitVerdict.PerfectBlock) Interlocked.Increment(ref _w231DefPerfect); else Interlocked.Increment(ref _w231DefBlock);
        Console.WriteLine(FormattableString.Invariant(
            $"W231-DEF dir=in npc={ne.Name} verdict={HitVerdictMsg.VerdictName(verdict)} ms={Environment.TickCount64 - arrived} row=\"{spec}\" result={result}"));
    }
}
