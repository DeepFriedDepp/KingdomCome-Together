// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#include "wo202.h"
#include "wo202_rules.h"
#include "wo236_rules.h"
#include "npc_drive.h"
#include "wo225.h"
#include "carry_out.h"
#include "wo216.h"
#include "wo217.h"
#include "wo187.h"
#include "wo187_rules.h"
#include "wo209.h"
#include "wo209_rules.h"
#include "wo210_kd.h"
#include "wo208.h"
#include "wo218.h"
#include "wo213.h"
#include "wo214.h"
#include "wo215.h"
#include "wo163_rules.h"
#include "fault_guard.h"
#include "npc_scan.h"   // WO-144 2.3: body_kind (a horse or an animal is entity-written)
#include "anchors.h"
#include "engine.h"
#include "log.h"
#include "main_thread.h"
#include "npc_trace.h"
#include "motion.h"
#include "respawn_actions.h"
#include "combat_actions.h"
#include "body_drive.h"
#include "holders.h"
#include "wo221.h"
#include "wo223.h"
#include "wo132.h"   // PR11 30: the copy's engagement in the local player's fight
#include "wo208.h"   // PR11 30: the duel's asks, the owner's pause

#include <windows.h>
#include <atomic>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

namespace kcdmp::npcdrive {

namespace {

// ---------------------------------------------------------------------------
// Anchors (docs/WO-118-findings.md s0). Every slot below was read out of this
// build's binaries with a disassembler and is re-checked at install by the
// bytes its function must contain -- the RVA is never used.
//
// IEntity (CryEntitySystem CEntity, RTTI .?AVCEntity@@):
//   0x0D8 GetParent        m_hierarchy(+0x98) -> pParent(+0x18)
//   0x160 GetScale         lea rax,[this+0x4C]
//   0x168 SetPosRotScale   (pos*, rot*, scale*, uint32 flags): compares
//                          +0x30/+0x3C/+0x4C, InvalidateTM(flags|2|4|8) only
//                          on a change (an identical write is free)
//   0x278 GetPhysics       GetProxy(1)->vtbl[0xB0](), rope proxy (12) fallback
// IPhysicalEntity (CryPhysics CLivingEntity, RTTI .?AVCLivingEntity@@):
//   0x20  SetParams(pe_params*, int bThreadSafe) -- tests
//         bRecalcBounds(+0x3C) & 0x20 before releasing the ground collider
//   0x30  GetStatus(pe_status*) -- pe_status_living (type 2): bFlying at +4
// pe_params_pos (type 0): pos +0x04, q +0x10 (x,y,z,w), scale +0x20,
//   pMtx3x4 +0x28, pMtx3x3 +0x30, iSimClass +0x38, bRecalcBounds +0x3C,
//   bEntGridUseOBB +0x40 -- read out of CPhysicalEntity::SetParams.
// ---------------------------------------------------------------------------
constexpr size_t kEntGetParent      = 0x0D8;
constexpr size_t kEntGetScale       = 0x160;
constexpr size_t kEntSetPosRotScale = 0x168;
constexpr size_t kEntGetPhysics     = 0x278;
constexpr size_t kPhysSetParams     = 0x20;
constexpr size_t kPhysGetParams     = 0x28;   // WO-127: between SetParams (0x20) and GetStatus (0x30), the interface's order
constexpr size_t kPhysGetStatus     = 0x30;
constexpr size_t kOffWorldX = 0x64, kOffWorldY = 0x74, kOffWorldZ = 0x84;   // CEntity world matrix translation

constexpr int      kPePosType       = 0;
constexpr int      kPeStatusLiving  = 2;
constexpr uint32_t kRecalcKeepGround = 0x21;         // bit 1 (recalc bounds) | bit 32 (no real-move response)
constexpr uint32_t kUnusedFloat     = 0xFFBFFFFFu;   // the physics "unused" float marker
constexpr uint32_t kUnusedInt       = 0x80000000u;

constexpr double kSilenceS      = 4.0;    // Lua releases a puppet at 3 s; the DLL stops a hair later on its own
constexpr double kStreamForgetS = 15.0;   // an unbound stream entry is forgotten after this much silence
constexpr int    kRingDepth     = 16;     // Lua keeps 3 (enough at 100 ms samples); a faster stream (a ghost, ~30 Hz) needs (delay + allowance)/period + 2
constexpr double kClockResetS   = 5.0;    // a source silent this long gets a fresh offset estimate (a reconnect reuses relay ids)
constexpr double kSeqRestartS   = 2.0;    // a stream silent this long may restart its sequence (a sender restart)
// Jitter allowance. The render needs, at every frame, a sample stamped at or
// after (now - delay); the fixed delay (1.2 x the emit period) leaves ~20 ms
// for everything that makes the NEXT sample reach the ring later than one
// period after the newest one: arrival jitter (the sender clock places a
// sample at the link's FASTEST latency), a sender whose timer fires late, the
// agent's feed, and the frame the drain waits for. Past it the ring runs dry:
// a held frame, then a catch-up step. Observed solo, WO-118 s6: 40 ms delay +
// 0-60 ms jitter gave 15 % frozen frames with the sender clock on; at 26 fps a
// clean link still dropped one frame in ~20. So the need is measured where it
// bites -- at the drain, (now - the newest sample's stamp) -- per stream.
constexpr double kNeedQ         = 0.95;   // the delay covers this quantile of the need
constexpr double kNeedStepS     = 0.004;  // the quantile tracker's step per sample
constexpr double kNeedCapS      = 0.50;   // a longer gap is a moved-gated silence, not jitter
constexpr double kLateMaxS      = 0.30;   // the allowance never exceeds this
constexpr double kLateSlew      = 0.10;   // the applied allowance moves at most 10 % of real time
constexpr float  kSnapM2        = 25.0f;  // mp_npc_ring_push: an XY step over 5 m is a teleport
constexpr float  kRouteFarM2    = 625.0f; // WO-215 A.1: the route's corrector blends a body up to 25 m off its stream; past that, a teleport
// The shortest segment render() interpolates over. Ported from Lua as 50 ms,
// harmless for 100 ms NPC streams -- but the peer's ghost streams every ~30 ms,
// so each segment was stretched to 50 ms: the body crossed it at 60 % speed
// and jumped the rest at the next sample (observed: a clean-link ghost's pace
// alternating 0.85 / 2.1 m/s, sd 0.58 m/s). Only a guard against dividing by
// ~0 now; a sender-stamped stream's segments are its real sample spacing.
constexpr double kMinSegS       = 0.005;
// Blend-in. Wherever the writer starts or resumes a body -- a bind, the end of
// a swing hold, a body set down or unparented -- it takes the body's actual
// pose and lets the offset to the stream decay, instead of snapping to the
// stream in one frame. Observed before: 77-134 cm one-frame steps at the end
// of a 900 ms swing hold (a synthetic fighter circling through its swing), and
// at puppet start a 55 cm jump or, when the seed dropped the stream's only
// sample, a 50 cm slide two seconds later. Exponential for small offsets, and
// never more than kBlendMaxMps on top of the stream's own speed for large ones
// (a 1 m catch-up takes ~0.5 s and stays under ~5 cm/frame at 75 fps) -- unless
// that would take longer than kBlendMaxS: a puppet starting metres from its
// stream glided 3 m for 1.5 s at the flat cap (observed, the gate's walker).
constexpr float  kBlendTauS     = 0.08f;
constexpr float  kBlendMaxMps   = 2.0f;
constexpr float  kBlendMaxS     = 0.75f;
constexpr float  kBlendMaxRadps = 6.0f;   // yaw catch-up cap
constexpr float  kBlendDoneM    = 0.0005f;
constexpr size_t kMaxBound      = 160;    // puppets written per frame, at most
constexpr size_t kMaxStreams    = 512;
constexpr size_t kMaxInbox      = 8192;
constexpr double kPullWindowS   = 10.0;
constexpr float  kPullFloorCm   = 0.1f;   // a frame counts as "moved" above 1 mm

std::atomic<bool> g_armed{false};
std::atomic<bool> g_nativeOn{true};       // mp_npc_native_write (default on, WO-118)
std::atomic<bool> g_senderClock{true};    // mp_npc_senderclock mirror
std::atomic<bool> g_bindFar{true};        // WO-154 6.2: mp_bind_far -- a body with no physics yet, or seated on a cart, is bound
std::atomic<uint32_t> c_bindNoPhys{0}, c_bindParented{0};
std::atomic<bool> g_dropAll{false};
std::atomic<double> g_anySampleAt{0.0};   // WO-215 A: the local clock of the last sample of any body (the link's pulse; link_stall)
std::atomic<bool> g_holdAll{false};      // WO-138: the host is paused, hold every copy
std::atomic<bool> g_snapFix{true};       // WO-166 C4: mp_snap_fix
std::atomic<bool> g_walkFromHost{true};   // WO-201 B10: mp_walk_from_host
std::atomic<uint32_t> c_extrapFrames{0}, c_extrapEnds{0}, c_silenceKept{0};
constexpr double kExtrapMaxS = 2.0;        // WO-201 B10: a gap shorter than this is walked through on the host's last speed
constexpr double kSilenceMovingS = 10.0;   // WO-201 B10: a copy that was moving is not dropped for silence before this
constexpr float  kExtrapMinMps = 0.3f, kExtrapMaxMps = 8.0f;
constexpr double kHoldChainCapS = 1.2, kHoldCooldownS = 0.35;
std::atomic<uint32_t> c_holdCapped{0}, c_holdCooldown{0};
std::atomic<bool> g_holdEnded{false};    // WO-138: the hold just ended (restart the silence clocks)
std::atomic<DropFn> g_dropFn{nullptr};

void* const* g_vftEntity = nullptr;
void* const* g_vftLiving = nullptr;
double       g_qpcPeriod = 0;

// status counters (read from the pipe thread)
std::atomic<uint16_t> g_statBound{0};
std::atomic<uint16_t> g_statWriting{0};
std::atomic<uint32_t> g_statFrames{0};
std::atomic<uint32_t> g_statWrites{0};
std::atomic<uint32_t> g_statDrops{0};
std::atomic<uint32_t> g_statSamples{0};

// ---- SEH-isolated engine calls (no destructible locals, MSVC C2712) ----------
bool rd_ptr(const void* base, size_t off, void** out) {
    KCDMP_FAULT_READ(site, "npc_drive::rd_ptr");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<void* const*>(static_cast<const char*>(base) + off); });
}
bool rd_f(const void* base, size_t off, float* out) {
    KCDMP_FAULT_READ(site, "npc_drive::rd_f");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<const float*>(static_cast<const char*>(base) + off); });
}
void* vslot(void* obj, size_t off) {
    void* vt = nullptr; void* fn = nullptr;
    if (!obj || !rd_ptr(obj, 0, &vt) || !vt || !rd_ptr(vt, off, &fn)) return nullptr;
    return fn;
}
bool is_a(void* obj, void* const* vft) {
    void* vp = nullptr;
    return obj && vft && rd_ptr(obj, 0, &vp) && vp == static_cast<const void*>(vft);
}
bool call_ptr0(void* fn, void* self, void** out) {
    KCDMP_FAULT_CALL(site, "npc_drive::call_ptr0");
    return fault::guarded(site, [&] { *out = reinterpret_cast<void* (*)(void*)>(fn)(self); });
}
bool call_int2(void* fn, void* self, void* arg, int arg2, int* out) {
    KCDMP_FAULT_CALL(site, "npc_drive::call_int2");
    return fault::guarded(site, [&] { *out = reinterpret_cast<int (*)(void*, void*, int)>(fn)(self, arg, arg2); });
}
bool call_int1(void* fn, void* self, void* arg, int* out) {
    KCDMP_FAULT_CALL(site, "npc_drive::call_int1");
    return fault::guarded(site, [&] { *out = reinterpret_cast<int (*)(void*, void*)>(fn)(self, arg); });
}
bool call_prs(void* fn, void* self, const float* pos, const float* q, const float* scale) {
    KCDMP_FAULT_CALL(site, "npc_drive::call_prs");
    return fault::guarded(site, [&] {
 reinterpret_cast<void (*)(void*, const float*, const float*, const float*, uint32_t)>(fn)(self, pos, q, scale, 0u);
    });
}
bool copy_name(const char* s, char* out, size_t n) {
    KCDMP_FAULT_READ(site, "npc_drive::copy_name");
    bool any = false;
    if (fault::guarded(site, [&] {
        size_t i = 0;
        for (; i + 1 < n && s[i]; ++i) out[i] = s[i];
        out[i] = 0;
        any = i > 0;
    })) return any;
    if (n) out[0] = 0;
    return false;
}

// ---- engine helpers built on the above ----------------------------------------
void* get_physics(void* e) {
    void* fn = vslot(e, kEntGetPhysics); void* p = nullptr;
    return (fn && call_ptr0(fn, e, &p)) ? p : nullptr;
}
bool get_parent(void* e, void** out) {
    void* fn = vslot(e, kEntGetParent);
    return fn && call_ptr0(fn, e, out);
}
bool get_scale(void* e, float out[3]) {
    void* fn = vslot(e, kEntGetScale); void* p = nullptr;
    if (!fn || !call_ptr0(fn, e, &p) || !p) return false;
    return rd_f(p, 0, &out[0]) && rd_f(p, 4, &out[1]) && rd_f(p, 8, &out[2]);
}
bool read_pos(void* e, float out[3]) {
    return rd_f(e, kOffWorldX, &out[0]) && rd_f(e, kOffWorldY, &out[1]) && rd_f(e, kOffWorldZ, &out[2]) &&
           std::isfinite(out[0]) && std::isfinite(out[1]) && std::isfinite(out[2]);
}
bool get_status_flying(void* phys, int* flying) {
    alignas(16) uint8_t st[0x100]{};
    std::memcpy(st, &kPeStatusLiving, 4);
    void* fn = vslot(phys, kPhysGetStatus);
    int r = 0;
    if (!fn || !call_int1(fn, phys, st, &r) || r == 0) return false;
    int f = 0; std::memcpy(&f, st + 4, 4);
    *flying = f;
    return f == 0 || f == 1;
}

std::string lower(const char* s) {
    std::string o(s);
    for (auto& c : o) c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
    return o;
}

// ---- the inbox (pipe thread -> main thread) -----------------------------------
struct InSample {
    uint8_t  src = 0;
    char     name[64]{};
    float    x = 0, y = 0, z = 0, rot = 0;
    uint8_t  flags = 0;
    uint16_t seq = 0;
    uint32_t senderMs = 0;
    int64_t  arrivalQpc = 0;
    bool     haveSt2 = false;      // WO-121: pipe flag 0x80 -- a peer's avatar sample carries its v8 state block
    motion::State2 st2{};
};
struct InHold { char name[64]{}; uint16_t ms = 0; bool talk = false; };   // WO-236: talk = a speaker of a conversation

std::mutex            g_inboxMutex;
std::vector<InSample> g_inSamples;
std::vector<InHold>   g_inHolds;

