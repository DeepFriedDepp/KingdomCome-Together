# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-226's bench scenes (the two-copy bench, tools/rig).

w226kill -- field fix 8, the joiner's killing blow, staged: the joiner alone kills <n> ordinary enemies (camp bandits, one a round, set on
his figure only), the host's player <m> metres off; some of them are finished while down. Each round answers, from both games: did it
die on the host, is it dead on the joiner's screen, does the body lie (hips near the ground) on both, does the game offer its loot.

Bench staging, said as such: the bandit's health is lowered at the start of a round (the bench's swinger lands about one blow in ten;
the killing blow itself is the joiner's own); a round "to be finished while down" has the bandit's stamina taken on the host so that the
joiner's next blow is the game's own knockout, then the joiner finishes the body -- first with blows aimed down at it, then with the
game's own finishing interaction (the hold prompt on a lying body: BasicAIActions.OnMercyKill, called as the prompt calls it)."""

import os, re, sys, threading, time
import rig

KILLS_N = int(os.environ.get('KCDMP_RIG_W226_KILLS', '10'))
DOWN_N = int(os.environ.get('KCDMP_RIG_W226_DOWN', '3'))             # rounds whose enemy is to be finished while down
HOST_OFF_M = float(os.environ.get('KCDMP_RIG_W226_HOST_OFF', '30'))
START_HP = float(os.environ.get('KCDMP_RIG_W226_HP', '25'))          # the bandit's health at the start of its round (0: untouched)
ROUND_S = float(os.environ.get('KCDMP_RIG_W226_ROUND_S', '200'))
LOCAL = os.environ.get('KCDMP_RIG_W226_LOCAL', '')                   # 'on' / 'off': the host's local-fights setting for the scene ('' as it ships)
PITCH = int(os.environ.get('KCDMP_RIG_W226_PITCH', '450'))           # mouse counts down for a blow at a lying body
DOWN_BLOWS_S = float(os.environ.get('KCDMP_RIG_W226_DOWN_BLOWS_S', '14'))

# one body's state as a game sees it: dead, down (the game's unconsciousness), health, its hips over the ground under them
BODY_Q = ('local e = System.GetEntityByName("%s"); local s = "none"; if e then local d, u, h, hz, k, sp = false, false, -1, -9, -1, 9; '
          'pcall(function() d = e.actor:IsDead() == true end); pcall(function() u = e.actor:IsUnconscious() == true end); '
          'pcall(function() h = e.soul:GetState("health") or -1 end); '
          'pcall(function() local b = e:GetBonePos("Hips"); hz = b.z - System.GetTerrainElevation({x = b.x, y = b.y, z = 0}) end); '
          'pcall(function() k = #(e.inventory:GetInventoryTable() or {}) end); '
          # the head over the hips (run c7-on, round 4: a body lying on the camp's rock read "hips 0.75 m over the terrain" = not lying)
          'pcall(function() local b, t = e:GetBonePos("Hips"), e:GetBonePos("Head"); if b and t then sp = t.z - b.z end end); '
          's = string.format("dead=%%s down=%%s hp=%%.1f hips=%%.2f items=%%d span=%%.2f", tostring(d), tostring(u), h, hz, k, sp) end; System.LogAlways("[W226B] " .. s)')
# the joiner's own game: is the finishing prompt offered on this body (the engine's own test), and the prompt's own function called
MERCY = ('local e = System.GetEntityByName("%s"); local c, ok, err = "?", false, ""; if e then '
         'pcall(function() c = tostring(player.actor:CanDoMercyKill(e.id)) end); '
         'ok, err = pcall(function() BasicAIActions.OnMercyKill(e, player, 0) end) end; '
         'System.LogAlways("[W226M] can=" .. c .. " enabled_is=" .. tostring(MKS_Enabled) .. " disabled_is=" .. tostring(MKS_Disabled) .. " called=" .. tostring(ok) .. " " .. tostring(err or ""))')
# what the body's use offers the local player (the loot line among them)
LOOT_OFFER = ('local e = System.GetEntityByName("%s"); local s = "none"; if e then local n, names = -1, ""; pcall(function() '
              'local t = e:GetActions(player, false) or {}; n = #t; for _, a in ipairs(t) do names = names .. tostring(a.sHint or a.hint or a.action or "?") .. "," end end); '
              'local w = "-"; if KCD2MP_W210Lootable then pcall(function() w = tostring(KCD2MP_W210Lootable(e)) end) end; '
              's = string.format("actions=%%d %%s w210=%%s", n, names, w) end; System.LogAlways("[W226L] " .. s)')

# one enemy a round (bench staging): the round's bandit awake, every other living NPC within 45 m of it held on the host (the game's own
# pause, as the mod holds copies) -- a camp fights as a camp, and the first runs had the joiner's lock-on and blows go to its mates
MATES_HOLD = ('local t = System.GetEntityByName("%s"); local n = 0; if t then pcall(System.ExecuteCommand, "wh_ai_ResumeNPC %s"); '
              'for _, e in ipairs(System.GetEntitiesInSphere(t:GetWorldPos(), 45) or {}) do local nm = e.GetName and e:GetName() or ""; '
              'if (e.class == "NPC" or e.class == "NPC_Female") and nm ~= "%s" and not nm:find("kcd2mp_", 1, true) and e.actor and not e.actor:IsDead() then '
              'pcall(System.ExecuteCommand, "wh_ai_PauseNPC " .. nm); n = n + 1 end end end; System.LogAlways("[W226P] " .. n)')


def _kv(t):
    out = {}
    for m in re.finditer(r'(\w+)=(\S+)', t or ''): out[m.group(1)] = m.group(2)
    return out


def body(c, name):
    d = _kv(c.ask(BODY_Q % name, 'W226B', 4))
    return {'dead': d.get('dead') == 'true', 'down': d.get('down') == 'true', 'hp': float(d.get('hp', -1) or -1),
            'hips': float(d.get('hips', -9) or -9), 'items': int(d.get('items', -1) or -1), 'span': float(d.get('span', 9) or 9)} if d else None


def lying(b):
    """a dead body on the ground: its hips near the terrain, or (on a rock, a bedroll) its head no higher over its hips than a lying body's"""
    return bool(b and b['dead'] and (b['hips'] < 0.55 or abs(b['span']) < 0.40))


def down_swinger(r, sw, stop, tag):
    """The joiner's blows at a body on the ground: his view turned down once (mouse counts, relative), then the left button; the view is
    turned back up when it stops. No lock-on (a lying body is not a target of it)."""
    S = __import__('scenarios')
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    g = None; turned = False
    try:
        g = game_input.Game(tag)
        g.pids = {S.rec_of(r.b)['pid']}
        if not S.put_front(r.b): sw['err'] = 'joiner not in front'; return
        g.aim(); g.move(0, PITCH); turned = True
        while not stop.is_set():
            try:
                g.click('left', 90); sw['sent'] += 1
            except game_input.NotFocused:
                sw['refused'] += 1
                if sw['refused'] > 20 or not S.put_front(r.b): break
            stop.wait(1.3)
    except BaseException as ex:
        sw['err'] = '%s: %s' % (type(ex).__name__, ex)
    finally:
        try:
            if g and turned: g.move(0, -PITCH)
            if g: g.release_all()
        except BaseException: pass


def kills(r, n=KILLS_N, downs=DOWN_N, secs=ROUND_S):
    def fn():
        import scen222
        S = __import__('scenarios')
        if LOCAL in ('on', 'off'):
            r.a.lua('if KCD2MP_W225Set_w225_duel then KCD2MP_W225Set_w225_duel("%s") end' % LOCAL); time.sleep(4)
        rows = []
        for k in range(n):
            t1 = r.a.ask(S.FIND_BANDIT1, 'W210B', 6)
            if not t1 or t1 == 'none': break
            bandit, bx, by, bz = t1.split()
            bx, by = float(bx), float(by)
            want_down = k >= n - downs            # the last <downs> rounds: brought down first, then finished
            held = r.a.ask(MATES_HOLD % (bandit, bandit, bandit), 'W226P', 6)
            r.a.teleport(bx + HOST_OFF_M, by + 3.0)
            dj0 = scen222.place_near(r.b, bandit, 1.7, 0.0)        # at the bandit's own height (the camp's rocks are above the terrain)
            time.sleep(1)
            dists = [dj0]; replaced = 0
            try: dh = float(r.a.ask(scen222.DIST_Q % bandit, 'W222D', 3) or -1)
            except ValueError: dh = -1.0
            for c in (r.a, r.b): c.keep_up()
            r.b.lua(scen222.DRAW); time.sleep(1.5); r.b.lua(S.FACE_TO % bandit)
            ma, mb = r.a.mark(), r.b.mark()
            r.a.lua(S.ATTACK % (bandit, S.FIGURE))
            if START_HP > 0:
                for c_ in (r.a, r.b): c_.lua(S.SET_STATE % (bandit, 'health', START_HP))
            sw = {'sent': 0, 'refused': 0, 'err': None}
            stop = threading.Event()
            th = threading.Thread(target=S.joiner_swinger, args=(r, sw, stop, 'w226-kill-%d' % k), daemon=True); th.start()
            t0 = time.time(); st = None; went_down = None; finished_by = None; mercy = None; dsw = None; jdown = None
            while time.time() - t0 < secs:
                time.sleep(1.5)
                try: dj = float(r.b.ask(scen222.DIST_Q % bandit, 'W222D', 3) or -1)
                except ValueError: dj = -1.0
                dists.append(dj)
                if dj < 0 or dj > 2.8:                              # out of his reach (it backed off, or the ground moved him): beside it again
                    scen222.place_near(r.b, bandit, 1.7, 0.0); replaced += 1
                r.b.lua_nowait(S.FACE_TO % bandit)
                r.b.lua_nowait('pcall(function() if not player.human:IsWeaponDrawn() then player.human:DrawWeapon() end end)')
                # a standing kill: its stamina kept up on the host (at 0 the next blow is the game's knockout); a round to be finished
                # while down: its stamina taken instead, so the joiner's next blow knocks it out
                r.a.lua_nowait(S.SET_STATE % (bandit, 'stamina', 0.0 if want_down else 140.0))
                st = body(r.a, bandit)
                if not st: continue
                if st['dead']: finished_by = finished_by or 'blow-standing'; break
                if st['down']:
                    went_down = round(time.time() - t0, 1)
                    stop.set(); th.join(timeout=10)
                    # the joiner beside the body; is the copy down on his screen too (WO-135's knockout sync)
                    q = S.pos_of(r.a, bandit)
                    if q: r.b.teleport(q[0] + 1.1, q[1])
                    for _ in range(6):
                        time.sleep(1.0)
                        jb = body(r.b, bandit)
                        if jb and (jb['down'] or jb['dead']): break
                    jdown = jb
                    r.b.lua(scen222.DRAW); time.sleep(1.0); r.b.lua(S.FACE_TO % bandit)
                    # 1: his blows aimed down at the body
                    dsw = {'sent': 0, 'refused': 0, 'err': None}
                    dstop = threading.Event()
                    dth = threading.Thread(target=down_swinger, args=(r, dsw, dstop, 'w226-down-%d' % k), daemon=True); dth.start()
                    td = time.time()
                    while time.time() - td < DOWN_BLOWS_S:
                        time.sleep(1.5)
                        st = body(r.a, bandit)
                        if st and st['dead']: finished_by = 'blow-on-the-ground'; break
                        if st and not st['down']: break                      # it got up again
                    dstop.set(); dth.join(timeout=10)
                    if finished_by: break
                    if st and st['down']:
                        # 2: the game's own finishing prompt on the joiner's screen -- beside the body as HIS game has it (c17 round 9:
                        # the host refused the finishing three times, "far 5.3 m": the joiner had been put by the host's position)
                        try: dj = float(r.b.ask(scen222.DIST_Q % bandit, 'W222D', 3) or -1)
                        except ValueError: dj = -1.0
                        dists.append(dj)
                        if dj < 0 or dj > 2.0: scen222.place_near(r.b, bandit, 1.2, 0.0); replaced += 1; time.sleep(2.5)
                        mercy = r.b.ask(MERCY % bandit, 'W226M', 5)
                        for _ in range(8):
                            time.sleep(1.5)
                            st = body(r.a, bandit)
                            if st and st['dead']: finished_by = 'the-finishing-prompt'; break
                        if finished_by: break
                    # still alive (down or up again): the round goes on with his ordinary blows
                    stop = threading.Event()
                    th = threading.Thread(target=S.joiner_swinger, args=(r, sw, stop, 'w226-kill-%d' % k), daemon=True); th.start()
            stop.set(); th.join(timeout=10)
            for c in (r.a, r.b): c.stop_keep()
            time.sleep(6)                                        # the death reaches the joiner, the body comes to rest
            hb, jb = body(r.a, bandit), body(r.b, bandit)
            q = S.pos_of(r.a, bandit)
            loot_h = loot_j = None
            apart = None
            if hb and hb['dead']:
                # beside the body as it lies on HIS screen (run k2-off: two of ten had no offer when he was put beside the host's body)
                qj = S.pos_of(r.b, bandit)
                if q and qj: apart = round(((q[0] - qj[0]) ** 2 + (q[1] - qj[1]) ** 2) ** 0.5, 2)
                at = qj or q
                for _try in range(3):
                    if at: r.b.teleport(at[0] + 1.0, at[1]); time.sleep(2.0)
                    r.b.lua(S.FACE_TO % bandit)
                    loot_j = r.b.ask(LOOT_OFFER % bandit, 'W226L', 4)
                    if loot_j and 'actions=0' not in loot_j: break
                    time.sleep(3.0)
                    jb = body(r.b, bandit) or jb
                loot_h = r.a.ask(S.LOOTABLE_Q % bandit, 'W210L', 5)
            hl = r.a.lines(r.a.nlog, ma['n']); jl = r.b.lines(r.b.nlog, mb['n']); jk = r.b.lines(r.b.klog, mb['k']); hk = r.a.lines(r.a.klog, ma['k'])
            hits = [l for l in hl if 'WO173-HIT npc=%s ' % bandit in l]
            last = hits[-1] if hits else ''
            row = {'k': k, 'bandit': bandit, 'want_down': want_down, 'went_down_s': went_down, 'finished_by': finished_by,
                   'dead_host': bool(hb and hb['dead']), 'dead_joiner': bool(jb and jb['dead']),
                   'lies_host': lying(hb), 'lies_joiner': lying(jb),
                   'hips': [hb and hb['hips'], jb and jb['hips']], 'head_over_hips': [hb and hb['span'], jb and jb['span']], 'items': [hb and hb['items'], jb and jb['items']],
                   'loot_host': loot_h, 'loot_joiner': loot_j, 'loot_tries': _try + 1 if hb and hb['dead'] else 0, 'bodies_apart_m': apart, 'joiner_saw_down': bool(jdown and jdown['down']), 'mercy': mercy,
                   'secs': round(time.time() - t0, 1), 'swings': sw['sent'], 'down_swings': dsw and dsw['sent'], 'swing_err': sw['err'] or (dsw and dsw['err']),
                   'blows_judged': len(hits), 'last_blow': (re.search(r'engine=\S+', last).group(0) + ' ' + ' '.join(re.findall(r'(?:joiner_said|knockdown|dead|correction|reaction)=\S+', last))) if last else None,
                   'local_fight': sum(1 for l in jl if 'PR11-30 duel blow on %s:' % bandit in l),   # c17: the start line has another shape; its blows are the proof
                   'takedown': [l.split('WO135-TAKEDOWN', 1)[1].strip()[:110] for l in hk + jk if 'WO135-TAKEDOWN' in l and bandit in l][:6],
                   'hp_left': hb and hb['hp'], 'host_off_m': dh, 'joiner_d_m': [min(dists), max(dists)], 'put_back': replaced, 'mates_held': held}
            rows.append(row)
            rig.note('w226-kill', **row)
            rig.say('  kill', row)
            if hb and hb['dead'] and len([x for x in rows if x['dead_host']]) in (1, 8):
                try:
                    import scen217
                    row['frame'] = scen217.frame_pair(r, 'w226-kill-%d' % k, bandit, move=True)
                except Exception as ex: rig.note('w226-frame', note=str(ex))
        good = [x for x in rows if x['dead_host'] and x['dead_joiner'] and x['lies_host'] and x['lies_joiner']]
        fin = [x for x in rows if x['dead_host'] and x['went_down_s'] is not None and x['finished_by'] in ('blow-on-the-ground', 'the-finishing-prompt')]
        detail = {'rounds': len(rows), 'dead_host': sum(1 for x in rows if x['dead_host']), 'dead_both_lying': len(good),
                  'finished_while_down': len(fin), 'local': LOCAL or 'as shipped', 'host_off_m': HOST_OFF_M, 'start_hp': START_HP, 'rows': rows}
        ok = len(rows) >= n and len(good) == len(rows) and len(fin) >= downs
        return ok, 'ok' if ok else 'not-all-killed', detail
    return fn


