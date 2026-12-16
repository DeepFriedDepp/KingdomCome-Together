# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-233 Phase 1: the save-folder guard's pure parts (no game, no real folder: temporary paths only).

    python3 -I tools/rig/test_saveguard.py
"""
import os, sys, tempfile, unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import saveguard as g

SG = r'X:\Profiles\someone\Saved Games'
OWN_A = ('KingdomCome2_A', 'KingdomCome2_A(1)')
REAL = ['KingdomCome2']


class FolderVerdict(unittest.TestCase):
    def v(self, p, own=OWN_A, real=REAL): return g.folder_verdict(p, SG, own, real)

    def test_own_throwaway_folder_passes(self):
        self.assertIsNone(self.v(SG + r'\KingdomCome2_A'))
        self.assertIsNone(self.v(SG + r'\KingdomCome2_A(1)'))
        self.assertIsNone(self.v('KingdomCome2_A'))

    def test_real_folder_refused(self):
        self.assertIn('real save folder', self.v(SG + r'\KingdomCome2'))
        self.assertIn('real save folder', self.v('KingdomCome2'))

    def test_real_with_instance_suffix_refused(self):
        self.assertIn('instance suffix', self.v(SG + r'\KingdomCome2(1)'))

    def test_inside_or_around_real_refused(self):
        self.assertIn('real save folder', self.v(SG + r'\KingdomCome2\saves'))
        self.assertIn('contains the real', self.v(SG))

    def test_other_copy_folder_refused(self):
        self.assertIn('not this copy', self.v(SG + r'\KingdomCome2_B'))

    def test_elsewhere_refused(self):
        self.assertIn('not directly under', self.v(r'D:\elsewhere\KingdomCome2_A'))

    def test_empty_refused(self):
        self.assertIn('no user folder', self.v(''))
        self.assertIn('no user folder', self.v(None))

    def test_decoy_counts_as_real(self):
        self.assertIn('real save folder', self.v(SG + r'\KingdomCome2_A', real=REAL + ['KingdomCome2_A']))
        self.assertIn('instance suffix', self.v(SG + r'\KingdomCome2_A(1)', real=REAL + ['KingdomCome2_A']))


class CvarVerdict(unittest.TestCase):
    def test_cases(self):
        self.assertIsNone(g.cvar_verdict('KingdomCome2_A', OWN_A, REAL))
        self.assertIsNone(g.cvar_verdict('"KingdomCome2_A"', OWN_A, REAL))
        self.assertIn('real', g.cvar_verdict('KingdomCome2', OWN_A, REAL))
        self.assertIn('empty', g.cvar_verdict('', OWN_A, REAL))
        self.assertIn('no sys_user_folder', g.cvar_verdict(None, OWN_A, REAL))
        self.assertIn('not this copy', g.cvar_verdict('KingdomCome2_B', OWN_A, REAL))
        self.assertIn('real', g.cvar_verdict('KingdomCome2_A', OWN_A, REAL + ['KingdomCome2_A']))


class SaveOrQuit(unittest.TestCase):
    def test_saves_and_quits(self):
        for c in ('#System.Quit()', '#Game.SaveGameViaResting()', 'wh_sys_SaveGame playline4 x', 'quit', 'exit',
                  '#KCD2MP_W178QuickSave("menu")', 'mp_quicksave', 'r_width 1280; quit', '#Game.QuickSave()', 'WH_SYS_SAVEGAME a b'):
            self.assertTrue(g.is_save_or_quit(c), c)

    def test_ordinary_lines_pass(self):
        for c in ('wh_sys_LoadGame 4 save440', '#System.LogAlways("x")', 'sys_user_folder', 'mark_odd quit trying',
                  '#local s = "save me"', 'e_ShadowsMaxTexRes 512', '', None, 'mp_w233_status'):
            self.assertFalse(g.is_save_or_quit(c), c)

    def test_keys(self):
        self.assertTrue(g.is_save_or_quit_key('home'))
        self.assertTrue(g.is_save_or_quit_key('HOME'))
        self.assertFalse(g.is_save_or_quit_key('e'))


class Records(unittest.TestCase):
    def setUp(self):
        self.d = tempfile.mkdtemp()
        self.p = os.path.join(self.d, 'verified.json')

    def test_send_refused_without_record_and_allowed_with_one(self):
        alive = lambda rec: True
        with self.assertRaises(g.Refused): self._send(1404, '#System.Quit()', alive)
        g.record_verified('A', {'pid': 7, 'created': 1, 'image': 'x', 'role': 'A'}, SG + r'\KingdomCome2_A', 'KingdomCome2_A', 1404,
                          path=self.p)
        self._send(1404, '#System.Quit()', alive)            # allowed: verified and running
        self._send(1405, 'wh_sys_LoadGame 4 x', alive)      # not a save: never checked
        with self.assertRaises(g.Refused): self._send(1405, 'quit', alive)              # another port
        with self.assertRaises(g.Refused): self._send(1404, 'quit', lambda rec: False)  # the verified game is gone
        g.forget('A', path=self.p)
        with self.assertRaises(g.Refused): self._send(1404, 'quit', alive)

    def test_key_refused_without_record(self):
        alive = lambda rec: True
        with self.assertRaises(g.Refused): self._key(7, 'home', alive)
        self._key(7, 'e', alive)   # not a save key
        g.record_verified('B', {'pid': 7}, SG + r'\KingdomCome2_B', 'KingdomCome2_B', 1500, path=self.p)
        self._key(7, 'home', alive)
        with self.assertRaises(g.Refused): self._key(8, 'home', alive)

    def test_unknown_game_refused_even_with_a_record(self):
        alive = lambda rec: True
        g.record_verified('A', {'pid': 7}, SG + r'\KingdomCome2_A', 'KingdomCome2_A', 1404, path=self.p)
        with self.assertRaises(g.Refused): self._send(None, '#System.Quit()', alive)   # no port found: no game known
        with self.assertRaises(g.Refused): self._key(None, 'home', alive)               # no process id: no game known

    def _send(self, port, cmd, m): g.check_send(port, cmd, matches=m, path=self.p)

    def _key(self, pid, key, m): g.check_key(pid, key, matches=m, path=self.p)


class ReadBack(unittest.TestCase):
    """read_back on a fake running game: its log line and its cvar decide; a wrong answer stops it by its process."""
    def run_rb(self, log_text, cvar, real=REAL):
        d = tempfile.mkdtemp()
        lp = os.path.join(d, 'kcd.log')
        with open(lp, 'w', encoding='utf-8') as f: f.write(log_text)
        stopped = []
        old = os.environ.pop('KCDMP_RIG_REAL_FOLDER_DECOY', None)
        try:
            if len(real) > 1: os.environ['KCDMP_RIG_REAL_FOLDER_DECOY'] = real[1]
            r = g.read_back('A', {'pid': 1}, lp, None, SG, OWN_A, 'KingdomCome2', port_of=lambda: 1404,
                            cvar_of=lambda port: cvar, matches=lambda rec: True,
                            stop=lambda rec: stopped.append(rec) or 'stopped', say=lambda *a: None, secs=2)
        finally:
            os.environ.pop('KCDMP_RIG_REAL_FOLDER_DECOY', None)
            if old is not None: os.environ['KCDMP_RIG_REAL_FOLDER_DECOY'] = old
        return r, stopped

    def test_good(self):
        (ok, why, folder, cvar, port), stopped = self.run_rb("User folder is '%s\\KingdomCome2_A'\n" % SG, 'KingdomCome2_A')
        self.assertTrue(ok, why); self.assertEqual(port, 1404); self.assertEqual(stopped, [])

    def test_real_folder_stops(self):
        (ok, why, *_), stopped = self.run_rb("User folder is '%s\\KingdomCome2'\n" % SG, 'KingdomCome2')
        self.assertFalse(ok); self.assertIn('real', why); self.assertEqual(len(stopped), 1)

    def test_no_line_stops(self):
        (ok, why, *_), stopped = self.run_rb("nothing here\n", 'KingdomCome2_A')
        self.assertFalse(ok); self.assertIn('no user folder', why); self.assertEqual(len(stopped), 1)

    def test_cvar_disagrees_stops(self):
        (ok, why, *_), stopped = self.run_rb("User folder is '%s\\KingdomCome2_A'\n" % SG, '')
        self.assertFalse(ok); self.assertIn('empty', why); self.assertEqual(len(stopped), 1)

    def test_decoy_stops_own_folder(self):
        (ok, why, *_), stopped = self.run_rb("User folder is '%s\\KingdomCome2_A'\n" % SG, 'KingdomCome2_A',
                                             real=REAL + ['KingdomCome2_A'])
        self.assertFalse(ok); self.assertIn('real save folder', why); self.assertEqual(len(stopped), 1)


if __name__ == '__main__':
    unittest.main()
