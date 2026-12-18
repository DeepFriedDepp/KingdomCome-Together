# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
<#
.SYNOPSIS
    mp_avatar_soul_body: the mod's half. The avatar-key line carries the body's entity id while the switch is on (the agent then asks
    the DLL for the body's soul instead of reading the game's whole soul list), and not while it is off. No game, relay or agent needed.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Test-AvatarSoulBodySynthetic.ps1
#>
[CmdletBinding()]
param(
    [string] $KdcmpLua = '',
    [string] $MoonSharpVersion = '2.0.0.0'
)
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
& (Join-Path $toolsDir 'Test-NpcSmoothSynthetic.ps1') `
    -KdcmpLua $KdcmpLua -MoonSharpVersion $MoonSharpVersion `
    -Scenario (Join-Path $toolsDir 'Test-AvatarSoulBodySynthetic.lua') `
    -Title 'mp_avatar_soul_body: synthetic Lua test'
exit $LASTEXITCODE
