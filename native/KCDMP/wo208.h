// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-208 -- one owner per copy, the joiner's own defence, the conversation's remaining failures (docs/WO-208-findings.md). The native
// half; the pure rules are wo208_rules.h, the agent's half GameBridge.Wo208*.cs.
//   C.2 mp_conv_cam_player_view: a talk whose dialogue cameras never take over sends the starter's own view (wo203_cam.cpp asks on()).
//
// Pipe ops in the WO-163 family (0x2B -> 0xAC), registered through wo203.h's registry (numbers 130..139 are WO-208's), main thread:
//   130 Config [bits:4] -> [bits:4]   wo208_rules.h kBit* (a bit the bench's twin names in KCDMP_TEST_W208_OFF stays off)
//   131 Status -> text
//   132 StreamRead [max:1] -> [count:1] count x ([nameLen:1][name][cm:1][nsc:1] nsc x 34-byte scope)   (A.2, the host: its NPCs' two scopes)
//   133 StreamIn [n:1] n x ([eid:4][cm:1][nsc:1] nsc x 34-byte scope) -> [n:1]                         (A.2, the joiner: kept for the owner)
#pragma once
#include <cstdint>
#include <string>

namespace kcdmp::wo208 {

constexpr uint8_t kOpConfig = 130, kOpStatus = 131, kOpStreamRead = 132, kOpStreamIn = 133;
// WO-210 (the owner's data lives here): 140 the asks the agent does the game's way, 141 the host's stream forgets bodies (sent again)
constexpr uint8_t kOpW210Asks = 140, kOpW210StreamForget = 141;
// PR11 30 stage 2: 150 the joiner's duel copies as states with their position, 151 the host's NPC in a partner's duel (on/off by name)
constexpr uint8_t kOpPr11DuelRead = 240, kOpPr11RemoteDuel = 241, kOpPr11TakeVerdict = 242;
// PR11 32 ("the brain goes where the fight is"): 153 the host takes one duel frame of a partner (his copy's own actions to replay on its
// NPC) and answers the NPCs it took back itself (the host player's aggro); 154 the joiner: the host took this copy back -- end its duel now
constexpr uint8_t kOpPr11RemoteFrame = 243, kOpPr11DuelRelease = 244;
// The per-body tail PR11 32 adds to every op 150 body: [flags:1 bit0 block][guardZone:1][guardStance:1][atkZone:1][hpPct:1][rsv:1]
constexpr size_t kPr11DuelExt = 6;

bool on(uint32_t bit);   // wo208_rules.h kBit*: the agent's word, less the bench twin's
int status(char* out, int n);
// A.1 the probe (the bench only, KCDMP_TEST_W208_PROBE + KCDMP_TEST_W208_FEED / _FEED_HOST in the games' environment): this copy is the
// probe's -- every other writer leaves it alone (any thread; false when no probe runs).
// WO-210 0.3: an owned copy's host NPC FullBody as the owner last applied it (the probe's "hf"); false when not owned or unknown
bool host_fullbody(uint32_t eid, uint8_t* cls, uint32_t* frag);
// WO-226 Phase 2 (research, read-only): the same with the host action's priority, flags and status as the stream gave them
bool host_fullbody_more(uint32_t eid, int32_t* prio, uint32_t* flags, uint32_t* status);
bool probe_owned(uint32_t eid);
// WO-221 C.1: the family of the host NPC's FullBody state as the owner last had it (wo208_rules.h Fam), 0xFF when the owner has no
// word for this copy. Main thread.
uint8_t host_family(uint32_t eid);
// WO-216 F.4 / G (main thread): the host's combat row for an owned copy, played by the owner -- the row's own fragment queued the game's
// way (ghost_swing), the owner's own full-body action retired before it, and the full body held for the row (nothing of the owner's
// installed, withdrawn or reseated over it) -- never refused as "owner-owns" (WO-214 D.2). The result is the swing's.
int owner_play_row(uint32_t eid, const char* spec);   // rttr::SwingResult as an int
int owner_rows_status(char* out, int n);
// PR11 30 (main thread): an ask for the agent (op 140): kind 2 = the copy's local duel starts (its brain resumed), 3 = it ends
void pr11_push_ask(uint8_t kind, const std::string& name);
constexpr uint8_t kPr11AskDuelOn = 226, kPr11AskDuelOff = 227;   // 0.65 merge: 2 and 3 are upstream's posture-late and dormant
// PR11 30 (main thread): the copies in a local duel -- the owner installs nothing on them (their own brain animates them)
void pr11_set_duel(uint32_t eid, bool on);
bool pr11_in_duel(uint32_t eid);
// PR11 30 stage 2 (any thread): this engine's verdict (1 hit, 2 blocked, 3 perfect, 4 broken) on the local player's blow on a duel copy
void pr11_note_duel_verdict(uint32_t eid, uint8_t outcome);
// PR11 30 stage 2 (host, main thread): its NPC is driven by a partner's local duel
bool pr11_remote_duel(uint32_t eid);
// PR11 32 (host, any thread): the host player's own blow landed on this NPC (the hit hook) -- a partner's duel with it ends, the aggro is his
void pr11_note_host_blow(uint32_t victimEid);
// PR11 32 (joiner, main thread): the host took this duel copy back (op 154) -- true once
bool pr11_release_take(uint32_t eid);
// PR11 32 (host, main thread, every frame): the partners' duels replayed on their NPCs
void pr11_remote_tick();
// PR11 33 (both, main thread): a duel NPC's brain kept in its fight -- never flees or surrenders, sees no crime (corpses, murders, a drawn
// weapon in a fistfight) -- the game's own per-soul contexts, set at the duel's start, and only those it wrote cleared at its end
void pr11_duel_mind(uint32_t eid, bool on, const char* who);
// PR11 33c (host, main thread): the NPC fights `targetEid` (the host player 0x7777 or a partner's figure) -- its logical target and the
// game's combat_forcedTarget pin, held 30 s after the last refresh; the tick lifts old pins
bool pr11_aggro_to(uint32_t eid, uint32_t targetEid, const char* why);
void pr11_aggro_tick(double now);
void pr11_host_blow_free(uint32_t victimEid);
constexpr uint8_t kOpPr11Aggro = 245;   // [op][src][nameLen][name] -> [r:1] 1 his now, 2 in his duel, 0 nothing
// PR11 34 (joiner): the host runs this fork (it answered the agent's hello) -- only then may a copy's brain fight here (a host on the
// original mod never takes the duel's frames: the copy and its NPC fight two fights). [op][on:1] -> [on:1]. Part of mp_w225_duel.
constexpr uint8_t kOpPr11HostOk = 246;
bool pr11_host_ok();
// PR11 37 (joiner): this player holds a weapon (the agent, from the mod's hand poll). [op][on:1] -> [on:1]. While it does, a duel copy's
// brain is given the game's combat_forceArmed (its weapon out, as the vanilla brain draws once an armed player attacks: this brain never
// learns of an armed assault, the blows are judged on the host); bare hands leave its fists alone. Cleared at the duel's end.
// Part of mp_w225_duel.
constexpr uint8_t kOpPr11PlayerArmed = 247;
void pr11_duel_armed_tick(uint32_t eid, const char* name);
// The same for the writers of a copy's COMBAT STATE (its engagement in the player's fight, its strike window, its opponent, its guard
// hold): only the bench's A.1 copy (driven "only from the recorded state"); with the owner on every copy they stay (the owner's rule 7:
// combat relations are read, never rewritten by it, and Part B needs the engagement and the strike window).
bool probe_only(uint32_t eid);
bool probe_owned_name(const char* name);
// probe_only by the NPC's name (a writer addressed by name).
bool probe_only_name(const char* name);
// F.1 (mp_target_in_fight, main thread): may the local player be written as this copy's opponent now? Only while the engine has the copy and
// the player in a skirmish fight (its own relation test, read-only); counted and told when not (site: who asked -- "wish", "strike").
bool target_player_ok(uint32_t copy, const char* site);   // the same, by the NPC's name (a writer addressed by name)
// WO-210 E.1 (main thread): target_player_ok's answer alone -- read-only, nothing counted, told or healed.
bool in_player_fight(uint32_t copy);
// A.2 with B (main thread): how much later than its row's arrival this copy's swing starts -- the owner applies the host's state one
// stream delay after it arrived; 0 for a copy the owner does not drive. WO-166 opens the copy's strike window that much later.
double owner_shift_s(uint32_t eid);
// WO-211 C.3 (main thread): an over-full copy reseated the clean way. 1 reseated, 2 not an owned copy, 3 too soon.
uint8_t overflow_reseat(uint32_t eid, const char* name, double everyS);

// WO-213 E.3: the owner's last check found this copy and its host NPC in a posture (sitting, lying, kneeling, working) -- the position
// writer leaves it where it sits. Main thread.
bool posture_holds(uint32_t eid);

// WO-215 (main thread): the watchdog's new outcomes -- [0] bases given by the ladder, [1] activities refused here (activity_missing events),
// [2] refused-rest checks, [3] dormant-host parks asked, [4] stale-ours reseats, [5] checks left to the NPC-state placement; and the copies
// missing their host's activity now
void w215_counters(uint32_t out[6], uint32_t* missingNow);

// WO-217 A.0 / 0.2 (main thread): the pieces wo217.cpp's attempt lines and seated-copy rule read
bool fragment_name_of(uint32_t eid, uint32_t frag, char* out, size_t n);   // the body's own mannequin name of a fragment
const char* pfam_text(uint8_t fam);                                          // wo210rules::PFam's name
bool pfam_is_posture(uint8_t fam);
// the context of an attempt's open: WO-141's activity for the body, its path, the neutral rule, the copy's distance from the local player and
// from the activity's object (-1: none)
void place_context(uint32_t eid, const char* name, char* act, size_t n, int* path, bool* neutral, float* dist, float* objDist);
// 0.2: the watchdog's newest word on a copy -- its host NPC seated (sitting or lying) and the copy in that posture; false: not owned
bool seat_state(uint32_t eid, bool* hostSeated, bool* copySeated);
double last_install_age_s(uint32_t eid);
// WO-217 0.2: the copy's own seat released the game's way (the agent's op-140 release: WO-160's stance reset), at most every 3 s
bool ask_release(uint32_t eid, const char* name);   // seconds since the owner last installed an action on this copy (1e9: never)

} // namespace kcdmp::wo208
