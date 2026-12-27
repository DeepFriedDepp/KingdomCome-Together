// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-215: engine-free checks of wo215_rules.h. Linked into KCDMP_NativeTests; wo215_tests() returns the number of failures.
#include <cstdio>
#include <cmath>
#include <cstring>

#include "wo215_rules.h"
#include "wo210_rules.h"

using namespace kcdmp::wo215rules;

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)
} // namespace

int wo215_tests(int* passed) {
    // ---- the switch word and the bench's twin names
    int nk = 0;
    const Name* k = switch_names(&nk);
    uint32_t all = 0;
    for (int i = 0; i < nk; ++i) all |= k[i].b;
    WCHECK(all == kBitsAll && nk == 6, "every WO-215 native switch has a name (%d names, 0x%X)", nk, all);
    WCHECK(kBitsDefault == kBitsAll, "every WO-215 switch ships on");
    WCHECK(twin_off_bits("letgo_cull") == kBitLetGoCull && twin_off_bits("dormant, ladder") == (kBitDormant | kBitLadder), "the twins by name");
    WCHECK(twin_off_bits("all") == kBitsAll && twin_off_bits("one_bind") == 0 && twin_off_bits(nullptr) == 0, "all; WO-214's names are not WO-215's");

    // ---- the movement request's speed
    WCHECK(speed_enum(Gait::Walk) == 1 && speed_enum(Gait::Jog) == 3 && speed_enum(Gait::Run) == 4 && speed_enum(Gait::Sprint) == 7,
           "the request's speed enum per gait (WO-116 s5.2)");

    // ---- when a stream's body has stopped
    {
        double g = 0.0;
        for (int i = 0; i < 30; ++i) g = gap_ema(g, 0.1);
        WCHECK(std::fabs(stop_after(g) - kBodySilentS) < 1e-9, "a near body (10 samples a second) stops after half a second of silence");
        double far = 0.0;
        for (int i = 0; i < 30; ++i) far = gap_ema(far, 1.0);
        WCHECK(stop_after(far) > 1.9 && stop_after(far) < 2.1, "a far body (a sample a second) is no stop before 2 s of silence (a9's far walkers)");
        WCHECK(stop_after(gap_ema(0.0, 30.0)) <= kStallMaxS, "a gap after a long stop counts 2 s at most: the next stop is seen within 3 s");
    }

    // ---- B the ladder and the let-go
    WCHECK(ladder(true, true, true, true) == Rung::HostActivity, "the host's activity first");
    WCHECK(ladder(false, true, true, true) == Rung::HostPosture, "then the host's posture");
    WCHECK(ladder(false, false, true, true) == Rung::OwnIdle, "then the copy's own idle");
    WCHECK(ladder(false, false, false, true) == Rung::DefaultIdle, "then the engine's default idle");
    WCHECK(ladder(false, false, false, false) == Rung::None, "nothing known: none (counted, never silent)");
    WCHECK(letgo_m(true) == kCullM && letgo_m(false) == kOldLetGoM && kCullM == 150.0f, "the let-go at the cull range; the twin at WO-209's 70 m");
    WCHECK(owner_keeps(true, true, 120.0f, 60.0f) && !owner_keeps(false, true, 120.0f, 60.0f), "an owned copy at 120 m is kept (the twin let it go at 70 m)");
    WCHECK(!owner_keeps(true, false, 65.0f, 60.0f) && owner_keeps(true, false, 55.0f, 60.0f), "a new copy is taken within 60 m only");
    WCHECK(!owner_keeps(true, true, 151.0f, 60.0f) && !owner_keeps(true, true, -1.0f, 60.0f), "past the cull, or no distance: let go");

    // ---- C the watchdog's named outcomes (no install-pending loop, no unknown)
    WCHECK(kcdmp::wo210rules::kPathRefusedHere == 21 && kcdmp::wo210rules::kPathStaleOurs == 22 && kcdmp::wo210rules::kPathDormantHost == 23 &&
           kcdmp::wo210rules::kPathNpcState == 24 && kcdmp::wo210rules::kPathNpcStateRefused == 25 && kcdmp::wo210rules::kPathCount == 26,
           "the five new outcomes have numbers");
    WCHECK(!std::strcmp(kcdmp::wo210rules::path_name(kcdmp::wo210rules::kPathNpcState), "24-npc-state") &&
           !std::strcmp(kcdmp::wo210rules::path_name(kcdmp::wo210rules::kPathNpcStateRefused), "25-npc-state-refused"), "the NPC-state path's names");
    WCHECK(!std::strcmp(kcdmp::wo210rules::path_name(kcdmp::wo210rules::kPathRefusedHere), "21-refused-here") &&
           !std::strcmp(kcdmp::wo210rules::path_name(kcdmp::wo210rules::kPathStaleOurs), "22-stale-ours") &&
           !std::strcmp(kcdmp::wo210rules::path_name(kcdmp::wo210rules::kPathDormantHost), "23-dormant-host"), "and names");

    // ---- D.1 dormant
    WCHECK(dormant(false, false, false, false), "no brain, no stance, no activity, no activation: dormant");
    WCHECK(!dormant(true, false, false, false) && !dormant(false, true, false, false) && !dormant(false, false, true, false) && !dormant(false, false, false, true),
           "any one of them: a live body");

    // ---- E the player and a ghost
    WCHECK(ghost_fight(true, true, 2, 2, 2.5), "every opponent a ghost for 2.5 s: cleared");
    WCHECK(!ghost_fight(true, true, 2, 1, 9.0), "one live opponent: the fight stands");
    WCHECK(!ghost_fight(true, true, 1, 1, 1.0), "under 2 s: not yet");
    WCHECK(!ghost_fight(false, true, 1, 1, 60.0), "the twin (ghost_fight off): never");
    WCHECK(!ghost_fight(true, false, 1, 1, 60.0) && !ghost_fight(true, true, 0, 0, 60.0), "not in combat, or no opponent: nothing to clear");

    // ---- WO-233 H16 the measuring step: which link of the combat-actor validate's chain is null (first break wins)
    {
        const ChainRead good{true, true}, nul{true, false}, bad{false, false};
        WCHECK(classify_chain(false, false, good, good, good) == GhostLink::NoBody, "no entity of that name: no_body");
        WCHECK(classify_chain(true, false, good, good, good) == GhostLink::NoActor, "an entity with no C_Actor: no_actor");
        WCHECK(classify_chain(true, true, nul, good, good) == GhostLink::PNull, "[actor+0x2F0] null: p_null (even if later reads would be null too)");
        WCHECK(classify_chain(true, true, nul, nul, nul) == GhostLink::PNull, "the first null link is named, not the last");
        WCHECK(classify_chain(true, true, bad, good, good) == GhostLink::PUnreadable, "a faulted first read is not a null");
        WCHECK(classify_chain(true, true, good, nul, good) == GhostLink::INull, "[P+0x18] null: i_null");
        WCHECK(classify_chain(true, true, good, bad, good) == GhostLink::IUnreadable, "i unreadable");
        WCHECK(classify_chain(true, true, good, good, nul) == GhostLink::QNull, "[[P+0x18]+0x18] null: q_null");
        WCHECK(classify_chain(true, true, good, good, bad) == GhostLink::QUnreadable, "q unreadable");
        WCHECK(classify_chain(true, true, good, good, good) == GhostLink::Whole, "all three present: whole (the failure is past the chain)");
        // every outcome has its own distinct name (the status line counts them by name)
        bool distinct = true;
        for (int a = 0; a < static_cast<int>(GhostLink::kCount); ++a)
            for (int b = a + 1; b < static_cast<int>(GhostLink::kCount); ++b)
                if (!std::strcmp(ghost_link_name(static_cast<GhostLink>(a)), ghost_link_name(static_cast<GhostLink>(b)))) distinct = false;
        WCHECK(distinct && !std::strcmp(ghost_link_name(GhostLink::PNull), "p_null") && !std::strcmp(ghost_link_name(GhostLink::Whole), "whole"), "the outcome names");
        WCHECK(look_line_due(1) && look_line_due(40) && !look_line_due(41) && look_line_due(50) && !look_line_due(51), "the first 40 lines in full, then every 25th");
        WCHECK(ghost_look(true) && !ghost_look(false), "the twin: the 'dormant' switch off, no look");
    }

    *passed = g_pass;
    return g_fail;
}
