// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-200: the pure rules of the two gates (wo200.cpp). Engine-free: native/tests/wo200_tests.cpp pins them.
//
// The standing rule: actions go to the authority; values come back. The host's world decides. The joiner's game shows, and asks; it never
// decides. These rules are where the native half applies it: which out-port pulses the joiner keeps quiet or sends as actions (Gate 1, the
// tap), and which quest nodes do not run on which machine (Gate 2, the node gate).
#pragma once
#include <cstdint>
#include <cstring>
#include <string>
#include <vector>

namespace kcdmp::wo200rules {

constexpr uint8_t kRoleUnknown = 0, kRoleHost = 1, kRoleJoiner = 2;

// The gate's class table: what a node IS, by its RTTI class (and a Function node's method).
enum class Kind : uint8_t {
    None = 0,
    Dialogue,         // C_DialogueNode, C_DialogueWrapper: a conversation's own node (its out-ports are the conversation's consequences)
    DialogueStarter,  // C_ForcedDialogueNode, C_FaderDialogueNode: a follow-on player dialogue a consequence starts
    Clock,            // C_Timer, C_TimeOfDayWatch: a clock that decides by itself
    Waiter,           // C_SceneFinishedWaiter: a consequence that arrives later (the departure's OnFinished, 48 s on)
    Behaviour,        // C_EnableBehavior (duels, tours, skirmishes, an NPC urging a dialogue)
    EntityContext,    // C_SetEntityContext, C_SetEntityContextPreset
    SchedulerLink,    // C_SchedulerLinkActivation
    Interrupt,        // C_AddInterruptConceptNode: NPCs_TeleportIngame / OnHorse on NPCs, PlayerAction_* on the player
    Function,         // C_Function / C_MemberFunction / C_EventFunction / C_EventMemberFunction: the method decides (Method)
    View,             // C_FocusCameraNode, C_DisplayTutorial, C_PlayTrackView: one player's own view
    RewardPlayer,     // C_AddReward, C_PlayerOutfitOverride: always the player
    BodyEffect,       // C_BuffEffect, C_ClothingPresetOverride, C_WeaponPresetOverride: whose body is the soul input's
    SceneStarter,     // WO-203 I.5: C_CutsceneHandler -- a scene (a fader, an in-game cutscene) a consequence starts; its AfterPlay starts the
                      // next conversation frames later, outside the pulse that queued it (the closure is carried there: Tap::ContinueLocal)
    PlayerSwitch,     // WO-228: C_PlayerSwitcherConceptNode -- the quest's own <SwitchPlayer> (the game's one player becomes another character)
    Count
};

const char* kind_name(Kind k);

// A Function node's method, by the last "::" segment of its MethodName.
enum class Method : uint8_t {
    Other = 0,
    Monologue,     // RequestMonologue: a bark or thought of a soul (Henry's own, 886 of 1,108)
    PlayerReward,  // CreatePlayerReward (rewards, createmoney_player), EquipPlayersItem, UnequipPlayersItem: always the player
    AddBuff,       // AddBuff: a buff on whose body the soul input names
    SetState,      // SetState (HealTo, set health): a soul's health / stamina / ... written
    Damage,        // TakeDamage (KillNpc), Revive: a soul's life
    Items,         // CreateItems, MoveItems (inventories: money when the library around it is a money one)
    PlayerHorse,   // WO-221 D.1: ReplacePlayerHorse -- the one "player's horse" of this game set (a purchase, a gift)
    KillSoul,      // WO-221 D.1: Kill -- gated only as the disposal of the old horse that follows a ReplacePlayerHorse
};

inline const char* last_segment(const char* name) {
    if (!name) return "";
    const char* best = name;
    for (const char* p = name; *p; ++p)
        if (p[0] == ':' && p[1] == ':') best = p + 2;
    return best;
}

inline Method method_kind(const char* methodName) {
    const char* s = last_segment(methodName);
    if (!std::strcmp(s, "RequestMonologue")) return Method::Monologue;
    if (!std::strcmp(s, "CreatePlayerReward") || !std::strcmp(s, "EquipPlayersItem") || !std::strcmp(s, "UnequipPlayersItem"))
        return Method::PlayerReward;
    if (!std::strcmp(s, "AddBuff")) return Method::AddBuff;
    if (!std::strcmp(s, "SetState")) return Method::SetState;
    if (!std::strcmp(s, "TakeDamage") || !std::strcmp(s, "Revive")) return Method::Damage;
    if (!std::strcmp(s, "CreateItems") || !std::strcmp(s, "MoveItems")) return Method::Items;
    if (!std::strcmp(s, "ReplacePlayerHorse")) return Method::PlayerHorse;
    if (!std::strcmp(s, "Kill")) return Method::KillSoul;
    return Method::Other;
}

// Who a node's soul inputs name: the local player, someone else (a copy, the partner's figure, an NPC), or nothing readable.
enum class Target : uint8_t { Unknown = 0, Player = 1, Other = 2 };

enum class Verdict : uint8_t {
    Run = 0,
    PuppetRefused,        // I.5: the joiner's graph runs no quest behaviour on a puppet (a host copy or the partner's figure)
    HostDialogue,         // I.2: in a replay's closure the host starts no follow-on player dialogue, no monologue, no urged dialogue
    HostView,             // I.2: in a replay's closure the host shows no focus camera, tutorial or track view
    TalkerOnlyHost,       // I.3: in a replay's closure the host's Henry gets no reward, money or body effect (the talker got it)
    TalkerOnlyJoiner,     // I.3: in a mirror of the host's own conversation the joiner's Henry gets none of these, nor its view
    JoinerStoryBark,      // WO-201 B7: the joiner's own quest logic starts no player monologue, dialogue, urged dialogue or focus camera
    HostScene,            // WO-203 I.5: in a replay's closure the host starts no fader or in-game scene (session C: its AfterPlay started the
                          // forced trialog for the host's Henry)
    JoinerKeepsHenry,     // WO-228: a joiner's own quest switches this game's player to no other character -- the stretch is the host's, and
                          // this game's quest never switched back (0.65.6 field, bench p1b-on1: the joiner stayed the other character)
    Count
};

const char* verdict_name(Verdict v);

// WO-203 I.5: what a C_CutsceneHandler's Execute would start, read from the handler (wo200.cpp read_handler): its state (WO-193: 0 idle,
// 1 queued, 2 ready, 3 playing, 4 ended, 5 finishing -- an enqueue is accepted at 0 only) and its configuration's cutscene class.
enum class Scene : uint8_t {
    Unknown = 0,   // a start whose scene is not read (no configuration yet: the first enqueue builds it; a class not resolved by RTTI)
    Player,        // a fader or an in-game cutscene: the player's own view, and its AfterPlay starts the next conversation
    Other,         // a rendered video (WO-179's own path), a track view, a text, skip-time, fast-travel or credits scene
    NoStart,       // the handler is busy: this input plays or finishes a scene already queued, or is an enqueue the engine refuses itself
};
constexpr int kHandlerStateMax = 5;
// May this Execute start a scene? Idle, or a state not read (-1) or not one the build has (fail closed: treated as a start).
inline bool handler_may_start(int state) { return state <= 0 || state > kHandlerStateMax; }

struct Cfg {
    bool joined = false;       // the joiner is in the host's world (role joiner only)
    bool puppets = true;       // joiner_no_puppet_quests
    bool hostClosure = true;   // s1_replay (the host's I.2 rules inside a replay's closure)
    bool route = true;         // s1_route (talker-only, both machines)
    bool storyBarks = true;    // WO-201 B7 joiner_no_story_barks (gate bit 8)
    bool talkOpen = false;     // WO-228 mp_w228_talk_open: inside a replay closure the host lets a conversation's wrapper open
    bool keepHenry = false;    // WO-228 mp_w228_keep_henry: a joiner's own quest switches its player to no other character
    bool sceneBoth = false;    // WO-230 mp_w230_scene_both: a scene a joiner's replayed step starts is started in the host's world (both play it)
    bool storyHost = false;    // WO-233 mp_w233_story_host: a story conversation a joiner's replayed step starts is played by the host's world
};

// Does the decision for this node need its soul inputs read? (Only then does the caller read them: a read runs the node's data inputs.)
inline bool needs_target(uint8_t role, Kind k, Method m, bool inClosure, bool mirrorTalker, const Cfg& c) {
    const bool soulKind = k == Kind::BodyEffect || k == Kind::Interrupt ||
                          (k == Kind::Function && (m == Method::AddBuff || m == Method::SetState || m == Method::Damage));
    // I.5's puppet kinds (the WO's list) plus a copy's health written by the joiner's graph (II.1: the host's value only)
    if (role == kRoleJoiner && c.joined && c.puppets &&
        (k == Kind::Behaviour || k == Kind::EntityContext || k == Kind::SchedulerLink || k == Kind::Interrupt ||
         (k == Kind::Function && (m == Method::SetState || m == Method::Damage))))
        return true;
    if (role == kRoleJoiner && c.joined && c.route && mirrorTalker && soulKind) return true;
    if (role == kRoleHost && inClosure && c.route && soulKind) return true;
    return false;
}

// The decision. `urgeParent`: a Behaviour node inside an UrgeADialog library (an NPC walks up and starts a dialogue with the player);
// `moneyParent`: an Items function inside a money library (MoveMoney_*, createmoney*); `scene`: a SceneStarter's read (WO-203 I.5).
//
// WO-228 (`wrapper`): a C_DialogueWrapper is the module around a conversation -- its own Execute is its awakening (the data input
// "Awake" a quest State feeds): that arms the conversation on its NPC (the speak trigger inside it) and starts nothing. What STARTS a
// conversation for a player is the dialogue node inside it (EnqueueDialogue, from the speak trigger, a wrapper's own trigger in-port,
// a scene's out-port -- never from Awake: 0 of 494 in the game's quest data). The 0.65.6 field: the joiner's step set a State, the
// host's replay refused the wrapper it wakes, and the host could not talk to that NPC at all while every later step of the joiner's
// was "not loaded" there. With talkOpen the wrapper runs; the dialogue nodes inside it stay refused in the closure as before.
//
// WO-230 (`sceneBoth`, `sceneEffect`): there is one scene and it is the host's world's. The 0.66.5 field: the joiner's step queued an
// in-game cutscene; the host's replay of that step left the scene's handler out (HostScene), so the host's world never placed or dressed
// the scene's people and the joiner's cutscene had nobody in it. With sceneBoth the handler runs in the closure -- the host's own
// handler, in its own queue, on the engine's main thread (the replay's) -- whatever kind of scene it is (the configuration of a handler
// that never queued anything is not built yet: "unknown" is the usual read of a first start, no reason to refuse). The follow-on
// conversation its out-ports start stays the talker's (HostDialogue, as before: the host listens), rewards and money stay the talker's;
// what the scene does to the player's body (`sceneEffect`: a body effect on the player from a scene's own out-port, or in the module
// of a scene this closure started -- hunger and tiredness filled at its start, the wash and the healing at its end) reaches the host's
// Henry too: he is in that scene.
inline Verdict decide(uint8_t role, Kind k, Method m, Target t, bool inClosure, bool mirrorTalker, bool urgeParent, bool moneyParent,
                      const Cfg& c, Scene scene = Scene::Unknown, bool wrapper = false, bool sceneEffect = false, bool storyLed = false,
                      bool ledOut = false, bool mirrorLed = false) {
    if (k == Kind::None) return Verdict::Run;
    const bool playerBody = (k == Kind::BodyEffect || k == Kind::Interrupt ||
                             (k == Kind::Function && (m == Method::AddBuff || m == Method::SetState || m == Method::Damage))) && t == Target::Player;
    const bool alwaysPlayer = k == Kind::RewardPlayer || (k == Kind::Function && m == Method::PlayerReward) ||
                              (k == Kind::Function && m == Method::Items && moneyParent);
    if (role == kRoleJoiner && c.joined) {
        // WO-228: the other-character stretch is the host's; this game shows its scenes and listens, as Henry
        if (k == Kind::PlayerSwitch) return c.keepHenry ? Verdict::JoinerKeepsHenry : Verdict::Run;
        // I.5 first: a quest behaviour on a puppet never runs here, whatever started it (the WO's list: behaviours -- duels, tours,
        // skirmishes --, entity contexts, scheduler links, the teleport interrupts, KillNpc's damage), nor a health written into a copy
        // (II.1: the host's value). The joiner's own Henry is not a puppet. A copy's looks (clothing / weapon presets, buffs) are not
        // refused: no host value replaces them yet (a listed gap) and the mirrored quest state gives them as the host's world does.
        if (c.puppets) {
            const bool puppetKind = k == Kind::Behaviour || k == Kind::EntityContext || k == Kind::SchedulerLink || k == Kind::Interrupt ||
                                    (k == Kind::Function && (m == Method::SetState || m == Method::Damage));
            if (puppetKind && t != Target::Player) return Verdict::PuppetRefused;
        }
        // I.3 on the joiner: the host's own conversation's consequences, mirrored here, reach the host's Henry only.
        // WO-233 item 5 (`mirrorLed`): but a conversation this joiner leads in the host's world gives him its rewards and money (the
        // leader's); its body effects stay the host's Henry's (he is the one in it)
        if (c.route && mirrorTalker) {
            if (alwaysPlayer && mirrorLed && c.storyHost) return Verdict::Run;
            if (alwaysPlayer || playerBody) return Verdict::TalkerOnlyJoiner;
            if (k == Kind::DialogueStarter || k == Kind::View || (k == Kind::Function && m == Method::Monologue))
                return Verdict::TalkerOnlyJoiner;
        }
        return Verdict::Run;
    }
    // WO-233 item 5 (`ledOut`: the led conversation's own out-ports in the host's world): its rewards and money are the leader's -- not
    // the host's Henry's (the joiner's game gives them, `mirrorLed` above); quest items, codex and body effects run here as in any talk
    if (role == kRoleHost && ledOut && c.storyHost && c.route && alwaysPlayer) return Verdict::TalkerOnlyHost;
    if (role == kRoleHost && inClosure) {
        if (c.hostClosure) {
            // WO-203 I.5: a dialogue or dialogue-wrapper node executed in the closure starts a follow-on conversation for the host's Henry
            // (the replay's own source node is not executed: its out-port is fired directly, so the replay itself runs)
            const bool opens = k == Kind::Dialogue && wrapper && c.talkOpen;   // WO-228: the wrapper's awakening is no start
            // WO-233 (storyHost, `storyLed`: the forced or fader dialogue node of a story module, reached in a joiner's replayed step): the
            // host's world plays it, with the host's Henry and its own people; the joiner leads it (his answers) and his own copy never starts
            if (k == Kind::DialogueStarter && c.storyHost && storyLed) return Verdict::Run;
            if (k == Kind::DialogueStarter || (k == Kind::Dialogue && !opens) || (k == Kind::Function && m == Method::Monologue) ||
                (k == Kind::Behaviour && urgeParent))
                return Verdict::HostDialogue;
            // WO-203 I.5 (session C's hijack): a fader or in-game scene the replay would start for the host's Henry; a scene not read is
            // refused too (fail closed). A rendered video stays WO-179's; a busy handler's input is the host's own scene's.
            // WO-230: with sceneBoth the scene is the host's world's to start -- it runs (see above).
            if (k == Kind::SceneStarter && (scene == Scene::Player || scene == Scene::Unknown) && !c.sceneBoth) return Verdict::HostScene;
            if (k == Kind::View) return Verdict::HostView;
        }
        if (c.route && playerBody && !alwaysPlayer && c.sceneBoth && sceneEffect) return Verdict::Run;   // WO-230: the scene's own effect
        if (c.route && (alwaysPlayer || playerBody)) return Verdict::TalkerOnlyHost;
    }
    return Verdict::Run;
}

// WO-233 item 5: the game's codex rewards are AddReward nodes with "codex" in their name (quest data: 228 of the 242 whose only rewards are
// codex perks; the other 14 have generic names and stay the leader's alone; 2 named openCodex... also give experience, which goes to both)
inline bool codex_reward_name(const char* path) {
    if (!path) return false;
    const char* d = std::strrchr(path, '.');
    const char* tl = d ? d + 1 : path;
    for (const char* p = tl; p[0] && p[1] && p[2] && p[3] && p[4]; ++p) {
        bool m = true;
        for (int i = 0; i < 5 && m; ++i) m = (p[i] | 0x20) == "codex"[i];
        if (m) return true;
    }
    return false;
}

// WO-233 item 5, the chosen lines: the leader's job "<dialogue> <sequence> <target> <npc,npc|->". target: one of the talk's NPCs, "-" = the
// line names no role (every NPC of the talk gets the change, as in the host's world), "?" = a role not known (the speech XP only).
struct LineJob { std::string dialogue, sequence, target; std::vector<std::string> npcs; };
inline bool line_job(const std::string& s, LineJob* j) {
    const size_t a = s.find(' ');
    const size_t b = a == std::string::npos ? a : s.find(' ', a + 1);
    const size_t c = b == std::string::npos ? b : s.find(' ', b + 1);
    if (c == std::string::npos || s.find(' ', c + 1) != std::string::npos) return false;
    j->dialogue = s.substr(0, a);
    j->sequence = s.substr(a + 1, b - a - 1);
    j->target = s.substr(b + 1, c - b - 1);
    const std::string list = s.substr(c + 1);
    if (j->dialogue.find('.') == std::string::npos || j->sequence.empty() || j->sequence.find('.') != std::string::npos || j->target.empty() ||
        list.empty())
        return false;
    j->npcs.clear();
    if (list != "-") {
        size_t p = 0;
        while (p <= list.size()) {
            const size_t q = list.find(',', p);
            const std::string one = list.substr(p, q == std::string::npos ? std::string::npos : q - p);
            if (one.empty() || j->npcs.size() >= 8) return false;
            j->npcs.push_back(one);
            if (q == std::string::npos) break;
            p = q + 1;
        }
    }
    if (j->target == "-" || j->target == "?") return true;
    for (const std::string& n : j->npcs)
        if (n == j->target) return true;
    return false;   // a named target is one of the talk's NPCs
}

// WO-221 D.1 (mp_own_horse): the game has one player and so one "player's horse": the quest graph of a purchase or a gift sets it
// (ReplacePlayerHorse) and, when the player had one, disposes of the old horse (Kill, the body hidden). Run for the wrong player that
// takes his partner's new horse for his own and kills his own horse. So where a conversation is not this machine's player's -- the
// host inside a joiner's replay closure, the joiner inside its mirror of the host's own conversation -- the node is passed through:
// not run, its OnExec pulsed, so the rest of the purchase (the horse leaves the trader, the quest goes on) happens as it does alone.
// The Kill that follows in the same library instance, while that pulse runs, is passed through the same way.
enum class HorsePass : uint8_t { No = 0, Replace, Kill };
inline HorsePass horse_pass(uint8_t role, Kind k, Method m, bool inClosure, bool mirrorTalker, bool joined, bool passInFlight, bool sameParent,
                            bool on) {
    if (!on || k != Kind::Function) return HorsePass::No;
    const bool partners = (role == kRoleHost && inClosure) || (role == kRoleJoiner && joined && mirrorTalker);
    if (m == Method::PlayerHorse && partners) return HorsePass::Replace;
    if (m == Method::KillSoul && passInFlight && sameParent) return HorsePass::Kill;
    return HorsePass::No;
}

// Gate 1 (the tap) on the joiner: a clock's out-port fire is dropped (I.4); a dialogue node's is recorded (I.1) and runs here too.
// ContinueLocal (WO-203 I.5): a scene handler a closure started pulses its out-ports (OnQueued, BeforePlay, AfterPlay, OnFinished) frames
// later; the pulse re-enters that closure for the node gate only -- nothing is captured, nothing goes to the host, no State change is marked.
enum class Tap : uint8_t { Pass = 0, QuietDrop, Capture, Continue, ContinueLocal };
inline Tap tap(uint8_t role, Kind ownerKind, bool joined, bool quietClocks, bool capture, bool markedInClosure, bool inClosure) {
    if (role == kRoleJoiner && joined && quietClocks && ownerKind == Kind::Clock) return Tap::QuietDrop;
    // a conversation's node (a forced or fader dialogue is one too): the host marks its own talks as well (I.3's mirror rule)
    if ((ownerKind == Kind::Dialogue || ownerKind == Kind::DialogueStarter) && capture && !inClosure) return Tap::Capture;
    if (ownerKind == Kind::Waiter && markedInClosure && !inClosure) return Tap::Continue;
    if (ownerKind == Kind::SceneStarter && markedInClosure && !inClosure) return Tap::ContinueLocal;
    return Tap::Pass;
}

// The closure's life (the WO's 5 minutes): a waiter enqueued inside a closure continues it when it finishes within this.
constexpr uint64_t kClosureTtlMs = 5ull * 60 * 1000;
// A dropped clock fire is logged once per clock per this long (a watch that keeps firing inside its window).
constexpr uint64_t kQuietLogEveryMs = 60ull * 1000;

// Closure ids: the host's replays carry the joiner's id (< 2^31); local captures are marked with the high bit.
constexpr uint32_t kLocalClosureBit = 0x80000000u;
inline bool closure_is_local(uint32_t id) { return (id & kLocalClosureBit) != 0; }
// WO-233 Phase 2 item 5: a capture of the led conversation's out-ports in the host's world (the conversation a joiner's step started, played
// by the host's world) carries this bit too -- through the change records to the joiner, whose game then gives the leader its rewards.
constexpr uint32_t kLedClosureBit = 0x40000000u;
inline bool closure_is_led(uint32_t id) { return (id & (kLocalClosureBit | kLedClosureBit)) == (kLocalClosureBit | kLedClosureBit); }

// WO-203 I.5: the closure the node gate sees -- the thread's own (a capture, a replay, a waiter's continuation), else the one a scene's
// out-port carries (Tap::ContinueLocal). Only the gate sees a carry: wo137's State marks and the tap's own decisions keep the thread's own.
inline uint32_t gate_closure(uint32_t closure, uint32_t sceneCarry) { return closure ? closure : sceneCarry; }
inline bool own_chain(uint32_t cid) { return cid != 0 && closure_is_local(cid); }            // WO-201 B7: his own conversation's chain
inline bool in_replay_closure(uint32_t cid) { return cid != 0 && !closure_is_local(cid); }   // the host's I.2 rules apply

// WO-230 Phase 2 (mp_w230_step_thread): a quest step that arrives while the quest log is telling an objective's change. The quest log
// walks the quest's compass marks for that change; taking a mark off the compass makes the game look at the areas again, and a second
// trigger of the same area then runs its whole step INSIDE the first one's walk -- its own walk takes entries out of the tree the first
// is standing in (the crash at GUIModule's quest log). The second step waits until the first telling is done: `on` the switch,
// `logDepth` the quest log's listener calls on this thread's stack, `queued` the steps already waiting on this thread.
constexpr int kStepWaitMax = 16;
inline bool step_waits(bool on, int logDepth, int queued) { return on && logDepth > 0 && queued >= 0 && queued < kStepWaitMax; }
// The waiting steps run when nothing of the quest log's telling and no quest step is on this thread's stack any more.
inline bool steps_run_now(int logDepth, int pulseDepth, int queued) { return logDepth == 0 && pulseDepth == 0 && queued > 0; }

// WO-231 Phase 2 (mp_w231_entry_counts): a story place counts as entered when either player walks in. An area trigger's four ports, as
// two pairs (OnEnter/OnLeave = pair 0, OnAllEnter/OnAllLeave = pair 1); any other port is none of them.
enum class Entry : uint8_t { None = 0, Enter, Leave };
inline Entry entry_kind(const char* pn, int* pair) {
    if (pair) *pair = 0;
    if (!pn) return Entry::None;
    auto eq = [](const char* a, const char* b) { for (; *a && *b; ++a, ++b) { char x = *a, y = *b; if (x >= 'A' && x <= 'Z') x = static_cast<char>(x + 32);
        if (y >= 'A' && y <= 'Z') y = static_cast<char>(y + 32); if (x != y) return false; } return *a == *b; };
    if (eq(pn, "OnEnter")) return Entry::Enter;
    if (eq(pn, "OnLeave")) return Entry::Leave;
    if (eq(pn, "OnAllEnter")) { if (pair) *pair = 1; return Entry::Enter; }
    if (eq(pn, "OnAllLeave")) { if (pair) *pair = 1; return Entry::Leave; }
    return Entry::None;
}
// The two players are one party. What one pulse does to the party's place (host = the host's own pulse in his world; else the joiner's
// entry or leave, sent from his world): Run = the host's world runs the port now; Drop = it does not (the party's state is unchanged);
// Dup = nothing changes (the joiner said the same twice).
enum class PartyAct : uint8_t { Run = 0, Drop, Dup };
inline PartyAct party_step(bool host, Entry e, bool* hostIn, bool* joinerIn) {
    bool& mine = host ? *hostIn : *joinerIn;
    const bool other = host ? *joinerIn : *hostIn;
    if (e == Entry::Enter) {
        if (!host && mine) return PartyAct::Dup;
        mine = true;
        return other ? PartyAct::Drop : PartyAct::Run;   // the partner already inside: the party entered once
    }
    if (e == Entry::Leave) {
        if (!host && !mine) return PartyAct::Dup;
        mine = false;
        return other ? PartyAct::Drop : PartyAct::Run;   // the partner still inside: the party has not left
    }
    return PartyAct::Run;
}
// C_UIQuestLog's objective listener has no export and no vftable slot (it is handed to each objective as a callback): it is found by
// its own first 61 bytes, the two RIP-relative operands left open, and only when exactly one function of GUIModule's code matches.
inline constexpr uint8_t kQuestLogSig[61] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x6C, 0x24, 0x10, 0x48, 0x89, 0x74, 0x24, 0x18, 0x57, 0x48, 0x83, 0xEC, 0x20,
    0x48, 0x8B, 0xF1, 0x49, 0x8B, 0xF9, 0x48, 0x8D, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x49, 0x8B, 0xE8, 0x8B, 0xDA, 0xE8, 0x00,
    0x00, 0x00, 0x00, 0x83, 0xFB, 0x02, 0x74, 0x27, 0x83, 0xFB, 0xFF, 0x7E, 0x1D, 0x83, 0xFB, 0x05, 0x7D, 0x18, 0x48, 0x8B,
    0xD7,
};
inline bool quest_log_sig_open(size_t i) { return (i >= 29 && i <= 32) || (i >= 39 && i <= 42); }
inline bool quest_log_sig_at(const uint8_t* p) {
    for (size_t i = 0; i < sizeof kQuestLogSig; ++i)
        if (!quest_log_sig_open(i) && p[i] != kQuestLogSig[i]) return false;
    return true;
}

