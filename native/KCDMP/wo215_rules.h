// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-215 (docs/WO-215-findings.md): the animation substrate -- the pure rules of the native half (engine-free:
// native/tests/wo215_tests.cpp checks them).
//   B  no empty body: the owner's ladder when a clip ends or a state is let go; the let-go distance is the cull range.
//   D  only live NPCs become copies (the host's census marks the dormant ones); E the player is never held in a fight with a ghost.
#include <cmath>
#include <cstdint>
#include <cstring>

namespace kcdmp::wo215rules {

// ---- the agent's switch word (op 150): every bit on until the agent says otherwise; the bench's twin: KCDMP_TEST_W215_OFF=<names|all>
// 0x001 and 0x002 are retired and never used again
constexpr uint32_t kBitLadder = 0x004;       // B ladder: the owner never leaves a living bound copy's full body empty
constexpr uint32_t kBitLetGoCull = 0x008;    // B: the owner lets go only at the cull range (off: WO-209's 70 m)
constexpr uint32_t kBitActivityLine = 0x010; // C.0 one activity line per NPC (off: the two descriptions, as before)
constexpr uint32_t kBitDormant = 0x020;      // D.1 the host's census keeps dormant bodies out of the stream
constexpr uint32_t kBitGhostFight = 0x040;   // E the joiner's player leaves a fight whose every opponent is a ghost
constexpr uint32_t kBitProbeAll = 0x080;     // G the animation probe covers the whole session (one body a frame)
constexpr uint32_t kBitsAll = 0x0FC;
constexpr uint32_t kBitsDefault = kBitsAll;

struct Name { const char* n; uint32_t b; };
inline const Name* switch_names(int* n) {
    static const Name k[] = {{"ladder", kBitLadder}, {"letgo_cull", kBitLetGoCull}, {"activity_line", kBitActivityLine},
                             {"dormant", kBitDormant}, {"ghost_fight", kBitGhostFight}, {"probe_all", kBitProbeAll}};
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
        if (n == 3 && std::strncmp(s, "all", 3) == 0) b |= kBitsAll;
        for (int i = 0; i < nk; ++i)
            if (n == std::strlen(k[i].n) && std::strncmp(s, k[i].n, n) == 0) b |= k[i].b;
    }
    return b;
}

// ---- the movement request's speed --------------------------------------------------------------------------------------------------
// The movement request's speed is one enum (WO-116 s5.2, measured on a suspended walker: 1 walk 1.70 m/s, 3 run 2.94, 4 fastRun 3.30,
// 7 sprint 5.19).
enum class Gait : uint8_t { Walk = 0, Jog = 1, Run = 2, Sprint = 3 };
constexpr int kGaits = 4;
inline int speed_enum(Gait g) {   // the request's +0xF8
    switch (g) { case Gait::Walk: return 1; case Gait::Jog: return 3; case Gait::Run: return 4; default: return 7; }
}

// ---- when a stream's body has stopped ------------------------------------------------------------------------------------------------
// The stream is moved-gated: a host NPC that stops goes silent. A body's own cadence: the host sends a body beyond the near band about
// once a second, so half a second of silence is no stop for it. A body is stopped after twice its usual gap between samples (smoothed,
// each gap counted up to 2 s), never under half a second, never over 3 s.
constexpr double kBodySilentS = 0.50;
constexpr double kStallMaxS = 3.0;
constexpr double kGapCapS = 2.0;
constexpr double kGapK = 0.2;
inline double gap_ema(double prev, double gapS) {
    const double g = gapS > kGapCapS ? kGapCapS : (gapS < 0.0 ? 0.0 : gapS);
    return prev <= 0.0 ? g : prev + (g - prev) * kGapK;
}
inline double stop_after(double gapEmaS) {
    double s = 2.0 * gapEmaS;
    if (s < kBodySilentS) s = kBodySilentS;
    if (s > kStallMaxS) s = kStallMaxS;
    return s;
}

// ---- B no empty body -------------------------------------------------------------------------------------------------------------------
// The owner's ladder when a clip ends or a state is let go: the host's activity, else the host's posture, else the copy's own idle, else
// the engine's default idle for its archetype. "Empty" is never a state a living bound copy is left in.
enum class Rung : uint8_t { HostActivity = 0, HostPosture = 1, OwnIdle = 2, DefaultIdle = 3, None = 4 };
inline const char* rung_name(Rung r) {
    static const char* const k[] = {"host-activity", "host-posture", "own-idle", "default-idle", "none"};
    const int i = static_cast<int>(r);
    return i >= 0 && i <= 4 ? k[i] : "?";
}
inline Rung ladder(bool hostActivity, bool hostPosture, bool ownIdle, bool defaultIdle) {
    if (hostActivity) return Rung::HostActivity;
    if (hostPosture) return Rung::HostPosture;
    if (ownIdle) return Rung::OwnIdle;
    if (defaultIdle) return Rung::DefaultIdle;
    return Rung::None;
}
// The let-go distance: the cull range the host's stream keeps (WO-213's bands send every NPC within 150 m of a player); WO-209's 70 m
// let-go stays only with the switch off.
constexpr float kCullM = 150.0f;
constexpr float kOldLetGoM = 70.0f;
inline float letgo_m(bool cullOn) { return cullOn ? kCullM : kOldLetGoM; }
// The owner takes a copy within takeM of the local player and keeps an owned one out to the let-go distance.
inline bool owner_keeps(bool cullOn, bool owned, float distM, float takeM) { return distM >= 0 && distM <= (owned ? letgo_m(cullOn) : takeM); }

