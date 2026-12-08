// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System.Diagnostics;

namespace KCDMP_launcher.Models
{
    /// <summary>
    /// DLC in co-op: which Steam app the game process belongs to. The game asks Steam for DLC ownership under that
    /// app. Started directly, the Modding Tools build belongs to 2429020 (Modding Tools, via its steam_appid.txt),
    /// which owns no DLC, so every paid DLC logs "active: N" (docs/WO-145-retail-census.md 5.1/5.2). Started with
    /// SteamAppId / SteamGameId = 1771300 (KCD2 retail, which every player owns), Steam answers for the player's
    /// own DLC. steam_api reads the two variables when it initialises, before steam_appid.txt, as
    /// KcdMp.Steam.SteamSession already relies on. Only the game process: the agent and relay set their own.
    /// Switch: AppSettings.GameUsesRetailSteamApp (on by default).
    /// </summary>
    public static class GameSteamApp
    {
        /// <summary>KCD2 retail's Steam app id: the app the DLC belong to.</summary>
        public const string RetailAppId = "1771300";

        /// <summary>Sets the game's Steam app on <paramref name="psi"/> (UseShellExecute must be false);
        /// true when it was set. Off leaves the environment as it was: the old behaviour.</summary>
        public static bool Apply(ProcessStartInfo psi, bool useRetailApp)
        {
            if (!useRetailApp) return false;
            psi.Environment["SteamAppId"] = RetailAppId;
            psi.Environment["SteamGameId"] = RetailAppId;
            return true;
        }
    }
}