// ---- main-thread state --------------------------------------------------------
struct RingSample { float x, y, z, rot; double at; };
struct Stream {
    std::string name;             // as received (for logs)
    RingSample  ring[kRingDepth]{};
    int         n = 0;
    bool        haveSeq = false;
    uint16_t    lastSeq = 0;
    uint8_t     flags = 0;
    uint8_t     src = 0;
    double      lastSampleAt = 0;   // local clock of the last sample (accepted or not)
    double      lastAcceptedAt = 0; // local clock of the last sample that entered the ring
    double      gapEma = 0;         // WO-215 A: this body's usual gap between accepted samples (wo215_rules.h gap_ema; 0 = none yet)
    bool        haveSenderMs = false;
    uint32_t    lastSenderMs = 0;   // the newest accepted sample's sender stamp
    double      needQ = 0;          // ~95th percentile of (drain time - newest stamp), seconds
    bool        needInit = false;
    bool        haveSt2 = false;    // WO-121: the newest state block (avatars) and when it arrived
    motion::State2 st2{};
    double      st2At = 0;
    // WO-213 E.1: the time between this stream's arrivals (moved-gated silences over kGapPaceCapS left out), for its play-out delay
    double      gaps[wo213rules::kGapRing]{};
    int         gapN = 0, gapI = 0;
    double      lastArrival = 0;
    bool        lastMoved = false;   // the newest accepted sample moved from the one before it (the stream is in motion)
    double      resumedAfterS = 0;   // WO-214 B: a sample came after this long a silence (the bound body blends from where it stands)
};
struct SenderClock { double curMin = 1e300, curStart = 0, prevMin = 1e300, lastSeen = 0; bool havePrev = false; bool init = false; };

// WO-187 B2 (mp_chase_follow): the host NPC's planar speed over its newest samples (>= 0.25 s apart), m/s; -1 when the ring cannot say.
// A swing hold freezes the copy's writer for the swing (WO-166 C4) -- right for a fighter standing its ground, wrong for one that runs:
// the host's NPC moves on and the copy falls behind by its speed times the hold (the live chase: 0.5-1.6 m at 1.6 m/s, every swing).
float stream_speed(const Stream& s) {
    if (s.n < 2) return -1.0f;
    const RingSample& a = s.ring[s.n - 1];
    for (int i = s.n - 2; i >= 0; --i) {
        const RingSample& b = s.ring[i];
        const double dt = a.at - b.at;
        if (dt >= 0.25) {
            const float dx = a.x - b.x, dy = a.y - b.y;
            return dt < 3.0 ? static_cast<float>(std::sqrt(dx * dx + dy * dy) / dt) : -1.0f;
        }
    }
    return -1.0f;
}
// WO-215 A: the stream's planar velocity over its newest samples (>= 0.25 s apart); false when the ring cannot say.
bool stream_vel(const Stream& s, float* vx, float* vy) {
    *vx = *vy = 0.0f;
    if (s.n < 2) return false;
    const RingSample& a = s.ring[s.n - 1];
    for (int i = s.n - 2; i >= 0; --i) {
        const RingSample& b = s.ring[i];
        const double dt = a.at - b.at;
        if (dt >= 0.25) {
            if (dt >= 3.0) return false;
            *vx = static_cast<float>((a.x - b.x) / dt); *vy = static_cast<float>((a.y - b.y) / dt);
            return true;
        }
    }
    return false;
}
// WO-215 A.3: the stream's vertical speed over its newest samples (>= 0.25 s apart), m/s; 0 when the ring cannot say. A fall, a jump.
float stream_vz(const Stream& s) {
    if (s.n < 2) return 0.0f;
    const RingSample& a = s.ring[s.n - 1];
    for (int i = s.n - 2; i >= 0; --i) {
        const RingSample& b = s.ring[i];
        const double dt = a.at - b.at;
        if (dt >= 0.25) return dt < 3.0 ? static_cast<float>((a.z - b.z) / dt) : 0.0f;
    }
    return 0.0f;
}
std::atomic<uint32_t> c_chaseFollow{0}, c_chaseEnded{0};
std::atomic<uint32_t> c_engineHolds{0};   // WO-221 C: bodies left where the engine holds them (the insisting engine)
std::atomic<uint32_t> c_activityDrift{0};   // WO-209: activity holds ended because the host's NPC walked away from the body

struct Puppet {
    // WO-221 C (the insisting engine): when the engine last moved the written body over 2 m, how long the next hold is, until when the
    // body is left where the engine holds it, when a hold last ran, and where its host NPC stood when the hold began
    double bigPullAt = -1e9, engineHoldS = 60.0, engineHoldUntil = -1e9, engineHoldEndedAt = -1e9;
    float engineHoldHost[3]{};
    std::string key, name;
    uint32_t eid = 0;
    void*    ent = nullptr;
    bool     pr11Duel = false;                                   // PR11 30: a local duel -- its own brain moves it here
    double   pr11DuelWant = -1, pr11DuelLost = -1, pr11DuelAt = 0, pr11DuelCheck = 0, pr11DuelCalm = -1;
    double   pr11DuelBlockUntil = 0;                             // PR11 32: no new duel before this (the host took it back, or one just ended)
    double   pr11DuelLeftAt = -1e9;                              // PR11 33: its own brain last walked out of a duel here
    double   pr11DuelCheckLogged = -1e9;                         // PR11 34: "no duel: the host has not answered" last told
    int      pr11DuelLeftN = 0;                                  //          how many times within a minute
    uint64_t wuid = 0;
    float    anchor[3]{};
    double   delay = 0.12;
    double   lateApplied = 0;       // the jitter allowance in use (slewed toward late_target)
    double   playout = -1;          // WO-213 E.1: the applied play-out delay (s; -1 = not started), slewed toward playoutTarget
    double   playoutTarget = 0, playoutAt = -1e9;
    double   talkUntil = 0;         // WO-236: a speaker of a conversation, held for it until then
    double   holdUntil = 0;
    double   holdStartedAt = 0;     // WO-166 C4: when this stretch of holds began
    double   holdCooldownUntil = 0; // WO-166 C4: no new hold before this (the writer catches up)
    bool     blendPending = true;   // the next rendered frame starts from the body (bind, resume)
    bool     blending = false;
    float    off[3]{};              // body minus stream at the blend's start, decaying to zero
    float    offRot = 0;
    float    blendMps = 0;          // this blend's catch-up cap: kBlendMaxMps, or faster for a large offset
    bool     haveLast = false;
    float    last[3]{};
    bool     havePrev = false;      // the write before `last`
    float    prev[3]{};
    float    lastRot = 0;
    float    speedMps = 0;          // WO-121: the rendered planar speed of the last written frame (gait for NPC copies)
    bool     extrapolating = false; // WO-201 B10: the last frame walked on past the newest sample
    float    velX = 0, velY = 0;    // WO-129: the same frame's planar velocity (the engine's direction tag input)
    uint64_t writes = 0;
    uint32_t frameNo = 0;
    double   livingCheckAt = 0;     // WO-131 2b: when the body's physics was last checked for a ragdoll
    double   activityDriftSince = 0; // WO-209: since when its host NPC is far from the body an activity holds
    double   driftReleaseAt = -1e9;  // WO-218 C.1: the last time its own posture was asked to release (drift_release)
    double   fightSeatSince = 0;     // WO-223 C: since when a copy in the local player's fight is held off its host NPC's place
    wo213rules::PostureSitting sitting;  // WO-213 E.3: a held posture's body found off its place takes the stream for the rest of that sitting
    bool     silenceHeld = false;   // WO-214 B: this silence already passed the old 4 s drop (counted once)
    const char* blendWhy = "bind";  // WO-214 A.3: what asked for the next blend (bind, resume, hold-end, extrap-end)
    bool     blendFar = false;      // WO-215 A.1: the route's corrector blends whatever the distance (never a snap; a teleport over 25 m still jumps)
    bool     beast = false;         // WO-144 2.3: a horse or an encounter animal whose physics is not a living entity
    bool     human = true;          // WO-215 A: a man or a woman (npc_scan body kind 0) -- only these are routed
    bool     noPhys = false;        // WO-215 A: no physics here (out of this machine's physics range): entity-written, never routed
    // MP-NPCPULL window
    double   winStart = 0;
    uint32_t winFrames = 0, winMoved = 0, winFlyChecks = 0, winFlying = 0, cosN = 0, winLag = 0;
    double   sumCm = 0, maxCm = 0, sumDzCm = 0, cosSum = 0;
    // WO-163 (A5) MP-FIGHTSNAP: this puppet's fight window (holds, resume steps, the correction), and what write_one read as the engine's position
    kcdmp::wo163::FightSnap snap;
    float    curRead[3]{};
    bool     curValid = false;
    double   winBlendMaxCm = 0;
    // WO-217 0.2: the seated-copy pull meter -- the body's position each frame while it or its host NPC is seated, and what this writer did
    // with it the frame before (wrote the stream, held it for its posture or seat, held it for something else)
    float    seatPrev[3]{};
    bool     seatPrevHave = false;
    const char* seatPrevWriter = "-";
};

std::unordered_map<std::string, Stream> g_streams;
std::unordered_map<std::string, Puppet> g_bound;
std::unordered_map<uint32_t, double> g_playoutByEid;   // WO-213 E.1: each written copy's render delay now (main thread)

// WO-147: a bound copy dropped because a blow ragdolled it (not-living) is still the host's copy while
// it lies there -- the joiner's hit gate asks a moment after the blow (its own name and identity round
// trips first), and the live run dropped exactly those blows as "not bound" (the drop came 0.3-0.7 s
// after the blow, every time). hit_check answers "bound" for such a body this long.
constexpr double kRagdollGraceS = 3.0;
struct Ragdolled { uint32_t eid = 0; double at = 0; };
std::unordered_map<std::string, Ragdolled> g_ragdolled;
SenderClock g_clocks[256];
double      g_lastPrune = 0;
double      g_lastTickAt = 0;
bool        g_announcedFault = false;

// MP-NPCWRITE-COST window: the writer's own time per frame (the whole tick,
// engine calls included), logged every kPullWindowS while anything is bound.
struct CostWindow {
    double   start = 0;
    uint64_t frames = 0, boundSum = 0, writingSum = 0, blends = 0;
    double   sumUs = 0, maxUs = 0, blendMaxCm = 0;
} g_cost;

double qpc_to_s(int64_t q) { return static_cast<double>(q) * g_qpcPeriod; }

void notify_drop(uint8_t reason, const std::string& name) {
    g_statDrops.fetch_add(1, std::memory_order_relaxed);
    if (DropFn fn = g_dropFn.load()) fn(reason, name.c_str());
}

std::unordered_set<uint32_t> g_driftBlocked;   // WO-209: bodies whose hold ended for drift -- no hold again until the body is back by its host NPC
void drop(std::unordered_map<std::string, Puppet>::iterator it, uint8_t reason, bool tell) {
    logf("MP-NPCWRITE npc=%s event=drop reason=%s eid=0x%X writes=%llu", it->second.name.c_str(), reason_name(reason),
         it->second.eid, static_cast<unsigned long long>(it->second.writes));
    motion::body_released(it->second.key.c_str(), it->second.eid);   // WO-121: gait/combat hand the body back
    wo215::route_release(it->second.eid, "dropped");                  // WO-215 A: its movement request ends with it
    bodydrive::release(it->second.eid, "dropped");                    // WO-221 C: a driven copy's request ends with it
    holders::forget(it->second.eid);
    if (it->second.pr11Duel) {   // PR11 30: a copy dropped mid-duel -- its brain paused again, the owner back
        it->second.pr11Duel = false;
        wo208::pr11_duel_mind(it->second.eid, false, "joiner");   // PR11 33
        wo208::pr11_set_duel(it->second.eid, false);
        wo208::pr11_push_ask(wo208::kPr11AskDuelOff, it->second.name);
        logf("PR11-30 duel end npc=%s: the copy was dropped (%s)", it->second.name.c_str(), reason_name(reason));
    }
    if (tell) notify_drop(reason, it->second.name);
    if (reason == kNotLiving) {   // WO-147: remembered for the hit gate (a ragdoll is a moment, not a release)
        const double t = now_s();
        for (auto r = g_ragdolled.begin(); r != g_ragdolled.end();)
            r = (t - r->second.at > kRagdollGraceS) ? g_ragdolled.erase(r) : std::next(r);
        g_ragdolled[it->first] = Ragdolled{it->second.eid, t};
    }
    g_driftBlocked.erase(it->second.eid);
    g_playoutByEid.erase(it->second.eid);   // WO-213 E.1
    g_bound.erase(it);
}

// WO-110 R6, ported from kdcmp.lua mp_sender_stamp: the per-source offset
// (receiver clock minus sender seconds) as a rolling two-window minimum, so
// arrival jitter never moves a sample on the timeline, only when it is seen.
double sender_stamp(uint8_t src, uint32_t senderMs, double nowPkt) {
    if (!g_senderClock.load(std::memory_order_relaxed) || senderMs == 0) return nowPkt;
    const double senderS = senderMs / 1000.0;
    SenderClock& sc = g_clocks[src];
    // A source silent for kClockResetS starts over: the relay hands a
    // reconnecting peer the same id, and the old minimum (possibly from a
    // faster link, or another clock epoch) would shrink the render buffer for
    // up to a minute. Observed solo, WO-118 s6 (the first noise runs).
    if (!sc.init || nowPkt - sc.lastSeen > kClockResetS) { sc = SenderClock{}; sc.init = true; sc.curStart = nowPkt; }
    sc.lastSeen = nowPkt;
    const double off = nowPkt - senderS;
    if (off < sc.curMin) sc.curMin = off;
    if (nowPkt - sc.curStart > 30.0) { sc.prevMin = sc.curMin; sc.havePrev = true; sc.curMin = off; sc.curStart = nowPkt; }
    double eff = sc.curMin;
    if (sc.havePrev && sc.prevMin < eff) eff = sc.prevMin;
    double at = senderS + eff;
    if (at > nowPkt) at = nowPkt;
    if (at < nowPkt - 30.0) at = nowPkt;
    return at;
}

// What the render delay should add for this stream right now.
double late_target(const Stream& s, double delay) {
    if (!s.needInit) return 0.0;
    const double extra = s.needQ - delay;
    return extra <= 0 ? 0.0 : (extra > kLateMaxS ? kLateMaxS : extra);
}

