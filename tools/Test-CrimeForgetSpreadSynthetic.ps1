# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
<#
.SYNOPSIS
    mp_crime_forget_spread: a cleared crime is forgotten by the nearest NPCs at once and by the rest a few at a time, never by a
    whole city in one frame; off = every NPC at once. No game, relay or agent needed.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Test-CrimeForgetSpreadSynthetic.ps1
#>
[CmdletBinding()]
param(
    [string] $KdcmpLua = '',
    [string] $MoonSharpVersion = '2.0.0.0'
)
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
& (Join-Path $toolsDir 'Test-NpcSmoothSynthetic.ps1') `
    -KdcmpLua $KdcmpLua -MoonSharpVersion $MoonSharpVersion `
    -Scenario (Join-Path $toolsDir 'Test-CrimeForgetSpreadSynthetic.lua') `
    -Title 'mp_crime_forget_spread: synthetic Lua test'
exit $LASTEXITCODE
