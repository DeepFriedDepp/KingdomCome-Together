# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-233: offline checks of scen233's pure functions (python3 -I -m unittest tools/rig/test_scen233.py). No game needed."""
import os, sys, unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import scen233 as S


def lock_line(on='on', opp='kcd2mp_1', had=0, st=1, after=False):
    return '12:00:00.000 W226-PDUEL opponent id=7 %slock %s had=%d set=%d my_opponent=%s combat_mode=1 state=3 answer=0 fig_target=1 t_ms=5' % (
        '3 s after the end: ' if after else '', on, had, st, opp)


class Plan(unittest.TestCase):
    def test_counts(self):
        p = S.build_plan(20)
        self.assertEqual(len(p), 20)
        self.assertEqual(sum(1 for x in p if x['weapon'] == 'sword'), 10)
        self.assertEqual(sum(1 for x in p if x['weapon'] == 'fist'), 10)
        self.assertEqual(sum(1 for x in p if x['late']), 5)               # half of the sword duels
        self.assertTrue(all(x['weapon'] == 'sword' for x in p if x['late']))
        self.assertEqual(sum(1 for x in p if x['wall']), 5)               # a quarter
        self.assertEqual({x['late_first'] for x in p if x['late']}, {'host', 'joiner'})   # the draw order alternates
        self.assertTrue(any(x['wall'] and x['weapon'] == 'sword' for x in p) and any(x['wall'] and x['weapon'] == 'fist' for x in p))


class Swings(unittest.TestCase):
    def test_parse(self):
        s = S.parse_swing('[12:00:00.000] W222-SWING by=host n=3 touched=none front=kcd2mp_1@0.9m/4deg engaged=0 combat=0 held=0 speed=0.0 my_opponent=- reason=not-hostile-here')
        self.assertEqual((s['by'], s['n'], s['reason'], s['touched']), ('host', 3, 'not-hostile-here', 'none'))
        s = S.parse_swing('W222-SWING by=joiner n=4 touched=copy npc=kcd2mp_0 engaged=1 verdict=hit reason=touched')
        self.assertEqual((s['by'], s['reason']), ('joiner', 'touched'))
        self.assertIsNone(S.parse_swing('W222-BLOW by=host npc=x'))

    def test_tally(self):
        ls = ['W222-SWING by=host n=1 touched=none reason=not-hostile-here', 'W222-SWING by=host n=2 touched=copy npc=a engaged=1 verdict=hit reason=touched',
              'W222-SWING by=joiner n=1 touched=none reason=out-of-reach', 'nothing']
        t = S.swing_tally(ls, 'host')
        self.assertEqual((t['total'], t['not_hostile_here']), (2, 1))
        self.assertEqual(S.swing_tally(ls, 'joiner')['by_reason'], {'out-of-reach': 1})


