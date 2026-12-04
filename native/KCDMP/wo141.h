// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-141: activities -- the DLL's half (docs/WO-141-findings.md).
//
// Every body the game drives (an NPC, the player, our avatars) has an NPC-state
// context: XGenAI's C_NPCContext, embedded at +0x9C0 of the body's XGenAI object
// (the one XGenAI's own ResetCurrentStateElementCommand asks by entity id). Its
// CURRENT state (+0x90) holds one element per kind in fixed slots:
//   [0] Stance    C_StanceElement    +0x28 stance id, +0x30 the smart object's WUID, +0x38 cart slot
//   [3] Unstance  C_UnstanceElement  +0x28 unstance id, +0x30 the location object's WUID
//   [5] Minigame  C_MinigameElement  +0x28 type, +0x30 the object's WUID, +0x38 slot
//   ([1]/[2] the hands, [4] equipment; further elements follow)
// That is "this body uses this object" in the game's own terms (WO-116's R5).
//
// Apply = the game's own placement after a load: the context's LOADED state
// (+0x180, a C_NPCRequiredState) is cleared by its own Clear, given a
// StanceElementRequired / UnstanceElement built by the reflection layer
// (rttr::type::create, the classes' own shared_ptr constructors), and
// C_NPCContext::ExecuteStateChangeIntoLoadedState runs it: the body is put on
// the object in the stance, or into the unstance at its location, in one frame,
// by the NPC-state machine itself -- on a suspended (paused) body too.
// The In/Out fragments are not played (it is the load's fast-forward).
//
// Pipe: 0x27 [op][...] -> 0xA6 [ok][seq][op][reason][payload]  (main thread)
//   op 1 Config [capture:1][apply:1][periodMs:2]  -> [armed:1]
//        capture bit 0 the tracked NPCs (host), bit 1 the local player
//   op 2 Apply  [nameLen:1][name][activity:30]    -> [known:1]   the body takes the activity
//        (reconciled until changed; "none" stands it up and ends the yield)
//   op 3 Leave  [nameLen:1][name]                 -> [had:1]     = Apply none
//   op 4 Status []                                -> [text]
//   op 5 Read   [nameLen:1][name]                 -> [found:1][activity:30]
//   op 6 Forget []                                -> [n:2]       every desired activity dropped (no apply)
//   op 7 Resync []                                -> []          host: every activity again on the next tick
//   op 8 Show   [tenths:1][unstLen:1][unstance][objLen:1][object entity name] -> [ok:1]
//        the local player's captured activity is that unstance at that object for
//        tenths/10 s (a one-shot of his the NPC state never holds: the trough's
//        WashFace shown as housekeeper_faceWash); 0 tenths ends it
//   op 9 Sweep  [nameLen:1][name][holdS:2]       -> [found:1][refusals:1]   WO-164 T1: loaded := the body now; the
//        host's refused activity is not asked again for holdS (0 = the usual pace)
//   op 10 UnstanceName [id:2]                    -> [name]                  WO-164 D1
// 0xA7 Activity (unsolicited): [count:1]{[kind:1][nameLen:1][name][activity:30]}
//        kind 1 a tracked NPC, 2 the local player (name empty)
// The activity is wo141rules::Activity on the wire (objects as entity GUIDs).

#include <cstddef>
#include <cstdint>

