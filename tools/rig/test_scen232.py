# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-232: offline checks of scen232's pure functions (python tools/rig/test_scen232.py; one RESULT line, exit 0/1). No game needed."""
import os, random, sys, tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import scen232 as X

passed = failed = 0


def check(cond, what):
    global passed, failed
    if cond: passed += 1
    else: failed += 1; print('FAIL', what)


def L(text, ms): return '12:00:00.000 W226-PDUEL %s t_ms=%d' % (text, ms)


def side(out_blows, in_blows, end, extra_n=(), extra_a=()):
    """a game's lines. out_blows: [(n, sent_ms, verdict, hp, wait_ms)]; in_blows: [(n, verdict, hp)]"""
    a = []
    for n, sent, v, hp, w in out_blows:
        a.append(L('blow n=%d dir=out claim=20.0/5.0 unarmed=0 missile=0 -- sent, the partner\'s game judges it' % n, sent))
        if v == '?': a.append(L('blow n=%d dir=out verdict=? -- no verdict came back in 5 s' % n, sent + 5000))
        else: a.append(L('blow n=%d dir=out verdict=%s hp=%s st=1.0 how=engine claim=20.0/5.0 wait_ms=%d' % (n, v, hp, w), sent + w))
    for n, v, hp in in_blows:
        a.append(L('blow n=%d dir=in verdict=%s hp=%s st=1.0 how=engine claim=20.0/5.0 judge_ms=40' % (n, v, hp), 1000 + n))
    if end: a.append(L('end id=7 role=host partner=2 reason=%s loser=%s outcome=ok ran_ms=%d blows_out=3 blows_in=2 open=0 native="x"' % (end + (99000,)), 99000))
    return {'a': a + list(extra_a), 'n': list(extra_n), 'k': []}


# --- parse
rows = X.parse_rows(side([(1, 100, 'hit', '12.5', 150)], [(1, 'blocked', '0.0')], ('knockout', '2'))['a'])
check(len(rows) == 4, 'four duel rows parsed: %d' % len(rows))
check(X.parse_rows(['nothing here', 'W226-PDUEL no t_ms']) == [], 'twin: lines without a duel stamp are not rows')
e = X.end_of(rows)
check(e == {'reason': 'knockout', 'loser': '2', 'outcome': 'ok', 'ran_ms': 99000}, 'end line parsed: %s' % e)
check(X.end_of([]) is None, 'twin: no end line = None')
check(X.same_loser(e, dict(e)) and not X.same_loser(e, dict(e, loser='1')) and not X.same_loser(e, dict(e, reason='yield')) and not X.same_loser(e, None),
      'same loser needs the same reason and loser')
check(not X.same_loser(dict(e, loser='none'), dict(e, loser='none')) and X.same_loser(dict(e, loser='none'), dict(e, loser='none'), allow_none=True), 'a loser of none counts only when allowed')

# --- blows
ob = X.out_blows(rows)
check(ob[1]['verdict'] == 'hit' and ob[1]['hp'] == 12.5 and ob[1]['wait_ms'] == 150 and ob[1]['sent_ms'] == 100 and ob[1]['verdict_ms'] == 250, 'out blow: %s' % ob)
check(X.latencies(ob) == ([150], [150]), 'latencies from the verdict line and from the two stamps')
ib = X.in_blows(rows)
check(ib[1]['verdict'] == 'blocked' and ib[1]['judge_ms'] == 40, 'in blow parsed')
st = X.blow_stats(X.out_blows(X.parse_rows(side([(1, 0, 'hit', '10.0', 100), (2, 0, 'hit', '0.0', 100), (3, 0, 'missed', '0.0', 100), (4, 0, 'blocked', '0.0', 100),
                                               (5, 0, 'pb', '0.0', 100), (6, 0, '?', 0, 0)], [], None)['a'])))
