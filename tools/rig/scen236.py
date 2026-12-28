# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-236's scenes (the two-copy bench, tools/rig): what its fixes must show on both games.

    w236wipe    one death alone (the joiner, then the host: that player wakes again and no save is loaded), then both dead within
                KCDMP_RIG_W236_GAP_S (3) seconds, the joiner first and, in the order KCDMP_RIG_W236_FIRST=host, the host first: the
                host's last save loads once, the joiner follows, both walk again.
    w236stall   the joiner's game stands still for KCDMP_RIG_W236_STALL_S (12) seconds in the village: afterwards the host's people
                move again on the joiner's screen (the fix) -- the numbers are the metres each body went on BOTH games.
    w236horse   a recorded horse near, far and removed: what each of the game's three lookups answers (a reading, no bar).

The twins are the build's own switches off: KCDMP_TEST_W236_OFF=both_dead and =pipe_heal; KCDMP_RIG_W236_TWIN=1 makes the run pass only
when the fix's effect is MISSING. Everything goes through the game's console or Lua. Nothing here reads input.
The verdicts are pure functions (test_scen236.py)."""

import os, re, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rig

TWIN = os.environ.get('KCDMP_RIG_W236_TWIN') == '1'
GAP_S = float(os.environ.get('KCDMP_RIG_W236_GAP_S', '3'))
FIRST = os.environ.get('KCDMP_RIG_W236_FIRST', 'joiner')
STALL_S = float(os.environ.get('KCDMP_RIG_W236_STALL_S', '12'))
HORSE = os.environ.get('KCDMP_RIG_W236_HORSE', '')

# the guard's own floor: a health of 1 is a death with its grave and its wake; a scripted 0 is ignored by the game (seen: health stays 100)
DIE = 'pcall(function() player.soul:SetState("health", 1) end)'
DOWNED = r'\[respawn\] local player DOWNED kind=death'
ME = ('local h, d = -1, "?"; pcall(function() h = player.soul:GetState("health") end); pcall(function() d = tostring(player.actor:IsDead()) end); '
      'local p = player:GetWorldPos(); System.LogAlways(string.format("[W236M] %.0f %s %.2f %.2f %.2f", h or -1, d, p.x, p.y, p.z))')
BODIES = ('local o = {}; for _, e in ipairs(System.GetEntitiesInSphere(player:GetWorldPos(), 45) or {}) do local n = e.GetName and e:GetName() or ""; '
          'if (e.class == "NPC" or e.class == "NPC_Female") and #o < 40 and not string.find(n, "kcd2mp_", 1, true) then local q = e:GetWorldPos(); '
          'o[#o + 1] = string.format("%s@%.1f,%.1f", n, q.x, q.y) end end; System.LogAlways("[W236B] " .. (#o > 0 and table.concat(o, ";") or "none"))')


# ---------------------------------------------------------------- the pure rules

def parse_me(t):
    """'<health> <dead> x y z' -> (health, dead, (x, y, z)); None when unreadable."""
    p = (t or '').split()
    if len(p) != 5: return None
    try: return float(p[0]), p[1] == 'true', tuple(float(v) for v in p[2:])
    except ValueError: return None


def alive(me): return me is not None and not me[1] and me[0] > 0


def parse_bodies(t):
    out = {}
    for e in (t or '').split(';'):
        n, _, xy = e.partition('@')
        try: x, y = (float(v) for v in xy.split(','))
        except ValueError: continue
        out[n] = (x, y)
    return out


def path_lengths(samples):
    """{name: metres gone} over the bodies' samples in time order; a body counts from its second sample on."""
    last, out = {}, {}
    for s in samples:
        for n, (x, y) in s.items():
            if n in last: out[n] = out.get(n, 0.0) + ((x - last[n][0]) ** 2 + (y - last[n][1]) ** 2) ** 0.5
            last[n] = (x, y)
    return out


