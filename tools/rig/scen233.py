# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-233 Phase 3's bench scene (the two-copy bench, tools/rig): duels fought as two people fight them.

w233duel -- KCDMP_RIG_W233_DUELS (20) duels, sword and fist alternating, both players fighting by the game's own keys (as scen232):
            * half of the sword duels have the swords drawn LATE on purpose (after the challenge is accepted and the mod's lock is on;
              the order of the two draws alternates),
            * a quarter of the duels stand by a wall (WALL_SPOTS, or the guard's place of WO-232's town duel as the fallback),
            * both players move: every turn starts with a step or a strafe,
            * every duel runs to a knockout or a yield (the bench yields after FIGHT_S, as scen232 does; said in the row).
          Recorded per duel: the end on BOTH games and its loser; every swing thrown with the swing ledger's reason on both games;
          the mod's lock over time and, for each break (late draw, the game's own "no weapon or no enemy", "Unlocking from opponent due
          to obstacles"), the time from the break to the lock back; the distance at an 'apart' end; at 3 s and 60 s after the end,
          whether either game shows a fight state toward the partner and whether the partner's figure is at ease.
          Then item 4: the game's own fist fight with an NPC (scen232.fistnpc) against the fist duels, punches and clinches a minute.
          A bar table is printed and written as JSON in the run folder (w233duel-bars.json).
          KCDMP_RIG_W233_TWIN=1 runs the twin (the build's switches off, set in KCDMP_RIG_GAME_ENV by the caller): the run then passes
          only when the bars are NOT met.

Bench staging, said as such: both players wear the same villager clothing preset (scen232.PRESET), their health is lowered after the
duel begins so it ends in ~60-120 s, stamina is left to the game. Nothing here reads what a person types or clicks: keys and buttons
are only SENT to the game's own windows through tools/dev-input (scen232's helpers). The bars are pure functions: test_scen233.py."""

import json, os, re, sys, threading, time
import rig
import scen226 as D
import scen232 as X

DUELS_N = int(os.environ.get('KCDMP_RIG_W233_DUELS', '20'))
FIGHT_S = float(os.environ.get('KCDMP_RIG_W233_FIGHT_S', str(X.FIGHT_S)))     # no end by then = the bench yields (said in the row)
STEP_P = float(os.environ.get('KCDMP_RIG_W233_STEP_P', '1.0'))                # both players move: a step or a strafe opens every turn
TWIN = os.environ.get('KCDMP_RIG_W233_TWIN') == '1'
LOCK_ON_WAIT_S = float(os.environ.get('KCDMP_RIG_W233_LOCK_WAIT_S', '10'))
DRAW_AFTER_LOCK_S = float(os.environ.get('KCDMP_RIG_W233_DRAW_AFTER_LOCK_S', '1.0'))
SECOND_DRAW_GAP_S = float(os.environ.get('KCDMP_RIG_W233_SECOND_DRAW_GAP_S', '2.5'))
AFTER_FIRST_S = float(os.environ.get('KCDMP_RIG_W233_AFTER_FIRST_S', '3'))     # the order's two readings after each end
AFTER_SECOND_S = float(os.environ.get('KCDMP_RIG_W233_AFTER_SECOND_S', '60'))
# TODO (main programmer): the wall spots of the bench host save's town, "x,y;x,y" in KCDMP_RIG_W233_WALL_SPOTS or here. None are
# known to the bench notes (WO-232's town duel stood "at a guard's place by the wall": scen226 GUARD_NEAR + FIND_INN, the fallback below).
WALL_SPOTS = [tuple(float(v) for v in s.split(',')) for s in os.environ.get('KCDMP_RIG_W233_WALL_SPOTS', '').split(';') if s.strip()]
WALL_GUARD_DX = float(os.environ.get('KCDMP_RIG_W233_WALL_GUARD_DX', os.environ.get('KCDMP_RIG_W226_TOWN_GUARD_DX', '6')))

# the order's bars
BAR = {'lock_back_ms': 1000, 'lock_back_samples': 5, 'apart_min_m': 5.0, 'fist_band': 0.25}

NO_WEAPON_RE = re.compile(r'no weapon or no enemy', re.I)                       # the game's own end of combat (kcd.log)
OBSTACLE_RE = re.compile(r'Unlocking from opponent due to obstacles', re.I)     # the game's own unlock (kcd.log)
LOCK_RE = re.compile(r'W226-PDUEL opponent id=(\d+) (?:(3 s after the end): )?lock (on|read|refused)(.*)')   # agent, one line a change
# TODO (mod, main programmer): the mod logs no "lock back" line today. The format the scene parses when it exists (agent or native log):
#   W233-LOCK back after_ms=<n> break=<late-draw|no-weapon-no-enemy|obstacles|...>
W233LOCK_RE = re.compile(r'W233-LOCK back after_ms=(\d+) break=(\S+)')
SWING_RE = re.compile(r'W222-SWING by=(\S+) n=(\d+) .*?reason=(\S+)')            # native: one line per swing, reason last
KINDS = ('late-draw', 'no-weapon-no-enemy', 'obstacles', 'lock-lost')

FIGHT_Q = ('local s = player.soul; local m, d, w = "?", "?", "?"; pcall(function() m = tostring(s:IsInCombatMode()) end); '
           'pcall(function() d = tostring(s:IsInCombatDanger()) end); pcall(function() w = tostring(player.human:IsWeaponDrawn()) end); '
           'local fn, fm, fd, fw, fdist = "none", "?", "?", "?", -1; local p = player:GetWorldPos(); '
           'for _, e in ipairs(System.GetEntitiesInSphere(p, 250) or {}) do local n = e.GetName and e:GetName() or ""; '
           'if string.find(n, "^kcd2mp_%d+$") then fn = n; local q = e:GetWorldPos(); fdist = math.sqrt((q.x - p.x) ^ 2 + (q.y - p.y) ^ 2); '
           'pcall(function() fm = tostring(e.soul:IsInCombatMode()) end); pcall(function() fd = tostring(e.soul:IsInCombatDanger()) end); '
           'pcall(function() fw = tostring(e.human:IsWeaponDrawn()) end); break end end; '
           'System.LogAlways(string.format("[W233S] mode=%s danger=%s drawn=%s fig=%s fig_mode=%s fig_danger=%s fig_drawn=%s fig_m=%.1f", m, d, w, fn, fm, fd, fw, fdist))')


# ---------------------------------------------------------------- pure: the plan

def build_plan(n=20):
    """The duels in order: [{'k','weapon','challenger','late','late_first','wall'}].
    weapon: sword on even k, fist on odd (as scen232). challenger alternates every two. late: every second SWORD duel (half of them),
    late_first = the player who draws first (alternates). wall: k % 8 in (0, 5) -- a quarter of the duels, sword and fist both."""
    out = []
    for k in range(n):
        weapon = 'sword' if k % 2 == 0 else 'fist'
        s = k // 2
        late = weapon == 'sword' and s % 2 == 1
        out.append({'k': k, 'weapon': weapon, 'challenger': 'host' if (k // 2) % 2 == 0 else 'joiner', 'late': late,
                    'late_first': ('host' if (s // 2) % 2 == 0 else 'joiner') if late else None, 'wall': k % 8 in (0, 5)})
    return out


# ---------------------------------------------------------------- pure: swings

def parse_swing(line):
    """one W222-SWING line -> {'by','n','reason','touched'} or None"""
    m = SWING_RE.search(line)
    if not m: return None
    t = re.search(r'touched=(\S+)', line)
    return {'by': m.group(1), 'n': int(m.group(2)), 'reason': m.group(3), 'touched': t.group(1) if t else None}


def swing_tally(lines, role):
    """the swings one game's native log shows for its own player (by=<role>): {'total', 'by_reason', 'not_hostile_here'}"""
    by = {}
    tot = 0
    for l in lines:
        s = parse_swing(l)
        if not s or s['by'] != role: continue
        tot += 1; by[s['reason']] = by.get(s['reason'], 0) + 1
    return {'total': tot, 'by_reason': by, 'not_hostile_here': by.get('not-hostile-here', 0)}


