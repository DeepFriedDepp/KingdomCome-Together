// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
//
// WO-221 B (mp_talk_hold): see talk_hold.h. No engine call is made here: the module keeps one small table (main thread only: the
// pipe's ops and every reader run there).
#include "talk_hold.h"
#include "wo221.h"
#include "wo203.h"
#include "wo163.h"
#include "hits.h"
#include "log.h"
#include "npc_drive.h"
#include "engine.h"
#include "respawn_actions.h"
#include "wo228.h"
#include "wo225.h"

#include <atomic>
#include <cctype>
#include <cstdio>
#include <cstring>
#include <string>
#include <unordered_map>

namespace kcdmp::talkhold {

namespace {

struct Held { double until = 0; double since = 0; uint32_t eid = 0; uint64_t wuid = 0; bool dice = false; };
// the held copies' ids for the request gate (any thread): a few slots, written on the main thread
constexpr int kSlots = 8;
std::atomic<uint64_t> g_heldWuid[kSlots]{};
std::atomic<int> g_heldN{0};
std::atomic<uint32_t> c_refusedReq{0};
void slot_add(uint64_t w) {
    if (!w) return;
    for (auto& s : g_heldWuid) { uint64_t z = 0; if (s.compare_exchange_strong(z, w)) { g_heldN.fetch_add(1); return; } }
}
// WO-232 3.A: the copies under the host's dice order (a subset of the held ones), written on the main thread
std::atomic<uint64_t> g_diceWuid[kSlots]{};
std::atomic<uint32_t> c_diceSet{0}, c_diceEnded{0}, c_diceLet{0};
void dice_add(uint64_t w) {
    if (!w) return;
    for (auto& s : g_diceWuid) { uint64_t z = 0; if (s.compare_exchange_strong(z, w)) return; }
}
void dice_remove(uint64_t w) {
    if (!w) return;
    for (auto& s : g_diceWuid) { uint64_t x = w; if (s.compare_exchange_strong(x, 0)) return; }
}
bool dice_ordered(uint64_t w) {
    for (const auto& s : g_diceWuid) if (s.load(std::memory_order_relaxed) == w) return true;
    return false;
}
void slot_remove(uint64_t w) {
    if (!w) return;
    for (auto& s : g_heldWuid) { uint64_t x = w; if (s.compare_exchange_strong(x, 0)) { g_heldN.fetch_sub(1); return; } }
}
// WO-233 (w233_talk_tail): the copies whose conversation ended in the last kTailS -- their own schedule is still refused (any thread reads)
std::atomic<uint64_t> g_tailWuid[kSlots]{};
std::atomic<int64_t> g_tailUntilMs[kSlots]{};
std::atomic<int> g_tailN{0};
std::atomic<uint32_t> c_tailSet{0}, c_tailRefused{0}, c_tailFull{0};
int64_t now_ms() { return static_cast<int64_t>(npcdrive::now_s() * 1000.0); }
void tail_add(uint64_t w, const char* name) {
    if (!w || !wo225::on(wo225::kBitW233TalkTail) || wo225::role() != 2) return;   // the joiner's copies only: the host's NPCs are its own
    const int64_t until = now_ms() + static_cast<int64_t>(kTailS * 1000.0);
    for (int i = 0; i < kSlots; ++i) if (g_tailWuid[i].load() == w) { g_tailUntilMs[i].store(until); return; }
    for (int i = 0; i < kSlots; ++i) {
        uint64_t z = 0;
        if (g_tailWuid[i].compare_exchange_strong(z, w)) {
            g_tailUntilMs[i].store(until); g_tailN.fetch_add(1);
            const uint32_t k = c_tailSet.fetch_add(1, std::memory_order_relaxed) + 1;
            if (k <= 40 || k % 200 == 0)
                logf("W233-TALKTAIL npc=%s its conversation here ended: its own schedule stays refused for %.0f s more (the copy's scene may still "
                     "run, and the game pauses it again then) [n=%u]", name, kTailS, k);
            return;
        }
    }
    c_tailFull.fetch_add(1, std::memory_order_relaxed);
}
bool in_tail(uint64_t w) {
    if (g_tailN.load(std::memory_order_relaxed) <= 0) return false;
    for (int i = 0; i < kSlots; ++i) {
        if (g_tailWuid[i].load(std::memory_order_relaxed) != w) continue;
        if (now_ms() < g_tailUntilMs[i].load(std::memory_order_relaxed) && wo225::on(wo225::kBitW233TalkTail)) return true;
        uint64_t x = w;
        if (g_tailWuid[i].compare_exchange_strong(x, 0)) g_tailN.fetch_sub(1);   // its time is over
        return false;
    }
    return false;
}
void tail_remove(uint64_t w) {
    if (!w) return;
    for (auto& s : g_tailWuid) { uint64_t x = w; if (s.compare_exchange_strong(x, 0)) { g_tailN.fetch_sub(1); return; } }
}
std::unordered_map<std::string, Held> g_byName;   // lower-case name; main thread
std::unordered_map<uint32_t, std::string> g_byEid;
std::atomic<uint32_t> c_set{0}, c_renewed{0}, c_released{0}, c_lapsed{0};
std::atomic<uint32_t> c_lane[static_cast<int>(Lane::Count)]{};
const char* const kLaneNames[] = {"owner", "rows", "seat", "brain_freeze", "order"};
static_assert(sizeof(kLaneNames) / sizeof(*kLaneNames) == static_cast<size_t>(Lane::Count), "a name for every lane");

std::string lower(const char* s) {
    std::string o(s ? s : "");
    for (auto& ch : o) ch = static_cast<char>(std::tolower(static_cast<unsigned char>(ch)));
    return o;
}

void drop(std::unordered_map<std::string, Held>::iterator it, const char* why, double now) {
    logf("WO221-TALK npc=%s released after %.1f s (%s) -- the mod's lanes ask of it again", it->first.c_str(), now - it->second.since, why);
    if (it->second.eid) g_byEid.erase(it->second.eid);
    if (it->second.dice) { dice_remove(it->second.wuid); c_diceEnded.fetch_add(1, std::memory_order_relaxed);
        logf("W232-DICE npc=%s: the host's dice order ends with its conversation's word -- its own schedule is refused again", it->first.c_str()); }
    slot_remove(it->second.wuid);
    g_byName.erase(it);
}

bool live(const std::string& key, Lane lane) {
    const auto it = g_byName.find(key);
    if (it == g_byName.end()) return false;
    const double now = npcdrive::now_s();
    if (now > it->second.until) { c_lapsed.fetch_add(1, std::memory_order_relaxed); drop(it, "its word lapsed: no end and no renewal", now); return false; }
    c_lane[static_cast<int>(lane)].fetch_add(1, std::memory_order_relaxed);
    return true;
}

uint8_t op(uint8_t opc, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    if (cap < 1 || opc != kOpTalk || len < 4) return wo163::kRBadRequest;
    auto answer = [&](uint8_t code) { out[0] = code; *outLen = 1; return wo163::kROk; };
    const bool on = body[1] != 0;
    const uint8_t nl = body[2];
    if (nl == 0 || nl > 63 || static_cast<size_t>(3 + nl) != len) return wo163::kRBadRequest;
    char name[64]{};
    std::memcpy(name, body + 3, nl);
    const std::string key = lower(name);
    const double now = npcdrive::now_s();
    const auto it = g_byName.find(key);
    if (!on) {
        if (it == g_byName.end()) return answer(kNotHeld);
        c_released.fetch_add(1, std::memory_order_relaxed);
        const uint64_t w = it->second.wuid;
        drop(it, "the conversation ended", now);
        tail_add(w, name);
        return answer(kReleased);
    }
    if (!wo221::on(wo221::kBitTalkHold)) return answer(kOff);
    if (it != g_byName.end()) { it->second.until = now + kLapseS; c_renewed.fetch_add(1, std::memory_order_relaxed); return answer(kHeld); }
    Held h;
    h.since = now; h.until = now + kLapseS; h.eid = hits::eid_of_name(name);
    if (h.eid) g_byEid[h.eid] = key;
    if (void* e = h.eid ? engine::entity_by_id(h.eid) : nullptr) h.wuid = actions::entity_wuid(e);
    slot_add(h.wuid);
    tail_remove(h.wuid);
    g_byName.emplace(key, h);
    c_set.fetch_add(1, std::memory_order_relaxed);
    logf("WO221-TALK npc=%s (id %u) is in a conversation here -- held: the owner's installs and queue drain, its hand / gait / one-shot rows and the "
         "seat rule ask nothing of it until the conversation ends", name, h.eid);
    return answer(kHeld);
}

int status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "held_now=%zu set=%u renewed=%u released=%u lapsed=%u own_schedule_requests_refused=%u stood_down: %s=%u %s=%u %s=%u %s=%u %s=%u"
                         " | w233_talk_tail=%d tails=%u tail_now=%d tail_refused=%u tail_full=%u",
                         g_byName.size(), c_set.load(), c_renewed.load(), c_released.load(), c_lapsed.load(), c_refusedReq.load(), kLaneNames[0], c_lane[0].load(),
                         kLaneNames[1], c_lane[1].load(), kLaneNames[2], c_lane[2].load(), kLaneNames[3], c_lane[3].load(), kLaneNames[4], c_lane[4].load(),
                         wo225::on(wo225::kBitW233TalkTail) ? 1 : 0, c_tailSet.load(), g_tailN.load(), c_tailRefused.load(), c_tailFull.load());
}

