// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-215 (docs/WO-215-findings.md): the animation substrate -- the native half. The pure rules are wo215_rules.h.
//
// A  The movement request. The engine's own request -- the one a brain hands the movement-task manager (XGenAIModule), the one the shipped
//    console door wh_ai_RequestDebugMovement builds -- resolved here and made at the AI update's entry (WO-221: orders, a copy's own plan).
//
// Pipe ops in the WO-163 family (0x2B -> 0xAC), registered through wo203.h (numbers 150..159 are WO-215's; 152 and 153 are retired), main thread:
//   150 Config [bits:4] -> [effective bits:4]          wo215_rules.h kBit* (KCDMP_TEST_W215_OFF names a twin's bits off)
//   151 Status -> text
//   154 GhostLook [nameLen:1][name] -> [link:1] (WO-233 H16, the joiner's measuring step: why a copy's combat actor failed; one log line; rides
//        the "dormant" switch, the one the mod's Lua marks a ghost under)
#include <cstddef>
#include <cstdint>
#include <functional>
#include "wo215_rules.h"

namespace kcdmp::wo215 {

constexpr uint8_t kOpConfig = 150, kOpStatus = 151, kOpGhostLook = 154;

bool on(uint32_t bit);   // the agent's word, less the bench twin's
bool route_armed();      // A.0's request was found on this build (and has not faulted)

// WO-228 (mp_w228_ai_window): the AI update is a job on a worker thread; it runs inside a lock of ours (its entry hook is a detour
// now), and the main thread's own brain commands (wo216.cpp b_actions: wh_ai_PauseNPC / wh_ai_ResumeNPC / the state reset) take the
// same lock -- neither runs while the other does. Main thread:
uint32_t ai_updates();                  // any thread: the game's AI updates entered so far (0 when the entry is not ours)
bool ai_window_known();                 // the update's entry is ours and the switch is on
bool ai_window_enter(double waitMs);    // true: no update is running and none starts until ai_window_leave (waits at most waitMs)
void ai_window_leave();
int ai_window_status(char* out, int n);

// WO-221: work carried out at the AI update's next entry, on its own thread, before the update runs. false: there is no door on
// this build (the AI update's hook was refused) and nothing was queued.
bool ai_post(std::function<void()> fn);
// WO-221 D.2: one body of this world sent to a point by the engine's own movement request (gait: 0 walk .. 3 sprint), and that
// request cancelled the task's own way. Posted from the main thread, carried out at the AI update's next entry (its own thread).
// Returns the order's number.
uint32_t order_go(uint32_t eid, const float target[3], uint8_t gait);
void order_stop(uint32_t eid);
// WO-221 C (B1d): the body's own movement plan -- the request its brain had queued when it was paused, still in its movement task -- is
// cancelled the task's own way at the AI update's next entry (its own thread). Main thread; nothing when the task has no request.
void cancel_own_plan(uint32_t eid);
uint32_t plan_cancels();

// ---- D.1 (the host): the census -- a tracked NPC that is dormant (its full body empty for 2 s, and no brain running or no physics: an
// encounter pool's parked wanderer) is not streamed until it wakes. Cached per body (read at most twice a second). Main thread.
bool dormant_host(uint32_t eid, void* ent, const char* name, double now);
// ---- D.1 (the joiner): the copy's engine could not set up its combat actor (the game's "Combat actor init failed"): it is a ghost --
// unbound, parked, reported, never left standing; E reads the set. Main thread.
void note_ghost(uint32_t eid, const char* name);
bool ghost(uint32_t eid);
// WO-233 H16 (the joiner, main thread; op 154): why did the engine fail this copy's combat actor? Reads the validate's chain actor+0x2F0 ->
// +0x18 -> +0x18 raw (no engine call), logs WO215-GHOST-LOOK with the first null link, counts it. Returns the link (wo215_rules.h GhostLink).
uint8_t ghost_look_op(const char* name);

void tick();   // main thread, every frame: the status line
int status(char* out, int n);

} // namespace kcdmp::wo215
