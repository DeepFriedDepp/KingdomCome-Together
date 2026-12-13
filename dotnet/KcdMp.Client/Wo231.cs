// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
namespace KcdMp.Client;

/// <summary>WO-231 rules, pure and testable. Other members live in other files of this partial class.</summary>
public static partial class Wo231Rules
{
    /// <summary>WO-231 Phase 3.A: the host's answer to a replay of a step his world already took (mp_w231_step_once).</summary>
    public const string StepOnceVerdict = "refused-step-once";

    /// <summary>
    /// A minigame a player starts is his own; it never starts on the partner's game. True for the dice dialogue's
    /// out-ports (startminigame, open_kodex_kostky, setgamelevel_*) and for any path inside a ".minihry." module.
    /// The minihry modules in the quest scripts are kostky (dice), alchymie, kovareni and lockpicking; all four sit under
    /// open_world.minihry.*, so the path test covers them without naming their ports.
    /// </summary>
    public static bool IsMinigameStart(string? path, string? port)
    {
        if (port is not null &&
            (port.Equals("startminigame", StringComparison.OrdinalIgnoreCase)
             || port.Equals("open_kodex_kostky", StringComparison.OrdinalIgnoreCase)
             || port.StartsWith("setgamelevel_", StringComparison.OrdinalIgnoreCase)))
            return true;
        return path is not null && path.Contains(".minihry.", StringComparison.OrdinalIgnoreCase);
    }
}
