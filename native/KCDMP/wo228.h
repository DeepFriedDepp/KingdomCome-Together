// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-228 (docs/WO-228-findings.md): the fixes from the long 0.65.6 session -- the native half.
//
// A scene closes when it ends. A cutscene whose quest node has AutoFinish off stays "ended, waiting for the FinishCutscene signal" until
// its quest sends that signal (C_CutsceneHandler::Execute: the FinishCutscene input is taken only at handler state 4). On a joiner whose
// quest is a bystander the signal never comes: the scene is never finalized, its end fade stays, and every later scene queues behind it.
// This half reads that state (the cutscene player's active configuration, its handler and the handler's state) and, when the agent asks,
// pulses the handler's own FinishCutscene input -- the engine's own entry, the same C_Node::Execute an edge into it makes. Nothing is
// written to the engine's memory here.
//
// One pipe op in the WO-163 family, registered through wo203.h (main thread), with a sub-command byte:
//   252 [sub:1] ...
//     sub 1 Config [bits:4][role:1] -> [effective bits:4]            (role 0 none, 1 the host, 2 a joiner in the host's world)
//     sub 2 Status -> text
//     sub 3 Scene -> text "active=<0|1> name=<scene> hstate=<n> autoplay=<n> autofinish=<n> pstate=<n> play=<n> pos=<n> finish=<n>
//                          handler=<path|-> known=<n>"              (read only)
//     sub 4 Finish [len:1][name] -> [result:1][text]                 result 1 fired, 0 refused (not the active scene / not waiting /
//                          AutoFinish on / no handler path), 2 not armed, 5 refused on this machine (the host, or the switch off)
#include <cstddef>
#include <cstdint>