void push_sample(const InSample& in, double now) {
    const std::string key = lower(in.name);
    auto it = g_streams.find(key);
    if (it == g_streams.end()) {
        if (g_streams.size() >= kMaxStreams) return;
        it = g_streams.emplace(key, Stream{}).first;
        it->second.name = in.name;
    }
    Stream& s = it->second;
    // WO-110 R6 sequence accounting: a duplicate or an older sample (two
    // flushes reordered) proves the stream alive but never re-enters the ring.
    // A stream silent for kSeqRestartS is a restarted sender (its per-NPC seq
    // starts over): without this a stream back inside the 15 s forget window
    // was rejected as "older" until its seq passed the old one -- a bound,
    // frozen puppet (observed solo, WO-118: writes=1 after a peer restart).
    if (s.haveSeq && now - s.lastAcceptedAt > kSeqRestartS) { s.haveSeq = false; s.haveSenderMs = false; }
    bool seqOk = true;
    if (s.haveSeq) {
        const uint16_t d = static_cast<uint16_t>(in.seq - s.lastSeq);
        if (d == 0 || d > 32768) seqOk = false;
    }
    // Order by the sender's own clock as well: a peer's ghost has no sender
    // sequence (the agent numbers its samples on arrival), so a sample that is
    // not newer than the last accepted one on the SENDER's clock is out of
    // order and never enters the ring -- a reordered 30 ms ghost sample used to
    // drag the render back (synthetic: 2 frozen frames, pace sd 0.16 m/s under
    // 0-60 ms jitter). Compared on the stamp, not on the mapped time, which
    // shifts whenever the clock's minimum offset improves.
    const bool stamped = in.senderMs != 0 && g_senderClock.load(std::memory_order_relaxed);
    if (seqOk && stamped && s.haveSenderMs && static_cast<int32_t>(in.senderMs - s.lastSenderMs) <= 0) seqOk = false;
    if (s.lastSampleAt > 0 && now - s.lastSampleAt >= wo214rules::kResumeBlendS) s.resumedAfterS = now - s.lastSampleAt;   // WO-214 B
    s.lastSampleAt = now;
    g_anySampleAt.store(now, std::memory_order_relaxed);   // WO-215 A: the link's own pulse (any body's sample)
    s.src = in.src;
    if (!seqOk) return;
    if (s.lastAcceptedAt > 0) s.gapEma = wo215rules::gap_ema(s.gapEma, now - s.lastAcceptedAt);   // WO-215 A: the body's own cadence
    s.haveSeq = true; s.lastSeq = in.seq; s.lastAcceptedAt = now;
    if (stamped) { s.haveSenderMs = true; s.lastSenderMs = in.senderMs; }
    s.flags = in.flags;
    if (in.haveSt2) { s.haveSt2 = true; s.st2 = in.st2; s.st2At = now; }
    // The need, measured before this sample joins the ring: how long after the
    // newest sample's stamp the next one actually became renderable. A
    // streaming 95th percentile: up by q steps when above the estimate, down
    // by (1-q) otherwise. A rare spike above it still holds briefly --
    // covering a 250 ms spike would add 250 ms to the puppet's latency.
    if (s.n > 0) {
        const double need = now - s.ring[s.n - 1].at;
        if (need > 0 && need < kNeedCapS) {
            if (!s.needInit) { s.needQ = need; s.needInit = true; }
            else s.needQ += need > s.needQ ? kNeedStepS * kNeedQ : -kNeedStepS * (1.0 - kNeedQ);
            if (s.needQ < 0) s.needQ = 0;
        }
    }
    double nowPkt = now;
    if (in.arrivalQpc > 0) {
        const double a = qpc_to_s(in.arrivalQpc);
        if (a <= now && a > now - 5.0) nowPkt = a;   // the agent's own arrival stamp, same QPC
    }
    // WO-213 E.1: the stream's pace in motion -- a gap counts only between two samples that both moved (over 1 cm): the host sends a
    // body only when it moved (1.5 cm) or on its 2 s heartbeat, so an idle or fidgeting body's gaps are its sender's gate, not the link
    bool moved = true;
    if (s.n > 0) {
        const RingSample& lastS = s.ring[s.n - 1];
        const float mx = in.x - lastS.x, my = in.y - lastS.y;
        moved = mx * mx + my * my > 0.0001f;
    }
    if (s.lastArrival > 0 && moved && s.lastMoved) {
        const double gap = nowPkt - s.lastArrival;
        if (gap > 0 && gap <= wo213rules::kGapPaceCapS) {
            s.gaps[s.gapI] = gap;
            s.gapI = (s.gapI + 1) % wo213rules::kGapRing;
            if (s.gapN < wo213rules::kGapRing) ++s.gapN;
        }
    }
    s.lastArrival = nowPkt;
    s.lastMoved = moved;
    const double at = sender_stamp(in.src, in.senderMs, nowPkt);
    RingSample r{ in.x, in.y, in.z, in.rot, at };
    if (s.n > 0) {
        const RingSample& lastS = s.ring[s.n - 1];
        const float dx = in.x - lastS.x, dy = in.y - lastS.y;
        if (dx * dx + dy * dy > kSnapM2) s.n = 0;   // a teleport is never smoothed (mp_npc_ring_push)
    }
    if (s.n == kRingDepth) { for (int i = 1; i < kRingDepth; ++i) s.ring[i - 1] = s.ring[i]; s.n = kRingDepth - 1; }
    s.ring[s.n++] = r;
}

float lerp_angle(float a, float b, float t) {
    const double twopi = 6.283185307179586;
    double diff = static_cast<double>(b) - a;
    diff = diff - std::floor((diff + 3.141592653589793) / twopi) * twopi;
    return static_cast<float>(a + diff * t);
}

// kdcmp.lua mp_npc_smooth_render, position/yaw half (the anim speed stays in Lua).
// WO-201 B10: `extrap` (in: allowed; out: this frame was extrapolated) and `segMps` (the host's own speed on the segment rendered).
bool render(const Stream& s, double renderAt, double delay, float out[4], bool* extrap = nullptr, float* segMps = nullptr, bool e1 = false) {
    const int n = s.n;
    if (n == 0) return false;
    const bool mayExtrap = extrap && *extrap;
    if (extrap) *extrap = false;
    if (segMps) *segMps = 0.0f;
    const RingSample* a = nullptr; const RingSample* b = nullptr;
    if (renderAt >= s.ring[n - 1].at && mayExtrap && n >= 2) {
        // WO-201 B10: past the newest sample, a moving stream walks on at its last speed and heading for up to kExtrapMaxS
        const RingSample& z = s.ring[n - 1]; const RingSample& y = s.ring[n - 2];
        const double seg = z.at - y.at, past = renderAt - z.at;
        // WO-202 IV.4 fight_pos_fresh: a fighting copy (its stream's drawn bit) runs on for at most 0.3 s, then holds -- a fighter turns
        // and stops, and 2 s of a straight line put it where the host's never was
        const double oldMax = wo202rules::extrap_max_s((s.flags & 0x04) != 0, wo202::on(wo202rules::kBitFightPosFresh), kExtrapMaxS);
        const double maxPast = wo213rules::extrap_max_s(e1, oldMax);   // WO-213 E.1: at most 150 ms, then hold
        if (seg > 0.02 && seg <= 1.0 && past > 0 && past <= oldMax) {
            const double vx = (z.x - y.x) / seg, vy = (z.y - y.y) / seg, vz = (z.z - y.z) / seg;
            const double sp = std::sqrt(vx * vx + vy * vy);
            const bool moving = sp >= kExtrapMinMps && sp <= kExtrapMaxMps;
            if (moving && past > maxPast) wo213::note_extrap_capped();   // a moving copy the old cap would have run on
            if (moving && past <= maxPast) {
                out[0] = static_cast<float>(z.x + vx * past); out[1] = static_cast<float>(z.y + vy * past);
                out[2] = static_cast<float>(z.z + vz * past); out[3] = z.rot;
                *extrap = true;
                if (segMps) *segMps = static_cast<float>(sp);
                return true;
            }
        }
    }
    if (renderAt >= s.ring[n - 1].at) { a = b = &s.ring[n - 1]; }          // past the newest: hold, never extrapolate
    else if (renderAt <= s.ring[0].at) { a = b = &s.ring[0]; }             // before the oldest: hold at oldest
    else {
        for (int i = n - 1; i >= 1; --i)
            if (s.ring[i - 1].at <= renderAt) { a = &s.ring[i - 1]; b = &s.ring[i]; break; }
        if (!a) { a = b = &s.ring[0]; }
    }
    if (a == b) { out[0] = a->x; out[1] = a->y; out[2] = a->z; out[3] = a->rot; return true; }
    double aAt = a->at;
    if (b->at - aAt > delay) aAt = b->at - delay;                          // clip a moved-gated silence to one delay
    double segDur = b->at - aAt;
    if (segDur < kMinSegS) segDur = kMinSegS;
    double t = (renderAt - aAt) / segDur;
    if (t < 0) t = 0; else if (t > 1) t = 1;
    const float tf = static_cast<float>(t);
    out[0] = a->x + (b->x - a->x) * tf;
    out[1] = a->y + (b->y - a->y) * tf;
    out[2] = a->z + (b->z - a->z) * tf;                                    // WO-110 R14: Z on the same segment
    out[3] = lerp_angle(a->rot, b->rot, tf);
    if (segMps) {
        const float sx = b->x - a->x, sy = b->y - a->y;
        const double d = std::sqrt(static_cast<double>(sx) * sx + static_cast<double>(sy) * sy);
        *segMps = static_cast<float>(d / segDur);
    }
    return true;
}

float yaw_of(void* e) {
    // Rotation from the world matrix: atan2(m10, m00) (npc_scan.cpp's read).
    float m00 = 1, m10 = 0;
    rd_f(e, 0x58 + 0x00, &m00);
    rd_f(e, 0x58 + 0x10, &m10);
    const float y = std::atan2(m10, m00);
    return std::isfinite(y) ? y : 0.0f;
}

float wrap_pi(float a) {
    const double twopi = 6.283185307179586;
    return static_cast<float>(a - std::floor((a + 3.141592653589793) / twopi) * twopi);
}

// The body's pose becomes the start of a blend toward `pose` (the stream's).
// Replaces the bind's seed (WO-77): the seed put the body into the ring one
// delay in the past, so its first segment could be a few milliseconds long (a
// jump) or drop the stream's only sample (a late slide on the next heartbeat).
void blend_start(Puppet& p, void* e, const float pose[4]) {
    p.blendPending = false;
    p.blending = false;
    float cur[3];
    if (!read_pos(e, cur)) return;
    const float ox = cur[0] - pose[0], oy = cur[1] - pose[1], oz = cur[2] - pose[2];
    const float d2 = ox * ox + oy * oy + oz * oz;
    const bool routeFar = p.blendFar;
    p.blendFar = false;
    if (d2 > kSnapM2 && !(routeFar && d2 <= kRouteFarM2)) return;               // a teleport is never smoothed (WO-215: the corrector's up to 25 m is)
    const float orot = wrap_pi(yaw_of(e) - pose[3]);
    if (d2 < kBlendDoneM * kBlendDoneM && std::fabs(orot) < kBlendDoneM) return;
    p.off[0] = ox; p.off[1] = oy; p.off[2] = oz; p.offRot = orot;
    const float len = std::sqrt(d2);
    p.blendMps = len / kBlendMaxS > kBlendMaxMps ? len / kBlendMaxS : kBlendMaxMps;
    p.blending = true;
    ++g_cost.blends;
    const double cm = static_cast<double>(len) * 100.0;
    if (cm > g_cost.blendMaxCm) g_cost.blendMaxCm = cm;
    if (cm > p.winBlendMaxCm) p.winBlendMaxCm = cm;
}

// One frame of the blend: shrink the offset, then add it to the stream pose.
void blend_apply(Puppet& p, float pose[4], double dt) {
    const float len = std::sqrt(p.off[0] * p.off[0] + p.off[1] * p.off[1] + p.off[2] * p.off[2]);
    if (len > 0) {
        float step = static_cast<float>(len * dt / kBlendTauS);
        const float cap = static_cast<float>(p.blendMps * dt);
        if (step > cap) step = cap;
        const float k = step >= len ? 0.0f : (len - step) / len;
        p.off[0] *= k; p.off[1] *= k; p.off[2] *= k;
    }
    const float ar = std::fabs(p.offRot);
    if (ar > 0) {
        float step = static_cast<float>(ar * dt / kBlendTauS);
        const float cap = static_cast<float>(kBlendMaxRadps * dt);
        if (step > cap) step = cap;
        p.offRot = step >= ar ? 0.0f : p.offRot * (ar - step) / ar;
    }
    pose[0] += p.off[0]; pose[1] += p.off[1]; pose[2] += p.off[2];
    pose[3] = wrap_pi(pose[3] + p.offRot);
    const float left = std::sqrt(p.off[0] * p.off[0] + p.off[1] * p.off[1] + p.off[2] * p.off[2]);
    if (left < kBlendDoneM && std::fabs(p.offRot) < kBlendDoneM) {
        p.blending = false;
        p.off[0] = p.off[1] = p.off[2] = 0; p.offRot = 0;
    }
}

// WO-163 (A5): the fight snap line (docs/WO-162 Q6) -- one per puppet per window, only when the window held a hold or the puppet was
// engaged. thread id comes with every logf line.
void fightsnap_flush(Puppet& p, double now) {
    const bool line = p.snap.worth_a_line();
    const double windowS = now - p.winStart;
    const auto o = p.snap.flush(static_cast<float>(p.winBlendMaxCm));
    p.winBlendMaxCm = 0;
    if (!line || o.frames == 0) return;
    logf("MP-FIGHTSNAP npc=%s window_s=%.1f frames=%u fight_frames=%u holds=%u hold_ms_max=%.0f corr_max_cm=%.2f corr_p95_cm=%.2f "
         "resume_max_cm=%.2f resume_mean_cm=%.2f step_max_cm=%.2f post_hold_step_max_cm=%.2f blend_max_cm=%.2f snaps_gt5m=%u",
         p.name.c_str(), windowS, o.frames, o.fightFrames, o.holds, o.holdMsMax, o.corrMaxCm, o.corrP95Cm, o.resumeMaxCm, o.resumeMeanCm,
         o.stepMaxCm, o.postHoldStepMaxCm, o.blendMaxCm, o.snapsGt5m);
}

void pull_flush(Puppet& p, double now) {
    fightsnap_flush(p, now);
    if (p.winFrames > 0 && p.maxCm >= kPullFloorCm) {
        const float ax = p.anchor[0] - p.last[0], ay = p.anchor[1] - p.last[1];
        logf("MP-NPCPULL npc=%s mean_cm=%.2f max_cm=%.2f frames=%u moved_frames=%u toward_anchor_cos=%.2f anchor_m=%.1f "
             "dz_mean_cm=%.2f lag_frames=%u flying=%u/%u jitter_allow_ms=%.0f window_s=%.0f",
             p.name.c_str(), p.sumCm / p.winFrames, p.maxCm, p.winFrames, p.winMoved,
             p.cosN ? p.cosSum / p.cosN : 0.0, std::sqrt(ax * ax + ay * ay),
             p.sumDzCm / p.winFrames, p.winLag, p.winFlying, p.winFlyChecks, p.lateApplied * 1000.0, now - p.winStart);
    }
    p.winStart = now; p.winFrames = p.winMoved = p.winFlyChecks = p.winFlying = p.cosN = p.winLag = 0;
    p.sumCm = p.maxCm = p.sumDzCm = p.cosSum = 0;
}