def stall_verdict(host, joiner, walked_m=5.0, share=0.3, need=3):
    """The people who walked on the host's game: how many moved on the joiner's too. -> (ok or None, row). None: nobody walked, no verdict."""
    walkers = [n for n, m in host.items() if m >= walked_m and n in joiner]
    if len(walkers) < need: return None, {'walkers': len(walkers)}
    moved = [n for n in walkers if joiner[n] >= share * host[n]]
    return len(moved) >= 0.7 * len(walkers), {'walkers': len(walkers), 'moved': len(moved), 'still': [n for n in walkers if n not in moved][:8]}


def wipe_verdict(noted, loads, followed, host_ok, joiner_ok, apart_m):
    """Both dead: exactly one load, the joiner back in the host's world, both alive and beside each other."""
    if not noted: return False, 'never-noted'
    if loads != 1: return False, 'loads-%d' % loads
    if not followed: return False, 'joiner-never-followed'
    if not host_ok or not joiner_ok: return False, 'not-both-alive'
    if apart_m is None or apart_m > 40: return False, 'apart'
    return True, 'ok'


# ---------------------------------------------------------------- the scenes

def count(c, off, rx): return sum(1 for l in c.lines(c.alog, off) if re.search(rx, l))


def wait_alive(c, secs):
    t0 = time.time()
    while time.time() - t0 < secs:
        me = parse_me(c.ask(ME, 'W236M', 4))
        if alive(me): return me
        time.sleep(3)
    return None


def one_death(r, who):
    def fn():
        c = r.b if who == 'joiner' else r.a
        m, mc = r.a.mark(), c.mark()
        c.stop_keep(); c.lua(DIE)
        time.sleep(4)
        if not count(c, mc['a'], DOWNED): return False, 'not-staged', {'who': who}
        c.wait('a', mc['a'], r'\[respawn\] local player back up', 60); time.sleep(12)   # his health is full again while he still lies there
        me = wait_alive(c, 120)
        loads = count(r.a, m['a'], r'W236-WIPE (loading|both players)')
        return bool(me) and loads == 0, 'ok' if me and not loads else ('loaded-for-one' if loads else 'never-woke'), {'who': who, 'woke': me, 'wipe_lines': loads}
    return fn


def both_dead(r, first=FIRST, gap=GAP_S):
    def fn():
        import scenarios as S
        m, mb = r.a.mark(), r.b.mark()
        x, y = (r.b, r.a) if first == 'joiner' else (r.a, r.b)
        x.stop_keep(); y.stop_keep()
        t0 = time.time(); x.lua(DIE); time.sleep(max(0, gap - (time.time() - t0))); y.lua(DIE)   # acknowledged: a lost call killed nobody
        for c, k in ((r.a, m), (r.b, mb)):
            if not c.wait('a', k['a'], DOWNED, 10): return False, 'not-staged', {'who': c.id, 'first': first, 'gap_s': gap}
        noted = r.a.wait('a', m['a'], r'W236-WIPE both players are dead', 20)
        loaded = r.a.wait('a', m['a'], r'W236-WIPE loading (\S+)', 180) if noted else None
        followed = None
        if loaded:
            j = S.s_join(r, 300)
            r.b.wait('a', mb['a'], r'MP-JOIN joiner: join 0x', 180)   # the joiner's new join, after the host's load
            ok, why, det = j(); followed = ok
        a, b = wait_alive(r.a, 90), wait_alive(r.b, 90)
        apart = None if not (a and b) else sum((p - q) ** 2 for p, q in zip(a[2], b[2])) ** 0.5
        time.sleep(30)   # a second load, or a late "beside the host" into the new world, would come now
        loads = count(r.a, m['a'], r'W236-WIPE loading ')
        ok, why = wipe_verdict(bool(noted), loads, bool(followed), bool(a), bool(b), apart)
        row = {'first': first, 'gap_s': gap, 'save': loaded.group(1) if loaded else None, 'loads': loads, 'followed': followed, 'apart_m': apart, 'why': why}
        return (not ok if TWIN else ok), ('twin-' if TWIN else '') + why, row
    return fn


