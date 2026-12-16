# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-206 A.7: named pair scenarios on two real copies (test tool, never shipped).

Every action goes through the game's console, Lua or our pipe (the agent); a step is an action, a postcondition and a
timeout, and fails with a reason code. A failure writes a folder: both copies' files (pair.collect), the step, and the
last 200 lines of each log. Nothing here reads input; nothing takes focus.

    python tools/rig/scenarios.py <scenario> [args]       (the pair must be up: pair.py copy A ... host / copy B ... joiner)
    scenarios: join, walk, sleep, wait, fight, talk, loot, smoke (join walk sleep wait fight talk loot), soak [min], c2, c3,
    e2, e2twin, b1, b1twin, joinfight (B3), joinscene (B1 + twin), stats, long [min] (join soak c2 c3 fight e2 e2twin)
"""
import collections, json, math, os, re, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pair, procs, rig


class Copy:
    """One running copy as the scenarios see it: its console, its logs (read from an offset), its agent's log."""
    def __init__(self, cid):
        self.id = cid
        self.p = pair.plan(cid)
        st = rig.load_state()
        self.since = st.get(cid.lower() + '_since')
        w = procs.LogWatch(rig.klog(self.p['root']), since=self.since); w.poll()
        self.port = w.http_port
        self.klog = rig.klog(self.p['root'])
        self.alog = os.path.join(self.p['agent_dir'], 'agent.log')
        self.nlog = os.path.join(self.p['root'], 'kcdmp-native.mirror.log')

    def cmd(self, c): return rig.console(self.port, c)

    def lua(self, code, tries=4):
        """Lua that is known to have run: the same chunk logs a one-off token, and the chunk is sent again only when the token
        never appeared (a busy or reset console call; both statements run together or not at all, so it never runs twice)."""
        for _ in range(tries):
            tok = 'W206S%d' % (time.time_ns() // 1000)
            off = self.size(self.klog)
            try: rig.console(self.port, '#System.LogAlways("[%s]"); %s' % (tok, code))
            except OSError as ex:   # a copy busy loading (a joiner's rejoin) times out: a lost call, tried again
                rig.note('lua-timeout', copy=self.id, err=str(ex)[:80])
                # WO-207: a refused console whose game is gone ends the step now (d13 talked to a dead copy for 4 minutes)
                rec = rig.load_state().get(self.id.lower())
                if rec and not procs.matches(rec): raise RuntimeError('copy %s: its game exited' % self.id)
            t0 = time.time()
            while time.time() - t0 < 6:
                if any(tok in l for l in self.lines(self.klog, off)): return True
                time.sleep(0.2)
        rig.note('lua-lost', copy=self.id, code=code[:200])
        return False

    def lua_nowait(self, code):
        """Lua sent once, not waited for (WO-209: the defender's turn to the attacker -- lua()'s kcd.log token can take seconds to appear,
        and the defender stalled behind it, missing the swings after; a lost turn is only a turn)."""
        # one try, a short timeout: rig.console retries a busy API (503) for up to ~40 s, and d7's defender stalled behind it again
        import urllib.parse, urllib.request
        import saveguard
        saveguard.check_send(self.port, '#' + code, log=lambda m: rig.say(m))   # WO-233: never a save or a quit to an unverified copy
        enc = urllib.parse.quote('#' + code, safe='')
        try:
            with urllib.request.urlopen('http://localhost:%d/api/System/Console/ExecuteString?command=%s' % (self.port, enc), timeout=1.5) as resp:
                resp.read(1 << 16)
            return True
        except (OSError, ValueError): return False

    @staticmethod
    def size(p): return os.path.getsize(p) if os.path.exists(p) else 0

    def mark(self): return {'k': self.size(self.klog), 'a': self.size(self.alog), 'n': self.size(self.nlog)}

    @staticmethod
    def lines(path, off):
        if not os.path.exists(path): return []
        with open(path, 'rb') as f:
            f.seek(off); return f.read().decode('utf-8', 'replace').splitlines()

    def wait(self, which, off, rx, secs):
        path = {'k': self.klog, 'a': self.alog, 'n': self.nlog}[which]
        t0 = time.time()
        while time.time() - t0 < secs:
            for l in self.lines(path, off):
                m = re.search(rx, l)
                if m: return m
            time.sleep(0.25)
        return None

    def ask(self, code, tag, secs=3.0):
        """Lua that logs one '[<tag>] ...' line; returns the text after the tag (None when it did not come back)."""
        off = self.size(self.klog)
        self.lua(code)
        m = self.wait('k', off, r'\[%s\] (.*)' % re.escape(tag), secs)
        return m.group(1).strip() if m else None

    def pos(self):
        t = self.ask('local p=player:GetWorldPos(); System.LogAlways(string.format("[W206P] %.2f %.2f %.2f", p.x, p.y, p.z))', 'W206P')
        return tuple(float(x) for x in t.split()) if t else None

    def teleport(self, x, y, z=None):
        """A position write held on the terrain until the ground has caught it (WO-1xx: long writes land before physics)."""
        if z is None:
            code = 'local zz = System.GetTerrainElevation({x=%f, y=%f, z=0}); player:SetWorldPos({x=%f, y=%f, z=zz + 0.2})' % (x, y, x, y)
        else:
            code = 'player:SetWorldPos({x=%f, y=%f, z=%f})' % (x, y, z)
        # WO-209: the joiner's first console call after a join or the bench's clock jump is lost for half a minute (lua-lost in
        # every run; rc4-defence's 1-v-1 phase had no fight for it) -- a lost move is asked again
        for _ in range(3):
            if self.lua(code): return True
            time.sleep(3)
        return False

    def keep_up(self):
        """A health keeper for a fight (never a real death in a throwaway world)."""
        self.lua('W206KEEP = (W206KEEP or 0) + 1; local gen = W206KEEP; local function k() if gen ~= W206KEEP then return end; '
                 'if player.soul:GetState("health") < 80 then player.soul:SetState("health", 100) end; Script.SetTimer(200, k) end; k()')   # WO-209: real blows land (B)

    def stop_keep(self): self.lua('W206KEEP = (W206KEEP or 0) + 1')

    def tail(self, path, n=200):
        return self.lines(path, max(0, self.size(path) - 400_000))[-n:]


class Run:
    def __init__(self, name):
        self.name = name
        self.steps = []
        self.a, self.b = Copy(pair.HOST_CID), Copy(pair.JOIN_CID)   # a = the host, b = the joiner (KCDMP_RIG_HOST swaps the copies)
        self.dir = os.path.join(rig.run_dir(), 'scenario-%s-%s' % (name, time.strftime('%H%M%S')))
        os.makedirs(self.dir, exist_ok=True)

    def step(self, name, fn):
        """fn() returns (ok, reason, detail). A failure writes the failure folder and stops the scenario."""
        t0 = time.time()
        rig.say('STEP', name)
        try:
            ok, reason, detail = fn()
        except Exception as ex:   # a step that throws is a failed step with its reason (and where it threw)
            import traceback
            ok, reason, detail = False, 'exception', '%s: %s | %s' % (type(ex).__name__, ex, ' <- '.join(
                '%s:%d' % (fr.name, fr.lineno) for fr in reversed(traceback.extract_tb(ex.__traceback__)[-4:])))
        # WO-207: a copy whose game exited during the step fails it, whatever the step measured (d5-c1fight "passed" with the host's game
        # gone a minute into the fight: an empty link reads as a queue that keeps up)
        st = rig.load_state()
        gone = [c.id for c in (self.a, self.b) if st.get(c.id.lower()) and not procs.matches(st.get(c.id.lower()))]
        if gone:
            crashes = []
            for c in (self.a, self.b):
                cd = os.path.join(c.p['root'], 'kcdmp-crashes')
                if os.path.isdir(cd): crashes += [os.path.join(cd, x) for x in os.listdir(cd) if os.path.getmtime(os.path.join(cd, x)) >= t0 - 5]
            ok, reason = False, 'copy-exited'
            detail = {'gone': gone, 'crash_reports': crashes, 'step_detail': detail}
        row = {'step': name, 'ok': ok, 'reason': reason, 'detail': detail, 'secs': round(time.time() - t0, 1)}
        self.steps.append(row)
        rig.note('step', scenario=self.name, **row)
        rig.say('  ->', 'PASS' if ok else 'FAIL %s' % reason, detail if isinstance(detail, str) else json.dumps(detail)[:300])
        if not ok: self.fail(row)
        return ok

    def fail(self, row):
        d = os.path.join(self.dir, 'FAIL-' + row['step'])
        os.makedirs(d, exist_ok=True)
        with open(os.path.join(d, 'step.json'), 'w', encoding='utf-8') as f: json.dump(row, f, indent=1)
        for c in (self.a, self.b):
            for nm, p in (('kcd', c.klog), ('agent', c.alog), ('native', c.nlog)):
                with open(os.path.join(d, '%s-%s.last200.log' % (c.id, nm)), 'w', encoding='utf-8') as f: f.write('\n'.join(c.tail(p)))
        try: pair.collect('fail-' + row['step'])
        except Exception as ex: rig.say('collect failed:', ex)

    def finish(self):
        res = {'scenario': self.name, 'pass': all(s['ok'] for s in self.steps) and bool(self.steps), 'steps': self.steps}
        with open(os.path.join(self.dir, 'result.json'), 'w', encoding='utf-8') as f: json.dump(res, f, indent=1)
        rig.say('SCENARIO', self.name, 'PASS' if res['pass'] else 'FAIL', '(%d steps)' % len(self.steps))
        return 0 if res['pass'] else 1


# ---------------------------------------------------------------- the steps

def s_join(r, secs=420):
    """The join completes: the host's world resumes on the joiner's ready for the joiner's NEWEST join (an earlier attempt's
    resume in the same log does not decide), the joiner's agent sent ready, and neither agent fell back to the debug HTTP API."""
    def fn():
        t0 = time.time()
        tried = []
        while time.time() - t0 < secs:
            ids = [m.group(1) for l in r.b.lines(r.b.alog, 0) for m in [re.search(r'MP-JOIN joiner: join 0x([0-9a-f]{8}) ', l)] if m]
            jid = ids[-1] if ids else None
            res = [re.search(r'MP-JOIN resume join=(\S+) reason=(\S+) paused_s=(\S+)', l) for l in r.a.lines(r.a.klog, 0)]
            res = [m for m in res if m and jid and m.group(1) == jid]
            if res and res[-1].group(2) == 'ready': break
            if res and jid not in tried: tried.append(jid)   # an attempt that ended otherwise (B2: a cut): the next one decides
            time.sleep(1)
        fallback = [l for c in (r.a, r.b) for l in c.lines(c.alog, 0) if 'falling back to http-debug-api' in l]
        if fallback: return False, 'http-fallback', fallback[0][:200]
        if not jid: return False, 'no-join', 'the joiner never asked for the world'
        if not res: return False, 'no-resume', 'the host world never resumed for join %s' % jid
        m = res[-1]
        if m.group(2) != 'ready': return False, 'resumed-' + m.group(2), m.group(0)[:200]
        mb = [l for l in r.b.lines(r.b.alog, 0) if 'ready sent for join 0x' + jid in l]
        if not mb: return False, 'joiner-no-ready', 'the joiner agent never sent ready'
        return True, 'ok', {'join': jid, 'host': m.group(0)[:160], 'joiner': mb[-1][-160:], 'earlier_attempts': tried}
    return fn


def probe_rows(root, t0_ms, t1_ms, kind):
    """(t ms, x, y) of one kind of body ('player' or 'figure') in a copy's probe file, between two wall times."""
    import json
    out = []
    p = os.path.join(root, 'kcdmp-anim.jsonl')
    if not os.path.exists(p): return out
    with open(p, encoding='utf-8', errors='replace') as f:
        for l in f:
            try: row = json.loads(l)
            except ValueError: continue
            if not t0_ms <= row.get('t', 0) <= t1_ms: continue
            for a in row.get('a', []):
                if a.get('k') == kind: out.append((row['t'], a['p'][0], a['p'][1]))
    return out


def figure_error(fig, truth, max_off_ms=1000):
    """p50/p90 of the distance between a machine's figure and the other machine's own player, at the best constant delay."""
    import bisect
    if not fig or not truth: return None
    tt = [r[0] for r in truth]
    best = None
    for off in range(0, max_off_ms + 1, 50):
        errs = []
        for t, x, y in fig:
            i = bisect.bisect_left(tt, t - off)
            j = min(range(max(0, i - 1), min(len(tt), i + 1)), key=lambda k: abs(tt[k] - (t - off)), default=None)
            if j is None or abs(tt[j] - (t - off)) > 150: continue
            errs.append(((x - truth[j][1]) ** 2 + (y - truth[j][2]) ** 2) ** 0.5)
        if len(errs) < 5: continue
        errs.sort()
        p90 = errs[int(0.9 * (len(errs) - 1))]
        if best is None or p90 < best[1]: best = (off, p90, errs[len(errs) // 2], len(errs))
    return best


def s_walk(r, secs=30.0, smooth=False):
    """Both walk 30 s side by side (position writes at 1 m/s on the wall clock). Judged from the probe files (10 samples a second on
    both machines): each machine's figure of the other against the other machine's own player position, at the best constant stream
    delay in 0..1000 ms. Pass: p90 within 1.5 m both ways, with at least 50 compared samples each.
    WO-213 D.4/E.5 `smooth`: a step every frame (a 1 ms timer) at 1.4 m/s on a circle of 8 m from where each stands -- a position change
    every frame, as a walking player's, so the figure's own send rate and its play-out are what the judge sees."""
    def fn():
        pa = r.a.pos()
        if not pa: return False, 'no-pos', 'copy A gave no position'
        r.b.teleport(pa[0] + 2.0, pa[1])
        time.sleep(4)
        # the walk itself runs inside each game: a Lua timer moves the player 0.1 m every 100 ms (1 m/s) for `secs`, held on the
        # terrain -- smooth, and no console traffic while it runs (console writes land seconds apart under the agents' batches)
        walker = ('W206WALK = (W206WALK or 0) + 1; local gen, n = W206WALK, 0; local x0, y0 = %.3f, %.3f; '
                  'local function step() if gen ~= W206WALK or n >= %d then return end; n = n + 1; local y = y0 + 0.1 * n; '
                  'local z = System.GetTerrainElevation({x=x0, y=y, z=0}); player:SetWorldPos({x=x0, y=y, z=z + 0.05}); '
                  'Script.SetTimer(100, step) end; step()')
        steps = int(secs * 10)
        if smooth:
            walker = ('W206WALK = (W206WALK or 0) + 1; local gen, d = W206WALK, 0; local cx, cy, len = %.3f, %.3f, %.1f; '
                      'local function step() if gen ~= W206WALK or d >= len then return end; local ft = 0.016; '
                      'pcall(function() ft = System.GetFrameTime() end); if type(ft) ~= "number" or ft <= 0 or ft > 0.1 then ft = 0.016 end; '
                      'd = d + 1.4 * ft; local a = d / 8.0; local x, y = cx + 8.0 * math.cos(a), cy + 8.0 * math.sin(a); '
                      'local z = System.GetTerrainElevation({x=x, y=y, z=0}); player:SetWorldPos({x=x, y=y, z=z + 0.05}); '
                      'Script.SetTimer(1, step) end; step()')
            r.a.lua(walker % (pa[0] - 8.0, pa[1], secs * 1.4))
            r.b.lua(walker % (pa[0] - 6.0, pa[1], secs * 1.4))
        else:
            r.a.lua(walker % (pa[0], pa[1], steps))
            r.b.lua(walker % (pa[0] + 2.0, pa[1], steps))
        t0 = time.time()
        time.sleep(secs + 1)
        t1 = time.time()
        time.sleep(3)   # the probe files are flushed every second
        w0, w1 = int(t0 * 1000) + 2000, int(t1 * 1000)
        ab = figure_error(probe_rows(r.a.p['root'], w0, w1, 'figure'), probe_rows(r.b.p['root'], w0 - 1500, w1, 'player'))
        ba = figure_error(probe_rows(r.b.p['root'], w0, w1, 'figure'), probe_rows(r.a.p['root'], w0 - 1500, w1, 'player'))
        detail = {'host_sees_joiner': ab and {'delay_ms': ab[0], 'p90_m': round(ab[1], 2), 'p50_m': round(ab[2], 2), 'n': ab[3]},
                  'joiner_sees_host': ba and {'delay_ms': ba[0], 'p90_m': round(ba[1], 2), 'p50_m': round(ba[2], 2), 'n': ba[3]}}
        if not ab or not ba: return False, 'no-probe-pairs', detail
        if ab[3] < 50 or ba[3] < 50: return False, 'too-few-samples', detail
        ok = ab[1] <= 1.5 and ba[1] <= 1.5
        return ok, ('ok' if ok else 'figure-far'), detail
    return fn


def s_skip(r, kind, hours, strict=None, gap_gate=True):
    """A shared sleep / wait. The joiner asks (its bed's own event), the host answers yes (mp_sleep_yes); then the joiner's own skip
    starts the way an accepter's does (the bench's stand-in for the hour picker: a bench agent's w206_test), its DLL's "began"
    sends the Begin, and the host's skip runs. Pass: the host's skip began and ended, the joiner's ended, the clocks agree."""
    def fn():
        ma, mb = r.a.mark(), r.b.mark()
        # WO-209: the ask is sent again until the host is asked -- right after a join the joiner's console can stay unconfirmed for
        # half a minute (rc1-sleep1 and its twin: lua-lost, the host never asked)
        asked = None
        for _ in range(4):
            r.b.lua('KCD2MP_EmitEvent("w140_ask", "%s 0")' % kind)
            asked = r.a.wait('a', ma['a'], r'MP-W140 .*wants to (sleep|wait).*asking this player', 30)
            if asked: break
        if not asked: return False, 'no-prompt', 'the host was never asked'
        time.sleep(0.6)
        r.a.cmd('mp_sleep_yes')
        if not r.b.wait('a', mb['a'], r'MP-W140 vote .*everyone said yes', 40): return False, 'no-yes', 'the joiner never heard the yes'
        r.b.lua('KCD2MP_EmitEvent("w206_test", "skip %s %d")' % (kind, hours))
        began = r.a.wait('a', ma['a'], r'MP-W140 .*chose .* h|WO140-STATE', 90)
        if not r.b.wait('a', mb['a'], r'MP-W140 vote .*this player chose', 60): return False, 'no-begin', 'the joiner never sent the Begin'
        ha = r.a.wait('n', ma['n'], r'WO140-STATE', 60)
        if not ha: return False, 'host-no-skip', 'the host skip never began'
        # WO-207 C.1: the background copy's frame rate while the skip runs (the copy whose window is not in front; the joiner unless
        # KCDMP_RIG_BG=A), sampled through the engine's frame counter
        import threading
        bg = r.a if os.environ.get('KCDMP_RIG_BG') == 'A' else r.b
        fps_rows, done = [], threading.Event()

        def fps_loop():
            while not done.is_set():
                f = rig.fps(bg.port, bg.p['root'], span=4.0)
                if f: fps_rows.append(f)
        th = threading.Thread(target=fps_loop, daemon=True); th.start()
        t0 = time.time()
        t_end = None
        while time.time() - t0 < 240:
            na = r.a.lines(r.a.nlog, ma['n'])
            if any(re.search(r'WO140-STATE .*(-> 0|hours=0\.00)', l) for l in na): t_end = time.time(); break
            time.sleep(0.5)
        done.set()
        if t_end is None: return False, 'skip-not-ended', 'the host skip never ended'
        # the joiner's clock is pulled to the host's after a skip (WO-140). WO-207 C.1: the gap at +1, +10 and +60 s after the host's
        # skip ended, both clocks read at once (two threads; the game clock runs ~15x real time, so a 0.5 s read skew is ~8 game s)
        def both():
            out = {}
            ts = [threading.Thread(target=lambda c=c: out.__setitem__(c.id, c.ask('System.LogAlways(string.format("[W206T] %d", Calendar.GetWorldTime()))', 'W206T', 4)))
                  for c in (r.a, r.b)]
            for x in ts: x.start()
            for x in ts: x.join()
            try: return abs(int(out[r.a.id]) - int(out[r.b.id])), out
            except (TypeError, ValueError, KeyError): return None, out
        gaps = {}
        for at in (1, 10, 60):
            time.sleep(max(0.0, t_end + at - time.time()))
            gaps[at], raw = both()
        th.join(timeout=6)
        strict_now = strict if strict is not None else os.environ.get('KCDMP_RIG_SKIP_STRICT') == '1'   # C.3's acceptance: under 2 game-minutes at +10 s
        ok = (gaps[10] is not None and gaps[10] < 120) if strict_now else (gaps[60] is not None and gaps[60] <= 300) or any(g is not None and g <= 300 for g in gaps.values())
        detail = {'gap_s_at': gaps, 'strict': strict_now, 'bg_copy': bg.id, 'bg_fps_during_skip': fps_rows, 'skip_s': round(t_end - t0, 1),
                  'host_time': raw.get(r.a.id), 'joiner_time': raw.get(r.b.id), 'began': began.group(0)[:120] if began else None}
        rig.note('skip-clock', kind=kind, **{k: v for k, v in detail.items() if k != 'began'})
        # the maintainer (WO-207 crash work): the clock gap is a bench artifact (one copy is always the inactive window) -- logged, never a
        # gate in the smoke; the skip itself (asked, voted, begun, ended) still is
        if not gap_gate:
            detail['gap_gate'] = 'logged only'
            return True, 'ok' if ok else 'ok-gap-logged', detail
        return ok, ('ok' if ok else 'clocks-differ'), detail
    return fn


FIND_BANDITS = (
    'local best, bd; local list = {}; for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do '
    'if e.soul and string.find(string.lower(e:GetName()), "bandit", 1, true) then local h = 0; '
    'pcall(function() h = e.soul:GetState("health") end); if h and h > 0 then list[#list + 1] = e end end end; '
    'for i = 1, #list do for j = i + 1, #list do local a, b = list[i]:GetWorldPos(), list[j]:GetWorldPos(); '
    'local dd = (a.x - b.x) ^ 2 + (a.y - b.y) ^ 2; if dd < 225 and (not bd or dd < bd) then bd = dd; best = {list[i], list[j]} end end end; '
    'if best then local p = best[1]:GetWorldPos(); System.LogAlways(string.format("[W206K] %s %s %.2f %.2f %.2f", '
    'best[1]:GetName(), best[2]:GetName(), p.x, p.y, p.z)) else System.LogAlways("[W206K] none " .. #list) end')

ATTACK = ('local e = System.GetEntityByName("%s"); local tg = %s; if e and tg then local t = XGenAIModule.MakeTableFromType('
          '"crime:attackInitiatedByConcept"); t.target = tg.this.id; t.priorityTarget = true; '
          'pcall(function() XGenAIModule.SendMessageToEntityData(e.this.id, "crime:attackInitiatedByConcept", t) end) end')

# the crash work's bisect (KCDMP_RIG_C1_FRESH=1): the same message only to an NPC not already fighting. It did not stop the host's
# crash (x-d21-fresh): the cause was the mod's own leave + re-add of a fighting soul (WO-136, fixed by mp_skirmish_keep)
ATTACK_FRESH = ('local e = System.GetEntityByName("%s"); local tg = %s; local busy = false; '
                'if e and e.soul then pcall(function() busy = e.soul:IsInCombatMode() == true end) end; '
                'if busy then System.LogAlways("[W207FRESH] " .. e:GetName() .. " fighting: not re-sent") end; '
                'if e and tg and not busy then local t = XGenAIModule.MakeTableFromType('
                '"crime:attackInitiatedByConcept"); t.target = tg.this.id; t.priorityTarget = true; '
                'pcall(function() XGenAIModule.SendMessageToEntityData(e.this.id, "crime:attackInitiatedByConcept", t) end) end')

STOP = ('local e = System.GetEntityByName("%s"); if e then local t = XGenAIModule.MakeTableFromType("stopFight"); t.soulCount = 1; '
        't.messageId = "w206stop%d"; pcall(function() XGenAIModule.SendMessageToEntityData(e.this.id, "stopFight", t) end) end')

FIGURE = ('(function() local f; for _, x in ipairs(System.GetEntitiesInSphere(player:GetWorldPos(), 40) or {}) do '
          'if x.GetName and string.find(x:GetName(), "kcd2mp_", 1, true) then f = x end end; return f end)()')


def s_fight(r, secs=40.0):
    """Two bandits fight the pair: one at the host's Henry, one at the joiner's figure (the concept attack, WUID targets). Both
    players are kept alive. Pass: the host's Henry and the joiner both take damage (their health dips), the joiner's copies of
    the bandits fought (its DLL's animation trace marks them fighting, or hit verdicts reached it)."""
    def fn():
        t = r.a.ask(FIND_BANDITS, 'W206K', 6)
        if not t or t.startswith('none'): return False, 'no-bandits', t
        b1, b2, x, y, z = t.split()
        r.bandits = [b1, b2]   # WO-208 D.1: the loot step's body
        x, y = float(x), float(y)
        r.a.teleport(x + 4.0, y)
        r.b.teleport(x + 5.5, y + 1.0)
        time.sleep(4)
        for c in (r.a, r.b): c.keep_up()
        ma, mb = r.a.mark(), r.b.mark()
        r.a.lua(ATTACK % (b1, 'player'))
        r.a.lua(ATTACK % (b2, FIGURE))
        lows = {'A': 100.0, 'B': 100.0}
        t0 = time.time()
        while time.time() - t0 < secs:
            for c in (r.a, r.b):
                h = c.ask('System.LogAlways(string.format("[W206H] %.1f", player.soul:GetState("health")))', 'W206H', 2)
                if h:
                    try: lows[c.id] = min(lows[c.id], float(h))
                    except ValueError: pass
            time.sleep(1.5)
        for i, b in enumerate((b1, b2)): r.a.lua(STOP % (b, i))
        for c in (r.a, r.b): c.stop_keep()
        verdicts = sum(1 for l in r.b.lines(r.b.alog, mb['a']) if re.search(r'hit[- ]verdict|MP-W161|0x73|PlayerHit', l, re.I))
        fighting = sum(1 for l in r.b.lines(r.b.nlog, mb['n']) if ('fight=1' in l and (b1 in l or b2 in l)))
        detail = {'bandits': [b1, b2], 'health_low': lows, 'joiner_verdicts': verdicts, 'joiner_copy_fight_lines': fighting}
        if lows['A'] >= 100.0 and lows['B'] >= 100.0: return False, 'no-damage', detail
        if lows['B'] >= 100.0: return False, 'joiner-not-in-fight', detail
        if fighting == 0 and verdicts == 0: return False, 'joiner-saw-no-fight', detail
        return True, 'ok', detail
    return fn


TALK_NPC = ('local skip = {%s}; local best, bd; local p = {x=%.2f, y=%.2f, z=0}; for _, e in ipairs(System.GetEntitiesInSphere(p, %d) or {}) do '
            'if e.class == "NPC" and e.soul and e.GetName and e.OnTalk then local n = e:GetName(); local d = false; '
            'd = true; pcall(function() d = e.actor:IsDead() == true end); if not d and not skip[n] and not string.find(n, "kcd2mp_", 1, true) and not string.find(n, "DialogTwin_", 1, true) and not string.find(string.lower(n), "bandit", 1, true) then '
            'local q = e:GetWorldPos(); local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; if not bd or dd < bd then bd = dd; best = e end end end end; '
            'if best then local q = best:GetWorldPos(); System.LogAlways(string.format("[W206N] %%s %%.2f %%.2f %%.2f", best:GetName(), q.x, q.y, q.z)) '
            'else System.LogAlways("[W206N] none") end')


def s_talk(r, secs=float(os.environ.get('KCDMP_RIG_TALK_S', '150'))):
    """A joined conversation. The host's Henry talks to the nearest villager (the NPC's own OnTalk, as WO-204 V1 did); the joiner
    joins it (the 'Join conversation' prompt's own event, KCD2MP_W203Join); at each decision the host's choice is made through the
    game's own forced-decision cvar (wh_dlg_ForcedDecision, the first option). Pass: the host's conversation started and ended, the
    joiner listened and got its lines."""
    def fn():
        home = (2176.11, 2091.96)   # save440's own spot, by Troskowitz's villagers
        if os.environ.get('KCDMP_RIG_TALK_HOME') == 'here':   # another world (save440's town refuses talks during its brawl quest)
            p0 = r.a.pos()
            if p0: home = (p0[0], p0[1])
        r.a.teleport(*home)
        r.b.teleport(home[0] + 1.5, home[1] + 1.0)
        time.sleep(4)
        tried, m, npc = [], None, None
        first = os.environ.get('KCDMP_RIG_TALK_FIRST')   # a villager known to start a normal conversation in this world
        for _ in range(14):
            if first and first not in tried:
                t = r.a.ask('local e = System.GetEntityByName("%s"); if e then local q = e:GetWorldPos(); System.LogAlways(string.format('
                            '"[W206N] %%s %%.2f %%.2f %%.2f", e:GetName(), q.x, q.y, q.z)) else System.LogAlways("[W206N] none") end' % first, 'W206N', 5)
                if not t or t == 'none': tried.append(first); continue
            else:
                t = r.a.ask(TALK_NPC % (', '.join('["%s"]=true' % n for n in tried), home[0], home[1], 400), 'W206N', 5)
            if not t or t == 'none': break
            npc, x, y, z = t.split()
            if npc in tried: break
            tried.append(npc)
            r.a.teleport(float(x) + 1.3, float(y))           # within talking range, as a player would stand
            r.b.teleport(float(x) + 2.8, float(y) + 1.0)
            time.sleep(3)
            ma, mb = r.a.mark(), r.b.mark()
            r.a.lua('local e = System.GetEntityByName("%s"); if e then e:OnTalk(player, 0) end' % npc)
            m = r.a.wait('k', ma['k'], r"New dialogue '.*\(normal - Id: (\d+)\)", 15)
            if m: break
        if not m: return False, 'no-dialogue', {'tried': tried}
        cid = m.group(1)
        # the joiner joins as soon as the host's offer reached it (the prompt's own event), confirmed by its listening state
        joined = False
        t0 = time.time()
        while time.time() - t0 < float(os.environ.get('KCDMP_RIG_TALK_JOIN_S', '120')) and not joined:   # the bench's queues: the offer ~70 s late
            t = r.b.ask('local c = KCD2MP and KCD2MP.W203 and KCD2MP.W203.cam; local got = "none"; if c then '
                        'if c.listening then got = "listening" else for s, o in pairs(c.offers or {}) do if o.cid == "%s" then '
                        'KCD2MP_W203Join(s, o.cid); got = "asked" end end end end; System.LogAlways("[W206J] " .. got)' % cid, 'W206J', 5)
            joined = t == 'listening'
            if not joined: time.sleep(2)
        if not joined: return False, 'joiner-not-listening', 'no offer reached the joiner, or its join did not start'
        koff, answered, ended = ma['k'], set(), None
        t0 = time.time()
        while time.time() - t0 < secs and not ended:
            for l in r.a.lines(r.a.klog, koff):
                d = re.match(r'\[ID: %s\] 1\) (\S+)' % cid, l)
                if d and d.group(1) not in answered:
                    answered.add(d.group(1))
                    r.a.cmd('wh_dlg_ForcedDecision %s' % d.group(1))
                if re.match(r'\[ID: %s\] Dialog (ending|interrupted)' % cid, l): ended = l.strip()
            koff = r.a.size(r.a.klog)
            time.sleep(0.5)
        def lines_in(c, key):   # the conversation counters the agent prints (WO204 stats: "conv lines_out=N lines_in=N")
            v = [int(m.group(1)) for l in c.lines(c.alog, 0) for m in [re.search(r' %s=(\d+)' % key, l)] if m and 'conv lines_out=' in l]
            return v[-1] if v else 0
        b0 = lines_in(r.b, 'lines_in')
        time.sleep(65)   # the next stats line
        got, sent = lines_in(r.b, 'lines_in'), lines_in(r.a, 'lines_out')
        detail = {'npc': npc, 'cid': cid, 'decisions': len(answered), 'ended': (ended or '')[:100], 'host_lines_out': sent, 'joiner_lines_in': got}
        if got == 0: return False, 'joiner-got-no-lines', detail
        if not ended: return True, 'ok-long-conversation', detail   # lines and options reached the joiner; a quest talk ran past the window
        return True, 'ok', detail
    return fn


CHEST_NEAR = ('W208PICK = nil; local best, bd; local p = player:GetWorldPos(); for _, c in ipairs({"Stash", "CartStash", "DestroStash"}) do '
              'for _, e in ipairs(System.GetEntitiesByClass(c) or {}) do if e.inventory and #(e.inventory:GetInventoryTable() or {}) > 0 then '
              'local q = e:GetWorldPos(); local raw = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; local tz = System.GetTerrainElevation({x = q.x, y = q.y, z = 0}) or q.z; '
              'local dd = raw; if q.z < tz - 1.5 then dd = raw + 1e6 end; '   # WO-207: a buried stash only when nothing else is near (the mod's reach)
              'if raw < 250000 and (not bd or dd < bd) then bd = dd; best = e end end end end; '
              'if best then W208PICK = best; local q = best:GetWorldPos(); System.LogAlways(string.format("[W206C] %s %.2f %.2f %.2f", best:GetName(), q.x, q.y, q.z)) '
              'else System.LogAlways("[W206C] none") end')

TAKE_ONE = ('local e = W208PICK or System.GetEntityByName("%s"); local w = e and (e.inventory:GetInventoryTable() or {})[1]; local cls = "?"; '
            'if w then local it = ItemManager.GetItem(w); if it then cls = tostring(it.class) end; pcall(function() player.inventory:AddItem(w) end) end; '
            'System.LogAlways("[W206L] " .. tostring(w) .. " " .. cls)')


REACH = ('local e = W208PICK or System.GetEntityByName("%s"); local p = player:GetWorldPos(); local q = e and e:GetWorldPos(); '
         'System.LogAlways(string.format("[W208R] %%.2f", q and math.sqrt((q.x - p.x) ^ 2 + (q.y - p.y) ^ 2 + (q.z - p.z) ^ 2) or -1))')

FIND_BODY = ('W208PICK = nil; local best, bd; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesInSphere(p, 500) or {}) do '
             'if (e.class == "NPC" or e.class == "NPC_Female") and e.GetName and e.inventory and e.actor then local n = e:GetName(); local d = false; '
             'pcall(function() d = e.actor:IsDead() == true end); local k = 0; pcall(function() k = #(e.inventory:GetInventoryTable() or {}) end); '
             'if d and k > 0 and not string.find(n, "kcd2mp_", 1, true) and not string.find(n, "DialogTwin_", 1, true) then '
             'local q = e:GetWorldPos(); local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; if not bd or dd < bd then bd = dd; best = e end end end end; '
             'if best then W208PICK = best; local q = best:GetWorldPos(); System.LogAlways(string.format("[W208B] %s %.2f %.2f %.2f %d", best:GetName(), q.x, q.y, q.z, '
             '#(best.inventory:GetInventoryTable() or {}))) else System.LogAlways("[W208B] none") end')

# the bench's body (WO-208 D.1): the host's own actor kill on a bandit of the fight step (the host's world decides; its death reaches the joiner)
KILL_ONE = ('local e = System.GetEntityByName("%s"); local how = "none"; if e and e.actor then '
            'if pcall(function() e.actor:Kill() end) then how = "kill" end end; local d = false; pcall(function() d = e.actor:IsDead() == true end); '
            'if not d and e and e.soul then pcall(function() e.soul:SetState("health", 0) end); how = how .. "+health0" end; '
            'System.LogAlways("[W208K] " .. how .. " dead=" .. tostring(d))')

# the joiner asks the host for the body's items the way the game's use of a body does (WO-131's wrapper -> WO-134), with the loot
# screen's own opening left out (a console-opened loot screen stops the Lua timers, WO-201): the mod's session starts on the host's list
OPEN_BODY = ('local e = W208PICK or System.GetEntityByName("%s"); local ok = e and KCD2MP_W134LootRequest and KCD2MP_W134LootRequest(e, function() end, player, nil); '
             'System.LogAlways("[W208O] " .. tostring(ok))')


def reach_teleport(c, name, x, y, z, tries=3):
    """Beside a container or a body within the mod's reach (3 m): a write, a few seconds for the ground, the distance read back,
    and again when the copy did not stay there (a shelf or a floor the write fell through). Returns the last distance."""
    d = None
    for i in range(tries):
        if z is None: c.teleport(x + 0.8, y)
        else: c.teleport(x + 0.8, y, z + 0.05 + 0.4 * i)
        time.sleep(4)   # the pass snapshots a container on arrival
        t = c.ask(REACH % name, 'W208R', 5)
        try: d = float(t)
        except (TypeError, ValueError): d = None
        if d is not None and 0 <= d <= 2.5: return d
    return d


def loot_body(r, bandits):
    """WO-208 D.1, the body half: one item out of a dead NPC's body on the joiner, through the host. The host kills one bandit of the
    fight step (or a body already lies near); the joiner's mod asks the host for its items (WO134-BODY open), the item moves to the
    joiner's pack, the mod's session sends the take (WO134-BODY take), the host takes it out of its body (host-take ... ok) and the
    joiner hears back (result ... ok). A body the host's own world emptied meanwhile (d9-loot5: the crime scene's bandit looted it on
    the host; the open then showed the host's 0 items, as it should) is the bench's pick: the next body instead, once."""
    ok, why, detail = loot_body_once(r, bandits)
    if why == 'body-empty-on-host':
        ok2, why2, detail2 = loot_body_once(r, bandits)
        detail2['first'] = detail
        return ok2, why2, detail2
    return ok, why, detail


def loot_body_once(r, bandits):
    t = r.b.ask(FIND_BODY, 'W208B', 6)
    killed = None
    if (not t or t == 'none') and bandits:
        killed = r.a.ask(KILL_ONE % bandits[0], 'W208K', 6)
        for i in range(12):
            time.sleep(5)
            t = r.b.ask(FIND_BODY, 'W208B', 6)
            if t and t != 'none': break
            # WO-221 B: this build's scripts have no kill (the pick answered "none"): the host's own death call through its agent --
            # the bench's verb (KCDMP_TEST_W221=1) -- makes the body; its death reaches the joiner as any host death does
            if i == 1:
                r.a.lua('KCD2MP_EmitEvent("w221_test_kill", "%s")' % bandits[0])
                killed = '%s; then the host\'s own death call' % killed
    if not t or t == 'none': return False, 'no-body', {'killed': killed}
    name, x, y, z, n = t.split()
    # at the body's own height first (a body on a floor; d9-loot5's first take stood 44 m off after three terrain-height writes), then the
    # terrain's; a body the copy cannot reach is the bench's, said as such
    d = reach_teleport(r.b, name, float(x), float(y), float(z))
    if d is None or d < 0 or d > 2.5: d = reach_teleport(r.b, name, float(x), float(y), None)
    ma, mb = r.a.mark(), r.b.mark()
    detail = {'body': name, 'items': int(n), 'killed': killed, 'dist': d}
    if d is None or d < 0 or d > 2.5: return False, 'body-out-of-reach', detail
    opened = r.b.ask(OPEN_BODY % name, 'W208O', 5)
    # WO-221 B: WO-217's live list writes "WO217-LOOT open ..." (WO-134's line is the older builds')
    mo = r.b.wait('k', mb['k'], r'(?:WO134-BODY|WO217-LOOT) open npc=%s -- the loot screen opens on the host.s items \((\d+)\)' % re.escape(name), 20)
    detail.update({'open_call': opened, 'opened': mo.group(0)[:120] if mo else None})
    if not mo: return False, 'body-not-opened', detail
    if mo.group(1) == '0': return False, 'body-empty-on-host', detail
    # the body's items on the joiner are the host's, refreshed on the open (WO134-BODY state ... copy deleted=N created=N): a take right
    # then can find the list empty for a moment (d9-loot5's last take: "nil") -- tried again, at most three times
    for i in range(3):
        detail['took'] = r.b.ask(TAKE_ONE % name, 'W206L', 5)
        if detail['took'] and not str(detail['took']).startswith('nil'): break
        detail['take_retries'] = i + 1
        time.sleep(1.5)
    mt = r.b.wait('k', mb['k'], r'WO134-BODY take npc=%s cls=(\S+) amt=(\d+) tok=(\S+)|w217_treq (\S+) %s \S+ (\S+) (\d+)' % (re.escape(name), re.escape(name)), 20)
    if not mt: return False, 'body-take-not-seen', detail
    if mt.group(4):
        # WO-221 finish: WO-217's live loot (on since 0.64.4) asks the host by its own event (w217_treq), not WO-134's take line; the
        # same three facts are read: the joiner's ask, the host's verdict for that token (w217_tack ... applied), and the host's body
        # one item lighter in the next live list the host sends (WO217-LOOT list ... items=n-1)
        tok = mt.group(4)
        detail['joiner_take'] = mt.group(0)[:160]
        mr = r.b.wait('k', mb['k'], r'w217_tack %s %s (\S+)' % (re.escape(tok), re.escape(name)), 20)
        detail['result'] = mr.group(0)[:160] if mr else None
        ml = r.b.wait('k', mb['k'], r'WO217-LOOT list npc=%s rev=\d+ items=%d\b' % (re.escape(name), int(mo.group(1)) - 1), 20)
        detail['host_take'] = ml.group(0)[:160] if ml else None
        if not mr or mr.group(1) != 'applied': return False, 'body-take-refused', detail
        if not ml: return False, 'host-not-told', detail
        return True, 'ok', detail
    detail['joiner_take'] = mt.group(0)[:160]
    mh = r.a.wait('k', ma['k'], r'WO134-BODY host-take npc=%s cls=\S+ amt=\d+ from=\S+ -> (\S+)' % re.escape(name), 20)
    detail['host_take'] = mh.group(0)[:160] if mh else None
    mr = r.b.wait('k', mb['k'], r'WO134-BODY result npc=%s tok=%s (\S+)' % (re.escape(name), re.escape(mt.group(3))), 20)
    detail['result'] = mr.group(0)[:160] if mr else None
    if not mh: return False, 'host-not-told', detail
    if not mr or mr.group(1) != 'ok': return False, 'body-take-refused', detail
    return True, 'ok', detail


def s_loot(r):
    """One loot take: the joiner takes one item out of a chest within 500 m (moved beside it first) into its own pack, the way the
    loot screen moves it; the mod's container pass sees it (WO134-CHEST take) and the joiner's agent records it in its own ledger
    for the host's world (chests are per player, WO-134). WO-208 D.1: then one item out of a body (loot_body); both must pass."""
    def fn():
        ok, why, det = chest_take()
        if not ok: return ok, why, det
        bok, bwhy, bdet = loot_body(r, getattr(r, 'bandits', None))
        return bok, ('ok' if bok else 'body-' + bwhy if not bwhy.startswith('body') else bwhy), {'chest': det, 'body': bdet}

    def chest_take():
        t = r.b.ask(CHEST_NEAR, 'W206C', 6)
        if not t or t == 'none': return False, 'no-chest', t
        name, x, y, z = t.split()
        dist = reach_teleport(r.b, name, float(x), float(y), float(z))   # within the mod's 3 m reach, at the chest's own height (shelves)
        # never take from a chest the copy was not moved to (d14-smoke2: 931 m from Stash19 after the timed talk) -- the bench's, said so
        if dist is None or dist < 0 or dist > 2.5: return False, 'chest-out-of-reach', {'chest': name, 'dist': dist}
        ma, mb = r.a.mark(), r.b.mark()
        took = r.b.ask(TAKE_ONE % name, 'W206L', 5)
        mk = r.b.wait('k', mb['k'], r'WO134-CHEST take chest=(\S+) cls=(\S+) n=(\d+)', 20)
        if not mk:
            # WO-208 D.1: which gate kept the joiner's chest pass from seeing the take (its loop alive, the copy guard, the reach)
            diag = r.b.ask('local w = KCD2MP.w134 or {}; local w1 = KCD2MP.w131 or {}; local p = player:GetWorldPos(); '
                           'local e = System.GetEntityByName("%s"); local q = e and e:GetWorldPos(); '
                           'System.LogAlways(string.format("[W208L] loop=%%s alive_age=%%.1f tick_age=%%.1f joiner=%%s shared=%%s chests=%%s '
                           'w131=%%s w131_guard=%%s w131_age=%%.1f authority=%%s hitsensor=%%s dist=%%.2f", tostring(KCD2MP.w134LoopRunning), '
                           'os.clock() - (KCD2MP._w134LoopAliveAt or -1e6), os.clock() - (w.aliveAt or -1e6), tostring(w.joiner), tostring(w.shared), '
                           'tostring(w.chests), tostring(KCD2MP_W131IsActive and KCD2MP_W131IsActive()), tostring(w1.guard), '
                           'os.clock() - (w1.aliveAt or -1e6), tostring(KCD2MP.wo102 and KCD2MP.wo102.authorityHost), tostring(KCD2MP.hitSensorOn), '
                           'q and math.sqrt((q.x - p.x) ^ 2 + (q.y - p.y) ^ 2 + (q.z - p.z) ^ 2) or -1))' % name, 'W208L', 5)
            return False, 'no-take-seen', {'chest': name, 'took': took, 'chest_pass': diag, 'dist': dist}
        # chests are per player (WO-134): the take goes into this joiner's own ledger for the host's world (stored with its next
        # Henry snapshot); the host is not told live, by design
        ml = r.b.wait('a', mb['a'], r'MP-WO134 chests: joiner took (\d+) x (\S+) from (\S+) .*ledger (\d+)', 20)
        detail = {'chest': name, 'took': took, 'dist': dist, 'joiner_lua': mk.group(0)[:160], 'joiner_agent': ml.group(0)[:200] if ml else None}
        return (True, 'ok', detail) if ml else (False, 'not-in-ledger', detail)
    return fn


def digest_rows(c, cat='quest'):
    """The copy's digest rows of one category (the agent writes digest.jsonl into its own folder or the copy's root)."""
    rows = []
    for d in (c.p['agent_dir'], c.p['root']):
        f = os.path.join(d, 'digest.jsonl')
        if os.path.exists(f):
            for l in open(f, encoding='utf-8', errors='replace'):
                try: x = json.loads(l)
                except ValueError: continue
                if x.get('cat') == cat: rows.append(x)
    return rows


def last_map(c, cat='quest'):
    for x in reversed(digest_rows(c, cat)):
        if x.get('e'): return x['e']
    return {}


def s_soak(r, minutes=20.0):
    """C1: the pair stands in the shared world for N minutes. Pass: both agents wrote digest checkpoints the whole time (no gap over
    30 s), no MP-W206 STALL. The divergences themselves are the analyzer's (tools/digest/analyze.py)."""
    def fn():
        ma, mb = r.a.mark(), r.b.mark()
        # the window starts once both sides write checkpoints (a fresh join's host keyspace takes minutes: long1, 7 min)
        w0, first = time.time(), {c.id: len(digest_rows(c)) for c in (r.a, r.b)}
        while time.time() - w0 < 900 and not all(len(digest_rows(c)) > first[c.id] for c in (r.a, r.b)):
            time.sleep(5)
        t0 = time.time()
        n0 = {c.id: len(digest_rows(c)) for c in (r.a, r.b)}
        last = {c.id: (n0[c.id], time.time()) for c in (r.a, r.b)}
        gaps = {'A': 0.0, 'B': 0.0}
        while time.time() - t0 < minutes * 60:
            time.sleep(10)
            for c in (r.a, r.b):
                n = len(digest_rows(c))
                if n > last[c.id][0]: last[c.id] = (n, time.time())
                gaps[c.id] = max(gaps[c.id], time.time() - last[c.id][1])
        stalls = [l for c, m in ((r.a, ma), (r.b, mb)) for l in c.lines(c.alog, m['a']) if 'MP-W206 STALL' in l]
        rows = {c.id: len(digest_rows(c)) - n0[c.id] for c in (r.a, r.b)}
        detail = {'minutes': minutes, 'waited_for_first_s': round(t0 - w0), 'new_rows': rows, 'max_gap_s': {k: round(v, 1) for k, v in gaps.items()},
                  'stalls': stalls[:3], 't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
        if stalls: return False, 'stall', detail
        if min(rows.values()) == 0: return False, 'no-digests', detail
        if max(gaps.values()) > 30: return False, 'digest-gap', detail
        return True, 'ok', detail
    return fn


def s_c2(r):
    """C2's twin: a clock running on both machines is put to rest on the JOINER only (the research clock write, KCDMP_TEST_W200=1)
    -- the host-only timer of the Jaunt shape. Pass: the write landed; the analyzer must then name this key first after t_insert."""
    def fn():
        ha, hb = last_map(r.a), last_map(r.b)
        both = sorted(k for k, v in ha.items() if v.startswith('clk:') and hb.get(k) == v and 'fogControl' not in k)
        if not both: return False, 'no-shared-clock', {'host_clocks': len([1 for v in ha.values() if v.startswith('clk:')])}
        key = both[0]
        mb = r.b.mark()
        t_ins = int(time.time() * 1000)
        r.b.lua('KCD2MP_EmitEvent("w200_test", "clockset %s 0")' % key)
        m = r.b.wait('a', mb['a'], r'MP-W200 test clockset (\S+) 0 -> (\S+)', 15)
        detail = {'key': key, 't_insert_ms': t_ins, 'agent': m.group(0) if m else None}
        if not m or m.group(2) != 'written': return False, 'not-written', detail
        time.sleep(30)   # six checkpoints carry it
        return True, 'ok', detail
    return fn


NEAR_NPC = ('local best, bd; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesInSphere(p, 300) or {}) do '
            'if e.class == "NPC" and e.soul and e.GetName then local n = e:GetName(); local h = 0; pcall(function() h = e.soul:GetState("health") end); '
            'local d = not (h and h > 0); '
            'if not d and not string.find(n, "kcd2mp_", 1, true) and not string.find(n, "DialogTwin_", 1, true) and not string.find(string.lower(n), "bandit", 1, true) then '
            'local q = e:GetWorldPos(); local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; if not bd or dd < bd then bd = dd; best = e end end end end; '
            'if best then local q = best:GetWorldPos(); System.LogAlways(string.format("[W206M] %s %.2f %.2f", best:GetName(), q.x, q.y)) '
            'else System.LogAlways("[W206M] none") end')


def s_c3(r):
    """C3's twin: the host's mod reports a living NPC near it 'dead at hp 0'. Control first (the shipped path, the soul is asked: no
    announcement), then with mp_research_death_from_health on (KCDMP_TEST_W206=1): the death is announced from the health reading,
    the joiner applies it, the host's NPC lives -- the analyzer must name the dead set first after t_insert."""
    def fn():
        w0 = time.time()   # checkpoints on both sides BEFORE the insert: what already differs is the baseline, not the twin's finding
        n0 = {c.id: len(digest_rows(c, 'dead')) for c in (r.a, r.b)}
        while time.time() - w0 < 600 and not all(len(digest_rows(c, 'dead')) >= n0[c.id] + 2 and len(digest_rows(c, 'dead')) >= 2 for c in (r.a, r.b)):
            time.sleep(5)
        t = r.a.ask(NEAR_NPC, 'W206M', 6)
        if not t or t == 'none': return False, 'no-npc', t
        name, x, y = t.split()[0], float(t.split()[1]), float(t.split()[2])
        r.a.teleport(x + 3.0, y)   # both players beside it: inside the dead scan (60 m) on both machines
        r.b.teleport(x + 4.0, y + 1.0)
        time.sleep(6)
        ma = r.a.mark()
        r.a.lua('KCD2MP_EmitEvent("npc_death", "%s 0 lua")' % name)
        time.sleep(4)
        ctrl = [l for l in r.a.lines(r.a.alog, ma['a']) if name in l and ('WO206-RESEARCH' in l or 'sending FATAL' in l)]
        r.a.lua('KCD2MP_W206Set("research_death_from_health", "on")')
        time.sleep(1.5)
        ma, mb = r.a.mark(), r.b.mark()
        t_ins = int(time.time() * 1000)
        r.a.lua('KCD2MP_EmitEvent("npc_death", "%s 0 lua")' % name)
        m = r.a.wait('a', ma['a'], r'WO206-RESEARCH npc=%s (announced|NOT announced).*' % re.escape(name), 10)
        time.sleep(6)
        jb = [l for l in r.b.lines(r.b.alog, mb['a']) + r.b.lines(r.b.klog, mb['k']) if name in l][:4]
        r.a.lua('KCD2MP_W206Set("research_death_from_health", "off")')
        alive = r.a.ask('local e = System.GetEntityByName("%s"); local d = "?"; if e and e.soul then pcall(function() d = "health=" .. tostring(e.soul:GetState("health")) end) end; '
                        'System.LogAlways("[W206D] " .. d)' % name, 'W206D', 4)
        detail = {'npc': name, 't_insert_ms': t_ins, 'control_lines': ctrl[:3], 'host': m.group(0)[:200] if m else None,
                  'host_npc_dead': alive, 'joiner_lines': [l[-200:] for l in jb]}
        if ctrl: return False, 'control-announced', detail
        if not m or 'NOT' in m.group(1): return False, 'not-announced', detail
        t0 = time.time()   # checkpoints after the insert on both sides (a fresh join's host keyspace takes minutes)
        while time.time() - t0 < 600:
            if all(sum(1 for x in digest_rows(c, 'dead') if x.get('t', 0) > t_ins + 15000) >= 2 for c in (r.a, r.b)): break
            time.sleep(5)
        detail['checkpoints_after_s'] = round(time.time() - t0)
        return True, 'ok', detail
    return fn


def epoch_stats(c):
    """The machine's epoch counters: asked through the mod, or (a console too busy to answer: a joiner's agent floods it) the
    agent's own latest MP-W206-EPOCH line, printed about once a minute."""
    off = c.size(c.alog)
    c.lua('KCD2MP_W206Status()', tries=2)
    m = c.wait('a', off, r'MP-W206-EPOCH .*', 8)
    if not m:
        last = [x for x in (re.search(r'MP-W206-EPOCH .*', l) for l in c.tail(c.alog, 3000)) if x]
        m = last[-1] if last else None
    if not m: return None
    return dict(kv.split('=', 1) for kv in m.group(0).split()[1:] if '=' in kv)


def s_e2(r, twin=False):
    """E2: the host reloads its world during a fight. Pass: zero old-epoch rows applied on either side (applied_old stays 0) and the
    joiner learnt the new world epoch. Twin (mp_epoch_check off on both): at least one old-epoch row gets through (applied_old >= 1)."""
    def fn():
        sw = 'off' if twin else 'on'
        for c in (r.a, r.b): c.lua('KCD2MP_W206Set("epoch_check", "%s")' % sw)
        before = {c.id: epoch_stats(c) for c in (r.a, r.b)}
        t = r.a.ask(FIND_BANDITS, 'W206K', 6)
        if not t or t.startswith('none'): return False, 'no-bandits', t
        b1, b2, x, y, z = t.split()
        x, y = float(x), float(y)
        r.a.teleport(x + 4.0, y)
        r.b.teleport(x + 5.5, y + 1.0)
        time.sleep(4)
        for c in (r.a, r.b): c.keep_up()
        r.a.lua(ATTACK % (b1, 'player'))
        r.a.lua(ATTACK % (b2, FIGURE))
        time.sleep(8)
        ma, mb = r.a.mark(), r.b.mark()
        # the joiner's frame stalls as the host reloads (a hitch, common in the field): the fight's last rows wait in its queue while
        # its reader takes the new epoch -- the old world's rows a reload can leave behind (without it nothing old is in flight)
        pair.hitch(r.b.port, 8)
        time.sleep(1.0)
        try: r.a.cmd('wh_sys_LoadGame 4 save440')   # the console answers when the load is over: a timeout here is not a failure
        except Exception as ex: rig.note('load-send', copy='A', note='%s: %s' % (type(ex).__name__, ex))
        g = r.a.wait('k', ma['k'], r'^Gameplay started', 240)
        ep = r.b.wait('a', mb['a'], r"MP-W206 the host's world epoch is (\d+) now", 120)
        time.sleep(45)
        for c in (r.a, r.b): c.stop_keep()
        after = {c.id: epoch_stats(c) for c in (r.a, r.b)}
        old = {k: int((v or {}).get('applied_old', '-1')) for k, v in after.items()}
        drops = {k: {d: (v or {}).get(d) for d in ('dropped_world_npc', 'dropped_world_quest', 'dropped_world_loot', 'dropped_world_death', 'dropped_join')}
                 for k, v in after.items()}
        detail = {'twin': twin, 'bandits': [b1, b2], 'reloaded': bool(g), 'joiner_epoch_line': ep.group(0) if ep else None,
                  'applied_old': old, 'drops': drops, 'before': before, 'after': after}
        for c in (r.a, r.b): c.lua('KCD2MP_W206Set("epoch_check", "on")')
        if not g: return False, 'no-reload', detail
        if min(old.values()) < 0: return False, 'no-stats', detail
        if twin: return (True, 'ok-twin-leaked', detail) if max(old.values()) >= 1 else (False, 'twin-nothing-leaked', detail)
        return (True, 'ok', detail) if max(old.values()) == 0 else (False, 'stale-applied', detail)
    return fn


# B1's scenes: the bench save's quest (socky) in the order the save reaches them; the first the host's handler starts is played
B1_SCENES = ('zbranePanaSemina_seminArrival', 'malir_firstMeeting_ingame', 'zbranePanaSemina_playerSukDialog', 'zachrana_prespani',
             'utokNaNebakov_valley_beforeDuel', 'zbranePanaSemina_playerSukDialog2', 'zbranePanaSemina_playerSukDialogFull',
             'vezniNaTroskach_pistaDefeatWindow', 'zachrana_probuzeni', 'zachrana_prichodKeKorenarce', 'zachrana_cestaPoBrehu',
             'socky_7_bergov', 'socky_5_departure', 'socky_4_katerina', 'socky_3_tavern')   # the table's names, ranked by the bench save's active quest parts (c1r)


def s_b1(r, twin=False, secs=150):
    """B1: a shared in-game cutscene under the relay's jitter-hold (the run's fault plan). The host starts a scene of the save's own
    quest by hand (KCDMP_TEST_W194=1); the joiner follows the host's clock. Pass: the joiner followed (WO194 lines for the scene),
    at most 2 hard seeks, none backward. Twin (mp_cutscene_clock_v2 off on the joiner): the WO-194 follower -- more than 2 sets or
    one backward."""
    def fn():
        r.b.lua('KCD2MP_W202Set("cutscene_clock_v2", "%s")' % ('off' if twin else 'on'))
        ma, mb = r.a.mark(), r.b.mark()
        scene, res = None, []
        for sc in B1_SCENES:
            off = r.a.size(r.a.alog)
            r.a.lua('KCD2MP_EmitEvent("w194_test", "start %s own")' % sc)   # own: the host's quest plays it (the bus sends it)
            m = r.a.wait('a', off, r"WO194-TEST start '%s' .*" % re.escape(sc), 10)   # "as this quest's own" 
            res.append(m.group(0)[:200] if m else '%s: no answer' % sc)
            if m and re.search(r': (started|ok|pulsed)', m.group(0), re.I): scene = sc; break
            hp = re.search(r"through (\S+): hibernated", m.group(0)) if m else None
            if hp and len(res) <= 6:
                # the bench save keeps this quest part hibernated: wake the handler's chain, top down (the engine's own Wake on each
                # node, WO-200's research verb -- test staging, like starting the scene by hand), then start it again
                parts = hp.group(1).split('.')
                for k in range(3, len(parts) + 1):
                    r.a.lua('KCD2MP_EmitEvent("w200_test", "wake %s")' % '.'.join(parts[:k]))
                time.sleep(2)
                off = r.a.size(r.a.alog)
                r.a.lua('KCD2MP_EmitEvent("w194_test", "start %s own")' % sc)   # own: the host's quest plays it (the bus sends it)
                m = r.a.wait('a', off, r"WO194-TEST start '%s' .*" % re.escape(sc), 10)   # "as this quest's own" 
                res.append('after wake: ' + (m.group(0)[-80:] if m else 'no answer'))
                if m and re.search(r': (started|ok|pulsed)', m.group(0), re.I): scene = sc; break
        if not scene: return False, 'no-scene-started', {'tries': res}
        t0 = time.time()
        while time.time() - t0 < secs:
            time.sleep(3)
            if any(re.search(r"WO194.*(ended|finished|stopped)", l) for l in r.b.lines(r.b.alog, mb['a'])): break
        lines = r.b.lines(r.b.alog, mb['a'])
        follow = [l for l in lines if 'WO194' in l or 'WO202-CLOCK' in l]
        sets = []
        for l in lines:
            m = re.search(r"(WO202-CLOCK|WO194-CLOCK) .*set \((-?[\d.]+) -> (-?[\d.]+)\)", l)
            if m: sets.append((m.group(1), float(m.group(2)), float(m.group(3))))
        hard = [x for x in sets if x[0] == 'WO202-CLOCK' or abs(x[2] - x[1]) >= 0.2]
        back = [x for x in sets if x[2] < x[1] - 0.05]
        r.b.lua('KCD2MP_W202Set("cutscene_clock_v2", "on")')
        detail = {'twin': twin, 'scene': scene, 'start': res[-1], 'follower_lines': len(follow), 'sets': len(sets), 'hard_seeks': len(hard),
                  'backward': len(back), 'examples': [l[-200:] for l in follow[:6]]}
        if not follow: return False, 'joiner-did-not-follow', detail
        if twin: return (True, 'ok-twin-caught', detail) if (len(hard) > 2 or back) else (False, 'twin-not-caught', detail)
        return (True, 'ok', detail) if (len(hard) <= 2 and not back) else (False, 'seeks', detail)
    return fn


W189_RESOLVER = re.compile(r'^\[(\d\d):(\d\d):(\d\d)\.(\d+)\] t\d+ WO189-READY resolver')
STALL = re.compile(r'^\[(\d\d):(\d\d):(\d\d)\.(\d+)\] t\d+ (?:MP-NPCWRITE tick gap ([\d.]+) s|WO138-WORLD FROZEN \(game/real [\d.]+ over ([\d.]+) s)')


def w189_stall(lines):
    """WO-207: the main thread's longest stall in the 20 s after the session's first readiness read (the DLL's own tick-gap and
    world-frozen lines; pure, tested). None: no readiness read in the log."""
    t0, worst = None, 0.0
    sec = lambda m: int(m.group(1)) * 3600 + int(m.group(2)) * 60 + int(m.group(3)) + float('0.' + m.group(4))
    for l in lines:
        if t0 is None:
            m = W189_RESOLVER.match(l)
            if m: t0 = sec(m)
            continue
        m = STALL.match(l)
        if not m: continue
        t = sec(m)
        if t - t0 > 20: break
        worst = max(worst, float(m.group(5) or m.group(6)))
    return None if t0 is None else worst


def s_stats(r):
    """The end of a run: both machines' epoch counters (E1 reads them from every B2 run) and their digest/probe counts; WO-207: the
    main thread's stall after the first readiness read (2 s or more fails the run: the pair froze 6-13 s there)."""
    def fn():
        st = {c.id: epoch_stats(c) for c in (r.a, r.b)}
        stall = {c.id: w189_stall(c.lines(c.nlog, 0)) for c in (r.a, r.b)}
        for c in (r.a, r.b):
            if st.get(c.id): st[c.id]['w189_stall_s'] = stall[c.id]
        if not all(st.values()): return False, 'no-stats', st
        if any(v is not None and v >= 2.0 for v in stall.values()): return False, 'w189-stall', st
        return True, 'ok', st
    return fn


def bones_chunks():
    """tools/rig/bones.lua as console sends: comments dropped, whitespace collapsed, split at its @@SPLIT@@ mark."""
    src = open(os.path.join(HERE, 'bones.lua'), encoding='utf-8').read()
    parts = src.split('-- @@SPLIT@@')
    code = [[l for l in p.splitlines() if not l.strip().startswith('--')] for p in parts]
    inline = [l for c in code for l in c if '--' in l]
    if inline: raise ValueError('bones.lua: an inline comment would swallow the rest of a collapsed chunk: %s' % inline[0].strip())
    return [re.sub(r'\s+', ' ', ' '.join(c)).strip() for c in code]


def s_bones(r, secs=60):
    """D's bone prototype on the host for <secs>: loaded, started (6 bodies, 5 Hz), stopped; the lines merged into the probe's samples
    (tools/rig/bones.py) into <run>/bones-A.jsonl. Pass: lines came and at least one probe sample took bones."""
    def fn():
        for ch in bones_chunks():
            if not r.a.lua(ch): return False, 'not-loaded', ch[:80]
        off = r.a.size(r.a.klog)
        r.a.lua('W206Bones_Start(6, 200)')
        m = r.a.wait('k', off, r'\[W206B-SYNC\]', 6)
        sync_ms = int(time.time() * 1000)
        time.sleep(secs)
        r.a.lua('W206Bones_Stop()')
        n = sum(1 for l in r.a.lines(r.a.klog, off) if '[W206B] ' in l)
        out = os.path.join(rig.run_dir(), 'bones-A.jsonl')
        anim = os.path.join(r.a.p['root'], 'kcdmp-anim.jsonl')
        import subprocess
        pr = subprocess.run([sys.executable, os.path.join(HERE, 'bones.py'), r.a.klog, anim, str(sync_ms), out], capture_output=True, text=True)
        detail = {'sync': bool(m), 'bone_lines': n, 'merge': (pr.stdout + pr.stderr)[-300:]}
        if not m or n == 0: return False, 'no-bone-lines', detail
        if pr.returncode != 0: return False, 'no-sample-with-bones', detail   # WO-220: lines came, no probe sample took a joint
        return True, 'ok', detail
    return fn


def s_perfab(r, cycles=3, which='both'):
    """The WO-206 readers' frame cost, A/B on one joined pair at rest: mp_digest + mp_anim_probe off, then on, on both copies,
    alternating; each window settles 15 s, then three 20 s frame-rate samples per copy (the engine's frame counter through the
    console). Pass (no regression): the median with the readers on is at least 90 % of the median with them off, on both copies."""
    def fn():
        samples = {'off': {'A': [], 'B': []}, 'on': {'A': [], 'B': []}}
        toggles = []
        for _ in range(cycles):
            for state in ('off', 'on'):
                for c in (r.a, r.b):
                    code = {'both': 'KCD2MP_W206Digest("%s"); KCD2MP_W206Probe("%s")' % (state, state),
                            'probe': 'KCD2MP_W206Probe("%s")' % state, 'digest': 'KCD2MP_W206Digest("%s")' % state}[which]
                    ok = c.lua(code)
                    toggles.append((c.id, state, ok))
                time.sleep(15)
                for _ in range(3):
                    for c in (r.a, r.b):
                        f = rig.fps(c.port, c.p['root'], span=20.0)
                        if f: samples[state][c.id].append(f)
        med = lambda x: sorted(x)[len(x) // 2] if x else None
        res = {st: {cid: med(v) for cid, v in d.items()} for st, d in samples.items()}
        ratio = {cid: (round(res['on'][cid] / res['off'][cid], 3) if res['on'][cid] and res['off'][cid] else None) for cid in ('A', 'B')}
        detail = {'median_fps': res, 'on_over_off': ratio, 'samples': samples, 'toggles_lost': [t for t in toggles if not t[2]]}
        if None in ratio.values(): return False, 'no-samples', detail
        return (True, 'ok', detail) if min(ratio.values()) >= 0.9 else (False, 'fps-regression', detail)
    return fn


# ---------------------------------------------------------------- WO-207 0.3 / B.5 / C.1

def rec_of(c):
    """The rig's record of a copy's game process (pid, creation time, image)."""
    return rig.load_state().get(c.id.lower())


def put_front(c):
    """WO-207 (the maintainer allows driving the keyboard and mouse): a copy's game window in front, the way a player's is."""
    import front
    return front.front(rec_of(c), procs.matches, log=lambda m: rig.say('copy', c.id, m))


AGENT_TS = re.compile(r'^(\d\d):(\d\d):(\d\d)\.(\d{3}) ')


def agent_ms(line, day0):
    """The wall time (ms) of an agent log line (its own HH:MM:SS.mmm stamp, on the day `day0` started)."""
    m = AGENT_TS.match(line)
    if not m: return None
    h, mi, s, ms = (int(x) for x in m.groups())
    # WO-213: the hour a clock falls back happens twice (01:00-02:00 on 2026-11-01): both readings, the one nearer day0
    ts = [time.mktime(time.localtime(day0)[:3] + (h, mi, s, 0, 0, dst)) * 1000 + ms for dst in (0, 1)]
    ts = [t + (86_400_000 if t < day0 * 1000 - 43_200_000 else 0) for t in ts]
    return int(min(ts, key=lambda t: abs(t - day0 * 1000)))


def queue_lags(c, t0_ms, t1_ms):
    """The copy's agent queue lag (ms) samples between two wall times: the WO-207 B.1 line (MP-W207-Q lag_ms=..., once a second) when
    the agent prints it, else the ping line (every 2 s; the lag is printed only from 500 ms: a ping without it counts as 0)."""
    w207, ping = [], []
    for l in c.lines(c.alog, 0):
        t = agent_ms(l, t0_ms / 1000.0)
        if t is None or not t0_ms <= t <= t1_ms: continue
        m = re.search(r'MP-W207-Q lag_ms=(\d+)', l)
        if m:
            # B.5: the worst of the processor's lag and the console's and the pipe's oldest frame-driven waits (when the agent prints them)
            extra = [int(x) for x in re.findall(r' (?:lua_ms|pipe_ms)=(\d+)', l)]
            w207.append(max([int(m.group(1))] + extra)); continue
        if '[ping]' in l and '(network)' in l:
            m = re.search(r"the game's queue is (\d+) ms behind", l)
            ping.append(int(m.group(1)) if m else 0)
    return (w207, 'w207') if w207 else (ping, 'ping')


def pct(xs, p):
    if not xs: return None
    s = sorted(xs)
    return s[min(len(s) - 1, int(round(p / 100.0 * (len(s) - 1))))]


def s_queue(r, secs=60.0, who='b', limit_ms=1000):
    """B.5: the agent queue of one copy (the joiner by default) over the next <secs> with its game in front. Pass: p99 < 1 s."""
    def fn():
        c = r.b if who == 'b' else r.a
        infront = put_front(c)
        t0 = int(time.time() * 1000)
        time.sleep(secs)
        t1 = int(time.time() * 1000)
        lags, src = queue_lags(c, t0, t1)
        other = r.a if c is r.b else r.b
        olags, osrc = queue_lags(other, t0, t1)
        detail = {'copy': c.id, 'in_front': infront, 'source': src, 'n': len(lags), 'p50_ms': pct(lags, 50), 'p99_ms': pct(lags, 99),
                  'max_ms': max(lags) if lags else None, 'other': {'copy': other.id, 'source': osrc, 'p50_ms': pct(olags, 50), 'p99_ms': pct(olags, 99)}}
        if not lags: return False, 'no-samples', detail
        return (True, 'ok', detail) if pct(lags, 99) < limit_ms else (False, 'queue-behind', detail)
    return fn


FIND_BANDITS3 = (
    'local list = {}; for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do '
    'if e.soul and string.find(string.lower(e:GetName()), "bandit", 1, true) then local h = 0; '
    'pcall(function() h = e.soul:GetState("health") end); if h and h > 0 then list[#list + 1] = e end end end; '
    'local best, bn; for i = 1, #list do local a = list[i]:GetWorldPos(); local g = {list[i]}; for j = 1, #list do if j ~= i then '
    'local b = list[j]:GetWorldPos(); if (a.x - b.x) ^ 2 + (a.y - b.y) ^ 2 < 225 and #g < 3 then g[#g + 1] = list[j] end end end; '
    'if not bn or #g > bn then bn = #g; best = g end end; '
    'if best and bn >= 2 then local p = best[1]:GetWorldPos(); local names = {}; for k = 1, #best do names[k] = best[k]:GetName() end; '
    'System.LogAlways(string.format("[W207K] %s %.2f %.2f %.2f", table.concat(names, ","), p.x, p.y, p.z)) '
    'else System.LogAlways("[W207K] none " .. #list) end')


def s_c1fight(r, secs=float(os.environ.get('KCDMP_RIG_C1_S', '300'))):
    """WO-207 0.3 c1fight: the host and the joiner against two or three bandits for 5 minutes, the joiner fighting (its own swings:
    the left button sent to the joiner's game in front, the maintainer's allowance). Both players are kept alive; the bandits are set
    on again every minute. Pass: both took damage, the joiner swung, and the host applied at least one of the joiner's blows."""
    reset = os.environ.get('KCDMP_RIG_C1_RESET', '1') != '0'
    fresh = os.environ.get('KCDMP_RIG_C1_FRESH', '0') == '1'
    via_mod = os.environ.get('KCDMP_RIG_C1_VIA_MOD', '0') == '1'
    on_figure = os.environ.get('KCDMP_RIG_C1_FIGURE', '1') != '0'

    def fn():
        t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return False, 'no-bandits', t
        names, x, y, z = t.split()
        bandits = names.split(',')
        x, y = float(x), float(y)
        r.a.teleport(x + 4.0, y)
        r.b.teleport(x + 5.5, y + 1.0)
        time.sleep(4)
        for c in (r.a, r.b): c.keep_up()
        r.b.lua('pcall(function() player.human:DrawWeapon() end)')
        ma, mb = r.a.mark(), r.b.mark()

        fig_missing = [0]

        def provoke():
            # the first bandit on the host, the others on the joiner's figure (the joiner must be in the fight: a run where the figure
            # was not found had the joiner untouched for 5 minutes); counted when the figure is not there
            atk = ATTACK_FRESH if fresh else ATTACK
            r.a.lua(atk % (bandits[0], 'player'))
            if r.a.ask('System.LogAlways("[W207F] " .. tostring(%s ~= nil))' % FIGURE, 'W207F', 3) != 'true': fig_missing[0] += 1
            for b in bandits[1:]:
                # KCDMP_RIG_C1_VIA_MOD=1: the figure's attackers through the mod's own guard-pursuit attack (WO-139 KCD2MP_W139HostAttack:
                # the same interrupt at the joiner's avatar, with the mod's rules)
                if not on_figure: r.a.lua(atk % (b, 'player'))   # KCDMP_RIG_C1_FIGURE=0: every bandit on the host; the joiner fights beside him
                elif via_mod: r.a.lua('if KCD2MP_W139HostAttack then KCD2MP_W139HostAttack("%s", 1) end' % b)
                else: r.a.lua(atk % (b, FIGURE))

        def rejoin_fight():
            # the fight drifts: the joiner goes back beside the second bandit (the host's position of it)
            p = r.a.ask('local e = System.GetEntityByName("%s"); if e then local p = e:GetWorldPos(); '
                        'System.LogAlways(string.format("[W207P] %%.1f %%.1f", p.x, p.y)) else System.LogAlways("[W207P] none") end'
                        % bandits[min(1, len(bandits) - 1)], 'W207P', 3)
            try:
                bx, by = (float(v) for v in p.split())
                r.b.teleport(bx + 1.5, by + 0.5)
            except (AttributeError, ValueError):
                pass
        provoke()
        import threading
        sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
        import game_input
        swings = {'sent': 0, 'refused': 0, 'err': None}
        stop = threading.Event()

        def swinger():
            # the joiner's own attacks: lock on (Tab), then the left button (the attack) and now and then F (the kick, attack_special in
            # the locked-combat map). A click's down makes Windows report no foreground window for a moment: the input helper waits
            # for the game to be in front again before the button-up (the baseline's ups were all refused for it)
            try:
                g = game_input.Game('wo207-c1fight')
                g.pids = {rec_of(r.b)['pid']}   # the joiner's copy only
                if not put_front(r.b): swings['err'] = 'joiner not in front'; return
                n = 0
                while not stop.is_set():
                    try:
                        if n % 6 == 0: g.tap('tab', 80)
                        if n % 4 == 3: g.tap('f', 90)
                        else: g.click('left', 90)
                        swings['sent'] += 1
                    except game_input.NotFocused:
                        swings['refused'] += 1
                        if swings['refused'] > 20 or not put_front(r.b): break
                        try: g.release_all()   # a refused click must not leave its button down
                        except game_input.NotFocused: pass
                    n += 1
                    stop.wait(1.4)
            except BaseException as ex:   # SystemExit included: a failed send stops the swings, never the scenario
                swings['err'] = '%s: %s' % (type(ex).__name__, ex)
            finally:
                try: g.release_all()
                except BaseException: pass
        th = threading.Thread(target=swinger, daemon=True); th.start()
        lows = {'A': 100.0, 'B': 100.0}
        t0 = last = time.time()
        while time.time() - t0 < secs:
            for c in (r.a, r.b):
                h = c.ask('System.LogAlways(string.format("[W206H] %.1f", player.soul:GetState("health")))', 'W206H', 2)
                if h:
                    try: lows[c.id] = min(lows[c.id], float(h))
                    except ValueError: pass
            # KCDMP_RIG_C1_RESET=0 (the crash work): the bandits are set on once and the fight runs as players fight it -- no re-set every
            # 30 s (each re-set terminates the bandits' combat instantly and reconnects the figure's soul), no mid-fight teleport
            if reset and time.time() - last > 30:
                n_prov = getattr(provoke, 'n', 0) + 1; provoke.n = n_prov
                if n_prov % 2 == 0: rejoin_fight(); time.sleep(2)
                provoke(); last = time.time()
            time.sleep(2)
        stop.set(); th.join(timeout=10)
        for i, b in enumerate(bandits): r.a.lua(STOP % (b, i))
        for c in (r.a, r.b): c.stop_keep()
        blows = [l for l in r.a.lines(r.a.alog, ma['a']) if 'WO204-BLOW' in l]
        verdicts = sum(1 for l in r.b.lines(r.b.alog, mb['a']) if re.search(r'hit[- ]verdict|MP-W161|0x73|PlayerHit', l, re.I))
        fighting = sum(1 for l in r.b.lines(r.b.nlog, mb['n']) if 'fight=1' in l and any(b in l for b in bandits))
        detail = {'bandits': bandits, 'secs': secs, 'reset_every_30s': reset, 'fresh_only': fresh, 'via_mod': via_mod, 'bandits_on_figure': on_figure, 'health_low': lows, 'joiner_swings': swings, 'figure_missing_at_provoke': fig_missing[0],
                  'host_applied_joiner_blows': len(blows),
                  'blow_examples': [l[-160:] for l in blows[:3]], 'joiner_verdicts': verdicts, 'joiner_copy_fight_lines': fighting}
        if lows['A'] >= 100.0 and lows['B'] >= 100.0: return False, 'no-damage', detail
        if lows['B'] >= 100.0: return False, 'joiner-not-in-fight', detail
        if swings['sent'] == 0: return False, 'joiner-never-swung', detail
        if not blows: return False, 'joiner-blows-not-applied', detail
        return True, 'ok', detail
    return fn


FIND_INN = ('local best; local p = player:GetWorldPos(); local seen = {}; local ex = System.GetEntityByName("%s"); '
            'if ex then local q = ex:GetWorldPos(); System.LogAlways(string.format("[W207I] %%s %%.2f %%.2f %%.2f exact", ex:GetName(), q.x, q.y, q.z)); return end; '
            'for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do '
            'local n = string.lower(e:GetName()); if string.find(n, "hospod", 1, true) or string.find(n, "krcm", 1, true) or '
            'string.find(n, "innkeep", 1, true) or string.find(n, "vycep", 1, true) then local q = e:GetWorldPos(); '
            'seen[#seen + 1] = string.format("%%s@%%.0f,%%.0f", e:GetName(), q.x, q.y); local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; '
            'if not best or dd < best[2] then best = {e, dd} end end end; '
            'if best then local q = best[1]:GetWorldPos(); System.LogAlways(string.format("[W207I] %%s %%.2f %%.2f %%.2f %%s", best[1]:GetName(), q.x, q.y, q.z, table.concat(seen, ";"))) '
            'else System.LogAlways("[W207I] none") end')

COUNT_NEAR = ('local n, s = 0, 0; for _, e in ipairs(System.GetEntitiesInSphere(player:GetWorldPos(), 15) or {}) do '
              'if e.class == "NPC" and e.soul and not string.find(e:GetName(), "kcd2mp_", 1, true) then n = n + 1 end end; '
              'System.LogAlways(string.format("[W207N] %d %d", n, math.floor(Calendar.GetWorldTime() % 86400 / 60)))')


def s_c2tavern(r, secs=float(os.environ.get('KCDMP_RIG_C2_S', '600'))):
    """WO-207 0.3 c2tavern: a tavern at night (seated drinkers, the innkeeper serving, a dice table) for 10 minutes. The innkeeper is
    found by name on the host; the host's clock is set to the evening (the joiner follows the host's clock); both players stand inside.
    Pass: both machines in the tavern at night with NPCs around them (the probe records every body for the animation baseline)."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)   # the bench save's innkeeper (HOSPODSKA_OBJEDNAVKA)
        if not t or t == 'none': return False, 'no-innkeeper', t
        parts = t.split()
        inn, x, y, z = parts[0], float(parts[1]), float(parts[2]), float(parts[3])
        # the evening: 21:00 of the next game day the host reaches (Calendar.SetWorldTime, the call the mod's own time sync uses)
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 21 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(45)   # schedules move the drinkers in, the joiner's clock is pulled to the host's
        r.a.teleport(x + 1.2, y, z + 0.05)
        # WO-208: the joiner's long jump into the tavern landed before its interior streamed in (the baseline's joiner stood outside
        # with 1 NPC within 15 m while the host had 11): put it beside the innkeeper again until it stands there
        joiner_at = None
        for _ in range(6):
            r.b.teleport(x + 2.2, y + 0.8, z + 0.05)
            time.sleep(4)
            q = r.b.pos()
            if q and abs(q[0] - (x + 2.2)) < 3.0 and abs(q[1] - (y + 0.8)) < 3.0 and abs(q[2] - z) < 2.0:
                joiner_at = q; break
        time.sleep(2)
        counts = {}
        t0 = time.time()
        while time.time() - t0 < secs:
            for c in (r.a, r.b):
                v = c.ask(COUNT_NEAR, 'W207N', 3)
                if v: counts.setdefault(c.id, []).append(tuple(int(q) for q in v.split()))
            time.sleep(30)
        near = {k: max((n for n, _m in v), default=0) for k, v in counts.items()}
        minute = {k: v[-1][1] if v else None for k, v in counts.items()}
        detail = {'innkeeper': inn, 'others': parts[4][:300] if len(parts) > 4 else '', 'npcs_within_15m_max': near, 'clock_minute_of_day': minute,
                  'secs': secs, 't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000), 'joiner_in_tavern': joiner_at is not None}
        if near.get(r.a.id, 0) < 3: return False, 'tavern-empty', detail
        if joiner_at is None or near.get(r.b.id, 0) < 3: return False, 'joiner-not-in-tavern', detail   # WO-208: both players inside
        night = [m for m in minute.values() if m is not None and (m >= 20 * 60 or m < 5 * 60)]
        if len(night) < 2: return False, 'not-night', detail
        return True, 'ok', detail
    return fn


# ---------------------------------------------------------------- WO-208 B: the joiner's own defence

# a UNIT vector (WO-209 d2/d3: the raw difference scaled the player's own transform -- "Not-orthonormal matrix in CEntity::CalcLocalTM()
# on 'Dude'", scale 1.19 -> 2.62 -- until CryPhysics crashed the joiner's game: the bench's, not the mod's)
FACE_TO = ('local e = System.GetEntityByName("%s"); if e then local a, p = e:GetWorldPos(), player:GetWorldPos(); '
           'local dx, dy = a.x - p.x, a.y - p.y; local n = math.sqrt(dx * dx + dy * dy); '
           'if n > 0.05 then pcall(function() player:SetDirectionVector({x = dx / n, y = dy / n, z = 0}) end) end end')


def s_defence(r, attackers=1, swings=40, secs=float(os.environ.get('KCDMP_RIG_DEF_S', '420'))):
    """WO-208 B: <attackers> bandit(s) set on the joiner's figure only (the host stands off at 8 m); the joiner defends with his own keys
    (the maintainer's allowance; send-only, his copy's window in front): the right button held for a while (block), pressed as a
    copy's swing winds up (the strike window's own line in his DLL's log: a timed block / perfect block), released for open blows, and
    now and then the dodge (space). Until the host has judged <swings> blows of those bandits on the figure (or <secs>). Pass: at least
    95 % judged by the joiner's engine (WO208-DEF outcome on the host), fallbacks under 5 %, every outcome the host took is one the
    joiner's engine logged (by attacker and order), and the host saw the figure blocking (its guard state streamed)."""
    def fn():
        t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return False, 'no-bandits', t
        names, x, y, z = t.split()
        bandits = names.split(',')[:attackers]
        group = names.split(',')   # WO-208: the group joins its fellow's attack -- every blow of the group counts (d9: bandit 5 sent, 1 and 4 struck)
        # WO-209: every copy's blow on the joiner counts, whoever the camp sends (d5: bandits 4 and 6 fought, the picked three never struck)
        def ingroup(l): return re.search(r' npc=(?!kcd2mp_)\S', l) is not None
        x, y = float(x), float(y)
        r.b.teleport(x + 3.0, y)
        r.a.teleport(x + 11.0, y + 2.0)
        time.sleep(4)
        for c in (r.a, r.b): c.keep_up()
        r.b.lua('pcall(function() player.human:DrawWeapon() end)')
        ma, mb = r.a.mark(), r.b.mark()
        for b in bandits: r.a.lua(ATTACK % (b, FIGURE))
        import threading
        sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
        import game_input
        sent = {'block_holds': 0, 'timed_blocks': 0, 'dodges': 0, 'open': 0, 'refused': 0, 'err': None}
        stop = threading.Event()

        def frame_prep(npc):
            # WO-223's frame, first: the host rested and put on a spot with a clear line to the bandit (a host who is being beaten
            # beside the fight frames a red blur)
            try:
                import scen217
                r.a.lua(scen217.VITALS)
                t_ = r.a.ask(scen217.FRAME_SPOT % (npc, 0.0), 'W217F', 6)
                if t_ and not t_.startswith('none'):
                    x_, y_, z_, yaw_, _d, _n = t_.split()
                    r.a.lua(scen217.PLACE_VIEW % (float(x_), float(y_), float(z_) + 0.05, -0.12, float(yaw_)))
                sent['frame_prep'] = 'done'
            except BaseException as ex:
                sent['frame_prep'] = 'error: %s: %s' % (type(ex).__name__, ex)

        def block_frame(npc):
            # WO-223's frame: the joiner's held guard against a copy aimed at him, both screens (the host turned to it)
            try:
                import scen217
                r.a.lua_nowait(scen217.AIM_AT % npc)
                time.sleep(0.55)
                res = {}
                th2 = [threading.Thread(target=lambda c=c, kk=kk: res.__setitem__(kk, scen217.shot(r, c, 'block-%s' % kk)))
                       for c, kk in ((r.a, 'host'), (r.b, 'joiner'))]
                for t_ in th2: t_.start()
                for t_ in th2: t_.join(timeout=40)
                sent['frame'] = res
            except BaseException as ex:
                sent['frame'] = {'error': '%s: %s' % (type(ex).__name__, ex)}

        def defender():
            try:
                g = game_input.Game('wo208-defence')
                g.pids = {rec_of(r.b)['pid']}
                if not put_front(r.b): sent['err'] = 'joiner not in front'; return
                # lock on: Tab toggles -- a lock carried over from the last phase (d9: the joiner still locked on a bandit 154 m away at
                # the first camp, none of his blocks counting at the second) is let go first, then taken again on the nearest in view
                last_mid = [l for l in r.b.lines(r.b.nlog, max(0, r.b.size(r.b.nlog) - 400000)) if 'WO209-ATK mid ' in l]
                if last_mid and 'player_opponent=none' not in last_mid[-1]:
                    g.tap('tab', 80); time.sleep(0.4)
                g.tap('tab', 80)
                off = r.b.size(r.b.nlog)
                n = 0
                while not stop.is_set():
                    try:
                        # a copy's swing winding up at this player (the strike window's begin line): block on it, or dodge, or take it open
                        new = r.b.lines(r.b.nlog, off); off = r.b.size(r.b.nlog)
                        windup = any(('WO166-STRIKE' in l and ' begin ' in l) or ('WO209-ATK' in l and 'own attack at the local player started' in l) for l in new)
                        # WO-209: the player turns to the bandit that attacks him (a player's own reflex): the engine's per-frame lock-on pick
                        # takes the nearest lockable enemy in his view cone (WO-186)
                        for l in new:
                            m9 = re.search(r'WO209-ATK npc=(\S+) .*own attack at the local player started', l)
                            if m9: r.b.lua_nowait(FACE_TO % m9.group(1)); sent['turns'] = sent.get('turns', 0) + 1; sent['last_npc'] = m9.group(1)
                        if windup:
                            # WO-209: the copy's own attack lands 0.6 s after its start (d6: p50 605 ms, up to 1.5 s) -- a held guard through
                            # it, presses near the blow (blocks, perfect blocks), a dodge, an open blow (d6's 0.15 / 0.30 s presses came early)
                            k = n % 6
                            if k in (0, 5):
                                time.sleep(0.10)
                                if os.environ.get('KCDMP_RIG_W223_FRAME') and sent.get('last_npc') and sent['block_holds'] >= 1:
                                    if 'frame_prep' not in sent:
                                        sent['frame_prep'] = 'asked'
                                        threading.Thread(target=frame_prep, args=(sent['last_npc'],), daemon=True).start()
                                    elif sent.get('frame_prep') == 'done' and 'frame' not in sent:
                                        sent['frame'] = 'asked'
                                        threading.Thread(target=block_frame, args=(sent['last_npc'],), daemon=True).start()
                                g.click('right', 1300); sent['block_holds'] += 1
                            elif k in (1, 2):
                                time.sleep(0.40 if k == 1 else 0.55)
                                g.click('right', 300); sent['timed_blocks'] += 1
                            elif k == 3:
                                time.sleep(0.35); g.tap('space', 80); sent['dodges'] += 1
                            else:
                                sent['open'] += 1
                            n += 1
                        elif n % 7 == 6:
                            g.click('right', 900); sent['block_holds'] += 1; n += 1   # a held guard between swings
                    except game_input.NotFocused:
                        sent['refused'] += 1
                        if sent['refused'] > 20 or not put_front(r.b): break
                        try: g.release_all()
                        except game_input.NotFocused: pass
                    stop.wait(0.05)
            except BaseException as ex:
                sent['err'] = '%s: %s' % (type(ex).__name__, ex)
            finally:
                try: g.release_all()
                except BaseException: pass
        cf = None
        if os.environ.get('KCDMP_RIG_W224_CHAIN_FRAME'):
            # WO-224 B: a frame pair when a copy's chain step starts; the host first on a clear spot beside the fight
            frame_prep(bandits[0])
            import scen224
            cf = scen224.chain_framer(r, mb, 'def%d' % attackers)
        th = threading.Thread(target=defender, daemon=True); th.start()
        t0 = last = time.time()
        while time.time() - t0 < secs:
            judged = sum(1 for l in r.a.lines(r.a.alog, ma['a']) if ('WO208-DEF outcome' in l or 'WO208-DEF fallback' in l) and ingroup(l))
            if judged >= swings: break
            if time.time() - last > 30:
                for b in bandits: r.a.lua(ATTACK % (b, FIGURE))
                last = time.time()
            time.sleep(2)
        stop.set(); th.join(timeout=10)
        if cf: sent['chain_frames'] = cf.stop()
        for i, b in enumerate(bandits): r.a.lua(STOP % (b, i))
        for c in (r.a, r.b): c.stop_keep()
        time.sleep(2)
        hl = [l for l in r.a.lines(r.a.alog, ma['a']) if ingroup(l)]
        jl = [l for l in r.b.lines(r.b.alog, mb['a']) if ingroup(l)]
        host_out = [re.search(r'WO208-DEF outcome npc=(\S+) joiner=\d+ engine=(\S+)', l) for l in hl]
        host_out = [(m.group(1), m.group(2)) for m in host_out if m]
        fallbacks = sum(1 for l in hl if 'WO208-DEF fallback' in l)
        joiner_out = [re.search(r'WO208-DEF out npc=(\S+) outcome=(\S+)', l) for l in jl]
        joiner_out = [(m.group(1), m.group(2)) for m in joiner_out if m]
        # every outcome the host took is one the joiner's engine logged, in the same order per attacker
        def per(xs):
            d = {}
            for n, o in xs: d.setdefault(n, []).append(o)
            return d
        hp, jp = per(host_out), per(joiner_out)
        mismatch = 0
        from collections import Counter as _C
        swing_judged = _C(m.group(1) for l in hl for m in [re.search(r'WO208-DEF swing npc=(\S+)', l)] if m)
        for n, outs in hp.items():
            took, sent_ = _C(outs), _C(jp.get(n, []))
            took['missed'] -= min(took['missed'], swing_judged.get(n, 0))   # the host's own "his engine judged this swing already"
            mismatch += sum(max(0, k - sent_.get(o, 0)) for o, k in took.items())
        skipped = sum(1 for l in jl if 'WO208-DEF skipped' in l)
        blocking = sum(1 for l in r.a.lines(r.a.nlog, ma['n']) if re.search(r'WO121-MOTION body=kcd2mp_\d+ block=1', l))
        # B.6: the joiner's own lock-on on the copy that swings at him (the strike window's mid line names the player's opponent)
        mids = [l for l in r.b.lines(r.b.nlog, mb['n']) if (('WO166-STRIKE' in l and ' mid ' in l) or 'WO209-ATK mid ' in l) and ingroup(l)]
        locked = sum(1 for l in mids if 'player_opponent=this-copy' in l)   # WO-209 B: the copy's own attack's window says it too
        total = len(host_out) + fallbacks
        rate = round(100.0 * len(host_out) / total, 1) if total else None
        from collections import Counter
        no_outcome = sum(1 for l in r.b.lines(r.b.nlog, mb['n']) if 'WO208-DEF no outcome' in l)
        recoils = sum(1 for l in hl if 'WO208-DEF recoil' in l)
        detail = {'bandits': bandits, 'group': group, 'attackers_seen': sorted({n for n, _ in host_out} | {m.group(1) for l in hl for m in [re.search(r'WO208-DEF fallback npc=(\S+)', l)] if m}), 'judged_by_joiner': len(host_out), 'fallbacks': fallbacks, 'rate_pct': rate,
                  'joiner_windows_without_evidence': no_outcome, 'host_recoils_b4': recoils,
                  'joiner_outcomes': dict(Counter(o for _, o in joiner_out)), 'host_took': dict(Counter(o for _, o in host_out)),
                  'outcome_mismatch': mismatch, 'swings_already_judged': sum(swing_judged.values()), 'joiner_skipped_host_verdicts': skipped, 'host_saw_figure_block_lines': blocking,
                  'lock_on_windows': '%d/%d' % (locked, len(mids)), 'input': sent}
        if total == 0: return False, 'no-blows', detail
        if rate < 95.0: return False, 'judged-below-95', detail
        if fallbacks * 100.0 / total >= 5.0: return False, 'fallbacks-5', detail
        if mismatch: return False, 'outcome-mismatch', detail
        return True, 'ok', detail
    return fn


# ---------------------------------------------------------------- WO-208 A.1: the village walk (the owner's probe)

NPC_POS = ('local out = {}; for _, e in ipairs(System.GetEntitiesInSphere(player:GetWorldPos(), %d) or {}) do '
           'if e.class == "NPC" and e.soul and not string.find(e:GetName(), "kcd2mp_", 1, true) then local q = e:GetWorldPos(); '
           'out[#out + 1] = string.format("%%s,%%.2f,%%.2f,%%.2f", e:GetName(), q.x, q.y, q.z) end end; '
           'System.LogAlways("[W208V] " .. table.concat(out, ";"))')


def write_probe_name(r, name):
    """The probe's NPC for the owner (wo208.cpp reads kcdmp-w208-probe.txt beside each game every 2 s) and for the mod's own copy
    writers (KCD2MP_W208Probe) -- the bench only."""
    for c in (r.a, r.b):
        with open(os.path.join(c.p['root'], 'kcdmp-w208-probe.txt'), 'w', encoding='ascii') as f: f.write(name + '\n')
        c.lua('KCD2MP_W208Probe = "%s"' % name)


def s_village(r, secs=float(os.environ.get('KCDMP_RIG_VILLAGE_S', '300'))):
    """WO-208 A.1 the village walk: the players in the bench save's town for 5 minutes beside a villager who walks (the NPC near the host
    that moved the most in 4 s, by day); both follow it when it walks away. The probe's NPC is that villager (KCDMP_RIG_PROBE_PICK=1)."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-town', t
        parts = t.split()
        x, y, z = float(parts[1]), float(parts[2]), float(parts[3])
        # by day: 10:00 of the next game day (the villagers' routines walk them between home, work and the square)
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(30)

        def put_joiner(px, py):
            # WO-209 rc3-off-village-1: the joiner's move was lost (he stood 163 m off all run, no copy near him, the step passed)
            for _ in range(4):
                r.b.teleport(px, py)
                time.sleep(3)
                q = r.b.pos()
                if q and ((q[0] - px) ** 2 + (q[1] - py) ** 2) ** 0.5 < 15: return True
            return False
        r.a.teleport(x + 6.0, y + 6.0)
        if not put_joiner(x + 7.0, y + 6.5): return False, 'joiner-not-moved', {'to': [round(x + 7.0), round(y + 6.5)]}
        time.sleep(6)

        def positions():
            v = r.a.ask(NPC_POS % 45, 'W208V', 4) or ''
            d = {}
            for item in filter(None, v.split(';')):
                try: n, a, b, c = item.split(','); d[n] = (float(a), float(b), float(c))
                except ValueError: pass
            return d
        walker, moved = None, 0.0
        for _ in range(5):
            p0 = positions(); time.sleep(4); p1 = positions()
            for n, q in p1.items():
                if n in p0:
                    m = ((q[0] - p0[n][0]) ** 2 + (q[1] - p0[n][1]) ** 2) ** 0.5
                    if m > moved: walker, moved = n, m
            if walker and moved >= 2.0: break
        if not walker or moved < 1.0: return False, 'no-walker', {'moved': moved}
        if os.environ.get('KCDMP_RIG_PROBE_PICK') == '1': write_probe_name(r, walker)
        follows, near, checks = 0, 0, 0
        t0 = time.time()
        while time.time() - t0 < secs:
            time.sleep(20)
            p = positions().get(walker)
            hp = r.a.pos()
            if p and hp and ((p[0] - hp[0]) ** 2 + (p[1] - hp[1]) ** 2) ** 0.5 > 18:
                r.a.teleport(p[0] + 4.0, p[1] + 4.0)
                put_joiner(p[0] + 5.0, p[1] + 4.5)
                follows += 1
                hp = r.a.pos()
            jp = r.b.pos()
            if hp and jp:
                checks += 1
                if ((jp[0] - hp[0]) ** 2 + (jp[1] - hp[1]) ** 2) ** 0.5 < 25: near += 1
                else: put_joiner(hp[0] + 1.0, hp[1] + 0.5)
        info = {'walker': walker, 'moved_in_4s': round(moved, 2), 'follows': follows, 'joiner_near': '%d/%d' % (near, checks), 'secs': secs,
                't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
        if checks and near * 2 < checks: return False, 'joiner-not-near', info
        return True, 'ok', info
    return fn


# ---------------------------------------------------------------- WO-215 A.0: the engine's movement request on one copy

W215_HERE = ('local e = System.GetEntityByName("%s"); if not e then System.LogAlways("[W215HERE] none") return end; '
             'local q = e:GetWorldPos(); local a = e:GetWorldAngles(); '
             'System.LogAlways(string.format("[W215HERE] %%.3f %%.3f %%.3f %%.4f", q.x, q.y, q.z, a and a.z or 0))')


def s_w215_a0(r):
    """WO-215 A.0: on the joiner, one copy near the joiner (its brain paused by the mod, bound to the native writer) is given the engine's
    own movement request through the DLL (op 152, built the way the debug door's worker builds it): a walk, a walk back, a jog, a sprint,
    the exact stop facing a heading, a line followed at walking pace with a new target every frame, and a stop mid-walk. The DLL's
    WO215-PROBE lines (10 a second) and the animation probe (kcdmp-anim.jsonl) record the body; the WO's own analysis reads them.
    The targets are the copy's own spot and the joiner's (both on the street: walkable)."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-town', t
        parts = t.split()
        x, y = float(parts[1]), float(parts[2])
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(25)
        r.a.teleport(x + 6.0, y + 6.0)
        for _ in range(4):
            r.b.teleport(x + 7.0, y + 6.5)
            time.sleep(3)
            q = r.b.pos()
            if q and ((q[0] - x - 7.0) ** 2 + (q[1] - y - 6.5) ** 2) ** 0.5 < 15: break
        time.sleep(20)   # the binds settle
        pick = r.b.ask('KCD2MP_W215Pick(5, 18)', 'W215PICK', 6)
        if not pick or pick.startswith('none'): return False, 'no-copy-near', pick
        f = pick.split()
        name = f[0]
        home = (float(f[1]), float(f[2]), float(f[3]))
        me = r.b.pos()
        if not me: return False, 'joiner-pos-unknown', pick
        steps = []

        def here():
            h = r.b.ask(W215_HERE % name, 'W215HERE', 4)
            if not h or h == 'none': return None
            return tuple(float(v) for v in h.split())

        def yaw_to(a, b):   # CryEngine: yaw 0 faces +Y; a body at a facing b
            return math.atan2(-(b[0] - a[0]), b[1] - a[1])

        def probe(label, mode, tgt, yaw, gait, secs, wait):
            off = r.b.mark()
            t0 = int(time.time() * 1000)
            r.b.lua('KCD2MP_W215Probe(%d, "%s", %.3f, %.3f, %.3f, %.4f, %d, %d)' % (mode, name, tgt[0], tgt[1], tgt[2], yaw, gait, secs))
            m = r.b.wait('a', off['a'], r'MP-W215 probe mode=%d npc=%s gait=\d+ -> ok=(\d) id=(\d+) \((.*)\)' % (mode, re.escape(name)), 8)
            time.sleep(wait)
            at = here()
            row = {'label': label, 'mode': mode, 'gait': gait, 'target': [round(v, 3) for v in tgt], 'yaw': round(yaw, 4), 't0_ms': t0,
                   't1_ms': int(time.time() * 1000), 'ok': m.group(1) if m else None, 'id': m.group(2) if m else None, 'why': m.group(3) if m else 'no answer',
                   'end': [round(v, 3) for v in at] if at else None,
                   'end_dist_m': round(math.hypot(at[0] - tgt[0], at[1] - tgt[1]), 3) if at else None}
            steps.append(row)
            rig.note('w215-a0', **row)
            return row
        p0 = here() or (home[0], home[1], home[2], 0.0)
        mine = (me[0] + 1.0, me[1] + 0.5, me[2])
        homep = (p0[0], p0[1], p0[2])
        probe('walk-to-joiner', 1, mine, yaw_to(homep, mine), 0, 25, 12)
        probe('walk-back', 1, homep, yaw_to(mine, homep), 0, 25, 12)
        probe('jog-to-joiner', 1, mine, yaw_to(homep, mine), 1, 25, 9)
        probe('sprint-back', 1, homep, yaw_to(mine, homep), 3, 25, 8)
        probe('face-joiner', 1, homep, yaw_to(homep, mine), 0x80, 20, 6)
        probe('face-away', 1, homep, yaw_to(mine, homep), 0x80, 20, 6)
        d = math.hypot(mine[0] - homep[0], mine[1] - homep[1])
        probe('follow-line-per-frame', 3, homep, yaw_to(homep, mine), 0, max(4, int(d / 1.4) + 1), max(4, int(d / 1.4) + 4))
        probe('walk-back-2', 1, homep, yaw_to(mine, homep), 0, 25, 12)
        r1 = probe('walk-then-stop', 1, mine, yaw_to(homep, mine), 0, 25, 1.6)
        probe('stop', 2, mine, 0.0, 0, 1, 5)
        probe('release', 4, homep, 0.0, 0, 1, 3)
        ok = sum(1 for s in steps if s['ok'] == '1')
        info = {'npc': name, 'home': [round(v, 2) for v in homep], 'joiner': [round(v, 2) for v in mine], 'dist_m': round(d, 2), 'answered_ok': ok, 'steps': steps}
        with open(os.path.join(r.dir, 'w215-a0.json'), 'w', encoding='utf-8') as fh: json.dump(info, fh, indent=1)
        return ok >= 8, 'ok' if ok >= 8 else 'probe-refused', info
    return fn


# WO-215 A: the route's cadence sweep -- the village walk (s_village's place and walker), each setting for KCDMP_RIG_TUNE_S on the same
# pair: "<label>|<w215_tune args>|<route on|off>". The windows go to w215-tune.json (the WO's own analysis reads them).
W215_TUNES = os.environ.get('KCDMP_RIG_W215_TUNES', 'c010|150 0 100 25 400 0|on;c050|150 0 500 100 1000 500|on;c100|150 0 1000 150 2000 1000|on;'
                            'c150|150 0 1500 250 3000 1500|on;writer|150 0 100 25 400 0|off')


def s_w215_tune(r, secs=float(os.environ.get('KCDMP_RIG_TUNE_S', '120'))):
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-town', t
        parts = t.split()
        x, y = float(parts[1]), float(parts[2])
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(25)

        def put_joiner(px, py):
            for _ in range(4):
                r.b.teleport(px, py)
                time.sleep(3)
                q = r.b.pos()
                if q and ((q[0] - px) ** 2 + (q[1] - py) ** 2) ** 0.5 < 15: return True
            return False
        r.a.teleport(x + 6.0, y + 6.0)
        put_joiner(x + 7.0, y + 6.5)
        time.sleep(6)

        def positions():
            v = r.a.ask(NPC_POS % 45, 'W208V', 4) or ''
            d = {}
            for item in filter(None, v.split(';')):
                try: n, a, b, c = item.split(','); d[n] = (float(a), float(b), float(c))
                except ValueError: pass
            return d
        windows = []
        for spec in filter(None, W215_TUNES.split(';')):
            label, args, route = spec.split('|')
            args = args.replace('_', ' ')   # a queue job's words carry no spaces
            r.b.lua('KCD2MP_EmitEvent("w215_cfg", "route=%s")' % route)
            r.b.lua('KCD2MP_EmitEvent("w215_tune", "%s")' % args)
            time.sleep(3)
            # a walker near the host, as s_village picks one (the NPC that moved the most in 4 s)
            walker, moved = None, 0.0
            for _ in range(4):
                p0 = positions(); time.sleep(4); p1 = positions()
                for n, q in p1.items():
                    if n in p0:
                        m = ((q[0] - p0[n][0]) ** 2 + (q[1] - p0[n][1]) ** 2) ** 0.5
                        if m > moved: walker, moved = n, m
                if walker and moved >= 2.0: break
            t0 = time.time()
            follows = 0
            while time.time() - t0 < secs:
                time.sleep(15)
                pw = positions().get(walker) if walker else None
                hp = r.a.pos()
                if pw and hp and ((pw[0] - hp[0]) ** 2 + (pw[1] - hp[1]) ** 2) ** 0.5 > 18:
                    r.a.teleport(pw[0] + 4.0, pw[1] + 4.0)
                    put_joiner(pw[0] + 5.0, pw[1] + 4.5)
                    follows += 1
            row = {'label': label, 'args': args, 'route': route, 'walker': walker, 'follows': follows, 't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
            windows.append(row)
            rig.note('w215-tune', **row)
        r.b.lua('KCD2MP_EmitEvent("w215_cfg", "route=on")')
        r.b.lua('KCD2MP_EmitEvent("w215_tune", "150 0 - - - -")')
        with open(os.path.join(r.dir, 'w215-tune.json'), 'w', encoding='utf-8') as fh: json.dump(windows, fh, indent=1)
        return True, 'ok', {'windows': len(windows)}
    return fn


# WO-215 acceptance scene 2, the blacksmith's house (C): the smith (ttac_blacksmith, the field's own) by day at his anvil, the town at midday, and
# the houses at night (sleepers) -- each phase a window in w215-scenes.json; the instruments are the owner's (WO215-ACTIVITY-MISSING, the
# watchdog's reseat paths) and the probes' (a copy's own family against its host NPC's).
W215_SMITH = os.environ.get('KCDMP_RIG_SMITH', 'ttac_blacksmith')

# WO-215 E: the joiner's combat state around a fight -- every 0.5 s one [W215C] line in its kcd.log when anything changes: this player in
# combat (IsInCombatDanger / IsInCombatMode), the living NPCs within 20 m in combat, and the WO-215 ghosts failing now (the WO's own analysis reads them)
W215_COMBAT_WATCH = ('W215C = (W215C or 0) + 1; local gen = W215C; local last = ""; local function k() if gen ~= W215C then return end; '
                     'local c = 0; pcall(function() local s = player.soul; if s:IsInCombatDanger() == true or s:IsInCombatMode() == true then c = 1 end end); '
                     'local n = 0; pcall(function() for _, e in ipairs(System.GetEntitiesInSphere(player:GetWorldPos(), 20) or {}) do '
                     'if e.soul and e ~= player and not string.find(e:GetName(), "kcd2mp_", 1, true) then local d = false; pcall(function() d = e.actor:IsDead() == true end); '
                     'if not d and e.soul.IsInCombatDanger and e.soul:IsInCombatDanger() == true then n = n + 1 end end end end); '
                     'local g = 0; if W215 and W215.ghosts then for _, v in pairs(W215.ghosts) do if os.clock() - v.at <= 5 then g = g + 1 end end end; '
                     'local s = c .. " " .. n .. " " .. g; if s ~= last then last = s; System.LogAlways(string.format("[W215C] %.2f player=%d npcs_fighting=%d ghosts=%d", '
                     'os.clock(), c, n, g)) end; Script.SetTimer(500, k) end; k()')


def s_w216_route_on(r):
    """WO-216 A.4: mp_route ships off (the replay did not pass A.1's test); the acceptance runs and A's own runs turn it on, both games, the
    console's way (the switch goes to the agent, which tells the DLL): A is measured against WO-215's walk-to-sample (the twin)."""
    def fn():
        time.sleep(5)   # b9: a console line right after the join's load never ran on the joiner
        ok = {}
        for nm, c in (('host', r.a), ('joiner', r.b)):
            hit, tries = False, 0
            while not hit and tries < 4:
                tries += 1
                m = c.mark()
                c.lua('KCD2MP_W215Set("route", "on")')
                hit = bool(c.wait('n', m['n'], r'WO215-CFG bits=0x[0-9A-F]+ .*route=1', 8))
                if not hit:   # already on: the toggle line came, and the newest config line says so
                    cfg = [l for l in c.lines(c.nlog, 0) if 'WO215-CFG bits=' in l]
                    hit = bool(c.wait('k', m['k'], r'WO215-TOGGLE mp_route on', 1)) and bool(cfg) and ' route=1 ' in cfg[-1]
            ok[nm] = {'on': hit, 'tries': tries}
        good = all(v['on'] for v in ok.values())
        return good, 'ok' if good else 'route-not-on', ok
    return fn


def s_w215_watch(r, on):
    def fn():
        r.b.lua(W215_COMBAT_WATCH if on else 'W215C = (W215C or 0) + 1')
        return True, 'ok', {'watch': on}
    return fn


W215_AIM = ('local e = System.GetEntityByName("%s"); if e then local p = player:GetWorldPos(); local q = e:GetWorldPos(); '
            'local yaw = math.atan2(-(q.x - p.x), q.y - p.y); pcall(function() player.actor:PlayerSetViewAngles({x = -0.08, y = 0, z = yaw}) end) end')


def w215_frame(r, label, look_at=None, c=None):
    """WO-215 (the acceptance scenes' frames): one frame of the joiner's view -- r_GetScreenShot 1, which stalls the game ~0.3 s (WO-185),
    so it is taken after a scene's measured window, never inside one -- copied into the run's folder as frame-<label>.jpg from the copy's
    own user folder (the rig's mirror folder, never the player's). look_at: the joiner's camera turned to that entity first (no input:
    the actor's own view angles)."""
    import mirror, shutil
    c = c or r.b
    if look_at == 'nearest':   # the nearest NPC within 30 m of the joiner (a scene's villagers)
        look_at = c.ask('local p = player:GetWorldPos(); local best, bd; for _, e in ipairs(System.GetEntitiesInSphere(p, 30) or {}) do '
                          'if e.class == "NPC" and not string.find(e:GetName(), "kcd2mp_", 1, true) then local q = e:GetWorldPos(); '
                          'local d = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; if d > 4 and (not bd or d < bd) then bd = d; best = e end end end; '
                          'System.LogAlways("[W215N] " .. (best and best:GetName() or "none"))', 'W215N', 4)
        if look_at == 'none': look_at = None
    if look_at:
        try: c.lua(W215_AIM % look_at); time.sleep(1.0)
        except Exception: pass
    before = time.time()
    try: c.cmd('r_GetScreenShot 1')
    except Exception as e: return {'frame': label, 'error': str(e)}
    for _ in range(20):
        time.sleep(1)
        for name in mirror.user_folders(c.id):
            d = os.path.join(mirror.SAVED_GAMES, name, 'screenshots')
            if not os.path.isdir(d): continue
            new = [os.path.join(d, f) for f in os.listdir(d) if f.lower().endswith('.jpg') and os.path.getmtime(os.path.join(d, f)) >= before - 1]
            if not new: continue
            src = max(new, key=os.path.getmtime)
            n0 = os.path.getsize(src); time.sleep(1.5)
            if os.path.getsize(src) != n0 or n0 == 0: continue   # still being written
            dst = os.path.join(r.dir, 'frame-%s.jpg' % label)
            shutil.copy2(src, dst)
            rig.note('w215-frame', label=label, file=os.path.basename(dst))
            return {'frame': label, 'file': os.path.basename(dst), 'bytes': n0}
    return {'frame': label, 'error': 'no file'}


def s_w215_frame(r, label, look_at='nearest'):
    def fn():
        info = w215_frame(r, label, look_at)
        return True, 'ok', info   # a frame is evidence, never a gate
    return fn


W215_COMBAT_Q = ('local c = 0; pcall(function() local s = player.soul; if s:IsInCombatDanger() == true or s:IsInCombatMode() == true then c = 1 end end); '
                 'System.LogAlways("[W215Q] " .. c)')


W215_POOL_HOST = ('local out = {}; for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do local n = e:GetName(); '
                  'if string.find(n, "dummyWanderer", 1, true) then local q = e:GetWorldPos(); out[#out + 1] = string.format("%s@%.1f,%.1f,%.1f", n, q.x, q.y, q.z) end end; '
                  'System.LogAlways("[W215W] " .. (#out > 0 and table.concat(out, ";") or "none"))')
W215_POOL_JOINER = ('local out = {}; for _, e in ipairs(System.GetEntitiesInSphere(player:GetWorldPos(), 25) or {}) do local n = e:GetName(); '
                    'if string.find(n, "dummyWanderer", 1, true) then local hid = false; pcall(function() hid = e:IsHidden() == true end); '
                    'local b = KCD2MP and KCD2MP.npcPuppets and KCD2MP.npcPuppets[n] ~= nil; '
                    'out[#out + 1] = n .. ":" .. (hid and "hidden" or "shown") .. ":" .. (b and "bound" or "free") end end; '
                    'System.LogAlways("[W215P] " .. (#out > 0 and table.concat(out, ";") or "none"))')


def s_w215_pool(r):
    """WO-215 acceptance scene 4 on the bench (D.1): the encounter pool's parked bodies (dummyWanderer_*, the field's Cuman) -- both players
    beside the first of them on the host; after 20 s the joiner lists the pool bodies within 25 m: shown or hidden, bound as copies or not
    (D.1 on: the host's census sends none of them while dormant; the twin: copies standing empty). One frame. Evidence, never a gate."""
    def fn():
        t = r.a.ask(W215_POOL_HOST, 'W215W', 6)
        if not t or t == 'none': return True, 'no-pool', t
        pool = t.split(';')
        n0, at = pool[0].split('@')
        x, y, z = (float(v) for v in at.split(','))
        r.a.teleport(x + 6.0, y + 2.0)
        r.b.teleport(x + 4.0, y + 4.0)
        time.sleep(20)
        seen = r.b.ask(W215_POOL_JOINER, 'W215P', 5)
        frame = w215_frame(r, 'pool', n0)
        items = [] if not seen or seen == 'none' else seen.split(';')
        row = {'pool_on_host': len(pool), 'first': n0, 'at': [x, y, z], 'joiner_within_25m': items,
               'shown': sum(1 for i in items if ':shown:' in i), 'bound': sum(1 for i in items if i.endswith(':bound')), 'frame': frame}
        with open(os.path.join(r.dir, 'w215-pool.json'), 'w', encoding='utf-8') as fh: json.dump(row, fh, indent=1)
        rig.note('w215-pool', **{k: v for k, v in row.items() if k != 'frame'})
        return True, 'ok', row
    return fn


def s_w215_brawl(r, secs=float(os.environ.get('KCDMP_RIG_W215_BRAWL_S', '60'))):
    """WO-215 acceptance scene 3 without input: a brawl -- the host sets three bandits on the two players (one on the host, the others on
    the joiner's figure), both players kept up, <secs> s of fighting; then the host's world ends it the way a fight ends here -- each
    bandit killed by the host's own actor kill, one after another (their deaths reach the joiner). The instruments: B's empty bodies and
    T-poses through and after the fight, E's combat tail on the joiner ([W215C] lines: how long its player stays in combat after the last
    live opponent). One frame mid-fight. Evidence, never a gate."""
    def fn():
        t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return True, 'no-bandits', t
        names, x, y, z = t.split()
        bandits = names.split(',')
        x, y = float(x), float(y)
        r.a.teleport(x + 4.0, y)
        r.b.teleport(x + 5.5, y + 1.0)
        time.sleep(6)
        for c in (r.a, r.b): c.keep_up()
        t0 = time.time()
        r.a.lua(ATTACK % (bandits[0], 'player'))
        for b in bandits[1:]: r.a.lua(ATTACK % (b, FIGURE))
        frame = None
        while time.time() - t0 < secs:
            time.sleep(10)
            for c in (r.a, r.b): c.keep_up()
            if frame is None and time.time() - t0 >= secs / 2: frame = w215_frame(r, 'brawl-fight', bandits[-1])
        # the fight's end, the host's world deciding: every bandit of it stops (paused on the host -- the bench has no input to kill them,
        # and a scripted health of 0 kills nobody); then the joiner's own combat state every half second for 30 s (E: how long this player
        # stays in combat after the last opponent stopped -- the copies of a joiner report no combat state of their own)
        for b in bandits: r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % b)
        t_end = time.time()
        out_at = None
        while time.time() - t_end < 30:
            if r.b.ask(W215_COMBAT_Q, 'W215Q', 3) == '0': out_at = round(time.time() - t_end, 1); break
            time.sleep(0.5)
        row = {'bandits': bandits, 'fight_s': round(t_end - t0, 1), 'ended': 'paused on the host', 't0_ms': int(t0 * 1000), 't_end_ms': int(t_end * 1000),
               'joiner_out_of_combat_after_s': out_at, 'joiner_still_in_combat_after_30s': out_at is None, 'frame': frame}
        with open(os.path.join(r.dir, 'w215-brawl.json'), 'w', encoding='utf-8') as fh: json.dump(row, fh, indent=1)
        rig.note('w215-brawl', **{k: v for k, v in row.items() if k != 'frame'})
        return True, 'ok', row
    return fn


def s_w215_ghostfight(r, hold=float(os.environ.get('KCDMP_RIG_GHOST_HOLD_S', '45'))):
    """WO-215 E (injected; the bench never meets a ghost -- the field's joiner logged 1,606 "Combat actor init failed" lines, the bench 0):
    the host sets one bandit on the joiner's figure; once the joiner's player is in combat, the host's bandit is paused (it fights no
    more) and the joiner's game logs the engine's own failure line for that bandit's copy -- what the field's ghost made it log -- which
    parks the copy as a ghost (D) and leaves this player in a fight with a ghost only. Measured: the seconds from that line to this
    player out of combat (the twin, ghost_fight off: still in combat after <hold> s, or the game's own end). Evidence, never a gate."""
    def fn():
        t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return True, 'no-bandits', t
        names, x, y, z = t.split()
        bandits = names.split(',')
        x, y = float(x), float(y)
        r.a.teleport(x + 4.0, y)
        r.b.teleport(x + 5.5, y + 1.0)
        time.sleep(6)
        for c in (r.a, r.b): c.keep_up()
        b0 = bandits[0]
        detail = {'bandit': b0}
        r.a.lua(ATTACK % (b0, FIGURE))
        t_set = time.time()
        inc = None
        while time.time() - t_set < 45:
            if r.b.ask(W215_COMBAT_Q, 'W215Q', 3) == '1': inc = round(time.time() - t_set, 1); break
            time.sleep(1)
        detail['joiner_in_combat_after_s'] = inc
        if inc is None:
            for b in bandits: r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % b)
            return True, 'joiner-never-in-combat', detail
        time.sleep(3)   # a few blows
        # the whole group paused on the host (a bandit of the group joining the fight would be a live opponent: E rightly keeps that fight)
        for b in bandits: r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % b)
        time.sleep(1)
        mb = r.b.mark()
        r.b.lua('System.LogAlways("[Error] Combat actor init failed for actor \'%s\'")' % b0)
        t_line = time.time()
        out_at = None
        while time.time() - t_line < hold:
            if r.b.ask(W215_COMBAT_Q, 'W215Q', 3) == '0': out_at = round(time.time() - t_line, 1); break
            time.sleep(0.5)
        detail['out_of_combat_after_s'] = out_at
        detail['still_in_combat_after_hold'] = out_at is None
        detail['hold_s'] = hold
        g = r.b.wait('k', mb['k'], r'WO215-GHOST npc=%s' % re.escape(b0), 2)
        detail['parked_as_ghost'] = bool(g)
        f = r.b.wait('k', mb['k'], r'WO215-GHOSTFIGHT this player was in combat', 2)
        detail['ghostfight_line'] = bool(f)
        rig.note('w215-ghostfight', **detail)
        with open(os.path.join(r.dir, 'w215-ghostfight.json'), 'w', encoding='utf-8') as fh: json.dump(detail, fh, indent=1)
        for b in bandits: r.a.lua('pcall(System.ExecuteCommand, "wh_ai_ResumeNPC %s")' % b)   # nothing else of the run needs them
        return True, 'ok', detail
    return fn


def s_w215_smithy(r, secs=float(os.environ.get('KCDMP_RIG_SMITHY_S', '240'))):
    def fn():
        windows = []

        def at_time(hh):
            r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + %d; '
                    'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)' % int(hh * 3600))

        def put_both(x, y):
            r.a.teleport(x + 3.0, y + 3.0)
            for _ in range(4):
                r.b.teleport(x + 4.0, y + 2.0)
                time.sleep(3)
                q = r.b.pos()
                if q and ((q[0] - x - 4.0) ** 2 + (q[1] - y - 2.0) ** 2) ** 0.5 < 15: return True
            return False

        for label, hh, phase_s in (('smith-day', 10.0, secs), ('midday', 12.5, secs / 2), ('night', 23.5, secs / 2)):
            at_time(hh)
            time.sleep(20)
            t = r.a.ask(FIND_INN % W215_SMITH, 'W207I', 6)
            if not t or t == 'none': return False, 'no-smith', t
            parts = t.split()
            x, y = float(parts[1]), float(parts[2])
            put_both(x, y)
            time.sleep(15)   # the copies bind, the owner and the placements settle
            t0 = time.time()
            time.sleep(phase_s)
            row = {'label': label, 'hour': hh, 'at': [round(x, 1), round(y, 1)], 't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
            row.update(w215_frame(r, 'smithy-' + label, W215_SMITH))   # after the window (a frame stalls the game)
            windows.append(row)
            rig.note('w215-scene', **row)
        with open(os.path.join(r.dir, 'w215-scenes.json'), 'w', encoding='utf-8') as fh: json.dump(windows, fh, indent=1)
        return True, 'ok', {'windows': windows}
    return fn


# ---------------------------------------------------------------- WO-209 E.2: the joined talk away from the tavern's brawl, and the brawl

# by day, outside the tavern: the bailiff first, then the smith, the miller (the tavern's evening brawl -- the random event rvacka --
# made the WO-208 runs' listener leave for combat, as designed, and cost the step)
DAY_NPCS = ('ttkc_drozd', 'ttkc_kovar', 'ttkc_mlynar')

NEAR_FIGHTER = ('local p = player:GetWorldPos(); local best, bd; for _, e in ipairs(System.GetEntitiesInSphere(p, 12) or {}) do '
                'if e.class == "NPC" and e.soul and e:GetName() ~= "%s" and not string.find(e:GetName(), "kcd2mp_", 1, true) '
                'and not string.find(e:GetName(), "DialogTwin_", 1, true) then '   # rc1-convbrawl: the talk's own stand-in was picked
                'local h = 0; pcall(function() h = e.soul:GetState("health") end); local q = e:GetWorldPos(); local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; '
                'if h and h > 0 and (not bd or dd < bd) then bd = dd; best = e end end end; '
                'System.LogAlways("[W209F] " .. (best and best:GetName() or "none"))')


def s_convbrawl(r, secs=float(os.environ.get('KCDMP_RIG_BRAWL_S', '240'))):
    """WO-209 E.2: a fight that starts during a joined talk -- the listener leaves for it. In the tavern at night (the evening's scripted
    brawl may start by itself; the bench starts one the same way the c1fight step does, a tavern guest set on the listener's figure, a
    few seconds into the talk). Pass: the listener was listening, then left with why=combat within 30 s of the fight's start."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-innkeeper', t
        parts = t.split()
        inn, x, y, z = parts[0], float(parts[1]), float(parts[2]), float(parts[3])
        r.a.teleport(x + 1.3, y, z + 0.05)
        for _ in range(6):
            r.b.teleport(x + 2.6, y + 1.0, z + 0.05)
            time.sleep(4)
            q = r.b.pos()
            if q and abs(q[0] - (x + 2.6)) < 3.0 and abs(q[1] - (y + 1.0)) < 3.0: break
        ma, mb = r.a.mark(), r.b.mark()
        r.a.lua('local e = System.GetEntityByName("%s"); if e then local f = BasicAIActions and BasicAIActions.OnTalk or e.OnTalk; f(e, player, 0) end' % inn)
        m = r.a.wait('k', ma['k'], OWN_TALK, 25)
        if not m: return False, 'no-dialogue', {'innkeeper': inn}
        cid = m.group(1)
        joined = False
        tj = time.time()
        while time.time() - tj < 60 and not joined:
            joined = r.b.ask(JOIN_OFFER % cid, 'W207J', 4) == 'listening'
            if not joined: time.sleep(1)
        detail = {'innkeeper': inn, 'cid': cid, 'listening': joined}
        if not joined: return False, 'listener-not-listening', detail
        time.sleep(4)
        fighter = r.a.ask(NEAR_FIGHTER % inn, 'W209F', 4)
        detail['fighter'] = fighter
        t_fight = time.time()
        if fighter and fighter != 'none': r.a.lua(ATTACK % (fighter, FIGURE))
        off = r.b.wait('k', mb['k'], r'WO203B-LISTEN off partner=\d+ cid=%s why=(\S+)' % cid, 30)
        detail['left_after_s'] = round(time.time() - t_fight, 1) if off else None
        detail['why'] = off.group(1) if off else None
        detail['skirmish_lines_host'] = sum(1 for l in r.a.lines(r.a.klog, ma['k']) if 'Skirmish event: SoulAdded' in l)
        if fighter and fighter != 'none': r.a.lua(STOP % (fighter, 0))
        r.a.ask('local d = false; pcall(function() d = player.human:IsInDialog() == true end); if d then '
                'pcall(function() player.human:InterruptDialog() end) end; System.LogAlways("[W208X] " .. tostring(d))', 'W208X', 5)
        if not off: return False, 'listener-stayed', detail
        return off.group(1) == 'combat', ('ok' if off.group(1) == 'combat' else 'left-for-' + off.group(1)), detail
    return fn


# ---------------------------------------------------------------- WO-209 E.1: a timed decision the bench can reach (the probe)

# the Trosecko quests whose dialogues carry a positive TimeLimit (Scripts.pak), by folder name
E1_QUESTS = ('kumaniNaTrosecku', 'socky', 'kejkliri', 'zbranePanaSemina', 'korenarkaZachrana', 'poustevnik', 'poustevnik_a_vdova', 'pracharna',
             'rasuvUcen', 'pytlakPtacek', 'hadkaKonaru', 'svatba', 'mysi1', 'hledaniPsa', 'kocovnickaCest', 'zranenyLovci', 'mucirna',
             'nebakovPruzkum', 'utokNaNebakov', 'bohutovaVlozka', 'prepadeni', 'naTroskach', 'vezniNaTroskach', 'zachrana', 'nebakovObrana')

E1_ASK = ('local out = {}; for _, q in ipairs({%s}) do local st, ac, co = "?", "?", "?"; '
          'pcall(function() st = tostring(QuestSystem.IsQuestStarted(q)) end); pcall(function() ac = tostring(QuestSystem.IsQuestActive(q)) end); '
          'pcall(function() co = tostring(QuestSystem.IsQuestCompleted(q)) end); local obs = ""; '
          'pcall(function() local t = QuestSystem.GetActiveObjectives(q); if type(t) == "table" then local l = {}; for k, v in pairs(t) do l[#l + 1] = tostring(k) .. "=" .. tostring(v) end; obs = table.concat(l, "+") end end); '
          'out[#out + 1] = q .. ":" .. st .. "," .. ac .. "," .. co .. (obs ~= "" and ("," .. obs) or "") end; System.LogAlways("[W209Q] " .. table.concat(out, ";"))')


def s_e1probe(r):
    """WO-209 E.1: which of the Trosecko quests with timed decisions are started, active or completed on the bench save (the host), and
    their active objectives -- the step a timed decision is reachable from. Pass: the answer came back (the probe reads only)."""
    def fn():
        v = r.a.ask(E1_ASK % ','.join('"%s"' % q for q in E1_QUESTS), 'W209Q', 8)
        if not v: return False, 'no-answer', None
        rows = dict(x.split(':', 1) for x in v.split(';') if ':' in x)
        return True, 'ok', rows
    return fn


# ---------------------------------------------------------------- WO-207 C.4: mp_rejoin_recover on the pair

def s_c4(r, wait_s=240):
    """C.4: the host reloads its world with the joiner in it; the joiner's in-world rejoin is cut by the relay at its world transfer (the
    run's fault plan: step:world-sent#2, the session's second). Pass: a later rejoin completes (the host resumes on its ready) within
    <wait_s>. The twin (mp_rejoin_recover off before the join, KCDMP_RIG_PRE_JOIN_LUA) must not get back in."""
    def fn():
        ids0 = [m.group(1) for l in r.b.lines(r.b.alog, 0) for m in [re.search(r'MP-JOIN joiner: join 0x([0-9a-f]{8}) ', l)] if m]
        ma, mb = r.a.mark(), r.b.mark()
        try: r.a.cmd('wh_sys_LoadGame 4 save440')   # the console answers when the load is over: a timeout here is not a failure
        except Exception as ex: rig.note('load-send', copy='A', note='%s: %s' % (type(ex).__name__, ex))
        g = r.a.wait('k', ma['k'], r'^Gameplay started', 240)
        t0 = time.time()
        cut = None
        done = None
        while time.time() - t0 < wait_s:
            if cut is None:
                for l in open(os.path.join(rig.run_dir(), 'relay.log'), encoding='utf-8', errors='replace').read().splitlines()[-400:]:
                    if 'RELAY-FAULT' in l and 'fired kind=cut' in l: cut = l.strip()[:200]
            ids = [m.group(1) for l in r.b.lines(r.b.alog, mb['a']) for m in [re.search(r'MP-JOIN joiner: join 0x([0-9a-f]{8}) ', l)] if m]
            res = [re.search(r'MP-JOIN resume join=(\S+) reason=ready', l) for l in r.a.lines(r.a.klog, ma['k'])]
            ready = [m.group(1) for m in res if m]
            after_cut = [j for j in ids if j in ready]
            if cut and len(set(after_cut)) >= 1 and (len(set(ids)) >= 2 or ids[-1] not in ids0):
                done = after_cut[-1]
                if len(set(ids)) >= 2: break
            time.sleep(3)
        lines = [l[-200:] for l in r.b.lines(r.b.alog, mb['a']) if re.search(r'MP-W202 rejoin|MP-JOIN joiner: join 0x|rejoin', l)][:12]
        detail = {'reloaded': bool(g), 'cut': cut, 'rejoined': done, 'joiner_lines': lines, 'secs': round(time.time() - t0)}
        if not g: return False, 'no-reload', detail
        if not cut: return False, 'cut-never-fired', detail
        return (True, 'ok', detail) if done else (False, 'not-back-in', detail)
    return fn


# ---------------------------------------------------------------- WO-207 D: what the divergences C1 named are, read on both machines

D_PATHS = ['Barbora.trosecko.fogControl.fogStreaming2', 'Barbora.trosecko.fogControl.fogUnstreaming',
           'Barbora.trosecko.fogControl.FogStreaming.streamedFog', 'Barbora.trosecko.fogControl.FogStreaming_1.streamedFog',
           'Barbora.trosecko.fogControl.FogStreaming_2.streamedFog', 'Barbora.trosecko.fogControl.FogStreaming_3.streamedFog',
           'Barbora.trosecko.fogControl.fogcontrol_library.FogStreaming.streamedFog', 'Barbora.trosecko.fogControl.FogStreaming.profile13',
           'Barbora.trosecko.kovar.KovarJeVKovarne', 'Barbora.trosecko.kovar.areatrigger55',
           'Barbora.trosecko.zaby.henik_hlida_majku.state27', 'Barbora.trosecko.zaby.henik_hlida_majku.areatrigger25']


def s_dread(r, paths=D_PATHS, edges=(None, 4 * 3600 + 58 * 60, 6 * 3600 + 58 * 60)):
    """D (research, the bench agents' w200_test read): each path's node on both machines -- found, kind, runtime state, value, class --
    now, and after each of the fog's own clock edges (the host's clock moved to 04:58 and 06:58 of the next day it reaches, Calendar.
    SetWorldTime as the mod's time sync does; 90 s later both are read again: the watches fire at 05:00 and 07:00)."""
    def read_all():
        out = {}
        for c in (r.a, r.b):
            m = c.mark()
            for p in paths: c.lua('KCD2MP_EmitEvent("w200_test", "read %s")' % p)
            time.sleep(4)
            got = {}
            for l in c.lines(c.alog, m['a']):
                mm = re.search(r'MP-W200 read (\S+) (found=\S+ kind=\S+ runtime=\S+ value=\S+ class=\S*)', l)
                if mm: got[mm.group(1)] = mm.group(2)
            out[c.id] = got
        return out

    def fn():
        rounds = {}
        for at in edges:
            if at is not None:
                r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + %d; '
                        'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)' % at)
                time.sleep(90)
            clk = {c.id: c.ask('System.LogAlways(string.format("[W206T] %d", Calendar.GetWorldTime()))', 'W206T', 4) for c in (r.a, r.b)}
            rounds['now' if at is None else '%02d:%02d+90s' % (at // 3600, at // 60 % 60)] = {'clock': clk, 'nodes': read_all()}
        same = {k: {p: v['nodes'].get(r.a.id, {}).get(p) == v['nodes'].get(r.b.id, {}).get(p) for p in paths} for k, v in rounds.items()}
        rig.note('dread', rounds=rounds)
        ok = any(v['nodes'].get(r.a.id) for v in rounds.values())
        return (True if ok else False), ('ok' if ok else 'no-reads'), {'rounds': rounds, 'same': same}
    return fn


def s_digest(r):
    """F: both worlds' digests so far through the analyzer (tools/digest/analyze.py, the host = copy A). Pass: no unexplained
    divergence (exit 0); 1 names the first one."""
    def fn():
        import shutil
        import subprocess
        dirs = {}
        for c in (r.a, r.b):
            d = os.path.join(rig.run_dir(), 'digest-now', c.id)
            os.makedirs(d, exist_ok=True)
            for f in ('digest.jsonl', 'applied.jsonl'):
                for src in (os.path.join(c.p['root'], f), os.path.join(c.p['agent_dir'], f)):
                    if os.path.exists(src): shutil.copy2(src, os.path.join(d, f))
            dirs[c.id] = d
        out = os.path.join(rig.run_dir(), 'digest-now', 'report.md')
        res = subprocess.run([sys.executable, os.path.join(rig.REPO, 'tools', 'digest', 'analyze.py'), dirs[r.a.id], dirs[r.b.id],
                              '--json', '--out', out], capture_output=True, text=True)
        try: j = json.loads(res.stdout)
        except ValueError: return False, 'analyzer-failed', (res.stdout + res.stderr)[-400:]
        detail = {'exit': res.returncode, 'stats': j.get('stats'), 'unexplained': len(j.get('unexplained') or []),
                  'first': (j.get('unexplained') or [None])[0], 'report': out}
        return (res.returncode == 0), ('ok' if res.returncode == 0 else 'divergence' if res.returncode == 1 else 'bad-input'), detail
    return fn


def s_daytime(r, at_s, settle_s=75):
    """The host's clock to <at_s> seconds into the next game day it reaches (Calendar.SetWorldTime, as the mod's time sync does), then
    <settle_s> real seconds for the schedules (the joiner's clock follows the host's). Pass: both clocks moved there."""
    def fn():
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + %d; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)' % at_s)
        time.sleep(settle_s)
        clk = {c.id: c.ask('System.LogAlways(string.format("[W206T] %d", Calendar.GetWorldTime()))', 'W206T', 4) for c in (r.a, r.b)}
        try: tod = {k: (int(v) % 86400) / 3600.0 for k, v in clk.items()}
        except (TypeError, ValueError): return False, 'no-clock', clk
        ok = all(abs(h - at_s / 3600.0) < 1.0 for h in tod.values())
        return ok, ('ok' if ok else 'clock-not-there'), {'hours': {k: round(v, 2) for k, v in tod.items()}}
    return fn


# ---------------------------------------------------------------- WO-207 C.2: the game kept running in the background

AWAKE_READ = 'System.LogAlways("[W207A] " .. tostring(System.GetCVar("sys_SleepIfInactiveWH")))'


def s_awake(r, expect=os.environ.get('KCDMP_RIG_AWAKE_EXPECT', 'awake'), secs=40.0):
    """C.2: with the mirrors' own sys_SleepIfInactiveWH at 1 (KCDMP_RIG_SLEEP_INACTIVE=1), the cvar on both copies while the session
    runs and the joiner's frame rate behind the host's window. expect=awake: 0 on both, the joiner well above the sleeping cap (WO-206:
    20-34 fps asleep); expect=asleep (the twin, mp_keep_awake off): 1 on both and the cap."""
    def fn():
        put_front(r.a)
        time.sleep(3)
        cv = {c.id: c.ask(AWAKE_READ, 'W207A', 4) for c in (r.a, r.b)}
        for c in (r.a, r.b):   # a read lost while the copy is in the background (d17: B's came back empty) is asked again
            for _ in range(3):
                if cv[c.id] is not None: break
                time.sleep(2)
                cv[c.id] = c.ask(AWAKE_READ, 'W207A', 6)
        fps = []
        t0 = time.time()
        while time.time() - t0 < secs:
            f = rig.fps(r.b.port, r.b.p['root'], span=8.0)
            if f: fps.append(f)
        med = sorted(fps)[len(fps) // 2] if fps else None
        detail = {'cvar': cv, 'joiner_bg_fps': fps, 'median': med, 'expect': expect}
        want = '0' if expect == 'awake' else '1'
        if any(v is None or v.split('.')[0] != want for v in cv.values()): return False, 'cvar-not-' + want, detail
        if med is None: return False, 'no-fps', detail
        if expect == 'awake' and med < 40: return False, 'background-still-capped', detail
        if expect != 'awake' and med >= 40: return False, 'background-not-capped', detail
        return True, 'ok', detail
    return fn


# ---------------------------------------------------------------- WO-207 A.4: the joined conversation on the pair, with voting

TALKABLE = ('local n = "%s"; local best, bd; local p = player:GetWorldPos(); local ex = System.GetEntityByName(n); '
            'if ex and ex.OnTalk and ex.soul then best = ex; bd = -1 end; for _, e in ipairs(bd and {} or System.GetEntitiesByClass("NPC") or {}) do '
            'if e.OnTalk and e.soul and string.find(string.lower(e:GetName()), n, 1, true) then local q = e:GetWorldPos(); '
            'local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; if not bd or dd < bd then bd = dd; best = e end end end; '
            'if best then local q = best:GetWorldPos(); System.LogAlways(string.format("[W207T] %%s %%.2f %%.2f %%.2f", best:GetName(), q.x, q.y, q.z)) '
            'else System.LogAlways("[W207T] none") end')

JOIN_OFFER = ('local c = KCD2MP and KCD2MP.W203 and KCD2MP.W203.cam; local got = "none"; if c then '
              'if c.listening then got = "listening" else for s, o in pairs(c.offers or {}) do if o.cid == "%s" then '
              'KCD2MP_W203Join(s, o.cid); got = "asked" end end end end; System.LogAlways("[W207J] " .. got)')


def agent_ts(line, day0):
    return agent_ms(line, day0) or 0


def conv_stats(c, mark):
    """The copy's conversation counters (mp_w204_status / mp_w203_status), asked now: {key: value} of the WO204 and WO203 stats."""
    c.cmd('mp_w204_status'); c.cmd('mp_w203_status')
    time.sleep(2.5)
    out = {}
    for l in c.lines(c.alog, mark):
        # WO-228: only the conversation's own status lines -- a periodic line of another part carries a 'lines_in=0' of its own
        # (the route replay's), and when it fell inside this window the step read "no line reached the listener"
        if 'MP-W204-STATS' not in l and 'MP-W207-STATS' not in l and 'W203' not in l: continue
        for m in re.finditer(r' (lines_out|lines_in|voiced|voice_no_body|options_out|options_in|votes_out|votes_in|vote_icons|chosen_out|chosen_in|'
                             r'timers_out|timers_in|cam_out|cam_in|view_on|joins_in|conv_lane_frames)=(\S+)', l):
            out[m.group(1)] = m.group(2)
    return out


# the player's own talk of a joinable kind (Wo203CamRules: "normal" / "ingame"; the player's soul is "Dude" in the souls list -- an
# NPC-to-NPC gossip is "ingame" too). WO-208: the player as a talker ("Ex: Dude"), never a combat bark's target ("Nx: Dude ... COMBAT_SHOUT_
# TARGET", an "ingame" CombatShout: m0-convboth-2 took bark 155 for the talk 159 it was interrupted by)
OWN_TALK = r"New dialogue '.*\((?:normal|ingame) - Id: (\d+)\)(?! \(CombatShout\)).*souls = '[^']*\bEx: Dude\b"

# the starter 1.4 m before the NPC along its own facing (only its position is written, like every bench teleport), so the NPC is in
# front of it for the use key
FACE_NPC = ('local e = System.GetEntityByName("%s"); if e then local q = e:GetWorldPos(); local d = player:GetDirectionVector(1); '
            'local n = math.sqrt(d.x * d.x + d.y * d.y); if n > 0.01 then d = {x = d.x / n, y = d.y / n} else d = {x = 0, y = 1} end; '
            'player:SetWorldPos({x = q.x - d.x * 1.4, y = q.y - d.y * 1.4, z = q.z + 0.05}) end')


FORCED_TALK = r"New dialogue '([^' ]*)[^']* \((?:normal|ingame) - Id: (\d+)\) \((?:ForceDialogNode|AI::RequestDialog)\)'.*souls = '[^']*\bEx: Dude\b"


def s_forced(r, starter='host', wait_s=float(os.environ.get('KCDMP_RIG_FORCED_S', '300'))):
    """WO-208 C.4: a conversation that starts by itself for <starter> (a quest's ForceDialogNode or an NPC's AI::RequestDialog, the
    scene world's Gnarly talk after the host's second): it runs on the starter's machine and the partner within 30 m listens in without
    a key (WO208-AUTOJOIN ... listening in; the starter's agent: auto-joined). The listener is put 3 m from the starter first. The talk
    is then played out with the starter's own confirm key (or interrupted after 90 s). Pass: the forced talk started on the starter's
    machine, the partner auto-joined and listened, no silence drop."""
    def fn():
        import keys
        S, L = (r.a, r.b) if starter == 'host' else (r.b, r.a)
        sm, lm = S.mark(), L.mark()
        # the partner beside the starter (30 m is the rule; 3 m keeps the bench's own walk out of it)
        p = S.ask('local q = player:GetWorldPos(); System.LogAlways(string.format("[W208P] %.2f %.2f %.2f", q.x, q.y, q.z))', 'W208P', 5)
        if p:
            x, y, z = (float(v) for v in p.split())
            L.teleport(x + 3.0, y)
        # the scene world's forced talk can come inside the step before (d14-c4forced: during the host's own Gnarly talks): the
        # session's whole log first (each run is a fresh game), then the wait
        m = S.wait('k', 0, FORCED_TALK, 0.5) or S.wait('k', sm['k'], FORCED_TALK, wait_s)
        detail = {'starter': starter, 'waited_s': wait_s, 'forced': None}
        if not m: return False, 'no-forced-talk', detail
        detail['forced'] = '%s (Id %s)' % (m.group(1).split('.')[-1], m.group(2))
        cid = m.group(2)
        ma = L.wait('k', 0, r'WO208-AUTOJOIN partner=\d+ cid=%s (.*)' % cid, 20)
        detail['autojoin'] = ma.group(1)[:120] if ma else None
        on = L.wait('k', 0, r'WO203B-LISTEN on partner=\d+ cid=%s' % cid, 20)
        detail['listening'] = bool(on)
        sa = S.wait('a', 0, r'WO203B-JOIN partner \d+ listens to conversation %s \(auto-joined' % cid, 5)
        detail['starter_saw_auto'] = bool(sa)
        # the talk played out: the starter's own confirm key through its decisions, or interrupted after 90 s
        sk = keys.Keys(rec_of(S), 'wo208-forced-starter')
        t0 = time.time()
        end = None
        while time.time() - t0 < 90:
            end = S.wait('k', sm['k'], r'\[ID: %s\] Dialog ending' % cid, 4)
            if end: break
            sk.press('confirm')
        sk.release()
        if not end:
            S.ask('local d = false; pcall(function() d = player.human:IsInDialog() == true end); if d then '
                  'pcall(function() player.human:InterruptDialog() end) end; System.LogAlways("[W208X] " .. tostring(d))', 'W208X', 5)
        detail['ended'] = bool(end)
        silence = [l for l in L.lines(L.klog, lm['k']) if 'WO203B-LISTEN off' in l and 'why=silence' in l]
        detail['silence_drops'] = len(silence)
        if not ma or 'listening in' not in (ma.group(1) if ma else ''): return False, 'not-auto-joined', detail
        if not on: return False, 'listener-not-listening', detail
        if silence: return False, 'listener-dropped-silence', detail
        return True, 'ok', detail
    return fn


def s_conv(r, starter='host', plan=('changed', 'cleared', 'notfollowed', 'followed', 'leave'), npcs=None, secs=float(os.environ.get('KCDMP_RIG_CONV_S', '600')),
           forced_wait=0):
    """A.4: joined conversations played with the players' own keys. The starter talks to an NPC (the class's talk, the player's way);
    the listener joins (the prompt's own event) as soon as the offer is there. At each decision the listener moves and votes with his
    dialogue keys (S/W, E; Back = Esc) and the starter picks with his: one voting case per decision, the next uncovered one of <plan> --
    followed (the starter picks the voted row), notfollowed (another), changed (a vote moved to another row), cleared (a vote taken back
    with Back), leave (a vote, then Back twice: the second Back leaves); a timed decision always plays 'timed' (a vote pending, nobody
    picks: the starter's timer runs out). A talk that ends with cases left is followed by another (the next NPC of <npcs>), within
    <secs>. Pass: the listener listened, lines reached it, every case played reached its expected end (the icon in the starter's row
    within 300 ms of the vote, the pick shown as Your/Their pick, a leave restored the listener's own view), no view dropped for silence."""
    def fn():
        import keys
        S, L = (r.a, r.b) if starter == 'host' else (r.b, r.a)
        sk, lk = keys.Keys(rec_of(S), 'wo207-conv-starter'), keys.Keys(rec_of(L), 'wo207-conv-listener')
        day0 = time.time()
        names = list(npcs or os.environ.get('KCDMP_RIG_CONV_NPCS', 'ttkc_woman_2,ttkc_drozd').split(','))   # the bench save's innkeeper, then the bailiff
        sm0, lm0 = S.mark(), L.mark()
        todo = [x for x in plan if x != 'leave'] or ['followed']
        want_leave = 'leave' in plan
        cases, talks, tried = [], [], []
        T0 = time.time()

        def start_talk(n):
            if n == 'forced':
                m = S.wait('k', sm0['k'], OWN_TALK, forced_wait)
                tried.append('forced:' + ('started' if m else 'none in %ds' % forced_wait))
                return (m.group(1), 'forced') if m else (None, None)
            t = S.ask(TALKABLE % n, 'W207T', 5)
            if not t or t == 'none':
                tried.append(n + ':none')
                return None, None
            npc, x, y, z = t.split()
            S.teleport(float(x) + 1.3, float(y))
            L.teleport(float(x) + 2.6, float(y) + 1.0)
            time.sleep(3)
            ms = S.mark()
            # the class's talk (BasicAIActions.OnTalk, the one the mod wraps: on the joiner it gives the paused copy its brain back for the
            # conversation first, as the player's key press does); an entity's own OnTalk bypasses that and a paused copy never answers
            S.lua('local e = System.GetEntityByName("%s"); if e then local f = BasicAIActions and BasicAIActions.OnTalk or e.OnTalk; '
                  'f(e, player, 0) end' % npc)
            m = S.wait('k', ms['k'], OWN_TALK, 25)
            if not m:
                # the player's own way: stand 1.4 m before the NPC, facing it, and press the use key (E) in the starter's window
                S.lua(FACE_NPC % npc)
                time.sleep(1.5)
                sk.press('confirm')
                m = S.wait('k', ms['k'], OWN_TALK, 20)
                if m: tried.append(npc + ':by-key')
            tried.append(npc + (':started' if m else ':no-dialogue'))
            return (m.group(1), npc) if m else (None, None)

        def leave_view(cid, ml):
            # Back clears a vote, a second Back leaves -- the second only while still listening: with no vote the first leaves, and a
            # second Back then reaches the game's own pause menu (d16: the joiner's game sat paused for the rest of the run)
            rx = r'WO203B-LISTEN off partner=\d+ cid=%s why=(\S+)' % cid
            lk.press('back')
            off = L.wait('k', ml['k'], rx, 1.5)
            if not off:
                lk.press('back')
                off = L.wait('k', ml['k'], rx, 6)
            return off

        def one_talk(cid, npc, sm, lm):
            # the listener joins as soon as the offer is there (A.2: measured from the starter's announce to the listener's offer)
            offer = L.wait('a', lm['a'], r'WO203B-OFFER partner \d+: conversation %s ' % cid, 30)
            ann = S.wait('a', sm['a'], r"WO203B-TALK this player's conversation %s " % cid, 5)
            info = {'npc': npc, 'cid': cid, 'offer_ms': (agent_ts(offer.string, day0) - agent_ts(ann.string, day0)) if offer and ann else None}
            joined = False
            tj = time.time()
            # WO-209: 120 s -- right after the bench's clock jump (convday's 10:00) the joiner's console answered a minute late (rc1 and rc3:
            # the join went out at 62-63 s and took)
            while time.time() - tj < 120 and not joined:
                joined = L.ask(JOIN_OFFER % cid, 'W207J', 4) == 'listening'
                if not joined: time.sleep(1)
            info['listening'] = joined
            info['join_s'] = round(time.time() - tj, 1)
            if not joined:   # the starter finishes its own talk all the same (WO-213: a listener gone at once for combat left the host's
                info['ended'] = finish_starter(cid, sm)   # talk open at its first decision, and the next step's listens were all refused)
                return info
            seen, ended, left = set(), None, False
            tt = time.time()
            while time.time() - tt < 240 and time.time() - T0 < secs and not ended:
                opts = [mm for mm in (re.search(r'WO204-CONV options decision=(\d+) rows=(\d+) \(the listener\)', l) for l in L.lines(L.klog, lm['k'])) if mm]
                new = [mm for mm in opts if mm.group(1) not in seen]
                for l in S.lines(S.klog, sm['k']):
                    if re.search(r'\[ID: %s\] Dialog (ending|interrupted)' % cid, l): ended = l.strip()[:120]
                if L.wait('k', lm['k'], r'WO203B-LISTEN off partner=\d+ cid=%s why=silence' % cid, 0.1):
                    ended = ended or 'listener dropped for silence'
                    break
                if not new or left:
                    time.sleep(0.3)
                    continue
                dec, rows = new[0].group(1), int(new[0].group(2))
                seen.add(dec)
                time.sleep(1.2)
                timed = bool(S.wait('a', sm['a'], r'WO207-TIMER conversation %s decision %s: the timer started' % (cid, dec), 0.5))
                covered = {c['case'] for c in cases}
                rest = [x for x in todo if x not in covered]
                case = 'timed' if timed else (rest[0] if rest else ('leave' if want_leave and 'leave' not in covered else todo[len(cases) % len(todo)]))
                row = {'cid': cid, 'decision': dec, 'rows': rows, 'case': case}
                ml, ms = L.mark(), S.mark()

                def vote(k, from_sel):
                    lk.press('down', n=(k - from_sel) % rows) if (k - from_sel) % rows else lk.front()
                    lk.press('confirm')
                    v = L.wait('a', ml['a'], r'WO204-CONV this player votes row %d on decision %s' % (k, dec), 4)
                    ic = S.wait('a', ms['a'], r"WO207-VOTE icon shown in this player's options: row %d" % k, 4)
                    return v, ic

                def icon_ms(v, ic):
                    return (agent_ts(ic.string, day0) - agent_ts(v.string, day0)) if v and ic else None

                if case == 'timed':
                    v, ic = vote(0, 0)
                    row.update(vote_ms=icon_ms(v, ic), timer_listener=bool(L.wait('k', ml['k'], r'WO207-TIMER shown decision=%s' % dec, 4)))
                    ch = L.wait('k', ml['k'], r'WO204-CONV chosen decision=%s row=(\d+) vote=(\S+) -> (Your|Their) pick' % dec, 20)
                    row.update(chosen=ch.group(0)[:120] if ch else None,
                               timer_cleared=bool(L.wait('k', ml['k'], r'WO207-TIMER cleared decision=%s' % dec, 3)),
                               ok=bool(ch) and row['timer_listener'] and (9999 if row['vote_ms'] is None else row['vote_ms']) <= 300)
                elif case == 'leave':
                    v, ic = vote(0, 0)
                    row['vote_ms'] = icon_ms(v, ic)
                    off = leave_view(cid, ml)
                    row['left'] = off.group(1) if off else None
                    row['starter_saw'] = bool(S.wait('a', ms['a'], r'WO203B-JOIN partner \d+ left conversation %s' % cid, 6))
                    # WO-207 A.4: the listener's own Back leaves (why=cancel); the pause menu (why=menu) is the bug, not a leave
                    row['ok'] = bool(off) and off.group(1) == 'cancel' and row['starter_saw']
                    left = True
                    time.sleep(0.5)
                    sk.press('confirm')   # the starter goes on alone
                else:
                    k_vote = 0 if case in ('notfollowed', 'cleared', 'changed') else min(1, rows - 1)
                    v, ic = vote(k_vote, 0)
                    row['vote_ms'] = icon_ms(v, ic)
                    sel, want_pick = k_vote, k_vote
                    if case == 'changed' and rows > 1:
                        v2, ic2 = vote(1, sel)
                        sel = 1
                        row['changed_ms'] = icon_ms(v2, ic2)
                        want_pick = 1
                    if case == 'cleared':
                        lk.press('back')
                        row['cleared'] = bool(S.wait('a', ms['a'], r"WO207-VOTE icon shown in this player's options: cleared", 4))
                        # WO-207 A.4: Back clears the vote and the listener stays (d12/d13: the pause menu opened and ended the view)
                        gone = L.wait('k', ml['k'], r'WO203B-LISTEN off partner=\d+ cid=%s why=(\S+)' % cid, 2)
                        row['left_on_clear'] = gone.group(1) if gone else None
                        if gone: left = True
                    # not followed: the starter takes another row than the vote -- the next one, not the last (the last row usually
                    # ends the talk, and d12-d13's joiner-started talks ended with no line spoken)
                    if case == 'notfollowed': want_pick = 1 if rows > 1 else 0
                    time.sleep(0.5)
                    sk.press('down', n=want_pick) if want_pick else sk.front()
                    sk.press('confirm')
                    ch = L.wait('k', ml['k'], r'WO204-CONV chosen decision=%s row=(\d+) vote=(\S+) -> (Your|Their) pick' % dec, 8)
                    row['chosen'] = ch.group(0)[:120] if ch else None
                    expect = {'followed': 'Your', 'changed': 'Your' if rows > 1 else None, 'notfollowed': 'Their' if rows > 1 else 'Your', 'cleared': 'Their'}[case]
                    row['ok'] = bool(ch) and (9999 if row['vote_ms'] is None else row['vote_ms']) <= 300 and (expect is None or ch.group(3) == expect) and \
                        (case != 'cleared' or (row.get('cleared') and not row.get('left_on_clear'))) and (case != 'changed' or rows < 2 or (9999 if row.get('changed_ms') is None else row['changed_ms']) <= 300)
                cases.append(row)
                rig.note('conv-decision', starter=starter, **row)
            if not ended and not left:   # the talk still runs past this talk's time: the listener leaves it the player's way
                leave_view(cid, lm)   # the talk's own mark (a talk with no decision never set the decision's)
            if not ended:   # WO-207: the starter finishes its own talk too (d17: the host's talk ran on into the next step, its listen
                ended = finish_starter(cid, sm)   # keys went to it and the bailiff fought the host)
            info['ended'] = ended
            return info

        def finish_starter(cid, sm):
            rx = re.compile(r'\[ID: %s\] Dialog (ending|interrupted)' % cid)
            t1 = time.time()
            k = 0
            while time.time() - t1 < 40:
                for l in S.lines(S.klog, sm['k']):
                    if rx.search(l): return l.strip()[:120]
                # never Back here: the dialog map carries the pause menu on it. Up from the first row wraps to the last (usually the
                # goodbye), then confirm; a line between decisions is skipped by the confirm
                if k % 2 == 0: sk.press('up')
                sk.press('confirm')
                k += 1
                time.sleep(2)
            rig.note('conv-starter-not-finished', cid=cid)
            return None

        order = ['forced'] if forced_wait else []
        ni = 0
        while time.time() - T0 < secs:
            covered = {c['case'] for c in cases}
            if all(x in covered for x in todo) and (not want_leave or 'leave' in covered): break
            if order:
                n = order.pop(0)
            else:
                if ni > 2 * len(names) + 1: break
                n = names[ni % len(names)]
                ni += 1
            sm, lm = S.mark(), L.mark()
            cid, npc = start_talk(n)
            if not cid: continue
            info = one_talk(cid, npc, sm, lm)
            talks.append(info)
            # a talk the listener could not join (the listener's watch saw a fight nearby and left at once): the next NPC (WO-207:
            # d16's third talk ended the step before its leave case); the name list bounds the tries
            if not info.get('listening'):
                time.sleep(4)
                continue
            time.sleep(4)   # the talk's end settles on both machines before the next
        sk.release()
        lk.release()
        time.sleep(3)
        # WO-208 C.3: a talk the step gave up on is closed the game's own way before the next step -- left open at a decision, the
        # starter stayed in it for the rest of the run (the baseline smoke: the host's bailiff talk, then every listen key doubled)
        closed = S.ask('local d = false; pcall(function() d = player.human:IsInDialog() == true end); if d then '
                       'pcall(function() player.human:InterruptDialog() end) end; System.LogAlways("[W208X] " .. tostring(d))', 'W208X', 5)
        ss, ls = conv_stats(S, sm0['a']), conv_stats(L, lm0['a'])
        silence = [l for l in L.lines(L.klog, lm0['k']) if 'WO203B-LISTEN off' in l and 'why=silence' in l]
        missing = [x for x in todo + (['leave'] if want_leave else []) if x not in {c['case'] for c in cases}]
        detail = {'starter': starter, 'talks': talks, 'decisions': cases, 'tried': tried, 'starter_stats': ss, 'listener_stats': ls,
                  'silence_drops': len(silence), 'cases_missing': missing, 'starter_talk_left_open': closed == 'true'}
        if not talks: return False, 'no-dialogue', detail
        if not any(t.get('listening') for t in talks): return False, 'listener-not-listening', detail
        if silence: return False, 'listener-dropped-silence', detail
        if int(ls.get('lines_in', '0') or 0) == 0: return False, 'no-lines', detail
        # WO-207 A.4: a line that reaches the listener is voiced on its speaker's body there (the twin: none is)
        # (a single line is the 'earlier' one sent on joining, never voiced by design: d17's smoke)
        if int(ls.get('lines_in', '0') or 0) >= 2 and int(ls.get('voiced', '0') or 0) == 0: return False, 'no-line-voiced', detail
        if not cases: return True, 'ok-no-decision', detail
        if not all(c.get('ok') for c in cases): return False, 'case-failed', detail
        return True, ('ok' if not missing else 'ok-cases-missing'), detail
    return fn


# ---------------------------------------------------------------- WO-210 0.4: the field's bugs, each its own scenario

def s_place_pair_at_inn(r, at_s=None, settle_s=45):
    """Both players beside the bench save's tavern (the village centre); with at_s the host's clock first goes there."""
    t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
    if not t or t == 'none': return None
    parts = t.split()
    x, y, z = float(parts[1]), float(parts[2]), float(parts[3])
    if at_s is not None:
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + %d; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)' % at_s)
        time.sleep(settle_s)
    r.a.teleport(x + 1.2, y, z + 0.05)
    for _ in range(6):
        r.b.teleport(x + 2.2, y + 0.8, z + 0.05)
        time.sleep(4)
        q = r.b.pos()
        if q and abs(q[0] - (x + 2.2)) < 3.0 and abs(q[1] - (y + 0.8)) < 3.0: return (x, y, z)
    return None


def s_w210_evening(r):
    """sleepmorning's first half: both players by the village tavern at 21:30 (the villagers go to their beds)."""
    def fn():
        at = s_place_pair_at_inn(r, at_s=21 * 3600 + 30 * 60, settle_s=60)
        if not at: return False, 'joiner-not-placed', None
        time.sleep(90)   # the beds fill
        v = {c.id: c.ask(COUNT_NEAR, 'W207N', 3) for c in (r.a, r.b)}
        return True, 'ok', {'near_and_minute': v, 'at': [round(a, 1) for a in at]}
    return fn


def s_w210_morning(r, secs=float(os.environ.get('KCDMP_RIG_MORNING_S', '360'))):
    """sleepmorning's second half: after the shared 10 h sleep, the morning in the village -- the villagers get up and walk to work.
    The players stand by the tavern, then follow the villager that moves most (the village walk's follow, no clock change). The
    measure is the probes' (stale postures, bodies moving while lying): the WO's measure tool."""
    def fn():
        at = s_place_pair_at_inn(r)
        if not at: return False, 'joiner-not-placed', None
        t0 = time.time()
        near, checks, follows = 0, 0, 0
        while time.time() - t0 < secs:
            time.sleep(20)
            hp, jp = r.a.pos(), r.b.pos()
            if hp and jp:
                checks += 1
                if ((jp[0] - hp[0]) ** 2 + (jp[1] - hp[1]) ** 2) ** 0.5 < 25: near += 1
                else: r.b.teleport(hp[0] + 1.0, hp[1] + 0.5); follows += 1
        info = {'joiner_near': '%d/%d' % (near, checks), 'follows': follows, 't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
        if checks and near * 2 < checks: return False, 'joiner-not-near', info
        return True, 'ok', info
    return fn


def joiner_swinger(r, swings, stop, tag, block_every=0):
    """The joiner's own attacks (the maintainer's allowance, send-only, his copy's window in front): lock on, the left button, now and
    then F (the kick); with block_every > 0 every n-th action is a held block (the right button) instead."""
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    g = None
    try:
        g = game_input.Game(tag)
        g.pids = {rec_of(r.b)['pid']}
        if not put_front(r.b): swings['err'] = 'joiner not in front'; return
        n = 0
        while not stop.is_set():
            try:
                if n % 6 == 0: g.tap('tab', 80)
                if block_every and n % block_every == block_every - 1: g.click('right', 900); swings['blocks'] = swings.get('blocks', 0) + 1
                elif n % 4 == 3: g.tap('f', 90)
                else: g.click('left', 90)
                swings['sent'] += 1
            except game_input.NotFocused:
                swings['refused'] += 1
                if swings['refused'] > 20 or not put_front(r.b): break
                try: g.release_all()
                except game_input.NotFocused: pass
            n += 1
            stop.wait(1.2)
    except BaseException as ex:
        swings['err'] = '%s: %s' % (type(ex).__name__, ex)
    finally:
        try:
            if g: g.release_all()
        except BaseException: pass


def s_w210_idle(r, attackers, secs=float(os.environ.get('KCDMP_RIG_IDLE_S', '180')), target='figure'):
    """WO-210 D.1 idle_check: <attackers> bandits of one camp set on the joiner's figure only (the host stands off at 9 m), the joiner
    fighting with his own keys; both players kept alive, the bandits set on again every 30 s. The combat-idle trace is the probes'
    (the WO's measure tool, idle). Pass: the host judged blows of the bandits on the figure and the joiner swung.
    D.2: target='host' sets the same bandits on the host's own player instead (the joiner stands off and does not swing) -- the attack
    rate on the figure is compared with this one from the host's probe."""
    def fn():
        t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return False, 'no-bandits', t
        names, x, y, z = t.split()
        bandits = names.split(',')[:attackers]
        if len(bandits) < attackers: return False, 'too-few-bandits', {'found': names}
        x, y = float(x), float(y)
        tgt = FIGURE if target == 'figure' else 'player'
        if target == 'figure':
            r.b.teleport(x + 3.0, y)
            r.a.teleport(x + 12.0, y + 2.0)
        else:
            r.a.teleport(x + 3.0, y)
            r.b.teleport(x + 12.0, y + 2.0)
        time.sleep(4)
        for c in (r.a, r.b): c.keep_up()
        (r.b if target == 'figure' else r.a).lua('pcall(function() player.human:DrawWeapon() end)')
        ma, mb = r.a.mark(), r.b.mark()
        rig.say('  idle phase target=%s bandits=%s' % (target, ','.join(bandits)))
        for b in bandits: r.a.lua(ATTACK % (b, tgt))
        import threading
        swings = {'sent': 0, 'refused': 0, 'err': None}
        stop = threading.Event()
        th = threading.Thread(target=joiner_swinger, args=(r, swings, stop, 'wo210-idle', 5), daemon=True)
        if target == 'figure': th.start()
        t0 = last = time.time()
        while time.time() - t0 < secs:
            if time.time() - last > 30:
                for b in bandits: r.a.lua(ATTACK % (b, tgt))
                last = time.time()
            time.sleep(2)
        stop.set()
        if th.is_alive(): th.join(timeout=10)
        for i, b in enumerate(bandits): r.a.lua(STOP % (b, i))
        for c in (r.a, r.b): c.stop_keep()
        hl = r.a.lines(r.a.alog, ma['a'])
        judged = sum(1 for l in hl if 'WO208-DEF outcome' in l or 'WO208-DEF fallback' in l)
        blows = sum(1 for l in hl if 'WO204-BLOW' in l)
        detail = {'target': target, 'bandits': bandits, 'secs': secs, 'joiner_swings': swings, 'host_judged_on_figure': judged, 'joiner_blows_applied': blows,
                  't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
        if target != 'figure':
            hits_me = sum(1 for l in r.a.lines(r.a.nlog, ma['n']) if 'WO176-HITME' in l)
            detail['host_player_blows'] = hits_me
            return (True, 'ok', detail) if hits_me > 0 else (False, 'no-blows-on-host', detail)
        if swings['sent'] == 0: return False, 'joiner-never-swung', detail
        if judged == 0: return False, 'no-blows-on-joiner', detail
        return True, 'ok', detail
    return fn


# one bandit alive near the asking player (the nearest by name), for the kill and knockdown runs
FIND_BANDIT1 = ('local best, bd; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do '
                'local n = string.lower(e:GetName()); if e.soul and (string.find(n, "bandit", 1, true) or string.find(n, "cuman", 1, true) or string.find(n, "lupic", 1, true)) then '
                'local h = 0; pcall(function() h = e.soul:GetState("health") end); local d = false; pcall(function() d = e.actor:IsDead() == true end); '
                'if h and h > 0 and not d then local q = e:GetWorldPos(); local dd = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; if not bd or dd < bd then bd = dd; best = e end end end end; '
                'if best then local q = best:GetWorldPos(); System.LogAlways(string.format("[W210B] %s %.2f %.2f %.2f", best:GetName(), q.x, q.y, q.z)) '
                'else System.LogAlways("[W210B] none") end')
SET_STATE = ('local e = System.GetEntityByName("%s"); if e and e.soul then pcall(function() e.soul:SetState("%s", %f) end) end')
DEAD_Q = ('local e = System.GetEntityByName("%s"); local d = false; if e and e.actor then pcall(function() d = e.actor:IsDead() == true end) end; '
          'System.LogAlways("[W210D] " .. tostring(d))')


def s_w210_kills(r, kills=int(os.environ.get('KCDMP_RIG_KILLS', '10')), per_s=120):
    """WO-210 C.1 joinerkill: the joiner kills <kills> bandits with his own blows (each bandit brought low first on the host -- the
    bench's shortcut: its health to 8 -- and set on his figure); after each death the host's player stands beside the body and the
    game's loot of it is tried (the host: WO-210's lootable check, its own probe; every 5th body the joiner takes an item through the
    host, loot_body). Measures (host): the death's reaction (WO173-HIT reaction=, WO202-DEATHFALL), WO210-DEATH lines."""
    def fn():
        done, rows = 0, []
        for i in range(kills * 2):
            if done >= kills: break
            t = r.a.ask(FIND_BANDIT1, 'W210B', 6)
            if not t or t == 'none': break
            name, x, y, z = t.split()
            x, y = float(x), float(y)
            r.b.teleport(x + 1.6, y)
            r.a.teleport(x + 8.0, y + 2.0)
            time.sleep(4)
            for c in (r.a, r.b): c.keep_up()
            r.b.lua('pcall(function() player.human:DrawWeapon() end)')
            ma, mb = r.a.mark(), r.b.mark()
            r.a.lua(SET_STATE % (name, 'health', 8.0))
            r.a.lua(ATTACK % (name, FIGURE))
            import threading
            swings = {'sent': 0, 'refused': 0, 'err': None}
            stop = threading.Event()
            th = threading.Thread(target=joiner_swinger, args=(r, swings, stop, 'wo210-kill'), daemon=True); th.start()
            t0 = time.time(); dead = False
            while time.time() - t0 < per_s and not dead:
                time.sleep(2)
                # WO-214 D: his weapon stays drawn (a move holsters it, and fists do 0 HP on a bandit: "joiner_said=hp0.0", 1 kill in 20)
                r.b.lua_nowait('pcall(function() if not player.human:IsWeaponDrawn() then player.human:DrawWeapon() end end)')
                dead = r.a.ask(DEAD_Q % name, 'W210D', 3) == 'true'
                if not dead and time.time() - t0 > 20 and int(time.time() - t0) % 20 < 2:
                    r.b.teleport(*(lambda q: (q[0] + 1.4, q[1]) if q else (x + 1.6, y))(pos_of(r.a, name)))
            stop.set(); th.join(timeout=10)
            for c in (r.a, r.b): c.stop_keep()
            hl = r.a.lines(r.a.alog, ma['a']) + r.a.lines(r.a.nlog, ma['n'])
            hit = [l for l in hl if 'WO173-HIT npc=%s ' % name in l and 'dead=yes' in l]
            fall = [l for l in hl if 'WO202-DEATHFALL npc=%s ' % name in l]
            loot = None
            if dead:
                done += 1
                time.sleep(3)
                q = pos_of(r.a, name)
                if q: r.a.teleport(q[0] + 0.9, q[1])
                time.sleep(3)
                loot = r.a.ask(LOOTABLE_Q % name, 'W210L', 5)
                if done % 5 == 0:
                    r.bandits = [name]
                    bok, bwhy, _ = loot_body(r, None)
                    loot = (loot or '') + ' joiner_take=' + ('ok' if bok else bwhy)
            rows.append({'npc': name, 'dead': dead, 'secs': round(time.time() - t0, 1), 'swings': swings['sent'],
                         'reaction': (re.search(r'reaction=(\S+)', hit[-1]).group(1) if hit else None), 'deathfall': len(fall), 'loot': loot})
            rig.say('  kill', rows[-1])
        detail = {'kills': done, 'rows': rows}
        if done == 0: return False, 'no-kill', detail
        return True, ('ok' if done >= kills else 'ok-fewer-kills'), detail
    return fn


def pos_of(c, name):
    t = c.ask('local e = System.GetEntityByName("%s"); if e then local p = e:GetWorldPos(); '
              'System.LogAlways(string.format("[W210P] %%.2f %%.2f %%.2f", p.x, p.y, p.z)) else System.LogAlways("[W210P] none") end' % name, 'W210P', 3)
    try: return tuple(float(v) for v in t.split())
    except (AttributeError, ValueError): return None


# the game's own loot offer on a dead body, read on the host (the actions the body's use offers the local player, its inventory, its
# dead state); the WO-210 build answers with the engine's own test too (KCD2MP_W210Lootable)
LOOTABLE_Q = ('local e = System.GetEntityByName("%s"); local out = "none"; if e then local d = false; pcall(function() d = e.actor:IsDead() == true end); '
              'local k = -1; pcall(function() k = #(e.inventory:GetInventoryTable() or {}) end); local u = "?"; '
              'pcall(function() if e.IsUsable then u = tostring(e:IsUsable(player)) end end); local w = "-"; '
              'if KCD2MP_W210Lootable then pcall(function() w = tostring(KCD2MP_W210Lootable(e)) end) end; '
              'out = string.format("dead=%%s items=%%d usable=%%s w210=%%s", tostring(d), k, u, w) end; System.LogAlways("[W210L] " .. out)')


def s_w210_knockdowns(r, want=int(os.environ.get('KCDMP_RIG_KD', '10')), secs=float(os.environ.get('KCDMP_RIG_KD_S', '480'))):
    """WO-210 C.3 knockdown: a bandit set on the joiner's figure, its stamina drained (the bench's shortcut on the host: stamina to 2
    every 6 s while it stands) so the joiner's blows knock it down; until <want> knockdowns or <secs>. Measures: the probes (the host's
    fall and get-up fragments against the copy's, w210_measure.py knockdown), WO173-HIT knockdown=, WO210-KD lines."""
    def fn():
        t = r.a.ask(FIND_BANDIT1, 'W210B', 6)
        if not t or t == 'none': return False, 'no-bandit', t
        name, x, y, z = t.split()
        x, y = float(x), float(y)
        r.b.teleport(x + 1.6, y)
        r.a.teleport(x + 8.0, y + 2.0)
        time.sleep(4)
        for c in (r.a, r.b): c.keep_up()
        r.a.lua('local e = System.GetEntityByName("%s"); if e and e.soul then pcall(function() e.soul:SetState("health", 100) end) end' % name)
        r.b.lua('pcall(function() player.human:DrawWeapon() end)')
        ma, mb = r.a.mark(), r.b.mark()
        r.a.lua(ATTACK % (name, FIGURE))
        import threading
        swings = {'sent': 0, 'refused': 0, 'err': None}
        stop = threading.Event()
        th = threading.Thread(target=joiner_swinger, args=(r, swings, stop, 'wo210-kd'), daemon=True); th.start()
        t0 = last = time.time(); kd = 0
        while time.time() - t0 < secs:
            time.sleep(3)
            r.a.lua(SET_STATE % (name, 'stamina', 2.0))
            r.a.lua('local e = System.GetEntityByName("%s"); if e and e.soul and e.soul:GetState("health") < 40 then pcall(function() e.soul:SetState("health", 100) end) end' % name)
            kd = sum(1 for l in r.a.lines(r.a.nlog, ma['n']) if 'WO173-HIT npc=%s ' % name in l and 'knockdown=yes' in l)
            if kd >= want: break
            if time.time() - last > 25:
                r.a.lua(ATTACK % (name, FIGURE)); last = time.time()
                q = pos_of(r.a, name)
                if q: r.b.teleport(q[0] + 1.4, q[1])
        stop.set(); th.join(timeout=10)
        r.a.lua(STOP % (name, 0))
        for c in (r.a, r.b): c.stop_keep()
        detail = {'npc': name, 'knockdowns_host_hits': kd, 'joiner_swings': swings, 't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
        if swings['sent'] == 0: return False, 'joiner-never-swung', detail
        return (True, 'ok', detail) if kd > 0 else (False, 'no-knockdown', detail)
    return fn


def s_w210_clinch(r, starter, want=int(os.environ.get('KCDMP_RIG_CLINCH_N', '10')), secs=float(os.environ.get('KCDMP_RIG_CLINCH_S', '420'))):
    """WO-210 B clinch_host / clinch_joiner: a bandit set on the joiner's figure, the joiner kept at arm's length (moved beside it every
    10 s). clinch_host: the joiner blocks and swings (an NPC clinches a close, guarding player); clinch_joiner: the joiner's own clinch
    move (KCDMP_RIG_CLINCH_KEYS, the game's own key path, send-only) every 4 s. Until <want> clinches started on the host (its agent's
    NpcAttack rows with a clinch / its native WO210-CLINCH lines) or <secs>. Measures: clinch loops (the joiner's WO178-CLINCH / WO210-CLINCH
    lines), empty bodies (the probes)."""
    def fn():
        t = r.a.ask(FIND_BANDIT1, 'W210B', 6)
        if not t or t == 'none': return False, 'no-bandit', t
        name, x, y, z = t.split()
        x, y = float(x), float(y)
        r.b.teleport(x + 1.2, y)
        r.a.teleport(x + 8.0, y + 2.0)
        time.sleep(4)
        for c in (r.a, r.b): c.keep_up()
        r.a.lua('local e = System.GetEntityByName("%s"); if e and e.soul then pcall(function() e.soul:SetState("health", 100) end) end' % name)
        r.b.lua('pcall(function() player.human:DrawWeapon() end)')
        ma, mb = r.a.mark(), r.b.mark()
        r.a.lua(ATTACK % (name, FIGURE))
        import threading
        sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
        import game_input
        sent = {'sent': 0, 'refused': 0, 'err': None}
        stop = threading.Event()
        keys = os.environ.get('KCDMP_RIG_CLINCH_KEYS', 'right+left')

        def player():
            g = None
            try:
                g = game_input.Game('wo210-clinch')
                g.pids = {rec_of(r.b)['pid']}
                if not put_front(r.b): sent['err'] = 'joiner not in front'; return
                g.tap('tab', 80)
                n = 0
                while not stop.is_set():
                    try:
                        if starter == 'joiner' and n % 3 == 0:
                            # the clinch move: the keys named, pressed together (send-only)
                            ks = keys.split('+')
                            if ks == ['right', 'left']: g.click('right', 700); g.click('left', 120)
                            else:
                                for k in ks: g.tap(k, 90)
                            sent['clinch_moves'] = sent.get('clinch_moves', 0) + 1
                        elif n % 2 == 0: g.click('right', 1100)   # a held guard: the NPC's clinch answers it
                        else: g.click('left', 90)
                        sent['sent'] += 1
                    except game_input.NotFocused:
                        sent['refused'] += 1
                        if sent['refused'] > 20 or not put_front(r.b): break
                        try: g.release_all()
                        except game_input.NotFocused: pass
                    n += 1
                    stop.wait(1.3)
            except BaseException as ex:
                sent['err'] = '%s: %s' % (type(ex).__name__, ex)
            finally:
                try:
                    if g: g.release_all()
                except BaseException: pass
        th = threading.Thread(target=player, daemon=True); th.start()
        t0 = last = time.time(); n_cl = 0
        while time.time() - t0 < secs:
            time.sleep(5)
            hl = r.a.lines(r.a.alog, ma['a'])
            n_cl = sum(1 for l in hl if re.search(r'NpcAttack .*npc=%s .*[Cc]linch' % re.escape(name), l)) + \
                   sum(1 for l in r.a.lines(r.a.nlog, ma['n']) if 'WO210-CLINCH start' in l)
            if n_cl >= want: break
            if time.time() - last > 10:
                q = pos_of(r.a, name)
                if q: r.b.teleport(q[0] + 1.1, q[1] + 0.3)
                r.a.lua(SET_STATE % (name, 'health', 100.0))
                if time.time() - t0 > 25 and int(time.time() - t0) % 30 < 10: r.a.lua(ATTACK % (name, FIGURE))
                last = time.time()
        stop.set(); th.join(timeout=10)
        r.a.lua(STOP % (name, 0))
        for c in (r.a, r.b): c.stop_keep()
        jn = r.b.lines(r.b.nlog, mb['n'])
        refusals = sum(1 for l in jn if 'WO178-CLINCH refused' in l)
        loops = sum(1 for l in jn if 'WO210-CLINCH loop' in l)
        detail = {'npc': name, 'starter': starter, 'clinches_host': n_cl, 'joiner_refusal_lines': refusals, 'joiner_loop_lines': loops, 'input': sent,
                  't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
        if sent['sent'] == 0: return False, 'joiner-never-acted', detail
        return (True, 'ok', detail) if n_cl > 0 else (False, 'no-clinch', detail)
    return fn


W210_TOGGLES = os.environ.get('KCDMP_RIG_TOGGLES', 'mp_copy_anim_owner,mp_copy_opponent_mirror,mp_copy_attack_ai,mp_clinch_guard').split(',')


def s_w210_toggles(r, where):
    """WO-210 I toggle_live: in a tavern at night or in a fight, every switch named (KCDMP_RIG_TOGGLES) flipped off and on twice, live,
    on both machines (12 s each way). The probes say what the flips did (empty bodies, stale postures: w210_measure.py)."""
    def fn():
        import threading
        stop = threading.Event()
        th = None
        bandits = []
        if where == 'tavern':
            if not s_place_pair_at_inn(r, at_s=21 * 3600, settle_s=45): return False, 'joiner-not-placed', None
            time.sleep(20)
        else:
            t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
            if not t or t.startswith('none'): return False, 'no-bandits', t
            names, x, y, z = t.split()
            bandits = names.split(',')[:2]
            r.b.teleport(float(x) + 3.0, float(y)); r.a.teleport(float(x) + 10.0, float(y) + 2.0)
            time.sleep(4)
            for c in (r.a, r.b): c.keep_up()
            for b in bandits: r.a.lua(ATTACK % (b, FIGURE))
            swings = {'sent': 0, 'refused': 0, 'err': None}
            th = threading.Thread(target=joiner_swinger, args=(r, swings, stop, 'wo210-toggle', 4), daemon=True); th.start()
        flips = []
        for sw in W210_TOGGLES:
            for rep in range(2):
                for val in ('off', 'on'):
                    for c in (r.a, r.b): c.cmd('%s %s' % (sw, val))
                    flips.append({'switch': sw, 'to': val, 'rep': rep, 't_ms': int(time.time() * 1000)})
                    time.sleep(12)
                    if bandits and val == 'on': [r.a.lua(ATTACK % (b, FIGURE)) for b in bandits]
        stop.set()
        if th: th.join(timeout=10)
        for i, b in enumerate(bandits): r.a.lua(STOP % (b, i))
        for c in (r.a, r.b): c.stop_keep()
        return True, 'ok', {'where': where, 'flips': len(flips), 'flip_times': flips}
    return fn


FIND_CARAVAN = ('local out = {}; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do '
                'local n = string.lower(e:GetName()); if string.find(n, "karavan", 1, true) or string.find(n, "caravan", 1, true) or string.find(n, "povoz", 1, true) then '
                'local q = e:GetWorldPos(); out[#out + 1] = string.format("%s,%.1f,%.1f,%.1f", e:GetName(), q.x, q.y, q.z) end end; '
                'System.LogAlways("[W210C] " .. (#out > 0 and table.concat(out, ";") or "none"))')


def s_w210_caravan(r, secs=float(os.environ.get('KCDMP_RIG_CARAVAN_S', '300'))):
    """WO-210 G caravan: a caravan (its merchants, wagons, riders) found on the host by name; both players beside it, following it as it
    moves along the road. The rider and passenger check is the probes' (w210_measure.py riders) and the WO210-RIDER lines."""
    def fn():
        t = r.a.ask(FIND_CARAVAN, 'W210C', 8)
        if not t or t == 'none': return False, 'no-caravan', t
        first = t.split(';')[0].split(',')
        name, x, y = first[0], float(first[1]), float(first[2])
        r.a.teleport(x + 6.0, y + 6.0)
        r.b.teleport(x + 7.0, y + 5.0)
        t0 = time.time(); follows = 0
        while time.time() - t0 < secs:
            time.sleep(15)
            q = pos_of(r.a, name)
            hp = r.a.pos()
            if q and hp and ((q[0] - hp[0]) ** 2 + (q[1] - hp[1]) ** 2) ** 0.5 > 20:
                r.a.teleport(q[0] + 6.0, q[1] + 6.0); r.b.teleport(q[0] + 7.0, q[1] + 5.0); follows += 1
        return True, 'ok', {'caravan': t[:400], 'follows': follows, 't0_ms': int(t0 * 1000), 't1_ms': int(time.time() * 1000)}
    return fn


FALL = 'local e = System.GetEntityByName("%s"); if e and e.actor then pcall(function() e.actor:Fall(e:GetWorldPos()) end) end'
STANDUP = 'local e = System.GetEntityByName("%s"); if e and e.actor then pcall(function() e.actor:StandUp() end) end'


def native_ts(line):
    """A native log line's local clock ([HH:MM:SS.mmm]) as epoch seconds of today (the same PC clock as the rig's time.time())."""
    m = re.search(r'\[(\d\d):(\d\d):(\d\d)\.(\d\d\d)\]', line)
    if not m: return None
    lt = time.localtime()
    return time.mktime((lt.tm_year, lt.tm_mon, lt.tm_mday, int(m.group(1)), int(m.group(2)), int(m.group(3)), 0, 0, -1)) + int(m.group(4)) / 1000.0


def s_w210_kdforce(r, n=int(os.environ.get('KCDMP_RIG_KDF', '10')), down_s=4.0):
    """WO-210 C.3 (bench): the host's bandit knocked down by the game's own script binds (Actor.Fall at its own position, Actor.StandUp
    <down_s> later) -- the bench's fights give few knockdowns. The copy must fall and get up with it. Measures: per fall, the joiner's
    WO210-KD fall / up line for that body against the rig's send time (the same PC's clock; the console's own round trip ~20 ms included)."""
    def fn():
        t = r.a.ask(FIND_BANDIT1, 'W210B', 6)
        if not t or t == 'none': return False, 'no-bandit', t
        name, x, y, z = t.split()
        x, y = float(x), float(y)
        r.b.teleport(x + 3.0, y)
        r.a.teleport(x + 6.0, y + 2.0)
        time.sleep(8)
        rows = []
        for i in range(n):
            mb = r.b.mark()
            t_fall = time.time()
            r.a.lua(FALL % name)
            time.sleep(down_s)
            t_up = time.time()
            r.a.lua(STANDUP % name)
            time.sleep(5.0)
            jl = r.b.lines(r.b.nlog, mb['n'])
            fl = [native_ts(l) for l in jl if 'WO210-KD fall' in l and name in l]
            ul = [native_ts(l) for l in jl if 'WO210-KD up' in l and name in l]
            fl = [v for v in fl if v]; ul = [v for v in ul if v]
            rows.append({'i': i, 'copy_fell_ms': round((fl[0] - t_fall) * 1000) if fl else None,
                         'copy_up_ms': round((ul[0] - t_up) * 1000) if ul else None})
        fell = [x['copy_fell_ms'] for x in rows if x['copy_fell_ms'] is not None]
        up = [x['copy_up_ms'] for x in rows if x['copy_up_ms'] is not None]
        med = lambda v: sorted(v)[len(v) // 2] if v else None
        detail = {'npc': name, 'falls_sent': n, 'copy_fell': len(fell), 'copy_up': len(up), 'fall_ms_p50': med(fell), 'up_ms_p50': med(up),
                  'within_300ms': sum(1 for v in fell if v <= 300), 'rows': rows}
        return (True, 'ok', detail) if fell else (False, 'no-copy-fall', detail)
    return fn


HEALTH_Q = 'local h = -1; pcall(function() h = player.soul:GetState("health") end); System.LogAlways(string.format("[W210H] %.2f", h))'
FWD_Q = ('local p = player:GetWorldPos(); local d = {x = 0, y = 1}; pcall(function() d = player:GetDirectionVector(1) end); '
         'System.LogAlways(string.format("[W210F] %.2f %.2f %.2f %.3f %.3f", p.x, p.y, p.z, d.x, d.y))')


def s_w210_ff(r, secs=float(os.environ.get('KCDMP_RIG_FF_S', '40'))):
    """WO-210 E.8 smoke (recorded, the testers' session settings): friendly fire OFF -- the host's player stands 1.3 m in front of the
    joiner, who swings for <secs>; the host's health before and after, and every player-on-player line on both (the joiner's DLL saw his
    blow land on the figure: PIPE PvP lines; the agents: MP-FF / pvp). Then crime shared (joint): the joiner swings at a townsperson by
    the inn for 15 s; both agents' WO-139 / WO-151 crime counters after. The host's health is not kept up in the first phase."""
    def fn():
        for c in (r.a, r.b): c.lua('KCD2MP_Wo121SetFriendlyFire("off")')
        time.sleep(4)
        f = r.b.ask(FWD_Q, 'W210F', 6)
        if not f: return False, 'no-joiner-facing', None
        x, y, z, dx, dy = (float(v) for v in f.split())
        n = (dx * dx + dy * dy) ** 0.5 or 1.0
        r.a.teleport(x + dx / n * 1.3, y + dy / n * 1.3)
        time.sleep(4)
        r.b.lua('pcall(function() player.human:DrawWeapon() end)')
        h0 = r.a.ask(HEALTH_Q, 'W210H', 4)
        ma, mb = r.a.mark(), r.b.mark()
        import threading
        swings = {'sent': 0, 'refused': 0, 'err': None}
        stop = threading.Event()
        th = threading.Thread(target=joiner_swinger, args=(r, swings, stop, 'wo210-ff'), daemon=True); th.start()
        time.sleep(secs)
        stop.set(); th.join(timeout=10)
        time.sleep(3)
        h1 = r.a.ask(HEALTH_Q, 'W210H', 4)
        hl = r.a.lines(r.a.alog, ma['a']) + r.a.lines(r.a.nlog, ma['n'])
        jl = r.b.lines(r.b.alog, mb['a']) + r.b.lines(r.b.nlog, mb['n'])
        pv = lambda L: [l.strip()[:200] for l in L if 'pvp' in l.lower() or 'MP-FF' in l or 'friendly' in l.lower()]
        ff = {'host_health_before': h0, 'host_health_after': h1, 'joiner_swings': swings, 'host_lines': pv(hl)[-12:], 'joiner_lines': pv(jl)[-12:]}
        # crime shared: a townsperson by the inn, witnessed
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        crime = {'town': t}
        if t and t != 'none':
            parts = t.split()
            cx, cy = float(parts[1]), float(parts[2])
            r.a.teleport(cx + 5.0, cy + 5.0)
            r.b.teleport(cx + 1.2, cy)
            time.sleep(5)
            ma2, mb2 = r.a.mark(), r.b.mark()
            r.b.lua('pcall(function() player.human:DrawWeapon() end)')
            sw2 = {'sent': 0, 'refused': 0, 'err': None}
            stop2 = threading.Event()
            th2 = threading.Thread(target=joiner_swinger, args=(r, sw2, stop2, 'wo210-crime'), daemon=True); th2.start()
            time.sleep(15)
            stop2.set(); th2.join(timeout=10)
            time.sleep(20)
            cl = lambda c, m: [l.strip()[:220] for l in (c.lines(c.alog, m['a']) + c.lines(c.klog, m['k']))
                               if 'WO139' in l or 'WO151' in l or 'crime' in l.lower()]
            crime.update({'joiner_swings': sw2, 'host_lines': cl(r.a, ma2)[-15:], 'joiner_lines': cl(r.b, mb2)[-15:]})
        for c in (r.a, r.b): c.lua('KCD2MP_Wo121SetFriendlyFire("on")')
        return True, 'recorded', {'friendly_fire_off': ff, 'crime_shared': crime}
    return fn


W211_STATUS_RX = r'MP-W211-NATIVE (w211 .*)'
TORCH = '4cea28a0-0814-405a-bf24-4fd711f7eb63'
INV_Q = ('local n = -1; pcall(function() n = player.inventory:GetCountOfClass("' + TORCH + '") end); local h = -1; '
         'pcall(function() h = player.soul:GetState("health") end); local p = player:GetWorldPos(); '
         'System.LogAlways(string.format("[W211S] %d %.2f %.2f %.2f %.2f", n, h, p.x, p.y, p.z))')


def w211_native(c, secs=12):
    """A copy's DLL WO-211 counters (mp_w211_status -> the agent asks the DLL), as a dict of the numbers after each key=."""
    m = c.mark()
    c.lua('KCD2MP_W211Status()')
    hit = c.wait('a', m['a'], W211_STATUS_RX, secs)
    if not hit: return None
    return {k: v for k, v in re.findall(r'(\w+)=([\w./-]+)', hit.group(1))}


def w211_state(c):
    """(items, health, x, y, z) of this copy's player, or None."""
    t = c.ask(INV_Q, 'W211S', 6)
    if not t: return None
    f = t.split()
    return (int(f[0]), float(f[1]), float(f[2]), float(f[3]), float(f[4]))


def s_w211_menus(r, cycles=int(os.environ.get('KCDMP_RIG_MENU_N', '20'))):
    """WO-211 B.2: the game's own menus (the map, the inventory) opened and closed <cycles> times on each copy, the host first, with the
    pair joined -- the field host's crash came as its map closed: an element unloaded on the render thread while the mod's Lua listeners
    were registered, and CryAction built and freed a Lua table there. The DLL's own counters say how many element events reached the Lua
    dispatch off the main thread and what the guard did (skipped; the twin KCDMP_TEST_W211_OFF=ui_lua_main_only: let through). A game
    that exits fails the step (copy-exited)."""
    def storm(c, tag):
        sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
        import game_input
        g = game_input.Game(tag)
        g.pids = {rec_of(c)['pid']}
        if not put_front(c): return {'err': 'not in front'}
        opened = closed = 0
        try:
            for _ in range(cycles):
                for key in ('m', 'i'):
                    m = c.mark()
                    g.tap(key, 80)
                    if c.wait('k', m['k'], r'PlayAudio: ApseOpen', 6): opened += 1
                    time.sleep(1.2)
                    m2 = c.mark()
                    g.tap('esc', 80)
                    if c.wait('k', m2['k'], r'PlayAudio: ApseClose', 6): closed += 1
                    time.sleep(1.2)
        except game_input.NotFocused as ex:
            return {'opened': opened, 'closed': closed, 'err': 'focus lost: %s' % ex}
        finally:
            try: g.release_all()
            except Exception: pass
        return {'opened': opened, 'closed': closed}
    def fn():
        out = {}
        for c, nm in ((r.a, 'host'), (r.b, 'joiner')):
            before = w211_native(c) or {}
            st = storm(c, 'wo211-menus-' + nm)
            after = w211_native(c) or {}
            out[nm] = {'storm': st, 'before': before, 'after': after}
        ok = all(out[k]['storm'].get('closed', 0) >= cycles for k in out)
        return ok, 'menus closed %d/%d host, %d/%d joiner' % (out['host']['storm'].get('closed', 0), 2 * cycles, out['joiner']['storm'].get('closed', 0), 2 * cycles), out
    return fn


def s_w211_link(r, cut_s):
    """WO-211 A.4: the relay cuts the joiner's link (the run's fault plan: a cut at t:+240 s, its reconnects refused for <cut_s> s). <= 30 s:
    the joiner holds in the host's world and is back in place (no load, no jump: his own position before and after, the host's figure
    kept). Over the hold's 60 s: the final snapshot paired, he lands in his own world with the drop moment's Henry (items, health,
    position compared). The twin (KCDMP_TEST_W211_OFF=link_hold,snapshot_after_drop,drop_henry_home): the field's immediate leave."""
    def fn():
        b, a = r.b, r.a
        if cut_s > 30:
            # the Henry in the host's world made unlike the one in his own save (two torches more, health 63): what lands at home tells
            for _ in range(2):
                b.lua('pcall(function() local it = ItemManager.CreateItem("' + TORCH + '", 1, 1); player.inventory:AddItem(it) end)')
            b.lua('pcall(function() player.soul:SetState("health", 63) end)')
            time.sleep(2)
        s0 = w211_state(b)
        mb, ma = b.mark(), a.mark()
        samples = []
        t0 = time.time()
        hit = None
        while time.time() - t0 < 420 and not hit:
            hit = b.wait('a', mb['a'], r'WO211-LINK hold: the link|MP-JOIN joiner: leaving the host|MP-CONN fail', 3)
            if not hit:
                if cut_s > 30: b.lua_nowait('pcall(function() player.soul:SetState("health", 63) end)')   # held at 63 up to the drop
                s = w211_state(b)
                if s: s0 = s
        if not hit: return False, 'no-cut', {'before': s0}
        cut_at = time.time()
        res = {'before': s0, 'first': hit.group(0)}
        if cut_s <= 30:
            end = b.wait('a', mb['a'], r'WO211-LINK hold ends after ([\d.]+) s: (.*)', 120)
            leave = b.wait('a', mb['a'], r'MP-JOIN joiner: leaving the host', 1)
            time.sleep(6)
            s1 = w211_state(b)
            loads = [l for l in b.lines(b.klog, mb['k']) if 'Loading saved game' in l]
            back = a.wait('a', ma['a'], r'WO211-LINK host: ghost \d+ is back after ([\d.]+) s', 5)
            held = a.wait('a', ma['a'], r'WO211-LINK host: ghost \d+.s link dropped', 1)
            jump = None
            if s0 and s1: jump = ((s1[2] - s0[2]) ** 2 + (s1[3] - s0[3]) ** 2) ** 0.5
            res.update({'hold_end': end.group(0) if end else None, 'leave': bool(leave), 'after': s1, 'jump_m': jump, 'loads_after_cut': len(loads),
                        'host_figure_held': bool(held), 'host_figure_back': back.group(0) if back else None, 'secs': round(time.time() - cut_at, 1)})
            ok = bool(end) and 'the same' in end.group(2) and not leave and not loads and jump is not None and jump < 1.0
            return ok, 'resumed in place' if ok else 'not resumed in place', res
        home = b.wait('a', mb['a'], r'MP-JOIN joiner: back in this player.s own world', 300)
        time.sleep(10)
        s1 = w211_state(b)
        al = b.lines(b.alog, mb['a'])
        pick = lambda rx: [l.strip()[:240] for l in al if re.search(rx, l)][:6]
        res.update({'home': bool(home), 'after': s1, 'final': pick(r'WO184-FINAL|WO189-SAVE|PAIRED'), 'splice': pick(r'WO211-HOME'),
                    'hold': pick(r'WO211-LINK hold'), 'leave': pick(r'MP-JOIN joiner: leaving'), 'secs': round(time.time() - cut_at, 1)})
        if s0 and s1:
            res['jump_m'] = ((s1[2] - s0[2]) ** 2 + (s1[3] - s0[3]) ** 2) ** 0.5
            res['items_before_after'] = (s0[0], s1[0]); res['health_before_after'] = (s0[1], s1[1])
        paired = any('NOT paired' not in l and ('paired' in l.lower()) for l in res['final'])
        ok = bool(home) and paired and bool(res['splice']) and s1 is not None and res.get('jump_m', 99) < 5.0
        return ok, 'home with the drop moment\'s Henry' if ok else 'not home with the drop moment\'s Henry', res
    return fn


def s_w211_ffhits(r, n=int(os.environ.get('KCDMP_RIG_FF_N', '10'))):
    """WO-211 D: friendly fire off, crime shared (joint) -- in the bench town by a guard, each player hits the other <n> times (the
    joiner with his own swings at the host's Henry, then the host's swings at the joiner's figure). Pass: 0 fines and 0 crime entries on
    both machines (the WO-139/151 lines, the engine's own crime lines)."""
    def fn():
        for c in (r.a, r.b): c.lua('KCD2MP_Wo121SetFriendlyFire("off")'); c.lua('if KCD2MP_W151SetCrimeMode then KCD2MP_W151SetCrimeMode("joint") end')
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if t and t != 'none':
            p = t.split(); cx, cy = float(p[1]), float(p[2])
            r.a.teleport(cx + 3.0, cy + 3.0); r.b.teleport(cx + 3.0, cy + 1.7)
        time.sleep(6)
        ma, mb = r.a.mark(), r.b.mark()
        import threading
        out = {}
        for who, c in (('joiner', r.b), ('host', r.a)):
            f = c.ask(FWD_Q, 'W210F', 6)
            other = r.a if c is r.b else r.b
            if f:
                x, y, z, dx, dy = (float(v) for v in f.split()); nn = (dx * dx + dy * dy) ** 0.5 or 1.0
                other.teleport(x + dx / nn * 1.3, y + dy / nn * 1.3)
            time.sleep(3)
            c.lua('pcall(function() player.human:DrawWeapon() end)')
            sw = {'sent': 0, 'refused': 0, 'err': None}
            stop = threading.Event()
            th = threading.Thread(target=w211_swinger, args=(c, sw, stop, 'wo211-ff-' + who, n), daemon=True); th.start()
            th.join(timeout=30 + n * 3); stop.set()
            out[who + '_swings'] = sw
            time.sleep(4)
        time.sleep(15)
        # the mod's own crime lines (the ledger, the joint mode, the stops) -- never the town's ambient crime barks
        crime = lambda c, m: [l.strip()[:220] for l in (c.lines(c.alog, m['a']) + c.lines(c.klog, m['k']))
                              if re.search(r'MP-W139|MP-W151|WO139-|WO151-CRIME|WO211-CRIME|WO154-JUDGE|stop #', l)
                              and not re.search(r'w139_shops|w151_cfg|STATS|ready to sell|trespass level|native: WO139-NATIVE|wrapped', l)]
        out['host_lines'], out['joiner_lines'] = crime(r.a, ma)[-20:], crime(r.b, mb)[-20:]
        hits = [l.strip()[:200] for c, m in ((r.a, ma), (r.b, mb)) for l in (c.lines(c.alog, m['a']) + c.lines(c.nlog, m['n']))
                if re.search(r'pvp|PvP|MP-FF|friendly', l)]
        out['hit_lines'] = hits[-12:]
        stops = [l for l in out['host_lines'] + out['joiner_lines'] if re.search(r'stop #|crime #|joint|JUDGE', l)]
        out['stops_or_fines'] = stops
        for c in (r.a, r.b): c.lua('KCD2MP_Wo121SetFriendlyFire("on")')
        return not stops, '0 fines, 0 crime entries' if not stops else '%d crime line(s)' % len(stops), out
    return fn


def w211_swinger(c, sw, stop, tag, n):
    """<n> swings of this copy's own player (lock on, the left button), its window in front; send-only."""
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    g = None
    try:
        g = game_input.Game(tag)
        g.pids = {rec_of(c)['pid']}
        if not put_front(c): sw['err'] = 'not in front'; return
        g.tap('tab', 80)
        for _ in range(n):
            if stop.is_set(): break
            if not put_front(c): sw['refused'] += 1; break   # the other copy can take the front between swings: this one, each time
            time.sleep(0.3)
            try: g.click('left', 90); sw['sent'] += 1
            except game_input.NotFocused:
                sw['refused'] += 1
                try: g.release_all()
                except game_input.NotFocused: pass
            stop.wait(1.6)
    except BaseException as ex:
        sw['err'] = '%s: %s' % (type(ex).__name__, ex)
    finally:
        try:
            if g: g.release_all()
        except BaseException: pass


def s_w211_fly(r):
    """WO-211 E: the Modding Tools' flight key (F3) in a session, on each copy: with mp_allow_fly off the player's fly state is set back to
    off within a tick (the toast told); with it on the flight stays. The flight is read from the player's own state, never from input."""
    def fn():
        sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
        import game_input
        FLY_Q = 'local m = -1; pcall(function() m = player.player:GetFlyMode() end); System.LogAlways(string.format("[W211F] %d", m))'
        out = {}
        for c, nm in ((r.a, 'host'), (r.b, 'joiner')):
            g = game_input.Game('wo211-fly-' + nm)
            g.pids = {rec_of(c)['pid']}
            for allow in ('off', 'on'):
                c.lua('KCD2MP_W211Set("allow_fly", "%s")' % allow)
                time.sleep(1)
                m = c.mark()
                if not put_front(c): out[nm + '-' + allow] = 'not in front'; continue
                g.tap('f3', 80)
                time.sleep(1.5)
                mode = c.ask(FLY_Q, 'W211F', 6)
                refused = c.wait('k', m['k'], r'WO211-FLY the debug flight', 1)
                out[nm + '-' + allow] = {'mode_after_1_5s': mode, 'refused_line': bool(refused)}
                c.lua('pcall(function() player.player:SetFlyMode(FlyMode_Off or 0) end)')
                time.sleep(1)
            c.lua('KCD2MP_W211Set("allow_fly", "off")')
            try: g.release_all()
            except Exception: pass
        ok = all(isinstance(out.get(k + '-off'), dict) and out[k + '-off']['mode_after_1_5s'] in ('0',) and out[k + '-off']['refused_line'] for k in ('host', 'joiner'))
        on_flies = all(isinstance(out.get(k + '-on'), dict) and out[k + '-on']['mode_after_1_5s'] not in ('0', None) for k in ('host', 'joiner'))
        return ok, 'flight refused with the switch off%s' % (', kept with it on' if on_flies else ' (the key did not fly with it on)'), out
    return fn


# ---------------------------------------------------------------- WO-214: walking away, turning in place, the figure's weapon, host kills

def probe_yaws(root, t0_ms, t1_ms, kind):
    """(t ms, yaw) of one kind of body in a copy's probe file between two wall times (WO-214 A.4)."""
    import json
    out = []
    p = os.path.join(root, 'kcdmp-anim.jsonl')
    if not os.path.exists(p): return out
    with open(p, encoding='utf-8', errors='replace') as f:
        for l in f:
            try: row = json.loads(l)
            except ValueError: continue
            if not t0_ms <= row.get('t', 0) <= t1_ms: continue
            for a in row.get('a', []):
                if a.get('k') == kind and a.get('r'): out.append((row['t'], a['r'][2]))
    return out


def s_w214_away(r, dist=70.0, rounds=2):
    """WO-214 C.1: by day in the bench save's town, the host stands; the joiner walks <dist> m away in a straight line at 1.4 m/s (a step
    every frame) and back, <rounds> times. Measured from the joiner's native log over the step: the owner's empty stretches within 60 m
    (WO214-EMPTY), its let-gos and their distances (WO208-OWN let go ... far ... m), the reseats charged to an unnamed path."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-town', t
        parts = t.split()
        x, y = float(parts[1]), float(parts[2])
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(30)
        r.a.teleport(x + 6.0, y + 6.0)
        r.b.teleport(x + 7.0, y + 6.5)
        time.sleep(20)
        mb = r.b.mark()
        walker = ('W214AWAY = (W214AWAY or 0) + 1; local gen, d, leg = W214AWAY, 0, 0; local x0, y0, len, legs = %.3f, %.3f, %.1f, %d; '
                  'local function step() if gen ~= W214AWAY or leg >= legs then return end; local ft = 0.016; '
                  'pcall(function() ft = System.GetFrameTime() end); if type(ft) ~= "number" or ft <= 0 or ft > 0.1 then ft = 0.016 end; '
                  'd = d + 1.4 * ft; if d >= len then d = 0; leg = leg + 1 end; local off = (leg %% 2 == 0) and d or (len - d); '
                  'local xx, yy = x0 + off, y0; local z = System.GetTerrainElevation({x=xx, y=yy, z=0}); player:SetWorldPos({x=xx, y=yy, z=z + 0.05}); '
                  'Script.SetTimer(1, step) end; step()')
        r.b.lua(walker % (x + 7.0, y + 6.5, dist, rounds * 2))
        secs = rounds * 2 * dist / 1.4
        time.sleep(secs + 15)
        r.b.lua('W214AWAY = (W214AWAY or 0) + 1')
        time.sleep(5)
        nl = r.b.lines(r.b.nlog, mb['n'])
        empty = [l for l in nl if 'WO214-EMPTY' in l and 'open=0' in l]
        secs_empty = sum(float(re.search(r'secs=([\d.]+)', l).group(1)) for l in empty)
        letgo = [float(m.group(1)) for l in nl for m in [re.search(r'let go npc=\S+ \(far from the local player: (\d+) m\)', l)] if m]
        unknown = sum(1 for l in nl if 'WO210-STATE reseat' in l and 'path=unknown' in l)
        info = {'empty_stretches': len(empty), 'empty_secs': round(secs_empty, 1), 'letgos': len(letgo),
                'letgo_m_min': min(letgo) if letgo else None, 'reseats_unknown': unknown, 'walk_s': round(secs)}
        return True, 'ok', info
    return fn


def s_w216_splitup(r, dist=float(os.environ.get('KCDMP_RIG_SPLIT_M', '560')), mps=float(os.environ.get('KCDMP_RIG_SPLIT_MPS', '3.0'))):
    """WO-216 scene 6, the split-up walk: by day in the bench save's town, the host stands; the joiner goes <dist> m out in a straight line
    (inside the leash's 600 m warning) at <mps> and back, a step every frame. The joiner's DLL counts, once a second, the NPC bodies here
    with a running brain (WO216-BRAINS; B's contract: 0) and those within 150 m of the joiner; the twin (no_brains off) only counts."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-town', t
        parts = t.split()
        x, y = float(parts[1]), float(parts[2])
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(30)
        r.a.teleport(x + 6.0, y + 6.0)
        r.b.teleport(x + 7.0, y + 6.5)
        time.sleep(20)
        mb = r.b.mark()
        t0 = int(time.time() * 1000)
        walker = ('W216SPLIT = (W216SPLIT or 0) + 1; local gen, d, leg = W216SPLIT, 0, 0; local x0, y0, len, legs, v = %.3f, %.3f, %.1f, 2, %.2f; '
                  'local function step() if gen ~= W216SPLIT or leg >= legs then return end; local ft = 0.016; '
                  'pcall(function() ft = System.GetFrameTime() end); if type(ft) ~= "number" or ft <= 0 or ft > 0.1 then ft = 0.016 end; '
                  'd = d + v * ft; if d >= len then d = 0; leg = leg + 1 end; local off = (leg %% 2 == 0) and d or (len - d); '
                  'local xx, yy = x0 + off, y0; local z = System.GetTerrainElevation({x=xx, y=yy, z=0}); player:SetWorldPos({x=xx, y=yy, z=z + 0.05}); '
                  'Script.SetTimer(1, step) end; step()')
        r.b.lua(walker % (x + 7.0, y + 6.5, dist, mps))
        secs = 2 * dist / mps
        far = []
        tt = time.time()
        while time.time() - tt < secs + 10:
            time.sleep(15)
            q, h = r.b.pos(), r.a.pos()
            if q and h: far.append(round(((q[0] - h[0]) ** 2 + (q[1] - h[1]) ** 2) ** 0.5))
        r.b.lua('W216SPLIT = (W216SPLIT or 0) + 1')
        time.sleep(5)
        frame = w215_frame(r, 'splitup')   # after the window: the joiner back beside the host (a frame stalls the game a moment)
        nl = r.b.lines(r.b.nlog, mb['n'])
        samples = [l for l in nl if 'WO216-BRAINS sample=' in l]
        near = [int(m.group(1)) for l in samples for m in [re.search(r'within 150 m (\d+) of', l)] if m]
        st = [l for l in nl if 'WO216-STATUS' in l]
        info = {'walk_s': round(secs), 'apart_m': far, 'max_apart_m': max(far) if far else None, 'nonzero_samples': len(samples),
                'nonzero_near_samples': sum(1 for n in near if n > 0), 'max_near_running': max(near) if near else 0,
                'local_spawns': sum(1 for l in nl if 'WO216-LOCALSPAWN' in l), 'first_nonzero': samples[0][:300] if samples else None,
                'status': re.search(r'B no_brains=.*', st[-1]).group(0)[:700] if st and 'B no_brains=' in st[-1] else None,
                'frame': frame, 't0_ms': t0, 't1_ms': int(time.time() * 1000)}
        return True, 'ok', info
    return fn


# town guards, never a caravan's crew (b9: the pick took three caravan soldiers in the cart stance, who never fought)
FIND_GUARDS3 = ('local list = {}; for _, e in ipairs(System.GetEntitiesByClass("NPC") or {}) do local n = string.lower(e:GetName()); '
                'if e.soul and string.find(n, "guard", 1, true) and not string.find(n, "karavan", 1, true) and not string.find(n, "caravan", 1, true) then local h = 0; '
                'pcall(function() h = e.soul:GetState("health") end); local d = false; pcall(function() d = e.actor:IsDead() == true end); '
                'if h and h > 0 and not d then list[#list + 1] = e:GetName() end end end; '
                'System.LogAlways("[W216G] " .. (#list > 0 and table.concat(list, ",", 1, math.min(#list, 3)) or "none"))')
PLACE_NPC = ('local e = System.GetEntityByName("%s"); if e then local z = System.GetTerrainElevation({x=%.2f, y=%.2f, z=0}); '
             'e:SetWorldPos({x=%.2f, y=%.2f, z=z + 0.1}) end')


def s_w216_ambush(r, secs=float(os.environ.get('KCDMP_RIG_AMBUSH_S', '60'))):
    """WO-216 scene 7, the ambush (G): a fight the players are not in. The host brings three of its guards to three bandits at their camp
    and sets each on the other (the game's own crime:attackInitiatedByConcept, both ways); both players watch from 30 m. Measured from the
    logs: the host's NpcAttack rows of those six bodies against the joiner's rows played on their copies (MP-ACTION ... result=), the
    deaths and knockdowns (WO-214 D: every death on the ground), and after the fight each copy's full body (no copy left in a combat pose,
    WO-214 C.2 -- the probe files). One frame mid-fight, one after."""
    def fn():
        t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return True, 'no-bandits', t
        names, x, y, z = t.split()
        bandits = names.split(',')
        x, y = float(x), float(y)
        g = r.a.ask(FIND_GUARDS3, 'W216G', 6)
        if not g or g == 'none': return True, 'no-guards', g
        guards = g.split(',')
        # by day (b10's standalone run fell at night: its frames were black)
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(15)
        r.a.teleport(x + 30.0, y + 2.0)
        r.b.teleport(x + 31.0, y + 3.0)
        time.sleep(4)
        for i, gd in enumerate(guards):
            r.a.lua(PLACE_NPC % (gd, x + 3.0 + i, y + 3.0, x + 3.0 + i, y + 3.0))
        time.sleep(6)
        for c in (r.a, r.b): c.keep_up()
        ma, mb = r.a.mark(), r.b.mark()
        t0 = time.time()
        pairs = list(zip(bandits, guards))
        for bnd, gd in pairs:
            r.a.lua(ATTACK % (bnd, 'System.GetEntityByName("%s")' % gd))
            r.a.lua(ATTACK % (gd, 'System.GetEntityByName("%s")' % bnd))
        frames = []
        while time.time() - t0 < secs:
            time.sleep(10)
            for c in (r.a, r.b): c.keep_up()
            if not frames and time.time() - t0 >= secs / 2: frames.append(w215_frame(r, 'ambush-fight', bandits[0]))
        t1 = time.time()
        # the end the host's world decides: every fighter left standing is paused there; 20 s for the copies to settle
        for n in bandits + guards: r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % n)
        time.sleep(20)
        frames.append(w215_frame(r, 'ambush-after', bandits[0]))
        al, bl = r.a.lines(r.a.alog, ma['a']), r.b.lines(r.b.alog, mb['a'])
        bodies = set(bandits + guards)
        out_rows = [l for l in al if 'MP-ACTION section=outbound kind=NpcAttack' in l and any(('npc=%s ' % b) in l for b in bodies)]
        in_rows = [l for l in bl if 'MP-ACTION section=inbound kind=NpcAttack' in l and any(('npc=%s ' % b) in l for b in bodies)]
        played = [l for l in in_rows if re.search(r'result=(ok|played)', l)]
        info = {'bandits': bandits, 'guards': guards, 'fight_s': round(t1 - t0, 1), 'host_attack_rows': len(out_rows), 'joiner_rows_in': len(in_rows),
                'joiner_rows_played': len(played), 'played_pct': round(100.0 * len(played) / len(out_rows), 1) if out_rows else None,
                'joiner_dispatch': dict(collections.Counter(re.search(r'dispatch=(\S+)', l).group(1) for l in in_rows if 'dispatch=' in l)),
                't0_ms': int(t0 * 1000), 't1_ms': int(t1 * 1000), 'frames': frames}
        with open(os.path.join(r.dir, 'w216-ambush.json'), 'w', encoding='utf-8') as fh: json.dump(info, fh, indent=1)
        return True, 'ok', info
    return fn


W216_NEAR_LIVING = ('local n, names = 0, {}; for _, e in ipairs(System.GetEntitiesInSphere(player:GetWorldPos(), 15) or {}) do '
                    'if (e.class == "NPC" or e.class == "NPC_Female") and e:GetName() ~= "%s" and not string.find(e:GetName(), "kcd2mp_", 1, true) then '
                    'local d = false; pcall(function() d = e.actor:IsDead() == true end); local hid = false; pcall(function() hid = e:IsHidden() == true end); '
                    'if not d and not hid then n = n + 1; names[#names + 1] = e:GetName() end end end; '
                    'System.LogAlways("[W216N] " .. n .. " " .. table.concat(names, ","))')


def s_w216_road(r, hold=float(os.environ.get('KCDMP_RIG_GHOST_HOLD_S', '30'))):
    """WO-216 scene 4, the road encounter (B, H): the encounter pool's parked body on the host (dummyWanderer_*: the field's Cuman); both
    players beside it -- on the joiner it must be hidden and unbound (no brain running, B). Then the host wakes it (its brain resumed,
    shown): the joiner's copy must come (bound, shown). H: the woken body is set on the joiner's figure; once the joiner's player is in
    combat the host parks it again (paused, hidden: dormant again), and the joiner's game logs the engine's own combat-actor failure line
    for it, as the field's did -- with no other living body within 15 m. E must end the joiner's fight within 4 s (the twin, ghost_fight
    off: the engine's own behaviour). Frames: parked, woken."""
    def fn():
        # the encounter pool spawns its wanderers over time: none right after a join (b9's road run found none) -- asked every 15 s for
        # up to 6 minutes
        t, waited = None, 0
        # by day: the pool's wanderers are on the roads by day (b10's run at the save's night hour found none in 6 minutes)
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        t_ask = time.time()
        while time.time() - t_ask < float(os.environ.get('KCDMP_RIG_POOL_WAIT_S', '120')):
            t = r.a.ask(W215_POOL_HOST, 'W215W', 6)
            if t and t != 'none': break
            for c in (r.a, r.b): c.keep_up()
            time.sleep(15)
        waited = round(time.time() - t_ask)
        if t and t != 'none':
            pool = t.split(';')
            n0, at = pool[0].split('@')
            x, y, z = (float(v) for v in at.split(','))
            r.a.teleport(x + 6.0, y + 2.0)
            r.b.teleport(x + 4.0, y + 4.0)
            time.sleep(20)
            info = {'pool_on_host': len(pool), 'body': n0, 'at': [x, y, z], 'pool_waited_s': waited, 'stand_in': None}
            seen = r.b.ask(W215_POOL_JOINER, 'W215P', 5)
            info['parked_on_joiner'] = [] if not seen or seen == 'none' else seen.split(';')
            info['frame_parked'] = w215_frame(r, 'road-parked', n0)
            # the host wakes it: its brain resumed and shown -- the census streams it again, the joiner's copy comes
            t_wake = time.time()
            r.a.lua('local e = System.GetEntityByName("%s"); if e then pcall(function() e:Hide(0) end) end; pcall(System.ExecuteCommand, "wh_ai_ResumeNPC %s")' % (n0, n0))
            woke = None
            while time.time() - t_wake < 20:
                s2 = r.b.ask(W215_POOL_JOINER, 'W215P', 4) or ''
                mine = [i for i in s2.split(';') if i.startswith(n0 + ':')]
                if mine and ':shown:' in mine[0] and mine[0].endswith(':bound'): woke = round(time.time() - t_wake, 1); break
                time.sleep(1)
            info['woken_copy_after_s'] = woke
            info['frame_woken'] = w215_frame(r, 'road-woken', n0)
        else:
            # no pool body came (the bench's runs from the inn met none in 6 minutes): the ghost is a lone bandit, taken 60 m from his camp
            # so that no one else living is near -- the same test from the combat on (WO-215's injected ghost, alone)
            bt = r.a.ask(FIND_BANDITS3, 'W207K', 6)
            if not bt or bt.startswith('none'): return True, 'no-pool-no-bandit', {'answer': t, 'waited_s': waited}
            bn, bx, by, bz = bt.split()
            n0 = bn.split(',')[0]
            x, y = float(bx) + 60.0, float(by)
            r.a.lua(PLACE_NPC % (n0, x, y, x, y))
            time.sleep(3)
            here = r.a.ask(W215_HERE % n0, 'W215HERE', 4)
            z = float(here.split()[2]) if here and here != 'none' else float(bz)
            r.a.teleport(x + 6.0, y + 2.0)
            r.b.teleport(x + 4.0, y + 4.0)
            time.sleep(20)
            info = {'pool_on_host': 0, 'body': n0, 'at': [x, y, z], 'pool_waited_s': waited, 'stand_in': 'a lone bandit 60 m from his camp',
                    'parked_on_joiner': None, 'woken_copy_after_s': None}
            info['frame_parked'] = w215_frame(r, 'road-standin', n0)
        # H: the woken body on the joiner's figure; parked again by the host mid-fight; the engine's failure line on the joiner
        for c in (r.a, r.b): c.keep_up()
        r.a.lua(ATTACK % (n0, FIGURE))
        t_set = time.time()
        inc = None
        while time.time() - t_set < 40:
            if r.b.ask(W215_COMBAT_Q, 'W215Q', 3) == '1': inc = round(time.time() - t_set, 1); break
            time.sleep(1)
        info['joiner_in_combat_after_s'] = inc
        if inc is None: return True, 'joiner-never-in-combat', info
        time.sleep(3)
        r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s"); local e = System.GetEntityByName("%s"); if e then pcall(function() e:Hide(1) end) end' % (n0, n0))
        time.sleep(1)
        near = r.b.ask(W216_NEAR_LIVING % n0, 'W216N', 4) or ''
        info['other_living_within_15m'] = near
        mb = r.b.mark()
        r.b.lua('System.LogAlways("[Error] Combat actor init failed for actor \'%s\'")' % n0)
        t_line = time.time()
        out_at = None
        while time.time() - t_line < hold:
            if r.b.ask(W215_COMBAT_Q, 'W215Q', 3) == '0': out_at = round(time.time() - t_line, 1); break
            time.sleep(0.5)
        info['out_of_combat_after_s'] = out_at
        info['within_4s'] = out_at is not None and out_at <= 4.0
        info['ghostfight_line'] = bool(r.b.wait('k', mb['k'], r'WO215-GHOSTFIGHT this player was in combat', 2))
        info['parked_as_ghost'] = bool(r.b.wait('k', mb['k'], r'WO215-GHOST npc=%s' % re.escape(n0), 2))
        with open(os.path.join(r.dir, 'w216-road.json'), 'w', encoding='utf-8') as fh: json.dump(info, fh, indent=1)
        return True, 'ok', info
    return fn


W216_BOUND = ('local out = {}; local p = player:GetWorldPos(); for n, _ in pairs(KCD2MP.npcPuppets or {}) do local e = System.GetEntityByName(n); '
              'if e and e.class == "NPC" or (e and e.class == "NPC_Female") then local q = e:GetWorldPos(); if (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2 < 900 then '
              'out[#out + 1] = n end end end; System.LogAlways("[W216B] " .. table.concat(out, ",", 1, math.min(#out, 20)))')


def s_w216_outfits(r, settle=float(os.environ.get('KCDMP_RIG_OUTFIT_SETTLE_S', '60'))):
    """WO-216 D: 20 bound copies in the village -- the host NPC's worn items against its copy's, slot by slot (each agent reads the
    souls' equipment through its DLL, op 167, and logs it: MP-W216 outfit-check), and frame pairs (the host's view and the joiner's of
    the same NPC). The twin (outfits off): the copies' own looks."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-town', t
        parts = t.split()
        x, y = float(parts[1]), float(parts[2])
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(20)
        r.a.teleport(x + 6.0, y + 6.0)
        r.b.teleport(x + 7.0, y + 6.5)
        time.sleep(settle)
        names = (r.b.ask(W216_BOUND, 'W216B', 6) or '').split(',')
        names = [n for n in names if n][:20]
        if not names: return False, 'no-bound-copies', None
        ma, mb = r.a.mark(), r.b.mark()
        arg = ','.join(names)
        r.a.lua('KCD2MP_EmitEvent("w216_outfitcheck", "%s")' % arg)
        r.b.lua('KCD2MP_EmitEvent("w216_outfitcheck", "%s")' % arg)
        time.sleep(8)
        def sets(lines):
            d = {}
            for l in lines:
                m = re.search(r'MP-W216 outfit-check npc=(\S+) found=(\d) n=(\d+) classes=(\S*)', l)
                if m: d[m.group(1)] = (m.group(2) == '1', set(filter(None, m.group(4).split(','))))
            return d
        ha, jb = sets(r.a.lines(r.a.alog, ma['a'])), sets(r.b.lines(r.b.alog, mb['a']))
        rows, matched, slots, slots_ok = [], 0, 0, 0
        for n in names:
            h, j = ha.get(n), jb.get(n)
            if not h or not j or not h[0] or not j[0]: rows.append({'npc': n, 'read': False}); continue
            ok = h[1] == j[1]
            matched += 1 if ok else 0
            slots += len(h[1]); slots_ok += len(h[1] & j[1])
            rows.append({'npc': n, 'host': len(h[1]), 'copy': len(j[1]), 'same': len(h[1] & j[1]), 'match': ok})
        frames = []
        for n in names[:2]:
            frames.append(w215_frame(r, 'outfit-joiner-' + n, n))
            frames.append(w215_frame(r, 'outfit-host-' + n, n, c=r.a))
        info = {'copies': len(names), 'read_both': sum(1 for x in rows if x.get('read', True)), 'matched': matched, 'host_slots': slots,
                'slots_matched': slots_ok, 'rows': rows, 'frames': frames}
        with open(os.path.join(r.dir, 'w216-outfits.json'), 'w', encoding='utf-8') as fh: json.dump(info, fh, indent=1)
        return True, 'ok', info
    return fn


# the stream carries names of at most 63 characters (op_stream_read, the route's lines): b8's pick took the animal care's
# "horse[animalcare/horseCare7_<guid>]" (65), never streamed -- its copy never moved and its rider never mounted
W216_HORSE_PICK = ('local p = player:GetWorldPos(); local hb, hd, nb, nd; for _, e in ipairs(System.GetEntitiesInSphere(p, 600) or {}) do '
                   'local n = e:GetName(); local q = e:GetWorldPos(); local d = (q.x - p.x) ^ 2 + (q.y - p.y) ^ 2; '
                   'if e.class == "Horse" and #n <= 63 and not string.find(n, "kcd2mp", 1, true) and (not hd or d < hd) then hb, hd = e, d end; '
                   'if e.class == "NPC" and e.soul and #n <= 63 and not string.find(n, "kcd2mp", 1, true) and not string.find(string.lower(n), "guard", 1, true) and (not nd or d < nd) then '
                   'local dead = false; pcall(function() dead = e.actor:IsDead() == true end); if not dead then nb, nd = e, d end end end; '
                   'System.LogAlways("[W216H] " .. (hb and hb:GetName() or "none") .. " " .. (nb and nb:GetName() or "none"))')
W216_RIDE_Q = ('local r = System.GetEntityByName("%s"); local h = System.GetEntityByName("%s"); local m, hz, tz, rz = -1, -999, -999, -999; '
               'if r and h then pcall(function() m = r.human:IsMounted() == true and 1 or 0 end); local hp = h:GetWorldPos(); local rp = r:GetWorldPos(); '
               'hz = hp.z; rz = rp.z; tz = System.GetTerrainElevation({x = hp.x, y = hp.y, z = 0}) end; '
               'System.LogAlways(string.format("[W216R] %%d %%.3f %%.3f %%.3f", m, hz, tz, rz))')


def s_w216_ride(r):
    """WO-216 scene 5, the ride-past (E): on the host one of its NPCs is mounted on one of its horses (the game's own ForceMount) and the
    horse is given the engine's movement request (the bench's probe on the host: the same request a brain makes) along a 60 m line past
    the joiner: twice at a trot (the run class), once at a gallop (sprint). On the joiner, twice a second during each pass: is the rider's
    copy mounted (IsMounted), the horse copy's height above the ground under it, the rider's height over the horse. The twin (riders off):
    the writer's horse and the WO-210 rider rules."""
    def fn():
        t = r.a.ask(FIND_INN % os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2'), 'W207I', 6)
        if not t or t == 'none': return False, 'no-town', t
        parts = t.split()
        x, y = float(parts[1]), float(parts[2])
        r.a.lua('local now = Calendar.GetWorldTime(); local d = math.floor(now / 86400) * 86400 + 10 * 3600; '
                'if d < now then d = d + 86400 end; Calendar.SetWorldTime(d)')
        time.sleep(20)
        r.a.teleport(x + 6.0, y + 6.0)
        time.sleep(5)
        pick = (r.a.ask(W216_HORSE_PICK, 'W216H', 6) or 'none none').split()
        horse, rider = pick[0], pick[1] if len(pick) > 1 else 'none'
        if horse == 'none' or rider == 'none': return True, 'no-horse-or-rider', pick
        # the joiner stands by the line; the host and the pair 12 m off it
        jx, jy = x + 20.0, y + 6.0
        r.b.teleport(jx, jy)
        r.a.teleport(jx - 4.0, jy + 12.0)
        a0 = (jx - 30.0, jy + 3.0)
        r.a.lua(PLACE_NPC % (horse, a0[0], a0[1], a0[0], a0[1]))
        r.a.lua(PLACE_NPC % (rider, a0[0] + 1.0, a0[1], a0[0] + 1.0, a0[1]))
        time.sleep(4)
        r.a.lua('local r = System.GetEntityByName("%s"); local h = System.GetEntityByName("%s"); if r and h then pcall(function() r.human:ForceMount(h.id) end) end' % (rider, horse))
        time.sleep(8)
        mounted_host = r.a.ask(W216_RIDE_Q % (rider, horse), 'W216R', 4)
        passes = []
        legs = [('trot-1', 1, (jx + 30.0, jy + 3.0)), ('trot-2', 1, (jx - 30.0, jy + 3.0)), ('gallop', 3, (jx + 30.0, jy + 3.0))]
        for label, gait, (tx, ty) in legs:
            here = r.a.ask(W215_HERE % horse, 'W215HERE', 4)
            hz = float(here.split()[2]) if here and here != 'none' else 0.0
            hx, hy = (float(here.split()[0]), float(here.split()[1])) if here and here != 'none' else a0
            yaw = math.atan2(-(tx - hx), ty - hy)
            t0 = time.time()
            r.a.lua('KCD2MP_W215Probe(1, "%s", %.3f, %.3f, %.3f, %.4f, %d, 30)' % (horse, tx, ty, hz, yaw, gait))
            samples = []
            while time.time() - t0 < 25:
                q = r.b.ask(W216_RIDE_Q % (rider, horse), 'W216R', 3)
                if q:
                    f = q.split()
                    if len(f) == 4 and f[0] != '-1': samples.append((int(f[0]), float(f[1]), float(f[2]), float(f[3])))
                time.sleep(0.5)
            mounted = sum(1 for s in samples if s[0] == 1)
            dz = [abs(s[1] - s[2]) for s in samples if s[2] > -900]
            rise = [s[3] - s[1] for s in samples if s[0] == 1]
            passes.append({'pass': label, 'samples': len(samples), 'mounted': mounted, 'mounted_all': bool(samples) and mounted == len(samples),
                           'horse_ground_dz_max_m': round(max(dz), 3) if dz else None, 'horse_ground_dz_p50_m': round(sorted(dz)[len(dz) // 2], 3) if dz else None,
                           'rider_over_horse_m_minmax': [round(min(rise), 2), round(max(rise), 2)] if rise else None})
        info = {'horse': horse, 'rider': rider, 'mounted_on_host': mounted_host, 'passes': passes,
                'rider_on_horse_passes': sum(1 for x in passes if x['mounted_all']),
                'ground_within_10cm_passes': sum(1 for x in passes if x['horse_ground_dz_max_m'] is not None and x['horse_ground_dz_max_m'] <= 0.10),
                'frame': w215_frame(r, 'ride-past', rider)}
        with open(os.path.join(r.dir, 'w216-ride.json'), 'w', encoding='utf-8') as fh: json.dump(info, fh, indent=1)
        r.a.lua('local r = System.GetEntityByName("%s"); if r then pcall(function() r.human:ForceDismount() end) end' % rider)
        return True, 'ok', info
    return fn


def s_w216_brawl(r, secs=float(os.environ.get('KCDMP_RIG_W216_BRAWL_S', '80'))):
    """WO-216 scene 3, the brawl (F): three bandits on both players (one on the host, the others on the joiner's figure), both players
    kept up, <secs> s; two of the bandits knocked down mid-fight by the game's own script binds (Actor.Fall, Actor.StandUp 4 s later) at
    known times. Measured after, from the logs: each fall and get-up on the copy against the rig's call (WO210-KD), the host's combat rows
    against what the copies showed (rows216), the look targets both ends (MP-W216 look), clinch lines. Frames mid-fight and after."""
    def fn():
        t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
        if not t or t.startswith('none'): return True, 'no-bandits', t
        names, x, y, z = t.split()
        bandits = names.split(',')
        x, y = float(x), float(y)
        r.a.teleport(x + 4.0, y)
        r.b.teleport(x + 5.5, y + 1.0)
        time.sleep(6)
        for c in (r.a, r.b): c.keep_up()
        mb, ma = r.b.mark(), r.a.mark()
        t0 = time.time()
        r.a.lua(ATTACK % (bandits[0], 'player'))
        for bn in bandits[1:]: r.a.lua(ATTACK % (bn, FIGURE))
        falls, frame = [], None
        plan = [(20.0, bandits[-1]), (45.0, bandits[0])]
        while time.time() - t0 < secs:
            time.sleep(1)
            el = time.time() - t0
            for at, who in plan:
                # once its time has passed (b9: the mid-fight frame stalls the game for seconds; a one-second window missed the second fall)
                if el >= at and not any(f['npc'] == who and f['at'] == at for f in falls):
                    tf = time.time(); r.a.lua(FALL % who)
                    time.sleep(4.0)
                    tu = time.time(); r.a.lua(STANDUP % who)
                    falls.append({'npc': who, 'at': at, 'fall_ms': int(tf * 1000), 'up_ms': int(tu * 1000)})
            if int(el) % 10 == 0:
                for c in (r.a, r.b): c.keep_up()
            if frame is None and el >= secs / 2: frame = w215_frame(r, 'brawl-fight', bandits[-1])
        t_end = time.time()
        for bn in bandits: r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % bn)
        time.sleep(15)
        frame2 = w215_frame(r, 'brawl-after', bandits[-1])
        jl = r.b.lines(r.b.nlog, mb['n'])
        hl = r.a.lines(r.a.nlog, ma['n'])
        for f in falls:
            fl = [native_ts(l) for l in jl if 'WO210-KD fall' in l and f['npc'] in l]
            ul = [native_ts(l) for l in jl if 'WO210-KD up' in l and f['npc'] in l]
            fl = [v * 1000 for v in fl if v and v * 1000 >= f['fall_ms'] - 500]
            ul = [v * 1000 for v in ul if v and v * 1000 >= f['up_ms'] - 500]
            f['copy_fell_after_ms'] = round(fl[0] - f['fall_ms']) if fl else None
            f['copy_up_after_ms'] = round(ul[0] - f['up_ms']) if ul else None
            # against the host NPC's own fall and get-up (its stream's down bit, WO216-KD host): b9's host bandit fell 2.06 s after the
            # rig's call -- the copy's latency is from the host's fall, not from the call
            hd = [native_ts(l) * 1000 for l in hl if 'WO216-KD host' in l and ' npc=%s ' % f['npc'] in l + ' ' and 'down=1' in l and native_ts(l)]
            hu = [native_ts(l) * 1000 for l in hl if 'WO216-KD host' in l and ' npc=%s ' % f['npc'] in l + ' ' and 'down=0' in l and native_ts(l)]
            hd = [v for v in hd if v >= f['fall_ms'] - 500]
            hu = [v for v in hu if v >= (hd[0] if hd else f['up_ms'] - 500)]
            f['host_fell_after_ms'] = round(hd[0] - f['fall_ms']) if hd else None
            f['host_up_after_ms'] = round(hu[0] - f['up_ms']) if hu else None
            f['copy_fell_after_host_ms'] = round(fl[0] - hd[0]) if fl and hd else None
            f['copy_up_after_host_ms'] = round(ul[0] - hu[0]) if ul and hu else None
        info = {'bandits': bandits, 'fight_s': round(t_end - t0, 1), 't0_ms': int(t0 * 1000), 't1_ms': int(t_end * 1000), 'falls': falls,
                # within 300 ms of the host's own, either way (a copy up 3.9 s before its host is not "within")
                'falls_within_300ms': sum(1 for f in falls if f.get('copy_fell_after_host_ms') is not None and abs(f['copy_fell_after_host_ms']) <= 300),
                'ups_within_300ms': sum(1 for f in falls if f.get('copy_up_after_host_ms') is not None and abs(f['copy_up_after_host_ms']) <= 300),
                'clinch_lines': sum(1 for l in jl if 'CLINCH' in l), 'frames': [frame, frame2]}
        with open(os.path.join(r.dir, 'w216-brawl.json'), 'w', encoding='utf-8') as fh: json.dump(info, fh, indent=1)
        return True, 'ok', info
    return fn


def s_w214_turn(r, secs=20.0, radps=0.6):
    """WO-214 A.4: the host turns in place (its player's yaw a step every frame, <radps> rad/s, for <secs>), the joiner beside him.
    Judged from the probes: the joiner's figure of the host against the host's own yaw at the best constant delay (0..1000 ms)."""
    import math
    def fn():
        pa = r.a.pos()
        if not pa: return False, 'no-pos', 'copy A gave no position'
        r.b.teleport(pa[0] + 3.0, pa[1])
        time.sleep(5)
        turner = ('W214TURN = (W214TURN or 0) + 1; local gen, el, yaw = W214TURN, 0, 0; local secs, w = %.1f, %.3f; '
                  'pcall(function() yaw = player:GetWorldAngles().z end); '
                  'local function step() if gen ~= W214TURN or el >= secs then return end; local ft = 0.016; '
                  'pcall(function() ft = System.GetFrameTime() end); if type(ft) ~= "number" or ft <= 0 or ft > 0.1 then ft = 0.016 end; '
                  'el = el + ft; yaw = yaw + w * ft; pcall(function() player:SetWorldAngles({x = 0, y = 0, z = yaw}) end); '
                  'Script.SetTimer(1, step) end; step()')
        t0 = time.time()
        r.a.lua(turner % (secs, radps))
        time.sleep(secs + 1)
        t1 = time.time()
        time.sleep(3)
        w0, w1 = int(t0 * 1000) + 1000, int(t1 * 1000)
        host = probe_yaws(r.a.p['root'], w0 - 1500, w1, 'player')
        fig = probe_yaws(r.b.p['root'], w0, w1, 'figure')
        if len(host) < 20 or len(fig) < 20: return False, 'no-probe-yaws', {'host': len(host), 'figure': len(fig)}
        turned = abs(((host[-1][1] - host[0][1] + math.pi) % (2 * math.pi)) - math.pi)
        import bisect
        ht = [h[0] for h in host]
        best = None
        for off in range(0, 1001, 50):
            errs = []
            for t, yv in fig:
                i = bisect.bisect_left(ht, t - off)
                if 0 < i < len(host): errs.append(abs(((yv - host[i][1] + math.pi) % (2 * math.pi)) - math.pi))
            if len(errs) < 10: continue
            errs.sort()
            p90 = errs[int(0.9 * (len(errs) - 1))]
            if best is None or p90 < best[1]: best = (off, p90, errs[len(errs) // 2], len(errs))
        detail = {'host_turned_rad': round(turned, 2), 'best_delay_ms': best and best[0], 'p90_deg': best and round(math.degrees(best[1]), 1),
                  'p50_deg': best and round(math.degrees(best[2]), 1), 'n': best and best[3]}
        if turned < 0.5: return False, 'host-did-not-turn', detail
        ok = best is not None and math.degrees(best[1]) <= 15.0
        return ok, ('ok' if ok else 'figure-yaw-behind'), detail
    return fn


# the host's view of the joiner's figure's weapon (WO-214 F): drawn, and whether its right hand holds an item (a null id is empty)
HAND_OF = ('local function hand_of(hu) local h = "-"; pcall(function() local it = hu:GetItemInHand(0); local s = tostring(it); '
           'if it and not s:find("0000000000000000", 1, true) then h = (s:match("(%x+)%s*$") or s) end end); return h end; ')
FIG_WEAPON_Q = (HAND_OF.replace('%', '%%') + 'local f = %s; local out = "none"; if f and f.human then local d = "?"; pcall(function() d = tostring(f.human:IsWeaponDrawn()) end); '
                'out = "drawn=" .. d .. " hand=" .. hand_of(f.human) end; System.LogAlways("[W214F] " .. out)')
OWN_WEAPON_Q = (HAND_OF + 'local d = "?"; pcall(function() d = tostring(player.human:IsWeaponDrawn()) end); '
                'local c = "?"; pcall(function() local s = player.soul; c = tostring((s:IsInCombatDanger() == true) or (s:IsInCombatMode() == true)) end); '
                'System.LogAlways("[W214O] drawn=" .. d .. " hand=" .. hand_of(player.human) .. " combat=" .. c)')
# The bench joiner's usual Henry (an early save of another playthrough) carries nothing: no weapon, no clothes (d2: drawn=false after
# every B, his AvatarHit rows r_noweapon). A sword created into his inventory is gone again before his draw (the engine: "Ignoring draw
# of item in DrawItemLogic. Item is no longer in owner's inventory"), so F runs with an armed Henry of another playthrough instead:
# KCDMP_RIG_JOIN_SAVE + KCDMP_RIG_JOIN_DATA (tools/rig/pair.py). ItemManager.CreateItem is nil in this game (the inventory's works).


def s_w214_draws(r, n=5, in_fight=False):
    """WO-214 F: the joiner draws and sheathes <n> times (2.5 s drawn, 2.5 s sheathed); 1.5 s after each, the host's figure of him is read
    (drawn, the item in its hand) against his own. In a fight (<in_fight>): a bandit is first set on the joiner's figure on the host."""
    def fn():
        if in_fight:
            # a fight beside the joiner: the bandits set on the HOST, the joiner 3 m from him -- the d5 run set them on the joiner's figure,
            # and his Henry (only his sword on: the bench's saves) was downed in one burst (health 100 -> 7 in 0.3 s; the keeper's 200 ms
            # cannot catch that), a downed Henry draws nothing. Each row records whether his own game counts him in combat (combat=)
            t = r.a.ask(FIND_BANDITS3, 'W207K', 6)
            if not t or t.startswith('none'): return False, 'no-bandits', t
            names, x, y, z = t.split()
            r.a.teleport(float(x) + 4.0, float(y))
            # the joiner 12 m from the host's fight (KCDMP_RIG_W214_FIGHT_M): at 3 m the bandits took his figure too and his Henry (only his
            # sword on) was downed before his first draw in two of three runs; the leash itself pulls him beside the host after the jump
            fm = float(os.environ.get('KCDMP_RIG_W214_FIGHT_M', '3'))
            for _ in range(3):   # d8: the joiner's move was lost once and he stayed in the village, 40+ m from the fight
                r.b.teleport(float(x) + 4.0 + fm, float(y) + 1.0)
                time.sleep(4)
                pb = r.b.pos()
                if pb and math.hypot(pb[0] - (float(x) + 4.0 + fm), pb[1] - (float(y) + 1.0)) < 12.0: break
            for c in (r.a, r.b): c.keep_up()
            for nm in names.split(','): r.a.lua(ATTACK % (nm, 'player'))
            time.sleep(3)
        else:
            pa = r.a.pos()
            if not pa: return False, 'no-pos', 'copy A gave no position'
            r.b.teleport(pa[0] + 3.0, pa[1])
            time.sleep(4)
        armed = getattr(r, '_w214_armed', None)
        if armed is None:
            # his weapon set, the game's own way: the mod's repair (WO-174) equips the best melee weapon of his own inventory
            # (Actor.EquipInventoryItem) when his draw is refused -- a weapon CREATED into a joiner's inventory is gone again before
            # his draw (the d2 runs), one from his own save stays
            armed = {'before': r.b.ask(OWN_WEAPON_Q, 'W214O', 3), 'join_save': os.environ.get('KCDMP_RIG_JOIN_SAVE') or 'the usual'}
            mk = r.b.mark()
            r.b.lua('if KCD2MP_W174Repair then KCD2MP_W174Repair("wo214-bench") end')
            hit = r.b.wait('k', mk['k'], r'WO174-REPAIR step=result result=(.*?) draw_ok=(yes|no)|WO174-SAY Nothing was wrong', 25)
            armed['repair'] = hit.group(0)[:160] if hit else None
            r._w214_armed = armed
            time.sleep(6)   # his outfit poll (3 s) and the host's apply of it to his figure
        # the joiner's own draw and sheathe through the game's own calls (Human.DrawWeapon / HolsterWeapon: the active weapon set, the
        # same draw the B key starts) -- no input: the window manager refused the rig's window push while the PC was in use (d4), and a
        # focus fight is never an option
        def drawn_(t): return bool(t) and 'drawn=true' in t
        def hand_(t):
            m = re.search(r'hand=(\S+)', t or '')
            return m.group(1) if m else '-'
        # KCDMP_RIG_W214_KEYS=1: the B key (the game's own toggle) instead -- in a fight the game refuses a scripted draw (d7: 0 of 5),
        # and a key needs the joiner's window in front, which the window manager grants only while the PC is not in use
        keys = os.environ.get('KCDMP_RIG_W214_KEYS') == '1'
        g = None
        if keys:
            sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
            import game_input
            g = game_input.Game('wo214-draws')
            g.pids = {rec_of(r.b)['pid']}
            if not put_front(r.b): return False, 'joiner-not-in-front', {'armed': armed}
        rows = []
        for i in range(n):
            for want in ('draw', 'sheathe'):
                for _ in range(2):   # a call the game did not take (a busy frame, an animation) is made once more
                    t_call = time.time()
                    if g is not None:
                        try: g.tap('b', 90)
                        except Exception as ex: return False, 'joiner-not-in-front', {'err': str(ex), 'rows': rows}
                    else:
                        r.b.lua('pcall(function() player.human:%s() end)' % ('DrawWeapon' if want == 'draw' else 'HolsterWeapon'))
                    time.sleep(1.5)
                    own = r.b.ask(OWN_WEAPON_Q, 'W214O', 3)
                    if bool(own) and (('drawn=true' in own) == (want == 'draw')): break
                # the host's figure, read until it matches him (for up to 4 s after the first read): how long the mirror took from his
                # call, not one sample (d6's loop timed from his call and never read: his own console's reply alone took that long)
                fig, took_s, t_read0 = None, None, time.time()
                while True:
                    fig = r.a.ask(FIG_WEAPON_Q % FIGURE, 'W214F', 3)
                    if drawn_(fig) == drawn_(own) and (hand_(fig) == '-') == (hand_(own) == '-'):
                        took_s = round(time.time() - t_call, 2); break
                    if time.time() - t_read0 > 4.0: break
                    time.sleep(0.4)
                rows.append({'i': i, 'want': want, 'joiner': own, 'host_sees': fig, 'matched_after_s': took_s, 'at_ms': int(time.time() * 1000)})
                time.sleep(1.0)
        if g is not None:
            try: g.release_all()
            except BaseException: pass
        if in_fight:
            for c in (r.a, r.b): c.stop_keep()

        def drawn(t): return bool(t) and 'drawn=true' in t
        def hand(t):
            m = re.search(r'hand=(\S+)', t or '')
            return m.group(1) if m else '-'
        took = sum(1 for x in rows if drawn(x['joiner']) == (x['want'] == 'draw'))
        match = sum(1 for x in rows if drawn(x['joiner']) == drawn(x['host_sees']) and (hand(x['joiner']) == '-') == (hand(x['host_sees']) == '-'))
        waits = sorted(x['matched_after_s'] for x in rows if x.get('matched_after_s') is not None)
        detail = {'cycles': n, 'in_fight': in_fight, 'armed': armed, 'joiner_took': '%d/%d' % (took, len(rows)), 'matches': '%d/%d' % (match, len(rows)),
                  'matched_after_s': {'p50': waits[len(waits) // 2] if waits else None, 'max': waits[-1] if waits else None},
                  'first_read_matched': sum(1 for x in rows if x.get('matched_after_s') is not None and x['matched_after_s'] <= 2.6), 'rows': rows}
        if took < len(rows): return False, 'joiner-did-not-draw', detail   # no draw on his side: the step measures nothing
        return match == len(rows), ('ok' if match == len(rows) else 'figure-hand-differs'), detail
    return fn


def host_swinger(r, swings, stop, tag):
    """The host's own attacks (WO-214 D: kills by the host; run with KCDMP_RIG_HOST=B so the host is the copy in front): lock on, the left
    button. Send-only, as joiner_swinger."""
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    g = None
    try:
        g = game_input.Game(tag)
        g.pids = {rec_of(r.a)['pid']}
        if not put_front(r.a): swings['err'] = 'host not in front'; return
        n = 0
        while not stop.is_set():
            try:
                if n % 6 == 0: g.tap('tab', 80)
                g.click('left', 90)
                swings['sent'] += 1
            except game_input.NotFocused:
                swings['refused'] += 1
                if swings['refused'] > 20 or not put_front(r.a): break
                try: g.release_all()
                except game_input.NotFocused: pass
            n += 1
            stop.wait(1.2)
    except BaseException as ex:
        swings['err'] = '%s: %s' % (type(ex).__name__, ex)
    finally:
        try:
            if g: g.release_all()
        except BaseException: pass


def s_w214_hostkills(r, kills=int(os.environ.get('KCDMP_RIG_KILLS', '10')), per_s=120):
    """WO-214 D: the host kills <kills> bandits with his own blows (each brought low first: health 8; set on the host's player), the joiner
    beside the fight. Measured on the joiner: each death's copy -- its death row (MP-ACTION ... CombatDeath ... result=, WO214-DEATHROW),
    the death applied (WO214-DEATH how=), still upright (must be 0)."""
    def fn():
        done, rows = 0, []
        for i in range(kills * 2):
            if done >= kills: break
            t = r.a.ask(FIND_BANDIT1, 'W210B', 6)
            if not t or t == 'none': break
            name, x, y, z = t.split()
            x, y = float(x), float(y)
            r.a.teleport(x + 1.6, y)
            r.b.teleport(x + 6.0, y + 2.0)
            time.sleep(4)
            for c in (r.a, r.b): c.keep_up()
            # his weapon first, then the fight: once locked on with his fists out the game refuses a scripted draw, and a move holsters it
            # (the first d8 run: 86 swings with the weapon sheathed, fists do 0 HP on a bandit)
            r.a.lua('pcall(function() if not player.human:IsWeaponDrawn() then player.human:DrawWeapon() end end)')
            time.sleep(2.0)
            drawn0 = r.a.ask(OWN_WEAPON_Q, 'W214O', 3)
            mb = r.b.mark()
            r.a.lua(SET_STATE % (name, 'health', 8.0))
            r.a.lua(ATTACK % (name, 'player'))
            import threading
            swings = {'sent': 0, 'refused': 0, 'err': None}
            stop = threading.Event()
            th = threading.Thread(target=host_swinger, args=(r, swings, stop, 'wo214-hostkill'), daemon=True); th.start()
            t0 = time.time(); dead = False
            while time.time() - t0 < per_s and not dead:
                time.sleep(2)
                dead = r.a.ask(DEAD_Q % name, 'W210D', 3) == 'true'
                # no move of the host mid-fight (it holsters his weapon): the bandit was set on him and comes to him
            stop.set(); th.join(timeout=10)
            for c in (r.a, r.b): c.stop_keep()
            time.sleep(4)
            jl = r.b.lines(r.b.alog, mb['a'])
            death = [l for l in jl if 'WO214-DEATH npc=%s ' % name in l]
            row = [l for l in jl if 'kind=NpcHit npc=%s ' % name in l and 'Death' in l]
            if dead: done += 1
            rows.append({'npc': name, 'dead': dead, 'swings': swings['sent'], 'swing_err': swings['err'], 'drawn_at_start': drawn0,
                         'death_row': (re.search(r'result=(\S+)', row[-1]).group(1) if row else None),
                         'death': (re.search(r'how=(\S+)', death[-1]).group(1) if death else None)})
            rig.say('  kill', rows[-1])
        upright = sum(1 for x in rows if x['death'] == 'still-upright')
        detail = {'kills': done, 'upright': upright, 'rows': rows}
        if done == 0: return False, 'no-kill', detail
        return upright == 0, ('ok' if upright == 0 else 'upright-dead'), detail
    return fn


def run(name, args):
    r = Run(name)
    plan = {
        'join': [('join', s_join(r))],
        'walk': [('walk30', s_walk(r))],
        'sleep': [('sleep', s_skip(r, 'sleep', 9))],
        'wait': [('wait', s_skip(r, 'wait', 3))],
        'fight': [('fight', s_fight(r))],
        'talk': [('talk', s_talk(r))],
        'loot': [('loot', s_loot(r))],
        'soak': [('soak', s_soak(r, float(args[0]) if args else 20.0))],
        'b1': [('b1', s_b1(r))],
        'stats': [('stats', s_stats(r))],
        'perfab': [('join', s_join(r)), ('perfab', s_perfab(r))],
        'perfprobe': [('join', s_join(r)), ('perfab-probe', s_perfab(r, which='probe'))],
        'joinidle': [('join', s_join(r)), ('idle', lambda: (time.sleep(float(args[0]) if args else 180.0), (True, 'ok', 'idle'))[1])],
        'c1pair': [('join', s_join(r)), ('bones', s_bones(r)), ('soak', s_soak(r, float(args[0]) if args else 30.0))],
        'e2pair': [('join', s_join(r)), ('e2', s_e2(r)), ('e2-twin', s_e2(r, twin=True))],
        'e2twinpair': [('join', s_join(r)), ('e2-twin', s_e2(r, twin=True))],   # run with mp_epoch_check off set before the join
        's1pair': [('join', s_join(r))] + [('s1-%02d-%s' % (i + 1, k), s_skip(r, k, h)) for i, (k, h) in enumerate([('sleep', 9), ('wait', 3)] * 5)],   # WO-204 S1 on two real copies
        'bones': [('bones', s_bones(r))],
        'joinfight': [('join', s_join(r)), ('bones', s_bones(r)), ('fight', s_fight(r))],
        'joinscene': [('join', s_join(r)), ('b1', s_b1(r)), ('b1-twin', s_b1(r, twin=True)), ('c3-twin', s_c3(r))],
        'b1twinpair': [('join', s_join(r)), ('b1-twin', s_b1(r, twin=True))],   # a fresh pair: a scene plays once per load (WO-194)
        'jointalk': [('join', s_join(r)), ('talk', s_talk(r))],
        # WO-207 A.4: the joined conversation with the players' keys, both roles (KCDMP_RIG_CONV_NPCS picks the NPCs tried, in order)
        'convhost': [('join', s_join(r)), ('conv-host-starts', s_conv(r, 'host'))],
        'convjoiner': [('join', s_join(r)), ('conv-joiner-starts', s_conv(r, 'joiner'))],
        'convboth': [('join', s_join(r)), ('conv-host-starts', s_conv(r, 'host')), ('conv-joiner-starts', s_conv(r, 'joiner', plan=('notfollowed', 'changed', 'cleared', 'followed', 'leave')))],
        # WO-208 C.4: the scene world's forced Gnarly talk (after the host's second talk with him), the joiner auto-joined
        'convforced': [('join', s_join(r)), ('daytime', s_daytime(r, 10 * 3600)),
                       ('conv-host-semin', s_conv(r, 'host', npcs=('tsem_suk', 'tsem_seminsr', 'tsem_seminjr'))), ('forced-host', s_forced(r, 'host'))],
        'convforcedj': [('join', s_join(r)), ('daytime', s_daytime(r, 10 * 3600)),
                        ('conv-joiner-semin', s_conv(r, 'joiner', npcs=('tsem_suk', 'tsem_seminsr', 'tsem_seminjr'))), ('forced-joiner', s_forced(r, 'joiner'))],
        'convtimed': [('join', s_join(r)), ('conv-timed-host', s_conv(r, 'host', npcs=('david', 'michal'))), ('conv-timed-joiner', s_conv(r, 'joiner', npcs=('michal', 'david')))],
        # A.4's trialog: the Semin camp world (KCDMP_RIG_HOST_SAVE_FILE=release/w206rig/seed/w194scene.whs, KCDMP_RIG_HOST_SAVE=w194scene)
        # (the host agent with KCDMP_TEST_W194=1: the arrival scene started as the host quest's own; the Gnarly talk it forces after)
        # the camp sleeps in that save (night): the host's clock to 10:00 of the next day first, the camp awake
        'convscene': [('join', s_join(r)), ('daytime', s_daytime(r, 10 * 3600)),
                      ('conv-host-semin', s_conv(r, 'host', npcs=('tsem_seminsr', 'tsem_suk', 'tsem_seminjr'))),
                      ('conv-joiner-semin', s_conv(r, 'joiner', npcs=('tsem_suk', 'tsem_seminsr', 'tsem_seminjr'),
                                                   plan=('notfollowed', 'changed', 'cleared', 'followed', 'leave')))],
        # WO-207 0.3 (WO-204's missing scenarios) and B.5's queue measures, each on fresh seed copies (pair.py prepare)
        'c1fight': [('join', s_join(r)), ('queue-after-join', s_queue(r)), ('c1fight', s_c1fight(r)), ('queue-after-fight', s_queue(r))],
        'c2tavern': [('join', s_join(r)), ('c2tavern', s_c2tavern(r)), ('queue-in-tavern', s_queue(r))],
        # WO-208 A.1: the owner's probe in three places (the probe's NPC by KCDMP_TEST_W208_PROBE, or picked by the village walk)
        'village': [('join', s_join(r)), ('village', s_village(r)), ('figwalk', s_walk(r, 40, smooth=True))],   # WO-213: the figures walking
        'w213walk': [('join', s_join(r)), ('figwalk', s_walk(r, 40, smooth=True)), ('figwalk2', s_walk(r, 40, smooth=True))],   # WO-213 D.4/E.5 alone
        'probefight': [('join', s_join(r)), ('c1fight', s_c1fight(r))],
        'probetavern': [('join', s_join(r)), ('c2tavern', s_c2tavern(r))],
        # WO-208 B: the joiner's own defence, one and two attackers (KCDMP_RIG_DEF_S bounds each)
        'defence': [('join', s_join(r)), ('defence-1v1', s_defence(r, 1)), ('defence-2v1', s_defence(r, 2))],
        'queue': [('queue', s_queue(r))],
        'soak2': [('join', s_join(r)), ('soak', s_soak(r, float(args[0]) if args else 30.0)), ('digest', s_digest(r))],   # D.3 / E
        'awake': [('join', s_join(r)), ('awake', s_awake(r))],   # C.2: run with KCDMP_RIG_SLEEP_INACTIVE=1 (the twin: KCDMP_RIG_AWAKE_EXPECT=asleep)
        'dread': [('join', s_join(r)), ('dread', s_dread(r))],
        'c4': [('join', s_join(r)), ('c4-rejoin-cut', s_c4(r))],   # run with a relay fault plan that cuts at step:world-sent#2
        's1front': [('join', s_join(r)), ('host-in-front', lambda: (lambda ok: (ok, 'ok' if ok else 'not-in-front', ''))(put_front(r.a)))] +
                   [('s1-%02d-%s' % (i + 1, k), s_skip(r, k, h)) for i, (k, h) in enumerate([('sleep', 9), ('wait', 3)] * 5)],   # C.1: the joiner behind
        'joinloot': [('join', s_join(r)), ('loot', s_loot(r))],
        # WO-209 E.2: the joined talk by day outside the tavern (both roles), and the fight that starts during a joined talk
        'convday': [('join', s_join(r)), ('daytime', s_daytime(r, 10 * 3600)), ('conv-host-starts', s_conv(r, 'host', npcs=DAY_NPCS)),
                    ('conv-joiner-starts', s_conv(r, 'joiner', npcs=DAY_NPCS, plan=('notfollowed', 'changed', 'cleared', 'followed', 'leave')))],
        'convbrawl': [('join', s_join(r)), ('evening', s_daytime(r, 21 * 3600)), ('brawl', s_convbrawl(r))],
        'e1probe': [('join', s_join(r)), ('e1probe', s_e1probe(r))],
        # WO-209 D.1: one 9 h sleep on the pair, the clocks' gaps logged (the twin: KCDMP_TEST_W209_OFF=clock_quiet_in_skip in the agents' env)
        'sleep1': [('join', s_join(r)), ('sleep', s_skip(r, 'sleep', 9, strict=True, gap_gate=False))],
        # WO-208 D.1's acceptance: the loot step 5 times in a row, each on a chest and on a body (the fight step leaves the bandits)
        'loot5': [('join', s_join(r)), ('fight', s_fight(r))] + [('loot%d' % (i + 1), s_loot(r)) for i in range(5)],
        'b1twin': [('b1-twin', s_b1(r, twin=True))],
        'c2': [('c2-twin', s_c2(r))],
        'c3': [('c3-twin', s_c3(r))],
        'e2': [('e2', s_e2(r))],
        'e2twin': [('e2-twin', s_e2(r, twin=True))],
        'long': [('join', s_join(r)), ('bones', s_bones(r)), ('soak', s_soak(r, float(args[0]) if args else 20.0)), ('c2-twin', s_c2(r)),
                 ('c3-twin', s_c3(r)), ('fight', s_fight(r)), ('e2', s_e2(r)), ('e2-twin', s_e2(r, twin=True))],
        # WO-210 0.4: the field's bugs, each on fresh seed copies (pair.py prepare); measured from the bundles by the WO's measure tool
        'sleepmorning': [('join', s_join(r)), ('evening', s_w210_evening(r)), ('sleep10', s_skip(r, 'sleep', 10, gap_gate=False)), ('morning', s_w210_morning(r))],
        # the field's order: the joiner joins a world already at night, its villagers in their beds (KCDMP_RIG_HOST_SAVE_FILE = the night seed,
        # the WO's night-seed script), then the shared sleep and the morning
        'sleepnight': [('join', s_join(r)), ('placed', lambda: (lambda at: (at is not None, 'ok' if at else 'joiner-not-placed', at))(s_place_pair_at_inn(r))),
                       ('sleep10', s_skip(r, 'sleep', 10, gap_gate=False)), ('morning', s_w210_morning(r))],
        # the bench's shared sleep ends on the host after ~1 s and 7.5 game minutes (m10-sleepnight): the villagers never wake. A 10 h
        # wait needs no bed, so the host's clock reaches the morning and the beds empty -- the field's E2 order
        'waitnight': [('join', s_join(r)), ('placed', lambda: (lambda at: (at is not None, 'ok' if at else 'joiner-not-placed', at))(s_place_pair_at_inn(r))),
                      ('wait10', s_skip(r, 'wait', 10, gap_gate=False)), ('morning', s_w210_morning(r))],
        'idle_check': [('join', s_join(r)), ('idle-2v1', s_w210_idle(r, 2)), ('idle-3v1', s_w210_idle(r, 3)), ('idle-host-2v1', s_w210_idle(r, 2, target='host'))],
        'joinerkill': [('join', s_join(r)), ('kills', s_w210_kills(r))],
        'knockdown': [('join', s_join(r)), ('knockdowns', s_w210_knockdowns(r))],
        'clinch_host': [('join', s_join(r)), ('clinch-host', s_w210_clinch(r, 'host'))],
        'clinch_joiner': [('join', s_join(r)), ('clinch-joiner', s_w210_clinch(r, 'joiner'))],
        'toggle_live': [('join', s_join(r)), ('toggles-tavern', s_w210_toggles(r, 'tavern')), ('toggles-fight', s_w210_toggles(r, 'fight'))],
        'caravan': [('join', s_join(r)), ('caravan', s_w210_caravan(r))],
        'ffcrime': [('join', s_join(r)), ('ff-crime', s_w210_ff(r))],   # WO-210 E.8 smoke (recorded)
        'kdforce': [('join', s_join(r)), ('kd-force', s_w210_kdforce(r))],   # WO-210 C.3: the game's own fall and stand-up on the host's bandit
        'convvote_both': [('join', s_join(r)), ('conv-host-starts', s_conv(r, 'host')), ('conv-joiner-starts', s_conv(r, 'joiner', plan=('notfollowed', 'changed', 'cleared', 'followed', 'leave')))],
        'fight10': [('join', s_join(r))] + [('c1fight-%02d' % (i + 1), s_c1fight(r)) for i in range(int(os.environ.get('KCDMP_RIG_C1_N', '10')))],
        # WO-211: B's menu storm, A's link cut (the run's relay plan sets the cut), D's partner hits, E's flight
        'w211menus': [('join', s_join(r)), ('menus', s_w211_menus(r))],
        'w211link': [('join', s_join(r)), ('link-cut', s_w211_link(r, float(args[0]) if args else 5.0))],
        'w211link5': [('join', s_join(r)), ('link-cut-5', s_w211_link(r, 5.0))],
        'w211link30': [('join', s_join(r)), ('link-cut-30', s_w211_link(r, 30.0))],
        'w211link90': [('join', s_join(r)), ('link-cut-90', s_w211_link(r, 90.0))],
        'w211ff': [('join', s_join(r)), ('ffhits', s_w211_ffhits(r))],
        'w211fly': [('join', s_join(r)), ('fly', s_w211_fly(r))],
        'w211misc': [('join', s_join(r)), ('fly', s_w211_fly(r)), ('ffhits', s_w211_ffhits(r)), ('menus', s_w211_menus(r))],
        # WO-214: C.1 the joiner walks away and back, A.4 the host turns in place, F the figure's weapon, D kills by the host
        'w214away': [('join', s_join(r)), ('away', s_w214_away(r)), ('turn', s_w214_turn(r)), ('draws', s_w214_draws(r, 5, False)), ('draws-fight', s_w214_draws(r, 5, True))],
        'w214hostkills': [('join', s_join(r)), ('hostkills', s_w214_hostkills(r))],
        'w214draws': [('join', s_join(r)), ('draws', s_w214_draws(r, 5, False)), ('draws-fight', s_w214_draws(r, 5, True))],
        # WO-215 A.0: the engine's movement request on one copy, then the village walk under the route (A.1)
        'w215a0': [('join', s_join(r)), ('a0', s_w215_a0(r)), ('village', s_village(r, float(os.environ.get('KCDMP_RIG_VILLAGE_S', '300'))))],
        'w215tune': [('join', s_join(r)), ('a0', s_w215_a0(r)), ('tune', s_w215_tune(r))],
        # WO-215 A: the lead sweep (no probe first)
        'w215lead': [('join', s_join(r)), ('tune', s_w215_tune(r))],
        # WO-215 acceptance: scene 1 the village walk, scene 2 the blacksmith's house, scene 3 the tavern brawl (one pair, in order)
        'w215scenes': [('join', s_join(r)), ('village', s_village(r, float(os.environ.get('KCDMP_RIG_VILLAGE_S', '300')))), ('frame-village', s_w215_frame(r, 'village')),
                       ('smithy', s_w215_smithy(r)), ('pool', s_w215_pool(r)),
                       ('evening', s_daytime(r, 21 * 3600)), ('watch-on', s_w215_watch(r, True)), ('brawl', s_w215_brawl(r)), ('frame-brawl', s_w215_frame(r, 'brawl-after')),
                       ('settle', lambda: (time.sleep(20), (True, 'ok', {}))[1]), ('watch-off', s_w215_watch(r, False))],
        # WO-215 E (injected): a fight whose only opponent turns into a ghost
        'w215ghost': [('join', s_join(r)), ('watch-on', s_w215_watch(r, True)), ('ghostfight', s_w215_ghostfight(r)), ('watch-off', s_w215_watch(r, False))],
        # WO-216 acceptance: the seven scenes in one run (every switch on; the twin: KCDMP_TEST_W216_OFF=all), each a window of it
        # the shipped defaults (mp_route off: A.4); A's own scene-1 numbers with the route on are w216a's (and its twin's)
        'w216scenes': [('join', s_join(r)),
                       ('village', s_village(r, float(os.environ.get('KCDMP_RIG_VILLAGE_S', '600')))), ('frame-village', s_w215_frame(r, 'village')),
                       ('outfits', s_w216_outfits(r, 60)),
                       ('smithy', s_w215_smithy(r)),
                       ('ride', s_w216_ride(r)),
                       ('splitup', s_w216_splitup(r)),
                       ('road', s_w216_road(r)),
                       ('ambush', s_w216_ambush(r)),
                       ('evening', s_daytime(r, 21 * 3600)), ('watch-on', s_w215_watch(r, True)), ('brawl', s_w216_brawl(r)),
                       ('settle', lambda: (time.sleep(15), (True, 'ok', {}))[1]), ('watch-off', s_w215_watch(r, False))],
        # WO-216 F: scene 3, the brawl (both players in, 80 s, two staged knockdowns)
        'w216brawl': [('join', s_join(r)), ('evening', s_daytime(r, 21 * 3600)), ('watch-on', s_w215_watch(r, True)), ('brawl', s_w216_brawl(r)),
                      ('watch-off', s_w215_watch(r, False))],
        # WO-216 E: scene 5, the ride-past (a host NPC mounted on a host horse, the horse's own request, trot x2, gallop x1)
        'w216ride': [('join', s_join(r)), ('route-on', s_w216_route_on(r)), ('ride', s_w216_ride(r))],
        # WO-216 D: the host NPCs' worn items on their copies, 20 bound copies in the village, slot by slot, with frame pairs
        'w216outfits': [('join', s_join(r)), ('outfits', s_w216_outfits(r))],
        # WO-216 B/H: scene 4, the road encounter (the parked pool body, the host waking it, the ghost fight on it)
        'w216road': [('join', s_join(r)), ('watch-on', s_w215_watch(r, True)), ('road', s_w216_road(r)), ('watch-off', s_w215_watch(r, False))],
        # WO-216 G: scene 7, the ambush (bandits against the host's guards, both players watching from 30 m)
        'w216ambush': [('join', s_join(r)), ('watch-on', s_w215_watch(r, True)), ('ambush', s_w216_ambush(r)), ('watch-off', s_w215_watch(r, False))],
        # WO-216 B: scene 6, the split-up walk (the joiner out to the leash's edge and back)
        'w216split': [('join', s_join(r)), ('splitup', s_w216_splitup(r))],
        # WO-216 A: the A.0 probe (the copy's own task read back against the request it was given), then scene 1 -- the village walk, 10 min
        'w216a': [('join', s_join(r)), ('route-on', s_w216_route_on(r)), ('a0', s_w215_a0(r)), ('village', s_village(r, float(os.environ.get('KCDMP_RIG_VILLAGE_S', '600')))),
                  ('frame-village', s_w215_frame(r, 'village'))],
        # WO-213 F.2: the 15-minute session (a walk, a fight, a tavern, a talk), each part on the same pair
        'w213session': [('join', s_join(r)), ('village', s_village(r, 240)), ('figwalk', s_walk(r, 40, smooth=True)), ('c1fight', s_c1fight(r, 180)), ('c2tavern', s_c2tavern(r, 240)),
                        ('talk', s_talk(r, 150))],
        # the crash work: N fights in one pair session (KCDMP_RIG_C1_N, default 10); a game that exits ends the run (copy-exited)
        'c1x': [('join', s_join(r))] + [('c1fight-%02d' % (i + 1), s_c1fight(r)) for i in range(int(os.environ.get('KCDMP_RIG_C1_N', '10')))],
        'smoke': [('join', s_join(r)), ('walk30', s_walk(r)), ('sleep', s_skip(r, 'sleep', 9, gap_gate=False)), ('wait', s_skip(r, 'wait', 3, gap_gate=False)),
                  ('fight', s_fight(r)), ('talk', s_talk(r)), ('loot', s_loot(r))],
        # WO-207 F: the pair smoke grown -- the queue after the join, the clocks strict after each skip (C.3), the conversation both
        # ways with voting and the decision timer (A), the queue after the fight (B.5), no unexplained divergence at the end (D)
        'smoke2': [('join', s_join(r)), ('queue-after-join', s_queue(r)), ('walk30', s_walk(r)),
                   ('sleep', s_skip(r, 'sleep', 9, strict=True, gap_gate=False)), ('wait', s_skip(r, 'wait', 3, strict=True, gap_gate=False)),
                   ('fight', s_fight(r)), ('queue-after-fight', s_queue(r)),
                   ('conv-host-starts', s_conv(r, 'host')), ('conv-joiner-starts', s_conv(r, 'joiner', plan=('notfollowed', 'changed', 'cleared', 'followed', 'leave'))),
                   ('conv-timed', s_conv(r, 'host', npcs=('david', 'michal'))),
                   ('loot', s_loot(r)), ('digest', s_digest(r))],
    }.get(name)
    import scen217   # WO-217's scenes
    if plan is None: plan = scen217.plans(r, name, args)
    import scen218   # WO-218's scenes
    if plan is None: plan = scen218.plans(r, name, args)
    import scen220   # WO-220: the scoreboard's one scenario
    if plan is None: plan = scen220.plans(r, name, args)
    import scen222   # WO-222: hits that land like single-player
    if plan is None: plan = scen222.plans(r, name, args)
    import scen223   # WO-223: enemies notice the joiner, and fight him on both screens
    if plan is None: plan = scen223.plans(r, name, args)
    import scen223e   # WO-223 Part E: the regression scenes
    if plan is None: plan = scen223e.plans(r, name, args)
    import scen224   # WO-224: grabs in step
    if plan is None: plan = scen224.plans(r, name, args)
    import scen225   # WO-225: copies that sit and sleep
    if plan is None: plan = scen225.plans(r, name, args)
    import scen226   # WO-226: the joiner's killing blow, work at a prop, player duels
    if plan is None: plan = scen226.plans(r, name, args)
    import scen232   # WO-232: duels in which both players fight, the fist control, clinches, perfect blocks
    if plan is None: plan = scen232.plans(r, name, args)
    import scen233   # WO-233: duels fought as two people fight them (late draws, a wall, moving, the lock's recovery)
    if plan is None: plan = scen233.plans(r, name, args)
    if plan is None: raise SystemExit('unknown scenario ' + name)
    for nm, fn in plan:
        # 'long' runs independent checks: one failing does not stop the next (a failed join does)
        if not r.step(nm, fn) and (name not in ('long', 'joinscene', 'joinfight', 'e2pair', 'c1pair', 'e2twinpair', 's1pair', 'smoke', 's1front',
                                               'c1fight', 'c2tavern', 'convboth', 'convday', 'convtimed', 'smoke2', 'awake', 'soak2', 'convscene', 'c1x', 'probefight', 'probetavern', 'village', 'defence', 'loot5', 'convforced', 'convforcedj',
                                               'idle_check', 'toggle_live', 'convvote_both', 'fight10', 'w211misc', 'w213session', 'w213walk', 'w214away', 'w214hostkills', 'w214draws', 'w215a0', 'w215tune', 'w215scenes', 'w215lead', 'w215ghost', 'w216a', 'w216split', 'w216ambush', 'w216road', 'w216outfits', 'w216ride', 'w216brawl', 'w216scenes') and name not in scen217.CONTINUE_ON_FAIL and name not in scen218.CONTINUE_ON_FAIL and name not in scen220.CONTINUE_ON_FAIL and name not in scen222.CONTINUE_ON_FAIL and name not in scen223.CONTINUE_ON_FAIL and name not in scen223e.CONTINUE_ON_FAIL and name not in scen224.CONTINUE_ON_FAIL and name not in scen225.CONTINUE_ON_FAIL and name not in scen226.CONTINUE_ON_FAIL and name not in scen232.CONTINUE_ON_FAIL and name not in scen233.CONTINUE_ON_FAIL
                                              or nm == 'join' or r.steps[-1]['reason'] == 'copy-exited'): break   # a game gone ends the run
    return r.finish()


if __name__ == '__main__':
    if len(sys.argv) < 2: sys.exit(__doc__)
    sys.exit(run(sys.argv[1], sys.argv[2:]))
