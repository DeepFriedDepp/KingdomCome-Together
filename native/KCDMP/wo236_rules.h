// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-236 (docs/WO-236-findings.md): pure rules, no engine call. The bench's twin: KCDMP_TEST_W236_OFF=name,name (or all).
#include <cstdint>
#include <cstdlib>
#include <cstring>

namespace wo236rules {

inline bool twin_off(const char* list, const char* name) {
    if (!list || !*list) return false;
    if (std::strcmp(list, "all") == 0) return true;
    const size_t n = std::strlen(name);
    for (const char* p = list; p && *p;) {
        const char* e = std::strchr(p, ',');
        const size_t len = e ? static_cast<size_t>(e - p) : std::strlen(p);
        if (len == n && std::strncmp(p, name, n) == 0) return true;
        p = e ? e + 1 : nullptr;
    }
    return false;
}

// ---- the pipe: one message too long is read, thrown away and answered; the connection stays -----------------------------------------
// (Field 12-17: a 1,827-byte camera batch closed the pipe, 118 bodies were never moved again until the next load.)
constexpr uint16_t kMaxPayload = 1024;
enum class Frame { Take, Skip, HangUp };
constexpr Frame frame(uint16_t len, bool batchType, uint16_t batchMax, bool heal) {
    if (len <= kMaxPayload || (batchType && len <= batchMax)) return Frame::Take;
    return heal ? Frame::Skip : Frame::HangUp;
}

// ---- a speaker of a talk (the hold's top bit) ----------------------------------------------------------------------------------------
constexpr uint16_t kTalkHoldBit = 0x8000;
constexpr float kTalkStartM = 0.8f, kTalkEndM = 2.0f;
// Is a talk's hold taken? Not while the copy stands off its host NPC's place: the writer brings it there first, then it stands.
constexpr bool talk_hold_starts(bool alreadyTalkHeld, float offM) { return offM <= (alreadyTalkHeld ? kTalkEndM : kTalkStartM); }
// How far off ends a running hold: a fight's 80 cm (limitCm), a speaker's 2 m -- never both once a second.
constexpr float hold_end_cm(bool talk, int limitCm) { return limitCm <= 0 ? 0.0f : talk ? kTalkEndM * 100.0f : static_cast<float>(limitCm); }
// A body the engine puts back twice is left to it for `s` seconds; a speaker only for a moment, then the writer tries again.
constexpr double engine_hold_s(bool talk, double s) { return talk && s > 5.0 ? 5.0 : s; }

}  // namespace wo236rules