def stall(r, secs=STALL_S, fault=None, twin=TWIN):
    """fault None: the joiner's game stands still; 'long' / 'drop': the field's cause itself (a message too long for the DLL; the
    connection cut), which a stall alone does not bring (seen: 12 s, nothing lost). A pass needs the fault's own line."""
    def fn():
        import scenarios as S
        t = r.a.ask(S.FIND_INN % os.environ.get('KCDMP_RIG_W236_AT', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-place', t
        px, py, pz = (float(v) for v in t.split()[1:4])
        r.a.teleport(px + 2, py + 1, pz + 0.05); r.b.teleport(px + 8, py + 6)   # among people, the joiner a few steps off
        time.sleep(40)   # the copies bind
        mb = r.b.mark()
        # os.clock runs inside a call (GetCurrAsyncTime does not): the joiner's main thread, and the pipe behind it, stand still
        if fault:
            r.b.lua('KCD2MP_EmitEvent("w236_fault", "%s")' % fault)
            if not r.b.wait('a', mb['a'], r'W236-FAULT %s: ' % fault, 15): return False, 'not-staged', {'fault': fault}
            time.sleep(15)
        else:
            r.b.lua_nowait('local t = os.clock() + %f; while os.clock() < t do end' % secs)
            time.sleep(secs + 15)
        ha, jo = [], []
        for _ in range(12):
            ha.append(parse_bodies(r.a.ask(BODIES, 'W236B', 4))); jo.append(parse_bodies(r.b.ask(BODIES, 'W236B', 4)))
            time.sleep(4)
        ok, row = stall_verdict(path_lengths(ha), path_lengths(jo))
        heals = count(r.b, mb['a'], r'W236-PIPE ')
        row.update(stall_s=None if fault else secs, fault=fault, near=t, heals=heals, fault_line=(r.b.lines(r.b.alog, mb['a']) and [l.strip()[-120:] for l in r.b.lines(r.b.alog, mb['a']) if 'W236-FAULT' in l][-1:]),
                   skipped=sum(1 for l in r.b.lines(r.b.nlog, mb['n']) if 'is too long: skipped' in l), dropped=sum(1 for l in r.b.lines(r.b.nlog, mb['n']) if 'dropping the connection' in l))
        if ok is None: return False, 'nobody-walked', row
        if not twin and fault == 'long' and not (row['skipped'] and not row['dropped'] and not heals): return False, 'not-skipped', row
        if not twin and fault == 'drop' and not heals: return False, 'never-healed', row
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'people-stand-still'), row
    return fn


HORSE_Q = ('local n = "%s"; local e = System.GetEntityByName(n); local w, u, s = "?", "?", "?"; if e then pcall(function() w = tostring(e.this.id); W236H = e.this.id end) end; '
           'if W236H then pcall(function() u = tostring(XGenAIModule.GetEntityByWUID(W236H) ~= nil) end) end; pcall(function() s = tostring(#(System.GetEntitiesByClass("Horse") or {})) end); '
           'System.LogAlways("[W236H] name=" .. tostring(e ~= nil) .. " wuid=" .. w .. " by_wuid=" .. u .. " horses=" .. s)')


def horse(r):
    def fn():
        n = HORSE or r.a.ask('local b, d = "none", 1e9; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesByClass("Horse") or {}) do local q = e:GetWorldPos(); '
                             'local k = (q.x-p.x)^2 + (q.y-p.y)^2; if k < d then b, d = e:GetName(), k end end; System.LogAlways("[W236N] " .. b)', 'W236N', 6)
        if not n or n == 'none': return False, 'no-horse', n
        here, row = r.a.pos(), {'horse': n}
        row['near'] = r.a.ask(HORSE_Q % n, 'W236H', 6)
        for m in (300, 900):
            r.a.teleport(here[0] + m, here[1]); time.sleep(12)
            row['far_%d' % m] = r.a.ask(HORSE_Q % n, 'W236H', 6)
        r.a.teleport(*here); time.sleep(12)
        row['back'] = r.a.ask(HORSE_Q % n, 'W236H', 6)
        r.a.lua('local e = System.GetEntityByName("%s"); if e then System.RemoveEntity(e.id) end' % n); time.sleep(5)   # the throwaway world only
        row['removed'] = r.a.ask(HORSE_Q % n, 'W236H', 6)
        return True, 'ok', row
    return fn


# ---------------------------------------------------------------- loot nobody answers for

# the host's own grant, asked in the name of a player who is not there: he never answers, which is what a dropped link looks like. The body is
# the nearest person's; [W236L] <before> <after the grant>, then [W236L2] <now> of that class in the body
LOOT_TAKE = ('local e = System.GetEntityByName("%s"); local n0, n1, id, cls = 0, 0, nil, nil; '
             'local function n(c) local k = 0; for _, i in ipairs(e.inventory:GetInventoryTable() or {}) do local it = ItemManager.GetItem(i); if it and tostring(it.class) == c then k = k + (it.amount or 1) end end; return k end; '
             'for _, i in ipairs(e.inventory:GetInventoryTable() or {}) do local it = ItemManager.GetItem(i); if it and it.class then id = W217.L.key(i); cls = tostring(it.class) break end end; '
             'if cls then n0 = n(cls); KCD2MP_W217HostTakeReq(99, "%s", e:GetName(), id, cls, 1); n1 = n(cls) end; W236LN = n; System.LogAlways("[W236L] " .. n0 .. " " .. n1 .. " " .. tostring(cls))')
LOOT_NOW = 'local e = System.GetEntityByName("%s"); System.LogAlways("[W236L2] " .. tostring(W236LN and W236LN("%s")))'


def loot_back(r, npc=None, twin=TWIN):
    def fn():
        who = npc or os.environ.get('KCDMP_RIG_W236_AT', 'ttkc_woman_2')
        t = r.a.ask(LOOT_TAKE % (who, 'b%d' % (time.time() % 100000)), 'W236L', 8)
        if not t: return False, 'no-body', who
        n0, n1, cls = t.split()
        if int(n1) >= int(n0): return False, 'not-taken', t
        seen = []
        for s in (15, 25):   # still out at 15 s, back at 40 s (the mod's 30)
            time.sleep(s); seen.append(int(r.a.ask(LOOT_NOW % (who, cls), 'W236L2', 6) or -1))
        ok = seen[0] == int(n1) and seen[1] == int(n0)
        row = {'before': int(n0), 'taken': int(n1), 'at_15s': seen[0], 'at_40s': seen[1]}
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'item-lost'), row
    return fn


