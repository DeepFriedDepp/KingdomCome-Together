// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-118: the native per-frame puppet write -- the jitter fix.
//
// WO-116 s14 measured the reported jitter as the RATE and MOMENT of the Lua
// write (a 50 ms Lua timer leaves three of four rendered frames unwritten, and
// a write early in the frame is undone on alternate frames). The same write
// made every frame from this DLL's frame hook (C_ModulesManager::Update,
// main thread, after the engine's per-NPC movement, before the animation sync
// and render) held the body exactly. This module is that write, fed by the
// real network stream:
//
//   agent -> pipe 0x10  every inbound NPC sample (name, x/y/z, yaw, flags,
//                       seq, the sender's ms stamp, the agent's arrival QPC)
//   agent -> pipe 0x11  bind / unbind one puppet (Lua decides: policy stays
//                       in Lua, WO-118's rule) -- verified here before any
//                       write: entity id resolves, name matches, WUID matches
//                       the one Lua logs on MP-PAUSE, not parented, the body
//                       is a CryPhysics living entity
//   agent -> pipe 0x12  hold one puppet for N ms (a swing one-shot owns it)
//   agent -> pipe 0x13  config: mp_npc_native_write, mp_npc_senderclock
//   frame hook          per bound, living, unheld puppet: interpolation-behind
//                       at (now - delay) on the SENDER clock (WO-77 + WO-110
//                       R6, Z on the segment -- R14), then
//                         1. IPhysicalEntity::SetParams(pe_params_pos,
//                            bRecalcBounds = 1|32): the living body moves and
//                            KEEPS its ground collider (WO-105 s4.4)
//                         2. IEntity::SetPosRotScale(pos, rot, scale, 0): the
//                            entity moves; the physics proxy's follow-up
//                            position change is then zero-length, so it cannot
//                            release the ground either
//                       and, before the write, how far the ENGINE moved the
//                       body since our last write (MP-NPCPULL, the honest
//                       fight metric -- WO-118 Phase 4)
//
// Every engine address is re-found by anchor at install (RTTI + structural
// byte checks; docs/WO-118-findings.md s0). Any anchor that does not verify
// leaves the whole writer disarmed, logged loudly, and Lua keeps writing as
// today (it only stops for a puppet this module has ACKNOWLEDGED).
//
// Threads: the on_* entry points run on the pipe thread and only parse and
// queue; bind_main() and tick() run on the game's main thread.

#include <cstddef>
#include <cstdint>

