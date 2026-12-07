// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-226, field fix 5 (mp_w226_sched_quiet): a woken copy's own schedule is stopped where it logs nothing.
//
// The fault (0.65.6, the field): a copy woken for the host's order (carry_out.h) runs its own day plan again; every NPC-state change
// that plan asks for is refused at the request's entry (wo143's gate), and the engine's tree node answers each refusal with an error
// line ("[ExecuteNPCStateChangeBase]:Can't request change in NPC state", C_ExecuteNPCStateChangeBase::OnInit) -- about ten a second
// for as long as a copy is awake, 21,164 lines in one evening's joiner log. The node writes that line on every refused request; there
// is no quiet refusal at that point.
//
// The fix: the plan is not run at all while the copy is awake for an order. A gate at the entry of the scheduler's own update
// (C_SchedulerSubbrain::Update, found by its own name string, its first bytes checked) answers "done" for a woken copy's scheduler and
// runs the original for every other. Nothing asks, so nothing is refused and nothing is logged; the order itself is the NPC state the
// mod put on the copy, which the NPC's own update plays (not the scheduler).
//
// Which NPC a scheduler belongs to: the scheduler holds its owner at +0x28 (its own update reads it first), and the owner holds the NPC
// object. That second offset is not read out of the engine's code: it is LEARNED from the engine at run time -- the first refused
// requests name both the NPC object (the request's context) and, by the thread they arrive on, the scheduler being updated; the owner's
// words are searched for that object, and an offset seen for two different NPCs is taken. A later request that contradicts it turns the
// gate off for the session (W226-SCHED ... NOT trusted). The word measured on the bench (+0x10) is tried from the start; see g_objOff.
//
// Threads: the gate runs wherever the engine updates schedulers (its AI workers); it reads two atomics, and for a woken copy three
// guarded memory words. No engine function is called from it.

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include "wo226.h"
#include "wo228.h"
#include "carry_out.h"
#include "anchors.h"
#include "fault_guard.h"
#include "hook_prologues.h"
#include "inline_hook.h"
#include "log.h"
#include <windows.h>
#include <atomic>
#include <cstdio>
#include <cstring>

namespace kcdmp::wo226 {

namespace {

constexpr size_t kSubOwner = 0x28;     // C_SchedulerSubbrain: its owner (Update: mov rcx,[r14+28h]; call [vt+10h] -> the NPC)
constexpr size_t kObjWuid = 0x10;      // the NPC object's own WUID (wo143)
constexpr int kScanBytes = 0x600;
constexpr size_t kSubState = 0x24;     // C_SUBBBase: the subbrain's state (its base setters write it; the brain's update reads it)
constexpr uint32_t kStateRunning = 0x200;   // 0x40 suspended, 0x100 started (Update makes it 0x200), 0x200 running, 0x400 interrupt asked

bool rd(const void* base, size_t off, void** out) {
    KCDMP_FAULT_READ(site, "wo226sched::rd");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<void* const*>(static_cast<const char*>(base) + off); });
}
bool rd32(const void* base, size_t off, uint32_t* out) {
    KCDMP_FAULT_READ(site, "wo226sched::rd32");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<const uint32_t*>(static_cast<const char*>(base) + off); });
}
bool rd64(const void* base, size_t off, uint64_t* out) {
    KCDMP_FAULT_READ(site, "wo226sched::rd64");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<const uint64_t*>(static_cast<const char*>(base) + off); });
}

std::atomic<bool> g_armed{false};
constexpr int kObjOffMeasured = 0x10;   // measured on the bench (run p1a-on: the same word for two different NPCs)
// owner + this = the NPC object pointer; -2 contradicted. It starts at the measured word, which is safe to try unlearned: the gate acts
// only when the object read through it carries the WUID of a copy that is awake for an order -- a wrong word matches no such WUID and
// gates nothing. The first refused requests still confirm it, or learn another word when the engine's layout is not the measured one.
std::atomic<int> g_objOff{kObjOffMeasured};
std::atomic<int> g_candOff{-1};
std::atomic<uintptr_t> g_candObj{0};
std::atomic<uint32_t> c_updatesSeen{0}, c_skipped{0}, c_learned{0}, c_noHit{0}, c_contradicted{0}, c_confirmed{0};
thread_local void* t_sub = nullptr;      // the scheduler this thread is updating (set at the update's entry)

