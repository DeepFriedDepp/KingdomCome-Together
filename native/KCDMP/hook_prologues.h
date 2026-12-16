// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-148: the expected first bytes of every function the shipped DLL patches with
// an inline hook (inline_hook.cpp), in one place, so the native unit tests check
// exactly the bytes the hooks use (native/tests/wo148_x64_tests.cpp).
//
// Each length is the patch length: it must end on an instruction boundary with no
// relative branch and no RIP-relative operand inside -- inline_hook.cpp decodes the
// live bytes (x64_len.h) and refuses otherwise. These are the Modding Tools build's
// bytes (1.5.5); they will not port, which is why every hook also compares them
// before patching and refuses on any difference.

#include <cstddef>
#include <cstdint>

namespace kcdmp::hookpro {

// motion.cpp: C_Actor::UpdateMannequinTags (vftable slot 0xC98, `this` RTTI-checked).
// mov [rsp+10h],rdx; push rbx; push rdi; push r13; push r15; sub rsp,0A8h
inline constexpr uint8_t kMotionTags[18] = {
    0x48, 0x89, 0x54, 0x24, 0x10, 0x53, 0x57, 0x41, 0x55, 0x41, 0x57, 0x48, 0x81, 0xEC, 0xA8, 0x00, 0x00, 0x00,
};

// npc_trace.cpp: CSystem::Render (found by its profiler label). Debug tooling, first trace only.
// push rsi; push r14; sub rsp,0D8h; mov rsi,rcx
inline constexpr uint8_t kTraceRender[14] = {
    0x40, 0x56, 0x41, 0x56, 0x48, 0x81, 0xEC, 0xD8, 0x00, 0x00, 0x00, 0x48, 0x8B, 0xF1,
};

// wo135.cpp: the native dialogue gate.
// push rbp; push rbx; push rsi; push r13; push r15; lea rbp,[rsp-37h]; sub rsp,0C0h
inline constexpr uint8_t kDialogueGate[20] = {
    0x40, 0x55, 0x53, 0x56, 0x41, 0x55, 0x41, 0x57,
    0x48, 0x8D, 0x6C, 0x24, 0xC9,
    0x48, 0x81, 0xEC, 0xC0, 0x00, 0x00, 0x00,
};

// wo138.cpp: CCryAction::PauseGame (found by its log string).
// mov [rsp+8],rbx; mov [rsp+18h],rsi; mov [rsp+20h],rdi
inline constexpr uint8_t kPauseGame[15] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x74, 0x24, 0x18, 0x48, 0x89, 0x7C, 0x24, 0x20,
};

// wo139.cpp: the HUD trespass listener (this, uint8 level).
// mov [rsp+8],rbx; push rdi; sub rsp,20h; mov rdi,rcx; movzx ebx,dl
inline constexpr uint8_t kTrespassListener[16] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xF9, 0x0F, 0xB6, 0xDA,
};

// wo139.cpp (after 0.45.8): C_UIHudStates::SetTrespassState(this, int level) itself -- the HUD's own refresh calls it
// directly, past the listener (a joiner's hidden warning showed in the field).
// mov [rsp+8],rbx; mov [rsp+10h],edx; push rdi; sub rsp,20h; mov rdi,rcx
inline constexpr uint8_t kTrespassImpl[17] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x89, 0x54, 0x24, 0x10, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xF9,
};

// wo140.cpp: C_SkipTime::ShowDialog.
// mov rax,rsp; mov [rax+8],rbx; mov [rax+10h],rsi; mov [rax+18h],rdi; push rbp
inline constexpr uint8_t kSkipTimeShow[16] = {
    0x48, 0x8B, 0xC4, 0x48, 0x89, 0x58, 0x08, 0x48, 0x89, 0x70, 0x10, 0x48, 0x89, 0x78, 0x18, 0x55,
};

// wo143.cpp: the NPC-state request-change function.
// push rbp; push rbx; push rsi; push rdi; push r13; push r14; lea rbp,[rsp-168h]; sub rsp,268h
inline constexpr uint8_t kNpcStateRequest[24] = {
    0x40, 0x55, 0x53, 0x56, 0x57, 0x41, 0x55, 0x41, 0x56,
    0x48, 0x8D, 0xAC, 0x24, 0x98, 0xFE, 0xFF, 0xFF,
    0x48, 0x81, 0xEC, 0x68, 0x02, 0x00, 0x00,
};

// weather.cpp (WO-151): EnvironmentModule C_TimeOfDayBlender::BlendToProfile (found by its __FUNCTION__ string).
// mov [rsp+10h],rbx; mov [rsp+18h],rbp; push rsi; push rdi; push r15
inline constexpr uint8_t kBlendToProfile[14] = {
    0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x6C, 0x24, 0x18, 0x56, 0x57, 0x41, 0x57,
};

