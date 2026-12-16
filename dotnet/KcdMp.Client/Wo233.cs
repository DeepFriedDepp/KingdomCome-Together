// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

/// <summary>WO-233's pure rules (docs/WO-233-findings.md).</summary>
public static class Wo233Rules
{
    // ---------------------------------------------------------------- w233_join_live (Phase 2: every line voiced)
    // Bench p2-rr1, p2-rh1 (p2e) and p2-rmt (p2f): the listener's join reached the host 0.4-0.5 s after the conversation's first line had
    // begun; the host sent that line as an "earlier" one, which the listener shows as a subtitle and never voices (52 of 53 voiced).

    /// <summary>A line the host keeps is still being spoken at <paramref name="nowHostMs"/> (the relay's clock): sent to a joining
    /// listener as a live line with its own start, so the listener's own late-line rule (WO-213 E.4) voices it.</summary>
    public static bool LiveAtJoin(long nowHostMs, long startHostMs, int durMs) =>
        startHostMs > 0 && durMs > 0 && nowHostMs >= startHostMs - 2_000 && nowHostMs - startHostMs < durMs;

    // ---------------------------------------------------------------- w233_hide_calm (Phase 2 item 4)
    // The 0.67.0 field (host listening to the joiner's conversation 387, 20:24:14-18): the starter's list of bystanders out of the picture
    // went to the listener four times in 1.4 s -- the engine hides and shows the bodies it is still dressing after the scene, and the DLL's
    // walk gives the same names in another order -- and the listener's game hid and drew them again with each list.

    /// <summary>The shortest time between two changed lists sent to a listener.</summary>
    public const long HideCalmMs = 1_000;

    /// <summary>The list's names in one order (the DLL's walk order is no change).</summary>
    public static string SortedNames(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var n = text.Split(';', StringSplitOptions.RemoveEmptyEntries);
        Array.Sort(n, StringComparer.Ordinal);
        return string.Join(';', n.Distinct(StringComparer.Ordinal));
    }

    /// <summary>May a list go to the listeners now? A new conversation or new listeners: at once. A changed list: not sooner than
    /// <see cref="HideCalmMs"/> after the last one sent. The same list: every <paramref name="repeatMs"/> (the listener's game is asked
    /// again, as before).</summary>
    public static bool HideDue(bool newTalkOrListeners, bool changed, long sinceSentMs, long repeatMs = 2_000) =>
        newTalkOrListeners || (changed ? sinceSentMs >= HideCalmMs : sinceSentMs >= repeatMs);

    // ---------------------------------------------------------------- w233_story_host (Phase 2 items 1-3)
    // The host's world plays a story conversation the joiner's step started; the host tells the joiner over the scene bus (letter V) which
    // one (its node path's hash: the bus carries 80 characters, a path runs to 150), and the joiner's held copy of it is dropped.

    /// <summary>The bus letter (free in WO-179's list: H C Q A G P J X Z Y E K L R S T W are taken).</summary>
    public const char BusLetter = 'V';

    /// <summary>How long the joiner's held copy waits for the host's word before it plays in his own game (the 0.67.0 field: the host ran
    /// the replay 0.43 s after the joiner's step and refused the conversation 0.07 s later; the joiner's own fader ended 0.75 s after that).</summary>
    public const long JoinerWaitMs = 8_000;

    /// <summary>A host's word is matched to a held copy up to this long after it came (it usually comes first: the joiner's fader runs).</summary>
    public const long NoticeKeepMs = 30_000;

    /// <summary>A led conversation starts in the host's world at most this long after the gate let it through (the W231 hold for the
    /// leader beside the host is 45 s).</summary>
    public const long LedStartMs = 90_000;

    /// <summary>The leader not listening this long after the conversation started: the host decides it (nobody is kept waiting).</summary>
    public const long LeaderAbsentMs = 12_000;

    /// <summary>FNV-1a over the path's characters (both games print the same path for one node).</summary>
    public static uint PathHash(string path)
    {
        uint h = 2166136261;
        foreach (char ch in path) { h ^= (byte)ch; h *= 16777619; }
        return h;
    }

    public static bool IsStoryOp(string? text) => text is { Length: >= 3 } t && t[0] == BusLetter && t[1] == ' ';

