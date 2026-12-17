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

    def test_tally_stops_at_the_end(self):
        # p3-d1 g03: the duel ended 10:07:31.487; the fighter's swings 1.1 and 2.4 s later were not the duel's
        ls = ['[10:07:30.775] t1 L W222-SWING by=host n=3 touched=none front=kcd2mp_1@0.6m/2deg reason=duel-figure-no-touch',
              '[10:07:31.395] t1 L W222-SWING by=host n=4 touched=none reason=duel-figure-no-touch',
              '[10:07:32.601] t1 L W222-SWING by=host n=5 touched=none my_opponent=- reason=not-hostile-here',
              '[10:07:33.932] t1 L W222-SWING by=host n=6 touched=none my_opponent=- reason=not-hostile-here']
        end = S.hms_s('10:07:31.487 m=973704 off=-+0 W226-PDUEL end id=5589181 role=host')
        t = S.swing_tally(ls, 'host', end)
        self.assertEqual((t['total'], t['not_hostile_here'], t['after_end']), (2, 0, 2))
        self.assertEqual(S.swing_tally(ls, 'host')['not_hostile_here'], 2)   # no end known: all counted, as before
        self.assertIsNone(S.hms_s('W222-SWING by=host'))


class Lock(unittest.TestCase):
    def test_down_break_counts_from_the_get_up(self):
        # p3-d1 g04 (host): knocked down 10:10:22.5, up 26.1, the lock set again 27.7 -- 1.6 s after the get-up, not 5.1 s after the loss
        L = lambda rest: S.parse_lock_line('W226-PDUEL opponent id=5 lock on ' + rest)
        ev = [(100.0, L('had=1 set=1 my_opponent=kcd2mp_1 combat_mode=1 state=2 in_hand=1 restore=0 down=0')),
              (100.6, L('had=0 set=0 my_opponent=- combat_mode=0 state=1 in_hand=1 restore=3 down=1')),
              (103.6, L('had=0 set=0 my_opponent=- combat_mode=0 state=1 in_hand=1 restore=3 down=0')),
              (104.0, L('had=0 set=1 my_opponent=kcd2mp_1 combat_mode=1 state=4 in_hand=1 restore=1 down=0'))]
        br = S.unexplained_breaks(ev, [], 'host')
        self.assertEqual([b['kind'] for b in br], ['down'])
        back = S.lock_back(br, {'host': ev})
        self.assertEqual(back[0]['back_ms'], 400)
        self.assertIn('after the get-up', back[0]['how'])
        old = [(t, dict(e, down=None)) for t, e in ev]   # a DLL before 0.67.2: no down field -> lock-lost from the loss
        b2 = S.unexplained_breaks(old, [], 'host')
        self.assertEqual(b2[0]['kind'], 'lock-lost')
        self.assertEqual(S.lock_back(b2, {'host': old})[0]['back_ms'], 3400)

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


class GameLines(unittest.TestCase):
    def test_only_lines_inside_the_duel_timed_by_the_game_clock(self):
        # p3-g1: the end of combat after the duel was a 'break never back', and clockless lines took the poll time
        k = ['[KCD2-MP] W226-PDUEL run id=7 partner=0 t=100.000',
             'Player: Combat player controller requested end of combat due no weapon or no enemy.',
             '[KCD2-MP-DATA] v2 5 101.500 1 2 3 0 0 100.00 140.00',
             'Player: Combat player controller requested end of combat due no weapon or no enemy.',
             'Unlocking from opponent due to obstacles',
             '[KCD2-MP] W226-PDUEL over id=7 reason=knockout outcome=won t=130.000',
             'Player: Combat player controller requested end of combat due no weapon or no enemy.']
        b = S.game_breaks_klog(k, 7, 'joiner', 5000.0)
        self.assertEqual([x['kind'] for x in b], ['no-weapon-no-enemy', 'no-weapon-no-enemy', 'obstacles'])
        self.assertAlmostEqual(b[0]['t'], 5000.0)
        self.assertAlmostEqual(b[1]['t'], 5001.5)
        self.assertEqual(S.game_breaks_klog(k, 8, 'joiner', 5000.0), [])            # another duel's lines are not this one's
        self.assertEqual(S.game_breaks_klog(k, 7, 'joiner', None), [])              # no start line: nothing timed, nothing counted


def _re_digits_kw(q):
    import re
    return re.findall(r'\d(?:then|do|and|or|end)\b', q)


