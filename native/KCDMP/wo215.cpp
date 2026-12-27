// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-215: the animation substrate's native half -- the movement request (A.0), the dormant census, the ghost look, the switches (wo215.h).
#include "wo215.h"
#include "wo203.h"
#include "wo163.h"
#include "npcstate.h"
#include "anchors.h"
#include "engine.h"
#include "fault_guard.h"
#include "hook_prologues.h"
#include "inline_hook.h"
#include "log.h"
#include "npc_drive.h"
#include "respawn_actions.h"
#include "wo187.h"
#include "motion.h"
#include "wo208.h"
#include "wo228.h"

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <functional>
#include <mutex>
#include <string>
#include <unordered_map>
#include <vector>

namespace kcdmp::wo215 {

namespace {

using namespace wo215rules;

// ---------------------------------------------------------------------------------------------------- the switch word
std::atomic<uint32_t> g_bits{kBitsDefault};
std::atomic<bool> g_configured{false};

uint32_t twin_off() {
    static uint32_t s = 0xFFFFFFFFu;
    if (s == 0xFFFFFFFFu) {
        char b[256] = {};
        const DWORD n = GetEnvironmentVariableA("KCDMP_TEST_W215_OFF", b, sizeof b);
        s = (n > 0 && n < sizeof b) ? twin_off_bits(b) : 0;
        if (s) logf("WO215-CFG the bench's twin: bits 0x%X off for this game (KCDMP_TEST_W215_OFF=%s)", s, b);
    }
    return s;
}

double now_s() {
    static LARGE_INTEGER f{};
    if (!f.QuadPart) QueryPerformanceFrequency(&f);
    LARGE_INTEGER c;
    QueryPerformanceCounter(&c);
    return static_cast<double>(c.QuadPart) / static_cast<double>(f.QuadPart);
}

// ---------------------------------------------------------------------------------------------------- SEH-guarded reads
template <class T> bool rd(const void* base, size_t off, T* out) {
    KCDMP_FAULT_READ(site, "wo215::rd");
    const uintptr_t a = reinterpret_cast<uintptr_t>(base) + off;
    if (!base || !fault::plausible_address(a)) return false;
    return fault::guarded(site, [&] { std::memcpy(out, reinterpret_cast<const void*>(a), sizeof(T)); });
}
bool rd_bytes(const void* p, uint8_t* out, size_t n) {
    KCDMP_FAULT_READ(site, "wo215::rd_bytes");
    if (!p || !fault::plausible_address(reinterpret_cast<uintptr_t>(p))) return false;
    return fault::guarded(site, [&] { std::memcpy(out, p, n); });
}
void* vslot(const void* obj, size_t off) {
    void* vt = nullptr; void* fn = nullptr;
    return obj && rd(obj, 0, &vt) && vt && rd(vt, off, &fn) ? fn : nullptr;
}
bool is_a(const void* obj, void* const* vft) { void* v = nullptr; return obj && vft && rd(obj, 0, &v) && v == static_cast<const void*>(vft); }

// ---------------------------------------------------------------------------------------------------- A.0: the movement request
// XGenAIModule, re-found on every start by what it is (docs/WO-215-findings.md A.0). The anchor is the debug door's worker
// QueueMovementRequest(C_NPC*, const Vec3* target, bool exact, const Vec3* dir): the one function that references
// "Request movement for NPC '%s'. Request id '%u'." (and "Movement request debug"). Out of its own code, each by its instruction bytes:
//   the request's ctor        48 8B D3 48 8D 4C 24 60 E8 <rel>          mov rdx,rbx(npc); lea rcx,[rsp+60h](req); call
//   the path request's base   48 8B CF E8 <rel> 48 8D 05 <rip> C6 87 8C 00 00 00 01   ctor; lea rax,[vftable]; mov byte [rdi+8Ch],1
//   the movement root         48 8B 0D <rip> 48 8B 01 FF 90 A8 00 00 00  mov rcx,[root]; call [rax+0A8h] -> [+0x110] = task manager
//   the queue                 48 8D 54 24 60 48 8B C8 E8 <rel>           lea rdx,[req]; mov rcx,rax(manager); call -> request id
//   the request's dtor        the last 48 8D 4C 24 60 E8 <rel> (lea rcx,[req]; call) of the worker
// and the stop: the console door wh_ai_CancelDebugMovement (the one function that references its own argument error text) ends in a
// tail jump to the manager's cancel by request id: 45 33 C9 45 33 C0 8B D3 48 8B C8 48 83 C4 60 5B E9 <rel>.
// Each target is checked by its own bytes before use (the ctor writes the speed default, +0xF8 = 1; the cancel clears the task's id;
// the dtor releases the debug name at +0x258). A build that moves any of it leaves the request unarmed, and the status says which piece
// was not found.
constexpr const char* kWorkerText = "Request movement for NPC '%s'. Request id '%u'.";
constexpr const char* kWorkerText2 = "Movement request debug";
constexpr const char* kCancelText = "Incorrect number of arguments specified. The expected argument is request id";
constexpr const char* kIncludeFlagsCVar = "wh_ai_FindPathIncludeFlags";
constexpr size_t kReqSize = 0x260;          // the request (its last member, the debug name, at +0x258)
constexpr size_t kReqPath = 0x08;           // the path request (owned by the request; the task clones it)
constexpr size_t kReqSpeed = 0xF8;          // the speed enum (wo215_rules.h speed_enum)
constexpr size_t kPathSize = 0xA0;          // S_PathFindingRequestDefault
constexpr size_t kNpcAgentType = 0x208;     // C_NPC vtable: the navigation agent type (int*)
constexpr size_t kNpcPosition = 0x50;       // C_NPC vtable: its position (Vec3*)
constexpr size_t kNpcWuid = 0x10;           // C_NPC: the soul's WUID
constexpr size_t kMgrNpcOf = 0x20;          // C_NPCManager vtable: the C_NPC of an entity id (the debug door's own lookup)
constexpr uint32_t kNoRequest = 0xFFFFFFFFu;
// The AI update (C_XGenAIModule::UpdateInternal, found by its profiler label): a job on a worker thread, where the engine's brains make
// their own movement requests. The mod makes every request of its own there too (ai_drain, an entry hook): a9's joiner crashed in that
// update's navigation while a task's request was replaced on the main thread -- freeing the path request the update was walking.
constexpr const char* kAiUpdateText = "wh::xgenaimodule::C_XGenAIModule::UpdateInternal";
void ai_update_cb();
uint64_t ai_update_detour(void* self, float dt);
void* g_aiOrig = nullptr;   // the trampoline to the update itself (written before the patch goes in)
std::atomic<bool> g_hooked{false};

struct Api {
    void* reqCtor = nullptr;
    void* reqDtor = nullptr;
    void* pathBase = nullptr;
    void* pathVft = nullptr;
    void** rootSlot = nullptr;
    void* queue = nullptr;
    void* cancel = nullptr;
    void* taskOf = nullptr;     // the manager's get-or-create of an NPC's task (the queue's own first call)
    void* taskCancel = nullptr; // the task's own cancel (the queue's, before a new request: no manager mutex)
    void* const* vftNpc = nullptr;
    void* const* vftNpcMgr = nullptr;
    void* const* vftTask = nullptr; // C_MovementTask (RTTI)
    bool armed = false;
    const char* why = "not installed";
} g_api;
std::atomic<bool> g_armed{false};

const uint8_t* find_seq(const uint8_t* code, size_t n, const uint8_t* pat, size_t pn, const uint8_t* mask, size_t from = 0) {
    for (size_t i = from; i + pn <= n; ++i) {
        bool ok = true;
        for (size_t k = 0; k < pn && ok; ++k) ok = !mask || mask[k] ? code[i + k] == pat[k] : true;
        if (ok) return code + i;
    }
    return nullptr;
}
const void* rel32_target(const uint8_t* base, const uint8_t* copy, const uint8_t* insnInCopy, size_t relOff, size_t insnEnd) {
    int32_t d = 0;
    std::memcpy(&d, insnInCopy + relOff, 4);
    return base + (insnInCopy - copy) + insnEnd + d;
}
bool body_has(const void* fn, const uint8_t* pat, size_t pn, size_t window) {
    uint8_t b[0x200]{};
    if (window > sizeof b || !rd_bytes(fn, b, window)) return false;
    return find_seq(b, window, pat, pn, nullptr) != nullptr;
}
// WO-216: the same over a longer function, and the target of the call that follows a pattern ([pattern][E8 rel32])
bool body_has_long(const void* fn, const uint8_t* pat, size_t pn, size_t window) {
    static uint8_t b[0x600];
    if (window > sizeof b || !rd_bytes(fn, b, window)) return false;
    return find_seq(b, window, pat, pn, nullptr) != nullptr;
}
void* call_after(const void* fn, size_t window, const uint8_t* pat, size_t pn) {
    static uint8_t b[0x600];
    if (window > sizeof b || !rd_bytes(fn, b, window)) return nullptr;
    const uint8_t* m = find_seq(b, window, pat, pn, nullptr);
    if (!m || m + pn + 5 > b + window || m[pn] != 0xE8) return nullptr;
    return const_cast<void*>(rel32_target(static_cast<const uint8_t*>(fn), b, m + pn, 1, 5));
}

// The movement task: the queue starts it with (task, request, id); the request id is at +10h, -1 when none runs.
constexpr size_t kTaskId = 0x10;
constexpr size_t kMgrListHead = 0x10;   // the manager's std::unordered_map<WUID, C_MovementTask*>: its list's head (node: next +0, key +10h, value +18h)

void resolve_tasks(HMODULE xg, const anchor::Range& text) {
    // the task's start: the queue's call after the id (mov r8d,ebx; mov rdx,r14; mov rcx,rdi; call <start>)
    static const uint8_t pStart[] = {0x44, 0x8B, 0xC3, 0x49, 0x8B, 0xD6, 0x48, 0x8B, 0xCF};
    static const uint8_t vId[] = {0x48, 0x8D, 0x56, 0x20, 0x89, 0x5F, 0x10, 0x48, 0x8D, 0x8F, 0x68, 0x01, 0x00, 0x00};
    void* start = call_after(g_api.queue, 0x90, pStart, sizeof pStart);
    if (start && text.contains(start) && body_has_long(start, vId, sizeof vId, 0x500))
        g_api.vftTask = anchor::find_vftable(xg, ".?AVC_MovementTask@navigation@xgenaimodule@wh@@", 0);
    if (!g_api.vftTask) logf("WO215-REQ the movement tasks cannot be walked on this build (the task's start or its type not found)");
}

void resolve() {
    HMODULE xg = GetModuleHandleA("XGenAIModule.dll");
    if (!xg) { g_api.why = "XGenAIModule.dll not loaded"; return; }
    anchor::Range text{};
    if (!anchor::section(xg, ".text", &text)) { g_api.why = "XGenAI .text not found"; return; }
    int n1 = 0, n2 = 0, n3 = 0;
    const uint8_t* worker = anchor::function_by_string(xg, kWorkerText, &n1);
    const uint8_t* worker2 = anchor::function_by_string(xg, kWorkerText2, &n2);
    const uint8_t* cancelDoor = anchor::function_by_string(xg, kCancelText, &n3);
    if (!worker || n1 != 1 || worker != worker2 || n2 != 1) { g_api.why = "the movement request's worker (its two texts) not found as one function"; return; }
    if (!cancelDoor || n3 != 1) { g_api.why = "the cancel door (its argument text) not found as one function"; return; }
    anchor::Range wr{};
    if (!anchor::function_range(xg, worker, &wr)) { g_api.why = "the worker's range unknown"; return; }
    // the worker is one primary function with chained fragments; its bytes up to the dtor call are within 0x900 of the entry
    static uint8_t code[0x900];
    const size_t avail = static_cast<size_t>(text.end - worker);
    const size_t n = avail < sizeof code ? avail : sizeof code;
    if (!rd_bytes(worker, code, n)) { g_api.why = "the worker unreadable"; return; }
    static const uint8_t pCtor[] = {0x48, 0x8B, 0xD3, 0x48, 0x8D, 0x4C, 0x24, 0x60, 0xE8};
    static const uint8_t pBase[] = {0x48, 0x8B, 0xCF, 0xE8, 0, 0, 0, 0, 0x48, 0x8D, 0x05, 0, 0, 0, 0, 0xC6, 0x87, 0x8C, 0x00, 0x00, 0x00, 0x01};
    static const uint8_t mBase[] = {1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1};
    static const uint8_t pRoot[] = {0x48, 0x8B, 0x0D, 0, 0, 0, 0, 0x48, 0x8B, 0x01, 0xFF, 0x90, 0xA8, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x08,
                                    0x48, 0x8B, 0x91, 0x10, 0x01, 0x00, 0x00};
    static const uint8_t mRoot[] = {1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1};
    static const uint8_t pQueue[] = {0x48, 0x8D, 0x54, 0x24, 0x60, 0x48, 0x8B, 0xC8, 0xE8};
    // the dtor: lea rcx,[req]; call <dtor>; then the worker's own stack-cookie check (mov rcx,[rbp+1C0h]; xor rcx,rsp)
    static const uint8_t pDtor[] = {0x48, 0x8D, 0x4C, 0x24, 0x60, 0xE8, 0, 0, 0, 0, 0x48, 0x8B, 0x8D, 0xC0, 0x01, 0x00, 0x00, 0x48, 0x33, 0xCC};
    static const uint8_t mDtor[] = {1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1};
    const uint8_t* c = find_seq(code, n, pCtor, sizeof pCtor, nullptr);
    const uint8_t* b = find_seq(code, n, pBase, sizeof pBase, mBase);
    const uint8_t* r = find_seq(code, n, pRoot, sizeof pRoot, mRoot);
    const uint8_t* q = r ? find_seq(code, n, pQueue, sizeof pQueue, nullptr, static_cast<size_t>(r - code)) : nullptr;
    const uint8_t* d = q ? find_seq(code, n, pDtor, sizeof pDtor, mDtor, static_cast<size_t>(q - code)) : nullptr;
    if (!c || !b || !r || !q || !d) { g_api.why = "a piece of the worker's code not found (ctor/path/root/queue/dtor)"; return; }
    g_api.reqCtor = const_cast<void*>(rel32_target(worker, code, c, 9, 13));
    g_api.pathBase = const_cast<void*>(rel32_target(worker, code, b, 4, 8));
    g_api.pathVft = const_cast<void*>(rel32_target(worker, code, b, 11, 15));
    g_api.rootSlot = reinterpret_cast<void**>(const_cast<void*>(rel32_target(worker, code, r, 3, 7)));
    g_api.queue = const_cast<void*>(rel32_target(worker, code, q, 9, 13));
    g_api.reqDtor = const_cast<void*>(rel32_target(worker, code, d, 6, 10));
    // the cancel: the door's tail jump (the door's code is chained fragments: every fragment of its function is scanned)
    //   xor r9d,r9d; xor r8d,r8d; mov edx,ebx(id); mov rcx,rax(manager); add rsp,60h; pop rbx; jmp <cancel>
    static const uint8_t pCancel[] = {0x45, 0x33, 0xC9, 0x45, 0x33, 0xC0, 0x8B, 0xD3, 0x48, 0x8B, 0xC8, 0x48, 0x83, 0xC4, 0x60, 0x5B};
    static const uint8_t pJmp[] = {0xE9};
    const uint8_t* tail = anchor::function_find_sequence(xg, cancelDoor, pCancel, sizeof pCancel, pJmp, sizeof pJmp, 1);
    if (!tail) { g_api.why = "the cancel's tail jump not found in the door"; return; }
    {
        int32_t dd = 0;
        uint8_t t5[sizeof pCancel + 5]{};
        if (!rd_bytes(tail, t5, sizeof t5)) { g_api.why = "the cancel's tail unreadable"; return; }
        std::memcpy(&dd, t5 + sizeof pCancel + 1, 4);
        g_api.cancel = const_cast<uint8_t*>(tail + sizeof pCancel + 5 + dd);
    }
    // the NPC's task, out of the queue's own code: mov rdx,[r14](npc); mov rcx,rsi(manager); call <get-or-create>; mov rdi,rax;
    // cmp byte [rax+2A0h],1 -- the cancel by id is only safe for a request that is still the task's current one (the manager's lookup by id
    // answers a list head's garbage for a finished request: the a1 bench run's first cancel faulted)
    {
        static const uint8_t pTask[] = {0x49, 0x8B, 0x16, 0x48, 0x8B, 0xCE, 0xE8, 0, 0, 0, 0, 0x48, 0x8B, 0xF8, 0x80, 0xB8, 0xA0, 0x02, 0x00, 0x00, 0x01};
        static const uint8_t mTask[] = {1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1};
        uint8_t qc[0x60]{};
        if (!rd_bytes(g_api.queue, qc, sizeof qc)) { g_api.why = "the queue unreadable"; return; }
        const uint8_t* t = find_seq(qc, sizeof qc, pTask, sizeof pTask, mTask);
        if (!t) { g_api.why = "the queue's task lookup not found"; return; }
        g_api.taskOf = const_cast<void*>(rel32_target(static_cast<const uint8_t*>(g_api.queue), qc, t, 7, 11));
        // the task's own cancel: cmp dword [rax+10h],-1; mov [rsp+30h],rbx; je +8; mov rcx,rax; call <task cancel>
        static const uint8_t pTc[] = {0x83, 0x78, 0x10, 0xFF, 0x48, 0x89, 0x5C, 0x24, 0x30, 0x74, 0x08, 0x48, 0x8B, 0xC8, 0xE8};
        const uint8_t* tc = find_seq(qc, sizeof qc, pTc, sizeof pTc, nullptr);
        if (!tc) { g_api.why = "the queue's task cancel not found"; return; }
        g_api.taskCancel = const_cast<void*>(rel32_target(static_cast<const uint8_t*>(g_api.queue), qc, tc, 15, 19));
        static const uint8_t vTc[] = {0xC6, 0x87, 0xA0, 0x02, 0x00, 0x00, 0x01};   // task cancel: mov byte [rdi+2A0h],1 (its own busy flag)
        if (!text.contains(g_api.taskCancel) || !body_has(g_api.taskCancel, vTc, sizeof vTc, 0x80)) { g_api.why = "the task cancel does not set its busy flag"; return; }
        static const uint8_t vTask[] = {0xB9, 0xB0, 0x02, 0x00, 0x00};   // get-or-create: mov ecx,2B0h (a new task's size)
        if (!text.contains(g_api.taskOf) || !body_has(g_api.taskOf, vTask, sizeof vTask, 0x100)) { g_api.why = "the task lookup does not make 0x2B0-byte tasks"; return; }
    }
    // each target by its own bytes
    static const uint8_t vSpeed[] = {0xC7, 0x87, 0xF8, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00};   // ctor: mov dword [rdi+0F8h],1
    static const uint8_t vCancel[] = {0xC7, 0x43, 0x10, 0xFF, 0xFF, 0xFF, 0xFF};                   // cancel: mov dword [rbx+10h],-1
    static const uint8_t vDtor[] = {0x48, 0x8B, 0x89, 0x58, 0x02, 0x00, 0x00};                     // dtor: mov rcx,[rcx+258h]
    if (!text.contains(g_api.reqCtor) || !body_has(g_api.reqCtor, vSpeed, sizeof vSpeed, 0xC0)) { g_api.why = "the request ctor does not set the speed default"; return; }
    if (!text.contains(g_api.cancel) || !body_has(g_api.cancel, vCancel, sizeof vCancel, 0xC0)) { g_api.why = "the cancel does not clear the task's id"; return; }
    if (!text.contains(g_api.reqDtor) || !body_has(g_api.reqDtor, vDtor, sizeof vDtor, 0x40)) { g_api.why = "the request dtor does not release the debug name"; return; }
    if (!text.contains(g_api.pathBase) || !text.contains(g_api.queue)) { g_api.why = "the path ctor or the queue is outside the code"; return; }
    g_api.vftNpc = anchor::find_vftable(xg, ".?AVC_NPC@xgenaimodule@wh@@", 0);
    g_api.vftNpcMgr = anchor::find_vftable(xg, ".?AVC_NPCManager@xgenaimodule@wh@@", 0);
    if (!g_api.vftNpc || !g_api.vftNpcMgr) { g_api.why = "C_NPC / C_NPCManager not found by RTTI"; return; }
    void* const* pv = anchor::find_vftable(xg, ".?AUS_PathFindingRequestDefault@navigation@xgenaimodule@wh@@", 0);
    if (!pv || static_cast<const void*>(pv) != g_api.pathVft) { g_api.why = "the path request's vftable is not S_PathFindingRequestDefault's"; return; }
    // every request on the AI update's own thread: its entry hooked (the expected bytes in hook_prologues.h; any difference refuses)
    int nu = 0;
    const uint8_t* upd = anchor::function_by_string(xg, kAiUpdateText, &nu);
    if (!upd || nu != 1) { g_api.why = "the AI update (its profiler label) not found as one function"; return; }
    if (!g_hooked.load()) {
        const char* hw = nullptr;
        // WO-228 (mp_w228_ai_window): a detour instead of the entry thunk -- the same entry call, and the update's end is known too
        if (!inlinehook::install_detour(const_cast<uint8_t*>(upd), hookpro::kAiUpdateInternal, sizeof hookpro::kAiUpdateInternal,
                                        reinterpret_cast<void*>(&ai_update_detour), &g_aiOrig, &hw)) {
            g_api.why = "the AI update's entry hook was refused (its first bytes differ)";
            logf("WO215-REQ the AI update's hook refused: %s -- the movement request stays unarmed", hw ? hw : "?");
            return;
        }
        g_hooked = true;
    }
    g_api.armed = true;
    g_api.why = "armed";
    g_armed = true;
    char a[96], b2[96], c2[96], d2[96], e2[96], g2[96], h2[96], i2[96];
    anchor::describe(worker, a, sizeof a); anchor::describe(g_api.queue, b2, sizeof b2);
    anchor::describe(g_api.cancel, c2, sizeof c2); anchor::describe(g_api.reqCtor, d2, sizeof d2);
    anchor::describe(g_api.reqDtor, e2, sizeof e2);
    anchor::describe(g_api.taskOf, g2, sizeof g2); anchor::describe(g_api.taskCancel, h2, sizeof h2);
    anchor::describe(g_api.pathBase, i2, sizeof i2);
    char j2[96];
    anchor::describe(upd, j2, sizeof j2);
    resolve_tasks(xg, text);
    logf("WO215-REQ resolver: the movement request armed -- worker %s (by its texts), queue %s, request ctor %s, dtor %s, "
         "path ctor %s, task lookup %s, the stop (the task's own cancel) %s; the manager's cancel %s found, not used; "
         "the path request is S_PathFindingRequestDefault by RTTI; every request made at the AI update's entry %s (its own thread)",
         a, b2, d2, e2, i2, g2, h2, c2, j2);
}

int include_flags() {
    // the worker's own: 0xF, or the CVar when the game has it
    static int s_flags = -1;
    static double s_at = -1e9;
    const double t = now_s();
    if (s_flags >= 0 && t - s_at < 30.0) return s_flags;
    s_at = t;
    int v = 0xF;
    void* con = engine::console();
    void* get = con ? vslot(con, 0xB8) : nullptr;   // IConsole::GetCVar (the worker's own call: [[gEnv+0A8h]]+0B8h)
    void* cv = nullptr;
    KCDMP_FAULT_CALL(site, "wo215::GetCVar");
    if (get && fault::guarded(site, [&] { cv = reinterpret_cast<void* (*)(void*, const char*)>(get)(con, kIncludeFlagsCVar); }) && cv) {
        void* gi = vslot(cv, 0x10);   // ICVar::GetIVal (the worker's [rcx+10h])
        int iv = 0;
        KCDMP_FAULT_CALL(isite, "wo215::GetIVal");
        if (gi && fault::guarded(isite, [&] { iv = reinterpret_cast<int (*)(void*)>(gi)(cv); })) v = iv;
    }
    s_flags = v;
    return v;
}

void* npc_of(uint32_t eid) {
    void* mgr = wo141::x::npc_manager();
    if (!is_a(mgr, g_api.vftNpcMgr)) return nullptr;
    void* get = vslot(mgr, kMgrNpcOf);
    void* npc = nullptr;
    KCDMP_FAULT_CALL(site, "wo215::npc_of");
    if (!get || !fault::guarded(site, [&] { npc = reinterpret_cast<void* (*)(void*, const uint32_t*)>(get)(mgr, &eid); })) return nullptr;
    return is_a(npc, g_api.vftNpc) ? npc : nullptr;
}

void* task_manager() {
    void* root = nullptr;
    if (!g_api.rootSlot || !rd(g_api.rootSlot, 0, &root) || !root) return nullptr;
    void* f1 = vslot(root, 0xA8);
    void* a = nullptr;
    KCDMP_FAULT_CALL(s1, "wo215::movement_root");
    if (!f1 || !fault::guarded(s1, [&] { a = reinterpret_cast<void* (*)(void*)>(f1)(root); }) || !a) return nullptr;
    void* f2 = vslot(a, 0x110);
    void* m = nullptr;
    KCDMP_FAULT_CALL(s2, "wo215::task_manager");
    if (!f2 || !fault::guarded(s2, [&] { m = reinterpret_cast<void* (*)(void*)>(f2)(a); })) return nullptr;
    return m;
}

std::atomic<uint32_t> c_queued{0}, c_refused{0}, c_cancels{0};

// One request: the engine's own sequence (the worker's), with the speed class asked for. The task clones the path request, so
// ours lives on our stack and is destroyed (never freed by the engine) after the queue. Returns the manager's id, kNoRequest if refused.
// WO-221: the calls are made with no fault guard around them -- the manager's queue takes the manager's own mutex, and a fault caught
// inside it would leave it held.
uint32_t queue_request(void* npc, const float target[3], int speedEnum) {
    if (!g_api.armed || !npc) return kNoRequest;
    void* mgr = task_manager();
    if (!mgr) return kNoRequest;
    alignas(16) uint8_t req[kReqSize + 0x40];
    alignas(16) uint8_t path[kPathSize + 0x20];
    std::memset(req, 0, sizeof req);
    std::memset(path, 0, sizeof path);
    const float tgt[3] = {target[0], target[1], target[2]};
    const int flags = include_flags();
    using Ctor = void* (*)(void*, void*);
    using Base = void* (*)(void*);
    using Queue = uint32_t (*)(void*, void*);
    using Dtor = void (*)(void*);
    reinterpret_cast<Ctor>(g_api.reqCtor)(req, npc);
    reinterpret_cast<Base>(g_api.pathBase)(path);
    *reinterpret_cast<void**>(path) = g_api.pathVft;
    path[0x8C] = 1;
    std::memset(path + 0x90, 0, 8);
    std::memset(path + 0x98, 0, 4);
    void* fAgent = *reinterpret_cast<void**>(*reinterpret_cast<uint8_t**>(npc) + kNpcAgentType);
    int tmp = 0;
    const int* agent = reinterpret_cast<const int* (*)(void*, int*)>(fAgent)(npc, &tmp);
    const int32_t at = agent ? *agent : 0;
    std::memcpy(path + 0x08, &at, 4);
    const int32_t fl = flags;
    std::memcpy(path + 0x64, &fl, 4);
    void* fPos = *reinterpret_cast<void**>(*reinterpret_cast<uint8_t**>(npc) + kNpcPosition);
    const float* pos = reinterpret_cast<const float* (*)(void*)>(fPos)(npc);
    if (pos) std::memcpy(path + 0x58, pos, 12);
    std::memcpy(path + 0x80, tgt, 12);
    std::memcpy(path + 0x70, static_cast<const uint8_t*>(npc) + kNpcWuid, 8);
    void* pp = path;
    std::memcpy(req + kReqPath, &pp, 8);
    const int32_t sp = speedEnum;
    std::memcpy(req + kReqSpeed, &sp, 4);
    const uint32_t id = reinterpret_cast<Queue>(g_api.queue)(mgr, req);
    // ours, not the engine's: detach it, destroy it in place (the scalar destructor without the free), then the request
    void* none = nullptr;
    std::memcpy(req + kReqPath, &none, 8);
    void* fDel = *reinterpret_cast<void**>(*reinterpret_cast<uint8_t**>(path));
    reinterpret_cast<void (*)(void*, uint32_t)>(fDel)(path, 0);
    reinterpret_cast<Dtor>(g_api.reqDtor)(req);
    if (id == kNoRequest) c_refused.fetch_add(1, std::memory_order_relaxed);
    else c_queued.fetch_add(1, std::memory_order_relaxed);
    return id;
}

// ---------------------------------------------------------------------------------------------------- the AI update's own thread
// The main thread posts the newest order per body; the AI update's entry carries them out on its own thread, before the update runs
// -- the engine's brains make their requests in the same update. Posting keeps one order per body (a newer one replaces it: a request
// cancels the task's current one by itself), so a paused AI update never piles orders up.
enum : uint8_t { kOrdCancelAny = 5, kOrdGoPlain = 6, kOrdStopPlain = 7 };   // WO-221 C (B1d) and D.2
std::atomic<uint32_t> c_planCancels{0};
struct Order { uint8_t kind = 0; float target[3]{}; int speed = 1; uint32_t seq = 0; };
std::mutex g_ordMu;                                // guards g_orders only (never held across an engine call)
std::unordered_map<uint32_t, Order> g_orders;      // eid -> the newest order not yet carried out
std::atomic<bool> g_ordersPending{false};
std::atomic<uint32_t> g_ordSeq{0}, c_aiTicks{0}, c_drained{0}, c_noNpcAi{0};
std::unordered_map<uint32_t, uint32_t> g_ourId;    // eid -> the request id we last got (the AI update's thread only)

uint32_t post_order(uint32_t eid, uint8_t kind, const float target[3], int speed) {
    Order o;
    o.kind = kind;
    if (target) std::memcpy(o.target, target, 12);
    o.speed = speed;
    o.seq = g_ordSeq.fetch_add(1, std::memory_order_relaxed) + 1;
    {
        std::lock_guard<std::mutex> l(g_ordMu);
        g_orders[eid] = o;
    }
    g_ordersPending.store(true, std::memory_order_release);
    return o.seq;
}

// WO-221: a generic entry through the same door -- work posted from any thread is carried out at the AI update's next entry, on its
// own thread, before the update runs (where the engine's own brains make their AI calls).
std::mutex g_aiFnMu;
std::vector<std::function<void()>> g_aiFns;
std::atomic<bool> g_aiFnsPending{false};
void run_ai_fns() {
    if (!g_aiFnsPending.exchange(false, std::memory_order_acq_rel)) return;
    std::vector<std::function<void()>> work;
    { std::lock_guard<std::mutex> l(g_aiFnMu); work.swap(g_aiFns); }
    for (auto& f : work) f();
}

// The manager's tasks by WUID: its own std::unordered_map, walked through its list (head at +10h; node next +0, key +10h, task +18h)
size_t tasks_by_wuid(void* mgr, std::unordered_map<uint64_t, void*>* out) {
    out->clear();
    void* head = nullptr;
    if (!mgr || !rd(mgr, kMgrListHead, &head) || !head) return 0;
    void* node = nullptr;
    if (!rd(head, 0, &node)) return 0;
    for (int guard = 0; node && node != head && guard < 8192; ++guard) {
        uint64_t w = 0; void* task = nullptr; void* next = nullptr;
        if (!rd(node, 0x10, &w) || !rd(node, 0x18, &task) || !rd(node, 0, &next)) break;
        if (task && is_a(task, g_api.vftTask)) (*out)[w] = task;
        node = next;
    }
    return out->size();
}

void ai_drain() {
    c_aiTicks.fetch_add(1, std::memory_order_relaxed);
    run_ai_fns();
    if (!g_ordersPending.exchange(false, std::memory_order_acq_rel)) return;
    std::unordered_map<uint32_t, Order> work;
    {
        std::lock_guard<std::mutex> l(g_ordMu);
        work.swap(g_orders);
    }
    for (const auto& kv : work) {
        const uint32_t eid = kv.first;
        const Order& o = kv.second;
        void* npc = g_armed.load(std::memory_order_relaxed) ? npc_of(eid) : nullptr;
        if (!npc) {
            if (g_armed.load(std::memory_order_relaxed)) { g_ourId.erase(eid); c_noNpcAi.fetch_add(1, std::memory_order_relaxed); }
        } else if (o.kind == kOrdCancelAny) {
            // WO-221 C (B1d): whatever request the body's movement task holds (its paused brain's last one: the source of the joiner's
            // "Agent is stuck" lines) ends by the task's own cancel -- here, on the AI update's thread at its entry, where the engine's
            // brains make and cancel their requests themselves. The cancel only marks the task's request ended (WO-215 read it whole).
            void* mgr = task_manager();
            static std::unordered_map<uint64_t, void*> s_any;
            uint64_t w = 0;
            if (mgr && rd(npc, kNpcWuid, &w) && tasks_by_wuid(mgr, &s_any)) {
                auto ti = s_any.find(w);
                uint32_t cur = kNoRequest;
                if (ti != s_any.end() && rd(ti->second, 0x10, &cur) && cur != kNoRequest) {
                    void* task = ti->second;
                    // a plain call: an engine AI call of this work order runs under no fault guard (the task was looked up just now,
                    // on this thread, in the manager's own table; the reads above are memory reads only)
                    reinterpret_cast<void (*)(void*)>(g_api.taskCancel)(task);
                    const bool okc = true;
                    const uint32_t k = c_planCancels.fetch_add(1, std::memory_order_relaxed) + 1;
                    if (k <= 60 || k % 200 == 0)
                        logf("WO221-PLAN eid=0x%X its own movement request %u (left by its paused brain) %s by the task's own cancel, on the AI update's thread [n=%u]",
                             eid, cur, okc ? "cancelled" : "NOT cancelled", k);
                }
            }
        } else if (o.kind == kOrdStopPlain) {
            // WO-221 D.2: our own request ends by the task's own cancel, plain, only while it is still the body's current one
            auto it = g_ourId.find(eid);
            if (it != g_ourId.end()) {
                void* mgr = task_manager();
                static std::unordered_map<uint64_t, void*> s_own;
                uint64_t w = 0;
                if (mgr && rd(npc, kNpcWuid, &w) && tasks_by_wuid(mgr, &s_own)) {
                    auto ti = s_own.find(w);
                    uint32_t cur = kNoRequest;
                    if (ti != s_own.end() && rd(ti->second, 0x10, &cur) && cur == it->second) {
                        reinterpret_cast<void (*)(void*)>(g_api.taskCancel)(ti->second);
                        c_cancels.fetch_add(1, std::memory_order_relaxed);
                    }
                }
                g_ourId.erase(it);
            }
        } else {
            const uint32_t id = queue_request(npc, o.target, o.speed);
            if (id != kNoRequest) g_ourId[eid] = id; else g_ourId.erase(eid);
        }
        c_drained.fetch_add(1, std::memory_order_relaxed);
    }
}

void ai_update_cb() {
    try { ai_drain(); } catch (...) {}   // never an exception into the engine's job
}

// ------------------------------------------------------------------------------------- WO-228: the AI update's window (mp_w228_ai_window)
// Two crash reports of this WO's bench (the joiner's game, an AI worker thread, XGenAIModule+0x104e0cf / +0x104e108) each came
// 30-60 ms after the main thread froze a woken copy again (wh_ai_PauseNPC through the console, wo216.cpp b_actions), and were first
// read as that command overlapping the AI update, a job on a worker thread. THAT READING WAS WRONG, by this window's own counters:
// the main thread waits for the job at a fixed point of its frame, our tick is not inside it, and in every run the two sides met 0
// times. The crash is the tear-down of a behaviour tree that was resumed after our wake (wo226_sched.cpp, the tree gate; carry_out.cpp,
// the freeze hold; docs/WO-228-findings.md 7.8). The window stays: the console commands queue a request into a list the update reads
// without a lock, and an uncontended lock an update costs nothing. The update -- C_XGenAIModule::UpdateInternal(this, float dt), one
// call site -- runs inside a lock of ours, and the main thread's own brain commands take the same lock.
// Never a deadlock: the update waits at most 50 ms for the main thread and then runs anyway (counted, logged); the main thread waits
// at most the caller's bound and then leaves its commands for the next frame.
std::timed_mutex g_aiWin;
std::atomic<uint32_t> c_aiUpdates{0}, c_aiWaited{0}, c_aiGaveUp{0}, c_winAtOnce{0}, c_winWaited{0}, c_winMissed{0};
std::atomic<uint32_t> c_aiEntered{0};   // every update, the window on or off (carry_out.cpp's hold counts by it)
std::atomic<uint64_t> c_aiTotalUs{0}, c_aiMaxUs{0}, c_winWaitMaxUs{0};
uint64_t qpc_us() {
    static LARGE_INTEGER f{};
    if (!f.QuadPart) QueryPerformanceFrequency(&f);
    LARGE_INTEGER c; QueryPerformanceCounter(&c);
    return static_cast<uint64_t>(c.QuadPart) * 1000000ull / static_cast<uint64_t>(f.QuadPart);
}
uint64_t ai_update_detour(void* self, float dt) {
    ai_update_cb();   // the mod's own movement requests, at the update's entry, on its thread
    c_aiEntered.fetch_add(1, std::memory_order_relaxed);
    const auto fn = reinterpret_cast<uint64_t (*)(void*, float)>(g_aiOrig);
    if (!wo228::on(wo228::kBitAiWindow)) return fn(self, dt);
    struct Hold {
        bool got = false;
        ~Hold() { if (got) g_aiWin.unlock(); }   // also on an unwind through the update
    } h;
    h.got = g_aiWin.try_lock();
    if (!h.got) {
        c_aiWaited.fetch_add(1, std::memory_order_relaxed);
        h.got = g_aiWin.try_lock_for(std::chrono::milliseconds(50));
        if (!h.got) c_aiGaveUp.fetch_add(1, std::memory_order_relaxed);
    }
    const uint64_t t0 = qpc_us();
    const uint64_t r = fn(self, dt);
    const uint64_t us = qpc_us() - t0;
    c_aiUpdates.fetch_add(1, std::memory_order_relaxed);
    c_aiTotalUs.fetch_add(us, std::memory_order_relaxed);
    uint64_t m = c_aiMaxUs.load(std::memory_order_relaxed);
    while (us > m && !c_aiMaxUs.compare_exchange_weak(m, us, std::memory_order_relaxed)) {}
    return r;
}

float dist2d(const float* a, const float* b) { const float dx = a[0] - b[0], dy = a[1] - b[1]; return std::sqrt(dx * dx + dy * dy); }
bool player_pos(float out[3]) {
    void* e = engine::entity_by_id(0x7777);   // the local player's entity id (WO-125)
    return e && engine::entity_world_pos(e, out);
}

// ---------------------------------------------------------------------------------------------------- ops
uint8_t op(uint8_t opc, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    if (opc == kOpConfig) {
        if (len != 5 || cap < 4) return wo163::kRBadRequest;
        uint32_t bits = 0;
        std::memcpy(&bits, body + 1, 4);
        const uint32_t was = g_bits.exchange(bits);
        if (was != bits || !g_configured.exchange(true))
            logf("WO215-CFG bits=0x%X (was 0x%X; twin off 0x%X): ladder=%d letgo_cull=%d activity_line=%d dormant=%d ghost_fight=%d probe_all=%d",
                 bits, was, twin_off(), on(kBitLadder), on(kBitLetGoCull), on(kBitActivityLine), on(kBitDormant), on(kBitGhostFight), on(kBitProbeAll));
        const uint32_t eff = bits & ~twin_off();
        std::memcpy(out, &eff, 4);
        *outLen = 4;
        return wo163::kROk;
    }
    if (opc == kOpStatus) {
        char t[2000];
        int n = status(t, sizeof t);
        if (n < 0) n = 0;
        if (static_cast<size_t>(n) >= sizeof t) n = static_cast<int>(sizeof t) - 1;
        if (static_cast<size_t>(n) > cap) n = static_cast<int>(cap);
        std::memcpy(out, t, static_cast<size_t>(n));
        *outLen = static_cast<size_t>(n);
        return wo163::kROk;
    }
    if (opc == kOpGhostLook) {   // WO-233 H16: [nameLen:1][name] -> [link:1] (255 = looked at lately, skipped); rides the "dormant" switch
        if (len < 2 || cap < 1 || body[1] == 0 || len != static_cast<size_t>(body[1]) + 2) return wo163::kRBadRequest;
        if (!wo215rules::ghost_look(on(kBitDormant))) { out[0] = 254; *outLen = 1; return wo163::kROk; }
        char nm[80]{};
        std::memcpy(nm, body + 2, (std::min)(static_cast<size_t>(body[1]), sizeof nm - 1));
        out[0] = ghost_look_op(nm);
        *outLen = 1;
        return wo163::kROk;
    }
    return wo163::kRBadRequest;
}

void install_reg() { resolve(); }
void tick_reg() { tick(); }
int status_reg(char* out, int n) { return status(out, n); }
const bool kReg = wo203::reg_op(kOpConfig, &op) && wo203::reg_op(kOpStatus, &op) && wo203::reg_op(kOpGhostLook, &op) &&
                  wo203::reg_install("w215", &install_reg) && wo203::reg_tick("w215", &tick_reg) && wo203::reg_status("w215", &status_reg);

double g_lastLine = 0;

// ---------------------------------------------------------------------------------------------------- D.1 the census (host)
struct Census {
    bool dormant = false;
    double checkAt = -1e9;
    double ruleSince = -1;   // since when the dormant rule holds (hysteresis: 2 s to go dormant, at once to wake)
    double since = 0;
    bool fbEmpty = false, physics = false, brainRun = false;
};
std::unordered_map<uint32_t, Census> g_census;
std::atomic<uint32_t> c_dormantNow{0}, c_wentDormant{0}, c_woke{0}, c_dormantSkips{0};
constexpr double kCensusEveryS = 0.5, kDormantAfterS = 2.0;

std::unordered_map<uint32_t, std::string> g_ghosts;   // D.1 (joiner): copies whose combat actor the engine could not set up
std::atomic<uint32_t> c_ghosts{0};

// WO-233 H16: the measuring step -- which link of the combat-actor validate's chain is null on a ghost (main thread only; the op runs there)
std::atomic<uint32_t> c_look[static_cast<int>(GhostLink::kCount)]{};
std::atomic<uint32_t> c_lookAsked{0}, c_lookSkipped{0};
std::unordered_map<std::string, double> g_lookAt;   // by name: when it was last looked at

// The class behind an object's vptr (RTTI; logs only), "-" when unreadable. Raw, guarded reads.
std::string rtti_of(const void* obj) {
    void* vt = nullptr; void* col = nullptr;
    if (!obj || !rd(obj, 0, &vt) || !vt || !rd(vt, static_cast<size_t>(-8), &col) || !col) return "-";
    uint32_t sig = 0, tdRva = 0, selfRva = 0;
    if (!rd(col, 0, &sig) || sig != 1 || !rd(col, 12, &tdRva) || !rd(col, 20, &selfRva)) return "-";
    const char* base = static_cast<const char*>(col) - selfRva;
    char nm[80]{};
    for (int i = 0; i < 79; ++i) { char ch = 0; if (!rd(base + tdRva + 0x10, i, &ch) || !ch) break; nm[i] = ch; }
    return nm[0] ? nm : "-";
}
// The three links of the validate's gate 1 for one C_Actor, raw reads, nothing called. ca = [actor+0x300] (the engine's own combat actor, null
// after a failed init); the control body is read the same way.
struct ChainView { void* actor = nullptr; void* ca = nullptr; void* p = nullptr; void* i = nullptr; void* q = nullptr; GhostLink link = GhostLink::NoBody; };
constexpr size_t kActorModel = 0x2F0, kActorCombat = 0x300, kLink = 0x18;
ChainView read_chain(void* actor) {
    ChainView v;
    v.actor = actor;
    ChainRead rp, ri, rq;
    if (actor) {
        void* c = nullptr;
        if (rd(actor, kActorCombat, &c)) v.ca = c;
        rp.ok = rd(actor, kActorModel, &v.p); rp.nonNull = rp.ok && v.p;
        if (rp.nonNull) { ri.ok = rd(v.p, kLink, &v.i); ri.nonNull = ri.ok && v.i; }
        if (ri.nonNull) { rq.ok = rd(v.i, kLink, &v.q); rq.nonNull = rq.ok && v.q; }
    }
    v.link = classify_chain(true, actor != nullptr, rp, ri, rq);
    return v;
}

} // namespace

bool on(uint32_t bit) { return (g_bits.load(std::memory_order_relaxed) & ~twin_off() & bit) != 0; }
bool route_armed() { return g_armed.load(std::memory_order_relaxed); }

// WO-228 (mp_w228_ai_window), the main thread's side: its own brain commands run only while the AI update is not running
uint32_t ai_updates() { return c_aiEntered.load(std::memory_order_relaxed); }
bool ai_window_known() { return g_hooked.load(std::memory_order_relaxed) && wo228::on(wo228::kBitAiWindow); }
bool ai_window_enter(double waitMs) {
    if (g_aiWin.try_lock()) { c_winAtOnce.fetch_add(1, std::memory_order_relaxed); return true; }
    const uint64_t t0 = qpc_us(), lim = static_cast<uint64_t>(waitMs * 1000.0);
    for (;;) {
        YieldProcessor();
        if (g_aiWin.try_lock()) {
            const uint64_t us = qpc_us() - t0;
            c_winWaited.fetch_add(1, std::memory_order_relaxed);
            uint64_t m = c_winWaitMaxUs.load(std::memory_order_relaxed);
            while (us > m && !c_winWaitMaxUs.compare_exchange_weak(m, us, std::memory_order_relaxed)) {}
            return true;
        }
        if (qpc_us() - t0 >= lim) { c_winMissed.fetch_add(1, std::memory_order_relaxed); return false; }
    }
}
void ai_window_leave() { g_aiWin.unlock(); }
int ai_window_status(char* out, int n) {
    const uint32_t u = c_aiUpdates.load(std::memory_order_relaxed);
    return std::snprintf(out, static_cast<size_t>(n),
        "ai_window=%s hooked=%d updates=%u update_ms_mean=%.2f update_ms_max=%.2f update_waited_for_main=%u update_gave_up=%u "
        "main_at_once=%u main_waited=%u main_wait_ms_max=%.2f main_missed=%u",
        wo228::on(wo228::kBitAiWindow) ? "on" : "off", g_hooked.load(std::memory_order_relaxed) ? 1 : 0, u,
        u ? static_cast<double>(c_aiTotalUs.load(std::memory_order_relaxed)) / 1000.0 / u : 0.0,
        static_cast<double>(c_aiMaxUs.load(std::memory_order_relaxed)) / 1000.0, c_aiWaited.load(std::memory_order_relaxed),
        c_aiGaveUp.load(std::memory_order_relaxed), c_winAtOnce.load(std::memory_order_relaxed), c_winWaited.load(std::memory_order_relaxed),
        static_cast<double>(c_winWaitMaxUs.load(std::memory_order_relaxed)) / 1000.0, c_winMissed.load(std::memory_order_relaxed));
}

uint32_t order_go(uint32_t eid, const float target[3], uint8_t gait) {
    return post_order(eid, kOrdGoPlain, target, speed_enum(static_cast<Gait>(gait < kGaits ? gait : 0)));
}
void order_stop(uint32_t eid) { post_order(eid, kOrdStopPlain, nullptr, 0); }
bool ai_post(std::function<void()> fn) {
    if (!g_hooked.load(std::memory_order_relaxed)) return false;   // no door: the caller decides
    { std::lock_guard<std::mutex> l(g_aiFnMu); g_aiFns.push_back(std::move(fn)); }
    g_aiFnsPending.store(true, std::memory_order_release);
    return true;
}
void cancel_own_plan(uint32_t eid) {
    if (!eid || !g_armed.load(std::memory_order_relaxed) || !g_hooked.load(std::memory_order_relaxed)) return;
    post_order(eid, kOrdCancelAny, nullptr, 0);
}
uint32_t plan_cancels() { return c_planCancels.load(std::memory_order_relaxed); }

bool dormant_host(uint32_t eid, void* ent, const char* name, double now) {
    if (!on(kBitDormant) || !eid || !ent) return false;
    Census& c = g_census[eid];
    if (now - c.checkAt < kCensusEveryS) { if (c.dormant) c_dormantSkips.fetch_add(1, std::memory_order_relaxed); return c.dormant; }
    c.checkAt = now;
    wo187::ScopeInfo sc[8];
    const int n = wo187::read_all_scopes(eid, sc, 8);
    bool fbKnown = false, fbEmpty = false;
    for (int i = 0; i < n; ++i)
        if (sc[i].ok && !std::strcmp(sc[i].name, "FullBody")) { fbKnown = true; fbEmpty = sc[i].empty; }
    npcdrive::PhysicsStatus ps{};
    const bool physKnown = npcdrive::physics_status(ent, &ps);
    uint64_t w = 0; int st = -1, mask = -1;
    const bool brainKnown = actions::brain_state(ent, &w, &st, &mask);
    c.fbEmpty = fbKnown && fbEmpty;
    c.physics = physKnown && ps.present;
    c.brainRun = brainKnown && st == 0;
    // the rule (wo215_rules.h dormant): no action on the full body (no stance, no activity), and no brain running or no physics
    // (the encounter pools' parked bodies: no physics; a suspended brain) -- unknown reads never make a body dormant
    const bool rule = fbKnown && fbEmpty && ((brainKnown && st != 0) || (physKnown && !ps.present));
    if (!rule) {
        c.ruleSince = -1;
        if (c.dormant) {
            c.dormant = false;
            c_dormantNow.fetch_sub(1, std::memory_order_relaxed);
            const uint32_t k = c_woke.fetch_add(1, std::memory_order_relaxed) + 1;
            logf("WO215-CENSUS npc=%s woke after %.1f s dormant (full body %s, physics %s, brain %s): streamed again, a normal spawn on the joiner [n=%u]",
                 name ? name : "?", now - c.since, c.fbEmpty ? "empty" : "acting", c.physics ? "yes" : "none", c.brainRun ? "running" : "not running", k);
        }
        return false;
    }
    if (c.ruleSince < 0) c.ruleSince = now;
    if (!c.dormant && now - c.ruleSince >= kDormantAfterS) {
        c.dormant = true;
        c.since = now;
        c_dormantNow.fetch_add(1, std::memory_order_relaxed);
        const uint32_t k = c_wentDormant.fetch_add(1, std::memory_order_relaxed) + 1;
        // WO-216 B: how far from the host's player each parked body is (the briefing's distribution; the leash is not acted on)
        float me[3]{}, at[3]{};
        const bool haveD = player_pos(me) && engine::entity_world_pos(ent, at);
        logf("WO215-CENSUS npc=%s dormant (full body empty, physics %s, brain %s state=%d): not streamed until it wakes dist_host_m=%.0f [n=%u]",
             name ? name : "?", c.physics ? "yes" : "none", c.brainRun ? "running" : "not running", st, haveD ? dist2d(me, at) : -1.0f, k);
    }
    return c.dormant;
}

void note_ghost(uint32_t eid, const char* name) {
    if (!eid) return;
    if (g_ghosts.count(eid)) return;
    g_ghosts[eid] = name ? name : "?";
    const uint32_t k = c_ghosts.fetch_add(1, std::memory_order_relaxed) + 1;
    logf("WO215-GHOST npc=%s eid=0x%X: the engine could not set up its combat actor -- unbound and parked, never left standing [n=%u]", name ? name : "?", eid, k);
}
bool ghost(uint32_t eid) { return g_ghosts.count(eid) != 0; }

// WO-233 H16 (the joiner, main thread: a pipe op runs in the frame's task, pipe_server.cpp run_sync_bounded -> main_thread::post). The agent
// reports a body whose combat actor the engine could not set up; this reads the validate's gate-1 chain raw and logs which link is null.
// Nothing is called in the engine and nothing is changed. The control: the first other bound copy that has a combat actor.
uint8_t ghost_look_op(const char* name) {
    c_lookAsked.fetch_add(1, std::memory_order_relaxed);
    if (!name || !*name) return static_cast<uint8_t>(GhostLink::kCount);
    const double now = now_s();
    auto it = g_lookAt.find(name);
    if (it != g_lookAt.end() && now - it->second < kGhostLookEveryS) { c_lookSkipped.fetch_add(1, std::memory_order_relaxed); return 255; }
    if (g_lookAt.size() > 2048) g_lookAt.clear();
    g_lookAt[name] = now;
    void* ent = npcdrive::entity_by_name(name);
    const uint32_t eid = ent ? engine::entity_id(ent) : 0;
    void* actor = eid ? motion::actor_of(eid) : nullptr;
    ChainView v;
    if (!ent) v.link = GhostLink::NoBody;
    else v = read_chain(actor);
    const uint32_t n = c_look[static_cast<int>(v.link)].fetch_add(1, std::memory_order_relaxed) + 1;
    uint32_t total = 0;
    for (auto& c : c_look) total += c.load(std::memory_order_relaxed);
    if (look_line_due(total)) {
        ChainView ctl;
        uint32_t ctlEid = 0;
        npcdrive::BoundBody bb[48];
        const int nb = npcdrive::bound_bodies(bb, 48);
        for (int k = 0; k < nb && !ctlEid; ++k) {
            if (bb[k].eid == eid || g_ghosts.count(bb[k].eid)) continue;
            ChainView c = read_chain(motion::actor_of(bb[k].eid));
            if (c.actor && c.ca) { ctl = c; ctlEid = bb[k].eid; }
        }
        logf("WO215-GHOST-LOOK npc=%s eid=0x%X actor=%p combat_actor=%p | P=[actor+0x2F0]=%p %s | I=[P+0x18]=%p | Q=[I+0x18]=%p %s | null_link=%s | control eid=0x%X "
             "combat_actor=%p P=%p %s I=%p Q=%p %s link=%s [n=%u of %u]",
             name, eid, v.actor, v.ca, v.p, rtti_of(v.p).c_str(), v.i, v.q, rtti_of(v.q).c_str(), ghost_link_name(v.link),
             ctlEid, ctl.ca, ctl.p, rtti_of(ctl.p).c_str(), ctl.i, ctl.q, rtti_of(ctl.q).c_str(), ctlEid ? ghost_link_name(ctl.link) : "none", n, total);
    }
    return static_cast<uint8_t>(v.link);
}
// The counters, for the status line: look=<asked>/<skipped> then each outcome that happened.
static int look_status(char* out, size_t n) {
    int k = std::snprintf(out, n, "ghost_look asked=%u skipped=%u", c_lookAsked.load(), c_lookSkipped.load());
    for (int i = 0; i < static_cast<int>(GhostLink::kCount) && k > 0 && static_cast<size_t>(k) < n; ++i) {
        const uint32_t c = c_look[i].load();
        if (c) k += std::snprintf(out + k, n - static_cast<size_t>(k), " %s=%u", ghost_link_name(static_cast<GhostLink>(i)), c);
    }
    return k;
}

void tick() {
    const double now = now_s();
    if (now - g_lastLine >= 30.0) {
        g_lastLine = now;
        char t[2000];
        if (status(t, sizeof t) > 0 && (c_queued.load() || c_refused.load())) logf("WO215-STATUS %s", t);
    }
}

int status(char* out, int n) {
    uint32_t wc[6]{}, miss = 0;
    wo208::w215_counters(wc, &miss);
    char lookTxt[200];
    look_status(lookTxt, sizeof lookTxt);
    return std::snprintf(out, static_cast<size_t>(n),
                         "w215 bits=0x%X twin_off=0x%X configured=%d | A.0 request=%s (%s) queued=%u refused=%u cancels=%u ai_hook=%d ai_ticks=%u drained=%u no_npc_ai=%u "
                         "| D.1 census dormant_now=%u went_dormant=%u woke=%u skipped_sends=%u ghosts=%u | %s | C activity_missing_now=%u refused_here=%u "
                         "refused_rest=%u ladder_bases=%u stale_ours=%u dormant_host_parks=%u npc_state_paths=%u",
                         g_bits.load(), twin_off(), g_configured.load() ? 1 : 0, g_armed.load() ? "armed" : "unarmed", g_api.why, c_queued.load(),
                         c_refused.load(), c_cancels.load(), g_hooked.load() ? 1 : 0, c_aiTicks.load(), c_drained.load(), c_noNpcAi.load(),
                         c_dormantNow.load(), c_wentDormant.load(), c_woke.load(), c_dormantSkips.load(), c_ghosts.load(), lookTxt,
                         miss, wc[1], wc[2], wc[0], wc[4], wc[3], wc[5]);
}

} // namespace kcdmp::wo215