// WO-228: what the engine does with a copy's trees around a freeze, counted (the reading of XGenAIModule in the WO's notes). A
// subbrain's tree is RESUMED -- rebuilt -- only inside its own Update in the running state (0x200), and a pause tears a resumed tree
// down in the Update after; the two crash reports of this WO are that tear-down. So an Update of a copy's subbrain in the running
// state, while it is awake for an order or in the two seconds after its freeze, is the thing that must not happen.
std::atomic<uint32_t> c_schedRanFrozen{0}, c_treeSkipped{0}, c_treeRanWoken{0}, c_treeRanFrozen{0}, c_schedPassed{0};
std::atomic<bool> g_treeArmed{false};

bool wuid_of_sub(void* self, uint64_t* w) {
    const int off = g_objOff.load(std::memory_order_relaxed);
    if (off < 0) return false;
    void* owner = nullptr;
    void* obj = nullptr;
    return rd(self, kSubOwner, &owner) && owner && rd(owner, static_cast<size_t>(off), &obj) && obj && rd64(obj, kObjWuid, w) && *w;
}

// A held copy the game has not suspended for 3 s: what each of its subbrains is (class table) and in which state it is updated,
// from then until 6 s after its guards went -- the log's eyes for a pause that does not take effect. A line only when a
// subbrain's state changes; 400 lines a session at most. For the day plan's subbrain also its own activity state, by the
// game's own names (C_SchedulerSubbrain, 1.5.5: the flag bytes at +0x2c9..+0x2cb, the tree record at +0x1e8, the search at +0x1f8).
const char* plan_state(uint32_t flags, bool tree, bool search) {
    const uint32_t f9 = (flags >> 8) & 0xFF, fa = (flags >> 16) & 0xFF;
    if (!search) return "Idle";
    if (tree) return (f9 & 4) ? "TreeHalting" : !(f9 & 0x10) ? "WaitingForTree" : (f9 & 0x20) ? "TreeSuspending" : (f9 & 0x40) ? "Suspended" : "TreeRunning";
    return (f9 & 3) == 2 ? "WaitingForMonsterLod" : (fa & 1) ? "MonsterLod" : (f9 & 0x80) ? "NoTree" : "WaitingForReservation";
}
std::atomic<uint32_t> c_slowLines{0};
std::atomic<uint64_t> g_slowSeenW{0};
std::atomic<uintptr_t> g_slowSub[6]{};
std::atomic<uint32_t> g_slowSt[6]{};
void slow_note(void* self, const char* gate, bool plan) {
    const uint64_t slow = carryout::slow_wuid();
    if (!slow || c_slowLines.load(std::memory_order_relaxed) >= 400) return;
    uint64_t w = 0;
    if (!wuid_of_sub(self, &w) || w != slow) return;
    uint32_t st = 0, why = 0; void* vt = nullptr;
    rd32(self, kSubState, &st); rd32(self, 0x8c, &why); rd(self, 0, &vt);
    // a line only when this subbrain's state (or reason) is another than at its last update: the sequence, not a flood
    if (g_slowSeenW.exchange(slow, std::memory_order_relaxed) != slow) for (auto& x : g_slowSub) x.store(0, std::memory_order_relaxed);
    const uintptr_t me = reinterpret_cast<uintptr_t>(self);
    uint32_t flags = 0; void* treeRec = nullptr; void* search = nullptr;
    if (plan) { rd32(self, 0x2c8, &flags); rd(self, 0x1e8, &treeRec); rd(self, 0x1f8, &search); }
    const uint32_t key = st ^ (why << 16) ^ (flags & 0xFFFFFF00u) ^ (treeRec ? 0x10000000u : 0) ^ (search ? 0x20000000u : 0);
    for (int i = 0; i < 6; ++i) {
        uintptr_t x = g_slowSub[i].load(std::memory_order_relaxed);
        if (!x) { uintptr_t z = 0; if (g_slowSub[i].compare_exchange_strong(z, me)) { g_slowSt[i].store(key, std::memory_order_relaxed); break; } x = z; }
        if (x == me) { if (g_slowSt[i].exchange(key, std::memory_order_relaxed) == key) return; break; }
    }
    const uint32_t k = c_slowLines.fetch_add(1, std::memory_order_relaxed) + 1;
    char more[120] = "";
    if (plan) std::snprintf(more, sizeof more, " | its activity: %s (flags %02X %02X %02X, tree %d, search %d)", plan_state(flags, treeRec != nullptr, search != nullptr),
                            (flags >> 8) & 0xFF, (flags >> 16) & 0xFF, (flags >> 24) & 0xFF, treeRec ? 1 : 0, search ? 1 : 0);
    logf("W228-SLOW wuid %016llX %s: subbrain %p class table XGenAIModule+0x%llX state %X interrupt reason %u%s [n=%u]", static_cast<unsigned long long>(w), gate, self,
         static_cast<unsigned long long>(reinterpret_cast<uintptr_t>(vt) - reinterpret_cast<uintptr_t>(GetModuleHandleA("XGenAIModule.dll"))), st, why, more, k);
}