# ---------------------------------------------------------------- pure: the lock over time

def kvs(s):
    return {k: v for k, v in re.findall(r'(\w+)=(\S+)', s or '')}


def parse_lock_line(line):
    """one agent line 'W226-PDUEL opponent id=N lock on|read|refused had=.. set=.. my_opponent=X combat_mode=..' ->
    {'id','kind','after_end','my_opponent','had','set','combat_mode'} or None (other 'opponent' lines: failures, the watchers)."""
    m = LOCK_RE.search(line)
    if not m: return None
    d = kvs(m.group(4))
    def i(k):
        try: return int(d[k])
        except (KeyError, ValueError): return None
    return {'id': int(m.group(1)), 'kind': m.group(3), 'after_end': bool(m.group(2)), 'my_opponent': d.get('my_opponent', '-'),
            'had': i('had'), 'set': i('set'), 'combat_mode': i('combat_mode'), 'refused': m.group(3) == 'refused'}


def is_locked(ev):
    return bool(ev) and not ev.get('refused') and str(ev.get('my_opponent', '-')).startswith('kcd2mp_')


def lock_events(timed_lines, end_t=None):
    """[(wall, line)] -> [(wall, parsed)] of the duel's own lock lines (not the 3-s-after-the-end one, not later than end_t)"""
    out = []
    for t, l in timed_lines:
        ev = parse_lock_line(l)
        if not ev or ev['after_end']: continue
        if end_t is not None and t > end_t + 0.5: continue
        out.append((t, ev))
    return out