# field fix 9: a horse only the host's game has (the field: a caravan's). The bench makes one on the host with the caravan horse's own
# soul (the game's tables: soul__karavanyVeSvete) 6 m from the host's player; the joiner's world has no such horse.
HORSE_NAME = 'karavanyVeSvete_horse_2'
HORSE_SOUL = '935b9edd-b190-4f63-9226-4ffc19553a50'
HORSE_SPAWN = ('local p = player:GetWorldPos(); local ok, err = pcall(function() XGenAIModule.SpawnEntity({ Name = "%s", ClassName = "Horse", '
               'Pos = { p.x + 5, p.y + 3, p.z + 0.3 }, SharedSoulGuid = "%s" }) end); local e = System.GetEntityByName("%s"); '
               'System.LogAlways("[W226H] made=" .. tostring(e ~= nil) .. " ok=" .. tostring(ok) .. " " .. tostring(err or ""))') % (HORSE_NAME, HORSE_SOUL, HORSE_NAME)
HORSE_Q = ('local e = System.GetEntityByName("%s"); local s = "none"; if e then local p = e:GetWorldPos(); local h = false; pcall(function() h = e:IsHidden() end); '
           's = string.format("class=%%s hidden=%%s standin=%%s at=%%.1f,%%.1f,%%.1f", tostring(e.class), tostring(h), tostring(e.kcdmpStandIn ~= nil), p.x, p.y, p.z) end; '
           'System.LogAlways("[W226H] " .. s)') % HORSE_NAME
HORSE_REMOVE = 'local e = System.GetEntityByName("%s"); if e then System.RemoveEntity(e.id) end' % HORSE_NAME


def horse(r):
    """Pass: the horse the host's game alone has stands on the joiner's screen within 30 s (a Horse, shown, the mod's stand-in), and is
    gone there within 60 s of its end on the host."""
    def fn():
        import scen217
        S = __import__('scenarios')
        # the bench's two games are one save: both have this caravan horse (far off, hidden on the joiner). The field's case is a horse
        # the joiner's game never made, so the bench takes both away first: the host's is made anew, the joiner's game has none
        had = [r.a.ask(HORSE_Q, 'W226H', 4), r.b.ask(HORSE_Q, 'W226H', 4)]
        for c in (r.a, r.b): c.lua(HORSE_REMOVE)
        time.sleep(8)
        before = r.b.ask(HORSE_Q, 'W226H', 4)
        mb = r.b.mark()
        made = r.a.ask(HORSE_SPAWN, 'W226H', 6)
        seen = None; t0 = time.time()
        while time.time() - t0 < 30:
            time.sleep(2)
            seen = r.b.ask(HORSE_Q, 'W226H', 4)
            if seen and 'class=Horse' in seen and 'hidden=false' in seen and before == 'none': break
        took = round(time.time() - t0, 1)
        frame = None
        try: frame = scen217.frame_pair(r, 'w226-horse', HORSE_NAME, move=True)
        except Exception as ex: rig.note('w226-frame', note=str(ex))
        line = [l[-200:].strip() for l in r.b.lines(r.b.klog, mb['k']) if 'STANDIN' in l and HORSE_NAME in l][:4]
        r.a.lua(HORSE_REMOVE)
        gone = None; t1 = time.time()
        while time.time() - t1 < 60:
            time.sleep(3)
            gone = r.b.ask(HORSE_Q, 'W226H', 4)
            if gone == 'none': break
        detail = {'had_host_joiner': had, 'before_on_joiner': before, 'made_on_host': made, 'joiner_sees': seen, 'after_s': took, 'standin_lines': line,
                  'after_removal': gone, 'gone_after_s': round(time.time() - t1, 1), 'frame': frame}
        ok = bool(before == 'none' and seen and 'class=Horse' in seen and 'hidden=false' in seen)
        return ok, 'ok' if ok else 'no-horse-on-the-joiner', detail
    return fn


# field fix 3: from what distance on is a host NPC's swing not animated on the joiner's screen. A bandit fights the host's player; the
# joiner stands at each distance in turn; his agent's W226-SWING lines carry his distance to the swinging copy and whether its swing
# showed. Nothing is judged: the buckets are the answer.
SIGHT_DISTS = [float(x) for x in os.environ.get('KCDMP_RIG_W226_SIGHT', '15,40,70,100,130,170').split(',')]


def sight(r, per_s=float(os.environ.get('KCDMP_RIG_W226_SIGHT_S', '40'))):
    def fn():
        S = __import__('scenarios')
        t1 = r.a.ask(S.FIND_BANDIT1, 'W210B', 6)
        if not t1 or t1 == 'none': return False, 'no-bandit', {}
        bandit, bx, by, bz = t1.split()
        bx, by = float(bx), float(by)
        r.a.teleport(bx + 1.6, by); time.sleep(3)
        r.a.keep_up()
        r.a.lua(S.ATTACK % (bandit, 'player'))
        rows = []
        for d in SIGHT_DISTS:
            q = S.pos_of(r.a, bandit) or (bx, by)
            r.b.teleport(q[0] - d, q[1]); time.sleep(4)
            mb = r.b.mark(); t0 = time.time()
            while time.time() - t0 < per_s:
                time.sleep(3)
                r.a.lua_nowait(S.SET_STATE % (bandit, 'stamina', 140.0)); r.a.lua_nowait(S.SET_STATE % (bandit, 'health', 100.0))
            got = [(float(m.group(1)), m.group(2)) for l in r.b.lines(r.b.alog, mb['a'])
                   for m in [re.search(r'W226-SWING npc=\S+ d_m=(-?\d+) seen=(\S+)', l)] if m]
            row = {'asked_m': d, 'swings': len(got), 'shown': sum(1 for g in got if g[1] == 'shown'),
                   'd_m': [min(g[0] for g in got), max(g[0] for g in got)] if got else None}
            rows.append(row); rig.say('  sight', row)
        r.a.lua(S.STOP % (bandit, 2299)); r.a.stop_keep()
        return True, 'ok', {'rows': rows}
    return fn


# Phase 2, research: the work order tried by hand on one working NPC's copy (mp_w226_probe; carry_out.h lists the modes). The plan is a
# list of steps: a number = that probe mode, wN = wait N seconds, f = a frame pair, r = read (mode 7). Every answer is the DLL's own
# text from the joiner agent's log.
PROBE_NPCS = [x for x in os.environ.get('KCDMP_RIG_W226_PROBE_NPCS', 'tzda_woman_1').split(',') if x]
PROBE_PLAN = os.environ.get('KCDMP_RIG_W226_PROBE', 'r,f,1,w1,r,4,w2,r,w3,r,w5,r,f,5,w2,r,w3,r,w5,r,w5,r,f,2,w3,r,w10,r,f').split(',')
PROBE_WAIT_S = float(os.environ.get('KCDMP_RIG_W226_PROBE_WAIT_S', '70'))
PROBE_HOUR = float(os.environ.get('KCDMP_RIG_W226_PROBE_HOUR', '10.0'))


# what a body really holds (the game's own GetItemInHand, hand 0 and 1): the items' class ids, "-" for an empty hand
HANDS_Q = ('local e = System.GetEntityByName("%s"); local s = "none"; if e and e.human then local t = {}; for h = 0, 1 do local c = "-"; '
           'pcall(function() local it = e.human:GetItemInHand(h); local item = it and ItemManager.GetItem(it); if item then c = tostring(item.class) end end); '
           't[#t + 1] = c end; s = t[1] .. "," .. t[2] end; System.LogAlways("[W226H] " .. s)')


def hands_of(c, npc):
    a = c.ask(HANDS_Q % npc, 'W226H', 3)
    return a.strip() if a else None


# probe 3 (research): what the game itself says about a work at the objects around a body -- the script's own IsUnstanceAvailable /
# IsUnstanceBlocked on every entity within 4 m that has a WUID
AVAIL_Q = ('local e=System.GetEntityByName("%s"); local n=0; if e then local l=System.GetEntitiesInSphere(e:GetWorldPos(),4) or {}; '
           'for i,o in pairs(l) do local w=nil; pcall(function() w=XGenAIModule.GetMyWUID(o) end); if w and n<14 then local a,b="?","?"; '
           'pcall(function() a=tostring(XGenAIModule.IsUnstanceAvailable(w,"%s")) end); pcall(function() b=tostring(XGenAIModule.IsUnstanceBlocked(w,"%s")) end); '
           'if a~="?" or b~="?" then n=n+1; System.LogAlways("[W226A] "..tostring(o:GetName()).." class="..tostring(o.class).." avail="..a.." blocked="..b) end end end end; '
           'System.LogAlways("[W226A] done "..n)')
# a tool put into a body's hand without the planner: T1 an item of its own inventory, T2 a free item -- the script's own PickUpItem(toHand)
HAND_T1 = ('local e=System.GetEntityByName("%s"); local r="no entity"; if e then pcall(function() e.inventory:CreateItem("%s",1,1) end); local it=nil; '
           'pcall(function() it=e.inventory:FindItem("%s") end); local ok,err=pcall(function() e.human:PickUpItem(it,true) end); '
           'r="T1 item="..tostring(it).." pick="..tostring(ok).." "..tostring(err) end; System.LogAlways("[W226T] "..r)')
HAND_T2 = ('local e=System.GetEntityByName("%s"); local r="no entity"; if e then local it=nil; pcall(function() it=ItemManager.CreateItem("%s",1,1) end); '
           'local ok,err=pcall(function() e.human:PickUpItem(it,true) end); r="T2 item="..tostring(it).." pick="..tostring(ok).." "..tostring(err) end; '
           'System.LogAlways("[W226T] "..r)')
# ... and taken out of the hand again: the item in each hand deleted from the body's own inventory (the mod's own take)
HAND_OFF = ('local e=System.GetEntityByName("%s"); local r=""; if e and e.human then for h=0,1 do local it=nil; pcall(function() it=e.human:GetItemInHand(h) end); '
            'if it then local ok,err=pcall(function() e.inventory:DeleteItem(it,1) end); r=r.." hand"..h.." del="..tostring(ok).." "..tostring(err) end end end; '
            'System.LogAlways("[W226U] off"..r)')
PATH_CVAR = 'wh_ai_NPCStateActionSubsequentPathReachableTest'
HOLSTER = ('pcall(function() if player.human:IsWeaponDrawn() then player.human:HolsterWeapon() end end); '
           'if KCD2MP_SetCrimeShared then KCD2MP_SetCrimeShared("off") end')
# (bench staging, said as such: the joiner placed beside a workplace stands on private ground -- c12: "stops ghost 1 for trespass", the
# smith left his anvil to confront the figure. These scenes measure work at a prop, so the session's crime sharing is off in them.)
# probe 5 (research): the world's own items lying within some metres of a body -- name, item class, the item's own id
WORLD_Q = ('local e=System.GetEntityByName("%s"); local r=""; local n=0; if e then local l=System.GetEntitiesInSphere(e:GetWorldPos(),%s) or {}; '
           'for i,o in pairs(l) do local c=o.Properties and o.Properties.sItemClassId; if c and c~="" and n<9 then local w="?"; '
           'pcall(function() w=tostring(o.item:GetId()) end); n=n+1; r=r..tostring(o:GetName()).."="..tostring(c).."="..w..";" end end end; '
           'System.LogAlways("[W226W] "..n.." "..r)')


def world_items(c, npc, metres=5):
    a = c.ask(WORLD_Q % (npc, metres), 'W226W', 4) or ''
    out = []
    for part in a.split(' ', 1)[-1].split(';'):
        p = part.strip().split('=')
        if len(p) != 3: continue
        m = re.search(r'([0-9A-Fa-f]{8,16})\s*$', p[2])
        out.append({'name': p[0], 'class': p[1].lower(), 'wuid': m.group(1).upper() if m else None, 'raw': p[2][:40]})
    return out


def verbs_file(c, side):
    """the DLL's research verbs file: named after the DLL as this run loaded it (the bench loads it under a per-run name)"""
    name = 'KCDMP'
    try:
        import subprocess
        t = subprocess.run(['tasklist', '/M', 'KCDMP*'], capture_output=True, text=True, timeout=20).stdout
        m = re.findall(r'(KCDMP\w*_%s)\.dll' % side, t)
        if m: name = m[0]
    except Exception:
        pass
    return os.path.join(c.p['root'], 'kcdmp-w143-%s.txt' % name)


