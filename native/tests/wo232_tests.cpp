// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-232: engine-free checks of the loser's half (wo197_rules.h pair_victim_only_ok) and the dice order's request test
// (talk_hold.h dice_table_request). Linked into KCDMP_NativeTests; wo232_tests() returns the number of failures.
#include <cstdio>
#include <cstring>
#include <string>

#include "w232nt.h"
#include "wo197_rules.h"
#include "talk_hold.h"

using namespace kcdmp;

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)
} // namespace

int wo232_tests(int* passed) {
    using namespace wo197rules;
    // the winner's clinch strike: only the victim's half, on a figure, with its row
    WCHECK(pair_victim_only_ok(0, 77, 0, 40, kPairVictimOnly), "no attacker, a victim and its row: asked");
    WCHECK(!pair_victim_only_ok(5, 77, 0, 40, kPairVictimOnly), "an attacker given: not the victim-only request");
    WCHECK(!pair_victim_only_ok(0, 0, 0, 40, kPairVictimOnly) && !pair_victim_only_ok(0, 77, 0, 0, kPairVictimOnly), "no victim or no row");
    WCHECK(!pair_victim_only_ok(0, 77, 3, 40, kPairVictimOnly), "an attacker's row given");
    WCHECK(!pair_victim_only_ok(0, 77, 0, 40, 0) && !pair_victim_only_ok(0, 77, 0, 40, kPairVictimFirst), "the flag is wanted");
    // the dice order: the table's own tree (the 0.66.6 field's refused requests), nothing else of the copy's schedule
    using talkhold::dice_table_request;
    WCHECK(dice_table_request("/(NPC)tneb_cverk/(Base-SUBB)npc_basic_scheduler/(BT)use_challenger/(BT tmpl)world:so_dicetable_new.xml:use_challenger/(N)WaitAction:46"),
           "use_challenger of the table's template");
    WCHECK(dice_table_request("/(NPC)tneb_cverk/(Base-SUBB)npc_basic_scheduler/(BT)dice_interrupt_playDiceMinigame/(N)WaitAction:27"),
           "the table's interrupt (a dice_* behaviour)");
    WCHECK(dice_table_request("x/(bt tmpl)world:SO_DICETABLE_NEW.XML:y"), "case does not matter");
    WCHECK(!dice_table_request("/(NPC)tneb_cverk/(Base-SUBB)npc_basic_scheduler/(BT)eat_at_table/(N)WaitAction:3"), "another job of its schedule");
    WCHECK(!dice_table_request("/(NPC)tneb_cverk/(Base-SUBB)npc_basic_scheduler/(BT)sleep/(N)Dice"), "a node named dice is not the table");
    WCHECK(!dice_table_request("") && !dice_table_request(nullptr), "nothing");
    // op 233's request: the agent's [on][len][name] behind the op byte the pipe puts first (bench dk1: read one byte early = refused)
    using talkhold::dice_body;
    {
        const uint8_t req[] = {233, 1, 10, 't', 'n', 'e', 'b', '_', 'c', 'v', 'e', 'r', 'k'};
        bool on = false; char name[64]{};
        WCHECK(dice_body(req, sizeof req, &on, name) && on && std::string(name) == "tneb_cverk", "the agent's order is read");
        const uint8_t off[] = {233, 0, 3, 'a', 'b', 'c'};
        WCHECK(dice_body(off, sizeof off, &on, name) && !on && std::string(name) == "abc", "an order's end");
        const uint8_t shifted[] = {1, 10, 't', 'n', 'e', 'b', '_', 'c', 'v', 'e', 'r', 'k'};
        WCHECK(!dice_body(shifted, sizeof shifted, &on, name), "without the op byte: not this shape");
        const uint8_t longer[] = {233, 1, 2, 'a', 'b', 'c'};
        WCHECK(!dice_body(longer, sizeof longer, &on, name) && !dice_body(req, 3, &on, name) && !dice_body(nullptr, 9, &on, name), "lengths that do not add up");
    }
    // w232_null_target: the place in CombatModule (the bytes of this build, module+0xde652 .. +0xde702)
    {
        unsigned char b[w232nt::kSpan] = {};
        const unsigned char head[] = {0x48, 0x85, 0xC0, 0x0F, 0x84, 0x8C, 0x00, 0x00, 0x00};
        const unsigned char use[] = {0x49, 0x8D, 0x8E, 0x90, 0x02, 0x00, 0x00};
        const unsigned char next[] = {0x48, 0x83, 0x7E, 0x28, 0x00};
        std::memcpy(b, head, sizeof head); std::memcpy(b + 0x95, use, sizeof use); std::memcpy(b + 0xAB, next, sizeof next);
        WCHECK(w232nt::locate(b, sizeof b) == 5, "this build's bytes: the jump's distance at +5");
        b[5] = w232nt::kOn;
        WCHECK(w232nt::locate(b, sizeof b) == 5, "already in: found again (taken out by the switch)");
        WCHECK(0xde652 + 3 + 6 + w232nt::kOn == 0xde6fd && 0xde652 + 3 + 6 + w232nt::kOff == 0xde6e7, "the two distances land where they should");
        b[5] = 0x90;
        WCHECK(w232nt::locate(b, sizeof b) < 0, "another distance: another build, left alone");
        b[5] = w232nt::kOff; b[0x95] = 0x48;
        WCHECK(w232nt::locate(b, sizeof b) < 0, "the branch's use differs: left alone");
        WCHECK(w232nt::locate(b, 0x20) < 0 && w232nt::locate(nullptr, sizeof b) < 0, "too short or nothing");
    }
    *passed = g_pass;
    return g_fail;
}
