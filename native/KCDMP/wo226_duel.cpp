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
//     on is a bit word since p5b: bit 0 the call above; bit 1 the partner's figure is offered to the player's opponent picker as
//     hostile (wo178::offer_duel -- the picker dropped the figure again within half a second: had=0 on every ask of run c35); bit 2
//     the figure's own combat actor takes the local player as its target the same way (the engine's clinch test asks for mutual
//     opponents; a figure has no brain to pick one).
//
//   * the perfect block: the engine opens no perfect-block window against a figure, so a timed block read "hit" on every one of 30
//     timed presses (run c35). The rule, on the defender's game: his own block went up (his combat State entering 0x80/0x100, read every
//     frame while a duel runs -- the game's state, never a key) no more than kPerfectS before the blow is judged, after at least
//     kPerfectCleanS without a block (holding or drumming the button is an ordinary block). The engine is then told he blocks and reads
//     his PerfectBlockState set for that call (wo165 Request::perfectForCall): its own verdict, damage and reaction. op 5's strike byte
//     carries the rule's switch in bit 1.
// Thread and lock audit: every call here runs on the main thread at the pipe's dispatch; the soul reads and writes are the RTTR
// state calls respawn.cpp has made since WO-113 (no engine lock under the fault guard); the bleeding cure and the buff add are the
// knockdown wake's own.
#include "wo226.h"
#include "wo163.h"
#include "wo203.h"
#include "respawn.h"
#include "motion.h"
#include "wo187.h"
#include "wo178.h"
#include "npc_drive.h"
#include "engine.h"
#include "wo165.h"
#include "wo166.h"
#include "hits.h"
#include "wo224.h"
#include "wo228.h"
#include "script_context.h"
#include "rttr_abi.h"
#include "log.h"

#include <windows.h>

#include <atomic>
#include <cstdio>
#include <cstring>
#include <vector>