uint8_t dice_op(uint8_t opc, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    // body[0] is the op itself (wo203::handle passes the whole request, as op() above reads it): [op][on][nl][name]
    bool on = false;
    char name[64]{};
    if (cap < 1 || opc != kOpDiceOrder || !dice_body(body, len, &on, name)) return wo163::kRBadRequest;
    auto answer = [&](uint8_t code) { out[0] = code; *outLen = 1; return wo163::kROk; };
    const auto it = g_byName.find(lower(name));
    if (it == g_byName.end()) return answer(kNotHeld);
    if (!on) {
        if (it->second.dice) { it->second.dice = false; dice_remove(it->second.wuid); c_diceEnded.fetch_add(1, std::memory_order_relaxed);
            logf("W232-DICE npc=%s: the host's dice order ended (the game at the table is over) -- its own schedule is refused again", name); }
        return answer(kDiceEnded);
    }
    if (!wo228::on(wo228::kBitW232DiceNpc) || !wo221::on(wo221::kBitTalkHold)) return answer(kOff);
    if (!it->second.dice) {
        it->second.dice = true; dice_add(it->second.wuid); c_diceSet.fetch_add(1, std::memory_order_relaxed);
        logf("W232-DICE npc=%s (id %u): the host's dice order -- the table's own requests go through for this copy; every other request of "
             "its own schedule is still refused", name, it->second.eid);
    }
    return answer(kDiceSet);
}

