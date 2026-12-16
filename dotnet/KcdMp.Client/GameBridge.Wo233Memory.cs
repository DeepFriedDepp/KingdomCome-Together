// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Collections.Concurrent;
using System.Text;
using KcdMp.Wire;

namespace KcdMp.Client;

// WO-233 Phase 4 B (mp_w233_story_memory): the game's memory of a conversation's choices follows the host's world into the joiner's game.
//
// Each game keeps "this answer was used" in its own dialogue nodes (one bit per sequence, saved with the node; read by ThisSequenceUsed,
// SequenceUsed and a Public sequence's Out port). With w233_story_host the report to Bergov is played by the host's world, so only the
// host's game remembers the torture stance the leader chose -- and the joiner's own talk with Ptacek ("Necessary Evil") reads three false
// ports and offers only its first line (0.67.0 field, the same thing the other way round: the host's talk ended after dec1).
//   the host   collects the choices its game offers in each story conversation (the engine's "[ID: n] k) <sequence> [used=...]" rows) and,
//              at the conversation's end, asks its DLL which of them are used now; the used ones go to the partners (bus "V u")
//   the joiner its DLL sets the same flag in its own dialogue node (the save loader's write; no Out-port push: the quest States come from
//              the host) -- wo200.cpp w233_ledger
public partial class GameBridge
{
    private sealed class W233Conv
    {
        public string Path = "";
        public long AtMs;
        public readonly HashSet<string> Names = new(StringComparer.Ordinal);
    }

    private readonly ConcurrentDictionary<int, W233Conv> _w233Convs = new();
    private long _w233MemConvs, _w233MemAsked, _w233MemUsed, _w233MemSent, _w233MemIn, _w233MemUnread, _w233MemTakes;

    /// <summary>The forwarded engine lines (the host): a story conversation's head, its choice rows, its end.</summary>
    private void Wo233MemoryOnEngineLine(string line)
    {
        if (!W137Host || !W233On(Wo233Memory.Switch)) return;
        if (line.StartsWith("New dialogue '", StringComparison.Ordinal))
        {
            if (Wo204Rules.ParseDialogueHead(line) is not { } head || !Wo233Memory.IsStory(head.Path) || Wo203CamRules.ParseTalk(line) is not { } t) return;
            long now = Environment.TickCount64;
            _w233Convs[t.Cid] = new W233Conv { Path = head.Path, AtMs = now };
            foreach (var kv in _w233Convs) if (now - kv.Value.AtMs > 2 * 3600_000) _w233Convs.TryRemove(kv.Key, out _);
            return;
        }
        if (Wo233Memory.ParseChoiceRow(line) is { } row)
        {
            if (_w233Convs.TryGetValue(row.Cid, out var c) && row.SeqPath.StartsWith(c.Path + ".", StringComparison.Ordinal))
                lock (c) c.Names.Add(Wo233Memory.SeqName(row.SeqPath));
            return;
        }
        int end = Wo203ConvRules.ParseEnd(line);
        if (end >= 0 && _w233Convs.TryRemove(end, out var conv))
        {
            int n;
            lock (conv) n = conv.Names.Count;
            if (n > 0) _ = Wo233MemorySendAsync(end, conv);
        }
    }

    /// <summary>The host: which of the conversation's choices its game used -- those go to the partners.</summary>
    private async Task Wo233MemorySendAsync(int cid, W233Conv conv)
    {
        string[] names;
        lock (conv) names = conv.Names.ToArray();
        Interlocked.Increment(ref _w233MemConvs);
        try
        {
            foreach (string nm in names)
            {
                await _combat.Wo163Async(Protocol.Wo228Op, Wo233Memory.Body(Wo233Memory.ModeRead, conv.Path, nm));
                Interlocked.Increment(ref _w233MemAsked);
            }
            await Task.Delay(Wo233Memory.TakeAfterMs);
            // the DLL's reply holds three answers of a report's long path: take until every asked name is answered (Wo233Memory.MaxTakes)
            var answers = new List<(int Result, string Path, string Name)>();
            int takes = 0;
            while (takes < Wo233Memory.MaxTakes)
            {
                takes++;
                var r = await _combat.Wo163Async(Protocol.Wo228Op, new byte[] { Wo233Memory.Sub, Wo233Memory.ModeTake });
                var part = Wo233Memory.ParseAnswers(r is { Ok: true } x ? Encoding.ASCII.GetString(x.Payload) : null);
                answers.AddRange(part);
                if (part.Count == 0 || Wo233Memory.Unanswered(names, conv.Path, answers).Count == 0) break;
            }
            var missing = Wo233Memory.Unanswered(names, conv.Path, answers);
            Interlocked.Add(ref _w233MemTakes, takes);
            var used = new List<string>();
            int unread = missing.Count;
            var last = new Dictionary<string, int>(StringComparer.Ordinal);   // one answer a name (the newest)
            foreach (var a in answers) if (a.Path == conv.Path && names.Contains(a.Name)) last[a.Name] = a.Result;
            foreach (string nm in names)
            {
                if (!last.TryGetValue(nm, out int res)) continue;
                if (res == 1) used.Add(nm);
                else if (res < 0) unread++;
            }
            Interlocked.Add(ref _w233MemUnread, unread);
            Interlocked.Add(ref _w233MemUsed, used.Count);
            string tail = conv.Path[(conv.Path.LastIndexOf('.') + 1)..];
            Console.WriteLine($"W233-MEMORY host: conversation {cid} ({tail}) offered {names.Length} choice(s); used in this world: {(used.Count == 0 ? "none" : string.Join(", ", used))}{(unread > 0 ? $"; {unread} not read here" : "")}; {takes} take(s){(used.Count > 0 ? " -- sent to the partners" : "")}");
            foreach (string nm in used)
            {
                Interlocked.Increment(ref _w233MemSent);
                await Wo179SendAsync(Wo233Memory.Text(conv.Path, nm));
            }
        }
        catch (Exception ex) { Console.WriteLine($"W233-MEMORY host: conversation {cid} not read: {ex.Message}"); }
    }

    /// <summary>The joiner: a choice the host's world used -- this game remembers it too.</summary>
    private async Task Wo233MemoryOnBusAsync(byte src, string path, string name)
    {
        if (!W137Joiner || !W233On(Wo233Memory.Switch)) return;
        Interlocked.Increment(ref _w233MemIn);
        try
        {
            var r = await _combat.Wo163Async(Protocol.Wo228Op, Wo233Memory.Body(Wo233Memory.ModeMark, path, name));
            Console.WriteLine($"W233-MEMORY joiner: the host's world (player {src}) used {name} of {path[(path.LastIndexOf('.') + 1)..]} -- {(r is { Ok: true } ? "this game remembers it too (its next frame)" : "NOT marked: no answer from the DLL")}");
        }
        catch (Exception ex) { Console.WriteLine($"W233-MEMORY joiner: {name} not marked: {ex.Message}"); }
    }

    private string Wo233MemoryStats() =>
        $"memory_convs={Interlocked.Read(ref _w233MemConvs)} memory_asked={Interlocked.Read(ref _w233MemAsked)} memory_used={Interlocked.Read(ref _w233MemUsed)} " +
        $"memory_sent={Interlocked.Read(ref _w233MemSent)} memory_in={Interlocked.Read(ref _w233MemIn)} memory_unread={Interlocked.Read(ref _w233MemUnread)} memory_takes={Interlocked.Read(ref _w233MemTakes)}";
}