    /// <summary>"V l &lt;hash&gt; &lt;closure&gt; &lt;tail&gt;" -- the host's world plays this conversation (the tail: the path's last part, for the log).</summary>
    public static string LedText(string path, uint closure)
    {
        string tail = path;
        int dot = tail.LastIndexOf('.');
        if (dot >= 0 && dot + 1 < tail.Length) tail = tail[(dot + 1)..];
        tail = new string(tail.Where(c => c > ' ' && c < 127).ToArray());
        if (tail.Length > 48) tail = tail[..48];
        return FormattableString.Invariant($"V l {PathHash(path):X8} {closure:X8} {tail}");
    }

    /// <summary>Item 5: the host's DLL marks the closure of the led conversation's out-ports (a local capture, bit 31) with bit 30
    /// (wo200_rules.h kLedClosureBit): its changes carry the mark to the joiner, whose game gives the leader the rewards and money.</summary>
    public const uint LedClosureMask = 0xC0000000u;
    public static bool IsLedClosure(uint closure) => (closure & LedClosureMask) == LedClosureMask;
    /// <summary>The leader is the joiner whose own copy was held (his step started the conversation) this recently.</summary>
    public const long LeaderKeepMs = 30L * 60 * 1000;
    public static bool LedChangeIsMine(bool joiner, bool on, bool inClosure, uint closure, long heldAgoMs) =>
        joiner && on && inClosure && IsLedClosure(closure) && heldAgoMs >= 0 && heldAgoMs <= LeaderKeepMs;

    /// <summary>Item 2: a jump of the host's Henry this long, while a conversation the joiner leads waits for its start in the host's world,
    /// is the conversation's own fader putting him where it plays (bench p2-rj1: 129 m, 0.3 s into an 8.6 s fade).</summary>
    public const float BringJumpM = 20f;

    /// <summary>"V b &lt;x&gt; &lt;y&gt; &lt;z&gt;" -- the host's Henry stands here now for the conversation the joiner leads: the leader is brought
    /// beside him inside the fade (the host's own position stream is quiet under a fader).</summary>
    public static string BringText(float x, float y, float z) => FormattableString.Invariant($"V b {x:F2} {y:F2} {z:F2}");