check(st == {'sent': 6, 'hit_hp': 1, 'hit_zero': 1, 'missed': 1, 'blocked': 1, 'pb': 1, 'lost': 1, 'other': 0}, 'blow stats by class: %s' % st)
check(abs(X.health_rate(st) - 1 / 3.0) < 1e-9, 'health rate = hit_hp / (hit_hp + hit_zero + missed)')
check(abs(X.missed_rate(st) - 1 / 5.0) < 1e-9, 'missed rate = missed / all touching with a verdict (lost excluded)')
check(X.health_rate({}) is None and X.missed_rate({}) is None, 'twin: no blows = no rate')
check(X.median_worst([100, 300, 200]) == (200, 300) and X.median_worst([]) == (None, None), 'median and worst')

# --- measure over both games
good_h = side([(i, 1000 * i, 'hit', '8.0', 120 + i) for i in range(1, 7)], [(i, 'hit', '8.0') for i in range(1, 7)], ('knockout', '2'),
              extra_n=['W224-STATE the-local-player in a clinch: master=1 guard_type=3 opponent=kcd2mp_0', 'W224-STATE the-local-player out of the clinch after 1500 ms: scope0=a'],
              extra_a=['W232-SHOWN n=1', 'W232-SHOWN n=2', 'W232-CORRECT n=2'])
good_j = side([(i, 1000 * i, 'hit', '8.0', 150) for i in range(1, 7)], [(i, 'hit', '8.0') for i in range(1, 7)], ('knockout', '2'))
m = X.measure(good_h, good_j)
m['mode'] = 'knockout'; m['label'] = 'f00'
check(m['same_loser'] and m['judged_in'] == {'host': 6, 'joiner': 6}, 'measure: same loser, 12 judged in')
check(m['blows_per_min'] == 12 * 60000 / 99000.0 or abs(m['blows_per_min'] - 7.3) < 0.1, 'blows a minute from the judged lines over ran_ms: %s' % m['blows_per_min'])
check(m['out_total']['hit_hp'] == 12 and len(m['wait_ms']) == 12 and m['shown'] == 2 and m['corrected'] == 1, 'pooled out stats, latencies, shown/corrected')
check(m['clinches'] == {'host': 1, 'joiner': 0}, 'clinch entries counted in the native log only once per entry: %s' % m['clinches'])
check(X.count_max({'a': ['W232-SHOWN'], 'k': ['W232-SHOWN', 'W232-SHOWN']}, X.SHOWN_RE) == 2, 'the same line in two logs is not added up (the larger count)')
check(X.in_clinch(good_h['n'][:1]) and not X.in_clinch(good_h['n']) and not X.in_clinch([]), 'in_clinch follows the last state line')

# --- bars: a passing set and a twin for each bar
def rowset(**kw):
    hl = side([(i, 1000 * i, 'hit', '8.0', 200) for i in range(1, 40)], [(i, 'hit', '8.0') for i in range(1, 40)], ('knockout', '2'), extra_a=['W232-SHOWN'] * 40)
    jl = side([(i, 1000 * i, 'hit', '8.0', 200) for i in range(1, 40)], [(i, 'hit', '8.0') for i in range(1, 40)], ('knockout', '2'))
    x = X.measure(hl, jl); x.update(mode='knockout', label='d', weapon='sword', challenger='host'); x.update(kw)
    return x
