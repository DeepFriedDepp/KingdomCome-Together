# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-233 H8: the real-saves check names every added, changed and gone file; no run starts while it is not clean.
Temporary folders only (python3 -I -m unittest tools/rig/test_savecheck.py)."""
import contextlib, io, json, os, sys, tempfile, unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pair, procs, rig


def put(d, rel, data):
    p = os.path.join(d, rel)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    with open(p, 'wb') as f: f.write(data)


class Base(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.saves = os.path.join(self.tmp.name, 'saves')
        self.list = os.path.join(self.tmp.name, 'list.sha256')
        put(self.saves, 'playline0/autosave1.whs', b'aaaa')
        put(self.saves, 'playline0/exit.whs', b'bbbb')
        put(self.saves, 'steam_autocloud.vdf', b'cccc')
        procs.saves_list(self.saves, self.list)
        # point the rig's own paths at the temp folder; nothing real is touched
        self.old = (rig.SAVES_A, rig.HASHES, rig.DIRTY, rig.RUNS)
        rig.SAVES_A, rig.HASHES = self.saves, self.list
        rig.DIRTY = os.path.join(self.tmp.name, 'rig', 'saves-dirty.json')
        rig.RUNS = os.path.join(self.tmp.name, 'runs')
        self.addCleanup(lambda: setattr_all(rig, ('SAVES_A', 'HASHES', 'DIRTY', 'RUNS'), self.old))

    def run_ok(self, *a, **k):
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf): r = rig.saves_ok(*a, **k)
        return r, buf.getvalue()


def setattr_all(o, names, vals):
    for n, v in zip(names, vals): setattr(o, n, v)


class SaveCheck(Base):
    def test_clean_is_empty_and_removes_dirty_file(self):
        os.makedirs(os.path.dirname(rig.DIRTY)); open(rig.DIRTY, 'w').write('{}')
        self.assertEqual(procs.saves_check(self.saves, self.list), ([], [], []))
        r, _ = self.run_ok('t')
        self.assertTrue(r); self.assertFalse(os.path.exists(rig.DIRTY))

    def test_added_planted_file_by_name(self):
        put(self.saves, 'playline0/planted.bin', b'xyz')
        self.assertEqual(procs.saves_check(self.saves, self.list)[2], [os.path.join('playline0', 'planted.bin')])
        r, out = self.run_ok('t')
        self.assertFalse(r)
        self.assertIn('added   ' + os.path.join('playline0', 'planted.bin') + '  3 B', out)

    def test_changed_same_size(self):
        put(self.saves, 'steam_autocloud.vdf', b'cccd')
        self.assertEqual(procs.saves_check(self.saves, self.list)[0], ['steam_autocloud.vdf'])
        r, out = self.run_ok('t')
        self.assertFalse(r); self.assertIn('changed steam_autocloud.vdf  4 -> 4 B', out)

    def test_changed_size(self):
        put(self.saves, 'steam_autocloud.vdf', b'ccccc')
        self.assertIn('4 -> 5 B', self.run_ok('t')[1])

    def test_gone_and_exit_and_autosave_names(self):
        os.remove(os.path.join(self.saves, 'playline0', 'exit.whs'))
        put(self.saves, 'playline0/autosave2.whs', b'new')
        put(self.saves, 'playline0/exit.whs.x', b'q')
        c, g, a = procs.saves_check(self.saves, self.list)
        self.assertEqual(g, [os.path.join('playline0', 'exit.whs')])
        self.assertEqual(a, sorted([os.path.join('playline0', 'autosave2.whs'), os.path.join('playline0', 'exit.whs.x')]))
        r, out = self.run_ok('t')
        self.assertIn('gone    ' + os.path.join('playline0', 'exit.whs'), out)

    def test_no_cap_and_json_written(self):
        for i in range(45): put(self.saves, 'playline1/autosave%02d.whs' % i, b'1')
        r, out = self.run_ok('t')
        self.assertEqual(out.count('  added   '), 45)
        with open(rig.DIRTY, encoding='utf-8') as f: j = json.load(f)
        self.assertEqual(len(j['added']), 45)
        run = os.path.join(rig.RUNS, os.listdir(rig.RUNS)[0], 'rig-events.jsonl')
        with open(run, encoding='utf-8') as f: ev = json.loads(f.readlines()[-1])
        self.assertEqual(len(ev['added']), 45)

    def test_savelist_roundtrip_and_cli(self):
        out = os.path.join(self.tmp.name, 'out.sha256')
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(pair.savecmd('savelist', ['--saves', self.saves, '--out', out]), 0)
            self.assertEqual(pair.savecmd('savecheck', ['--saves', self.saves, '--list', out]), 0)
            put(self.saves, 'planted', b'1')
            self.assertEqual(pair.savecmd('savecheck', ['--saves', self.saves, '--list', out]), 3)
            self.assertEqual(pair.savecmd('savecheck', ['--saves', self.saves]), 2)
        self.assertFalse(os.path.exists(rig.DIRTY))   # the dry run records nothing


class Refusal(Base):
    def dirty(self): put(self.saves, 'playline0/planted.bin', b'1')

    def boom(self, *a, **k): raise AssertionError('something started')

    def test_prepare_refuses_before_seeding(self):
        self.dirty()
        old = (pair.seed_saves, pair.shutil.copytree, pair.mirror.create)
        pair.seed_saves = pair.shutil.copytree = pair.mirror.create = self.boom
        try:
            with contextlib.redirect_stdout(io.StringIO()) as buf, self.assertRaises(SystemExit) as c: pair.prepare()
        finally:
            pair.seed_saves, pair.shutil.copytree, pair.mirror.create = old
        self.assertEqual(c.exception.code, 3)
        self.assertIn('no run starts until the maintainer has looked', buf.getvalue())

    def test_up_a_and_rig_up_a_refuse(self):
        self.dirty()
        old = (procs.start, procs.matches)
        procs.start = self.boom; procs.matches = lambda r: False
        try:
            with contextlib.redirect_stdout(io.StringIO()) as buf:
                self.assertEqual(pair.up('A'), 3)
                self.assertEqual(rig.up_a(), 3)
        finally:
            procs.start, procs.matches = old
        self.assertIn('differ', buf.getvalue())

    def test_up_b_refuses(self):
        self.dirty()
        old = (procs.start, procs.matches)
        procs.start = self.boom; procs.matches = lambda r: False
        try:
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(pair.up('B'), 1)
        finally:
            procs.start, procs.matches = old


if __name__ == '__main__':
    unittest.main()
