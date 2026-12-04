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

bool rd(const void* base, size_t off, void** out) {
    KCDMP_FAULT_READ(site, "wo226sched::rd");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<void* const*>(static_cast<const char*>(base) + off); });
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

bool on_update(void* self, void*) {
    if (!carryout::any_woken()) { t_sub = nullptr; return false; }   // one atomic read: the usual case
    t_sub = self;
    c_updatesSeen.fetch_add(1, std::memory_order_relaxed);
    if (!on(kBitSchedQuiet) || role() != 2) return false;
    const int off = g_objOff.load(std::memory_order_relaxed);
    if (off < 0) return false;
    void* owner = nullptr;
    void* obj = nullptr;
    uint64_t w = 0;
    if (!rd(self, kSubOwner, &owner) || !owner || !rd(owner, static_cast<size_t>(off), &obj) || !obj || !rd64(obj, kObjWuid, &w) || !w) return false;
    if (!carryout::woken_wuid(w)) return false;
    const uint32_t k = c_skipped.fetch_add(1, std::memory_order_relaxed) + 1;
    if (k <= 5 || k % 20000 == 0) logf("W226-SCHED a woken copy's own schedule is not run while it carries out the host's order (wuid %016llX) [n=%u]",
                                       static_cast<unsigned long long>(w), k);
    return true;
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
    logf("W226-SCHED the gate at C_SchedulerSubbrain::Update (%p): %s%s", fn, ok ? "armed" : "NOT installed: ", ok ? "" : (why ? why : "?"));
}

int sched_status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "armed=%d npc_word=%d updates_seen=%u schedule_not_run=%u learn=%u/%u miss confirmed=%u other=%u",
                         g_armed.load() ? 1 : 0, g_objOff.load(), c_updatesSeen.load(), c_skipped.load(), c_learned.load(), c_noHit.load(),
                         c_confirmed.load(), c_contradicted.load());
}

namespace { const bool kRegSched = add_status("sched_quiet", &sched_status); }

} // namespace kcdmp::wo226
