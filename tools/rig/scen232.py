# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-232 Phase 1's bench scenes (the two-copy bench, tools/rig): duels in which BOTH players fight.

w232duel     -- N duels (KCDMP_RIG_W232_DUELS, 20), sword and fist alternating, the challenge from each side in turn. Both bench players
                fight by the game's own keys on their own windows (the left button = attack, the right = block, w/a/s/d = a step), driven
                alternately in one thread (a window switch costs ~0.3 s). Per duel a JSON row; at the end the table and the order's bars.
w232fistnpc  -- the control: the host's Henry, unarmed, fist-fights an NPC of the host's world for KCDMP_RIG_W232_NPC_S (75) s; punches
                thrown, blows landed and clinches a minute from the host's game logs; frames at the start and the middle.
w232clinch   -- 12 clinches (6 each way) in fist duels at 0.5-0.6 m: both figures' positions on both games during each, whether the
                loser's half played (W232-CLINCH), then a clinch left alone (no keys) must end within 5 s on both. With the build's
                forced-refusal switch on (see KCDMP_RIG_W232_REFUSE) three tries measure the recovery (bar: 3 s).
w232pblock   -- perfect blocks: the defender presses the block timed after the attacker's click, the delay swept; 10 perfect blocks
                (verdict=pb), the cue on the defender (W232-PBCUE), then 5 ripostes (attack pressed right after a block; W232-RIPOSTE).

Bench staging, said as such and written in every row's 'staging': both players' health is lowered after the duel starts so a duel ends
within ~60-120 s; stamina is topped up every few seconds (the swing rate would empty it); in the clinch and pb scenes both are kept full.
Nothing here reads what a person types or clicks: keys and buttons are only SENT, to the game's own window, through tools/dev-input.

The bars' computations are pure functions (fed with log lines): see test_scen232.py (python tools/rig/test_scen232.py, offline)."""

import json, os, random, re, statistics, sys, threading, time
import rig
import scen226 as D

DUELS_N = int(os.environ.get('KCDMP_RIG_W232_DUELS', '20'))
FIGHT_S = float(os.environ.get('KCDMP_RIG_W232_FIGHT_S', '300'))             # a duel's cap (p1b: ~10 hp a clean blow once stamina is spent); no end by then = the bench yields, the duel fails
HP = {'sword': float(os.environ.get('KCDMP_RIG_W232_HP', '45')), 'fist': float(os.environ.get('KCDMP_RIG_W232_FIST_HP', '22'))}
BLOCK_P = float(os.environ.get('KCDMP_RIG_W232_BLOCK_P', '0.35'))              # the chance the victim answers a swing with a block
STEP_P = float(os.environ.get('KCDMP_RIG_W232_STEP_P', '0.25'))                # the chance a turn starts with a side or back step
BURST = {'sword': int(os.environ.get('KCDMP_RIG_W232_BURST', '2')), 'fist': int(os.environ.get('KCDMP_RIG_W232_FIST_BURST', '3'))}   # p1d: 9 s a turn, 1 judged blow each
YIELDS = int(os.environ.get('KCDMP_RIG_W232_YIELDS', '2'))                      # how many of the N are yield duels (index k % 9 == 4)
YIELD_AFTER_S = float(os.environ.get('KCDMP_RIG_W232_YIELD_AFTER_S', '25'))
TURNS_PER_SIDE = int(os.environ.get('KCDMP_RIG_W232_TURNS_PER_SIDE', '6'))
SIDE_QUIET_S = float(os.environ.get('KCDMP_RIG_W232_SIDE_QUIET_S', '1.2'))
BLOCK_SETTLE_S = float(os.environ.get('KCDMP_RIG_W232_BLOCK_SETTLE_S', '0.2'))
STAMINA_S = float(os.environ.get('KCDMP_RIG_W232_STAMINA_S', '0'))             # 0 = never topped up (the engine takes stamina before health: a top-up hides every health loss)
SEED = int(os.environ.get('KCDMP_RIG_W232_SEED', '232'))
GAPS = {'sword': float(os.environ.get('KCDMP_RIG_W232_SWORD_GAP', '1.6')),       # WO-226's swings from 1.6 m; at 0.9 m the game grabs (its sync-guard
        'fist': float(os.environ.get('KCDMP_RIG_W232_FIST_GAP', '0.9'))}          # distance is ~1.1 m) -- bench p1a-du: a sword duel of clinches only
# what counts as a clinch in the logs (the game's own state line, WO-224); change here or with KCDMP_RIG_W232_CLINCH_RE
CLINCH_RE = re.compile(os.environ.get('KCDMP_RIG_W232_CLINCH_RE', r'W224-STATE \S+ in a clinch:'))
CLINCH_OUT_RE = re.compile(r'W224-STATE \S+ out of the clinch after (\d+) ms')
REFUSE_RE = re.compile(os.environ.get('KCDMP_RIG_W232_REFUSE_RE', r'W232-CLINCH .*refus|W224-CLINCH .*refused'))
RECOVER_RE = re.compile(os.environ.get('KCDMP_RIG_W232_RECOVER_RE', r'W232-CLINCH .*recover|W224-STATE \S+ in a clinch:'))
SHOWN_RE = re.compile(r'W232-SHOWN')
CORRECT_RE = re.compile(r'W232-CORRECT')
PBCUE_RE = re.compile(r'W232-PBCUE')
RIPOSTE_RE = re.compile(r'W232-RIPOSTE')
W232CLINCH_RE = re.compile(r'W232-CLINCH (.*)')
SWING_RE = re.compile(r'W222-SWING by=host n=\d+ touched=(\S+)')               # the host's swings (touched=none: nothing; copy/body/npc: a touch)
HOSTHIT_RE = re.compile(r'WO176-HOSTHIT')
STAM = 'pcall(function() player.soul:SetState("stamina", 100) end)'
# the bars of the order
BAR = {'blows_per_min': 12.0, 'health_rate': 0.90, 'missed_rate': 0.05, 'lat_median_ms': 300, 'lat_worst_ms': 500, 'lat_min_blows': 60, 'corrected_rate': 0.05,
       'clinch_alone_s': 5.0, 'refuse_recover_s': 3.0}
BLOCKED = ('blocked', 'pb', 'parried', 'broken')


# ---------------------------------------------------------------- pure: lines in, numbers out

def kv(s):
    """'a=1 b="x y" c=3' -> {'a': '1', 'b': 'x y', 'c': '3'}"""
    return {k: v.strip('"') for k, v in re.findall(r'(\w+)=("[^"]*"|\S+)', s)}


def parse_rows(lines):
    """the agent's duel lines: [(text, t_ms)]"""
    out = []
    for l in lines:
        m = D.DUEL_RE.search(l)
        if m: out.append((m.group(1), int(m.group(2))))
    return out


def end_of(rows):
    """the duel's end line of one game: {'reason','loser','outcome','ran_ms'} or None"""
    for t, _ in reversed(rows):
        m = re.match(r'end id=\d+ .*?reason=(\S+) loser=(\S+) outcome=(\S+)', t)
        if m:
            r_ = re.search(r'ran_ms=(\d+)', t)
            return {'reason': m.group(1), 'loser': m.group(2), 'outcome': m.group(3), 'ran_ms': int(r_.group(1)) if r_ else None}
    return None


def same_loser(h, j, allow_none=False):
    """the same reason and the same loser on both screens (a loser of 'none' only when the scene expects one)"""
    return bool(h and j and h['reason'] == j['reason'] and h['loser'] == j['loser'] and (allow_none or h['loser'] != 'none'))


def _f(x):
    try: return float(x)
    except (TypeError, ValueError): return None


def out_blows(rows):
    """the attacker's blows: {n: {'sent_ms', 'verdict', 'hp', 'wait_ms', 'verdict_ms'}} from his W226-PDUEL dir=out lines"""
    b = {}
    for t, ms in rows:
        m = re.match(r'blow n=(\d+) dir=out claim=\S+ .*-- sent', t)
        if m: b.setdefault(int(m.group(1)), {})['sent_ms'] = ms; continue
        m = re.match(r'blow n=(\d+) dir=out verdict=(\S+)', t)
        if m:
            d = b.setdefault(int(m.group(1)), {})
            hp = re.search(r' hp=(\S+)', t); w = re.search(r' wait_ms=(-?\d+)', t)
            d.update({'verdict': m.group(2), 'hp': _f(hp.group(1)) if hp else None, 'wait_ms': int(w.group(1)) if w else None, 'verdict_ms': ms})
    return b


