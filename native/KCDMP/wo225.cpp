// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-225: the native half's switch word and status (wo225.h).

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include "wo225.h"
#include "wo163.h"
#include "wo203.h"
#include "log.h"
#include "carry_out.h"
#include "npc_drive.h"
#include <windows.h>
#include <atomic>
#include <cstdio>
#include <cstring>
#include <string>

namespace kcdmp::wo225 {

namespace {
struct N { const char* n; uint32_t b; };
const N kNames[] = {
    {"w225_fidget", kBitFidget}, {"w225_reinstall", kBitReinstall}, {"w225_tpose", kBitTpose}, {"w225_learn_empty", kBitLearnEmpty},
    {"w225_trans_cut", kBitTransCut}, {"w225_combat_feet", kBitCombatFeet}, {"w225_walk_feet", kBitWalkFeet}, {"w225_swing_guard", kBitSwingGuard},
    {"w225_block_pct", kBitBlockPct}, {"w225_block_anim", kBitBlockAnim}, {"w225_seat_keep", kBitSeatKeep}, {"w225_space", kBitSpace},
    {"w225_hold_drift", kBitHoldDrift}, {"w225_block_first", kBitBlockFirst}, {"w225_torso", kBitTorso}, {"w225_seat_engine", kBitSeatEngine},
    {"w225_trans_bind", kBitTransBind}, {"w225_base_prio", kBitBasePrio}, {"w225_late_stop", kBitLateStop}, {"w225_slide", kBitSlide},
    {"w225_queue_cap", kBitQueueCap}, {"w225_anim_phase", kBitAnimPhase}, {"w225_victim_ca", kBitVictimCa}, {"w225_duel", kBitDuel}, {"w225_carry_out", kBitCarryOut}};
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

std::atomic<uint32_t> g_bits{kBitsDefault};
std::atomic<bool> g_configured{false};
std::atomic<uint8_t> g_role{0};

uint32_t twin_off() {
    static std::atomic<uint32_t> s{0xFFFFFFFFu};
    uint32_t v = s.load(std::memory_order_relaxed);
    if (v == 0xFFFFFFFFu) {
        char b[512] = {};
        const DWORD n = GetEnvironmentVariableA("KCDMP_TEST_W225_OFF", b, sizeof b);
        v = (n > 0 && n < sizeof b) ? twin_off_bits(b) : 0;
        s.store(v, std::memory_order_relaxed);
        if (v) logf("W225-CFG the bench's twin: bits 0x%X off for this game (KCDMP_TEST_W225_OFF=%s)", v, b);
    }
    return v;
}

struct More { const char* area; StatusFn fn; };
More g_more[24];
int g_moreN = 0;

int switches(char* out, int n) {
    int k = std::snprintf(out, static_cast<size_t>(n), "bits=0x%X twin_off=0x%X role=%u", g_bits.load(), twin_off(), g_role.load());
    for (const N& x : kNames) {
        if (k < 0 || k >= n) break;
        k += std::snprintf(out + k, static_cast<size_t>(n - k), " %s=%d", x.n, on(x.b) ? 1 : 0);
    }
    return k;
}

int status(char* out, int n) {
    int k = switches(out, n);
    for (int i = 0; i < g_moreN && k > 0 && k < n - 8; ++i) {
        k += std::snprintf(out + k, static_cast<size_t>(n - k), " | %s: ", g_more[i].area);
        if (k >= n) break;
        const int m = g_more[i].fn(out + k, n - k);
        if (m > 0) k += (m < n - k ? m : n - k - 1);
    }
    return k;
}

uint8_t op(uint8_t opc, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    if (opc == kOpConfig) {
        if (len != 6 || cap < 4) return wo163::kRBadRequest;
        uint32_t bits = 0;
        std::memcpy(&bits, body + 1, 4);
        const uint8_t wasRole = g_role.exchange(body[5]);
        if (wasRole != body[5]) logf("W225-CFG role %u -> %u (0 none, 1 the host, 2 a joiner in the host's world)", wasRole, body[5]);
        const uint32_t was = g_bits.exchange(bits);
        if (was != bits || !g_configured.exchange(true)) {
            char t[1200];
            switches(t, sizeof t);
            logf("W225-CFG %s (was 0x%X)", t, was);
        }
        const uint32_t eff = bits & ~twin_off();
        std::memcpy(out, &eff, 4);
        *outLen = 4;
        return wo163::kROk;
    }
    if (opc == kOpStatus) {
        char t[1400];
        int n = 0;
        if (len >= 2) {
            const int page = body[1];
            if (page == 0) n = switches(t, sizeof t);
            else if (page <= g_moreN) {
                n = std::snprintf(t, sizeof t, "%s: ", g_more[page - 1].area);
                const int m = g_more[page - 1].fn(t + n, static_cast<int>(sizeof t) - n);
                if (m > 0) n += (m < static_cast<int>(sizeof t) - n ? m : static_cast<int>(sizeof t) - n - 1);
            }
        } else n = status(t, sizeof t);
        if (n < 0) n = 0;
        if (static_cast<size_t>(n) >= sizeof t) n = static_cast<int>(sizeof t) - 1;
        if (static_cast<size_t>(n) > cap) n = static_cast<int>(cap);
        std::memcpy(out, t, static_cast<size_t>(n));
        *outLen = static_cast<size_t>(n);
        return wo163::kROk;
    }
    return wo163::kRBadRequest;
}

int status_reg(char* out, int n) { return status(out, n); }
void tick_reg() { carryout::tick(npcdrive::now_s()); }
int status_carry(char* out, int n) { return carryout::status(out, n); }
const bool kReg = wo203::reg_op(kOpConfig, &op) && wo203::reg_op(kOpStatus, &op) && wo203::reg_status("w225", &status_reg) && wo203::reg_tick("w225", &tick_reg);
const bool kRegCarry = add_status("Phase 2 carry-out", &status_carry);

} // namespace

bool add_status(const char* area, StatusFn fn) {
    if (g_moreN >= 24) return false;
    g_more[g_moreN++] = More{area, fn};
    return true;
}
uint8_t role() { return g_role.load(); }
bool on(uint32_t bit) { return (g_bits.load(std::memory_order_relaxed) & ~twin_off() & bit) != 0; }

} // namespace kcdmp::wo225
