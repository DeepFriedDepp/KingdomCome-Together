// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-203B area "cam": engine-free checks of the conversation camera's rules (wo203_cam_rules.h). Called from wo203_tests.cpp.
#include <cmath>
#include <cstdio>

#include "wo203_cam_rules.h"

using namespace kcdmp::wo203cam;

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)

bool near(float a, float b, float e = 1e-3f) { return std::fabs(a - b) <= e; }
bool same(const Pose& a, const Pose& b, float m = 1e-3f, float deg = 0.05f) {
    return dist(a.p, b.p) <= m && qangle_deg(a.q, b.q) <= deg && near(a.fov, b.fov, 1e-3f);
}
Pose pose(float x, float y, float z, float yawDeg, float fov = 1.0f) {
    Pose p;
    p.p[0] = x; p.p[1] = y; p.p[2] = z;
    p.q = qyaw(yawDeg * 0.0174533f);
    p.fov = fov;
    return p;
}
// An engine Matrix34 (row-major) of a pose: the rotation's columns, the position in column 3.
void m34(const Pose& p, float m[12]) {
    const float ax[3][3] = {{1, 0, 0}, {0, 1, 0}, {0, 0, 1}};
    float c[3][3];
    for (int i = 0; i < 3; ++i) qrot(p.q, ax[i], c[i]);
    for (int r = 0; r < 3; ++r) {
        for (int k = 0; k < 3; ++k) m[r * 4 + k] = c[k][r];
        m[r * 4 + 3] = p.p[r];
    }
}
} // namespace

