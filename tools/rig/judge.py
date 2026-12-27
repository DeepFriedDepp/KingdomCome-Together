# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""The judge of a two-machine session: every bench run and every field bundle pair (read-only).

    python -I tools/rig/judge.py <host_dir> <joiner_dir> [--utc-offset H] [--expect REGEX]... [--json FILE]

Exit 0 PASS, 1 FAIL, 2 cannot judge (a record missing, or under 60 s where both players' positions overlap: never a PASS).
Each dir holds agent.log, kcd.log, kcdmp-native*.log and kcdmp-anim-session.jsonl (the file itself or under anim/, .gz read
too). Importable: judge(host_dir, joiner_dir, utc_offset=None, expect=()) -> dict.

    apart       the players over 30 m apart for 5 s or more while either is in a shared talk (W228-LISTEN), a scene
                (MP-CUTSCENE) or a fight (a player in combat with an opponent)
    aggro       an NPC in combat against a player although no player swung or shot in the 30 s before. The records carry no
                "guard" field and guards' names (ttro_man_80) are those of any man, so EVERY NPC counts except the names
                of declared enemies (ENEMY_NAMES)
    queue       the joiner's act_lag_ms over 2 s on two consecutive MP-W207-Q lines
    moved-alone one player moved over 25 m at once and the other was not within 25 m of him in the following 8 s
    lines       a line that says something was refused, dropped or not placed (BAD_LINES), unless HARMLESS or --expect
    copies      MP-NPCWRITE-STATUS bound=0 with lua_bound over 5 on two consecutive lines (the copies lost their mover)

--expect REGEX excuses a log line it matches, and an episode of another check whose text it matches.
A sample gap is never a violation. Lines from the end of the session (the game has quit) do not count.
The records' clocks are local; --utc-offset is the offset of the machines that wrote them (default: this PC's).
Both logs are taken to run on the same clock (one PC, or two in one time zone).
"""
import bisect, gzip, json, math, os, re, sys, time

MIN_OVERLAP_S = 60
MAX_CUT_S = 60            # a session record may end this much before its log; more is a record cut short
ENEMY_NAMES = re.compile(r'bandit|poacher|robber|ambush|enemy|cuman', re.I)
BAD_LINES = re.compile(r'dropping the connection|lost the connection to KCDMP\.dll|is NOT moved|not moved beside|W231-TALK not moved|NOT placed|'
                       r'REFUSED|NOT finished:')
# (regex, reason): only lines shown harmless by the code that prints them
HARMLESS = [
    (r'WO210-FRAG fragment table \S+ \d+ names, MotionIdle at neither',
     'native/KCDMP/wo187.cpp frag_table: a body whose animation table is neither human one; its fragment names are not read'),
]
QUIT_LINE = re.compile(r'\(game quit\)|the game quit from|CSystem::Quit')
LOG_TIME = re.compile(r'\[?(\d\d):(\d\d):(\d\d(?:\.\d+)?)')
LISTEN = re.compile(r'W228-LISTEN conversation \d+ of partner \d+ over \([^)]*\): listened ([\d.]+) s')
CUTSCENE = re.compile(r'MP-CUTSCENE side=(\w+) .*?state=(start|end) type=(\w+) name=(\S+)')
QUEUE = re.compile(r'MP-W207-Q lag_ms=(\d+).*?(?:act_lag_ms=(\d+))?\s*$')
COPIES = re.compile(r'MP-NPCWRITE-STATUS .*?\bbound=(\d+) .*?\blua_bound=(\d+)')
SWING = re.compile(r'Attack|Shoot')


class CannotJudge(Exception):
    pass


def _find(d, name):
    for base in (d, os.path.join(d, 'anim')):
        for f in (os.path.join(base, name), os.path.join(base, name + '.gz')):
            if os.path.isfile(f): return f
    return None


def _open(f):
    return (gzip.open if f.endswith('.gz') else open)(f, 'rt', encoding='utf-8', errors='replace')


def _sod(line):
    m = LOG_TIME.match(line)
    return None if not m else int(m[1]) * 3600 + int(m[2]) * 60 + float(m[3])


def _near(sod, anchor):
    """A log's time of day as absolute local seconds, on the day that puts it nearest the anchor."""
    return sod + 86400 * round((anchor - sod) / 86400)