def in_blows(rows):
    """the defender's judged blows: {n: {'verdict','hp','how','judge_ms'}} from his dir=in lines"""
    b = {}
    for t, ms in rows:
        m = re.match(r'blow n=(\d+) dir=in verdict=(\S+)', t)
        if m:
            hp = re.search(r' hp=(\S+)', t); how = re.search(r' how=(\S+)', t); j = re.search(r' judge_ms=(\d+)', t)
            b[int(m.group(1))] = {'verdict': m.group(2), 'hp': _f(hp.group(1)) if hp else None, 'how': how.group(1) if how else None, 'judge_ms': int(j.group(1)) if j else None}
    return b


def shown_ms(lines):
    """the attacker's W232-SHOWN lines: ms from his claim leaving to the defender's first verdict arriving (one per blow)"""
    out = []
    for l in lines:
        m = re.search(r'W232-SHOWN blow n=\d+ verdict=\S+ ms=(\d+)', l)
        if m: out.append(int(m.group(1)))
    return out


def blow_stats(out):
    """counts over one attacker's blows by verdict class. unblocked touching = hit_hp + hit_zero + missed; touching = all with a verdict"""
    s = {'sent': len(out), 'hit_hp': 0, 'hit_zero': 0, 'missed': 0, 'blocked': 0, 'pb': 0, 'lost': 0, 'other': 0}
    for d in out.values():
        v = d.get('verdict')
        if v is None: continue
        if v == 'hit': s['hit_hp' if (d.get('hp') or 0) > 0 else 'hit_zero'] += 1
        elif v == 'missed': s['missed'] += 1
        elif v == 'pb': s['pb'] += 1
        elif v in BLOCKED: s['blocked'] += 1
        elif v == '?': s['lost'] += 1
        else: s['other'] += 1
    return s


def add_stats(a, b):
    return {k: a.get(k, 0) + b.get(k, 0) for k in set(a) | set(b)}


def latencies(out):
    """(wait_ms from the verdict line, sent->verdict ms from the two lines' t_ms) of one attacker's blows that got a verdict"""
    w, sv = [], []
    for d in out.values():
        if d.get('wait_ms') is not None and d['wait_ms'] >= 0: w.append(d['wait_ms'])
        if d.get('sent_ms') is not None and d.get('verdict_ms') is not None and d.get('verdict') not in (None, '?'): sv.append(d['verdict_ms'] - d['sent_ms'])
    return w, sv


def count_max(logs, rx):
    """the largest count of rx-matching lines in any one of a game's logs (the same line is in more than one log: not added up)"""
    return max([sum(1 for l in ls if rx.search(l)) for ls in logs.values()] or [0])


def in_clinch(lines):
    """True when the last clinch state line says the game is in one"""
    last = None
    for l in lines:
        if CLINCH_RE.search(l): last = True
        elif CLINCH_OUT_RE.search(l): last = False
    return bool(last)


def measure(host, joiner):
    """one duel from both games' lines. host / joiner = {'a': agent lines, 'n': native lines, 'k': kcd.log lines} since the duel's mark."""
    hr, jr = parse_rows(host.get('a', [])), parse_rows(joiner.get('a', []))
    he, je = end_of(hr), end_of(jr)
    ho, jo = out_blows(hr), out_blows(jr)
    hi, ji = in_blows(hr), in_blows(jr)
    ran = max([x['ran_ms'] for x in (he, je) if x and x['ran_ms']] or [0]) or None
    judged = len(hi) + len(ji)
    m = {'end': {'host': he, 'joiner': je}, 'ran_ms': ran, 'judged_in': {'host': len(hi), 'joiner': len(ji)},
         'blows_per_min': round(judged * 60000.0 / ran, 1) if ran else None,
         'out': {'host': blow_stats(ho), 'joiner': blow_stats(jo)}}
    m['out_total'] = add_stats(m['out']['host'], m['out']['joiner'])
    wh, sh = latencies(ho); wj, sj = latencies(jo)
    m['wait_ms'], m['sent_to_verdict_ms'] = wh + wj, sh + sj
    m['shown'] = count_max(host, SHOWN_RE) + count_max(joiner, SHOWN_RE)
    m['shown_ms'] = shown_ms(host.get('a', [])) + shown_ms(joiner.get('a', []))   # WO-232: the first verdict's time on the attacker's screen
    m['corrected'] = count_max(host, CORRECT_RE) + count_max(joiner, CORRECT_RE)
    m['clinches'] = {'host': count_max({'n': host.get('n', [])}, CLINCH_RE), 'joiner': count_max({'n': joiner.get('n', [])}, CLINCH_RE)}
    m['pb'] = m['out_total']['pb']
    m['pbcue'] = {'host': count_max(host, PBCUE_RE), 'joiner': count_max(joiner, PBCUE_RE)}
    m['riposte'] = {'host': count_max(host, RIPOSTE_RE), 'joiner': count_max(joiner, RIPOSTE_RE)}
    m['same_loser'] = same_loser(he, je)
    return m


def health_rate(st):
    """of the touching blows that were not blocked, the share that took health (hit with hp>0); None without any"""
    d = st.get('hit_hp', 0) + st.get('hit_zero', 0) + st.get('missed', 0)
    return st.get('hit_hp', 0) / d if d else None


def missed_rate(st):
    """of all touching blows (a verdict came), the share the defender's game called missed; None without any"""
    d = sum(st.get(k, 0) for k in ('hit_hp', 'hit_zero', 'missed', 'blocked', 'pb', 'other'))
    return st.get('missed', 0) / d if d else None


def median_worst(xs):
    return (statistics.median(xs), max(xs)) if xs else (None, None)


def bars(rows):
    """The order's bars over the duels' rows (each = measure() plus 'mode' = knockout|yield|..., 'label', 'fail'). Each bar: True/False,
    or None when there is nothing to judge it on (listed in 'missing'; a missing bar does not fail the run, a False one does)."""
    ko = [x for x in rows if x.get('mode') in ('knockout', 'yield') and not x.get('fail')]
    ko_only = [x for x in ko if x['mode'] == 'knockout']
    pooled = {}
    for x in ko: pooled = add_stats(pooled, x['out_total'])
    waits = [w for x in ko for w in (x.get('shown_ms') or x['wait_ms'])]   # the first showing when the build has one (w232_duel_fast), else the final verdict
    med, worst = median_worst(waits)
    shown, corr = sum(x['shown'] for x in ko), sum(x['corrected'] for x in ko)
    v = {'duels': len(rows), 'duels_run': len(ko), 'failed': [(x.get('label'), x.get('fail')) for x in rows if x.get('fail')],
         'same_loser_all': all(x['same_loser'] for x in ko) if ko else None,
         'blows_per_min_min': min([x['blows_per_min'] for x in ko_only if x['blows_per_min'] is not None], default=None),
         'health_rate': health_rate(pooled), 'missed_rate': missed_rate(pooled), 'wait_median_ms': med, 'wait_worst_ms': worst, 'wait_n': len(waits),
         'shown': shown, 'corrected': corr, 'corrected_rate': (corr / shown) if shown else None,
         'clinches': sum(sum(x['clinches'].values()) for x in ko), 'pb': pooled.get('pb', 0), 'pooled': pooled}
    ok = {'same_loser_all': v['same_loser_all'],
          'blows_per_min': None if v['blows_per_min_min'] is None else all((x['blows_per_min'] or 0) >= BAR['blows_per_min'] for x in ko_only),
          'health_rate': None if v['health_rate'] is None else v['health_rate'] >= BAR['health_rate'],
          'missed_rate': None if v['missed_rate'] is None else v['missed_rate'] < BAR['missed_rate'],
          'verdict_latency': None if med is None else (med <= BAR['lat_median_ms'] and worst <= BAR['lat_worst_ms'] and len(waits) >= BAR['lat_min_blows']),
          'corrected_first_showing': None if v['corrected_rate'] is None else v['corrected_rate'] < BAR['corrected_rate']}
    v['bars'] = ok
    v['missing'] = [k for k, b in ok.items() if b is None]
    v['pass'] = bool(ko) and all(b is not False for b in ok.values()) and not v['failed']
    return v


