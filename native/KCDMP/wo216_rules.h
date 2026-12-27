// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-216 (docs/WO-216-findings.md): the rest of the body -- the pure rules of the native half (engine-free:
// native/tests/wo216_tests.cpp checks them).
//   B  no_brains: no NPC on the joiner runs its own brain -- every body suspended; one the host does not stream is frozen and hidden.
#include <cmath>
#include <cstdint>
#include <cstring>

namespace kcdmp::wo216rules {

// ---- the agent's switch word (op 160): every bit on until the agent says otherwise; the bench's twin: KCDMP_TEST_W216_OFF=<names|all>
// 0x001 is retired and never used again
constexpr uint32_t kBitNoBrains = 0x002;      // B no brain runs on the joiner (off: the bind-time suspend only)
constexpr uint32_t kBitActivityLine = 0x004;  // C one activity line from the host (off: the two descriptions, as 0.64.2)
constexpr uint32_t kBitOutfits = 0x008;       // D the host NPC's worn items on its copy
constexpr uint32_t kBitRiders = 0x010;        // E riders attached the engine's way
constexpr uint32_t kBitPoses = 0x020;         // F look poses, falls and get-ups, clinches, recoils through the one owner
constexpr uint32_t kBitNpcFights = 0x040;     // G fights the players are not in, mirrored
constexpr uint32_t kBitsDefault = 0x07E;

struct Name { const char* n; uint32_t b; };
inline const Name* switch_names(int* n) {
    static const Name k[] = {{"no_brains", kBitNoBrains}, {"activity_line", kBitActivityLine}, {"outfits", kBitOutfits},
                             {"riders", kBitRiders}, {"poses", kBitPoses}, {"npc_fights", kBitNpcFights}};
    *n = static_cast<int>(sizeof k / sizeof k[0]);
    return k;
}
inline uint32_t twin_off_bits(const char* list) {
    uint32_t b = 0;
    if (!list) return 0;
    int nk = 0;
    const Name* k = switch_names(&nk);
    const char* p = list;
    while (*p) {
        while (*p == ',' || *p == ' ') ++p;
        const char* s = p;
        while (*p && *p != ',' && *p != ' ') ++p;
        const size_t n = static_cast<size_t>(p - s);
        if (n == 3 && std::strncmp(s, "all", 3) == 0) b |= kBitsDefault;
        for (int i = 0; i < nk; ++i)
            if (n == std::strlen(k[i].n) && std::strncmp(s, k[i].n, n) == 0) b |= k[i].b;
    }
    return b;
}

// ---- B no brain runs on the joiner -----------------------------------------------------------------------------------------------------
// The census once a second: every NPC body here with a running brain (state 0) is a breach -- named, suspended at once. A body the
// host does not stream (unbound) is frozen and hidden; a bound copy is moved by the writer and the owner.
constexpr double kBrainCensusS = 1.0;
enum class Body : uint8_t { Figure = 0, Bound = 1, Unbound = 2, Dead = 3 };
inline bool breach(int brainState) { return brainState == 0; }
// what to do with a body found running: suspend it always; hide it unless the host streams it
inline bool hide_unbound(bool bound, bool figure) { return !bound && !figure; }
// The stream carries names of at most 63 characters (the animal care's horses are "horse[animalcare/<name>_<guid>]", 65): a body whose name
// is longer can never be a copy -- it stays shown here (suspended, frozen), never hidden while the host shows its own
constexpr size_t kStreamNameMax = 63;
inline bool streamable_name(size_t nameLen) { return nameLen > 0 && nameLen <= kStreamNameMax; }

// WO-228 (mp_w228_freeze_hold, carry_out.cpp): a copy frozen after an order keeps its guards -- its decisions' contexts, its schedule's
// skip, its refused requests -- until the QUEUED pause is in effect; at once when its body is gone. sinceGivenS < 0: not given yet.
// needSuspended (mp_w228_tree_quiet on: the gates hold back a subbrain's running state only, so the game carries a pause out under the
// guards): they stay until the game itself says the copy is Suspended, the pause was given kHoldAfterS ago and the game's AI has
// updated kHoldUpdates times since (a wake's resume still queued before the pause is through by then) -- kHoldMaxSuspendS after the
// freeze at the latest. Without it (the twin: the day plan's gate holds every state back, so the copy cannot finish suspending under
// the guards): kHoldAfterS after the pause was given, kHoldMaxS after the freeze at the latest.
constexpr double kHoldMaxS = 2.0, kHoldAfterS = 0.5, kHoldMaxSuspendS = 10.0;
constexpr uint32_t kHoldUpdates = 12;
inline bool hold_guards(bool bodyGone, double sinceFreezeS, double sinceGivenS, bool needSuspended = false, bool suspended = false,
                        uint32_t updatesSinceGiven = 0) {
    if (bodyGone) return false;
    if (!needSuspended) return sinceGivenS >= 0 ? sinceGivenS < kHoldAfterS : sinceFreezeS < kHoldMaxS;
    if (sinceGivenS >= kHoldAfterS && suspended && updatesSinceGiven >= kHoldUpdates) return false;
    return sinceFreezeS < kHoldMaxSuspendS;
}

} // namespace kcdmp::wo216rules
