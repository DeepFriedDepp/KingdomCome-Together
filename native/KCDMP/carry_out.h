// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-225 Phase 2 (mp_w225_carry_out; docs/WO-225-findings.md, AGENTS.md rule 4): a copy carries out the host's order to sit or lie
// down at a seat or bed -- its brain awake only for that order, every one of its own decisions blocked -- and is frozen again when the
// order is done.
//
// The order. When the host's NPC sits, lies or sleeps at a smart object, the host's activity line names that object (WO-141's
// activity: the stance and the object's level GUID). WO-141 already puts the copy's NPC state on that object the game's own way (the
// loaded-state change, which works on a suspended body); what a suspended copy never does is play the seat's own loop (its brain
// halted) -- the T-pose the testers saw, or (PR11 40/11) a copy left standing. So the copy is woken for exactly that order:
//   1. a hidden local body on this machine holding the same object (WO-216 hid it; its NPC state still reserves the seat) gives it up
//      first (its Stance element reset the game's own way: wh_ai_NPCStateResetElement);
//   2. its own decisions are blocked at their source before it wakes: the soul's script contexts the game itself has for that
//      (perception, hearing, information, hit and pickpocket reactions; crime, assault and report; combat entry; its barks), and every
//      NPC-state request its own brain makes (its scheduler, its quest jobs, anything under its "(NPC)" requester) is refused at the
//      request's entry (wo143's gate, the WO-221 B way);
//   3. its brain is resumed (wh_ai_ResumeNPC, WO-216 B's own console path), exempt from B's census as "ordered";
//   4. once its own NPC state holds that object and a seat or bed loop of its own plays (1 s), it is frozen again (wh_ai_PauseNPC) and
//      its contexts are put back. If the loop does not hold under the frozen brain (its full body empty or standing), the same order
//      is given again -- woken, sat down, frozen -- at most 3 times; then it is left frozen and the writer places it (held awake, the
//      bench saw its brain walk it off);
//   5. the host's NPC stands up (another activity, none): that is an order too -- woken the same way until its own NPC state has left
//      the object, then frozen.
// WO-216's census counts these copies apart (ordered_running); a copy found awake whose order has ended is a named failure
// (W225-LEAK). Sitting and sleeping only (a workstation is a later work order).
#include <cstddef>
#include <cstdint>

namespace kcdmp::carryout {

void tick(double now);                                     // main thread, every frame (wo225's registered tick)
bool ordered(uint32_t eid);                                // main thread: this copy is awake (or being woken) for an order
bool ordered_name(const char* name);                       // main thread
bool work_walk(uint32_t eid);                              // main thread: on its way into a work order (WO-226 Phase 2: the drift rule waits)
// Any thread (the engine's NPC-state requests come on its AI workers): is this request a woken copy's own decision? True = the caller
// refuses it the engine's own way and it is counted (blocked decisions, by kind).
bool refuses_request(uint64_t npcWuid, const char* requester);
bool any_woken();                                         // any thread: one atomic read
bool woken_wuid(uint64_t npcWuid);                        // any thread: this NPC is a copy awake for an order (WO-226, field fix 5)
uint64_t slow_wuid();                                     // any thread: a held copy the game has been suspending for 3 s and more (0: none) -- the gates' log only
bool any_recent();                                        // any thread: one atomic read
bool recent_wuid(uint64_t npcWuid);                       // any thread: this copy was frozen in the last two seconds (WO-228: counters only)
int status(char* out, int n);
// WO-226 Phase 2, research (mp_w226_probe <mode> <npc>, main thread): one copy woken, ordered and read by hand -- the rule's own tick
// leaves a copy the probe holds alone. Modes: 1 wake (its own decisions blocked, as the rule wakes it), 2 freeze, 3 the seat order as
// 0.65.6 gives it, 4 the work order by the load's fast-forward with tools, 5 the work order by the game's own request with tools,
// 6 the same without tools, 7 read (its own NPC state in the game's words, its full body, the host's activity), 8 the stand-up order.
int probe(int mode, const char* name, char* out, int n);
// The bench's stress only (KCDMP_TEST_W228_AISTRESS=<slots>,<frames>,1; main thread): a copy woken and frozen as an order does it.
bool stress_wake(uint32_t eid, const char* name, double now);
void stress_freeze(uint32_t eid, double now);

} // namespace kcdmp::carryout