// One puppet, one frame. Returns false on an engine fault (the caller disarms).
bool write_one(Puppet& p, void* e, const float pose[4], bool* wrote) {
    *wrote = false;
    float cur[3]{};
    const bool haveCur = read_pos(e, cur);
    p.curValid = haveCur;
    if (haveCur) { p.curRead[0] = cur[0]; p.curRead[1] = cur[1]; p.curRead[2] = cur[2]; }

    // Phase 4: how far did the ENGINE move the body since our last write?
    // One case is not a pull: the physics body lags a write that was queued
    // while physics stepped, and its write-back restores the write BEFORE the
    // last one exactly (observed: hook(n) == written(n-2) to 0.00 cm on every
    // such frame of a walker). Counted as lag_frames, kept out of the pull.
    bool lag = false;
    if (p.haveLast && p.havePrev && haveCur) {
        const float lx = cur[0] - p.prev[0], ly = cur[1] - p.prev[1], lz = cur[2] - p.prev[2];
        const float mx = cur[0] - p.last[0], my = cur[1] - p.last[1], mz = cur[2] - p.last[2];
        lag = (lx * lx + ly * ly + lz * lz) < 0.002f * 0.002f && (mx * mx + my * my + mz * mz) > 0.001f * 0.001f;
    }
    if (lag) {
        ++p.winFrames;
        ++p.winLag;
    } else if (p.haveLast && haveCur) {
        const float dx = cur[0] - p.last[0], dy = cur[1] - p.last[1], dz = cur[2] - p.last[2];
        const double cm = std::sqrt(static_cast<double>(dx) * dx + static_cast<double>(dy) * dy + static_cast<double>(dz) * dz) * 100.0;
        ++p.winFrames;
        p.sumCm += cm;
        p.sumDzCm += dz * 100.0;
        if (cm > p.maxCm) p.maxCm = cm;
        if (cm > 200.0 && holders::on()) {
            const double nowP = now_s();
            if (nowP - p.bigPullAt <= 30.0) {
                if (nowP - p.engineHoldEndedAt > 600.0) p.engineHoldS = 60.0;
                p.engineHoldUntil = nowP + wo236rules::engine_hold_s(nowP < p.talkUntil, p.engineHoldS);
                p.engineHoldHost[0] = pose[0]; p.engineHoldHost[1] = pose[1]; p.engineHoldHost[2] = pose[2];
                const uint32_t k = c_engineHolds.fetch_add(1, std::memory_order_relaxed) + 1;
                if (k <= 200 || k % 50 == 0)
                    logf("WO221-HOLD npc=%s the engine put the body back %.1f m twice within %.0f s: it is left where the engine holds it for %.0f s "
                         "(its host NPC walking 3 m off ends that) [n=%u]", p.name.c_str(), cm / 100.0, nowP - p.bigPullAt, p.engineHoldS, k);
                p.engineHoldS = (std::min)(480.0, p.engineHoldS * 2.0);
                p.bigPullAt = -1e9;
            } else p.bigPullAt = nowP;
        }
        if (cm > kPullFloorCm) {
            ++p.winMoved;
            const float ax = p.anchor[0] - p.last[0], ay = p.anchor[1] - p.last[1];
            const float al = std::sqrt(ax * ax + ay * ay), dl = std::sqrt(dx * dx + dy * dy);
            if (al > 0.5f && dl > 0.001f) { p.cosSum += (dx * ax + dy * ay) / (al * dl); ++p.cosN; }
        }
    }

    // Nothing to do: the pose is the one we wrote and nothing moved the body.
    if (p.haveLast && haveCur && pose[0] == p.last[0] && pose[1] == p.last[1] && pose[2] == p.last[2] &&
        pose[3] == p.lastRot && cur[0] == p.last[0] && cur[1] == p.last[1] && cur[2] == p.last[2])
        return true;

    const float half = pose[3] * 0.5f;
    const float q[4] = { 0.0f, 0.0f, std::sin(half), std::cos(half) };   // CryEngine Quat memory order: x, y, z, w
    float scale[3] = { 1, 1, 1 };
    get_scale(e, scale);

    // 1. The living body, keeping its ground collider (bit 32).
    void* phys = get_physics(e);
    if (phys && is_a(phys, g_vftLiving)) {
        alignas(16) uint8_t pp[0x80]{};
        std::memcpy(pp + 0x00, &kPePosType, 4);
        std::memcpy(pp + 0x04, pose, 12);
        std::memcpy(pp + 0x10, q, 16);
        std::memcpy(pp + 0x20, &kUnusedFloat, 4);
        std::memcpy(pp + 0x38, &kUnusedInt, 4);
        std::memcpy(pp + 0x3C, &kRecalcKeepGround, 4);
        void* fn = vslot(phys, kPhysSetParams);
        int r = 0;
        if (!fn || !call_int2(fn, phys, pp, 0, &r)) return false;
    }
    // 2. The entity (the render, the animated character's teleport re-base,
    //    and the proxy's follow-up physics move, now zero-length).
    void* prs = vslot(e, kEntSetPosRotScale);
    if (!prs || !call_prs(prs, e, pose, q, scale)) return false;

    if (p.haveLast) { p.prev[0] = p.last[0]; p.prev[1] = p.last[1]; p.prev[2] = p.last[2]; p.havePrev = true; }
    p.last[0] = pose[0]; p.last[1] = pose[1]; p.last[2] = pose[2]; p.lastRot = pose[3];
    p.haveLast = true;
    ++p.writes;
    *wrote = true;

    if ((++p.frameNo % 5) == 0 && phys && is_a(phys, g_vftLiving)) {
        int fly = 0;
        if (get_status_flying(phys, &fly)) { ++p.winFlyChecks; if (fly) ++p.winFlying; }
    }
    return true;
}

void disarm(const char* why) {
    if (!g_armed.exchange(false)) return;
    logf("MP-NPCWRITE DISARMED -- %s; every bound puppet dropped, Lua writes them again", why);
    for (auto it = g_bound.begin(); it != g_bound.end();) {
        motion::body_released(it->second.key.c_str(), it->second.eid);
        wo215::route_release(it->second.eid, "writer disarmed");
        notify_drop(kFault, it->second.name);
        it = g_bound.erase(it);
    }
    g_playoutByEid.clear();   // WO-213 E.1
    g_statBound.store(0);
}

} // namespace

const char* reason_name(uint8_t r) {
    switch (r) {
        case kOk: return "ok";
        case kDisarmed: return "disarmed";
        case kToggleOff: return "toggle-off";
        case kNoEntity: return "no-entity";
        case kNameMismatch: return "name-mismatch";
        case kWuidMismatch: return "wuid-mismatch";
        case kNotLiving: return "not-living";
        case kParented: return "parented";
        case kBadRequest: return "bad-request";
        case kEntityGone: return "entity-gone";
        case kSilence: return "silence";
        case kFault: return "fault";
        case kUnbound: return "unbound";
        case kTableFull: return "table-full";
        case kPipeClosed: return "pipe-closed";
        default: return "?";
    }
}

bool write_entity_tm(void* e, const float pos[3], const float q[4]) {
    if (!e || !is_a(e, g_vftEntity)) return false;
    void* par = nullptr;
    if (!get_parent(e, &par) || par) return false;   // never a child: SetPosRotScale is its LOCAL transform (ef2-b11: a cart under its wagon)
    void* prs = vslot(e, kEntSetPosRotScale);
    float scale[3] = { 1, 1, 1 };
    get_scale(e, scale);
    return prs && call_prs(prs, e, pos, q, scale);
}

double now_s() {
    LARGE_INTEGER q; QueryPerformanceCounter(&q);
    return qpc_to_s(q.QuadPart);
}

bool entity_pos(void* e, float out[3]) { return e && read_pos(e, out); }
float entity_yaw(void* e) { return e ? yaw_of(e) : 0.0f; }

namespace {
struct FindCtx { const char* name; void* found; bool alias = false; };
bool find_visit(void* e, void* ctx) {
    auto* c = static_cast<FindCtx*>(ctx);
    const char* n = engine::entity_name(e);
    if (c->alias) {   // WO-217 B.3: a long name's alias (the host's scan sends it for a name over 59 characters)
        if (!n || std::strlen(n) < wo217rules::kLongNameMin) return false;
        char a[16];
        wo217rules::long_alias(n, a);
        if (std::strcmp(a, c->name) == 0) { c->found = e; return true; }
        return false;
    }
    char buf[64];
    if (!n || !copy_name(n, buf, sizeof(buf))) return false;
    if (_stricmp(buf, c->name) == 0) { c->found = e; return true; }
    return false;
}
} // namespace

void* entity_by_name(const char* name) {
    FindCtx c{ name, nullptr };
    c.alias = wo217rules::is_alias(name) && wo217::on(wo217rules::kBitLongNames);
    engine::for_each_entity(&find_visit, &c);
    return c.found;
}

bool living_flying(void* e, int* flying) {
    void* phys = get_physics(e);
    return phys && is_a(phys, g_vftLiving) && get_status_flying(phys, flying);
}

void install() {
    LARGE_INTEGER f; QueryPerformanceFrequency(&f);
    g_qpcPeriod = 1.0 / static_cast<double>(f.QuadPart);
    // Posted whatever the anchors say: the trace (mp_npc_trace) must run on
    // the legacy Lua path too -- that is the A/B the WO-118 gate asks for.
    main_thread::post_repeating("npc_drive::tick", &tick);

    auto fail = [](const char* why) {
        logf("WO118-NATIVE native_write=DISARMED reason=\"%s\" -- Lua keeps writing every puppet (the 50 ms path)", why);
    };
    if (!engine::resolve()) { fail("engine services (gEnv / entity system) did not resolve"); return; }
    HMODULE es = GetModuleHandleA("CryEntitySystem.dll");
    HMODULE ph = GetModuleHandleA("CryPhysics.dll");
    if (!es || !ph) { fail("CryEntitySystem.dll or CryPhysics.dll not loaded"); return; }
    g_vftEntity = anchor::find_vftable(es, ".?AVCEntity@@", 0);
    g_vftLiving = anchor::find_vftable(ph, ".?AVCLivingEntity@@", 0);
    if (!g_vftEntity || !g_vftLiving) { fail("RTTI CEntity / CLivingEntity vftable not unique"); return; }

    struct Check { HMODULE mod; void* const* vft; size_t slot; const char* what; std::vector<std::vector<uint8_t>> pats; };
    const Check checks[] = {
        { es, g_vftEntity, kEntSetPosRotScale, "IEntity::SetPosRotScale (0x168)",
          { {0x41, 0xF6, 0xC3, 0x20}, {0x41, 0x0F, 0xBA, 0xE3, 0x0D}, {0x0F, 0x11, 0x47, 0x3C} } },
        { es, g_vftEntity, kEntGetScale, "IEntity::GetScale (0x160)", { {0x48, 0x8D, 0x43, 0x4C} } },
        { es, g_vftEntity, kEntGetParent, "IEntity::GetParent (0xD8)",
          { {0x48, 0x8B, 0x83, 0x98, 0x00, 0x00, 0x00}, {0x48, 0x8B, 0x40, 0x18} } },
        { es, g_vftEntity, kEntGetPhysics, "IEntity::GetPhysics (0x278)",
          { {0xBA, 0x01, 0x00, 0x00, 0x00}, {0xFF, 0x92, 0xB0, 0x00, 0x00, 0x00}, {0xBA, 0x0C, 0x00, 0x00, 0x00} } },
        { ph, g_vftLiving, kPhysSetParams, "CLivingEntity::SetParams (0x20, bRecalcBounds & 32 test)",
          { {0xF6, 0x46, 0x3C, 0x20} } },
    };
    for (const auto& c : checks) {
        const void* fn = c.vft[c.slot / 8];
        for (const auto& pat : c.pats) {
            if (!anchor::function_has_bytes(c.mod, fn, pat.data(), pat.size())) {
                char d[128]{}; anchor::describe(fn, d, sizeof(d));
                char why[256]; std::snprintf(why, sizeof(why), "%s at %s lacks its expected instruction bytes", c.what, d);
                fail(why);
                return;
            }
        }
    }
    char dPrs[96]{}, dSp[96]{};
    anchor::describe(g_vftEntity[kEntSetPosRotScale / 8], dPrs, sizeof(dPrs));
    anchor::describe(g_vftLiving[kPhysSetParams / 8], dSp, sizeof(dSp));
    g_armed = true;
    logf("WO118-NATIVE native_write=armed on=%s senderclock=%s setposrotscale=%s living_setparams=%s recalc=0x%X "
         "-- per-frame write at the frame hook, ground collider kept (bit 32), MP-NPCPULL per puppet",
         g_nativeOn ? "on" : "off", g_senderClock ? "on" : "off", dPrs, dSp, kRecalcKeepGround);
}

bool armed() { return g_armed.load(); }

void set_drop_callback(DropFn fn) { g_dropFn.store(fn); }

// ---- pipe thread --------------------------------------------------------------
uint8_t on_samples(const uint8_t* body, size_t len) {
    if (len < 1) return kBadRequest;
    const int count = body[0];
    size_t o = 1;
    std::vector<InSample> batch;
    batch.reserve(count);
    for (int i = 0; i < count; ++i) {
        if (o + 2 > len) return kBadRequest;
        InSample s{};
        s.src = body[o];
        const uint8_t nl = body[o + 1];
        o += 2;
        if (nl == 0 || nl > 63 || o + nl + 16 + 1 + 2 + 4 + 8 > len) return kBadRequest;
        std::memcpy(s.name, body + o, nl); s.name[nl] = 0; o += nl;
        std::memcpy(&s.x, body + o, 4); std::memcpy(&s.y, body + o + 4, 4);
        std::memcpy(&s.z, body + o + 8, 4); std::memcpy(&s.rot, body + o + 12, 4); o += 16;
        s.flags = body[o]; o += 1;
        std::memcpy(&s.seq, body + o, 2); o += 2;
        std::memcpy(&s.senderMs, body + o, 4); o += 4;
        std::memcpy(&s.arrivalQpc, body + o, 8); o += 8;
        if (s.flags & 0x80) {   // WO-121: the agent's pipe-only "state block follows" bit
            if (o + sizeof(motion::State2) > len) return kBadRequest;
            std::memcpy(&s.st2, body + o, sizeof(motion::State2)); o += sizeof(motion::State2);
            s.haveSt2 = true;
            s.flags &= 0x7F;
        }
        if (!std::isfinite(s.x) || !std::isfinite(s.y) || !std::isfinite(s.z) || !std::isfinite(s.rot)) continue;
        batch.push_back(s);
    }
    if (o != len) return kBadRequest;
    {
        std::lock_guard<std::mutex> lock(g_inboxMutex);
        if (g_inSamples.size() + batch.size() > kMaxInbox) g_inSamples.clear();   // a wedged frame loop: keep only the newest
        g_inSamples.insert(g_inSamples.end(), batch.begin(), batch.end());
    }
    g_statSamples.fetch_add(static_cast<uint32_t>(batch.size()), std::memory_order_relaxed);
    return kOk;
}

uint8_t on_hold(const uint8_t* body, size_t len) {
    if (len < 4) return kBadRequest;
    InHold h{};
    std::memcpy(&h.ms, body, 2);
    h.talk = (h.ms & wo236rules::kTalkHoldBit) != 0;
    h.ms = static_cast<uint16_t>(h.ms & ~wo236rules::kTalkHoldBit);
    const uint8_t nl = body[2];
    if (nl == 0 || nl > 63 || static_cast<size_t>(3 + nl) != len) return kBadRequest;
    std::memcpy(h.name, body + 3, nl); h.name[nl] = 0;
    std::lock_guard<std::mutex> lock(g_inboxMutex);
    if (g_inHolds.size() < 1024) g_inHolds.push_back(h);
    return kOk;
}

uint8_t on_config(const uint8_t* body, size_t len) {
    if (len != 2 && len != 3) return kBadRequest;
    const bool on = body[0] != 0, sc = body[1] != 0;
    const bool wasOn = g_nativeOn.exchange(on), wasSc = g_senderClock.exchange(sc);
    const bool bindFarCfg = len == 3 ? body[2] != 0 : true, wasBindFar = g_bindFar.exchange(bindFarCfg);   // WO-154 6.2
    if (on != wasOn || sc != wasSc || bindFarCfg != wasBindFar)
        logf("MP-NPCWRITE config native_write=%s senderclock=%s bind_far=%s (was %s/%s/%s)", on ? "on" : "off", sc ? "on" : "off",
             bindFarCfg ? "on" : "off", wasOn ? "on" : "off", wasSc ? "on" : "off", wasBindFar ? "on" : "off");
    return kOk;
}

void on_pipe_closed() {
    g_dropAll = true; g_holdAll = false;
    combatactions::end_all("the session ended (the agent's pipe closed)");   // WO-221 A: the copies are the game's own bodies again
}

uint32_t chase_follows() { return c_chaseFollow.load(); }
uint32_t chase_hold_ends() { return c_chaseEnded.load(); }

void set_hold_all(bool on) {
    const bool was = g_holdAll.exchange(on);
    if (was && !on) g_holdEnded = true;
    if (was != on) logf("WO138-HOLD native copies %s", on ? "held (the host is paused: no silence drop)" : "released (silence clocks restart now)");
}
bool hold_all() { return g_holdAll.load(std::memory_order_relaxed); }

void set_walk_from_host(bool on) {
    if (g_walkFromHost.exchange(on) != on) logf("MP-NPCWRITE walk_from_host %s (WO-201 B10)", on ? "on" : "off");
}
bool walk_from_host() { return g_walkFromHost.load(std::memory_order_relaxed); }

