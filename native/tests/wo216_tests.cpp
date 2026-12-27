// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-216: engine-free checks of wo216_rules.h. Linked into KCDMP_NativeTests; wo216_tests() returns the number of failures.
#include <cstdio>
#include <cstring>

#include "wo216_rules.h"

using namespace kcdmp::wo216rules;

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)
} // namespace

int wo216_tests(int* passed) {
    // ---- the switch word and the bench's twin names
    int nk = 0;
    const Name* k = switch_names(&nk);
    uint32_t all = 0;
    for (int i = 0; i < nk; ++i) all |= k[i].b;
    WCHECK(all == kBitsDefault && nk == 6, "every WO-216 native switch has a name and ships on (%d names, 0x%X)", nk, all);
    WCHECK(twin_off_bits("riders") == kBitRiders && twin_off_bits("no_brains, poses") == (kBitNoBrains | kBitPoses), "the twins by name");
    WCHECK(twin_off_bits("all") == kBitsDefault && twin_off_bits("ladder") == 0 && twin_off_bits(nullptr) == 0, "all; WO-215's names are not WO-216's");

    // ---- B
    // WO-228 (mp_w228_freeze_hold): the guards of a copy frozen after an order
    WCHECK(hold_guards(false, 0.0, -1.0) && hold_guards(false, 0.033, -1.0), "the pause is only queued: the guards stay (the frame 0.66.0 left free)");
    WCHECK(hold_guards(false, 0.05, 0.0) && hold_guards(false, 0.4, 0.35), "given: the guards stay for the frames after the suspend");
    WCHECK(!hold_guards(false, 0.6, 0.5) && !hold_guards(false, 5.0, 3.0), "half a second after the pause was given they go");
    WCHECK(hold_guards(false, 1.9, -1.0) && !hold_guards(false, 2.0, -1.0), "a pause never given: they go two seconds after the freeze (counted), never kept for good");
    WCHECK(!hold_guards(true, 0.0, -1.0) && !hold_guards(true, 0.1, 0.0), "the body is gone: nothing to guard");
    // with the gates that let a pause through (mp_w228_tree_quiet): until the game says Suspended
    WCHECK(hold_guards(false, 0.7, 0.6, true, false, 40) && hold_guards(false, 3.0, 2.9, true, false, 200), "given, half a second gone, NOT suspended: the guards stay");
    WCHECK(hold_guards(false, 0.3, 0.2, true, true, 40), "suspended but given a moment ago: a wake's resume may still be queued before the pause -- they stay");
    WCHECK(hold_guards(false, 0.7, 0.6, true, true, 5), "suspended, but the game's AI has not updated twelve times since: they stay");
    WCHECK(!hold_guards(false, 0.7, 0.6, true, true, 12), "suspended, given half a second ago, twelve updates: they go");
    WCHECK(hold_guards(false, 9.9, -1.0, true, false, 0) && !hold_guards(false, 10.0, -1.0, true, false, 0) && !hold_guards(false, 10.0, 9.0, true, false, 900),
           "never kept for good: ten seconds after the freeze they go (counted)");
    WCHECK(!hold_guards(true, 0.1, 0.0, true, false, 0), "the body is gone");
    WCHECK(breach(0) && !breach(1) && !breach(2) && !breach(-1), "a running brain (state 0) is a breach; suspended or unknown are not");
    WCHECK(hide_unbound(false, false) && !hide_unbound(true, false) && !hide_unbound(false, true), "an unbound body is hidden; a copy or a figure is not");
    WCHECK(streamable_name(63) && !streamable_name(65) && !streamable_name(0),
           "a name the stream cannot carry (the animal care's horses, 65) is never hidden: it can never be a copy");

    if (passed) *passed = g_pass;
    return g_fail;
}