    public static bool TryParseBring(string? text, out float x, out float y, out float z)
    {
        x = y = z = 0;
        if (text is null || !text.StartsWith("V b ", StringComparison.Ordinal)) return false;
        var f = text[4..].Split(' ');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        const System.Globalization.NumberStyles ns = System.Globalization.NumberStyles.Float;
        return f.Length == 3 && float.TryParse(f[0], ns, ci, out x) && float.TryParse(f[1], ns, ci, out y) && float.TryParse(f[2], ns, ci, out z) &&
               float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);
    }

    /// <summary>"V r &lt;path&gt;" -- item 5: a reward of the conversation this joiner leads, refused for the host's Henry, is his: his game
    /// gives it (the AddReward at that quest path).</summary>
    public static string RewardText(string path) => "V r " + path;

    /// <summary>The bus letters that carry a quest path (a reward "V r", a chosen line "V q", a choice-memory mark "V u"): over the bus's
    /// 80-character budget (a path alone is ~100-140), within the wire's own limit (Protocol.W164WireTextMax, 1400).</summary>
    public const int LongTextMax = 600;

    /// <summary>w233_scene_seat: a partner's NEW seat (an object stance -- sitting, lying, kneeling, a cart -- or an unstance) waits while this
    /// game's own scene plays or positions; the seat the figure already has stays as it is (bench p2-kj1/kj2: the joiner's game sat the
    /// joiner's Henry on the Klara scene's end spot, the host's world sat the joiner's figure on the same spot 0.5 s before its own content
    /// ended, and the host's scene never placed the host's Henry there -- the conversation queued behind it never started).</summary>
    public const long SeatSceneMaxMs = 10 * 60_000;   // a scene's content longer than this (an end never logged) holds no seat
    public static bool SeatWaitsForScene(bool on, bool sceneOn, ActivityState applied, ActivityState wanted) =>
        on && sceneOn && !wanted.Equals(applied) && (ActivityState.ObjectStance(wanted.Stance) || wanted.Unstance != ActivityState.NoUnstance);
    public static bool IsLongText(string text) =>
        text.StartsWith("V r ", StringComparison.Ordinal) || text.StartsWith("V q ", StringComparison.Ordinal) || text.StartsWith("V u ", StringComparison.Ordinal);

    public static bool TryParseReward(string? text, out string path)
    {
        path = "";
        if (text is null || !text.StartsWith("V r ", StringComparison.Ordinal)) return false;
        path = text[4..].Trim();
        return path.Length is > 0 and <= 400 && path.IndexOf(' ') < 0 && path.Contains('.');
    }

    /// <summary>The host's take of its refused reward paths (op-252 sub 10 mode 0): one path a line.</summary>
    public static string[] RewardPaths(string? reply) =>
        string.IsNullOrEmpty(reply) ? [] : reply.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>How long after a led conversation's end the host still carries its refused rewards (its last out-ports run at the end).</summary>
    public const int RewardTailMs = 30_000;

    /// <summary>The host's DLL kept a chosen line of the led conversation from the host's Henry: "S &lt;dialogue&gt; &lt;sequence&gt; &lt;role&gt;"
    /// (role "-" = the line names none, "?" = not readable).</summary>
    public static bool TryParseLineRecord(string? line, out string dlg, out string seq, out string role)
    {
        dlg = seq = role = "";
        if (line is null || !line.StartsWith("S ", StringComparison.Ordinal)) return false;
        string[] f = line[2..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length != 3 || !f[0].Contains('.') || f[1].Contains('.')) return false;
        (dlg, seq, role) = (f[0], f[1], f[2]);
        return true;
    }

    /// <summary>Who gets a line's reputation change in the leader's game: the role's NPC (the talk's role map; a talk with one NPC needs
    /// none), "-" when the line names no role (every NPC of the talk, as in the host's world), "?" when the role is not known here (the XP
    /// only). The NPCs: the talk's own, eight at most, "-" when none.</summary>
    public static (string Target, string Npcs) LineTarget(string role, IReadOnlyDictionary<string, string>? roles, IReadOnlyList<string> npcs)
    {
        var list = npcs.Where(n => n.Length > 0 && n.IndexOf(' ') < 0 && n.IndexOf(',') < 0).Distinct(StringComparer.Ordinal).Take(8).ToList();
        string target = role switch
        {
            "-" or "?" => role,
            _ when roles is not null && roles.TryGetValue(role, out string? npc) && list.Contains(npc, StringComparer.Ordinal) => npc,
            _ when list.Count == 1 => list[0],
            _ => "?",
        };
        return (target, list.Count == 0 ? "-" : string.Join(',', list));
    }

    /// <summary>"V q &lt;dialogue&gt; &lt;sequence&gt; &lt;target&gt; &lt;npcs&gt;" -- a line the leader chose in the host's world: his game gives
    /// its speech XP and reputation change.</summary>
    public static string LineText(string dlg, string seq, string target, string npcs) => $"V q {dlg} {seq} {target} {npcs}";

    /// <summary>The leader: the DLL's job ("&lt;dialogue&gt; &lt;sequence&gt; &lt;target&gt; &lt;npcs&gt;") out of a "V q" text.</summary>
    public static bool TryParseLine(string? text, out string job)
    {
        job = "";
        if (text is null || !text.StartsWith("V q ", StringComparison.Ordinal) || text.Length > 404) return false;
        string[] f = text[4..].Split(' ');
        if (f.Length != 4 || f.Any(x => x.Length == 0) || !f[0].Contains('.') || f[1].Contains('.')) return false;
        job = string.Join(' ', f);
        return true;
    }

    /// <summary>"V s &lt;cid&gt;" -- the leader pressed his skip key while listening to the host's conversation &lt;cid&gt;.</summary>
    public static string SkipText(int cid) => FormattableString.Invariant($"V s {cid}");

    public static bool TryParseSkip(string? text, out int cid)
    {
        cid = -1;
        return text is not null && text.StartsWith("V s ", StringComparison.Ordinal) &&
               int.TryParse(text.AsSpan(4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out cid) && cid >= 0;
    }

    public static bool TryParseLed(string? text, out uint hash, out uint closure, out string tail)
    {
        hash = 0; closure = 0; tail = "";
        if (text is null || !text.StartsWith("V l ", StringComparison.Ordinal)) return false;
        var f = text[4..].Split(' ', 3);
        if (f.Length < 2 || f[0].Length != 8 || f[1].Length != 8) return false;
        if (!uint.TryParse(f[0], System.Globalization.NumberStyles.HexNumber, null, out hash) ||
            !uint.TryParse(f[1], System.Globalization.NumberStyles.HexNumber, null, out closure)) return false;
        tail = f.Length > 2 ? f[2] : "";
        return true;
    }

    /// <summary>The joiner's held copy: dropped (the host's word for its path came within <see cref="NoticeKeepMs"/>), played here (no
    /// word after <see cref="JoinerWaitMs"/>), or still waiting (null).</summary>
    public static bool? HeldFate(long heldAgoMs, long noticeAgoMs) =>
        noticeAgoMs >= 0 && noticeAgoMs <= NoticeKeepMs ? false : heldAgoMs >= JoinerWaitMs ? true : null;

    /// <summary>The op-252 sub 9 body: [9][mode][pathLen:2][path] (mode 0 drop, 1 run; an empty path = every held copy).</summary>
    public static byte[] HostedBody(byte sub, byte mode, string path)
    {
        var p = System.Text.Encoding.ASCII.GetBytes(path.Length > 400 ? path[..400] : path);
        var b = new byte[4 + p.Length];
        b[0] = sub; b[1] = mode;
        BitConverter.GetBytes((ushort)p.Length).CopyTo(b, 2);
        p.CopyTo(b, 4);
        return b;
    }

    /// <summary>The op-252 sub 8 body: [8][cmd][arg:4].</summary>
    public static byte[] DlgBody(byte sub, byte cmd, int arg)
    {
        var b = new byte[6];
        b[0] = sub; b[1] = cmd;
        BitConverter.GetBytes(arg).CopyTo(b, 2);
        return b;
    }

    /// <summary>The host's own confirm while the leader decides: the engine logs "Topic index N selected." before it looks at the held byte,
    /// so the line is a choice only when it is the leader's pick, or when the host may decide.</summary>
    public static bool SelectedIsChoice(bool led, bool hostMay, int pickRow, long pickAgoMs, int index) =>
        !led || hostMay || (pickRow == index && pickAgoMs >= 0 && pickAgoMs <= 20_000);

    /// <summary>The host may decide: the leader has not answered <see cref="KcdMp.Wire.W233Switch.HostMayMs"/> after the options came, or
    /// he is not listening.</summary>
    public static bool HostMay(long optionsAgoMs, bool leaderListens, long talkAgoMs) =>
        (optionsAgoMs >= 0 && optionsAgoMs >= KcdMp.Wire.W233Switch.HostMayMs) || (!leaderListens && talkAgoMs >= LeaderAbsentMs);

    // ---------------------------------------------------------------- w233_duel_lock (Phase 3 item 2)
    /// <summary>The game's own lines that end this player's lock (WO-232's bench logs): "Player: Combat player controller requested end of
    /// combat due no weapon or no enemy." and "... Unlocking from opponent due to obstacles". The kind names are the bench scene's
    /// (tools/rig/scen233.py KINDS). Null: not one of them, or not the player's controller.</summary>
    public static string? DuelBreakKind(string? line)
    {
        if (string.IsNullOrEmpty(line)) return null;
        if (line.Contains("no weapon or no enemy", StringComparison.OrdinalIgnoreCase) && line.Contains("Player", StringComparison.Ordinal)) return "no-weapon-no-enemy";
        if (line.Contains("Unlocking from opponent due to obstacles", StringComparison.OrdinalIgnoreCase)) return "obstacles";
        return null;
    }
}

