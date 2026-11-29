# Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
# GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
# content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
"""WO-225's scenes (docs/WO-225-findings.md): copies that sit and sleep where the host's NPCs do.

    python tools/rig/scenarios.py w225seat      the tavern at night (5 min, the scoreboard's own scene) and a house at night with
                                                its sleepers (4 min, the smith's house); a framed pair of a seated guest and of a
                                                sleeper. Each window goes to score-windows.json (labels 'tavern', 'house').

The seated and lying numbers (place within 0.5 m, the same seat or bed) are read afterwards by the work order's tool from the probes;
the proof's counts ("stood up by our reset", "seat clip stopped by our park") from the joiner's kcd.log (MP-DETACH, WO121-GAIT).
Every action goes through the game's console or Lua. Nothing here reads input.
"""
import os, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rig

HOUSE_S = float(os.environ.get('KCDMP_RIG_W225_HOUSE_S', '240'))
TAVERN_S = float(os.environ.get('KCDMP_RIG_W225_TAVERN_S', '300'))
HOUSE_NPC = os.environ.get('KCDMP_RIG_W225_HOUSE', '')   # a sleeper to go to; empty: the bed with the most sleepers around it

LIERS = ('local out = {}; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesInSphere(p, 18) or {}) do '
         'local n = e.GetName and e:GetName() or ""; if (e.class == "NPC" or e.class == "NPC_Female") and e.soul and e.actor and not string.find(n, "kcd2mp_", 1, true) then '
         'local f = "?"; pcall(function() f = tostring(e.actor:GetCurrentAnimationState()) end); out[#out + 1] = n .. "@" .. f end end; '
         'System.LogAlways("[W225L] " .. (#out > 0 and table.concat(out, ";") or "none"))')


SLEEPERS = ('local out = {}; local p = player:GetWorldPos(); for _, e in ipairs(System.GetEntitiesInSphere(p, 160) or {}) do '
            'local n = e.GetName and e:GetName() or ""; if (e.class == "NPC" or e.class == "NPC_Female") and e.soul and e.actor and not string.find(n, "kcd2mp_", 1, true) then '
            'local f = "?"; pcall(function() f = tostring(e.actor:GetCurrentAnimationState()) end); '
            'if string.find(f, "Lying", 1, true) or string.find(f, "LieDown", 1, true) or string.find(f, "Sleep", 1, true) or string.find(f, "Snooze", 1, true) then '
            'local q = e:GetWorldPos(); out[#out + 1] = string.format("%s@%.1f,%.1f,%.1f", n, q.x, q.y, q.z) end end end; '
            'System.LogAlways("[W225H] " .. (#out > 0 and table.concat(out, ";") or "none"))')


def house(r, secs=HOUSE_S):
    """A house at 23:30: the bed with the most sleepers around it within 160 m of the tavern (the bench save's village), both players
    inside beside it; one framed pair of a lying body. KCDMP_RIG_W225_HOUSE names a sleeper to go to instead."""
    def fn():
        import scen220, scen217, scenarios as S
        scen220.host_time(r, 23.5)
        time.sleep(60)   # the villagers walk to their beds and lie down
        x = y = z = None; who = None
        if HOUSE_NPC:
            t = r.a.ask(S.FIND_INN % HOUSE_NPC, 'W207I', 6)
            if t and t != 'none':
                parts = t.split(); who, x, y, z = parts[0], float(parts[1]), float(parts[2]), float(parts[3])
        if x is None:
            seen = r.a.ask(SLEEPERS, 'W225H', 8) or ''
            beds = []
            for e_ in seen.split(';'):
                if '@' not in e_: continue
                n_, xyz = e_.split('@', 1)
                try: bx, by, bz = (float(v) for v in xyz.split(','))
                except ValueError: continue
                beds.append((n_, bx, by, bz))
            if not beds: return False, 'no-sleepers', seen[:300]
            best = max(beds, key=lambda b: sum(1 for c in beds if (c[1] - b[1]) ** 2 + (c[2] - b[2]) ** 2 <= 64.0))
            who, x, y, z = best
        r.a.teleport(x + 1.2, y + 0.8, z + 0.05)
        at = None
        for _ in range(6):
            r.b.teleport(x + 1.8, y - 0.6, z + 0.05)
            time.sleep(4)
            q = r.b.pos()
            if q and abs(q[0] - (x + 1.8)) < 3.0 and abs(q[1] - (y - 0.6)) < 3.0 and abs(q[2] - z) < 2.0: at = q; break
        time.sleep(15)   # the copies bind, the owner and the placements settle
        scen220.peace(r, True)
        t0 = time.time(); time.sleep(secs); t1 = time.time()
        danger = scen220.peace(r, False)
        seen = r.a.ask(LIERS, 'W225L', 6) or ''
        rows = [e_.split('@') for e_ in seen.split(';') if '@' in e_]
        best = next((x_[0] for x_ in rows if any(k in x_[1].lower() for k in ('lie', 'lying', 'sleep', 'snooze'))), None) or                next((x_[0] for x_ in rows if 'sit' in x_[1].lower()), None)
        pair = scen217.frame_pair(r, 'w225-sleeper', best) if best else {'seen': seen[:300]}
        row = scen220.window(r, 'house', t0, t1, npc=who, joiner_there=bool(at), danger=danger, seen=seen[:400], pair=pair)
        return True, 'ok' if at else 'joiner-not-in-house', row
    return fn


def plans(r, name, args):
    import scen220, scen217
    import scenarios as S
    if name == 'w225seat':
        return [('join', S.s_join(r)), ('ignore-player', scen220.ignore_player(r, True)), ('low-settings', scen220.low_settings(r)),
                ('tavern', scen220.tavern(r, TAVERN_S)), ('house', house(r)), ('ignore-player-off', scen220.ignore_player(r, False))]
    return None


CONTINUE_ON_FAIL = ('w225seat',)