bool on_update(void* self, void*) {
    const bool anyWoken = carryout::any_woken();
    if (!anyWoken) {
        t_sub = nullptr;
        if (!carryout::any_recent()) return false;   // two atomic reads: the usual case
    } else {
        t_sub = self;
        c_updatesSeen.fetch_add(1, std::memory_order_relaxed);
    }
    if (role() != 2) return false;
    if (carryout::slow_wuid()) slow_note(self, "the day plan's update", true);
    uint64_t w = 0;
    if (!wuid_of_sub(self, &w)) return false;
    if (!anyWoken || !on(kBitSchedQuiet) || !carryout::woken_wuid(w)) {
        // counted only: a just-frozen copy's schedule updated in its running state -- its tree's resume, right before the pause
        uint32_t st = 0;
        if (carryout::recent_wuid(w) && !carryout::woken_wuid(w) && rd32(self, kSubState, &st) && st == kStateRunning) {
            const uint32_t k = c_schedRanFrozen.fetch_add(1, std::memory_order_relaxed) + 1;
            if (k <= 5 || k % 500 == 0) logf("W228-TREE a just-frozen copy's schedule was updated in its running state (wuid %016llX): its tree is resumed "
                                              "right before the pause [n=%u]", static_cast<unsigned long long>(w), k);
        }
        return false;
    }
    // WO-228 (mp_w228_tree_quiet): only the running state is held back. 0x100 -> 0x200 is made inside Update (no plan is run in it), and
    // in 0x400 the scheduler carries out a pause; held back, the copy could not finish suspending while it is guarded, and a wake that
    // came meanwhile would find its resume queued behind a pause that never ends. The twin (the switch off): every state, as 0.66.0.
    if (wo228::on(wo228::kBitTreeQuiet)) {
        uint32_t st = 0;
        if (rd32(self, kSubState, &st) && st != kStateRunning) { c_schedPassed.fetch_add(1, std::memory_order_relaxed); return false; }
    }
    const uint32_t k = c_skipped.fetch_add(1, std::memory_order_relaxed) + 1;
    if (k <= 5 || k % 20000 == 0) logf("W226-SCHED a woken copy's own schedule is not run while it carries out the host's order (wuid %016llX) [n=%u]",
                                       static_cast<unsigned long long>(w), k);
    return true;
}

