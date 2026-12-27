# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
"""WO-236's bench verdicts, each with the case that must not pass. python tools/rig/test_scen236.py"""
import os, sys, unittest
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import scen236 as X


class T(unittest.TestCase):
    def test_me(self):
        self.assertTrue(X.alive(X.parse_me('80 false 1 2 3')))
        for t in ('0 false 1 2 3', '80 true 1 2 3', '', None, 'x false 1 2 3'): self.assertFalse(X.alive(X.parse_me(t)))

    def test_paths(self):
        s = [X.parse_bodies(t) for t in ('a@0.0,0.0;b@5.0,5.0', 'a@3.0,4.0;b@5.0,5.0;c@1,1', 'none', 'a@3.0,10.0')]
        self.assertEqual(X.path_lengths(s), {'a': 11.0, 'b': 0.0})

    def test_stall(self):
        host = {n: 20.0 for n in 'abcde'}
        self.assertTrue(X.stall_verdict(host, {n: 18.0 for n in 'abcde'})[0])
        self.assertFalse(X.stall_verdict(host, {n: 0.1 for n in 'abcde'})[0])          # frozen copies
        self.assertFalse(X.stall_verdict(host, dict({n: 0.0 for n in 'abc'}, d=20.0, e=20.0))[0])
        self.assertIsNone(X.stall_verdict({n: 0.5 for n in 'abcde'}, {n: 0.5 for n in 'abcde'})[0])   # nobody walked: no verdict
        self.assertIsNone(X.stall_verdict(host, {})[0])                                 # the joiner sees nobody: no verdict, never a pass

    def test_wipe(self):
        good = (True, 1, True, True, True, 3.0)
        self.assertTrue(X.wipe_verdict(*good)[0])
        for i, v in ((0, False), (1, 0), (1, 2), (2, False), (3, False), (4, False), (5, None), (5, 90.0)):
            bad = list(good); bad[i] = v
            self.assertFalse(X.wipe_verdict(*bad)[0], (i, v))


if __name__ == '__main__': unittest.main()