class Lock(unittest.TestCase):
    def test_parse(self):
        e = S.parse_lock_line(lock_line())
        self.assertTrue(S.is_locked(e)); self.assertEqual((e['had'], e['set']), (0, 1))
        self.assertFalse(S.is_locked(S.parse_lock_line(lock_line(opp='-'))))
        self.assertTrue(S.parse_lock_line(lock_line(after=True))['after_end'])
        r = S.parse_lock_line('W226-PDUEL opponent id=7 lock refused=no-figure t_ms=1')
        self.assertTrue(r['refused']); self.assertFalse(S.is_locked(r))
        self.assertIsNone(S.parse_lock_line('W226-PDUEL opponent id=7 failed: X: y'))

    def test_events_cut(self):
        ev = S.lock_events([(10.0, lock_line()), (11.0, lock_line(after=True)), (99.0, lock_line())], end_t=20.0)
        self.assertEqual(len(ev), 1)

    def test_back_by_agent_line(self):
        ev = {'host': S.lock_events([(10.0, lock_line()), (12.0, lock_line(opp='-', had=0, st=0)), (12.6, lock_line())])}
        out = S.lock_back([{'kind': 'no-weapon-no-enemy', 'side': 'host', 't': 12.1}], ev)
        self.assertEqual(out[0]['back_ms'], 500); self.assertEqual(out[0]['how'], 'lock set again (agent line)')

    def test_never_back(self):
        ev = {'joiner': S.lock_events([(10.0, lock_line())])}
        self.assertIsNone(S.lock_back([{'kind': 'obstacles', 'side': 'joiner', 't': 12.0}], ev)[0]['back_ms'])

    def test_late_draw_held(self):
        ev = {'host': S.lock_events([(10.0, lock_line())])}
        o = S.lock_back([{'kind': 'late-draw', 'side': 'host', 't': 12.0}], ev)[0]
        self.assertEqual((o['back_ms'], o['how']), (0, 'held (never lost)'))
        # a game break right after the draw: not 'held'
        bs = [{'kind': 'late-draw', 'side': 'host', 't': 12.0}, {'kind': 'no-weapon-no-enemy', 'side': 'host', 't': 12.5}]
        self.assertIsNone(S.lock_back(bs, ev)[0]['back_ms'])

    def test_w233_line_wins(self):
        ev = {'host': S.lock_events([(10.0, lock_line())])}
        o = S.lock_back([{'kind': 'late-draw', 'side': 'host', 't': 12.0}], ev, {'host': [(12.5, 340, 'late-draw')]})[0]
        self.assertEqual((o['back_ms'], o['how']), (340, 'W233-LOCK line'))
        self.assertEqual(S.W233LOCK_RE.search('W233-LOCK back after_ms=340 break=late-draw').groups(), ('340', 'late-draw'))

    def test_unexplained(self):
        ev = S.lock_events([(10.0, lock_line()), (15.0, lock_line(opp='-', st=0))])
        self.assertEqual(len(S.unexplained_breaks(ev, [], 'host')), 1)
        self.assertEqual(S.unexplained_breaks(ev, [{'kind': 'obstacles', 'side': 'host', 't': 14.0}], 'host'), [])

    def test_game_lines(self):
        self.assertTrue(S.NO_WEAPON_RE.search('Combat ended: no weapon or no enemy'))
        self.assertTrue(S.OBSTACLE_RE.search('Unlocking from opponent due to obstacles'))


class State(unittest.TestCase):
    OK = '[W233S] mode=false danger=false drawn=true fig=kcd2mp_1 fig_mode=false fig_danger=false fig_drawn=true fig_m=1.5'

    def test_ok(self):
        st = S.parse_fight_state(self.OK.split('] ', 1)[1])
        self.assertEqual(S.state_ease(st), (False, True, True))
        self.assertTrue(S.ease_ok({'host': st, 'joiner': st}))

    def test_fight_and_unread(self):
        txt = 'mode=true danger=false drawn=true fig=kcd2mp_1 fig_mode=false fig_danger=false fig_drawn=true fig_m=1.5'
        self.assertFalse(S.ease_ok({'host': S.parse_fight_state(txt)}))
        txt = 'mode=false danger=false drawn=false fig=kcd2mp_1 fig_mode=true fig_danger=false fig_drawn=true fig_m=1.5'
        self.assertFalse(S.ease_ok({'host': S.parse_fight_state(txt)}))
        txt = 'mode=false danger=false drawn=false fig=none fig_mode=? fig_danger=? fig_drawn=? fig_m=-1.0'
        self.assertFalse(S.ease_ok({'host': S.parse_fight_state(txt)}))
        self.assertIsNone(S.parse_fight_state(None)); self.assertFalse(S.ease_ok({'host': None}))


def good_row(k, weapon='sword', lock_breaks=(), swings=3, nh=0):
    e = {'reason': 'knockout', 'loser': '1', 'outcome': 'ok', 'ran_ms': 60000}
    row = {'label': 'g%02d' % k, 'weapon': weapon, 'end': {'host': dict(e), 'joiner': dict(e)},
           'swings': {s: {'total': swings, 'by_reason': {}, 'not_hostile_here': nh} for s in ('host', 'joiner')},
           'lock': {'breaks': list(lock_breaks)}, 'ease': {'3s_ok': True, '60s_ok': True}}
    if weapon == 'fist': row['fist_counts'] = {'swings': 30, 'clinches': 3, 'ran_s': 60.0}
    return row