void set_snap_fix(bool on) {
    if (g_snapFix.exchange(on) != on)
        logf("MP-NPCWRITE snap_fix=%s (a stretch of chained swing holds is capped at %.1f s, then %.2f s of catch-up) capped=%u cooldown_skips=%u",
             on ? "on" : "off", kHoldChainCapS, kHoldCooldownS, c_holdCapped.load(), c_holdCooldown.load());
}
bool snap_fix() { return g_snapFix.load(std::memory_order_relaxed); }

// WO-141: bodies an activity holds (main thread only: wo141's reconcile and this tick).
std::unordered_set<uint32_t> g_activityHeld;
std::atomic<uint32_t> c_driftRefused{0};
void set_activity_hold(uint32_t eid, bool on) {
    if (!eid) return;
    if (on && g_driftBlocked.count(eid)) { c_driftRefused.fetch_add(1, std::memory_order_relaxed); return; }
    if (on) { if (g_activityHeld.insert(eid).second) logf("MP-NPCWRITE eid=%u event=activity-hold (the activity owns the body)", eid); }
    else if (g_activityHeld.erase(eid)) logf("MP-NPCWRITE eid=%u event=activity-release (the stream takes the body back)", eid);
}
bool activity_held(uint32_t eid) { return eid && g_activityHeld.count(eid) != 0; }
std::unordered_map<uint32_t, double> g_workPlaceUntil;   // WO-226 Phase 2 (main thread): eid -> the writer has it until then
std::atomic<uint32_t> c_workPlaceFrames{0};
void work_place(uint32_t eid, double seconds) {
    if (eid && seconds > 0) g_workPlaceUntil[eid] = now_s() + (seconds < 5.0 ? seconds : 5.0);
}

bool parse_bind(const uint8_t* body, size_t len, BindRequest* out) {
    // [on:1][eid:4][wuid:8][ax:4f][ay:4f][az:4f][delayMs:2][nameLen:1][name]
    if (len < 1 + 4 + 8 + 12 + 2 + 1 + 1) return false;
    BindRequest r{};
    r.on = body[0] != 0;
    std::memcpy(&r.eid, body + 1, 4);
    std::memcpy(&r.wuid, body + 5, 8);
    std::memcpy(r.anchor, body + 13, 12);
    std::memcpy(&r.delayMs, body + 25, 2);
    const uint8_t nl = body[27];
    if (nl == 0 || nl > 63 || static_cast<size_t>(28 + nl) != len) return false;
    std::memcpy(r.name, body + 28, nl); r.name[nl] = 0;
    if (!std::isfinite(r.anchor[0]) || !std::isfinite(r.anchor[1]) || !std::isfinite(r.anchor[2])) return false;
    *out = r;
    return true;
}

// ---- main thread --------------------------------------------------------------
uint8_t bind_main(const BindRequest& req) {
    const std::string key = lower(req.name);
    if (!req.on) {
        auto it = g_bound.find(key);
        if (it != g_bound.end()) {
            pull_flush(it->second, now_s());
            drop(it, kUnbound, false);
        }
        g_statBound.store(static_cast<uint16_t>(g_bound.size()));
        return kOk;
    }
    auto refuse = [&](uint8_t why, const char* detail) {
        logf("MP-NPCBIND npc=%s result=refused reason=%s eid=0x%X lua_wuid=%016llX %s", req.name, reason_name(why), req.eid,
             static_cast<unsigned long long>(req.wuid), detail ? detail : "");
        return why;
    };
    if (!g_armed) return refuse(kDisarmed, "");
    if (!g_nativeOn) return refuse(kToggleOff, "");
    void* e = engine::entity_by_id(req.eid);
    if (!e || !is_a(e, g_vftEntity)) return refuse(kNoEntity, "");
    char nm[64]{};
    const char* n = engine::entity_name(e);
    if (!n || !copy_name(n, nm, sizeof(nm)) || _stricmp(nm, req.name) != 0) {
        char d[96]; std::snprintf(d, sizeof(d), "entity_name=%s", nm[0] ? nm : "?");
        return refuse(kNameMismatch, d);
    }
    const uint64_t nativeWuid = actions::entity_wuid(e);
    if (req.wuid != 0 && nativeWuid != 0 && req.wuid != nativeWuid) {
        char d[96]; std::snprintf(d, sizeof(d), "native_wuid=%016llX", static_cast<unsigned long long>(nativeWuid));
        return refuse(kWuidMismatch, d);
    }
    void* parent = nullptr;
    if (!get_parent(e, &parent)) return refuse(kFault, "GetParent faulted");
    // WO-154 6.2 (mp_bind_far): a body seated on something (the field's 34: the caravan men in the cart stance) is
    // bound and held in its seat -- the per-frame loop never writes a parented body -- and written once it is free.
    // Off: 0.44.0's refusal (Lua wrote those bodies, parent or not).
    const bool bindFar = g_bindFar.load(std::memory_order_relaxed);
    if (parent && !bindFar) return refuse(kParented, "");
    void* phys = get_physics(e);
    // WO-144 2.3: a horse (or an encounter animal) is written through its entity like any body -- the field's
    // "bind <horse> refused: not-living" left the host's own horse and every rider's to the Lua writer
    // (the rider stood upright on the ground with no horse). A human whose physics is not living is a
    // ragdoll and is still refused (WO-131 2b: Lua stands it up first).
    bool beast = false;
    // WO-154 6.2 (mp_bind_far): no physics yet is a body outside this machine's physics range (the field: 287 of 290
    // "not-living" refusals, median 635 m away; the host streams 300 m around each player, the leash allows 650 m
    // between them), not a ragdoll -- it is written through its entity until its physics appears; a human whose
    // physics is there but not living (a ragdoll: 3 of 290) is still refused, and dropped per frame as before.
    const bool noPhys = !phys && bindFar;
    if (!noPhys && (!phys || !is_a(phys, g_vftLiving))) {
        const int kind = npcscan::body_kind(e);
        if (!phys || (kind != 1 && kind != 2)) return refuse(kNotLiving, phys ? "physics is not a living entity" : "no physics");
        beast = true;
    }
    if (noPhys) c_bindNoPhys.fetch_add(1, std::memory_order_relaxed);
    if (parent) c_bindParented.fetch_add(1, std::memory_order_relaxed);
    // figure_room (WO-213 word, default on): a player's figure is never refused for a table full of NPC copies -- in a crowded city the
    // copies held all the rows and the partner's figure stayed on the Lua writer (never bound in 45 s, 2 of 2); there are only a few figures
    if (wo213rules::table_refuses(g_bound.size(), kMaxBound, g_bound.find(key) != g_bound.end(), req.name, wo213::on(wo213rules::kBitFigureRoom)))
        return refuse(kTableFull, "");

    const double now = now_s();
    // WO-214 B (one_bind): a bind asked again for a body bound to that same entity changes nothing -- the field re-bound bound bodies
    // every ~3 s (1,266 of 2,894 binds), each time a fresh puppet (its blend, its play-out, its ring for a stream quiet 2 s)
    {
        auto bi = g_bound.find(key);
        if (bi != g_bound.end() && wo214rules::bind_noop(wo214::on(wo214rules::kBitOneBind), true, bi->second.eid, bi->second.ent, req.eid, e)) {
            wo214::note_rebind_noop();
            static uint32_t s_noops = 0;
            if (++s_noops <= 20 || s_noops % 200 == 0)
                logf("MP-NPCBIND npc=%s result=ok rebind_noop=1 eid=0x%X -- already bound to this body: left as it is [n=%u]", req.name, req.eid, s_noops);
            return kOk;
        }
    }
    Puppet& p = g_bound[key];
    const bool rebind = p.eid != 0;
    // WO-214 B: how long the stream this bind is for had been silent (a bind for a stream the host no longer sends drops at once)
    double streamAge = -1;
    { auto si = g_streams.find(key); if (si != g_streams.end() && si->second.lastSampleAt > 0) streamAge = now - si->second.lastSampleAt; }
    p = Puppet{};
    p.key = key; p.name = req.name; p.eid = req.eid; p.ent = e; p.wuid = nativeWuid ? nativeWuid : req.wuid;
    p.beast = beast;
    p.human = npcscan::body_kind(e) == 0;   // WO-215 A
    p.noPhys = noPhys;
    std::memcpy(p.anchor, req.anchor, sizeof(p.anchor));
    p.delay = (req.delayMs >= 20 && req.delayMs <= 2000) ? req.delayMs / 1000.0 : 0.12;
    p.winStart = now;
    {
        Stream& s = g_streams[key];
        if (s.name.empty()) s.name = req.name;
        s.haveSeq = false;   // a bind is a fresh puppet on the Lua side too (its seq accounting starts over)
        s.haveSenderMs = false;
        if (now - s.lastAcceptedAt > kSeqRestartS) s.n = 0;   // samples from an earlier stream are not this one
        p.lateApplied = late_target(s, p.delay);   // no slew at a bind: nothing has been rendered yet
        s.lastSampleAt = s.lastSampleAt > 0 ? s.lastSampleAt : now;
    }
    p.blendPending = true;   // the first write starts from the body, not from the stream (blend_start)
    // WO-221 C (B1d): a copy's own movement plan, left by its paused brain, ends once -- on the AI update's thread (wo215::cancel_own_plan)
    if (p.human && !beast && wo221::on(wo221::kBitDrive) && std::strncmp(req.name, "kcd2mp_", 7) != 0) wo215::cancel_own_plan(req.eid);
    g_statBound.store(static_cast<uint16_t>(g_bound.size()));
    logf("MP-NPCBIND npc=%s result=ok%s%s%s%s eid=0x%X wuid=%016llX lua_wuid=%016llX anchor=(%.2f,%.2f,%.2f) delay_ms=%u jitter_allow_ms=%.0f bound=%zu stream_age_s=%.1f",
         req.name, rebind ? " rebind=1" : "", beast ? " body=horse-or-animal (entity-written)" : "",
         noPhys ? " physics=none-yet (entity-written until it has physics)" : "", parent ? " seated=held (written once free)" : "",
         req.eid, static_cast<unsigned long long>(nativeWuid),
         static_cast<unsigned long long>(req.wuid), req.anchor[0], req.anchor[1], req.anchor[2], req.delayMs,
         p.lateApplied * 1000.0, g_bound.size(), streamAge);
    return kOk;
}

Status status() {
    Status s{};
    s.armed = g_armed ? 1 : 0;
    s.nativeOn = g_nativeOn ? 1 : 0;
    s.bound = g_statBound.load();
    s.writing = g_statWriting.load();
    s.framesWritten = g_statFrames.load();
    s.writes = g_statWrites.load();
    s.drops = g_statDrops.load();
    s.samples = g_statSamples.load();
    return s;
}