// wo178.cpp: the combat RPG's "is hostile to" test the player's opponent picker asks for every candidate (found through
// C_CombatPlayerController::HandleOpponentSelection's label: its callee that loads the combat RPG and calls the test).
// mov [rsp+10h],rbx; mov [rsp+18h],rsi; push rdi; sub rsp,20h
inline constexpr uint8_t kHostileTest[15] = {
    0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x74, 0x24, 0x18, 0x57, 0x48, 0x83, 0xEC, 0x20,
};

// wo178.cpp: C_CombatActorClinch::StartSyncGuard (found by its __FUNCTION__ string) -- the clinch's start, gated.
// push rbp; push rsi; push rdi; push r12; push r13; push r14; push r15; sub rsp,80h
inline constexpr uint8_t kClinchStart[19] = {
    0x40, 0x55, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48, 0x81, 0xEC, 0x80, 0x00, 0x00, 0x00,
};

// wo178.cpp (WO-210 B.1): C_CombatActorClinch::CanClinch -- the engine's own clinch test (the clinch component's auto-trigger's first call,
// found through the component's RTTI vtable +0x38), gated: a pair of the local player and a copy fails it.
// mov [rsp+8],rbx; mov [rsp+10h],rsi; push rdi; sub rsp,80h
inline constexpr uint8_t kCanClinch[18] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x74, 0x24, 0x10, 0x57, 0x48, 0x81, 0xEC, 0x80, 0x00, 0x00, 0x00,
};

// wo210_hit.cpp (WO-210 E.2): C_CombatRPG::RPGProcessHit -- the melee handlers' hit processor (its own profiler label), gated for the
// local player's blow on a copy: the gate runs the engine's dry run and returns 0 ("Hit was filtered").
// mov [rsp+20h],rbp; push rdi; push r12; push r13; push r14; push r15
inline constexpr uint8_t kRpgProcessHit[14] = {
    0x48, 0x89, 0x6C, 0x24, 0x20, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57,
};

// wo178.cpp (research, installed only by a duel trace): C_CombatActor's state handler -- the callback StartCombatMode registers on the
// model's State property (its slot read from the registered thunk, the vftable by RTTI). Pass-through: logs the actor and old/new state.
// push rbx; push rdi; push r14; sub rsp,30h; mov rbx,rcx; mov edi,r9d
inline constexpr uint8_t kStateHandler[15] = {
    0x40, 0x53, 0x57, 0x41, 0x56, 0x48, 0x83, 0xEC, 0x30, 0x48, 0x8B, 0xD9, 0x41, 0x8B, 0xF9,
};

// wo178.cpp (research, installed only by a duel trace): C_CombatSlotTrigger::StartSlot / EndSlot (their __FUNCTION__ strings). Pass-through.
// mov [rsp+8],rbx; push rdi; sub rsp,40h; mov rdi,rcx; movzx ebx,dl
inline constexpr uint8_t kSlotStart[16] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x48, 0x8B, 0xF9, 0x0F, 0xB6, 0xDA,
};
// mov [rsp+10h],rsi; push rdi; sub rsp,40h; mov rdi,rcx; mov esi,edx
inline constexpr uint8_t kSlotEnd[15] = {
    0x48, 0x89, 0x74, 0x24, 0x10, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x48, 0x8B, 0xF9, 0x8B, 0xF2,
};

// wo194.cpp: C_CutscenePlayer::EnqueueCutscene (GUIModule's export) -- every enqueued cutscene, a detour (WO-194).
// mov [rsp+18h],rbx; push rdi; sub rsp,20h; mov rbx,rcx; mov rdi,rdx
inline constexpr uint8_t kEnqueueCutscene[16] = {
    0x48, 0x89, 0x5C, 0x24, 0x18, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xD9, 0x48, 0x8B, 0xFA,
};

// wo200.cpp: C_Node::Execute (ConceptModule's export; no node class overrides its slot) -- WO-200's node gate, an entry gate.
// push rbx; push rsi; push rdi; sub rsp,80h; mov rbx,rcx; mov rsi,rdx
inline constexpr uint8_t kNodeExecute[17] = {
    0x40, 0x53, 0x56, 0x57, 0x48, 0x81, 0xEC, 0x80, 0x00, 0x00, 0x00, 0x48, 0x8B, 0xD9, 0x48, 0x8B, 0xF2,
};

// wo201.cpp: the per-soul save step (RPGModule; the one function that logs "Saving soul '%s' ... IsPlayer: %d, IsLocalPlayer: %d") --
// WO-201 V.3's save gate, a detour (Dude2 is written with IsPlayer 0 on every save path).
// mov [rsp+18h],rbx; push rbp; push rsi; push rdi; push r14; push r15; sub rsp,0C0h   (the next instruction is RIP-relative: 19 bytes)
inline constexpr uint8_t kSaveSoul[19] = {
    0x48, 0x89, 0x5C, 0x24, 0x18, 0x55, 0x56, 0x57, 0x41, 0x56, 0x41, 0x57, 0x48, 0x81, 0xEC, 0xC0, 0x00, 0x00, 0x00,
};

