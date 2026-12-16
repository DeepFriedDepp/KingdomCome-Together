// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-233 Phase 2 item 3 (docs/WO-233-findings.md): a story conversation the host's world plays and the joiner leads -- the leader's
// answer is the one the host's game takes. The host's game is told the leader's row; it moves its own cursor there and confirms, the
// way its own keys would (the conversation's input queue, the game's own Push), so the game logs "Topic index 'N' activated/selected",
// moves the highlight and answers exactly as for a click. While the leader decides, the host's own confirm is not taken (the
// interaction's "input accepted" byte is held at 0 on the engine's thread; the host's cursor still moves: his mark).
//
// Reached: C_DialogInstance::Update (DialogModule; a detour, its own first bytes checked, hook_prologues.h kDlgUpdate) -- the engine's own
// thread, before the instance's own update; found as the one function that calls C_DialogInteraction::HandleInput (the function that
// logs "Topic index '%d' selected.") with the interaction read from the instance and the queue from the interaction (the offsets are read
// from that call's own code). The queue's Push is found through the game's own action callbacks (seven of them tail-jump to it with
// their code); none of them is hooked. Nothing here reads what a player presses: the queue is only ever written.
#pragma once
#include <cstddef>
#include <cstdint>

namespace kcdmp::wo233dlg {

// the agent's words (wo228 op 252 sub kSubW233Dlg): [cmd][arg i32]
constexpr uint8_t kCmdStatus = 0, kCmdLedOn = 1, kCmdLedOff = 2, kCmdPick = 3, kCmdSkip = 4, kCmdHostMay = 5, kCmdHostNot = 6,
                  kCmdWatch = 7;   // [arg] 1 = read the player's conversation each Update for the status (a probe), 0 = only while led

void install();   // dllmain (off the main thread): resolve, check, detour; fails closed with the reason in the status
int control(uint8_t cmd, int32_t arg, char* out, int n);
int status(char* out, int n);

} // namespace kcdmp::wo233dlg