int dice_status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "dice_orders_set=%u ended=%u table_requests_let_through=%u", c_diceSet.load(), c_diceEnded.load(), c_diceLet.load());
}

const bool kReg = wo203::reg_op(kOpTalk, &op) && wo221::add_status("talk_hold", &status);
const bool kRegDice = wo203::reg_op(kOpDiceOrder, &dice_op) && wo221::add_status("w232_dice_order", &dice_status);

} // namespace

bool any_held() { return g_heldN.load(std::memory_order_relaxed) > 0 || g_tailN.load(std::memory_order_relaxed) > 0; }

bool refuses_request(uint64_t npcWuid, const char* requester) {
    if (!npcWuid || !requester || !wo221::on(wo221::kBitTalkHold)) return false;
    bool held = false;
    for (const auto& s : g_heldWuid) if (s.load(std::memory_order_relaxed) == npcWuid) { held = true; break; }
    if (!held && std::strstr(requester, "(Base-SUBB)") && in_tail(npcWuid)) {   // WO-233: its conversation ended a moment ago
        const uint32_t k = c_tailRefused.fetch_add(1, std::memory_order_relaxed) + 1;
        if (k <= 40 || k % 200 == 0)
            logf("W233-TALKTAIL a copy's own schedule asked for a state change just after its conversation here (%.150s) -- refused the engine's "
                 "own way [n=%u]", requester, k);
        return true;
    }
    if (!held || !std::strstr(requester, "(Base-SUBB)")) return false;
    if (dice_ordered(npcWuid) && dice_table_request(requester)) {   // WO-232 3.A: the host's dice order -- the table's tree carries it out
        const uint32_t k = c_diceLet.fetch_add(1, std::memory_order_relaxed) + 1;
        if (k <= 20 || k % 200 == 0) logf("W232-DICE the table's own request of a copy under the host's dice order goes through (%.150s) [n=%u]", requester, k);
        return false;
    }
    const uint32_t k = c_refusedReq.fetch_add(1, std::memory_order_relaxed) + 1;
    if (k <= 40 || k % 200 == 0)
        logf("WO221-TALK a held copy's own schedule asked for a state change (%.150s) -- refused the engine's own way (-1: busy); its dialogue's "
             "requests go through [n=%u]", requester, k);
    return true;
}

bool holds(uint32_t eid, Lane lane) {
    if (g_byEid.empty() || !wo221::on(wo221::kBitTalkHold)) return false;
    const auto it = g_byEid.find(eid);
    return it != g_byEid.end() && live(it->second, lane);
}

bool holds_name(const char* name, Lane lane) {
    if (g_byName.empty() || !name || !wo221::on(wo221::kBitTalkHold)) return false;
    return live(lower(name), lane);
}

} // namespace kcdmp::talkhold