# ---------------------------------------------------------------- the joiner's arrest

def arrest(r, twin=TWIN):
    """The arrest step the field's joiner sent (12-17), from the joiner's agent through the same checks as a real one: it stays in his game and
    the host's punishment quest never starts. The twin (both switches off): the host runs it, his arrest scene and its black come up."""
    def fn():
        ma, mb = r.a.mark(), r.b.mark()
        r.b.lua('KCD2MP_EmitEvent("w236_fault", "arrest")')
        if not r.b.wait('a', mb['a'], r'W236-FAULT arrest: ', 15): return False, 'not-staged', None
        time.sleep(30)
        ran = [l.strip()[-200:] for l in r.a.lines(r.a.alog, ma['a']) if 'MP-W200 host: replay' in l and 'nextnextgenpunishment' in l]
        lines = [l.strip()[-170:] for l in r.a.lines(r.a.nlog, ma['n']) + r.a.lines(r.a.klog, ma['k']) if 'second_arrest' in l.lower()]
        row = {'kept': count(r.b, mb['a'], r'W236-CRIME joiner:'), 'host_ran': ran[:3], 'host_arrest_lines': len(lines), 'first': lines[:3], 'host': r.a.ask(ME, 'W236M', 5)}
        ok = not ran and not lines
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'runs-on-the-host'), row
    return fn


