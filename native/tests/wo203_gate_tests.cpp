// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-203 I.5: engine-free checks of the node gate's scene rules (wo200_rules.h) -- session C's hijack, fixed at both ends. Linked into
// KCDMP_NativeTests.
#include <cstdio>
#include <cstring>
#include <initializer_list>

#include "wo200_rules.h"
#include "../KCDMP/wo228_blow.h"

using namespace kcdmp;

namespace {
int g_fail = 0, g_pass = 0;
#define WCHECK(cond, ...) do { if (cond) ++g_pass; else { ++g_fail; std::printf("FAIL  %s:%d  ", __FILE__, __LINE__); std::printf(__VA_ARGS__); std::printf("\n"); } } while (0)
} // namespace

int wo203_gate_tests(int* passed) {
    using namespace wo200rules;
    Cfg on;   // everything on (the shipped defaults), the joiner in the host's world
    on.joined = true;
    const uint32_t local = kLocalClosureBit | 1;   // the joiner's capture of his talk's OnSpoke (session C: 80000001)
    const uint32_t replay = 0x01000001;            // the host's replay closure of it (peer 1, closure 1)

    // ---- the class table grows at its end only (op 74 reports the kind's number; the stats line reads the verdicts by index) ----
    WCHECK(static_cast<int>(Kind::BodyEffect) == 12 && static_cast<int>(Kind::SceneStarter) == 13 && static_cast<int>(Kind::PlayerSwitch) == 14 &&
           static_cast<int>(Kind::Count) == 15,
           "Kind::SceneStarter appended before Count");
    WCHECK(static_cast<int>(Verdict::JoinerStoryBark) == 6 && static_cast<int>(Verdict::HostScene) == 7 && static_cast<int>(Verdict::JoinerKeepsHenry) == 8 &&
           static_cast<int>(Verdict::Count) == 9,
           "Verdict::HostScene appended before Count");
    WCHECK(std::strcmp(kind_name(Kind::SceneStarter), "SceneStarter") == 0, "its kind word");
    WCHECK(std::strcmp(verdict_name(Verdict::HostScene), "host-scene") == 0, "its verdict word");
    WCHECK(std::strcmp(scene_name(Scene::Player), "fader-or-ingame") == 0 && std::strcmp(scene_name(Scene::Other), "other") == 0 &&
           std::strcmp(scene_name(Scene::NoStart), "busy") == 0 && std::strcmp(scene_name(Scene::Unknown), "unknown") == 0, "the scene words");

    // ---- Gate 1: a scene handler a closure started carries it to its out-ports (the node gate's view only) ----
    WCHECK(tap(kRoleJoiner, Kind::SceneStarter, true, true, true, true, false) == Tap::ContinueLocal,
           "the joiner: a marked handler's AfterPlay, outside any closure, continues it locally");
    WCHECK(tap(kRoleHost, Kind::SceneStarter, true, true, true, true, false) == Tap::ContinueLocal,
           "the host: a marked handler's out-port continues the replay's closure too (the safety net)");
    WCHECK(tap(kRoleJoiner, Kind::SceneStarter, true, true, true, false, false) == Tap::Pass,
           "a handler no closure started: passes (its scene is nobody's chain)");
    WCHECK(tap(kRoleJoiner, Kind::SceneStarter, true, true, true, true, true) == Tap::Pass,
           "inside a closure already: the outer one holds");
    WCHECK(tap(kRoleJoiner, Kind::SceneStarter, true, true, false, true, false) == Tap::ContinueLocal,
           "the capture bit does not decide a continuation (the caller asks for the mark only under the continue bit)");
    WCHECK(tap(kRoleJoiner, Kind::Waiter, true, true, true, true, false) == Tap::Continue,
           "a waiter's continuation is unchanged (it still goes to the agent)");
    WCHECK(tap(kRoleJoiner, Kind::Clock, true, true, true, true, false) == Tap::QuietDrop, "a clock's fire is still dropped first");
    WCHECK(tap(kRoleJoiner, Kind::DialogueStarter, true, true, true, false, false) == Tap::Capture,
           "the forced trialog's own out-ports (its consequences, later) are still captured");

    // ---- the closure the node gate sees: the thread's own, else a scene's carry ----
    WCHECK(gate_closure(0, 0) == 0 && gate_closure(local, 0) == local && gate_closure(0, local) == local, "own closure, else the carry");
    WCHECK(gate_closure(kLocalClosureBit | 9, local) == (kLocalClosureBit | 9), "a capture inside a carry: its own closure wins");
    WCHECK(own_chain(local) && !own_chain(replay) && !own_chain(0), "own chain = a local closure");
    WCHECK(in_replay_closure(replay) && !in_replay_closure(local) && !in_replay_closure(0), "a replay closure = the joiner's id on the host");

    // ---- the handler's state: may this Execute start a scene? (WO-193: an enqueue is accepted at 0 only) ----
    WCHECK(handler_may_start(0), "idle: an enqueue starts a scene");
    WCHECK(!handler_may_start(1) && !handler_may_start(2) && !handler_may_start(3) && !handler_may_start(4) && !handler_may_start(5),
           "queued / ready / playing / ended / finishing: no new scene (a Play / Finish input, or an enqueue the engine refuses itself)");
    WCHECK(handler_may_start(-1), "not read: treated as a start (fail closed)");
    WCHECK(handler_may_start(6) && handler_may_start(0x7FFF), "not a state the build has: treated as a start (fail closed)");

    // ---- the host skip list inside a replay's closure (decide()'s host branch) ----
    WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, on, Scene::Player) == Verdict::HostScene,
           "session C: the fader zbranePanaSemina_crossroadSecondTrialog in replay 01000001: not on the host");
    WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, on, Scene::Unknown) == Verdict::HostScene,
           "a scene not readable (no configuration yet): refused anyway inside a host replay closure");
    WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, on) == Verdict::HostScene,
           "the default scene is unknown: fail closed");
    WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, on, Scene::Other) == Verdict::Run,
           "a rendered video / track view / text in the closure: runs (WO-179's own path)");
    WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, on, Scene::NoStart) == Verdict::Run,
           "a busy handler's input (the host's own scene's Play / Finish): runs");
    WCHECK(decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, true, false, false, false, on) == Verdict::HostDialogue,
           "a dialogue / dialogue-wrapper start executed in the closure: not on the host");
    WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, on) == Verdict::HostDialogue,
           "the forced / fader dialogue in the closure: still not on the host");
    {
        // WO-228 (mp_w228_talk_open): the 0.65.6 field -- the joiner's step set a State; the wrapper it wakes on the host
        // (...oslnovani_kucharciny_dcery.jindra_bali_holku, "Awake" <- hitOnTheGirl.Started) was refused, so the host could not talk to
        // the girl at all and the joiner's later steps were "not loaded" there. A wrapper's own Execute opens; it starts nothing.
        Cfg open = on;
        open.talkOpen = true;
        WCHECK(decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, true, false, false, false, open, Scene::Unknown, true) == Verdict::Run,
               "WO-228: a conversation's wrapper in the closure opens on the host");
        WCHECK(decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, true, false, false, false, open, Scene::Unknown, false) == Verdict::HostDialogue,
               "WO-228: the dialogue node itself (EnqueueDialogue: a start) is still not run for the host's player");
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, true, false, false, false, open, Scene::Unknown, true) == Verdict::HostDialogue,
               "WO-228: a forced / fader dialogue is a start whatever is said about wrappers");
        WCHECK(decide(kRoleHost, Kind::Function, Method::Monologue, Target::Unknown, true, false, false, false, open) == Verdict::HostDialogue &&
               decide(kRoleHost, Kind::Behaviour, Method::Other, Target::Other, true, false, true, false, open) == Verdict::HostDialogue,
               "WO-228: monologues and urged dialogues stay out");
        WCHECK(decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, true, false, false, false, on, Scene::Unknown, true) == Verdict::HostDialogue,
               "WO-228: the twin (the switch off) refuses the wrapper as 0.65.6 did");
        WCHECK(!Cfg().talkOpen, "WO-228: the rules' own default is off; the DLL sets it from mp_w228_talk_open");
        {
            // WO-228 (mp_w228_blow_guard): the read's bytes as they stand in the game (1.5.5 RPGModule+0x53100C), in a stretch of other code
            namespace bw = kcdmp::wo228::blow;
            static const unsigned char game[] = {0x4c, 0x8b, 0xf0, 0x48, 0x85, 0xc0, 0x0f, 0x84, 0xa5, 0x01, 0x00, 0x00, 0x48, 0x8b, 0x08, 0x0f, 0x29, 0xbc,
                0x24, 0xa0, 0x00, 0x00, 0x00, 0x44, 0x0f, 0x29, 0x84, 0x24, 0x90, 0x00, 0x00, 0x00, 0x48, 0x8b, 0x51, 0x70, 0x48, 0x8b, 0xc8, 0xff, 0xd2,
                0x41, 0xb8, 0x10, 0x00, 0x00, 0x00, 0x48, 0x8d, 0x15, 0x76, 0x0d, 0x7f, 0x00, 0x48, 0x8d, 0x4c, 0x24, 0x40, 0x48, 0x8b, 0xf8, 0x44, 0x0f,
                0x10, 0x80, 0xc8, 0x00, 0x00, 0x00};
            static unsigned char code[0x400];
            std::memset(code, 0x90, sizeof code);
            std::memcpy(code + 0x40, game, sizeof game);
            bw::Site s = bw::find(code, code + sizeof code);
            WCHECK(s.matches == 1 && s.read == code + 0x40 + 0x3E && s.exit == code + 0x40 + 12 + 0x1A5,
                   "WO-228 blow guard: the read is 0x3E after the lookup's result and the way out is the JE's own target (+0x1B1)");
            std::memcpy(code + 0x240, game, sizeof game);
            WCHECK(bw::find(code, code + sizeof code).matches == 2 && bw::find(code, code + sizeof code).read == nullptr,
                   "WO-228 blow guard: the bytes twice -> not armed");
            std::memset(code + 0x240, 0x90, sizeof game);
            code[0x40 + 39] = 0xE8;   // another build's shape: not an indirect call there
            WCHECK(bw::find(code, code + sizeof code).matches == 0, "WO-228 blow guard: other bytes -> not armed");
            code[0x40 + 39] = 0xFF;
            code[0x40 + 8] = 0x10; code[0x40 + 9] = 0x00;   // a way out before the read
            WCHECK(bw::find(code, code + sizeof code).read == nullptr, "WO-228 blow guard: a way out that lies before the read is not this guard's shape");
            WCHECK(bw::find(code, code + 0x40 + 20).matches == 0 && bw::find(nullptr, nullptr).matches == 0, "WO-228 blow guard: a range too short");
            const void* rdAt = code + 0x7E;
            WCHECK(bw::takes(true, true, rdAt, rdAt, 0), "WO-228 blow guard: this fault, at this read, a null answer -> the game's own way out");
            WCHECK(!bw::takes(false, true, rdAt, rdAt, 0), "WO-228 blow guard: the twin (the switch off) leaves the game's fault as it was");
            WCHECK(!bw::takes(true, true, rdAt, rdAt, 0x1000) && !bw::takes(true, false, rdAt, rdAt, 0) && !bw::takes(true, true, code, rdAt, 0) &&
                   !bw::takes(true, true, nullptr, nullptr, 0), "WO-228 blow guard: no other fault, no other place, never unarmed");
        }
        // WO-228 (mp_w228_keep_henry): bench p1b-on1 -- the joiner's own wedding quest ran its <SwitchPlayer> after the guards' scene
        // and never switched back: the joiner's game stayed the other character while the host was Henry again
        Cfg keep;
        keep.joined = true;
        keep.keepHenry = true;
        WCHECK(decide(kRoleJoiner, Kind::PlayerSwitch, Method::Other, Target::Unknown, false, false, false, false, keep) == Verdict::JoinerKeepsHenry,
               "WO-228: a joined joiner's own quest switches its player to no other character");
        WCHECK(decide(kRoleJoiner, Kind::PlayerSwitch, Method::Other, Target::Unknown, false, true, false, false, keep) == Verdict::JoinerKeepsHenry,
               "WO-228: nor in a mirror of the host's conversation");
        WCHECK(decide(kRoleHost, Kind::PlayerSwitch, Method::Other, Target::Unknown, false, false, false, false, keep) == Verdict::Run &&
               decide(kRoleHost, Kind::PlayerSwitch, Method::Other, Target::Unknown, true, false, false, false, keep) == Verdict::Run,
               "WO-228: the host's own switch runs, in a closure too");
        Cfg alone = keep;
        alone.joined = false;
        WCHECK(decide(kRoleJoiner, Kind::PlayerSwitch, Method::Other, Target::Unknown, false, false, false, false, alone) == Verdict::Run,
               "WO-228: a joiner not in the host's world plays his own story");
        Cfg twin = keep;
        twin.keepHenry = false;
        WCHECK(decide(kRoleJoiner, Kind::PlayerSwitch, Method::Other, Target::Unknown, false, false, false, false, twin) == Verdict::Run,
               "WO-228: the twin (the switch off) switches as 0.65.6 did");
        WCHECK(always_logged(Verdict::JoinerKeepsHenry, Kind::PlayerSwitch) && std::strcmp(verdict_name(Verdict::JoinerKeepsHenry), "joiner-keeps-henry") == 0 &&
               std::strcmp(kind_name(Kind::PlayerSwitch), "PlayerSwitch") == 0, "WO-228: the refused switch is always said, by name");
        Cfg noClosure = open;
        noClosure.hostClosure = false;
        WCHECK(decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, true, false, false, false, noClosure, Scene::Unknown, true) == Verdict::Run,
               "WO-228: with the closure rules off nothing changes (it ran before too)");
        Cfg j = open;
        j.joined = true;
        WCHECK(decide(kRoleJoiner, Kind::Dialogue, Method::Other, Target::Unknown, false, true, false, false, j, Scene::Unknown, true) == Verdict::Run,
               "WO-228: the other direction -- the joiner's mirror of the host's conversation wakes the wrapper as it always did");
    }
    for (Scene s : {Scene::Player, Scene::Unknown, Scene::Other, Scene::NoStart}) {
        WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, false, false, false, false, on, s) == Verdict::Run,
               "the host's own scene (%s) outside a closure: runs", scene_name(s));
    }
    WCHECK(decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the host's own conversation outside a closure: runs");
    WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, false, false, false, false, on) == Verdict::Run,
           "the host's own forced dialogue outside a closure: runs");
    Cfg noReplay = on; noReplay.hostClosure = false;
    WCHECK(decide(kRoleHost, Kind::SceneStarter, Method::Other, Target::Unknown, true, false, false, false, noReplay, Scene::Player) == Verdict::Run &&
           decide(kRoleHost, Kind::Dialogue, Method::Other, Target::Unknown, true, false, false, false, noReplay) == Verdict::Run,
           "s1_replay's rules off: today's behaviour");
    for (Scene s : {Scene::Player, Scene::Unknown, Scene::Other, Scene::NoStart}) {
        WCHECK(decide(kRoleJoiner, Kind::SceneStarter, Method::Other, Target::Unknown, false, false, false, false, on, s) == Verdict::Run,
               "the joiner's own scene (%s): runs on his machine (the scene bus shares it)", scene_name(s));
        WCHECK(decide(kRoleJoiner, Kind::SceneStarter, Method::Other, Target::Unknown, false, true, false, false, on, s) == Verdict::Run,
               "the joiner's mirror of the host's conversation: a scene is not talker-only (%s)", scene_name(s));
    }
    WCHECK(!story_starter(Kind::SceneStarter, Method::Other), "B7 does not refuse scenes (only what starts a bark or a conversation)");
    WCHECK(!needs_target(kRoleHost, Kind::SceneStarter, Method::Other, true, false, on), "a scene's decision reads no souls");

    // ---- B7 on the joiner, with the closure the scene carried ----
    {
        // the trialog's C_ForcedDialogueNode, EnqueueDialogue pulsed by cutscenehandler3.AfterPlay
        const uint32_t cid = gate_closure(0, local);   // the carry: AfterPlay continued the talk's local closure
        const Verdict v = decide(kRoleJoiner, Kind::DialogueStarter, Method::Other, Target::Unknown, in_replay_closure(cid), false, false, false, on);
        WCHECK(v == Verdict::Run, "the joiner's decide() runs a forced dialogue outside a mirror");
        WCHECK(!joiner_story_bark(kRoleJoiner, Kind::DialogueStarter, Method::Other, false, own_chain(cid), false, on),
               "with the carried local closure: his own chain -- the trialog starts on his machine");
        const uint32_t none = gate_closure(0, 0);
        WCHECK(joiner_story_bark(kRoleJoiner, Kind::DialogueStarter, Method::Other, false, own_chain(none), false, on),
               "without a closure (the host's world started it): joiner-story, unchanged");
        WCHECK(joiner_story_bark(kRoleJoiner, Kind::DialogueStarter, Method::Other, false, own_chain(gate_closure(0, replay)), false, on),
               "a carry of a non-local closure is not his own chain");
    }
    // ---- the host, the safety net: a scene that ran in a replay closure anyway (a rendered one): its AfterPlay's dialogue is refused ----
    {
        const uint32_t cid = gate_closure(0, replay);
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, in_replay_closure(cid), false, false, false, on) == Verdict::HostDialogue,
               "the forced trialog the carried replay closure starts: not for the host's Henry");
        const uint32_t own = gate_closure(0, kLocalClosureBit | 3);   // the host's own talk's scene
        WCHECK(decide(kRoleHost, Kind::DialogueStarter, Method::Other, Target::Unknown, in_replay_closure(own), false, false, false, on) == Verdict::Run,
               "the host's own talk's scene carries the host's own closure: his forced dialogue runs");
    }

    // ---- the handler's mark after the gate's decision ----
    WCHECK(scene_mark(local, Scene::Player, Verdict::Run) == SceneMark::Mark, "a scene started inside a closure: marked");
    WCHECK(scene_mark(local, Scene::Unknown, Verdict::Run) == SceneMark::Mark && scene_mark(local, Scene::Other, Verdict::Run) == SceneMark::Mark,
           "any scene started inside a closure carries it");
    WCHECK(scene_mark(0, Scene::Player, Verdict::Run) == SceneMark::Forget, "a scene started outside any closure: the handler's old mark goes");
    WCHECK(scene_mark(replay, Scene::Player, Verdict::HostScene) == SceneMark::Forget,
           "refused (no scene starts): no mark, so the host's own later scene on this handler is never the replay's");
    WCHECK(scene_mark(replay, Scene::NoStart, Verdict::Run) == SceneMark::Keep && scene_mark(0, Scene::NoStart, Verdict::Run) == SceneMark::Keep,
           "a busy handler's input: the mark of the scene it belongs to stands");

    // ---- the refusal log: the cap stays for routine refusals; conversations and scenes kept from starting are always logged ----
    WCHECK(always_logged(Verdict::JoinerStoryBark, Kind::DialogueStarter), "session C's five joiner refusals: logged");
    WCHECK(always_logged(Verdict::HostScene, Kind::SceneStarter) && always_logged(Verdict::HostDialogue, Kind::Dialogue) &&
           always_logged(Verdict::HostDialogue, Kind::DialogueStarter), "the host's scene and dialogue refusals: logged");
    WCHECK(!always_logged(Verdict::JoinerStoryBark, Kind::Function) && !always_logged(Verdict::HostDialogue, Kind::Function) &&
           !always_logged(Verdict::HostDialogue, Kind::Behaviour), "monologue barks and urged dialogues: routine (capped)");
    WCHECK(!always_logged(Verdict::HostView, Kind::View) && !always_logged(Verdict::PuppetRefused, Kind::Behaviour) &&
           !always_logged(Verdict::Run, Kind::DialogueStarter), "the rest: routine");
    WCHECK(kStoryLogEveryMs == 10000, "once per node per 10 s");
    WCHECK(log_due(0, 5000, kStoryLogEveryMs), "never logged: due");
    WCHECK(!log_due(5000, 14999, kStoryLogEveryMs) && log_due(5000, 15000, kStoryLogEveryMs), "again after 10 s");

    *passed = g_pass;
    return g_fail;
}
