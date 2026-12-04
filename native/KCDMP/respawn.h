// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-113: death without Game Over, natively (WO-111's C1 + C2).
//
//   guard      a non-persistent, mod-owned death-protection buff (imm=1,upr=1)
//              on the player while a multiplayer session is live and
//              `mp_respawn` is on; C_Soul::SetSoulState then floors every
//              health loss at ImmortalHealthMin (1.0) before a death can be
//              decided (WO-111 s3.2)
//   detector   player health at the floor, debounced -> DOWNED
//   classifier knockdown (a fistfight loss: no grave, wake in place) or death
//              (grave + respawn at the nearest blackout wake-up spot)
//   executor   fade out, act, fade in -- one main-thread state machine
//   C2         the I_GameOver::Start guard (gameover_hook.h) asks policy()
//
// Off (toggle off, or no session) is vanilla, exactly: the buff is removed and
// the Game Over guard passes every call through unchanged.
//
// Main thread for everything except policy() (whatever thread starts a Game
// Over) and the setters (atomic).

#include <cstdint>

namespace kcdmp::respawn {

enum class Kind : uint8_t { Death = 0, Knockdown = 1, Execution = 2 };

// Outbound events, wired to pipe frames by pipe_server.cpp.
struct Events {
    void (*downed)(bool on, Kind kind) = nullptr;
    void (*respawned)(float x, float y, float z, Kind reason) = nullptr;
    void (*grave_add)(uint64_t id, float x, float y, float z) = nullptr;
    void (*grave_remove)(uint64_t id) = nullptr;
};
void set_events(const Events& e);

// After the RTTR walk, on the main thread: resolve anchors, install the Game
// Over guard, register the console command, log WO113-BUILD.
void install();

// Every frame (main thread). Rate-limits itself.
void tick();

// The agent says whether a multiplayer session is live (relay connected).
// The pipe dropping clears it.
void set_session(bool on, const char* why);
bool session_active();

// mp_respawn on/off. Default on.
void set_enabled(bool on, const char* why);
bool enabled();

// Is the guard (buff) currently applied to the player?
bool guard_applied();

// WO-121: a partner's friendly-fire hit just landed on the player (main
// thread). `unarmed`: it was a fist. A downing within kPvpRecentS of an
// unarmed PvP hit is a KNOCKDOWN even with no attacker attached (the PvP hit
// deliberately carries none -- naming one is what starts fights), unless the
// player is bleeding, poisoned or starving.
void note_pvp_hit(bool unarmed, uint8_t attackerGhost);

// WO-226 Phase 3, a duel between the two players (main thread, the pipe's dispatch). While one runs the player's floor is always
// a knockout where he stands -- never a death, a grave or a wake elsewhere -- and he wakes with the health and stamina he had at
// duel_start. duel_end: the knocked-out player's wake gives them back by itself (2); the other player gets them back here with the
// game's own bleeding cure and remove_injuries (3; -1 a write failed); 1 = ended, nothing given back; 0 = none ran.
bool duel_start(float* hp, float* st);
int duel_end(bool giveBack, float* hp, float* st);
bool duel_running();
bool duel_down();
void duel_counts(uint32_t* floors, uint32_t* gaveBack);

// WO-114 Phase 2: the other player's position and the leash's warning distance
// (the agent, about once a second; pipe 0x20). A death then wakes at the spot
// nearest that player within `radius`, at least 100 m from the death and not
// the last spot again (wake_pick.h); none: beside that player. valid=false, or
// no update for 10 s, or the pipe closing: today's rule. Any thread (locked).
void set_partner(bool valid, float x, float y, float z, float radius);

} // namespace kcdmp::respawn