namespace kcdmp::npcdrive {

// Result byte 2 of a bind/hold reply and the reason of an unsolicited drop.
// Mirrored by number in dotnet/KcdMp.Client (NativeNpcReason). Append-only.
enum Reason : uint8_t {
    kOk           = 0,
    kDisarmed     = 1,    // an anchor did not verify at install, or a fault disarmed the writer
    kToggleOff    = 2,    // mp_npc_native_write off
    kNoEntity     = 3,    // the entity id resolves to nothing
    kNameMismatch = 4,    // the entity at that id has a different name
    kWuidMismatch = 5,    // native WUID != the one Lua resolved for the name
    kNotLiving    = 6,    // no physics, or not a CryPhysics living entity
    kParented     = 7,    // attached to a parent (a rider, a carried body): local != world
    kBadRequest   = 8,    // malformed frame
    kEntityGone   = 9,    // the bound entity vanished or was re-created (a load)
    kSilence      = 10,   // no sample for the name for kSilenceS
    kFault        = 11,   // an engine call faulted; the writer disarmed itself
    kUnbound      = 12,   // unbound by Lua (reported only in logs)
    kTableFull    = 13,   // more bound puppets than kMaxBound
    kPipeClosed   = 14,   // the agent went away
};
const char* reason_name(uint8_t r);

// Resolve every anchor and register the per-frame tick. Main thread, once,
// after engine::resolve() is possible. Logs one WO118-NATIVE line either way.
void install();
bool armed();

// ---- pipe thread: parse + queue, no engine access ----------------------------
// 0x10: [count:1]{[src:1][nameLen:1][name][x:4f][y:4f][z:4f][rot:4f][flags:1]
//                  [seq:2][senderMs:4][arrivalQpc:8]}*count
uint8_t on_samples(const uint8_t* body, size_t len);
// 0x12: [ms:2][nameLen:1][name]
uint8_t on_hold(const uint8_t* body, size_t len);
// 0x13: [nativeOn:1][senderClockOn:1]
uint8_t on_config(const uint8_t* body, size_t len);
// The agent disconnected: every binding is dropped (no stream will follow).
void on_pipe_closed();
// WO-138 (joiner): the host announced a pause and its link is alive -- every
// bound copy stays where the stream left it: no silence drop while on. Turning
// it off restarts every stream's silence clock, so the 4 s rule counts from the
// resume, not from the last sample before the pause. Any thread.
void set_hold_all(bool on);
// WO-187 B2 (mp_chase_follow): swings of a running copy that were not held, and holds that ended when the copy's NPC broke into a run.
uint32_t chase_follows();
uint32_t chase_hold_ends();
bool hold_all();
// WO-166 C4 (mp_snap_fix): a swing hold that chains into the next never holds a copy longer than kHoldChainCapS in one stretch; after
// a capped stretch the writer catches up (the blend) for kHoldCooldownS before the next hold takes the body.
void set_snap_fix(bool on);
bool snap_fix();
// WO-201 B10 (mp_walk_from_host, joiner): a moving copy keeps walking on the host's last speed and heading through a gap under 2 s
// (never held, then slid), is never dropped for silence while it moves, and its gait is the host's own speed.
void set_walk_from_host(bool on);
bool walk_from_host();
// WO-141: an activity owns this body's position (a bed, a seat, a kneeler, a cart
// slot, an aligned unstance): the writer neither writes nor drives its gait while
// set, and blends back from wherever the activity leaves the body when cleared.
// Main thread.
void set_activity_hold(uint32_t eid, bool on);
bool activity_held(uint32_t eid);
// WO-226 Phase 2 (main thread): a working copy an activity holds stands off its host NPC's place (a tool order's waking cut its
// transition short: the smith heated 2.4 m from the fire, and the hold's own drift rule waits for 4 m). For `seconds` the activity's
// claim on this body yields to the writer, which takes it to the stream's place its own way (a blend from where it stands) -- every
// other claim (a fall, a mount, a swing, a seat) holds as ever. The hold is the activity's again when the time is up.
void work_place(uint32_t eid, double seconds);

// ---- 0x11 bind, main thread (the pipe marshals it) ---------------------------
// [on:1][eid:4][wuid:8][ax:4f][ay:4f][az:4f][delayMs:2][nameLen:1][name]
struct BindRequest {
    bool     on = false;
    uint32_t eid = 0;
    uint64_t wuid = 0;          // 0 = Lua could not read one
    float    anchor[3]{};       // the pause spot (MP-NPCPULL's anchor)
    uint16_t delayMs = 120;     // interpolation delay (1.2 x emit period)
    char     name[64]{};
};
bool parse_bind(const uint8_t* body, size_t len, BindRequest* out);
uint8_t bind_main(const BindRequest& req);

// ---- status (pipe thread, atomics) -------------------------------------------
struct Status {
    uint8_t  armed = 0;
    uint8_t  nativeOn = 0;
    uint16_t bound = 0;          // bound puppets
    uint16_t writing = 0;        // written in the last frame
    uint32_t framesWritten = 0;  // frames with at least one write, since install
    uint32_t writes = 0;         // total entity writes, since install
    uint32_t drops = 0;          // unsolicited drops, since install
    uint32_t samples = 0;        // samples accepted, since install
};
Status status();

// Unsolicited "the DLL stopped writing this puppet on its own" (reason, name).
using DropFn = void (*)(uint8_t reason, const char* name);
void set_drop_callback(DropFn fn);

// Per-frame work (posted as a repeating main-thread task by install()).
void tick();

// ---- shared helpers for npc_trace.cpp (main thread) --------------------------
double now_s();                                    // QPC seconds
bool   write_entity_tm(void* e, const float pos[3], const float q[4]);   // WO-217 F: IEntity::SetPosRotScale (its scale kept), guarded
bool   entity_pos(void* e, float out[3]);          // world translation, SEH-guarded
float  entity_yaw(void* e);                        // WO-155: the body's yaw (atan2 of the world matrix's x axis); forward = (-sin, cos)
void*  entity_by_name(const char* name);           // one full walk; null when absent
bool   living_flying(void* e, int* flying);        // pe_status_living.bFlying, when readable

// WO-127 (leash recorder), main thread, read-only.
struct PhysicsStatus {
    uint8_t present = 0;      // the entity has a physical entity
    uint8_t awakeKnown = 0, awake = 0;   // pe_status_awake answered, and its answer
    uint8_t living = 0;       // a CryPhysics living entity
    uint8_t activeKnown = 0, active = 0;   // living: pe_player_dynamics.bActive (simulated), when readable
    uint8_t flying = 0;       // pe_status_living.bFlying
    uint8_t speedKnown = 0;
    float   speed = 0;        // |pe_status_living.vel|, m/s
};
bool physics_status(void* e, PhysicsStatus* out);
// The native stream for an authored name (joiner: the host's NPC samples):
// seconds since the last accepted sample (-1 none), and whether it drives a body.
bool stream_info(const char* name, double* ageS, bool* bound);
// WO-190 0.1 (main thread): the bound bodies (entity id, rendered planar speed, seconds since the stream's newest sample, held for a swing).
// hostPos: the stream's newest accepted sample (where the host's NPC is), when haveHost (WO-233 w233_seat_host)
struct BoundBody { uint32_t eid = 0; float speedMps = 0; double streamAgeS = -1; bool held = false; bool haveHost = false; float hostPos[3]{}; };
int bound_bodies(BoundBody* out, int max);
// WO-210 E.6: this writer drives the body (a copy of the host's NPC, a partner's figure). Main thread.
bool is_bound_eid(uint32_t eid);
// After 0.63.9 (the animation's phase): how far behind the host this body's POSITION is rendered -- its interpolation delay plus the
// jitter allowance in use (seconds). The owner applies the host's animation state exactly this long after it arrived, so the action
// starts on the frame the body shows that moment. False = this writer does not drive the body. Main thread.
bool render_lag_s(uint32_t eid, double* s);

// WO-131 1b: is a hit on this name's local body a hit on the host's NPC? Main
// thread. bound = this DLL drives the body; ageS = seconds since the newest
// accepted sample (-1 none); distM = the body's current position to that
// newest sample, horizontal (-1 when there is no body or no sample); flags =
// the newest sample's stream flags (bit 0 dead).
struct HitCheck { bool bound = false; double ageS = -1; float distM = -1; uint8_t flags = 0; uint32_t eid = 0; };
bool hit_check(const char* name, HitCheck* out);

// WO-213 E.1: the play-out delay this copy's position is rendered at now (s), or -1 when it is not written by this writer -- the owner
// (wo208.cpp) applies the host's animation states the same delay after they arrive, so the actions start where the position is.
double playout_delay_s(uint32_t eid);

} // namespace kcdmp::npcdrive