# ---------------------------------------------------------------- the host talks, the joiner listens and stands far off

NPC_AT = ('local e = System.GetEntityByName("%s"); if e then local q = e:GetWorldPos(); System.LogAlways(string.format("[W236T] %%.2f %%.2f %%.2f", q.x, q.y, q.z)) '
          'else System.LogAlways("[W236T] none") end')


def _xyz(t):
    try: return tuple(float(v) for v in t.split()[:3])
    except (AttributeError, ValueError): return None


def talk_far(r, away=112.0, twin=TWIN, npc=None):
    """The host starts a talk, the joiner (beside him) listens, then stands <away> m off, the field's 112. The mod brings him back beside
    the host within 20 s and he listens on; the speaker stands in one place on his screen."""
    def fn():
        import scenarios as S, keys
        S_, L = r.a, r.b
        who = npc or os.environ.get('KCDMP_RIG_W236_AT', 'ttkc_woman_2')
        t = S_.ask(S.TALKABLE % who, 'W207T', 5)
        if not t or t == 'none': return False, 'no-npc', who
        name, x, y, z = t.split()
        S_.teleport(float(x) + 1.3, float(y)); L.teleport(float(x) + 2.6, float(y) + 1.0); time.sleep(6)
        ms, ml = S_.mark(), L.mark()
        S_.lua('local e = System.GetEntityByName("%s"); if e then local f = BasicAIActions and BasicAIActions.OnTalk or e.OnTalk; f(e, player, 0) end' % name)
        m = S_.wait('k', ms['k'], S.OWN_TALK, 25)
        if not m: return False, 'no-talk', name
        cid, joined, t0 = m.group(1), False, time.time()
        while time.time() - t0 < 60 and not joined:
            joined = L.ask(S.JOIN_OFFER % cid, 'W207J', 4) == 'listening'
            if not joined: time.sleep(1)
        row = {'npc': name, 'cid': cid, 'listening': joined}
        if joined:
            h = S_.pos(); L.teleport(h[0] + away, h[1])
            dist, spk = [], []
            t1 = time.time()
            while time.time() - t1 < 30:
                p, q = L.pos(), S_.pos()
                if p and q: dist.append((round(time.time() - t1, 1), round(((p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2) ** 0.5, 1)))
                u, v = _xyz(S_.ask(NPC_AT % name, 'W236T', 3)), _xyz(L.ask(NPC_AT % name, 'W236T', 3))
                if u and v: spk.append(round(((u[0] - v[0]) ** 2 + (u[1] - v[1]) ** 2) ** 0.5, 2))
            row.update(dist=dist, speaker_off=spk, still=L.ask(S.JOIN_OFFER % cid, 'W207J', 4), lines=[l.strip()[-150:] for l in L.lines(L.alog, ml['a']) if 'W236-PLACE' in l][:6])
        k, rx = keys.Keys(S.rec_of(S_), 'wo236-talk'), r'\[ID: %s\] Dialog (ending|interrupted)' % cid
        for i in range(20):   # to the talk's end: the last row (the goodbye), confirm
            if S_.wait('k', ms['k'], rx, 0.1): break
            if i % 2 == 0: k.press('up')
            k.press('confirm'); time.sleep(2)
        row['ended'] = bool(S_.wait('k', ms['k'], rx, 1))
        if not joined: return False, 'never-listened', row
        if not row['dist'] or max(d for _, d in row['dist']) < 60: return False, 'not-staged', row
        ok = row['dist'][-1][1] <= 15
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'left-far-off'), row
    return fn


def tugs(off, step=0.3):
    """How many times a figure is moved by more than <step> m from one sample to the next."""
    return sum(1 for a, b in zip(off, off[1:]) if abs(a - b) > step)


