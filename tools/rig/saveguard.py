# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-233 Phase 1: a bench game can never write into the player's real save folder (test tool, never shipped).

Two locks, both on what the RUNNING game says, not on what the rig asked it to use:

1. A copy goes on only once its save folder is read back from the game itself and lies inside that copy's throwaway user
   folder (Saved Games\\KingdomCome2_A or \\KingdomCome2_B, with the "(N)" a second instance adds): the engine's own line
   "User folder is '<path>'" in the game's log, and its sys_user_folder cvar through its own console. Any other answer -- the
   real folder, a folder inside or around it, no answer at all -- stops the game at once by its recorded process (no quit, so
   the game never writes its quit save) and the step fails. A verified game is recorded in release\\w206rig\\verified-folders.json
   by its process id, creation time and console port.
2. The rig's tools send a save or a quit -- a console save command, System.Quit, the quit console command, the mod's quick-save
   key (Home), Alt+F4 -- only to a game recorded as verified and still running; anything else is refused with a line saying
   what and why. A copy that is not verified is stopped by its process, never by a quit.

    python tools/rig/saveguard.py status                  the records and whether their games still run
    python tools/rig/saveguard.py try-send <A|B> <cmd>    one send through the guard (the bar's refusal check); nothing else
    python tools/rig/saveguard.py try-key <A|B> <key>     the same for a key (sends nothing: the verdict only)

KCDMP_RIG_REAL_FOLDER_DECOY=<name> (bench self-test only): treat Saved Games\\<name> as the real folder as well, so that the
refusal of a running game in "the real folder" can be proven on a throwaway folder without ever starting a game on the real one.
Nothing here reads input.
"""
import json, os, re, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
RIG = os.environ.get('KCDMP_RIG_DIR', os.path.join(REPO, 'release', 'w206rig'))
RECORDS = os.path.join(RIG, 'verified-folders.json')


# ---- pure --------------------------------------------------------------------------------------------------------------

def _norm(p):
    return os.path.normcase(os.path.realpath(p)).rstrip('\\/')


def real_names(real_name):
    """The folder names under Saved Games that count as the player's real one (the real one, and a self-test decoy)."""
    names = [real_name]
    d = os.environ.get('KCDMP_RIG_REAL_FOLDER_DECOY', '').strip()
    if d: names.append(d)
    return names


def folder_verdict(path, saved_games, own_names, real_names_):
    """Why a game whose engine reports this user folder must not go on, or None (pure; tested).
    path: the engine's resolved user folder (absolute) or a bare name (relative to Saved Games); own_names: this copy's throwaway
    folder names (the "(N)" instance suffix is allowed on them); real_names_: the names that count as the real folder."""
    if not path or not str(path).strip(): return 'the game reported no user folder'
    p = path if os.path.isabs(path) else os.path.join(saved_games, path)
    mine = _norm(p)
    root = _norm(saved_games)
    for rn in real_names_:
        real = _norm(os.path.join(saved_games, rn))
        if mine == real or mine.startswith(real + os.sep):
            return 'the game\'s user folder %s is the real save folder %s' % (path, rn)
        if real.startswith(mine + os.sep):
            return 'the game\'s user folder %s contains the real save folder %s' % (path, rn)
        base = re.sub(r'\(\d+\)$', '', os.path.basename(mine))
        if os.path.dirname(mine) == root and base == os.path.normcase(rn):
            return 'the game\'s user folder %s is the real one with an instance suffix' % path
    if os.path.dirname(mine) != root:
        return 'the game\'s user folder %s is not directly under Saved Games' % path
    base = re.sub(r'\(\d+\)$', '', os.path.basename(mine))
    if base not in [os.path.normcase(n) for n in own_names]:
        return 'the game\'s user folder %s is not this copy\'s throwaway folder (%s)' % (path, ' or '.join(own_names))
    return None


def cvar_verdict(value, own_names, real_names_):
    """The sys_user_folder cvar read back through the game's console (a bare name): the same rule (pure; tested)."""
    if value is None: return 'the game\'s console gave no sys_user_folder back'
    v = str(value).strip().strip('"')
    if not v: return 'the game\'s sys_user_folder is empty (the engine\'s default is the real folder)'
    base = re.sub(r'\(\d+\)$', '', os.path.basename(v.rstrip('\\/')))
    if base.lower() in [n.lower() for n in real_names_]:
        return 'the game\'s sys_user_folder %s is the real save folder' % v
    if base.lower() not in [n.lower() for n in own_names]:
        return 'the game\'s sys_user_folder %s is not this copy\'s throwaway folder (%s)' % (v, ' or '.join(own_names))
    return None


# A console command that saves or quits. Lua chunks ('#...') are read for the game's own save/quit calls; plain commands by name.
_SAVE_QUIT_LUA = re.compile(r'\b(?:System\.Quit|Game\.SaveGame\w*|Game\.Save\b|Game\.QuickSave|KCD2MP_W178QuickSave|'
                            r'Game\.ExitGame|System\.Exit|wh_sys_SaveGame|wh_sys_Quit)\b', re.I)
_SAVE_QUIT_CMD = re.compile(r'^\s*(?:quit|exit|wh_sys_savegame|wh_sys_quit|save|savegame|quicksave|mp_quicksave|'
                            r'g_savegame|e_savegame)\b', re.I)


def is_save_or_quit(command):
    """True for a console line that saves the game or quits it (pure; tested). A Lua line is read for the calls; several
    commands in one line (';' between them) are each read."""
    c = (command or '').strip()
    if not c: return False
    if c.startswith('#'): return bool(_SAVE_QUIT_LUA.search(c))
    if _SAVE_QUIT_LUA.search(c): return True
    return any(_SAVE_QUIT_CMD.match(part) for part in c.split(';'))


SAVE_QUIT_KEYS = {'home', 'alt+f4', 'f4+alt'}   # the mod's quick-save key (its keys pak: "quicksave key home"); Alt+F4 quits


def is_save_or_quit_key(name):
    return (name or '').strip().lower() in SAVE_QUIT_KEYS


# ---- the records -------------------------------------------------------------------------------------------------------

def load_records(path=RECORDS):
    try:
        with open(path, encoding='utf-8') as f: return json.load(f)
    except (OSError, ValueError):
        return {}


def save_records(rec, path=RECORDS):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + '.tmp'
    with open(tmp, 'w', encoding='utf-8') as f: json.dump(rec, f, indent=1)
    os.replace(tmp, path)


def record_verified(cid, proc_rec, folder, cvar, port, path=RECORDS):
    r = load_records(path)
    r[cid.upper()] = {'pid': proc_rec.get('pid'), 'created': proc_rec.get('created'), 'image': proc_rec.get('image'),
                      'role': proc_rec.get('role'), 'folder': folder, 'cvar': cvar, 'port': port, 'at': time.strftime('%H:%M:%S')}
    save_records(r, path)


def forget(cid, path=RECORDS):
    r = load_records(path)
    if r.pop(cid.upper(), None) is not None: save_records(r, path)


def verified_for(port=None, pid=None, matches=None, path=RECORDS):
    """The record of a verified, still-running game with this console port (or process id); None if there is none."""
    for cid, rec in load_records(path).items():
        if port is not None and rec.get('port') != port: continue
        if pid is not None and rec.get('pid') != pid: continue
        if matches is not None and not matches(rec): continue
        return dict(rec, cid=cid)
    return None


class Refused(RuntimeError):
    pass


def _matches(rec):
    import procs
    return procs.matches(rec)


def check_send(port, command, log=None, matches=None, path=RECORDS):
    """Raise Refused when the line saves or quits and the game at this port is not a verified, running bench copy."""
    if not is_save_or_quit(command): return
    m = matches or _matches
    if port is not None and verified_for(port=port, matches=m, path=path): return   # no port = no game known: refused
    why = 'REFUSED a save or quit to the game at port %s: no verified bench save folder for it (%s)' % (port, (command or '')[:120])
    if log: log(why)
    raise Refused(why)


def check_key(pid, key, log=None, matches=None, path=RECORDS):
    if not is_save_or_quit_key(key): return
    m = matches or _matches
    if pid is not None and verified_for(pid=pid, matches=m, path=path): return   # no process id = no game known: refused
    why = 'REFUSED the save/quit key %s to process %s: no verified bench save folder for it' % (key, pid)
    if log: log(why)
    raise Refused(why)


# ---- the read-back (on a running game) ---------------------------------------------------------------------------------

def read_back(cid, proc_rec, log_path, since, saved_games, own_names, real_name, port_of, cvar_of, matches, stop, say,
              secs=420.0):
    """Wait for the running game's own report of its user folder (its log), then its sys_user_folder through its console; stop
    the game at once (its process, no quit) on any wrong or missing answer. Returns (ok, why, folder, cvar, port)."""
    import procs
    w = procs.LogWatch(log_path, since=since)
    t0 = time.time()
    while time.time() - t0 < secs:
        w.poll()
        if not matches(proc_rec): return False, 'the game exited before it reported its user folder', None, None, None
        if w.user_folder: break
        time.sleep(0.5)
    reals = real_names(real_name)
    why = folder_verdict(w.user_folder, saved_games, own_names, reals) if w.user_folder else \
        'the game reported no user folder in %d s' % secs
    if why:
        say('copy %s: %s -- stopped at once by its process (no quit, no quit save)' % (cid, why))
        say('stop %s: %s' % (cid, stop(proc_rec)))
        return False, why, w.user_folder, None, None
    # the console: the port comes with the menu; its cvar is a second read of the same thing from the running game
    t1 = time.time()
    port = None
    while time.time() - t1 < secs and port is None:
        port = port_of()
        if not matches(proc_rec): return False, 'the game exited before its console came up', w.user_folder, None, None
        if port is None: time.sleep(1)
    cvar = None
    for _ in range(10):
        cvar = cvar_of(port) if port else None
        if cvar is not None: break
        if not matches(proc_rec): break
        time.sleep(2)
    why = cvar_verdict(cvar, own_names, reals)
    if why:
        say('copy %s: %s -- stopped at once by its process (no quit, no quit save)' % (cid, why))
        say('stop %s: %s' % (cid, stop(proc_rec)))
        return False, why, w.user_folder, cvar, port
    return True, None, w.user_folder, cvar, port


# ---- command line ------------------------------------------------------------------------------------------------------

def _main(argv):
    import procs
    v = argv[0] if argv else 'status'
    if v == 'status':
        for cid, rec in sorted(load_records().items()):
            print(cid, 'running' if procs.matches(rec) else 'gone', rec)
        return 0
    if v in ('try-send', 'try-key') and len(argv) >= 3:
        cid, what = argv[1].upper(), ' '.join(argv[2:])
        import rig
        rec = rig.load_state().get(cid.lower())
        if v == 'try-send':
            import pair
            port = pair.port_of(cid)
            try:
                check_send(port, what, log=print)
                print('ALLOWED (verified copy %s at port %s): %s -- nothing was sent' % (cid, port, what))
                return 0
            except Refused:
                return 3
        try:
            check_key(rec and rec.get('pid'), what, log=print)
            print('ALLOWED (verified copy %s pid %s): key %s -- nothing was sent' % (cid, rec and rec.get('pid'), what))
            return 0
        except Refused:
            return 3
    print(__doc__)
    return 2


if __name__ == '__main__':
    sys.exit(_main(sys.argv[1:]))