def locked_at(events, t):
    """the lock state (True/False/None = never read) the lines last said at or before wall time t"""
    st = None
    for et, ev in events:
        if et <= t + 0.001: st = is_locked(ev)
    return st


def unexplained_breaks(events, known, side, window=3.0):
    """a lock line that says 'not locked' right after a 'locked' one with no known break of that side within <window> s before it:
    a break the bench cannot name -> {'kind': 'lock-lost', 'side', 't'}"""
    out, prev = [], None
    for t, ev in events:
        now = is_locked(ev)
        if prev is True and now is False and not ev.get('refused') and not any(b['side'] == side and -0.5 <= t - b['t'] <= window for b in known):
            out.append({'kind': 'lock-lost', 'side': side, 't': t})
        if ev['kind'] != 'refused': prev = now
    return out


def lock_back(breaks, events_by_side, w233_by_side=None):
    """For each break {'kind','side','t'} the time to the lock back. Order of evidence:
    1. the mod's own line W233-LOCK back after_ms=<n> break=<kind> after the break (w233_by_side[side] = [(wall, after_ms, kind)]) -- TODO: the mod does not log it yet;
    2. the mod's lock line saying it SET the lock again (my_opponent=kcd2mp_*, set=1, had=0) at or after the break;
    3. a late draw the lock survived: locked before it, no other break of that side in the next 3 s -> 0 ms, status 'held'.
    Else None (the lock is not back). -> [{'kind','side','t','back_ms','how'}]"""
    out = []
    for b in breaks:
        ev = events_by_side.get(b['side'], [])
        row = dict(b); row['back_ms'] = None; row['how'] = 'not back'
        w = [x for x in (w233_by_side or {}).get(b['side'], []) if x[0] >= b['t'] - 0.25 and x[2] == b['kind']]
        if w: row['back_ms'] = w[0][1]; row['how'] = 'W233-LOCK line'
        else:
            relock = [t for t, e in ev if t >= b['t'] - 0.25 and is_locked(e) and e['kind'] == 'on' and e.get('set') == 1 and e.get('had') == 0]
            if relock: row['back_ms'] = int(round(max(0.0, relock[0] - b['t']) * 1000)); row['how'] = 'lock set again (agent line)'
            elif b['kind'] == 'late-draw' and locked_at(ev, b['t']) is True and not any(
                    o is not b and o['side'] == b['side'] and 0 <= o['t'] - b['t'] <= 3.0 for o in breaks):
                row['back_ms'] = 0; row['how'] = 'held (never lost)'
        out.append(row)
    return out


# ---------------------------------------------------------------- pure: the state after an end

def parse_fight_state(text):
    """'[W233S] mode=false danger=false drawn=true fig=kcd2mp_1 fig_mode=false ...' (the text after the tag) -> dict of strings/float or None"""
    if not text: return None
    d = kvs(text)
    if 'mode' not in d: return None
    try: d['fig_m'] = float(d.get('fig_m', '-1'))
    except ValueError: d['fig_m'] = -1.0
    return d


def state_ease(st):
    """(fight_toward_partner, figure_at_ease, readable): the player in combat mode or danger = a fight state toward the partner;
    the figure at ease = not in combat mode and no danger. '?' / none = unread (the bar counts it as not at ease)."""
    if not st: return None, None, False
    v = lambda k: st.get(k)
    mine = v('mode') == 'true' or v('danger') == 'true'
    unread = v('fig') in (None, 'none') or v('fig_mode') in (None, '?', 'nil') or v('mode') in (None, '?', 'nil')
    fig_ease = v('fig_mode') == 'false' and v('fig_danger') != 'true'
    return mine, fig_ease, not unread