v = X.bars([rowset(), rowset()])
check(v['pass'] and not v['failed'] and v['wait_n'] == 156 and v['wait_worst_ms'] == 200 and v['bars']['verdict_latency'], 'a good set passes: %s' % {k: v[k] for k in ('pass', 'bars', 'wait_n')})
check(v['bars']['corrected_first_showing'] is True and v['corrected_rate'] == 0.0, 'no corrected showings: 0 %')
x = rowset(); x['end']['joiner']['loser'] = '1'; x['same_loser'] = X.same_loser(x['end']['host'], x['end']['joiner'])
check(not X.bars([x])['pass'] and X.bars([x])['bars']['same_loser_all'] is False, 'twin: a duel with different losers fails')
slow = rowset(); slow['wait_ms'] = [200] * 100 + [600]
check(X.bars([slow])['bars']['verdict_latency'] is False, 'twin: worst 600 ms fails the latency bar')
slow2 = rowset(); slow2['wait_ms'] = [400] * 70
check(X.bars([slow2])['bars']['verdict_latency'] is False, 'twin: median 400 ms fails')
few = rowset(); few['wait_ms'] = [100] * 10
check(X.bars([few])['bars']['verdict_latency'] is False, 'fewer than 60 blows cannot meet the latency bar')
bad = rowset(); bad['out_total'] = dict(bad['out_total'], hit_hp=5, hit_zero=20)
check(X.bars([bad])['bars']['health_rate'] is False, 'twin: blows that took no health fail the 90 % bar')
mis = rowset(); mis['out_total'] = dict(mis['out_total'], missed=30)
check(X.bars([mis])['bars']['missed_rate'] is False, 'twin: 30 misses of ~100 fail the 5 % bar')
lowrate = rowset(blows_per_min=9.0)
check(X.bars([lowrate])['bars']['blows_per_min'] is False, 'twin: 9 blows a minute fails')
cor = rowset(shown=40, corrected=4)
check(X.bars([cor])['bars']['corrected_first_showing'] is False, 'twin: 10 % corrected fails')
noshown = rowset(shown=0, corrected=0)
vv = X.bars([noshown])
check(vv['bars']['corrected_first_showing'] is None and 'corrected_first_showing' in vv['missing'] and vv['pass'], 'no W232-SHOWN lines: the bar is missing, not failed')
check(not X.bars([dict(rowset(), fail='no end in 150 s')])['pass'] and not X.bars([])['pass'], 'twin: a failed duel / no duel is no pass')
y = rowset(mode='yield', blows_per_min=2.0)
check(X.bars([rowset(), y])['bars']['blows_per_min'] is True, 'a yield duel is not held to the blow rate')
check('FAILED' in X.table([{'label': 'f1', 'weapon': 'sword', 'challenger': 'host', 'mode': 'knockout', 'fail': 'no challenge reached the partner'}]), 'table shows a failed duel')
check('f00' in X.table([m]) and 'PASS' in X.bars_text(v), 'table and bars text render')

# --- control and clinch helpers
nl = ['W222-SWING by=host n=1 touched=npc npc=x engaged=1 verdict=hit reason=y', 'W222-SWING by=host n=2 touched=none reason=nothing-in-front',
      'W222-SWING by=joiner n=3 touched=copy', 'W224-STATE the-local-player in a clinch: master=1 guard_type=3 opponent=n', 'WO176-HOSTHIT victim=0x1 outcome=hit']
c = X.fist_counts(nl, 30.0)
check(c['swings'] == 2 and c['landed'] == 1 and c['clinches'] == 1 and c['hosthit_rows'] == 1 and c['per_min']['swings'] == 4.0, 'fist counts: %s' % c)
check(X.fist_counts([], 0)['swings'] == 0, 'twin: nothing thrown')
check(X.kv('a=1 b="x y" c=3') == {'a': '1', 'b': 'x y', 'c': '3'}, 'kv parser')
check(X.played_half(['W232-CLINCH side=joiner half=played']) is True and X.played_half(['W232-CLINCH side=joiner half=skipped']) is False
      and X.played_half(['W232-CLINCH played=1']) is True and X.played_half(['nothing']) is None, 'loser half played: true / false / no line')
ok_row = {'enter_s': {'host': 0.4, 'joiner': 0.9}, 'alone_s': {'host': 2.1, 'joiner': 3.0}}
check(X.clinch_row_ok(ok_row) and not X.clinch_row_ok({'enter_s': {'host': 0.4, 'joiner': 0.9}, 'alone_s': {'host': 2.1, 'joiner': 6.5}})
      and not X.clinch_row_ok({'enter_s': {'host': 0.4, 'joiner': None}, 'alone_s': {'host': 2.1, 'joiner': 3.0}}), 'clinch round: within 5 s on both; twins fail')
check(abs(X.dist2((0, 0), (3, 4)) - 5.0) < 1e-9 and X.dist2(None, (1, 1)) is None, 'dist2')

