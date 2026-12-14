// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-165 -- the victim decides: a host's blow replayed through the engine's own hit processor on the victim's machine
// (research/WO-162/combat-RE.md Q1.7 "Level B"; docs/WO-165-findings.md "The instrument").
//
// One call, main thread, inside one frame: every pointer is looked up and checked here (the attacker's combat actor and model, its
// C_CombatRPG by class and by its back pointer, the victim's combat actor), the attacker's four attack fields are written (WO-163 P1:
// a copy playing a host row never sets them), the engine's own result constructor runs on our buffer, and
// C_CombatRPG::RPGProcessHit(result, hit-in, flags) is called under fault::guarded with the slot hook's replay window open
// (hits.h: never discarded, the engine-built record captured, the victim's damage measured). The four fields are put back.
//
// Any fault on the way switches the replay OFF for the session (logged; the agent says so on screen); it never runs again until the
// game restarts. Reached through the WO-163 op family (pipe 0x2B, wo163.h ops 5-7).
#pragma once
#include <cstddef>
#include <cstdint>

#include "motion.h"
#include "wo165_rules.h"

namespace kcdmp::wo165 {

constexpr uint8_t kFlagSkipFilter = 0x01;   // hit-in byte 0: the engine's repeat filter is skipped (our verdicts are deduped by id)
constexpr uint8_t kFlagKeepFields = 0x02;   // leave the written attack fields in place (a probe reading them afterwards)
constexpr uint8_t kFlagOwnFields = 0x04;    // write nothing: call with the attacker's own fields (a real NPC, P4a's control)
constexpr uint8_t kFlagCreateCa = 0x08;     // a dummy without a combat actor gets one (the avatars' own route); never for copies
// A victim holding block (State PreparingToParry 0x80 or ParryInPlace 0x100) is not replayed: the engine honours a block only against an
// attacker it sees Striking, which a copy never is (WO-165 P3, live) -- the host's verdict decides that blow instead.
constexpr uint8_t kFlagReferBlocking = 0x10;
// WO-173: after an engine-processed blow the collision handler's own reaction tail runs (wo173.h react: the victim's hit / block reaction
// is created by the engine's CreateHitAction and handed to its action director) -- what a real contact does after RPGProcessHit.
constexpr uint8_t kFlagReact = 0x20;
// WO-173: the attacker's "intended target" mark is set around the call (wo173.h mark_intended), as the collision handler does before it.
constexpr uint8_t kFlagIntended = 0x40;
// WO-176 (B2): with kFlagReferBlocking, refer a blocking victim only when the attacker's model does NOT read Striking (WO-166 C3's window):
// a striking copy lets the engine judge the player's own block (wo165_rules.h refer_blocking).
constexpr uint8_t kFlagReferUnlessStriking = 0x80;

struct Request {
    uint32_t attackerEid = 0;
    uint32_t victimEid = 0;      // 0 = the local player
    motion::AttackFields fields;
    uint8_t flags = 0;
    // WO-210 C.4: the attacker's combat State reads Striking for the processor's call alone (written plainly before it, the prior value
    // put back right after, in the same call -- no frame sees it): the engine judges the victim's block only against a striking attacker,
    // and a partner's figure inside its own hit reaction has no strike window when his blow arrives (the old way: the capped raw path)
    bool strikeForCall = false;
    // WO-226 Phase 3 (a duel between the two players): the engine opens no perfect-block window against a partner's figure (the figure
    // is never Striking between its blows, so the player's PerfectBlockState is never set by his own press). The duel's rule decides
    // by time (wo226_duel.cpp: his block went up inside the window before this blow); the engine is then told he blocks and reads his
    // PerfectBlockState set for the processor's call alone -- written plainly before it, the prior value put back right after.
    bool perfectForCall = false;
    // WO-232 (mp_w232_duel_reach): a duel blow -- the attacker's own engine saw it land on his screen; this screen's reach test runs a
    // link later against where the figure stands now, so its limit is the duel's (wo165.cpp)
    bool duelBlow = false;
    // Hit fix (after 0.63.9): an NPC victim that has no combat actor yet (a townsman who never fought) gets one the engine's own way
    // (C_Actor::GetOrCreateCombatActor, its own capability gates) for this blow -- the victim only, never the attacker. Without it the
    // replay refused every blow on such an NPC (no-victim-combat-actor), and since WO-210 C.4 / E.2 a refused blow is applied nowhere.
    bool createVictimCa = false;
    // PR11 19 (host): a partner's blow on an NPC that fights his figure -- the chance (0-100) the NPC defends it: the engine is told the
    // victim blocks (hit-in +3, its block zone the blow's zone) and computes the block itself, exactly as WO-178 tells it for the player
    uint8_t npcBlockPct = 0;
    // PR11 30 stage 2: the partner's own engine's verdict on this blow on an NPC his local duel drives (-1 none, 1 hit, 2 blocked)
    int8_t pr11Verdict = -1;
};

enum Reason : uint8_t {
    kOk = 0, kOff = 1, kNotArmed = 2, kNoAttacker = 3, kNoVictim = 4, kNoProcessor = 5, kFieldsUnnamed = 6, kFault = 7, kSameActor = 8,
    kNoPosition = 9, kVictimBlocking = 10,
    kOutOfReach = 11,   // WO-178: the striking copy is out of reach of the local player on this screen (mp_hit_reach): a miss, nothing applied
};
const char* reason_name(uint8_t r);

struct Result {
    uint8_t reason = kNotArmed;
    bool called = false, returned = false, seen = false;
    Outcome outcome = Outcome::None;
    uint32_t seq = 0;
    bool perfectCall = false;   // WO-226: perfectForCall was asked and the player faced the striker
    uint8_t flags[kFlagsBytes]{};
    uint8_t recBlock = 0, recSecond = 0, recPerfect = 0, recBroken = 0, recZoneMismatch = 0;
    bool clientHit = false;   // WO-210 C.1: the handler's own ClientHit queued on this result
    motion::AttackFields before, written;
    motion::ModelRead victimModel;   // the victim's block fields as they were when the call was made
    motion::ModelRead attackerModel; // WO-176 (B2): the attacker's State when the call was made (Striking = the engine judges a block)
    uint8_t react = 0;               // WO-173: wo173rules::React (0 = not run)
    int32_t reactKind = -1;          // WO-173: the reaction kind the engine's rule picked
};

// main thread
bool resolve();             // idempotent; false = not armed (why() says why)
bool armed();
bool off();                 // switched off by a fault this session
const char* why();
Result replay(const Request& rq);
// PR11 23 (host, main thread): a partner's figure starts a swing at this NPC -- it decides its block now and holds its guard up for the blow
void pr11_swing_guard(uint32_t npcEid, uint32_t attackerEid);

// the measured damage of a finished replay (the slot hook's watch): state 0 unknown seq, 1 pending, 2 measured, 3 merged into an earlier
struct Damage { uint8_t state = 0; float health = 0, stamina = 0; bool victimLive = false; };
Damage damage_of(uint32_t seq);

// C1 (host, main thread): the host's lock-on onto an NPC fighting a partner's avatar (wo165_rules.h lock_rule). Called from
// wo136::tick with the NPCs WO-136 knows in a fight with an avatar; paces itself (4 Hz). set_host_lock = mp_host_lock (pipe op 8).
//   WO165-LOCK npc=<name> pair=set|removed|forgotten why=<why> dist_m=<f> [skirmish=done|FAILED]
void lock_tick(const uint32_t* npcs, int n);
void set_host_lock(bool on);
bool host_lock();

int status_text(char* out, int n);

} // namespace kcdmp::wo165