/// <summary>WO-233 Phase 4 B (mp_w233_story_memory): the game's memory of a conversation's choices ("this answer was used"), kept by each
/// game in its own dialogue nodes, follows the host's world into the joiner's game (the notes' bench and engine reading: H14, H15).</summary>
public static class Wo233Memory
{
    public const string Switch = "w233_story_memory";
    /// <summary>wo228.h kSubW233Ledger.</summary>
    public const byte Sub = 11;
    public const byte ModeRead = 0, ModeMark = 1, ModeTake = 2;
    /// <summary>The host's reads are answered on its game's next frames: the answers are taken this long after the asks.</summary>
    public const int TakeAfterMs = 1500;

    /// <summary>The engine's choice row: "[ID: 436] 1) &lt;module&gt;.&lt;dialogue&gt;.&lt;dialogue&gt;.dec34.henry_mucit_nechce [used=false][priority=0]".</summary>
    public static (int Cid, string SeqPath)? ParseChoiceRow(string? line)
    {
        if (line is null || !line.StartsWith("[ID: ", StringComparison.Ordinal)) return null;
        int b = line.IndexOf(']');
        if (b < 6 || !int.TryParse(line.AsSpan(5, b - 5), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int cid)) return null;
        int p = b + 1;
        if (p >= line.Length || line[p] != ' ') return null;
        int close = line.IndexOf(") ", p, StringComparison.Ordinal);
        if (close < 0 || close == p + 1) return null;
        for (int i = p + 1; i < close; i++) if (!char.IsAsciiDigit(line[i])) return null;
        int start = close + 2, used = line.IndexOf(" [used=", start, StringComparison.Ordinal);
        if (used <= start) return null;
        string path = line[start..used];
        return path.Contains('.') && path.IndexOf(' ') < 0 ? (cid, path) : null;
    }