// WO-228 (mp_w228_tree_quiet): the same gate at C_BehaviorTreeSUBB::Update (the plain tree subbrains, the dialogue, dog-companion and
// switching ones). Only the running state is not run: 0x100 -> 0x200 is made inside Update and a pause is carried out in 0x400, both
// without touching a tree that was never resumed; skipping them would leave the copy's pause unfinished.
bool on_tree_update(void* self, void*) {
    const bool anyWoken = carryout::any_woken();
    if (!anyWoken && !carryout::any_recent()) return false;   // two atomic reads: the usual case
    if (role() != 2) return false;
    if (carryout::slow_wuid()) slow_note(self, "a tree part's update", false);
    uint32_t st = 0;
    if (!rd32(self, kSubState, &st) || st != kStateRunning) return false;
    uint64_t w = 0;
    if (!wuid_of_sub(self, &w)) return false;
    if (anyWoken && carryout::woken_wuid(w)) {
        void* vt = nullptr;
        if (!wo228::on(wo228::kBitTreeQuiet)) {
            const uint32_t k = c_treeRanWoken.fetch_add(1, std::memory_order_relaxed) + 1;
            if (k <= 5 && rd(self, 0, &vt)) logf("W228-TREE a woken copy's tree subbrain runs (the switch is off; wuid %016llX, class table XGenAIModule+0x%llX) [n=%u]",
                                               static_cast<unsigned long long>(w), static_cast<unsigned long long>(reinterpret_cast<uintptr_t>(vt) - reinterpret_cast<uintptr_t>(GetModuleHandleA("XGenAIModule.dll"))), k);
            return false;
        }
        const uint32_t k = c_treeSkipped.fetch_add(1, std::memory_order_relaxed) + 1;
        if ((k <= 5 || k % 20000 == 0) && rd(self, 0, &vt))
            logf("W228-TREE a woken copy's tree subbrain is not run while it carries out the host's order (wuid %016llX, class table XGenAIModule+0x%llX) [n=%u]",
                 static_cast<unsigned long long>(w), static_cast<unsigned long long>(reinterpret_cast<uintptr_t>(vt) - reinterpret_cast<uintptr_t>(GetModuleHandleA("XGenAIModule.dll"))), k);
        return true;
    }
    if (carryout::recent_wuid(w)) {
        const uint32_t k = c_treeRanFrozen.fetch_add(1, std::memory_order_relaxed) + 1;
        if (k <= 5 || k % 500 == 0) logf("W228-TREE a just-frozen copy's tree subbrain was updated in its running state (wuid %016llX) [n=%u]", static_cast<unsigned long long>(w), k);
    }
    return false;
}

} // namespace

void sched_learn(void* npcObj, uint64_t wuid) {
    void* sub = t_sub;
    if (!sub || !npcObj || !g_armed.load(std::memory_order_relaxed)) return;
    void* owner = nullptr;
    if (!rd(sub, kSubOwner, &owner) || !owner) return;
    const int known = g_objOff.load(std::memory_order_relaxed);
    if (known >= 0) {
        void* obj = nullptr;
        if (rd(owner, static_cast<size_t>(known), &obj) && obj == npcObj) { c_confirmed.fetch_add(1, std::memory_order_relaxed); return; }
        // the thread's last scheduler may be another NPC's (a request made outside any scheduler update): only a scheduler whose owner
        // names NO such object at all is no contradiction; one that names a different NPC here is not proof either. Counted, never fatal
        // unless the same scheduler's own WUID says so.
        uint64_t w = 0;
        if (obj && rd64(obj, kObjWuid, &w) && w == wuid) {   // the learned word names this very NPC by another object: the layout is not what we learned
            g_objOff.store(-2);
            logf("W226-SCHED the learned owner word (+0x%X) names NPC %016llX by another object than its request's -- NOT trusted, the gate is off "
                 "for this session (the old refusal stands)", known, static_cast<unsigned long long>(wuid));
        }
        c_contradicted.fetch_add(1, std::memory_order_relaxed);
        if (g_objOff.load() == -2 || c_confirmed.load(std::memory_order_relaxed) != 0) return;
        // never confirmed yet: the measured word may not be this engine's -- learn below as if nothing were known
    }
    if (known == -2) return;
    int hit = -1, hits = 0;
    for (int o = 0; o < kScanBytes; o += 8) {
        void* v = nullptr;
        if (!rd(owner, static_cast<size_t>(o), &v)) break;
        if (v == npcObj) { if (hit < 0) hit = o; ++hits; }
    }
    const uint32_t n = c_learned.fetch_add(1, std::memory_order_relaxed) + 1;
    if (hit < 0) {
        const uint32_t m = c_noHit.fetch_add(1, std::memory_order_relaxed) + 1;
        if (m <= 6) logf("W226-SCHED learn: scheduler %p owner %p does not hold NPC object %p (wuid %016llX) in its first 0x%X bytes [miss %u] "
                         "(owner - object = %lld)", sub, owner, npcObj, static_cast<unsigned long long>(wuid), kScanBytes, m,
                         static_cast<long long>(reinterpret_cast<intptr_t>(owner) - reinterpret_cast<intptr_t>(npcObj)));
        return;
    }
    const int cand = g_candOff.load();
    const uintptr_t candObj = g_candObj.load();
    if (n <= 8) logf("W226-SCHED learn: scheduler %p -> owner %p holds NPC object %p at +0x%X (%d word(s) match; wuid %016llX)", sub, owner, npcObj, hit,
                     hits, static_cast<unsigned long long>(wuid));
    if (hit == known) return;
    if (cand == hit && candObj != reinterpret_cast<uintptr_t>(npcObj)) {
        g_objOff.store(hit);
        logf("W226-SCHED the scheduler's NPC is read at owner+0x%X (the same word for two different NPCs): a woken copy's schedule is not run from "
             "here on", hit);
        return;
    }
    g_candOff.store(hit);
    g_candObj.store(reinterpret_cast<uintptr_t>(npcObj));
}