def _hms(t):
    t = int(t) % 86400
    return '%02d:%02d:%02d' % (t // 3600, t % 3600 // 60, t % 60)


class Anim:
    """One machine's session record, cut down to what the checks read."""
    def __init__(self, d, offset):
        files = [f for f in (_find(d, 'kcdmp-anim-session.1.jsonl'), _find(d, 'kcdmp-anim-session.jsonl')) if f]
        if not files or 'session.1.' in os.path.basename(files[-1]): raise CannotJudge('no kcdmp-anim-session.jsonl in ' + _side(d))
        self.t, self.pos, self.fight = [], [], []     # the own player (Dude)
        self.swings = []                              # any player's body attacking
        self.npc = {}                                 # name -> [t] in combat against a player
        self.offset = offset
        for f in files:
            with _open(f) as fh:
                for line in fh:
                    try: x = json.loads(line)
                    except ValueError: continue       # a cut last line
                    if self.offset is None: self.offset = time.localtime(x['t'] / 1000).tm_gmtoff / 3600
                    t = x['t'] / 1000 + self.offset * 3600
                    for a in x.get('a', ()):
                        self._body(t, a)
        self._order(d, -math.inf)

    def _order(self, d, since):
        order = sorted((i for i in range(len(self.t)) if self.t[i] >= since), key=self.t.__getitem__)
        self.t = [self.t[i] for i in order]; self.pos = [self.pos[i] for i in order]; self.fight = [self.fight[i] for i in order]
        if not self.t: raise CannotJudge('no player samples in the session record of ' + _side(d))

    def trim(self, d, since):
        """Drop what an earlier session left in the files (a rotated .1 piece can be weeks old)."""
        self._order(d, since)
        self.swings = [t for t in self.swings if t >= since]
        self.npc = {n: k for n, ts in self.npc.items() if (k := [t for t in ts if t >= since])}

    def _body(self, t, a):
        n = a.get('n') or ''
        op = a.get('op') or ''
        player = n == 'Dude' or (n.startswith('kcd2mp_') and not n.startswith('kcd2mp_horse'))
        if n == 'Dude':
            self.t.append(t); self.pos.append(a['p']); self.fight.append(bool(a.get('cm') and op))
        if player:
            if any(SWING.search(s.get('fn') or '') for s in a.get('sc', ())): self.swings.append(t)
        elif a.get('k') in ('npc', 'copy') and a.get('cm') and (op == 'Dude' or re.match(r'kcd2mp_\d', op)):
            self.npc.setdefault(n, []).append(t)

    def at(self, t, tol=1.0):
        """Index of the own player's sample nearest t, or None in a gap."""
        i = bisect.bisect_left(self.t, t)
        best = None
        for k in (i - 1, i):
            if 0 <= k < len(self.t) and abs(self.t[k] - t) <= tol and (best is None or abs(self.t[k] - t) < abs(self.t[best] - t)): best = k
        return best


def _side(d):
    return os.path.basename(os.path.normpath(d))


class Logs:
    """One machine's three logs, read once each."""
    def __init__(self, d, anchor):
        self.talk, self.scene = [], []        # (start, end)
        self.queue, self.copies = [], []      # (t, value) per status line
        self.bad = []                         # (t or None, file, line)
        self._agent(d, anchor)
        self._kcd(d)
        self._native(d, anchor)

    def _agent(self, d, anchor):
        f = _find(d, 'agent.log')
        if not f: raise CannotJudge('no agent.log in ' + _side(d))
        quit_t, self.start, last, open_scenes, bad = None, None, anchor, {}, []
        loading, loads = None, []                      # the joiner's own loading screens: from asking for the world to ready
        with _open(f) as fh:
            for line in fh:
                sod = _sod(line)
                if sod is None: continue
                t = last = _near(sod, anchor)
                if self.start is None: self.start = t
                if QUIT_LINE.search(line): quit_t = t
                if BAD_LINES.search(line): bad.append((t, 'agent.log', line.strip()))
                # the host loads: he sends nothing, and the age of his last word (act_lag_ms) grows with nothing waiting here
                if 'the host started a load' in line: loading = t if loading is None else loading
                if 'MP-JOIN joiner:' in line:
                    if ' requested from the host' in line: loading = t if loading is None else loading
                    elif 'ready sent for join' in line and loading is not None: loads.append((loading, t)); loading = None
                if 'W228-LISTEN' in line:
                    m = LISTEN.search(line)
                    if m: self.talk.append((t - float(m[1]), t))
                elif 'MP-CUTSCENE' in line:
                    m = CUTSCENE.search(line)
                    if m:
                        key = (m[1], m[3], m[4])
                        if m[2] == 'start': open_scenes[key] = t
                        elif key in open_scenes: self.scene.append((open_scenes.pop(key), t))
                elif 'MP-W207-Q ' in line:
                    m = QUEUE.search(line)
                    if m: self.queue.append((t, int(m[2] if m[2] is not None else m[1])))
                elif 'MP-NPCWRITE-STATUS' in line:
                    m = COPIES.search(line)
                    if m: self.copies.append((t, (int(m[1]), int(m[2]))))
        if self.start is None: raise CannotJudge('an empty agent.log in ' + _side(d))
        self.scene += [(t, last) for t in open_scenes.values()]      # a scene that never ended ran to the end of the log
        self.last = last
        # a quit only ends the session when nothing of weight follows it (a game started again is judged)
        self.quit = quit_t - 5 if quit_t is not None and last - quit_t <= 120 else None
        if self.quit is not None: self.last = self.quit
        keep = lambda t: self.quit is None or t < self.quit
        self.bad = [b for b in bad if keep(b[0])]
        self.queue = [r for r in self.queue if keep(r[0]) and not any(a <= r[0] <= b for a, b in loads)]   # a load that never ends is judged
        self.copies = [r for r in self.copies if keep(r[0])]

    def _kcd(self, d):
        f = _find(d, 'kcd.log')
        if not f: raise CannotJudge('no kcd.log in ' + _side(d))
        with _open(f) as fh:
            for line in fh:
                if 'CSystem::Quit' in line: break
                if BAD_LINES.search(line): self.bad.append((None, 'kcd.log', line.strip()))

    def _native(self, d, anchor):
        # not the numbered ones (kcdmp-native.mirror.1.log): those are earlier sessions
        names = sorted(n for n in os.listdir(d) if re.match(r'kcdmp-native(\.mirror|-[A-Z])?\.log(\.gz)?$', n))
        if not names: raise CannotJudge('no kcdmp-native*.log in ' + _side(d))
        seen = set()
        for n in names:
            with _open(os.path.join(d, n)) as fh:
                for line in fh:
                    if not BAD_LINES.search(line): continue
                    line = line.strip()
                    if line in seen: continue
                    seen.add(line)
                    sod = _sod(line)
                    t = None if sod is None else _near(sod, anchor)
                    if t is not None and (t < self.start - 120 or (self.quit is not None and t >= self.quit)): continue
                    self.bad.append((t, n.replace('.gz', ''), line))


def _episodes(samples, min_s, gap):
    """sorted [(t, value)] of violating instants -> [(start, end, [values])] lasting min_s or more"""
    eps = []
    for t, v in samples:
        if eps and t - eps[-1][1] <= gap: eps[-1][1] = t; eps[-1][2].append(v)
        else: eps.append([t, t, [v]])
    return [e for e in eps if e[1] - e[0] >= min_s]


def _runs(rows, bad):
    """runs of two or more consecutive status lines for which bad(value) holds"""
    out, run = [], []
    for t, v in rows + [(None, None)]:
        if t is not None and bad(v): run.append((t, v)); continue
        if len(run) >= 2: out.append(run)
        run = []
    return out


def check_apart(h, j, spans, t0, t1):
    out = []
    for t in (t0 + i for i in range(int(t1 - t0) + 1)):
        a, b = h.at(t), j.at(t)
        if a is None or b is None: continue
        d = math.dist(h.pos[a], j.pos[b])
        if d <= 30: continue
        why = [k for k, v in spans.items() if any(x <= t <= y for x, y in v)]
        if h.fight[a] or j.fight[b]: why.append('fight')
        if why: out.append((t, (d, why)))
    return ['%s..%s %ds apart up to %dm during %s' % (_hms(a), _hms(b), b - a, max(x[0] for x in v), '+'.join(sorted({w for x in v for w in x[1]})))
            for a, b, v in _episodes(out, 5, 3)]


def check_aggro(h, j):
    swings = sorted(h.swings + j.swings)
    eps = []
    for rec in (h, j):
        for n, ts in rec.npc.items():
            if not ENEMY_NAMES.search(n): eps += [(a, b, n) for a, b, _ in _episodes([(t, 1) for t in sorted(ts)], 2, 5)]
    out, seen = [], {}
    for a, b, n in sorted(eps):
        if a <= seen.get(n, -1e18) + 5:           # the same fight in the other machine's record
            seen[n] = max(seen[n], b); continue
        seen[n] = b
        i = bisect.bisect_left(swings, a - 30)
        if i == len(swings) or swings[i] > a + 1:
            out.append('%s..%s %s fights a player, no player attacked in the 30 s before' % (_hms(a), _hms(b), n))
    return out


def check_queue(rows):
    return ['%s..%s joiner queue behind, up to %d ms' % (_hms(r[0][0]), _hms(r[-1][0]), max(v for _, v in r))
            for r in _runs(rows, lambda v: v > 2000)]


def check_moved_alone(h, j, t0, t1):
    out = []
    for who, p, q in (('host', h, j), ('joiner', j, h)):
        for i in range(1, len(p.t)):
            t, dt = p.t[i], p.t[i] - p.t[i - 1]
            if not t0 <= t <= t1 - 8 or dt <= 0: continue
            d = math.dist(p.pos[i], p.pos[i - 1])
            if d <= 25 or (dt > 1.5 and d / dt <= 20): continue   # walked or rode there across a gap
            gaps = []
            for k in range(9):
                a, b = p.at(t + k), q.at(t + k)
                if a is not None and b is not None: gaps.append(math.dist(p.pos[a], q.pos[b]))
            if len(gaps) >= 5 and min(gaps) > 25:
                out.append((t, '%s %s moved %dm at once, the other stayed %dm or more away' % (_hms(t), who, d, min(gaps))))
    return [s for _, s in sorted(out)]


def check_lines(h, j, expect):
    out = []
    for who, logs in (('host', h), ('joiner', j)):
        for t, f, line in logs.bad:
            if any(re.search(r, line) for r, _ in HARMLESS) or any(e.search(line) for e in expect): continue
            out.append('%s %s %s: %s' % (who, f, '-' if t is None else _hms(t), line[:240]))
    return out


def check_copies(rows):
    return ['%s..%s the copies lost their mover (bound=0, lua_bound up to %d)' % (_hms(r[0][0]), _hms(r[-1][0]), max(v[1] for _, v in r))
            for r in _runs(rows, lambda v: v[0] == 0 and v[1] > 5)]


def judge(host_dir, joiner_dir, utc_offset=None, expect=()):
    """-> {'verdict': 'PASS'|'FAIL'|'CANNOT', 'code': 0|1|2, 'reason', 'overlap_s', 'failed': [names], 'checks': {name: [episodes]}}"""
    res = {'verdict': 'CANNOT', 'code': 2, 'reason': '', 'overlap_s': 0, 'failed': [], 'checks': {}}
    try:
        for d in (host_dir, joiner_dir):
            if not os.path.isdir(d): raise CannotJudge('no folder ' + _side(d))
        h = Anim(host_dir, utc_offset)
        j = Anim(joiner_dir, h.offset)
        # the logs are this session's: their clocks are placed by the newest sample, and older samples are dropped
        hl, jl = Logs(host_dir, h.t[-1]), Logs(joiner_dir, j.t[-1])
        h.trim(host_dir, hl.start - 300); j.trim(joiner_dir, jl.start - 300)
        t0, t1 = max(h.t[0], j.t[0]), min(h.t[-1], j.t[-1])
        # seconds in which both players have a sample: a gap is not overlap
        res['overlap_s'] = sum(1 for i in range(max(0, int(t1 - t0))) if h.at(t0 + i) is not None and j.at(t0 + i) is not None)
        if res['overlap_s'] < MIN_OVERLAP_S: raise CannotJudge('only %d s of overlap between the two records' % res['overlap_s'])
    except CannotJudge as ex:
        res['reason'] = str(ex)
        return res
    except (OSError, EOFError, KeyError, TypeError) as ex:     # a torn or foreign record
        res['reason'] = 'a record cannot be read: %s: %s' % (type(ex).__name__, ex)
        return res
    expect = [re.compile(e) for e in expect]
    checks = {
        'apart': check_apart(h, j, {'talk': hl.talk + jl.talk, 'scene': hl.scene + jl.scene}, t0, t1),
        'aggro': check_aggro(h, j),
        'queue': check_queue(jl.queue),
        'moved-alone': check_moved_alone(h, j, t0, t1),
        'copies': check_copies(jl.copies),
    }
    checks = {k: [s for s in v if not any(e.search(s) for e in expect)] for k, v in checks.items()}
    checks['lines'] = check_lines(hl, jl, expect)
    failed = [k for k, v in checks.items() if v]
    # a record that stops while its machine's session goes on: what came after was never looked at
    for d, a, l in ((host_dir, h, hl), (joiner_dir, j, jl)):
        if not failed and l.last - a.t[-1] > MAX_CUT_S:
            res['reason'] = 'the session record of %s stops %d s before its log' % (_side(d), l.last - a.t[-1])
            return res
    res.update(verdict='FAIL' if failed else 'PASS', code=1 if failed else 0, failed=failed, checks=checks)
    return res


def summary(res):
    """The one line a run prints."""
    if res['code'] == 2: return 'JUDGE FAIL cannot-judge (%s)' % res['reason']
    return 'JUDGE %s %s' % (res['verdict'], ' '.join('%s=%d' % (k, len(res['checks'][k])) for k in res['failed']) or 'all checks')


def main(argv):
    import argparse
    ap = argparse.ArgumentParser(description='Judge a two-machine session: 0 PASS, 1 FAIL, 2 cannot judge.')
    ap.add_argument('host_dir'); ap.add_argument('joiner_dir')
    ap.add_argument('--utc-offset', type=float)
    ap.add_argument('--expect', action='append', default=[], metavar='REGEX')
    ap.add_argument('--json', metavar='FILE')
    a = ap.parse_args(argv)
    res = judge(a.host_dir, a.joiner_dir, a.utc_offset, a.expect)
    if a.json:
        with open(a.json, 'w', encoding='utf-8') as f: json.dump(res, f, indent=1)
    for k, v in res['checks'].items():
        if not v: continue
        print('%s: %d' % (k, len(v)))
        for s in v[:12]: print('   ' + s)
        if len(v) > 12: print('   ... %d more (--json has all)' % (len(v) - 12))
    print('overlap %d s' % res['overlap_s'])
    print(summary(res))
    return res['code']


if __name__ == '__main__':
    if hasattr(sys.stdout, 'reconfigure'): sys.stdout.reconfigure(errors='replace')
    sys.exit(main(sys.argv[1:]))