def table(rows):
    """a plain-text summary, one line per duel"""
    out = ['%-8s %-5s %-6s %-8s %-9s %5s %6s %6s %5s %9s %4s %3s %-9s' % ('duel', 'wpn', 'by', 'mode', 'loser h/j', 'ran_s', 'bl/min', 'hit%', 'miss', 'lat med/w', 'clin', 'pb', 'shown/cor')]
    for x in rows:
        if x.get('fail') and 'end' not in x:
            out.append('%-8s %-5s %-6s %-8s FAILED: %s' % (x.get('label'), x.get('weapon'), x.get('challenger'), x.get('mode'), x['fail'])); continue
        e = x['end']; hr = health_rate(x['out_total']); med, worst = median_worst(x['wait_ms'])
        out.append('%-8s %-5s %-6s %-8s %-9s %5s %6s %6s %5d %9s %4d %3d %-9s%s' % (
            x.get('label'), x.get('weapon'), x.get('challenger'), x.get('mode'),
            '%s/%s' % (e['host']['loser'] if e['host'] else '-', e['joiner']['loser'] if e['joiner'] else '-'),
            round((x['ran_ms'] or 0) / 1000.0), x['blows_per_min'], '-' if hr is None else '%d' % round(hr * 100), x['out_total']['missed'],
            '-' if med is None else '%d/%d' % (med, worst), sum(x['clinches'].values()), x['pb'], '%d/%d' % (x['shown'], x['corrected']),
            ('  FAILED: ' + x['fail']) if x.get('fail') else ('' if x['same_loser'] else '  LOSERS DIFFER')))
    return '\n'.join(out)


def bars_text(v):
    f = lambda a: '-' if a is None else ('%.3f' % a if isinstance(a, float) else str(a))
    lines = ['bars (%d of %d duels ran):' % (v['duels_run'], v['duels']),
             '  same loser on both screens, every duel ........ %s  [%s]' % (v['bars']['same_loser_all'], f(v['same_loser_all'])),
             '  >= %g judged blows a minute, every duel ......... %s  [lowest %s]' % (BAR['blows_per_min'], v['bars']['blows_per_min'], f(v['blows_per_min_min'])),
             '  >= %d%% of unblocked touching blows took health ... %s  [%s]' % (BAR['health_rate'] * 100, v['bars']['health_rate'], f(v['health_rate'])),
             '  missed on a touching blow < %d%% ................. %s  [%s]' % (BAR['missed_rate'] * 100, v['bars']['missed_rate'], f(v['missed_rate'])),
             '  verdict median <= %d ms, worst <= %d ms (n=%d, want >= %d) %s  [%s / %s]' % (BAR['lat_median_ms'], BAR['lat_worst_ms'], v['wait_n'], BAR['lat_min_blows'],
                                                                                          v['bars']['verdict_latency'], f(v['wait_median_ms']), f(v['wait_worst_ms'])),
             '  corrected first showing < %d%% (shown %d, corrected %d) %s  [%s]' % (BAR['corrected_rate'] * 100, v['shown'], v['corrected'], v['bars']['corrected_first_showing'], f(v['corrected_rate'])),
             '  clinches seen %d, perfect blocks %d; no data for: %s' % (v['clinches'], v['pb'], ', '.join(v['missing']) or 'nothing'),
             '  PASS: %s' % v['pass']]
    return '\n'.join(lines)


def fist_counts(nlines, secs):
    """the control's numbers from the host's native log: swings thrown, touched (landed), the engine's own verdict rows, clinches; per minute too"""
    sw = [SWING_RE.search(l) for l in nlines]; sw = [m for m in sw if m]
    landed = sum(1 for m in sw if m.group(1) != 'none')
    c = {'swings': len(sw), 'landed': landed, 'hosthit_rows': sum(1 for l in nlines if HOSTHIT_RE.search(l)), 'clinches': sum(1 for l in nlines if CLINCH_RE.search(l))}
    if secs > 0:
        f = 60.0 / secs
        c['per_min'] = {k: round(c[k] * f, 1) for k in ('swings', 'landed', 'hosthit_rows', 'clinches')}
    return c


