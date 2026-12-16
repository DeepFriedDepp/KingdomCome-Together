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
#include "wo226.h"
#include "wo228.h"
#include "wo216.h"
#include "wo216_rules.h"
#include "wo215.h"
#include "wo141.h"
#include "wo143.h"
#include "npcstate.h"
#include "wo187.h"
#include "wo208.h"
#include "wo208_rules.h"
#include "talk_hold.h"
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
    double offSince = -1, placeAt = -1e9;   // WO-226 work: off its host NPC's place since; the writer was last given it then
    int places = 0;
    bool transitWaited = false;
    int reworks = 0;     // WO-226 seat_work: times this seated order was given again because its host NPC took up or put down a work
    bool rework = false; // ...and it is being carried out now (frozen when its own state holds the work, or after kWorkTimeoutS as it is)
    double workCheckAt = -1e9, workDiffSince = -1;
    float minObjM = -1;  // the nearest it has been to its seat or bed while woken (a walk away from it is not the order's)
    bool forceStand = false;   // WO-226: its host NPC's body is getting up before its activity line says so -- the stand-up's order
    // WO-226 Phase 2 (mp_w226_work): the order is a WORK at an object -- the host NPC's object use, seated (the seat rule's order, with
    // the work and its tools) or standing (the work rule's own, below)
    bool work = false;
    bool toolsFallback = false;   // this order's work found no way in here (two orders): its tools alone from now on
    std::string workName;
    int tools = 0;             // wo141::work_tools at the last ask: 0 none, 1 owned, 2 one still on its way
    double toolsAskAt = -1e9, checkAt = -1e9, okSince = -1;
    bool placed = false;       // its own NPC state held the work when it was frozen (else: its tools alone, the work by the host's rows)
};
std::unordered_map<uint32_t, Order> g_orders;            // eid -> its order (main thread)
std::unordered_map<uint32_t, Order> g_probe;             // eid -> a copy the research probe holds awake (the tick leaves it alone)
std::unordered_map<uint32_t, Order> g_work;              // eid -> its standing work order (WO-226 Phase 2; main thread)
std::unordered_map<uint32_t, double> g_coolUntil;        // eid -> no new order before
std::unordered_map<uint32_t, int> g_timeoutsOf;          // eid -> its timeouts in a row (the hold grows)
// 96 since WO-228 (16 before): 8 copies under a seat order, 32 held awake, the working ones, and -- new -- each frozen copy's place kept
// for the half second or more until its pause is in effect. A full list left a woken copy WITHOUT its guards, silently (the bench's
// stress: about one freeze in ten); a list that is full all the same is counted and logged (c_slotFull).
constexpr int kSlots = 96;
std::atomic<uint32_t> c_slotFull{0};
std::atomic<uint64_t> g_slowWuid{0};                     // a held copy the game has not suspended kSlowS after its pause (the gates say what its subbrains do)
constexpr double kSlowS = 3.0, kSlowAfterS = 6.0;        // watched from 3 s after the pause until 6 s after the guards went
double g_slowClearAt = 0; uint32_t g_slowEid = 0; std::string g_slowName;   // main thread
std::atomic<uint64_t> g_wuid[kSlots]{};                  // the woken copies' WUIDs (the gate reads these from any thread)
std::atomic<int> g_wuidN{0};
constexpr int kMaxAwake = 8;      // copies sitting down or standing up at once
// WO-228: the copies frozen in the last kRecentS seconds, for the gates' counters only (wo226_sched.cpp counts an update of such a
// copy's schedule or tree in its RUNNING state: the resume of a tree right before its pause tears it down). Nothing acts on it.
constexpr double kRecentS = 2.0;
std::atomic<uint64_t> g_recent[kSlots]{};
std::atomic<int> g_recentN{0};
double g_recentUntil[kSlots] = {};                       // main thread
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
std::atomic<uint32_t> c_adopted{0};   // WO-226 field fix 4: seat orders whose loaded state took the place the copy sat on
std::atomic<uint32_t> c_refused[4]{};                    // scheduler, quest, other own, (unused)
std::atomic<uint32_t> c_ctxWritten{0}, c_ctxFailed{0}, c_allowed{0}, c_broughtNear{0}, c_unloaded{0};
// WO-226 field fix 4 (mp_w226_seat_object): the seat order's churn.
//  * a seat or bed the planner will not give this copy (the order timed out on it) is given up ONCE for that sitting: not ordered again
//    until its host NPC's activity names another object (or kGaveUpForS passes). 0.65.6 asked again after 6, 12, 24, 48 s for as long as
//    the host's NPC sat there -- the bench: nine give-ups on one basket weaver in six minutes.
//  * a frozen copy whose seat loop ends because its host NPC is GETTING UP (the host's body plays its stand-up or walks, the activity line
//    still naming the seat for a moment) gets the stand-up's order, not the seat's again (0.65.6 counted each as an order given again:
//    39 of the bench's 77).
struct GaveUp { uint64_t obj = 0; double at = 0, diffSince = -1; };
std::unordered_map<uint32_t, GaveUp> g_gaveUp;          // eid -> the object its order last timed out on (main thread)
constexpr double kGaveUpForS = 300.0, kGaveUpSettleS = 5.0;   // the sitting is over once the activity has named something else this long
std::atomic<uint32_t> c_gaveUpHeld{0}, c_hostLeft{0}, c_notHere{0}, c_hostAway{0};
// the host's NPC is not AT the seat its activity line names: its stream puts the copy this far from the object while the writer is not
// held off it (the bench, run p1b-on: copies 5-8 m from "their" seat, ordered to it again -- the line was behind the body)
constexpr float kAwayM = 3.5f;
float dist3(const float a[3], const float b[3]) {
    return std::sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
}
// the copy follows its host NPC's stream (not held off, a fresh sample) and stands over kAwayM from this object: metres, else -1
std::atomic<uint32_t> c_w233HostAtSeat{0};
float stream_away_m(const npcdrive::BoundBody& b, void* copy, uint64_t objGuid) {
    if (b.held || b.streamAgeS < 0 || b.streamAgeS > 2.0) return -1.0f;
    float cp[3]{}, op[3]{};
    void* oe = engine::entity_by_guid(objGuid);
    if (!oe || !engine::entity_world_pos(copy, cp) || !engine::entity_world_pos(oe, op)) return -1.0f;
    const float d = dist3(cp, op);
    // WO-233 (w233_seat_host): "the copy is far, so its host NPC is not there yet" is read from the host NPC's own newest sample. Bench
    // p2-kj4 (03:12:47-55): Klara's host NPC sat on her seat at 03:12:46.9; her copy stood 36 m off (put there on the joiner while its
    // conversation's scene ended), the writer held off it -- and this rule waited for the stream to bring it: no order for 8.3 s, the
    // copy 36 m from her place at the after-talk's first line. The order's own step brings a far copy to its host NPC first.
    if (d > kAwayM && wo225::on(wo225::kBitW233SeatHost) && b.haveHost && dist3(b.hostPos, op) <= kAwayM) {
        const uint32_t k = c_w233HostAtSeat.fetch_add(1, std::memory_order_relaxed) + 1;
        if (k <= 40 || k % 200 == 0)
            logf("W233-SEATHOST npc=%s its host NPC is at its seat (%.1f m) while the copy stands %.1f m off it: the order goes (its step brings the copy) [n=%u]",
                 engine::entity_name(copy) ? engine::entity_name(copy) : "?", dist3(b.hostPos, op), d, k);
        return -1.0f;
    }
    return d > kAwayM ? d : -1.0f;
}
std::unordered_map<uint32_t, uint64_t> g_notHere;       // eid -> the host's object that does not exist in this game (said once; main thread)
bool leaving_name(const char* f) {
    return f && (std::strstr(f, "StandUp") || std::strstr(f, "GetUp") || std::strstr(f, "IdleToMove") || std::strstr(f, "MotionMovement") ||
                 std::strstr(f, "MotionTurn"));
}
// the host NPC's own body (the owner's last word of it), else the copy's (under the frozen brain it plays the host's stream)
bool host_leaving(uint32_t eid, const char* copyBody, char* what, size_t n) {
    uint8_t cls = 0; uint32_t frag = 0;
    char hn[96] = "";
    if (wo208::host_fullbody(eid, &cls, &frag) && wo208::fragment_name_of(eid, frag, hn, sizeof hn) && hn[0]) {
        std::snprintf(what, n, "%s", hn);
        // the host's own body standing idle is off the seat too (the copy's own idle is not: that is its loop lost under the frozen brain)
        return leaving_name(hn) || std::strncmp(hn, "MotionIdle", 10) == 0 || std::strncmp(hn, "MoveToIdle", 10) == 0;
    }
    std::snprintf(what, n, "%s", copyBody ? copyBody : "?");
    return leaving_name(copyBody);
}
std::vector<double> g_seatLatency;                       // s from the order to seated (main thread; the bar's "within 3 s")

void recent_add(uint64_t w, double now) {
    if (!w) return;
    int free = -1;
    for (int i = 0; i < kSlots; ++i) {
        const uint64_t x = g_recent[i].load(std::memory_order_relaxed);
        if (x == w) { g_recentUntil[i] = now + kRecentS; return; }
        if (!x && free < 0) free = i;
    }
    if (free < 0) return;
    g_recentUntil[free] = now + kRecentS;
    g_recent[free].store(w, std::memory_order_relaxed);
    g_recentN.fetch_add(1, std::memory_order_relaxed);
}
void recent_tick(double now) {
    for (int i = 0; i < kSlots; ++i)
        if (g_recent[i].load(std::memory_order_relaxed) && now >= g_recentUntil[i]) { g_recent[i].store(0, std::memory_order_relaxed); g_recentN.fetch_sub(1, std::memory_order_relaxed); }
}