def speaker(r, twin=TWIN, npc=None, push=1.2, secs=25):
    """The host talks, the joiner listens; the speaker's figure is pushed <push> m aside on the joiner's screen. It is brought to the host NPC's
    place and stands there; the field's was pulled between two rules once a second for the whole talk."""
    def fn():
        import scenarios as S, keys
        S_, L = r.a, r.b
        who = npc or os.environ.get('KCDMP_RIG_W236_AT', 'ttkc_woman_2')
        t = S_.ask(S.TALKABLE % who, 'W207T', 5)
        if not t or t == 'none': return False, 'no-npc', who
        name, x, y, z = t.split()
        S_.teleport(float(x) + 1.3, float(y)); L.teleport(float(x) + 2.6, float(y) + 1.0); time.sleep(6)
        ms = S_.mark()
        S_.lua('local e = System.GetEntityByName("%s"); if e then local f = BasicAIActions and BasicAIActions.OnTalk or e.OnTalk; f(e, player, 0) end' % name)
        m = S_.wait('k', ms['k'], S.OWN_TALK, 25)
        if not m: return False, 'no-talk', name
        cid, joined, t0 = m.group(1), False, time.time()
        while time.time() - t0 < 60 and not joined:
            joined = L.ask(S.JOIN_OFFER % cid, 'W207J', 4) == 'listening'
            if not joined: time.sleep(1)
        time.sleep(3)
        L.lua('local e = System.GetEntityByName("%s"); if e then local p = e:GetWorldPos(); e:SetWorldPos({ x = p.x + %f, y = p.y, z = p.z }) end' % (name, push))
        off, t1 = [], time.time()
        while time.time() - t1 < secs:
            u, v = _xyz(S_.ask(NPC_AT % name, 'W236T', 3)), _xyz(L.ask(NPC_AT % name, 'W236T', 3))
            if u and v: off.append(round(((u[0] - v[0]) ** 2 + (u[1] - v[1]) ** 2) ** 0.5, 2))
        k, rx = keys.Keys(S.rec_of(S_), 'wo236-talk'), r'\[ID: %s\] Dialog (ending|interrupted)' % cid
        for i in range(20):
            if S_.wait('k', ms['k'], rx, 0.1): break
            if i % 2 == 0: k.press('up')
            k.press('confirm'); time.sleep(2)
        row = {'npc': name, 'listening': joined, 'off': off, 'tugs': tugs(off)}
        if not joined or not off or max(off[:4]) < 0.5: return False, 'not-staged', row
        ok = row['tugs'] <= 2 and off[-1] <= 0.8
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'pulled-about'), row
    return fn


# ---------------------------------------------------------------- a scene of the host's that nobody ends

SCENE = os.environ.get('KCDMP_RIG_W236_SCENE', 'Barbora.trosecko.svatba.hibernovana_cast.prichod_strazi.cutscenehandler1 svatba_guardsArrival')


def scene_end(r, twin=TWIN, scene=SCENE):
    """The host's game plays a scene that waits for its quest's end signal, outside that quest's step, so the signal never comes (agents
    with KCDMP_TEST_W228=1). Its content over, the mod ends it 20 s later and the host has his game back; the twin sits in it."""
    path, name = scene.split()

    def view():
        m = r.a.mark(); r.a.lua('KCD2MP_EmitEvent("w228_test", "scene")')
        x = r.a.wait('a', m['a'], r'W228-TEST scene (.*)', 8)
        return x.group(1).strip()[:200] if x else None

    def fn():
        m = r.a.mark()
        r.a.lua('KCD2MP_EmitEvent("w228_test", "enqueue %s %s")' % (path, name))
        q = r.a.wait('a', m['a'], r'W228-TEST enqueue .*', 20)
        row = {'enqueue': q.group(0)[-160:] if q else None, 'views': []}
        t0, closed = time.time(), None
        while time.time() - t0 < 300 and not closed:
            row['views'].append((round(time.time() - t0), view()))
            closed = r.a.wait('a', m['a'], r"W228-CLOSE .*%s.*" % re.escape(name), 10)
            v = row['views'][-1][1] or ''
            if len(row['views']) > 6 and 'active=1' not in v and not closed: break
        time.sleep(5)
        row.update(closed=closed.group(0)[:220] if closed else None, after=view(), secs=round(time.time() - t0))
        played = any(v and 'active=1' in v for _, v in row['views'])
        row['views'] = row['views'][:3] + row['views'][-3:]
        if not played: return False, 'not-staged', row
        # the quest may go on to its next scene at once: only the same scene still up, or the old guard's give-up, is a scene that never ended
        ok = bool(closed) and 'gave up' not in row['closed'] and row['after'] is not None and 'name=svatba_guardsArrival ' not in row['after']
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'host-sits-in-the-scene'), row
    return fn