def probe_extra(r, step, npc, work):
    """probe 3's own steps: a = availability on both sides, c0 / c1 = the joiner's path test off / on, h1 / h2 = a tool in the hand"""
    if step == 'a':
        out = {}
        for side, c in (('host', r.a), ('joiner', r.b)):
            off = c.size(c.klog)
            c.lua(AVAIL_Q % (npc, work, work)); time.sleep(2.5)
            out[side] = [l.split('[W226A] ', 1)[1].strip()[:200] for l in c.lines(c.klog, off) if '[W226A] ' in l]
        return {'avail': out}
    if step == 'k':
        # the HOST's own requests of this NPC's state for 40 s (the DLL's research log: WO143-R request by <npc>: action <class> ...)
        vf = verbs_file(r.a, 'A')
        off = r.a.size(r.a.nlog)
        with open(vf, 'a', encoding='ascii') as f: f.write('hook 1\n')
        time.sleep(float(os.environ.get('KCDMP_RIG_W226_KSECS', '40')))
        with open(vf, 'a', encoding='ascii') as f: f.write('hook 0\n')
        time.sleep(1.5)
        ls = [l.split('WO143-R ', 1)[1].strip()[:400] for l in r.a.lines(r.a.nlog, off) if 'WO143-R request by ' + npc + ' ' in l]
        allc = sum(1 for l in r.a.lines(r.a.nlog, off) if 'WO143-R request by ' in l)
        uniq = []
        for l in ls:
            l2 = l.split(' req+40:')[0]
            if l2 not in uniq: uniq.append(l2)
        # what each request asked for and what the body held then, in the engine's own words (first of each kind)
        asked, held = [], []
        for l in r.a.lines(r.a.nlog, off):
            if 'WO143-R   asked of ' + npc + ': ' in l:
                x = l.split(': ', 1)[1].strip()[:1300]
                if x not in asked: asked.append(x)
            if 'WO143-R   held by ' + npc + ': ' in l:
                x = l.split(': ', 1)[1].strip()[:1300]
                if x not in held: held.append(x)
        return {'host_requests': len(ls), 'all_bodies': allc, 'verbs_file': os.path.basename(vf), 'kinds': uniq[:14], 'asked': asked[:8], 'held': held[:8]}
    if step in ('x', 'y'):
        # the work order naming the WORLD's own tools at the object (x: the load's fast-forward, y: the game's own request)
        hh = hands_of(r.a, npc) or ''
        for _ in range(8):
            if any(v not in ('', '-', 'none') for v in hh.split(',')): break
            time.sleep(2.5); hh = hands_of(r.a, npc) or ''
        want = [v.lower() for v in hh.split(',') if v and v not in ('-', 'none')]
        there = {'host': world_items(r.a, npc), 'joiner': world_items(r.b, npc)}
        pick = []
        for cls in want:
            for it in there['joiner']:
                if it['class'] == cls and it['wuid'] and it['wuid'] not in pick: pick.append(it['wuid']); break
        arg = npc + ''.join('|' + w for w in pick[:2])
        native = {'host': probe_say(r.a, 11, npc), 'joiner': probe_say(r.b, 11, npc)}      # the same search by the DLL itself
        says = probe_say(r.b, 9 if step == 'x' else 10, arg) if len(arg) <= 63 else 'argument too long: ' + arg
        return {'world_tools': step, 'host_hands': hh, 'items_near': there, 'native_search': native, 'named': pick, 'says': says}
    if step in ('c0', 'c1'):
        a = r.b.ask('System.SetCVar("%s", "%s"); System.LogAlways("[W226C] " .. tostring(System.GetCVar("%s")))' % (PATH_CVAR, step[1], PATH_CVAR), 'W226C', 4)
        return {'cvar': PATH_CVAR, 'now': a}
    if step in ('h1', 'h2'):
        hh = hands_of(r.a, npc) or ''
        for _ in range(8):                                                     # a work's hands are empty between its parts: wait for a tool
            if any(x not in ('', '-', 'none') for x in hh.split(',')): break
            time.sleep(2.5); hh = hands_of(r.a, npc) or ''
        res = []
        off = None
        if step == 'h2':                                                       # first: what T1 put there is taken out again
            off = {'says': r.b.ask(HAND_OFF % npc, 'W226U', 5)}
            time.sleep(2.0); off['copy_hands_after_take'] = hands_of(r.b, npc)
        for cls in [x for x in hh.split(',') if x and x != '-' and x != 'none']:
            q = (HAND_T1 % (npc, cls, cls)) if step == 'h1' else (HAND_T2 % (npc, cls))
            res.append({'class': cls, 'says': r.b.ask(q, 'W226T', 5)})
            time.sleep(4.0)
        return {'hand_test': step, 'host_hands': hh, 'take_first': off, 'tries': res, 'copy_hands_after': hands_of(r.b, npc)}
    return None


def probe_say(c, mode, npc, secs=6.0):
    off = c.size(c.alog)
    c.lua('KCD2MP_W226Probe(%d, "%s")' % (mode, npc))
    m = c.wait('a', off, r'W226-PROBE mode=%d (.*)' % mode, secs)
    return m.group(1).strip()[:900] if m else None


def probe(r):
    def fn():
        import scen217, scen222
        S = __import__('scenarios')
        out = {}
        for c in (r.a, r.b): c.lua(HOLSTER)                                     # a drawn weapon by a workplace stops the work (c11: Pointing, Flee)
        time.sleep(3)
        for npc in PROBE_NPCS:
            q = S.pos_of(r.a, npc)
            rows = []
            out[npc] = {'host_at': q, 'steps': rows}
            if not q: continue
            r.a.lua(scen222.PLACE_NEAR % (npc, 5.0, 2.0)); time.sleep(4)        # the host near: its NPC is awake and streamed
            scen222.place_near(r.b, npc, 2.5, -2.5)
            time.sleep(12)                                                      # the copy binds, the rule's own order has its try
            for c in (r.a, r.b): c.keep_up()
            k = 0
            # the plan starts when the host's NPC works at something (two reads in a row naming the same work), else it is skipped
            t0, seen, work = time.time(), None, None
            while time.time() - t0 < PROBE_WAIT_S:
                a = probe_say(r.b, 7, npc) or ''
                m = re.search(r' work=(\S+)', a)
                if m and m.group(1) == seen: work = seen; break
                seen = m.group(1) if m else None
                time.sleep(3)
            out[npc]['work'] = work; out[npc]['waited_s'] = round(time.time() - t0, 1)
            if not work:
                rig.say('  probe', npc, 'no work at an object in %d s: skipped' % PROBE_WAIT_S)
                for c in (r.a, r.b): c.stop_keep()
                continue
            kb0 = r.b.size(r.b.klog)
            for step in PROBE_PLAN:
                step = step.strip()
                if not step: continue
                if step[0] == 'w':
                    time.sleep(float(step[1:])); continue
                if step == 'f':
                    k += 1
                    try: rows.append({'frame': scen217.frame_pair(r, 'w226-probe-%s-%d' % (npc, k), npc, move=(k == 1))})
                    except Exception as ex: rows.append({'frame_err': str(ex)})
                    continue
                if step in ('a', 'c0', 'c1', 'h1', 'h2', 'k', 'x', 'y'):
                    row = probe_extra(r, step, npc, work) or {}
                    row['t'] = round(time.time() % 100000, 1); rows.append(row); rig.say('  probe', npc, row)
                    continue
                if step == 'h':                                                 # its tools alone (the rule's fallback)
                    kb1 = r.b.size(r.b.klog)
                    a = probe_say(r.b, 18, npc)
                    time.sleep(2.5)
                    said = [l.strip()[-600:] for l in r.b.lines(r.b.klog, kb1) if re.search(r"Couldn.t find actions|Current state|Required state|path from actions|Can.t request|has failed", l)]
                    row = {'t': round(time.time() % 100000, 1), 'step': step, 'says': a, 'planner': said[:6]}
                    rows.append(row); rig.say('  probe', npc, row)
                    continue
                if step == 'd':                                                 # the engine's own search debugger on this body (what it logs is read with the next order)
                    for cv, val in (('wh_ai_NPCStateSearchDebugNPC', npc), ('wh_ai_NPCStateSearchDebugExecute', '1')):
                        r.b.lua('System.SetCVar("%s", "%s")' % (cv, val))
                    continue
                if step[0] in ('g', 'j', 'u', 'U') and step[1:].isdigit():       # the order as the game's own node asks it (the tool by class): g load, j request; u / U the object use alone; the digit = loaded mode
                    kb1, nb1 = r.b.size(r.b.klog), r.b.size(r.b.nlog)
                    a = probe_say(r.b, {'g': 14, 'j': 15, 'u': 16, 'U': 17}[step[0]], '%s|%s' % (npc, step[1:]))
                    time.sleep(2.5)
                    said = [l.strip()[-600:] for l in r.b.lines(r.b.klog, kb1) if re.search(r"Couldn.t find actions|Current state|Required state|path from actions|Can.t request|has failed|NPCStateSearch", l)]
                    said += [l.strip()[-1000:] for l in r.b.lines(r.b.nlog, nb1) if 'W226-REQ' in l]
                    row = {'t': round(time.time() % 100000, 1), 'step': step, 'says': a, 'planner': said[:10]}
                    rows.append(row); rig.say('  probe', npc, row)
                    continue
                mode = 7 if step == 'r' else int(step)
                a = probe_say(r.b, mode, npc)
                if mode == 1 and a and "rule's own" in a:                       # the rule holds it right now: after its try
                    time.sleep(9); a = probe_say(r.b, mode, npc)
                row = {'t': round(time.time() % 100000, 1), 'mode': mode, 'says': a}
                if mode == 7:
                    row['hands_host'], row['hands_copy'] = hands_of(r.a, npc), hands_of(r.b, npc)
                    # the host NPC's own full state, in the engine's own words (the same read, run in the host's game)
                    hs = probe_say(r.a, 7, npc) or ''
                    m2 = re.search(r"own state '(.*?)' \|", hs)
                    row['host_state'] = (m2.group(1) if m2 else hs)[:700]
                rows.append(row); rig.say('  probe', npc, row)
            probe_say(r.b, 2, npc)                                              # never left awake
            r.b.lua('System.SetCVar("%s", "1")' % PATH_CVAR)                     # the path test as the game ships it
            errs = [l.strip()[-260:] for l in r.b.lines(r.b.klog, kb0) if npc in l and re.search(r'NPCState|loaded state|path from actions|Can.t request', l)]
            out[npc]['engine_lines'] = {'n': len(errs), 'first': errs[:6]}
            rig.say('  probe', npc, 'engine lines naming it: %d %s' % (len(errs), errs[:3]))
            for c in (r.a, r.b): c.stop_keep()
        return True, 'ok', out
    return fn


# Phase 2, the bar: work at a prop. Each named NPC is watched while it works at an object, the host beside it and the joiner beside
# its copy: every WORK_STEP_S the copy is read against its host NPC (the probe's read in both games: the work each one's own NPC state
# holds, the full body's animation; the game's own GetItemInHand on both; where both stand), with a frame pair early and late.
# A sample counts from WORK_SETTLE_S after the host NPC's work last changed (the bar's "within 5 s").
WORK_NPCS = [x for x in os.environ.get('KCDMP_RIG_W226_WORK_NPCS', 'ttac_blacksmith,ttac_woman_3,tzda_woman_1,ttkc_gerta,ttac_man_3,ttac_woman_1,ttkc_woman_2,ttkc_dusko').split(',') if x]
WORK_HOUR = float(os.environ.get('KCDMP_RIG_W226_WORK_HOUR', '10.0'))
WORK_WATCH_S = float(os.environ.get('KCDMP_RIG_W226_WORK_WATCH_S', '75'))
WORK_WAIT_S = float(os.environ.get('KCDMP_RIG_W226_WORK_WAIT_S', '45'))
WORK_STEP_S = 2.0
WORK_WANT_WAIT_S = float(os.environ.get('KCDMP_RIG_W226_WORK_WANT_WAIT_S', '300'))
WORK_SETTLE_S = 5.0
WORK_MAX = int(os.environ.get('KCDMP_RIG_W226_WORK_MAX', '6'))
NOT_WORK = ('ingameDialogPose', 'waiting_', 'Leaning', 'LookingAround', 'guard', 'animal_', 'horse_', 'dog_', 'seller', 'bartender_talk', 'Pillory', 'Beggar',
            'Flee', 'Pray', 'camper_snooze', 'guest_', 'housekeeper_eat', 'housekeeper_sunbathing')


def _read(c, npc):
    """the probe's read in this game: (full body, the work its own NPC state holds, that work's object, raw)"""
    a = probe_say(c, 7, npc) or ''
    m = re.search(r'full_body=(\S+?)\(\-?\d+\) host_full_body=(\S+) own_work=(\S+?)@([0-9A-Fa-f]+)', a)
    w = re.search(r' work=(\S+)', a)
    return {'fb': m.group(1) if m else None, 'host_fb': m.group(2) if m else None, 'own': m.group(3) if m else None,
            'own_obj': m.group(4) if m else None, 'host_work': w.group(1) if w else None, 'brain': (re.search(r'brain=(\S+)', a) or [None, None])[1]}


def work_verdict(samples):
    """the bar's numbers of one workplace's samples"""
    n = len(samples)
    if not n: return {'samples': 0}
    def pct(k, of=None):
        of = n if of is None else of
        return round(100.0 * k / of, 1) if of else None
    shown = sum(1 for s in samples if s['shown'])
    own = sum(1 for s in samples if s['own_same'])
    work = sum(1 for s in samples if s['shown'] or s['own_same'])
    place = sum(1 for s in samples if s['apart_m'] is not None and s['apart_m'] <= 0.5)
    hp = [s for s in samples if s['host_holds']]
    prop = sum(1 for s in hp if s['prop_same'])
    noprop = [s for s in samples if not s['host_holds'] and s.get('counts_hands', True)]
    return {'samples': n, 'same_work_pct': pct(work), 'shown_pct': pct(shown), 'own_state_pct': pct(own), 'place_pct': pct(place),
            'prop_samples': len(hp), 'prop_pct': pct(prop, len(hp)), 'empty_hand_samples': len(noprop),
            'empty_hands_same_pct': pct(sum(1 for s in noprop if s['prop_same']), len(noprop))}


WATCH_RE = re.compile(r'^\[(\d\d):(\d\d):(\d\d)\.(\d+)\].*W226-WATCH npc=(\S+) brain=(\S+) full_body=(\S+) host_full_body=(\S+) own_work=(\S+?)@([0-9A-Fa-f]+) '
                      r'own_hands=(\S*?)/(\S*?) hands_match=(-?\d+) host_work=(\S+) pos=(-?[\d.]+),(-?[\d.]+),(-?[\d.]+)')


def watch_rows(c, off, npc):
    """the DLL's own watch lines of one body since <off> in this game's native log: a row a second"""
    out = []
    for l in c.lines(c.nlog, off):
        m = WATCH_RE.match(l.strip())
        if not m or m.group(5) != npc: continue
        t = int(m.group(1)) * 3600 + int(m.group(2)) * 60 + int(m.group(3)) + float('0.' + m.group(4))
        out.append({'t': t, 'brain': m.group(6), 'fb': m.group(7), 'own': m.group(9), 'obj': m.group(10).upper(), 'hands': m.group(11) + '/' + m.group(12),
                    'match': int(m.group(13)), 'host_work': m.group(14), 'pos': (float(m.group(15)), float(m.group(16)), float(m.group(17)))})
    return out


def _loop(n):
    """a loop's own variation (X_VAR, XVAR: the animation's pick among its takes) is that loop"""
    if n and n.endswith('VAR'): n = n[:-3].rstrip('_')
    return n


def pair_rows(host, copy, settle_s=WORK_SETTLE_S):
    """each of the copy's rows against what its host NPC did in the <settle_s> seconds before it (the bar's "within 5 s")"""
    rows = []
    if not host or not copy: return rows
    t0 = max(host[0]['t'], copy[0]['t']) + settle_s
    for c in copy:
        if c['t'] < t0: continue
        win = [h for h in host if c['t'] - settle_s <= h['t'] <= c['t'] + 0.6]
        if not win: continue
        cur = win[-1]
        works = set(h['own'] for h in win)
        is_work = cur['own'] != '-' and not cur['own'].startswith(NOT_WORK)
        holds = all(h['hands'].strip('-/') != '' for h in win)                 # the host NPC held something the whole window
        empty = all(h['hands'].strip('-/') == '' for h in win)
        apart = round(((cur['pos'][0] - c['pos'][0]) ** 2 + (cur['pos'][1] - c['pos'][1]) ** 2) ** 0.5, 2)
        rows.append({'t': round(c['t'] - t0, 1), 'host_work': cur['own'] if is_work else None, 'host_fb': cur['fb'], 'copy_fb': c['fb'], 'copy_own': c['own'],
                     'brain': c['brain'], 'host_hands': cur['hands'], 'copy_hands': c['hands'], 'apart_m': apart,
                     'shown': _loop(c['fb']) in set(_loop(h['fb']) for h in win),
                     'own_same': c['own'] != '-' and c['own'] in works and c['obj'] in set(h['obj'] for h in win if h['own'] == c['own']),
                     'host_holds': holds, 'counts_hands': holds or empty, 'prop_same': c['hands'] in set(h['hands'] for h in win)})
    return rows


