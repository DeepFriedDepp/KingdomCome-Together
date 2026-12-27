// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-228: the native half (wo228.h). Reads of the cutscene player and of one quest node, and one pulse of that node's own input.

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include "wo228.h"
#include "w232nt.h"
#include "wo233_dlg.h"
#include "wo200.h"
#include "wo228_blow.h"
#include "wo137.h"
#include "wo163.h"
#include "wo189.h"
#include "wo203.h"
#include "wo215.h"
#include "anchors.h"
#include "fault_guard.h"
#include "log.h"
#include <windows.h>
#include <atomic>
#include <cstdio>
#include <cstring>
#include <deque>
#include <mutex>
#include <string>

namespace kcdmp::wo228 {

namespace {
struct N { const char* n; uint32_t b; };
const N kNames[] = {{"w228_scene_close", kBitSceneClose}, {"w228_talk_open", kBitTalkOpen}, {"w228_keep_henry", kBitKeepHenry},
                    {"w228_blow_guard", kBitBlowGuard}, {"w228_cam", kBitCam}, {"w228_dance", kBitDance},
                    {"w228_ai_window", kBitAiWindow}, {"w228_head_keep", kBitHead}, {"w228_freeze_hold", kBitFreezeHold}, {"w228_tree_quiet", kBitTreeQuiet},
                    {"w228_talk_keep", kBitTalkKeep}, {"w232_duel_fast", kBitW232DuelFast}, {"w232_duel_reach", kBitW232DuelReach},
                    {"w232_duel_weapon", kBitW232DuelWeapon}, {"w232_duel_clinch_idle", kBitW232DuelClinchGap}, {"w232_duel_half", kBitW232DuelHalf}, {"w232_null_target", kBitW232NullTarget}, {"w232_duel_cue", kBitW232DuelCue},
                    {"w232_dice_npc", kBitW232DiceNpc}};
}

uint32_t twin_off_bits(const char* names) {
    if (!names) return 0;
    uint32_t bits = 0;
    const char* p = names;
    while (*p) {
        while (*p == ',' || *p == ' ') ++p;
        const char* e = p;
        while (*e && *e != ',' && *e != ' ') ++e;
        const size_t len = static_cast<size_t>(e - p);
        if (len == 3 && std::strncmp(p, "all", 3) == 0) bits |= kBitsAll;
        for (const N& x : kNames) if (std::strlen(x.n) == len && std::strncmp(p, x.n, len) == 0) bits |= x.b;
        p = e;
    }
    return bits;
}

namespace {

// The engine's layout (each object's class is checked by RTTI before any of it is used; read from the build this order worked on):
constexpr ptrdiff_t kHandlerCfg = 0x340;      // C_CutsceneHandler: its configuration (EnqueueCutscene's argument is &handler+0x340)
constexpr ptrdiff_t kHandlerState = 0x338;    // C_CutsceneHandler: 0 idle, 1 queued, 2 initialized (waits for Play), 3 playing, 4 ended (waits for Finish), 5 finishing
constexpr ptrdiff_t kCfgAutoPlay = 0x20, kCfgAutoFinish = 0x21;   // C_CutsceneConfiguration
constexpr ptrdiff_t kCfgCutscene = 0x30;      // C_CutsceneConfiguration: the I_Cutscene
constexpr ptrdiff_t kCsName = 0x08;           // I_Cutscene: its name (char*)
constexpr ptrdiff_t kPlayerActive = 0x38;     // C_CutscenePlayer: the active configuration
constexpr ptrdiff_t kPlayerPlaySig = 0x80, kPlayerPosWait = 0x81, kPlayerFinishSig = 0x83, kPlayerState = 0xE8;   // its own debug dump's fields
constexpr int kHandlerEnded = 4;

std::atomic<uint32_t> g_bits{kBitsDefault};
std::atomic<bool> g_configured{false};
std::atomic<uint8_t> g_role{0};
std::atomic<uint32_t> c_noted{0}, c_reads{0}, c_finishAsked{0}, c_finishFired{0}, c_finishRefused{0};
void* const* g_vftHandler = nullptr; void* const* g_vftCfg = nullptr;
// the blow guard (wo228_blow.h): the one read and the game's own way out of it, found by their bytes at install; null = not armed
const uint8_t* g_blowRead = nullptr; const uint8_t* g_blowExit = nullptr;
const char* g_blowWhy = "not looked for";
std::atomic<uint32_t> c_blowTaken{0}, c_blowPassed{0};
const char* g_why = "not installed";

uint32_t twin_off() {
    static std::atomic<uint32_t> s{0xFFFFFFFFu};
    uint32_t v = s.load(std::memory_order_relaxed);
    if (v == 0xFFFFFFFFu) {
        char b[512] = {};
        const DWORD n = GetEnvironmentVariableA("KCDMP_TEST_W228_OFF", b, sizeof b);
        v = (n > 0 && n < sizeof b) ? twin_off_bits(b) : 0;
        s.store(v, std::memory_order_relaxed);
        if (v) logf("W228-CFG the bench's twin: bits 0x%X off for this game (KCDMP_TEST_W228_OFF=%s)", v, b);
    }
    return v;
}

template <class T> bool rd(const void* base, ptrdiff_t off, T* out) {
    if (!base) return false;
    KCDMP_FAULT_READ(site, "wo228::read");
    if (!fault::enabled(site)) return false;
    const uintptr_t a = reinterpret_cast<uintptr_t>(base) + static_cast<uintptr_t>(off);
    if (!fault::plausible_address(a)) return false;
    return fault::guarded(site, [&] { std::memcpy(out, reinterpret_cast<const void*>(a), sizeof(T)); });
}

bool is_a(const void* obj, void* const* vft) {
    void* vp = nullptr;
    return obj && vft && rd(obj, 0, &vp) && vp == static_cast<const void*>(vft);
}

bool text_at(const void* p, std::string* out, int maxLen = 96) {
    if (!p) return false;
    std::string s;
    for (int i = 0; i < maxLen; ++i) {
        char ch = 0;
        if (!rd(p, i, &ch)) return false;
        if (!ch) break;
        if (ch < 0x20 || ch > 0x7E) return false;
        s.push_back(ch);
    }
    if (s.empty()) return false;
    *out = s;
    return true;
}

bool scene_name(void* cfg, std::string* out) {
    void* cs = nullptr; void* np = nullptr;
    return rd(cfg, kCfgCutscene, &cs) && cs && rd(cs, kCsName, &np) && text_at(np, out, 80);
}

// which quest node holds a configuration: the newest 24 enqueues of this game
struct Known { void* cfg; std::string name, path; uint64_t atMs; };
std::mutex g_mx;
std::deque<Known> g_known;

bool known_path(void* cfg, std::string* path) {
    std::lock_guard<std::mutex> lk(g_mx);
    for (auto it = g_known.rbegin(); it != g_known.rend(); ++it) if (it->cfg == cfg) { *path = it->path; return true; }
    return false;
}

struct View {
    bool player = false, active = false;
    void* cfg = nullptr;
    std::string name = "-", path = "-";
    int hstate = -1, pstate = -1;
    uint8_t autoPlay = 255, autoFinish = 255, playSig = 255, posWait = 255, finishSig = 255;
    bool holds = false;
};

struct NodeRead { void* cfg; bool holds; int state; };
bool read_node(void* node, void* ctx) {
    auto* r = static_cast<NodeRead*>(ctx);
    void* p = nullptr;
    r->holds = is_a(node, g_vftHandler) && rd(node, kHandlerCfg, &p) && p == r->cfg;
    if (!rd(node, kHandlerState, &r->state)) r->state = -1;
    return true;
}

// the pulse's own test, made by wo137 with the node's reference held: this very scene's handler, ended, and waiting for its finish signal
bool accept_waiting(void* node, void* ctx) {
    NodeRead r{ctx, false, -1};
    read_node(node, &r);
    uint8_t af = 1;
    return r.holds && r.state == kHandlerEnded && rd(ctx, kCfgAutoFinish, &af) && af == 0;
}

View view() {
    View v;
    c_reads.fetch_add(1, std::memory_order_relaxed);
    void* pl = wo189::cutscene_player_obj();
    if (!pl) return v;
    v.player = true;
    void* cfg = nullptr;
    if (!rd(pl, kPlayerActive, &cfg) || !is_a(cfg, g_vftCfg)) return v;
    v.active = true; v.cfg = cfg;
    scene_name(cfg, &v.name);
    rd(cfg, kCfgAutoPlay, &v.autoPlay);
    rd(cfg, kCfgAutoFinish, &v.autoFinish);
    rd(pl, kPlayerState, &v.pstate);
    rd(pl, kPlayerPlaySig, &v.playSig);
    rd(pl, kPlayerPosWait, &v.posWait);
    rd(pl, kPlayerFinishSig, &v.finishSig);
    std::string path;
    if (known_path(cfg, &path) && !path.empty()) {
        v.path = path;
        NodeRead r{cfg, false, -1};
        if (wo137::visit_node(path.c_str(), &read_node, &r)) { v.holds = r.holds; v.hstate = r.state; }
    }
    return v;
}

int view_text(const View& v, char* out, int n) {
    size_t known = 0;
    { std::lock_guard<std::mutex> lk(g_mx); known = g_known.size(); }
    return std::snprintf(out, static_cast<size_t>(n), "active=%d name=%s hstate=%d holds=%d autoplay=%u autofinish=%u pstate=%d play=%u pos=%u finish=%u handler=%s known=%zu",
                         v.active ? 1 : 0, v.name.c_str(), v.hstate, v.holds ? 1 : 0, v.autoPlay, v.autoFinish, v.pstate, v.playSig, v.posWait, v.finishSig,
                         v.path.c_str(), known);
}

int switches(char* out, int n) {
    int k = std::snprintf(out, static_cast<size_t>(n), "bits=0x%X twin_off=0x%X role=%u anchors=%s", g_bits.load(), twin_off(), g_role.load(), g_why);
    for (const N& x : kNames) {
        if (k < 0 || k >= n) break;
        k += std::snprintf(out + k, static_cast<size_t>(n - k), " %s=%d", x.n, on(x.b) ? 1 : 0);
    }
    if (k > 0 && k < n)
        k += std::snprintf(out + k, static_cast<size_t>(n - k), " | enqueues_noted=%u scene_reads=%u finish_asked=%u finish_fired=%u finish_refused=%u | blow_guard=%s blows_taken_out=%u blows_passed=%u", c_noted.load(),
                           c_reads.load(), c_finishAsked.load(), c_finishFired.load(), c_finishRefused.load(), g_blowWhy, c_blowTaken.load(), c_blowPassed.load());
    return k;
}

size_t put_text(const char* t, int k, uint8_t* out, size_t cap) {
    if (k < 0) k = 0;
    size_t n = static_cast<size_t>(k);
    if (n > cap) n = cap;
    std::memcpy(out, t, n);
    return n;
}

uint8_t op(uint8_t opc, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    if (opc != kOp || len < 2) return wo163::kRBadRequest;
    const uint8_t sub = body[1];
    char t[1200];
    if (sub == kSubConfig) {
        if (len != 7 || cap < 4) return wo163::kRBadRequest;
        uint32_t bits = 0;
        std::memcpy(&bits, body + 2, 4);
        const uint8_t wasRole = g_role.exchange(body[6]);
        if (wasRole != body[6]) logf("W228-CFG role %u -> %u (0 none, 1 the host, 2 a joiner in the host's world)", wasRole, body[6]);
        const uint32_t was = g_bits.exchange(bits);
        if (was != bits || !g_configured.exchange(true)) {
            switches(t, sizeof t);
            logf("W228-CFG %s (was 0x%X)", t, was);
        }
        w232nt::apply(on(kBitW232NullTarget));   // WO-232: the agent's word puts the battle's guard in or out
        const uint32_t eff = bits & ~twin_off();
        std::memcpy(out, &eff, 4);
        *outLen = 4;
        return wo163::kROk;
    }
    if (sub == kSubStatus) {
        int k = switches(t, sizeof t);
        if (k > 0 && static_cast<size_t>(k) + 8 < sizeof t) { t[k++] = ' '; t[k++] = '|'; t[k++] = ' '; k += wo215::ai_window_status(t + k, static_cast<int>(sizeof t) - k); }
        *outLen = put_text(t, k, out, cap);
        return wo163::kROk;
    }
    if (sub == kSubScene) {
        if (!g_vftCfg || !g_vftHandler) { *outLen = put_text(t, std::snprintf(t, sizeof t, "active=0 name=- armed=0 why=%s", g_why), out, cap); return wo163::kROk; }
        const View v = view();
        *outLen = put_text(t, view_text(v, t, sizeof t), out, cap);
        return wo163::kROk;
    }
    if (sub == kSubW231Talk) {   // WO-231 Phase 1: the agent's word on the partner (wo200.cpp w231_hold / w231_tick)
        if (len != 3) return wo163::kRBadRequest;
        *outLen = put_text(t, wo200::w231_set(body[2], t, sizeof t), out, cap);
        return wo163::kROk;
    }
    if (sub == kSubW233Hosted) {   // WO-233 Phase 2 item 1: the joiner's held copy of a story conversation the host's world plays (wo200.cpp)
        if (len < 5 || body[2] > 2) return wo163::kRBadRequest;
        uint16_t pl = 0;
        std::memcpy(&pl, body + 3, 2);
        if (pl > 400 || len != static_cast<size_t>(5) + pl) return wo163::kRBadRequest;
        *outLen = put_text(t, wo200::w233_hosted(body[2], reinterpret_cast<const char*>(body + 5), pl, t, sizeof t), out, cap);
        return wo163::kROk;
    }
    if (sub == kSubW233Reward) {   // WO-233 Phase 2 item 5: the leader's rewards (wo200.cpp w233_reward; given on the main thread)
        // modes: 0 the host takes its queue; 1 the leader gives an AddReward; 2 the leader gives a chosen line's XP and reputation; 3 the host:
        // the led conversation ended
        if (len < 3 || body[2] > 3) return wo163::kRBadRequest;
        if (body[2] == 0) { *outLen = static_cast<size_t>(wo200::w233_reward(0, nullptr, 0, reinterpret_cast<char*>(out), static_cast<int>(cap))); return wo163::kROk; }
        if (body[2] == 3) { *outLen = put_text(t, wo200::w233_reward(3, nullptr, 0, t, sizeof t), out, cap); return wo163::kROk; }
        if (len < 6) return wo163::kRBadRequest;
        uint16_t pl = 0;
        std::memcpy(&pl, body + 3, 2);
        if (pl == 0 || pl > 400 || len != static_cast<size_t>(5) + pl) return wo163::kRBadRequest;
        *outLen = put_text(t, wo200::w233_reward(body[2], reinterpret_cast<const char*>(body + 5), pl, t, sizeof t), out, cap);
        return wo163::kROk;
    }
    if (sub == kSubW233Ledger) {   // WO-233 Phase 4 B: a conversation's choices, read here (the host) or marked here (the joiner) (wo200.cpp)
        if (len < 3 || body[2] > 2) return wo163::kRBadRequest;
        if (body[2] == 2) { *outLen = static_cast<size_t>(wo200::w233_ledger(2, nullptr, 0, nullptr, 0, reinterpret_cast<char*>(out), static_cast<int>(cap))); return wo163::kROk; }
        if (len < 7) return wo163::kRBadRequest;
        uint16_t pl = 0;
        std::memcpy(&pl, body + 3, 2);
        if (pl == 0 || pl > 400 || len < static_cast<size_t>(6) + pl) return wo163::kRBadRequest;
        const uint8_t nl = body[5 + pl];
        if (nl == 0 || nl > 120 || len != static_cast<size_t>(6) + pl + nl) return wo163::kRBadRequest;
        *outLen = put_text(t, wo200::w233_ledger(body[2], reinterpret_cast<const char*>(body + 5), pl, reinterpret_cast<const char*>(body + 6 + pl), nl, t, sizeof t),
                           out, cap);
        return wo163::kROk;
    }
    if (sub == kSubW233Dlg) {   // WO-233 Phase 2 item 3: the leader's answer in a story conversation the host's world plays (wo233_dlg.cpp)
        if (len != 7) return wo163::kRBadRequest;
        int32_t arg = 0;
        std::memcpy(&arg, body + 3, 4);
        *outLen = put_text(t, wo233dlg::control(body[2], arg, t, sizeof t), out, cap);
        return wo163::kROk;
    }
    if (sub == kSubW231Entry) {   // WO-231 Phase 2: the joiner's entry into a story place, for the host's world (wo200.cpp w231_entry)
        if (len < 3) return wo163::kRBadRequest;
        if (body[2] == 0) { *outLen = put_text(t, wo200::w231_entry(0, nullptr, 0, nullptr, 0, t, sizeof t), out, cap); return wo163::kROk; }
        if (len < 6) return wo163::kRBadRequest;
        uint16_t pl = 0;
        std::memcpy(&pl, body + 3, 2);
        if (pl == 0 || pl > 400 || len < static_cast<size_t>(5) + pl + 1) return wo163::kRBadRequest;
        const uint8_t ql = body[5 + pl];
        if (ql == 0 || ql > 60 || len != static_cast<size_t>(6) + pl + ql) return wo163::kRBadRequest;
        *outLen = put_text(t, wo200::w231_entry(1, reinterpret_cast<const char*>(body + 5), pl, reinterpret_cast<const char*>(body + 6 + pl), ql, t, sizeof t),
                           out, cap);
        return wo163::kROk;
    }
    if (sub == kSubEnqueued) {
        if (len < 4 || body[2] == 0 || body[2] > 80 || len != static_cast<size_t>(3) + body[2]) return wo163::kRBadRequest;
        const std::string want(reinterpret_cast<const char*>(body + 3), body[2]);
        uint64_t at = 0;
        {
            std::lock_guard<std::mutex> lk(g_mx);
            for (auto it = g_known.rbegin(); it != g_known.rend(); ++it) if (it->name == want) { at = it->atMs; break; }
        }
        *outLen = put_text(t, std::snprintf(t, sizeof t, "known=%d age_ms=%llu", at ? 1 : 0,
                                            static_cast<unsigned long long>(at ? GetTickCount64() - at : 0)), out, cap);
        return wo163::kROk;
    }
    if (sub == kSubFinish) {
        if (len < 4 || cap < 2) return wo163::kRBadRequest;
        const size_t nl = body[2];
        if (nl == 0 || nl > 80 || len != 3 + nl) return wo163::kRBadRequest;
        const std::string want(reinterpret_cast<const char*>(body + 3), nl);
        c_finishAsked.fetch_add(1);
        uint8_t res = 0;
        std::string how;
        View v;
        if (!g_vftCfg || !g_vftHandler) { res = 2; how = g_why; }
        else if (g_role.load() == 0 || !on(kBitSceneClose)) { res = 5; how = g_role.load() == 0 ? "no shared session" : "mp_w228_scene_close is off"; }   // WO-236: the host's own too (the agent waits 20 s there)
        else {
            v = view();
            if (!v.active || v.name != want) how = "not the active scene";
            else if (v.path == "-") how = "the scene's quest node is not known (it was queued before this game's hook saw it)";
            else if (!v.holds || v.hstate != kHandlerEnded) how = "its handler is not at 'ended, waiting for the finish signal'";
            else if (v.autoFinish != 0) how = "AutoFinish is on: the game finishes it itself";
            else {
                const wo137::Applied a = wo137::pulse_node(v.path.c_str(), "FinishCutscene", &accept_waiting, v.cfg);
                if (a == wo137::Applied::Changed) { res = 1; how = "its handler's own FinishCutscene input"; }
                else how = std::string("the input: ") + wo137::applied_name(a);
            }
        }
        (res == 1 ? c_finishFired : c_finishRefused).fetch_add(1);
        char vt[700] = "";
        view_text(v, vt, sizeof vt);
        logf("W228-CLOSE finish '%s' -> %s (%s) [%s]", want.c_str(), res == 1 ? "FIRED" : res == 5 ? "refused here" : res == 2 ? "not armed" : "refused", how.c_str(), vt);
        out[0] = res;
        *outLen = 1 + put_text(how.c_str(), static_cast<int>(how.size()), out + 1, cap - 1);
        return wo163::kROk;
    }
    return wo163::kRBadRequest;
}

int status_reg(char* out, int n) { return switches(out, n); }
const bool kReg = wo203::reg_op(kOp, &op) && wo203::reg_status("w228", &status_reg);

} // namespace

bool ops_registered() { return kReg; }

namespace {
// First-chance, on the faulting thread: this fault, at this read, with a null answer -> the game's own "no such item" way out (the JE
// one instruction before it; xmm7/xmm8 are saved but not yet changed there, the stack is the function's own). No engine call, no
// memory written, no lock taken but the log's own. Any other fault is not looked at.
LONG CALLBACK blow_handler(EXCEPTION_POINTERS* ep) {
    const EXCEPTION_RECORD* r = ep ? ep->ExceptionRecord : nullptr;
    if (!r || !g_blowRead || r->ExceptionAddress != g_blowRead) return EXCEPTION_CONTINUE_SEARCH;
    CONTEXT* c = ep->ContextRecord;
    if (!c) return EXCEPTION_CONTINUE_SEARCH;
    if (!blow::takes(on(kBitBlowGuard), r->ExceptionCode == EXCEPTION_ACCESS_VIOLATION, r->ExceptionAddress, g_blowRead, c->Rax)) {
        c_blowPassed.fetch_add(1);
        return EXCEPTION_CONTINUE_SEARCH;   // the switch off (the twin), or not the null answer: the game's fault as it was
    }
    uint64_t item = 0, item2 = 0;
    rd(reinterpret_cast<const void*>(c->Rbx), 0x20, &item);    // the blow's record: the item it names as its weapon
    rd(reinterpret_cast<const void*>(c->Rbx), 0x38, &item2);
    c->Rip = reinterpret_cast<DWORD64>(g_blowExit);
    const uint32_t n = c_blowTaken.fetch_add(1) + 1;
    if (n <= 40 || n % 50 == 0)
        logf("W228-BLOW a blow names item %016llX (second %016llX) as its weapon and the item has no weapon side: the game would have read null "
             "there and gone down (the wedding brawl's crash) -- taken to the game's own way out: no weapon is worn [n=%u, thread %lu]",
             static_cast<unsigned long long>(item), static_cast<unsigned long long>(item2), n, GetCurrentThreadId());
    return EXCEPTION_CONTINUE_EXECUTION;
}

void install_blow_guard() {
    HMODULE rpg = GetModuleHandleA("RPGModule.dll");
    anchor::Range t{};
    if (!rpg || !anchor::section(rpg, ".text", &t)) { g_blowWhy = "RPGModule's code was not found"; }
    else {
        const blow::Site s = blow::find(t.begin, t.end);
        if (s.matches != 1) g_blowWhy = s.matches == 0 ? "the read's bytes are not in this build" : "the read's bytes are there more than once";
        else {
            // the exit first, the read address last, the handler only then: the handler acts only when the read address is set
            g_blowExit = s.exit;
            g_blowRead = s.read;
            if (AddVectoredExceptionHandler(1, &blow_handler)) g_blowWhy = "armed";
            else { g_blowRead = nullptr; g_blowExit = nullptr; g_blowWhy = "the handler could not be added"; }
        }
    }
    const auto* base = reinterpret_cast<const uint8_t*>(rpg);
    logf("W228-BLOW guard %s: the read RPGModule+0x%llX, the game's own way out RPGModule+0x%llX (a blow struck with an item that is no weapon "
         "wears no weapon; found by the bytes, nothing patched)", g_blowWhy, g_blowRead ? static_cast<unsigned long long>(g_blowRead - base) : 0ULL,
         g_blowExit ? static_cast<unsigned long long>(g_blowExit - base) : 0ULL);
}
} // namespace
uint8_t role() { return g_role.load(); }
bool on(uint32_t bit) { return (g_bits.load(std::memory_order_relaxed) & ~twin_off() & bit) != 0; }

void install() {
    HMODULE gui = GetModuleHandleA("GUIModule.dll");
    if (gui) {
        g_vftHandler = anchor::find_vftable(gui, ".?AVC_CutsceneHandler@guimodule@wh@@", 0);
        g_vftCfg = anchor::find_vftable(gui, ".?AVC_CutsceneConfiguration@guimodule@wh@@", 0);
    }
    g_why = (g_vftHandler && g_vftCfg) ? "armed" : "an RTTI class (C_CutsceneHandler / C_CutsceneConfiguration) is not unique";
    logf("W228-SCENE %s: a joiner's ended scene that waits for a finish signal is read by RTTI C_CutsceneHandler / C_CutsceneConfiguration%s", g_why,
         kReg ? "" : " -- OP 252 NOT REGISTERED (another area owns it)");
    install_blow_guard();
}

void note_enqueue(void* spRef) {
    if (!g_vftHandler || !g_vftCfg) return;
    void* cfg = nullptr;
    if (!rd(spRef, 0, &cfg) || !is_a(cfg, g_vftCfg)) return;
    void* node = static_cast<char*>(spRef) - kHandlerCfg;
    if (!is_a(node, g_vftHandler)) return;
    char path[480] = "";
    if (!wo137::path_of(node, path, sizeof path) || !path[0]) return;
    std::string name = "?";
    scene_name(cfg, &name);
    c_noted.fetch_add(1, std::memory_order_relaxed);
    std::lock_guard<std::mutex> lk(g_mx);
    for (auto it = g_known.begin(); it != g_known.end();) it = (it->cfg == cfg) ? g_known.erase(it) : it + 1;
    g_known.push_back(Known{cfg, name, path, GetTickCount64()});
    while (g_known.size() > 24) g_known.pop_front();
}

} // namespace kcdmp::wo228