void sched_install() {
    if (!ops_registered()) logf("W226-BUILD the switch word's pipe ops are NOT registered (their numbers are taken): every WO-226 switch stays at its default");
    HMODULE xg = GetModuleHandleA("XGenAIModule.dll");
    if (!xg) { logf("W226-SCHED XGenAIModule not loaded -- NOT ARMED (the old refusal stands)"); return; }
    int count = 0;
    const uint8_t* fn = anchor::function_by_string(xg, "wh::xgenaimodule::C_SchedulerSubbrain::Update", &count);
    if (!fn) { logf("W226-SCHED C_SchedulerSubbrain::Update not found by its name (%d function(s)) -- NOT ARMED (the old refusal stands)", count); return; }
    if (std::memcmp(fn, hookpro::kSchedulerUpdate, sizeof hookpro::kSchedulerUpdate) != 0) {
        logf("W226-SCHED C_SchedulerSubbrain::Update at %p does not start with the bytes this build knows -- NOT ARMED (the old refusal stands)", fn);
        return;
    }
    const char* why = nullptr;
    const bool ok = inlinehook::install_gate_one(const_cast<uint8_t*>(fn), hookpro::kSchedulerUpdate, sizeof hookpro::kSchedulerUpdate, &on_update, &why);
    g_armed.store(ok);
    // WO-228 (mp_w228_tree_quiet): the plain tree subbrains' update, the same way
    int tcount = 0;
    const uint8_t* tfn = anchor::function_by_string(xg, "wh::xgenaimodule::C_BehaviorTreeSUBB::Update", &tcount);
    if (!tfn) logf("W228-TREE C_BehaviorTreeSUBB::Update not found by its name (%d function(s)) -- NOT ARMED (a woken copy's tree subbrains run as in 0.66.0)", tcount);
    else if (std::memcmp(tfn, hookpro::kTreeSubbUpdate, sizeof hookpro::kTreeSubbUpdate) != 0)
        logf("W228-TREE C_BehaviorTreeSUBB::Update at %p does not start with the bytes this build knows -- NOT ARMED (a woken copy's tree subbrains run as in 0.66.0)", tfn);
    else {
        const char* twhy = nullptr;
        const bool tok = inlinehook::install_gate_one(const_cast<uint8_t*>(tfn), hookpro::kTreeSubbUpdate, sizeof hookpro::kTreeSubbUpdate, &on_tree_update, &twhy);
        g_treeArmed.store(tok);
        logf("W228-TREE the gate at C_BehaviorTreeSUBB::Update (%p): %s%s", tfn, tok ? "armed" : "NOT installed: ", tok ? "" : (twhy ? twhy : "?"));
    }
    logf("W226-SCHED the gate at C_SchedulerSubbrain::Update (%p): %s%s", fn, ok ? "armed" : "NOT installed: ", ok ? "" : (why ? why : "?"));
}

int sched_status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "armed=%d npc_word=%d updates_seen=%u schedule_not_run=%u learn=%u/%u miss confirmed=%u other=%u | "
                         "tree_quiet=%s tree_gate_armed=%d woken_tree_updates_not_run=%u woken_tree_updates_run=%u schedule_updates_let_through_not_running=%u | resumed right before the pause: "
                         "schedule_updates_running_after_freeze=%u tree_updates_running_after_freeze=%u",
                         g_armed.load() ? 1 : 0, g_objOff.load(), c_updatesSeen.load(), c_skipped.load(), c_learned.load(), c_noHit.load(),
                         c_confirmed.load(), c_contradicted.load(),
                         wo228::on(wo228::kBitTreeQuiet) ? "on" : "off", g_treeArmed.load() ? 1 : 0, c_treeSkipped.load(), c_treeRanWoken.load(), c_schedPassed.load(),
                         c_schedRanFrozen.load(), c_treeRanFrozen.load());
}

namespace { const bool kRegSched = add_status("sched_quiet", &sched_status); }

} // namespace kcdmp::wo226
