// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-200: engine-free checks of the two gates' rules (wo200_rules.h). Linked into KCDMP_NativeTests.
#include <cstdio>
#include <cstring>
#include <initializer_list>

#include "wo200_rules.h"
#include "hook_prologues.h"

using namespace kcdmp;

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)
} // namespace

int wo200_tests(int* passed) {
    using namespace wo200rules;
    Cfg on;   // everything on (the shipped defaults), the joiner in the host's world
    on.joined = true;
    Cfg notJoined = on; notJoined.joined = false;

    // ---- method names (the last "::" segment) ----
    WCHECK(method_kind("wh::xgenaimodule::RequestMonologue") == Method::Monologue, "RequestMonologue");
    WCHECK(method_kind("wh::entitymodule::CreatePlayerReward") == Method::PlayerReward, "CreatePlayerReward (rewards, createmoney_player)");
    WCHECK(method_kind("EquipPlayersItem") == Method::PlayerReward && method_kind("UnequipPlayersItem") == Method::PlayerReward, "player items");
    WCHECK(method_kind("wh::rpgmodule::AddBuff") == Method::AddBuff && method_kind("SetState") == Method::SetState, "body effects by soul");
    WCHECK(method_kind("TakeDamage") == Method::Damage && method_kind("Revive") == Method::Damage, "KillNpc's TakeDamage, Revive");
    WCHECK(method_kind("CreateItems") == Method::Items && method_kind("MoveItems") == Method::Items, "inventories");
    WCHECK(method_kind("math::boolean::Or") == Method::Other && method_kind("GetState") == Method::Other, "pure logic and reads run");
    WCHECK(method_kind(nullptr) == Method::Other && method_kind("") == Method::Other, "no name: other");

    // ---- WO-221 D.1: the one "player's horse" is set only for the player whose conversation it is ----
    WCHECK(method_kind("ReplacePlayerHorse") == Method::PlayerHorse && method_kind("wh::rpgmodule::Kill") == Method::KillSoul, "the horse methods");
    WCHECK(decide(kRoleHost, Kind::Function, Method::PlayerHorse, Target::Unknown, true, false, false, false, on) == Verdict::Run &&
           decide(kRoleHost, Kind::Function, Method::KillSoul, Target::Other, true, false, false, false, on) == Verdict::Run,
           "the gate's own decision leaves both alone (the horse rule passes them through, a Kill elsewhere runs)");
    WCHECK(horse_pass(kRoleHost, Kind::Function, Method::PlayerHorse, true, false, false, false, false, true) == HorsePass::Replace,
           "host, a joiner's replay closure: ReplacePlayerHorse is passed through");
    WCHECK(horse_pass(kRoleHost, Kind::Function, Method::PlayerHorse, false, false, false, false, false, true) == HorsePass::No,
           "host, its own conversation or quest: its own horse is set as alone");
    WCHECK(horse_pass(kRoleJoiner, Kind::Function, Method::PlayerHorse, false, true, true, false, false, true) == HorsePass::Replace,
           "joiner, the mirror of the host's own conversation: passed through");
    WCHECK(horse_pass(kRoleJoiner, Kind::Function, Method::PlayerHorse, false, false, true, false, false, true) == HorsePass::No &&
           horse_pass(kRoleJoiner, Kind::Function, Method::PlayerHorse, false, true, false, false, false, true) == HorsePass::No,
           "joiner, his own purchase (or not joined): his own game sets his horse");
    WCHECK(horse_pass(kRoleHost, Kind::Function, Method::KillSoul, true, false, false, true, true, true) == HorsePass::Kill,
           "the Kill of the same library instance while the pass runs: the old horse's disposal, passed through");
    WCHECK(horse_pass(kRoleHost, Kind::Function, Method::KillSoul, true, false, false, true, false, true) == HorsePass::No &&
           horse_pass(kRoleHost, Kind::Function, Method::KillSoul, true, false, false, false, true, true) == HorsePass::No,
           "any other Kill runs (another library; no pass in flight)");
    WCHECK(horse_pass(kRoleHost, Kind::Function, Method::PlayerHorse, true, false, false, false, false, false) == HorsePass::No &&
           horse_pass(kRoleHost, Kind::Behaviour, Method::PlayerHorse, true, false, false, false, false, true) == HorsePass::No,
           "the switch off (0.65.0), or not a function node: nothing is passed");

    // ---- I.5: no quest behaviours on puppets (the joiner in the host's world) ----
    for (Kind k : {Kind::Behaviour, Kind::EntityContext, Kind::SchedulerLink, Kind::Interrupt}) {
        WCHECK(decide(kRoleJoiner, k, Method::Other, Target::Other, false, false, false, false, on) == Verdict::PuppetRefused,
               "%s on a copy or the figure: refused on the joiner", kind_name(k));
        WCHECK(decide(kRoleJoiner, k, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::PuppetRefused,
               "%s on no readable soul: refused (the host decides NPCs)", kind_name(k));
        WCHECK(decide(kRoleJoiner, k, Method::Other, Target::Player, false, false, false, false, on) == Verdict::Run,
               "%s on the joiner's own Henry (PlayerAction_*, a player context): runs", kind_name(k));
        WCHECK(decide(kRoleJoiner, k, Method::Other, Target::Other, false, false, false, false, notJoined) == Verdict::Run,
               "%s: a joiner not in the host's world runs his own game", kind_name(k));
        WCHECK(decide(kRoleHost, k, Method::Other, Target::Other, false, false, false, false, on) == Verdict::Run,
               "%s on the host outside a closure: the host's world runs it", kind_name(k));
    }
    WCHECK(decide(kRoleJoiner, Kind::Function, Method::Damage, Target::Other, false, false, false, false, on) == Verdict::PuppetRefused,
           "KillNpc's TakeDamage on a copy: refused on the joiner (the host's world kills)");
    WCHECK(decide(kRoleJoiner, Kind::Function, Method::SetState, Target::Other, false, false, false, false, on) == Verdict::PuppetRefused,
           "a copy's health written by the joiner's graph: refused (II.1: values come from the host)");
    WCHECK(decide(kRoleJoiner, Kind::Function, Method::SetState, Target::Player, false, false, false, false, on) == Verdict::Run,
           "the joiner's own Henry's SetState: runs");
    WCHECK(decide(kRoleJoiner, Kind::Function, Method::AddBuff, Target::Other, false, false, false, false, on) == Verdict::Run,
           "a buff on a copy (its looks, no host value yet): runs as the mirrored quest state gives it");
    WCHECK(decide(kRoleJoiner, Kind::BodyEffect, Method::Other, Target::Other, false, false, false, false, on) == Verdict::Run,
           "a clothing / weapon preset on a copy: runs (a listed gap: no host value replaces it)");
    Cfg noPuppets = on; noPuppets.puppets = false;
    WCHECK(decide(kRoleJoiner, Kind::Behaviour, Method::Other, Target::Other, false, false, false, false, noPuppets) == Verdict::Run,
           "joiner_no_puppet_quests off: today's behaviour");
    WCHECK(decide(kRoleJoiner, Kind::Clock, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "a clock node executing (Start/Stop) is not the gate's: the tap keeps its fire quiet");
    WCHECK(decide(kRoleJoiner, Kind::Dialogue, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the joiner's dialogue nodes stay awake");

    // ---- I.2: in a replay's closure the host runs nothing its player didn't do ----
    WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, on) == Verdict::HostDialogue,
           "ForcedDialog / FaderDialog in the closure: not on the host");
    WCHECK(decide(kRoleHost, Kind::Function, Method::Monologue, Target::Unknown, true, false, false, false, on) == Verdict::HostDialogue,
           "RequestMonologue in the closure: not on the host");
    WCHECK(decide(kRoleHost, Kind::Behaviour, Method::Other, Target::Other, true, false, true, false, on) == Verdict::HostDialogue,
           "UrgeADialog (an NPC urging a dialogue) in the closure: not on the host");
    WCHECK(decide(kRoleHost, Kind::Behaviour, Method::Other, Target::Other, true, false, false, false, on) == Verdict::Run,
           "any other behaviour in the closure (the lords' tour): runs on the host");
    WCHECK(decide(kRoleHost, Kind::View, Method::Other, Target::Unknown, true, false, false, false, on) == Verdict::HostView,
           "FocusCam / DisplayTutorial / PlayTrackView in the closure: not on the host");
    WCHECK(decide(kRoleHost, Kind::View, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the host's own view outside a closure: runs");
    WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the host's own follow-on dialogue outside a closure: runs");
    Cfg noReplay = on; noReplay.hostClosure = false;
    WCHECK(decide(kRoleHost, Kind::View, Method::Other, Target::Unknown, true, false, false, false, noReplay) == Verdict::Run, "s1_replay's rules off");

    // ---- I.3: talker-only (rewards, money, body effects reach the talker) ----
    WCHECK(decide(kRoleHost, Kind::RewardPlayer, Method::Other, Target::Unknown, true, false, false, false, on) == Verdict::TalkerOnlyHost,
           "AddReward in the joiner's closure: not on the host's Henry");
    WCHECK(decide(kRoleHost, Kind::Function, Method::PlayerReward, Target::Unknown, true, false, false, false, on) == Verdict::TalkerOnlyHost,
           "CreatePlayerReward / createmoney_player: not on the host's Henry");
    WCHECK(decide(kRoleHost, Kind::Function, Method::Items, Target::Unknown, true, false, false, true, on) == Verdict::TalkerOnlyHost,
           "MoveMoney_* (a money library's MoveItems): not on the host");
    WCHECK(decide(kRoleHost, Kind::Function, Method::Items, Target::Unknown, true, false, false, false, on) == Verdict::Run,
           "a quest item's MoveItems (no money library): runs on the host -- quest items go to both");
    WCHECK(decide(kRoleHost, Kind::BodyEffect, Method::Other, Target::Player, true, false, false, false, on) == Verdict::TalkerOnlyHost,
           "a buff / outfit on the host's Henry from the joiner's talk: not run");
    WCHECK(decide(kRoleHost, Kind::BodyEffect, Method::Other, Target::Other, true, false, false, false, on) == Verdict::Run,
           "the same effect on an NPC (a drunk Semine): runs on the host");
    WCHECK(decide(kRoleHost, Kind::Interrupt, Method::Other, Target::Player, true, false, false, false, on) == Verdict::TalkerOnlyHost,
           "PlayerAction_* on the host's Henry from the joiner's talk: not run");
    WCHECK(decide(kRoleHost, Kind::RewardPlayer, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the host's own rewards outside a closure: his");
    Cfg noRoute = on; noRoute.route = false;
    WCHECK(decide(kRoleHost, Kind::RewardPlayer, Method::Other, Target::Unknown, true, false, false, false, noRoute) == Verdict::Run,
           "s1_route off: the host's Henry gets it too (today's behaviour)");
    // the joiner's mirror of the host's own conversation
    WCHECK(decide(kRoleJoiner, Kind::RewardPlayer, Method::Other, Target::Unknown, false, true, false, false, on) == Verdict::TalkerOnlyJoiner,
           "the host talked: the joiner's mirror gives his Henry no reward");
    WCHECK(decide(kRoleJoiner, Kind::Function, Method::Monologue, Target::Unknown, false, true, false, false, on) == Verdict::TalkerOnlyJoiner,
           "the host talked: no monologue on the joiner's Henry");
    WCHECK(decide(kRoleJoiner, Kind::View, Method::Other, Target::Unknown, false, true, false, false, on) == Verdict::TalkerOnlyJoiner,
           "the host talked: no focus camera on the joiner");
    WCHECK(decide(kRoleJoiner, Kind::RewardPlayer, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the joiner's own conversation (not a mirror): his reward runs on his machine");
    WCHECK(decide(kRoleJoiner, Kind::View, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the joiner's own view: runs");

    // ---- which decisions read the souls (only those) ----
    WCHECK(needs_target(kRoleJoiner, Kind::Behaviour, Method::Other, false, false, on), "joiner behaviour: read");
    WCHECK(!needs_target(kRoleJoiner, Kind::Behaviour, Method::Other, false, false, notJoined), "not joined: no read");
    WCHECK(!needs_target(kRoleHost, Kind::Behaviour, Method::Other, false, false, on), "host outside a closure: no read");
    WCHECK(needs_target(kRoleHost, Kind::BodyEffect, Method::Other, true, false, on), "host closure body effect: read");
    WCHECK(!needs_target(kRoleHost, Kind::RewardPlayer, Method::Other, true, false, on), "AddReward is always the player: no read");
    WCHECK(!needs_target(kRoleHost, Kind::Function, Method::Other, true, false, on), "pure functions: no read");
    WCHECK(needs_target(kRoleJoiner, Kind::Function, Method::AddBuff, false, true, on), "joiner mirror AddBuff: read");
    WCHECK(!needs_target(kRoleJoiner, Kind::BodyEffect, Method::Other, false, false, on), "joiner, no mirror: a body effect is not read");

    // ---- Gate 1: the tap ----
    WCHECK(tap(kRoleJoiner, Kind::Clock, true, true, true, false, false) == Tap::QuietDrop, "I.4: the joiner's clock fire is dropped");
    WCHECK(tap(kRoleJoiner, Kind::Clock, false, true, true, false, false) == Tap::Pass, "not joined: the joiner's own world");
    WCHECK(tap(kRoleJoiner, Kind::Clock, true, false, true, false, false) == Tap::Pass, "joiner_quiet_clocks off");
    WCHECK(tap(kRoleHost, Kind::Clock, true, true, true, false, false) == Tap::Pass, "the host's clocks decide");
    WCHECK(tap(kRoleJoiner, Kind::Dialogue, true, true, true, false, false) == Tap::Capture, "I.1: a dialogue out-port is recorded");
    WCHECK(tap(kRoleJoiner, Kind::DialogueStarter, true, true, true, false, false) == Tap::Capture, "a forced dialogue's out-port too");
    WCHECK(tap(kRoleHost, Kind::Dialogue, true, true, true, false, false) == Tap::Capture, "the host marks its own talks (I.3's mirror rule)");
    WCHECK(tap(kRoleJoiner, Kind::Dialogue, true, true, true, false, true) == Tap::Pass, "inside a closure already: the outer one holds");
    WCHECK(tap(kRoleJoiner, Kind::Dialogue, true, true, false, false, false) == Tap::Pass, "s1_replay off: no capture");
    WCHECK(tap(kRoleHost, Kind::Waiter, true, true, true, true, false) == Tap::Continue, "a waiter enqueued in a closure continues it");
    WCHECK(tap(kRoleHost, Kind::Waiter, true, true, true, false, false) == Tap::Pass, "a waiter no closure enqueued: passes");
    WCHECK(tap(kRoleJoiner, Kind::Behaviour, true, true, true, false, false) == Tap::Pass, "any other node's pulse passes");

    // ---- WO-230 (mp_w230_scene_both): a scene the joiner's replayed step starts is the host's world's to start ----
    {
        Cfg both; both.joined = true; both.sceneBoth = true;
        Cfg twin; twin.joined = true;
        WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, both, Scene::Unknown) == Verdict::Run,
               "the field's handler (no configuration yet: scene unknown) runs in the replay closure");
        WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, both, Scene::Player) == Verdict::Run,
               "a fader or an in-game scene runs in the replay closure");
        WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, twin, Scene::Unknown) == Verdict::HostScene,
               "the twin: the field's refusal");
        WCHECK(scene_mark(5, Scene::Unknown, Verdict::Run) == SceneMark::Mark, "the scene the closure started carries it to its out-ports");
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, both) == Verdict::HostDialogue,
               "the conversation the scene's end starts stays the talker's: the host listens");
        WCHECK(decide(kRoleHost, Kind::RewardPlayer, Method::Other, Target::Unknown, true, false, false, false, both, Scene::Unknown, false, true) ==
                   Verdict::TalkerOnlyHost, "a reward stays the talker's, in a scene's module too");
        WCHECK(decide(kRoleHost, Kind::Function, Method::Items, Target::Unknown, true, false, false, true, both, Scene::Unknown, false, true) ==
                   Verdict::TalkerOnlyHost, "money stays the talker's");
        WCHECK(decide(kRoleHost, Kind::Function, Method::SetState, Target::Player, true, false, false, false, both, Scene::Unknown, false, true) == Verdict::Run,
               "the scene's own step on the player's body (hunger filled at its start) reaches the host's Henry");
        WCHECK(decide(kRoleHost, Kind::BodyEffect, Method::Other, Target::Player, true, false, false, false, both, Scene::Unknown, false, true) == Verdict::Run,
               "the scene's buff or clothing on the player too");
        WCHECK(decide(kRoleHost, Kind::Function, Method::SetState, Target::Player, true, false, false, false, both, Scene::Unknown, false, false) ==
                   Verdict::TalkerOnlyHost, "a body step that is no scene's stays the talker's");
        WCHECK(decide(kRoleHost, Kind::Function, Method::SetState, Target::Player, true, false, false, false, twin, Scene::Unknown, false, true) ==
                   Verdict::TalkerOnlyHost, "the twin: every body step stays the talker's");
        WCHECK(decide(kRoleHost, Kind::Function, Method::SetState, Target::Other, true, false, false, false, both, Scene::Unknown, false, true) == Verdict::Run,
               "an NPC's state was never gated on the host");
        WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, false, false, false, false, both, Scene::Player) == Verdict::Run,
               "outside a closure the host's own scenes run as ever");
        WCHECK(module_len("a.b.cin_x.cutscenehandler1") == 9 && module_len("node") == 0 && module_len(nullptr) == 0, "a node's module");
        WCHECK(in_scene_module("a.b.cin_x.setstate3", "a.b.cin_x") && in_scene_module("a.b.cin_x.sub.heal", "a.b.cin_x"), "in the scene's module, or inside it");
        WCHECK(!in_scene_module("a.b.cin_xy.setstate3", "a.b.cin_x") && !in_scene_module("a.b.reward51", "a.b.cin_x") && !in_scene_module("a.b.cin_x", "a.b.cin_x") &&
               !in_scene_module("x", ""), "not another module, not the module itself, not an empty one");
    }

    // ---- WO-233 (mp_w233_story_host): a story conversation a joiner's replayed step starts is played by the host's world ----
    {
        Cfg sh; sh.joined = true; sh.sceneBoth = true; sh.storyHost = true;
        Cfg twin; twin.joined = true; twin.sceneBoth = true;
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, sh, Scene::Unknown, false, false, true) ==
                   Verdict::Run, "the field's forced report (story module, in the joiner's replayed step): the host's world plays it");
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, twin, Scene::Unknown, false, false, true) ==
                   Verdict::HostDialogue, "the twin: the field's refusal (host-dialogue DialogueStarter)");
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, sh, Scene::Unknown, false, false, false) ==
                   Verdict::HostDialogue, "an open-world talk (crime, minigame, bark) in the closure stays the talker's");
        Cfg noClosureRules = sh; noClosureRules.hostClosure = false;
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, noClosureRules, Scene::Unknown, false, false, true) ==
                   Verdict::Run, "without the host's closure rules nothing is refused (as before)");
        WCHECK(decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, true, false, false, false, sh, Scene::Unknown, false, false, true) ==
                   Verdict::HostDialogue, "only the forced or fader node turns: a plain dialogue node in the closure stays refused");
        WCHECK(decide(kRoleHost, Kind::Function, Method::Monologue, Target::Unknown, true, false, false, false, sh, Scene::Unknown, false, false, true) ==
                   Verdict::HostDialogue, "a monologue in the closure stays the talker's");
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, false, false, false, false, sh) == Verdict::Run,
               "outside a closure the host's own talks run as ever");
        WCHECK(decide(kRoleJoiner, Kind::DialogueStarter, Method::Other, Target::Unknown, false, false, false, false, sh, Scene::Unknown, false, false, true) ==
                   Verdict::Run, "the joiner's verdict is unchanged (his copy is held by the gate's hosted hold, not refused)");
        WCHECK(decide(kRoleJoiner, Kind::DialogueStarter, Method::Other, Target::Unknown, false, true, false, false, sh) == Verdict::TalkerOnlyJoiner,
               "a mirror of the host's own conversation still starts nothing on the joiner");
        WCHECK(decide(kRoleHost, Kind::RewardPlayer, Method::Other, Target::Unknown, true, false, false, false, sh) == Verdict::TalkerOnlyHost,
               "a reward in the joiner's replayed step stays the talker's");
        // item 5: the led conversation's rewards and money are the leader's; quest items, codex and body effects run in the host's world
        const auto hostLed = [&](Kind k, Method m, bool money, const Cfg& cf) {
            return decide(kRoleHost, k, m, Target::Player, false, false, false, money, cf, Scene::Unknown, false, false, false, true, false); };
        const auto joinerLed = [&](Kind k, Method m, bool money, const Cfg& cf, bool led) {
            return decide(kRoleJoiner, k, m, Target::Player, false, true, false, money, cf, Scene::Unknown, false, false, false, false, led); };
        WCHECK(hostLed(Kind::RewardPlayer, Method::Other, false, sh) == Verdict::TalkerOnlyHost, "item 5: the led talk's reward is not the host's Henry's");
        WCHECK(hostLed(Kind::Function, Method::PlayerReward, false, sh) == Verdict::TalkerOnlyHost, "item 5: a player-reward function neither");
        WCHECK(hostLed(Kind::Function, Method::Items, true, sh) == Verdict::TalkerOnlyHost, "item 5: money moved in the led talk is the leader's");
        WCHECK(hostLed(Kind::Function, Method::Items, false, sh) == Verdict::Run, "item 5: a quest item runs in the host's world too (both get it)");
        WCHECK(hostLed(Kind::BodyEffect, Method::Other, false, sh) == Verdict::Run, "item 5: a body effect stays the host's Henry's (he is in it)");
        WCHECK(hostLed(Kind::RewardPlayer, Method::Other, false, twin) == Verdict::Run, "item 5 twin: switched off, the host's Henry gets it (as 0.67.0)");
        WCHECK(decide(kRoleHost, Kind::RewardPlayer, Method::Other, Target::Player, false, false, false, false, sh) == Verdict::Run,
               "item 5: the host's own talk (no led mark) rewards the host");
        WCHECK(joinerLed(Kind::RewardPlayer, Method::Other, false, sh, true) == Verdict::Run, "item 5: the leader's game gives him the reward");
        WCHECK(joinerLed(Kind::Function, Method::Items, true, sh, true) == Verdict::Run, "item 5: and the money");
        WCHECK(joinerLed(Kind::RewardPlayer, Method::Other, false, sh, false) == Verdict::TalkerOnlyJoiner, "item 5: the host's own talk's reward stays his");
        WCHECK(joinerLed(Kind::RewardPlayer, Method::Other, false, twin, true) == Verdict::TalkerOnlyJoiner, "item 5 twin: switched off, as 0.67.0");
        WCHECK(joinerLed(Kind::BodyEffect, Method::Other, false, sh, true) == Verdict::TalkerOnlyJoiner, "item 5: a body effect stays the host's Henry's");
        WCHECK(joinerLed(Kind::DialogueStarter, Method::Other, false, sh, true) == Verdict::TalkerOnlyJoiner, "item 5: the mirror starts no talk on the leader");
        WCHECK(closure_is_led(kLocalClosureBit | kLedClosureBit | 7u) && !closure_is_led(kLedClosureBit | 7u) && !closure_is_led(kLocalClosureBit | 7u),
               "item 5: the led mark rides only on a local capture's id");
    }

    // ---- names, closure ids ----
    WCHECK(is_urge_parent("AfterSeeingPlayer_UrgeADialog_Advanced") && is_urge_parent("urgeadialog_pocestny"), "UrgeADialog instances");
    WCHECK(!is_urge_parent("tour_advanced") && !is_urge_parent(nullptr), "not urge");
    WCHECK(is_money_parent("movemoney") && is_money_parent("MoveMoney_SoulToSoul") && is_money_parent("createmoney_player"), "money libraries");
    WCHECK(!is_money_parent("quest_items"), "not money");
    WCHECK(is_soul_type("wh::rpgmodule::I_Soul*") && is_soul_type("wh::rpgmodule::Souls"), "soul port types");
    WCHECK(!is_soul_type("wh::xgenaimodule::LinkableObjects") && !is_soul_type("bool") && !is_soul_type(nullptr), "not soul types");
    WCHECK(closure_is_local(kLocalClosureBit | 5) && !closure_is_local(5), "local closures carry the high bit");
    WCHECK(kClosureTtlMs == 300000, "the WO's 5 minutes");
    WCHECK(std::strcmp(last_segment("a::b::RequestMonologue"), "RequestMonologue") == 0 && std::strcmp(last_segment("X"), "X") == 0, "last segment");

    // ---- the node gate's prologue (registry) ----
    WCHECK(sizeof hookpro::kNodeExecute == 17 && hookpro::kNodeExecute[0] == 0x40 && hookpro::kNodeExecute[16] == 0xF2,
           "C_Node::Execute's 17 bytes: push rbx/rsi/rdi, sub rsp,80h, mov rbx,rcx, mov rsi,rdx");

    // ---- WO-230 Phase 2 (mp_w230_step_thread): a quest step inside the quest log's telling waits ----
    WCHECK(step_waits(true, 1, 0) && step_waits(true, 2, kStepWaitMax - 1), "inside the quest log's telling a step waits");
    WCHECK(!step_waits(false, 1, 0), "the twin: it runs at once, as the game runs it");
    WCHECK(!step_waits(true, 0, 0), "outside the quest log's telling nothing waits");
    WCHECK(!step_waits(true, 1, kStepWaitMax) && !step_waits(true, 1, -1), "no room: it runs at once");
    WCHECK(steps_run_now(0, 0, 1), "nothing on the stack any more: the waiting steps run");
    WCHECK(!steps_run_now(1, 0, 1) && !steps_run_now(0, 1, 1) && !steps_run_now(0, 0, 0), "not inside the telling, not inside a step, not without one waiting");
    {
        // the listener's first 61 bytes as this build's GUIModule has them (the two RIP-relative operands are open)
        uint8_t live[61];
        std::memcpy(live, kQuestLogSig, sizeof live);
        const uint8_t lea[4] = {0x24, 0x7E, 0x5B, 0x00}, call[4] = {0x85, 0xAE, 0x39, 0x00};
        std::memcpy(live + 29, lea, 4); std::memcpy(live + 39, call, 4);
        WCHECK(quest_log_sig_at(live), "this build's bytes match");
        live[30] ^= 0xFF; live[41] ^= 0xFF;
        WCHECK(quest_log_sig_at(live), "another build's operands still match");
        live[0] = 0x4C;
        WCHECK(!quest_log_sig_at(live), "a different first byte does not");
        live[0] = 0x48; live[60] = 0xD6;
        WCHECK(!quest_log_sig_at(live), "a different last byte does not");
        WCHECK(sizeof hookpro::kQuestLogListener == 15 && std::memcmp(hookpro::kQuestLogListener, kQuestLogSig, 15) == 0,
               "the hook's prologue is the signature's first three instructions");
    }

    // ---- WO-233 item 5 (mp_w233_story_reward): codex rewards go to both players ----
    {
        WCHECK(codex_reward_name("Barbora.trosecko.nebakovPruzkum.zpatky_na_troskach.bergov__report_z_nebakovske_mise_a_start_m08.codexKat"), "codexKat");
        WCHECK(codex_reward_name("a.b.openCodexHolyLand") && codex_reward_name("CODEXx") && codex_reward_name("x.codex"), "anywhere in the name, any case");
        WCHECK(!codex_reward_name("Barbora.trosecko.nebakovPruzkum.storyProgressReward") && !codex_reward_name("a.codex.malePodezdreni"),
               "the last part only: experience and reputation stay the leader's");
        WCHECK(!codex_reward_name("a.b.reward110") && !codex_reward_name("") && !codex_reward_name(nullptr) && !codex_reward_name("a.cod"), "others");
        LineJob j;
        WCHECK(line_job("Barbora.x.report.report seq126 ttro_bergov ttro_bergov,tkop_ptacek", &j) && j.dialogue == "Barbora.x.report.report" &&
               j.sequence == "seq126" && j.target == "ttro_bergov" && j.npcs.size() == 2 && j.npcs[1] == "tkop_ptacek", "a line with its target");
        WCHECK(line_job("a.b seq4 - tkop_ptacek", &j) && j.target == "-" && j.npcs.size() == 1, "no role: every NPC of the talk");
        WCHECK(line_job("a.b seq4 ? -", &j) && j.target == "?" && j.npcs.empty(), "a role not known, no NPC: the XP only");
        WCHECK(!line_job("a.b seq4 ttro_bergov tkop_ptacek", &j), "a named target that is not one of the talk's NPCs");
        WCHECK(!line_job("a.b seq4 -", &j) && !line_job("a.b seq4 - x y", &j) && !line_job("ab seq4 - x", &j) && !line_job("a.b a.c - x", &j) &&
               !line_job("a.b seq4 - x,,y", &j) && !line_job("a.b seq4 - ", &j) && !line_job("", &j), "malformed");
        WCHECK(!line_job("a.b s - a,b,c,d,e,f,g,h,i", &j) && line_job("a.b s - a,b,c,d,e,f,g,h", &j), "eight NPCs at most");
    }

    // ---- WO-231 Phase 2 (mp_w231_entry_counts): either player's entry counts once for the party ----
    {
        int pr = -1;
        WCHECK(entry_kind("OnEnter", &pr) == Entry::Enter && pr == 0 && entry_kind("onallenter", &pr) == Entry::Enter && pr == 1, "enter ports");
        WCHECK(entry_kind("OnLeave", &pr) == Entry::Leave && pr == 0 && entry_kind("OnAllLeave", &pr) == Entry::Leave && pr == 1, "leave ports");
        WCHECK(entry_kind("OnMatch", &pr) == Entry::None && entry_kind("OnEnterX", nullptr) == Entry::None && entry_kind(nullptr, nullptr) == Entry::None, "others");
        bool h = false, j = false;
        WCHECK(party_step(false, Entry::Enter, &h, &j) == PartyAct::Run && j, "the joiner walks in first: the host's world runs it");
        WCHECK(party_step(true, Entry::Enter, &h, &j) == PartyAct::Drop && h, "the host follows: the party entered once");
        WCHECK(party_step(false, Entry::Enter, &h, &j) == PartyAct::Dup, "the joiner said it twice: nothing");
        WCHECK(party_step(false, Entry::Leave, &h, &j) == PartyAct::Drop && !j, "the joiner leaves, the host still inside: not left");
        WCHECK(party_step(true, Entry::Leave, &h, &j) == PartyAct::Run && !h, "the last one out: the party left");
        WCHECK(party_step(false, Entry::Leave, &h, &j) == PartyAct::Dup, "a leave without an entry: nothing");
        WCHECK(party_step(true, Entry::Enter, &h, &j) == PartyAct::Run && party_step(false, Entry::Enter, &h, &j) == PartyAct::Drop, "the other order");
        WCHECK(party_step(true, Entry::Leave, &h, &j) == PartyAct::Drop && party_step(false, Entry::Leave, &h, &j) == PartyAct::Run, "and out again");
    }

    *passed = g_pass;
    return g_fail;
}
