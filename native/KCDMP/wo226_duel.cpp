// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
//
// WO-226 Phase 3 (docs/WO-226-findings.md): a duel between the two players -- the native half.
//
// The agent runs the duel (who asked, who said yes, when it ends: GameBridge.Wo226Duel.cs); here is what only this process can do:
//   * the floor: while a duel runs the player's floor is a knockout where he stands (respawn.cpp: duel_start / duel_end) -- nobody
//     dies in a duel, no grave, no wake elsewhere -- and both players get back the health and stamina they had when it began;
//   * the read the agent's log line prints at the start and the end (health, stamina, down).
//
//   * the judge: a blow of the partner's on this player is judged by THIS game's own hit processor (wo165::replay, the "victim
//     decides" instrument of WO-165/178/210: the partner's figure is the attacker, its combat State reads Striking for the call alone
//     so the engine judges this player's own block; the engine computes and applies the damage once, its reaction plays).
//
// Pipe op 251 [cmd:1] -> text, in the WO-163 family (main thread, the pipe's dispatch):
//   1 start   2 end, give back   3 end, give nothing back (a load: the save's own state stands)   4 read
//   5 blow [flags:1][strike:1][type:i8][zone:i8][hand:i8][strength:f32][figure name] -> "seq=<n> engine=hit|blocked|pb|broken ..." or
//     "refused=<why>" (the WO-165 replay's own answer; its damage is read back with op 6 as before)
//   6 spar [on:1][figure name] -- the game's OWN sparring rule: the entity context combat_invisible on this player and on the partner's
//     figure while the duel runs. It is what the game's camp friendly fights set on their two fighters (AI/crime/friendlyFight.xml,
//     AI/profession/camper/so_campFriendlyFight.xml): a bystander's combat awareness ignores a fighter that carries it
//     (handleAwareness_combat.xml), and a hit between two bodies that both carry it is no hit reaction and spawns no hit volume
//     (npc and player handleHitReaction.xml) -- no crime, no reputation, nobody joining. Only what this call wrote is cleared (the
//     engine's store is refcounted, script_context.h).
//   7 lock [on:1][figure name] -- this player's own combat actor takes the partner's figure as its opponent the engine's own way
//     (C_CombatActor::SetLogicalTarget, the call WO-187 makes for a copy), asked again by the agent twice a second while the duel runs:
//     without an opponent every swing in a duel was a free swing (the bench: my_opponent=- on all of them), and a combo's chain or a
//     clinch needs one. on=0 only reads (what the player's model holds after the duel). Nothing is ever cleared here: the engine's
//     own opponent manager drops a target its own rules no longer hold.
// Thread and lock audit: every call here runs on the main thread at the pipe's dispatch; the soul reads and writes are the RTTR
// state calls respawn.cpp has made since WO-113 (no engine lock under the fault guard); the bleeding cure and the buff add are the
// knockdown wake's own.
#include "wo226.h"
#include "wo163.h"
#include "wo203.h"
#include "respawn.h"
#include "motion.h"
#include "wo187.h"
#include "engine.h"
#include "wo165.h"
#include "hits.h"
#include "script_context.h"
#include "rttr_abi.h"
#include "log.h"

#include <atomic>
#include <cstdio>
#include <cstring>

