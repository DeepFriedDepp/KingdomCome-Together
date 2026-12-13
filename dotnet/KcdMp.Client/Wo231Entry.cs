// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Reflection;
using KcdMp.Wire;

namespace KcdMp.Client;

/// <summary>WO-231 Phase 2 (mp_w231_entry_counts): which places the story watches. The list (w231-story-places.txt, embedded) is the
/// game's quest files sorted once: an area trigger counts for both players when its entry or leave runs a story step (a quest state, a
/// reward, a conversation, a scene); every other one -- trespass, crime, shops, the leash, tutorials, and the ones the sort could not
/// place -- stays each player's own. A path is matched in lower case, whole.</summary>
public static class Wo231EntryRules
{
    /// <summary>The ask's kind (WO-137's quest-ask frame, joiner -> host): text "&lt;port&gt; &lt;path&gt;" or "reset".</summary>
    public const byte AskKind = 9;

    /// <summary>How long a sent entry answers its own quiet line (the WO-200 comparison does not call it a difference).</summary>
    public const long SentAnswersMs = 60_000;

    private static readonly Lazy<Dictionary<string, HashSet<string>>> Places = new(Load);

    public static int Count => Places.Value.Count;

    private static Dictionary<string, HashSet<string>> Load()
    {
        var d = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("KcdMp.Client.w231-story-places.txt");
        if (s is null) return d;
        using var r = new StreamReader(s);
        Parse(r.ReadToEnd(), d);
        return d;
    }

    public static void Parse(string text, Dictionary<string, HashSet<string>> into)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            int tab = line.IndexOf('\t');
            if (tab <= 0) continue;
            var ports = line[(tab + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.ToLowerInvariant());
            into[line[..tab].ToLowerInvariant()] = new HashSet<string>(ports, StringComparer.Ordinal);
        }
    }

    public static bool IsEntryPort(string? port) => port is not null && port.ToLowerInvariant() is "onenter" or "onleave" or "onallenter" or "onallleave";

    /// <summary>True when this trigger's port counts for both players.</summary>
    public static bool IsStoryPlace(string? path, string? port) => IsStoryPlace(Places.Value, path, port);

    public static bool IsStoryPlace(Dictionary<string, HashSet<string>> places, string? path, string? port) =>
        path is not null && IsEntryPort(port) && places.TryGetValue(path.ToLowerInvariant(), out var ports) && ports.Contains(port!.ToLowerInvariant());

    public static string AskText(string port, string path) => port + " " + path;

    public static bool TryParseAsk(string? text, out string port, out string path)
    {
        port = path = "";
        if (text is null) return false;
        int sp = text.IndexOf(' ');
        if (sp <= 0) return false;
        port = text[..sp];
        path = text[(sp + 1)..];
        return IsEntryPort(port) && Wo137Text.IsPath(path);
    }

    public static string Result(int r) => r switch
    {
        0 => "no such node in the host's world (not loaded there)",
        1 => "ran in the host's world",
        2 => "not run: the host is inside, the party's place is unchanged",
        3 => "nothing: the same as before",
        4 => "not an area trigger",
        6 => "its out-port not found",
        _ => "?",
    };
}