// WO-203 I.5: a C_CutsceneHandler's closure mark after the gate's decision. A scene started inside a closure carries it to the scene's
// out-ports; a start outside any closure, or a refused one, leaves none (the handler's next scene is not that closure's); a busy handler's
// input keeps the mark of the scene it belongs to.
enum class SceneMark : uint8_t { Keep = 0, Mark, Forget };
inline SceneMark scene_mark(uint32_t cid, Scene s, Verdict v) {
    if (s == Scene::NoStart) return SceneMark::Keep;
    if (v != Verdict::Run || cid == 0) return SceneMark::Forget;
    return SceneMark::Mark;
}

// WO-230: the module a node's path lies in ("a.b.c.node" -> "a.b.c"), and whether a node lies in a scene's module (the same module
// or one inside it).
inline size_t module_len(const char* path) {
    if (!path) return 0;
    const char* last = std::strrchr(path, '.');
    return last ? static_cast<size_t>(last - path) : 0;
}
inline bool in_scene_module(const char* nodePath, const char* sceneModule) {
    if (!nodePath || !sceneModule || !*sceneModule) return false;
    const size_t n = std::strlen(sceneModule);
    return std::strncmp(nodePath, sceneModule, n) == 0 && nodePath[n] == '.';
}

// WO-203 I.5: the refusals logged past the 4,096-entry cap (it hid session C's five): a conversation or a scene kept from starting on this
// machine, at most once per node per kStoryLogEveryMs. Routine refusals (barks, puppets, views, rewards) keep the cap.
constexpr uint64_t kStoryLogEveryMs = 10ull * 1000;
inline bool always_logged(Verdict v, Kind k) {
    if (v == Verdict::JoinerKeepsHenry) return true;   // WO-228: every refused switch of the player is said
    return (v == Verdict::JoinerStoryBark || v == Verdict::HostDialogue || v == Verdict::HostScene) &&
           (k == Kind::DialogueStarter || k == Kind::SceneStarter || k == Kind::Dialogue);
}
inline bool log_due(uint64_t last, uint64_t now, uint64_t every) { return last == 0 || now - last >= every; }