void tick() {
    const double now = now_s();
    // Trace: the traced entity's position before any write of ours.
    npctrace::frame_begin(now);

    if (!g_armed.load(std::memory_order_relaxed)) { npctrace::frame_end(); return; }
    const double gap = (g_lastTickAt > 0 && now > g_lastTickAt) ? now - g_lastTickAt : 0.0;
    double dt = gap;
    if (dt > 0.1) dt = 0.1;   // a hitch (a load, a menu) is not a reason to slew further
    g_lastTickAt = now;
    // WO-147 (the frame backlog): a stretch this tick did not run -- the game's main thread stalled --
    // is not the streams' silence; every stream's clock moves on by it, never past now. The field: after
    // each freeze the writer dropped its copies for "silence" while their samples were on the way, and
    // the agent and the mod took them over again (rides the native writer itself).
    if (gap > 1.0) {
        for (auto& kv : g_streams)
            if (kv.second.lastSampleAt > 0) {
                const double moved = kv.second.lastSampleAt + gap;
                kv.second.lastSampleAt = moved < now ? moved : now;
            }
        static unsigned s_gaps = 0;
        if (++s_gaps <= 20 || s_gaps % 100 == 0)
            logf("MP-NPCWRITE tick gap %.1f s (a stall) -- no silence of the streams: their clocks move on (#%u)", gap, s_gaps);
    }

    std::vector<InSample> samples;
    std::vector<InHold> holds;
    {
        std::lock_guard<std::mutex> lock(g_inboxMutex);
        samples.swap(g_inSamples);
        holds.swap(g_inHolds);
    }
    for (const auto& s : samples) push_sample(s, now);
    for (const auto& h : holds) {
        auto it = g_bound.find(lower(h.name));
        if (it != g_bound.end()) {
            Puppet& hp = it->second;
            double until = now + h.ms / 1000.0;
            // WO-236: a speaker is brought to his host NPC's place first and stands then (field 12-17: this hold and the 80 cm rule below
            // undid each other once a second for the whole talk)
            if (h.talk) {
                auto ts = g_streams.find(hp.key);
                void* te = engine::entity_by_id(hp.eid);
                float tp[3];
                if (te && ts != g_streams.end() && ts->second.n > 0 && read_pos(te, tp)) {
                    const RingSample& a = ts->second.ring[ts->second.n - 1];
                    const float off = std::sqrt((a.x - tp[0]) * (a.x - tp[0]) + (a.y - tp[1]) * (a.y - tp[1]));
                    const bool held = now < hp.talkUntil && now < hp.holdUntil;
                    if (!wo236rules::talk_hold_starts(held, off)) {
                        hp.talkUntil = until;   // still a speaker (the engine-hold rule reads it), but the writer moves him
                        continue;
                    }
                }
                hp.talkUntil = until;
            } else if (now >= hp.holdUntil) hp.talkUntil = 0;
            // WO-187 B2: a copy whose host NPC runs keeps following its stream through the swing (the swing still plays)
            if (wo187::chase_follow_on()) {
                auto cs = g_streams.find(hp.key);
                const float v = cs != g_streams.end() ? stream_speed(cs->second) : -1.0f;
                if (v >= wo187rules::kChaseFollowMps) {
                    const uint32_t n = c_chaseFollow.fetch_add(1, std::memory_order_relaxed) + 1;
                    if (n <= 20 || n % 100 == 0)
                        logf("WO187-CHASE npc=%s runs at %.1f m/s: its swing plays while the writer keeps following the host's position (no hold) #%u",
                             hp.name.c_str(), v, n);
                    continue;
                }
            }
            if (g_snapFix.load(std::memory_order_relaxed)) {
                // WO-166 C4: the field's large resumes came after holds of up to 4.6 s (swing holds chained while the host's NPC moved on):
                // one stretch is capped, then the writer catches up before the next hold
                if (now < hp.holdCooldownUntil) { c_holdCooldown.fetch_add(1, std::memory_order_relaxed); continue; }
                if (now < hp.holdUntil) {
                    const double cap = hp.holdStartedAt + kHoldChainCapS;
                    if (until > cap) {
                        until = cap;
                        hp.holdCooldownUntil = cap + kHoldCooldownS;
                        c_holdCapped.fetch_add(1, std::memory_order_relaxed);
                    }
                } else {
                    hp.holdStartedAt = now;
                }
            }
            hp.holdUntil = until;
            hp.haveLast = false;
            hp.havePrev = false;
        }
    }
    if (g_dropAll.exchange(false)) {
        for (auto it = g_bound.begin(); it != g_bound.end();) {
            logf("MP-NPCWRITE npc=%s event=drop reason=pipe-closed writes=%llu", it->second.name.c_str(),
                 static_cast<unsigned long long>(it->second.writes));
            motion::body_released(it->second.key.c_str(), it->second.eid);
            wo215::route_release(it->second.eid, "pipe closed");
            g_playoutByEid.erase(it->second.eid);   // WO-213 E.1
            it = g_bound.erase(it);
        }
    }
    if (!g_nativeOn.load(std::memory_order_relaxed) && !g_bound.empty()) {
        for (auto it = g_bound.begin(); it != g_bound.end();) {
            auto cur = it++;
            drop(cur, kToggleOff, true);
        }
    }

    // WO-138: a hold that just ended gives every stream a fresh silence clock.
    if (g_holdEnded.exchange(false))
        for (auto& kv : g_streams) if (kv.second.lastSampleAt < now) kv.second.lastSampleAt = now;
    const bool holdAll = g_holdAll.load(std::memory_order_relaxed);

    uint16_t writing = 0;
    // PR11 26 (joiner, 17.11: "the enemy walks through me in a fight, then steps back, jerking the camera"): the host's NPC closes on
    // where the joiner's figure WAS (the figure, the stream and the copy each run ~100+ ms behind), so the copy's written position lands
    // inside the local player -- the game pushes him out and the camera jerks. A copy is never written closer than the personal space
    // (65 cm; mp_w225_space) to the local player: it stops at the edge, along the line it came from.
    const int s_spaceCm = wo225::on(wo225::kBitSpace) ? 65 : 0;   // WO-225: mp_w225_space (PR11 26), 65 cm
    static uint32_t s_spaceN = 0;
    float pr11Pp[3]{};
    const bool pr11PpOk = s_spaceCm > 0 && kcdmp::actions::player_position(pr11Pp);
    for (auto it = g_bound.begin(); it != g_bound.end();) {
        Puppet& p = it->second;
        auto sIt = g_streams.find(p.key);
        // WO-201 B10: a copy that was moving when its stream fell silent is not handed to the slower path before kSilenceMovingS
        const bool keepMoving = sIt != g_streams.end() && g_walkFromHost.load(std::memory_order_relaxed) &&
                                now - sIt->second.lastSampleAt <= kSilenceMovingS && stream_speed(sIt->second) >= kExtrapMinMps;
        if (keepMoving && now - sIt->second.lastSampleAt > kSilenceS) c_silenceKept.fetch_add(1, std::memory_order_relaxed);
        // WO-214 B (one_bind): a silent stream's body holds where its last sample has it (its last pose); only a stream silent for
        // kBoundForgetS is forgotten -- the old rule dropped it after 4 s, two lost heartbeats, and the next sample bound it afresh
        const bool oneBind = wo214::on(wo214rules::kBitOneBind);
        const double silentS = sIt != g_streams.end() ? now - sIt->second.lastSampleAt : 1e9;
        if (sIt == g_streams.end() || (!holdAll && wo214rules::silence_drops(oneBind, silentS, keepMoving))) {
            auto cur = it++;
            pull_flush(cur->second, now);
            if (oneBind && sIt != g_streams.end()) wo214::note_forget();
            drop(cur, kSilence, true);
            continue;
        }
        if (oneBind && silentS > wo214rules::kSilenceOldS) { if (!p.silenceHeld) { p.silenceHeld = true; wo214::note_silence_hold(); } }
        else if (silentS < 1.0) p.silenceHeld = false;
        if (sIt->second.resumedAfterS > 0) {   // WO-214 B: back after a silence -- from where the body stands, never a jump
            if (wo214rules::resume_blends(oneBind, sIt->second.resumedAfterS)) { p.blendPending = true; p.blendWhy = "resume"; wo214::note_silence_resume(sIt->second.resumedAfterS); }
            sIt->second.resumedAfterS = 0;
        }
        void* e = engine::entity_by_id(p.eid);
        if (e != p.ent || !is_a(e, g_vftEntity)) {
            auto cur = it++;
            drop(cur, kEntityGone, true);
            continue;
        }
        const Stream& s = sIt->second;
        // A body that became parented after the bind (a rider mounting, a body
        // picked up) has LOCAL coordinates: never written until it is free.
        void* parent = nullptr;
        const bool parented = get_parent(e, &parent) && parent != nullptr;
        // PR11 30 (17.11, "rebuild the fight"): the local duel. A copy whose host NPC fights only this player (the mirror holds him,
        // the copy is engaged in his fight), alive and within 10 m, runs its OWN brain here: its steps, swings, blocks and reactions
        // are this engine's, against him, with no stream lag. While the duel lasts this writer writes nothing (the owner installs
        // nothing, wo208), health and death still come from the host. It ends when the host NPC stops fighting him (2 s), dies,
        // or the copy wanders 8 m from its host NPC or 18 m from him -- the stream then blends it back. its WO-225 switch (mp_w225_status).
        const int s_duel = wo225::on(wo225::kBitDuel) ? 1 : 0;   // WO-225: mp_w225_duel (the host's world setting)
        if (s_duel == 1 && !p.beast) {
            if (now - p.pr11DuelCheck >= 0.25) {
                p.pr11DuelCheck = now;
                float bp[3]{}, pp[3]{};
                const bool haveBp = read_pos(e, bp);
                const bool havePp = kcdmp::actions::player_position(pp);
                const float pdist = (haveBp && havePp) ? std::sqrt((bp[0] - pp[0]) * (bp[0] - pp[0]) + (bp[1] - pp[1]) * (bp[1] - pp[1])) : 999.0f;
                float leash = 0.0f;
                if (haveBp && s.n > 0) {
                    const RingSample& a = s.ring[s.n - 1];
                    leash = std::sqrt((a.x - bp[0]) * (a.x - bp[0]) + (a.y - bp[1]) * (a.y - bp[1]));
                }
                const bool alive = (s.flags & (0x01 | 0x02 | 0x10)) == 0 && !wo210kd::held_down(p.eid);
                const bool holdsPlayer = wo209::mirror_holds_player(p.eid) && wo132::engaged(p.eid);
                if (!p.pr11Duel) {
                    wo208::pr11_release_take(p.eid);   // PR11 32: a late word of the host's for a duel already over
                    bool want = alive && holdsPlayer && !parented && pdist < 10.0f && leash < 6.0f && now >= p.pr11DuelBlockUntil;
                    if (want && !wo208::pr11_host_ok()) {   // PR11 34: a host on the original mod never takes the duel's frames
                        want = false;
                        static int s_noHostLogs = 0;
                        if (s_noHostLogs < 20 && now - p.pr11DuelCheckLogged > 30.0) {
                            ++s_noHostLogs; p.pr11DuelCheckLogged = now;
                            logf("PR11-34 npc=%s fights this player, but no duel here: the host has not answered the hello (not this fork?) -- the stream drives it",
                                 p.name.c_str());
                        }
                    }
                    if (!want) p.pr11DuelWant = -1;
                    else if (p.pr11DuelWant < 0) p.pr11DuelWant = now;
                    else if (now - p.pr11DuelWant >= 0.4) {
                        p.pr11Duel = true; p.pr11DuelAt = now; p.pr11DuelLost = -1; p.pr11DuelCalm = -1;
                        // PR11 32: its own combat AI on -- the engagement (WO-132) switched it off while the stream drove it, and the writer
                        // (which would hold it off) writes nothing while the duel lasts
                        const bool autoOn = motion::pr11_npc_automation(p.eid, true);
                        if (!autoOn) logf("PR11-32 duel npc=%s: its combat automation could not be switched on (no combat actor yet)", p.name.c_str());
                        wo208::pr11_duel_mind(p.eid, true, "joiner");   // PR11 33: it fights -- no flight, no murder seen at its mates' bodies
                        wo208::pr11_set_duel(p.eid, true);
                        wo208::pr11_push_ask(wo208::kPr11AskDuelOn, p.name);
                        logf("PR11-30 duel start npc=%s eid=0x%X %.1f m from the player, %.1f m from its host NPC -- its own brain fights him here", p.name.c_str(), p.eid, pdist, leash);
                    }
                } else {
                    // PR11 30f: the host's brain runs again during the duel (30b was for its paused brain), so its hold is real once more:
                    // the host NPC turned to another (the host player's blows took its aggro, or this player is down) ends the duel in 2 s.
                    // The copy's own brain out of combat mode for 5 s ends it too.
                    wo208::pr11_duel_armed_tick(p.eid, p.name.c_str());   // PR11 37: an armed player -- its brain fights armed
                    if (!holdsPlayer) { if (p.pr11DuelLost < 0) p.pr11DuelLost = now; } else p.pr11DuelLost = -1;
                    bool cmOn = true;
                    const bool cmRead = motion::combat_mode_of(p.eid, &cmOn);
                    if (cmRead && !cmOn) { if (p.pr11DuelCalm < 0) p.pr11DuelCalm = now; } else p.pr11DuelCalm = -1;
                    // PR11 32: the host said its player took the NPC's aggro (his blow, or its brain turned to him) -- at once, not 2 s later
                    const bool released = wo208::pr11_release_take(p.eid);
                    // PR11 39 (21.11, group fights: a waiting attacker is out of combat mode while its mates fight -- its duel ended after
                    // 5 s, its weapon went away, a new duel drew it again, round and round): while its host NPC still fights this player,
                    // its own calm ends the duel only after 30 s
                    const double calmS = holdsPlayer ? 30.0 : 5.0;
                    const char* why = released ? "the host player took its aggro (the host's word)" :
                                      !alive ? "the host NPC is down or dead" : parented ? "carried" : pdist >= 18.0f ? "18 m from the player" :
                                      (p.pr11DuelLost >= 0 && now - p.pr11DuelLost >= 2.0) ? "its host NPC fights another now" :
                                      (p.pr11DuelCalm >= 0 && now - p.pr11DuelCalm >= calmS) ?
                                          (holdsPlayer ? "its own brain left the fight (30 s out of combat mode, its host NPC still on this player)"
                                                       : "its own brain left the fight (5 s out of combat mode)") : nullptr;
                    if (why) {
                        p.pr11Duel = false; p.pr11DuelWant = -1;
                        // PR11 33: its own brain walked out of the fight here (out of combat mode, or 18 m off with the player near where it
                        // started) -- the host's brain has it again and the next duel waits: 15 s, 45 s after a second such end within a
                        // minute (20.11: the copy fled, the host brain ran it back, a new duel, it fled again -- round and round)
                        const bool calm = !released && alive && (p.pr11DuelCalm >= 0 && now - p.pr11DuelCalm >= calmS);
                        const bool wandered = !released && alive && pdist >= 18.0f && leash < 6.0f;
                        double block = released ? 6.0 : 2.0;   // PR11 32: the mirror's word lags the host's -- no restart on it
                        if (calm || wandered) {
                            p.pr11DuelLeftN = (now - p.pr11DuelLeftAt < 60.0) ? p.pr11DuelLeftN + 1 : 1;
                            p.pr11DuelLeftAt = now;
                            block = p.pr11DuelLeftN >= 2 ? 45.0 : 15.0;
                        }
                        p.pr11DuelBlockUntil = now + block;
                        motion::pr11_npc_automation(p.eid, false);   // PR11 32: as the writer left it (its frame gives it back when no hold wants it)
                        wo208::pr11_duel_mind(p.eid, false, "joiner");
                        wo208::pr11_set_duel(p.eid, false);
                        wo208::pr11_push_ask(wo208::kPr11AskDuelOff, p.name);
                        p.blendPending = true;
                        logf("PR11-30 duel end npc=%s after %.1f s: %s (%.1f m from its host NPC) -- the stream takes it back; no new duel for %.0f s", p.name.c_str(),
                             now - p.pr11DuelAt, why, leash, block);
                    }
                }
            }
            if (p.pr11Duel) {
                p.haveLast = false;
                p.havePrev = false;
                p.blendPending = true;
                if (now - p.winStart >= kPullWindowS) pull_flush(p, now);
                ++it;
                continue;
            }
        }
        // WO-187 B2: a hold already running ends when the host's NPC breaks into a run (the stream moves on without the copy)
        if (now < p.holdUntil && wo187::chase_follow_on() && stream_speed(s) >= wo187rules::kChaseFollowMps) {
            p.holdUntil = now;
            c_chaseEnded.fetch_add(1, std::memory_order_relaxed);
        }
        // PR11 28 (joiner, 17.11 14:17-14:25: "it stood still instead of staying at the player, above all with the attack/defence icons
        // and in my combos" -- swing holds of 1.8-4.5 s while the host's NPC stepped around the fight at walking pace, then resumes of
        // 1-5 m): a hold ends as soon as the host's NPC is its WO-225 switch (mp_w225_status) from the held body -- the writer blends it back
        if (now < p.holdUntil && s.n > 0) {
            const int s_driftCm = wo225::on(wo225::kBitHoldDrift) ? 80 : 0;   // WO-225: mp_w225_hold_drift (PR11 28), 80 cm
            float bp[3];
            if (s_driftCm > 0 && read_pos(e, bp)) {
                const RingSample& a = s.ring[s.n - 1];
                const float dx = a.x - bp[0], dy = a.y - bp[1];
                const float d = std::sqrt(dx * dx + dy * dy);
                if (d * 100.0f > wo236rules::hold_end_cm(now < p.talkUntil, s_driftCm)) {
                    p.holdUntil = now;
                    static uint32_t s_n = 0;
                    if (++s_n <= 40 || s_n % 200 == 0)
                        logf("PR11-28 npc=%s hold ended: its host NPC is %.0f cm away -- the writer takes it back [n=%u]", p.name.c_str(), d * 100.0f, s_n);
                }
            }
        }
        // WO-209 (the owner's village runs: copies held at a seat while their host NPC walked off, one 46 m away most of a run): an activity
        // hold whose host NPC is kActivityDriftM from the body for kActivityDriftS ends -- the row that would have ended it was lost or
        // refused -- and the stream takes the body back
        const bool driftBlocked = g_driftBlocked.count(p.eid) != 0;
        if ((activity_held(p.eid) || driftBlocked) && s.n > 0 && wo209::fix_on(wo209rules::kFixActivityDrift)) {
            float cur[3];
            const RingSample& ns = s.ring[s.n - 1];
            const bool haveCur = read_pos(e, cur);
            const float offM = haveCur ? std::sqrt((cur[0] - ns.x) * (cur[0] - ns.x) + (cur[1] - ns.y) * (cur[1] - ns.y)) : 0.0f;
            // WO-226 Phase 2: a copy walking for its work order (the planner fetches its tool) is not drifting; the order's timeout bounds it
            const bool drifted = haveCur && wo209rules::activity_drifted(offM) && !carryout::work_walk(p.eid);
            // WO-223 C (w223_copy_target): a copy in the local player's fight is never held at the seat its host NPC has left. The
            // drift rule above waits for 4 m: a camp bandit that stood up and fought the joiner 3 m from its seat left its copy
            // seated for 17 s -- every attack of the copy refused, every blow the host's guess. In his fight, off its host NPC's
            // place for kFightSeatS: the hold ends, its own posture is released the game's way, and no activity holds it again
            // while the fight lasts.
            const bool inHisFight = wo223::fight_seat_rule(p.eid);
            if (inHisFight && !driftBlocked && haveCur && offM > wo223::kFightSeatM) {
                if (p.fightSeatSince == 0) p.fightSeatSince = now;
                else if (now - p.fightSeatSince >= wo223::kFightSeatS) {
                    p.fightSeatSince = 0;
                    p.activityDriftSince = 0;
                    set_activity_hold(p.eid, false);
                    g_driftBlocked.insert(p.eid);
                    p.driftReleaseAt = now;
                    const bool asked = wo208::ask_release(p.eid, p.name.c_str());
                    wo223::note_fight_seat(p.name.c_str(), offM, asked);
                }
            } else p.fightSeatSince = 0;
            if (g_driftBlocked.count(p.eid) != 0 && !driftBlocked) { /* released this frame: the stream has it from the next */ }
            else if (driftBlocked) {
                if (!drifted && !inHisFight) g_driftBlocked.erase(p.eid);   // back by its host NPC: an activity may hold it again
                else if ((drifted || offM > wo223::kFightSeatM) && wo218::on(wo218::kBitDriftRelease) && now - p.driftReleaseAt >= 3.0) {   // WO-218 C.1: still drifting -- its posture asked again
                    p.driftReleaseAt = now;
                    if (wo208::ask_release(p.eid, p.name.c_str())) wo218::note_drift_release();
                }
            }
            else if (!drifted) p.activityDriftSince = 0;
            else if (p.activityDriftSince == 0) p.activityDriftSince = now;
            else if (now - p.activityDriftSince >= wo209rules::kActivityDriftS) {
                p.activityDriftSince = 0;
                set_activity_hold(p.eid, false);
                g_driftBlocked.insert(p.eid);
                const uint32_t k = c_activityDrift.fetch_add(1, std::memory_order_relaxed) + 1;
                if (k <= 200 || k % 100 == 0)
                    logf("WO209-DRIFT npc=%s its host NPC is over %.0f m from the body an activity held for %.0f s: the hold ends, the stream takes it [n=%u]",
                         p.name.c_str(), wo209rules::kActivityDriftM, wo209rules::kActivityDriftS, k);
                // WO-218 C.1 (drift_release): one writer -- the copy's own posture is released the game's way, else it places the body at its
                // object while the stream writes it at its host NPC, frame by frame
                if (wo218::on(wo218::kBitDriftRelease)) {
                    p.driftReleaseAt = now;
                    const bool asked = wo208::ask_release(p.eid, p.name.c_str());
                    const uint32_t kr = asked ? wo218::note_drift_release() : 0;
                    if (asked && (kr <= 200 || kr % 50 == 0))
                        logf("WO218-DRIFT npc=%s its own posture released the game's way (one writer: the stream) [n=%u]", p.name.c_str(), kr);
                }
            }
        } else p.activityDriftSince = 0;
        // WO-217 0.2: the seated-copy pull meter (every frame while the copy or its host NPC is seated: a single-frame move over 50 cm, and
        // what wrote each side of it -- the frame before was this writer's stream write, or the body was left to its seat / posture)
        bool seatHeld = false, seatPlace = false;
        {
            bool hs = false, cs2 = false;
            float cur2[3];
            const bool seatKnown = wo208::seat_state(p.eid, &hs, &cs2) && (hs || cs2);
            // every bound copy is asked (a copy in a seat of its own while its host NPC walks is the rule's too); the meter runs while the
            // owner's word says seated, or while this rule holds the body
            if (s.n > 0 && read_pos(e, cur2)) {
                const float ox = cur2[0] - s.ring[s.n - 1].x, oy = cur2[1] - s.ring[s.n - 1].y;
                seatHeld = wo217::seat_holds(p.eid, p.name.c_str(), std::sqrt(ox * ox + oy * oy), &seatPlace);
            }
            if ((seatKnown || seatHeld) && read_pos(e, cur2)) {
                if (p.seatPrevHave) {
                    const float jx = cur2[0] - p.seatPrev[0], jy = cur2[1] - p.seatPrev[1], jz = cur2[2] - p.seatPrev[2];
                    const float jcm = std::sqrt(jx * jx + jy * jy + jz * jz) * 100.0f;
                    if (jcm > 50.0f) {
                        char w[160];
                        std::snprintf(w, sizeof w, "before=%s host_seated=%d copy_seated=%d owner_install_ms=%.0f", p.seatPrevWriter, hs ? 1 : 0, cs2 ? 1 : 0,
                                      wo208::last_install_age_s(p.eid) * 1000.0);
                        wo217::seat_note_pull(p.eid, p.name.c_str(), jcm, w);
                    }
                }
                std::memcpy(p.seatPrev, cur2, sizeof cur2);
                p.seatPrevHave = true;
            } else p.seatPrevHave = false;
            p.seatPrevWriter = "stream";   // the default below; a hold says otherwise
        }
        if (seatPlace) {   // far from its host NPC's seat: one write puts it there (no blend), the seat holds it after
            p.blendPending = false; p.blending = false; p.off[0] = p.off[1] = p.off[2] = 0; p.offRot = 0;
            p.sitting = wo213rules::PostureSitting{};
        }
        // WO-210 C.3: a copy lying for its host NPC's knockdown is the engine's ragdoll's -- written as the dead and the carried are not
        // WO-213 E.3: a seated, lying or working copy whose posture holds (its host NPC's too) takes no position at all -- a late
        // sample can never make it jitter where it sits -- while its body stays in place by the newest sample (wo213rules)
        const bool holds = wo213::on(wo213rules::kBitPostureNoPos) && wo208::posture_holds(p.eid);
        float at[3];
        const bool havePos = holds && !p.sitting.drifted && s.n > 0 && read_pos(e, at);
        const float dx = havePos ? at[0] - s.ring[s.n - 1].x : 0.0f, dy = havePos ? at[1] - s.ring[s.n - 1].y : 0.0f;
        const bool wasDrifted = p.sitting.drifted;
        const bool postureHeld = wo213rules::posture_hold_sitting(holds, havePos, dx, dy, now, &p.sitting);
        if (p.sitting.drifted && !wasDrifted) wo213::note_posture_drift(p.name.c_str(), std::sqrt(dx * dx + dy * dy));
        if (postureHeld && (s.flags & (0x01 | 0x02 | 0x10)) == 0 && now >= p.holdUntil && !parented && !activity_held(p.eid)) wo213::note_posture_skip();
        // WO-221 C.3 (mp_holders): one table says who holds this body. The claims are found as before (above); the table's one rule
        // decides among them, records the holder and counts every hand-over. Off (the twin): the writer's own yield rules, as 0.65.0.
        const bool tableOn = holders::on();
        holders::Holder hold = holders::Holder::Writer;
        if (tableOn) {
            holders::Claims hc;
            hc.fall = (s.flags & (0x01 | 0x02 | 0x10)) != 0 || wo210kd::held_down(p.eid);
            hc.mount = parented;
            hc.oneShot = now < p.holdUntil;
            hc.seat = seatHeld;
            // the insisting engine (write_one): held until the time is up or its host NPC has walked 3 m from where it stood
            bool engineHeld = now < p.engineHoldUntil;
            if (engineHeld) {
                const float hx = s.n > 0 ? s.ring[s.n - 1].x - p.engineHoldHost[0] : 0.0f, hy = s.n > 0 ? s.ring[s.n - 1].y - p.engineHoldHost[1] : 0.0f;
                if (hx * hx + hy * hy > 9.0f) { engineHeld = false; p.engineHoldUntil = -1e9; p.engineHoldS = 60.0; }
                p.engineHoldEndedAt = now;
            }
            hc.activity = activity_held(p.eid) || postureHeld || engineHeld;
            hc.probe = wo215::probe_owned(p.eid);
            hold = holders::decide(hc);
            // WO-226 Phase 2: a working copy off its host NPC's place -- the activity's claim yields to the writer for a moment
            if (!g_workPlaceUntil.empty()) {
                if (const auto wp = g_workPlaceUntil.find(p.eid); wp != g_workPlaceUntil.end()) {
                    if (now >= wp->second) g_workPlaceUntil.erase(wp);
                    else if (hold == holders::Holder::Activity) { hold = holders::Holder::Writer; c_workPlaceFrames.fetch_add(1, std::memory_order_relaxed); }
                }
            }
        }
        const bool heldNow = tableOn ? hold != holders::Holder::Writer
                                     : ((s.flags & (0x01 | 0x02 | 0x10)) != 0 || now < p.holdUntil || parented || activity_held(p.eid) || wo210kd::held_down(p.eid) ||
                                        postureHeld || seatHeld || wo215::probe_owned(p.eid));
        if (heldNow) {
            if (tableOn) holders::set(p.eid, p.name.c_str(), hold, now);
            bodydrive::release(p.eid, "held");   // WO-221 C: a held body is not driven
            p.seatPrevWriter = tableOn ? holders::name(hold)
                                       : seatHeld ? "seat" : postureHeld ? "posture" : activity_held(p.eid) ? "activity" : now < p.holdUntil ? "swing-hold" : "held";
            // Dead / unconscious / carried stay on Lua's own behaviour; a swing
            // one-shot owns the body for its hold. Neither is a pull.
            // WO-215 A: a held body is not routed -- its request (if any) ends; A.0's probe owns its own body
            if (wo215::walk_own(p.eid)) wo215::route_release(p.eid, "held");
            p.haveLast = false;
            p.havePrev = false;
            p.blendPending = true;   // it resumes from wherever the engine or the one-shot leaves the body
            p.blendWhy = "hold-end";
            // WO-163 (A5): a swing hold is a fight hold -- the frame is an unwritten one, the engine's position is what is seen.
            // The other reasons are not a fight: no hold, no step across them.
            float held[3];
            if (now < p.holdUntil && (s.flags & (0x01 | 0x02 | 0x10)) == 0 && !parented && read_pos(e, held))
                p.snap.frame(now, {held[0], held[1], held[2]}, {held[0], held[1], held[2]}, false, true);
            else
                p.snap.break_run();
            if (now - p.winStart >= kPullWindowS) pull_flush(p, now);
            ++it;
            continue;
        }
        // WO-131 2b: a local blow can ragdoll a bound copy (its physics stops
        // being a CryPhysics living entity) while the host's NPC stands -- the
        // stream says alive, awake, not carried (checked just above). Held at
        // the stream's standing height, that body lay IN the ground (the
        // field's "phasing"; live, run C). Checked twice a second: such a body
        // is dropped with reason not-living, and Lua stands it up
        // (actor:StandUp) before the bind is retried.
        if (now - p.livingCheckAt > 0.5) {
            p.livingCheckAt = now;
            PhysicsStatus ps{};
            const bool psOk = physics_status(e, &ps);
            if (psOk) p.noPhys = !ps.present;   // WO-215 A: physics comes and goes with this machine's physics range
            if (!p.beast && psOk && ps.present && !ps.living) {   // WO-144: a horse's is never a living entity
                auto cur = it++;
                drop(cur, kNotLiving, true);
                continue;
            }
        }
        // The jitter allowance, slewed: the render clock never runs more than
        // kLateSlew faster or slower than real time, so a change in the link's
        // lateness shows as a 10 % pace change for a moment, never a step.
        const double target = late_target(s, p.delay), maxStep = kLateSlew * dt;
        if (target > p.lateApplied + maxStep) p.lateApplied += maxStep;
        else if (target < p.lateApplied - maxStep) p.lateApplied -= maxStep;
        else p.lateApplied = target;
        // WO-213 E.1 (E.5 for a partner's figure): the play-out delay from this stream's own arrivals -- its inter-arrival p90 plus a
        // margin, 50..300 ms, recomputed each second and slewed; off (the twin): the bind's delay plus the 95 % allowance, as before
        const bool figure = p.name.rfind("kcd2mp_", 0) == 0;
        const bool e1 = wo213::on(figure ? wo213rules::kBitFigurePlayout : wo213rules::kBitPlayoutAdaptive);
        double renderDelay = p.delay + p.lateApplied;
        if (e1) {
            if (now - p.playoutAt >= wo213rules::kPlayoutEveryS) {
                p.playoutAt = now;
                p.playoutTarget = wo213rules::playout_target(wo213rules::gap_p90(s.gaps, s.gapN), p.delay);
                if (p.playout < 0) p.playout = (std::min)(wo213rules::kPlayoutMaxS, (std::max)(wo213rules::kPlayoutMinS, renderDelay));
                wo213::note_playout(p.playout, p.playoutTarget);
            }
            p.playout = wo213rules::playout_step(p.playout, p.playoutTarget, dt);
            renderDelay = p.playout;
        } else p.playout = -1;
        g_playoutByEid[p.eid] = renderDelay;
        float pose[4];
        bool ex = g_walkFromHost.load(std::memory_order_relaxed) && !p.beast;   // WO-201 B10: in = allowed, out = extrapolated
        float segMps = 0.0f;
        if (!render(s, now - renderDelay, renderDelay, pose, &ex, &segMps, e1)) { ++it; continue; }
        if (ex) c_extrapFrames.fetch_add(1, std::memory_order_relaxed);
        if (p.extrapolating && !ex) { p.blendPending = true; p.blendWhy = "extrap-end"; c_extrapEnds.fetch_add(1, std::memory_order_relaxed); }   // back onto the stream, from the body
        p.extrapolating = ex;
        // WO-215 A: the route. A copy on the ground moves by the engine's own movement request toward its stream (the writer does not
        // write it); the writer corrects a body the stream left over mp_route_correct_m behind (a blend, never a snap) and keeps what the
        // route cannot do: figures, beasts, riders, falls, fighting bodies, a body whose request the engine refused (wo215_rules.h).
        {
            wo215::RouteIn ri;
            ri.eid = p.eid; ri.ent = e; ri.name = p.name.c_str();
            const RingSample& nsm = s.ring[s.n - 1];
            ri.newest[0] = nsm.x; ri.newest[1] = nsm.y; ri.newest[2] = nsm.z; ri.newest[3] = nsm.rot;
            ri.render[0] = pose[0]; ri.render[1] = pose[1]; ri.render[2] = pose[2]; ri.render[3] = pose[3];
            // a moved-gated stream goes quiet when its NPC stops: no sample for twice the body's own usual gap (at least half a second)
            // is a stop, whatever the ring's last speed said -- a far body's samples come about once a second (wo215_rules.h stop_after)
            const double silent215 = now - s.lastAcceptedAt;
            const double stopAfter215 = wo215rules::stop_after(s.gapEma);
            ri.streamMps = silent215 < stopAfter215 ? stream_speed(s) : 0.0f;
            if (ri.streamMps < 0.0f) ri.streamMps = 0.0f;
            ri.streamVz = stream_vz(s);
            if (ri.streamMps > 0.0f) stream_vel(s, &ri.streamVx, &ri.streamVy);
            ri.figure = figure; ri.beast = p.beast; ri.parented = parented;
            ri.horse = p.beast && npcscan::body_kind(e) == 1;   // WO-216 E
            ri.human = p.human; ri.physics = !p.noPhys;
            // WO-215 A: this body silent while every stream is quiet is a link stall, not its NPC's stop (the stream is moved-gated)
            ri.stall = wo215rules::link_stall(silent215, now - g_anySampleAt.load(std::memory_order_relaxed), stopAfter215);
            ri.gapS = static_cast<float>(s.gapEma > 0.0 ? s.gapEma : 0.1);
            ri.newestAgeS = static_cast<float>((std::min)(1.0, (std::max)(0.0, now - nsm.at)));
            // WO-216 A: a fight is a swing, the emitter's own engagement, a hold or a mirrored opponent -- the drawn bit alone is no fight (a
            // villager's tool reads as a weapon in hand: WO-214 E; b1's walkers carrying one stayed on the writer and slid). The twin: as 0.64.2.
            ri.fight = wo216::on(wo216rules::kBitRouteReplay)
                           ? ((s.flags & (0x08 | 0x20)) != 0 || now < p.holdUntil || wo209::mirrored(p.eid))
                           : ((s.flags & (0x04 | 0x08)) != 0 || now < p.holdUntil || wo209::mirrored(p.eid));
            ri.now = now;
            // WO-221 C (mp_drive): a copy that walks is driven -- the engine's own per-frame movement request moves it and nothing writes
            // it. The driver's snap (a body left behind) is one plain write of this frame's pose, no blend; its arrival hands the body to
            // the writer, which blends the last half metre and the facing from where the body stands.
            {
                bodydrive::In di;
                di.eid = p.eid; di.ent = e; di.name = p.name.c_str();
                std::memcpy(di.render, pose, sizeof di.render);
                di.newest[0] = nsm.x; di.newest[1] = nsm.y; di.newest[2] = nsm.z; di.newest[3] = nsm.rot;
                di.newestAgeS = static_cast<float>((std::max)(0.0, now - nsm.at));
                di.vx = ri.streamVx; di.vy = ri.streamVy; di.mps = ri.streamMps; di.vz = ri.streamVz;
                di.figure = figure; di.beast = p.beast; di.parented = parented; di.human = p.human; di.physics = !p.noPhys; di.fight = ri.fight;
                di.now = now;
                const bodydrive::Out dv = bodydrive::frame(di);
                if (dv == bodydrive::Out::Driven) {
                    if (tableOn) holders::set(p.eid, p.name.c_str(), holders::Holder::Driver, now);
                    p.haveLast = false;
                    p.havePrev = false;
                    p.blendPending = true;   // when the writer takes it again (an arrival, a fight, a fall), from where the body stands
                    p.blendWhy = "drive-end";
                    p.blending = false;
                    p.extrapolating = false;
                    p.seatPrevWriter = "driver";
                    const double renderAt3 = now - renderDelay;
                    const double gapS3 = s.n > 0 && renderAt3 > s.ring[s.n - 1].at ? renderAt3 - s.ring[s.n - 1].at : -1.0;
                    motion::body_frame(p.key.c_str(), e, p.eid, 0.0f, 0.0f, 0.0f, s.haveSt2 ? &s.st2 : nullptr, s.haveSt2 ? now - s.st2At : 1e9, now, gapS3);
                    p.winStart = now;   // the driver logs the driven body's own window (MP-NPCPULL ... driven=1)
                    ++it;
                    continue;
                }
                if (dv == bodydrive::Out::Snap) { p.blendPending = false; p.blending = false; p.off[0] = p.off[1] = p.off[2] = 0; p.offRot = 0; }
                if (dv == bodydrive::Out::Arrive) { p.blendPending = true; p.blendWhy = "arrive"; }
                if (tableOn) holders::set(p.eid, p.name.c_str(), holders::Holder::Writer, now);
            }
            const wo215::RouteOut ro = wo215::route_frame(ri);
            if (ro.v == wo215::Verdict::Routed) {
                p.haveLast = false;
                p.havePrev = false;
                p.blendPending = true;   // when the writer takes it again (the corrector, a fall, a fight), from where the body stands
                p.blendWhy = "route-end";
                p.blending = false;
                p.extrapolating = false;
                const double renderAt2 = now - renderDelay;
                const double gapS2 = s.n > 0 && renderAt2 > s.ring[s.n - 1].at ? renderAt2 - s.ring[s.n - 1].at : -1.0;
                // the gait is the engine's own (motion.cpp leaves a routed body's tags alone); its combat holds stay
                motion::body_frame(p.key.c_str(), e, p.eid, 0.0f, 0.0f, 0.0f, s.haveSt2 ? &s.st2 : nullptr, s.haveSt2 ? now - s.st2At : 1e9, now, gapS2);
                if (now - p.winStart >= kPullWindowS) pull_flush(p, now);
                ++it;
                continue;
            }
            if (ro.v == wo215::Verdict::Correct && p.blendPending) p.blendFar = true;
        }
        if (p.blendPending) {
            blend_start(p, e, pose);
            // WO-214 A.3: a blend over 1 m, with the stream's own last gap -- a big blend on a stream that had no 1 s gap is the receiver's
            const float bl = std::sqrt(p.off[0] * p.off[0] + p.off[1] * p.off[1] + p.off[2] * p.off[2]);
            if (p.blending && bl > 1.0f) {
                const double gapS = s.n >= 2 ? s.ring[s.n - 1].at - s.ring[s.n - 2].at : -1.0;
                static uint32_t s_big = 0;
                if (++s_big <= 300 || s_big % 100 == 0)
                    logf("WO214-BLEND npc=%s cm=%.0f why=%s stream_gap_ms=%.0f gap_over_1s=%d samples=%d [n=%u]", p.name.c_str(), bl * 100.0, p.blendWhy,
                         gapS * 1000.0, gapS > 1.0 ? 1 : 0, s.n, s_big);
            }
            p.blendWhy = "bind";
        }
        if (p.blending) blend_apply(p, pose, dt);
        bool wrote = false;
        // WO-121: the rendered planar speed (this pose against the last one written).
        if (p.haveLast && dt > 0.0005) {
            const float ddx = pose[0] - p.last[0], ddy = pose[1] - p.last[1];
            const float sp = std::sqrt(ddx * ddx + ddy * ddy) / static_cast<float>(dt);
            if (std::isfinite(sp) && sp < 20.0f) {
                p.speedMps = sp;
                p.velX = ddx / static_cast<float>(dt); p.velY = ddy / static_cast<float>(dt);
            }
        } else if (!p.haveLast) { p.speedMps = 0; p.velX = p.velY = 0; }
        // WO-201 B10: the walk is a value -- the gait follows the host's own speed on the segment, not a catch-up's
        if (g_walkFromHost.load(std::memory_order_relaxed) && !p.beast && std::isfinite(segMps) && segMps < 20.0f) {
            const float sp = p.speedMps;
            if (sp > 0.001f && segMps > 0.001f) { p.velX *= segMps / sp; p.velY *= segMps / sp; }
            p.speedMps = segMps;
        }
        // PR11 26: never inside the local player
        if (pr11PpOk && !p.beast && !motion::is_avatar_eid(p.eid)) {
            const float r = s_spaceCm / 100.0f;
            float dx = pose[0] - pr11Pp[0], dy = pose[1] - pr11Pp[1];
            const float dz = std::fabs(pose[2] - pr11Pp[2]);
            float d = std::sqrt(dx * dx + dy * dy);
            if (d < r && dz < 1.6f) {
                if (d < 0.01f && p.haveLast) { dx = p.last[0] - pr11Pp[0]; dy = p.last[1] - pr11Pp[1]; d = std::sqrt(dx * dx + dy * dy); }
                if (d >= 0.01f) {
                    pose[0] = pr11Pp[0] + dx / d * r;
                    pose[1] = pr11Pp[1] + dy / d * r;
                    if (++s_spaceN <= 40 || s_spaceN % 500 == 0)
                        logf("PR11-26 npc=%s written %.0f cm from the local player -> kept at %d cm [n=%u]", p.name.c_str(), d * 100.0f, s_spaceCm, s_spaceN);
                }
            }
        }
        if (!write_one(p, e, pose, &wrote)) {
            if (!g_announcedFault) { g_announcedFault = true; logf("MP-NPCWRITE npc=%s engine call FAULTED", p.name.c_str()); }
            disarm("an engine call faulted inside the per-frame write");
            npctrace::frame_end();
            return;
        }
        if (wrote) { ++writing; g_statWrites.fetch_add(1, std::memory_order_relaxed); npctrace::note_write(e, pose); }
        if (p.curValid) {   // WO-163 (A5): cur = the engine's position before our write; pose = ours; the applied one is the render position
            const bool engaged = now < p.holdUntil || p.blending || (s.haveSt2 && (s.st2.bits & motion::kBitCombat) != 0 && now - s.st2At < 2.0);
            p.snap.frame(now, {p.curRead[0], p.curRead[1], p.curRead[2]}, {pose[0], pose[1], pose[2]}, wrote, engaged);
        }
        // WO-121: gait / crouch / combat hold for this body, right after its write.
        // WO-190 A4: the gap -- how long the render has stood past the newest sample (-1 while it interpolates toward one)
        const double renderAt = now - renderDelay;
        const double gapS = s.n > 0 && renderAt > s.ring[s.n - 1].at ? renderAt - s.ring[s.n - 1].at : -1.0;
        motion::body_frame(p.key.c_str(), e, p.eid, p.speedMps, p.velX, p.velY, s.haveSt2 ? &s.st2 : nullptr, s.haveSt2 ? now - s.st2At : 1e9, now, gapS);
        if (now - p.winStart >= kPullWindowS) pull_flush(p, now);
        ++it;
    }
    g_statWriting.store(writing);
    g_statBound.store(static_cast<uint16_t>(g_bound.size()));
    if (writing) g_statFrames.fetch_add(1, std::memory_order_relaxed);

    if (!g_bound.empty() || g_cost.frames) {
        const double us = (now_s() - now) * 1e6;
        if (!g_cost.frames) g_cost.start = now;
        ++g_cost.frames;
        g_cost.boundSum += g_bound.size();
        g_cost.writingSum += writing;
        g_cost.sumUs += us;
        if (us > g_cost.maxUs) g_cost.maxUs = us;
        if (now - g_cost.start >= kPullWindowS) {
            const double n = static_cast<double>(g_cost.frames);
            logf("MP-NPCWRITE-COST window_s=%.1f frames=%llu bound_mean=%.1f writing_mean=%.1f tick_us_mean=%.1f tick_us_max=%.1f blends=%llu blend_max_cm=%.1f "
                 "extrap_frames=%u extrap_ends=%u silence_kept=%u",
                 now - g_cost.start, static_cast<unsigned long long>(g_cost.frames), g_cost.boundSum / n,
                 g_cost.writingSum / n, g_cost.sumUs / n, g_cost.maxUs, static_cast<unsigned long long>(g_cost.blends),
                 g_cost.blendMaxCm, c_extrapFrames.load(), c_extrapEnds.load(), c_silenceKept.load());
            g_cost = CostWindow{};
        }
    }

    if (now - g_lastPrune > 5.0) {
        g_lastPrune = now;
        for (auto it = g_streams.begin(); it != g_streams.end();) {
            if (g_bound.find(it->first) == g_bound.end() && now - it->second.lastSampleAt > kStreamForgetS) it = g_streams.erase(it);
            else ++it;
        }
    }
    npctrace::frame_end();
}

