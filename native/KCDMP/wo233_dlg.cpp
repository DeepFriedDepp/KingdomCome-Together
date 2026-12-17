// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-233 Phase 2 item 3: the leader's answer in a story conversation the host's world plays (wo233_dlg.h).
//
// What the build was read for (DialogModule.dll; every number below is checked on the running build or read from its own code):
//   * C_DialogInstance::Update(inst, dt) -- the one function with the code
//       mov rcx,[rdi+<inter>]; test rcx,rcx; jz; mov rax,[rcx+<queue>]; cmp byte [rax],0; jz; call <HandleInput>
//     (inter = +0x178, queue = +0xA8 on the build read); its own first 14 bytes are hook_prologues.h kDlgUpdate.
//   * HandleInput (the call's target) logs "Topic index '%d' selected." -- checked, the target must reference that string.
//   * the input queue's Push(q, code): the target the game's own dialog action callbacks tail-jump to (mov rcx,[rbx+8]; mov edx,<code>;
//     add rsp,20h; pop rbx; jmp Push); at least five of them, all to one target, or nothing is armed.
//   * interaction: rows vector +0x08/+0x10 (0x58 bytes a row), wheel mode +0xA0, confirm accepted +0xA1 (set to 1 only by the function
//     that shows the options, read only by HandleInput's confirm/cancel/chat cases), cursor +0xB0, first/last row +0xB8/+0xBC, step
//     +0xC0, nested topic +0xC4, chat +0xCA, ended +0xCB. instance: the skip cooldown float +0x410 (set from wh_dlg_SkipCooldown when a
//     response starts, counted down by dt right before the skip poll, which leaves the queue untouched while it is above 0).
// Everything runs inside the engine's own Update call, on the engine's thread; the only engine function called is Push (the one the
// game's own key callbacks call). The queue is only written (never read beyond its element count).
#include "wo233_dlg.h"
#include "anchors.h"
#include "fault_guard.h"
#include "hook_prologues.h"
#include "inline_hook.h"
#include "log.h"

#include <windows.h>
#include <atomic>
#include <cstdio>
#include <cstring>

