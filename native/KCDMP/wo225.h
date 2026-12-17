// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-225 (docs/WO-225-findings.md): a contributor's fixes (pull request #11, items labelled "PR11 <n>" in the code), copies that
// sit and sleep where the host's NPCs do, and the local duel -- the native half's switch word and status.
//
// Every item taken from the pull request keeps its own switch. The contributor's switches were environment variables read once;
// here they are bits of one word the agent sends (a console switch each, mp_w225_status lists them), so a player can turn one off in
// a running game and the bench's twin (KCDMP_TEST_W225_OFF=<names>|all) turns them off for one game.
//
// Pipe ops in the WO-163 family, registered through wo203.h (numbers 230..239 are WO-225's):
//   230 Config [bits:4][role:1] -> [effective bits:4]
//   231 Status [page:1] -> text (0 = the switches, k = the k-th area's own line)
#include <cstddef>
#include <cstdint>

namespace kcdmp::wo225 {

constexpr uint8_t kOpConfig = 230, kOpStatus = 231;

// the native word's bits (the agent's W225Switch.NativeNames, in order)
constexpr uint32_t kBitFidget = 1u << 0;       // PR11 10a: a copy's work fidget is its work, not a missing posture
constexpr uint32_t kBitReinstall = 1u << 1;    // PR11 10b: "ours plays it" only while ours holds the full body
constexpr uint32_t kBitTpose = 1u << 2;        // PR11 11: a copy whose skeleton plays nothing (the T-pose) is repaired
constexpr uint32_t kBitLearnEmpty = 1u << 3;   // PR11 12: a fragment of ours seen playing nothing is never installed again
constexpr uint32_t kBitTransCut = 1u << 4;     // PR11 13: a walk transition held too long on a dragged copy is cut
constexpr uint32_t kBitCombatFeet = 1u << 5;   // PR11 16: a fighting copy's feet get its rendered speed and angle
constexpr uint32_t kBitWalkFeet = 1u << 6;     // PR11 17: an ordinary walking copy's feet get its rendered speed and angle
constexpr uint32_t kBitSwingGuard = 1u << 7;   // PR11 23: an NPC a partner's figure swings at raises its guard
constexpr uint32_t kBitBlockPct = 1u << 8;     // PR11 19: an NPC fighting a partner's figure may block his blow
constexpr uint32_t kBitBlockAnim = 1u << 9;    // PR11 21: that block plays the engine's own block animation
constexpr uint32_t kBitSeatKeep = 1u << 10;    // PR11 22: a copy its engine seated keeps its own seat loop
constexpr uint32_t kBitSpace = 1u << 11;       // PR11 26: a written copy is kept off the local player
constexpr uint32_t kBitHoldDrift = 1u << 12;   // PR11 28: a swing hold ends when the host's NPC has moved on
constexpr uint32_t kBitBlockFirst = 1u << 13;  // PR11 27: the host NPC's block goes on its copy over the copy's own attack
constexpr uint32_t kBitTorso = 1u << 14;       // PR11 29: a stuck arms overlay (TorsoDetail) is stopped
constexpr uint32_t kBitSeatEngine = 1u << 15;  // PR11 40: a seat / bed loop goes as ours only on a copy its own engine seated
constexpr uint32_t kBitTransBind = 1u << 16;   // PR11 43: a walk transition of ours in the bind pose is cut at once
constexpr uint32_t kBitBasePrio = 1u << 17;    // PR11 45: the owner's base for an empty body goes in at priority 2
constexpr uint32_t kBitLateStop = 1u << 18;    // PR11 (unnumbered): an action of ours let go unfinished is followed until it ends
constexpr uint32_t kBitSlide = 1u << 19;       // PR11 (unnumbered): a dragged copy with a gesture on its full body is reseated
constexpr uint32_t kBitQueueCap = 1u << 20;    // PR11 (unnumbered): the owner's queue cap counts its own actions only
constexpr uint32_t kBitAnimPhase = 1u << 21;   // PR11 (unnumbered): a copy's animations wait its own render lag, not a fixed delay
constexpr uint32_t kBitVictimCa = 1u << 22;    // PR11 (unnumbered): a partner's blow on an NPC not in a fight gets it a combat actor
constexpr uint32_t kBitDuel = 1u << 23;        // Phase 3, PR11 30-37 and 39: the local duel (the host's world setting)
constexpr uint32_t kBitCarryOut = 1u << 24;    // Phase 2: a copy carries out the host's sit / lie order, its own decisions blocked
constexpr uint32_t kBitsAll = (1u << 25) - 1;
// WO-233 (w233_seat_host; WO-228's word is full, so it rides here): a copy whose host NPC's own newest sample is at its seat is given the
// seat order although the copy itself stands far off it (carry_out.cpp stream_away_m) -- the agent sets it from mp_w233_seat_host
constexpr uint32_t kBitW233SeatHost = 1u << 25;
// WO-233 (w233_talk_tail): a copy whose conversation here ended keeps its own schedule refused for talkhold::kTailS more (talk_hold.cpp):
// WO-170 leaves a copy running until its dialogue's scene ends, and Klara's own schedule moved her copy 36 m in that time (bench p2-kj4)
constexpr uint32_t kBitW233TalkTail = 1u << 26;
// WO-233 (w233_scene_once): the cutscene hold's re-check never plays a scene that has played (wo194.cpp recheck; wo194_rules.h
// recheck_replays) -- the siege's gate-open scene played twice on the joiner and the game crashed (bench p5-s1, p5-s2)
constexpr uint32_t kBitW233SceneOnce = 1u << 27;
constexpr uint32_t kBitsDefault = (kBitsAll & ~kBitDuel) | kBitW233SeatHost | kBitW233TalkTail | kBitW233SceneOnce;

uint8_t role();            // 0 none, 1 the host, 2 a joiner in the host's world
bool on(uint32_t bit);     // the agent's word, less the bench twin's
uint32_t twin_off_bits(const char* names);
using StatusFn = int (*)(char* out, int n);
bool add_status(const char* area, StatusFn fn);   // static-init time

} // namespace kcdmp::wo225