namespace kcdmp::wo228 {

constexpr uint8_t kOp = 252;
constexpr uint8_t kSubConfig = 1, kSubStatus = 2, kSubScene = 3, kSubFinish = 4;
constexpr uint8_t kSubEnqueued = 5;   // [len][name] -> "known=0|1 age_ms=<n>": this game's newest enqueue of a scene of that name
constexpr uint8_t kSubW231Talk = 6;   // [mode] 0 = the partner is not beside this player, 1 = he is (or there is none), 2 = run every waiting start now -> status text
constexpr uint8_t kSubW233Hosted = 9; // [mode][pathLen u16][path] WO-233 the joiner's held copy of a hosted story talk: 0 = drop it, 1 = run it (empty path = every one) -> status text
constexpr uint8_t kSubW233Dlg = 8;    // [cmd][arg i32] WO-233 the leader's answer (wo233_dlg.h kCmd*) -> status text
constexpr uint8_t kSubW233Reward = 10; // [mode][pathLen u16][path] WO-233 item 5: 0 = the host takes its refused reward paths (one a line), 1 = give one here
constexpr uint8_t kSubW233Ledger = 11; // [mode][pathLen u16][path][nameLen u8][name] WO-233 P4 B: 0 = read a choice's used flag, 1 = mark it, 2 = take the reads
constexpr uint8_t kSubW231Entry = 7;  // [kind][pathLen u16][path][portLen][port] (kind 0 = reset, nothing after it) -> status text

// the native word's bits (the agent's W228Switch.NativeNames, in order)
constexpr uint32_t kBitSceneClose = 1u << 0;   // Phase 1: a joiner's ended scene whose finish signal never came is finished the engine's own way
constexpr uint32_t kBitTalkOpen = 1u << 1;     // Phase 3: (host) a conversation's wrapper opens inside a joiner's replayed step
constexpr uint32_t kBitKeepHenry = 1u << 2;    // Phase 1: a joiner's own quest never switches this game's player (the other-character stretch is the host's)
constexpr uint32_t kBitBlowGuard = 1u << 3;   // a blow struck with an item that is no weapon wears no weapon (wo228_blow.h): the game's own way out, not its crash
constexpr uint32_t kBitCam = 1u << 4;         // Phase 4: a listener frames the shot on its copy of the anchor only while the copy stands where the starter's did
constexpr uint32_t kBitDance = 1u << 5;       // Phase 5 mark 2: the player's own dance (a quest behaviour's fragment on the player) is sent for his figure
constexpr uint32_t kBitAiWindow = 1u << 6;    // the mod's own freeze and wake commands never run while the game's AI update does (wo215.h ai_window_*)
constexpr uint32_t kBitHead = 1u << 7;        // Phase 5 mark 3: (listener) this player's own body keeps its head in the starter's shots (wo203_cam.cpp head_tick)
constexpr uint32_t kBitFreezeHold = 1u << 8;  // a frozen copy keeps its guards (decisions blocked, schedule skipped, requests refused) until its pause has been given (carry_out.cpp)
constexpr uint32_t kBitTreeQuiet = 1u << 9;   // none of a woken copy's behaviour-tree subbrains is updated in its running state: its trees are never resumed, so never torn down (wo226_sched.cpp)
constexpr uint32_t kBitTalkKeep = 1u << 10;  // a copy in a conversation here is the conversation's: not frozen again by the census, given no order, its order's guards taken off (wo216.cpp, carry_out.cpp)
constexpr uint32_t kBitsAll = (1u << 11) - 1;
// WO-233's host fast-forward watch rides in bit 11 (outside kBitsAll; the agent's W233Switch.NativeBits; its twin is KCDMP_TEST_W233_OFF)
constexpr uint32_t kBitW233HostFF = 1u << 11;   // the host's NPCs' end FastForward past 5 s: logged, never cancelled (wo201.cpp)
// WO-230's switches ride in this word's upper half (the agent sends them with WO-228's: one op, one word; its own twin is the agent's,
// KCDMP_TEST_W230_OFF). They are no part of kBitsAll: KCDMP_TEST_W228_OFF=all leaves them alone.
constexpr uint32_t kBitW230SceneBoth = 1u << 16;    // a scene a joiner's replayed step starts is started in the host's world (wo200.cpp gate)
constexpr uint32_t kBitW230StepThread = 1u << 17;   // a quest step that arrives inside the quest log's telling of an objective's change waits for it (wo200.cpp)
// WO-231's switches ride here too (bits 18-21; the agent's W231Switch.NativeBits; its twin is KCDMP_TEST_W231_OFF).
constexpr uint32_t kBitW231StoryTalk = 1u << 18;    // the talker's story conversation waits for the partner beside him (wo200.cpp gate, w231_tick)
constexpr uint32_t kBitW231EntryCounts = 1u << 19;  // a joiner's entry into a story place is sent and run in the host's world (wo200.cpp)
constexpr uint32_t kBitW231StepOnce = 1u << 20;     // the host's world takes no finished step back because of a replay (wo137 / wo200 replay)
constexpr uint32_t kBitW231DiceOwn = 1u << 21;      // a joiner's minigame start is not replayed into the host's world (wo200.cpp gate)
// WO-232's switches ride here too (bits 22-27; the agent's W232Switch.NativeBits; its twin is KCDMP_TEST_W232_OFF).
constexpr uint32_t kBitW232DuelFast = 1u << 22;     // a duel blow's claim leaves when it has landed, a costless blow is still judged, no merge (hits.cpp)
constexpr uint32_t kBitW232DuelReach = 1u << 23;    // the defender's reach test keeps a duel blow the attacker's engine saw land (wo165.cpp)
constexpr uint32_t kBitW232DuelWeapon = 1u << 24;   // the figure's weapon slot is read again by its engine before it judges a duel blow (wo226_duel.cpp)
constexpr uint32_t kBitW232DuelClinchGap = 1u << 25;   // a clinch the mod ends starts the duel's pause at once (wo224.cpp; the agent's w232_duel_clinch_idle)
constexpr uint32_t kBitW232DuelCue = 1u << 29;    // a duel's perfect block is the engine's own against the figure's planned swing (wo226_duel.cpp op 5, wo166 engine_pb)
constexpr uint32_t kBitW232NullTarget = 1u << 28;  // a fighter's target with no combat actor goes on as no target (w232nt.cpp, one byte of CombatModule)
constexpr uint32_t kBitW232DuelHalf = 1u << 26;    // the winner's clinch strike: the loser's half on the partner's figure here (wo197.cpp pair, victim only)
constexpr uint32_t kBitW232DiceNpc = 1u << 27;     // the host's dice order: a talking copy's table requests go through (talk_hold.cpp, op 233)
// WO-233's switch rides here too (bit 30; the agent's W233Switch.NativeBits; its twin is KCDMP_TEST_W233_OFF).
constexpr uint32_t kBitW233StoryHost = 1u << 30;   // a story conversation a joiner's step starts is played by the host's world; his copy never starts (wo200.cpp gate, w231_tick)
constexpr uint32_t kBitW233DuelLock = 1u << 12;    // the duel's lock watch reads the game's own combat state and says when the lock went and came back (wo226_duel.cpp op 7)
constexpr uint32_t kBitW233DuelEase = 1u << 13;    // a duel's end: the figure's own model read 3 s after it (wo226_duel.cpp op 7, bits 0)
constexpr uint32_t kBitW233DuelLedger = 1u << 14;  // the swing ledger calls a swing at the duel's figure a duel blow (the defender judges it), never "not hostile here"
constexpr uint32_t kBitW233StoryReward = 1u << 15;  // the led conversation's rewards the host's Henry is refused are given in the leader's game; codex stays with both (wo200.cpp)
constexpr uint32_t kBitW233ProfileFast = 1u << 31;  // the quest-layer op finds the profile manager by its known route first (wo189.cpp; bench p2-rh2: 0.5-0.9 s a call)
constexpr uint32_t kBitsDefault = kBitW233StoryHost | kBitW233StoryReward | kBitW233ProfileFast | kBitW233HostFF | kBitW233DuelLock | kBitW233DuelEase | kBitW233DuelLedger | kBitsAll | kBitW230SceneBoth | kBitW230StepThread | kBitW231StoryTalk | kBitW231EntryCounts | kBitW231StepOnce |
                                  kBitW231DiceOwn | kBitW232NullTarget | kBitW232DuelFast | kBitW232DuelReach | kBitW232DuelWeapon | kBitW232DuelClinchGap | kBitW232DuelHalf | kBitW232DiceNpc | kBitW232DuelCue;

uint8_t role();
bool on(uint32_t bit);     // the agent's word, less the bench twin's (KCDMP_TEST_W228_OFF=<names>|all)
uint32_t twin_off_bits(const char* names);
bool ops_registered();

void install();            // dllmain, after wo194::install (RTTI anchors; no patch; one first-chance handler for the blow guard's one instruction)
// wo194's EnqueueCutscene detour, on the thread the enqueue came on, before the engine's own function: which quest node holds this
// configuration (every kind of scene). Reads only.
void note_enqueue(void* spRef);

} // namespace kcdmp::wo228