int wo203_cam_tests(int* passed) {
    // the matrix round trip: the engine's camera matrix -> the pose it holds
    {
        Pose p = pose(10, 20, 30, 37);
        p.q = qnorm(qmul(p.q, Quat{std::sin(0.2f), 0, 0, std::cos(0.2f)}));   // pitched down a little too
        float m[12];
        m34(p, m);
        const Pose back = pose_from_camera(m, 1.0f);
        WCHECK(same(back, p), "a camera matrix gives back its own position and rotation");
        const Pose flipped = pose(0, 0, 0, 179.0f);
        m34(flipped, m);
        WCHECK(qangle_deg(pose_from_camera(m, 1).q, flipped.q) < 0.05f, "the trace-negative branch (yaw near 180) round-trips");
        const Pose ent = pose(1, 2, 3, 90);
        m34(ent, m);
        WCHECK(near(yaw_from_m34(m), 1.5708f), "an entity facing +90 degrees reads yaw +90 degrees");
    }
    // relative / world: anchor^-1 * camera, then anchor * relative
    {
        const float a[3] = {100, 200, 50};
        const Pose cam = pose(101, 203, 51.7f, 200, 0.9f);
        const Pose rel = relative(cam, a, 0.7f);
        WCHECK(same(world(rel, a, 0.7f), cam), "world(relative(cam)) is the camera");
        const float b[3] = {-5, 7, 3};
        const Pose moved = world(rel, b, 0.7f);
        WCHECK(near(moved.p[0] - b[0], cam.p[0] - a[0]) && near(moved.p[1] - b[1], cam.p[1] - a[1]) && near(moved.p[2] - b[2], cam.p[2] - a[2]),
               "the same shot of an anchor standing elsewhere keeps its offset to the anchor");
        WCHECK(qangle_deg(moved.q, cam.q) < 0.05f, "and its rotation (same anchor yaw)");
        const Pose turned = world(rel, a, 0.7f + 1.5708f);
        WCHECK(near(qangle_deg(turned.q, cam.q), 90.0f, 0.05f), "an anchor turned 90 degrees turns the shot 90 degrees with it");
        WCHECK(near(dist(turned.p, a), dist(cam.p, a)), "at the same distance from the anchor");
    }
    // the cut rule: 0.6 m or 25 degrees
    {
        WCHECK(!is_jump(pose(0, 0, 0, 0), pose(0.59f, 0, 0, 0)), "0.59 m is a move");
        WCHECK(is_jump(pose(0, 0, 0, 0), pose(0.61f, 0, 0, 0)), "0.61 m is a cut");
        WCHECK(!is_jump(pose(0, 0, 0, 0), pose(0, 0, 0, 24.5f)), "24.5 degrees is a move");
        WCHECK(is_jump(pose(0, 0, 0, 0), pose(0, 0, 0, 25.5f)), "25.5 degrees is a cut");
    }
    // the play-out
    {
        Sample s[4];
        s[0] = {1000, pose(0, 0, 0, 0, 1.10f), false};
        s[1] = {1100, pose(0.2f, 0, 0, 10, 0.70f), false};
        s[2] = {1200, pose(5, 0, 0, 90, 0.9f), true};          // a cut
        s[3] = {1300, pose(5.1f, 0, 0, 92, 0.9f), false};
        Pose o;
        WCHECK(play(s, 0, 1000, &o) == Play::None, "no samples: nothing");
        WCHECK(play(s, 4, 900, &o) == Play::Hold && same(o, s[0].pose), "before the first sample: the first pose");
        WCHECK(play(s, 4, 1050, &o) == Play::Interp && near(o.p[0], 0.1f) && near(o.fov, 0.90f) && near(qangle_deg(o.q, s[0].pose.q), 5.0f, 0.01f),
               "half way: linear position, slerped rotation, linear FOV");
        WCHECK(play(s, 4, 1150, &o) == Play::Snap && same(o, s[1].pose), "across the cut: the shot before holds until the cut's time");
        WCHECK(play(s, 4, 1200, &o) == Play::Interp && same(o, s[2].pose), "at the cut's time: the new shot, at once");
        Sample j[2] = {{0, pose(0, 0, 0, 0), false}, {100, pose(0, 0, 0, 40), false}};   // a 40 degree jump with no cut flag
        WCHECK(play(j, 2, 50, &o) == Play::Snap && same(o, j[0].pose), "a jump with no flag is a cut too");
        WCHECK(play(s, 4, 1350, &o) == Play::Extrap && near(o.p[0], 5.15f) && near(qangle_deg(o.q, s[3].pose.q), 1.0f, 0.02f),
               "50 ms past the newest: extrapolated along the last move");
        Pose a, b;
        WCHECK(play(s, 4, 1300 + kExtrapMs, &a) == Play::Extrap && play(s, 4, 1300 + kExtrapMs + 500, &b) == Play::Hold && same(a, b),
               "past 150 ms: holds where the extrapolation stopped (never drifts, never jumps back)");
        Sample c[2] = {{0, pose(0, 0, 0, 0), false}, {100, pose(3, 0, 0, 0), true}};
        WCHECK(play(c, 2, 180, &o) == Play::Hold && same(o, c[1].pose), "never extrapolated past a cut");
        Sample one[1] = {{0, pose(1, 2, 3, 4), false}};
        WCHECK(play(one, 1, 500, &o) == Play::Hold && same(o, one[0].pose), "one sample: held");
    }
    // WO-228 Phase 4: framed on the copy only while it stands where the starter's anchor stood
    {
        WCHECK(frame_on_copy(true, 0.05f, 1.0f) && kCopyTrustMetres <= 0.15f && kCopyTrustDeg <= 3.0f, "a copy in place: framed on it; never trusted past the bar's tolerance");
        WCHECK(!frame_on_copy(true, 1367.44f, 0.0f), "the prison's copy 1,367 m away: the starter's frame");
        WCHECK(!frame_on_copy(true, 0.05f, 25.0f), "a copy in place but turned 25 degrees: the starter's frame");
        WCHECK(!frame_on_copy(true, 0.7f, 1.0f), "0.7 m off (the talk measured before): the starter's frame");
        WCHECK(!frame_on_copy(false, 0.12f, 1.0f) && frame_on_copy(true, 0.12f, 1.0f), "0.12 m: no flip either way (hysteresis)");
        WCHECK(!frame_on_copy(false, 0.05f, 2.5f) && frame_on_copy(true, 0.05f, 2.5f), "2.5 degrees: no flip either way (hysteresis)");
        WCHECK(frame_on_copy(false, 0.05f, 1.0f), "well inside again: back on the copy");
        WCHECK(!frame_on_copy(true, std::nanf(""), 0.0f), "no number: the starter's frame");
        // a cut is shown when it has arrived, and held until the play-out's clock passes it
        Sample c2[3] = {{0, pose(0, 0, 0, 0), false}, {100, pose(0.05f, 0, 0, 0), false}, {200, pose(5, 0, 0, 90), true}};
        int64_t cf = 0;
        WCHECK(play_time(150, c2, 3, &cf) == 50 && cf == 0, "no cut arrived yet: the usual 100 ms behind");
        WCHECK(play_time(210, c2, 3, &cf) == 200 && cf == 200, "the cut has arrived: shown at once (its time), not at 300");
        Pose o2;
        WCHECK(play(c2, 3, play_time(210, c2, 3, &cf), &o2) != Play::None && same(o2, c2[2].pose), "the new shot is on screen 10 ms after it arrived");
        WCHECK(play_time(260, c2, 3, &cf) == 200, "held at the cut until the play-out's clock passes it (no step back to the old shot)");
        WCHECK(play_time(350, c2, 3, &cf) == 250, "then the usual play-out again");
        Sample j2[2] = {{0, pose(0, 0, 0, 0), false}, {100, pose(0, 0, 0, 40), false}};
        int64_t cf2 = 0;
        WCHECK(play_time(110, j2, 2, &cf2) == 100, "a jump with no flag is a cut too");
        WCHECK(play_time(110, nullptr, 0, &cf2) == 10, "no samples: the usual play-out time");
        WCHECK(near(yaw_diff_deg(3.1f, -3.1f), 4.74f, 0.05f) && near(yaw_diff_deg(0.0f, 1.5707963f), 90.0f, 0.01f), "the turn wraps at 180 degrees");
    }
    // B.2 constants
    WCHECK(kDelayMs == 100 && kExtrapMs == 150 && kSilenceMs == 3000, "the WO's 100 ms, 150 ms and 3 s");
    // B.6: the starter's own first-person camera
    {
        const float feet[3] = {10, 10, 5};
        const float eye[3] = {10.1f, 10.05f, 6.7f}, ots[3] = {10.6f, 10.4f, 6.6f}, low[3] = {10.0f, 10.0f, 5.5f};
        WCHECK(in_player_head(eye, feet), "the camera in the player's head is his own view");
        WCHECK(!in_player_head(ots, feet), "an over-the-shoulder shot is not");
        WCHECK(!in_player_head(low, feet), "a camera at his knees is not");
    }
    // WO-228 Phase 4 (mp_w228_cam_hide): the bystanders' list
    {
        WCHECK(kEntInvisibleBit == 0x00040000u, "the entity's invisible state is bit 18 of its bit word");
        WCHECK(hide_name_ok("extraGuards_trosky_soldiers_guards_2") && hide_name_ok("ttkc_man_13") && hide_name_ok("a-b.c"), "an NPC's own name");
        WCHECK(!hide_name_ok("kcd2mp_0") && !hide_name_ok("DialogTwin_ttkc_drozd") && !hide_name_ok("") && !hide_name_ok(nullptr), "never a player's figure, a twin, nothing");
        WCHECK(!hide_name_ok("a\"b") && !hide_name_ok("a b") && !hide_name_ok("a;b") && !hide_name_ok("a]]b") && !hide_name_ok("a\\b"), "plain characters only: the name goes into a script call");
        char longName[80];
        std::memset(longName, 'a', sizeof longName); longName[kHideNameMax] = 0;
        WCHECK(hide_name_ok(longName), "63 characters: the longest");
        longName[kHideNameMax] = 'a'; longName[kHideNameMax + 1] = 0;
        WCHECK(!hide_name_ok(longName), "64: refused");
        const char* inv[] = {"extraGuards_trosky_soldiers_guards_2", "ttkc_drozd", "kcd2mp_1", "bad name", "extraGuards_trosky_soldiers_guards_4"};
        const char* tw[] = {"DialogTwin_Dude", "DialogTwin_ttkc_drozd"};
        char out[200];
        WCHECK(bystanders(inv, 5, tw, 2, out, sizeof out) == 3 && std::strcmp(out, "extraGuards_trosky_soldiers_guards_2;kcd2mp_1;extraGuards_trosky_soldiers_guards_4") == 0,
               "the invisible bystanders, a partner's figure among them -- not the speaker behind his twin, not a name with other characters");
        WCHECK(bystanders(inv, 5, nullptr, 0, out, sizeof out) == 4, "no twin in the game: the invisible man is a bystander like the rest");
        WCHECK(figure_name_ok("kcd2mp_0") && figure_name_ok("kcd2mp_17") && figure_name_ok("kcd2mp_255"), "a partner's figure");
        WCHECK(!figure_name_ok("kcd2mp_") && !figure_name_ok("kcd2mp_1234") && !figure_name_ok("kcd2mp_1a") && !figure_name_ok("kcd2mp_1;x") && !figure_name_ok("ttkc_1") &&
               !figure_name_ok(nullptr), "nothing else that begins like one");
        WCHECK(bystanders(nullptr, 0, tw, 2, out, sizeof out) == 0 && out[0] == 0, "nobody: the empty list");
        {   // WO-228 mark 3: the listener's own head
            const uint8_t good[kHeadPrologueLen] = {0x48, 0x89, 0x5C, 0x24, 0x18, 0x55, 0x56, 0x57, 0x48, 0x83, 0xEC, 0x30, 0x48, 0x8B, 0xD9, 0x41, 0x0F, 0xB6, 0xF8,
                                                    0x48, 0x8D, 0x0D, 0xC6, 0xDA, 0xC4, 0x00, 0x0F, 0xB6, 0xEA};
            uint8_t other[kHeadPrologueLen];
            std::memcpy(other, good, sizeof other);
            other[22] = 0x11; other[23] = 0x22;   // another build's displacement: the same method
            WCHECK(head_prologue_ok(good) && head_prologue_ok(other), "the first-person method as this build begins it, whatever the displacement");
            other[5] = 0x53;
            WCHECK(!head_prologue_ok(other) && !head_prologue_ok(nullptr), "another function at the slot: nothing is called");
            std::memcpy(other, good, sizeof other);
            other[28] = 0xE9;
            WCHECK(!head_prologue_ok(other), "the bytes after the displacement count too");
            WCHECK(kHeadSlot * 8 == 0xD18, "slot 419 is vtable + 0xD18");
            WCHECK(head_decide(true, true, false, true, true, 0) == HeadAct::Show, "listening, first-person body: shown");
            WCHECK(head_decide(true, true, true, true, false, 0) == HeadAct::None, "listening, already shown: nothing");
            WCHECK(head_decide(true, true, true, true, true, 0) == HeadAct::Show, "the game put first person back mid-listen: shown again");
            WCHECK(head_decide(false, true, false, true, true, 0) == HeadAct::None, "the switch off: the body is never touched");
            WCHECK(head_decide(true, false, false, true, true, 0) == HeadAct::None, "not listening, nothing of ours: nothing");
            WCHECK(head_decide(true, false, true, true, false, 10) == HeadAct::Back, "the listen is over: first person again");
            WCHECK(head_decide(false, false, true, true, false, 10) == HeadAct::Back, "the switch turned off mid-listen: still put back");
            WCHECK(head_decide(true, false, true, true, true, 10) == HeadAct::Done, "first person again: done");
            WCHECK(head_decide(true, false, true, false, false, 10) == HeadAct::Done, "a scene of the game's own has the camera: the game's to set");
            WCHECK(head_decide(true, false, true, true, false, kHeadBackMs + 1) == HeadAct::GiveUp, "the game keeps the head shown: left so, no endless calls");
        }
        char tiny[40];
        WCHECK(bystanders(inv, 5, tw, 2, tiny, sizeof tiny) == 1 && std::strcmp(tiny, "extraGuards_trosky_soldiers_guards_2") == 0, "a full buffer ends the list at a whole name");
        const char* many[40];
        for (int i = 0; i < 40; ++i) many[i] = "n";
        char big[400];
        WCHECK(bystanders(many, 40, nullptr, 0, big, sizeof big) == kHideMax, "24 names at most");
    }
    // WO-228 Phase 4 (mp_w228_cam_pose): where the starter's dialogue shows its speakers
    {
        const char* tw[] = {"DialogTwin_Dude", "DialogTwin_ttkc_drozd", "ttkc_drozd", "DialogTwin_bad name", "DialogTwin_kcd2mp_1"};
        const float pose[5][4] = {{2248.91f, 2025.03f, 105.90f, 2.069f}, {2240.34f, 2020.37f, 105.06f, -1.073f}, {1, 2, 3, 0}, {1, 2, 3, 0}, {1, 2, 3, 0}};
        char out[200];
        WCHECK(twin_poses(tw, pose, 5, out, sizeof out) == 2 &&
               std::strcmp(out, "Dude,2248.91,2025.03,105.90,2.069;ttkc_drozd,2240.34,2020.37,105.06,-1.073") == 0,
               "the twins' places and headings under the speakers' own names -- no body that is no twin, no name with other characters, no player's figure");
        const float nan = std::nanf("");
        const float bad[2][4] = {{nan, 1, 2, 0}, {1, 2, 3, 0.5f}};
        WCHECK(twin_poses(tw, bad, 2, out, sizeof out) == 1 && std::strcmp(out, "ttkc_drozd,1.00,2.00,3.00,0.500") == 0, "a twin whose place could not be read is left out");
        WCHECK(twin_poses(nullptr, nullptr, 0, out, sizeof out) == 0 && out[0] == 0, "no twin: the empty list");
        char tiny[30];
        WCHECK(twin_poses(tw, pose, 2, tiny, sizeof tiny) == 0 && tiny[0] == 0, "a row that does not fit is not cut");
        const char* six[] = {"DialogTwin_a", "DialogTwin_b", "DialogTwin_c", "DialogTwin_d", "DialogTwin_e", "DialogTwin_f"};
        const float p6[6][4] = {};
        char big[400];
        WCHECK(twin_poses(six, p6, 6, big, sizeof big) == kPoseMax, "four speakers at most");
        // WO-233 Phase 4 D: the whole body's fragment as a sixth field, only when it is a plain name
        const char* fr[5] = {"ADLG_Listen", "", "x", "y", "z"};
        WCHECK(twin_poses(tw, pose, 5, out, sizeof out, fr) == 2 &&
               std::strcmp(out, "Dude,2248.91,2025.03,105.90,2.069,ADLG_Listen;ttkc_drozd,2240.34,2020.37,105.06,-1.073") == 0,
               "the twin's fragment rides as a sixth field; a twin with none read keeps five");
        const char* odd[5] = {"ADLG_\"x", nullptr, "", "", ""};
        WCHECK(twin_poses(tw, pose, 2, out, sizeof out, odd) == 2 &&
               std::strcmp(out, "Dude,2248.91,2025.03,105.90,2.069;ttkc_drozd,2240.34,2020.37,105.06,-1.073") == 0,
               "a fragment name with other characters is left out (the row goes into a script call)");
        WCHECK(frag_ok("ADLG_PliersClamp_Twist") && !frag_ok("") && !frag_ok(nullptr) && !frag_ok("a b") &&
               !frag_ok("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEFGHIJKLMNOPQRSTUV") && frag_ok("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEFGHIJKLMNOPQRSTU"),
               "a fragment name: 1..47 letters, digits and underscores");
    }
    *passed = g_pass;
    return g_fail;
}