def work(r):
    def fn():
        import scen217, scen222
        S = __import__('scenarios')
        out = {'places': {}}
        done = 0
        for c in (r.a, r.b): c.lua(HOLSTER)                                     # a drawn weapon by a workplace stops the work
        time.sleep(3)
        a0 = r.b.size(r.b.nlog)
        for npc in WORK_NPCS:
            if done >= WORK_MAX: break
            npc, _, want = npc.partition(':')                                   # name:work = wait (longer) for that work of its day
            q = S.pos_of(r.a, npc)
            if not q: out['places'][npc] = {'skipped': 'not in the host game'}; continue
            r.a.lua(scen222.PLACE_NEAR % (npc, 5.0, 2.0)); time.sleep(4)
            scen222.place_near(r.b, npc, 2.5, -2.5)
            time.sleep(6)
            for c in (r.a, r.b): c.keep_up()
            t0, seen, wname = time.time(), None, None
            while time.time() - t0 < (WORK_WANT_WAIT_S if want else WORK_WAIT_S):
                h = _read(r.a, npc)
                w = h['own'] if h['own'] and h['own'] != '-' and not h['own'].startswith(NOT_WORK) else None
                if w and w == seen and (not want or w == want): wname = w; break
                seen = w
                time.sleep(3)
            if not wname:
                out['places'][npc] = {'skipped': 'no %s in %d s (its own state: %s)' % (want or 'work at an object', WORK_WANT_WAIT_S if want else WORK_WAIT_S, seen)}
                rig.say('  work', npc, out['places'][npc])
                for c in (r.a, r.b): c.stop_keep()
                continue
            frames, hands_seen = [], []
            offs = (r.a.size(r.a.nlog), r.b.size(r.b.nlog))
            watching = (probe_say(r.a, 12, npc), probe_say(r.b, 12, npc))         # a line a second in each game's own log
            t1 = time.time(); k = 0
            while time.time() - t1 < WORK_WATCH_S:
                ts = time.time()
                if len(frames) < 2 and (ts - t1 > 12 and not frames or ts - t1 > WORK_WATCH_S - 25):
                    k += 1
                    try: frames.append(scen217.frame_pair(r, 'w226-work-%s-%d' % (npc, k), npc, move=False))
                    except Exception as ex: frames.append({'frame_err': str(ex)})
                    hands_seen.append({'t': round(time.time() - t1, 1), 'host': hands_of(r.a, npc), 'copy': hands_of(r.b, npc)})   # the game's own GetItemInHand
                time.sleep(max(0.0, 4.0 - (time.time() - ts)))
            time.sleep(1.5)
            hrows, crows = watch_rows(r.a, offs[0], npc), watch_rows(r.b, offs[1], npc)
            # the picture for the findings, after the measured rows: both viewers on one clear spot 3-8 m off, facing the workplace
            # (the two frames above are taken where the players stand: a wall, as often as not)
            try: frames.append(scen217.frame_pair(r, 'w226-work-%s-view' % npc, npc, move=True))
            except Exception as ex: frames.append({'frame_err': str(ex)})
            for c in (r.a, r.b): c.stop_keep()
            rows = pair_rows(hrows, crows)
            counted = [x for x in rows if x['host_work']]
            works = sorted(set(x['host_work'] for x in counted))
            v = work_verdict(counted)
            v['watch_rows'] = [len(hrows), len(crows)]
            out['places'][npc] = {'work_first': wname, 'works': works, 'verdict': v, 'watching': watching, 'hands_seen': hands_seen, 'rows': rows, 'frames': frames}
            rig.say('  work', npc, works, v)
            done += 1
        lines = list(r.b.lines(r.b.nlog, a0))
        out['joiner_log'] = {'W226-WORK': sum(1 for l in lines if 'W226-WORK' in l), 'W225-LEAK': sum(1 for l in lines if 'W225-LEAK' in l),
                             'ordered': sum(1 for l in lines if 'W226-WORK' in l and ' ordered: ' in l),
                             'at_work': sum(1 for l in lines if 'W226-WORK' in l and 'works as its host NPC does' in l),
                             'tools_only': sum(1 for l in lines if 'W226-WORK' in l and "holds its host NPC's tools" in l),
                             'timeouts': sum(1 for l in lines if 'W226-WORK' in l and 'not at its order' in l),
                             'no_plan': [l.split("the work '", 1)[1].split("'", 1)[0] for l in lines if "W226-WORK the work '" in l]}
        allc = [x for p in out['places'].values() if 'rows' in p for x in p['rows'] if x['host_work']]
        out['all'] = work_verdict(allc)
        rig.say('  work ALL', out['all'], out['joiner_log'])
        return True, 'ok', {k2: v2 for k2, v2 in out.items()}
    return fn


# Phase 3, measured first: the two players strike each other as the build stands (friendly fire as it ships). Each phase one player
# swings <n> times at the other's figure, the other standing (then holding his block): what each game's own log says of every swing --
# the attacker's action out, the swing queued on his figure in the defender's game, each engine's verdict, each damage -- with both
# logs' own clock stamps (one PC, one clock): how long before it lands a swing is on the defender's screen, who judges it today, how
# often the damage arrives.
PVP_N = int(os.environ.get('KCDMP_RIG_W226_PVP_N', '12'))
PVP_PHASES = [x for x in os.environ.get('KCDMP_RIG_W226_PVP', 'host,host+block,joiner,joiner+block').split(',') if x]
QUIET_Q = ('local p = player:GetWorldPos(); local out = "none"; for k = 0, 23 do local a = (k % 8) * 0.7854; local d = 70 + 45 * math.floor(k / 8); '
           'local x, y = p.x + math.cos(a) * d, p.y + math.sin(a) * d; local z = System.GetTerrainElevation({x = x, y = y, z = 0}); local n = 0; '
           'for _, e in pairs(System.GetEntitiesInSphere({x = x, y = y, z = z}, 45) or {}) do if e.class == "NPC" and e.soul then n = n + 1 end end; '
           'if n == 0 and z > 1 and out == "none" then out = string.format("%.1f %.1f %.1f", x, y, z) end end; System.LogAlways("[W226Q] " .. out)')
PVP_ATT_A = re.compile(r'MP-ACTION section=outbound|MP-FF dir=out')
PVP_ATT_N = re.compile(r'WO176-HOSTHIT|WO121-HITDUMP|WO155-|W226-PDUEL|W222-SWING')
PVP_DEF_A = re.compile(r'MP-FF dir=in|MP-ACTION section=inbound')
PVP_DEF_N = re.compile(r'SWING: entity=|WO170-FIGUREHIT|WO176-HITME|WO121-HITS friendly|WO155-FF|W226-PDUEL')


def pvp_swings(att, dfn, n, block, tag, gap=None):
    """<n> swings of <att>'s own player (send-only, his window in front); with block, the defender's window comes in front right after
    each click and his block (the right button) is held through the blow"""
    S = __import__('scenarios')
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    sw = {'sent': 0, 'refused': 0, 'blocks': 0, 'err': None}
    ga = gd = None
    try:
        ga = game_input.Game(tag + '-att'); ga.pids = {S.rec_of(att)['pid']}
        gd = game_input.Game(tag + '-def'); gd.pids = {S.rec_of(dfn)['pid']}
        if block and S.put_front(dfn):
            time.sleep(0.4)
            try: gd.tap('tab', 80)
            except game_input.NotFocused: pass
        if S.put_front(att):
            time.sleep(0.4)
            try: ga.tap('tab', 80)
            except game_input.NotFocused: pass
        for _ in range(n):
            pa, pd = att.pos(), dfn.pos()                                       # a struck figure is pushed out of reach: put back
            if gap and pa and pd and ((pa[0] - pd[0]) ** 2 + (pa[1] - pd[1]) ** 2) ** 0.5 > gap + 0.3:
                face_pair(att, dfn, gap); sw['put_back'] = sw.get('put_back', 0) + 1
            if not S.put_front(att): sw['refused'] += 1; time.sleep(1.0); continue
            time.sleep(0.3)
            try: ga.click('left', 90); sw['sent'] += 1
            except game_input.NotFocused:
                sw['refused'] += 1
                try: ga.release_all()
                except game_input.NotFocused: pass
                continue
            if block and S.put_front(dfn):
                try: gd.click('right', 1300); sw['blocks'] += 1
                except game_input.NotFocused:
                    try: gd.release_all()
                    except game_input.NotFocused: pass
            time.sleep(1.2 if block else 2.2)
    except BaseException as ex:
        sw['err'] = '%s: %s' % (type(ex).__name__, ex)
    finally:
        for g in (ga, gd):
            try:
                if g: g.release_all()
            except BaseException: pass
    return sw


def pvp(r):
    def fn():
        S = __import__('scenarios')
        out = {'phases': []}
        q = r.a.ask(QUIET_Q, 'W226Q', 8)
        out['place'] = q
        if q and q != 'none':
            x, y = float(q.split()[0]), float(q.split()[1])
            r.a.teleport(x, y); time.sleep(5); r.b.teleport(x + 1.5, y); time.sleep(8)
        for c in (r.a, r.b): c.keep_up()
        for ph in PVP_PHASES:
            gap = float(ph.split('@')[1].split('+')[0]) if '@' in ph else DUEL_GAP   # "host@0.9+block": the two 0.9 m apart
            ph0 = ph.split('@')[0]
            who, block = ph0.split('+')[0], ph.endswith('+block')
            att, dfn = (r.a, r.b) if who == 'host' else (r.b, r.a)
            f = att.ask(S.FWD_Q, 'W210F', 6)
            if f:
                x, y, z, dx, dy = (float(v) for v in f.split()); nn = (dx * dx + dy * dy) ** 0.5 or 1.0
                dfn.teleport(x + dx / nn * gap, y + dy / nn * gap)
            time.sleep(4)
            for c in (att, dfn): c.lua('pcall(function() player.human:DrawWeapon() end)')
            time.sleep(3)
            ma, md = att.mark(), dfn.mark()
            sw = pvp_swings(att, dfn, PVP_N, block, 'w226-pvp-%s' % ph.replace('+', '-').replace('@', '-').replace('.', ''), gap)
            time.sleep(6)
            rows = {'att_agent': [l.strip()[:260] for l in att.lines(att.alog, ma['a']) if PVP_ATT_A.search(l)][:300],
                    'att_native': [l.strip()[:260] for l in att.lines(att.nlog, ma['n']) if PVP_ATT_N.search(l)][:300],
                    'def_agent': [l.strip()[:260] for l in dfn.lines(dfn.alog, md['a']) if PVP_DEF_A.search(l)][:300],
                    'def_native': [l.strip()[:260] for l in dfn.lines(dfn.nlog, md['n']) if PVP_DEF_N.search(l)][:300]}
            cnt = {'ff_out_sent': sum(1 for l in rows['att_agent'] if 'MP-FF dir=out' in l and 'result=sent' in l),
                   'ff_out_dropped': sum(1 for l in rows['att_agent'] if 'MP-FF dir=out' in l and 'result=dropped' in l),
                   'att_verdicts': sum(1 for l in rows['att_native'] if 'WO176-HOSTHIT' in l),
                   'att_swings': sum(1 for l in rows['att_native'] if 'W222-SWING' in l),
                   'att_touched_none': sum(1 for l in rows['att_native'] if 'W222-SWING' in l and 'touched=none' in l),
                   'att_swing_last': ([l[l.find('W222-SWING'):][:200] for l in rows['att_native'] if 'W222-SWING' in l] or [None])[-1],
                   'def_swings_queued': sum(1 for l in rows['def_native'] if 'SWING: entity=' in l and ' queued ' in l),
                   'def_figure_hits': sum(1 for l in rows['def_native'] if 'WO170-FIGUREHIT' in l),
                   'def_hitme': sum(1 for l in rows['def_native'] if 'WO176-HITME' in l),
                   'def_ff_applied': sum(1 for l in rows['def_native'] if 'WO121-HITS friendly' in l and 'applied' in l)}
            out['phases'].append({'phase': ph, 'swings': sw, 'counts': cnt, 'rows': rows})
            rig.say('  pvp', ph, sw, cnt)
        for c in (r.a, r.b): c.stop_keep()
        return True, 'ok', out
    return fn


# ---------------------------------------------------------------- Phase 3: duels between the two players (w226_pduel)
#
# w226duel -- <n> duels to a knockout (half won by each side, swords and fists by turns, the challenge given by each side by turns),
# then the extras: a yield by each side, one walked away from, one an NPC breaks, one in the town with its people around, and a host
# save and reload after. w226duellink -- one duel held open until the relay cuts the joiner's link (the run's fault plan).
#
# Bench staging, said as such: the loser stands and does not strike back (he holds his block through the first blows of a round);
# the loser's health is lowered before the challenge (the bench lands few blows; "before" is read after that); the challenge and the
# answer are given by the same script functions the menu action and the prompt's keys call (KCD2MP_W226DuelAsk, ...YesNo). The
# blows are the winner's own (the left button on his own window). Clocks: the agents' own t_ms and the bench's are one PC's tick count.
DUEL_N = int(os.environ.get('KCDMP_RIG_W226_DUELS', '20'))
DUEL_S = float(os.environ.get('KCDMP_RIG_W226_DUEL_S', '150'))
DUEL_HP = {'sword': float(os.environ.get('KCDMP_RIG_W226_DUEL_HP', '35')), 'fist': float(os.environ.get('KCDMP_RIG_W226_DUEL_FIST_HP', '12'))}
DUEL_BLOCKS = int(os.environ.get('KCDMP_RIG_W226_DUEL_BLOCKS', '3'))
DUEL_EXTRAS = [x for x in os.environ.get('KCDMP_RIG_W226_DUEL_EXTRAS', 'yield-host,yield-joiner,apart,ffoff,npc,town,reload').split(',') if x]
DUEL_FRAMES = os.environ.get('KCDMP_RIG_W226_DUEL_FRAMES', '1') == '1'

VIT_Q = ('local s = player.soul; local h, st, d, u, pe, w = -1, -1, false, false, false, false; '
         'pcall(function() h = s:GetState("health") end); pcall(function() st = s:GetState("stamina") end); '
         'pcall(function() d = player.actor:IsDead() == true end); pcall(function() u = player.actor:IsUnconscious() == true end); '
         'pcall(function() pe = s:IsPublicEnemy() == true end); pcall(function() w = player.human:IsWeaponDrawn() == true end); '
         'local ph = (W226 and W226.duel and W226.duel.phase) or "?"; '
         'System.LogAlways(string.format("[W226V] hp=%.1f st=%.1f dead=%s down=%s wanted=%s drawn=%s phase=%s", h, st, tostring(d), tostring(u), tostring(pe), tostring(w), tostring(ph)))')
SET_ME = 'pcall(function() player.soul:SetState("health", %f); player.soul:SetState("stamina", %f) end)'
FIGN_Q = ('local best, bd; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesInSphere(p, 80) or {}) do '
          'local n = e.GetName and e:GetName() or ""; if string.find(n, "^kcd2mp_%d+$") then local q = e:GetWorldPos(); '
          'local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; if not bd or dd < bd then bd = dd; best = e end end end; '
          'if best then System.LogAlways(string.format("[W226F] %s %.2f", best:GetName(), math.sqrt(bd))) else System.LogAlways("[W226F] none -1") end')