// ---- WO-127: read-only signals for the leash recorder (leash.cpp) --------------
bool physics_status(void* e, PhysicsStatus* out) {
    *out = PhysicsStatus{};
    void* phys = get_physics(e);
    if (!phys) return true;                       // no physical entity: present=0
    out->present = 1;
    // pe_status_awake (type 7, lag 0): GetStatus answers 1 while awake.
    alignas(16) uint8_t aw[0x40]{};
    const int kAwake = 7;
    std::memcpy(aw, &kAwake, 4);
    void* fn = vslot(phys, kPhysGetStatus);
    int r = 0;
    if (fn && call_int1(fn, phys, aw, &r)) { out->awakeKnown = 1; out->awake = r != 0 ? 1 : 0; }
    if (is_a(phys, g_vftLiving)) {
        out->living = 1;
        // pe_player_dynamics (type 4) via GetParams: bActive at +92 -- whether the
        // character is simulated at all (off = it only follows its requested
        // velocity). pe_status_awake says nothing for a living entity (the engine's
        // base IsAwake answers 0 and CLivingEntity does not override it -- a walking
        // NPC 5 m away read 0, observed), so this is the living "awake".
        alignas(16) uint8_t pd[0x100]{};
        const int kPlayerDynamics = 4;
        std::memcpy(pd, &kPlayerDynamics, 4);
        void* gp = vslot(phys, kPhysGetParams);
        int gr = 0;
        if (gp && call_int1(gp, phys, pd, &gr) && gr != 0) {
            int act = -1; std::memcpy(&act, pd + 92, 4);
            if (act == 0 || act == 1) { out->activeKnown = 1; out->active = static_cast<uint8_t>(act); }
        }
        alignas(16) uint8_t st[0x100]{};
        std::memcpy(st, &kPeStatusLiving, 4);
        int lr = 0;
        if (fn && call_int1(fn, phys, st, &lr) && lr != 0) {
            int f = 0; std::memcpy(&f, st + 4, 4);
            out->flying = f == 1 ? 1 : 0;
            float v[3]{}; std::memcpy(v, st + 24, 12);   // pe_status_living.vel
            if (std::isfinite(v[0]) && std::isfinite(v[1]) && std::isfinite(v[2])) {
                out->speed = std::sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
                out->speedKnown = 1;
            }
        }
    }
    return true;
}