# ---------------------------------------------------------------- a rider who does not stay up

RIDE = ('local h, hd, q = nil, 1e9, nil; local e = System.GetEntityByName("%s"); if e then q = e:GetWorldPos(); for _, x in ipairs(System.GetEntitiesByClass("Horse") or {}) do local p = x:GetWorldPos(); if not x:GetName():find("[^%%w_]") then '   # a shared horse: a plain name
        'local k = (p.x-q.x)^2 + (p.y-q.y)^2; if k < hd then h, hd = x, k end end end end; '
        'if h then h:SetWorldPos({ x = q.x + 1.5, y = q.y, z = q.z + 0.1 }); W236RH = h; Script.SetTimer(1500, function() pcall(function() e.human:ForceMount(h.id) end) end) end; '
        'System.LogAlways("[W236R] " .. (h and h:GetName() or "none"))')
SITS = ('local e = System.GetEntityByName("%s"); local s = "gone"; if e then local ok, v = pcall(function() return e.human:IsMounted() end); s = ok and tostring(v) or "?" end; '
        'System.LogAlways("[W236S] " .. s)')


def rider(r, npc=None, twin=TWIN):
    """One of the host's people is put on a horse; he sits on the joiner's screen too. There he is taken off it by hand (the field's mount
    that did not hold): the mod puts him up again within a few seconds; the twin leaves him standing."""
    def fn():
        who = npc or os.environ.get('KCDMP_RIG_W236_RIDER', 'ttkc_drozd')
        at = _xyz(r.a.ask(NPC_AT % who, 'W236T', 5))
        if not at: return False, 'no-npc', who
        r.a.teleport(at[0] + 4, at[1]); r.b.teleport(at[0] + 14, at[1] + 6); time.sleep(12)   # his copy is within the mod's 80 m
        r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % who); time.sleep(3)   # his own brain gets him down again after 4 s, and his copy rightly with him
        row = {'npc': who, 'horse': r.a.ask(RIDE % who, 'W236R', 8)}
        if row['horse'] in (None, 'none'): return False, 'no-horse', row
        def until(c, want, secs):
            t0 = time.time()
            while time.time() - t0 < secs:
                if c.ask(SITS % who, 'W236S', 4) == want: return round(time.time() - t0, 1)
                time.sleep(0.5)
            return None
        row['host_sits_s'] = until(r.a, 'true', 15); row['joiner_sits_s'] = until(r.b, 'true', 30)
        if row['host_sits_s'] is None or row['joiner_sits_s'] is None: return False, 'not-staged', row
        time.sleep(5); m = r.b.mark()
        r.b.lua('local e = System.GetEntityByName("%s"); if e then e.human:ForceDismount() end' % who)
        row['off_s'] = until(r.b, 'false', 8)
        if row['off_s'] is None: return False, 'not-staged', row
        row['up_again_s'] = until(r.b, 'true', 20)
        row['host_still'] = r.a.ask(SITS % who, 'W236S', 4)
        row['lines'] = [l.strip()[-140:] for l in r.b.lines(r.b.klog, m['k']) if 'W236-RIDER' in l][:4]
        ok = row['up_again_s'] is not None
        if row['host_still'] != 'true': return False, 'not-staged-host-got-down', row   # the copy follows the host: nothing to put up again
        r.a.lua('local e = System.GetEntityByName("%s"); if e then e.human:ForceDismount() end' % who); time.sleep(8)
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'stays-on-foot'), row
    return fn