# the people around (the host's world): how many live NPCs within 35 m, how many of them in the game's combat mode, and where each stands
NPCS_Q = ('local p = player:GetWorldPos(); local n, f, s = 0, 0, ""; for _, e in ipairs(System.GetEntitiesInSphere(p, 35) or {}) do '
          'local nm = e.GetName and e:GetName() or ""; if (e.class == "NPC" or e.class == "NPC_Female") and e.soul and not string.find(nm, "kcd2mp_", 1, true) '
          'and e.actor and not e.actor:IsDead() then n = n + 1; local c = false; pcall(function() c = e.soul:IsInCombatMode() == true end); '
          'if c then f = f + 1 end; if n <= 24 then local q = e:GetWorldPos(); s = s .. string.format("%s:%d:%d:%s;", nm, q.x, q.y, c and "F" or "-") end end end; '
          'System.LogAlways("[W226N] n=" .. n .. " fighting=" .. f .. " " .. s)')
DUEL_RE = re.compile(r'W226-PDUEL (.*) t_ms=(\d+)')
CRIME_RE = re.compile(r'MP-W139|MP-W151|WO139-|WO151-CRIME|WO211-CRIME|WO154-JUDGE|stop #')
CRIME_NOT = re.compile(r'w139_shops|w151_cfg|STATS|ready to sell|trespass level|native: WO139-NATIVE|wrapped|MP-W151 dll|MP-W151 door')


def tick():
    import ctypes
    f = ctypes.windll.kernel32.GetTickCount64; f.restype = ctypes.c_ulonglong
    return int(f())


def vit(c):
    d = _kv(c.ask(VIT_Q, 'W226V', 4))
    if not d: return None
    return {'hp': float(d.get('hp', -1)), 'st': float(d.get('st', -1)), 'dead': d.get('dead') == 'true', 'down': d.get('down') == 'true',
            'wanted': d.get('wanted') == 'true', 'drawn': d.get('drawn') == 'true', 'phase': d.get('phase', '?')}


def fig_of(c):
    t = (c.ask(FIGN_Q, 'W226F', 4) or 'none -1').split()
    try: return (t[0], float(t[1])) if t[0] != 'none' else None
    except (ValueError, IndexError): return None


def duel_rows(c, off):
    """this copy's agent's duel lines since <off>: (text, t_ms)"""
    out = []
    for l in c.lines(c.alog, off):
        m = DUEL_RE.search(l)
        if m: out.append((m.group(1), int(m.group(2))))
    return out


# c21 (the control, no duel): a free swing of the bench touches the partner's figure at 0.9 m (2 of 5, 3 of 6) and never at 1.4 m
# (c19: 0 of 50), and a struck figure is pushed out of reach -- the pair is put back when it has drifted
DUEL_GAP = float(os.environ.get('KCDMP_RIG_W226_DUEL_GAP', '0.9'))
# c22: the host's fists touched nothing at 0.9 m (18 swings)
DUEL_GAPS = {'sword': DUEL_GAP, 'fist': float(os.environ.get('KCDMP_RIG_W226_DUEL_FIST_GAP', '0.6'))}
# Bench staging, said as such (c22): the bench's host Henry wears plate and the joiner's only weapon is a hunting sword -- 19 of his
# blows were judged "hit, 0 health" by both games, so the joiner could never win. For the duels the joiner is to win, the host's
# worn things are taken off first (the game's own unequip call, in a throwaway session).
GUARD_NEAR = ('local p = player:GetWorldPos(); local best, bd; for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do '
              'local n = string.lower(e:GetName()); if e.soul and string.find(n, "guard", 1, true) and not string.find(n, "karavan", 1, true) '
              'and not string.find(n, "caravan", 1, true) then local d = false; pcall(function() d = e.actor:IsDead() == true end); '
              'local q = e:GetWorldPos(); local dd = math.sqrt((q.x - p.x) ^ 2 + (q.y - p.y) ^ 2); '
              'if not d and dd < 200 and (not bd or dd < bd) then best, bd = e, dd end end end; '
              'System.LogAlways("[W226G] " .. (best and string.format("%s %.0f", best:GetName(), bd) or "none"))')
STRIP = ('local n, ok = 0, 0; for _, id in pairs(player.inventory:GetInventoryTable() or {}) do n = n + 1; '
         'if pcall(function() player.actor:UnequipInventoryItem(id) end) then ok = ok + 1 end end; '
         'System.LogAlways(string.format("[W226U] items=%d unequip_calls_ok=%d", n, ok))')


def fast_front(c):
    """a copy's window in front without put_front's settle (1.9 s: a block asked that way is up after the blow has landed)"""
    S = __import__('scenarios')
    import front
    rec = S.rec_of(c)
    if not S.procs.matches(rec): return False
    h = front.main_window(rec['pid'])
    if not h: return False
    if front.in_front(rec['pid']): return True
    front.U.SetForegroundWindow(h)
    t0 = time.time()
    while time.time() - t0 < 0.35:
        if front.in_front(rec['pid']): return True
        time.sleep(0.01)
    return S.put_front(c)


def face_pair(a, b, gap=1.4):
    """b put <gap> m in front of a, each turned to the other's figure"""
    S = __import__('scenarios')
    f = a.ask(S.FWD_Q, 'W210F', 6)
    if f:
        x, y, z, dx, dy = (float(v) for v in f.split()); nn = (dx * dx + dy * dy) ** 0.5 or 1.0
        b.teleport(x + dx / nn * gap, y + dy / nn * gap)
    time.sleep(3.0)
    fa, fb = fig_of(a), fig_of(b)
    import scen217
    if fb: b.lua(S.FACE_TO % fb[0]); b.lua(scen217.AIM_AT % fb[0])        # the view too, at the figure's chest: c22's frames showed both
    if fa: a.lua(S.FACE_TO % fa[0]); a.lua(scen217.AIM_AT % fa[0])        # cameras looking at the ground (a swing follows the view)
    time.sleep(1.0)
    return fa, fb


def pair_frames(r, label):
    """both screens at one moment, nobody moved, no vitals touched (the frame helper of the other scenes rests both Henrys first)"""
    import scen217
    res = {}
    th = [threading.Thread(target=lambda c=c, k=k: res.__setitem__(k, scen217.shot(r, c, '%s-%s' % (label, k)))) for c, k in ((r.a, 'host'), (r.b, 'joiner'))]
    for t_ in th: t_.start()
    for t_ in th: t_.join(timeout=40)
    return res


def duel_swinger(att, dfn, sw, stop, tag, blocks, gap=None):
    """the winner's blows until <stop>: the left button on his own window (lock-on once); the first <blocks> of them are met by the
    loser's held block (the right button on his window, pressed right after the click and held 1.3 s). Each blow's and block's ticks are kept."""
    S = __import__('scenarios')
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    ga = gd = None
    try:
        ga = game_input.Game(tag + '-att'); ga.pids = {S.rec_of(att)['pid']}
        gd = game_input.Game(tag + '-def'); gd.pids = {S.rec_of(dfn)['pid']}
        if S.put_front(att):
            time.sleep(0.4)
            try: ga.tap('tab', 80)
            except game_input.NotFocused: pass
        n = 0
        while not stop.is_set():
            pa, pd = att.pos(), dfn.pos()
            g = gap or DUEL_GAP
            if pa and pd and ((pa[0] - pd[0]) ** 2 + (pa[1] - pd[1]) ** 2) ** 0.5 > g + 0.3:
                face_pair(att, dfn, g); sw['put_back'] = sw.get('put_back', 0) + 1
                if stop.is_set(): break
            if not S.put_front(att): sw['refused'] += 1; stop.wait(1.0); continue
            time.sleep(0.3)
            try:
                t = tick(); ga.click('left', 90); sw['sent'] += 1; sw['clicks'].append(t)
            except game_input.NotFocused:
                sw['refused'] += 1
                try: ga.release_all()
                except game_input.NotFocused: pass
                continue
            if n < blocks and fast_front(dfn):                                  # at once: the block must be up before the blow lands
                try:
                    t0 = tick(); gd.click('right', 1300); sw['blocks'].append((t0, tick()))
                except game_input.NotFocused:
                    try: gd.release_all()
                    except game_input.NotFocused: pass
                stop.wait(0.9)
            else: stop.wait(1.9)
            n += 1
    except BaseException as ex:
        sw['err'] = '%s: %s' % (type(ex).__name__, ex)
    finally:
        for g in (ga, gd):
            try:
                if g: g.release_all()
            except BaseException: pass


def blows_of(att_rows, def_rows, blocks):
    """one row per blow number: the defender's verdict and how it was applied, the verdict the attacker was told, and whether the
    defender's block was held when the claim arrived (arrival = the judge's line less its judge_ms)"""
    ins, outs = {}, {}
    for t, ms in def_rows:
        m = re.match(r'blow n=(\d+) dir=in verdict=(\S+) hp=(\S+) st=(\S+) how=(\S+) claim=(\S+) judge_ms=(\d+)', t)
        if m: ins[int(m.group(1))] = {'verdict': m.group(2), 'hp': m.group(3), 'how': m.group(5), 'claim': m.group(6), 'arrived': ms - int(m.group(7))}
    sent = {}
    for t, ms in att_rows:
        m = re.match(r'blow n=(\d+) dir=out claim=(\S+) ', t)
        if m and ' -- sent' in t: sent[int(m.group(1))] = ms
        m = re.match(r'blow n=(\d+) dir=out verdict=(\S+) hp=(\S+) st=(\S+) how=(\S+) claim=(\S+) wait_ms=(-?\d+)', t)
        if m: outs[int(m.group(1))] = {'verdict': m.group(2), 'hp': m.group(3), 'how': m.group(5), 'wait_ms': int(m.group(7))}
    rows = []
    for n in sorted(set(ins) | set(sent) | set(outs)):
        i, o = ins.get(n), outs.get(n)
        held = None
        if i: held = any(b0 + 150 <= i['arrived'] <= b1 for b0, b1 in blocks)
        rows.append({'n': n, 'def': i and i['verdict'], 'att': o and o['verdict'], 'how': i and i['how'], 'hp': i and i['hp'], 'claim': i and i['claim'],
                     'same': bool(i and o and i['verdict'] == o['verdict'] and i['hp'] == o['hp']), 'block_held': held,
                     'claim_to_arrival_ms': (i['arrived'] - sent[n]) if i and n in sent else None, 'verdict_wait_ms': o and o['wait_ms']})
    return rows


# WO-229 Phase 4: the player's own combat state after a duel (the field: a "pursuit" notice and the fight mark stayed)
AFTER_Q = ('local s = player and player.soul; local m, d = "?", "?"; if s then pcall(function() m = tostring(s:IsInCombatMode()) end); '
           'pcall(function() d = tostring(s:IsInCombatDanger()) end) end; local w = "?"; pcall(function() w = tostring(player.human:IsWeaponDrawn()) end); '
           'System.LogAlways(string.format("[W229A] mode=%s danger=%s drawn=%s", m, d, w))')


