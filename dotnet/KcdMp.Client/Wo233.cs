// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

/// <summary>WO-233's pure rules (docs/WO-233-findings.md).</summary>
public static class Wo233Rules
{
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