// wo201_near.cpp: C_DistanceTrigger's Evaluate (XGenAIModule; the tail jmp of the function that traces "no origin or target on input")
// -- WO-201 V.2's nearest player, a detour. mov [rsp+8],rbx; push rdi; sub rsp,40h; mov rdi,rcx; movaps [rsp+30h],xmm6
// (the next instruction is RIP-relative: 18 bytes)
inline constexpr uint8_t kDistEvaluate[18] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x48, 0x8B, 0xF9, 0x0F, 0x29, 0x74, 0x24, 0x30,
};

// wo233_dlg.cpp: C_DialogInstance::Update (DialogModule; the one function that calls the dialogue's input handler) -- WO-233 the
// leader's answer in a story conversation the host's world plays, a detour (pass-through unless the agent leads it).
// push rdi; sub rsp,70h; mov rdi,rcx; movaps [rsp+60h],xmm6
inline constexpr uint8_t kDlgUpdate[14] = {
    0x40, 0x57, 0x48, 0x83, 0xEC, 0x70, 0x48, 0x8B, 0xF9, 0x0F, 0x29, 0x74, 0x24, 0x60,
};

// wo201_speech.cpp: C_ActorSpeakMan::Speak (EntityModule; its own trace name) -- WO-201 F1's speech share, a detour.
// mov [rsp+18h],rsi; push r14; sub rsp,60h; mov rsi,rcx; mov r14,rdx   (the next instruction is RIP-relative: 17 bytes)
inline constexpr uint8_t kActorSpeak[17] = {
    0x48, 0x89, 0x74, 0x24, 0x18, 0x41, 0x56, 0x48, 0x83, 0xEC, 0x60, 0x48, 0x8B, 0xF1, 0x4C, 0x8B, 0xF2,
};

// wo201_vote.cpp: C_UIHudInteractiveDialog::SetDialogSequences (GUIModule; the function that references "ClearDialogSequences") --
// WO-201 F2's dialogue vote, a detour. mov [rsp+10h],dl; push rbp; push rbx; push rsi; push rdi; lea rbp,[rsp-48h];
// sub rsp,148h; mov rsi,rcx   (the next instruction is RIP-relative: 23 bytes)
inline constexpr uint8_t kSetDialogSequences[23] = {
    0x88, 0x54, 0x24, 0x10, 0x55, 0x53, 0x56, 0x57, 0x48, 0x8D, 0x6C, 0x24, 0xB8, 0x48, 0x81, 0xEC, 0x48, 0x01, 0x00, 0x00, 0x48, 0x8B, 0xF1,
};

// wo211.cpp (WO-211 B): CryAction's element-listener Lua dispatch (the one function the listeners' OnUnload calls that reads
// "__ui_action_name") -- gated so it never builds a Lua table off the main thread.
// mov [rsp+10h],rdx; push rbx; push r13; push r15; sub rsp,60h
inline constexpr uint8_t kUiElementLuaNotify[14] = {
    0x48, 0x89, 0x54, 0x24, 0x10, 0x53, 0x41, 0x55, 0x41, 0x57, 0x48, 0x83, 0xEC, 0x60,
};

// wo215.cpp: C_XGenAIModule::UpdateInternal (found by its profiler label) -- the AI update's entry, where the route's movement requests
// are made on the update's own thread (WO-215 A: a9's crash).
// mov rax,rsp; push rbp; push rdi; push r13; lea rbp,[rax-68h]; sub rsp,150h
inline constexpr uint8_t kAiUpdateInternal[18] = {
    0x48, 0x8B, 0xC4, 0x55, 0x57, 0x41, 0x55, 0x48, 0x8D, 0x68, 0x98, 0x48, 0x81, 0xEC, 0x50, 0x01, 0x00, 0x00,
};

// wo224.cpp (WO-224 B): the combo component's input (found off the engine's AI attack: `mov rcx,[rcx+4A0h]; mov edx,ebx; call`) -- seen
// on the host only, never refused: an NPC's chain input is told to the joiner as it is made.
// mov [rsp+8],rbx; push rdi; sub rsp,20h; mov rbx,rcx; mov edi,edx
inline constexpr uint8_t kComboInput[15] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xD9, 0x8B, 0xFA,
};

// wo200.cpp (WO-230 Phase 2, mp_w230_step_thread): GUIModule C_UIQuestLog's objective listener (found by wo200_rules.h kQuestLogSig).
// mov [rsp+8],rbx; mov [rsp+10h],rbp; mov [rsp+18h],rsi
inline constexpr uint8_t kQuestLogListener[15] = {
    0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x6C, 0x24, 0x10, 0x48, 0x89, 0x74, 0x24, 0x18,
};

