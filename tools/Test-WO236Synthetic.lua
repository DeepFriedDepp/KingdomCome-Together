-- Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
-- GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
-- content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
-- WO-236 synthetic test, against the real kdcmp.lua under MoonSharp (harness from Test-WO224Synthetic.lua).
--   (a) the one command: names, on and off, the agent's word
--   (b) the DLL has forgotten its bodies: every bound body is asked for again, spread over two seconds; the twin (no call) stays unbound
--   (c) a rider who does not sit is put up again after two misses, six times at most; switch off = never asked
--   (d) a speaker's hold carries its third word; a fight's and the switched-off one do not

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

-- Part 2: scenarios.

local RESULTS = {}
local function check(name, ok, detail)
    RESULTS[#RESULTS + 1] = (ok and "PASS  " or "FAIL  ") .. name .. (detail and ("  [" .. tostring(detail) .. "]") or "")
end
local function logCount(pat, from)
    local n = 0
    for i = (from or 0) + 1, #LOG do if string.find(LOG[i], pat, 1, true) then n = n + 1 end end
    return n
end
local function lastLog(pat)
    for i = #LOG, 1, -1 do if string.find(LOG[i], pat, 1, true) then return LOG[i] end end
    return nil
end

-- (a) the switches
do
    check("a: on unless told", KCD2MP_W236On("riders") and KCD2MP_W236On("speaker"))
    check("a: mp_w236 is registered", CCMDS["mp_w236"] ~= nil)
    KCD2MP_W236Set("riders off")
    check("a: a switch goes to the agent", string.find(LOG[#LOG], "w236_cfg", 1, true) ~= nil and string.find(LOG[#LOG], "riders=off", 1, true) ~= nil, LOG[#LOG])
    check("a: ...which holds it: nothing changed here yet", KCD2MP_W236On("riders"))
    KCD2MP_W236Cfg("riders=off,speaker=on")
    check("a: the agent's word", not KCD2MP_W236On("riders") and KCD2MP_W236On("speaker"))
    KCD2MP_W236Cfg("riders=on")
    KCD2MP_W236Set("")
    check("a: alone it asks for the numbers", string.find(LOG[#LOG], "w236_status", 1, true) ~= nil, LOG[#LOG])
    check("a: no Lua errors", #ERRS == 0, ERRS[1])
end

-- (b) the rebind
do
    NOW = 100
    KCD2MP.npcPuppets = {}
    for i = 1, 118 do KCD2MP.npcPuppets["n" .. i] = { nativeOwned = true, nativeSent = true, lastWroteX = 1, lastWroteY = 1, lastWroteZ = 1 } end
    KCD2MP.npcPuppets.free = { }
    KCD2MP.ghosts = { [1] = { istate = { nativeOwned = true } } }
    check("b: 118 copies and the partner's figure are asked for again", KCD2MP_W236Rebind() == 119)
    local bound, latest = 0, 0
    for _, p in pairs(KCD2MP.npcPuppets) do
        if p.nativeOwned or p.nativeSent then bound = bound + 1 end
        if (p.nativeRetryAt or 0) > latest then latest = p.nativeRetryAt end
    end
    check("b: none still counts as bound", bound == 0 and not KCD2MP.ghosts[1].istate.nativeOwned, bound)
    check("b: spread over two seconds", latest > 101 and latest <= 102, latest)
    check("b: a body that was never bound is left alone", KCD2MP.npcPuppets.free.nativeRetryAt == nil)
    check("b: a second call finds nothing", KCD2MP_W236Rebind() == 0)
    KCD2MP.npcPuppets = {}; KCD2MP.ghosts = {}
end

-- (c) the riders
do
    local sits, asked = false, 0
    local e = { human = { IsMounted = function() asked = asked + 1; return sits end } }
    local function run(r, secs)
        local again = 0
        for i = 1, secs * 10 do NOW = NOW + 0.1; if KCD2MP_W236RiderSeat("rider", e, r, "horse") then again = again + 1 end end
        return again
    end
    local r = { mounted = true }
    check("c: one miss is not enough", run(r, 1) == 0)
    check("c: two misses in a row: up again", run(r, 1.2) == 1)
    check("c: at most six times, then he is left", run(r, 40) == 5 and r.left236 == true)
    asked = 0; run(r, 5)
    check("c: ...and not asked any more", asked == 0, asked)
    sits = true; r = { mounted = true }; asked = 0
    check("c: one who sits is only asked, once a second", run(r, 10) == 0 and asked >= 9 and asked <= 11, asked)
    sits = false; KCD2MP_W236Cfg("riders=off"); r = { mounted = true }
    check("c: the twin: switched off nobody notices", run(r, 10) == 0)
    KCD2MP_W236Cfg("riders=on")
end

-- (d) the hold
do
    KCD2MP.npcPuppets = { klara = { nativeOwned = true } }
    KCD2MP_NpcNativeHold("klara", 2, true)
    check("d: a speaker's hold says so", string.find(LOG[#LOG], "klara 2000 talk", 1, true) ~= nil, LOG[#LOG])
    KCD2MP_NpcNativeHold("klara", 2)
    check("d: a fight's does not", string.find(LOG[#LOG], "klara 2000", 1, true) ~= nil and string.find(LOG[#LOG], "talk", 1, true) == nil, LOG[#LOG])
    KCD2MP_W236Cfg("speaker=off")
    KCD2MP_NpcNativeHold("klara", 2, true)
    check("d: nor with the switch off", string.find(LOG[#LOG], "talk", 1, true) == nil, LOG[#LOG])
    check("d: no Lua errors", #ERRS == 0, ERRS[1])
end

-- the result (Test-NpcSmoothSynthetic.ps1 reads the global OUT)
local pass, fail = 0, 0
for _, r in ipairs(RESULTS) do if r:sub(1, 4) == "PASS" then pass = pass + 1 else fail = fail + 1 end end
OUT = table.concat(RESULTS, "\n") .. string.format("\n%d passed, %d failed", pass, fail)