class Wall(unittest.TestCase):
    def test_parse(self):
        self.assertEqual(S.parse_wall('2400.10 2100.20 120.5 1.5708 1.83'), (2400.1, 2100.2, 1.5708, 1.83))
        self.assertIsNone(S.parse_wall('none')); self.assertIsNone(S.parse_wall(None)); self.assertIsNone(S.parse_wall('1 2'))

    def test_query_fits_the_console(self):
        import urllib.parse   # rig.console refuses past 1,900 encoded (p3-lt: the first form was 2,049)
        full = '#System.LogAlways("[%s]"); %s' % ('w233xx-1234567890', S.WALL_Q)
        self.assertLess(len(urllib.parse.quote(full, safe='')), 1800); self.assertEqual(S.WALL_Q.count('('), S.WALL_Q.count(')'))
        self.assertEqual(_re_digits_kw(S.WALL_Q), [])   # Lua reads "1then" as a bad number
        import re as _re
        self.assertEqual(len(_re.findall(r'\b(?:if|for|function)\b', S.WALL_Q)), len(_re.findall(r'\bend\b', S.WALL_Q)))


class FistLock(unittest.TestCase):
    def test_fist_breaks_shown_not_judged(self):
        sw = {'weapon': 'sword', 'lock': {'breaks': [{'kind': 'late-draw', 'side': 'host', 't': 1.0, 'back_ms': 0}] * 5}}
        fi = {'weapon': 'fist', 'lock': {'breaks': [{'kind': 'down', 'side': 'host', 't': 2.0, 'back_ms': 4375}]}}
        v = S.bars233([sw, fi], 2)
        self.assertTrue(v['bars']['lock_back_1s']); self.assertEqual(v['fist_lock_kinds']['down']['breaks'], 1)
        self.assertIn('not judged', S.bars_text(v))


class FistRate(unittest.TestCase):
    def test_the_driven_side_counts(self):
        a = {'weapon': 'fist', 'fist_counts': {'swings': 0, 'clinches': 0, 'ran_s': 30.0}, 'fighters': {'host': {'clicks': 0}, 'joiner': {'clicks': 9}},
             'swings': {'host': {'total': 0, 'after_end': 0}, 'joiner': {'total': 5, 'after_end': 1}}}   # total already leaves out the one after the end
        b = {'weapon': 'fist', 'fist_counts': {'swings': 4, 'clinches': 0, 'ran_s': 30.0}, 'fighters': {'host': {'clicks': 8}, 'joiner': {'clicks': 0}},
             'swings': {'host': {'total': 4, 'after_end': 0}, 'joiner': {'total': 0}}}
        self.assertEqual(S.fist_rates([a, b])['swings'], 9.0)   # (5 + 4) swings in one minute


class Restore(unittest.TestCase):
    def test_a_restore_with_the_target_still_set_is_back(self):
        on = lambda had, rs: {'kind': 'on', 'my_opponent': 'kcd2mp_0', 'had': had, 'set': 1, 'restore': rs, 'refused': False}
        ev = {'joiner': [(100.0, on(1, 1)), (110.07, on(1, 1)), (110.6, on(1, 0))]}
        b = S.lock_back([{'kind': 'obstacles', 'side': 'joiner', 't': 110.0}], ev)[0]
        self.assertEqual(b['back_ms'], 70)
        ev2 = {'joiner': [(100.0, on(1, 1)), (110.6, on(1, 0))]}   # the twin: no restore after the break
        self.assertIsNone(S.lock_back([{'kind': 'obstacles', 'side': 'joiner', 't': 110.0}], ev2)[0]['back_ms'])

    def test_the_restore_field_is_read(self):
        e = S.parse_lock_line('W226-PDUEL opponent id=5 lock on had=1 set=1 my_opponent=kcd2mp_0 combat_mode=1 in_hand=1 restore=1 down=0')
        self.assertEqual(e['restore'], 1)


class Armed(unittest.TestCase):
    def test_a_sword_duel_with_bare_hands_fails_the_bar(self):
        end = {'host': {'reason': 'knockout', 'loser': '0'}, 'joiner': {'reason': 'knockout', 'loser': '0'}}
        a = {'weapon': 'sword', 'end': end, 'hands': {'host': 'hand=Sword kept=x', 'joiner': 'hand=Sword kept=y'}}
        b = {'weapon': 'sword', 'end': end, 'hands': {'host': 'hand=- kept=x', 'joiner': 'hand=Sword kept=y'}}
        self.assertTrue(S.bars233([a], 1)['bars']['sword_duels_both_armed'])
        v = S.bars233([a, b], 2)
        self.assertFalse(v['bars']['sword_duels_both_armed']); self.assertEqual((v['sword_duels'], v['sword_both_armed']), (2, 1))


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
