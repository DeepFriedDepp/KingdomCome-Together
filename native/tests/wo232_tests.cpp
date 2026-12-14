// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-232: engine-free checks of the loser's half (wo197_rules.h pair_victim_only_ok). Linked into KCDMP_NativeTests; wo232_tests() returns the number of failures.
#include <cstdio>
#include <string>

#include "wo197_rules.h"

using namespace kcdmp;

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)
} // namespace

int wo232_tests(int* passed) {
    using namespace wo197rules;
    // the winner's clinch strike: only the victim's half, on a figure, with its row
    WCHECK(pair_victim_only_ok(0, 77, 0, 40, kPairVictimOnly), "no attacker, a victim and its row: asked");
    WCHECK(!pair_victim_only_ok(5, 77, 0, 40, kPairVictimOnly), "an attacker given: not the victim-only request");
    WCHECK(!pair_victim_only_ok(0, 0, 0, 40, kPairVictimOnly) && !pair_victim_only_ok(0, 77, 0, 0, kPairVictimOnly), "no victim or no row");
    WCHECK(!pair_victim_only_ok(0, 77, 3, 40, kPairVictimOnly), "an attacker's row given");
    WCHECK(!pair_victim_only_ok(0, 77, 0, 40, 0) && !pair_victim_only_ok(0, 77, 0, 40, kPairVictimFirst), "the flag is wanted");
    *passed = g_pass;
    return g_fail;
}