def ease_ok(states):
    """states = {'host': parsed, 'joiner': parsed} at one reading: no fight state toward the partner on either game and his figure at ease on both"""
    if not states: return False
    for s in states.values():
        mine, fig, readable = state_ease(s)
        if not readable or mine or not fig: return False
    return True


# ---------------------------------------------------------------- pure: the bars

def _is_apart(row):
    e = row.get('end') or {}
    return any((e.get(s) or {}).get('reason') == 'apart' for s in ('host', 'joiner'))


def duel_ok_end(row):
    h, j = (row.get('end') or {}).get('host'), (row.get('end') or {}).get('joiner')
    return X.same_loser(h, j)


def fist_rates(rows):
    """per-minute rates of the host's game over the fist duels: {'swings','clinches','minutes'} (None without a fist duel that ran)"""
    f = [x for x in rows if x.get('weapon') == 'fist' and x.get('fist_counts') and x['fist_counts'].get('ran_s')]
    if not f: return None
    mins = sum(x['fist_counts']['ran_s'] for x in f) / 60.0
    return {'swings': round(sum(x['fist_counts']['swings'] for x in f) / mins, 1), 'clinches': round(sum(x['fist_counts']['clinches'] for x in f) / mins, 1), 'minutes': round(mins, 2)}


def fist_compare(control_per_min, duel_rates, band=None):
    """item 4: the fist duels' punches and clinches a minute within a quarter of the game's own fist fight with an NPC.
    -> {'swings': bool|None, 'clinches': bool|None, 'ratio_swings', 'ratio_clinches'} (None = nothing to judge: no control or a control of 0)"""
    band = BAR['fist_band'] if band is None else band
    out = {}
    for k in ('swings', 'clinches'):
        c = (control_per_min or {}).get(k); d = (duel_rates or {}).get(k)
        if not c or d is None: out[k] = None; out['ratio_' + k] = None; continue
        out['ratio_' + k] = round(d / c, 2); out[k] = abs(d - c) <= band * c
    return out


def bars233(rows, n_expected, control_per_min=None):
    """The order's bars over the duels' rows. Each bar True / False / None (nothing to judge). A False bar fails the run."""
    ran = [x for x in rows if x.get('end')]
    swings = {s: sum((x.get('swings') or {}).get(s, {}).get('total', 0) for x in rows) for s in ('host', 'joiner')}
    nh = {s: sum((x.get('swings') or {}).get(s, {}).get('not_hostile_here', 0) for x in rows) for s in ('host', 'joiner')}
    breaks = [b for x in rows for b in (x.get('lock') or {}).get('breaks', [])]
    kinds = {}
    for k in KINDS:
        bs = [b for b in breaks if b['kind'] == k]
        okn = [b for b in bs if b.get('back_ms') is not None and b['back_ms'] <= BAR['lock_back_ms']]
        kinds[k] = {'breaks': len(bs), 'back_in_1s': len(okn), 'worst_ms': max([b['back_ms'] for b in bs if b.get('back_ms') is not None] or [None]) if any(b.get('back_ms') is not None for b in bs) else None}
    lock_ok = None
    if any(v['breaks'] for v in kinds.values()):
        lock_ok = all(v['breaks'] == v['back_in_1s'] for v in kinds.values()) and kinds['late-draw']['back_in_1s'] >= BAR['lock_back_samples']
    aparts = [x for x in rows if _is_apart(x)]
    apart_m = [x.get('apart_m') for x in aparts]
    apart_ok = None if not aparts else all(m is not None and m > BAR['apart_min_m'] for m in apart_m)
    ease = [bool(x.get('ease') and x['ease'].get('3s_ok') and x['ease'].get('60s_ok')) for x in rows]
    same = [bool(duel_ok_end(x)) for x in rows]
    rates = fist_rates(rows)
    fc = fist_compare(control_per_min, rates)
    fist_ok = None if fc['swings'] is None and fc['clinches'] is None else all(v is not False for v in (fc['swings'], fc['clinches']))
    ok = {'not_hostile_here_zero': None if not (swings['host'] + swings['joiner']) else (nh['host'] + nh['joiner'] == 0),
          'lock_back_1s': lock_ok,
          'no_apart_within_5m': apart_ok,
          'ease_3s_60s': len(rows) >= n_expected and all(ease) and bool(rows),
          'same_loser_on_both': len(rows) >= n_expected and all(same) and bool(rows),
          'fist_vs_game_fist_fight': fist_ok}
    v = {'duels': len(rows), 'expected': n_expected, 'with_an_end': len(ran), 'swings': swings, 'not_hostile_here': nh, 'lock_kinds': kinds,
         'apart_ends': len(aparts), 'apart_m': apart_m, 'ease_ok': sum(ease), 'same_loser': sum(same), 'fist_duel_rates': rates, 'fist_control_per_min': control_per_min,
         'fist_compare': fc, 'bars': ok, 'missing': [k for k, b in ok.items() if b is None]}
    v['pass'] = bool(rows) and all(b is not False for b in ok.values())
    v['twin'] = TWIN
    v['run_ok'] = (not v['pass']) if TWIN else v['pass']       # the twin passes the test when the bars are NOT met
    return v


