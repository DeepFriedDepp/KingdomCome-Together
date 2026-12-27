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
        c.stop_keep(); c.lua_nowait(DIE)
        time.sleep(4)
        if not count(c, mc['a'], DOWNED): return False, 'not-staged', {'who': who}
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
        x.lua_nowait(DIE); time.sleep(gap); y.lua_nowait(DIE)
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


def stall(r, secs=STALL_S):
    def fn():
        import scenarios as S
        t = r.a.ask(S.FIND_INN % os.environ.get('KCDMP_RIG_W236_AT', 'david'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-place', t
        px, py, pz = (float(v) for v in t.split()[1:4])
        r.a.teleport(px + 2, py + 1, pz + 0.05); r.b.teleport(px + 8, py + 6)   # among people, the joiner a few steps off
        time.sleep(40)   # the copies bind
        mb = r.b.mark()
        # os.clock runs inside a call (GetCurrAsyncTime does not): the joiner's main thread, and the pipe behind it, stand still
        r.b.lua_nowait('local t = os.clock() + %f; while os.clock() < t do end' % secs)
        time.sleep(secs + 15)
        ha, jo = [], []
        for _ in range(12):
            ha.append(parse_bodies(r.a.ask(BODIES, 'W236B', 4))); jo.append(parse_bodies(r.b.ask(BODIES, 'W236B', 4)))
            time.sleep(4)
        ok, row = stall_verdict(path_lengths(ha), path_lengths(jo))
        row.update(stall_s=secs, near=t, heals=count(r.b, mb['a'], r'W236-PIPE '))
        if ok is None: return False, 'nobody-walked', row
        return (not ok if TWIN else ok), ('twin-' if TWIN else '') + ('ok' if ok else 'people-stand-still'), row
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


def plans(r, name, args):
    import scenarios as S
    J = ('join', S.s_join(r))
    return {
        'w236wipe': [J, ('joiner-alone', one_death(r, 'joiner')), ('host-alone', one_death(r, 'host')), ('both-dead', both_dead(r))],
        'w236both': [J, ('both-dead', both_dead(r))],
        'w236stall': [J, ('stall', stall(r))],
        'w236horse': [J, ('horse', horse(r))],
    }.get(name)
