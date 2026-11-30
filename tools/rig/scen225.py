# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-225's scenes (docs/WO-225-findings.md): copies that sit and sleep where the host's NPCs do.

    python tools/rig/scenarios.py w225seat      the tavern at night (5 min, the scoreboard's own scene) and a house at night with
                                                its sleepers (4 min, the smith's house); a framed pair of a seated guest and of a
                                                sleeper. Each window goes to score-windows.json (labels 'tavern', 'house').

The seated and lying numbers (place within 0.5 m, the same seat or bed) are read afterwards by the work order's tool from the probes;
the proof's counts ("stood up by our reset", "seat clip stopped by our park") from the joiner's kcd.log (MP-DETACH, WO121-GAIT).
Every action goes through the game's console or Lua. Nothing here reads input.
"""
import os, re, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rig

HOUSE_S = float(os.environ.get('KCDMP_RIG_W225_HOUSE_S', '240'))
TAVERN_S = float(os.environ.get('KCDMP_RIG_W225_TAVERN_S', '300'))
HOUSE_NPC = os.environ.get('KCDMP_RIG_W225_HOUSE', '')   # a sleeper to go to; empty: the bed with the most sleepers around it

LIERS = ('local out = {}; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesInSphere(p, 18) or {}) do '
         'local n = e.GetName and e:GetName() or ""; if (e.class == "NPC" or e.class == "NPC_Female") and e.soul and e.actor and not string.find(n, "kcd2mp_", 1, true) then '
         'local f = "?"; pcall(function() f = tostring(e.actor:GetCurrentAnimationState()) end); out[#out + 1] = n .. "@" .. f end end; '
         'System.LogAlways("[W225L] " .. (#out > 0 and table.concat(out, ";") or "none"))')


SLEEPERS = ('local out = {}; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesInSphere(p, 160) or {}) do '
            'local n = e.GetName and e:GetName() or ""; if (e.class == "NPC" or e.class == "NPC_Female") and e.soul and e.actor and not string.find(n, "kcd2mp_", 1, true) then '
            'local f = "?"; pcall(function() f = tostring(e.actor:GetCurrentAnimationState()) end); '
            'if string.find(f, "Lying", 1, true) or string.find(f, "LieDown", 1, true) or string.find(f, "Sleep", 1, true) or string.find(f, "Snooze", 1, true) then '
            'local q = e:GetWorldPos(); out[#out + 1] = string.format("%s@%.1f,%.1f,%.1f", n, q.x, q.y, q.z) end end end; '
            'System.LogAlways("[W225H] " .. (#out > 0 and table.concat(out, ";") or "none"))')


def house(r, secs=HOUSE_S):
    """A house at 23:30: the bed with the most sleepers around it within 160 m of the tavern (the bench save's village), both players
    inside beside it; one framed pair of a lying body. KCDMP_RIG_W225_HOUSE names a sleeper to go to instead."""
    def fn():
        import scen220, scen217, scenarios as S
        scen220.host_time(r, 23.5)
        time.sleep(60)   # the villagers walk to their beds and lie down
        x = y = z = None; who = None
        if HOUSE_NPC:
            t = r.a.ask(S.FIND_INN % HOUSE_NPC, 'W207I', 6)
            if t and t != 'none':
                parts = t.split(); who, x, y, z = parts[0], float(parts[1]), float(parts[2]), float(parts[3])
        if x is None:
            seen = r.a.ask(SLEEPERS, 'W225H', 8) or ''
            beds = []
            for e_ in seen.split(';'):
                if '@' not in e_: continue
                n_, xyz = e_.split('@', 1)
                try: bx, by, bz = (float(v) for v in xyz.split(','))
                except ValueError: continue
                beds.append((n_, bx, by, bz))
            if not beds: return False, 'no-sleepers', seen[:300]
            best = max(beds, key=lambda b: sum(1 for c in beds if (c[1] - b[1]) ** 2 + (c[2] - b[2]) ** 2 <= 64.0))
            who, x, y, z = best
        r.a.teleport(x + 1.2, y + 0.8, z + 0.05)
        at = None
        for _ in range(6):
            r.b.teleport(x + 1.8, y - 0.6, z + 0.05)
            time.sleep(4)
            q = r.b.pos()
            if q and abs(q[0] - (x + 1.8)) < 3.0 and abs(q[1] - (y - 0.6)) < 3.0 and abs(q[2] - z) < 2.0: at = q; break
        time.sleep(15)   # the copies bind, the owner and the placements settle
        scen220.peace(r, True)
        t0 = time.time(); time.sleep(secs); t1 = time.time()
        danger = scen220.peace(r, False)
        seen = r.a.ask(LIERS, 'W225L', 6) or ''
        rows = [e_.split('@') for e_ in seen.split(';') if '@' in e_]
        best = next((x_[0] for x_ in rows if any(k in x_[1].lower() for k in ('lie', 'lying', 'sleep', 'snooze'))), None) or                next((x_[0] for x_ in rows if 'sit' in x_[1].lower()), None)
        pair = scen217.frame_pair(r, 'w225-sleeper', best) if best else {'seen': seen[:300]}
        row = scen220.window(r, 'house', t0, t1, npc=who, joiner_there=bool(at), danger=danger, seen=seen[:400], pair=pair)
        return True, 'ok' if at else 'joiner-not-in-house', row
    return fn


# ---------------------------------------------------------------- Phase 3: the local duel's smoke test
DUELS_N = int(os.environ.get('KCDMP_RIG_W225_DUELS', '3'))
DUEL_S = float(os.environ.get('KCDMP_RIG_W225_DUEL_S', '240'))
DUEL_JOIN = int(os.environ.get('KCDMP_RIG_W225_JOIN', '-1'))      # the duel (0-based) the host joins midway (-1: none)
DUEL_BREAK = int(os.environ.get('KCDMP_RIG_W225_BREAK', '-1'))    # the duel whose enemy is brought low on the host until it breaks (-1: none)
DUEL_RELOAD = os.environ.get('KCDMP_RIG_W225_RELOAD', '0') == '1'  # after the last kill: the host saves (the bench's own mirror) and reloads
KEEP_ST = os.environ.get('KCDMP_RIG_W225_KEEP_STAMINA', '1') == '1'   # the camp's stamina kept up on the host (no knockouts)
DUEL_OFF = int(os.environ.get('KCDMP_RIG_W225_OFF', '-1'))       # the duel (0-based) during which the host turns local duels off (on again after)
DUEL_HP = float(os.environ.get('KCDMP_RIG_W225_DUEL_HP', '8'))     # the bandit's health on the host at the start (a smoke test of the duel, not of the swinger)
HOST_OFF_M = float(os.environ.get('KCDMP_RIG_W225_HOST_OFF', '40'))  # the host this far off (a camp mate that sees him is his fight, never a duel)
LOOT_Q = ('local e = System.GetEntityByName("%s"); local n = -1; if e and e.inventory then pcall(function() n = #(e.inventory:GetInventoryTable() or {}) end) end; '
          'local d = false; if e and e.actor then pcall(function() d = e.actor:IsDead() == true end) end; '
          'System.LogAlways("[W225B] " .. tostring(e ~= nil) .. " " .. tostring(d) .. " " .. tostring(n))')


def duels(r, n=DUELS_N, secs=DUEL_S):
    """Phase 3's smoke test: <n> camp bandits, one at a time, set on the joiner's figure only (the host 12 m off); the joiner swings (keys,
    send-only, his copy's window in front) until the bandit is dead on the host (its health set low first: a smoke test of the duel, not of the swinger; the host 40 m off). Each duel: did the joiner's game start a local duel
    (PR11-30 duel start), did the host show it (PR11-32 host duel start), did it die on both, a framed pair of the fight. Variants by
    environment: the host joins duel k midway (he walks in and swings: the duel goes back to the host); duel k's bandit is brought low on
    the host until it breaks (flees or not -- said); after the last kill the host saves (the bench's mirror) and reloads: the body and its
    loot are in his world. Pass: every bandit died on the host, no game closed."""
    def fn():
        import threading, scen217, scen222
        S = __import__('scenarios')
        t = r.a.ask(S.FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return False, 'no-bandits', t
        names, x, y, z = t.split()
        group = names.split(',')
        x, y = float(x), float(y)
        rows = []

        def swinger(stop, sw, k):
            th = threading.Thread(target=S.joiner_swinger, args=(r, sw, stop, 'w225-duel-%d' % k), daemon=True)
            th.start()
            return th

        def dead_list(names):
            q = ('local s = "" for _, n in ipairs({%s}) do local e = System.GetEntityByName(n); local d = false; '
                 'if e and e.actor then pcall(function() d = e.actor:IsDead() == true end) end; if d then s = s .. n .. "," end end; '
                 'System.LogAlways("[W225K] " .. s)') % ','.join('"%s"' % b for b in names)
            a = r.a.ask(q, 'W225K', 4)
            return [b for b in (a or '').split(',') if b]

        # A camp fights the joiner as a camp (every bandit that sees him draws): each round lowers every live bandit's health on the host
        # (a smoke test of the duel, not of the swinger) and passes when ANY of them dies on the host -- the row says whether THAT bandit
        # was in a local duel on the joiner's game and shown as one on the host's.
        for k in range(n):
            # one lone bandit a round (WO-210 C.1's way: the nearest living one), the joiner beside it with his weapon drawn
            t1 = r.a.ask(S.FIND_BANDIT1, 'W210B', 6)
            if not t1 or t1 == 'none': break
            bandit, bx, by, bz = t1.split()
            bx, by = float(bx), float(by)
            # its camp fights him too: each living mate within 25 m of it counts, its health lowered as well
            mq = ('local t = System.GetEntityByName("%s"); local s = ""; if t then for _, e in ipairs(System.GetEntitiesInSphere(t:GetWorldPos(), 25) or {}) do '
                  'if e.soul and e.actor and e.GetName and string.find(e:GetName(), "andit", 1, true) then local d = false; '
                  'pcall(function() d = e.actor:IsDead() == true end); if not d then s = s .. e:GetName() .. "," end end end end; '
                  'System.LogAlways("[W225M] " .. s)') % bandit
            alive = [b for b in (r.a.ask(mq, 'W225M', 4) or '').split(',') if b]
            if bandit not in alive: alive.append(bandit)
            r.b.teleport(bx + 1.6, by)
            r.a.teleport(bx + HOST_OFF_M, by + 3.0)
            time.sleep(3)
            for c in (r.a, r.b): c.keep_up()
            r.b.lua(scen222.DRAW); time.sleep(1.5); r.b.lua(S.FACE_TO % bandit)
            ma, mb = r.a.mark(), r.b.mark()
            r.a.lua(S.ATTACK % (bandit, S.FIGURE))
            if DUEL_HP > 0:
                for b in alive:
                    if not (k == DUEL_BREAK and b == bandit):
                        for c_ in (r.a, r.b): c_.lua(S.SET_STATE % (b, 'health', DUEL_HP))   # both: the duel's blows are judged on the joiner's copy
            sw = {'sent': 0, 'refused': 0, 'err': None}
            stop = threading.Event(); th = swinger(stop, sw, k)
            t0 = time.time(); killed = None; frame = None; joined = False; broke = None; low = 0; turned_off = False
            last_kd = 0.0; downs = {}; finished = {}
            while time.time() - t0 < secs:
                time.sleep(1.5)
                r.b.lua_nowait(S.FACE_TO % bandit)
                # bench staging: the camp's stamina kept up on the host -- at 0 a bandit goes down (the game's knockout) with health left,
                # and the bench's swinger cannot strike a body on the ground (duel7: three bandits down, none killed)
                if KEEP_ST and k != DUEL_BREAK:
                    for b in alive:
                        for c_ in (r.a, r.b): c_.lua_nowait(S.SET_STATE % (b, 'stamina', 140.0))
                # WO-214 D: a move holsters his weapon, and fists do 0 HP on a bandit
                r.b.lua_nowait('pcall(function() if not player.human:IsWeaponDrawn() then player.human:DrawWeapon() end end)')
                if frame is None and time.time() - t0 > 12:
                    stop.set(); th.join(timeout=10)
                    frame = scen217.frame_pair(r, 'w225-duel-%d' % k, bandit, move=True)
                    stop = threading.Event(); th = swinger(stop, sw, k)
                if k == DUEL_JOIN and not joined and time.time() - t0 > 8:
                    joined = True
                    stop.set(); th.join(timeout=10)   # one window in front at a time: the host's turn
                    scen222.place_near(r.a, bandit, 1.8, 1.0); r.a.lua(scen222.DRAW); time.sleep(1.0); r.a.lua(S.FACE_TO % bandit)
                    hsw = {'sent': 0, 'refused': 0, 'err': None}; hstop = threading.Event()
                    hth = threading.Thread(target=S.host_swinger, args=(r, hsw, hstop, 'w225-join'), daemon=True)
                    hth.start(); time.sleep(12); hstop.set(); hth.join(timeout=10)
                    stop = threading.Event(); th = swinger(stop, sw, k)
                if k == DUEL_OFF and not turned_off and time.time() - t0 > 8:
                    turned_off = True
                    r.a.lua('if KCD2MP_W225Set_w225_duel then KCD2MP_W225Set_w225_duel("off") end')
                if k == DUEL_BREAK and broke is None:
                    if low < 30: r.a.lua(S.SET_STATE % (bandit, 'health', 14.0)); low += 1
                    f = r.a.ask(scen222.FLEE_Q % bandit, 'W222F', 3) or '?'
                    if 'true' in f: broke = {'fled_after_s': round(time.time() - t0, 1), 'contexts': f}
                dl = [b for b in dead_list(alive)]
                if dl: killed = dl[0]; break
                # a bandit the joiner's blows knocked out (stamina gone: the game's own knockout) -- noted; his blows on the body go on
                if time.time() - last_kd >= 6.0:
                    last_kd = time.time()
                    for l in r.a.lines(r.a.nlog, ma['n']):
                        m_ = re.search(r'WO216-KD host npc=(\S+) down=1', l)
                        if m_ and m_.group(1) in alive and m_.group(1) not in downs: downs[m_.group(1)] = time.time()
            stop.set(); th.join(timeout=10)
            for c in (r.a, r.b): c.stop_keep()
            time.sleep(4)
            jl = r.b.lines(r.b.nlog, mb['n']); hl = r.a.lines(r.a.nlog, ma['n'])
            kb = killed or bandit
            row = {'k': k, 'bandit': kb, 'set_on': bandit, 'dead_host': killed is not None, 'knocked_out': sorted(downs),
                   'dead_joiner': r.b.ask(S.DEAD_Q % kb, 'W210D', 3) == 'true',
                   'secs': round(time.time() - t0, 1), 'swings': sw['sent'],
                   'duel_start': sum(1 for l in jl if 'PR11-30 duel start npc=%s ' % kb in l),
                   'duel_end': [l.split('duel end', 1)[1][:140] for l in jl if 'PR11-30 duel end npc=%s' % kb in l][:3],
                   'host_duel_start': sum(1 for l in hl if 'PR11-32 host duel start npc=%s ' % kb in l),
                   'host_taken': sum(1 for l in hl if 'PR11-32' in l and 'taken' in l and kb in l),
                   'refused': sum(1 for l in hl if 'W225-DUEL host refuses' in l),
                   'duels_this_round': sorted(set(l.split('duel start npc=', 1)[1].split()[0] for l in jl if 'PR11-30 duel start npc=' in l)),
                   'turned_off': turned_off, 'off_end': sum(1 for l in jl if 'local duels were turned off' in l),
                   'joined': joined, 'broke': (broke or 'did not flee') if k == DUEL_BREAK else None, 'frame': frame}
            rows.append(row)
            if turned_off:
                r.a.lua('if KCD2MP_W225Set_w225_duel then KCD2MP_W225Set_w225_duel("on") end'); time.sleep(3)
            rig.note('w225-duel', **{a: b for a, b in row.items() if a != 'frame'})
            if killed is None: break
        reload = None
        if DUEL_RELOAD and rows and rows[-1]['dead_host']:
            b = rows[-1]['bandit']
            before = r.a.ask(LOOT_Q % b, 'W225B', 4)
            n0 = r.a.mark()['k']
            r.a.lua('Game.SaveGameViaResting()')
            s = None
            for _ in range(40):
                time.sleep(2)
                for l in r.a.lines(r.a.klog, n0):
                    m = re.search(r"SaveGame: '%USER%/saves/(playline\d+)/([^']+)\.whs' done", l)
                    if m: s = m
                if s: break
            if s:
                try: r.a.cmd('wh_sys_LoadGame %s %s' % (s.group(1).replace('playline', ''), s.group(2)))
                except Exception as ex: rig.note('load-send', copy='A', note=str(ex))
                r.a.wait('k', n0, r'^Gameplay started', 240)
                time.sleep(30)
                after = r.a.ask(LOOT_Q % b, 'W225B', 4)
                reload = {'save': s.group(2), 'before': before, 'after': after}
            else: reload = {'save': None, 'before': before}
            rig.note('w225-reload', **reload)
        ok = len(rows) >= min(n, len(group)) and all(x_['dead_host'] for x_ in rows)
        return ok, 'ok' if ok else 'not-all-killed', {'duels': rows, 'reload': reload}
    return fn


def plans(r, name, args):
    import scen220, scen217
    import scenarios as S
    if name == 'w225seat':
        return [('join', S.s_join(r)), ('ignore-player', scen220.ignore_player(r, True)), ('low-settings', scen220.low_settings(r)),
                ('tavern', scen220.tavern(r, TAVERN_S)), ('house', house(r)), ('ignore-player-off', scen220.ignore_player(r, False))]
    if name == 'w225duel':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('duels', duels(r))]
    return None


CONTINUE_ON_FAIL = ('w225seat', 'w225duel')