def bars_text(v):
    f = lambda a: '-' if a is None else str(a)
    k = v['lock_kinds']
    lines = ['bars (%d of %d duels; twin=%s):' % (v['duels'], v['expected'], v['twin']),
             '  not-hostile-here 0 of %d host + %d joiner swings ....... %s  [host %d, joiner %d]' % (v['swings']['host'], v['swings']['joiner'], f(v['bars']['not_hostile_here_zero']),
                                                                                                  v['not_hostile_here']['host'], v['not_hostile_here']['joiner']),
             '  lock back <= %d ms after each break, per kind ......... %s' % (BAR['lock_back_ms'], f(v['bars']['lock_back_1s']))]
    for name, d in k.items(): lines.append('      %-20s %d of %d back in time (worst %s ms)' % (name, d['back_in_1s'], d['breaks'], f(d['worst_ms'])))
    lines += ['  no apart end with the two within %g m (%d apart ends) ... %s  %s' % (BAR['apart_min_m'], v['apart_ends'], f(v['bars']['no_apart_within_5m']), v['apart_m']),
              '  3 s and 60 s after every end at ease ................. %s  [%d of %d]' % (f(v['bars']['ease_3s_60s']), v['ease_ok'], v['duels']),
              '  same loser on both screens ........................... %s  [%d of %d]' % (f(v['bars']['same_loser_on_both']), v['same_loser'], v['duels']),
              '  fist duels vs the game\'s fist fight (within %d%%) ....... %s  %s duels %s control %s' % (BAR['fist_band'] * 100, f(v['bars']['fist_vs_game_fist_fight']),
                                                                                                  v['fist_compare'], v['fist_duel_rates'], v['fist_control_per_min']),
              '  no data for: %s' % (', '.join(v['missing']) or 'nothing'),
              '  PASS: %s%s' % (v['pass'], ('   (twin: run ok = %s)' % v['run_ok']) if v['twin'] else '')]
    return '\n'.join(lines)


def table(rows):
    out = ['%-6s %-5s %-6s %-4s %-4s %-12s %-9s %5s %5s %5s %-6s %-9s %s' % ('duel', 'wpn', 'by', 'wall', 'late', 'end h/j', 'loser h/j', 'sw_h', 'sw_j', 'nhh', 'lockbr', 'ease 3/60', 'note')]
    for x in rows:
        e = x.get('end') or {}
        h, j = e.get('host'), e.get('joiner')
        sw = x.get('swings') or {}
        nh = sum(sw.get(s, {}).get('not_hostile_here', 0) for s in ('host', 'joiner'))
        br = (x.get('lock') or {}).get('breaks', [])
        out.append('%-6s %-5s %-6s %-4s %-4s %-12s %-9s %5s %5s %5d %-6s %-9s %s' % (
            x.get('label'), x.get('weapon'), x.get('challenger'), 'yes' if x.get('wall') else '', 'yes' if x.get('late') else '',
            '%s/%s' % (h['reason'] if h else '-', j['reason'] if j else '-'), '%s/%s' % (h['loser'] if h else '-', j['loser'] if j else '-'),
            sw.get('host', {}).get('total', '-'), sw.get('joiner', {}).get('total', '-'), nh,
            '%d/%d' % (sum(1 for b in br if b.get('back_ms') is not None and b['back_ms'] <= BAR['lock_back_ms']), len(br)),
            '%s/%s' % ((x.get('ease') or {}).get('3s_ok'), (x.get('ease') or {}).get('60s_ok')),
            x.get('fail') or ('bench yield' if x.get('bench_yield') else '') + ('' if duel_ok_end(x) else ' LOSERS DIFFER')))
    return '\n'.join(out)


