// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-225 Phase 2: a copy carries out the host's sit / lie order (carry_out.h). Main thread, except refuses_request (any thread).
//
// Engine calls made here, and where (the work order's audit): none directly. The wake and the freeze are WO-216 B's own console
// path (wh_ai_ResumeNPC / wh_ai_PauseNPC through IConsole::ExecuteString on the main thread, outside the fault guard: they may take an
// engine lock); a hidden holder's release is the same path (wh_ai_NPCStateResetElement); the soul contexts are WO-68's setter
// (C_ScriptContextManager::SetEntityContext, main thread, as PR11 33's duel mind writes them); the request gate answers inside the
// engine's own NPC-state request entry (wo143's detour), on whatever thread the engine asks from, reading two atomics only.

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include "carry_out.h"
#include "wo225.h"
#include "wo216.h"
#include "wo141.h"
#include "wo187.h"
#include "wo208.h"
#include "hits.h"
#include "engine.h"
#include "npc_drive.h"
#include "respawn_actions.h"
#include "script_context.h"
#include "log.h"
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <string>
#include <unordered_map>
#include <vector>

namespace kcdmp::carryout {

namespace {

// ---- the decisions blocked at their source: the game's own script contexts (Libs/Tables/ai/ScriptContext.xml) -------------------
struct Ctx { const char* name; const char* kind; };
const Ctx kBlock[] = {
    {"switch_disabledPerceptionReaction", "perception"}, {"switch_disabledHearingReaction", "perception"},
    {"switch_disabledInformationReaction", "perception"}, {"switch_disabledNearMissReaction", "perception"},
    {"crime_ignorePlayerPerception", "perception"},
    {"crime_doNotReactToEnemiesOnSight", "combat"}, {"combat_indifference", "combat"}, {"crime_ignoreCombat", "combat"},
    {"crime_ignoreCombatSounds", "combat"}, {"switch_disabledHitBehavioralReaction", "combat"},
    {"crime_disableReport", "crime"}, {"crime_disableCrimeInformationEmit", "crime"}, {"crime_suppressBehavioralReaction", "crime"},
    {"crime_ignoreThefts", "crime"}, {"crime_ignoreCorpses", "crime"}, {"crime_ignoreUnconsciousBodies", "crime"},
    {"crime_ignorePlayersDrawnWeapon", "crime"}, {"switch_disabledPickpocketReaction", "crime"},
    {"crime_ignoreNPCHitVolumes", "assault"}, {"crime_disableHitFromPlayerReaction", "assault"}, {"crime_ignorePlayersSounds", "assault"},
    {"crime_dontGreetPlayer", "bark"}, {"crime_suppressAllPlayerCollisionBarks", "bark"}, {"combat_disableAllSkirmishBarks", "bark"},
    {"crime_dontCommentPlayersHorse", "bark"}, {"crime_dontCommentPlayersDog", "bark"}, {"crime_suppressFightStartBark", "bark"},
};
constexpr int kBlockN = static_cast<int>(sizeof(kBlock) / sizeof(*kBlock));
static_assert(kBlockN <= 32, "the written set is a 32-bit mask");

enum class Step : uint8_t { Wake, Frozen, Awake, Stand };
const char* step_name(Step s) { switch (s) { case Step::Wake: return "sitting-down"; case Step::Frozen: return "frozen-seated"; case Step::Awake: return "held-awake"; case Step::Stand: return "standing-up"; } return "?"; }

struct Order {
    std::string name;
    uint64_t obj = 0, wuid = 0;
    int stance = 0;          // 1 sit, 2 lie
    Step step = Step::Wake;
    double since = 0, stepAt = 0, loopSince = -1, frozenAt = -1, hostSince = 0, lostSince = -1, diffSince = -1;
    uint32_t ctxWrote = 0;
    bool woken = false, ctxOn = false;
    int reapplied = 0;   // WO-141's apply asked again while the brain is up (0.3 s and 3 s after the wake)
    bool broughtNear = false; double nearAskAt = -1, lastApplyAt = -1e9;   // far from its seat: the writer brings it to its host NPC first
    int relost = 0;      // times its seat loop ended under the frozen brain during this order (each one a fresh order)
    float minObjM = -1;  // the nearest it has been to its seat or bed while woken (a walk away from it is not the order's)
};
std::unordered_map<uint32_t, Order> g_orders;            // eid -> its order (main thread)
std::unordered_map<uint32_t, double> g_coolUntil;        // eid -> no new order before
std::unordered_map<uint32_t, int> g_timeoutsOf;          // eid -> its timeouts in a row (the hold grows)
constexpr int kSlots = 16;
std::atomic<uint64_t> g_wuid[kSlots]{};                  // the woken copies' WUIDs (the gate reads these from any thread)
std::atomic<int> g_wuidN{0};
constexpr int kMaxAwake = 8;      // copies sitting down or standing up at once
constexpr int kMaxHeld = 32;      // copies held awake (their seat loop needs the brain) at once
constexpr float kWalkOffM = 2.0f;  // a woken copy this much farther from its seat or bed than its nearest: its own walk, frozen
std::atomic<uint32_t> c_walkedOff{0};
constexpr int kMaxRelost = 3;     // fresh orders for a copy whose seat loop ends under the frozen brain, per order
std::atomic<uint32_t> c_relostGiveUp{0};
constexpr uint32_t kPlayerEntity = 0x7777;
constexpr float kNearM = 80.0f;   // copies the local player could see (a seat far off waits until he comes)
constexpr float kFarM = 2.5f;     // farther from its seat than this (3D): brought to its host NPC before the order
constexpr float kFarBedM = 2.0f;  // ... from its bed
constexpr double kWakeTimeoutS = 8.0, kSeatedHoldS = 1.0, kFreezeWatchS = 3.0, kCoolS = 6.0, kHostSettleS = 1.0;

std::atomic<uint32_t> c_orders{0}, c_seated{0}, c_frozen{0}, c_heldAwake{0}, c_stands{0}, c_timeouts{0}, c_released{0}, c_leaks{0};
std::atomic<uint32_t> c_refused[4]{};                    // scheduler, quest, other own, (unused)
std::atomic<uint32_t> c_ctxWritten{0}, c_ctxFailed{0}, c_allowed{0}, c_broughtNear{0}, c_unloaded{0};
std::vector<double> g_seatLatency;                       // s from the order to seated (main thread; the bar's "within 3 s")

void slot_add(uint64_t w) {
    if (!w) return;
    for (auto& s : g_wuid) { uint64_t z = 0; if (s.compare_exchange_strong(z, w)) { g_wuidN.fetch_add(1); return; } }
}
void slot_remove(uint64_t w) {
    if (!w) return;
    for (auto& s : g_wuid) { uint64_t x = w; if (s.compare_exchange_strong(x, 0)) { g_wuidN.fetch_sub(1); return; } }
}

// the copy's own full body: 2 = a seat or bed loop (or a gesture, a dice reaction, a guest's call played over its seat), 1 = standing motion
// (the locomotion's idle or walk, a stand-up), 0 = empty (the bind pose: nothing on it), -1 = unread
int own_seat_state(uint32_t eid, char* fbName, size_t n) {
    wo187::ScopeInfo sc[16];
    const int cn = wo187::read_all_scopes(eid, sc, 16);
    if (fbName && n) std::snprintf(fbName, n, "unread");
    for (int i = 0; i < cn; ++i) {
        if (!sc[i].ok || std::strcmp(sc[i].name, "FullBody") != 0) continue;
        if (sc[i].empty) { if (fbName && n) std::snprintf(fbName, n, "empty"); return 0; }
        char f[96] = "";
        wo208::fragment_name_of(eid, sc[i].frag, f, sizeof f);
        if (fbName && n) std::snprintf(fbName, n, "%s", f);
        static const char* const kStand[] = {"MotionIdle", "MotionMovement", "MotionTurn", "IdleToMove", "MoveToIdle", "StandUp", "GetUp", "Combat"};
        for (const char* k : kStand) if (std::strncmp(f, k, std::strlen(k)) == 0) return 1;
        return 2;
    }
    return -1;
}
bool own_seat_loop(uint32_t eid, char* fbName, size_t n) { return own_seat_state(eid, fbName, n) == 2; }

void contexts(uint32_t eid, Order& o, bool on) {
    void* soul = engine::entity_by_id(eid) ? hits::soul_of_eid(eid) : nullptr;
    if (!soul) return;
    if (on) {
        if (o.ctxOn) return;
        int ok = 0, already = 0, bad = 0;
        std::string failed;
        for (int i = 0; i < kBlockN; ++i) {
            const int r = sctx::set_soul_context_quiet(soul, kBlock[i].name, true);
            if (r == 1) { o.ctxWrote |= 1u << i; ++ok; } else if (r == 0) ++already; else { ++bad; if (failed.size() < 200) { failed += ' '; failed += kBlock[i].name; } }
        }
        o.ctxOn = true;
        c_ctxWritten.fetch_add(static_cast<uint32_t>(ok)); c_ctxFailed.fetch_add(static_cast<uint32_t>(bad));
        const uint32_t k = c_orders.load();
        if (k <= 30) logf("W225-CARRY npc=%s its own decisions blocked: %d context(s) written, %d already so, %d failed%s", o.name.c_str(), ok, already, bad, failed.c_str());
        return;
    }
    if (!o.ctxOn) return;
    for (int i = 0; i < kBlockN; ++i) if (o.ctxWrote & (1u << i)) sctx::set_soul_context_quiet(soul, kBlock[i].name, false);
    o.ctxWrote = 0; o.ctxOn = false;
}

void wake(uint32_t eid, Order& o, double now, const char* why) {
    contexts(eid, o, true);                      // blocked BEFORE the brain runs a single frame
    if (!o.woken) { slot_add(o.wuid); o.woken = true; }
    wo216::order_wake(eid, o.name.c_str());
    o.stepAt = now;
    const uint32_t k = c_orders.load();
    if (k <= 200 || k % 50 == 0) logf("W225-CARRY npc=%s woken for the host's order (%s, %s obj=%016llX) [n=%u]", o.name.c_str(), why,
                                     o.stance == 2 ? "lie" : "sit", static_cast<unsigned long long>(o.obj), k);
}

void freeze(uint32_t eid, Order& o, double now, const char* why) {
    wo216::order_freeze(eid, o.name.c_str());
    if (o.woken) { slot_remove(o.wuid); o.woken = false; }
    contexts(eid, o, false);
    o.frozenAt = now;
    logf("W225-CARRY npc=%s frozen again (%s) after %.1f s awake", o.name.c_str(), why, now - o.stepAt);
}

void end_order(uint32_t eid, std::unordered_map<uint32_t, Order>::iterator it, double now, const char* why) {
    Order& o = it->second;
    if (o.woken) freeze(eid, o, now, why);
    contexts(eid, o, false);
    auto cu = g_coolUntil.find(eid);
    if (cu == g_coolUntil.end() || cu->second < now + 2.0) g_coolUntil[eid] = now + 2.0;   // a timeout's longer hold stays
    g_orders.erase(it);
}

} // namespace

bool ordered(uint32_t eid) { const auto it = g_orders.find(eid); return it != g_orders.end() && it->second.woken; }
bool ordered_name(const char* name) {
    if (!name) return false;
    for (const auto& kv : g_orders) if (kv.second.woken && _stricmp(kv.second.name.c_str(), name) == 0) return true;
    return false;
}

bool any_woken() { return g_wuidN.load(std::memory_order_relaxed) > 0; }

bool refuses_request(uint64_t npcWuid, const char* requester) {
    if (!npcWuid || !requester || g_wuidN.load(std::memory_order_relaxed) <= 0) return false;
    bool mine = false;
    for (const auto& s : g_wuid) if (s.load(std::memory_order_relaxed) == npcWuid) { mine = true; break; }
    if (!mine) return false;
    if (!std::strstr(requester, "(NPC)")) {   // not its own brain's (the mod's own "KCDMP ..." requests, the engine's own): let through, counted
        const uint32_t a = c_allowed.fetch_add(1, std::memory_order_relaxed) + 1;
        if (a <= 30 || a % 200 == 0) logf("W225-CARRY a woken copy's request let through (%.160s) -- not its own brain's [n=%u]", requester, a);
        return false;
    }
    const int kind = std::strstr(requester, "scheduler") ? 0 : (std::strstr(requester, "uest") ? 1 : 2);
    const uint32_t k = c_refused[kind].fetch_add(1, std::memory_order_relaxed) + 1;
    if (k <= 30 || k % 200 == 0)
        logf("W225-CARRY a woken copy's own %s asked for a state change (%.160s) -- refused the engine's own way [n=%u]",
             kind == 0 ? "schedule" : kind == 1 ? "quest job" : "brain", requester, k);
    return true;
}

void tick(double now) {
    static double s_at = 0;
    if (now - s_at < 0.25) return;
    s_at = now;
    const bool on = wo225::on(wo225::kBitCarryOut) && wo225::role() == 2;
    if (!on) {
        for (auto it = g_orders.begin(); it != g_orders.end();) { const uint32_t e = it->first; auto nx = std::next(it); end_order(e, it, now, "the switch is off"); it = nx; }
        return;
    }
    float pp[3]{};
    void* pe = engine::entity_by_id(kPlayerEntity);
    const bool havePlayer = pe && engine::entity_world_pos(pe, pp);
    npcdrive::BoundBody bb[256];
    const int nb = npcdrive::bound_bodies(bb, 256);
    int awake = 0, held = 0;   // the cap counts the copies in transition (sitting down, standing up); a held-awake copy is steady
    for (const auto& kv : g_orders) if (kv.second.woken) { if (kv.second.step == Step::Awake) ++held; else ++awake; }
    for (int i = 0; i < nb; ++i) {
        const uint32_t eid = bb[i].eid;
        void* e = engine::entity_by_id(eid);
        if (!e) continue;
        const char* nm = engine::entity_name(e);
        if (!nm || !*nm || std::strncmp(nm, "kcd2mp_", 7) == 0) continue;
        int hostStance = 0; uint64_t hostObj = 0;
        const bool hostSeat = wo141::desired_seat(nm, &hostStance, &hostObj) && hostStance > 0 && hostObj != 0;
        int ownSt = 0;
        const uint64_t ownObj = wo141::object_stance_obj(eid, &ownSt);
        auto it = g_orders.find(eid);
        if (it == g_orders.end()) {
            if (!hostSeat || wo208::pr11_in_duel(eid)) continue;
            float cp[3]{};
            if (!havePlayer || !engine::entity_world_pos(e, cp) || (cp[0] - pp[0]) * (cp[0] - pp[0]) + (cp[1] - pp[1]) * (cp[1] - pp[1]) > kNearM * kNearM) continue;
            char fb[96];
            const bool loop = own_seat_loop(eid, fb, sizeof fb);
            if (ownObj == hostObj && loop) continue;                                  // seated there, its own loop plays: nothing to order
            auto cu = g_coolUntil.find(eid);
            if (cu != g_coolUntil.end() && now < cu->second) continue;
            if (awake >= kMaxAwake || held >= kMaxHeld) continue;
            Order o;
            o.name = nm; o.obj = hostObj; o.stance = hostStance; o.since = now; o.hostSince = now;
            uint64_t w = 0; int st = -1, mask = -1;
            if (!actions::brain_state(e, &w, &st, &mask) || !w) { g_coolUntil[eid] = now + kCoolS; continue; }
            o.wuid = w;
            // 1. a hidden local body on this machine that holds the object gives it up first
            if (ownObj != hostObj && wo216::release_hidden_holder(hostObj, eid)) c_released.fetch_add(1);
            c_orders.fetch_add(1);
            auto res = g_orders.emplace(eid, std::move(o));
            wake(eid, res.first->second, now, ownObj == hostObj ? "on its seat, its loop not playing" : "its host NPC sits there");
            ++awake;
            continue;
        }
        Order& o = it->second;
        // the host's activity must have left the order for kHostSettleS before it is a stand-up (a guest's activity flickers between
        // its drinks: the bench saw a copy stood up and sat again 4 s later)
        const bool sameNow = hostSeat && hostObj == o.obj;
        if (sameNow) o.diffSince = -1; else if (o.diffSince < 0) o.diffSince = now;
        const bool sameOrder = sameNow || now - o.diffSince < kHostSettleS;
        char fb[96];
        const bool loop = own_seat_loop(eid, fb, sizeof fb);
        switch (o.step) {
            case Step::Wake:
                if (!sameOrder) { o.step = Step::Stand; o.stepAt = now; break; }
                // the order itself: WO-141 puts its NPC state on that object -- asked again now that the brain is up (the planner refuses a
                // seat to a suspended body), and once more at 3 s
                {
                    // a copy far from its seat or bed (the writer was held off it for the activity): brought to its host NPC first -- the
                    // planner never puts a body into a bed across the room
                    float cp[3]{}, op[3]{};
                    void* oe = engine::entity_by_guid(o.obj);
                    const bool havePos = engine::entity_world_pos(e, cp) && oe && engine::entity_world_pos(oe, op);
                    // in 3D: a bed upstairs over a copy standing on the floor below is far (the first bed orders were refused so)
                    const float dObj = havePos ? std::sqrt((cp[0] - op[0]) * (cp[0] - op[0]) + (cp[1] - op[1]) * (cp[1] - op[1]) + (cp[2] - op[2]) * (cp[2] - op[2])) : 0.0f;
                    if (havePos && dObj > (o.stance == 2 ? kFarBedM : kFarM) && o.reapplied == 0 && !o.broughtNear) {
                        if (o.nearAskAt < 0) {
                            o.nearAskAt = now; wo141::order_hold(o.name.c_str(), false); c_broughtNear.fetch_add(1);
                            logf("W225-CARRY npc=%s %.1f m from its %s -- the writer brings it to its host NPC first", o.name.c_str(), dObj, o.stance == 2 ? "bed" : "seat");
                        }
                        if (now - o.nearAskAt < 4.0) break;   // not yet: the order waits for it (4 s at most)
                    }
                    if (o.nearAskAt >= 0 && !o.broughtNear) { o.broughtNear = true; wo141::order_hold(o.name.c_str(), true); }
                    // a woken copy walking AWAY from its seat or bed is its own brain (an in-flight walk it took up again at the wake --
                    // the bench: 9 m in 8 s): not the order's. Frozen at once, counted as a decision caught.
                    if (havePos) {
                        if (o.minObjM < 0 || dObj < o.minObjM) o.minObjM = dObj;
                        else if (dObj > o.minObjM + kWalkOffM) {
                            c_walkedOff.fetch_add(1);
                            logf("W225-CARRY npc=%s walked %.1f m away from its %s while woken (its own brain) -- frozen at once", o.name.c_str(),
                                 dObj - o.minObjM, o.stance == 2 ? "bed" : "seat");
                            int& n = g_timeoutsOf[eid];
                            n = n < 4 ? n + 1 : 4;
                            g_coolUntil[eid] = now + kCoolS * static_cast<double>(1 << (n - 1));
                            end_order(eid, it, now, "walked off on its own");
                            continue;
                        }
                    }
                }
                // the order: that exact object, the game's own way, while the brain is up -- 0.3 s after the wake, then again every 0.8 s
                // while its own state is not on it (the planner refuses a first ask now and then; the bench's slow sit-downs were the 3 s retry)
                if ((o.reapplied == 0 && now - o.stepAt >= 0.3) || (o.reapplied > 0 && o.reapplied < 7 && ownObj != o.obj && now - o.lastApplyAt >= 0.8)) {
                    wo141::order_apply(o.name.c_str(), false);
                    ++o.reapplied; o.lastApplyAt = now;
                    if (o.reapplied == 1) o.stepAt = std::max(o.stepAt, now - 0.3);   // the timeout counts from the order, not from the walk
                }
                if (ownObj == o.obj && loop) {
                    if (o.loopSince < 0) o.loopSince = now;
                    if (now - o.loopSince >= kSeatedHoldS) {
                        c_seated.fetch_add(1);
                        g_timeoutsOf.erase(eid);
                        if (g_seatLatency.size() < 4096) g_seatLatency.push_back(o.loopSince - o.since);
                        freeze(eid, o, now, "seated, its own loop plays");
                        o.step = Step::Frozen; o.stepAt = now;
                        c_frozen.fetch_add(1);
                    }
                } else o.loopSince = -1;
                if (o.step == Step::Wake && o.loopSince < 0 && now - o.stepAt > kWakeTimeoutS) {   // never while its seat is being confirmed
                    c_timeouts.fetch_add(1);
                    {
                        float cp[3]{}, op[3]{};
                        void* oe = engine::entity_by_guid(o.obj);
                        const bool hp = engine::entity_world_pos(e, cp) && oe && engine::entity_world_pos(oe, op);
                        const float d3 = hp ? std::sqrt((cp[0] - op[0]) * (cp[0] - op[0]) + (cp[1] - op[1]) * (cp[1] - op[1]) + (cp[2] - op[2]) * (cp[2] - op[2])) : -1.0f;
                        logf("W225-CARRY npc=%s not seated after %.0f s (its own object %016llX, full body %s; the %s %s, %.1f m) -- given up, frozen; the writer "
                             "places it at its host NPC meanwhile", o.name.c_str(), kWakeTimeoutS, static_cast<unsigned long long>(ownObj), fb, o.stance == 2 ? "bed" : "seat",
                             oe ? "resolves here" : "is NOT loaded here", d3);
                        if (!oe) c_unloaded.fetch_add(1);
                        wo141::order_unplaceable(o.name.c_str(), o.obj);   // not held off it for a seat it cannot have: it stands where its host NPC is
                    }
                    {   // a growing hold after each timeout of this copy (6, 12, 24 s ...; the bench's long sit-downs were a flat 20 s)
                        int& n = g_timeoutsOf[eid];
                        n = n < 4 ? n + 1 : 4;
                        g_coolUntil[eid] = now + kCoolS * static_cast<double>(1 << (n - 1));
                    }
                    end_order(eid, it, now, "timed out");
                    continue;
                }
                break;
            case Step::Frozen:
                if (!sameOrder) { o.step = Step::Stand; o.stepAt = now; wake(eid, o, now, "its host NPC stood up"); c_stands.fetch_add(1); break; }
                if (loop || own_seat_state(eid, nullptr, 0) < 0) { o.lostSince = -1; break; }   // seated (a gesture over it too), or unread
                if (o.lostSince < 0) o.lostSince = now;
                if (now - o.lostSince >= 0.75) {
                    // the loop did not hold under the frozen brain (the bench: a copy stood up 10-40 s after its freeze while its host NPC
                    // stayed seated). Held awake until its host NPC stood, its brain walked it off (WO-225's first runs: 2 minutes, 25 m,
                    // playing other guests' parts), so: the same order once more -- woken, sat down, frozen -- at most kMaxRelost times
                    if (o.relost >= kMaxRelost) {
                        c_relostGiveUp.fetch_add(1);
                        logf("W225-CARRY npc=%s its seat loop ended under the frozen brain again (%d orders) -- left frozen, the writer places it",
                             o.name.c_str(), o.relost + 1);
                        int& n = g_timeoutsOf[eid];
                        n = n < 4 ? n + 1 : 4;
                        g_coolUntil[eid] = now + kCoolS * static_cast<double>(1 << (n - 1));
                        end_order(eid, it, now, "its loop does not hold");
                        continue;
                    }
                    ++o.relost;
                    c_heldAwake.fetch_add(1);
                    logf("W225-CARRY npc=%s its seat loop ended under the frozen brain %.1f s after the freeze (full body %s) -- the order again (%d)",
                         o.name.c_str(), now - o.frozenAt, fb, o.relost);
                    o.step = Step::Wake; o.stepAt = now; o.since = now; o.loopSince = -1; o.lostSince = -1;
                    o.reapplied = 0; o.broughtNear = false; o.nearAskAt = -1; o.lastApplyAt = -1e9;
                    wake(eid, o, now, "its seat loop ended under the frozen brain");
                }
                break;
            case Step::Awake:
                if (!sameOrder) { o.step = Step::Stand; o.stepAt = now; c_stands.fetch_add(1); }
                break;
            case Step::Stand:
                if (!o.woken) { wake(eid, o, now, "its host NPC stood up"); o.reapplied = 0; }
                if (o.reapplied == 0 && now - o.stepAt >= 0.3) { wo141::order_apply(o.name.c_str(), !hostSeat); o.reapplied = 1; }   // the stand-up's order
                if (ownObj != o.obj || now - o.stepAt > kWakeTimeoutS) {
                    end_order(eid, it, now, ownObj != o.obj ? "stood up, off the seat" : "stand timed out");
                    continue;
                }
                break;
        }
    }
    // orders whose copy is no longer bound
    for (auto it = g_orders.begin(); it != g_orders.end();) {
        if (!npcdrive::is_bound_eid(it->first)) { const uint32_t e = it->first; auto nx = std::next(it); end_order(e, it, now, "unbound"); it = nx; }
        else ++it;
    }
    // the named failure: a copy WO-216 still sees awake as ordered while no order here holds it
    c_leaks.store(wo216::ordered_without_order(), std::memory_order_relaxed);
}

int status(char* out, int n) {
    int awake = 0, held = 0;
    for (const auto& kv : g_orders) { if (kv.second.woken) ++awake; if (kv.second.step == Step::Awake) ++held; }
    int within3 = 0;
    for (double s : g_seatLatency) if (s <= 3.0) ++within3;
    uint32_t ehTried = 0, ehTaken = 0;
    wo141::order_hand_counts(&ehTried, &ehTaken);
    return std::snprintf(out, static_cast<size_t>(n),
                         "orders=%u empty_hands_retry=%u/%u brought_near_first=%u seated=%u (within 3 s %d of %zu) frozen_again=%u loop_lost_ordered_again=%u gave_up=%u (held now %d) stand_orders=%u timeouts=%u hidden_holders_released=%u "
                         "objects_not_loaded_here=%u awake_now=%d | blocked: schedule=%u quest=%u brain=%u let_through_not_its_brain=%u contexts_written=%u failed=%u | caught: walked_off=%u | LEAK awake_without_order=%u",
                         c_orders.load(), ehTaken, ehTried, c_broughtNear.load(), c_seated.load(), within3, g_seatLatency.size(), c_frozen.load(), c_heldAwake.load(), c_relostGiveUp.load(), held, c_stands.load(),
                         c_timeouts.load(), c_released.load(), c_unloaded.load(), awake, c_refused[0].load(), c_refused[1].load(), c_refused[2].load(), c_allowed.load(), c_ctxWritten.load(),
                         c_ctxFailed.load(), c_walkedOff.load(), c_leaks.load());
}

} // namespace kcdmp::carryout