// WO-210 E.6 (main thread): does this writer drive the body -- a copy of the host's NPC (or a partner's figure) on this machine
bool is_bound_eid(uint32_t eid) {
    if (!eid) return false;
    for (const auto& kv : g_bound) if (kv.second.eid == eid) return true;
    return false;
}

bool render_lag_s(uint32_t eid, double* s) {
    if (!eid || !s) return false;
    for (const auto& kv : g_bound) {
        if (kv.second.eid != eid) continue;
        const double lag = kv.second.delay + kv.second.lateApplied;
        if (!(lag >= 0.0) || lag > 2.0) return false;   // also NaN
        *s = lag;
        return true;
    }
    return false;
}

int bound_bodies(BoundBody* out, int max) {
    // WO-190 0.1 (main thread): the bodies this writer drives -- the trace's copies and figures
    int n = 0;
    const double now = now_s();
    for (const auto& [key, p] : g_bound) {
        if (n >= max) break;
        BoundBody& b = out[n++];
        b.eid = p.eid;
        b.speedMps = p.speedMps;
        auto st = g_streams.find(key);
        b.streamAgeS = st != g_streams.end() && st->second.lastAcceptedAt > 0 ? now - st->second.lastAcceptedAt : -1.0;
        b.held = p.holdUntil > now;
        b.haveHost = false;
        if (st != g_streams.end() && st->second.n > 0) {
            const RingSample& r = st->second.ring[st->second.n - 1];
            b.hostPos[0] = r.x; b.hostPos[1] = r.y; b.hostPos[2] = r.z;
            b.haveHost = true;
        }
    }
    return n;
}

bool stream_info(const char* name, double* ageS, bool* bound) {
    *ageS = -1; *bound = false;
    if (!name || !*name) return false;
    const std::string key = lower(name);
    *bound = g_bound.find(key) != g_bound.end();
    auto it = g_streams.find(key);
    if (it != g_streams.end() && it->second.lastAcceptedAt > 0) *ageS = now_s() - it->second.lastAcceptedAt;
    return true;
}

double playout_delay_s(uint32_t eid) {
    const auto it = g_playoutByEid.find(eid);
    return it == g_playoutByEid.end() ? -1.0 : it->second;
}

bool hit_check(const char* name, HitCheck* out) {
    *out = HitCheck{};
    if (!name || !*name) return false;
    const std::string key = lower(name);
    auto st = g_streams.find(key);
    const bool haveSample = st != g_streams.end() && st->second.lastAcceptedAt > 0 && st->second.n > 0;
    if (haveSample) { out->ageS = now_s() - st->second.lastAcceptedAt; out->flags = st->second.flags; }
    auto b = g_bound.find(key);
    if (b == g_bound.end()) {
        // WO-147: a copy a blow ragdolled a moment ago (dropped for not-living, Lua stands it up and
        // binds it again) is still the host's copy for the gate.
        auto rd = g_ragdolled.find(key);
        if (rd == g_ragdolled.end() || now_s() - rd->second.at > kRagdollGraceS) return true;
        void* e = engine::entity_by_id(rd->second.eid);
        if (!e) return true;
        out->bound = true;
        out->eid = rd->second.eid;
        float rp[3]{};
        if (haveSample && read_pos(e, rp)) {
            const RingSample& r = st->second.ring[st->second.n - 1];
            const float dx = rp[0] - r.x, dy = rp[1] - r.y;
            out->distM = std::sqrt(dx * dx + dy * dy);
        }
        return true;
    }
    out->bound = true;
    out->eid = b->second.eid;
    float pos[3]{};
    if (haveSample && b->second.ent && read_pos(b->second.ent, pos)) {
        const RingSample& r = st->second.ring[st->second.n - 1];
        const float dx = pos[0] - r.x, dy = pos[1] - r.y;
        out->distM = std::sqrt(dx * dx + dy * dy);
    }
    return true;
}

} // namespace kcdmp::npcdrive