# ---------------------------------------------------------------- the bench's side

class Poller:
    """one thread polling both copies' kcd.log (the game's own break lines) and agent log (the mod's lock lines) every 0.2 s; wall times
    from the lines' own clock where they have one (scen232.Watch). Started BEFORE the duel opens so no line is missed."""
    def __init__(self, cs):
        self.kw = X.Watch(cs, {'nw': NO_WEAPON_RE, 'obs': OBSTACLE_RE}, which='klog')
        self.aw = X.Watch(cs, {'lock': LOCK_RE, 'w233': W233LOCK_RE}, which='alog')
        self.stop = threading.Event()
        self.th = threading.Thread(target=self._run, daemon=True)

    def _run(self):
        while not self.stop.is_set():
            try: self.kw.poll(); self.aw.poll()
            except OSError: pass
            self.stop.wait(0.2)

    def start(self): self.th.start(); return self

    def close(self):
        self.stop.set(); self.th.join(timeout=5)
        try: self.kw.poll(); self.aw.poll()
        except OSError: pass

    def events(self, side, end_t=None): return lock_events(self.aw.hits.get((side, 'lock'), []), end_t)

    def locked_now(self, side):
        ev = self.events(side)
        return bool(ev) and is_locked(ev[-1][1])

    def game_breaks(self, side):
        out = []
        for name, kind in (('nw', 'no-weapon-no-enemy'), ('obs', 'obstacles')):
            out += [{'kind': kind, 'side': side, 't': t, 'line': l.strip()[-120:]} for t, l in self.kw.hits.get((side, name), [])]
        return out

    def w233(self, side):
        out = []
        for t, l in self.aw.hits.get((side, 'w233'), []):
            m = W233LOCK_RE.search(l)
            if m: out.append((t, int(m.group(1)), m.group(2)))
        return out


def read_state(r):
    """both games' fight-state reading, asked in two threads (one game each)"""
    res = {}
    def one(side, c): res[side] = parse_fight_state(c.ask(FIGHT_Q, 'W233S', 6))
    th = [threading.Thread(target=one, args=(s, c)) for s, c in (('host', r.a), ('joiner', r.b))]
    for t in th: t.start()
    for t in th: t.join(timeout=20)
    return res


