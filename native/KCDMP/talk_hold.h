// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// A copy in a conversation is asked for nothing (WO-221 B, mp_talk_hold; docs/WO-221-findings.md).
//
// A joiner's copy is woken for a talk: its own brain runs for the conversation, the game's own dialogue makes its twins, plays
// its lines and opens its shop. Until 0.65.0 three things were held for that copy (the host's activity placement, WO-157; the
// stream's position, WO-166; the neutral rule, WO-216) and the rest of the mod went on asking: the owner re-installed the host
// NPC's fragments on it, its hand, gait and one-shot rows were applied, the seat rule released it "from its own seat" with the
// game's state reset, and the owner's queue drain stopped its never-started actions -- each of them a request to a body the
// game's dialogue is holding still for its twins.
//
// Here the copy's whole "schedule" (everything the mod shows of its host NPC's day) stands down for the conversation: one word,
// told by the agent with the talk's ask and taken back with its end, read by every lane that asks something of a copy. The word
// lapses by itself (kLapseS) unless the agent renews it, so a lost end never leaves a copy unheld for good.
//
// Pipe op (the WO-163 family, registered through wo203.h; numbers 190..199 are WO-221's):
//   194 Talk [on:1][name len:1][name] -> [code:1]   (1 held, 2 released, 3 not held, 4 off)
#include <cstddef>
#include <cstdint>

namespace kcdmp::talkhold {

constexpr uint8_t kOpTalk = 194;
constexpr uint8_t kHeld = 1, kReleased = 2, kNotHeld = 3, kOff = 4;
constexpr double kLapseS = 45.0;   // the agent renews every 15 s while the conversation runs
// WO-233 (w233_talk_tail, WO-225 word bit 26): after its conversation's end a copy's own schedule stays refused this long -- WO-170 leaves a
// copy whose dialogue's scene still runs awake until the scene ends (10 s at most), and the game pauses it again then
constexpr double kTailS = 10.0;

// WO-228 (mp_w228_talk_keep): two more lanes read the word. Brain: wo216's census does not freeze the copy again (the script's
// 120 s for a woken copy come some frames after the wake; a census sample in between froze it under the talk's ask). Order:
// carry_out gives it no order of the host's and takes an order's guards off it (an order blocks its decisions, holds its
// dialogue part back and ends in a freeze).
enum class Lane { Owner, Rows, Seat, Brain, Order, Count };

// Any thread (the engine asks for NPC-state changes on its AI workers): is this request the own schedule's of a copy held for a
// conversation? `npcWuid` is the asking NPC's id, `requester` the request's own name (a brain's: "/(NPC)<name>/(Base-SUBB)
// npc_basic_scheduler/(BT)<its job>/..."). True: refused the engine's own way by the caller's gate (wo143.cpp). The copy's other
// sub-brains -- the one that answers the dialogue among them -- ask as before.
bool any_held();
bool refuses_request(uint64_t npcWuid, const char* requester);

// WO-232 3.A (w232_dice_npc; wo228 bit 27): the host's dice order. The joiner's talk with a copy ends into the game's dice table; the
// table's own behaviour tree (so_diceTable_new.xml: use_challenger, dice_interrupt_playDiceMinigame) asks as the copy's scheduler and
// was refused by the word above -- the table never opened (0.66.6 field, 7,200 refusals). With the host's order for that copy, the
// table's requests go through and every other request of its own schedule is still refused; the order ends with the talk's word.
//   op 233 DiceOrder [on:1][name len:1][name] -> [code:1]   (5 set, 6 ended, 3 not held, 4 off)
constexpr uint8_t kOpDiceOrder = 233;
constexpr uint8_t kDiceSet = 5, kDiceEnded = 6;
// a request of the dice table's own tree (case does not matter): the template's file or one of its dice_* behaviours
inline bool dice_table_request(const char* requester) {
    if (!requester) return false;
    auto has = [&](const char* needle) {
        for (const char* h = requester; *h; ++h) {
            const char* a = h; const char* b = needle;
            while (*a && *b && ((*a >= 'A' && *a <= 'Z') ? *a + 32 : *a) == *b) { ++a; ++b; }
            if (!*b) return true;
        }
        return false;
    };
    return has("so_dicetable") || has("(bt)dice_");
}

// op 233's request as wo203::handle passes it: [op][on][name length][name]. False if it is not that shape (a bad request).
inline bool dice_body(const uint8_t* body, size_t len, bool* on, char (&name)[64]) {
    if (!body || len < 4) return false;
    const uint8_t nl = body[2];
    if (nl == 0 || nl > 63 || static_cast<size_t>(3) + nl != len) return false;
    for (uint8_t i = 0; i < nl; ++i) name[i] = static_cast<char>(body[3 + i]);
    name[nl] = 0;
    *on = body[1] != 0;
    return true;
}

// main thread: is this copy in a conversation now (and the switch on)? `lane` counts who stood down.
bool holds(uint32_t eid, Lane lane);
bool holds_name(const char* name, Lane lane);

} // namespace kcdmp::talkhold