    /// <summary>The sequence's own name: the path's last part.</summary>
    public static string SeqName(string seqPath) => seqPath[(seqPath.LastIndexOf('.') + 1)..];

    /// <summary>Only story conversations: "open_world" (crime, punishment, minigames, barks) stays each game's own (WO-231's rule).</summary>
    public static bool IsStory(string? path) =>
        !string.IsNullOrEmpty(path) && !path.Contains("open_world", StringComparison.Ordinal) && !path.Contains("Open_world", StringComparison.Ordinal);

    /// <summary>"V u &lt;dialogue path&gt; &lt;sequence name&gt;" -- the host's world used this choice of that dialogue.</summary>
    public static string Text(string dialoguePath, string name) => "V u " + dialoguePath + " " + name;

    public static bool TryParse(string? text, out string dialoguePath, out string name)
    {
        dialoguePath = name = "";
        if (text is null || !text.StartsWith("V u ", StringComparison.Ordinal)) return false;
        var f = text[4..].Split(' ');
        if (f.Length != 2 || f[0].Length is 0 or > 400 || f[1].Length is 0 or > 120 || !f[0].Contains('.') || f[1].Contains('.')) return false;
        dialoguePath = f[0]; name = f[1];
        return true;
    }

    /// <summary>The op-252 sub-11 body: [11][mode][pathLen u16][path][nameLen u8][name].</summary>
    public static byte[] Body(byte mode, string dialoguePath, string name)
    {
        var p = System.Text.Encoding.ASCII.GetBytes(dialoguePath);
        var n = System.Text.Encoding.ASCII.GetBytes(name);
        var b = new byte[5 + p.Length + n.Length];
        b[0] = Sub; b[1] = mode;
        BitConverter.GetBytes((ushort)p.Length).CopyTo(b, 2);
        p.CopyTo(b, 4);
        b[4 + p.Length] = (byte)n.Length;
        n.CopyTo(b, 5 + p.Length);
        return b;
    }

    /// <summary>The DLL hands its answers back in a reply of at most 512 bytes (pipe_server.cpp, WO-163's batched cap), a whole quest path
    /// in each (a report's path is 140 characters: three answers a take), and keeps the rest for the next take. <c>p2-rf1</c>: one take
    /// read seq113, seq114 and henry_chce_vyslech_po_zlym, and the leader's own stance (henry_spis_mucit_nechce, the fourth) was never
    /// answered -- so it never reached his game and Necessary Evil offered him its first row only. The host takes until every name it
    /// asked about has an answer, a take brings nothing, or <see cref="MaxTakes"/> takes were made.</summary>
    public const int MaxTakes = 16;

    /// <summary>The names of <paramref name="path"/> asked about that have no answer yet (an answer of another path is not one).</summary>
    public static List<string> Unanswered(IEnumerable<string> names, string path, IEnumerable<(int Result, string Path, string Name)> answers)
    {
        var got = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in answers) if (a.Path == path) got.Add(a.Name);
        var left = new List<string>();
        foreach (string n in names) if (!got.Contains(n)) left.Add(n);
        return left;
    }

    /// <summary>The DLL's reads ("&lt;result&gt; &lt;path&gt;|&lt;name&gt;" a line; 1 = used, 0 = not, below 0 = not read).</summary>
    public static List<(int Result, string Path, string Name)> ParseAnswers(string? reply)
    {
        var list = new List<(int, string, string)>();
        if (string.IsNullOrEmpty(reply)) return list;
        foreach (var l in reply.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int sp = l.IndexOf(' '), bar = l.LastIndexOf('|');
            if (sp <= 0 || bar <= sp + 1 || bar == l.Length - 1) continue;
            if (!int.TryParse(l.AsSpan(0, sp), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int r)) continue;
            list.Add((r, l[(sp + 1)..bar], l[(bar + 1)..]));
        }
        return list;
    }
}