class Bars(unittest.TestCase):
    def draws(self, ms):
        return [{'kind': 'late-draw', 'side': 'host', 't': 1.0, 'back_ms': ms, 'how': 'x'} for _ in range(5)]

    def test_all_pass(self):
        rows = [good_row(i, 'sword' if i % 2 == 0 else 'fist', self.draws(0) if i == 2 else ()) for i in range(20)]
        v = S.bars233(rows, 20, {'swings': 30.0, 'clinches': 3.0})
        self.assertTrue(v['pass'], v['bars']); self.assertIn('no_apart_within_5m', v['missing'])
        self.assertEqual(v['lock_kinds']['late-draw']['back_in_1s'], 5)

    def test_not_hostile_here_fails(self):
        rows = [good_row(i) for i in range(20)]; rows[3] = good_row(3, nh=1)
        self.assertFalse(S.bars233(rows, 20)['bars']['not_hostile_here_zero'])

    def test_lock_late_or_missing(self):
        rows = [good_row(i) for i in range(20)]; rows[0] = good_row(0, lock_breaks=self.draws(1500))
        self.assertFalse(S.bars233(rows, 20)['bars']['lock_back_1s'])
        rows[0] = good_row(0, lock_breaks=self.draws(None)); self.assertFalse(S.bars233(rows, 20)['bars']['lock_back_1s'])
        rows[0] = good_row(0, lock_breaks=self.draws(800)[:4]); self.assertFalse(S.bars233(rows, 20)['bars']['lock_back_1s'])   # only 4 samples
        rows[0] = good_row(0, lock_breaks=self.draws(800)); self.assertTrue(S.bars233(rows, 20)['bars']['lock_back_1s'])

    def test_game_kind_all_must_recover(self):
        rows = [good_row(i) for i in range(20)]
        rows[0] = good_row(0, lock_breaks=self.draws(0) + [{'kind': 'obstacles', 'side': 'joiner', 't': 2.0, 'back_ms': 3000, 'how': 'x'}])
        self.assertFalse(S.bars233(rows, 20)['bars']['lock_back_1s'])

    def test_apart(self):
        rows = [good_row(i) for i in range(20)]
        rows[1]['end']['host']['reason'] = 'apart'; rows[1]['end']['joiner']['reason'] = 'apart'; rows[1]['apart_m'] = 3.2
        v = S.bars233(rows, 20); self.assertFalse(v['bars']['no_apart_within_5m'])
        rows[1]['apart_m'] = 36.0; self.assertTrue(S.bars233(rows, 20)['bars']['no_apart_within_5m'])
        rows[1]['apart_m'] = None; self.assertFalse(S.bars233(rows, 20)['bars']['no_apart_within_5m'])

    def test_ease_and_loser(self):
        rows = [good_row(i) for i in range(20)]
        rows[4]['ease']['60s_ok'] = False; self.assertFalse(S.bars233(rows, 20)['bars']['ease_3s_60s'])
        rows = [good_row(i) for i in range(20)]; rows[5]['end']['joiner']['loser'] = '0'
        self.assertFalse(S.bars233(rows, 20)['bars']['same_loser_on_both'])
        self.assertFalse(S.bars233([good_row(i) for i in range(19)], 20)['bars']['same_loser_on_both'])   # a missing duel is a miss

    def test_fist(self):
        rates = S.fist_rates([good_row(1, 'fist'), good_row(3, 'fist')])
        self.assertEqual((rates['swings'], rates['clinches']), (30.0, 3.0))
        self.assertTrue(S.fist_compare({'swings': 36.0, 'clinches': 3.0}, rates)['swings'])        # 30 vs 36: within a quarter
        self.assertFalse(S.fist_compare({'swings': 60.0, 'clinches': 3.0}, rates)['swings'])
        self.assertIsNone(S.fist_compare(None, rates)['swings']); self.assertIsNone(S.fist_compare({'swings': 0, 'clinches': 0}, rates)['clinches'])
        self.assertIsNone(S.fist_rates([good_row(0)]))

    def test_twin_inverts(self):
        rows = [good_row(i) for i in range(20)]
        S.TWIN = True
        try:
            v = S.bars233(rows, 20); self.assertTrue(v['pass']); self.assertFalse(v['run_ok'])
        finally: S.TWIN = False

    def test_text_and_table(self):
        rows = [good_row(i, 'sword' if i % 2 == 0 else 'fist') for i in range(4)]
        v = S.bars233(rows, 4, {'swings': 30.0, 'clinches': 3.0})
        self.assertIn('PASS: True', S.bars_text(v)); self.assertEqual(len(S.table(rows).splitlines()), 5)


if __name__ == '__main__':
    unittest.main()