namespace kcdmp::wo226 {

namespace {

constexpr uint8_t kOpDuel = 251;
std::atomic<uint32_t> c_starts{0}, c_ends{0}, c_refused{0}, c_blows{0}, c_blowsJudged{0}, c_blowsRefused{0}, c_sparOn{0}, c_sparOff{0}, c_sparFail{0};
std::atomic<uint32_t> c_lockAsks{0}, c_lockHad{0}, c_lockSet{0}, c_lockFail{0};
constexpr uint32_t kPlayerEntity = 0x7777;   // the player entity id every save binds to (WO-125)
constexpr const char* kSpar = "combat_invisible";
// the game's fightconfiguration_reputation: no reputation penalty from what this player does while it is set
constexpr const char* kSparRep = "crime_suppressReputationPenalties";
bool g_sparMe = false, g_sparFig = false, g_sparRep = false;   // main thread only: what the last "spar on" wrote
char g_sparName[32] = {};

// A partner's figure's name, nobody else's.
bool figure_name(const uint8_t* p, size_t n, char* nm, size_t cap) {
    if (n < 8 || n >= cap) return false;
    std::memset(nm, 0, cap);
    std::memcpy(nm, p, n);
    if (std::strncmp(nm, "kcd2mp_", 7) != 0) return false;
    for (const char* c = nm + 7; *c; ++c) if (*c < '0' || *c > '9') return false;
    return true;
}

int spar_off(char* t, size_t n) {
    int a = 0, b = 0;
    if (g_sparMe || g_sparRep) {
        void* me = rttr::read_player_soul();
        if (g_sparMe) a = me ? sctx::set_soul_context(me, kSpar, false) : -1;
        if (g_sparRep && me) sctx::set_soul_context(me, kSparRep, false);
    }
    if (g_sparFig) {
        const uint32_t eid = hits::eid_of_name(g_sparName);
        void* fig = eid ? hits::soul_of_eid(eid) : nullptr;
        b = fig ? sctx::set_soul_context(fig, kSpar, false) : -1;   // -1: the figure is gone (a link drop took it with its soul's entity)
    }
    const int k = std::snprintf(t, n, "spar off me=%d figure=%d (wrote me=%d figure=%d)", a, b, g_sparMe ? 1 : 0, g_sparFig ? 1 : 0);
    g_sparMe = g_sparFig = g_sparRep = false;
    c_sparOff.fetch_add(1);
    return k;
}

int read_line(char* t, size_t n, const char* head) {
    float hp = 0, st = 0;
    void* soul = rttr::read_player_soul();
    const bool ok = soul && rttr::soul_state(soul, "health", &hp) && rttr::soul_state(soul, "stamina", &st);
    return std::snprintf(t, n, "%s running=%d down=%d hp=%.1f st=%.1f read=%d", head, respawn::duel_running() ? 1 : 0,
                         respawn::duel_down() ? 1 : 0, hp, st, ok ? 1 : 0);
}

uint8_t op(uint8_t opc, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    if (opc != kOpDuel || len < 2 || cap < 16) return wo163::kRBadRequest;
    char t[300];
    int k = 0;
    if (body[1] != 5 && body[1] != 6 && body[1] != 7 && len != 2) return wo163::kRBadRequest;
    switch (body[1]) {
        case 7: {   // the partner's figure as this player's opponent, the engine's own way
            if (len < 3 + 8 || len > 3 + 24) return wo163::kRBadRequest;
            char nm[32];
            if (!figure_name(body + 3, len - 3, nm, sizeof nm)) return wo163::kRBadRequest;
            const uint32_t feid = hits::eid_of_name(nm);
            void* fig = feid ? engine::entity_by_id(feid) : nullptr;
            void* pe = engine::entity_by_id(kPlayerEntity);
            const uint32_t peid = pe ? engine::entity_id(pe) : 0;
            int had = -1, set = -1;
            if (body[2] != 0) {
                c_lockAsks.fetch_add(1);
                void* ca = nullptr; void* model = nullptr;
                if (!on(kBitPduel) || !respawn::duel_running()) { k = std::snprintf(t, sizeof t, "lock refused=no-duel"); break; }
                if (!fig || !peid || !motion::combat_parts(peid, false, &ca, &model)) {
                    c_lockFail.fetch_add(1);
                    k = std::snprintf(t, sizeof t, "lock refused=%s", !fig ? "no-figure" : "no-combat-actor");
                    break;
                }
                bool hadIt = false;
                const bool ok = wo187::ensure_target(ca, model, fig, &hadIt);
                had = hadIt ? 1 : 0; set = ok ? 1 : 0;
                if (hadIt) c_lockHad.fetch_add(1); else if (ok) c_lockSet.fetch_add(1); else c_lockFail.fetch_add(1);
            }
            motion::ModelRead m{};
            const bool mr = peid && motion::read_model(peid, &m);
            const char* on2 = "-";
            if (mr && m.opponentEid) { void* oe = engine::entity_by_id(m.opponentEid); const char* x = oe ? engine::entity_name(oe) : nullptr; on2 = x ? x : "?"; }
            k = std::snprintf(t, sizeof t, "lock %s had=%d set=%d my_opponent=%s combat_mode=%d state=%d", body[2] ? "on" : "read", had, set, on2,
                              mr ? m.combatMode : -1, mr ? m.state : -1);
            {   // one line a change, not one a call
                static char s_last[96] = "";
                char key[96];
                std::snprintf(key, sizeof key, "%d/%d/%d/%s/%d", body[2], had, set, on2, mr ? m.combatMode : -1);
                if (std::strcmp(key, s_last) != 0) { std::snprintf(s_last, sizeof s_last, "%s", key); logf("W226-PDUEL op 7 -> %s", t); }
            }
            if (static_cast<size_t>(k) > cap) k = static_cast<int>(cap);
            std::memcpy(out, t, static_cast<size_t>(k));
            *outLen = static_cast<size_t>(k);
            return wo163::kROk;
        }
        case 6: {   // the game's own sparring rule on the two fighters
            if (len < 3 + 8 || len > 3 + 24) return wo163::kRBadRequest;
            char nm[32];
            if (!figure_name(body + 3, len - 3, nm, sizeof nm)) return wo163::kRBadRequest;
            if (body[2] == 0) { k = spar_off(t, sizeof t); break; }
            if (g_sparMe || g_sparFig || g_sparRep) spar_off(t, sizeof t);   // a duel that never got its "off" (its end lost): cleared first
            if (!respawn::duel_running()) { k = std::snprintf(t, sizeof t, "spar refused=no-duel"); break; }
            void* me = rttr::read_player_soul();
            const uint32_t eid = hits::eid_of_name(nm);
            void* fig = eid ? hits::soul_of_eid(eid) : nullptr;
            const int a = me ? sctx::set_soul_context(me, kSpar, true) : -1;
            const int b = fig ? sctx::set_soul_context(fig, kSpar, true) : -1;
            const int rep = me ? sctx::set_soul_context(me, kSparRep, true) : -1;
            g_sparMe = a == 1; g_sparFig = b == 1; g_sparRep = rep == 1;
            std::snprintf(g_sparName, sizeof g_sparName, "%s", nm);
            if (a < 0 || b < 0) c_sparFail.fetch_add(1);
            c_sparOn.fetch_add(1);
            k = std::snprintf(t, sizeof t, "spar on context=%s me=%d figure=%d reputation=%d (1 written, 0 was set already, -1 not possible)", kSpar, a, b, rep);
            break;
        }
        case 5: {   // a blow of the partner's figure on this player, judged by this game's own hit processor
            if (len < 11 + 8 || len > 11 + 24 || cap < 160) return wo163::kRBadRequest;
            c_blows.fetch_add(1);
            if (!respawn::duel_running()) { c_blowsRefused.fetch_add(1); k = std::snprintf(t, sizeof t, "refused=no-duel"); break; }
            wo165::Request rq{};
            rq.flags = body[2];
            rq.strikeForCall = body[3] != 0;
            rq.fields.type = static_cast<int8_t>(body[4]);
            rq.fields.zone = static_cast<int8_t>(body[5]);
            rq.fields.hand = static_cast<int8_t>(body[6]);
            std::memcpy(&rq.fields.strength, body + 7, 4);
            if (!(rq.fields.strength >= 0.0f && rq.fields.strength <= 4.0f)) return wo163::kRBadRequest;   // NaN refused too
            char nm[32];
            if (!figure_name(body + 11, len - 11, nm, sizeof nm)) return wo163::kRBadRequest;   // a partner's figure, nobody else
            rq.attackerEid = hits::eid_of_name(nm);
            rq.victimEid = 0;   // the local player
            if (!rq.attackerEid) { c_blowsRefused.fetch_add(1); k = std::snprintf(t, sizeof t, "refused=no-figure"); break; }
            const wo165::Result r = wo165::replay(rq);
            if (r.reason != wo165::kOk) {
                c_blowsRefused.fetch_add(1);
                k = std::snprintf(t, sizeof t, "refused=%s", wo165::reason_name(r.reason));
            } else {
                c_blowsJudged.fetch_add(1);
                k = std::snprintf(t, sizeof t, "seq=%u engine=%s returned=%d core=%s blk=%u pb=%u dmgflag=%u broken=%u zm=%u vstate=0x%X",
                                  r.seq, wo165::outcome_name(r.outcome), r.returned ? 1 : 0, r.seen ? "ran" : "not-run", r.flags[0], r.flags[3],
                                  r.flags[2], r.recBroken, r.recZoneMismatch, static_cast<unsigned>(r.victimModel.state));
            }
            break;
        }
        case 1: {
            if (!on(kBitPduel)) { c_refused.fetch_add(1); k = std::snprintf(t, sizeof t, "refused: mp_w226_pduel is off"); break; }
            float hp = 0, st = 0;
            const bool ok = respawn::duel_start(&hp, &st);
            c_starts.fetch_add(1);
            k = std::snprintf(t, sizeof t, "started hp0=%.1f st0=%.1f remembered=%d", hp, st, ok ? 1 : 0);
            break;
        }
        case 2: case 3: {
            float hp = 0, st = 0;
            if (g_sparMe || g_sparFig || g_sparRep) { char s[160]; spar_off(s, sizeof s); logf("W226-PDUEL %s (at the duel's end)", s); }
            const int r = respawn::duel_end(body[1] == 2, &hp, &st);
            if (r != 0) c_ends.fetch_add(1);
            char head[96];
            std::snprintf(head, sizeof head, "ended r=%d hp0=%.1f st0=%.1f", r, hp, st);
            k = read_line(t, sizeof t, head);
            break;
        }
        case 4: k = read_line(t, sizeof t, "read"); break;
        default: return wo163::kRBadRequest;
    }
    if (k < 0) k = 0;
    if (static_cast<size_t>(k) >= sizeof t) k = static_cast<int>(sizeof t) - 1;
    if (static_cast<size_t>(k) > cap) k = static_cast<int>(cap);
    std::memcpy(out, t, static_cast<size_t>(k));
    *outLen = static_cast<size_t>(k);
    if (body[1] != 4) logf("W226-PDUEL op %u -> %s", body[1], t);
    return wo163::kROk;
}

int status(char* out, int n) {
    uint32_t floors = 0, gave = 0;
    respawn::duel_counts(&floors, &gave);
    return std::snprintf(out, static_cast<size_t>(n), "pduel: starts=%u ends=%u refused=%u knockouts=%u given_back=%u running=%d blows=%u judged_by_engine=%u blows_refused=%u spar_on=%u spar_off=%u spar_not_possible=%u | opponent asks=%u held_already=%u taken=%u not_taken=%u",
                         c_starts.load(), c_ends.load(), c_refused.load(), floors, gave, respawn::duel_running() ? 1 : 0, c_blows.load(), c_blowsJudged.load(),
                         c_blowsRefused.load(), c_sparOn.load(), c_sparOff.load(), c_sparFail.load(), c_lockAsks.load(), c_lockHad.load(), c_lockSet.load(),
                         c_lockFail.load());
}

const bool kReg = wo203::reg_op(kOpDuel, &op) && add_status("Phase 3 pduel", &status);

} // namespace

} // namespace kcdmp::wo226
