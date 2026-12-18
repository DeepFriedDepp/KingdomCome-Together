-- Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
-- GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
-- content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
-- mp_avatar_soul_body synthetic test, against the real kdcmp.lua under MoonSharp (harness from Test-WO224Synthetic.lua).
--   (a) default on, registered
--   (b) on: the avatar-key line carries the body's entity id (the agent asks the DLL for that body's soul)
--   (c) off (the twin): the line is the old two fields -- the agent reads the soul list; this test's (b) fails with the switch off
-- What this proves: the mod's half. The agent's half is Wo144Tests (TryBodyEid); the DLL's op is WO-147's.

NOW = 0
os.clock = function() return NOW end
LOG = {}; TIMERS = {}; ENTS = {}; ERRS = {}; UICALLS = {}; CMDS = {}; CCMDS = {}; DRAWS = {}; LABELS = {}
CVARS = { wh_pl_FastTravelEnabled = 1 }

local function mkstub()
    return setmetatable({}, { __index = function(_, k) return function(...) return nil end end })
end
System = mkstub()
System.LogAlways = function(s) LOG[#LOG + 1] = tostring(s) end
System.GetCVarValue = function() return "0" end
System.GetCVar = function(n) return CVARS[n] end
System.SetCVar = function(n, v) CVARS[n] = tonumber(v) end
System.GetEntityByName = function(n) return ENTS[n] end
System.GetEntitiesInSphere = function() return {} end
System.ExecuteCommand = function(s) CMDS[#CMDS + 1] = tostring(s) end
System.DrawText = function(x, y, text, size) DRAWS[#DRAWS + 1] = { x = x, y = y, text = tostring(text), size = size } end
System.DrawLabel = function(pos, size, text) LABELS[#LABELS + 1] = tostring(text) end
System.GetViewport = function() return { x = 0, y = 0, width = 1920, height = 1080 } end
System.AddCCommand = function(name, body, help) CCMDS[name] = { body = tostring(body), help = tostring(help or "") } end
System.RemoveEntity = function(eid) for n, e in pairs(ENTS) do if e.id == eid then ENTS[n] = nil end end end
Script = mkstub()
Script.SetTimer = function(ms, f) TIMERS[#TIMERS + 1] = { ms = ms, f = f, at = NOW } end
Game = mkstub(); AI = mkstub(); Sound = mkstub(); Physics = mkstub(); Terrain = mkstub()
UIAction = mkstub()
UIAction.CallFunction = function(panel, inst, fn, text) UICALLS[#UICALLS + 1] = { panel = panel, fn = fn, text = tostring(text) } end
Calendar = { GetWorldTime = function() return 12345 end, SetWorldTime = function() end }

P = { dialog = false, dead = false, ko = false, stood = 0 }
player = { id = 1, GetName = function(self) return "Dude" end,
           GetWorldPos = function() return { x = 0, y = 0, z = 0 } end,
           GetWorldAngles = function() return { x = 0, y = 0, z = 0 } end,
           actor = { GetHealth = function() return 100 end, IsDead = function() return P.dead end,
                     IsUnconscious = function() return P.ko end, StandUp = function() P.stood = P.stood + 1 end },
           human = { IsInDialog = function() return P.dialog end, IsMounted = function() return false end },
           soul = { GetState = function() return 100 end } }

-- The engine's Player class table, so kdcmp.lua installs its OnAction hooks over "the game's own handler".
GAME_ONACTION = 0
Player = { Client = { OnAction = function(...) GAME_ONACTION = GAME_ONACTION + 1 end },
           OnAction = function(...) GAME_ONACTION = GAME_ONACTION + 1 end }

local rawpcall = pcall
pcall = function(f, ...)
    local r = { rawpcall(f, ...) }
    if not r[1] then ERRS[#ERRS + 1] = tostring(r[2]) end
    return table.unpack(r)
end

-- @@KDCMP@@

local RESULTS = {}
local function check(name, ok, detail)
    RESULTS[#RESULTS + 1] = (ok and "PASS  " or "FAIL  ") .. name .. (detail and ("  [" .. tostring(detail) .. "]") or "")
end
local function lastLog(pat)
    for i = #LOG, 1, -1 do if string.find(LOG[i], pat, 1, true) then return LOG[i] end end
    return nil
end

-- a partner's avatar: entity id and GUID as the engine prints and returns them
local avatar = { id = setmetatable({}, { __tostring = function() return "userdata: 0000000000540193" end }),
                 GetGUID = function() return { value0 = 0x59B6, value1 = 0x77FC, value2 = 0x4936, value3 = 0x90CB } end,
                 GetName = function() return "kcd2mp_0" end, GetWorldPos = function() return { x = 1, y = 2, z = 3 } end }
KCD2MP.ghosts["0"] = { entity = avatar }

check("a: the switch is on by default", KCD2MP.w144.soulBody ~= false)
check("a: mp_avatar_soul_body is registered", CCMDS["mp_avatar_soul_body"] ~= nil)

check("b: the key is asked", KCD2MP_W144AvatarKey("0") == true)
local line = lastLog("w144_avatar") or ""
check("b: on -- the line carries the body's entity id", string.find(line, "w144_avatar 0 b659fc773649cb90 0000000000540193", 1, true) ~= nil, line)

KCD2MP_SetAvatarSoulBody("off")
KCD2MP_W144AvatarKey("0")
line = lastLog("w144_avatar") or ""
check("c: off -- the old line, two fields", string.match(line, "w144_avatar 0 b659fc773649cb90%s*$") ~= nil, line)
check("c: off is logged", lastLog("WO144-SWITCH mp_avatar_soul_body off") ~= nil)
KCD2MP_SetAvatarSoulBody("on")
check("no Lua errors", #ERRS == 0, ERRS[1])

local pass, fail = 0, 0
for _, r in ipairs(RESULTS) do if r:sub(1, 4) == "PASS" then pass = pass + 1 else fail = fail + 1 end end
OUT = table.concat(RESULTS, string.char(10)) .. string.format(string.char(10) .. "%d passed, %d failed", pass, fail)