void slot_add(uint64_t w) {
    if (!w) return;
    for (auto& s : g_wuid) if (s.load(std::memory_order_relaxed) == w) return;   // listed already: never two places for one copy
    for (auto& s : g_wuid) { uint64_t z = 0; if (s.compare_exchange_strong(z, w)) { g_wuidN.fetch_add(1); return; } }
    const uint32_t k = c_slotFull.fetch_add(1, std::memory_order_relaxed) + 1;
    if (k <= 20 || k % 200 == 0) logf("W228-HOLD the list of guarded copies is full (%d): a woken copy (wuid %016llX) is NOT guarded [n=%u]", kSlots,
                                      static_cast<unsigned long long>(w), k);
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

// ---- WO-228 (mp_w228_freeze_hold): a frozen copy keeps its guards until its pause has been GIVEN ---------------------------------
// A freeze is a QUEUED pause: wo216's b_actions gives the console command on B's next tick, which is the frame after (B's tick runs
// before this one). Up to 0.66.0 the copy's three guards -- its decisions' contexts, its schedule's skip (wo226_sched.cpp) and its
// refused requests (both read the WUID slot) -- were dropped in freeze() itself. The copy's own brain then had one AI update with
// everything free: its scheduler, not run for the whole order, started what it wanted (a seat, a drink, a work), and the pause
// suspended that behaviour tree in the middle of its start. The engine's own line for it is "Node status inconsistency. Can't update
// suspended node!" on the scheduler's tree; two crash reports of this WO's bench are the AI update that followed such a pause, in
// freed memory. Now the guards go when the pause is in effect (wo216_rules.h hold_guards: given, and -- with mp_w228_tree_quiet's
// gates, which let the game carry a pause out under the guards -- the game's own state byte says Suspended) or when the body is
// gone; a time after the freeze at the latest (counted).
// The twin (the switch off) drops them in freeze() as before.
struct Held { uint64_t wuid = 0; uint32_t ctxWrote = 0, updatesAtGiven = 0; bool slot = false; double at = 0, givenAt = -1; std::string name; };
std::unordered_map<uint32_t, Held> g_held;               // eid -> the guards a frozen copy still has (main thread)
std::atomic<uint32_t> c_heldFreezes{0}, c_heldReleased{0}, c_heldTimeouts{0}, c_heldTaken{0}, c_heldGone{0}, c_heldSuspending{0};
double g_heldMaxS = 0;

// a copy woken again before its last freeze's pause was given: its guards pass to the new order (no gap, no second slot)
void held_take(uint32_t eid, Order& o) {
    const auto it = g_held.find(eid);
    if (it == g_held.end()) return;
    Held& h = it->second;
    o.ctxWrote |= h.ctxWrote;                    // still written: the new order's to take back
    if (h.slot) { if (!o.woken && o.wuid == h.wuid) o.woken = true; else slot_remove(h.wuid); }
    if (g_slowWuid.load(std::memory_order_relaxed) == h.wuid && g_slowClearAt <= 0) { g_slowClearAt = -1; g_slowEid = eid; g_slowName = h.name; }   // set from the clock in tick()
    g_held.erase(it);
    c_heldTaken.fetch_add(1, std::memory_order_relaxed);
}

void held_tick(double now) {
    for (auto it = g_held.begin(); it != g_held.end();) {
        Held& h = it->second;
        const uint32_t eid = it->first;
        const bool gone = !engine::entity_by_id(eid);
        const bool given = gone || wo216::pause_given(eid);
        if (given && h.givenAt < 0) { h.givenAt = now; h.updatesAtGiven = wo215::ai_updates(); }
        const bool needSusp = wo228::on(wo228::kBitTreeQuiet) && wo215::ai_updates() != 0;   // the update's entry is ours: its count is real
        bool susp = false; int gst = -2, gmask = -2;
        if (!gone && needSusp && given && now - h.givenAt >= wo216rules::kHoldAfterS) {
            uint64_t w = 0;
            susp = actions::brain_state(engine::entity_by_id(eid), &w, &gst, &gmask) && gst == 2;   // the game's own word: 2 = Suspended
        }
        if (wo216rules::hold_guards(gone, now - h.at, given ? now - h.givenAt : -1.0, needSusp, susp, given ? wo215::ai_updates() - h.updatesAtGiven : 0)) {
            if (needSusp && given && !susp && now - h.givenAt >= kSlowS && !g_slowWuid.load(std::memory_order_relaxed)) { g_slowClearAt = 0; g_slowWuid.store(h.wuid, std::memory_order_relaxed); }
            ++it; continue;
        }
        const bool inEffect = gone || (given && (!needSusp || susp));
        if (g_slowWuid.load(std::memory_order_relaxed) == h.wuid && g_slowClearAt <= 0) { g_slowClearAt = now + kSlowAfterS; g_slowEid = eid; g_slowName = h.name; }
        if (h.slot) slot_remove(h.wuid);
        if (!gone) recent_add(h.wuid, now);   // the counters watch it for kRecentS more: what its subbrains do once the guards are off
        if (!gone && h.ctxWrote) {
            if (void* soul = hits::soul_of_eid(eid))
                for (int i = 0; i < kBlockN; ++i) if (h.ctxWrote & (1u << i)) sctx::set_soul_context_quiet(soul, kBlock[i].name, false);
        }
        if (now - h.at > g_heldMaxS) g_heldMaxS = now - h.at;
        if (gone) c_heldGone.fetch_add(1, std::memory_order_relaxed);
        if (!inEffect) {
            const uint32_t k = c_heldTimeouts.fetch_add(1, std::memory_order_relaxed) + 1;
            if (given && gst == 1) c_heldSuspending.fetch_add(1, std::memory_order_relaxed);
            if (k <= 40 || k % 100 == 0) logf("W228-HOLD npc=%s its pause was not %s within %.1f s of the freeze -- its guards go now%s "
                                              "(the game's state %d, contexts %02X; given %.1f s ago, %u AI updates since) [n=%u]", h.name.c_str(),
                                              given ? "in effect (the game does not say Suspended)" : "given", now - h.at,
                                              given && gst == 1 ? ": the game has taken the pause and is still suspending the copy (W228-SLOW says which of its parts)" : ", as 0.66.0 dropped them",
                                              gst, static_cast<unsigned>(gmask) & 0xFF, given ? now - h.givenAt : -1.0, given ? wo215::ai_updates() - h.updatesAtGiven : 0, k);
        }
        const uint32_t r = c_heldReleased.fetch_add(1, std::memory_order_relaxed) + 1;
        if (r <= 10 || r % 200 == 0) logf("W228-HOLD npc=%s its guards dropped %.0f ms after the freeze, the pause %s [n=%u]", h.name.c_str(), (now - h.at) * 1000.0,
                                          gone ? "moot (the body is gone)" : !given ? "NOT given" : needSusp ? (susp ? "in effect (Suspended)" : "given, NOT in effect") : "given", r);
        it = g_held.erase(it);
    }
}

void wake(uint32_t eid, Order& o, double now, const char* why) {
    held_take(eid, o);
    contexts(eid, o, true);                      // blocked BEFORE the brain runs a single frame
    if (!o.woken) { slot_add(o.wuid); o.woken = true; }
    wo216::order_wake(eid, o.name.c_str());
    o.stepAt = now;
    const uint32_t k = c_orders.load();
    if (k <= 200 || k % 50 == 0) logf("W225-CARRY npc=%s woken for the host's order (%s, %s%s obj=%016llX) [n=%u]", o.name.c_str(), why,
                                     o.stance == 2 ? "lie" : o.stance == 1 ? "sit" : "work ", o.work ? o.workName.c_str() : "",
                                     static_cast<unsigned long long>(o.obj), k);
}

void freeze(uint32_t eid, Order& o, double now, const char* why) {
    wo216::order_freeze(eid, o.name.c_str());
    recent_add(o.wuid, now);
    if (wo228::on(wo228::kBitFreezeHold) && (o.woken || o.ctxOn)) {   // the guards stay until the queued pause has been given (held_tick)
        Held& h = g_held[eid];
        if (h.slot) slot_remove(h.wuid);         // never two slots for one copy
        h.slot = o.woken; h.wuid = o.wuid; h.ctxWrote |= o.ctxWrote; h.at = now; h.givenAt = -1; h.name = o.name;
        o.woken = false; o.ctxWrote = 0; o.ctxOn = false;
        c_heldFreezes.fetch_add(1, std::memory_order_relaxed);
    } else {
        if (o.woken) { slot_remove(o.wuid); o.woken = false; }
        contexts(eid, o, false);
    }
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

// ---- WO-228 (mp_w228_talk_keep): a copy in a conversation here is the conversation's ----------------------------------------------
// The joiner's talk wakes the copy's whole brain: the game's own dialogue needs its dialogue part updated, its decisions its own,
// and no pause under it. An order of the host's does the three opposite things -- it blocks the copy's decisions, holds its
// behaviour parts back (the dialogue one among them, since mp_w228_tree_quiet) and ends in a freeze -- and up to here the order
// rules did not read the conversation's word: on this WO's bench an order woke and froze the copy 0.1-0.8 s after the talk's ask in
// 2 of the 10 joiner talks that were "not taken" (started the game's forced way instead: no choices shown, the partner not told).
// Here: a copy the conversation holds is given no order; an order on it is given up WITHOUT a freeze (its guards off, a pause still
// queued taken back); a frozen copy's kept guards go at once. When the conversation ends the rules above see the copy as any other.
std::atomic<uint32_t> c_talkSkipped{0}, c_talkOrders{0}, c_talkHeld{0};
bool talk_takes(uint32_t eid, double now) {
    if (!wo228::on(wo228::kBitTalkKeep) || !talkhold::holds(eid, talkhold::Lane::Order)) return false;
    auto give_up = [&](std::unordered_map<uint32_t, Order>& m, const char* kind) {
        const auto it = m.find(eid);
        if (it == m.end()) return;
        Order& o = it->second;
        held_take(eid, o);                           // a freeze's kept guards pass to the order, and go with it below
        const bool wasAwake = o.woken;
        if (o.woken) { slot_remove(o.wuid); o.woken = false; }
        o.ctxOn = o.ctxOn || o.ctxWrote != 0;
        contexts(eid, o, false);
        wo216::order_drop(eid);
        const uint32_t k = c_talkOrders.fetch_add(1, std::memory_order_relaxed) + 1;
        if (k <= 40 || k % 50 == 0) logf("W228-TALK npc=%s is in a conversation here: its %s order (%s) is given up, no freeze -- its guards are off, the conversation has its brain [n=%u]",
                                         o.name.c_str(), kind, wasAwake ? "awake" : step_name(o.step), k);
        m.erase(it);
        g_coolUntil[eid] = std::max(g_coolUntil[eid], now + 2.0);
    };
    give_up(g_orders, "seat");
    give_up(g_work, "work");
    if (const auto h = g_held.find(eid); h != g_held.end()) {   // frozen a moment ago, its guards still kept: off now
        Held& hd = h->second;
        if (hd.slot) slot_remove(hd.wuid);
        if (hd.ctxWrote)
            if (void* soul = hits::soul_of_eid(eid))
                for (int i = 0; i < kBlockN; ++i) if (hd.ctxWrote & (1u << i)) sctx::set_soul_context_quiet(soul, kBlock[i].name, false);
        const uint32_t k = c_talkHeld.fetch_add(1, std::memory_order_relaxed) + 1;
        if (k <= 40 || k % 50 == 0) logf("W228-TALK npc=%s is in a conversation here %.0f ms after its freeze: the guards kept for the freeze are off now [n=%u]", hd.name.c_str(), (now - hd.at) * 1000.0, k);
        wo216::order_drop(eid);
        g_held.erase(h);
    }
    c_talkSkipped.fetch_add(1, std::memory_order_relaxed);
    return true;
}

} // namespace

bool ordered(uint32_t eid) {
    const auto it = g_orders.find(eid);
    if (it != g_orders.end() && it->second.woken) return true;
    if (!g_work.empty()) { const auto w = g_work.find(eid); if (w != g_work.end() && w->second.woken) return true; }
    return !g_probe.empty() && g_probe.count(eid) != 0;
}
bool ordered_name(const char* name) {
    if (!name) return false;
    for (const auto& kv : g_orders) if (kv.second.woken && _stricmp(kv.second.name.c_str(), name) == 0) return true;
    for (const auto& kv : g_work) if (kv.second.woken && _stricmp(kv.second.name.c_str(), name) == 0) return true;
    return false;
}

bool any_woken() { return g_wuidN.load(std::memory_order_relaxed) > 0; }
uint64_t slow_wuid() { return g_slowWuid.load(std::memory_order_relaxed); }
bool any_recent() { return g_recentN.load(std::memory_order_relaxed) > 0; }
bool recent_wuid(uint64_t npcWuid) {
    if (!npcWuid || g_recentN.load(std::memory_order_relaxed) <= 0) return false;
    for (const auto& s : g_recent) if (s.load(std::memory_order_relaxed) == npcWuid) return true;
    return false;
}

bool woken_wuid(uint64_t npcWuid) {
    if (!npcWuid || g_wuidN.load(std::memory_order_relaxed) <= 0) return false;
    for (const auto& s : g_wuid) if (s.load(std::memory_order_relaxed) == npcWuid) return true;
    return false;
}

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

// ---- WO-226 Phase 2 (mp_w226_work): work at an object ------------------------------------------------------------------------------
// The host's NPC works at something (the game's "unstance": forging, stirring a pot, sweeping, weaving): its copy gets that one order --
// that work, at that object, with the tools its host NPC holds -- its brain awake only for it, every own decision blocked as for a seat,
// and frozen again when its own NPC state holds the work and the tools (or, where this game's planner has no way into the work for a
// copy, when it holds the tools: the work's movement is then the host's own animation, as before). The order follows the host: a
// changed work or a tool taken up or put down is a new order; the work over is the order to put the tools away.
// Seated work (a weaver on her bench) is the seat rule's order, given with the work and its tools (Order::work).
namespace {
// postures and waits the activity line also names as object uses: not work, never ordered here
bool work_name(const char* un) {
    if (!un || !*un) return false;
    static const char* const kNot[] = {"ingameDialogPose", "waiting_", "Leaning", "LookingAround", "guard", "animal_", "horse_", "dog_", "seller", "bartender_talk",
                                       "Pillory", "Beggar", "Flee", "Pray", "camper_snooze", "guest_", "housekeeper_eat", "housekeeper_sunbathing",
                                       "Alerted", "AngryIdle", "dialog", "Dialog", "combat", "Combat", "drunk", "sleep", "Sleep", "corpse", "dead"};
    for (const char* k : kNot) if (std::strncmp(un, k, std::strlen(k)) == 0) return false;
    return true;
}
// WO-226 seat_work: on a seat every work of the game is unaligned and needs no location object (79 rows of its table) -- the kind its
// planner takes from a copy. Ordered with the seat: a doze, a meal, the sewing; never a conversation's pose, a quest's or the dice.
bool seated_work_name(const char* un) {
    if (!un || !*un) return false;
    if (work_name(un)) return true;
    if (!wo226::on(wo226::kBitSeatWork)) return false;
    static const char* const kYes[] = {"camper_snooze", "guest_eating", "housekeeper_eat", "housekeeper_sunbathing"};
    for (const char* k : kYes) if (std::strncmp(un, k, std::strlen(k)) == 0) return true;
    return false;
}
// A re-order the planner carries out is done in 1.3-4.2 s (a doze, the sun); one it refuses from the seat (the spindle, the scribe's
// writing: "exec 0") kept the brain awake the whole timeout, three times a sitting. So: a short timeout of its own, and a work
// refused once from the seat is not ordered on a seat again this session (its copy sits as it sat).
constexpr int kMaxRework = 8;
constexpr double kReworkTimeoutS = 6.0;
std::unordered_map<std::string, int> g_seatRefused;   // main thread
std::unordered_map<std::string, int> g_seatWorkTimedOut;   // a seated work's name -> orders of seat AND work that never seated a copy (main thread)
std::atomic<uint32_t> c_reworks{0}, c_reworkPlaced{0}, c_reworkAsIs{0};
struct WorkSeen { std::string name; double since = 0, checkAt = -1e9; };
std::unordered_map<uint32_t, WorkSeen> g_workSeen;      // eid -> the host NPC's work as last seen (its settle time; main thread)
std::unordered_map<uint32_t, double> g_workCool;        // eid -> no new work order before
std::unordered_map<uint32_t, int> g_workTimeoutsOf;     // eid -> its work orders' timeouts in a row (the hold grows: 30 s, 1, 2, 4, 8 min)
std::unordered_map<std::string, int> g_noPlan;          // a work's name -> orders this game's planner took no way into (1: tools only from now on)
constexpr double kWorkTimeoutS = 14.0, kWorkReapplyS = 2.5, kToolsWaitS = 5.0, kWorkCoolS = 30.0, kWorkCheckS = 1.0, kWorkNeedS = 0.7;
// The order's form (the host's capture, run c12: the game's own work node asks "RightHand Req item class <hammer>; Unstance <work> at
// <object>, hand items invalid" as a state-change REQUEST; probe run c13: asked that way the planner takes the order for a copy -- it
// walks for its tool -- where the load's fast-forward finds "no path from actions" for the same state). 1: the game's own request, the
// tools by their class, a clean state; 0: 0.65.6's form (the load's fast-forward naming an item). The bench's env picks the other.
int work_form() {
    static const int v = [] { char b[8] = ""; return GetEnvironmentVariableA("KCDMP_TEST_W226_WORKFORM", b, sizeof b) && b[0] == '1' ? 1 : 0; }();   // 0 until the request form is proven on the bench
    return v;
}
constexpr double kWorkReqTimeoutS = 32.0, kWorkReqAgainS = 9.0;   // a request walks to its tool and plays the work's own way in
std::unordered_map<uint32_t, double> g_walkUntil;      // research: a probe's own request is given the same room (eid -> until)
constexpr int kWorkMaxApplies = 4;
// A tool order wakes the brain for about a second and loads its state: given inside a transition of the host's (the smith walking from
// the anvil to the fire, a C_CallbackAction) it cut the copy's transition short -- the copy heated 2.4 m from the fire for the rest of
// the loop (run c28: place 12 %, 97-100 % without the orders). So (1) a tool order waits for the host's loop (at most kTransitWaitS:
// the smith's walk from the anvil to the fire takes 16 s, and an order after 8 s of it left the copy standing idle for the other 8
// -- run c30; the hammer carried to the fire and put away there is the smaller fault),
// and (2) a frozen working copy more than kWorkPlaceM from its host NPC's place for kWorkPlaceS while its host NPC plays a loop is
// taken there by the position writer (at most kWorkMaxPlaces times an order, kWorkPlaceAgainS apart).
constexpr double kTransitWaitS = 20.0, kWorkPlaceS = 1.5, kWorkPlaceAgainS = 6.0, kWorkPlaceForS = 1.5;
constexpr float kWorkPlaceM = 0.35f;
constexpr int kWorkMaxPlaces = 6;
std::atomic<uint32_t> c_workTransitWaits{0}, c_workPlaces{0};
bool host_in_transition(uint32_t eid) {
    uint8_t c = 0; uint32_t f = 0;
    return wo208::host_fullbody(eid, &c, &f) && c == wo208rules::kClsCallback;
}
bool host_in_loop(uint32_t eid) {
    uint8_t c = 0; uint32_t f = 0;
    return wo208::host_fullbody(eid, &c, &f) && c == wo208rules::kClsIdleState;
}
std::atomic<uint32_t> c_workOrders{0}, c_workPlaced{0}, c_workTools{0}, c_workAgain{0}, c_workEnded{0}, c_workTimeouts{0}, c_workApplies{0},
                      c_workSeatOrders{0}, c_workNoPlan{0}, c_workToolsWaited{0}, c_workSeatAlone{0};

// one body's two orders without the work are enough (WO-226 c30: the smith's hammer came 8 s late twice a session while the second
// failure of each of its works was being collected; a work wrongly marked is still shown by the host's animation, with its tool)
bool no_plan(const char* un) { const auto it = g_noPlan.find(un); return it != g_noPlan.end() && it->second >= 1; }

void end_work(uint32_t eid, std::unordered_map<uint32_t, Order>::iterator it, double now, const char* why) {
    Order& o = it->second;
    if (o.woken) freeze(eid, o, now, why);
    contexts(eid, o, false);
    g_work.erase(it);
}

// One bound body: true when it is the work rule's now (the seat rule leaves it alone this tick).
bool work_body(uint32_t eid, void* e, const char* nm, bool hostSeat, bool seatOrder, bool nearBy, double now, int& awake) {
    const bool on = wo226::on(wo226::kBitWork);
    auto it = g_work.find(eid);
    if (!on && it == g_work.end()) return false;
    char hw[64] = "";
    uint64_t hobj = 0; int hst = 0;
    const bool hostWork = on && !hostSeat && wo141::desired_work(nm, hw, sizeof hw, &hobj, &hst) && hst == 0 && work_name(hw);
    if (it == g_work.end()) {
        if (!hostWork) { if (!g_workSeen.empty()) g_workSeen.erase(eid); return false; }
        if (seatOrder || !nearBy || wo208::pr11_in_duel(eid)) return false;
        WorkSeen& seen = g_workSeen[eid];
        if (seen.name != hw) { seen.name = hw; seen.since = now; return false; }
        if (now - seen.since < kHostSettleS || now - seen.checkAt < kWorkCheckS) return false;
        seen.checkAt = now;
        if (const auto cu = g_workCool.find(eid); cu != g_workCool.end() && now < cu->second) return false;
        char ow[64] = ""; uint64_t oobj = 0;
        const bool sameWork = wo141::own_work(eid, ow, sizeof ow, &oobj) && std::strcmp(ow, hw) == 0;
        const int hm = wo141::work_hands_match(nm);
        if (hm != 0 && (sameWork || no_plan(hw))) return false;      // it works as its host NPC does (or as far as it can here)
        if (awake >= kMaxAwake) return false;
        Order o;
        o.name = nm; o.obj = hobj; o.stance = 0; o.since = now; o.hostSince = now; o.work = true; o.workName = hw;
        uint64_t w = 0; int st = -1, mask = -1;
        if (!actions::brain_state(e, &w, &st, &mask) || !w) { g_workCool[eid] = now + kCoolS; return false; }
        o.wuid = w;
        c_orders.fetch_add(1);
        const uint32_t k = c_workOrders.fetch_add(1) + 1;
        auto res = g_work.emplace(eid, std::move(o));
        wake(eid, res.first->second, now, hm == 0 ? "its host NPC's tools" : "its host NPC works there");
        if (k <= 60 || k % 50 == 0)
            logf("W226-WORK npc=%s ordered: %s at %016llX (its own state: %s, hands %s) [n=%u]", nm, hw, static_cast<unsigned long long>(hobj),
                 sameWork ? "the same work" : (ow[0] ? ow : "no work"), hm == 0 ? "differ" : hm > 0 ? "the same" : "not known", k);
        ++awake;
        return true;
    }
    Order& o = it->second;
    if (!on || hostSeat || seatOrder) { end_work(eid, it, now, !on ? "the switch is off" : "its host NPC sat down: the seat's order"); return false; }
    // where the copy stands against the order, read at most once a second (the tools' read asks the item manager)
    char ow[64] = ""; uint64_t oobj = 0;
    const bool ownWork = wo141::own_work(eid, ow, sizeof ow, &oobj);
    const bool sameWork = hostWork ? (ownWork && std::strcmp(ow, hw) == 0) : !ownWork;
    const bool toolsOnly = hostWork && (no_plan(hw) || o.toolsFallback);
    switch (o.step) {
        case Step::Wake: {
            if (o.reapplied == 0 && now - o.toolsAskAt >= 1.0) {
                o.toolsAskAt = now;
                const int was = o.tools;
                o.tools = wo141::work_tools(nm);
                if (o.tools == 2 && was != 2) c_workToolsWaited.fetch_add(1, std::memory_order_relaxed);
            }
            const bool byReq = work_form() == 1 && !toolsOnly;
            const bool waitTools = !byReq && o.reapplied == 0 && o.tools == 2 && now - o.stepAt < kToolsWaitS;
            if (!waitTools && o.reapplied < kWorkMaxApplies && !(byReq && wo143::shot_in_flight(eid)) &&
                ((o.reapplied == 0 && now - o.stepAt >= 0.3) || (o.reapplied > 0 && now - o.lastApplyAt >= (byReq ? kWorkReqAgainS : kWorkReapplyS)))) {
                const int hm = o.reapplied > 0 ? wo141::work_hands_match(nm) : 0;
                if (!(o.reapplied > 0 && hm != 0 && (sameWork || toolsOnly))) {
                    char t[400] = "";
                    int r = 0;
                    if (byReq) {   // as the game's own node asks it
                        const int was = wo141::set_loaded_mode(1);
                        wo141::set_hand_by_class(true);
                        wo143::set_request_refill(true);
                        r = wo141::order_work(nm, true, true, t, sizeof t);
                        wo143::set_request_refill(false);
                        wo141::set_hand_by_class(false);
                        wo141::set_loaded_mode(was);
                    } else r = wo141::order_work(nm, false, true, t, sizeof t, toolsOnly);
                    ++o.reapplied; o.lastApplyAt = now;
                    if (o.reapplied == 1) o.stepAt = std::max(o.stepAt, now - 0.3);   // the timeout counts from the order
                    const uint32_t k = c_workApplies.fetch_add(1, std::memory_order_relaxed) + 1;
                    if (k <= 120 || k % 50 == 0) logf("W226-WORK npc=%s order %d%s: %s [%d] [n=%u]", nm, o.reapplied, toolsOnly ? " (its tools alone)" : "", t, r, k);
                }
            }
            if (o.reapplied > 0 && now - o.checkAt >= 0.5) {
                o.checkAt = now;
                const int hm = wo141::work_hands_match(nm);
                bool done = hm != 0 && (sameWork || toolsOnly);
                // its own state still does not hold the work after two orders: this game's planner has no way into that work for a copy
                // (run c14: an object use done ALIGNED at a location object -- a forge, a hearth, a chopping block, a fence -- finds "no
                // path from actions" even asked alone from an empty state) -- its tools alone from now on (the planner's own taking of an
                // item of the copy's), the work shown by the host's own animation, as the stream already plays it
                if (!done && hostWork && !sameWork && !toolsOnly && o.reapplied >= 2 && now - o.lastApplyAt >= 2.0) {
                    int& n = g_noPlan[hw];
                    if (++n == 1) {
                        c_workNoPlan.fetch_add(1, std::memory_order_relaxed);
                        logf("W226-WORK the work '%s' is not one this game's planner gives a copy (two orders, its own state without "
                             "the work): from now on its tools alone are ordered and the work is shown by the host's own animation", hw);
                    }
                    if (hm != 0) done = true;                    // its hands are its host NPC's already
                    else { o.toolsFallback = true; o.reapplied = 0; o.lastApplyAt = -1e9; o.stepAt = now; o.toolsAskAt = -1e9; }   // its tools alone, this order's second half
                }
                if (done) { if (o.okSince < 0) o.okSince = now; } else o.okSince = -1;
                if (done && now - o.okSince >= 0.5) {
                    o.placed = hostWork && sameWork;
                    (o.placed ? c_workPlaced : c_workTools).fetch_add(1, std::memory_order_relaxed);
                    const uint32_t k = c_workPlaced.load() + c_workTools.load();
                    if (k <= 120 || k % 50 == 0)
                        logf("W226-WORK npc=%s %s after %.1f s and %d order(s): %s", nm, !hostWork ? "its work is over, its hands as its host NPC's" :
                             o.placed ? "works as its host NPC does (its own state holds the work)" : "holds its host NPC's tools (the work by the host's animation)",
                             now - o.since, o.reapplied, hostWork ? hw : "-");
                    freeze(eid, o, now, o.placed ? "at its work" : "its tools in hand");
                    c_frozen.fetch_add(1);
                    if (!g_workTimeoutsOf.empty()) g_workTimeoutsOf.erase(eid);
                    if (!hostWork) { c_workEnded.fetch_add(1, std::memory_order_relaxed); g_work.erase(it); return true; }
                    o.step = Step::Frozen; o.stepAt = now; o.diffSince = -1; o.okSince = -1;
                    break;
                }
            }
            if (now - o.stepAt > (byReq ? kWorkReqTimeoutS : kWorkTimeoutS)) {
                const uint32_t k = c_workTimeouts.fetch_add(1, std::memory_order_relaxed) + 1;
                char own[300] = "";
                wo141::own_state_text(eid, own, sizeof own);
                if (k <= 60 || k % 50 == 0)
                    logf("W226-WORK npc=%s not at its order after %.0f s and %d order(s) (the host's work %s; its own state '%s') -- frozen as it is, "
                         "not ordered again for %.0f s or more [n=%u]", nm, byReq ? kWorkReqTimeoutS : kWorkTimeoutS, o.reapplied, hostWork ? hw : "over", own, kWorkCoolS, k);
                {
                    int& n = g_workTimeoutsOf[eid];
                    n = n < 5 ? n + 1 : 5;
                    g_workCool[eid] = now + kWorkCoolS * static_cast<double>(1 << (n - 1));
                }
                end_work(eid, it, now, "work order timed out");
                return true;
            }
            break;
        }
        case Step::Frozen: {
            if (now - o.checkAt < kWorkCheckS) break;
            o.checkAt = now;
            const int hm = wo141::work_hands_match(nm);
            const bool need = hm == 0 || (!sameWork && !toolsOnly);
            // (2) off its host NPC's place while both play the loop: the writer takes it there
            if (hostWork && o.places < kWorkMaxPlaces && host_in_loop(eid)) {
                npcdrive::HitCheck hc{};
                const bool off = npcdrive::hit_check(nm, &hc) && hc.bound && hc.ageS >= 0 && hc.distM > kWorkPlaceM && hc.distM < 4.0f;
                if (!off) o.offSince = -1;
                else if (o.offSince < 0) o.offSince = now;
                else if (now - o.offSince >= kWorkPlaceS && now - o.placeAt >= kWorkPlaceAgainS) {
                    o.placeAt = now; o.offSince = -1; ++o.places;
                    npcdrive::work_place(eid, kWorkPlaceForS);
                    const uint32_t k = c_workPlaces.fetch_add(1, std::memory_order_relaxed) + 1;
                    if (k <= 80 || k % 50 == 0)
                        logf("W226-WORK npc=%s works %.2f m from its host NPC's place (the host's NPC in its loop): the writer takes it there (%d of %d this "
                             "order) [n=%u]", nm, hc.distM, o.places, kWorkMaxPlaces, k);
                }
            } else o.offSince = -1;
            if (!need) {
                o.diffSince = -1;
                if (!hostWork) { c_workEnded.fetch_add(1, std::memory_order_relaxed); g_work.erase(it); return true; }   // nothing of the order is left on it
                break;
            }
            if (o.diffSince < 0) o.diffSince = now;
            if (now - o.diffSince < kWorkNeedS || awake >= kMaxAwake) break;
            // (1) the host's NPC is between two loops: the order waits for the loop
            if (hostWork && now - o.diffSince < kTransitWaitS && host_in_transition(eid)) {
                if (!o.transitWaited) { o.transitWaited = true; c_workTransitWaits.fetch_add(1, std::memory_order_relaxed); }
                break;
            }
            o.transitWaited = false;
            // the host's NPC changed its work or its tools (or stopped): the next order
            c_workAgain.fetch_add(1, std::memory_order_relaxed);
            o.step = Step::Wake; o.since = now; o.reapplied = 0; o.lastApplyAt = -1e9; o.toolsAskAt = -1e9; o.okSince = -1; o.tools = 0;
            if (hostWork && o.workName != hw) o.toolsFallback = false;   // another work: its own try
            if (hostWork) { o.workName = hw; o.obj = hobj; }
            wake(eid, o, now, !hostWork ? "its host NPC's work is over" : hm == 0 ? "its host NPC's tools changed" : "its host NPC's work changed");
            ++awake;
            break;
        }
        default: break;
    }
    return true;
}

}   // namespace
// main thread (the stream's drift rule): this copy is on its way into its work order -- the planner's own walk to its tool and back is
// not a drift from its host NPC's place; the order's own timeout bounds it
bool work_walk(uint32_t eid) {
    if (const auto it = g_work.find(eid); it != g_work.end() && it->second.step == Step::Wake && it->second.reapplied > 0 && work_form() == 1) return true;
    if (!g_walkUntil.empty()) {
        if (const auto w = g_walkUntil.find(eid); w != g_walkUntil.end()) { if (npcdrive::now_s() < w->second) return true; g_walkUntil.erase(w); }
    }
    return false;
}
namespace {
int work_status(char* out, int n) {
    int awake = 0, frozen = 0;
    for (const auto& kv : g_work) { if (kv.second.woken) ++awake; else ++frozen; }
    std::string np;
    for (const auto& kv : g_noPlan) if (kv.second >= 1 && np.size() < 300) { np += np.empty() ? "" : ","; np += kv.first; }
    return std::snprintf(out, static_cast<size_t>(n),
                         "work=%d orders=%u (again for a changed work or tool %u) own_state_holds_the_work=%u tools_alone=%u work_over=%u timeouts=%u "
                         "order_asks=%u seated_work_orders=%u waited_for_tools=%u awake_now=%d at_work_frozen_now=%d works_the_planner_gives_no_copy=%u [%s] "
                         "seat_work=%d taken_up_or_put_down=%u carried=%u frozen_as_it_sat=%u | tool_orders_that_waited_for_the_loop=%u taken_to_its_place=%u "
                         "seat_alone_after_a_refused_work=%u",
                         wo226::on(wo226::kBitWork) ? 1 : 0, c_workOrders.load(), c_workAgain.load(), c_workPlaced.load(), c_workTools.load(), c_workEnded.load(),
                         c_workTimeouts.load(), c_workApplies.load(), c_workSeatOrders.load(), c_workToolsWaited.load(), awake, frozen, c_workNoPlan.load(), np.c_str(),
                         wo226::on(wo226::kBitSeatWork) ? 1 : 0, c_reworks.load(), c_reworkPlaced.load(), c_reworkAsIs.load(), c_workTransitWaits.load(),
                         c_workPlaces.load(), c_workSeatAlone.load());
}
const bool kRegWork = wo226::add_status("Phase 2 work", &work_status);
} // namespace

struct Watch { std::string name; double until = 0, nextAt = 0, scopesAt = 0; };
std::vector<Watch> g_watch;   // research, main thread: probe mode 12
// research, read-only (main thread): every scope of the body with what plays on it, its queued actions, and (a copy) what its host NPC's
// full body plays as the stream gave it -- why an action of ours waits in the queue (the cook's "Cooking": installed, never started)
void watch_scopes(const char* name) {
    void* e = wo141::x::entity_named(name);
    const uint32_t eid = e ? engine::entity_id(e) : 0;
    if (!eid) return;
    wo187::ScopeInfo sc[16];
    const int cn = wo187::read_all_scopes(eid, sc, 16);
    char t[1100] = ""; size_t k = 0;
    for (int i = 0; i < cn && k + 120 < sizeof t; ++i) {
        if (!sc[i].ok) continue;
        if (sc[i].empty) { k += static_cast<size_t>(std::snprintf(t + k, sizeof t - k, " %s=-", sc[i].name)); continue; }
        char f[96] = "";
        wo208::fragment_name_of(eid, sc[i].frag, f, sizeof f);
        const uint32_t st = wo187::action_status(sc[i].act);
        k += static_cast<size_t>(std::snprintf(t + k, sizeof t - k, " %s=%s/%s(%u)/%d/0x%X/%u@%04X", sc[i].name, sc[i].action, f, sc[i].frag, sc[i].prio, sc[i].flags, st,
                                               static_cast<unsigned>(reinterpret_cast<uintptr_t>(sc[i].act) & 0xFFFF)));
    }
    char q[700] = "";
    const int qn = wo187::queue_text(eid, q, sizeof q);
    uint8_t hc = 0; uint32_t hf = 0, hfl = 0, hst = 0; int32_t hp = 0; char hn[96] = "-";
    const bool hh = wo208::host_fullbody(eid, &hc, &hf) && wo208::host_fullbody_more(eid, &hp, &hfl, &hst);
    if (hh) wo208::fragment_name_of(eid, hf, hn, sizeof hn);
    logf("W226-SCOPES npc=%s scopes(%d, class/fragment/prio/flags/status):%s | queue(%d): %s | host full body: %s", name, cn, t, qn, q[0] ? q : "-",
         hh ? (std::string("class ") + std::to_string(hc) + " " + hn + "(" + std::to_string(hf) + ") prio " + std::to_string(hp) + " flags " + std::to_string(hfl) +
               " status " + std::to_string(hst)).c_str() : "none here");
}
void watch_tick(double now) {
    for (auto it = g_watch.begin(); it != g_watch.end();) {
        if (now >= it->until) { it = g_watch.erase(it); continue; }
        if (now >= it->nextAt) {
            it->nextAt = now + 1.0;
            char t[500] = "";
            probe(13, it->name.c_str(), t, static_cast<int>(sizeof t));
            logf("W226-WATCH %s", t);
            if (now >= it->scopesAt) { it->scopesAt = now + 8.0; watch_scopes(it->name.c_str()); }
        }
        ++it;
    }
}

// WO-228: why a copy whose host NPC sits is given no order -- every quiet way out of the seat rule says so, once per copy and reason
// in 20 s (main thread only). Run p1r-run2: the prison's seated speaker stood through the whole conversation, no order, no line.
void seat_why(uint32_t eid, const char* nm, uint64_t obj, const char* why, double now) {
    static std::unordered_map<uint32_t, std::pair<std::string, double>> s_said;
    auto& s = s_said[eid];
    if (s.first == why && now - s.second < 20.0) return;
    s.first = why; s.second = now;
    static uint32_t s_n = 0;
    const uint32_t k = ++s_n;
    if (k <= 600 || k % 50 == 0)
        logf("W228-SEATWHY npc=%s its host NPC sits at %016llX and this copy is given no order: %s [n=%u]", nm ? nm : "?",
             static_cast<unsigned long long>(obj), why, k);
}

void tick(double now) {
    if (!g_held.empty()) held_tick(now);   // every frame: a frozen copy's guards go when its pause is in effect
    if (g_slowClearAt < 0) g_slowClearAt = now + kSlowAfterS;
    if (g_slowClearAt > 0 && now >= g_slowClearAt) {   // the watched copy, 6 s after its guards went: what the game says of it now
        uint64_t w = 0; int st = -1, mask = -1;
        void* e = engine::entity_by_id(g_slowEid);
        const bool ok = e && actions::brain_state(e, &w, &st, &mask);
        logf("W228-SLOW npc=%s %.0f s after its guards went: the game's state %d (0 awake, 1 suspending, 2 suspended), contexts %02X%s", g_slowName.c_str(), kSlowAfterS,
             ok ? st : -1, static_cast<unsigned>(ok ? mask : 0) & 0xFF, e ? "" : " -- its body is gone");
        g_slowWuid.store(0, std::memory_order_relaxed); g_slowClearAt = 0;
    }
    if (g_recentN.load(std::memory_order_relaxed) > 0) recent_tick(now);
    static double s_at = 0;
    if (now - s_at < 0.25) return;
    s_at = now;
    if (!g_watch.empty()) watch_tick(now);
    const bool on = wo225::on(wo225::kBitCarryOut) && wo225::role() == 2;
    if (!on) {
        for (auto it = g_orders.begin(); it != g_orders.end();) { const uint32_t e = it->first; auto nx = std::next(it); end_order(e, it, now, "the switch is off"); it = nx; }
        for (auto it = g_work.begin(); it != g_work.end();) { const uint32_t e = it->first; auto nx = std::next(it); end_work(e, it, now, "the switch is off"); it = nx; }
        return;
    }
    float pp[3]{};
    void* pe = engine::entity_by_id(kPlayerEntity);
    const bool havePlayer = pe && engine::entity_world_pos(pe, pp);
    npcdrive::BoundBody bb[256];
    const int nb = npcdrive::bound_bodies(bb, 256);
    int awake = 0, held = 0;   // the cap counts the copies in transition (sitting down, standing up); a held-awake copy is steady
    for (const auto& kv : g_orders) if (kv.second.woken) { if (kv.second.step == Step::Awake) ++held; else ++awake; }
    for (const auto& kv : g_work) if (kv.second.woken) ++awake;
    for (int i = 0; i < nb; ++i) {
        const uint32_t eid = bb[i].eid;
        void* e = engine::entity_by_id(eid);
        if (!e) continue;
        const char* nm = engine::entity_name(e);
        if (!nm || !*nm || std::strncmp(nm, "kcd2mp_", 7) == 0) continue;
        if (!g_probe.empty() && g_probe.count(eid)) continue;   // held by the research probe
        if (talk_takes(eid, now)) continue;   // WO-228: in a conversation here -- no order, an order on it given up
        int hostStance = 0; uint64_t hostObj = 0;
        const bool hostSeat = wo141::desired_seat(nm, &hostStance, &hostObj) && hostStance > 0 && hostObj != 0;
        int ownSt = 0;
        const uint64_t ownObj = wo141::object_stance_obj(eid, &ownSt);
        auto it = g_orders.find(eid);
        {   // WO-226 Phase 2: a standing work is the work rule's (a body it holds is not the seat rule's this tick)
            float wp[3]{};
            const bool nearW = havePlayer && engine::entity_world_pos(e, wp) && (wp[0] - pp[0]) * (wp[0] - pp[0]) + (wp[1] - pp[1]) * (wp[1] - pp[1]) <= kNearM * kNearM;
            if (work_body(eid, e, nm, hostSeat, it != g_orders.end(), nearW, now, awake)) {
                if (hostSeat && it == g_orders.end() && nearW) seat_why(eid, nm, hostObj, "the work rule holds this body", now);
                continue;
            }
        }
        if (it == g_orders.end()) {
            if (auto gu = g_gaveUp.find(eid); gu != g_gaveUp.end()) {   // WO-226: the sitting it was given up for -- over?
                if (hostSeat && hostObj == gu->second.obj && now - gu->second.at < kGaveUpForS) gu->second.diffSince = -1;
                else {
                    if (gu->second.diffSince < 0) gu->second.diffSince = now;
                    if (now - gu->second.diffSince >= kGaveUpSettleS || now - gu->second.at >= kGaveUpForS) g_gaveUp.erase(gu);
                }
            }
            if (!hostSeat) g_notHere.erase(eid);
            if (!hostSeat) continue;
            if (wo208::pr11_in_duel(eid)) { seat_why(eid, nm, hostObj, "it is in a duel", now); continue; }
            float cp[3]{};
            if (!havePlayer || !engine::entity_world_pos(e, cp) || (cp[0] - pp[0]) * (cp[0] - pp[0]) + (cp[1] - pp[1]) * (cp[1] - pp[1]) > kNearM * kNearM) continue;
            char fb[96];
            const bool loop = own_seat_loop(eid, fb, sizeof fb);
            if (ownObj == hostObj && loop) continue;                                  // seated there, its own loop plays: nothing to order
            auto cu = g_coolUntil.find(eid);
            if (cu != g_coolUntil.end() && now < cu->second) { seat_why(eid, nm, hostObj, "cooling down after its last order (or an unreadable brain)", now); continue; }
            if (wo226::on(wo226::kBitSeatObject)) {   // WO-226: given up on this very object for this sitting
                auto gu = g_gaveUp.find(eid);
                if (gu != g_gaveUp.end() && gu->second.obj == hostObj) {
                    c_gaveUpHeld.fetch_add(1, std::memory_order_relaxed);
                    seat_why(eid, nm, hostObj, "given up on this object for this sitting", now);
                    continue;
                }
            }
            if (wo226::on(wo226::kBitCamp) && !engine::entity_by_guid(hostObj)) {
                // WO-226 field fix 1: the object is not in this game at all (a camp the host's game spawned: its people are stand-ins
                // here, its bed and table were never made). 0.65.6 woke the copy for it, waited 8 s, gave up and did so again every
                // 6-48 s (the field: one camp sleeper stood 718 s). There is nothing to wake it for: it is shown where and how its host
                // NPC is by the writer and the host's own animation rows, said once per object.
                uint64_t& last = g_notHere[eid];
                if (last != hostObj) {
                    last = hostObj;
                    c_unloaded.fetch_add(1); c_notHere.fetch_add(1);
                    wo141::order_unplaceable(nm, hostObj);
                    logf("W226-CAMP npc=%s its host NPC's %s %016llX does not exist in this game (the host's game made it; no order, no wake): shown at "
                         "its host NPC by the writer and the host's own animation [n=%u]", nm, hostStance == 2 ? "bed" : "seat",
                         static_cast<unsigned long long>(hostObj), c_notHere.load());
                }
                continue;
            }
            if (wo226::on(wo226::kBitSeatObject) && stream_away_m(bb[i], e, hostObj) > 0) {
                c_hostAway.fetch_add(1, std::memory_order_relaxed);
                seat_why(eid, nm, hostObj, "the copy stands over 3.5 m from that object (its host NPC is not at the seat yet)", now);
                continue;
            }
            if (awake >= kMaxAwake || held >= kMaxHeld) { seat_why(eid, nm, hostObj, awake >= kMaxAwake ? "the cap: 8 copies sit down or stand up now" : "the cap: 32 copies are held awake", now); continue; }
            Order o;
            o.name = nm; o.obj = hostObj; o.stance = hostStance; o.since = now; o.hostSince = now;
            uint64_t w = 0; int st = -1, mask = -1;
            if (!actions::brain_state(e, &w, &st, &mask) || !w) { g_coolUntil[eid] = now + kCoolS; seat_why(eid, nm, hostObj, "its brain state could not be read", now); continue; }
            o.wuid = w;
            if (wo226::on(wo226::kBitWork)) {   // WO-226 Phase 2: its host NPC works on that seat (a weaver's bench): the seat, the work and its tools in one order
                char swn[64] = ""; uint64_t swo = 0; int sws = 0;
                if (wo141::desired_work(nm, swn, sizeof swn, &swo, &sws) && sws > 0 && seated_work_name(swn) && !g_seatRefused.count(swn)) { o.work = true; o.workName = swn; c_workSeatOrders.fetch_add(1, std::memory_order_relaxed); }
            }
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
            case Step::Wake: {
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
                if (o.work) {
                    // WO-226 Phase 2, a seated work: its tools first (a tool taken later would stand a seated copy up), then ONE full order
                    // -- seat, work and tools -- left to the planner (the bench: it reaches the work 4 s after an ask that answers "not
                    // yet"); asked again only every kWorkReapplyS, never cut down to the seat alone
                    if (o.reapplied == 0 && now - o.toolsAskAt >= 1.0) {
                        o.toolsAskAt = now;
                        const int was = o.tools;
                        o.tools = wo141::work_tools(o.name.c_str());
                        if (o.tools == 2 && was != 2) c_workToolsWaited.fetch_add(1, std::memory_order_relaxed);
                    }
                    const bool waitTools = o.reapplied == 0 && o.tools == 2 && now - o.since < kToolsWaitS;
                    if (!waitTools && ((o.reapplied == 0 && now - o.stepAt >= 0.3) ||
                                       (o.reapplied > 0 && o.reapplied < kWorkMaxApplies && ownObj != o.obj && now - o.lastApplyAt >= kWorkReapplyS))) {
                        char t[400] = "";
                        const int r = wo141::order_work(o.name.c_str(), false, true, t, sizeof t);
                        ++o.reapplied; o.lastApplyAt = now;
                        if (o.reapplied == 1) o.stepAt = std::max(o.stepAt, now - 0.3);
                        const uint32_t k = c_workApplies.fetch_add(1, std::memory_order_relaxed) + 1;
                        if (k <= 120 || k % 50 == 0) logf("W226-WORK npc=%s seated work, order %d: %s [%d] [n=%u]", o.name.c_str(), o.reapplied, t, r, k);
                    }
                } else if ((o.reapplied == 0 && now - o.stepAt >= 0.3) || (o.reapplied > 0 && o.reapplied < 7 && ownObj != o.obj && now - o.lastApplyAt >= 0.8)) {
                    wo141::order_apply(o.name.c_str(), false);
                    ++o.reapplied; o.lastApplyAt = now;
                    if (o.reapplied == 1) o.stepAt = std::max(o.stepAt, now - 0.3);   // the timeout counts from the order, not from the walk
                }
                bool reworkWaits = false;
                if (o.rework) {   // seat_work: seated already -- frozen when its own state holds the work asked for (or none, the work over)
                    char ow2[64] = ""; uint64_t oo2 = 0;
                    const bool own2 = wo141::own_work(eid, ow2, sizeof ow2, &oo2) && seated_work_name(ow2);
                    const bool there = o.work ? (own2 && o.workName == ow2) : !own2;
                    if (there) { o.rework = false; c_reworkPlaced.fetch_add(1, std::memory_order_relaxed); }
                    else if (now - o.stepAt > kReworkTimeoutS) {
                        o.rework = false; c_reworkAsIs.fetch_add(1, std::memory_order_relaxed);
                        if (o.work) ++g_seatRefused[o.workName];
                        logf("W226-WORK npc=%s seated: its own state did not take '%s' in %.0f s (it holds '%s') -- frozen as it sits%s", o.name.c_str(),
                             o.work ? o.workName.c_str() : "the seat alone", kReworkTimeoutS, ow2[0] ? ow2 : "no work",
                             o.work ? "; that work is not ordered on a seat again this session" : "");
                    } else reworkWaits = true;
                }
                if (ownObj == o.obj && loop && !reworkWaits) {
                    if (o.loopSince < 0) o.loopSince = now;
                    if (now - o.loopSince >= kSeatedHoldS) {
                        c_seated.fetch_add(1);
                        g_timeoutsOf.erase(eid);
                        if (g_seatLatency.size() < 4096) g_seatLatency.push_back(o.loopSince - o.since);
                        if (wo226::on(wo226::kBitSeatObject)) {   // field fix 4: the place it took is the place its loaded state names
                            char at[160] = "";
                            if (wo141::adopt_own_seat(o.name.c_str(), at, sizeof at) == 1) {
                                const uint32_t k = c_adopted.fetch_add(1, std::memory_order_relaxed) + 1;
                                if (k <= 60 || k % 50 == 0) logf("W226-SEAT npc=%s sat on %s: its loaded state takes that place [n=%u]", o.name.c_str(), at, k);
                            }
                        }
                        freeze(eid, o, now, "seated, its own loop plays");
                        o.step = Step::Frozen; o.stepAt = now;
                        c_frozen.fetch_add(1);
                    }
                } else o.loopSince = -1;
                if (o.step == Step::Wake && o.loopSince < 0 && now - o.stepAt > (o.work ? kWorkTimeoutS : kWakeTimeoutS)) {   // never while its seat is being confirmed
                    if (o.work && ownObj != o.obj) {
                        // Phase 5's re-check: a work named BEFORE the copy sat and refused with its seat by this game's planner (the spindle:
                        // "exec 0" four times) left the copy standing for the whole sitting -- 0.65.6 sat it with empty hands. So the
                        // same wake goes on with the seat alone (WO-225's order, its own 8 s). Once seated, seat_work asks for the work
                        // from the seat (one try of 6 s; a refusal there ends that work on a seat for the session); the second such
                        // timeout of a work's name does the same here (a first one can be a tool that came late).
                        const int tn = ++g_seatWorkTimedOut[o.workName];
                        if (tn >= 2) ++g_seatRefused[o.workName];
                        const uint32_t k = c_workSeatAlone.fetch_add(1, std::memory_order_relaxed) + 1;
                        logf("W226-WORK npc=%s not seated after %.0f s with '%s' (%d orders; its own object %016llX, full body %s): the seat alone now%s "
                             "[n=%u]", o.name.c_str(), kWorkTimeoutS, o.workName.c_str(), o.reapplied, static_cast<unsigned long long>(ownObj), fb,
                             tn >= 2 ? "; that work is not ordered with a seat again this session" : "", k);
                        o.work = false; o.workName.clear(); o.reapplied = 0; o.stepAt = now;
                        break;
                    }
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
                        if (wo226::on(wo226::kBitSeatObject)) {
                            g_gaveUp[eid] = GaveUp{o.obj, now, -1};
                            logf("W226-SEAT npc=%s its %s %016llX is given up for this sitting: not ordered again until its host NPC's activity names another "
                                 "object (or %.0f s pass); the writer shows it at its host NPC", o.name.c_str(), o.stance == 2 ? "bed" : "seat",
                                 static_cast<unsigned long long>(o.obj), kGaveUpForS);
                        }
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
            }
            case Step::Frozen:
                if (!sameOrder) { o.step = Step::Stand; o.stepAt = now; wake(eid, o, now, "its host NPC stood up"); c_stands.fetch_add(1); break; }
                // WO-226 seat_work: a work its host NPC takes up on the seat after the copy sat (a guest dozing off, a meal served), or puts
                // down, is the same order once more with the work as it is now -- after it held 2 s, at most kMaxRework times a sitting
                if (wo226::on(wo226::kBitSeatWork) && wo226::on(wo226::kBitWork) && o.stance == 1 && loop && now - o.workCheckAt >= kWorkCheckS) {
                    o.workCheckAt = now;
                    char swn[64] = "", ow2[64] = ""; uint64_t swo = 0, oo2 = 0; int sws = 0;
                    const bool hw = wo141::desired_work(o.name.c_str(), swn, sizeof swn, &swo, &sws) && sws > 0 && seated_work_name(swn) &&
                                    (g_seatRefused.empty() || !g_seatRefused.count(swn));
                    const bool own2 = wo141::own_work(eid, ow2, sizeof ow2, &oo2) && seated_work_name(ow2);
                    const bool differs = hw ? !(own2 && std::strcmp(ow2, swn) == 0) : own2;
                    if (!differs) o.workDiffSince = -1;
                    else if (o.workDiffSince < 0) o.workDiffSince = now;
                    else if (now - o.workDiffSince >= kHostSettleS && o.reworks < kMaxRework && awake < kMaxAwake) {
                        ++o.reworks;
                        const uint32_t k = c_reworks.fetch_add(1, std::memory_order_relaxed) + 1;
                        if (k <= 80 || k % 50 == 0)
                            logf("W226-WORK npc=%s seated: its host NPC %s '%s' (its own state: %s) -- the seat's order with it (%d of %d) [n=%u]", o.name.c_str(),
                                 hw ? "took up" : "put down", hw ? swn : ow2, own2 ? ow2 : "no work", o.reworks, kMaxRework, k);
                        o.work = hw; o.workName = hw ? swn : "";
                        o.rework = true; o.tools = 0; o.toolsAskAt = -1e9;
                        o.step = Step::Wake; o.stepAt = now; o.since = now; o.loopSince = -1; o.lostSince = -1; o.workDiffSince = -1;
                        o.reapplied = 0; o.lastApplyAt = -1e9;
                        wake(eid, o, now, hw ? "its host NPC took up a work on its seat" : "its host NPC put its work down");
                        ++awake;
                        break;
                    }
                }
                if (loop || own_seat_state(eid, nullptr, 0) < 0) { o.lostSince = -1; break; }   // seated (a gesture over it too), or unread
                if (o.lostSince < 0) o.lostSince = now;
                if (now - o.lostSince >= 0.75) {
                    // WO-226: is its host NPC getting up? (the host's body is told at once, its activity line a moment later)
                    char hb[96] = "";
                    const float awayM = stream_away_m(bb[i], e, o.obj);
                    bool gone = false;
                    if (wo226::on(wo226::kBitSeatObject)) {
                        gone = host_leaving(eid, fb, hb, sizeof hb);
                        if (!gone && awayM > 0) { gone = true; std::snprintf(hb, sizeof hb, "its stream is %.1f m from the seat", awayM); }
                    }
                    if (gone) {
                        const uint32_t k = c_hostLeft.fetch_add(1, std::memory_order_relaxed) + 1;
                        if (k <= 60 || k % 100 == 0)
                            logf("W226-SEAT npc=%s its host NPC is getting up (%s) %.1f s after the freeze, its activity line still names the seat: the "
                                 "stand-up's order, not the seat's again [n=%u]", o.name.c_str(), hb, now - o.frozenAt, k);
                        o.step = Step::Stand; o.stepAt = now; o.forceStand = true; o.reapplied = 0; o.lostSince = -1;
                        wake(eid, o, now, "its host NPC is getting up");
                        c_stands.fetch_add(1);
                        break;
                    }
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
                if (o.reapplied == 0 && now - o.stepAt >= 0.3) { wo141::order_apply(o.name.c_str(), !hostSeat || o.forceStand); o.reapplied = 1; }   // the stand-up's order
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
    for (auto it = g_work.begin(); it != g_work.end();) {
        if (!npcdrive::is_bound_eid(it->first)) { const uint32_t e = it->first; auto nx = std::next(it); end_work(e, it, now, "unbound"); it = nx; }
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
                         "LEAK awake_without_order=%u | orders=%u empty_hands_retry=%u/%u brought_near_first=%u seated=%u (within 3 s %d of %zu) frozen_again=%u loop_lost_ordered_again=%u gave_up=%u (held now %d) stand_orders=%u timeouts=%u hidden_holders_released=%u "
                         "objects_not_loaded_here=%u awake_now=%d host_getting_up_stand_orders=%u seat_given_up_not_asked_again=%u object_not_in_this_game_no_order=%u host_not_at_the_seat_no_order=%u | blocked: schedule=%u quest=%u brain=%u let_through_not_its_brain=%u contexts_written=%u failed=%u | caught: walked_off=%u | "
                         "guarded_list_full=%u freeze_hold=%s freezes_held=%u guards_dropped_after_the_pause=%u taken_by_a_new_wake=%u body_gone=%u pause_not_in_effect_in_time=%u (of those still_suspending=%u) held_now=%zu hold_ms_max=%.0f | "
                         "talk_keep=%s in_a_conversation_no_order_ticks=%u orders_given_up_for_a_conversation=%u kept_guards_taken_off=%u census_left_awake=%u",
                         c_leaks.load(), c_orders.load(), ehTaken, ehTried, c_broughtNear.load(), c_seated.load(), within3, g_seatLatency.size(), c_frozen.load(), c_heldAwake.load(), c_relostGiveUp.load(), held, c_stands.load(),
                         c_timeouts.load(), c_released.load(), c_unloaded.load(), awake, c_hostLeft.load(), c_gaveUpHeld.load(), c_notHere.load(), c_hostAway.load(), c_refused[0].load(), c_refused[1].load(), c_refused[2].load(), c_allowed.load(), c_ctxWritten.load(),
                         c_ctxFailed.load(), c_walkedOff.load(),
                         c_slotFull.load(), wo228::on(wo228::kBitFreezeHold) ? "on" : "off", c_heldFreezes.load(), c_heldReleased.load(), c_heldTaken.load(), c_heldGone.load(), c_heldTimeouts.load(), c_heldSuspending.load(),
                         g_held.size(), g_heldMaxS * 1000.0,
                         wo228::on(wo228::kBitTalkKeep) ? "on" : "off", c_talkSkipped.load(), c_talkOrders.load(), c_talkHeld.load(), wo216::talk_kept());
}

// The bench's stress only (wo216.cpp b_stress, KCDMP_TEST_W228_AISTRESS=<slots>,<frames>,1): a copy woken and frozen the way an order
// wakes and freezes it -- its guards on, no order given -- at a rate no session reaches. Never called without the bench's variable.
bool stress_wake(uint32_t eid, const char* name, double now) {
    void* e = engine::entity_by_id(eid);
    if (!e || !name || !*name || g_orders.count(eid) || g_work.count(eid) || g_probe.count(eid)) return false;
    Order& o = g_probe[eid];
    o.name = name; o.since = now;
    uint64_t w = 0; int st = -1, mask = -1;
    if (actions::brain_state(e, &w, &st, &mask)) o.wuid = w;
    wake(eid, o, now, "the bench's stress");
    return true;
}
void stress_freeze(uint32_t eid, double now) {
    const auto it = g_probe.find(eid);
    if (it == g_probe.end()) return;
    freeze(eid, it->second, now, "the bench's stress");
    g_probe.erase(it);
}

struct NearItems { float at[3]; char* out; int n, k, seen, items; };
bool near_items_visit(void* e, void* ctx) {
    NearItems& c = *static_cast<NearItems*>(ctx);
    float p[3]{};
    if (!engine::entity_world_pos(e, p) || dist3(p, c.at) > 5.0f) return false;
    ++c.seen;
    const uint64_t w = actions::entity_wuid(e);
    void* item = w ? actions::item_by_wuid(w) : nullptr;
    if (!item) return false;
    ++c.items;
    uint8_t c16[16]{};
    actions::item_class_id(item, c16);
    const char* nm = engine::entity_name(e);
    if (c.k < c.n - 80)
        c.k += std::snprintf(c.out + c.k, static_cast<size_t>(c.n - c.k), " %.40s=%016llX/%02X%02X%02X%02X", nm ? nm : "?", static_cast<unsigned long long>(w),
                             c16[3], c16[2], c16[1], c16[0]);
    return false;
}

int probe(int mode, const char* name, char* out, int n) {
    char nmOnly[64] = "";
    uint64_t named[2] = {0, 0};
    int lmodeArg = -1;
    if (name && (mode >= 14 && mode <= 17)) {   // "<npc>|<loaded mode>"
        const char* bar = std::strchr(name, '|');
        const size_t k = bar ? static_cast<size_t>(bar - name) : std::strlen(name);
        std::snprintf(nmOnly, sizeof nmOnly, "%.*s", static_cast<int>(k < 63 ? k : 63), name);
        if (bar) lmodeArg = std::atoi(bar + 1);
        name = nmOnly;
    }
    if (name && (mode == 9 || mode == 10)) {   // "<npc>|<wuid hex>|<wuid hex>"
        const char* bar = std::strchr(name, '|');
        const size_t k = bar ? static_cast<size_t>(bar - name) : std::strlen(name);
        std::snprintf(nmOnly, sizeof nmOnly, "%.*s", static_cast<int>(k < 63 ? k : 63), name);
        for (int i = 0; i < 2 && bar; ++i) { char* end = nullptr; named[i] = _strtoui64(bar + 1, &end, 16); bar = end && *end == '|' ? end : nullptr; }
        name = nmOnly;
    }
    void* e = name && *name ? wo141::x::entity_named(name) : nullptr;
    const uint32_t eid = e ? engine::entity_id(e) : 0;
    if (!eid) return std::snprintf(out, static_cast<size_t>(n), "no body named %s here", name ? name : "?");
    const double now = npcdrive::now_s();
    char t[700] = "";
    switch (mode) {
        case 1: {
            if (g_orders.count(eid)) return std::snprintf(out, static_cast<size_t>(n), "%s has an order of the rule's own now", name);
            Order& o = g_probe[eid];
            if (o.name.empty()) {
                o.name = name; o.since = now;
                uint64_t w = 0; int st = -1, mask = -1;
                if (actions::brain_state(e, &w, &st, &mask)) o.wuid = w;
            }
            wake(eid, o, now, "the probe");
            return std::snprintf(out, static_cast<size_t>(n), "%s woken, its own decisions blocked (wuid %016llX)", name, static_cast<unsigned long long>(o.wuid));
        }
        case 2: {
            auto it = g_probe.find(eid);
            if (it == g_probe.end()) return std::snprintf(out, static_cast<size_t>(n), "%s is not held by the probe", name);
            freeze(eid, it->second, now, "the probe");
            g_probe.erase(it);
            return std::snprintf(out, static_cast<size_t>(n), "%s frozen again", name);
        }
        case 3: return std::snprintf(out, static_cast<size_t>(n), "%s the seat order as 0.65.6 gives it: exec %d", name, wo141::order_apply(name, false));
        case 4: { const int r = wo141::order_work(name, false, true, t, sizeof t); return std::snprintf(out, static_cast<size_t>(n), "%s %s [%d]", name, t, r); }
        case 5: { const int r = wo141::order_work(name, true, true, t, sizeof t); return std::snprintf(out, static_cast<size_t>(n), "%s %s [%d]", name, t, r); }
        case 6: { const int r = wo141::order_work(name, true, false, t, sizeof t); return std::snprintf(out, static_cast<size_t>(n), "%s %s [%d]", name, t, r); }
        case 8: return std::snprintf(out, static_cast<size_t>(n), "%s the stand-up order: exec %d", name, wo141::order_apply(name, true));
        case 12: {   // research: watch it for two minutes (a W226-WATCH line a second in this game's log)
            for (auto& w : g_watch) if (w.name == name) { w.until = now + 120.0; return std::snprintf(out, static_cast<size_t>(n), "%s watched for 120 s more", name); }
            if (g_watch.size() >= 4) return std::snprintf(out, static_cast<size_t>(n), "four bodies are watched already");
            g_watch.push_back({name, now + 120.0, 0.0, 0.0});
            return std::snprintf(out, static_cast<size_t>(n), "%s watched for 120 s", name);
        }
        case 11: {   // research: the world's items around it, found by the DLL itself (an entity whose own WUID is an item's)
            NearItems c{};
            if (!engine::entity_world_pos(e, c.at)) return std::snprintf(out, static_cast<size_t>(n), "%s: no position", name);
            c.out = t; c.n = static_cast<int>(sizeof t);
            engine::for_each_entity(&near_items_visit, &c);
            return std::snprintf(out, static_cast<size_t>(n), "%s entities within 5 m: %d, items among them: %d:%s", name, c.seen, c.items, t);
        }
        case 14: case 15: case 16: case 17: {   // the work order asked as the game's own node asks it: the tool by its class, the object
            // use naming none (14 load, 15 request); 16 / 17: the object use alone, no hand asked (load / request)
            const int was = lmodeArg >= 0 ? wo141::set_loaded_mode(lmodeArg) : -1;
            const bool req = mode == 15 || mode == 17;
            wo141::set_hand_by_class(true);
            wo143::set_request_trace(true);
            wo143::set_request_refill(true);
            const int r = wo141::order_work(name, req, mode <= 15, t, sizeof t);
            wo143::set_request_refill(false);
            wo143::set_request_trace(false);
            wo141::set_hand_by_class(false);
            if (req && r > 0) g_walkUntil[eid] = now + 30.0;
            if (lmodeArg >= 0) wo141::set_loaded_mode(was);
            char asked[420] = "";
            wo141::loaded_state_text(eid, asked, sizeof asked);
            return std::snprintf(out, static_cast<size_t>(n), "%s %s (loaded mode %d): %s [%d] | asked '%s'", name, mode <= 15 ? "by class" : "the object use alone", lmodeArg, t, r, asked);
        }
        case 18: {   // research: its tools alone (the rule's fallback: the body's own activity as it is, its host NPC's hands)
            const int tl = wo141::work_tools(name);   // asks the mod for an item of a class the copy does not own
            const int r = wo141::order_work(name, false, true, t, sizeof t, true);
            return std::snprintf(out, static_cast<size_t>(n), "%s its tools alone (tools %d: 1 owned, 2 asked for, 0 none): %s [%d] hands_match=%d", name, tl, t, r, wo141::work_hands_match(name));
        }
        case 9: case 10: {   // research: the work order with the hands naming these items (the world's own tool at the object)
            char it[200] = ""; int k2 = 0;
            for (const uint64_t w : named) {
                if (!w || k2 >= static_cast<int>(sizeof it) - 60) continue;
                uint8_t c16[16]{};
                void* item = actions::item_by_wuid(w);
                const bool cls = item && actions::item_class_id(item, c16);
                k2 += std::snprintf(it + k2, sizeof it - static_cast<size_t>(k2), " %016llX=%s%02X%02X%02X%02X", static_cast<unsigned long long>(w),
                                    item ? (cls ? "item class " : "item, class unread ") : "NO ITEM ", c16[0], c16[1], c16[2], c16[3]);
            }
            wo141::set_hand_override(named[0], named[1]);
            const int r = wo141::order_work(name, mode == 10, true, t, sizeof t);
            wo141::set_hand_override(0, 0);
            return std::snprintf(out, static_cast<size_t>(n), "%s named items:%s | %s [%d]", name, it[0] ? it : " none", t, r);
        }
        default: break;
    }
    char fb[96] = "", own[400] = "", host[160] = "", hw[96] = "";
    const int seat = own_seat_state(eid, fb, sizeof fb);
    wo141::own_state_text(eid, own, sizeof own);
    uint64_t hObj = 0, hWorkObj = 0; int hWorkSt = 0;
    wo141::activity_text(name, host, sizeof host, &hObj);
    const bool work = wo141::desired_work(name, hw, sizeof hw, &hWorkObj, &hWorkSt);
    uint8_t cls = 0; uint32_t frag = 0; char hn[96] = "?";
    if (wo208::host_fullbody(eid, &cls, &frag)) wo208::fragment_name_of(eid, frag, hn, sizeof hn);
    uint64_t w = 0; int st = -1, mask = -1;
    actions::brain_state(e, &w, &st, &mask);
    char ow[64] = "-", hl[9], hr[9];
    uint64_t ownObj = 0;
    if (!wo141::own_work(eid, ow, sizeof ow, &ownObj)) { ow[0] = '-'; ow[1] = 0; }
    wo141::own_hands_short(eid, hl, hr);
    float cp[3]{}, op[3]{};
    float objM = -1.0f;
    engine::entity_world_pos(e, cp);
    if (void* oe = hWorkObj ? engine::entity_by_guid(hWorkObj) : nullptr; oe && engine::entity_world_pos(oe, op)) objM = dist3(cp, op);
    if (mode == 13)   // the watch's line
    {
        wo143rules::Hands want;   // research: the hands the host's word asks of it (the smith's hammer never showed in hands_match)
        const bool hw2 = wo141::x::desired_hands(name, &want);
        return std::snprintf(out, static_cast<size_t>(n), "npc=%s brain=%s full_body=%s host_full_body=%s own_work=%s@%016llX own_hands=%s/%s hands_match=%d host_work=%s pos=%.2f,%.2f,%.2f want_%s",
                             name, st > 0 ? "frozen" : st == 0 ? "awake" : "?", fb, hn, ow, static_cast<unsigned long long>(ownObj), hl, hr,
                             wo141::work_hands_match(name), work ? hw : "-", static_cast<double>(cp[0]), static_cast<double>(cp[1]), static_cast<double>(cp[2]),
                             hw2 ? wo141::x::hand_classes_text(want).c_str() : "hands unset");
    }
    return std::snprintf(out, static_cast<size_t>(n), "%s brain=%s probe_held=%d full_body=%s(%d) host_full_body=%s own_work=%s@%016llX own_hands=%s/%s obj_m=%.1f | own state '%s' | host activity: %s%s%s",
                         name, st > 0 ? "frozen" : st == 0 ? "awake" : "?", g_probe.count(eid) ? 1 : 0, fb, seat, hn, ow, static_cast<unsigned long long>(ownObj), hl, hr,
                         static_cast<double>(objM), own, host, work ? " work=" : "", work ? hw : "");
}

} // namespace kcdmp::carryout
