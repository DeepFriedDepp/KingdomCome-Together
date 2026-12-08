// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace KCDMP_launcher.Models
{
    /// <summary>
    /// Facial animations in conversations (docs/DLC-IN-COOP.md section 4). The Modding Tools build ships no
    /// Data\Facials, so it logs "Facial pak can't be opened" and every face stays still while people talk. The retail
    /// game has the data (Data\Facials\Facials_&lt;language&gt;-partN.pak). On the player's click (Settings, after a
    /// confirmation) the launcher links the retail folder into the Modding Tools install as a directory junction: no
    /// copy, no extra space, and it follows the retail game's updates. AGENTS.md rule 2 exception: this fork only,
    /// never automatic, undone by <see cref="Unlink"/> (removes the junction, never a real folder or a retail file).
    /// </summary>
    public static class FacialData
    {
        public enum State
        {
            /// <summary>No Modding Tools game path set yet.</summary>
            NoGame,
            /// <summary>Data\Facials is missing in the Modding Tools install: faces stay still.</summary>
            Missing,
            /// <summary>Data\Facials is a link (junction) with the data behind it.</summary>
            Linked,
            /// <summary>Data\Facials is a real folder with the data (copied by hand): nothing to do.</summary>
            Present,
            /// <summary>Data\Facials is a link whose target is gone or holds no data (the retail game moved).</summary>
            BrokenLink,
        }

        public const string RetailFolderName = "KingdomComeDeliverance2";

        /// <summary>The install root of the game whose KingdomCome.exe is <paramref name="gameExePath"/> (root\Bin\config\exe).</summary>
        public static string? RootOf(string? gameExePath)
        {
            if (string.IsNullOrWhiteSpace(gameExePath)) return null;
            string? bin = Path.GetDirectoryName(Path.GetDirectoryName(gameExePath));
            return string.IsNullOrEmpty(bin) ? null : Path.GetDirectoryName(bin);
        }

        public static string FacialsOf(string root) => Path.Combine(root, "Data", "Facials");

        /// <summary>The folder holds facial paks.</summary>
        public static bool HasFacialPaks(string? dir)
        {
            try { return !string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.pak").Any(); }
            catch { return false; }
        }

        /// <summary>A retail KCD2 install with facial data: the folder the player picks.</summary>
        public static bool IsRetailRoot(string? root) => !string.IsNullOrWhiteSpace(root) && HasFacialPaks(FacialsOf(root));

        /// <summary>The retail install beside the Modding Tools one (the same Steam library), if it has facial data.</summary>
        public static string? DetectRetail(string? toolsRoot)
        {
            if (string.IsNullOrWhiteSpace(toolsRoot)) return null;
            string? common = Path.GetDirectoryName(toolsRoot.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(common)) return null;
            string candidate = Path.Combine(common, RetailFolderName);
            return IsRetailRoot(candidate) ? candidate : null;
        }

        private static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return false; }
        }

        private static bool Exists(string path)
        {
            try { File.GetAttributes(path); return true; }   // true for a broken junction too, unlike Directory.Exists
            catch { return false; }
        }

        public static State Check(string? toolsRoot)
        {
            if (string.IsNullOrWhiteSpace(toolsRoot)) return State.NoGame;
            string dst = FacialsOf(toolsRoot);
            if (!Exists(dst)) return State.Missing;
            bool data = HasFacialPaks(dst);
            if (IsLink(dst)) return data ? State.Linked : State.BrokenLink;
            return data ? State.Present : State.Missing;
        }

        /// <summary>
        /// Links retail\Data\Facials to toolsRoot\Data\Facials (a junction: no administrator rights needed). Refused when
        /// the retail folder has no facial data or anything already stands at the target. Returns null on success, else why.
        /// </summary>
        public static string? Link(string? toolsRoot, string? retailRoot)
        {
            if (string.IsNullOrWhiteSpace(toolsRoot)) return "Set the Modding Tools game path first.";
            if (!IsRetailRoot(retailRoot)) return "That folder has no Data\\Facials with facial data. Pick the original KCD2 folder (KingdomComeDeliverance2).";
            string dst = FacialsOf(toolsRoot), src = FacialsOf(retailRoot!);
            if (Exists(dst)) return $"Something is already at {dst}; nothing was changed.";
            if (!Directory.Exists(Path.GetDirectoryName(dst))) return $"The Modding Tools install has no Data folder at {toolsRoot}.";
            try
            {
                var psi = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in new[] { "/c", "mklink", "/J", dst, src }) psi.ArgumentList.Add(a);
                using var p = Process.Start(psi);
                if (p is null) return "Windows did not start the link command.";
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                if (Check(toolsRoot) == State.Linked) return null;
                return "The link was not created" + (string.IsNullOrWhiteSpace(err) ? "." : ": " + err.Trim());
            }
            catch (Exception e) { return "The link was not created: " + e.Message; }
        }

        /// <summary>Removes the junction (only a link: a real folder and the retail files are never touched). Null on success.</summary>
        public static string? Unlink(string? toolsRoot)
        {
            if (string.IsNullOrWhiteSpace(toolsRoot)) return "Set the Modding Tools game path first.";
            string dst = FacialsOf(toolsRoot);
            if (!Exists(dst)) return null;
            if (!IsLink(dst)) return $"{dst} is a real folder, not the launcher's link; it was left alone.";
            try { Directory.Delete(dst, recursive: false); return null; }   // a junction: removes the link only
            catch (Exception e) { return "The link was not removed: " + e.Message; }
        }
    }
}