// wo226_sched.cpp (WO-226, field fix 5): XGenAIModule C_SchedulerSubbrain::Update (found by its own name string).
// mov rax,rsp; push rbp; lea rbp,[rax-5Fh]; sub rsp,0A0h; mov [rax-10h],rbx
inline constexpr uint8_t kSchedulerUpdate[19] = {
    0x48, 0x8B, 0xC4, 0x55, 0x48, 0x8D, 0x68, 0xA1, 0x48, 0x81, 0xEC, 0xA0, 0x00, 0x00, 0x00, 0x48, 0x89, 0x58, 0xF0,
};

// wo226_sched.cpp (WO-228, mp_w228_tree_quiet): XGenAIModule C_BehaviorTreeSUBB::Update (found by its own name string; slot 22 of
// C_BehaviorTreeSUBB, C_DialogSubbrain, C_DogCompanionSubbrain, C_SwitchingSubbrain).
// mov r11,rsp; push rbp; lea rbp,[r11-118h]; sub rsp,210h   (the next instruction loads the stack cookie rip-relative: not taken)
inline constexpr uint8_t kTreeSubbUpdate[18] = {
    0x4C, 0x8B, 0xDC, 0x55, 0x49, 0x8D, 0xAB, 0xE8, 0xFE, 0xFF, 0xFF, 0x48, 0x81, 0xEC, 0x10, 0x02, 0x00, 0x00,
};

struct Entry { const char* name; const uint8_t* bytes; size_t len; };
inline constexpr Entry kAll[] = {
    {"motion UpdateMannequinTags", kMotionTags, sizeof kMotionTags},
    {"npc_trace CSystem::Render", kTraceRender, sizeof kTraceRender},
    {"wo135 dialogue gate", kDialogueGate, sizeof kDialogueGate},
    {"wo138 PauseGame", kPauseGame, sizeof kPauseGame},
    {"wo139 trespass listener", kTrespassListener, sizeof kTrespassListener},
    {"wo139 SetTrespassState", kTrespassImpl, sizeof kTrespassImpl},
    {"wo140 SkipTime ShowDialog", kSkipTimeShow, sizeof kSkipTimeShow},
    {"wo143 NPC-state request", kNpcStateRequest, sizeof kNpcStateRequest},
    {"weather BlendToProfile", kBlendToProfile, sizeof kBlendToProfile},
    {"wo178 hostility test", kHostileTest, sizeof kHostileTest},
    {"wo178 clinch start", kClinchStart, sizeof kClinchStart},
    {"wo178 CanClinch (WO-210 B.1)", kCanClinch, sizeof kCanClinch},
    {"wo224 combo input (B)", kComboInput, sizeof kComboInput},
    {"wo210 RPGProcessHit (E.2)", kRpgProcessHit, sizeof kRpgProcessHit},
    {"wo178 state handler (research)", kStateHandler, sizeof kStateHandler},
    {"wo178 slot start (research)", kSlotStart, sizeof kSlotStart},
    {"wo178 slot end (research)", kSlotEnd, sizeof kSlotEnd},
    {"wo194 EnqueueCutscene", kEnqueueCutscene, sizeof kEnqueueCutscene},
    {"wo200 C_Node::Execute", kNodeExecute, sizeof kNodeExecute},
    {"wo201 per-soul save", kSaveSoul, sizeof kSaveSoul},
    {"wo230 C_UIQuestLog objective listener (step_thread)", kQuestLogListener, sizeof kQuestLogListener},
    {"wo226 C_SchedulerSubbrain::Update (field fix 5)", kSchedulerUpdate, sizeof kSchedulerUpdate},
    {"wo228 C_BehaviorTreeSUBB::Update (tree_quiet)", kTreeSubbUpdate, sizeof kTreeSubbUpdate},
    {"wo201 C_DistanceTrigger::Evaluate", kDistEvaluate, sizeof kDistEvaluate},
    {"wo233 C_DialogInstance::Update (the leader's answer)", kDlgUpdate, sizeof kDlgUpdate},
    {"wo201 C_ActorSpeakMan::Speak", kActorSpeak, sizeof kActorSpeak},
    {"wo201 C_UIHudInteractiveDialog::SetDialogSequences", kSetDialogSequences, sizeof kSetDialogSequences},
    {"wo211 CryAction element-listener Lua dispatch (B)", kUiElementLuaNotify, sizeof kUiElementLuaNotify},
    {"wo215 C_XGenAIModule::UpdateInternal (A)", kAiUpdateInternal, sizeof kAiUpdateInternal},
};

} // namespace kcdmp::hookpro