def one_duel(r, label, winner, weapon, challenger, mode='knockout', blocks=DUEL_BLOCKS, secs=DUEL_S, frames=(), stage=True, npc=None, late_draw=False):
    """One duel from the challenge to both players as before. mode: knockout (the winner strikes until the loser goes down), yield (the
    loser yields after a few blows), apart (the loser is taken 36 m off), npc (an NPC of the host's world is set on the joiner's figure),
    hold (nothing: the scene's caller ends it). Returns the row of everything read."""
    import scen222
    S = __import__('scenarios')
    att, dfn = (r.a, r.b) if winner == 'host' else (r.b, r.a)
    ask, ans = (r.a, r.b) if challenger == 'host' else (r.b, r.a)
    row = {'label': label, 'want_winner': winner, 'weapon': weapon, 'challenger': challenger, 'mode': mode}
    for c in (r.a, r.b): c.stop_keep()
    if stage: row['figures'] = face_pair(att, dfn, DUEL_GAPS.get(weapon, DUEL_GAP))
    # late_draw: weapons stay away until the duel runs (a drawn weapon in front of a guard is the game's own offence: c62)
    for c in (r.a, r.b): c.lua(scen222.DRAW if weapon == 'sword' and not late_draw else 'pcall(function() if player.human:IsWeaponDrawn() then player.human:HolsterWeapon() end end)')
    time.sleep(3.0)
    att.lua(SET_ME % (100.0, 100.0)); dfn.lua(SET_ME % (DUEL_HP.get(weapon, 35.0) if mode in ('knockout', 'yield') else 80.0, 100.0))
    time.sleep(1.5)
    before = {'host': vit(r.a), 'joiner': vit(r.b)}
    row['before'] = before
    ma, mb = r.a.mark(), r.b.mark()
    mk = {r.a: ma, r.b: mb}
    row['people_before'] = r.a.ask(NPCS_Q, 'W226N', 5)
    # the challenge, the prompt, the answer
    t_ask = tick()
    ask.lua('KCD2MP_W226DuelAsk("bench")')
    asked = ans.wait('a', mk[ans]['a'], r'W226-PDUEL asked id=(\d+) by=(\d+)( refused=\S+)?', 10)
    if not asked or asked.group(3):
        row['fail'] = 'no challenge reached the partner' if not asked else 'refused: ' + asked.group(3).strip()
        row['ask_rows'] = [t for t, _ in duel_rows(ask, mk[ask]['a'])][-4:]
        return row
    row['id'] = int(asked.group(1))
    if 'prompt' in frames: row['frame_prompt'] = pair_frames(r, '%s-prompt' % label)
    t_yes = tick()
    ans.lua('KCD2MP_W226DuelYesNo(true)')
    st = {}
    for c, k in ((r.a, 'host'), (r.b, 'joiner')):
        m = c.wait('a', mk[c]['a'], r'W226-PDUEL start id=%d .*after_yes_ms=(-?\d+) native="([^"]*)" t_ms=(\d+)' % row['id'], 10)
        st[k] = {'after_yes_ms': int(m.group(1)), 'native': m.group(2), 't_ms': int(m.group(3))} if m else None
    yes_ms = None
    for t, ms in duel_rows(ans, mk[ans]['a']):
        if t.startswith('answer id=%d yes' % row['id']): yes_ms = ms
    row['start'] = st
    row['yes_sent_tick'] = t_yes; row['yes_agent_ms'] = yes_ms
    if not st['host'] or not st['joiner']:
        row['fail'] = 'the duel did not start on both'
        row['rows'] = {'host': [t for t, _ in duel_rows(r.a, ma['a'])][-6:], 'joiner': [t for t, _ in duel_rows(r.b, mb['a'])][-6:]}
        return row
    row['start_after_yes_ms'] = max(st['host']['t_ms'], st['joiner']['t_ms']) - (yes_ms or t_yes)
    if late_draw and weapon == 'sword':
        for c in (r.a, r.b): c.lua(scen222.DRAW)
        time.sleep(3.0)
    row['start_after_bench_yes_ms'] = max(st['host']['t_ms'], st['joiner']['t_ms']) - t_yes
    # the fight
    sw = {'sent': 0, 'refused': 0, 'clicks': [], 'blocks': [], 'err': None, 'put_back': 0}
    stop = threading.Event(); th = None
    if mode in ('knockout', 'yield'):
        th = threading.Thread(target=duel_swinger, args=(att, dfn, sw, stop, 'w226-duel-' + label, blocks if mode == 'knockout' else 0, DUEL_GAPS.get(weapon, DUEL_GAP)), daemon=True); th.start()
    t0 = time.time(); end = None; fighting_max = 0; did = False; last_people = 0; knock_frame = None
    while time.time() - t0 < secs:
        if mode == 'hold': break                                       # WO-232: the caller's fighters start at once (this wait took 2 s of the duel)
        end = r.a.wait('a', ma['a'], r'W226-PDUEL end id=%d .*reason=(\S+) loser=(\S+) outcome=(\S+)' % row['id'], 2)
        if end: break
        el = time.time() - t0
        if el - last_people > 6:
            last_people = el
            p = _kv(r.a.ask(NPCS_Q, 'W226N', 4))
            try: fighting_max = max(fighting_max, int(p.get('fighting', 0)))
            except ValueError: pass
        if did: continue
        if mode == 'yield' and (sw['sent'] >= 3 or el > 14): dfn.lua('KCD2MP_W226DuelYield()'); did = True
        elif mode == 'apart' and el > 5:
            p = dfn.pos()
            if p: dfn.teleport(p[0] + 36.0, p[1]); did = True
        elif mode == 'npc' and el > 5 and npc:
            r.a.lua('pcall(System.ExecuteCommand, "wh_ai_ResumeNPC %s")' % npc); r.a.lua(S.ATTACK % (npc, S.FIGURE)); did = True
            for c in (r.a, r.b): c.keep_up()
        elif mode == 'hold': break
    if mode == 'hold':
        row['swings'] = sw
        return row
    stop.set()                                                               # at once: c24 d00 swung on through the frames, 15 s
    if end and end.group(1) == 'knockout' and 'knockout' in frames:
        knock_frame = pair_frames(r, '%s-knockout' % label)
        time.sleep(1.5); row['frame_knockout_later'] = pair_frames(r, '%s-knockout-later' % label)   # the loser lying (c22: the first is the instant of the blow)
    stop.set()
    if th: th.join(timeout=12)
    row['swings'] = {k: v for k, v in sw.items() if k not in ('clicks',)}
    row['ran_s'] = round(time.time() - t0, 1)
    if knock_frame: row['frame_knockout'] = knock_frame
    if not end:
        row['fail'] = 'no end in %d s' % secs
        r.a.lua('KCD2MP_W226DuelYield()'); time.sleep(8)      # the bench's own way out, never counted as a result
    ends = {}
    for c, k in ((r.a, 'host'), (r.b, 'joiner')):
        m = c.wait('a', mk[c]['a'], r'W226-PDUEL end id=%d .*reason=(\S+) loser=(\S+) outcome=(\S+) ran_ms=(\d+) (.*) native="([^"]*)"' % row['id'], 8)
        ends[k] = {'reason': m.group(1), 'loser': m.group(2), 'outcome': m.group(3), 'ran_ms': int(m.group(4)), 'blows': m.group(5), 'native': m.group(6)} if m else None
    row['end'] = ends
    if mode == 'npc' and npc:
        r.a.lua(S.STOP % (npc, int(time.time()) % 100000)); r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % npc)
    if mode == 'apart': face_pair(att, dfn)
    # both as before: the loser up again, health and stamina back
    after = None; t1 = time.time()
    while time.time() - t1 < 40:
        time.sleep(2.0)
        after = {'host': vit(r.a), 'joiner': vit(r.b)}
        if all(after[k] and before[k] and not after[k]['down'] and abs(after[k]['hp'] - before[k]['hp']) <= 2.0 and after[k]['phase'] == 'idle' for k in ('host', 'joiner')): break
    row['after'] = after; row['back_s'] = round(time.time() - t1, 1)
    if os.environ.get('KCDMP_RIG_W226_AFTER_FRAMES') == '1':   # WO-229 Phase 4: what each screen shows once the duel is over
        time.sleep(3.0)
        row['frame_after'] = pair_frames(r, '%s-after' % label)
        row['combat_after'] = {k: c.ask(AFTER_Q, 'W229A', 6) for c, k in ((r.a, 'host'), (r.b, 'joiner'))}
    for c in (r.a, r.b): c.stop_keep()
    row['health_as_before'] = bool(after) and all(after[k] and before[k] and abs(after[k]['hp'] - before[k]['hp']) <= 2.0 for k in ('host', 'joiner'))
    row['stamina_back'] = bool(after) and all(after[k] and before[k] and after[k]['st'] >= before[k]['st'] - 10.0 for k in ('host', 'joiner'))
    # the blows, one row each
    ar, dr = duel_rows(att, mk[att]['a']), duel_rows(dfn, mk[dfn]['a'])
    bl = blows_of(ar, dr, sw['blocks'])
    row['blows'] = bl
    judged = [b for b in bl if b['def']]
    row['blow_counts'] = {'claims_out': sum(1 for t, _ in ar if ' dir=out claim=' in t and ' -- sent' in t), 'judged': len(judged),
                          'same_both': sum(1 for b in judged if b['same']), 'by_engine': sum(1 for b in judged if (b['how'] or '').startswith('engine')),
                          'by_claim': sum(1 for b in judged if (b['how'] or '').startswith('claim')), 'dropped': sum(1 for b in judged if (b['how'] or '').startswith('dropped')),
                          'block_held': sum(1 for b in judged if b['block_held']),
                          'block_held_blocked': sum(1 for b in judged if b['block_held'] and b['def'] in ('blocked', 'pb', 'parried')),
                          'verdicts': {v: sum(1 for b in judged if b['def'] == v) for v in sorted(set(b['def'] for b in judged))}}
    # the damage, from the defender's native log: one engine measure a blow judged by the engine, one applied claim a blow judged by claim
    dn = dfn.lines(dfn.nlog, mk[dfn]['n'])
    row['native'] = {'def_replays': sum(1 for l in dn if 'WO165-REPLAY seq=' in l), 'def_replay_dmg': sum(1 for l in dn if 'WO165-REPLAY-DMG seq=' in l and 'hp -' in l),
                     'def_claims_applied': sum(1 for l in dn if 'WO121-HITS friendly-fire hit on the player' in l),
                     'respawn': {k: [l.strip()[-150:] for l in c.lines(c.nlog, mk[c]['n']) if 'MP-RESPAWN classify' in l or 'MP-RESPAWN downed' in l or 'MP-RESPAWN restore' in l][-5:]
                                 for c, k in ((r.a, 'host'), (r.b, 'joiner'))}}
    row['deaths'] = sum(1 for c in (r.a, r.b) for l in c.lines(c.nlog, mk[c]['n']) if 'MP-RESPAWN downed kind=death' in l) + sum(1 for k in ('host', 'joiner') if after and after[k] and after[k]['dead'])
    crime = lambda c, m: [l.strip()[:200] for l in (c.lines(c.alog, m['a']) + c.lines(c.klog, m['k'])) if CRIME_RE.search(l) and not CRIME_NOT.search(l)]
    row['crime_lines'] = (crime(r.a, ma) + crime(r.b, mb))[-8:]
    row['wanted'] = bool(after) and any(after[k] and after[k]['wanted'] for k in ('host', 'joiner'))
    row['npc_fighting_max'] = fighting_max
    row['people_after'] = r.a.ask(NPCS_Q, 'W226N', 5)
    row['real_fight_lines'] = [t[:160] for t, _ in duel_rows(r.a, ma['a']) if 'a real fight' in t][:3]
    row['watch'] = [t[:200] for c in (r.a, r.b) for l in c.lines(c.klog, mk[c]['k']) for t in [l.strip()] if 'W226-PDUEL watch' in t][-4:]
    return row


def duel_quiet_place(r):
    q = r.a.ask(QUIET_Q, 'W226Q', 8)
    if q and q != 'none':
        x, y = float(q.split()[0]), float(q.split()[1])
        r.a.teleport(x, y); time.sleep(5); r.b.teleport(x + 1.5, y); time.sleep(8)
    return q


def duel_verdict(rows, n):
    """the order's bars over the knockout duels"""
    ko = [x for x in rows if x['mode'] == 'knockout']
    ended = [x for x in ko if x.get('end') and x['end'].get('host') and x['end'].get('joiner')]
    want = {'host': 'joiner', 'joiner': 'host'}
    def loser_role(x):   # the loser's ghost number as each side wrote it; the same on both = the same winner
        h, j = x['end']['host'], x['end']['joiner']
        return h['loser'] if h['loser'] == j['loser'] and h['reason'] == j['reason'] == 'knockout' else None
    blows = [b for x in ko for b in x.get('blows', []) if b['def']]
    held = [b for b in blows if b['block_held']]
    v = {'duels': len(ko), 'started_3s': sum(1 for x in ko if x.get('start_after_yes_ms') is not None and 0 <= x['start_after_yes_ms'] <= 3000),
         'same_winner': sum(1 for x in ended if loser_role(x) is not None),
         'blows': len(blows), 'blows_same_verdict': sum(1 for b in blows if b['same']),
         'claims_out': sum(x.get('blow_counts', {}).get('claims_out', 0) for x in ko),
         'damage_measures': sum(x.get('native', {}).get('def_replays', 0) + x.get('native', {}).get('def_claims_applied', 0) for x in ko),
         'blocks_held': len(held), 'blocks_counted': sum(1 for b in held if b['def'] in ('blocked', 'pb', 'parried')),
         'deaths': sum(x.get('deaths', 0) for x in rows), 'crime_lines': sum(len(x.get('crime_lines', [])) for x in rows),
         'wanted': sum(1 for x in rows if x.get('wanted')), 'npc_fighting_max': max([x.get('npc_fighting_max', 0) for x in rows] or [0]),
         'health_as_before': sum(1 for x in ko if x.get('health_as_before')), 'fails': [(x['label'], x['fail']) for x in rows if x.get('fail')]}
    v['pass'] = (len(ko) >= n and v['started_3s'] == len(ko) and v['same_winner'] == len(ko) and v['deaths'] == 0 and v['crime_lines'] == 0
                 and v['health_as_before'] == len(ko) and (not blows or v['blows_same_verdict'] >= 0.98 * len(blows))
                 and (not held or v['blocks_counted'] >= 0.95 * len(held)))
    return v