# --- sweep and summary
leads = [500, 700, 900]
rng = random.Random(1)
check(X.next_lead([], leads, rng) == 500 and X.next_lead([(500, False)], leads, rng) == 700, 'sweep: every lead once first')
h = [(500, False), (700, True), (900, False)]
nxt = [X.next_lead(h, leads, rng) for _ in range(20)]
check(all(640 <= n <= 760 for n in nxt), 'sweep: then the lead that gave a pb, jittered: %s' % sorted(set(nxt))[:3])
check(all(300 < X.next_lead([(500, False), (700, False), (900, False)], leads, rng) < 1100 for _ in range(10)), 'sweep: with no pb it keeps trying all')
ex = [{'lead': 700, 'pb': 1, 'pbcue': 1, 'riposte_pressed': False}, {'lead': 700, 'pb': 1, 'pbcue': 0, 'riposte_pressed': True, 'riposte_lines': 1, 'riposte_blows': 1},
      {'lead': 500, 'pb': 0, 'pbcue': 0, 'riposte_pressed': True}]
s = X.pb_summary(ex)
check(s['pb_blows'] == 2 and s['pbcue_missing'] == 1 and s['ripostes_pressed_after_pb'] == 1 and s['riposte_lines'] == 1 and s['by_lead']['700'] == [2, 2] and s['by_lead']['500'] == [1, 0],
      'pb summary: %s' % s)

# --- log reading and watching
with tempfile.TemporaryDirectory() as d:
    p = os.path.join(d, 'n.log')
    open(p, 'wb').write(b'one\ntwo\nthr')
    ls, off = X.read_new(p, 0)
    check(ls == ['one', 'two'] and off == 8, 'read_new leaves a half-written line: %s %d' % (ls, off))
    open(p, 'ab').write(b'ee\n')
    ls, off = X.read_new(p, off)
    check(ls == ['three'], 'the rest comes on the next read')
    check(X.read_new(os.path.join(d, 'none.log'), 0) == ([], 0), 'a missing log reads as empty')

    class C:                         # stands in for a copy: only size() and the log path
        nlog = p
        @staticmethod
        def size(q): return os.path.getsize(q) if os.path.exists(q) else 0
    w = X.Watch({'host': C}, {'enter': X.CLINCH_RE, 'leave': X.CLINCH_OUT_RE})
    open(p, 'ab').write(b'W224-STATE the-local-player in a clinch: master=1 guard_type=3 opponent=a\nW224-STATE the-local-player out of the clinch after 900 ms: scope0=a\n')
    w.poll()
    t_in = w.first('host', 'enter'); t_out = w.first('host', 'leave', t_in[0])
    check(t_in and t_out and '900 ms' in t_out[1] and w.first('joiner', 'enter') is None, 'watch: enter then leave seen on the right side')

# --- WO-232: the first showing (W232-SHOWN) is the latency bar's number when the build has it
sa = [L('W232-SHOWN blow n=1 verdict=hit ms=120 -- x', 500), L('W232-SHOWN blow n=2 verdict=blocked ms=260 -- x', 900), L('blow n=2 dir=out verdict=hit hp=3 wait_ms=850', 950)]
check(X.shown_ms(sa) == [120, 260], 'shown_ms reads the W232-SHOWN lines: %s' % X.shown_ms(sa))
check(X.shown_ms([L('blow n=2 dir=out verdict=hit hp=3 wait_ms=850', 950)]) == [], 'twin: no W232-SHOWN line, no first showing')

# --- WO-232: a log line's own clock is the event's time, not the poll's (p1d-cl read a 4.1 s clinch end as 18.6 s)
import time as _t
_now = _t.time(); _l = _t.strftime('[%H:%M:%S', _t.localtime(_now - 5)) + '.000] t0 W224-STATE x out of the clinch after 4100 ms'
check(4.0 <= _now - X.line_time(_l, _now) <= 6.0, 'line_time reads a native line\'s clock')
check(X.line_time('W224-STATE no clock', _now) == _now, 'line_time: no clock, the poll time')
check(abs(X.line_time(_t.strftime('%H:%M:%S', _t.localtime(_now - 2)) + '.500 m=1 x', _now) - (_now - 1.5)) < 1.01, 'line_time reads an agent line\'s clock')

print('RESULT passed=%d failed=%d' % (passed, failed))
sys.exit(1 if failed else 0)
