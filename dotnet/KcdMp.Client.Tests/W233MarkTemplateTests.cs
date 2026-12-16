// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Text.RegularExpressions;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>WO-233: every mark_&lt;word&gt; console command takes words after it as the note. The engine answers "Too many arguments" and runs
/// nothing for a command whose template has no %line; so each registration carries the note form [==[%line]==] (the engine inserts the typed
/// rest of the line already quoted, and nothing when none is typed: a bare command gives "", words give '"x y"', and inside the long bracket a
/// typed quote or backslash cannot break the Lua chunk). The `mark` command takes the same form.</summary>
public class W233MarkTemplateTests
{
    private static string Lua()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "AGENTS.md"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!, "kdcmp", "Data", "Scripts", "Startup", "kdcmp.lua"));
    }

    /// <summary>The engine's substitution of %line: the typed rest of the line already quoted, nothing when bare.</summary>
    private static string Substitute(string template, string typedRest) =>
        template.Replace("%line", typedRest.Length == 0 ? "" : "\"" + typedRest + "\"");

    [Fact]
    public void Every_mark_registration_carries_the_note_form_and_no_quoted_placeholder()
    {
        string lua = Lua();
        var m = Regex.Match(lua, "System\\.AddCCommand\\(\"mark_\" \\.\\. w, (\"[^\\n]*?\"), ");
        Assert.True(m.Success, "the mark_<word> registration loop was not found");
        string template = m.Groups[1].Value;
        Assert.Contains("[==[%line]==]", template);
        Assert.DoesNotMatch("[\"']%line[\"']", template);
        Assert.DoesNotContain("%LINE", template);
        // the loop registers every word in KCD2MP_MARKS, including the plain "odd"
        Assert.Contains("\"odd\"", Regex.Match(lua, "KCD2MP_MARKS = \\{[^}]*\\}", RegexOptions.Singleline).Value);
    }

    [Theory]
    [InlineData("", "KCD2MP_Mark('odd', [==[]==])")]
    [InlineData("camera", "KCD2MP_Mark('odd', [==[\"camera\"]==])")]
    [InlineData("camera angle off", "KCD2MP_Mark('odd', [==[\"camera angle off\"]==])")]
    [InlineData("fine, again; it's odd!", "KCD2MP_Mark('odd', [==[\"fine, again; it's odd!\"]==])")]
    [InlineData("he said \"stop\" \\ then left", "KCD2MP_Mark('odd', [==[\"he said \"stop\" \\ then left\"]==])")]
    public void The_typed_line_lands_inside_one_long_bracket(string typed, string expected)
    {
        string t = "KCD2MP_Mark('odd', [==[%line]==])";
        string got = Substitute(t, typed);
        Assert.Equal(expected, got);
        // exactly one long string: opened once, closed once, at the end -- a typed quote or backslash cannot end it early
        Assert.Equal(1, Regex.Matches(got, Regex.Escape("[==[")).Count);
        Assert.Equal(1, Regex.Matches(got, Regex.Escape("]==]")).Count);
        Assert.EndsWith("]==])", got);
    }

    [Fact]
    public void The_mark_command_takes_the_same_long_bracket_note()
    {
        string lua = Lua();
        Assert.Contains("System.AddCCommand(\"mark\", 'KCD2MP_MarkNote([==[%line]==])'", lua);
        Assert.DoesNotContain("KCD2MP_MarkNote(%line)", lua);
    }

    [Fact]
    public void Mark_takes_a_table_or_a_string_note()
    {
        string lua = Lua();
        int i = lua.IndexOf("function KCD2MP_Mark(word, note, viaMarkCommand)", StringComparison.Ordinal);
        Assert.True(i > 0);
        string body = lua.Substring(i, 900);
        Assert.Contains("type(note) == \"table\"", body);
        Assert.Contains("note = note[1]", body);
    }

    [Fact]
    public void The_period_key_and_the_menu_still_call_mark_with_the_bare_word()
    {
        string lua = Lua();
        Assert.Contains("KCD2MP_Mark(\"odd\")", lua);
        Assert.Contains("fn = \"KCD2MP_Mark\", arg = \"odd\"", lua);
    }
}
