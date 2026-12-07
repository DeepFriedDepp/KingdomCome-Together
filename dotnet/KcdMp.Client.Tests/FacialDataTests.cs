// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KCDMP_launcher.Models;
using Xunit;

namespace KcdMp.Client.Tests;

/// <summary>Facial animations in conversations: the launcher's link to the original game's facial data
/// (KCDMP_launcher/Models/FacialData.cs). Temp folders only; a stand-in pak is an empty file.</summary>
public sealed class FacialDataTests : IDisposable
{
    private readonly string _common = Path.Combine(Path.GetTempPath(), "facials-" + Guid.NewGuid().ToString("N"));
    private string Tools => Path.Combine(_common, "KCD2Mod");
    private string Retail => Path.Combine(_common, FacialData.RetailFolderName);
    private string ToolsExe => Path.Combine(Tools, "Bin", "Win64ReleaseSteamLTO_DLL", "KingdomCome.exe");

    public FacialDataTests()
    {
        Directory.CreateDirectory(Path.Combine(Tools, "Data"));
        Directory.CreateDirectory(FacialData.FacialsOf(Retail));
        File.WriteAllBytes(Path.Combine(FacialData.FacialsOf(Retail), "Facials_german-part0.pak"), Array.Empty<byte>());
    }

    public void Dispose()
    {
        try { FacialData.Unlink(Tools); Directory.Delete(_common, recursive: true); } catch { }
    }

    [Fact]
    public void The_install_root_is_two_folders_above_Bin()
    {
        Assert.Equal(Tools, FacialData.RootOf(ToolsExe));
        Assert.Null(FacialData.RootOf(""));
    }

    [Fact]
    public void The_original_game_is_found_beside_the_Modding_Tools_install()
    {
        Assert.True(FacialData.IsRetailRoot(Retail));
        Assert.False(FacialData.IsRetailRoot(Tools));
        Assert.Equal(Retail, FacialData.DetectRetail(Tools));
    }

    [Fact]
    public void No_facial_data_is_Missing_and_a_real_folder_with_paks_is_Present()
    {
        Assert.Equal(FacialData.State.NoGame, FacialData.Check(null));
        Assert.Equal(FacialData.State.Missing, FacialData.Check(Tools));
        Directory.CreateDirectory(FacialData.FacialsOf(Tools));
        Assert.Equal(FacialData.State.Missing, FacialData.Check(Tools));   // an empty folder: still no data
        File.WriteAllBytes(Path.Combine(FacialData.FacialsOf(Tools), "Facials_english-part0.pak"), Array.Empty<byte>());
        Assert.Equal(FacialData.State.Present, FacialData.Check(Tools));
    }

    [Fact]
    public void A_real_folder_is_never_removed_and_nothing_is_linked_over_it()
    {
        Directory.CreateDirectory(FacialData.FacialsOf(Tools));
        File.WriteAllBytes(Path.Combine(FacialData.FacialsOf(Tools), "x.pak"), Array.Empty<byte>());
        Assert.NotNull(FacialData.Unlink(Tools));
        Assert.True(File.Exists(Path.Combine(FacialData.FacialsOf(Tools), "x.pak")));
        Assert.NotNull(FacialData.Link(Tools, Retail));
    }

    [Fact]
    public void A_folder_without_facial_data_is_refused()
    {
        Assert.NotNull(FacialData.Link(Tools, Tools));
        Assert.Equal(FacialData.State.Missing, FacialData.Check(Tools));
    }

    // The twin pair: linked, faces have data (Linked); the link removed, back to Missing with the original untouched.
    [Fact]
    public void Link_then_unlink_on_Windows()
    {
        if (!OperatingSystem.IsWindows()) return;   // mklink /J is Windows' own command
        Assert.Null(FacialData.Link(Tools, Retail));
        Assert.Equal(FacialData.State.Linked, FacialData.Check(Tools));
        Assert.Null(FacialData.Unlink(Tools));
        Assert.Equal(FacialData.State.Missing, FacialData.Check(Tools));
        Assert.True(File.Exists(Path.Combine(FacialData.FacialsOf(Retail), "Facials_german-part0.pak")));
    }
}
