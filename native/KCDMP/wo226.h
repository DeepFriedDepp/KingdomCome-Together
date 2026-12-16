// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-226 (docs/WO-226-findings.md): the 0.65.6 field fixes, work at a prop, duels between the two players -- the native half's
// switch word and status.
//
// Every mechanism ships on, each a bit of one word the agent sends (a console switch each, mp_w226_status lists them); the bench's
// twin (KCDMP_TEST_W226_OFF=<names>|all) turns them off for one game.
//
// Pipe ops in the WO-163 family, registered through wo203.h (numbers 248..254 are WO-226's; 240..247 are wo208's duel ops):
//   248 Config [bits:4][role:1] -> [effective bits:4]
//   249 Status [page:1] -> text (0 = the switches, k = the k-th area's own line)
#include <cstddef>
#include <cstdint>

namespace kcdmp::wo226 {

constexpr uint8_t kOpConfig = 248, kOpStatus = 249;

// the native word's bits (the agent's W226Switch.NativeNames, in order)
constexpr uint32_t kBitSeatObject = 1u << 0;   // field fix 4: a copy on the object its host NPC's activity names is in its host's posture
constexpr uint32_t kBitOrderDress = 1u << 1;   // field fix 1: clothes at once (a new body read first, a late copy dressed again, a new joiner sent all)
constexpr uint32_t kBitSchedQuiet = 1u << 2;   // field fix 5: a woken copy's own scheduler is stopped before it asks (no engine error line)
constexpr uint32_t kBitFightOver = 1u << 3;    // field fix 2: a host NPC out of combat mode does not "fight" the joiner; its copy gets up with it
constexpr uint32_t kBitKill = 1u << 4;         // field fix 8: the joiner's killing blow
constexpr uint32_t kBitWork = 1u << 5;         // Phase 2: a copy works at the object its host NPC works at (the carry-out rule, extended)
constexpr uint32_t kBitPduel = 1u << 6;        // Phase 3: duels between the two players
constexpr uint32_t kBitCamp = 1u << 7;         // field fix 1: a seat or bed that does not exist in this game is never ordered (a camp the host's game spawned)
constexpr uint32_t kBitSeatWork = 1u << 8;     // Phase 2: a seated copy takes up (and puts down) the work its host NPC takes up on its seat: a doze, a meal
constexpr uint32_t kBitsAll = (1u << 9) - 1;
constexpr uint32_t kBitsDefault = kBitsAll;

uint8_t role();            // 0 none, 1 the host, 2 a joiner in the host's world
bool on(uint32_t bit);     // the agent's word, less the bench twin's
uint32_t twin_off_bits(const char* names);
using StatusFn = int (*)(char* out, int n);
bool add_status(const char* area, StatusFn fn);   // static-init time
// 251 is Phase 3's (wo226_duel.cpp): the duel's floor and give-back
// Phase 3 (any thread): is this combat actor the duel partner's figure? True only while a duel runs and the agent's lock (op 251 cmd 7,
// bit 3) named it in the last 3 s. The clinch gates (wo178.cpp) ask: the local player's own grab of that figure is the engine's.
bool duel_figure_ca(const void* ca);
// WO-233 (any thread): is eid the duel partner's figure? True while a duel runs and the agent's lock (op 251 cmd 7) named it in the last 4 s
// (the swing ledger asks: a swing at it is a duel blow, w233_duel_ledger).
bool duel_figure_eid(uint32_t eid);
// One clinch between the two players, the same roles on both screens: the HOST's game says when the two grab each other (its player the
// master); the joiner's game is told and starts the same clinch with the host's figure the master. After each a short pause, or two
// fighters at arm's length would do nothing but grab (their bodies are not pushed apart: each stands where his own player stands).
void note_local_clinch(bool in);      // WO-224's watch: the local player's own clinch began / ended
bool duel_clinch_paused();
void duel_tick();          // main thread, every frame: while a duel runs, when the local player's own block went up (the perfect block's rule)
constexpr uint8_t kOpProbe = 250;    // research: [op][mode][name...] -> text (carryout::probe)
bool ops_registered();     // false: another area owns one of these op numbers (the first p1a build: 240/241 were wo208's)

// field fix 5 (wo226_sched.cpp): the gate at the scheduler's own update. sched_install: dllmain, off the main thread (it patches).
// sched_learn: wo143's request gate, on the thread the request came on, before it refuses a woken copy's own schedule.
void sched_install();
void sched_learn(void* npcObj, uint64_t wuid);

// field fix 4's count (wo208's watchdog): a posture breach not raised because the copy's own NPC state holds its host's object
void note_seat_object(const char* name, const char* copyFam, const char* hostFam);

} // namespace kcdmp::wo226