def duels(r, n=DUEL_N):
    def fn():
        S = __import__('scenarios')
        rows = []
        out = {'place': duel_quiet_place(r)}
        out['status'] = {'host': r.a.ask('System.LogAlways("[W226S] " .. tostring(KCD2MP_W226DuelStatus and KCD2MP_W226DuelStatus() or "no function"))', 'W226S', 4)}
        # the challenge on the partner's figure (the game's own interaction): both idle and facing -- what the figure offers each player
        figs = face_pair(r.a, r.b, DUEL_GAP); time.sleep(2.0)
        out['line'] = {'host': figs[0] and r.a.ask(LOOT_OFFER % figs[0][0], 'W226L', 6), 'joiner': figs[1] and r.b.ask(LOOT_OFFER % figs[1][0], 'W226L', 6)}
        if DUEL_FRAMES: out['line']['frames'] = pair_frames(r, 'line')
        rig.say('  the figure offers:', out['line'])
        half = (n + 1) // 2
        for k in range(n):
            winner = 'host' if k < half else 'joiner'                            # the host's wins first: then his armour comes off
            weapon = 'sword' if k % 2 == 0 else 'fist'
            challenger = 'host' if (k // 2) % 2 == 0 else 'joiner'
            if k == half:
                out['host_stripped'] = r.a.ask(STRIP, 'W226U', 10); time.sleep(4)
                rig.say('  the host\'s worn things off (bench staging):', out['host_stripped'])
            frames = ('prompt', 'knockout') if DUEL_FRAMES and k in (0, half) else ()
            row = one_duel(r, 'd%02d' % k, winner, weapon, challenger, 'knockout', frames=frames)
            rows.append(row)
            rig.note('w226-duel', **{a: b for a, b in row.items() if a not in ('blows',)})
            rig.say('  duel', k, winner, weapon, 'by', challenger, '->', row.get('fail') or (row.get('end') or {}).get('host'), row.get('blow_counts'),
                    'start_ms', row.get('start_after_yes_ms'), 'hp', row.get('health_as_before'))
            if row.get('fail') and k >= 2 and all(x.get('fail') for x in rows): break     # nothing starts at all: no point in twenty of them
        for ex in DUEL_EXTRAS:
            row = None
            if ex in ('yield-host', 'yield-joiner'):
                loser = ex.split('-')[1]
                row = one_duel(r, ex, 'joiner' if loser == 'host' else 'host', 'sword', loser, 'yield')
                e = row.get('end') or {}
                row['ok'] = bool(e.get('host') and e.get('joiner') and e['host']['reason'] == e['joiner']['reason'] == 'yield' and e['host']['loser'] == e['joiner']['loser'] != 'none')
            elif ex == 'apart':
                row = one_duel(r, ex, 'host', 'sword', 'host', 'apart')
                e = row.get('end') or {}
                row['ok'] = bool(e.get('host') and e.get('joiner') and e['host']['reason'] == e['joiner']['reason'] == 'apart' and e['host']['loser'] == e['joiner']['loser'] == 'none')
            elif ex == 'npc':
                t1 = r.a.ask(S.FIND_BANDIT1, 'W210B', 6)
                if t1 and t1 != 'none':
                    bandit, bx, by, bz = t1.split()
                    r.a.ask(MATES_HOLD % (bandit, bandit, bandit), 'W226P', 6)
                    r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % bandit)
                    r.a.teleport(float(bx) + 14.0, float(by)); time.sleep(5); r.b.teleport(float(bx) + 14.0, float(by) + 1.5); time.sleep(8)
                    row = one_duel(r, ex, 'host', 'sword', 'joiner', 'npc', npc=bandit, secs=90)
                    e = row.get('end') or {}
                    row['ok'] = bool(e.get('host') and e.get('joiner') and e['host']['reason'] == e['joiner']['reason'] == 'fight' and e['host']['loser'] == e['joiner']['loser'] == 'none')
                    for c in (r.a, r.b): c.stop_keep()
                else: row = {'label': ex, 'mode': 'npc', 'fail': 'no bandit found'}
            elif ex == 'ffoff':                                                 # "works whatever the friendly-fire setting is"
                r.a.lua('KCD2MP_Wo121SetFriendlyFire("off")'); time.sleep(6)
                row = one_duel(r, ex, 'joiner', 'sword', 'joiner', 'knockout')     # the joiner wins: the host's things are off by now (c53: his fists, 7 blows, no end in 150 s)
                r.a.lua('KCD2MP_Wo121SetFriendlyFire("on")'); time.sleep(4)
                e = row.get('end') or {}
                bc = row.get('blow_counts') or {}
                row['ok'] = bool(e.get('host') and e.get('joiner') and e['host']['reason'] == e['joiner']['reason'] == 'knockout' and bc.get('judged', 0) > 0
                                 and bc.get('judged') == bc.get('same_both') and row.get('health_as_before') and row.get('deaths', 0) == 0)
            elif ex == 'town':
                if not out.get('host_stripped'):                              # c63: the armoured host took no health from three sword blows
                    out['host_stripped'] = r.a.ask(STRIP, 'W226U', 10); time.sleep(4)
                # public ground with guards about: beside a town guard (c53 stood in the inn's yard: the joiner's trespass rows)
                # (c57 took the first guard of the whole map, 1.5 km off: the figures were not there yet. The nearest one within 200 m.)
                g = r.a.ask(GUARD_NEAR, 'W226G', 6)
                who = os.environ.get('KCDMP_RIG_W226_TOWN_AT') or (g.split()[0] if g and g != 'none' else '')
                t = r.a.ask(S.FIND_INN % (who or os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2')), 'W207I', 6)
                if t and t != 'none':
                    p = t.split(); cx, cy = float(p[1]), float(p[2])
                    # c62: 3 m from the guard with the bench save's drawn weapon -> the guard's arrest call and his attack before the
                    # duel began. Weapons away first, 6 m from him, and drawn only when the duel runs.
                    for c in (r.a, r.b): c.lua('pcall(function() if player.human:IsWeaponDrawn() then player.human:HolsterWeapon() end end)')
                    time.sleep(4)
                    dx = float(os.environ.get('KCDMP_RIG_W226_TOWN_GUARD_DX', '6')) if who else float(os.environ.get('KCDMP_RIG_W226_TOWN_DX', '-20'))
                    r.a.teleport(cx + dx, cy + 3.0); time.sleep(5); r.b.teleport(cx + dx, cy + 1.7); time.sleep(10)
                row = one_duel(r, ex, 'joiner', 'sword', 'joiner', 'knockout', frames=('knockout',) if DUEL_FRAMES else (), late_draw=True)
                row['place'] = t; row['guards'] = g
                e = row.get('end') or {}
                row['ok'] = bool(e.get('host') and e['host']['reason'] == 'knockout' and not row.get('crime_lines') and not row.get('wanted')
                                 and row.get('npc_fighting_max', 0) == 0 and row.get('deaths', 0) == 0)
            elif ex == 'reload':
                n0 = r.a.mark()['k']; mb = r.b.mark()
                r.a.lua('Game.SaveGameViaResting()')
                s = None
                for _ in range(40):
                    time.sleep(2)
                    for l in r.a.lines(r.a.klog, n0):
                        m = re.search(r"SaveGame: '%USER%/saves/(playline\d+)/([^']+)\.whs' done", l)
                        if m: s = m
                    if s: break
                row = {'label': ex, 'mode': 'reload', 'save': s and s.group(2)}
                if s:
                    try: r.a.cmd('wh_sys_LoadGame %s %s' % (s.group(1).replace('playline', ''), s.group(2)))
                    except Exception as e_: rig.note('load-send', copy='A', note=str(e_))
                    g = r.a.wait('k', n0, r'^Gameplay started', 240)
                    time.sleep(100)        # c53: 45 s -- the joiner's own load was still being worked off, the bench's "yes" came 25 s late
                    row['loaded'] = bool(g)
                    row['after'] = {'host': vit(r.a), 'joiner': vit(r.b)}
                    row['duel_lines_after_load'] = [t[:160] for c in (r.a, r.b) for t, _ in duel_rows(c, 0)][-4:]
                    a = row['after']
                    row['ok'] = bool(g and a['host'] and a['joiner'] and a['host']['phase'] == a['joiner']['phase'] == 'idle'
                                     and not a['host']['dead'] and not a['joiner']['dead'] and not a['host']['down'] and not a['joiner']['down'])
                    # and a duel can be had again after the load
                    face_pair(r.a, r.b)
                    again = one_duel(r, 'after-reload', 'host', 'sword', 'host', 'yield')
                    row['duel_after_reload'] = {k_: again.get(k_) for k_ in ('fail', 'end', 'health_as_before', 'start_after_yes_ms')}
                else: row['fail'] = 'the host did not save'
            if row is not None:
                rows.append(row)
                rig.note('w226-duel-extra', **{a: b for a, b in row.items() if a not in ('blows',)})
                rig.say('  duel extra', ex, '->', row.get('fail') or row.get('ok'), (row.get('end') or {}).get('host'))
        v = duel_verdict(rows, n)
        v['extras'] = {x['label']: (x.get('ok'), x.get('fail')) for x in rows if x['mode'] != 'knockout' or x['label'] == 'town'}
        rig.say('  duels', v)
        return v['pass'], 'bars met' if v['pass'] else 'bars not met', {'verdict': v, 'place': out, 'duels': rows}
    return fn


def duel_link(r):
    """one duel held open (no blows) until the relay cuts the joiner's link (the run's fault plan: a cut at t:+240 s for 30 s). Pass:
    both sides end it with nobody the loser, both as before."""
    def fn():
        duel_quiet_place(r)
        row = one_duel(r, 'link', 'host', 'sword', 'host', 'hold')
        if row.get('fail'): return False, row['fail'], row
        mb, ma = r.b.mark(), r.a.mark()
        cut = r.b.wait('a', 0, r'WO211-LINK hold: the link|MP-CONN fail', 420)
        ends = {}
        for c, k in ((r.a, 'host'), (r.b, 'joiner')):
            m = c.wait('a', 0, r'W226-PDUEL end id=%d .*reason=(\S+) loser=(\S+) outcome=(\S+)' % row['id'], 60)
            ends[k] = {'reason': m.group(1), 'loser': m.group(2), 'outcome': m.group(3)} if m else None
        time.sleep(60)
        row.update({'cut': bool(cut), 'end': ends, 'after': {'host': vit(r.a), 'joiner': vit(r.b)},
                    'rows': {'host': [t[:170] for t, _ in duel_rows(r.a, ma['a'])][-6:], 'joiner': [t[:170] for t, _ in duel_rows(r.b, mb['a'])][-6:]}})
        a, b = row['after'], row['before']
        ok = (bool(cut) and all(ends[k] and ends[k]['loser'] == 'none' for k in ends) and all(a[k] and b[k] and abs(a[k]['hp'] - b[k]['hp']) <= 2.0 and a[k]['phase'] == 'idle' for k in ('host', 'joiner')))
        return ok, 'called off on both, nobody lost' if ok else 'not called off cleanly', row
    return fn


# ---------------------------------------------------------------- Phase 3: the moves between the two players in a duel (measures)
# One duel a side held open (both topped up before every exchange; send-only keys to the bench's own windows):
#   chain    the attacker's three clicks 0.7 s apart, four rounds: every swing a claim, judged, the same on both screens?
#   perfect  the defender's short block (180 ms) pressed <lead> ms after the attacker's click, each lead PB_REPS times, and his own
#            click 260 ms after it (the riposte): which leads the defender's game calls a perfect block; is his riposte judged?
#   clinch   the attacker locks on and walks into the defender (the game's clinch starts by itself when two fighters in guard meet):
#            which bodies each game shows in a clinch (the DLL's W224-STATE lines), a clinch move, apart again
MOVES = [x for x in os.environ.get('KCDMP_RIG_W226_MOVES', 'chain,far,perfect,clinch').split(',') if x]
MOVES_FAR = float(os.environ.get('KCDMP_RIG_W226_MOVES_FAR', '1.6'))
MOVES_PB_GAP = float(os.environ.get('KCDMP_RIG_W226_MOVES_PB_GAP', '1.6'))
PB_LEADS = [int(x) for x in os.environ.get('KCDMP_RIG_W226_PB_LEADS', '500,700,900,1000,1100,1300').split(',') if x]
PB_REPS = int(os.environ.get('KCDMP_RIG_W226_PB_REPS', '3'))
CLINCH_N = int(os.environ.get('KCDMP_RIG_W226_CLINCH_N', '6'))
MOVES_WHO = [x for x in os.environ.get('KCDMP_RIG_W226_MOVES_WHO', 'host,joiner').split(',') if x]
CLINCH_RE = re.compile(r'W224-STATE (\S+) (in a clinch: master=(\d) guard_type=(-?\d+) opponent=(\S+)|out of the clinch after (\d+) ms)')
REACT_TOKENS = ('AvatarHit', 'WO165-REPLAY seq=', 'WO178-REACT', 'W222-FLINCH', 'WO222-FLINCH', 'flinch')


def moves_side(r, who):
    import scen222
    S = __import__('scenarios')
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    att, dfn = (r.a, r.b) if who == 'host' else (r.b, r.a)
    row = one_duel(r, 'moves-' + who, who, 'sword', who, mode='hold')
    out = {'id': row.get('id'), 'start_after_yes_ms': row.get('start_after_yes_ms'), 'before': row.get('before')}
    if row.get('fail'): out['fail'] = row['fail']; return out
    ga = game_input.Game('w226-moves-%s-att' % who); ga.pids = {S.rec_of(att)['pid']}
    gd = game_input.Game('w226-moves-%s-def' % who); gd.pids = {S.rec_of(dfn)['pid']}
    gap = DUEL_GAPS.get('sword', DUEL_GAP)

    def ready(g=None):
        g = g or gap
        for c in (att, dfn): c.lua(SET_ME % (100.0, 100.0))
        pa, pd = att.pos(), dfn.pos()
        if pa and pd and abs(((pa[0] - pd[0]) ** 2 + (pa[1] - pd[1]) ** 2) ** 0.5 - g) > 0.3: face_pair(att, dfn, g)
        v = vit(att)
        return bool(v) and v['phase'] == 'running'

    def blows(c_att, c_def, m_att, m_def):
        return [{k: b[k] for k in ('n', 'def', 'att', 'same', 'how', 'hp')} for b in blows_of(duel_rows(c_att, m_att['a']), duel_rows(c_def, m_def['a']), [])]

    def exchange(clicks=1, click_gap=0.7, block=None, riposte=False, g=None):
        """the attacker's click(s); block = (lead_ms, hold_ms) of the defender's right button after the first click"""
        e = {'clicks': 0}
        if not ready(g): e['err'] = 'the duel is not running'; return e
        pa, pd = att.pos(), dfn.pos()
        e['gap'] = round(((pa[0] - pd[0]) ** 2 + (pa[1] - pd[1]) ** 2) ** 0.5, 2) if pa and pd else None
        ma, mb = att.mark(), dfn.mark()
        if not S.put_front(att): e['err'] = 'the attacker\'s window is not in front'; return e
        time.sleep(0.3)
        try:
            t0 = tick(); ga.click('left', 90); e['clicks'] = 1
            if block:
                lead, hold = block
                if fast_front(dfn):
                    w = lead / 1000.0 - (tick() - t0) / 1000.0
                    if w > 0: time.sleep(w)
                    tb = tick(); gd.click('right', hold); e['block_ms'] = [tb - t0, tick() - t0]
                    if riposte:
                        time.sleep(0.26); e['riposte_ms'] = tick() - t0; gd.click('left', 90)
                else: e['err'] = 'the defender\'s window did not come to the front'
            else:
                for _ in range(clicks - 1):
                    time.sleep(click_gap); ga.click('left', 90); e['clicks'] += 1
        except game_input.NotFocused:
            e['err'] = 'not focused'
            for g in (ga, gd):
                try: g.release_all()
                except game_input.NotFocused: pass
        time.sleep(3.4)                                                         # the last verdict's way back
        e['blows'] = blows(att, dfn, ma, mb)
        if riposte: e['riposte_blows'] = blows(dfn, att, mb, ma)
        e['react'] = {k: {tok: sum(1 for l in c.lines(c.nlog, m['n']) if tok in l) for tok in REACT_TOKENS}
                      for c, m, k in ((att, ma, 'attacker'), (dfn, mb, 'defender'))}
        e['swing_lines'] = [l.strip()[-170:] for l in att.lines(att.nlog, ma['n']) if 'W222-SWING' in l][-3:]
        e['op5'] = [l.strip()[l.find('op 5 ->') + 8:][:210] for l in dfn.lines(dfn.nlog, mb['n']) if 'W226-PDUEL op 5' in l][-3:]
        e['clinch_lines'] = {k: sum(1 for l in c.lines(c.nlog, m['n']) if 'W224-STATE' in l and ' in a clinch' in l) for c, m, k in ((att, ma, 'attacker'), (dfn, mb, 'defender'))}
        e['hits_fwd'] = sum(1 for l in att.lines(att.nlog, ma['n']) if 'WO121-HITS player hit on avatar' in l)
        return e

    try:
        if 'chain' in MOVES:
            out['chain'] = [exchange(clicks=3) for _ in range(4)]
            c = out['chain']
            out['chain_sum'] = {'clicks': sum(x['clicks'] for x in c), 'judged': sum(len([b for b in x.get('blows', []) if b['def']]) for x in c),
                                'same_both': sum(len([b for b in x.get('blows', []) if b['same']]) for x in c),
                                'clinches_attacker_game': sum(x.get('clinch_lines', {}).get('attacker', 0) for x in c),
                                'hits_forwarded': sum(x.get('hits_fwd', 0) for x in c)}
            rig.say('  moves', who, 'chain', out['chain_sum'])
        if 'far' in MOVES:      # out of the clinch's reach: do a sword's swings land from there?
            out['far'] = [exchange(clicks=2, g=MOVES_FAR) for _ in range(4)]
            c = out['far']
            out['far_sum'] = {'gap': MOVES_FAR, 'clicks': sum(x['clicks'] for x in c), 'judged': sum(len([b for b in x.get('blows', []) if b['def']]) for x in c),
                              'same_both': sum(len([b for b in x.get('blows', []) if b['same']]) for x in c),
                              'clinches_attacker_game': sum(x.get('clinch_lines', {}).get('attacker', 0) for x in c)}
            rig.say('  moves', who, 'far', out['far_sum'])
        if 'perfect' in MOVES:
            out['perfect'] = []
            for lead in PB_LEADS:
                for k in range(PB_REPS):
                    e = exchange(block=(lead, 180), riposte=(k > 0), g=MOVES_PB_GAP); e['lead'] = lead
                    out['perfect'].append(e)
            # the control: a block held from early on is an ordinary block
            out['held'] = [exchange(block=(250, 1400), g=MOVES_PB_GAP) for _ in range(3)]
            out['held_sum'] = {}
            for e in out['held']:
                for b in e.get('blows', []):
                    if b['def']: out['held_sum'][b['def']] = out['held_sum'].get(b['def'], 0) + 1
            rig.say('  moves', who, 'held', out['held_sum'])
            by = {}
            for e in out['perfect']:
                v = [b['def'] for b in e.get('blows', []) if b['def']]
                d = by.setdefault(e['lead'], {'n': 0, 'verdicts': {}, 'same_both': 0, 'ripostes_judged': 0, 'block_ms': []})
                d['n'] += 1
                for x in v: d['verdicts'][x] = d['verdicts'].get(x, 0) + 1
                d['same_both'] += sum(1 for b in e.get('blows', []) if b['same'])
                d['ripostes_judged'] += sum(1 for b in e.get('riposte_blows', []) if b['def'])
                if e.get('block_ms'): d['block_ms'].append(e['block_ms'][0])
            out['perfect_sum'] = by
            rig.say('  moves', who, 'perfect', by)
        if 'clinch' in MOVES:
            out['clinch'] = []
            for c in (att, dfn): c.lua(scen222.DRAW)
            time.sleep(2.0)
            for k in range(CLINCH_N):
                e = {}
                if not ready(): e['err'] = 'the duel is not running'; out['clinch'].append(e); break
                face_pair(att, dfn, 2.2)
                ma, mb = att.mark(), dfn.mark()
                if not S.put_front(att): e['err'] = 'not in front'; out['clinch'].append(e); continue
                try:
                    if k % 3 == 0: ga.tap('tab', 80)
                    ga.tap('w', 1300)
                    time.sleep(0.9)
                    if k < 2: e['frame'] = pair_frames(r, 'moves-%s-clinch-%d' % (who, k + 1))
                    ga.click('left', 90)
                    time.sleep(1.2)
                    ga.tap('s', 900)
                except game_input.NotFocused:
                    e['err'] = 'not focused'
                    try: ga.release_all()
                    except game_input.NotFocused: pass
                time.sleep(2.5)
                for c, m, key in ((att, ma, 'attacker_game'), (dfn, mb, 'defender_game')):
                    ls = c.lines(c.nlog, m['n'])
                    e[key] = [mm.group(0)[10:110] for l in ls for mm in [CLINCH_RE.search(l)] if mm]
                    e[key + '_n'] = {tok: sum(1 for l in ls if tok in l) for tok in ('W224-SSG', 'W224-CLINCH start', 'W224-CLINCH')}
                    e[key + '_last'] = [l.strip()[-230:] for l in ls if 'W224-SSG' in l or 'W224-CLINCH' in l][-2:]
                e['blows'] = blows(att, dfn, ma, mb)
                out['clinch'].append(e)
            cl = out['clinch']
            out['clinch_sum'] = {'rounds': len(cl), 'attacker_game_showed_one': sum(1 for e in cl if any(' in a clinch' in x for x in e.get('attacker_game', []))),
                                 'defender_game_showed_one': sum(1 for e in cl if any(' in a clinch' in x for x in e.get('defender_game', []))),
                                 'both': sum(1 for e in cl if any(' in a clinch' in x for x in e.get('attacker_game', [])) and any(' in a clinch' in x for x in e.get('defender_game', [])))}
            rig.say('  moves', who, 'clinch', out['clinch_sum'])
    finally:
        for g in (ga, gd):
            try: g.release_all()
            except BaseException: pass
    # the bench's own way out: the attacker yields
    v = vit(att)
    out['phase_at_end'] = v and v['phase']
    att.lua('KCD2MP_W226DuelYield()')
    time.sleep(10)
    out['after'] = {'host': vit(r.a), 'joiner': vit(r.b)}
    out['deaths'] = sum(1 for k in ('host', 'joiner') if out['after'][k] and out['after'][k]['dead'])
    out['opponent_lines'] = [t[:150] for t, _ in duel_rows(att, 0) if t.startswith('opponent id=%s' % out['id'])][-3:]
    return out


def moves(r):
    def fn():
        out = {'quiet': duel_quiet_place(r)}
        for who in MOVES_WHO:
            out[who] = moves_side(r, who)
            time.sleep(6)
        ok = all(not out[w].get('fail') for w in MOVES_WHO)
        return ok, 'measured' if ok else 'a duel did not start', out
    return fn


# ---------------------------------------------------------------- Phase 4 (measures only, nothing ships): the game's own dice table
# One staged game on the HOST at a real table (the game's own script calls only): Minigame.StartDice with a tavern NPC as the opponent
# (the control) and with the partner's FIGURE as the opponent; what both screens show; what the game's own dice binds do while the
# opponent's turn is held (the next throw fixed, a die held); how it ends. Lines: [W226DI] the table, [W226DS] the start,
# [W226DT] the state, [W226DB] the binds.
DICE_FIND = ('local p = player:GetWorldPos(); local n, best, bd = 0, nil, 1e9; '
             'for _, e in pairs(System.GetEntitiesByClass("DiceInteractor") or {}) do n = n + 1; local q = e:GetWorldPos(); '
             'local d = math.sqrt((q.x - p.x) ^ 2 + (q.y - p.y) ^ 2 + (q.z - p.z) ^ 2); if d < bd then best, bd = e, d end end; '
             'local s = "none n=" .. n; if best then local q = best:GetWorldPos(); local ln, lc = "-", "-"; '
             'pcall(function() local l = best:GetLink(0); ln = string.gsub(l:GetName(), " ", "_"); lc = tostring(l.class) end); '
             's = string.format("name=%s n=%d d=%.1f x=%.2f y=%.2f z=%.2f avail=%s table=%s tclass=%s", best:GetName(), n, bd, q.x, q.y, q.z, '
             'tostring(best.diceAvailable), ln, lc) end; System.LogAlways("[W226DI] " .. s)')
DICE_NPC = ('local p = player:GetWorldPos(); local best, bd = nil, 1e9; for _, e in ipairs(System.GetEntitiesInSphere(p, 14) or {}) do '
            'local nm = e.GetName and e:GetName() or ""; if (e.class == "NPC" or e.class == "NPC_Female") and e.soul and e.actor and not e.actor:IsDead() '
            'and not nm:find("kcd2mp_", 1, true) then local q = e:GetWorldPos(); local d = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; '
            'if d < bd then best, bd = e, d end end end; System.LogAlways("[W226DN] " .. (best and (best:GetName() .. " " .. string.format("%.1f", math.sqrt(bd))) or "none -1"))')
DICE_START = ('local di = System.GetEntityByName("%s"); local opp = System.GetEntityByName("%s"); local s = "no-entity"; '
              'if di and opp then local link = nil; pcall(function() link = di:GetLink(0) end); local can = "?"; '
              'pcall(function() can = tostring(Minigame.CanUseMinigame(player.id)) end); '
              'local ok, res = pcall(function() return Minigame.StartDice((link or di).id, player.id, opp.id%s) end); '
              's = string.format("can=%%s called=%%s result=%%s opp_class=%%s table_is_link=%%s", can, tostring(ok), string.gsub(tostring(res), " ", "_"), tostring(opp.class), tostring(link ~= nil)) end; '
              'System.LogAlways("[W226DS] " .. s)')
# is this player in the minigame (the mod's own word from the DLL's player row), what the camera and the HUD say
DICE_STATE = ('local mg, dlg, cam = "?", "?", "?"; pcall(function() mg = tostring(KCD2MP.w137 ~= nil and KCD2MP.w137.mgOn) end); '
              'pcall(function() dlg = tostring(player.human:IsInDialog()) end); '
              'pcall(function() local q = player:GetWorldPos(); cam = string.format("%.1f,%.1f,%.1f", q.x, q.y, q.z) end); '
              'local dice = 0; pcall(function() dice = #(System.GetEntitiesByClass("DiceMinigameDie") or {}) end); '
              'local cups = 0; pcall(function() cups = #(System.GetEntitiesByClass("DiceMinigameCup") or {}) end); '
              'System.LogAlways(string.format("[W226DT] minigame=%s dialog=%s pos=%s die_entities=%d cup_entities=%d", mg, dlg, cam, dice, cups))')
# the game's own binds: the opponent's next throw fixed, the score set (the quest's own call), each reported as called or refused
DICE_BINDS = ('local out = {}; local function try(name, f) local ok, res = pcall(f); out[#out + 1] = name .. "=" .. tostring(ok) .. ":" .. string.gsub(tostring(res), " ", "_") end; '
              'try("override_p1", function() return Dice.OverrideNextThrow(1, {1, 1, 1, 5, 5, 5}) end); '
              'try("override_p0", function() return Dice.OverrideNextThrow(0, {1, 2, 3, 4, 5, 6}) end); '
              'try("risk", function() return Dice.SetAIRiskTaking(0.0) end); '
              'System.LogAlways("[W226DB] " .. table.concat(out, " "))')
DICE_END = ('local out = {}; local function try(name, f) local ok, res = pcall(f); out[#out + 1] = name .. "=" .. tostring(ok) .. ":" .. string.gsub(tostring(res), " ", "_") end; '
            'try("setscore", function() return Dice.SetScore(%d, %d) end); System.LogAlways("[W226DE] " .. table.concat(out, " "))')
DICE_STOP = ('local ok, res = pcall(function() return player.player:DebugStopMinigame() end); System.LogAlways("[W226DX] stop=" .. tostring(ok) .. ":" .. tostring(res))')
DICE_LOG_RE = re.compile(r'dice|Dice|minigame|Minigame')


def dice_log(c, off, n=40):
    """the game's own log lines about dice since <off> (the game log of this copy), the mod's lines left out"""
    out = []
    for l in c.lines(c.klog, off):
        if DICE_LOG_RE.search(l) and '[W226' not in l and 'KCD2MP' not in l: out.append(l.strip()[-200:])
    return out[-n:]


def dice(r, hold_s=float(os.environ.get('KCDMP_RIG_W226_DICE_S', '40'))):
    def fn():
        S = __import__('scenarios')
        out = {'games': []}
        t = r.a.ask(S.FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-innkeeper', t
        p = t.split(); x, y, z = float(p[1]), float(p[2]), float(p[3])
        r.a.teleport(x + 1.2, y, z + 0.05); time.sleep(6)
        for _ in range(6):
            r.b.teleport(x + 2.2, y + 0.8, z + 0.05); time.sleep(4)
            q = r.b.pos()
            if q and abs(q[0] - (x + 2.2)) < 3 and abs(q[1] - (y + 0.8)) < 3 and abs(q[2] - z) < 2: break
        d = _kv(r.a.ask(DICE_FIND, 'W226DI', 6)); out['table'] = d
        out['table_on_joiner'] = _kv(r.b.ask(DICE_FIND, 'W226DI', 6))
        if not d or 'name' not in d: return False, 'no dice table loaded near the tavern', out
        tx, ty, tz = float(d['x']), float(d['y']), float(d['z'])
        r.a.teleport(tx + 0.9, ty, tz + 0.05); time.sleep(3)
        r.b.teleport(tx - 0.9, ty + 0.7, tz + 0.05); time.sleep(6)
        for c in (r.a, r.b): c.lua(HOLSTER)
        out['frames_before'] = pair_frames(r, 'dice-before')
        fig = fig_of(r.a)
        npc = (r.a.ask(DICE_NPC, 'W226DN', 5) or 'none -1').split()
        out['figure'], out['npc'] = fig, npc
        r.a.cmd('wh_pl_DiceDebug 1')
        plan = [('npc', npc[0] if npc and npc[0] != 'none' else None, ''), ('figure', fig[0] if fig else None, ''),
                ('figure-options', fig[0] if fig else None, ', { BadgeType = 0, GameType = 0 }')]
        # c61: the first game (the NPC's) could not be stopped from script and stood behind the game's tutorial page, so the figure's
        # start was asked of a player already in a minigame. KCDMP_RIG_W226_DICE_FIRST=figure seats the partner's figure first.
        if os.environ.get('KCDMP_RIG_W226_DICE_FIRST') == 'figure': plan = [plan[1], plan[2], plan[0]]
        for label, opp, opts in plan:
            row = {'label': label, 'opponent': opp}
            out['games'].append(row)
            if not opp: row['skipped'] = 'nobody to seat'; continue
            if label == 'figure-options' and any(g.get('started') for g in out['games'] if g['label'] == 'figure'): row['skipped'] = 'the plain call started one'; continue
            ka, kb = r.a.mark(), r.b.mark()
            row['start'] = _kv(r.a.ask(DICE_START % (d['name'], opp, opts), 'W226DS', 10))
            time.sleep(12)
            row['state'] = {'host': _kv(r.a.ask(DICE_STATE, 'W226DT', 6)), 'joiner': _kv(r.b.ask(DICE_STATE, 'W226DT', 6))}
            row['started'] = bool(row['state']['host'] and (row['state']['host'].get('minigame') == 'true' or int(row['state']['host'].get('die_entities', 0) or 0) > 0))
            row['frames_start'] = pair_frames(r, 'dice-%s-start' % label)
            if row['started'] and os.environ.get('KCDMP_RIG_W226_DICE_ESC', '1') == '1' and not out.get('esc'):
                # the game's own tutorial page comes up over a save's first dice game: closed with its own key, once (bench window only)
                try:
                    import sys as _sys
                    _sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
                    import game_input
                    g = game_input.Game('w226-dice'); g.pids = {S.rec_of(r.a)['pid']}
                    if S.put_front(r.a):
                        time.sleep(0.5); g.tap('esc', 80); out['esc'] = 'pressed'
                        time.sleep(3.0); row['frames_after_esc'] = pair_frames(r, 'dice-%s-esc' % label)
                    else: out['esc'] = 'the host window did not come to the front'
                except Exception as e: out['esc'] = 'failed: %s' % e
            if row['started']:
                r.a.cmd('wh_pl_DiceAIPlayerTurnDelay 6')
                row['binds'] = r.a.ask(DICE_BINDS, 'W226DB', 8)
                time.sleep(hold_s)        # nobody plays the host's turn: what the table does with an idle player (wh_pl_DiceIdleTimeout)
                row['state_held'] = {'host': _kv(r.a.ask(DICE_STATE, 'W226DT', 6)), 'joiner': _kv(r.b.ask(DICE_STATE, 'W226DT', 6))}
                row['frames_held'] = pair_frames(r, 'dice-%s-held' % label)
                row['end'] = r.a.ask(DICE_END % ((0, 9999) if label == 'npc' else (9999, 0)), 'W226DE', 8)   # the NPC wins the control game, the host the other
                time.sleep(15)
                row['state_end'] = {'host': _kv(r.a.ask(DICE_STATE, 'W226DT', 6)), 'joiner': _kv(r.b.ask(DICE_STATE, 'W226DT', 6))}
                if row['state_end']['host'] and row['state_end']['host'].get('minigame') == 'true':
                    row['stop'] = r.a.ask(DICE_STOP, 'W226DX', 8); time.sleep(10)
                row['frames_end'] = pair_frames(r, 'dice-%s-end' % label)
            row['game_log_host'] = dice_log(r.a, ka['k'])
            row['game_log_joiner'] = dice_log(r.b, kb['k'], 12)
            row['mod_host'] = [l.strip()[-180:] for l in r.a.lines(r.a.alog, ka['a']) if re.search(r'minigame|WO137-TALK|W203', l)][-10:]
            row['mod_joiner'] = [l.strip()[-180:] for l in r.b.lines(r.b.alog, kb['a']) if re.search(r'minigame|WO137-TALK|W203', l)][-10:]
            time.sleep(8)
        ok = any(g.get('started') for g in out['games'])
        return ok, 'a game started' if ok else 'no game started', out
    return fn


def plans(r, name, args):
    import scen217
    import scenarios as S
    if name == 'w226dice':         # Phase 4: one staged game at the game's own dice table (measures only)
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, float(os.environ.get('KCDMP_RIG_W226_DICE_HOUR', '14.0')))), ('dice', dice(r))]
    if name == 'w226duel':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('duels', duels(r))]
    if name == 'w226duellink':     # run with a relay plan that cuts the joiner's link (the WO-211 cut plan)
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('duel-link', duel_link(r))]
    if name == 'w226pvp':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('pvp', pvp(r))]
    if name == 'w226moves':        # Phase 3: chained swings, timed blocks and ripostes, the clinch, in a duel held open
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('moves', moves(r))]
    if name == 'w226work':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, WORK_HOUR)), ('work', work(r))]
    if name == 'w226probe':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, PROBE_HOUR)), ('probe', probe(r))]
    if name == 'w226sight':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('sight', sight(r))]
    if name == 'w226kill':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('kills', kills(r))]
    if name == 'w226horse':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('horse', horse(r))]
    if name == 'w226p1':       # the field fixes' short scenes in one session: the horse, then the kills
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('horse', horse(r)), ('kills', kills(r))]
    return None


CONTINUE_ON_FAIL = ('w226kill', 'w226horse', 'w226p1', 'w226sight', 'w226probe', 'w226work', 'w226pvp', 'w226duel', 'w226duellink', 'w226dice', 'w226moves')
