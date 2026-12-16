// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-203B: the pure rules of the listener's conversation camera (wo203_cam.cpp), header-only so the native tests run them.
//
//   * A pose is the camera's world position, rotation (a unit quaternion, the engine's: x, y, z, w; the view looks along its +Y)
//     and vertical field of view (radians).
//   * The anchor is the conversation's main NPC as a position and a yaw (rotation about +Z only -- its pitch and roll are body
//     noise). relative() = anchor^-1 * camera on the starter; world() = anchor * relative on the listener, with the listener's own
//     copy of the anchor, so the shot frames the copy wherever it stands.
//   * A cut is the starter's cut flag, or a jump between two consecutive samples of more than 0.6 m or 25 degrees: never
//     interpolated across.
//   * play() is the play-out at one local time: between two samples linear position / slerp rotation / linear FOV; across a cut the
//     earlier shot holds until the later sample's time, then snaps; past the newest sample it extrapolates at most kExtrapMs, then
//     holds the last pose (never drifts).
#pragma once
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>

namespace kcdmp::wo203cam {

constexpr float kCutMetres = 0.6f;
constexpr float kCutDegrees = 25.0f;
constexpr int64_t kDelayMs = 100;      // B.2: the play-out runs this far behind the starter's clock
constexpr int64_t kExtrapMs = 150;     // B.2: at most this far past the newest sample
constexpr int64_t kSilenceMs = 3000;   // B.5: no sample for this long -> the player's own camera comes back
constexpr int64_t kFirstSampleMs = 10000;   // WO-207 A.6: before the first sample: a talk's first dialogue shot can come later than 3 s

struct Quat { float x = 0, y = 0, z = 0, w = 1; };

struct Pose {
    float p[3] = {0, 0, 0};
    Quat q{};
    float fov = 1.0f;
};

struct Sample {
    int64_t tMs = 0;   // the local clock (the agent maps the starter's host-clock time onto this machine's)
    Pose pose{};
    bool cut = false;
    float anchor[4] = {0, 0, 0, 0};   // the STARTER's anchor (x, y, z, yaw) when the sample was taken -- B.3's framing check
};

constexpr float kFrameOffsetMetres = 0.5f;   // B.3: the listener's copy of the anchor this far from the starter's -> logged

// WO-228 Phase 4 (mp_w228_cam): the shot is framed on the listener's own copy of the anchor only while that copy stands where the
// starter's anchor stood (place and facing); otherwise on the starter's anchor -- the starter's own camera, in the world. The bench
// before: the prison's copy 1,367 m away (a story NPC the joiner's own world keeps elsewhere), a copy still walking in (15 -> 5 m),
// the release's 47.6 m: each time the listener's camera stood in another place. Back on the copy only when it is well inside again.
// The bar's own tolerance (0.15 m, 3 degrees): a copy further off than that frames a shot the starter did not see. The measure before
// (p1v-p3-talks-h): the copy off p90 0.7 m and 76 degrees in an ordinary talk; framed on it, 24 % of samples within 3 degrees.
constexpr float kCopyTrustMetres = 0.15f, kCopyBackMetres = 0.10f;
constexpr float kCopyTrustDeg = 3.0f, kCopyBackDeg = 2.0f;

inline float yaw_diff_deg(float a, float b) {
    float d = std::fmod(std::fabs(a - b), 6.28318531f);
    if (d > 3.14159265f) d = 6.28318531f - d;
    return d * 57.2957795f;
}

inline bool frame_on_copy(bool wasOnCopy, float offMetres, float yawDeg) {
    if (!(offMetres == offMetres) || !(yawDeg == yawDeg)) return false;   // NaN: the starter's frame
    return wasOnCopy ? (offMetres <= kCopyTrustMetres && yawDeg <= kCopyTrustDeg) : (offMetres <= kCopyBackMetres && yawDeg <= kCopyBackDeg);
}

inline Quat qmul(const Quat& a, const Quat& b) {
    return {a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
            a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z};
}

inline Quat qconj(const Quat& q) { return {-q.x, -q.y, -q.z, q.w}; }

inline float qdot(const Quat& a, const Quat& b) { return a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w; }

inline Quat qnorm(const Quat& q) {
    const float n = std::sqrt(qdot(q, q));
    if (!(n > 1e-6f)) return Quat{};
    return {q.x / n, q.y / n, q.z / n, q.w / n};
}

inline void qrot(const Quat& q, const float v[3], float out[3]) {
    const Quat r = qmul(qmul(q, Quat{v[0], v[1], v[2], 0}), qconj(q));
    out[0] = r.x; out[1] = r.y; out[2] = r.z;
}

inline Quat qyaw(float yaw) { return {0, 0, std::sin(yaw * 0.5f), std::cos(yaw * 0.5f)}; }

// The angle between two rotations, degrees (0..180).
inline float qangle_deg(const Quat& a, const Quat& b) {
    float d = std::fabs(qdot(qnorm(a), qnorm(b)));
    if (d > 1.0f) d = 1.0f;
    return 2.0f * std::acos(d) * 57.29578f;
}

// t in [0,1] interpolates; t > 1 extrapolates along the same arc (the play-out's short extrapolation).
inline Quat qslerp(const Quat& a0, const Quat& b0, float t) {
    const Quat a = qnorm(a0);
    Quat b = qnorm(b0);
    float d = qdot(a, b);
    if (d < 0) { b = {-b.x, -b.y, -b.z, -b.w}; d = -d; }
    if (d > 0.9995f)
        return qnorm({a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t});
    const float th = std::acos(d), s = std::sin(th);
    const float wa = std::sin((1 - t) * th) / s, wb = std::sin(t * th) / s;
    return qnorm({a.x * wa + b.x * wb, a.y * wa + b.y * wb, a.z * wa + b.z * wb, a.w * wa + b.w * wb});
}

// The rotation of an engine Matrix34 (row-major 3x4: m[r*4+c]; translation in column 3).
inline Quat qfrom_m34(const float m[12]) {
    const float m00 = m[0], m01 = m[1], m02 = m[2], m10 = m[4], m11 = m[5], m12 = m[6], m20 = m[8], m21 = m[9], m22 = m[10];
    const float tr = m00 + m11 + m22;
    Quat q;
    if (tr > 0) {
        const float s = std::sqrt(tr + 1.0f) * 2;
        q = {(m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s};
    } else if (m00 > m11 && m00 > m22) {
        const float s = std::sqrt(1.0f + m00 - m11 - m22) * 2;
        q = {0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s};
    } else if (m11 > m22) {
        const float s = std::sqrt(1.0f + m11 - m00 - m22) * 2;
        q = {(m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s};
    } else {
        const float s = std::sqrt(1.0f + m22 - m00 - m11) * 2;
        q = {(m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s};
    }
    return qnorm(q);
}

// The yaw of an entity's world matrix: its forward (+Y column) projected on the ground.
inline float yaw_from_m34(const float m[12]) { return std::atan2(-m[1], m[5]); }

inline Pose pose_from_camera(const float m[12], float fov) {
    Pose p;
    p.p[0] = m[3]; p.p[1] = m[7]; p.p[2] = m[11];
    p.q = qfrom_m34(m);
    p.fov = fov;
    return p;
}

inline Pose relative(const Pose& cam, const float anchor[3], float yaw) {
    Pose r;
    const Quat inv = qyaw(-yaw);
    const float d[3] = {cam.p[0] - anchor[0], cam.p[1] - anchor[1], cam.p[2] - anchor[2]};
    qrot(inv, d, r.p);
    r.q = qnorm(qmul(inv, cam.q));
    r.fov = cam.fov;
    return r;
}

inline Pose world(const Pose& rel, const float anchor[3], float yaw) {
    Pose w;
    const Quat a = qyaw(yaw);
    float d[3];
    qrot(a, rel.p, d);
    w.p[0] = anchor[0] + d[0]; w.p[1] = anchor[1] + d[1]; w.p[2] = anchor[2] + d[2];
    w.q = qnorm(qmul(a, rel.q));
    w.fov = rel.fov;
    return w;
}

inline float dist(const float a[3], const float b[3]) {
    const float dx = a[0] - b[0], dy = a[1] - b[1], dz = a[2] - b[2];
    return std::sqrt(dx * dx + dy * dy + dz * dz);
}

inline bool is_jump(const Pose& a, const Pose& b) {
    return dist(a.p, b.p) > kCutMetres || qangle_deg(a.q, b.q) > kCutDegrees;
}

inline Pose lerp(const Pose& a, const Pose& b, float t) {
    Pose o;
    for (int i = 0; i < 3; ++i) o.p[i] = a.p[i] + (b.p[i] - a.p[i]) * t;
    o.q = qslerp(a.q, b.q, t);
    o.fov = a.fov + (b.fov - a.fov) * t;
    return o;
}

enum class Play : uint8_t { None = 0, Interp, Snap, Extrap, Hold };

inline const char* play_name(Play p) {
    switch (p) {
        case Play::Interp: return "interp";
        case Play::Snap: return "snap";
        case Play::Extrap: return "extrap";
        case Play::Hold: return "hold";
        default: return "none";
    }
}

// s[0..n) ascending by tMs. The pose at local time t (already the play-out time: now - kDelayMs).
inline Play play(const Sample* s, int n, int64_t t, Pose* out) {
    if (!s || n <= 0 || !out) return Play::None;
    if (t <= s[0].tMs) { *out = s[0].pose; return Play::Hold; }
    for (int i = 0; i + 1 < n; ++i) {
        const Sample& a = s[i];
        const Sample& b = s[i + 1];
        if (t >= b.tMs) continue;
        if (b.cut || is_jump(a.pose, b.pose) || b.tMs <= a.tMs) { *out = a.pose; return Play::Snap; }
        *out = lerp(a.pose, b.pose, float(t - a.tMs) / float(b.tMs - a.tMs));
        return Play::Interp;
    }
    const Sample& last = s[n - 1];
    const int64_t past = t - last.tMs;
    if (n >= 2 && past <= kExtrapMs) {
        const Sample& prev = s[n - 2];
        const int64_t span = last.tMs - prev.tMs;
        if (span > 0 && !last.cut && !is_jump(prev.pose, last.pose)) {
            *out = lerp(prev.pose, last.pose, 1.0f + float(past) / float(span));
            return Play::Extrap;
        }
    }
    if (n >= 2 && past > kExtrapMs) {
        // Hold where the extrapolation stopped, so the view does not jump back when it ends.
        const Sample& prev = s[n - 2];
        const int64_t span = last.tMs - prev.tMs;
        if (span > 0 && !last.cut && !is_jump(prev.pose, last.pose)) {
            *out = lerp(prev.pose, last.pose, 1.0f + float(kExtrapMs) / float(span));
            return Play::Hold;
        }
    }
    *out = last.pose;
    return Play::Hold;
}

// WO-228 Phase 4 (mp_w228_cam): the play-out time. A cut (flagged, or a jump) that has arrived is shown at once, not kDelayMs after
// its time: the play-out holds the cut's time until now - kDelayMs passes it (*cutFloor keeps the newest cut shown early).
inline int64_t play_time(int64_t now, const Sample* s, int n, int64_t* cutFloor) {
    const int64_t t = now - kDelayMs;
    if (!s || !cutFloor) return t;
    for (int i = 0; i < n; ++i) {
        const int64_t c = s[i].tMs;
        if (c <= t || c > now || c <= *cutFloor) continue;
        if (s[i].cut || (i > 0 && is_jump(s[i - 1].pose, s[i].pose))) *cutFloor = c;
    }
    return t < *cutFloor ? *cutFloor : t;
}

// WO-228 Phase 4 (mp_w228_cam_hide): the people the starter's dialogue took out of its picture. CEntity's bit word (+0x08) holds
// the entity's "invisible" state in bit 18 -- in the world, out of the picture. The game's dialogue sets it on the bystanders around
// a conversation and on the speakers' own bodies behind their twins ("DialogTwin_<name>"); measured with the probe, both games side
// by side: 133 of 133 words that differed between the starter's game and the listener's differed in this bit alone.
constexpr uint32_t kEntInvisibleBit = 1u << 18;
constexpr char kTwinPrefix[] = "DialogTwin_";
constexpr int kHideMax = 24;         // names in one list
constexpr int kHideNameMax = 63;     // a name's length

// A name that may go to the listener's game: an NPC's own name in plain characters (it is put into a script call there), never one
// of the mod's own figures of the players (those are the listener's partner and stay in his picture).
inline bool hide_name_ok(const char* s) {
    if (!s || !*s || std::strncmp(s, "kcd2mp_", 7) == 0 || std::strncmp(s, kTwinPrefix, sizeof kTwinPrefix - 1) == 0) return false;
    int n = 0;
    for (; s[n]; ++n) {
        const char c = s[n];
        const bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.';
        if (!ok || n >= kHideNameMax) return false;
    }
    return true;
}

// A partner's figure in this game: "kcd2mp_<n>", one to three digits. The starter's dialogue takes a partner's figure out of its
// picture like any bystander (measured: the invisible bit on kcd2mp_0 through a whole conversation); the list names it, and the
// partner's own game then stops drawing his own body (mp_w228_cam_self) -- before this it drew it into the shot, seen from
// outside, without its head.
inline bool figure_name_ok(const char* s) {
    if (!s || std::strncmp(s, "kcd2mp_", 7) != 0) return false;
    int n = 0;
    for (const char* p = s + 7; *p; ++p, ++n)
        if (*p < '0' || *p > '9') return false;
    return n >= 1 && n <= 3;
}

// The list "name;name": every invisible body that is no speaker (no twin of that name stands in the starter's game: a speaker's
// copy IS the speaker on the listener's screen). Returns the count; `out` is always terminated.
inline int bystanders(const char* const* invisible, int nInv, const char* const* twins, int nTw, char* out, int cap) {
    int n = 0, k = 0;
    if (cap > 0) out[0] = 0;
    for (int i = 0; i < nInv && n < kHideMax; ++i) {
        const char* s = invisible[i];
        if (!hide_name_ok(s) && !figure_name_ok(s)) continue;
        bool speaker = false;
        for (int j = 0; j < nTw && !speaker; ++j)
            speaker = twins[j] && std::strncmp(twins[j], kTwinPrefix, sizeof kTwinPrefix - 1) == 0 && std::strcmp(twins[j] + sizeof kTwinPrefix - 1, s) == 0;
        if (speaker) continue;
        const int len = int(std::strlen(s));
        if (k + len + 2 > cap) break;
        if (n) out[k++] = ';';
        std::memcpy(out + k, s, size_t(len));
        k += len;
        out[k] = 0;
        ++n;
    }
    return n;
}

// WO-228 Phase 4 (mp_w228_cam_pose): where the starter's dialogue shows its speakers. The game's dialogue shows each speaker as a
// twin of himself ("DialogTwin_<name>") which it may turn to the other speaker and move to the conversation's place, while the
// speaker's own body stays where it stood, out of the picture -- measured: a twin 187 degrees from its body's heading, and one
// 8.5 m from its body. A listener's game has no twin: it shows the body. The list "name,x,y,z,yaw;..." (the name without the twin's
// prefix; "Dude" is the starter's own player) lets the listener draw the body's picture where the twin stands.
constexpr int kPoseMax = 4;
// WO-233 Phase 4 D (mp_w233_twin_anim): what the twin's whole body plays -- the game's own fragment name, "ADLG_Listen" and the like --
// rides as a sixth field when it is read: letters, digits and the underscore, 1..47 of them, or nothing.
constexpr int kFragMax = 47;
inline bool frag_ok(const char* s) {
    if (!s || !*s) return false;
    int n = 0;
    for (; s[n]; ++n) {
        const char c = s[n];
        if (n >= kFragMax || !((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_')) return false;
    }
    return true;
}
inline int twin_poses(const char* const* twins, const float (*pose)[4], int nTw, char* out, int cap, const char* const* frags = nullptr) {
    int n = 0, k = 0;
    if (cap > 0) out[0] = 0;
    for (int i = 0; i < nTw && n < kPoseMax; ++i) {
        const char* t = twins[i];
        if (!t || std::strncmp(t, kTwinPrefix, sizeof kTwinPrefix - 1) != 0) continue;
        const char* s = t + sizeof kTwinPrefix - 1;
        if (!hide_name_ok(s)) continue;
        bool finite = true;
        for (int j = 0; j < 4; ++j) finite = finite && pose[i][j] == pose[i][j] && pose[i][j] > -1e7f && pose[i][j] < 1e7f;
        if (!finite) continue;
        char row[kHideNameMax + 64 + kFragMax + 2];
        const char* fr = frags && frag_ok(frags[i]) ? frags[i] : nullptr;
        const int len = std::snprintf(row, sizeof row, "%s%s,%.2f,%.2f,%.2f,%.3f%s%s", n ? ";" : "", s, double(pose[i][0]), double(pose[i][1]),
                                      double(pose[i][2]), double(pose[i][3]), fr ? "," : "", fr ? fr : "");
        if (len <= 0 || len >= int(sizeof row) || k + len + 1 > cap) break;
        std::memcpy(out + k, row, size_t(len));
        k += len;
        out[k] = 0;
        ++n;
    }
    return n;
}

// B.6: the starter's camera sits in its own player's head (the normal first-person view, not a dialogue shot): within this
// horizontal distance of the player's position and this band above his feet.
inline bool in_player_head(const float cam[3], const float feet[3]) {
    const float dx = cam[0] - feet[0], dy = cam[1] - feet[1], dz = cam[2] - feet[2];
    return std::sqrt(dx * dx + dy * dy) < 0.30f && dz > 1.2f && dz < 2.0f;
}

// ---- WO-228 Phase 5 mark 3 (mp_w228_head_keep): the listener's own body keeps its head in the starter's shots.
// The game hides the player's head through the body's "first-person view" state, set by one method of the human body (1.5.5:
// vtable slot 419; two bytes of the body hold what it was last told). The game's switch wh_pl_ShowHead is read only INSIDE that
// method, and nothing calls it in ordinary first-person play -- so the switch alone never showed the head. The listener's DLL calls
// the method itself: "not first person" while it listens, "first person" again when its own view is back.
constexpr size_t kHeadSlot = 419;                       // vtable + 0xD18
constexpr size_t kHeadFpOff = 0xBB0, kHeadArgOff = 0xBB1;   // what the method was last told: first person, and its second word
constexpr int64_t kHeadEveryMs = 100;                   // looked at ten times a second, not every frame
constexpr int64_t kHeadBackMs = 5000;                   // after the listen: tried for this long (the script puts the switch back in that time)
constexpr size_t kHeadPrologueLen = 29;

// The method as this build begins it: mov [rsp+18],rbx; push rbp; push rsi; push rdi; sub rsp,30; mov rbx,rcx; movzx edi,r8b;
// lea rcx,[rip+..]; movzx ebp,dl. Anything else at the slot = another build's layout: nothing is called.
inline bool head_prologue_ok(const uint8_t* p) {
    static const uint8_t a[] = {0x48, 0x89, 0x5C, 0x24, 0x18, 0x55, 0x56, 0x57, 0x48, 0x83, 0xEC, 0x30, 0x48, 0x8B, 0xD9, 0x41, 0x0F, 0xB6, 0xF8, 0x48, 0x8D, 0x0D};
    static const uint8_t b[] = {0x0F, 0xB6, 0xEA};
    if (!p) return false;
    return std::memcmp(p, a, sizeof a) == 0 && std::memcmp(p + sizeof a + 4, b, sizeof b) == 0;
}

enum class HeadAct : uint8_t {
    None,     // nothing to do
    Show,     // listening, the body is in its first-person state: call the method with "not first person"
    Back,     // the listen is over, the body is still as this DLL left it: call the method with "first person"
    Done,     // the listen is over and the body is in its first-person state again (ours or the game's own doing), or is the game's to set
    GiveUp    // the listen has been over for kHeadBackMs and the game keeps the head shown (the player's own switch): left so
};

// on: the switch. listening: this game's listener view is the active view. flipped: this DLL called "not first person" and has
// not seen first person since. ownViewBack: when the listen ended, the player's own view was the active one again (false: a scene
// of the game's own has the camera -- the game sets the body's state for its scene and at its end). fp: the body's byte now.
inline HeadAct head_decide(bool on, bool listening, bool flipped, bool ownViewBack, bool fp, int64_t sinceOverMs) {
    if (listening) return (on && fp) ? HeadAct::Show : HeadAct::None;
    if (!flipped) return HeadAct::None;
    if (!ownViewBack || fp) return HeadAct::Done;
    return sinceOverMs > kHeadBackMs ? HeadAct::GiveUp : HeadAct::Back;
}

} // namespace kcdmp::wo203cam