# ---------------------------------------------------------------- a man lifted right after he was choked

UNCONSCIOUS = 'f8d60fe4-e2c1-420a-946a-213e1cd09264'   # the game's own buff (60 s)
BODY = ('local e = System.GetEntityByName("%s"); local s = "gone"; if e then local ko, hid = false, false; pcall(function() ko = e.actor:IsUnconscious() == true end); '
        'pcall(function() hid = e:IsHidden() == true end); s = tostring(ko) .. " " .. tostring(hid) end; System.LogAlways("[W236B] " .. s)')


def carry(r, npc=None, twin=TWIN):
    """The host chokes a man (the game's own unconscious buff), stands beside him and lifts him two seconds later. On the joiner's screen the
    host's figure carries him within a few seconds and he is never hidden; the twin refuses the lift and hides him."""
    def fn():
        who = npc or os.environ.get('KCDMP_RIG_W236_CARRY', 'ttkc_man_2')
        at = _xyz(r.a.ask(NPC_AT % who, 'W236T', 5))
        if not at: return False, 'no-npc', who
        r.b.teleport(at[0] + 12, at[1] + 4); r.a.teleport(at[0] + 3, at[1]); time.sleep(8)
        at = _xyz(r.a.ask(NPC_AT % who, 'W236T', 5)) or at
        r.a.teleport(at[0] + 0.8, at[1]); time.sleep(1)
        ma, mb = r.a.mark(), r.b.mark()
        r.a.lua('local e = System.GetEntityByName("%s"); if e then e.soul:AddBuff("%s") end' % (who, UNCONSCIOUS)); time.sleep(2)
        r.a.lua('KCD2MP_W148Test("grab %s")' % who); t0 = time.time()
        shown, seen = None, []
        while time.time() - t0 < 25:
            seen.append((round(time.time() - t0, 1), r.b.ask(BODY % who, 'W236B', 3)))
            if shown is None and count(r.b, mb['a'], r'MP-CARRY shown here: \d+ grab %s ok' % who): shown = round(time.time() - t0, 1)
            time.sleep(1)
        hid = sum(1 for _, s in seen if s and s.endswith(' true'))
        row = {'npc': who, 'host': r.a.ask(BODY % who, 'W236B', 4), 'shown_s': shown, 'hidden_samples': hid, 'of': len(seen), 'seen': seen[:12],
               'host_carries': [l.strip()[-120:] for l in r.a.lines(r.a.klog, ma['k']) if 'mp_carry_test grab' in l][:1],
               'refused': count(r.b, mb['a'], r'MP-CARRY shown here: \d+ grab %s refused' % who)}
        r.a.lua('KCD2MP_W148Test("put")'); time.sleep(6)
        if not row['refused'] and shown is None: return False, 'not-staged', row
        ok = shown is not None and shown <= 8 and hid == 0
        return (not ok if twin else ok), ('twin-' if twin else '') + ('ok' if ok else 'hidden-or-late'), row
    return fn


def plans(r, name, args):
    import scenarios as S
    J = ('join', S.s_join(r))
    return {
        'w236wipe': [J, ('joiner-alone', one_death(r, 'joiner')), ('host-alone', one_death(r, 'host')), ('both-dead', both_dead(r))],
        'w236both': [J, ('both-dead', both_dead(r))],
        'w236stall': [J, ('stall', stall(r))],
        'w236pipe': [J, ('long', stall(r, fault='long')), ('drop', stall(r, fault='drop'))],
        'w236horse': [J, ('horse', horse(r))],
        'w236loot': [J, ('loot-back', loot_back(r))],
        'w236arrest': [J, ('arrest', arrest(r))],
        'w236talk': [J, ('talk-far', talk_far(r))],
        'w236scene': [J, ('scene-end', scene_end(r))],
        'w236rider': [J, ('rider', rider(r))],
        'w236carry': [J, ('carry', carry(r))],
        'w236speaker': [J, ('speaker', speaker(r))],
    }.get(name)