def go_wall(r, k):
    """the pair at a wall: a WALL_SPOTS entry (k-th, round robin), else WO-232's town spot (a guard's place by the wall). -> dict or None"""
    import scenarios as S
    if WALL_SPOTS:
        x, y = WALL_SPOTS[(k // 4) % len(WALL_SPOTS)]
        r.a.teleport(x, y); time.sleep(5); r.b.teleport(x + 1.5, y); time.sleep(8)
        return {'how': 'WALL_SPOTS', 'x': x, 'y': y}
    g = r.a.ask(D.GUARD_NEAR, 'W226G', 6)
    who = g.split()[0] if g and g != 'none' else ''
    t = r.a.ask(S.FIND_INN % (who or os.environ.get('KCDMP_RIG_INN', 'ttkc_woman_2')), 'W207I', 6)
    if not t or t == 'none': return None
    p = t.split(); cx, cy = float(p[1]), float(p[2])
    for c in (r.a, r.b): c.lua('pcall(function() if player.human:IsWeaponDrawn() then player.human:HolsterWeapon() end end)')
    time.sleep(4)
    r.a.teleport(cx + WALL_GUARD_DX, cy + 3.0); time.sleep(5); r.b.teleport(cx + WALL_GUARD_DX, cy + 1.7); time.sleep(10)
    return {'how': 'guard place (WO-232 town spot; TODO real WALL_SPOTS)', 'near': g, 'inn': t}


def late_draws(r, pl, plan):
    """both draw late: each only once the mod's lock is on on its own game; the first drawer as planned, the second a gap later.
    -> the breaks [{'kind':'late-draw','side','t'}]"""
    import scen222
    waited = time.time()
    while time.time() - waited < LOCK_ON_WAIT_S and not (pl.locked_now('host') and pl.locked_now('joiner')): time.sleep(0.1)
    time.sleep(DRAW_AFTER_LOCK_S)
    order = [plan['late_first'], 'joiner' if plan['late_first'] == 'host' else 'host']
    out = []
    for i, side in enumerate(order):
        c = r.a if side == 'host' else r.b
        t = time.time()
        if not c.lua_nowait(scen222.DRAW): c.lua(scen222.DRAW)
        out.append({'kind': 'late-draw', 'side': side, 't': t})
        if i == 0: time.sleep(SECOND_DRAW_GAP_S)
    time.sleep(1.5)
    return out


def one_fight233(r, plan, label):
    """one duel of the plan; the row. open (scen232 pieces) -> staging -> late draws -> both fighting -> end -> 3 s reading -> health back -> 60 s reading"""
    weapon, challenger = plan['weapon'], plan['challenger']
    cs = {'host': r.a, 'joiner': r.b}
    row = {'label': label, 'weapon': weapon, 'challenger': challenger, 'wall': plan['wall'], 'late': plan['late'], 'late_first': plan['late_first']}
    pl = Poller(cs).start()
    gs = X.games(r, 'w233-' + label)
    # one_duel with late_draw/weapon 'fist' leaves both holstered; a sword duel's draw is done here (early: right away, late: after the lock)
    ma, mb = r.a.mark(), r.b.mark()
    d = D.one_duel(r, label, 'host', 'fist' if plan['late'] else weapon, challenger, mode='hold')
    marks = (ma, mb)
    row['id'] = d.get('id'); row['start'] = d.get('start'); row['before'] = d.get('before')
    if d.get('fail'):
        row['fail'] = d['fail']; pl.close(); return row
    D.face_pair(r.a, r.b, X.GAPS.get(weapon, D.DUEL_GAP))
    breaks = []
    if plan['late']: breaks += late_draws(r, pl, plan)
    hp = X.HP[weapon]
    for c in (r.a, r.b): c.lua_nowait(D.SET_ME % (hp, 100.0))
    row['staging'] = 'both players\' health set to %g after the duel began; stamina left to the game; %s; swords %s' % (
        hp, 'both in clothing preset %s' % X.PRESET if X.PRESET else 'their own clothes', 'drawn late (first: %s)' % plan['late_first'] if plan['late'] else 'drawn before the challenge' if weapon == 'sword' else 'none (fists)')
    st = X.new_state(r, weapon, marks, 'w233-' + label, first='joiner' if challenger == 'host' else 'host', gs=gs)
    stop = threading.Event()
    th = threading.Thread(target=X.fighters, args=(st, stop), daemon=True); th.start()
    threading.Thread(target=X.place_reader, args=(st, stop), daemon=True).start()
    t0 = time.time(); end = None
    while time.time() - t0 < FIGHT_S:
        end = r.a.wait('a', marks[0]['a'], r'W226-PDUEL end id=%d ' % row['id'], 2)
        if end: break
    stop.set(); th.join(timeout=15)
    if not end:                                          # the bench's own way out, said in the row (scen232 fails such a duel; here it is a yield)
        r.a.lua('KCD2MP_W226DuelYield()'); row['bench_yield'] = True
        r.a.wait('a', marks[0]['a'], r'W226-PDUEL end id=%d ' % row['id'], 10)
    end_tick = D.tick()
    row['ran_s'] = round(time.time() - t0, 1)
    time.sleep(1.0)
    end_wall = time.time()
    pl.close()
    la, lb = X.logs_of(r.a, marks[0]), X.logs_of(r.b, marks[1])
    hr, jr = X.parse_rows(la['a']), X.parse_rows(lb['a'])
    he, je = X.end_of(hr), X.end_of(jr)
    row['end'] = {'host': he, 'joiner': je}; row['same_loser'] = X.same_loser(he, je)
    row['swings'] = {'host': swing_tally(la['n'], 'host'), 'joiner': swing_tally(lb['n'], 'joiner')}
    # the lock: events and breaks per side
    ev = {s: pl.events(s, end_wall) for s in cs}
    brk = list(breaks)
    for s in cs: brk += pl.game_breaks(s)
    for s in cs: brk += unexplained_breaks(ev[s], brk, s)
    brk = [b for b in brk if b['t'] <= end_wall]
    brk.sort(key=lambda b: b['t'])
    row['lock'] = {'timeline': {s: [(round(t - t0, 2), e['my_opponent'], e['had'], e['set']) for t, e in ev[s]] for s in cs},
                   'breaks': lock_back(brk, ev, {s: pl.w233(s) for s in cs})}
    # the pair's distance at an apart end
    if 'apart' in ((he or {}).get('reason'), (je or {}).get('reason')):
        pc = st.get('place'); dd = [X.dist2(r.a.pos(), r.b.pos())]
        if pc: dd.append(X.dist2(pc[0][:3], pc[1]))
        row['apart_m'] = min([v for v in dd if v is not None] or [None]) if any(v is not None for v in dd) else None
    if weapon == 'fist':
        row['fist_counts'] = {'swings': row['swings']['host']['total'], 'clinches': sum(1 for l in la['n'] if X.CLINCH_RE.search(l)), 'ran_s': max([x['ran_ms'] for x in (he, je) if x and x['ran_ms']] or [0]) / 1000.0}
    row['fighters'] = {k: {a: b for a, b in st['tally'][k].items() if a != 'ticks'} for k in ('host', 'joiner')}
    # 3 s after the end, then the health back (close_duel), then 60 s after the end
    ease = {}
    time.sleep(max(0.0, AFTER_FIRST_S - (D.tick() - end_tick) / 1000.0))
    ease['3s'] = read_state(r); ease['3s_ok'] = ease_ok(ease['3s'])
    X.close_duel(r, row, marks, yield_by='host')
    time.sleep(max(0.0, AFTER_SECOND_S - (D.tick() - end_tick) / 1000.0))
    ease['60s'] = read_state(r); ease['60s_ok'] = ease_ok(ease['60s'])
    row['ease'] = ease
    return row


def duels(r, n=DUELS_N):
    def fn():
        rows = []
        X.same_gear(r)
        saved = X.STEP_P; X.STEP_P = STEP_P             # both players move on every turn
        try:
            place = D.duel_quiet_place(r); where = 'open'
            for pl_ in build_plan(n):
                k = pl_['k']
                note = None
                if pl_['wall']:
                    w = go_wall(r, k); where = 'wall'
                    if not w: note = 'no wall spot found: fought in the open'; where = 'unknown'
                    else: pl_ = dict(pl_, wall_place=w)
                elif where != 'open':
                    place = D.duel_quiet_place(r); where = 'open'
                if k == 0 or not rows or not rows[-1].get('fail'): D.face_pair(r.a, r.b, X.GAPS.get(pl_['weapon'], D.DUEL_GAP))
                row = one_fight233(r, pl_, 'g%02d' % k)
                if note: row['wall_note'] = note; row['wall'] = False
                if pl_.get('wall_place'): row['wall_place'] = pl_['wall_place']
                rows.append(row)
                rig.note('w233-duel', **{a: b for a, b in row.items() if a not in ('lock', 'ease')})
                rig.say('  w233 duel', k, pl_['weapon'], 'wall' if pl_['wall'] else '', 'late' if pl_['late'] else '', '->', row.get('fail') or row.get('end'),
                        'swings', row.get('swings'), 'ease', (row.get('ease') or {}).get('3s_ok'), (row.get('ease') or {}).get('60s_ok'))
                if row.get('fail') and k >= 2 and all(x.get('fail') for x in rows): break
        finally:
            X.STEP_P = saved
        control = None; ctl_out = None
        if os.environ.get('KCDMP_RIG_W233_NO_FISTNPC') != '1':
            try:
                ok_, msg_, ctl_out = X.fistnpc(r)()
                control = (ctl_out or {}).get('counts', {}).get('per_min')
                if not ok_: rig.say('  w233 fist control not measured:', msg_)
            except Exception as ex: rig.say('  w233 fist control failed:', type(ex).__name__, ex)
        v = bars233(rows, n, control)
        rig.say('\n' + table(rows)); rig.say(bars_text(v))
        out = {'bars': v, 'duels': rows, 'control': ctl_out, 'twin': TWIN, 'place': place,
               'staging': 'both players in the same clothing preset, health lowered after the duel began, stamina left to the game; a bench yield after FIGHT_S is a yield'}
        try:
            with open(os.path.join(rig.run_dir(), 'w233duel-bars.json'), 'w', encoding='utf-8') as f: json.dump({'bars': v, 'rows': rows}, f, indent=1, default=str)
        except OSError as ex: rig.say('  w233: bars JSON not written:', ex)
        return v['run_ok'], ('bars met' if v['pass'] else 'bars not met') + (' (twin)' if TWIN else ''), out
    return fn


def plans(r, name, args):
    import scen217
    import scenarios as S
    if name == 'w233duel':
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), ('duels', duels(r))]
    return None


CONTINUE_ON_FAIL = ('w233duel',)
