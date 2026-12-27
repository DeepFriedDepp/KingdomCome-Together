# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""judge.py on tiny made-up records: each check has a failing and a passing twin."""
import json, os, sys, tempfile, unittest
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import judge

DAY = 1797500000 - 1797500000 % 86400        # a midnight, UTC (the tests judge with --utc-offset 0)
START = 10 * 3600                             # both records begin at 10:00:00
SECS = 120


def hms(i):
    t = START + i
    return '%02d:%02d:%06.3f' % (t // 3600, t % 3600 // 60, t % 60)


def body(name, pos, kind='player', cm=0, op='', fn='MotionIdle'):
    return {'n': name, 'k': kind, 'p': pos, 'cm': cm, 'op': op, 'sc': [{'s': 'FullBody', 'fn': fn}]}


class Case(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)

    def pair(self, host_pos=None, join_pos=None, host_extra=None, agent=None, join_agent=None, native='', secs=SECS):
        """host_pos/join_pos: f(i) -> position; host_extra: f(i) -> more bodies in the host's record"""
        for side, pos, extra, log in (('host', host_pos, host_extra, agent), ('joiner', join_pos, None, join_agent)):
            d = os.path.join(self.tmp.name, side)
            os.makedirs(d, exist_ok=True)
            with open(os.path.join(d, 'kcdmp-anim-session.jsonl'), 'w') as f:
                for i in range(secs):
                    a = [body('Dude', pos(i) if pos else [0, 0, 0])] + (extra(i) if extra else [])
                    f.write(json.dumps({'t': (DAY + START + i) * 1000, 'a': a}) + '\n')
            lines = [(0, 'started')] + (log or []) + [(secs - 1, 'still here')]
            with open(os.path.join(d, 'agent.log'), 'w') as f:
                f.write(''.join('%s m=1 off=? %s\n' % (hms(i), s) for i, s in sorted(lines, key=lambda x: x[0])))
            with open(os.path.join(d, 'kcd.log'), 'w') as f: f.write('a game log\n')
            with open(os.path.join(d, 'kcdmp-native.log'), 'w') as f: f.write(native if side == 'joiner' else '')
        return os.path.join(self.tmp.name, 'host'), os.path.join(self.tmp.name, 'joiner')

    def judge(self, expect=(), **kw):
        h, j = self.pair(**kw)
        return judge.judge(h, j, utc_offset=0, expect=expect)

    def fails(self, check, expect=(), **kw):
        r = self.judge(expect=expect, **kw)
        self.assertEqual((r['code'], r['failed']), (1, [check]), r)

    def passes(self, expect=(), **kw):
        r = self.judge(expect=expect, **kw)
        self.assertEqual((r['code'], r['failed']), (0, []), r)

    def test_apart(self):
        talk = [(60, 'W228-LISTEN conversation 5 of partner 0 over (end): listened 30.0 s, lines in=2')]
        far = lambda i: [100, 0, 0]
        self.fails('apart', join_pos=far, join_agent=talk)
        self.passes(join_pos=far)                                             # far apart, nothing shared
        self.passes(join_pos=lambda i: [10, 0, 0], join_agent=talk)           # a talk, side by side

    def test_apart_during_a_scene(self):
        cut = [(20, 'MP-CUTSCENE side=local state=start type=Ingame name=a_scene peers=- acted=0'),
               (50, 'MP-CUTSCENE side=local state=end type=Ingame name=a_scene peers=- acted=0')]
        self.fails('apart', join_pos=lambda i: [100, 0, 0], agent=cut)

    def test_apart_during_a_scene_that_never_ends(self):
        cut = [(20, 'MP-CUTSCENE side=local state=start type=Ingame name=a_scene peers=- acted=0')]
        self.fails('apart', join_pos=lambda i: [100, 0, 0], agent=cut)
        self.passes(agent=cut)                                                # side by side

    def test_record_cut_short(self):
        r = self.judge(join_agent=[(SECS + 300, 'still going')])
        self.assertEqual(r['code'], 2, r)
        self.passes(join_agent=[(SECS + 30, 'still going')])

    def test_aggro(self):
        def guard(swing, name='ttro_man_80'):
            return lambda i: ([body(name, [1, 0, 0], 'npc', 1, 'Dude')] if 60 <= i < 80 else []) + \
                             ([body('kcd2mp_1', [1, 1, 0], fn='CombatAttackGen')] if i == swing else [])
        self.fails('aggro', host_extra=guard(None))
        self.fails('aggro', host_extra=guard(10))                             # a swing too long before
        self.passes(host_extra=guard(45))
        self.passes(host_extra=guard(None, 'w_bandit_1'))

    def test_queue(self):
        q = lambda a, b: [(30, 'MP-W207-Q lag_ms=0 waiting=0 by= act_lag_ms=%d' % a), (31, 'MP-W207-Q lag_ms=0 waiting=0 by= act_lag_ms=%d' % b)]
        self.fails('queue', join_agent=q(3000, 2500))
        self.passes(join_agent=q(3000, 100))

    def test_queue_in_his_loading_screen(self):
        ask, ready = 'MP-JOIN joiner: join 0x01 requested from the host', 'MP-JOIN joiner: ready sent for join 0x01 (worldsaved_seq=2)'
        q = [(i, 'MP-W207-Q lag_ms=0 waiting=0 by= act_lag_ms=3000') for i in (30, 31)]
        self.passes(join_agent=[(20, ask), (33, ready)] + q)
        self.fails('queue', join_agent=[(10, ask), (25, ready)] + q)     # behind after the load
        self.fails('queue', join_agent=[(20, ask)] + q)                  # a load that never ended
        hl = (28, 'MP-HENRY joiner: the host started a load -- this game\'s progress from here on is NOT kept')
        self.passes(join_agent=[hl, (40, ask), (45, ready)] + q)         # the host loads: he is silent, nothing waits here
        self.fails('queue', join_agent=[hl] + q)                         # and the joiner never followed

    def test_moved_alone(self):
        jump = lambda i: [200, 0, 0] if i >= 60 else [0, 0, 0]
        self.fails('moved-alone', host_pos=jump)
        self.passes(host_pos=jump, join_pos=lambda i: [200, 0, 0] if i >= 64 else [0, 0, 0])

    def test_lines(self):
        bad = [(40, 'WO179-LAND seq=1 NOT placed (no ground)')]
        self.fails('lines', join_agent=bad)
        self.passes(join_agent=bad, expect=[r'WO179-LAND seq=\d+ NOT placed'])
        self.passes(native='[10:01:00.000] t1 L1 WO210-FRAG fragment table 0001: 87 names, MotionIdle at neither -- REFUSED (x)\n')
        self.fails('lines', native='[10:01:00.000] t1 L1 PIPE: payload of 9 bytes is out of range; dropping the connection\n')

    def test_lines_at_session_end(self):
        lost = '[combat] lost the connection to KCDMP.dll'
        self.passes(agent=[(117, 'MP-HENRY sweep (game quit): 0 file(s)'), (118, lost)])
        self.fails('lines', agent=[(60, lost)])

    def test_copies(self):
        s = lambda i, bound, lua: (i, 'MP-NPCWRITE-STATUS armed=1 on=1 bound=%d writing=0 binds_ok=0 holds=0 lua_bound=%d lua_pushed=0' % (bound, lua))
        self.fails('copies', join_agent=[s(30, 0, 9), s(40, 0, 12)])
        self.passes(join_agent=[s(30, 0, 9), s(40, 4, 12)])

    def test_old_rotated_piece_is_not_this_session(self):
        h, j = self.pair()
        for d, x in ((h, 0), (j, 500)):
            with open(os.path.join(d, 'kcdmp-anim-session.1.jsonl'), 'w') as f:
                for i in range(100): f.write(json.dumps({'t': (DAY - 86400 * 20 + i) * 1000, 'a': [body('Dude', [x, 0, 0], cm=1, op='a')]}) + '\n')
        r = judge.judge(h, j, utc_offset=0)
        self.assertEqual((r['code'], r['failed']), (0, []), r)

    def test_missing_record(self):
        h, j = self.pair()
        os.remove(os.path.join(j, 'agent.log'))
        self.assertEqual(judge.judge(h, j, utc_offset=0)['code'], 2)
        self.assertEqual(judge.main([h, j, '--utc-offset', '0']), 2)

    def test_short_overlap(self):
        self.assertEqual(self.judge(secs=45)['code'], 2)


if __name__ == '__main__':
    unittest.main()