namespace kcdmp::wo226 {

namespace {

constexpr uint8_t kOpDuel = 251;
std::atomic<uint32_t> c_starts{0}, c_ends{0}, c_refused{0}, c_blows{0}, c_blowsJudged{0}, c_blowsRefused{0}, c_sparOn{0}, c_sparOff{0}, c_sparFail{0};
std::atomic<uint32_t> c_lockAsks{0}, c_lockHad{0}, c_lockSet{0}, c_lockFail{0};
constexpr uint32_t kPlayerEntity = 0x7777;   // the player entity id every save binds to (WO-125)
std::atomic<uint32_t> c_blockUps{0}, c_pbRule{0}, c_pbEngine{0}, c_pbW232Engine{0}, c_pbEngineDiffers{0}, c_figTarget{0}, c_offers{0};
std::atomic<uint32_t> c_ripostesSent{0}, c_ripostesUnread{0};   // WO-232: the player's ripostes sent as his attack / not read
constexpr uint32_t kFragRiposte = 907;   // CombatAttackRiposteGen (wo209_rules.h's fragment table)
std::atomic<const void*> g_duelFigCa{nullptr};     // the duel partner's figure's combat actor (the clinch gates ask, any thread)
std::atomic<uint64_t> g_duelFigUntilMs{0};
// WO-233: the duel partner's figure's entity id while the agent's lock names it (the swing ledger asks, any thread), and the lock watch's numbers
std::atomic<uint32_t> g_duelFigEid{0};
std::atomic<uint64_t> g_duelFigEidUntilMs{0};
std::atomic<uint32_t> c_w233Starts{0}, c_w233StartOk{0}, c_w233StartFail{0}, c_w233Skips{0}, c_w233Withdrawn{0}, c_w233Eases{0};
std::atomic<uint32_t> c_w233GuardOff{0}, c_w233GuardOffFail{0};
double g_w233StartAt = 0;   // main thread (op 251 is dispatched there)
bool g_w233GuardSet = false;   // main thread: the restore set the player's guard request in the running duel (withdrawn at its end, bit 0x20)
constexpr double kPerfectS = 0.60, kPerfectCleanS = 0.50;
double g_blockUpAt = -1e9, g_blockDownAt = -1e9;   // main thread: the local player's block went up / came down then
bool g_blockWas = false, g_blockClean = false;
double qpc_s() { return npcdrive::now_s(); }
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

// cmd 8 -- the people around a duel. The sparring context hides the FIGHT from them (combat_invisible), not the drawn weapon: in a
// town a guard told the host to put his sword away 30 s into a duel, called for his arrest at 62 s and attacked at 104 s (run c63).
// The game's own per-NPC mark for that is crime_ignorePlayersDrawnWeapon (Tables :: ScriptContext.xml, Class="Entity"; its arranged
// fights use the Game-class twin, which has no setter here). While a duel runs, every soul within kCalmM of this player carries it;
// only what this wrote is taken off at the duel's end (the store is refcounted), and only from the same soul. Main thread only.
constexpr const char* kCalm = "crime_ignorePlayersDrawnWeapon";
constexpr float kCalmM = 45.0f;
struct Calmed { uint32_t eid; void* soul; };
std::vector<Calmed> g_calmed;
std::atomic<uint32_t> c_calmWalks{0}, c_calmSet{0}, c_calmOff{0}, c_calmGone{0};
struct CalmWalk { float pp[3]; int seen = 0, set = 0, had = 0; };
bool calm_visit(void* e, void* ctx) {
    auto* w = static_cast<CalmWalk*>(ctx);
    float p[3];
    if (!npcdrive::entity_pos(e, p)) return false;
    const float dx = p[0] - w->pp[0], dy = p[1] - w->pp[1], dz = p[2] - w->pp[2];
    if (dx * dx + dy * dy + dz * dz > kCalmM * kCalmM) return false;
    const uint32_t eid = engine::entity_id(e);
    if (!eid || eid == kPlayerEntity) return false;
    const char* nm = engine::entity_name(e);
    if (nm && std::strncmp(nm, "kcd2mp_", 7) == 0) return false;   // a partner's figure: its contexts are WO-121's
    void* soul = hits::soul_of_eid(eid);
    if (!soul) return false;
    ++w->seen;
    for (const Calmed& c : g_calmed) if (c.eid == eid && c.soul == soul) return false;
    if (g_calmed.size() >= 256) return false;
    const int r = sctx::set_soul_context_quiet(soul, kCalm, true);
    if (r == 1) { g_calmed.push_back({eid, soul}); ++w->set; c_calmSet.fetch_add(1); }
    else if (r == 0) ++w->had;
    return false;
}
int calm_off() {
    int n = 0;
    for (const Calmed& c : g_calmed) {
        void* soul = hits::soul_of_eid(c.eid);
        if (soul && soul == c.soul) { if (sctx::set_soul_context_quiet(soul, kCalm, false) >= 0) ++n; }
        else c_calmGone.fetch_add(1);   // despawned, or a load made a new body: nothing of ours is on it
    }
    c_calmOff.fetch_add(static_cast<uint32_t>(n));
    g_calmed.clear();
    return n;
}

int spar_off(char* t, size_t n) {
    int a = 0, b = 0;
    if (!g_calmed.empty()) { const size_t was = g_calmed.size(); const int off = calm_off(); logf("W226-PDUEL watchers: the drawn-weapon mark taken off %d of %zu", off, was); }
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
    if (body[1] != 5 && body[1] != 6 && body[1] != 7 && body[1] != 8 && len != 2) return wo163::kRBadRequest;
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
            int figT = -1, offered = 0, inHand = -1, restore = 0;
            auto name_of_eid = [](uint32_t e, char* o, size_t n) {
                const char* x = nullptr;
                if (e) if (void* oe = engine::entity_by_id(e)) x = engine::entity_name(oe);
                std::snprintf(o, n, "%s", !e ? "-" : x ? x : "?");
            };
            // WO-233 (w233_duel_lock): bit 0x20 = the duel is over -- the guard request the restore set is withdrawn (1 withdrawn, 0 the call
            // failed, 2 the restore set none in this duel)
            int guardOff = -1;
            if (body[2] & 0x20) {
                guardOff = 2;
                if (g_w233GuardSet) {
                    g_w233GuardSet = false;
                    const bool g = motion::player_guard_release();
                    guardOff = g ? 1 : 0;
                    (g ? c_w233GuardOff : c_w233GuardOffFail).fetch_add(1);
                }
                if (!(body[2] & 0x10)) { k = std::snprintf(t, sizeof t, "guard_released=%d", guardOff); break; }
            }
            if (body[2] & 0x10) {   // WO-233 (w233_duel_ease): the duel is over here -- the picker's yes goes now; both bodies' combat state read
                const bool wd = wo178::withdraw_duel(feid);
                if (wd) c_w233Withdrawn.fetch_add(1);
                c_w233Eases.fetch_add(1);
                g_duelFigEid.store(0, std::memory_order_relaxed); g_duelFigEidUntilMs.store(0, std::memory_order_relaxed);
                g_duelFigUntilMs.store(0, std::memory_order_relaxed);
                motion::ModelRead pm{}, fm{};
                const bool pr = peid && motion::read_model(peid, &pm);
                const bool fr = feid && motion::read_model(feid, &fm);
                char po[48], fo[48];
                name_of_eid(pr ? pm.opponentEid : 0, po, sizeof po);
                name_of_eid(fr ? fm.opponentEid : 0, fo, sizeof fo);
                bool fd = false, fdr = false;
                if (void* fs = feid ? hits::soul_of_eid(feid) : nullptr) fdr = rttr::weapon_in_hand(fs, &fd);
                k = std::snprintf(t, sizeof t, "ease withdrawn=%d me cm=%d opp=%s state=%d | figure=%s cm=%d opp=%s state=%d in_hand=%d guard_released=%d", wd ? 1 : 0,
                                  pr ? pm.combatMode : -1, po, pr ? pm.state : -1, fig ? nm : "absent", fr ? fm.combatMode : -1, fo, fr ? fm.state : -1,
                                  fdr ? (fd ? 1 : 0) : -1, guardOff);
                break;
            }
            const bool w233Lock = wo228::on(wo228::kBitW233DuelLock);
            if (body[2] != 0) {
                c_lockAsks.fetch_add(1);
                if (on(kBitPduel) && respawn::duel_running() && fig && feid) {
                    g_duelFigEid.store(feid, std::memory_order_relaxed);
                    g_duelFigEidUntilMs.store(GetTickCount64() + 4000, std::memory_order_relaxed);
                    if (body[2] & 2) { wo178::offer_duel(feid); offered = 1; c_offers.fetch_add(1); }
                    if (body[2] & 8) {
                        void* gca = nullptr; void* gmodel = nullptr;
                        if (motion::combat_parts(feid, false, &gca, &gmodel) && gca) {
                            g_duelFigCa.store(gca, std::memory_order_relaxed);
                            g_duelFigUntilMs.store(GetTickCount64() + 3000, std::memory_order_relaxed);
                        }
                    }
                    if ((body[2] & 4) && pe) {
                        void* fca = nullptr; void* fmodel = nullptr;
                        bool fHad = false;
                        if (motion::combat_parts(feid, false, &fca, &fmodel) && fca && fmodel) {
                            const bool fok = wo187::ensure_target(fca, fmodel, pe, &fHad);
                            figT = fHad ? 2 : fok ? 1 : 0;
                            if (fok && !fHad) c_figTarget.fetch_add(1);
                        }
                    }
                }
                void* ca = nullptr; void* model = nullptr;
                if (!on(kBitPduel) || !respawn::duel_running()) { k = std::snprintf(t, sizeof t, "lock refused=no-duel"); break; }
                // WO-233: bit 0 = the player's own lock (the agent leaves it out while the player is in a menu or paused); without it, read only
                if (!(body[2] & 1)) goto w233_read;
                if (!fig || !peid || !motion::combat_parts(peid, false, &ca, &model)) {
                    c_lockFail.fetch_add(1);
                    k = std::snprintf(t, sizeof t, "lock refused=%s", !fig ? "no-figure" : "no-combat-actor");
                    break;
                }
                bool hadIt = false;
                // WO-233 (w233_duel_lock): the game's own state decides. Out of combat with nothing in hand there is nothing to lock (the game drops a
                // target set out of combat on its next update: the 0.67.0 field's set/clear every 0.5 s) -- read only. Out of combat WITH the weapon in
                // hand (the game's "no weapon or no enemy", "due to obstacles", an unlock after a hit or a draw): the combat mode is started the engine's
                // own way, then the figure locked -- at most every 0.25 s.
                bool hand = false;
                // (WO-233 p3-d1: the property read of "HasWeaponInHand" failed on every call -- in_hand=-1 in all 88 lock lines, so the
                // restore below never ran; the weapon in hand is CombatSoul.IsUnarmed == false, rttr::weapon_in_hand)
                // (the hands read the engine's own way first: the same answer as IsUnarmed on the bench, p3-l*, where both are read)
                int handsR = -1;
                if (w233Lock && wo224::player_hands_class(&handsR)) {
                    inHand = (handsR >= 0 && handsR != 12) ? 1 : 0;
                } else if (void* ps = hits::soul_of_eid(peid)) { if (rttr::weapon_in_hand(ps, &hand)) inHand = hand ? 1 : 0; }
                motion::ModelRead m0{};
                const bool m0r = motion::read_model(peid, &m0) && (m0.valid & motion::kMvCombatMode);
                const bool skip = w233Lock && m0r && m0.combatMode == 0 && inHand != 1;
                bool ok = false;
                if (skip) c_w233Skips.fetch_add(1);
                else ok = wo187::ensure_target(ca, model, fig, &hadIt);
                had = hadIt ? 1 : 0; set = ok ? 1 : 0;
                if (skip) {} else if (hadIt) c_lockHad.fetch_add(1); else if (ok) c_lockSet.fetch_add(1); else c_lockFail.fetch_add(1);
                motion::ModelRead m1{};
                if (w233Lock && inHand == 1 && motion::read_model(peid, &m1) && (m1.valid & motion::kMvCombatMode) && m1.combatMode == 0) {
                    const double now = qpc_s();
                    if (now - g_w233StartAt >= 0.25) {
                        g_w233StartAt = now;
                        const uint32_t n = c_w233Starts.fetch_add(1) + 1;
                        const bool st = motion::player_combat_start();
                        if (st) g_w233GuardSet = true;
                        bool h2 = false;
                        const bool ok2 = st && wo187::ensure_target(ca, model, fig, &h2);
                        restore = !st ? 3 : ok2 ? 1 : 2;
                        if (ok2) c_w233StartOk.fetch_add(1); else c_w233StartFail.fetch_add(1);
                        if (n <= 20 || n % 50 == 0)
                            logf("W233-LOCK restore: out of combat with the weapon in hand -> combat mode started=%d, figure locked=%d [n=%u]", st ? 1 : 0, ok2 ? 1 : 0, n);
                    }
                }
            }
          w233_read:
            motion::ModelRead m{};
            const bool mr = peid && motion::read_model(peid, &m);
            const char* on2 = "-";
            if (mr && m.opponentEid) { void* oe = engine::entity_by_id(m.opponentEid); const char* x = oe ? engine::entity_name(oe) : nullptr; on2 = x ? x : "?"; }
            // WO-233: down=1 while this player lies knocked down (no lock can hold then: the agent measures a break from the get-up)
            const int downNow = motion::local_down_now() ? 1 : 0;
            k = std::snprintf(t, sizeof t, "lock %s had=%d set=%d my_opponent=%s combat_mode=%d state=%d answer=%d fig_target=%d in_hand=%d restore=%d down=%d", body[2] ? "on" : "read", had,
                              set, on2, mr ? m.combatMode : -1, mr ? m.state : -1, offered, figT, inHand, restore, downNow);
            {   // one line a change, not one a call
                static char s_last[96] = "";
                char key[96];
                std::snprintf(key, sizeof key, "%d/%d/%d/%s/%d/%d/%d/%d/%d", body[2], had, set, on2, mr ? m.combatMode : -1, figT, inHand, restore, downNow);
                if (std::strcmp(key, s_last) != 0) { std::snprintf(s_last, sizeof s_last, "%s", key); logf("W226-PDUEL op 7 -> %s", t); }
            }
            if (static_cast<size_t>(k) > cap) k = static_cast<int>(cap);
            std::memcpy(out, t, static_cast<size_t>(k));
            *outLen = static_cast<size_t>(k);
            return wo163::kROk;
        }
        case 8: {   // the people around: they do not mind this player's drawn weapon while the duel runs
            if (len != 3) return wo163::kRBadRequest;
            if (body[2] == 0) { const size_t was = g_calmed.size(); k = std::snprintf(t, sizeof t, "watchers off=%d of %zu", calm_off(), was); break; }
            if (!on(kBitPduel) || !respawn::duel_running()) { k = std::snprintf(t, sizeof t, "watchers refused=no-duel"); break; }
            CalmWalk w{};
            void* pe = engine::entity_by_id(kPlayerEntity);
            if (!pe || !npcdrive::entity_pos(pe, w.pp)) { k = std::snprintf(t, sizeof t, "watchers refused=no-player"); break; }
            const double t0 = qpc_s();
            const int walked = engine::for_each_entity(&calm_visit, &w);
            c_calmWalks.fetch_add(1);
            k = std::snprintf(t, sizeof t, "watchers near=%d set=%d had=%d held=%zu walked=%d ms=%.2f", w.seen, w.set, w.had, g_calmed.size(), walked,
                              (qpc_s() - t0) * 1000.0);
            if (w.set == 0) {   // quiet unless somebody new got the mark
                if (static_cast<size_t>(k) > cap) k = static_cast<int>(cap);
                std::memcpy(out, t, static_cast<size_t>(k));
                *outLen = static_cast<size_t>(k);
                return wo163::kROk;
            }
            break;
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
            rq.strikeForCall = (body[3] & 1) != 0;
            const double upAge = qpc_s() - g_blockUpAt;
            rq.perfectForCall = (body[3] & 2) != 0 && g_blockClean && upAge >= 0.0 && upAge <= kPerfectS;
            // WO-232 (mp_w232_duel_cue): the figure's swing had the engine's own perfect-block slot here -- its verdict is the engine's
            // (the player's block pressed inside the green shield), not the mod's window
            int enginePb = -1;
            if (wo228::on(wo228::kBitW232DuelCue) && (body[3] & 2) != 0) {
                char fn[32];
                if (figure_name(body + 11, len - 11, fn, sizeof fn)) enginePb = wo166::engine_pb(hits::eid_of_name(fn));
                if (enginePb >= 0) {
                    if ((enginePb == 1) != rq.perfectForCall) c_pbEngineDiffers.fetch_add(1);
                    rq.perfectForCall = enginePb == 1;
                    c_pbW232Engine.fetch_add(1);
                    logf("W232-PBJUDGE figure=%s the engine's own perfect block: %s (the mod's window said %s)", fn, enginePb == 1 ? "yes" : "no",
                         upAge >= 0.0 && upAge <= kPerfectS && g_blockClean ? "yes" : "no");
                }
            }
            if (rq.perfectForCall) c_pbRule.fetch_add(1);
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
            rq.duelBlow = true;
            // WO-232 (mp_w232_duel_weapon): the figure's weapon slot read again by its engine before it judges (a stale slot reads
            // "unarmed" with a sword in the hand -- the field's blows were judged with no weapon in the record)
            int wpnBefore = -1, wpnAfter = -1, wpnR = -2;
            if (wo228::on(wo228::kBitW232DuelWeapon)) wpnR = wo224::weapon_refresh(rq.attackerEid, "a duel blow", &wpnBefore, &wpnAfter);
            const wo165::Result r = wo165::replay(rq);
            if (r.reason != wo165::kOk) {
                c_blowsRefused.fetch_add(1);
                k = std::snprintf(t, sizeof t, "refused=%s", wo165::reason_name(r.reason));
            } else {
                c_blowsJudged.fetch_add(1);
                if (r.flags[3]) c_pbEngine.fetch_add(1);
                k = std::snprintf(t, sizeof t, "seq=%u engine=%s returned=%d core=%s blk=%u pb=%u dmgflag=%u broken=%u zm=%u vstate=0x%X block_up_ms=%d "
                                  "clean=%d pb_rule=%d pb_told=%d wpn=%d:%d->%d",
                                  r.seq, wo165::outcome_name(r.outcome), r.returned ? 1 : 0, r.seen ? "ran" : "not-run", r.flags[0], r.flags[3],
                                  r.flags[2], r.recBroken, r.recZoneMismatch, static_cast<unsigned>(r.victimModel.state),
                                  upAge < 60.0 ? static_cast<int>(upAge * 1000.0) : -1, g_blockClean ? 1 : 0, rq.perfectForCall ? 1 : 0, r.perfectCall ? 1 : 0,
                                  wpnR, wpnBefore, wpnAfter);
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
            if (g_sparMe || g_sparFig || g_sparRep || !g_calmed.empty()) { char s[160]; spar_off(s, sizeof s); logf("W226-PDUEL %s (at the duel's end)", s); }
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
    int k = std::snprintf(out, static_cast<size_t>(n), "pduel: starts=%u ends=%u refused=%u knockouts=%u given_back=%u running=%d blows=%u judged_by_engine=%u blows_refused=%u spar_on=%u spar_off=%u spar_not_possible=%u | opponent asks=%u held_already=%u taken=%u not_taken=%u offered_to_the_picker=%u figure_took_me=%u | own block ups=%u perfect_by_the_rule=%u perfect_by_the_engine=%u (window %.2f s after %.2f s without a block)",
                         c_starts.load(), c_ends.load(), c_refused.load(), floors, gave, respawn::duel_running() ? 1 : 0, c_blows.load(), c_blowsJudged.load(),
                         c_blowsRefused.load(), c_sparOn.load(), c_sparOff.load(), c_sparFail.load(), c_lockAsks.load(), c_lockHad.load(), c_lockSet.load(),
                         c_lockFail.load(), c_offers.load(), c_figTarget.load(), c_blockUps.load(), c_pbRule.load(), c_pbEngine.load(), kPerfectS, kPerfectCleanS);
    if (k > 0 && k < n - 1)
        k += std::snprintf(out + k, static_cast<size_t>(n - k), " | w232_duel_cue judged_by_the_engines_slot=%u differs_from_the_window=%u ripostes_sent=%u ripostes_unread=%u", c_pbW232Engine.load(), c_pbEngineDiffers.load(), c_ripostesSent.load(), c_ripostesUnread.load());
    if (k > 0 && k < n - 1)
        k += std::snprintf(out + k, static_cast<size_t>(n - k), " | watchers walks=%u marked=%u unmarked=%u gone=%u held_now=%zu", c_calmWalks.load(),
                           c_calmSet.load(), c_calmOff.load(), c_calmGone.load(), g_calmed.size());
    if (k > 0 && k < n - 1)
        k += std::snprintf(out + k, static_cast<size_t>(n - k), " | w233_duel_lock=%d combat_starts=%u locked_after=%u not_locked_after=%u read_only=%u guard_released=%u/%u | w233_duel_ease=%d eases=%u offers_withdrawn=%u",
                           wo228::on(wo228::kBitW233DuelLock) ? 1 : 0, c_w233Starts.load(), c_w233StartOk.load(), c_w233StartFail.load(), c_w233Skips.load(),
                           c_w233GuardOff.load(), c_w233GuardOffFail.load(), wo228::on(wo228::kBitW233DuelEase) ? 1 : 0, c_w233Eases.load(), c_w233Withdrawn.load());
    return k;
}

const bool kReg = wo203::reg_op(kOpDuel, &op) && add_status("Phase 3 pduel", &status);

} // namespace

constexpr ULONGLONG kClinchPauseMs = 5000;
std::atomic<ULONGLONG> g_localClinchOutMs{0};
void note_local_clinch(bool in) { if (!in) g_localClinchOutMs.store(GetTickCount64(), std::memory_order_relaxed); }
bool duel_clinch_paused() { return GetTickCount64() - g_localClinchOutMs.load(std::memory_order_relaxed) < kClinchPauseMs; }

bool duel_figure_ca(const void* ca) {
    return ca && ca == g_duelFigCa.load(std::memory_order_relaxed) && GetTickCount64() < g_duelFigUntilMs.load(std::memory_order_relaxed);
}

bool duel_figure_eid(uint32_t eid) {
    return eid && respawn::duel_running() && eid == g_duelFigEid.load(std::memory_order_relaxed) &&
           GetTickCount64() < g_duelFigEidUntilMs.load(std::memory_order_relaxed);
}

// Main thread, every frame. Reads only (the local player's combat model, the reader every module uses); nothing while no duel runs.
void duel_tick() {
    if (!respawn::duel_running()) { g_blockWas = false; g_duelFigUntilMs.store(0, std::memory_order_relaxed); return; }
    void* pe = engine::entity_by_id(kPlayerEntity);
    const uint32_t peid = pe ? engine::entity_id(pe) : 0;
    motion::ModelRead m{};
    if (!peid || !motion::read_model(peid, &m) || !(m.valid & motion::kMvState)) return;
    if (wo228::on(wo228::kBitW232DuelCue)) {   // WO-232 (items 6-7): the player's riposte (fragment 907) goes to the partner as his attack
        static uint32_t s_frag = 0;
        wo187::ScopeInfo sc[1];
        if (wo187::read_all_scopes(peid, sc, 1) > 0 && sc[0].ok) {
            const uint32_t f = sc[0].empty ? 0u : sc[0].frag;
            if (f != s_frag && f == kFragRiposte) {
                void* pca = nullptr; void* pmodel = nullptr;
                uint8_t g[16]{};
                if (motion::combat_parts(peid, false, &pca, &pmodel) && wo187::player_riposte_row(pca, g)) {
                    motion::push_local_action(1, 0, g, nullptr);
                    c_ripostesSent.fetch_add(1);
                    logf("W232-RIPOSTE native: this player's riposte after a perfect block (the game's own row, read from his PerfectBlock action) goes to the partner [n=%u]", c_ripostesSent.load());
                } else {
                    c_ripostesUnread.fetch_add(1);
                    logf("W232-RIPOSTE native: a riposte fragment with no row read from the PerfectBlock action -- not sent [n=%u]", c_ripostesUnread.load());
                }
            }
            s_frag = f;
        }
    }
    const bool b = (m.state & 0x180) != 0;
    if (b == g_blockWas) return;
    const double now = qpc_s();
    if (b) { g_blockClean = now - g_blockDownAt >= kPerfectCleanS; g_blockUpAt = now; c_blockUps.fetch_add(1); }
    else g_blockDownAt = now;
    g_blockWas = b;
}

} // namespace kcdmp::wo226