// Name tests on a parent module's instance name (library instances keep their library's name, lower- or mixed-case).
inline bool icontains(const char* s, const char* sub) {
    if (!s || !sub || !*sub) return false;
    const size_t n = std::strlen(sub);
    for (; *s; ++s) {
        size_t i = 0;
        for (; i < n && s[i]; ++i) {
            char a = s[i], b = sub[i];
            if (a >= 'A' && a <= 'Z') a = static_cast<char>(a - 'A' + 'a');
            if (b >= 'A' && b <= 'Z') b = static_cast<char>(b - 'A' + 'a');
            if (a != b) break;
        }
        if (i == n) return true;
    }
    return false;
}
inline bool is_urge_parent(const char* parentName) { return icontains(parentName, "urgeadialog"); }
// WO-201 B7: the player's own interaction monologues (the coal-sack and cart searches: interactiontrigger_monologonplayer_*) stay his.
inline bool is_interaction_parent(const char* parentName) {
    return icontains(parentName, "interactiontrigger") || icontains(parentName, "monologonplayer");
}

// WO-201 B7: does this node start something the story says to the player -- a monologue, a forced / fader dialogue, an NPC urging a
// dialogue, a focus camera? (Needs the parent's name only for a Behaviour.)
inline bool story_starter(Kind k, Method m) {
    return k == Kind::DialogueStarter || k == Kind::View || k == Kind::Behaviour || (k == Kind::Function && m == Method::Monologue);
}