namespace kcdmp::wo141 {

constexpr uint8_t kOpConfig = 1;
constexpr uint8_t kOpApply  = 2;
constexpr uint8_t kOpLeave  = 3;
constexpr uint8_t kOpStatus = 4;
constexpr uint8_t kOpRead   = 5;
constexpr uint8_t kOpForget = 6;
constexpr uint8_t kOpResync = 7;
constexpr uint8_t kOpShow   = 8;
constexpr uint8_t kOpSweep  = 9;          // WO-164 T1: [nameLen][name][holdS:2] -> [found:1][refusals:1]
constexpr uint8_t kOpUnstanceName = 10;   // WO-164 D1: [id:2] -> [name]

constexpr uint8_t kROk         = 0;
constexpr uint8_t kRBadRequest = 1;
constexpr uint8_t kRNotArmed   = 2;
constexpr uint8_t kRNotFound   = 3;
constexpr uint8_t kRFailed     = 4;

constexpr uint8_t kKindNpc    = 1;
constexpr uint8_t kKindPlayer = 2;

// WO-215 C (main thread): the NPC-state path's hold on a body's activity -- 0 none (no stance or unstance desired for it), 1 placing (desired,
// not in step yet), 2 in step, 3 refused (the planner gave up on it: WO-160's give-up window).
int activity_path(const char* name);
// WO-217 A.0 (main thread): the activity WO-141 holds for this body (stance, unstance, their objects), its object's guid (0: none)
bool activity_text(const char* name, char* out, size_t n, uint64_t* objGuid);
// WO-217 0.2 (main thread): the body's own NPC state sits or lies on an object now (a seat or a bed; never a workstation)
bool object_stance_now(uint32_t eid);
// WO-225 0 (main thread, the probe's instrument): the seat or bed object this body's own NPC state holds now (0: none), stance 1 sitting, 2 lying
uint64_t object_stance_obj(uint32_t eid, int* stance);
// WO-225 Phase 2 (main thread): the seat or bed the HOST's NPC of this copy uses now (WO-141's desired activity): stance 1 sit, 2 lie, and
// the object's level GUID. False: no activity known for it, or not a seat / bed.
bool desired_seat(const char* name, int* stance, uint64_t* objGuid);
// WO-225 Phase 2 (main thread): this copy's host activity is applied again on the next tick -- its pacing, refusals and give-up cleared (the
// game's planner refuses a seat to a suspended body; a copy woken for the order is asked again while its brain is up)
void reapply_now(const char* name);
// WO-225 Phase 2 (main thread): the order itself -- the host's activity for this copy (its seat or bed; stand = no activity) applied now the
// game's own way (the loaded state + C_NPCContext::ExecuteStateChangeIntoLoadedState). The neutral rule (WO-200 II.4: a copy's loaded
// state follows its body and asks the planner nothing) stands down while the copy carries out the order. Returns the execute's result
// (non-zero: the planner took it), 0 refused, -1 nothing known / not possible.
int order_apply(const char* name, bool stand);
// WO-225 Phase 2: orders asked again with empty hands (a bowl left in the copy's state from a frozen dinner), and how many the planner took
void order_hand_counts(uint32_t* tried, uint32_t* taken);
// WO-226 Phase 2 (main thread): the work order -- the host's activity for this copy with its work (the object use) and the tools the
// host's NPC holds, asked of a WOKEN copy. request = false: the load's fast-forward (order_apply's path, the tools added); true: the
// game's own NPC-state request (wo143::request_plain), which the planner works out over the copy's updates -- the way in is played.
// tools = false asks for the work without naming tools. text: what was asked and what came back. Returns the execute's result or the
// request's id; negative: not asked.
// handsOnly: the tools alone -- the copy's own activity as it is now, with the host NPC's tools (a work this game's planner has no way
// into is shown by the host's own animation; its tools are still the copy's to hold).
int order_work(const char* name, bool request, bool tools, char* text, size_t n, bool handsOnly = false);
// WO-226 Phase 2 (main thread, on demand -- never per frame: it asks the item manager): the tools of this copy's work order. 0 = the
// host's NPC holds none (or none is known), 1 = the copy owns one of each, 2 = one is not the copy's yet (the mod is asked for a
// temporary one now).
int work_tools(const char* name);
// WO-226 research (main thread; set, one order, cleared): up to two items by WUID that the next order's hands may name beside the body's
// own -- an item is used for the hand whose class it has. 0, 0 clears.
void set_hand_override(uint64_t a, uint64_t b);
// WO-226 Phase 2 (main thread; set, one order, cleared): the order's hands ask for the tool's class, as the game's own work nodes do.
void set_hand_by_class(bool on);
// research: the loaded-state mode for one order; returns the mode it replaced
int set_loaded_mode(int m);
// WO-226 field fix 4 (main thread, on demand): the copy sits on another place of the furniture its order named (its own guest link's):
// the loaded state takes the place it took, so the engine does not give the load up and stand it. 1 taken, 0 nothing to do, -1 unread.
int adopt_own_seat(const char* name, char* text, size_t n);
// WO-226 Phase 2 (main thread, on demand): the copy's own hands against its host NPC's: 1 the same tools (or both empty), 0 not,
// -1 the host's hands are not known here.
int work_hands_match(const char* name);
// WO-226 Phase 2 (main thread): the work the HOST's NPC of this copy does now -- an object use (unstance) with or without a seat. False:
// none. unstanceName: the game's own name of it; obj: the object it is done at (0: in place); stance: 0 standing, 1 sitting, 2 lying.
bool desired_work(const char* name, char* unstanceName, size_t n, uint64_t* obj, int* stance);
// WO-226 Phase 2 (main thread): the body's own NPC state as the game words it (stance, object use, "Hand items"), for the logs
bool own_state_text(uint32_t eid, char* out, size_t n);
// research: the state last asked of it (the context's search state), the same wording
bool loaded_state_text(uint32_t eid, char* out, size_t n);
// WO-226 Phase 2 (main thread): the object use this body's own NPC state holds now (its name; false: none) and the object it names
bool own_work(uint32_t eid, char* unstanceName, size_t n, uint64_t* obj);
// WO-226 Phase 2 (main thread; the session probe's row): what this body's own NPC state holds in its hands -- the first 8 characters of
// each item's class id, "-" for an empty hand. left, right: 9 bytes each.
void own_hands_short(uint32_t eid, char* left, char* right);
// WO-225 Phase 2 (main thread): the writer's hold on this copy for its activity (a seat or bed owns its place) let go (false) or taken
// again (true) -- WO-141's own bookkeeping kept: a copy far from the seat it is ordered to is brought to its host NPC first.
void order_hold(const char* name, bool on);
// WO-225 Phase 2 (main thread): this copy's seat or bed cannot be had here (the planner keeps refusing it, or the object is not loaded on
// this machine): the writer is not held off the copy for it until its host's activity changes -- it stands where its host NPC is, not
// wherever it was when the hold began
void order_unplaceable(const char* name, uint64_t objGuid);

// WO-216 C (the host): a body's activity as the wire's 30 bytes, and the item classes in its hands (16 bytes each; zero = empty), read
// from its NPC-state context now -- the line the host's NpcAnim body carries. Main thread. False when the body has no context.
bool host_activity_wire(uint32_t eid, uint8_t out[30]);
bool host_hands(uint32_t eid, uint8_t left[16], uint8_t right[16]);

// Anchors only (reads of the loaded images); off the main thread is fine.
void install();
bool armed();

// Main thread, every frame.
void tick();

// Main thread (the pipe marshals it).
uint8_t handle(const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen);
void on_pipe_closed();

using FrameFn = void (*)(const uint8_t* body, uint16_t len);
void set_frame_callback(FrameFn fn);

} // namespace kcdmp::wo141