// ---- D.1 dormant bodies (the host's census) ---------------------------------------------------------------------------------------------
// A body the host holds with no brain running (suspended or never woken), no stance, no activity and no activation -- the encounter
// pools' wanderers, parked until an encounter takes them -- is not a copy anyone should see. Sent again the moment any of these changes.
inline bool dormant(bool brainRunning, bool hasStance, bool hasActivity, bool activated) {
    return !brainRunning && !hasStance && !hasActivity && !activated;
}

// ---- E the player and a ghost ----------------------------------------------------------------------------------------------------------
// The joiner's player in combat whose every opponent is a copy with a failed combat actor (the engine cannot fight it, nor end the
// fight on its own): after this long the mod clears the player's combat the engine's way.
constexpr double kGhostFightS = 2.0;
inline bool ghost_fight(bool on, bool playerInCombat, int opponents, int ghostOpponents, double sinceS) {
    return on && playerInCombat && opponents > 0 && ghostOpponents == opponents && sinceS >= kGhostFightS;
}

// ---- WO-233 H16: why does a copy's combat actor fail? (the measuring step; no behaviour) ------------------------------------------------
// The engine's own validate of a new combat actor (CombatModule+0x69A10, via C_Actor::InitCombatActor) first wants a chain from the body
// to be non-null: P = [actor+0x2F0], I = [P+0x18], Q = [I+0x18] (then two virtual getters on Q, which this step never calls). The DLL reads
// the three links raw when the agent reports a ghost, and says which one is null. The reads' answers go in; the first break comes out.
enum class GhostLink : uint8_t {
    Whole = 0,        // P, I and Q are all non-null: the failure is later than the chain's three links (the two getters, or a later gate)
    NoBody,           // no entity of that name here (left the world since the engine's line)
    NoActor,          // the entity has no C_Actor
    PNull,            // [actor+0x2F0] is null
    PUnreadable,      // that read faulted
    INull,            // [P+0x18] is null
    IUnreadable,
    QNull,            // [I+0x18] is null
    QUnreadable,
    kCount
};
inline const char* ghost_link_name(GhostLink l) {
    static const char* const k[static_cast<int>(GhostLink::kCount)] = {"whole", "no_body", "no_actor", "p_null", "p_unreadable",
                                                                       "i_null", "i_unreadable", "q_null", "q_unreadable"};
    const int i = static_cast<int>(l);
    return i >= 0 && i < static_cast<int>(GhostLink::kCount) ? k[i] : "?";
}
// One read of the chain: ok = the read answered; the value is meaningful only then.
struct ChainRead { bool ok = false; bool nonNull = false; };
// haveBody / haveActor: the entity and its C_Actor were found. The first link that is missing, null or unreadable wins.
inline GhostLink classify_chain(bool haveBody, bool haveActor, const ChainRead& p, const ChainRead& i, const ChainRead& q) {
    if (!haveBody) return GhostLink::NoBody;
    if (!haveActor) return GhostLink::NoActor;
    if (!p.ok) return GhostLink::PUnreadable;
    if (!p.nonNull) return GhostLink::PNull;
    if (!i.ok) return GhostLink::IUnreadable;
    if (!i.nonNull) return GhostLink::INull;
    if (!q.ok) return GhostLink::QUnreadable;
    if (!q.nonNull) return GhostLink::QNull;
    return GhostLink::Whole;
}
// Which lines are written in full (the counters always count): the first 40, then every 25th.
inline bool look_line_due(uint32_t n) { return n <= 40 || n % 25 == 0; }
// A body is looked at again no sooner than this (the agent tells a ghost every 5 s; the engine repeats its line many times a second).
constexpr double kGhostLookEveryS = 20.0;
// The measuring line rides the ghost marking's own switch ("dormant", D.1: the mod's Lua marks a ghost only while it is on).
inline bool ghost_look(bool dormantOn) { return dormantOn; }   // the agent sends the op on the joiner only

} // namespace kcdmp::wo215rules