// WO-201 B7, on the joiner in the host's world, after decide() said Run: the host's world decides whether the party strays, who is
// greeted, who is urged to talk -- his own logic starts none of it. Kept: a chain that began in his own conversation (a local closure:
// the tap marked it from his dialogue node's pulse), and his own interaction monologues.
inline bool joiner_story_bark(uint8_t role, Kind k, Method m, bool urgeParent, bool ownChain, bool interactionParent, const Cfg& c) {
    if (role != kRoleJoiner || !c.joined || !c.storyBarks) return false;
    if (!story_starter(k, m)) return false;
    if (k == Kind::Behaviour && !urgeParent) return false;   // other behaviours are I.5's (puppets) or his own
    if (ownChain || interactionParent) return false;
    return true;
}
inline bool is_money_parent(const char* parentName) { return icontains(parentName, "money"); }

// A soul-typed port, by its rttr type name ("wh::rpgmodule::I_Soul*", "wh::rpgmodule::Souls", ...).
inline bool is_soul_type(const char* typeName) {
    return icontains(typeName, "I_Soul") || icontains(typeName, "::Souls") || icontains(typeName, "C_Soul");
}

inline const char* kind_name(Kind k) {
    switch (k) {
        case Kind::Dialogue: return "Dialogue";
        case Kind::DialogueStarter: return "DialogueStarter";
        case Kind::Clock: return "Clock";
        case Kind::Waiter: return "Waiter";
        case Kind::Behaviour: return "Behaviour";
        case Kind::EntityContext: return "EntityContext";
        case Kind::SchedulerLink: return "SchedulerLink";
        case Kind::Interrupt: return "Interrupt";
        case Kind::Function: return "Function";
        case Kind::View: return "View";
        case Kind::RewardPlayer: return "RewardPlayer";
        case Kind::BodyEffect: return "BodyEffect";
        case Kind::SceneStarter: return "SceneStarter";
        case Kind::PlayerSwitch: return "PlayerSwitch";
        default: return "None";
    }
}

inline const char* scene_name(Scene s) {
    switch (s) {
        case Scene::Player: return "fader-or-ingame";
        case Scene::Other: return "other";
        case Scene::NoStart: return "busy";
        default: return "unknown";
    }
}

inline const char* verdict_name(Verdict v) {
    switch (v) {
        case Verdict::PuppetRefused: return "puppet";
        case Verdict::HostDialogue: return "host-dialogue";
        case Verdict::HostView: return "host-view";
        case Verdict::TalkerOnlyHost: return "talker-only-host";
        case Verdict::TalkerOnlyJoiner: return "talker-only-joiner";
        case Verdict::JoinerStoryBark: return "joiner-story";
        case Verdict::HostScene: return "host-scene";
        case Verdict::JoinerKeepsHenry: return "joiner-keeps-henry";
        default: return "run";
    }
}

} // namespace kcdmp::wo200rules