namespace kcdmp::wo233dlg {

namespace {

constexpr ptrdiff_t kRowsBegin = 0x08, kRowsEnd = 0x10, kWheel = 0xA0, kAccept = 0xA1, kCursor = 0xB0, kFirst = 0xB8, kLast = 0xBC,
                    kStep = 0xC0, kSub = 0xC4, kChat = 0xCA, kEnded = 0xCB, kQueueCount = 0x28, kCooldown = 0x410;
constexpr int kCodePrev = 0, kCodeNext = 1, kCodeConfirm = 2, kCodeSkip = 3;
constexpr float kHoldCooldown = 1.0f;
constexpr int kMaxMoves = 16;
constexpr ULONGLONG kPickStaleMs = 20000;
// Push's own first bytes on the build read (a function we CALL: the build-identity check): mov [rsp+8],rbx; mov [rsp+10h],rbp;
// mov [rsp+18h],rsi; mov [rsp+20h],rdi; push r14; sub rsp,20h
constexpr uint8_t kDlgQueuePush[26] = {0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x6C, 0x24, 0x10, 0x48, 0x89, 0x74,
                                       0x24, 0x18, 0x48, 0x89, 0x7C, 0x24, 0x20, 0x41, 0x56, 0x48, 0x83, 0xEC, 0x20};   // a pick not applied within 20 s (no options came) is dropped

using UpdateFn = void (*)(void* inst, float dt);
using PushFn = void (*)(void* q, int code);

UpdateFn g_orig = nullptr;
PushFn g_push = nullptr;
ptrdiff_t g_interOff = 0, g_queueOff = 0;
const char* g_why = "not installed";
std::atomic<bool> g_armed{false};

// the agent's state (any thread writes, the engine's thread reads)
std::atomic<bool> g_led{false}, g_hostMay{false}, g_watch{false};
std::atomic<int32_t> g_pickRow{-1};
std::atomic<uint32_t> g_pickSeq{0}, g_skipSeq{0};
std::atomic<ULONGLONG> g_pickAt{0};

// the engine thread's own
uint32_t m_pickDone = 0, m_skipDone = 0;
bool m_rowsShown = false;

// what the last led/watched instance showed (status)
std::atomic<int32_t> s_cursor{-1}, s_first{-1}, s_last{-1}, s_rows{0};
std::atomic<uint32_t> s_accept{0}, s_wheel{0}, s_ended{0};
std::atomic<float> s_cooldown{0.f};
std::atomic<DWORD> s_thread{0};
std::atomic<uint32_t> c_updates{0}, c_withInter{0}, c_heldConfirm{0}, c_restored{0}, c_heldSkip{0}, c_picks{0}, c_pickWait{0},
                      c_pickRefused{0}, c_pickStale{0}, c_skips{0}, c_skipDropped{0}, c_newRows{0}, c_hostMayReset{0};

fault::Site g_readSite{"wo233dlg::read", fault::Kind::Read};
fault::Site g_writeSite{"wo233dlg::write", fault::Kind::Read};
fault::Site g_pushSite{"wo233dlg::push", fault::Kind::Call};

template <class T> bool rd(const void* base, ptrdiff_t off, T* out) {
    if (!base) return false;
    const uintptr_t a = reinterpret_cast<uintptr_t>(base) + static_cast<uintptr_t>(off);
    if (!fault::plausible_address(a)) return false;
    return fault::guarded(g_readSite, [&] { std::memcpy(out, reinterpret_cast<const void*>(a), sizeof(T)); });
}
template <class T> bool wr(void* base, ptrdiff_t off, const T& v) {
    if (!base) return false;
    const uintptr_t a = reinterpret_cast<uintptr_t>(base) + static_cast<uintptr_t>(off);
    if (!fault::plausible_address(a)) return false;
    return fault::guarded(g_writeSite, [&] { std::memcpy(reinterpret_cast<void*>(a), &v, sizeof(T)); });
}

struct View {
    void* q = nullptr;
    uintptr_t rb = 0, re = 0;
    uint8_t wheel = 0, accept = 0, chat = 0, ended = 0;
    int32_t cursor = 0, first = 0, last = 0, step = 0, sub = 0;
    uint64_t queued = 0;
    float cooldown = 0.f;
    bool ok = false;
    bool rows() const { return re > rb && (re - rb) / 0x58 > 0 && (re - rb) / 0x58 <= 32 && !ended; }
};

View read_view(void* inst, void* inter) {
    View v;
    v.ok = rd(inter, g_queueOff, &v.q) && v.q && rd(inter, kRowsBegin, &v.rb) && rd(inter, kRowsEnd, &v.re) && rd(inter, kWheel, &v.wheel) &&
           rd(inter, kAccept, &v.accept) && rd(inter, kChat, &v.chat) && rd(inter, kEnded, &v.ended) && rd(inter, kCursor, &v.cursor) &&
           rd(inter, kFirst, &v.first) && rd(inter, kLast, &v.last) && rd(inter, kStep, &v.step) && rd(inter, kSub, &v.sub) &&
           rd(v.q, kQueueCount, &v.queued) && rd(inst, kCooldown, &v.cooldown);
    return v;
}

void publish(const View& v) {
    s_cursor.store(v.cursor, std::memory_order_relaxed);
    s_first.store(v.first, std::memory_order_relaxed);
    s_last.store(v.last, std::memory_order_relaxed);
    s_rows.store(v.re > v.rb ? static_cast<int32_t>((v.re - v.rb) / 0x58) : 0, std::memory_order_relaxed);
    s_accept.store(v.accept, std::memory_order_relaxed);
    s_wheel.store(v.wheel, std::memory_order_relaxed);
    s_ended.store(v.ended, std::memory_order_relaxed);
    s_cooldown.store(v.cooldown, std::memory_order_relaxed);
    s_thread.store(GetCurrentThreadId(), std::memory_order_relaxed);
}

// The engine's own cursor moves (HandleInput, the plain list): next = c+step, past the last row -> wraps to the first; prev = c-step,
// before the first -> wraps to the last. The fewer presses that reach `want`; -1 when neither reaches it within kMaxMoves.
int moves_to(const View& v, int want, int* code) {
    if (v.step <= 0 || v.last < v.first || want < v.first || want > v.last) return -1;
    auto next = [&](int c) { int n = c + v.step; return n > v.last ? n - 1 + v.first - v.last : n; };
    auto prev = [&](int c) { int n = c - v.step; return n < v.first ? n + v.last - v.first + 1 : n; };
    int a = v.cursor, b = v.cursor;
    for (int k = 0; k <= kMaxMoves; ++k) {
        if (a == want) { *code = kCodeNext; return k; }
        if (b == want) { *code = kCodePrev; return k; }
        a = next(a); b = prev(b);
    }
    return -1;
}

bool push(void* q, int code) {
    return fault::guarded(g_pushSite, [&] { g_push(q, code); });
}

// Returns true when the options' "confirm accepted" byte was held at 0 for this Update (the caller puts it back after).
bool before(void* inst, void* inter, const View& v) {
    const bool rows = v.rows();
    if (rows && !m_rowsShown) { c_newRows.fetch_add(1, std::memory_order_relaxed); if (g_hostMay.exchange(false)) c_hostMayReset.fetch_add(1); }
    m_rowsShown = rows;
    bool released = false;

    // the leader's pick: the cursor moved there by the game's own moves and confirmed, in one Update with nothing else queued
    const uint32_t ps = g_pickSeq.load(std::memory_order_acquire);
    if (ps != m_pickDone) {
        const int want = g_pickRow.load();
        if (GetTickCount64() - g_pickAt.load() > kPickStaleMs) {
            m_pickDone = ps; c_pickStale.fetch_add(1);
            logf("W233-DLG the leader's pick of row %d dropped: no options to take it within %llu s", want, kPickStaleMs / 1000);
        } else if (rows && v.wheel == 0 && v.chat == 0 && v.sub == 0 && v.accept != 0) {
            int code = kCodeNext;
            const int n = moves_to(v, want, &code);
            if (n < 0) {
                m_pickDone = ps; c_pickRefused.fetch_add(1);
                logf("W233-DLG the leader's pick of row %d refused: the options run %d..%d (step %d, cursor %d)", want, v.first, v.last, v.step, v.cursor);
            } else if (v.queued != 0) {
                c_pickWait.fetch_add(1, std::memory_order_relaxed);   // the host's own presses are consumed first (his confirm held); next Update
            } else {
                bool ok = true;
                for (int i = 0; i < n && ok; ++i) ok = push(v.q, code);
                ok = ok && push(v.q, kCodeConfirm);
                m_pickDone = ps;
                if (ok) { c_picks.fetch_add(1); released = true; }
                logf("W233-DLG the leader's pick: row %d (cursor %d, %d %s, then confirm)%s", want, v.cursor, n, code == kCodeNext ? "next" : "prev",
                     ok ? "" : " -- a push faulted");
            }
        }
    }

    // the leader's skip: one skip event and the cooldown opened, while a response plays (no options)
    const uint32_t ss = g_skipSeq.load(std::memory_order_acquire);
    bool skipping = false;
    if (ss != m_skipDone) {
        m_skipDone = ss;
        if (rows) { c_skipDropped.fetch_add(1); }
        else if (v.cooldown >= 0.f && v.cooldown <= 30.f && wr(inst, kCooldown, 0.f) && push(v.q, kCodeSkip)) { c_skips.fetch_add(1); skipping = true; }
    }

    if (g_hostMay.load(std::memory_order_relaxed)) return false;
    // the host's own skip: the cooldown kept above 0 (the skip poll then leaves the queue alone)
    if (!skipping && v.cooldown >= 0.f && v.cooldown < kHoldCooldown && wr(inst, kCooldown, kHoldCooldown)) c_heldSkip.fetch_add(1, std::memory_order_relaxed);
    // the host's own confirm: not accepted while the leader decides
    if (!released && rows && v.accept == 1 && wr(inter, kAccept, static_cast<uint8_t>(0))) { c_heldConfirm.fetch_add(1, std::memory_order_relaxed); return true; }
    return false;
}

void after(void* inter) {
    uint8_t accept = 1, ended = 1;
    uintptr_t rb = 0, re = 0;
    // put the byte back unless the engine itself changed the options meanwhile (a choice taken resets the list and clears it)
    if (rd(inter, kAccept, &accept) && accept == 0 && rd(inter, kEnded, &ended) && ended == 0 && rd(inter, kRowsBegin, &rb) && rd(inter, kRowsEnd, &re) &&
        re > rb && wr(inter, kAccept, static_cast<uint8_t>(1)))
        c_restored.fetch_add(1, std::memory_order_relaxed);
}

void update_detour(void* inst, float dt) {
    c_updates.fetch_add(1, std::memory_order_relaxed);
    const bool led = g_led.load(std::memory_order_relaxed);
    void* inter = nullptr;
    bool held = false;
    if ((led || g_watch.load(std::memory_order_relaxed)) && rd(inst, g_interOff, &inter) && inter) {
        c_withInter.fetch_add(1, std::memory_order_relaxed);
        const View v = read_view(inst, inter);
        if (v.ok) {
            publish(v);
            if (led) held = before(inst, inter, v);
        }
    }
    g_orig(inst, dt);
    if (held) after(inter);
}

// ------------------------------------------------------------------------------------------------ resolve

bool text(HMODULE m, anchor::Range* t) { return anchor::section(m, ".text", t); }

// Update: the function holding "mov rcx,[rdi+X]; test rcx,rcx; jz; mov rax,[rcx+Y]; cmp byte [rax],0; jz; call HI"
const uint8_t* find_update(HMODULE m, const uint8_t** hi) {
    anchor::Range t{};
    if (!text(m, &t)) return nullptr;
    const uint8_t* found = nullptr;
    int n = 0;
    for (const uint8_t* p = t.begin; p + 31 <= t.end; ++p) {
        if (p[0] != 0x48 || p[1] != 0x8B || p[2] != 0x8F || p[7] != 0x48 || p[8] != 0x85 || p[9] != 0xC9 || p[10] != 0x74 || p[12] != 0x48 ||
            p[13] != 0x8B || p[14] != 0x81 || p[19] != 0x80 || p[20] != 0x38 || p[21] != 0x00 || p[22] != 0x74 || p[24] != 0xE8)
            continue;
        int32_t io = 0, qo = 0, rel = 0;
        std::memcpy(&io, p + 3, 4); std::memcpy(&qo, p + 15, 4); std::memcpy(&rel, p + 25, 4);
        if (io <= 0 || io > 0x1000 || qo <= 0 || qo > 0x400) continue;
        const uint8_t* target = p + 29 + rel;
        if (!t.contains(target)) continue;
        ++n;
        found = p; *hi = target;
        g_interOff = io; g_queueOff = qo;
    }
    if (n != 1) return nullptr;
    anchor::Range fr{};
    if (!anchor::function_range(m, found, &fr)) return nullptr;
    return fr.begin;
}

// Push: the one target of the game's own "mov rcx,[rbx+8]; mov edx,<0..8>; add rsp,20h; pop rbx; jmp Push" callbacks
const uint8_t* find_push(HMODULE m, int* callbacks) {
    anchor::Range t{};
    if (!text(m, &t)) return nullptr;
    const uint8_t* target = nullptr;
    int n = 0;
    for (const uint8_t* p = t.begin; p + 19 <= t.end; ++p) {
        if (p[0] != 0x48 || p[1] != 0x8B || p[2] != 0x4B || p[3] != 0x08 || p[4] != 0xBA || p[5] > 8 || p[6] || p[7] || p[8] || p[9] != 0x48 ||
            p[10] != 0x83 || p[11] != 0xC4 || p[12] != 0x20 || p[13] != 0x5B || p[14] != 0xE9)
            continue;
        int32_t rel = 0;
        std::memcpy(&rel, p + 15, 4);
        const uint8_t* to = p + 19 + rel;
        if (target && to != target) { *callbacks = -1; return nullptr; }
        target = to; ++n;
    }
    *callbacks = n;
    return n >= 5 ? target : nullptr;
}

} // namespace

void install() {
    HMODULE m = GetModuleHandleA("DialogModule.dll");
    if (!m) { g_why = "DialogModule.dll not loaded"; logf("W233-DLG not armed: %s", g_why); return; }
    const uint8_t* hi = nullptr;
    const uint8_t* upd = find_update(m, &hi);
    if (!upd) { g_why = "the dialogue's Update (the one call of its input handler) not found once"; logf("W233-DLG not armed: %s", g_why); return; }
    if (!anchor::function_refs(m, hi, anchor::find_cstring(m, "Topic index '%d' selected."))) {
        g_why = "the input handler does not log \"Topic index '%d' selected.\""; logf("W233-DLG not armed: %s", g_why); return;
    }
    int cbs = 0;
    const uint8_t* push = find_push(m, &cbs);
    if (!push || std::memcmp(push, kDlgQueuePush, sizeof kDlgQueuePush) != 0) {
        g_why = "the input queue's Push not found (or its first bytes differ)"; logf("W233-DLG not armed: %s (callbacks %d)", g_why, cbs); return;
    }
    g_push = reinterpret_cast<PushFn>(const_cast<uint8_t*>(push));
    const char* why = nullptr;
    // WO-233: the original is published through the global before the patch goes in (install_impl writes it first): a call on another
    // thread between the patch and a later copy found a null pointer (bench p3-h1: the host crashed calling 0x0 at the dialogue hook's arming)
    if (!inlinehook::install_detour(const_cast<uint8_t*>(upd), hookpro::kDlgUpdate, sizeof hookpro::kDlgUpdate, reinterpret_cast<void*>(&update_detour),
                                    reinterpret_cast<void**>(&g_orig), &why)) {
        g_why = "the patch was refused"; logf("W233-DLG not armed: %s (%s)", g_why, why ? why : "?"); return;
    }
    g_armed.store(true);
    g_why = "armed";
    char a[64], b[64], c[64];
    anchor::describe(upd, a, sizeof a); anchor::describe(hi, b, sizeof b); anchor::describe(push, c, sizeof c);
    logf("W233-DLG armed: C_DialogInstance::Update=%s (interaction +0x%llX, queue +0x%llX -- %s the build read), HandleInput=%s, Push=%s (%d of the "
         "game's own callbacks)", a, static_cast<unsigned long long>(g_interOff), static_cast<unsigned long long>(g_queueOff),
         (g_interOff == 0x178 && g_queueOff == 0xA8) ? "the same as" : "DIFFERENT from", b, c, cbs);
}

int control(uint8_t cmd, int32_t arg, char* out, int n) {
    switch (cmd) {
    case kCmdLedOn: g_led.store(true); g_hostMay.store(false); logf("W233-DLG led: the leader decides (host's confirm and skip held)"); break;
    case kCmdLedOff: g_led.store(false); g_hostMay.store(false); logf("W233-DLG led off"); break;
    case kCmdPick:
        g_pickRow.store(arg); g_pickAt.store(GetTickCount64()); g_pickSeq.fetch_add(1, std::memory_order_release);
        logf("W233-DLG the leader picked row %d (%s)", arg, g_led.load() ? "led" : "NOT led: applied anyway");
        break;
    case kCmdSkip: g_skipSeq.fetch_add(1, std::memory_order_release); break;
    case kCmdHostMay: g_hostMay.store(true); logf("W233-DLG the host may answer (the leader did not, %d s)", arg); break;
    case kCmdHostNot: g_hostMay.store(false); break;
    case kCmdWatch: g_watch.store(arg != 0); break;
    default: break;
    }
    return status(out, n);
}

int status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n),
                         "w233_dlg=%s led=%d host_may=%d watch=%d inter=+0x%llX queue=+0x%llX | cursor=%d rows=%d first=%d last=%d accept=%u wheel=%u "
                         "ended=%u cooldown=%.2f thread=%lu | updates=%u with_inter=%u held_confirm=%u restored=%u held_skip=%u picks=%u pick_wait=%u "
                         "pick_refused=%u pick_stale=%u skips=%u skip_dropped=%u new_rows=%u host_may_reset=%u",
                         g_why, g_led.load() ? 1 : 0, g_hostMay.load() ? 1 : 0, g_watch.load() ? 1 : 0, static_cast<unsigned long long>(g_interOff),
                         static_cast<unsigned long long>(g_queueOff), s_cursor.load(), s_rows.load(), s_first.load(), s_last.load(), s_accept.load(),
                         s_wheel.load(), s_ended.load(), static_cast<double>(s_cooldown.load()), static_cast<unsigned long>(s_thread.load()),
                         c_updates.load(), c_withInter.load(), c_heldConfirm.load(), c_restored.load(), c_heldSkip.load(), c_picks.load(),
                         c_pickWait.load(), c_pickRefused.load(), c_pickStale.load(), c_skips.load(), c_skipDropped.load(), c_newRows.load(),
                         c_hostMayReset.load());
}

} // namespace kcdmp::wo233dlg
