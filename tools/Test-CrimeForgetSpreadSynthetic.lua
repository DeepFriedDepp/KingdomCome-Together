-- Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
-- GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
-- content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
-- mp_crime_forget_spread synthetic test, against the real kdcmp.lua under MoonSharp (harness from Test-WO151Synthetic.lua).
--   (a) default on, registered
--   (b) on: a cleared crime in a crowded city (300 NPCs) -- at most 120 told in the frame of the call, the guard among them, the rest
--       the nearest; then a few per timer step until every NPC in the radius was told, none twice
--   (c) off (the twin): all 300 in one frame -- (b)'s first check fails with the switch off
-- What this proves: the Lua half. Live: the whole city (820, 977 NPCs at 300 m) in one frame never let the game answer again.

NOW = 0
os.clock = function() return NOW end
LOG = {}; TIMERS = {}; ENTS = {}; ERRS = {}; TOASTS = {}; SPHERE = {}
CMDS = {}; DRAWS = {}; SPAWNS = {}; CCMDS = {}; LOCKS = {}; MSGS = {}
WUIDS = {}

local function mkstub()
    return setmetatable({}, { __index = function(_, k) return function(...) return nil end end })
end
System = mkstub()
System.LogAlways = function(s) LOG[#LOG + 1] = tostring(s) end
System.GetCVarValue = function() return "0" end
System.GetCVar = function() return "0" end
System.GetEntityByName = function(n) return ENTS[n] end
System.GetEntitiesInSphere = function() return SPHERE end
System.ExecuteCommand = function(s) CMDS[#CMDS + 1] = tostring(s) end
System.DrawText = function(x, y, text, size) DRAWS[#DRAWS + 1] = { x = x, y = y, text = tostring(text) } end
System.RemoveEntity = function(eid) for n, e in pairs(ENTS) do if e.id == eid then ENTS[n] = nil end end end
System.AddCCommand = function(name, body, help) CCMDS[name] = { body = tostring(body), help = tostring(help or "") } end
System.GetTerrainElevation = function(p) return 0 end
WRONG_ENTITY = nil   -- what System.GetEntity answers (the live L4 trap: an unrelated entity for a WUID)
System.GetEntity = function(id) if WRONG_ENTITY then return WRONG_ENTITY end for _, e in pairs(ENTS) do if e.id == id then return e end end return nil end
Script = mkstub()
Script.SetTimer = function(ms, f) TIMERS[#TIMERS + 1] = { ms = ms, f = f, at = NOW } end
Game = mkstub(); AI = mkstub(); Sound = mkstub(); Physics = mkstub(); Terrain = mkstub()
Physics.RayWorldIntersection = function() return nil end   -- nothing in the way: every witness in range sees
Game.AddSaveLock = function(name, desc) if LOCKS[name] then return false end LOCKS[name] = true; return true end
Game.RemoveSaveLock = function(name) local had = LOCKS[name] == true; LOCKS[name] = nil; return had end
UIAction = mkstub()
UIAction.CallFunction = function(panel, inst, fn, text) TOASTS[#TOASTS + 1] = tostring(text) end
WORLD_T = 1000
Calendar = { GetWorldTime = function() return WORLD_T end, SetWorldTime = function(t) WORLD_T = t end,
             GetWorldTimeRatio = function() return 15 end, SetWorldTimeRatio = function() end }
XGenAIModule = mkstub()
XGenAIModule.GetEntityByWUID = function(w) return WUIDS[w] end
XGenAIModule.MakeTableFromType = function(kind) return { kind = kind, information = {} } end
XGenAIModule.SendMessageToEntityData = function(id, kind, t) MSGS[#MSGS + 1] = { id = id, kind = kind, t = t } end

MOUNTED = false
HORSE_WUID = nil
player = { id = 1, this = { id = 777 }, GetName = function(self) return "Dude" end,
           px = 0, py = 0, pz = 0,
           GetWorldPos = function(self) return { x = player.px, y = player.py, z = player.pz } end,
           GetWorldAngles = function() return { x = 0, y = 0, z = 0 } end,
           GetLinkedParent = function() return nil end,
           actor = { GetHealth = function() return 100 end, IsDead = function() return false end },
           human = { IsMounted = function() return MOUNTED end, GetHorse = function() return HORSE_WUID end,
                     IsInDialog = function() return false end, IsRiding = function() return nil end },
           inventory = { GetCountOfClass = function() return 0 end } }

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
local function lastLog(pat)
    for i = #LOG, 1, -1 do if string.find(LOG[i], pat, 1, true) then return LOG[i] end end
    return nil
end
local function runTimers()
    local due = TIMERS; TIMERS = {}
    for _, t in ipairs(due) do pcall(t.f) end
end

-- a crowded city: N NPCs, one every metre east of the player; NPC 250 is a guard
local N = 300
local function city()
    ENTS = {}; SPHERE = {}; MSGS = {}; TIMERS = {}
    for i = 1, N do
        local name = "city_npc_" .. i
        local e = { class = (i % 2 == 0) and "NPC_Female" or "NPC", id = "eid:" .. i, px = i, py = 0, pz = 0, ctx = {} }
        e.this = { id = "this:" .. i }
        e.GetName = function() return name end
        e.GetWorldPos = function(self) return { x = self.px, y = self.py, z = self.pz } end
        e.soul = { HasScriptContext = function(_, c) return e.ctx[c] == true end }
        ENTS[name] = e
        SPHERE[#SPHERE + 1] = e
    end
    ENTS["city_npc_250"].ctx["crime_isAuthority"] = true
end
local function told()
    local ids, seen, dup = {}, {}, 0
    for _, m in ipairs(MSGS) do
        if m.kind == "crime:forgetCrimesData" then
            if seen[m.id] then dup = dup + 1 end
            seen[m.id] = true
            ids[#ids + 1] = tonumber(string.match(tostring(m.id), "(%d+)$"))
        end
    end
    return ids, dup
end

-- (a) the switch: on by default, registered
check("a: mp_crime_forget_spread is on by default", KCD2MP.w151.forgetSpread ~= false)
check("a: mp_crime_forget_spread is registered", CCMDS["mp_crime_forget_spread"] ~= nil)

-- (b) on: the nearest at once (the guard first), never the whole city in one frame; every NPC is told once in the end
do
    city(); NOW = 100
    KCD2MP_W151Forget(300, "test")
    local now, dup = told()
    check("b: on -- at most 120 NPCs are told in the frame of the call", #now <= 120, #now)
    check("b: the guard is among them", (function() for _, id in ipairs(now) do if id == 250 then return true end end return false end)())
    local nearest = true
    for k = 2, #now do if now[k] ~= 250 and now[k] > 121 then nearest = false end end
    check("b: the others told at once are the nearest", nearest, table.concat(now, ",", 1, math.min(#now, 12)))
    for _ = 1, 200 do NOW = NOW + 0.1; runTimers() end
    local all; all, dup = told()
    check("b: in the end every NPC in the radius is told", #all == N, #all)
    check("b: none twice", dup == 0, dup)
    check("b: logged with the spread", lastLog("WO151-CRIME forget spread done: 180 more NPC(s)") ~= nil, lastLog("WO151-CRIME forget"))
end

-- (c) off (the twin): every NPC in the same frame, as before
do
    KCD2MP_W151SetForgetSpread("off")
    city(); NOW = 200
    KCD2MP_W151Forget(300, "test-off")
    local now = told()
    check("c: off -- all of them in the frame of the call", #now == N, #now)
    KCD2MP_W151SetForgetSpread("on")
end
check("no Lua errors", #ERRS == 0, ERRS[1])

local pass, fail = 0, 0
for _, r in ipairs(RESULTS) do if r:sub(1, 4) == "PASS" then pass = pass + 1 else fail = fail + 1 end end
OUT = table.concat(RESULTS, string.char(10)) .. string.format(string.char(10) .. "%d passed, %d failed", pass, fail)