def dist2(a, b):
    return ((a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2) ** 0.5 if a and b else None


def clinch_row_ok(row):
    """a clinch round's own verdict: both screens showed it, and left alone it ended within the bar on both"""
    ent, out = row.get('enter_s') or {}, row.get('alone_s') or {}
    return bool(ent.get('host') is not None and ent.get('joiner') is not None and out.get('host') is not None and out.get('joiner') is not None
                and max(out['host'], out['joiner']) <= BAR['clinch_alone_s'])


def played_half(lines):
    """did the loser's half of a clinch play, from the W232-CLINCH lines (assumed fields: half=played|skipped, or played=1|0)"""
    seen = False
    for l in lines:
        m = W232CLINCH_RE.search(l)
        if not m: continue
        d = kv(m.group(1))
        if d.get('half') == 'played' or d.get('played') in ('1', 'true'): return True
        if d.get('half') or d.get('played') is not None: seen = True
    return False if seen else None


def next_lead(history, leads, rng):
    """the next block delay (ms after the attacker's click) in the sweep: every lead once, then the ones that gave a pb (with +-60 ms of jitter)"""
    tried = {l: 0 for l in leads}; won = {l: 0 for l in leads}
    for lead, pb in history:
        base = min(leads, key=lambda x: abs(x - lead)); tried[base] += 1; won[base] += 1 if pb else 0
    fresh = [l for l in leads if tried[l] == 0]
    if fresh: return fresh[0]
    best = sorted(leads, key=lambda l: (-won[l] / max(tried[l], 1), tried[l]))
    top = [l for l in best[:2] if won[l]] or leads
    return int(rng.choice(top) + rng.randint(-60, 60))


def pb_summary(ex):
    """exchanges of w232pblock -> the counts the scene reports"""
    pbs = [e for e in ex if e.get('pb', 0) > 0]
    rip = [e for e in ex if e.get('riposte_pressed') and e.get('pb', 0) > 0]
    return {'exchanges': len(ex), 'pb_exchanges': len(pbs), 'pb_blows': sum(e.get('pb', 0) for e in ex),
            'pbcue_on_defender': sum(e.get('pbcue', 0) for e in pbs), 'pbcue_missing': sum(1 for e in pbs if not e.get('pbcue')),
            'ripostes_pressed_after_pb': len(rip), 'riposte_lines': sum(e.get('riposte_lines', 0) for e in rip),
            'riposte_blows_judged': sum(e.get('riposte_blows', 0) for e in rip),
            'by_lead': {str(l): [sum(1 for e in ex if e['lead'] == l), sum(1 for e in ex if e['lead'] == l and e.get('pb', 0) > 0)] for l in sorted(set(e['lead'] for e in ex))}}


# ---------------------------------------------------------------- the bench's side: windows, logs, a duel opened and closed

def _gi():
    sys.path.insert(0, os.path.join(rig.REPO, 'tools', 'dev-input'))
    import game_input
    return game_input


def _S(): return __import__('scenarios')


def games(r, tag):
    """one game_input.Game per copy's window (the bench SENDS keys; nothing is read)"""
    gi, S = _gi(), _S()
    out = {}
    for side, c in (('host', r.a), ('joiner', r.b)):
        g = gi.Game('%s-%s' % (tag, side)); g.pids = {S.rec_of(c)['pid']}; out[side] = g
    return out


def release(gs):
    for g in gs.values():
        try: g.release_all()
        except BaseException: pass


def logs_of(c, m):
    return {'a': c.lines(c.alog, m['a']), 'n': c.lines(c.nlog, m['n']), 'k': c.lines(c.klog, m['k'])}


LINE_CLOCK_RE = re.compile(r'^\[?(\d\d):(\d\d):(\d\d)\.(\d{3})')


def line_time(line, now):
    """the wall time a log line was written, from its own clock (native "[HH:MM:SS.mmm]", agent "HH:MM:SS.mmm"); <now> when it has none.
    p1d-cl: a poll after the position samples read a 4.1 s clinch end as 18.6 s -- the read time is not the event's time."""
    m = LINE_CLOCK_RE.match(line)
    if not m: return now
    lt = time.localtime(now)
    t = time.mktime((lt.tm_year, lt.tm_mon, lt.tm_mday, int(m.group(1)), int(m.group(2)), int(m.group(3)), 0, 0, -1)) + int(m.group(4)) / 1000.0
    if t > now + 60: t -= 86400            # a line from before midnight
    return t


def read_new(path, off):
    """(complete lines written since byte <off>, the new offset): a half-written last line waits for the next read"""
    if not os.path.exists(path): return [], off
    with open(path, 'rb') as f:
        f.seek(off); b = f.read()
    cut = b.rfind(b'\n')
    if cut < 0: return [], off
    return b[:cut + 1].decode('utf-8', 'replace').splitlines(), off + cut + 1


class Watch:
    """polls both copies' native logs from a mark; keeps the wall time of every line that matches one of the named patterns"""
    def __init__(self, cs, specs, which='nlog'):
        self.cs, self.specs, self.which = cs, specs, which
        self.off = {s: c.size(getattr(c, which)) for s, c in cs.items()}
        self.hits = {}          # (side, name) -> [(wall, line)]

    def poll(self):
        for s, c in self.cs.items():
            ls, self.off[s] = read_new(getattr(c, self.which), self.off[s])
            now = time.time()
            for l in ls:
                for name, rx in self.specs.items():
                    if rx.search(l): self.hits.setdefault((s, name), []).append((line_time(l, now), l))

    def first(self, side, name, after=None):
        for t, l in self.hits.get((side, name), []):
            if after is None or t >= after: return t, l
        return None

    def until(self, secs, done, step=0.1):
        t0 = time.time()
        while time.time() - t0 < secs:
            self.poll()
            if done(self): return True
            time.sleep(step)
        self.poll()
        return done(self)


def open_duel(r, label, weapon, challenger, attacker='host'):
    """the duel opened as one_duel does (challenge, prompt, yes, start on both) and left running (mode=hold). (row, marks)"""
    ma, mb = r.a.mark(), r.b.mark()
    row = D.one_duel(r, label, attacker, weapon, challenger, mode='hold')
    return row, (ma, mb)


def close_duel(r, row, marks, yield_by='host'):
    """the bench's way out (a yield) if the duel still runs, then wait for both as before; fills row['after'], row['back_s']"""
    ma, mb = marks
    id_ = row.get('id')
    ended = id_ is not None and r.a.wait('a', ma['a'], r'W226-PDUEL end id=%d ' % id_, 1) and r.b.wait('a', mb['a'], r'W226-PDUEL end id=%d ' % id_, 1)
    if not ended and id_ is not None:
        (r.a if yield_by == 'host' else r.b).lua('KCD2MP_W226DuelYield()'); row['bench_yield'] = True
        r.a.wait('a', ma['a'], r'W226-PDUEL end id=%d ' % id_, 10); r.b.wait('a', mb['a'], r'W226-PDUEL end id=%d ' % id_, 10)
    before = row.get('before') or {}
    after = None; t1 = time.time()
    while time.time() - t1 < 40:
        time.sleep(2.0)
        after = {'host': D.vit(r.a), 'joiner': D.vit(r.b)}
        if all(after[k] and before.get(k) and not after[k]['down'] and abs(after[k]['hp'] - before[k]['hp']) <= 2.0 and after[k]['phase'] == 'idle' for k in ('host', 'joiner')): break
    row['after'] = after; row['back_s'] = round(time.time() - t1, 1)
    row['health_as_before'] = bool(after) and all(after[k] and before.get(k) and abs(after[k]['hp'] - before[k]['hp']) <= 2.0 for k in ('host', 'joiner'))
    for c in (r.a, r.b): c.stop_keep()


# ---------------------------------------------------------------- the fighters (w232duel)

def step_keys(rng):
    """one step: a side step, or a back step followed by a short forward one (so the next swing is not out of reach)"""
    k = rng.choice(('a', 'd', 's'))
    return [(k, 330)] if k != 's' else [('s', 250), ('w', 230)]


def steady_front(c, hold_s=0.5, tries=3):
    """a copy's window in front and STILL in front <hold_s> later (p1b-du: the other game took the foreground back within 0.1-0.4 s of
    losing it); only the foreground window's process id is read"""
    import front
    pid = _S().rec_of(c)['pid']
    import front as _f
    if _f.in_front(pid): return True                     # already in front (a side's next turn): nothing to settle
    for _ in range(tries):
        if not D.fast_front(c): continue
        t0 = time.time(); ok = True
        while time.time() - t0 < hold_s:
            if not front.in_front(pid): ok = False; break
            time.sleep(0.02)
        if ok: return True
        time.sleep(0.3)
    return False


def cursor_read():
    """(diagnostic) the cursor's confinement rect (a game's own setting) and the foreground window's process -- no input and no cursor
    position is read"""
    import ctypes, ctypes.wintypes as wt
    u = ctypes.windll.user32
    r = wt.RECT()
    u.GetClipCursor(ctypes.byref(r))
    fg = u.GetForegroundWindow(); pid = wt.DWORD(); u.GetWindowThreadProcessId(fg, ctypes.byref(pid))
    return {'clip': (r.left, r.top, r.right, r.bottom), 'fg_pid': pid.value, 't': round(time.time() % 1000, 3)}


def turn(st, actor, victim):
    """one turn of <actor>: his window in front, maybe a step, his burst of clicks; then <victim>'s window, maybe a block held 1.1 s right after
    the swing was sent (the block must be up before the claim arrives). The victim's window stays in front: his own turn follows."""
    gi = _gi()
    c, v = st['c'][actor], st['c'][victim]; g, gv = st['g'][actor], st['g'][victim]; t, tv = st['tally'][actor], st['tally'][victim]
    # bench p1a-du: right after this window came to the front, the other game (whose button had just been held) took the foreground back
    # between a click's down and its up -- 23 of the host's 23 clicks refused. The window is settled first and a refused click is tried
    # once more after the slow front (scenarios.put_front waits for the window to stay in front).
    for attempt in (0, 1):
        if not (steady_front(c) if attempt == 0 else _S().put_front(c)): t['refused'] += 1; time.sleep(0.5); return
        time.sleep(0.15)
        try:
            if attempt == 0 and st['rng'].random() < STEP_P:
                for key, ms in step_keys(st['rng']): g.tap(key, ms); t['steps'] += 1
            else:
                g.tap('w', 40); time.sleep(0.15)   # p1b-du: a click right after the window came to the front lost it to the other game
                                                    # (18 of 18); a click after a key on the same window went through
            for i in range(st['burst']):
                tk = D.tick(); g.click('left', 90); t['clicks'] += 1; t['ticks'].append(tk)
                if i + 1 < st['burst']: time.sleep(0.45)
            break
        except gi.NotFocused:
            t['refused'] += 1
            t.setdefault('refusal_reads', []).append(cursor_read()) if len(t.get('refusal_reads', [])) < 12 else None
            try: g.release_all()
            except gi.NotFocused: pass
            if attempt == 1: return
    if st['rng'].random() < BLOCK_P and D.fast_front(v):
        time.sleep(BLOCK_SETTLE_S)   # the other game must have seen its own loss of the foreground first (p1a-du: 18 ms was too soon)
        try: gv.click('right', 1100); tv['blocks'] += 1
        except gi.NotFocused:
            tv['refused'] += 1
            try: gv.release_all()
            except gi.NotFocused: pass
        time.sleep(0.25)


def tail6(c, mark, nbytes=65536):
    """the last 6 native-log lines since <mark>, reading only the file's last <nbytes> (p1d: a turn re-read the whole duel's log)"""
    try: size = os.path.getsize(c.nlog)
    except OSError: return []
    return c.lines(c.nlog, max(mark, size - nbytes))[-6:]


REGAP_TOL_M = float(os.environ.get('KCDMP_RIG_W232_REGAP_TOL_M', '0.6'))


_FIGS = {}   # p1j-du: the figures' names, asked once a session (each duel asked them again: 20 s of a duel under a busy host's agent)


def place_reader(st, stop):
    """p1j-du: the pair's places read beside the fighting, never in its way: a turn read the host's place and the joiner's (two asks, up to
    3 s each while a busy agent answered late) -- 8-12 blows a minute in the duels that re-faced. The fighters' loop only reads st['place']."""
    S = _S(); r = st['r']
    while not stop.is_set():
        f = r.a.ask(S.FWD_Q, 'W210F', 3)
        pb = r.b.pos()
        try: st['place'] = (tuple(float(v) for v in f.split()), pb, time.time())
        except (AttributeError, ValueError): pass
        stop.wait(1.0)


def regap(st):
    """the pair back at the weapon's gap when it has drifted (a struck figure is pushed away: scen226 c21); not while a clinch holds"""
    r = st['r']
    if in_clinch(tail6(r.a, st['marks'][0]['n'])) or in_clinch(tail6(r.b, st['marks'][1]['n'])): return
    S = _S()
    pl = st.get('place')
    if not pl or time.time() - pl[2] > 2.5: return      # no fresh reading: the next turn's check
    (x, y, z, dx, dy), pb = pl[0], pl[1]
    d = dist2((x, y, z), pb)
    if d is None or abs(d - st['gap']) > REGAP_TOL_M:
        st['place'] = None                               # a moved pair is read again before it is judged again
        # p1f/p1g: scen226's face_pair (a held teleport, 4 s of sleeps, two figure asks and four waited Lua calls) cost 26-31 s of a
        # duel under the joiner's console lag. The same move with no waits: one write, the turns sent and not waited for.
        import scen217
        nn = (dx * dx + dy * dy) ** 0.5 or 1.0
        r.b.lua_nowait('local zz = System.GetTerrainElevation({x=%f, y=%f, z=0}); player:SetWorldPos({x=%f, y=%f, z=zz + 0.2})'
                       % (x + dx / nn * st['gap'], y + dy / nn * st['gap'], x + dx / nn * st['gap'], y + dy / nn * st['gap']))
        if 'figs' not in _FIGS: _FIGS['figs'] = (D.fig_of(r.a), D.fig_of(r.b))
        fa, fb = _FIGS['figs']
        if not (fa and fb): _FIGS.pop('figs', None)     # asked again next time, not cached empty
        time.sleep(0.4)
        if fb: r.b.lua_nowait(S.FACE_TO % fb[0]); r.b.lua_nowait(scen217.AIM_AT % fb[0])
        if fa: r.a.lua_nowait(S.FACE_TO % fa[0]); r.a.lua_nowait(scen217.AIM_AT % fa[0])
        time.sleep(0.4)
        st['tally']['refaced'] += 1


def fighters(st, stop):
    """both players' loop: they take turns until <stop>: lock-on once each, a turn each (alternating), the pair re-faced when drifted"""
    gi = _gi(); r = st['r']
    try:
        for side in ('host', 'joiner'):
            if D.fast_front(st['c'][side]):
                time.sleep(0.3)
                try: st['g'][side].tap('tab', 80)
                except gi.NotFocused: pass
        actor = st['first']; last_stam = time.time(); n = 0
        while not stop.is_set():
            if STAMINA_S > 0 and time.time() - last_stam > STAMINA_S:
                for c in (r.a, r.b): c.lua_nowait(STAM)
                last_stam = time.time()
            if n % 3 == 0:
                regap(st)
                if stop.is_set(): break
            if in_clinch(tail6(r.a, st['marks'][0]['n'])):          # the game's own clinch: left alone (it is counted)
                st['tally']['clinch_waits'] += 1; stop.wait(1.0); continue
            t_turn = time.time()
            turn(st, actor, 'joiner' if actor == 'host' else 'host')
            n += 1; st['tally']['turns'] += 1
            st['tally'].setdefault('turn_s', []).append(round(time.time() - t_turn, 2))
            # p1b-du: a window brought to the front right after the other game's own click lost the foreground back to that game (the
            # host's 18 of 20 clicks refused; WO-226's one-sided duel, which kept the attacker in front, had none). Each side now attacks
            # for a stretch of turns and the change of side waits for the other game to be quiet.
            if n % TURNS_PER_SIDE == 0:
                actor = 'joiner' if actor == 'host' else 'host'; stop.wait(SIDE_QUIET_S)
    except BaseException as ex:
        st['tally']['err'] = '%s: %s' % (type(ex).__name__, ex)
    finally:
        release(st['g'])


def new_state(r, weapon, marks, tag, first='host', gs=None):
    tally = lambda: {'clicks': 0, 'blocks': 0, 'steps': 0, 'refused': 0, 'ticks': []}
    t = {'host': tally(), 'joiner': tally(), 'turns': 0, 'refaced': 0, 'clinch_waits': 0, 'err': None}
    return {'r': r, 'c': {'host': r.a, 'joiner': r.b}, 'g': gs or games(r, tag), 'rng': random.Random(SEED), 'tally': t, 'marks': marks,
            'gap': GAPS.get(weapon, D.DUEL_GAP), 'burst': BURST.get(weapon, 1), 'first': first}


def one_fight(r, label, weapon, challenger, yielder=None):
    """one duel with both players fighting. Returns the row: the measure of both games' lines plus what the fighters did."""
    rng_first = 'joiner' if challenger == 'host' else 'host'          # the answerer swings first (the challenger's window was in front last)
    gs = games(r, 'w232-' + label)   # p1f: made after the start, with the health writes, it took 8-14 s of every duel's clock before any key
    row, marks = open_duel(r, label, weapon, challenger)
    row.update({'mode': 'yield' if yielder else 'knockout', 'weapon': weapon, 'challenger': challenger, 'yielder': yielder})
    if row.get('fail'): return row
    hp = HP[weapon]
    for c in (r.a, r.b): c.lua_nowait(D.SET_ME % (hp, 100.0))
    row['staging'] = 'both players\' health set to %g after the duel began (so it ends in ~60-120 s); %s; %s' % (
        hp, 'stamina topped up every %g s' % STAMINA_S if STAMINA_S > 0 else 'stamina left to the game',
        'both dressed in clothing preset %s' % PRESET if PRESET else 'their own clothes')
    st = new_state(r, weapon, marks, 'w232-' + label, first=rng_first, gs=gs)
    stop = threading.Event(); th = threading.Thread(target=fighters, args=(st, stop), daemon=True); th.start()
    threading.Thread(target=place_reader, args=(st, stop), daemon=True).start()
    t0 = time.time(); did = False; end = None
    while time.time() - t0 < FIGHT_S:
        end = r.a.wait('a', marks[0]['a'], r'W226-PDUEL end id=%d ' % row['id'], 2)
        if end: break
        if yielder and not did and time.time() - t0 > YIELD_AFTER_S:
            (r.a if yielder == 'host' else r.b).lua('KCD2MP_W226DuelYield()'); did = True
    stop.set(); th.join(timeout=15)
    if not end: row['fail'] = 'no end in %d s' % FIGHT_S
    time.sleep(4.0)                                                    # the last verdicts' way back
    row['ran_s'] = round(time.time() - t0, 1)
    t = st['tally']
    row['fighters'] = {k: ({a: b for a, b in t[k].items() if a != 'ticks'}) for k in ('host', 'joiner')}
    row['fighters'].update({k: t[k] for k in ('turns', 'refaced', 'clinch_waits', 'err')})
    ts = sorted(t.get('turn_s') or [])
    row['fighters']['turn_s_median'] = ts[len(ts) // 2] if ts else None   # the bench's own pace: blows a minute cannot beat it
    row.update(measure(logs_of(r.a, marks[0]), logs_of(r.b, marks[1])))
    close_duel(r, row, marks, yield_by=yielder or 'host')
    return row


# Bench staging (p1d): the host's Henry (save440) wears plate, the joiner's bench Henry one piece of clothing -- the joiner's blows took
# 0 health off the plate on BOTH engines (the game's own armour rule; frames runs/p1d-du/frame-armor-*); in a guard's preset (mail and
# gambeson) the fists took 0 health in 34 blows. Both players are dressed in the same clothing preset of a villager of the host's world,
# no armour (the game's own EquipClothingPreset), before the scene, so a duel between them is even and fists hurt as in the game's own
# fist fights. KCDMP_RIG_W232_PRESET='' leaves their own clothes.
PRESET = os.environ.get('KCDMP_RIG_W232_PRESET', '6a90fcfe-2bf7-4839-ab44-cd6a2c84efa0')   # a villager's (ttkc_man_25): no armour -- p1d: fists took 0 health through the guard preset's mail
PRESET_Q = ('local ok, e = pcall(function() return player.actor:EquipClothingPreset("%s") end); '
            'System.LogAlways("[W232EQ] ok=" .. tostring(ok) .. " r=" .. tostring(e))')


def same_gear(r):
    """both players in the same clothing preset (bench staging, said in the scene's output); {'host': answer, 'joiner': answer}"""
    if not PRESET: return {'preset': None}
    out = {'preset': PRESET}
    for side, c in (('host', r.a), ('joiner', r.b)): out[side] = c.ask(PRESET_Q % PRESET, 'W232EQ', 8)
    time.sleep(4.0)
    rig.say('  w232 staging: both players dressed in clothing preset', PRESET, out)
    return out


def duels(r, n=DUELS_N):
    def fn():
        rows = []
        gear = same_gear(r)
        place = D.duel_quiet_place(r)
        for k in range(n):
            weapon = 'sword' if k % 2 == 0 else 'fist'
            challenger = 'host' if (k // 2) % 2 == 0 else 'joiner'
            yielder = ('joiner' if challenger == 'host' else 'host') if YIELDS and k % 9 == 4 and sum(1 for x in rows if x.get('mode') == 'yield') < YIELDS else None
            if k == 0 or not rows or not rows[-1].get('fail'): D.face_pair(r.a, r.b, GAPS.get(weapon, D.DUEL_GAP))
            row = one_fight(r, 'f%02d' % k, weapon, challenger, yielder)
            rows.append(row)
            rig.note('w232-duel', **{a: b for a, b in row.items() if a not in ('wait_ms', 'sent_to_verdict_ms')})
            rig.say('  w232 duel', k, weapon, 'by', challenger, '->', row.get('fail') or (row.get('end') or {}), 'bl/min', row.get('blows_per_min'), 'out', row.get('out_total'))
            if row.get('fail') and k >= 2 and all(x.get('fail') for x in rows): break
        v = bars(rows)
        rig.say('\n' + table(rows)); rig.say(bars_text(v))
        return v['pass'], 'bars met' if v['pass'] else 'bars not met', {'bars': {a: b for a, b in v.items()}, 'place': place, 'gear': gear, 'duels': rows}
    return fn


# ---------------------------------------------------------------- w232fistnpc: the control

NPC_S = float(os.environ.get('KCDMP_RIG_W232_NPC_S', '75'))
NPC_NAME = os.environ.get('KCDMP_RIG_W232_NPC', '')                # a named NPC of the host's world; empty = the nearest bandit the rig finds
FIST_GAP = float(os.environ.get('KCDMP_RIG_W232_FIST_NPC_GAP', '1.0'))


def fistnpc(r):
    def fn():
        S, gi = _S(), _gi()
        import scen217
        npc, bx, by = NPC_NAME, None, None
        if npc:
            p = S.pos_of(r.a, npc)
            if p: bx, by = p[0], p[1]
        else:
            t = r.a.ask(S.FIND_BANDIT1, 'W210B', 6)
            if t and t != 'none': npc, bx, by = t.split()[0], float(t.split()[1]), float(t.split()[2])
        if not npc or bx is None: return False, 'no NPC found (set KCDMP_RIG_W232_NPC)', None
        r.a.ask(D.MATES_HOLD % (npc, npc, npc), 'W226P', 6)
        r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % npc)
        # p1i-fn: 14 m off and the NPC's attack order: the bandit never came (65 punches at a rock). At arm's length now; the joiner 14 m off.
        r.a.teleport(bx + FIST_GAP + 0.3, by); time.sleep(5); r.b.teleport(bx + 14.0, by + 1.5); time.sleep(8)
        r.a.lua('pcall(function() if player.human:IsWeaponDrawn() then player.human:HolsterWeapon() end end)')   # unarmed: fists
        time.sleep(2.0)
        r.a.keep_up()
        g = games(r, 'w232fistnpc')['host']
        m = r.a.mark()
        out = {'npc': npc, 'frames': {}, 'punches_sent': 0, 'staging': 'the host\'s health kept up (keeper); the NPC\'s health set to 100 every 8 s so the fight lasts'}
        r.a.lua('pcall(System.ExecuteCommand, "wh_ai_ResumeNPC %s")' % npc); r.a.lua(S.ATTACK % (npc, 'player'))
        out['frames']['start'] = scen217.shot(r, r.a, 'w232fistnpc-start')
        if not steady_front(r.a): return False, 'the host\'s window is not in front', out
        t0 = time.time(); mid = False; tabbed = False; out['refused'] = 0
        # p1f-fn: the facing and the two position asks ran in the punch loop and took ~10 s a turn (11 punches in 75 s). They run
        # beside it now; the loop only punches, and walks the gap the tender last measured.
        tend = {'stop': False, 'walk_ms': 0}
        def tender():
            last_npc = -99.0
            while not tend['stop']:
                el = time.time() - t0
                try:
                    if el - last_npc > 8: r.a.lua_nowait(S.SET_STATE % (npc, 'health', 100.0)); last_npc = el
                    r.a.lua_nowait(S.FACE_TO % npc); r.a.lua_nowait(scen217.AIM_AT % npc)
                    d = dist2(r.a.pos(), S.pos_of(r.a, npc))
                    out.setdefault('dist', []).append(None if d is None else round(d, 2))
                    if d is not None and d > FIST_GAP + 0.5: tend['walk_ms'] = int(min(1500, (d - FIST_GAP) * 450))   # to arm's length
                except Exception as e: out['tender_err'] = str(e)[:120]
                time.sleep(2.0)
        th = threading.Thread(target=tender, daemon=True); th.start()
        try:
            while time.time() - t0 < NPC_S:
              try:
                el = time.time() - t0
                if not mid and el > NPC_S / 2: out['frames']['middle'] = scen217.shot(r, r.a, 'w232fistnpc-middle'); mid = True
                if tend['walk_ms']: g.tap('w', tend['walk_ms']); tend['walk_ms'] = 0
                if not D.fast_front(r.a): time.sleep(0.5); continue
                if not tabbed: g.tap('tab', 80); tabbed = True
                g.click('left', 90); out['punches_sent'] += 1
                time.sleep(0.85)
              except gi.NotFocused:                       # p1d-fn: one refusal ended the whole measure (0 punches, read PASS)
                out['refused'] += 1; release({'h': g}); time.sleep(0.5); steady_front(r.a)
        finally:
            tend['stop'] = True; release({'h': g})
        secs = time.time() - t0
        r.a.lua(S.STOP % (npc, int(time.time()) % 100000)); r.a.lua('pcall(System.ExecuteCommand, "wh_ai_PauseNPC %s")' % npc); r.a.stop_keep()
        time.sleep(2.0)
        nl = r.a.lines(r.a.nlog, m['n'])
        out['secs'] = round(secs, 1); out['counts'] = fist_counts(nl, secs)
        out['clinch_lines_used'] = CLINCH_RE.pattern; out['swing_lines_used'] = SWING_RE.pattern
        out['clinch_sample'] = [l.strip()[-160:] for l in nl if CLINCH_RE.search(l)][:4]
        rig.say('  w232 fist vs NPC:', out['counts'], 'punches sent', out['punches_sent'], 'refused', out['refused'])
        if out['punches_sent'] < 20: return False, 'too few punches sent to measure (%d)' % out['punches_sent'], out
        return True, 'measured', out
    return fn


# ---------------------------------------------------------------- w232clinch

CLINCH_N = int(os.environ.get('KCDMP_RIG_W232_CLINCH_N', '12'))
CLINCH_GAP = float(os.environ.get('KCDMP_RIG_W232_CLINCH_GAP', '0.55'))
REFUSE_TRIES = int(os.environ.get('KCDMP_RIG_W232_REFUSE_TRIES', '3'))
ALONE_MAX_S = 12.0


def refuse_session():
    """True when this run's games were started with the build's forced-refusal switch (KCDMP_RIG_GAME_ENV / KCDMP_RIG_TEST_ENV carry
    KCDMP_TEST_W232_CLINCH_REFUSE=1 at game start: the rig cannot set it in a running game). Then the scene measures the refusal's recovery."""
    return os.environ.get('KCDMP_RIG_W232_REFUSE') == '1' or any('KCDMP_TEST_W232_CLINCH_REFUSE=1' in os.environ.get(k, '') for k in ('KCDMP_RIG_GAME_ENV', 'KCDMP_RIG_TEST_ENV'))


def sample_positions(r):
    """each game's own player and the partner's figure there; two threads (one game each)"""
    S = _S(); res = {}
    def one(side, c):
        f = D.fig_of(c)
        res[side] = {'own': c.pos(), 'figure': S.pos_of(c, f[0]) if f else None, 'fig_dist': f[1] if f else None}
    th = [threading.Thread(target=one, args=(s, c)) for s, c in (('host', r.a), ('joiner', r.b))]
    for t in th: t.start()
    for t in th: t.join(timeout=20)
    h, j = res.get('host', {}), res.get('joiner', {})
    res['cross_gap_m'] = {'host_own_vs_his_figure_on_joiner': dist2(h.get('own'), j.get('figure')), 'joiner_own_vs_his_figure_on_host': dist2(j.get('own'), h.get('figure')),
                          'own_apart_host': dist2(h.get('own'), h.get('figure')), 'own_apart_joiner': dist2(j.get('own'), j.get('figure'))}
    return res


CLINCH_STRIKES = int(os.environ.get('KCDMP_RIG_W232_CLINCH_STRIKES', '9'))   # rounds per side that end in the grabber's clinch strike (p1e: ~1 in 3 rounds gets no clinch)
CLINCH_IDLE = int(os.environ.get('KCDMP_RIG_W232_CLINCH_IDLE', '3'))         # rounds per side left alone (the 4 s end; 6 of 6 over both)
CLINCH_NEAR_M = 0.5                                                          # item 4: each figure within 0.5 m of where the other game has him


def clinch_round(r, gs, who, refuse=False, strike=False):
    """the grabber <who> clicks at CLINCH_GAP until a clinch shows; positions sampled twice; then either (strike) the grabber's clinch
    strike -- the loser's half must play on the loser's figure on the grabber's screen (W232-CLINCH half=played) -- or no keys: how long
    until both leave it"""
    gi, S = _gi(), _S()
    att, dfn = (r.a, r.b) if who == 'host' else (r.b, r.a)
    for c in (r.a, r.b): c.lua(D.SET_ME % (100.0, 100.0))
    D.face_pair(att, dfn, CLINCH_GAP)
    ma, mb = r.a.mark(), r.b.mark()
    cs = {'host': r.a, 'joiner': r.b}
    w = Watch(cs, {'enter': CLINCH_RE, 'leave': CLINCH_OUT_RE, 'refused': REFUSE_RE, 'recover': RECOVER_RE})
    row = {'grabber': who, 'clicks': 0}
    if not S.put_front(att): row['err'] = 'not in front'; return row
    if refuse:
        # p1e-rf: the host's own engine re-starts a clinch 5 s after each end; the joiner's clicks then were clinch strikes, not a grab
        # (nothing refused). p1f-rf: the window's front switch after the end took 5 s and the next clinch came first. The window is
        # in front already; the grab is clicked the moment a clinch has ended.
        w0 = Watch(cs, {'enter': CLINCH_RE, 'leave': CLINCH_OUT_RE})
        if in_clinch(tail6(r.a, 0)) or in_clinch(tail6(r.b, 0)):
            w0.until(9.0, lambda x: x.first('host', 'leave') or x.first('joiner', 'leave'))
        w = Watch(cs, {'enter': CLINCH_RE, 'leave': CLINCH_OUT_RE, 'refused': REFUSE_RE, 'recover': RECOVER_RE})
    t_first = None
    try:
        if refuse:
            for _ in range(8):
                gs[who].click('left', 90); row['clicks'] += 1
                if t_first is None: t_first = time.time()
                if w.until(0.9, lambda x: x.first('host', 'enter') or x.first('joiner', 'enter')): break
        else:
            # p1f-cl: more grab clicks inside a clinch already on (the host's engine starts one 5 s after each end) are clinch strikes --
            # one grab click, then the clinch is waited for (the grab's or the engine's own)
            gs[who].click('left', 90); row['clicks'] += 1; t_first = time.time()
            w.until(7.0, lambda x: x.first('host', 'enter') or x.first('joiner', 'enter'))
    except gi.NotFocused:
        row['err'] = 'not focused'; release(gs)
    release(gs)                                                  # no keys from here: the clinch is left alone
    # p1d-cl: the second game's line comes 0.1-0.25 s after the first's; one poll read "shown on one screen" for clinches both had
    if w.first('host', 'enter') or w.first('joiner', 'enter'): w.until(2.0, lambda x: x.first('host', 'enter') and x.first('joiner', 'enter'))
    w.poll()
    ent = {s: w.first(s, 'enter') for s in cs}
    t_enter = min([e[0] for e in ent.values() if e] or [None]) if any(ent.values()) else None
    row['enter_s'] = {s: (round(ent[s][0] - t_first, 2) if ent[s] and t_first else None) for s in cs}   # seconds after the first click
    if t_enter and strike:
        # p1e-cl: two samples + 0.6 s put the strike after the 4 s idle end (5 of 10 rounds no strike at all): one sample, then the strike
        # p1h-cl: the sample's three asks a game took 4-8 s under the joiner's console lag, and the strike came after the 4 s idle end
        # in 8 of 15 rounds. The sample runs beside it now: started at the enter, the strike 0.8 s in.
        smp = []
        th = threading.Thread(target=lambda: smp.append(sample_positions(r)), daemon=True); th.start()
        row['strike'] = True
        try:
            time.sleep(max(0.0, 0.8 - (time.time() - t_enter)))
            if D.fast_front(att): gs[who].click('left', 90); row['strike_sent'] = True; row['strike_after_enter_s'] = round(time.time() - t_enter, 2)
            else: row['strike_err'] = 'the grabber\'s window not in front'
        except gi.NotFocused:
            row['strike_err'] = 'not focused'
        release(gs)
        th.join(timeout=25); row['positions'] = smp[:1]
        if row.get('strike_sent'):
            import scen217
            time.sleep(0.35); row['frame_winner'] = scen217.shot(r, att, 'w232clinch-%s-strike-%d' % (who, int(time.time()) % 100000))
        w.until(6.0, lambda x: x.first('host', 'leave', t_enter) and x.first('joiner', 'leave', t_enter))
        row['left_after_strike_s'] = {s: (round(w.first(s, 'leave', t_enter)[0] - t_enter, 2) if w.first(s, 'leave', t_enter) else None) for s in cs}
    elif t_enter:
        row['positions'] = [sample_positions(r)]
        time.sleep(1.5); row['positions'].append(sample_positions(r))
        w.until(ALONE_MAX_S, lambda x: x.first('host', 'leave', t_enter) and x.first('joiner', 'leave', t_enter))
        row['alone_s'] = {s: (round(w.first(s, 'leave', t_enter)[0] - t_enter, 2) if w.first(s, 'leave', t_enter) else None) for s in cs}
        row['alone_ms_by_game'] = {s: (int(CLINCH_OUT_RE.search(w.first(s, 'leave', t_enter)[1]).group(1)) if w.first(s, 'leave', t_enter) else None) for s in cs}
    else:
        w.until(3.0, lambda x: False)
    for s, c, m in (('host', r.a, ma), ('joiner', r.b, mb)):
        ls = c.lines(c.nlog, m['n']) + c.lines(c.alog, m['a'])
        row['w232_' + s] = [l.strip()[-200:] for l in ls if W232CLINCH_RE.search(l)][:6]
        row['half_played_' + s] = played_half(ls)
    if row.get('positions'):
        g = [p.get('cross_gap_m', {}) for p in row['positions']]
        cross = [v for x in g for k, v in x.items() if k.startswith('host_own') or k.startswith('joiner_own') if v is not None]
        row['cross_gap_max_m'] = round(max(cross), 2) if cross else None
        row['near_ok'] = bool(cross) and max(cross) <= CLINCH_NEAR_M
    if refuse:
        ref = [w.first(s, 'refused') for s in cs]; ref = [x for x in ref if x]
        # the agent says "refused (test)" once a session; every later joiner grab is refused the same way: timed from his first click
        if not ref and t_first and who == 'joiner': ref = [(t_first, 'forced: the first grab click of the round')]
        if not ref: row['refusal_seen'] = False
        else:
            t_ref = min(x[0] for x in ref); row['refusal_seen'] = True; row['refusal_from'] = ref[0][1][-80:]
            rec = {s: (lambda f: round(f[0] - t_ref, 2) if f else None)(w.first(s, 'recover', t_ref + 0.01)) for s in cs}
            row['recover_s'] = rec
            row['recovered_in_bar'] = all(v is not None and v <= BAR['refuse_recover_s'] for v in rec.values())
    if refuse: row['ok'] = bool(row.get('recovered_in_bar'))
    elif strike: row['ok'] = bool(row.get('near_ok')) and bool(row.get('half_played_' + who))   # the half on the winner's (grabber's) screen
    else: row['ok'] = clinch_row_ok(row)
    return row


def clinch(r):
    def fn():
        gs = games(r, 'w232clinch')
        refuse = refuse_session()
        same_gear(r)
        n = REFUSE_TRIES if refuse else CLINCH_N
        out = {'rounds': [], 'refuse_session': refuse, 'regex': {'clinch': CLINCH_RE.pattern, 'refuse': REFUSE_RE.pattern, 'recover': RECOVER_RE.pattern},
               'staging': 'both players\' health and stamina set to full before each round'}
        D.duel_quiet_place(r)
        # the forced refusal is the host's game refusing a JOINER's own grab (KCDMP_TEST_W232_CLINCH_REFUSE): every refusal round is his
        per = {'host': 0, 'joiner': n} if refuse else {'host': CLINCH_STRIKES + CLINCH_IDLE, 'joiner': CLINCH_STRIKES + CLINCH_IDLE}
        for who in ('host', 'joiner'):
            row, marks = open_duel(r, 'clinch-' + who, 'fist', who, attacker=who)
            if row.get('fail'): out['rounds'].append({'grabber': who, 'err': row['fail']}); continue
            for k in range(per[who]):
                rd = clinch_round(r, gs, who, refuse, strike=(not refuse and k < CLINCH_STRIKES))
                out['rounds'].append(rd)
                rig.say('  w232 clinch', who, k, 'enter_s', rd.get('enter_s'), 'alone_s', rd.get('alone_s'), 'half', rd.get('half_played_host'), rd.get('half_played_joiner'), 'ok', rd.get('ok'),
                        'refused' if refuse else '', rd.get('recover_s', ''))
            close_duel(r, row, marks, yield_by=who)
            time.sleep(6)
        rs = out['rounds']
        shown = [x for x in rs if x.get('enter_s') and all(v is not None for v in x['enter_s'].values())]
        alone = [max(x['alone_s'].values()) for x in rs if x.get('alone_s') and all(v is not None for v in x['alone_s'].values())]
        st_ = [x for x in rs if x.get('strike')]; idle_ = [x for x in rs if 'alone_s' in x]
        out['summary'] = {'rounds': len(rs), 'shown_on_both': len(shown), 'left_alone_max_s': max(alone) if alone else None, 'ended_in_bar': sum(1 for x in rs if x.get('ok')),
                          'half_played_loser': sum(1 for x in rs if x.get('half_played_host') or x.get('half_played_joiner')),
                          'half_line_missing': sum(1 for x in rs if x.get('half_played_host') is None and x.get('half_played_joiner') is None),
                          'strike_rounds': len(st_), 'strike_ok': sum(1 for x in st_ if x.get('ok')),
                          'strike_half_on_winner': sum(1 for x in st_ if x.get('half_played_' + x['grabber'])),
                          'strike_near_ok': sum(1 for x in st_ if x.get('near_ok')), 'cross_gap_max_m': max([x['cross_gap_max_m'] for x in rs if x.get('cross_gap_max_m') is not None] or [None]) if any(x.get('cross_gap_max_m') is not None for x in rs) else None,
                          'idle_rounds': len(idle_), 'idle_ok': sum(1 for x in idle_ if x.get('ok'))}
        if refuse:
            rec = [max(x['recover_s'].values()) for x in rs if x.get('recover_s') and all(v is not None for v in x['recover_s'].values())]
            out['summary'].update({'refusal_seen': sum(1 for x in rs if x.get('refusal_seen')), 'recovered_in_3s': sum(1 for x in rs if x.get('recovered_in_bar')), 'recover_worst_s': max(rec) if rec else None})
        ok = out['summary']['ended_in_bar'] == len(rs) and len(rs) >= n
        rig.say('  w232 clinch summary', out['summary'])
        return ok, 'bars met' if ok else 'bars not met', out
    return fn


# ---------------------------------------------------------------- w232pblock

PB_N = int(os.environ.get('KCDMP_RIG_W232_PB_N', '10'))
RIP_N = int(os.environ.get('KCDMP_RIG_W232_RIP_N', '5'))
PB_MAX = int(os.environ.get('KCDMP_RIG_W232_PB_MAX', '60'))                 # attempts a direction may use
PB_LEADS232 = [int(x) for x in os.environ.get('KCDMP_RIG_W232_PB_LEADS', ','.join(str(x) for x in D.PB_LEADS)).split(',') if x]
PB_GAP = float(os.environ.get('KCDMP_RIG_W232_PB_GAP', str(D.MOVES_PB_GAP)))
RIP_DELAY_MS = int(os.environ.get('KCDMP_RIG_W232_RIPOSTE_DELAY_MS', '350'))  # the riposte click, after the block press


def pb_exchange(r, gs, att_side, lead, riposte):
    """the attacker's click; the defender's block press <lead> ms after it (a 180 ms press); with riposte a click of the defender's RIP_DELAY_MS later"""
    gi, S = _gi(), _S()
    att, dfn = (r.a, r.b) if att_side == 'host' else (r.b, r.a)
    dfn_side = 'joiner' if att_side == 'host' else 'host'
    for c in (r.a, r.b): c.lua(D.SET_ME % (100.0, 100.0))
    ma, mb = att.mark(), dfn.mark()
    e = {'lead': lead, 'riposte_pressed': False}
    if not S.put_front(att): e['err'] = 'not in front'; return e
    time.sleep(0.3)
    try:
        t0 = D.tick(); gs[att_side].click('left', 90)
        if D.fast_front(dfn):
            w = lead / 1000.0 - (D.tick() - t0) / 1000.0
            if w > 0: time.sleep(w)
            tb = D.tick(); gs[dfn_side].click('right', 180); e['block_ms'] = tb - t0
            if riposte:
                time.sleep(RIP_DELAY_MS / 1000.0); gs[dfn_side].click('left', 90); e['riposte_pressed'] = True; e['riposte_ms'] = D.tick() - t0
        else: e['err'] = 'the defender\'s window did not come to the front'
    except gi.NotFocused:
        e['err'] = 'not focused'; release(gs)
    time.sleep(3.4)                                                       # the verdicts' way back
    la, ld = logs_of(att, ma), logs_of(dfn, mb)
    ao = blow_stats(out_blows(parse_rows(la['a']))); do = blow_stats(out_blows(parse_rows(ld['a'])))
    e['verdicts'] = {k: v for k, v in ao.items() if v and k != 'sent'}
    e['pb'] = ao['pb']
    e['pbcue'] = count_max(ld, PBCUE_RE)
    e['riposte_lines'] = count_max(ld, RIPOSTE_RE) + count_max(la, RIPOSTE_RE)
    e['riposte_blows'] = do['sent']
    return e


def pb_direction(r, gs, att_side, want_pb, want_rip):
    """sweep until <want_pb> perfect blocks are had (the first ones clean, then the riposte tries) or PB_MAX attempts"""
    row, marks = open_duel(r, 'pb-' + att_side, 'sword', att_side, attacker=att_side)
    if row.get('fail'): return {'att': att_side, 'err': row['fail'], 'exchanges': []}
    att, dfn = (r.a, r.b) if att_side == 'host' else (r.b, r.a)
    D.face_pair(att, dfn, PB_GAP)
    rng = random.Random(SEED); hist = []; ex = []
    for c in (r.a, r.b): c.lua(D.SET_ME % (100.0, 100.0))
    while len(ex) < PB_MAX and (sum(1 for e in ex if e['pb']) < want_pb or sum(1 for e in ex if e['pb'] and e['riposte_pressed']) < want_rip):
        done_clean = sum(1 for e in ex if e['pb'] and not e['riposte_pressed'])
        rip = done_clean >= max(0, want_pb - want_rip)                    # the last want_rip pbs are the riposte tries
        lead = next_lead(hist, PB_LEADS232, rng)
        pa, pd = att.pos(), dfn.pos()
        d = dist2(pa, pd)
        if d is None or abs(d - PB_GAP) > 0.35: D.face_pair(att, dfn, PB_GAP)
        e = pb_exchange(r, gs, att_side, lead, rip)
        ex.append(e); hist.append((lead, e.get('pb', 0) > 0))
        rig.say('  w232 pb', att_side, len(ex), 'lead', lead, 'riposte' if rip else '', e.get('verdicts'), 'cue', e.get('pbcue'), 'rip lines', e.get('riposte_lines'))
        if e.get('err') == 'not focused': time.sleep(1.0)
    try: gs[att_side].release_all()
    except BaseException: pass
    close_duel(r, row, marks, yield_by=att_side)
    return {'att': att_side, 'exchanges': ex, 'summary': pb_summary(ex)}


def pblock(r):
    def fn():
        gs = games(r, 'w232pblock')
        D.duel_quiet_place(r)
        half = PB_N // 2
        res = [pb_direction(r, gs, 'host', half, RIP_N - RIP_N // 2), pb_direction(r, gs, 'joiner', PB_N - half, RIP_N // 2)]
        tot = pb_summary([e for d_ in res for e in d_['exchanges']])
        ok = tot['pb_blows'] >= PB_N and tot['pbcue_missing'] == 0 and tot['riposte_lines'] >= tot['ripostes_pressed_after_pb'] >= RIP_N
        out = {'directions': res, 'total': tot, 'staging': 'both players\' health and stamina set to full before every exchange',
               'regex': {'pbcue': PBCUE_RE.pattern, 'riposte': RIPOSTE_RE.pattern}}
        rig.say('  w232 pblock total', {k: v for k, v in tot.items() if k != 'by_lead'}, 'by_lead [tries, pb]:', tot['by_lead'])
        return ok, 'ten pb and five ripostes' if ok else 'not met (pb %d of %d, ripostes pressed after a pb %d of %d, riposte lines %d)' % (
            tot['pb_blows'], PB_N, tot['ripostes_pressed_after_pb'], RIP_N, tot['riposte_lines']), out
    return fn


def plans(r, name, args):
    import scen217
    import scenarios as S
    fns = {'w232duel': ('duels', duels), 'w232fistnpc': ('fistnpc', fistnpc), 'w232clinch': ('clinch', clinch), 'w232pblock': ('pblock', pblock)}
    if name in fns:
        label, f = fns[name]
        return [('join', S.s_join(r)), ('day', scen217.daytime(r, 10.0)), (label, f(r))]
    return None


CONTINUE_ON_FAIL = ('w232duel', 'w232fistnpc', 'w232clinch', 'w232pblock')
