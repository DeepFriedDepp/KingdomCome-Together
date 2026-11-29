// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-132 -- see wo132.h.
#include "wo132.h"
#include "wo208.h"
#include "wo209.h"
#include "wo209_rules.h"
#include "fault_guard.h"

#include <windows.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <unordered_map>
#include <vector>

#include "engine.h"
#include "hits.h"
#include "log.h"
#include "motion.h"
#include "npc_drive.h"
#include "rttr_abi.h"
#include "wo136.h"
#include "wo166.h"
#include "wo195.h"
#include "wo222.h"
#include "wo223.h"
#include "script_context.h"

namespace kcdmp::wo132 {
namespace {

uint32_t get_u32(const uint8_t* p) { uint32_t v; std::memcpy(&v, p, 4); return v; }

double now_s() { LARGE_INTEGER q, f; QueryPerformanceCounter(&q); QueryPerformanceFrequency(&f); return double(q.QuadPart) / double(f.QuadPart); }

uint32_t player_eid() {
    void* e = engine::entity_by_id(0x7777);
    return e ? engine::entity_id(e) : 0;
}

// Host: the watched NPCs and what went out last.
struct Watched { uint32_t eid; motion::NpcCombat last{}; bool sent = false; double lastSent = 0;
                 bool flee = false, lastFlee = false; double fleeReadAt = 0, foughtAt = -1e9, fleeUntil = -1e9; };   // WO-222 D: fleeing (hostile, not fighting)
std::vector<Watched> g_watch;          // main thread only
constexpr size_t kMaxWatch = 48;
double g_lastSample = 0;
std::atomic<CombatFn> g_combatFn{nullptr};

// Live checks: test NPCs held in a fight (main thread).
struct TestFight { uint32_t eid; double until; double last = 0; };
std::vector<TestFight> g_testFights;
// WO-154 3.5 (live checks only): the host's own automated fight against one NPC, until this time
struct PlayerFight { uint32_t npc = 0; double until = 0, last = 0; };
PlayerFight g_playerFight;

// Joiner: the engaged copies (main thread).
std::vector<uint32_t> g_engaged;
bool is_engaged(uint32_t eid) { for (uint32_t e : g_engaged) if (e == eid) return true; return false; }

constexpr float kEngageRangeM = 15.0f;
constexpr float kIntentRangeM = 40.0f;
constexpr float kFleeRangeM = 80.0f;     // WO-222 D: a fleeing enemy's copy stays in this player's fight this far (the game's flee runs 100-140 m)
constexpr double kFleeGraceS = 20.0;     // WO-222 D: a flight is one flight while the contexts come and go within this
std::vector<uint32_t> g_fleeing;         // WO-222 D (joiner, main thread): engaged copies held in the fight without the combat hold
std::atomic<uint32_t> c_fleeEngage{0};   // WO-187 A1: the host's NPC is within kEngageRangeM of this player; its copy here may be this far behind
std::atomic<uint32_t> c_far{0};
std::atomic<uint32_t> c_leave{0}, c_leaveFail{0}, c_engageOn{0}, c_engageOff{0}, c_engageSkirmish{0}, c_watchOut{0}, c_fail{0};

uint8_t wire_zone(int8_t v) { return v < 0 ? 0xFF : static_cast<uint8_t>(v); }

// WO-222 D: bodies that struck a joiner's figure (any thread: the hit hook), read by the watch tick
std::mutex g_figFightMu;
std::unordered_map<uint32_t, double> g_figFight;
double figure_fight_at(uint32_t eid) {
    std::lock_guard<std::mutex> lk(g_figFightMu);
    auto f = g_figFight.find(eid);
    return f == g_figFight.end() ? -1e9 : f->second;
}

// WO-222 D: the game's own flee (and surrender) on a living soul -- the contexts its flee interrupt adds (interrupt_flee.xml). Main thread.
std::atomic<uint32_t> c_fleeReads{0}, c_fleeSeen{0};
// 1 = the flee or surrender contexts are on it, 0 = alive without them, -1 = dead, knocked out or no soul
int flee_now(uint32_t eid) {
    void* soul = hits::soul_of_eid(eid);
    if (!soul) return -1;
    bool dead = false, ko = false;
    rttr::soul_bool(soul, "IsDead", &dead);
    rttr::soul_bool(soul, "IsUnconscious", &ko);
    if (dead || ko) return -1;
    c_fleeReads.fetch_add(1, std::memory_order_relaxed);
    // the flee interrupt's contexts (interrupt_flee.xml) and the surrender's (interrupt_mercy.xml: the enemy who begs is still an enemy)
    const bool f = sctx::has_soul_context(soul, "combat_flee") == 1 || sctx::has_soul_context(soul, "crime_interruptFlee") == 1 ||
                   sctx::has_soul_context(soul, "combat_surrender") == 1 || sctx::has_soul_context(soul, "crime_interruptMercy") == 1;
    if (f) c_fleeSeen.fetch_add(1, std::memory_order_relaxed);
    return f ? 1 : 0;
}

void emit(uint32_t eid, const motion::NpcCombat& c, bool flee = false) {
    CombatFn fn = g_combatFn.load();
    if (!fn) return;
    uint8_t b[16 + 64]{};
    std::memcpy(b, &eid, 4);
    b[4] = c.combat ? 1 : flee ? 2 : 0;   // WO-222 D: 2 = fleeing or surrendering -- out of combat mode, still an enemy (flee_live)
    b[5] = wire_zone(c.guardZone); b[6] = wire_zone(c.guardStance); b[7] = wire_zone(c.atkZone);
    b[8] = c.block; b[9] = c.opponentIsPlayer;
    std::memcpy(b + 10, &c.opponentEid, 4);
    const char* n = nullptr;
    if (void* e = engine::entity_by_id(eid)) n = engine::entity_name(e);
    size_t len = 0;
    KCDMP_FAULT_READ(s_name, "wo132::emit/name");
    if (n && !fault::guarded(s_name, [&] { while (len < 63 && n[len]) { b[15 + len] = static_cast<uint8_t>(n[len]); ++len; } })) len = 0;
    b[14] = static_cast<uint8_t>(len);
    fn(b, static_cast<uint16_t>(15 + len));
    c_watchOut.fetch_add(1);
}

bool same(const motion::NpcCombat& a, const motion::NpcCombat& b) {
    return a.combat == b.combat && a.guardZone == b.guardZone && a.guardStance == b.guardStance && a.atkZone == b.atkZone
        && a.block == b.block && a.opponentIsPlayer == b.opponentIsPlayer && a.opponentEid == b.opponentEid;
}

void put_read(uint8_t* out, const motion::NpcCombat& c) {
    out[0] = c.hasCa; out[1] = c.combat; out[2] = wire_zone(c.guardZone); out[3] = wire_zone(c.guardStance);
    out[4] = wire_zone(c.atkZone); out[5] = c.block; out[6] = c.opponentIsPlayer; out[7] = 0;
    std::memcpy(out + 8, &c.opponentEid, 4);
}

} // namespace

void set_combat_callback(CombatFn fn) { g_combatFn.store(fn); }

void note_figure_fight(uint32_t npcEid) {
    if (!npcEid) return;
    std::lock_guard<std::mutex> lk(g_figFightMu);
    if (g_figFight.size() > 256) g_figFight.clear();
    g_figFight[npcEid] = now_s();
}

uint8_t handle(const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    if (len < 1 || cap < 32) return kRBadRequest;
    const uint8_t op = body[0];
    const uint8_t* a = body + 1;
    const size_t n = len - 1;
    switch (op) {
    case kOpLeaveFight: {
        if (n != 4) return kRBadRequest;
        uint32_t eid = get_u32(a);
        const bool isPlayer = eid == 0;
        if (isPlayer) eid = player_eid();
        if (!hits::skirmish_ready()) { c_leaveFail.fetch_add(1); return kRUnarmed; }
        void* soul = hits::soul_of_eid(eid);
        if (!soul) { c_leaveFail.fetch_add(1); return kRNoActor; }
        uint64_t rv = 0;
        const bool ok = hits::skirmish_remove(soul, &rv);
        logf("WO132-LEAVEFIGHT eid=0x%X (%s) -> %s rv=0x%llX -- this body leaves its skirmish, the fight goes on",
             eid, isPlayer ? "the local player" : "a body", ok ? "removed" : "FAILED", static_cast<unsigned long long>(rv));
        // WO-154 3.3: nothing of the mod's keeps an NPC on it (a forced pair, a remembered threat, a queued switch)
        if (!isPlayer) kcdmp::wo136::forget_avatar(eid, "the avatar left its fight");
        if (isPlayer) local_player_left_fight("op 1");
        if (!ok) { c_leaveFail.fetch_add(1); return kRFailed; }
        c_leave.fetch_add(1);
        out[0] = static_cast<uint8_t>(rv & 0xFF);
        *outLen = 1;
        return kROk;
    }
    case kOpEngage: {
        if (n != 1 + 4 + sizeof(motion::State2) && n != 1 + 4 + sizeof(motion::State2) + 1 && n != 1 + 4 + sizeof(motion::State2) + 2) return kRBadRequest;
        bool on = a[0] != 0;
        // WO-187 A1: the agent's word that the HOST's NPC is within range of this player and targets him -- the copy here may lag behind it
        // (a chase); it is engaged up to kIntentRangeM by its own position
        const bool intent = n >= 1 + 4 + sizeof(motion::State2) + 1 && a[17] == 1;
        // WO-222 D (flee_live): the host's NPC flees -- still an enemy: in this player's fight, its local hits discarded, but no combat hold
        // (its combat mode is the host NPC's own: out of it, so it runs as the host's NPC runs), and up to kFleeRangeM
        const bool flee = n == 1 + 4 + sizeof(motion::State2) + 2 && a[18] == 1 && wo222::on(wo222::kBitFleeLive);
        const uint32_t eid = get_u32(a + 1);
        motion::State2 st{};
        std::memcpy(&st, a + 5, sizeof st);
        const double now = now_s();
        void* soul = hits::soul_of_eid(eid);
        if (!soul) { c_fail.fetch_add(1); return kRNoActor; }
        if (wo208::probe_only(eid)) return kRNoActor;   // WO-208 A.1: the probe's copy has one owner
        uint8_t first = 0, sk = 0;
        // Only a copy near this player engages it (15 m); a farther one is let go.
        float dist = -1;
        {
            float pp[3]{}, cp[3]{};
            void* pe = engine::entity_by_id(player_eid());
            void* ce = engine::entity_by_id(eid);
            if (pe && ce && npcdrive::entity_pos(pe, pp) && npcdrive::entity_pos(ce, cp)) {
                const float dx = pp[0] - cp[0], dy = pp[1] - cp[1], dz = pp[2] - cp[2];
                dist = std::sqrt(dx * dx + dy * dy + dz * dz);
            }
        }
        bool tooFar = on && (dist < 0 || dist > (flee ? kFleeRangeM : intent ? kIntentRangeM : kEngageRangeM));
        // WO-209 A (mp_copy_opponent_mirror): a copy the mirror holds in this player's fight (the host's NPC fights his figure) is never let
        // go for its distance -- adds only, never a removal; the fight's end (the host's NPC out of combat, dead) still releases it
        if (tooFar && is_engaged(eid) && wo209::mirror_holds_player(eid)) tooFar = false;
        if (tooFar) { on = false; c_far.fetch_add(1); }
        if (on && hits::scene_owned_eid(eid, "wo132-engage")) on = false;   // WO-174: a scripted brawl's copy never engages the player through the mod
        if (on && wo195::dead_gate(eid, "engage")) on = false;   // WO-195: a dead copy is never engaged again (an engage on it is an engage off)
        if (on && wo209::kuba_calm_copy(eid)) on = false;   // KUBA 14: its host NPC flees or cowers -- no fight here (an engage on it is an engage off)
        if (on) {
            if (!is_engaged(eid)) {
                first = 1;
                void* psoul = hits::soul_of_eid(player_eid());
                uint64_t rv = 0;
                if (psoul && hits::skirmish_add(soul, psoul, 1, &rv)) { sk = 1; c_engageSkirmish.fetch_add(1); }
                hits::discard_from(eid, true);
                g_engaged.push_back(eid);
                c_engageOn.fetch_add(1);
                logf("WO132-ENGAGE eid=0x%X on: skirmish vs the local player %s (rv=0x%llX); its local hits on the player are discarded",
                     eid, sk ? "added" : "NOT added", static_cast<unsigned long long>(rv));
            }
            if (flee) {
                motion::set_npc_engage(eid, false, nullptr, now);   // no combat hold: the host's NPC is out of combat mode while it flees
                if (std::find(g_fleeing.begin(), g_fleeing.end(), eid) == g_fleeing.end()) {
                    g_fleeing.push_back(eid);
                    c_fleeEngage.fetch_add(1);
                    // the copy's own fight stance goes too (its guard hold, the combat mode the mod held on it): the driver runs it as its host
                    // NPC runs (the bench: held in its stance, the run's requests left it standing and the writer pulled it 2-3 m at a time)
                    motion::drop_fight_holds(eid, "WO-222 D: its host NPC flees");
                    logf("WO222-FLEE eid=0x%X engaged as a fleeing enemy (%.1f m): in this player's fight, no combat hold -- it runs as its host NPC runs", eid, dist);
                }
            } else {
                for (auto it = g_fleeing.begin(); it != g_fleeing.end(); ++it) if (*it == eid) { g_fleeing.erase(it); break; }
                motion::set_npc_engage(eid, true, &st, now);
            }
        } else {
            for (auto it = g_fleeing.begin(); it != g_fleeing.end(); ++it) if (*it == eid) { g_fleeing.erase(it); break; }
            motion::set_npc_engage(eid, false, nullptr, now);
            if (is_engaged(eid)) {
                uint64_t rv = 0;
                sk = hits::skirmish_remove(soul, &rv) ? 1 : 0;
                hits::discard_from(eid, false);
                for (auto it = g_engaged.begin(); it != g_engaged.end(); ++it) if (*it == eid) { g_engaged.erase(it); break; }
                c_engageOff.fetch_add(1);
                logf("WO132-ENGAGE eid=0x%X off: combat hold released, skirmish %s", eid, sk ? "left" : "NOT left");
            }
        }
        out[0] = first; out[1] = sk;
        std::memcpy(out + 2, &dist, 4);
        *outLen = 6;
        return tooFar ? kRFar : kROk;
    }
    case kOpWatch: {
        if (n < 6 || n != static_cast<size_t>(6 + a[5]) || a[5] > 63) return kRBadRequest;
        const bool on = a[0] != 0;
        uint32_t eid = get_u32(a + 1);
        if (eid == 0) {
            char name[64]{};
            std::memcpy(name, a + 6, a[5]);
            eid = hits::eid_of_name(name);
            if (!eid) return kRNoActor;
        }
        std::memcpy(out, &eid, 4);
        *outLen = 4;
        for (auto it = g_watch.begin(); it != g_watch.end(); ++it)
            if (it->eid == eid) { if (!on) g_watch.erase(it); return kROk; }
        if (on) {
            if (g_watch.size() >= kMaxWatch) return kRFailed;
            g_watch.push_back({eid});
        }
        return kROk;
    }
    case kOpDiscard: {
        if (n != 5) return kRBadRequest;
        return hits::discard_from(get_u32(a + 1), a[0] != 0) ? kROk : kRFailed;
    }
    case kOpPlayerBlock: {
        if (n != 1) return kRBadRequest;
        const bool ok = motion::player_block(a[0] != 0);
        logf("WO132-CHECK player block %s -> %s", a[0] ? "on" : "off", ok ? "set" : "FAILED");
        return ok ? kROk : kRFailed;
    }
    case kOpTestFight: {
        // [npcEid:4][targetEid:4 (0 = the local player)][override:1]
        if (n != 9) return kRBadRequest;
        const uint32_t npc = get_u32(a);
        uint32_t tgt = get_u32(a + 4);
        if (!tgt) tgt = player_eid();
        void* ns = hits::soul_of_eid(npc);
        void* ts = hits::soul_of_eid(tgt);
        if (!ns || !ts) return kRNoActor;
        uint64_t rv = 0;
        const bool sk = hits::skirmish_add(ns, ts, a[8], &rv);
        const bool f = motion::test_fight(npc);
        bool have = false;
        for (auto& t : g_testFights) if (t.eid == npc) { t.until = now_s() + 300; have = true; }
        if (!have) g_testFights.push_back({npc, now_s() + 300});   // held for 5 min (re-asserted every 0.25 s)
        logf("WO132-CHECK test fight npc=0x%X target=0x%X: skirmish %s (override %u), combat+automation %s", npc, tgt, sk ? "added" : "NOT added", a[8], f ? "on" : "FAILED");
        return sk && f ? kROk : kRFailed;
    }
    case kOpRead: {
        if (n != 4) return kRBadRequest;
        uint32_t eid = get_u32(a);
        if (eid == 0) eid = player_eid();
        motion::NpcCombat c{};
        if (!motion::read_npc_combat(eid, &c)) return kRNoActor;
        put_read(out, c);
        *outLen = 12;
        return kROk;
    }
    case kOpHandOver: {
        if (n != 1) return kRBadRequest;
        out[0] = static_cast<uint8_t>(kcdmp::wo136::handover_fights(a[0] != 0, "live check"));
        *outLen = 1;
        return kROk;
    }
    case kOpAvatarSwing: {
        if (n != 4) return kRBadRequest;
        const uint32_t npc = kcdmp::wo136::avatar_swing(get_u32(a));
        std::memcpy(out, &npc, 4);
        *outLen = 4;
        return npc ? kROk : kRNoActor;
    }
    case kOpFights: {
        if (n != 1) return kRBadRequest;
        kcdmp::wo136::set_enabled(a[0] != 0);
        logf("WO136-FIGHTS %s -- the threat rule and the hand-over at the host's down", a[0] ? "on" : "off");
        return kROk;
    }
    case kOpSkirmishKeep: {
        if (n != 1) return kRBadRequest;
        kcdmp::wo136::set_skirmish_keep(a[0] != 0);
        logf("WO207-SKIRMISH-KEEP %s -- %s", a[0] ? "on" : "off",
             a[0] ? "a soul in a skirmish is never taken out of it to change its opponent (the add alone; a fighting NPC turns by its forced target)"
                  : "kept anyway: WO-210 E.6 took the leave out of every path (the add alone)");
        return kROk;
    }
    case kOpPlanInFight: {
        if (n != 1) return kRBadRequest;
        kcdmp::wo166::set_plan_in_fight(a[0] != 0);
        logf("WO207-PLAN-IN-FIGHT %s -- %s", a[0] ? "on" : "off",
             a[0] ? "a copy plans the local player's defence windows only while the engine has them in a skirmish fight"
                  : "planned whenever the copy's opponent is the player, as before");
        return kROk;
    }
    case kOpHostTarget: {
        if (n != 1) return kRBadRequest;
        kcdmp::wo136::set_host_target(a[0] != 0);
        logf("WO136-HOSTTARGET %s -- %s", a[0] ? "on" : "off",
             a[0] ? "a host blow frees an NPC from the mod's locks on an avatar; a guard fighting the host is never pulled onto one"
                  : "0.44.0: the mod's locks hold until the fight ends");
        return kROk;
    }
    case kOpPlayerFight: {
        if (n != 6) return kRBadRequest;
        const bool on = a[0] != 0;
        const uint32_t npc = get_u32(a + 1);
        if (!on) {
            const bool ok = motion::player_automation(false);
            logf("WO154-HOSTFIGHT off -- the host's combat automation %s", ok ? "OFF" : "off FAILED");
            g_playerFight = PlayerFight{};
            return ok ? kROk : kRFailed;
        }
        void* ps = hits::soul_of_eid(player_eid());
        void* ns = hits::soul_of_eid(npc);
        if (!ps || !ns) return kRNoActor;
        uint64_t rv = 0;
        const bool sk = hits::skirmish_add(ps, ns, 1, &rv);
        const bool au = motion::player_automation(true);
        const double secs = a[5] ? a[5] : 15;
        g_playerFight = PlayerFight{npc, now_s() + secs, now_s()};
        logf("WO154-HOSTFIGHT on npc=0x%X for %.0f s: skirmish %s, combat automation %s -- the engine fights for the host (live check; no input)",
             npc, secs, sk ? "added" : "NOT added", au ? "ON" : "FAILED");
        return au ? kROk : kRFailed;
    }
    case kOpHostThreat: {
        if (n != 5) return kRBadRequest;
        return kcdmp::wo136::test_host_threat(get_u32(a), a[4]) ? kROk : kRFailed;
    }
    case kOpStatus: {
        char t[480];
        int m = std::snprintf(t, sizeof(t),
            "wo132 far=%u leave=%u leave_fail=%u engage_on=%u engage_off=%u engage_skirmish=%u engaged=%zu watched=%zu watch_out=%u discard_eids=%d fail=%u skirmish=%s",
            c_far.load(), c_leave.load(), c_leaveFail.load(), c_engageOn.load(), c_engageOff.load(), c_engageSkirmish.load(), g_engaged.size(),
            g_watch.size(), c_watchOut.load(), hits::discard_count(), c_fail.load(), hits::skirmish_ready() ? "ready" : "no");
        if (m < 0) m = 0;
        if (static_cast<size_t>(m) < sizeof(t) - 2) { t[m++] = ' '; int k = kcdmp::wo136::status_text(t + m, static_cast<int>(sizeof(t)) - m); if (k > 0) m += k; if (m > static_cast<int>(sizeof(t)) - 1) m = static_cast<int>(sizeof(t)) - 1; }
        if (static_cast<size_t>(m) > cap) m = static_cast<int>(cap);
        std::memcpy(out, t, m);
        *outLen = static_cast<size_t>(m);
        return kROk;
    }
    default:
        return kRBadRequest;
    }
}

void tick() {
    const double now = now_s();
    kcdmp::wo136::tick();   // WO-136: queued hand-overs
    if (g_playerFight.npc) {   // WO-154 3.5 (live checks only): held, then given back
        if (now > g_playerFight.until || !engine::entity_by_id(g_playerFight.npc)) {
            const bool ok = motion::player_automation(false);
            logf("WO154-HOSTFIGHT npc=0x%X over -- the host's combat automation %s", g_playerFight.npc, ok ? "OFF" : "off FAILED");
            g_playerFight = PlayerFight{};
        } else if (now - g_playerFight.last >= 0.25) {
            g_playerFight.last = now;
            motion::NpcCombat c{};
            if (motion::read_npc_combat(player_eid(), &c) && !c.combat) motion::player_automation(true);
        }
    }
    for (auto it = g_testFights.begin(); it != g_testFights.end();) {
        if (now > it->until || !engine::entity_by_id(it->eid)) { it = g_testFights.erase(it); continue; }
        if (now - it->last >= 0.25) {
            it->last = now;
            motion::NpcCombat c{};
            if (motion::read_npc_combat(it->eid, &c) && !c.combat) motion::test_fight(it->eid);
        }
        ++it;
    }
    if (g_watch.empty()) return;
    if (now - g_lastSample < 0.1) return;
    g_lastSample = now;
    for (auto it = g_watch.begin(); it != g_watch.end();) {
        motion::NpcCombat c{};
        if (!motion::read_npc_combat(it->eid, &c)) {
            // The body is gone (unloaded, a load): a last "not in combat" and out.
            if (it->sent && it->last.combat) { motion::NpcCombat z{}; emit(it->eid, z); }
            it = g_watch.erase(it);
            continue;
        }
        // WO-147: a fight with an avatar reads combat=0 (combat mode is the player's fight's): its opponent keeps
        // the heartbeat too, or the joiner's engagement went stale after 3 s.
        const bool fighting = c.combat || c.opponentIsPlayer || c.opponentEid != 0;
        // WO-223 D: an NPC whose opponent is a partner's figure -- does the engine count it as in combat mode? (counted, read-only)
        if (!c.opponentIsPlayer && c.opponentEid != 0 && motion::is_avatar_eid(c.opponentEid)) wo223::note_figure_combat(c.combat);
        // WO-222 D (flee_live): a body that fought in the last two minutes -- anyone this game reads, or a joiner's figure, whose fight
        // reads no combat and no opponent here (WO-147; the bench's runner was such a body: its flight was never read) -- and is out of
        // the fight now is read for the game's own flee and surrender: the soul contexts its interrupts put on it (combat_flee,
        // crime_interruptFlee; combat_surrender, crime_interruptMercy). Alive, it is still an enemy, and the joiner's copy stays in his
        // fight. A villager fleeing a crime it never fought in is not. 2 Hz, main thread (the context manager has no lock: WO-68).
        if (fighting) { it->foughtAt = now; it->flee = false; }
        else {
            const double fa = figure_fight_at(it->eid);
            if (fa > it->foughtAt) it->foughtAt = fa;
        }
        if (!fighting && wo222::on(wo222::kBitFleeLive) && now - it->foughtAt < 120.0 && now - it->fleeReadAt >= 0.5) {
            it->fleeReadAt = now;
            // the game drops the contexts for moments inside one flight (the bench: 7 s between two flee interrupts while it ran on):
            // an enemy that fled within kFleeGraceS, alive and not fighting, still flees
            const int f = flee_now(it->eid);
            if (f == 1) it->fleeUntil = now + kFleeGraceS;
            it->flee = f == 1 || (f == 0 && now < it->fleeUntil);
        } else if (!wo222::on(wo222::kBitFleeLive)) it->flee = false;
        const bool changed = !it->sent || !same(c, it->last) || it->flee != it->lastFlee;
        const bool hb = (fighting || it->flee) && now - it->lastSent >= 1.0;
        if (changed || hb) {
            emit(it->eid, c, it->flee);
            if (it->flee != it->lastFlee) logf("WO222-FLEE npc eid=0x%X %s (the game's flee contexts on its soul) -- %s", it->eid, it->flee ? "flees" : "no longer flees",
                                               it->flee ? "still an enemy: its copies stay in the joiners' fights" : "its combat word goes as read");
            it->last = c; it->sent = true; it->lastSent = now; it->lastFlee = it->flee;
        }
        ++it;
    }
}

bool release_copy(uint32_t eid, const char* why) {
    motion::set_npc_engage(eid, false, nullptr, now_s());
    if (!is_engaged(eid)) return false;
    uint64_t rv = 0;
    void* soul = hits::soul_of_eid(eid);
    const bool sk = soul && hits::skirmish_remove(soul, &rv);
    hits::discard_from(eid, false);
    for (auto it = g_engaged.begin(); it != g_engaged.end(); ++it) if (*it == eid) { g_engaged.erase(it); break; }
    for (auto it = g_fleeing.begin(); it != g_fleeing.end(); ++it) if (*it == eid) { g_fleeing.erase(it); break; }
    c_engageOff.fetch_add(1);
    logf("WO132-ENGAGE eid=0x%X off: %s -- combat hold released, skirmish %s", eid, why ? why : "-", sk ? "left" : "NOT left");
    return true;
}

bool release_dead(uint32_t eid) { return release_copy(eid, "the copy is dead (WO-195)"); }

bool engaged(uint32_t eid) { return eid != 0 && is_engaged(eid); }

// WO-209 (d1-defence-early's joiner crash): the local player left his skirmish -- no copy is in his fight any more, whatever the mod held:
// every engagement ends here (no skirmish call: his side is gone already), so F.1 refuses him as an opponent until a copy is added to his
// new fight (the mirror's engage, op 2); the crash's copy had him written back after his respawn while the mod still counted it as held.
// rc4-c1x's joiner crash (CombatModule+0x8ff0a): his death's own leave (respawn.cpp) did not come here -- a copy kept as held from the
// old fight was never added to his new one, and its own attacks at him ran from the old skirmish.
void local_player_left_fight(const char* why) {
    if (g_engaged.empty() || !wo209::on(wo209rules::kBitOppMirror)) return;
    // KUBA 36: a copy in his local duel stays held -- its own brain fights him (letting it go cleared its target pin: it left combat)
    std::vector<uint32_t> kept;
    size_t n = 0;
    for (uint32_t e : g_engaged) {
        if (wo208::kuba_in_duel(e)) { kept.push_back(e); continue; }
        hits::discard_from(e, false); motion::set_npc_engage(e, false, nullptr, now_s()); ++n;
    }
    g_engaged.swap(kept);
    g_fleeing.clear();
    logf("WO209-ENGAGE the local player left his fight (%s): %zu copy/copies no longer held in it (re-added only by a new engage)%s",
         why ? why : "?", n, g_engaged.empty() ? "" : " -- the local duels' copies kept");
}

bool mirror_engage(uint32_t eid, float maxM, const char* why) {
    if (!eid) return false;
    if (is_engaged(eid)) return true;
    void* soul = hits::soul_of_eid(eid);
    void* psoul = hits::soul_of_eid(player_eid());
    if (!soul || !psoul) return false;
    if (hits::scene_owned_eid(eid, "wo209-mirror")) return false;   // WO-174: a scripted brawl's copy never engages the player through the mod
    if (wo195::dead_gate(eid, "engage")) return false;
    float pp[3]{}, cp[3]{};
    void* pe = engine::entity_by_id(player_eid());
    void* ce = engine::entity_by_id(eid);
    if (!pe || !ce || !npcdrive::entity_pos(pe, pp) || !npcdrive::entity_pos(ce, cp)) return false;
    const float dx = pp[0] - cp[0], dy = pp[1] - cp[1], dz = pp[2] - cp[2];
    const float dist = std::sqrt(dx * dx + dy * dy + dz * dz);
    if (dist > maxM) {
        // told once per copy every 10 s: a copy the mirror cannot take into his fight stays out of it (F.1 then refuses him as its target)
        static std::unordered_map<uint32_t, double> told;
        double& t = told.try_emplace(eid, -1e9).first->second;
        if (now_s() - t >= 10.0) { t = now_s(); logf("WO132-ENGAGE eid=0x%X NOT engaged (%s): the copy is %.1f m from the local player (the mirror engages within %.0f m)", eid, why ? why : "mirror", dist, maxM); }
        return false;
    }
    uint64_t rv = 0;
    const bool sk = hits::skirmish_add(soul, psoul, 1, &rv);
    if (sk) c_engageSkirmish.fetch_add(1);
    hits::discard_from(eid, true);
    g_engaged.push_back(eid);
    c_engageOn.fetch_add(1);
    logf("WO132-ENGAGE eid=0x%X on (%s, %.1f m): skirmish vs the local player %s (rv=0x%llX); its local hits on the player are discarded", eid,
         why ? why : "mirror", dist, sk ? "added" : "NOT added", static_cast<unsigned long long>(rv));
    return true;
}

void on_pipe_closed() {
    // Nothing drives the engaged copies any more: let them go (the Lua copy
    // guard gives the copies themselves back on its own agent-silent rule).
    const double now = now_s();
    for (uint32_t eid : g_engaged) {
        motion::set_npc_engage(eid, false, nullptr, now);
        uint64_t rv = 0;
        if (void* soul = hits::soul_of_eid(eid)) hits::skirmish_remove(soul, &rv);
        hits::discard_from(eid, false);
    }
    g_engaged.clear();
    g_watch.clear();
}

} // namespace kcdmp::wo132
