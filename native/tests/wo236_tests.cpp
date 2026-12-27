// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-236: engine-free checks of wo236_rules.h. Linked into KCDMP_NativeTests; wo236_tests() returns the number of failures.
#include <cstdio>

#include "wo236_rules.h"

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)
} // namespace

int wo236_tests(int* passed) {
    using namespace wo236rules;
    WCHECK(frame(1024, false, 4096, true) == Frame::Take && frame(4000, true, 4096, true) == Frame::Take, "what fits is taken");
    WCHECK(frame(1827, false, 4096, true) == Frame::Skip && frame(5000, true, 4096, true) == Frame::Skip, "the field's 1,827 bytes: skipped, the pipe stays");
    WCHECK(frame(1827, false, 4096, false) == Frame::HangUp, "the twin: it hangs up");
    // the field's Bergov: 81 cm off, held and let go once a second. Now he is brought to within 80 cm first and stands until 2 m
    WCHECK(!talk_hold_starts(false, 0.81f) && talk_hold_starts(false, 0.3f) && talk_hold_starts(true, 0.81f) && !talk_hold_starts(true, 2.5f), "a speaker's hold");
    WCHECK(hold_end_cm(true, 80) > 81.0f && hold_end_cm(false, 80) < 81.0f, "a fight's hold ends at 80 cm, a speaker's does not");
    WCHECK(engine_hold_s(true, 60.0) == 5.0 && engine_hold_s(false, 60.0) == 60.0, "a speaker is not left out for a minute");
    WCHECK(twin_off("place,speaker", "speaker") && twin_off("all", "x") && !twin_off("speakers", "speaker") && !twin_off(nullptr, "x") && !twin_off("", "x"), "the twin's list");
    *passed = g_pass;
    return g_fail;
}
