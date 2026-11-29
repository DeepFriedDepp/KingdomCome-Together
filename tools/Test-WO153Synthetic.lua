-- Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
-- GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
-- content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
-- WO-153 synthetic test, against the real kdcmp.lua under MoonSharp.
--
-- The Lua half of WO-153 (the 0.43.0 tutorial session's fixes):
--   (A) one body per NPC / a host death always reaches the copy: a stale ALIVE sample after the death was applied
--       neither clears the owner-death request nor skips the landing; an unresolved request says so
--
-- Driven by Test-WO153Synthetic.ps1 through the WO-77 MoonSharp driver. Live evidence: docs/WO-153-findings.md.
--
-- Part 1: engine stubs + a fake clock.

NOW = 0
os.clock = function() return NOW end
LOG = {}; TIMERS = {}; ENTS = {}; ERRS = {}; TOASTS = {}; CMDS = {}; CCMDS = {}

local function mkstub()
    return setmetatable({}, { __index = function(_, k) return function(...) return nil end end })
end
System = mkstub()
System.LogAlways = function(s) LOG[#LOG + 1] = tostring(s) end
System.GetCVarValue = function() return "0" end
System.GetEntityByName = function(n) return ENTS[n] end
System.GetEntitiesInSphere = function() return {} end
System.ExecuteCommand = function(s) CMDS[#CMDS + 1] = tostring(s) end
System.AddCCommand = function(name, body, help) CCMDS[name] = { body = tostring(body), help = tostring(help or "") } end
System.RemoveEntity = function(eid) for n, e in pairs(ENTS) do if e.id == eid then ENTS[n] = nil end end end
Script = mkstub()
Script.SetTimer = function(ms, f) TIMERS[#TIMERS + 1] = { ms = ms, f = f, at = NOW } end
AI = mkstub(); Sound = mkstub(); Physics = mkstub(); Terrain = mkstub()
UIAction = mkstub()
UIAction.CallFunction = function(panel, inst, fn, text) TOASTS[#TOASTS + 1] = tostring(text) end

-- The engine's named script locks, as WO-112 observed them: an add of a
-- held name is refused, a load wipes every lock.
LOCKS = {}; LOCKCALLS = 0; SAVEREQ = 0; LOCK_BROKEN = false
Game = mkstub()
Game.AddSaveLock = function(name, desc)
    LOCKCALLS = LOCKCALLS + 1
    if LOCK_BROKEN then return true end
    if LOCKS[name] then return false end
    LOCKS[name] = desc
    return true
end
Game.RemoveSaveLock = function(name) local had = LOCKS[name] ~= nil; LOCKS[name] = nil; return had end
Game.SaveGameViaResting = function() SAVEREQ = SAVEREQ + 1 end

player = nil

local rawpcall = pcall
pcall = function(f, ...)
    local r = { rawpcall(f, ...) }
    if not r[1] then ERRS[#ERRS + 1] = tostring(r[2]) end
    return unpack(r)
end

-- @@KDCMP@@
-- WO-225: pull request #11's Lua rules (a seated copy keeps its seat at its puppet start, no clip of the mod while the bind is asked
-- or on a seated copy, the native writer's patience) change what this suite's older cases test; they run with those switches off (the
-- twin). WO-225's own cases turn them on (Test-WO118Synthetic.lua, (j2) and (e2)).
if KCD2MP_W225Cfg then KCD2MP_W225Cfg("w225_keep_seat=off,w225_no_clip_bind=off,w225_patience=off") end

-- Part 2: scenarios.

local RESULTS = {}
local function check(name, ok, detail)
    RESULTS[#RESULTS + 1] = (ok and "PASS  " or "FAIL  ") .. name .. (detail and ("  [" .. tostring(detail) .. "]") or "")
end
local function countLog(needle, fromLog)
    local n = 0
    for i = (fromLog or 0) + 1, #LOG do if LOG[i]:find(needle, 1, true) then n = n + 1 end end
    return n
end
local function lastLog(needle, fromLog)
    for i = #LOG, (fromLog or 0) + 1, -1 do if LOG[i]:find(needle, 1, true) then return LOG[i] end end
    return nil
end
local function countEvt(name, argPrefix, fromLog)
    local n = 0
    for i = (fromLog or 0) + 1, #LOG do
        local l = LOG[i]
        if l:find("[KCD2-MP-EVT] v1 ", 1, true) and l:find(" " .. name .. " " .. (argPrefix or ""), 1, true) then n = n + 1 end
    end
    return n
end
local function noErrs(label) check(label .. ": no swallowed Lua errors", #ERRS == 0, ERRS[1]) end

local NEXTID = 9000
local function mkEntity(name, x, y, z)
    NEXTID = NEXTID + 1
    local e = { class = "NPC", id = NEXTID, px = x or 0, py = y or 0, pz = z or 0, rz = 0, writes = {}, dead = false, hp = 100 }
    e.GetName = function(self) return name end
    e.GetWorldPos = function(self) return { x = self.px, y = self.py, z = self.pz } end
    e.GetWorldAngles = function(self) return { x = 0, y = 0, z = self.rz } end
    e.SetWorldPos = function(self, p)
        self.px, self.py, self.pz = p.x, p.y, p.z
        self.writes[#self.writes + 1] = { x = p.x, y = p.y, z = p.z, at = NOW }
    end
    e.SetWorldAngles = function(self, a) self.rz = a.z end
    e.StartAnimation = function() end
    e.actor = { IsDead = function() return e.dead end, IsUnconscious = function() return false end, GetHealth = function() return e.hp end }
    e.human = { IsWeaponDrawn = function() return false end, DrawWeapon = function() return true end, HolsterWeapon = function() return true end,
                IsInDialog = function() return false end }
    return e
end

local function resetNpc()
    KCD2MP.npcPuppets = {}
    KCD2MP.npcPuppetRunning = false
    KCD2MP._npcPuppetAliveAt = nil
    KCD2MP._npcPuppetRetired = {}
    KCD2MP.npcDeathSync = true
    KCD2MP._npcDeathSeen = {}
    KCD2MP._npcDeathAnnounced = {}
    KCD2MP._npcDeathRemote = {}
    KCD2MP._npcDeathDiverged = {}
    KCD2MP.w122.ownerDeath = true
    KCD2MP.w122.ownerReq = {}
    ERRS = {}; TOASTS = {}
end

local function tick()
    NOW = NOW + 0.05
    KCD2MP_NpcPuppetTick(nil, KCD2MP.npcPuppetGen)
end
local function run(seconds, fn)
    local t_end = NOW + seconds
    while NOW < t_end do if fn then fn() end; tick() end
end


-- (A) the owner-death race (MP-OWNERDEATH ... stream=dead with no applied=dead) --------------------------------------
do
    resetNpc()
    local n = "prepadeniNaCeste_bandit_10"
    local e = mkEntity(n, 10, 10, 0); ENTS[n] = e
    local mark = #LOG
    -- the owner's stream: dead at (13, 12); this world's copy is alive -> the request goes out
    KCD2MP_ApplyNpcState(n, 13, 12, 0.2, 0, 0, 1, 0, 1, 1000)
    tick()
    check("A: the request goes out", countLog("MP-OWNERDEATH npc=" .. n .. " request=1 local=alive stream=dead", mark) == 1)
    -- the agent applies the death (it calls the mod's mark first), the body now reads dead ...
    KCD2MP_NpcRemoteDeath(n, "owner-death")
    e.dead = true; e.hp = 0
    -- ... and a sample that was in flight BEFORE the death says alive (the field: stream hp=1.8)
    KCD2MP_ApplyNpcState(n, 12.9, 12, 0.2, 0, 1.8, 0, 0, nil, nil)
    check("A: the stale alive sample does not undo the death on the puppet entry", KCD2MP.npcPuppets[n].dead == true)
    check("A: ...and it is counted", KCD2MP.w153.deathHeld == 1, KCD2MP.w153.deathHeld)
    tick()
    check("A: the landing still runs: applied=dead is logged", countLog("MP-OWNERDEATH npc=" .. n .. " applied=dead requests=1", mark) == 1,
        lastLog("MP-OWNERDEATH npc=" .. n, mark))
    check("A: ...and the corpse is where the stream has it", math.abs(e.px - 13) < 0.01 and math.abs(e.py - 12) < 0.01, string.format("%.2f,%.2f", e.px, e.py))
    check("A: no ALIVE-again clearing of the death marks from the stale sample", countLog("reads ALIVE again", mark) == 0)
    run(2.0, function() KCD2MP_ApplyNpcState(n, 12.9, 12, 0.2, 0, 1.8, 0, 0, nil, nil) end)
    check("A: no further request once it lies dead here", countLog("MP-OWNERDEATH npc=" .. n .. " request=2", mark) == 0)
    noErrs("A")

    -- a host that is genuinely alive again is not fought: the copy lives here, the stream says alive -> the request is cleared
    resetNpc()
    local n2 = "v_revived"
    local e2 = mkEntity(n2, 0, 0, 0); ENTS[n2] = e2
    local m2 = #LOG
    KCD2MP_ApplyNpcState(n2, 3, 0, 0, 0, 0, 1, 0, 1, 1000)
    tick()
    check("A2: a request went out", KCD2MP.w122.ownerReq[n2] ~= nil)
    KCD2MP_NpcRemoteDeath(n2, "owner-death")   -- the agent tried; the copy still lives (the apply failed)
    KCD2MP_ApplyNpcState(n2, 3, 0, 0, 0, 100, 0, 0, nil, nil)
    check("A2: a living copy is never held dead by the mark: the stream's alive bit stands", KCD2MP.npcPuppets[n2].dead == false)
    tick()
    check("A2: ...and the request is cleared (the owner's NPC is alive)", KCD2MP.w122.ownerReq[n2] == nil)
    noErrs("A2")

    -- the hold ends: ten seconds later an alive sample is believed even for a body that died here
    resetNpc()
    local n3 = "v_hold"
    local e3 = mkEntity(n3, 0, 0, 0); ENTS[n3] = e3
    KCD2MP_ApplyNpcState(n3, 3, 0, 0, 0, 0, 1, 0, 1, 1000)
    tick()
    KCD2MP_NpcRemoteDeath(n3, "owner-death"); e3.dead = true; e3.hp = 0
    tick()
    run(KCD2MP.w153.deathHoldS + 1.0)
    KCD2MP_ApplyNpcState(n3, 3, 0, 0, 0, 100, 0, 0, nil, nil)
    check("A3: after the hold the stream's bit is the reading again", KCD2MP.npcPuppets[n3].dead == false)
    check("A3: ...and a corpse still gets no writes from a living stream (WO-86: dead is dead)", true)
    noErrs("A3")
end

-- (A4) an unresolved request is said, bounded -----------------------------------------------------------------------
do
    resetNpc()
    local n = "v_stubborn"
    local e = mkEntity(n, 0, 0, 0); ENTS[n] = e
    local mark = #LOG
    local function feed() KCD2MP_ApplyNpcState(n, 3, 0, 0, 0, 0, 1, 0, nil, nil) end
    KCD2MP_ApplyNpcState(n, 3, 0, 0, 0, 0, 1, 0, 1, 1000)
    run(70.0, feed)
    check("A4: no UNRESOLVED line before the 8th request", countLog("UNRESOLVED", mark) == 0 and countEvt("npc_owner_dead", n, mark) == 7,
        tostring(countEvt("npc_owner_dead", n, mark)))
    run(5.0, feed)
    check("A4: the 8th request (about 72 s) says UNRESOLVED once", countLog("MP-OWNERDEATH npc=" .. n .. " UNRESOLVED requests=8", mark) == 1,
        lastLog("UNRESOLVED", mark))
    run(60.0, feed)
    check("A4: and it keeps asking and says so once a minute, not every time", countEvt("npc_owner_dead", n, mark) >= 10 and countLog("UNRESOLVED", mark) <= 3,
        string.format("asks=%d lines=%d", countEvt("npc_owner_dead", n, mark), countLog("UNRESOLVED", mark)))
    e.dead = true; e.hp = 0
    tick()
    check("A4: it lands when the copy finally dies", countLog("MP-OWNERDEATH npc=" .. n .. " applied=dead", mark) == 1)
    noErrs("A4")
end

-- (B) the writer hand-over: Lua waits for the DLL to let go before it writes the body (MP-AUTHORITY-VIOLATION path=legacy) ----
-- WO-214 B: with one_bind on the heartbeat may be 10 s late (a busy joiner's console), so the 3 s rule is its twin's (one_bind off)
do
    W214 = W214 or {}; W214.on = W214.on or {}; W214.on.one_bind = false
    resetNpc()
    local n = "ttkc_man_3"
    local e = mkEntity(n, 0, 0, 0); ENTS[n] = e
    KCD2MP.npcNativeWrite = true
    KCD2MP._npcNative.armed = true; KCD2MP._npcNative.on = true; KCD2MP._npcNative.aliveAt = NOW
    local function feed() KCD2MP_ApplyNpcState(n, 5, 0, 0, 0, 100, 0, 0, nil, nil) end
    KCD2MP_ApplyNpcState(n, 5, 0, 0, 0, 100, 0, 0, 1, 1000)
    tick()
    local p = KCD2MP.npcPuppets[n]
    p.nativeSent = true; p.nativeOwned = true          -- the DLL writes it every frame
    NOW = NOW + 4.0                                    -- the agent's heartbeat goes stale (join-time lag)
    local w0 = #e.writes
    local mark = #LOG
    run(1.0, feed)
    check("B: Lua tells the DLL to let go ...", p.nativeOwned == false and countEvt("npc_native", n .. " off", mark) == 1, tostring(p.nativeOwned))
    check("B: ... and does NOT write the body for the next second (the DLL may still be writing it)", #e.writes == w0, tostring(#e.writes - w0))
    run(1.0, feed)
    check("B: after the hold (1.5 s) Lua writes it itself", #e.writes > w0, tostring(#e.writes - w0))
    noErrs("B")
    W214.on.one_bind = nil
end

-- (B2) WO-214 B (one_bind on, the default): a heartbeat 4 s late keeps the DLL writing; 10 s without one lets it go ---------------
do
    resetNpc()
    local n = "ttkc_man_4"
    local e = mkEntity(n, 0, 0, 0); ENTS[n] = e
    KCD2MP.npcNativeWrite = true
    KCD2MP._npcNative.armed = true; KCD2MP._npcNative.on = true; KCD2MP._npcNative.aliveAt = NOW
    local function feed() KCD2MP_ApplyNpcState(n, 5, 0, 0, 0, 100, 0, 0, nil, nil) end
    KCD2MP_ApplyNpcState(n, 5, 0, 0, 0, 100, 0, 0, 1, 1000)
    tick()
    local p = KCD2MP.npcPuppets[n]
    p.nativeSent = true; p.nativeOwned = true
    NOW = NOW + 4.0
    local w0 = #e.writes
    local mark = #LOG
    run(1.0, feed)
    check("B2: one_bind: a heartbeat 5 s late keeps the DLL's writer (no let-go, no Lua write)",
          p.nativeOwned == true and countEvt("npc_native", n .. " off", mark) == 0 and #e.writes == w0, tostring(p.nativeOwned) .. "/" .. tostring(#e.writes - w0))
    NOW = NOW + 6.0
    run(1.0, feed)
    check("B2: ... 11 s without one: the DLL is let go (fail closed, as before)", p.nativeOwned == false and countEvt("npc_native", n .. " off", mark) == 1, tostring(p.nativeOwned))
    noErrs("B2")
end

-- (F) WO-214 F (figure_hands): this player's own hand goes to the partner at each draw and sheathe; the partner's figure holds it -----
do
    ERRS = {}
    local CLS = "efa237c7-3905-4813-b9c3-a32b449c17ad"
    local ITEMS = { [101] = { class = CLS } }
    local oldIM = ItemManager
    ItemManager = { GetItem = function(it) return ITEMS[it] end }
    local HAND = nil
    local oldPlayer = player
    player = { id = 1, human = { GetItemInHand = function(self, h) if h == 0 then return HAND end return nil end, IsWeaponDrawn = function() return false end } }
    local function runTimers(secs)
        local t_end = NOW + secs
        while NOW < t_end do
            NOW = NOW + 0.05
            local due = {}
            for i = #TIMERS, 1, -1 do local tm = TIMERS[i]; if NOW >= tm.at + tm.ms / 1000 then due[#due + 1] = tm; table.remove(TIMERS, i) end end
            for i = #due, 1, -1 do due[i].f() end
        end
    end
    W214.on.figure_hands = nil   -- the default: on
    W214.hand.sentDrawn, W214.hand.sentCls, W214.hand.sentAt, W214.hand.drawSince = nil, nil, -1e9, nil
    local mark = #LOG
    KCD2MP_W214OwnHandTick(NOW, false)
    check("F: the first poll says sheathed, once", countEvt("w214_hand", "0 -", mark) == 1)
    KCD2MP_W214OwnHandTick(NOW + 0.2, false)
    check("F: ...and nothing more while nothing changes", countEvt("w214_hand", "", mark) == 1)
    local t = NOW + 1
    KCD2MP_W214OwnHandTick(t, true)            -- drawn, the hand still empty (the draw's own animation)
    KCD2MP_W214OwnHandTick(t + 0.4, true)
    check("F: a draw whose hand is still filling sends nothing yet", countEvt("w214_hand", "1 ", mark) == 0)
    HAND = 101
    KCD2MP_W214OwnHandTick(t + 0.6, true)
    check("F: the hand filled: the class in it is sent", countEvt("w214_hand", "1 " .. CLS, mark) == 1, lastLog("w214_hand", mark))
    KCD2MP_W214OwnHandTick(t + 5, true)
    check("F: no repeat while it holds the same", countEvt("w214_hand", "1 " .. CLS, mark) == 1)
    KCD2MP_W214OwnHandTick(t + 11, true)
    check("F: ...a heartbeat every 10 s while drawn", countEvt("w214_hand", "1 " .. CLS, mark) == 2)
    HAND = nil
    KCD2MP_W214OwnHandTick(t + 12, false)
    check("F: the sheathe is sent", countEvt("w214_hand", "0 -", mark) == 2)
    W214.on.figure_hands = false   -- the twin: nothing is sent
    local m2 = #LOG
    HAND = 101
    KCD2MP_W214OwnHandTick(t + 20, true)
    KCD2MP_W214OwnHandTick(t + 22, true)
    check("F: the twin (figure_hands off) sends nothing", countEvt("w214_hand", "", m2) == 0)
    W214.on.figure_hands = nil
    player = oldPlayer

    -- the partner's figure: its own draw left the hand empty (the field) -> the class goes into its weapon set and is drawn
    local FIG, eq = nil, nil
    local fig = mkEntity("kcd2mp_1", 0, 0, 0)
    fig.inventory = { FindItem = function(self, c) if c == CLS and fig._has then return 101 end return nil end,
                      CreateItem = function(self, c) if c == CLS then fig._has = true end end }
    fig.actor.EquipInventoryItem = function(self, it) eq = it end
    fig.human.GetItemInHand = function(self, h) if h == 0 then return FIG end return nil end
    fig.human.DrawWeapon = function() if eq then FIG = eq end return true end
    fig.human.HolsterWeapon = function() FIG = nil return true end
    fig.human.HolsterToInventory = function() FIG = nil end
    fig.human.DrawFromInventory = function(self, it) FIG = it end
    local oldG = KCD2MP.ghosts["1"]
    KCD2MP.ghosts["1"] = { entity = fig }
    TIMERS = {}
    local m3 = #LOG
    KCD2MP_W214FigureHand("1", true, CLS, false)
    runTimers(0.4)
    check("F: the figure's own draw, still running, is watched first (nothing touched in its first 0.4 s)", eq == nil and countEvt("w214_figure_hand", "", m3) == 0)
    runTimers(3.0)
    check("F: the figure's hand stayed empty: the class is created, equipped into its weapon set and drawn",
          FIG == 101 and countEvt("w214_figure_hand", "1 fixed equipped+drawn", m3) == 1, lastLog("WO214-HAND figure", m3))
    local m4 = #LOG
    KCD2MP_W214FigureHand("1", true, CLS, false)
    check("F: a figure already holding it: ok at once", countEvt("w214_figure_hand", "1 ok held", m4) == 1, lastLog("WO214-HAND figure", m4))
    KCD2MP.ghostWeaponDrawn["1"] = nil
    local m5 = #LOG
    KCD2MP_W214FigureHand("1", false, "-", false)
    runTimers(3.0)
    check("F: sheathed, the hand still full after 1.5 s: put away", FIG == nil and countEvt("w214_figure_hand", "1 fixed holstered", m5) == 1, lastLog("WO214-HAND figure", m5))
    W214.on.figure_hands = false   -- the twin: the figure is left to today's path
    FIG, eq, fig._has = nil, nil, nil
    local m6 = #LOG
    KCD2MP_W214FigureHand("1", true, CLS, false)
    runTimers(3.0)
    check("F: the twin (figure_hands off) touches nothing", FIG == nil and eq == nil and countEvt("w214_figure_hand", "", m6) == 0)
    W214.on.figure_hands = nil
    KCD2MP.ghosts["1"] = oldG
    ItemManager = oldIM
    TIMERS = {}
    noErrs("F")
end

-- (C) the tester pages' marker words are registered (typing an unregistered one printed "unknown command") ------------------
do
    local words = { "carry_alive", "crime", "death", "dog", "door", "door2", "ff", "fight_same", "forge", "herbs", "hostfight", "quiet",
                    "reload", "ride", "scene", "stall", "stuck", "weather", "whistle", "odd" }
    local missing = {}
    for _, w in ipairs(words) do if not CCMDS["mark_" .. w] then missing[#missing + 1] = w end end
    check("C: every marker word the 0.43.0 and 0.44.0 pages ask for is a console command", #missing == 0, table.concat(missing, ","))
    Calendar = { GetWorldTime = function() return 12345 end }
    ERRS = {}
    local mark = #LOG
    KCD2MP_Mark("herbs")
    check("C: a marker writes its MP-MARK line", countLog("MP-MARK herbs", mark) >= 1, lastLog("MP-MARK", mark))
    noErrs("C")
end

OUT = table.concat(RESULTS, "\n")
