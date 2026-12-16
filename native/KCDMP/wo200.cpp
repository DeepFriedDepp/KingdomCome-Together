// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-200 -- see wo200.h.
#include "wo200.h"
#include "wo204_rules.h"
#include "wo202.h"
#include "wo202_rules.h"
#include "wo200_rules.h"
#include "wo194.h"
#include "wo221.h"
#include "wo228.h"

#include <windows.h>
#include <atomic>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

#include "anchors.h"
#include "engine.h"
#include "fault_guard.h"
#include "hits.h"
#include "hook_prologues.h"
#include "inline_hook.h"
#include "log.h"
#include "main_thread.h"
#include "pe_exports.h"
#include "rttr_abi.h"
#include "wo137.h"
#include "wo163.h"
#include "wo203.h"

namespace kcdmp::wo200 {

using namespace wo200rules;

namespace {

uint64_t now_ms() { return GetTickCount64(); }

// ---------------------------------------------------------------------------
// Guarded primitives (each __try in its own function; nothing that unwinds).
// ---------------------------------------------------------------------------
template <class T> bool rd(const void* base, size_t off, T* out) {
    KCDMP_FAULT_READ(site, "wo200::rd");
    if (!base || !fault::plausible_address(reinterpret_cast<uintptr_t>(base))) return false;
    return fault::guarded(site, [&] { *out = *reinterpret_cast<const T*>(static_cast<const char*>(base) + off); });
}
bool copy_cstr(const char* s, char* out, size_t n) {
    if (!s || n == 0) return false;
    KCDMP_FAULT_READ(site, "wo200::copy_cstr");
    if (fault::guarded(site, [&] {
        size_t i = 0;
        for (; i + 1 < n && s[i]; ++i) out[i] = s[i];
        out[i] = 0;
    })) return true;
    out[0] = 0;
    return false;
}
// The class name behind an object's vptr (RTTI locator) and the object's full address (the COL's offset back).
bool rtti_name(const void* obj, char* out, size_t n) {
    out[0] = 0;
    const void* vptr = nullptr; const void* col = nullptr;
    if (!obj || !rd(obj, 0, &vptr) || !vptr || !rd(vptr, static_cast<size_t>(-8), &col) || !col) return false;
    uint32_t sig = 0, tdRva = 0, selfRva = 0;
    if (!rd(col, 0, &sig) || sig != 1 || !rd(col, 12, &tdRva) || !rd(col, 20, &selfRva)) return false;
    const char* base = static_cast<const char*>(col) - selfRva;
    return copy_cstr(base + tdRva + 0x10, out, n);
}
// Does the class behind this vftable derive from `baseDecorated` (".?AVC_Effect@conceptmodule@wh@@")? Its locator's hierarchy, read.
bool derives_from(const void* vft, const char* baseDecorated) {
    const void* col = nullptr;
    if (!vft || !rd(vft, static_cast<size_t>(-8), &col) || !col) return false;
    uint32_t sig = 0, chdRva = 0, selfRva = 0;
    if (!rd(col, 0, &sig) || sig != 1 || !rd(col, 16, &chdRva) || !rd(col, 20, &selfRva)) return false;
    const char* base = static_cast<const char*>(col) - selfRva;
    const char* chd = base + chdRva;
    uint32_t n = 0, arrRva = 0;
    if (!rd(chd, 8, &n) || !rd(chd, 12, &arrRva) || n > 64) return false;
    for (uint32_t i = 0; i < n; ++i) {
        uint32_t bcdRva = 0, tdRva = 0;
        if (!rd(base + arrRva, i * 4, &bcdRva) || !rd(base + bcdRva, 0, &tdRva)) return false;
        char nm[160];
        if (copy_cstr(base + tdRva + 0x10, nm, sizeof nm) && !std::strcmp(nm, baseDecorated)) return true;
    }
    return false;
}

// A pointer that can be an object's: user range, 8-aligned. A vtable must also lie in a loaded image -- some soul-typed ports hold a
// handle by value ({1, 2}), and treating it as an object faulted every read (the 0.61.5 runs: wo200::rd 101 per session).
bool plausible_ptr(const void* p) {
    const auto u = reinterpret_cast<uintptr_t>(p);
    return u >= 0x10000 && u < 0x7FFFFFFF0000ull && (u & 7) == 0;
}
bool image_ptr(const void* p) {
    if (!plausible_ptr(p)) return false;
    MEMORY_BASIC_INFORMATION mbi{};
    return VirtualQuery(p, &mbi, sizeof mbi) == sizeof mbi && mbi.Type == MEM_IMAGE && mbi.State == MEM_COMMIT;
}

const void* full_object(const void* obj) {
    const void* vptr = nullptr; const void* col = nullptr;
    if (!plausible_ptr(obj) || !rd(obj, 0, &vptr) || !image_ptr(vptr) || !rd(vptr, static_cast<size_t>(-8), &col) || !col) return obj;
    uint32_t sig = 0, off = 0;
    if (!rd(col, 0, &sig) || sig != 1 || !rd(col, 4, &off)) return obj;
    return static_cast<const char*>(obj) - off;
}

// ---------------------------------------------------------------------------
// Anchors: exports and RTTI names only; the one patched slot is verified by what its function is.
// ---------------------------------------------------------------------------
struct Anchors {
    HMODULE cm = nullptr, cs = nullptr;
    void* execute = nullptr;          // C_Node::Execute (the gate's target)
    void* portGetNode = nullptr;      // I_Port::GetNode -> _smart_ptr<C_Node>
    void* portGetType = nullptr;      // I_Port::GetType -> rttr::type
    void* portDirection = nullptr;    // I_Port::GetDirection
    void* release = nullptr;          // C_SharedResource::Release
    void* const* outTrigVft = nullptr;   // C_OutputTriggerPort
    void* const* trigVfts[4]{};          // every trigger-port class sharing C_ActiveTriggerPort's Trigger: Active, Output, Interface, Static
    int nTrigVfts = 0;
    void* const* iPortVft = nullptr;     // I_Port (to verify the Read slot)
    void* portRead = nullptr;            // I_Port::Read (export) -- slot 16 of I_Port's vftable
    size_t portsBegin = 0, portsEnd = 0; // C_Node's port vector, read out of GetPort's own code
    // CrySystem rttr
    void* vDtor = nullptr, *vValid = nullptr, *vRawPtr = nullptr, *vIsSeq = nullptr, *vSeqView = nullptr;
    void* seqSize = nullptr, *seqValue = nullptr, *seqDtor = nullptr, *tGetName = nullptr;
    bool tap = false, gate = false, ports = false;
    // research (V.1 probe O1): the engine's own per-node hibernation, by export name
    void* nodeHibernate = nullptr, *nodeWake = nullptr;
} A;

constexpr size_t kSlotPortName = 9;     // I_Port::GetName (WO-97)
constexpr size_t kSlotPortTrigger = 15; // I_Port::Trigger (WO-97/99.5)
constexpr size_t kSlotPortRead = 16;    // I_Port::Read (verified against the export at install)
constexpr size_t kOffClockState = 0x68; // C_StateBase<enum>'s value byte (RPGModule's setter's own operand: movzx eax, byte [r15+0x68])

using TriggerFn = void (*)(void* port);
TriggerFn g_origOut = nullptr;

// --- the class table -------------------------------------------------------
struct ClassRow { const char* module; const char* rtti; Kind kind; };
const ClassRow kClasses[] = {
    {"DialogModule.dll", ".?AVC_DialogueNode@data@dialogmodule@wh@@", Kind::Dialogue},
    {"DialogModule.dll", ".?AVC_DialogueWrapper@data@dialogmodule@wh@@", Kind::Dialogue},
    {"DialogModule.dll", ".?AVC_ForcedDialogueNode@data@dialogmodule@wh@@", Kind::DialogueStarter},
    {"DialogModule.dll", ".?AVC_FaderDialogueNode@data@dialogmodule@wh@@", Kind::DialogueStarter},
    {"RPGModule.dll", ".?AVC_Timer@rpgmodule@wh@@", Kind::Clock},
    {"RPGModule.dll", ".?AVC_TimeOfDayWatch@rpgmodule@wh@@", Kind::Clock},
    {"ConceptModule.dll", ".?AVC_SceneFinishedWaiter@conceptmodule@wh@@", Kind::Waiter},
    {"XGenAIModule.dll", ".?AVC_EnableBehavior@xgenaimodule@wh@@", Kind::Behaviour},
    {"XGenAIModule.dll", ".?AVC_SetEntityContext@xgenaimodule@wh@@", Kind::EntityContext},
    {"XGenAIModule.dll", ".?AVC_SetEntityContextPreset@xgenaimodule@wh@@", Kind::EntityContext},
    {"XGenAIModule.dll", ".?AVC_SchedulerLinkActivation@xgenaimodule@wh@@", Kind::SchedulerLink},
    {"XGenAIModule.dll", ".?AVC_AddInterruptConceptNode@xgenaimodule@wh@@", Kind::Interrupt},
    {"ConceptModule.dll", ".?AVC_Function@conceptmodule@wh@@", Kind::Function},
    {"ConceptModule.dll", ".?AVC_MemberFunction@conceptmodule@wh@@", Kind::Function},
    {"ConceptModule.dll", ".?AVC_EventFunction@conceptmodule@wh@@", Kind::Function},
    {"ConceptModule.dll", ".?AVC_EventMemberFunction@conceptmodule@wh@@", Kind::Function},
    {"AnimationModule.dll", ".?AVC_FocusCameraNode@animationmodule@wh@@", Kind::View},
    {"PlayerModule.dll", ".?AVC_DisplayTutorial@playermodule@wh@@", Kind::View},
    {"GUIModule.dll", ".?AVC_PlayTrackView@guimodule@wh@@", Kind::View},
    {"RPGModule.dll", ".?AVC_AddReward@rpgmodule@wh@@", Kind::RewardPlayer},
    {"PlayerModule.dll", ".?AVC_PlayerOutfitOverride@playermodule@wh@@", Kind::RewardPlayer},
    {"RPGModule.dll", ".?AVC_BuffEffect@rpgmodule@wh@@", Kind::BodyEffect},
    {"RPGModule.dll", ".?AVC_ClothingPresetOverride@rpgmodule@wh@@", Kind::BodyEffect},
    {"RPGModule.dll", ".?AVC_WeaponPresetOverride@rpgmodule@wh@@", Kind::BodyEffect},
    {"GUIModule.dll", ".?AVC_CutsceneHandler@guimodule@wh@@", Kind::SceneStarter},   // WO-203 I.5
    {"PlayerModule.dll", ".?AVC_PlayerSwitcherConceptNode@playermodule@wh@@", Kind::PlayerSwitch},   // WO-228
};
constexpr int kNClasses = static_cast<int>(sizeof kClasses / sizeof kClasses[0]);
const void* g_vft[kNClasses]{};
bool g_isEffect[kNClasses]{};
int g_found = 0;
size_t g_offEffectActive = 0;   // C_Effect's own "is active" byte, read out of C_Effect::ExecuteNode (0 = not found)

// WO-203 I.5: what a scene handler's Execute starts (WO-193's reads, as wo194 makes them; each object's class is checked by RTTI before
// any field of it is used, and the handler's state only when the field after it is what it should be)
constexpr size_t kOffHandlerState = 0x338;   // C_CutsceneHandler: its state (0 idle, 1 queued, 2 ready, 3 playing, 4 ended, 5 finishing)
constexpr size_t kOffHandlerCfg = 0x340;     // C_CutsceneHandler: its configuration (shared_ptr; the enqueue builds it -- empty before the first)
constexpr size_t kOffCfgCutscene = 0x30;     // C_CutsceneConfiguration: the I_Cutscene from the cutscene database
constexpr size_t kOffCutsceneName = 0x08;    // I_Cutscene: its name (char*)
constexpr char kRttiHandler[] = ".?AVC_CutsceneHandler@guimodule@wh@@";
constexpr char kRttiSceneCfg[] = ".?AVC_CutsceneConfiguration@guimodule@wh@@";
constexpr char kRttiFader[] = ".?AVC_FaderCutscene@guimodule@wh@@";     // E_CutsceneType Fader (WO-149's census)
constexpr char kRttiIngame[] = ".?AVC_IngameCutscene@guimodule@wh@@";   // E_CutsceneType Ingame
const void* g_vftSceneCfg = nullptr;
const void* g_vftFader = nullptr;
const void* g_vftIngame = nullptr;

constexpr int kRowWrapper = 1;        // WO-228: kClasses' C_DialogueWrapper row
std::atomic<uint32_t> c_wrapperOpened{0};

int class_row(const void* vt) {
    if (!vt) return -1;
    for (int i = 0; i < kNClasses; ++i)
        if (g_vft[i] == vt) return i;
    return -1;
}
Kind classify(const void* vt) {
    const int i = class_row(vt);
    return i < 0 ? Kind::None : kClasses[i].kind;
}
Kind classify_node(const void* node) {
    const void* vt = nullptr;
    return rd(node, 0, &vt) ? classify(vt) : Kind::None;
}

// --- configuration -----------------------------------------------------------
std::atomic<uint8_t> g_role{kRoleUnknown};
std::atomic<bool> g_joined{false};
std::atomic<uint8_t> g_tapBits{0}, g_gateBits{0}, g_logBits{1}, g_valueBits{0};
std::atomic<bool> g_tapOn{false}, g_gateOn{false};
std::atomic<const void*> g_playerFull{nullptr};

void recompute() {
    const bool role = g_role.load() != kRoleUnknown;
    g_tapOn = A.tap && role && g_tapBits.load() != 0;
    g_gateOn = A.gate && role && g_gateBits.load() != 0;
}

// --- thread marks ---------------------------------------------------------------
thread_local uint32_t t_closure = 0;
thread_local uint32_t t_sceneCarry = 0;   // WO-203 I.5: the closure a scene's out-port carries (Tap::ContinueLocal) -- the node gate's only
thread_local int t_inGate = 0;            // our own reads inside the gate run nodes' data inputs: no gate for them
thread_local bool t_mirrorTalker = false;
thread_local bool t_mirrorLed = false;    // WO-233 item 5: the host's change came from a conversation this joiner leads (wo137's apply)
bool w233_led_owner(const char* path);    // WO-233 item 5 (below): is this the led conversation's node in the host's world
std::atomic<uint32_t> c_w233LedCaps{0}, c_w233LedRefused{0}, c_w233LedGiven{0};   // item 5's counters (status: led_caps ...)
// WO-233 item 5 (p2-rj5): a reward the led conversation's out-port gives is never reached in the leader's game (only the host's States are
// mirrored there; an AddReward hangs off the dialogue's own out-ports) -- the host keeps each one it refuses for its own Henry, the agent
// carries the path to the leader, and the leader's game pulses that AddReward itself, on its main thread (w233_reward_tick)
std::mutex g_w233RewMx;
std::vector<std::string> g_w233RewOut;   // the host: refused for the host's Henry, the leader's to be given
std::vector<std::string> g_w233RewIn;    // the leader: to give here
std::atomic<uint32_t> c_w233RewQueued{0}, c_w233RewTaken{0}, c_w233RewGiveAsked{0}, c_w233RewGiven{0}, c_w233RewGiveFail{0};
std::atomic<uint32_t> c_w233RewCodexBoth{0}, c_w233RewBodyHost{0};
// WO-233 item 5, the chosen lines (rj5/rj7 frames: "Reputation gained" on the host's screen): a line's own speech XP and reputation change
// (<Sequence Reputation=".." ReputationChangeTarget="ROLE">) -- the leader's game gives them (w233_line_tick, below the ledger)
std::vector<std::string> g_w233LineIn;   // the leader: "<dialogue> <sequence> <target|-|?> <npc,npc|->" to give here
std::atomic<uint32_t> c_w233LineGiveAsked{0};

thread_local const void* t_srcNode = nullptr;   // WO-202 II.4: the out-port pulse running on this thread
thread_local const void* t_srcPort = nullptr;

// --- counters --------------------------------------------------------------------
std::atomic<uint32_t> c_tapCalls{0}, c_captured{0}, c_quiet{0}, c_continued{0}, c_gateCalls{0}, c_gateClassified{0}, c_targetReads{0};
std::atomic<uint32_t> c_verdict[static_cast<int>(Verdict::Count)]{};
std::atomic<uint32_t> c_replays{0}, c_replayRefused{0}, c_researchDrops{0};
std::atomic<uint32_t> c_sceneContinued{0};
// WO-207 D.2: the joiner's NPC triggers (an AreaTrigger whose souls are a named NPC: the blacksmith in his smithy, Henik at the maypole).
// On the joiner those NPCs are copies moving on the host's stream, so the trigger fired at its own moments and wrote the joiner's
// States (WO-206 C1's KovarJeVKovarne and state27). Its out-port fires are dropped like a clock's: the host's world decides, its State
// arrives as a mirror. The agent names the nodes (the game's own quest files); a node object is only compared here, never dereferenced.
SRWLOCK g_npcTrigLock = SRWLOCK_INIT;
std::unordered_set<const void*> g_npcTrig;
std::atomic<bool> g_npcTrigAny{false};
std::atomic<uint32_t> c_npcTrigQuiet{0}, c_npcTrigResolved{0}, c_npcTrigMissing{0};   // WO-203 I.5: scene out-ports that carried their closure to the node gate

// --- events ----------------------------------------------------------------------
struct Ev { uint32_t seq; uint8_t kind; uint32_t closure; uint64_t atMs; std::string a, b; };
std::mutex g_evMx;
std::vector<Ev> g_ev;            // the last kMaxEv events
std::atomic<uint32_t> g_evSeq{0};
constexpr size_t kMaxEv = 400;

void push_event(uint8_t kind, uint32_t closure, const char* a, const char* b) {
    std::lock_guard<std::mutex> lk(g_evMx);
    if (g_ev.size() >= kMaxEv) g_ev.erase(g_ev.begin(), g_ev.begin() + (g_ev.size() - kMaxEv + 1));
    g_ev.push_back(Ev{g_evSeq.fetch_add(1) + 1, kind, closure, now_ms(), a ? a : "", b ? b : ""});
}

// --- closure marks (waiters, scene handlers) ------------------------------------------
struct Mark { uint32_t id; uint64_t until; };
std::mutex g_markMx;
std::unordered_map<const void*, Mark> g_marks;          // waiter / scene handler node -> the closure that enqueued it
std::unordered_set<const void*> g_closureClassSeen;     // vftables already reported as met in a closure
std::unordered_set<uint64_t> g_sceneMeetSeen;           // WO-203 I.5: (closure, handler) meets already logged -- each closure's own
std::unordered_set<std::string> g_refusedSeen;          // "verdict|path" already logged
std::unordered_map<std::string, uint64_t> g_storyLogLast;   // WO-203 I.5: path -> when its always-logged refusal was last logged
std::unordered_map<const void*, uint64_t> g_quietLast;  // clock node -> when its drop was last logged
std::atomic<const void*> g_researchDrop{nullptr};        // O4-narrow: this node's next out-port fire is dropped (research)

std::unordered_set<const void*> g_waiterDropOnce;   // host: a waiter whose OnFinished a replay fired -- its own late one is dropped

// g_markMx held: `node` carries closure `cid` for the closure's life.
void mark_locked(const void* node, uint32_t cid) {
    g_marks[node] = Mark{cid, now_ms() + kClosureTtlMs};
    if (g_marks.size() > 4096) {
        const uint64_t t = now_ms();
        for (auto it = g_marks.begin(); it != g_marks.end();) it = t > it->second.until ? g_marks.erase(it) : std::next(it);
    }
}

bool marked_closure(const void* node, uint32_t* id) {
    std::lock_guard<std::mutex> lk(g_markMx);
    auto it = g_marks.find(node);
    if (it == g_marks.end()) return false;
    if (now_ms() > it->second.until) { g_marks.erase(it); return false; }
    *id = it->second.id;
    return true;
}

bool is_trigger_port_vft(const void* vt) {
    for (int i = 0; i < A.nTrigVfts; ++i) if (A.trigVfts[i] == vt) return true;
    return false;
}

// ---------------------------------------------------------------------------
// Engine calls
// ---------------------------------------------------------------------------
using GetNodeFn = void* (*)(const void* port, void** ret);
using GetTypeFn = void* (*)(const void* port, void* retType);
using DirFn = int (*)(const void* port);
using ReleaseFn = void (*)(const void* res);
using ReadFn = void* (*)(const void* port, rttr::Variant* ret);
using VDtorFn = void (*)(rttr::Variant* v);
using VBoolFn = bool (*)(const rttr::Variant* v);
using VPtrFn = void* (*)(const rttr::Variant* v);
using VSeqFn = void* (*)(const rttr::Variant* v, void* retView);
using SeqSizeFn = size_t (*)(const void* view);
using SeqValueFn = void* (*)(const void* view, rttr::Variant* ret, size_t i);
using SeqDtorFn = void (*)(void* view);
using TNameFn = void* (*)(const void* type, void* retSv);

void call_release(const void* res) {
    if (!res || !A.release) return;
    KCDMP_FAULT_CALL(site, "wo200::release");
    fault::guarded(site, [&] { reinterpret_cast<ReleaseFn>(A.release)(res); });
}
void* port_owner(const void* port) {
    if (!A.portGetNode) return nullptr;
    KCDMP_FAULT_CALL(site, "wo200::port_owner");
    void* node = nullptr;
    if (!fault::guarded(site, [&] { reinterpret_cast<GetNodeFn>(A.portGetNode)(port, &node); })) return nullptr;
    return node;
}
bool port_name(const void* port, char* out, size_t n) {
    out[0] = 0;
    const void* vt = nullptr; void* fn = nullptr;
    if (!port || !rd(port, 0, &vt) || !vt || !rd(vt, kSlotPortName * 8, &fn) || !fn) return false;
    KCDMP_FAULT_CALL(site, "wo200::port_name");
    const void* ref = nullptr;
    if (!fault::guarded(site, [&] { ref = reinterpret_cast<const void* (*)(const void*)>(fn)(port); }) || !ref) return false;
    const char* s = nullptr;
    return rd(ref, 0, &s) && s && copy_cstr(s, out, n);
}

// ---------------------------------------------------------------------------
// Who a node's soul inputs name. Each In port whose type is a soul type is read the way the node itself reads it (I_Port::Read), and
// every soul in the value (one, or a sequence through rttr's own view) is compared with the local player's soul (full objects).
// ---------------------------------------------------------------------------
bool type_name_of(const void* port, char* out, size_t n) {
    out[0] = 0;
    if (!A.portGetType || !A.tGetName) return false;
    KCDMP_FAULT_CALL(site, "wo200::port_type");
    struct { const char* d; size_t n; } sv{nullptr, 0};
    if (!fault::guarded(site, [&] {
        void* type[2] = {nullptr, nullptr};
        reinterpret_cast<GetTypeFn>(A.portGetType)(port, type);
        reinterpret_cast<TNameFn>(A.tGetName)(type, &sv);
    }) || !sv.d) return false;
    const size_t m = sv.n < n - 1 ? sv.n : n - 1;
    KCDMP_FAULT_READ(rsite, "wo200::port_type_copy");
    if (!fault::guarded(rsite, [&] { std::memcpy(out, sv.d, m); })) return false;
    out[m] = 0;
    return true;
}
int port_dir(const void* port) {
    if (!A.portDirection) return -1;
    KCDMP_FAULT_CALL(site, "wo200::port_dir");
    int d = -1;
    fault::guarded(site, [&] { d = reinterpret_cast<DirFn>(A.portDirection)(port); });
    return d;
}
bool read_port(const void* port, rttr::Variant* v) {
    void* fn = nullptr; const void* vt = nullptr;
    if (!rd(port, 0, &vt) || !vt || !rd(vt, kSlotPortRead * 8, &fn) || !fn) return false;
    KCDMP_FAULT_CALL(site, "wo200::port_read");
    std::memset(v, 0, sizeof *v);
    return fault::guarded(site, [&] { reinterpret_cast<ReadFn>(fn)(port, v); });
}
void variant_dtor(rttr::Variant* v) {
    KCDMP_FAULT_CALL(site, "wo200::variant_dtor");
    fault::guarded(site, [&] { reinterpret_cast<VDtorFn>(A.vDtor)(v); });
}
// One value's souls: `fn(soulFull)` for each; the count seen.
template <class F> int each_soul(rttr::Variant* v, F&& fn) {
    KCDMP_FAULT_CALL(site, "wo200::variant_souls");
    int seen = 0;
    bool valid = false;
    if (!fault::guarded(site, [&] { valid = reinterpret_cast<VBoolFn>(A.vValid)(v); }) || !valid) return 0;
    bool seq = false;
    fault::guarded(site, [&] { seq = reinterpret_cast<VBoolFn>(A.vIsSeq)(v); });
    if (!seq) {
        void* p = nullptr;
        if (fault::guarded(site, [&] { p = reinterpret_cast<VPtrFn>(A.vRawPtr)(v); }) && plausible_ptr(p)) { fn(full_object(p)); ++seen; }
        return seen;
    }
    alignas(16) unsigned char view[512]{};
    if (!fault::guarded(site, [&] { reinterpret_cast<VSeqFn>(A.vSeqView)(v, view); })) return 0;
    size_t n = 0;
    fault::guarded(site, [&] { n = reinterpret_cast<SeqSizeFn>(A.seqSize)(view); });
    if (n > 64) n = 64;
    for (size_t i = 0; i < n; ++i) {
        rttr::Variant e{};
        if (!fault::guarded(site, [&] { reinterpret_cast<SeqValueFn>(A.seqValue)(view, &e, i); })) break;
        void* p = nullptr;
        if (fault::guarded(site, [&] { p = reinterpret_cast<VPtrFn>(A.vRawPtr)(&e); }) && plausible_ptr(p)) { fn(full_object(p)); ++seen; }
        variant_dtor(&e);
    }
    fault::guarded(site, [&] { reinterpret_cast<SeqDtorFn>(A.seqDtor)(view); });
    return seen;
}

Target read_target(const void* node, bool dump = false) {
    if (!A.ports) return Target::Unknown;
    c_targetReads.fetch_add(1, std::memory_order_relaxed);
    const void* const* b = nullptr; const void* const* e = nullptr;
    if (!rd(node, A.portsBegin, &b) || !rd(node, A.portsEnd, &e) || !b || !e || e < b || e - b > 96) return Target::Unknown;
    const void* player = g_playerFull.load();
    ++t_inGate;
    Target t = Target::Unknown;
    for (const void* const* it = b; it < e; ++it) {
        const void* port = nullptr;
        if (!rd(it, 0, &port) || !port) continue;
        char ty[160]; char nm[96];
        const int dir = port_dir(port);
        const bool typed = type_name_of(port, ty, sizeof ty);
        char pcls[96] = "";
        if (dump) { port_name(port, nm, sizeof nm); rtti_name(port, pcls, sizeof pcls); }
        if (!typed || !is_soul_type(ty) || dir != 1) {
            if (dump) logf("WO200-RESEARCH port %s dir=%d type=%s class=%s", nm, dir, typed ? ty : "?", pcls);
            continue;
        }
        rttr::Variant v{};
        if (!read_port(port, &v)) continue;
        int players = 0, others = 0;
        const int n = each_soul(&v, [&](const void* soul) { if (player && soul == player) ++players; else ++others; });
        variant_dtor(&v);
        if (dump) logf("WO200-RESEARCH port %s dir=%d type=%s souls=%d player=%d other=%d", nm, dir, ty, n, players, others);
        if (players) { t = Target::Player; break; }
        if (others) t = Target::Other;
    }
    --t_inGate;
    return t;
}

// The node's parent module's instance name (library instances keep their library's name).
bool parent_name(const void* node, char* out, size_t n) {
    out[0] = 0;
    char path[480];
    if (!wo137::path_of(node, path, sizeof path)) return false;
    char* last = std::strrchr(path, '.');
    if (!last) return false;
    *last = 0;
    const char* p = std::strrchr(path, '.');
    return copy_cstr(p ? p + 1 : path, out, n);
}

// ---------------------------------------------------------------------------
// WO-203 I.5: what a C_CutsceneHandler's Execute would start. Its state is trusted only when the configuration field after it is what it
// should be (empty, or a C_CutsceneConfiguration by RTTI); the scene's class is read only when the decision needs it (the host inside a
// replay closure). A scene not read says why, once per reason.
// ---------------------------------------------------------------------------
struct HandlerRead { int state = -1; Scene scene = Scene::Unknown; char cls[96]; char name[96]; };
std::atomic<uint32_t> g_sceneWhySaid{0};

void scene_not_read(uint32_t bit, const char* why) {
    if (g_sceneWhySaid.fetch_or(bit) & bit) return;
    logf("WO200-SCENE a scene handler's scene is not read (%s) -- inside a host replay closure its start is refused anyway (fail closed); "
         "said once", why);
}

void read_handler(const void* node, bool wantClass, HandlerRead* h) {
    h->state = -1; h->scene = Scene::Unknown; h->cls[0] = 0; h->name[0] = 0;
    const void* cfg = nullptr; const void* cvt = nullptr;
    const bool cfgRead = rd(node, kOffHandlerCfg, &cfg);
    const bool cfgOk = cfgRead && plausible_ptr(cfg) && g_vftSceneCfg && rd(cfg, 0, &cvt) && cvt == g_vftSceneCfg;
    int32_t st = -1;
    if (cfgRead && (!cfg || cfgOk) && rd(node, kOffHandlerState, &st)) h->state = st;
    if (!handler_may_start(h->state)) { h->scene = Scene::NoStart; return; }
    if (!wantClass) return;
    if (!g_vftSceneCfg || (!g_vftFader && !g_vftIngame)) {
        scene_not_read(1, "C_CutsceneConfiguration, C_FaderCutscene or C_IngameCutscene not resolved by RTTI");
        return;
    }
    if (!cfgRead || !cfg) { scene_not_read(2, "the handler has no configuration yet: its first enqueue builds it"); return; }
    if (!cfgOk) { scene_not_read(4, "the handler's configuration field is not a C_CutsceneConfiguration: another layout?"); return; }
    const void* cs = nullptr; const void* svt = nullptr;
    if (!rd(cfg, kOffCfgCutscene, &cs) || !plausible_ptr(cs) || !rd(cs, 0, &svt) || !image_ptr(svt)) {
        scene_not_read(8, "the configuration holds no readable cutscene");
        return;
    }
    rtti_name(cs, h->cls, sizeof h->cls);
    const char* np = nullptr;
    if (rd(cs, kOffCutsceneName, &np) && np && fault::plausible_address(reinterpret_cast<uintptr_t>(np)) && copy_cstr(np, h->name, sizeof h->name))
        for (char* q = h->name; *q; ++q) if (*q < 0x20 || *q > 0x7E) *q = '?';
    const bool player = svt == g_vftFader || svt == g_vftIngame || derives_from(svt, kRttiFader) || derives_from(svt, kRttiIngame);
    h->scene = player ? Scene::Player : Scene::Other;
}

// ---------------------------------------------------------------------------
// WO-231 Phase 2 (mp_w231_entry_counts): a story place counts as entered when either player walks in.
//
// The game's own area triggers watch the player of their own world: the joiner's entry into a story place (the race's finish, the
// healer's room) happens only in his world, where WO-208 keeps the trigger quiet (the host's world decides), and the host's world never
// sees it -- so the step waited for the host to walk in too (WO-230's field: 11 such entries reported as host-differs). Now:
//   * the joiner: a quiet area trigger's OnEnter / OnLeave / OnAllEnter / OnAllLeave is told to the agent (kEvEntry); the agent sends it
//     on only when that trigger is a story place (its list: the game's quest files sorted, own places -- trespass, crime, shops, the
//     leash, tutorials, and the ones not sorted -- stay each player's own);
//   * the host: the joiner's entry arrives over the pipe (op 252 sub 7), waits for the next frame and runs there, on the main thread: the
//     trigger's own out-port pulsed once in the host's world, as if the host's player had walked in -- unless the party is already
//     inside. The two players are one party: the host's own pulses of a trigger the joiner is inside are not run either (party_step).
// The node is looked up by its path each time (no pointer is kept across frames but as a key that is never read).
// ---------------------------------------------------------------------------
struct W231Party { bool hostIn[2]; bool joinerIn[2]; };
std::mutex g_w231PartyMx;
std::unordered_map<const void*, W231Party> g_w231Party;   // key only: never read through
SRWLOCK g_w231VtLock = SRWLOCK_INIT;
std::unordered_map<const void*, uint8_t> g_w231AreaVt;    // a node class's vftable -> 1 = an area trigger, 0 = not
struct W231EntryJob { std::string path, port; uint64_t at; };
std::vector<W231EntryJob> g_w231Entries;                  // under g_w231PartyMx
std::atomic<uint32_t> g_w231EntryN{0};
thread_local bool t_w231EntryFire = false;                // the host's own run of a joiner's entry: not the host's own walk
std::atomic<uint32_t> c_w231EntSent{0}, c_w231EntRan{0}, c_w231EntParty{0}, c_w231EntDup{0}, c_w231EntNoNode{0}, c_w231EntNotArea{0},
    c_w231HostDropped{0}, c_w231HostSeen{0}, c_w231EntResets{0};
constexpr size_t kW231PartyCap = 4096;
constexpr size_t kW231EntryMax = 64;

bool w231_is_area(const void* node) {
    const void* vt = nullptr;
    if (!node || !rd(node, 0, &vt) || !vt) return false;
    AcquireSRWLockShared(&g_w231VtLock);
    auto it = g_w231AreaVt.find(vt);
    const int known = it == g_w231AreaVt.end() ? -1 : it->second;
    ReleaseSRWLockShared(&g_w231VtLock);
    if (known >= 0) return known == 1;
    char cls[128] = "";
    const bool area = rtti_name(node, cls, sizeof cls) && std::strstr(cls, "AreaTrigger") != nullptr;
    AcquireSRWLockExclusive(&g_w231VtLock);
    if (g_w231AreaVt.size() < 512) g_w231AreaVt[vt] = area ? 1 : 0;
    ReleaseSRWLockExclusive(&g_w231VtLock);
    return area;
}

W231Party& w231_party_of(const void* node) {   // under g_w231PartyMx
    if (g_w231Party.size() >= kW231PartyCap && !g_w231Party.count(node))
        for (auto it = g_w231Party.begin(); it != g_w231Party.end();)
            it = (it->second.joinerIn[0] || it->second.joinerIn[1]) ? std::next(it) : g_w231Party.erase(it);
    return g_w231Party[node];
}

// The joiner (any thread, inside the WO-207 quiet branch): tell the agent.
void w231_joiner_entry(const void* owner, const void* port) {
    char pn[64] = "";
    int pair = 0;
    if (!port_name(port, pn, sizeof pn) || wo200rules::entry_kind(pn, &pair) == wo200rules::Entry::None) return;
    char path[480] = "?";
    wo137::path_of(owner, path, sizeof path);
    const uint32_t n = c_w231EntSent.fetch_add(1, std::memory_order_relaxed) + 1;
    if (n <= 60 || n % 50 == 0)
        logf("W231-ENTRY joiner: %s :: %s -- told to the agent: a story place's entry goes on to the host's world [n=%u]", path, pn, n);
    push_event(kEvEntry, 0, pn, path);
}

// The host (the tap, any thread): his own pulse of an area trigger. True = not run (the joiner is inside: the party's state is unchanged).
bool w231_host_pulse(const void* owner, const void* port) {
    if (t_w231EntryFire || !w231_is_area(owner)) return false;
    char pn[64] = "";
    int pair = 0;
    if (!port_name(port, pn, sizeof pn)) return false;
    const wo200rules::Entry e = wo200rules::entry_kind(pn, &pair);
    if (e == wo200rules::Entry::None) return false;
    c_w231HostSeen.fetch_add(1, std::memory_order_relaxed);
    wo200rules::PartyAct act;
    {
        std::lock_guard<std::mutex> lk(g_w231PartyMx);
        W231Party& p = w231_party_of(owner);
        act = wo200rules::party_step(true, e, &p.hostIn[pair], &p.joinerIn[pair]);
    }
    if (act != wo200rules::PartyAct::Drop) return false;
    const uint32_t n = c_w231HostDropped.fetch_add(1, std::memory_order_relaxed) + 1;
    char path[480] = "?";
    wo137::path_of(owner, path, sizeof path);
    if (n <= 60 || n % 50 == 0)
        logf("W231-ENTRY host: %s :: %s not run -- the joiner %s: the party %s [n=%u]", path, pn,
             e == wo200rules::Entry::Enter ? "is already inside" : "is still inside", e == wo200rules::Entry::Enter ? "entered once" : "has not left", n);
    push_event(kEvEntry, 5, pn, path);
    return true;
}

// The host (main thread, w231_tick): one joiner entry, by its node's path.
struct W231EntryCtx { const char* port; int result; };   // 0 no node, 1 ran, 2 the party already, 3 dup, 4 not an area trigger, 6 no port
bool w231_entry_on(void* node, void* p) {
    auto* c = static_cast<W231EntryCtx*>(p);
    if (!w231_is_area(node)) { c->result = 4; return true; }
    int pair = 0;
    const wo200rules::Entry e = wo200rules::entry_kind(c->port, &pair);
    if (e == wo200rules::Entry::None) { c->result = 4; return true; }
    wo200rules::PartyAct act;
    {
        std::lock_guard<std::mutex> lk(g_w231PartyMx);
        W231Party& pt = w231_party_of(node);
        act = wo200rules::party_step(false, e, &pt.hostIn[pair], &pt.joinerIn[pair]);
    }
    if (act == wo200rules::PartyAct::Dup) { c->result = 3; return true; }
    if (act == wo200rules::PartyAct::Drop) { c->result = 2; return true; }
    void* port = wo137::find_port_ref(node, c->port);
    if (!port) { c->result = 6; return true; }
    const void* pvt = nullptr; void* fn = nullptr;
    if (rd(port, 0, &pvt) && is_trigger_port_vft(pvt) && rd(pvt, kSlotPortTrigger * 8, &fn) && fn) {
        t_w231EntryFire = true;
        reinterpret_cast<TriggerFn>(fn)(port);   // the trigger's own out-port, as the game pulses it -- no guard of its own: it runs inside the frame task's guard, as WO-200's replay (replay_on) does
        t_w231EntryFire = false;
        c->result = 1;
    } else {
        c->result = 6;
    }
    wo137::release_ref(port);
    return true;
}

void w231_entry_tick() {
    if (g_w231EntryN.load(std::memory_order_relaxed) == 0) return;
    std::vector<W231EntryJob> run;
    {
        std::lock_guard<std::mutex> lk(g_w231PartyMx);
        run.swap(g_w231Entries);
        g_w231EntryN.store(0);
    }
    for (const W231EntryJob& j : run) {
        W231EntryCtx c{j.port.c_str(), 0};
        if (!A.tap || !wo137::visit_node(j.path.c_str(), &w231_entry_on, &c)) c.result = 0;
        static const char* kRes[] = {"no such node here (not loaded?)", "ran in this world: the party walked in", "not run: the host is inside, the party's place is unchanged",
                                     "nothing: the same as before", "not an area trigger", "?", "its out-port not found"};
        (c.result == 1 ? c_w231EntRan : c.result == 2 ? c_w231EntParty : c.result == 3 ? c_w231EntDup : c.result == 4 ? c_w231EntNotArea : c_w231EntNoNode)
            .fetch_add(1, std::memory_order_relaxed);
        logf("W231-ENTRY host: the joiner's %s :: %s -> %s (%llu ms after it arrived)", j.path.c_str(), j.port.c_str(), kRes[c.result < 7 ? c.result : 5],
             static_cast<unsigned long long>(now_ms() - j.at));
        push_event(kEvEntry, static_cast<uint32_t>(10 + c.result), j.port.c_str(), j.path.c_str());
    }
}

// ---------------------------------------------------------------------------
// Gate 1: the tap.
// ---------------------------------------------------------------------------
void out_trigger_body(void* port) {
    // The engine's own pulse always runs unguarded (a fault deep in the graph is the game's, never ours to swallow).
    if (!g_tapOn.load(std::memory_order_relaxed) && !g_researchDrop.load(std::memory_order_relaxed)) {
        if (wo202::on(wo202rules::kBitQuestFail)) {   // WO-202 II.4: the pulse's port is the source of what it changes (the owner, below, only when asked)
            const void* ps = t_srcPort; const void* ns = t_srcNode;
            t_srcPort = port; t_srcNode = nullptr;
            g_origOut(port);
            t_srcPort = ps; t_srcNode = ns;
            return;
        }
        g_origOut(port); return;
    }
    c_tapCalls.fetch_add(1, std::memory_order_relaxed);
    void* owner = port_owner(port);
    if (!owner) { g_origOut(port); return; }
    const void* drop = g_researchDrop.load();
    if (drop && owner == drop && g_researchDrop.compare_exchange_strong(drop, nullptr)) {   // O4-narrow (research): one fire, any class
        c_researchDrops.fetch_add(1);
        char path[480] = "?", pn[96] = "?";
        wo137::path_of(owner, path, sizeof path); port_name(port, pn, sizeof pn);
        logf("WO200-QUIET research: dropped one fire of %s :: %s (the clock stays readable; its downstream did not run)", path, pn);
        push_event(kEvQuietDrop, 0, pn, path);
        call_release(owner);
        return;
    }
    if (g_role.load() == kRoleHost && wo228::on(wo228::kBitW231EntryCounts) && w231_host_pulse(owner, port)) {   // WO-231 Phase 2
        call_release(owner);
        return;
    }
    if (g_npcTrigAny.load(std::memory_order_relaxed) && g_role.load() == kRoleJoiner && g_joined.load()) {   // WO-207 D.2
        AcquireSRWLockShared(&g_npcTrigLock);
        const bool npcTrig = g_npcTrig.count(owner) != 0;
        ReleaseSRWLockShared(&g_npcTrigLock);
        if (npcTrig) {
            if (wo228::on(wo228::kBitW231EntryCounts)) w231_joiner_entry(owner, port);   // WO-231 Phase 2: before the quiet line's own event
            c_npcTrigQuiet.fetch_add(1, std::memory_order_relaxed);
            bool log = false;
            {
                std::lock_guard<std::mutex> lk(g_markMx);
                uint64_t& last = g_quietLast[owner];
                const uint64_t t = now_ms();
                if (last == 0 || t - last >= kQuietLogEveryMs) { last = t; log = true; }
            }
            if (log) {
                char path[480] = "?", pn[96] = "?";
                wo137::path_of(owner, path, sizeof path); port_name(port, pn, sizeof pn);
                logf("WO207-QUIET joiner: %s :: %s not run -- an NPC's own trigger: the host's world decides (its State arrives as a mirror)", path, pn);
                push_event(kEvQuietDrop, 0, pn, path);
            }
            call_release(owner);
            return;
        }
    }
    const Kind k = classify_node(owner);
    const uint32_t cur = t_closure;
    if (k == Kind::Waiter && cur == 0) {
        bool dropIt = false;
        {
            std::lock_guard<std::mutex> lk(g_markMx);
            if (g_waiterDropOnce.count(owner)) {
                char pn0[64] = "";
                port_name(port, pn0, sizeof pn0);
                if (!std::strcmp(pn0, "OnFinished")) { g_waiterDropOnce.erase(owner); dropIt = true; }
            }
        }
        if (dropIt) {
            char path[480] = "?";
            wo137::path_of(owner, path, sizeof path);
            logf("WO200-TAP host: %s :: OnFinished dropped -- the joiner's replay already finished this waiter (its own scene ended late)", path);
            call_release(owner);
            return;
        }
    }
    uint32_t markId = 0;
    const bool marked = (k == Kind::Waiter || k == Kind::SceneStarter) && (g_tapBits.load() & 4) && cur == 0 && marked_closure(owner, &markId);
    const Tap act = tap(g_role.load(), k, g_joined.load(), (g_tapBits.load() & 2) != 0, (g_tapBits.load() & 1) != 0, marked, cur != 0);
    switch (act) {
        case Tap::QuietDrop: {
            c_quiet.fetch_add(1, std::memory_order_relaxed);
            bool log = false;
            {
                std::lock_guard<std::mutex> lk(g_markMx);
                uint64_t& last = g_quietLast[owner];
                const uint64_t t = now_ms();
                if (last == 0 || t - last >= kQuietLogEveryMs) { last = t; log = true; }
            }
            if (log) {
                char path[480] = "?", pn[96] = "?";
                wo137::path_of(owner, path, sizeof path); port_name(port, pn, sizeof pn);
                logf("WO200-QUIET joiner: %s :: %s not run -- the host's clock decides (the host's values arrive as mirrors)", path, pn);
                push_event(kEvQuietDrop, 0, pn, path);
            }
            call_release(owner);
            return;
        }
        case Tap::Capture: {
            char path[480] = "?", pn[96] = "?";
            wo137::path_of(owner, path, sizeof path); port_name(port, pn, sizeof pn);
            // WO-233 item 5: an out-port of the conversation the joiner leads in the host's world -- its closure says so
            const bool led = g_role.load() == kRoleHost && w233_led_owner(path);
            if (led) c_w233LedCaps.fetch_add(1, std::memory_order_relaxed);
            const uint32_t id = kLocalClosureBit | (led ? kLedClosureBit : 0u) | ((c_captured.fetch_add(1) + 1) & 0x3FFFFFFFu);
            push_event(kEvCapture, id, pn, path);
            logf("WO200-TAP %s %s :: %s closure=%08X (runs here; the agent decides what goes to the host)",
                 g_role.load() == kRoleHost ? "host" : "joiner", path, pn, id);
            t_closure = id;
            g_origOut(port);
            t_closure = cur;
            call_release(owner);
            return;
        }
        case Tap::Continue: {
            c_continued.fetch_add(1, std::memory_order_relaxed);
            char path[480] = "?", pn[96] = "?";
            wo137::path_of(owner, path, sizeof path); port_name(port, pn, sizeof pn);
            logf("WO200-TAP waiter %s :: %s continues closure %08X", path, pn, markId);
            // the joiner's own conversation goes on here (its scene ended): the agent sends this pulse as a continuation of the replay
            if (closure_is_local(markId)) push_event(kEvCapture, markId, pn, path);
            t_closure = markId;
            g_origOut(port);
            t_closure = cur;
            call_release(owner);
            return;
        }
        case Tap::ContinueLocal: {
            // WO-203 I.5: a scene a closure started (the fader's AfterPlay, frames later): the closure goes on for the node gate only. The
            // joiner's forced dialogue it starts is then his own chain (B7 runs it); on the host it is the replay's (the skip list refuses
            // it). Nothing is captured or sent, and the thread's own closure stays 0: the State changes it makes go out as before.
            c_sceneContinued.fetch_add(1, std::memory_order_relaxed);
            char path[480] = "?", pn[96] = "?";
            wo137::path_of(owner, path, sizeof path); port_name(port, pn, sizeof pn);
            logf("WO200-TAP %s scene %s :: %s continues closure %08X for the node gate (its scene began inside it; nothing is captured or sent)",
                 g_role.load() == kRoleHost ? "host" : "joiner", path, pn, markId);
            if (!_stricmp(pn, "OnFinished")) { std::lock_guard<std::mutex> lk(g_markMx); g_marks.erase(owner); }   // the scene's last port
            const uint32_t pc = t_sceneCarry;
            const void* ps = t_srcPort; const void* ns = t_srcNode;   // WO-202 II.4: the source of what this pulse changes, as for any pulse
            t_srcPort = port; t_srcNode = owner;
            t_sceneCarry = markId;
            g_origOut(port);
            t_sceneCarry = pc;
            t_srcPort = ps; t_srcNode = ns;
            call_release(owner);
            return;
        }
        default:
            break;
    }
    call_release(owner);
    const void* ps = t_srcPort; const void* ns = t_srcNode;   // WO-202 II.4: the source of what this pulse changes
    t_srcPort = port; t_srcNode = owner;
    g_origOut(port);
    t_srcPort = ps; t_srcNode = ns;
}

// ---------------------------------------------------------------------------
// WO-230 Phase 2 (mp_w230_step_thread): a quest step that arrives inside the quest log's telling of an objective's change waits.
//
// What the bench showed (the WO's notes): the host walks into an area two of his quest's triggers watch, each with an objective to
// finish -- a state only co-op makes, because the joiner's own entries are not entries of the host's world. The first trigger's step
// finishes its objective; C_UIQuestLog's listener walks the quest's compass marks; taking a mark off the compass (C_UICompass::RemoveMark)
// makes the game look at the areas again, ON THE SAME THREAD, and the second trigger's whole step runs inside the first walk: its own
// walk takes entries out of the tree the first is standing in, and the first then reads a freed entry. The game alone faults the same
// way from that save. Here the second step is kept back until the first telling and its step are done, then run as the tap would have
// run it -- the order the two steps have when the player enters twice.
//
// Threads: everything is the calling thread's own (thread_local); the step is run on the thread it arrived on, by the tap's own code.
// The waiting port's node is held by its own reference (C_Port::GetNode's) until its step has run.
// ---------------------------------------------------------------------------
using QlogFn = void (*)(void* self, int kind, void* objective, void* quest);
QlogFn g_origQlog = nullptr;
std::atomic<int> g_qlogHook{0};   // 0 = not tried yet, 1 = on, 2 = refused (the reason is in the log)
thread_local int t_qlogDepth = 0;    // the quest log's listener calls on this thread's stack
thread_local int t_pulseDepth = 0;   // trigger-port pulses on this thread's stack
struct WaitingStep { void* port; void* owner; uint64_t at; };
thread_local WaitingStep t_waiting[wo200rules::kStepWaitMax];
thread_local int t_waitingN = 0;
std::atomic<uint32_t> c_stepWaited{0}, c_stepRan{0}, c_stepInsideOff{0}, c_stepNoRoom{0}, c_qlogCalls{0};

void run_waiting_steps() {
    // in the order they came; a step run here may make the quest log tell a change of its own and add to the row: the loop takes it too
    for (int i = 0; i < t_waitingN; ++i) {
        const WaitingStep w = t_waiting[i];
        const uint32_t n = c_stepRan.fetch_add(1, std::memory_order_relaxed) + 1;
        if (n <= 40 || n % 100 == 0) {
            char path[480] = "?", pn[96] = "?";
            wo137::path_of(w.owner, path, sizeof path); port_name(w.port, pn, sizeof pn);
            logf("W230-STEP %s :: %s runs now: the quest log's telling it arrived in is done (%llu ms kept back, thread %lu) [n=%u]", path, pn,
                 static_cast<unsigned long long>(now_ms() - w.at), GetCurrentThreadId(), n);
        }
        ++t_pulseDepth;
        out_trigger_body(w.port);
        --t_pulseDepth;
        call_release(w.owner);
    }
    t_waitingN = 0;
}

void hooked_qlog_listener(void* self, int kind, void* objective, void* quest) {
    c_qlogCalls.fetch_add(1, std::memory_order_relaxed);
    ++t_qlogDepth;
    g_origQlog(self, kind, objective, quest);   // the game's own, unguarded
    --t_qlogDepth;
    if (steps_run_now(t_qlogDepth, t_pulseDepth, t_waitingN)) run_waiting_steps();   // a change told outside any quest step (a console order)
}

void hooked_out_trigger(void* port) {
    if (t_qlogDepth > 0) {
        const bool on = wo228::on(wo228::kBitW230StepThread);
        void* owner = step_waits(on, t_qlogDepth, t_waitingN) ? port_owner(port) : nullptr;
        if (owner) {
            t_waiting[t_waitingN++] = WaitingStep{port, owner, now_ms()};
            const uint32_t n = c_stepWaited.fetch_add(1, std::memory_order_relaxed) + 1;
            if (n <= 40 || n % 100 == 0) {
                char path[480] = "?", pn[96] = "?";
                wo137::path_of(owner, path, sizeof path); port_name(port, pn, sizeof pn);
                logf("W230-STEP %s :: %s arrived inside the quest log's telling of an objective's change (thread %lu): it waits until that is done "
                     "[n=%u]", path, pn, GetCurrentThreadId(), n);
            }
            return;
        }
        const uint32_t n = (on ? c_stepNoRoom : c_stepInsideOff).fetch_add(1, std::memory_order_relaxed) + 1;
        if (n <= 20 || n % 100 == 0)
            logf("W230-STEP a quest step arrived inside the quest log's telling of an objective's change (thread %lu) and runs at once, as the game "
                 "runs it: %s [n=%u]", GetCurrentThreadId(), on ? "no room to keep it back, or its node could not be held" : "mp_w230_step_thread is off", n);
    }
    ++t_pulseDepth;
    out_trigger_body(port);
    --t_pulseDepth;
    if (steps_run_now(t_qlogDepth, t_pulseDepth, t_waitingN)) run_waiting_steps();
}

// The listener's hook: GUIModule may load after this DLL, so it is tried at install() and then once a second from tick() until the module
// is there.
void qlog_hook_try() {
    if (g_qlogHook.load() != 0) return;
    HMODULE gm = GetModuleHandleA("GUIModule.dll");
    if (!gm) return;
    int want = 0;
    if (!g_qlogHook.compare_exchange_strong(want, 2)) return;
    anchor::Range text{};
    if (!anchor::section(gm, ".text", &text) || text.size() < sizeof kQuestLogSig) { logf("W230-STEP GUIModule's code not found -- the hook is NOT on"); return; }
    const uint8_t* found = nullptr; int hits = 0;
    const uint8_t* b = reinterpret_cast<const uint8_t*>(text.begin);
    const size_t n = text.size() - sizeof kQuestLogSig;
    for (size_t i = 0; i <= n; ++i) {
        if (b[i] != kQuestLogSig[0] || b[i + 1] != kQuestLogSig[1]) continue;
        if (quest_log_sig_at(b + i)) { if (!found) found = b + i; ++hits; }
    }
    if (hits != 1) { logf("W230-STEP the quest log's listener was found %d times in GUIModule (1 wanted) -- the hook is NOT on", hits); return; }
    // the way to the original is written before the patch goes in (inline_hook.cpp): straight into the pointer the detour calls
    const char* why = nullptr;
    if (!inlinehook::install_detour(const_cast<uint8_t*>(found), hookpro::kQuestLogListener, sizeof hookpro::kQuestLogListener,
                                    reinterpret_cast<void*>(&hooked_qlog_listener), reinterpret_cast<void**>(&g_origQlog), &why)) {
        logf("W230-STEP the quest log's listener at GUIModule+0x%zx was not hooked (%s) -- the hook is NOT on", static_cast<size_t>(found - reinterpret_cast<const uint8_t*>(gm)),
             why ? why : "?");
        return;
    }
    g_qlogHook.store(1);
    logf("W230-STEP hook on: C_UIQuestLog's objective listener at GUIModule+0x%zx (found by its own bytes, once); mp_w230_step_thread=%d",
         static_cast<size_t>(found - reinterpret_cast<const uint8_t*>(gm)), wo228::on(wo228::kBitW230StepThread) ? 1 : 0);
}

int w230_step_status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "step_thread=%d listener_hook=%d listener_calls=%u steps_kept_back=%u steps_run_after=%u "
                         "inside_run_at_once_off=%u inside_run_at_once_no_room=%u",
                         wo228::on(wo228::kBitW230StepThread) ? 1 : 0, g_qlogHook.load(), c_qlogCalls.load(), c_stepWaited.load(), c_stepRan.load(),
                         c_stepInsideOff.load(), c_stepNoRoom.load());
}
const bool kW230StepReg = wo221::add_status("w230_step", &w230_step_status);


// ---------------------------------------------------------------------------
// Gate 2: the node gate (C_Node::Execute's entry; any thread the graph runs on).
// ---------------------------------------------------------------------------
void note_closure_class(const void* node, const void* vt, Kind k, uint32_t cid, bool carried) {
    if (k == Kind::Waiter && !carried) {   // a scene's carry marks no waiter: its continuation would go to the agent as the talk's
        std::lock_guard<std::mutex> lk(g_markMx);
        mark_locked(node, cid);
    }
    if (k == Kind::SceneStarter) return;   // WO-203 I.5: marked and logged per closure after the decision (scene_note)
    if (!(g_logBits.load() & 1)) return;
    {
        std::lock_guard<std::mutex> lk(g_markMx);
        if (g_closureClassSeen.size() > 2048 || !g_closureClassSeen.insert(vt).second) return;
    }
    char cls[160] = "?", m[128] = "";
    rtti_name(node, cls, sizeof cls);
    if (k == Kind::Function) wo137::function_method(node, m, sizeof m);
    char b[320];
    _snprintf_s(b, sizeof b, _TRUNCATE, "%s%s%s", cls, m[0] ? " " : "", m);
    logf("WO200-GATE closure %08X meets class %s (%s)%s", cid, b, kind_name(k), k == Kind::None ? " -- unclassified, runs" : "");
    push_event(kEvClosureClass, cid, kind_name(k), b);
}

// WO-203 I.5: a scene handler after the gate's decision -- its closure mark (a scene started inside a closure carries it to the scene's
// out-ports), and its first meet in each closure, logged with what it would start (session C's "unclassified, runs" was logged once per
// process and never again).
void scene_note(const void* node, uint32_t cid, const HandlerRead& h, Verdict v) {
    const SceneMark sm = scene_mark(cid, h.scene, v);
    bool first = false;
    {
        std::lock_guard<std::mutex> lk(g_markMx);
        if (sm == SceneMark::Mark) mark_locked(node, cid);
        else if (sm == SceneMark::Forget) g_marks.erase(node);
        if (cid && (g_logBits.load() & 1)) {
            if (g_sceneMeetSeen.size() > 4096) g_sceneMeetSeen.clear();
            first = g_sceneMeetSeen.insert((static_cast<uint64_t>(cid) << 32) ^ (reinterpret_cast<uintptr_t>(node) >> 3)).second;
        }
    }
    if (!first) return;
    char path[480] = "?";
    ++t_inGate;
    wo137::path_of(node, path, sizeof path);
    --t_inGate;
    logf("WO200-GATE closure %08X meets class %s (SceneStarter) %s: scene %s%s%s%s%s, handler state %d -> %s%s", cid, kRttiHandler, path,
         scene_name(h.scene), h.cls[0] ? " " : "", h.cls, h.name[0] ? " " : "", h.name, h.state, v == Verdict::Run ? "runs" : verdict_name(v),
         sm == SceneMark::Mark ? " -- its out-ports continue this closure for the node gate" : "");
    push_event(kEvClosureClass, cid, kind_name(Kind::SceneStarter), kRttiHandler);
}

// ---------------------------------------------------------------------------
// WO-230 (mp_w230_scene_both): the scenes a host replay closure started, by their module -- what such a scene does to the player's body
// is the scene's own (decide()'s sceneEffect). A body step of that module that ran BEFORE its handler in the same closure was judged
// without knowing a scene follows: it is counted and said when the handler comes (the graph's own order; none seen in the field's step).
// ---------------------------------------------------------------------------
struct SceneModule { uint32_t cid; uint64_t until; std::string module; };
struct BodyEarly { uint32_t cid; uint64_t at; std::string path; };
std::vector<SceneModule> g_sceneModules;   // under g_markMx
std::vector<BodyEarly> g_bodyEarly;        // under g_markMx: body steps on the host's Henry a replay closure left out (talker-only)
std::atomic<uint32_t> c_w230Starts{0}, c_w230Twin{0}, c_w230BodyRun{0}, c_w230BodyKept{0}, c_w230BodyEarly{0};

bool scene_module_of(uint32_t cid, const char* nodePath) {
    std::lock_guard<std::mutex> lk(g_markMx);
    for (const SceneModule& sm : g_sceneModules)
        if (sm.cid == cid && in_scene_module(nodePath, sm.module.c_str())) return true;
    return false;
}

void w230_scene_start_note(const void* node, uint32_t cid, const HandlerRead& h, bool on) {
    char path[480] = "?";
    ++t_inGate;
    const bool pok = wo137::path_of(node, path, sizeof path);
    --t_inGate;
    if (!on) {
        const uint32_t n = c_w230Twin.fetch_add(1, std::memory_order_relaxed) + 1;
        if (n <= 20 || n % 50 == 0)
            logf("W230-SCENE host: %s in closure %08X is left out (mp_w230_scene_both off: the joiner's scene plays without the host's world) [n=%u]",
                 path, cid, n);
        return;
    }
    const uint32_t n = c_w230Starts.fetch_add(1, std::memory_order_relaxed) + 1;
    uint32_t early = 0;
    if (pok) {
        const size_t ml = module_len(path);
        const std::string module(path, ml);
        const uint64_t now = now_ms();
        std::lock_guard<std::mutex> lk(g_markMx);
        for (auto it = g_sceneModules.begin(); it != g_sceneModules.end();) it = now > it->until ? g_sceneModules.erase(it) : std::next(it);
        if (g_sceneModules.size() > 64) g_sceneModules.erase(g_sceneModules.begin());
        bool have = false;
        for (const SceneModule& sm : g_sceneModules) have |= sm.cid == cid && sm.module == module;
        if (!have && ml) g_sceneModules.push_back(SceneModule{cid, now + kClosureTtlMs, module});
        for (auto it = g_bodyEarly.begin(); it != g_bodyEarly.end();) {
            if (now - it->at > 5000) { it = g_bodyEarly.erase(it); continue; }
            if (it->cid == cid && in_scene_module(it->path.c_str(), module.c_str())) { ++early; it = g_bodyEarly.erase(it); continue; }
            ++it;
        }
    }
    if (early) c_w230BodyEarly.fetch_add(early, std::memory_order_relaxed);
    logf("W230-SCENE host: %s runs in closure %08X -- the partner's step starts this scene in the host's world (scene %s%s%s, handler state %d; "
         "its own handler, its own queue, this thread %lu)%s [n=%u]",
         path, cid, scene_name(h.scene), h.name[0] ? " " : "", h.name, h.state, GetCurrentThreadId(),
         early ? " -- NOTE: a step on the player's body in this module ran before the handler and was left out for the host's Henry" : "", n);
}

void w230_body_note(const void* /*node*/, uint32_t cid, const char* path, bool ran, bool carried) {
    if (ran) {
        const uint32_t n = c_w230BodyRun.fetch_add(1, std::memory_order_relaxed) + 1;
        if (n <= 40 || n % 50 == 0)
            logf("W230-SCENE host: %s runs for the host's Henry in closure %08X -- the scene's own step on the player's body (%s) [n=%u]", path, cid,
                 carried ? "from the scene's out-port" : "in the scene's module", n);
        return;
    }
    c_w230BodyKept.fetch_add(1, std::memory_order_relaxed);
    if (!path[0]) return;
    std::lock_guard<std::mutex> lk(g_markMx);
    if (g_bodyEarly.size() > 64) g_bodyEarly.erase(g_bodyEarly.begin());
    g_bodyEarly.push_back(BodyEarly{cid, now_ms(), path});
}

int w230_status(char* out, int n) {
    size_t mods = 0;
    { std::lock_guard<std::mutex> lk(g_markMx); mods = g_sceneModules.size(); }
    return std::snprintf(out, static_cast<size_t>(n), "scene_both=%d host_scene_starts=%u left_out_twin=%u body_steps_run=%u body_steps_talker_only=%u "
                         "body_steps_before_handler=%u scene_modules=%zu",
                         wo228::on(wo228::kBitW230SceneBoth) ? 1 : 0, c_w230Starts.load(), c_w230Twin.load(), c_w230BodyRun.load(), c_w230BodyKept.load(),
                         c_w230BodyEarly.load(), mods);
}
const bool kW230Reg = wo221::add_status("w230_scene", &w230_status);

// WO-221 D.1: the horse rule's pass-through (wo200_rules.h horse_pass). The node is not run; its OnExec is pulsed here, inside the
// engine's own Execute of that node, on its thread, by a plain call of the port's own trigger -- what the node itself would do next;
// no fault guard around it (the pulse runs the quest graph downstream).
// the quest module instances that sell a joiner's recorded horse (the host's agent says which: op 199)
std::mutex g_horseModMu;
std::vector<std::string> g_horseMods;
std::atomic<uint32_t> c_horseOwnBuy{0};
bool horse_module_blocked(const char* path) {
    std::lock_guard<std::mutex> l(g_horseModMu);
    for (const auto& m : g_horseMods)
        if (!m.empty() && std::strncmp(path, m.c_str(), m.size()) == 0 && path[m.size()] == '.') return true;
    return false;
}
uint8_t op_horse_mods(uint8_t, const uint8_t* b, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    if (len < 2) return wo163::kRBadRequest;
    std::vector<std::string> v;
    size_t o = 2;
    for (int i = 0; i < b[1]; ++i) {
        if (o + 2 > len) return wo163::kRBadRequest;
        const size_t n = b[o] | (static_cast<size_t>(b[o + 1]) << 8);
        o += 2;
        if (n == 0 || n > 400 || o + n > len) return wo163::kRBadRequest;
        v.emplace_back(reinterpret_cast<const char*>(b + o), n);
        o += n;
    }
    { std::lock_guard<std::mutex> l(g_horseModMu); g_horseMods.swap(v); }
    if (cap >= 1) { out[0] = b[1]; *outLen = 1; }
    return wo163::kROk;
}
const bool kHorseModReg = wo203::reg_op(199, &op_horse_mods);
thread_local bool t_horsePass = false;
thread_local char t_horseParent[128] = "";
std::atomic<uint32_t> c_horseReplace{0}, c_horseKill{0}, c_horseNoPort{0};
void horse_pass_through(void* node, uint32_t cid, HorsePass hp, const char* parent, uint8_t role, bool hostOwnBuy = false) {
    char path[480] = "?";
    ++t_inGate;
    wo137::path_of(node, path, sizeof path);
    --t_inGate;
    (hp == HorsePass::Replace ? c_horseReplace : c_horseKill).fetch_add(1, std::memory_order_relaxed);
    logf("WO221-HORSE %s: %s not run (%s) -- %s; its OnExec pulsed", role == kRoleHost ? "host" : "joiner", path,
         hp == HorsePass::Replace ? "ReplacePlayerHorse" : "Kill",
         hp == HorsePass::Replace ? (hostOwnBuy ? "the host bought a horse the record names a joiner's: it stays the joiner's, this game's own horse stays as it is"
                                     : role == kRoleHost ? "a joiner's purchase or gift: this game's own player's horse stays as it is"
                                                       : "the host's own purchase or gift, mirrored here: this player's horse stays as it is")
                                  : "the old horse's disposal that follows it");
    push_event(kEvHorsePass, cid, hp == HorsePass::Replace ? (hostOwnBuy ? "hostbuy" : "replace") : "kill", path);
    void* port = wo137::find_port_ref(node, "OnExec");
    const void* pvt = nullptr;
    if (!port || !rd(port, 0, &pvt) || !is_trigger_port_vft(pvt)) {
        if (port) wo137::release_ref(port);
        c_horseNoPort.fetch_add(1, std::memory_order_relaxed);
        logf("WO221-HORSE %s has no OnExec trigger port: the chain behind it stops here", path);
        return;
    }
    const bool was = t_horsePass;
    char prev[sizeof t_horseParent];
    std::memcpy(prev, t_horseParent, sizeof prev);
    if (hp == HorsePass::Replace) { t_horsePass = true; strncpy_s(t_horseParent, parent ? parent : "", _TRUNCATE); }
    g_origOut(port);
    if (hp == HorsePass::Replace) { t_horsePass = was; std::memcpy(t_horseParent, prev, sizeof prev); }
    wo137::release_ref(port);
}

int horse_status(char* out, int n) {
    size_t mods = 0;
    { std::lock_guard<std::mutex> l(g_horseModMu); mods = g_horseMods.size(); }
    return std::snprintf(out, static_cast<size_t>(n), "replace_passed=%u kill_passed=%u no_port=%u joiner_horse_modules=%zu host_bought_a_joiners=%u",
                         c_horseReplace.load(), c_horseKill.load(), c_horseNoPort.load(), mods, c_horseOwnBuy.load());
}
const bool kHorseReg = wo221::add_status("horse_gate", &horse_status);

// ---------------------------------------------------------------------------
// WO-231 Phase 1 (mp_w231_story_talk): whoever starts a story conversation leads it, and the other is beside him before its first line.
//
// The 0.66.6 field: the joiner's talk started a travel; his copy of it ended 4.8 s (Nebakov) and 8.4 s (Trosky) before the host's, and
// the forced dialogue its chain starts next ran at once on his game -- while the host was still in the travel's black, 106 m away, or
// never brought. Now the talker's own game keeps such a start back while the agent says the partner is not beside him (in a travel,
// a fader, a load, or more than 5 m away; the agent brings him meanwhile) and starts it itself, on the engine's main thread, through the
// node's own input port (the call the graph makes: CanTrigger, then C_Node::Execute) when he is. The conversation is still the
// talker's, on the talker's game (the host's world never takes a joiner's conversation: decide() is unchanged).
//
// Only a forced or fader dialogue node (Kind::DialogueStarter) of a story module ("open_world" -- crime, punishment, minigames, barks --
// is a body's own and never waits), pulsed through an input trigger port, on the talker's own game (the host outside a replay closure,
// the joiner outside a mirror of the host's conversation). At most kW231Max at once; kW231CapMs after its arrival a start runs whatever
// the agent says (and says so). The held node is kept alive by its own port's reference (C_Port::GetNode) until it has run.
// Threads: the hold is the calling thread's (the gate); the start is the main thread's (tick, every frame), with no guard of its own;
// the frame's task guard is around it, as around WO-200's replay of a partner's step (an engine lock may be taken inside it).
// ---------------------------------------------------------------------------
std::atomic<uint8_t> g_w231Ready{1};     // the agent's word: 1 = the partner is beside this player and in the world, or there is no partner
std::atomic<uint8_t> g_w231Release{0};   // one shot: run every waiting start now (the agent's give-up)
std::atomic<uint32_t> g_w231Count{0};    // waiting starts (a cheap read for the frame tick)
thread_local bool t_w231Pass = false;    // the main thread's own start of a waiting node: the gate lets it through
struct StoryWait { void* port; void* owner; uint64_t at; uint32_t closure; uint32_t carry; bool mirror; bool mirrorLed; bool hosted; char path[240]; char pn[48]; };
std::mutex g_w231Mx;
std::vector<StoryWait> g_w231Waits;
std::atomic<uint32_t> c_w231Waited{0}, c_w231Ready{0}, c_w231Released{0}, c_w231Capped{0}, c_w231NoPort{0}, c_w231Full{0}, c_w231NotStory{0};
std::atomic<uint64_t> c_w231MaxMs{0};
constexpr uint64_t kW231CapMs = 45000;
constexpr size_t kW231Max = 8;
// WO-233 (mp_w233_story_host): the joiner's copy of a story conversation his own step started is held as "hosted": the host's world plays
// it (decide's storyLed arm). The agent drops the copy when the host's world has started the conversation, or runs it here when the host's
// world did not take it (today's behaviour, started exactly as WO-231's hold starts a node: never started-then-released). Its own last
// bound is longer than the host's own hold for the leader (kW231CapMs): the host's world may keep its start back until he is beside.
constexpr uint64_t kW233CapMs = 60000;
struct W233Word { uint8_t mode; std::string path; };   // 0 = drop, 1 = run; empty path = every hosted copy
std::vector<W233Word> g_w233Words;   // under g_w231Mx
std::atomic<uint32_t> c_w233Held{0}, c_w233Dropped{0}, c_w233Run{0}, c_w233Capped{0}, c_w233Off{0}, c_w233Led{0}, c_w233LedHeld{0}, c_w233Words{0};
// item 5: the led conversation's path in the host's world (its out-ports' captures carry kLedClosureBit), for this long after its start
std::string g_w233LedPath;   // under g_w231Mx
uint64_t g_w233LedAt = 0;
uint64_t g_w233LineEndAt = 0;   // under g_w231Mx: when the agent said the led conversation ended (its later lines are the host's own)
constexpr uint64_t kW233LedKeepMs = 30ull * 60 * 1000;
bool w233_led_owner(const char* path) {
    if (!path || !*path || !wo228::on(wo228::kBitW233StoryHost)) return false;
    std::lock_guard<std::mutex> lk(g_w231Mx);
    return g_w233LedAt != 0 && now_ms() - g_w233LedAt <= kW233LedKeepMs && g_w233LedPath == path;
}

bool w231_stop_port(const char* pn) {
    return std::strstr(pn, "Stop") || std::strstr(pn, "Abort") || std::strstr(pn, "Cancel") || std::strstr(pn, "Interrupt") ||
           std::strstr(pn, "stop") || std::strstr(pn, "abort") || std::strstr(pn, "cancel") || std::strstr(pn, "End");
}

// The gate's half (any thread): true = this Execute is kept back and will be run by w231_tick.
bool w231_hold(void* node, void* ctx, bool hosted = false) {
    const void* port = nullptr;
    if (!ctx || !rd(ctx, 8, &port) || !port || !plausible_ptr(port)) { c_w231NoPort.fetch_add(1, std::memory_order_relaxed); return false; }
    char cls[96] = "";
    if (!rtti_name(port, cls, sizeof cls) || (!std::strstr(cls, "InputTriggerPort") && !std::strstr(cls, "AutoTriggerPort"))) {
        c_w231NoPort.fetch_add(1, std::memory_order_relaxed);
        return false;
    }
    char pn[48] = "", path[480] = "?";
    ++t_inGate;
    port_name(port, pn, sizeof pn);
    wo137::path_of(node, path, sizeof path);
    --t_inGate;
    if (w231_stop_port(pn)) return false;
    if (std::strstr(path, "open_world") || std::strstr(path, "Open_world")) { c_w231NotStory.fetch_add(1, std::memory_order_relaxed); return false; }
    void* owner = port_owner(port);   // its own reference, released after the start
    if (!owner) { c_w231NoPort.fetch_add(1, std::memory_order_relaxed); return false; }
    if (owner != node) { call_release(owner); c_w231NoPort.fetch_add(1, std::memory_order_relaxed); return false; }
    bool full = false;
    {
        std::lock_guard<std::mutex> lk(g_w231Mx);
        full = g_w231Waits.size() >= kW231Max;
        if (!full) {
        StoryWait w{};
        w.port = const_cast<void*>(port); w.owner = owner; w.at = now_ms();
        // (p1b-tj3: the start runs later on the main thread -- without the closure it came in, the joiner's own chain read as a story
        // bark and was refused there: the talk after the Trosky travel ran in neither game)
        w.closure = t_closure; w.carry = t_sceneCarry; w.mirror = t_mirrorTalker; w.mirrorLed = t_mirrorLed; w.hosted = hosted;
        strncpy_s(w.path, path, _TRUNCATE);
        strncpy_s(w.pn, pn, _TRUNCATE);
        g_w231Waits.push_back(w);
        g_w231Count.store(static_cast<uint32_t>(g_w231Waits.size()));
        }
    }
    if (full) { c_w231Full.fetch_add(1, std::memory_order_relaxed); call_release(owner); return false; }   // (the engine's release outside our lock)
    if (hosted) {
        const uint32_t cid = gate_closure(t_closure, t_sceneCarry);
        const uint32_t n = c_w233Held.fetch_add(1, std::memory_order_relaxed) + 1;
        logf("W233-HOLD %s :: %s -- this joiner's copy of the story conversation his step started is held: the host's world plays it "
             "(closure %08X, thread %lu) [n=%u]", path, pn, cid, GetCurrentThreadId(), n);
        push_event(kEvW233Hold, cid, pn, path);
        return true;
    }
    const uint32_t n = c_w231Waited.fetch_add(1, std::memory_order_relaxed) + 1;
    logf("W231-TALK %s :: %s -- this player's story conversation waits for the partner beside him (thread %lu) [n=%u]", path, pn, GetCurrentThreadId(), n);
    push_event(kEvStoryWait, 0, pn, path);
    return true;
}

// The main thread's half (every frame).
void w231_tick() {
    if (g_w231Count.load(std::memory_order_relaxed) == 0) return;
    const uint64_t t = now_ms();
    const bool off = !wo228::on(wo228::kBitW231StoryTalk);
    const bool ready = g_w231Ready.load() != 0;
    const bool rel = g_w231Release.exchange(0) != 0;
    const bool hostOff = !wo228::on(wo228::kBitW233StoryHost);
    std::vector<StoryWait> run, dropped;
    std::vector<const char*> whyHosted;
    {
        std::lock_guard<std::mutex> lk(g_w231Mx);
        std::vector<W233Word> words;
        words.swap(g_w233Words);
        for (auto it = g_w231Waits.begin(); it != g_w231Waits.end();) {
            if (it->hosted) {   // WO-233: only the agent's word, the switch or its own bound end a hosted hold
                int word = -1;
                for (const W233Word& wd : words) if (wd.path.empty() || wd.path == it->path) word = wd.mode;
                const char* why = hostOff ? "mp_w233_story_host was switched off" : word == 1 ? "the host's world did not take it" :
                                  t - it->at >= kW233CapMs ? "its bound ran out" : nullptr;
                if (word == 0 && !hostOff) { dropped.push_back(*it); it = g_w231Waits.erase(it); continue; }
                if (why) { run.push_back(*it); whyHosted.push_back(why); it = g_w231Waits.erase(it); continue; }
                ++it;
                continue;
            }
            if (off || ready || rel || t - it->at >= kW231CapMs) { run.push_back(*it); whyHosted.push_back(nullptr); it = g_w231Waits.erase(it); }
            else ++it;
        }
        g_w231Count.store(static_cast<uint32_t>(g_w231Waits.size()));
    }
    for (const StoryWait& w : dropped) {   // the host's world plays it: this game's copy never starts
        c_w233Dropped.fetch_add(1, std::memory_order_relaxed);
        logf("W233-DROP %s :: %s -- the host's world plays this conversation: this game's copy is not started (%llu ms held)", w.path, w.pn,
             static_cast<unsigned long long>(t - w.at));
        push_event(kEvW233Done, gate_closure(w.closure, w.carry), "drop", w.path);
        call_release(w.owner);
    }
    for (size_t i = 0; i < run.size(); ++i) {
        const StoryWait& w = run[i];
        const uint64_t kept = t - w.at;
        const char* why = nullptr;
        if (w.hosted) {
            why = whyHosted[i];
            (hostOff ? c_w233Off : std::strstr(why, "bound") ? c_w233Capped : c_w233Run).fetch_add(1, std::memory_order_relaxed);
            logf("W233-RUN %s :: %s -- this game's own copy starts: %s (%llu ms held)", w.path, w.pn, why, static_cast<unsigned long long>(kept));
            char a[64];
            _snprintf_s(a, sizeof a, _TRUNCATE, "run %s", hostOff ? "off" : std::strstr(why, "bound") ? "bound" : "word");
            push_event(kEvW233Done, gate_closure(w.closure, w.carry), a, w.path);
        } else {
        uint64_t mx = c_w231MaxMs.load();
        while (kept > mx && !c_w231MaxMs.compare_exchange_weak(mx, kept)) {}
        why = off ? "mp_w231_story_talk was switched off" : ready ? "the partner is beside this player" :
                          rel ? "the agent gave up bringing the partner" : "the cap ran out";
        (ready && !off ? c_w231Ready : rel ? c_w231Released : c_w231Capped).fetch_add(1, std::memory_order_relaxed);
        }
        const void* pvt = nullptr; void* fn = nullptr;
        if (rd(w.port, 0, &pvt) && pvt && rd(pvt, kSlotPortTrigger * 8, &fn) && fn) {
            logf("W231-TALK %s :: %s starts now: %s (%llu ms kept back)", w.path, w.pn, why, static_cast<unsigned long long>(kept));
            const uint32_t pc = t_closure, ps = t_sceneCarry;
            const bool pm = t_mirrorTalker, pml = t_mirrorLed;
            t_closure = w.closure; t_sceneCarry = w.carry; t_mirrorTalker = w.mirror; t_mirrorLed = w.mirrorLed;   // the context it came in
            t_w231Pass = true;
            reinterpret_cast<TriggerFn>(fn)(w.port);   // the input port's own Trigger: CanTrigger, then C_Node::Execute -- no guard of its own (inside the frame task's guard, as WO-200's replay)
            t_w231Pass = false;
            t_closure = pc; t_sceneCarry = ps; t_mirrorTalker = pm; t_mirrorLed = pml;
        } else {
            logf("W231-TALK %s :: %s NOT started: its port's Trigger could not be read (%llu ms kept back)", w.path, w.pn, static_cast<unsigned long long>(kept));
        }
        call_release(w.owner);
    }
}

bool gate_body(void* node, void* ctx);
// WO-233 (a measure, for 5.C): the gate's own time on the thread that runs the graph. Bench p2-rr1 (build p2e): the joiner's game stood
// 3.8 s when the host's report ended and Necessary Evil started (02:58:18.6-22.4), 192 gate lines in it -- is that this gate or the
// engine's own start? One line a second while the gate took more than 100 ms of it, and every single call of 20 ms or more (capped).
thread_local uint64_t g_gwStart = 0, g_gwUs = 0, g_gwMaxUs = 0;   // the window, per thread (a graph may run on another one)
thread_local uint32_t g_gwCalls = 0, g_gwLogged = 0;
std::atomic<uint32_t> c_gateCostLines{0}, c_gateSlowCalls{0};
bool gate(void* node, void* ctx) {
    if (!g_gateOn.load(std::memory_order_relaxed) || t_inGate) return false;
    static const double g_qpcUs = [] { LARGE_INTEGER f; QueryPerformanceFrequency(&f); return 1e6 / static_cast<double>(f.QuadPart); }();
    LARGE_INTEGER a, b;
    QueryPerformanceCounter(&a);
    const bool r = gate_body(node, ctx);
    QueryPerformanceCounter(&b);
    const uint64_t us = static_cast<uint64_t>(static_cast<double>(b.QuadPart - a.QuadPart) * g_qpcUs);
    const uint64_t now = now_ms();
    if (now - g_gwStart >= 1000) {
        if (g_gwUs >= 100000 && c_gateCostLines.load() < 200) {
            c_gateCostLines.fetch_add(1);
            logf("WO233-GATE-COST window_ms=%llu gate_ms=%.1f calls=%u max_ms=%.1f lines=%u (the gate's own time on this thread)",
                 static_cast<unsigned long long>(now - g_gwStart), g_gwUs / 1000.0, g_gwCalls, g_gwMaxUs / 1000.0, g_gwLogged);
        }
        g_gwStart = now; g_gwUs = 0; g_gwMaxUs = 0; g_gwCalls = 0; g_gwLogged = 0;
    }
    g_gwUs += us; ++g_gwCalls;
    if (us > g_gwMaxUs) g_gwMaxUs = us;
    if (us >= 20000 && c_gateSlowCalls.fetch_add(1) < 40) {
        char path[480] = "?";
        ++t_inGate;
        wo137::path_of(node, path, sizeof path);
        --t_inGate;
        logf("WO233-GATE-SLOW %.1f ms in one gate call (%s) %s", us / 1000.0, r ? "kept" : "ran", path);
    }
    return r;
}
bool gate_body(void* node, void* ctx) {
    c_gateCalls.fetch_add(1, std::memory_order_relaxed);
    const void* vt = nullptr;
    if (!rd(node, 0, &vt) || !vt) return false;
    const uint32_t cid = gate_closure(t_closure, t_sceneCarry);   // WO-203 I.5: a scene's out-port carries the closure that started it
    const bool carried = t_closure == 0 && cid != 0;
    const Kind k = classify(vt);
    if (cid) note_closure_class(node, vt, k, cid, carried);
    if (k == Kind::None) return false;
    c_gateClassified.fetch_add(1, std::memory_order_relaxed);
    const uint8_t role = g_role.load();
    // WO-230: the joiner's copy of a scene its quest plays itself waits for the host's -- the quest's Play request is kept back (wo194)
    if (k == Kind::SceneStarter && role == kRoleJoiner && wo194::graph_play_held(node)) return true;
    const uint8_t gb = g_gateBits.load();
    Cfg c;
    c.joined = g_joined.load();
    c.puppets = (gb & 1) != 0;
    c.hostClosure = (gb & 2) != 0;
    c.route = (gb & 4) != 0;
    c.storyBarks = (gb & 8) != 0;   // WO-201 B7
    const bool inClosure = in_replay_closure(cid);
    const bool mirror = t_mirrorTalker;
    Method m = Method::Other;
    char mname[128] = "";
    if (k == Kind::Function) {
        if (!wo137::function_method(node, mname, sizeof mname)) return false;
        m = method_kind(mname);
        if (m == Method::Other) return false;
        if (m == Method::PlayerHorse || m == Method::KillSoul) {   // WO-221 D.1: gated by the horse rule only
            if (m == Method::KillSoul && !t_horsePass) return false;
            char pn[128] = "";
            ++t_inGate;
            const bool pok = parent_name(node, pn, sizeof pn);
            --t_inGate;
            HorsePass hp = horse_pass(role, k, m, inClosure, mirror, c.joined, t_horsePass, pok && std::strcmp(pn, t_horseParent) == 0,
                                      wo221::on(wo221::kBitOwnHorse));
            // the host's own purchase of a horse the record names a joiner's (the groom offers any horse in his yard that is not the
            // buyer's own): passed through like a joiner's
            bool hostOwnBuy = false;
            if (hp == HorsePass::No && m == Method::PlayerHorse && role == kRoleHost && !inClosure && !mirror && wo221::on(wo221::kBitOwnHorse)) {
                char tp[480] = "";
                ++t_inGate;
                wo137::path_of(node, tp, sizeof tp);
                --t_inGate;
                if (horse_module_blocked(tp)) { hp = HorsePass::Replace; hostOwnBuy = true; c_horseOwnBuy.fetch_add(1, std::memory_order_relaxed); }
            }
            if (hp == HorsePass::No) return false;
            horse_pass_through(node, cid, hp, pok ? pn : "", role, hostOwnBuy);
            return true;
        }
    }
    Target t = Target::Unknown;
    if (needs_target(role, k, m, inClosure, mirror, c)) t = read_target(node);
    bool urge = false, money = false;
    const bool ledOut = role == kRoleHost && closure_is_led(cid);   // WO-233 item 5: inside the led conversation's out-port
    if ((role == kRoleHost && inClosure && k == Kind::Behaviour) || (k == Kind::Function && m == Method::Items && (inClosure || mirror || ledOut))) {
        char pn[128];
        ++t_inGate;
        const bool ok = parent_name(node, pn, sizeof pn);
        --t_inGate;
        if (ok) { urge = is_urge_parent(pn); money = is_money_parent(pn); }
    }
    // WO-203 I.5: a scene handler -- may its Execute start a scene, and (the host inside a replay closure) is that scene the player's?
    HandlerRead hr;
    if (k == Kind::SceneStarter) read_handler(node, role == kRoleHost && inClosure && c.hostClosure, &hr);
    // WO-228 (mp_w228_talk_open): a conversation's wrapper -- its Execute opens the conversation on its NPC, it starts none
    const bool wrapper = k == Kind::Dialogue && class_row(vt) == kRowWrapper;
    c.talkOpen = wo228::on(wo228::kBitTalkOpen);
    c.keepHenry = wo228::on(wo228::kBitKeepHenry);
    c.sceneBoth = wo228::on(wo228::kBitW230SceneBoth);
    // WO-230: a step on the player's body that is a scene's own -- from a scene's out-port (the carried closure), or in the module of a
    // scene this closure started -- reaches the host's Henry too (he is in that scene). Only read when the verdict hangs on it.
    bool sceneEffect = false;
    char bodyPath[480] = "";
    const bool bodyOfPlayer = role == kRoleHost && inClosure && c.route && t == Target::Player &&
                              (k == Kind::BodyEffect || k == Kind::Interrupt ||
                               (k == Kind::Function && (m == Method::AddBuff || m == Method::SetState || m == Method::Damage)));
    if (bodyOfPlayer && c.sceneBoth) {
        ++t_inGate;
        const bool pok = wo137::path_of(node, bodyPath, sizeof bodyPath);
        --t_inGate;
        sceneEffect = carried || (pok && scene_module_of(cid, bodyPath));
    }
    // WO-233 (mp_w233_story_host): the host inside a joiner's replayed step -- a forced or fader dialogue of a story module is the host's
    // world's to play ("open_world" -- crime, punishment, minigames, barks -- stays as it was)
    c.storyHost = wo228::on(wo228::kBitW233StoryHost);
    bool storyLed = false;
    char ledPath[480] = "";
    if (k == Kind::DialogueStarter && c.storyHost && role == kRoleHost && inClosure && c.hostClosure) {
        ++t_inGate;
        const bool pok = wo137::path_of(node, ledPath, sizeof ledPath);
        --t_inGate;
        storyLed = pok && !std::strstr(ledPath, "open_world") && !std::strstr(ledPath, "Open_world");
    }
    Verdict v = decide(role, k, m, t, inClosure, mirror, urge, money, c, hr.scene, wrapper, sceneEffect, storyLed, ledOut, t_mirrorLed);
    // WO-233 item 5: the leader's rewards -- refused for the host's Henry in the led conversation, given to the leader in his game
    const bool rewardKind = k == Kind::RewardPlayer || (k == Kind::Function && (m == Method::PlayerReward || (m == Method::Items && money)));
    if (rewardKind && ledOut && v == Verdict::TalkerOnlyHost && wo228::on(wo228::kBitW233StoryReward)) {
        char rp[480] = "";
        char cls[160] = "";
        ++t_inGate;
        const bool pok = wo137::path_of(node, rp, sizeof rp);
        rtti_name(node, cls, sizeof cls);
        --t_inGate;
        if (std::strstr(cls, "PlayerOutfitOverride")) {   // the look of the body in the scene: the host's Henry is the one in it
            v = Verdict::Run;
            c_w233RewBodyHost.fetch_add(1, std::memory_order_relaxed);
        } else if (pok && std::strstr(cls, "AddReward")) {
            const bool codex = codex_reward_name(rp);   // the order: quest items and codex go to both (wo200_rules.h)
            if (codex) { v = Verdict::Run; c_w233RewCodexBoth.fetch_add(1, std::memory_order_relaxed); }
            std::lock_guard<std::mutex> lk(g_w233RewMx);
            if (g_w233RewOut.size() < 64) { g_w233RewOut.emplace_back(rp); c_w233RewQueued.fetch_add(1, std::memory_order_relaxed); }
            logf("W233-REWARD host: %s in closure %08X goes to the leader's game%s", rp, cid, codex ? " and stays here too (a codex entry)" : "");
        }
    }
    if (rewardKind && ((ledOut && v == Verdict::TalkerOnlyHost) || (mirror && t_mirrorLed && v == Verdict::Run))) {
        const uint32_t n = (ledOut ? c_w233LedRefused : c_w233LedGiven).fetch_add(1, std::memory_order_relaxed) + 1;
        if (n <= 40 || n % 50 == 0) {
            char rp[480] = "?";
            ++t_inGate;
            wo137::path_of(node, rp, sizeof rp);
            --t_inGate;
            logf(ledOut ? "W233-REWARD host: %s in closure %08X is the leader's -- not given to the host's Henry [n=%u]"
                        : "W233-REWARD joiner: %s (closure %08X) is this leader's -- given here [n=%u]", rp, cid, n);
        }
    }
    if (bodyOfPlayer && c.sceneBoth) w230_body_note(node, cid, bodyPath, v == Verdict::Run, carried);
    if (k == Kind::SceneStarter && role == kRoleHost && inClosure && c.hostClosure && hr.scene != Scene::NoStart)
        w230_scene_start_note(node, cid, hr, c.sceneBoth);
    if (wrapper && role == kRoleHost && inClosure && c.hostClosure && c.talkOpen && v == Verdict::Run) {
        const uint32_t n = c_wrapperOpened.fetch_add(1, std::memory_order_relaxed) + 1;
        if (n <= 40 || n % 50 == 0) {
            char wp[480] = "?";
            ++t_inGate;
            wo137::path_of(node, wp, sizeof wp);
            --t_inGate;
            logf("W228-TALK host: %s runs in closure %08X -- a conversation's wrapper opens here, it starts none [n=%u]", wp, cid, n);
        }
    }
    // WO-201 B7: the joiner's own quest logic starts no story bark (his own conversation's chain and interactions stay his; WO-203 I.5: a
    // chain carried across a scene his conversation started is his own too)
    if (v == Verdict::Run && role == kRoleJoiner && c.joined && c.storyBarks && story_starter(k, m)) {
        char pn[128] = "";
        ++t_inGate;
        const bool ok = parent_name(node, pn, sizeof pn);
        --t_inGate;
        if (joiner_story_bark(role, k, m, ok && is_urge_parent(pn), own_chain(cid), ok && is_interaction_parent(pn), c)) {
            // WO-204: a tutorial is the player's own (session D: the joiner's "encumbered", "broken armour", "several opponents" pop-ups
            // were refused as story)
            char tp[480] = "";
            ++t_inGate;
            wo137::path_of(node, tp, sizeof tp);
            --t_inGate;
            if (!wo204rules::is_tutorial_path(k == Kind::View, tp)) v = Verdict::JoinerStoryBark;
        }
    }
    // (a scene handler's own state already says whether this Execute starts anything: a busy one ran above, an idle one starts a scene
    // whatever its effect byte says)
    if (v != Verdict::Run && k != Kind::SceneStarter) {
        const int row = class_row(vt);
        if (row >= 0 && g_isEffect[row] && g_offEffectActive) {
            uint8_t active = 0;
            if (rd(node, g_offEffectActive, &active) && active) v = Verdict::Run;   // a switch-off (or a re-read): the gate only keeps things from starting
        }
    }
    if (k == Kind::SceneStarter) scene_note(node, cid, hr, v);
    // WO-233: the joiner's own copy of a story conversation his step started is held -- the host's world plays it (w231_tick drops it or,
    // when the host's world did not take it, runs it here). Only in his own step's chain (a local closure, or one its scene carried).
    if (v == Verdict::Run && k == Kind::DialogueStarter && !t_w231Pass && c.storyHost && role == kRoleJoiner && c.joined && !mirror && cid != 0 &&
        !inClosure && w231_hold(node, ctx, true))
        return true;
    // WO-233: the host's world starts it -- noted for the agent (the joiner leads this talk), and it waits for the leader beside the host
    // as the host's own story talk does (WO-231's hold)
    if (v == Verdict::Run && storyLed && !t_w231Pass) {
        const uint32_t n = c_w233Led.fetch_add(1, std::memory_order_relaxed) + 1;
        const bool hold = g_w231Ready.load() == 0 && wo228::on(wo228::kBitW231StoryTalk);
        logf("W233-LED host: %s runs in closure %08X -- the joiner's step started this story conversation: the host's world plays it, the "
             "joiner leads it%s [n=%u]", ledPath, cid, hold ? " (it waits for him beside the host)" : "", n);
        push_event(kEvW233Led, cid, hold ? "held" : "started", ledPath);
        { std::lock_guard<std::mutex> lk(g_w231Mx); g_w233LedPath = ledPath; g_w233LedAt = now_ms(); }
        if (hold && w231_hold(node, ctx)) { c_w233LedHeld.fetch_add(1, std::memory_order_relaxed); return true; }
    }
    // WO-231 Phase 1: the talker's own story conversation waits for the partner beside him (w231_hold above)
    if (v == Verdict::Run && k == Kind::DialogueStarter && !t_w231Pass && g_w231Ready.load() == 0 && wo228::on(wo228::kBitW231StoryTalk) &&
        (role == kRoleHost ? !inClosure : (c.joined && !mirror)) && w231_hold(node, ctx))
        return true;
    if (v == Verdict::Run) return false;
    c_verdict[static_cast<int>(v)].fetch_add(1, std::memory_order_relaxed);
    char path[480] = "?";
    ++t_inGate;
    wo137::path_of(node, path, sizeof path);
    --t_inGate;
    char a[200];
    _snprintf_s(a, sizeof a, _TRUNCATE, "%s %s %s target=%s", verdict_name(v), kind_name(k), mname[0] ? last_segment(mname) : "-",
                t == Target::Player ? "player" : t == Target::Other ? "other" : "unknown");
    bool first = false;
    {
        std::lock_guard<std::mutex> lk(g_markMx);
        if (always_logged(v, k)) {
            // WO-203 I.5: a conversation or a scene kept from starting is always logged, at most once per node per 10 s (the cap below hid
            // session C's five joiner refusals: it was full 6 minutes before them)
            const uint64_t now = now_ms();
            if (g_storyLogLast.size() > 2048)
                for (auto it = g_storyLogLast.begin(); it != g_storyLogLast.end();)
                    it = now - it->second >= kStoryLogEveryMs ? g_storyLogLast.erase(it) : std::next(it);
            if (g_storyLogLast.size() > 4096) g_storyLogLast.clear();
            auto it = g_storyLogLast.find(path);
            if (log_due(it == g_storyLogLast.end() ? 0 : it->second, now, kStoryLogEveryMs)) { g_storyLogLast[path] = now; first = true; }
        } else if (g_refusedSeen.size() < 4096) {
            first = g_refusedSeen.insert(std::string(verdict_name(v)) + "|" + path).second;
        }
    }
    if (first) {
        ++g_gwLogged;
        logf("WO200-GATE %s: %s not run (%s)%s", role == kRoleHost ? "host" : "joiner", path, a,
             carried ? " in a closure its scene carried" : cid ? " in a closure" : mirror ? " in a mirror of the host's conversation" : "");
        push_event(kEvRefused, cid, a, path);
    }
    return true;
}

// ---------------------------------------------------------------------------
// The replay (host, main thread).
// ---------------------------------------------------------------------------
struct ReplayCtx { uint32_t closure; const char* port; uint8_t result; uint8_t runtime; };
bool replay_on(void* node, void* p) {
    auto* r = static_cast<ReplayCtx*>(p);
    const Kind k = classify_node(node);
    bool waiter = false;
    if (k == Kind::Waiter) {   // a continuation: only the waiter this replay enqueued here (the joiner's scene ended)
        uint32_t mid = 0;
        if (!marked_closure(node, &mid) || mid != r->closure) { r->result = 2; return true; }
        waiter = true;
    } else if (k != Kind::Dialogue && k != Kind::DialogueStarter) { r->result = 2; return true; }
    int rts[16]{};
    const int n = wo137::runtime_chain(node, rts, 16);
    r->runtime = static_cast<uint8_t>(n > 0 ? rts[0] & 0xFF : 0xFF);
    for (int i = 0; i < n; ++i)
        if (rts[i] != 0) { r->result = 4; r->runtime = static_cast<uint8_t>(rts[i] & 0xFF); return true; }
    if (n <= 0) { r->result = 4; return true; }
    void* port = wo137::find_port_ref(node, r->port);
    if (!port) { r->result = 3; return true; }
    const void* pvt = nullptr;
    if (!rd(port, 0, &pvt) || !is_trigger_port_vft(pvt)) { wo137::release_ref(port); r->result = 3; return true; }
    const uint32_t prev = t_closure;
    t_closure = r->closure;
    KCDMP_FAULT_CALL(site, "wo200::replay");
    const bool ok = fault::guarded(site, [&] { g_origOut(port); });
    t_closure = prev;
    wo137::release_ref(port);
    if (ok && waiter) { std::lock_guard<std::mutex> lk(g_markMx); g_waiterDropOnce.insert(node); }
    r->result = ok ? 1 : 5;
    return true;
}

void put_u32(uint8_t* p, uint32_t v) { std::memcpy(p, &v, 4); }
uint16_t get_u16(const uint8_t* p) { uint16_t v; std::memcpy(&v, p, 2); return v; }

// ReadNode: a clock's state byte or a State's int.
struct ReadCtx { uint8_t kind; uint8_t runtime; int32_t value; char cls[96]; };
bool read_on(void* node, void* p) {
    auto* r = static_cast<ReadCtx*>(p);
    rtti_name(node, r->cls, sizeof r->cls);
    const Kind k = classify_node(node);
    r->kind = static_cast<uint8_t>(k);
    int rts[2]{};
    r->runtime = static_cast<uint8_t>(wo137::runtime_chain(node, rts, 1) > 0 ? rts[0] & 0xFF : 0xFF);
    if (k == Kind::Clock) {
        uint8_t b = 0xFF;
        if (rd(node, kOffClockState, &b)) r->value = b;
    } else {
        int v = 0;
        if (wo137::state_int(node, &v)) r->value = v;
    }
    return true;
}

// WO-206 C: the digest's read -- read_on without the class name (it runs ~10,000 times a sweep). Kind and value only.
struct ValueCtx { uint8_t kind = 0; int32_t value = -1; };
bool value_on(void* node, void* p) {
    auto* r = static_cast<ValueCtx*>(p);
    const Kind k = classify_node(node);
    r->kind = static_cast<uint8_t>(k);
    if (k == Kind::Clock) {
        uint8_t b = 0xFF;
        if (rd(node, kOffClockState, &b)) r->value = b;
    } else {
        int v = 0;
        if (wo137::state_int(node, &v)) r->value = v;
    }
    return true;
}

// Research (V.1 probe O4, the harness only): a clock's state byte written directly (no port, no pulse) -- the receive-only joiner's way of
// taking the host's clock values. Clock nodes only; the byte the setter itself reads (kOffClockState).
struct ClockWriteCtx { uint8_t value; bool clock = false, ok = false; int before = -1; };
bool clock_write_on(void* node, void* p) {
    auto* c = static_cast<ClockWriteCtx*>(p);
    if (classify_node(node) != Kind::Clock) return true;
    c->clock = true;
    uint8_t b = 0xFF;
    if (rd(node, kOffClockState, &b)) c->before = b;
    KCDMP_FAULT_CALL(site, "wo200::research_clock_write");
    c->ok = fault::guarded(site, [&] { *reinterpret_cast<volatile uint8_t*>(static_cast<char*>(node) + kOffClockState) = c->value; });
    return true;
}

bool npc_trig_on(void* node, void* p) { static_cast<std::vector<const void*>*>(p)->push_back(node); return true; }   // WO-207 D.2

bool dump_on(void* node, void*) {
    char cls[160] = "?";
    rtti_name(node, cls, sizeof cls);
    logf("WO200-RESEARCH node class %s kind %s target=%d", cls, kind_name(classify_node(node)), static_cast<int>(read_target(node, true)));
    return true;
}
bool arm_drop_on(void* node, void*) { g_researchDrop.store(node); return true; }   // compared only, never dereferenced
// Research (V.1 probe O1, the harness only): the engine's own C_Node::Hibernate / Wake on ONE node -- an effect, a timer or a time-of-day
// watch (the receive-only joiner's decision classes); anything else is left as it is and named. The node's runtime state before and after.
using HibFn = void (*)(void* node, int reason);
struct HibCtx { bool wake; int reason; int before = -1, after = -1; bool allowed = false, ran = false; char cls[160] = "?"; };
bool hib_on(void* node, void* p) {
    auto* h = static_cast<HibCtx*>(p);
    rtti_name(node, h->cls, sizeof h->cls);
    const void* vt = nullptr;
    if (!rd(node, 0, &vt) || !vt) return true;
    h->allowed = classify(vt) == Kind::Clock || derives_from(vt, ".?AVC_Effect@conceptmodule@wh@@");
    if (!h->allowed) return true;
    int rts[1]{};
    if (wo137::runtime_chain(node, rts, 1) > 0) h->before = rts[0];
    void* fn = h->wake ? A.nodeWake : A.nodeHibernate;
    if (!fn) return true;
    KCDMP_FAULT_CALL(site, "wo200::research_hibernate");
    h->ran = fault::guarded(site, [&] { reinterpret_cast<HibFn>(fn)(node, h->reason); });
    if (wo137::runtime_chain(node, rts, 1) > 0) h->after = rts[0];
    return true;
}
// Research (the harness): one pulse of the node's out-port through its own vftable -- the call the dialogue system makes
// (DialogModule's trigger: GetPort(name), then slot 15), so the tap sees it exactly as it sees a conversation's consequence.
struct FireCtx { const char* port; bool ok; };
bool fire_on(void* node, void* p) {
    auto* f = static_cast<FireCtx*>(p);
    void* port = wo137::find_port_ref(node, f->port);
    if (!port) return true;
    const void* pvt = nullptr; void* fn = nullptr;
    if (rd(port, 0, &pvt) && is_trigger_port_vft(pvt) && rd(pvt, kSlotPortTrigger * 8, &fn) && fn) {
        KCDMP_FAULT_CALL(site, "wo200::research_fire");
        f->ok = fault::guarded(site, [&] { reinterpret_cast<TriggerFn>(fn)(port); });
    }
    wo137::release_ref(port);
    return true;
}

} // namespace

// ===========================================================================
uint32_t closure_now() { return t_closure; }
int w231_status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "story_talk=%d ready=%u waiting=%u waited=%u started_ready=%u started_given_up=%u started_cap=%u "
                         "max_kept_ms=%llu no_port=%u full=%u not_story=%u", wo228::on(wo228::kBitW231StoryTalk) ? 1 : 0, g_w231Ready.load(),
                         g_w231Count.load(), c_w231Waited.load(), c_w231Ready.load(), c_w231Released.load(), c_w231Capped.load(),
                         static_cast<unsigned long long>(c_w231MaxMs.load()), c_w231NoPort.load(), c_w231Full.load(), c_w231NotStory.load());
}
int w231_set(uint8_t mode, char* out, int n) {
    if (mode == 2) g_w231Release.store(1);
    else g_w231Ready.store(mode ? 1 : 0);
    return w231_status(out, n);
}
const bool kW231Reg = wo221::add_status("w231_talk", &w231_status);
int w233_status(char* out, int n) {
    size_t hosted = 0;
    {
        std::lock_guard<std::mutex> lk(g_w231Mx);
        for (const StoryWait& w : g_w231Waits) hosted += w.hosted ? 1 : 0;
    }
    return std::snprintf(out, static_cast<size_t>(n), "story_host=%d held_now=%zu held=%u dropped=%u run_word=%u run_bound=%u run_off=%u led=%u "
                         "led_held=%u words=%u led_caps=%u led_reward_refused=%u led_reward_given=%u | story_reward=%d queued=%u taken=%u "
                         "give_asked=%u given=%u give_failed=%u codex_both=%u body_host=%u", wo228::on(wo228::kBitW233StoryHost) ? 1 : 0,
                         hosted, c_w233Held.load(), c_w233Dropped.load(), c_w233Run.load(), c_w233Capped.load(), c_w233Off.load(), c_w233Led.load(),
                         c_w233LedHeld.load(), c_w233Words.load(), c_w233LedCaps.load(), c_w233LedRefused.load(), c_w233LedGiven.load(),
                         wo228::on(wo228::kBitW233StoryReward) ? 1 : 0, c_w233RewQueued.load(), c_w233RewTaken.load(), c_w233RewGiveAsked.load(),
                         c_w233RewGiven.load(), c_w233RewGiveFail.load(), c_w233RewCodexBoth.load(), c_w233RewBodyHost.load());
}
// WO-233 item 5 (wo200.h): 0 the host takes its queue, 1 the leader gives an AddReward, 2 the leader gives a chosen line, 3 the led talk ended
int w233_reward(uint8_t mode, const char* path, size_t pathLen, char* out, int n) {
    if (mode == 0) {
        std::vector<std::string> take;
        {
            std::lock_guard<std::mutex> lk(g_w233RewMx);
            take.swap(g_w233RewOut);
        }
        int k = 0;
        size_t used = 0;
        for (; used < take.size(); ++used) {
            const std::string& s = take[used];
            if (k + static_cast<int>(s.size()) + 2 >= n) break;
            std::memcpy(out + k, s.data(), s.size());
            k += static_cast<int>(s.size());
            out[k++] = '\n';
        }
        if (used < take.size()) {   // what did not fit waits for the next take
            std::lock_guard<std::mutex> lk(g_w233RewMx);
            g_w233RewOut.insert(g_w233RewOut.begin(), take.begin() + static_cast<std::ptrdiff_t>(used), take.end());
        }
        c_w233RewTaken.fetch_add(static_cast<uint32_t>(used), std::memory_order_relaxed);
        return k;
    }
    if (mode == 1 && path && pathLen) {
        std::lock_guard<std::mutex> lk(g_w233RewMx);
        if (g_w233RewIn.size() < 64) { g_w233RewIn.emplace_back(path, pathLen); c_w233RewGiveAsked.fetch_add(1, std::memory_order_relaxed); }
    }
    if (mode == 2 && path && pathLen) {   // the leader: a chosen line's speech XP and reputation, given here by w233_line_tick
        std::lock_guard<std::mutex> lk(g_w233RewMx);
        if (g_w233LineIn.size() < 64) { g_w233LineIn.emplace_back(path, pathLen); c_w233LineGiveAsked.fetch_add(1, std::memory_order_relaxed); }
    }
    if (mode == 3) {   // the host: the led conversation ended
        std::lock_guard<std::mutex> lk(g_w231Mx);
        g_w233LineEndAt = now_ms();
    }
    return w233_status(out, n);
}
bool accept_reward_node(void* node, void*) {
    char cls[160] = "";
    rtti_name(node, cls, sizeof cls);
    return std::strstr(cls, "AddReward") != nullptr;
}
// the leader's game, every frame on the main thread: the AddReward the host's world refused for its Henry, pulsed here as the host's
// mirrored change from the conversation this player led (the gate's `mirrorLed` lets it give the reward to this player's Henry)
void w233_reward_tick() {
    std::vector<std::string> give;
    {
        std::lock_guard<std::mutex> lk(g_w233RewMx);
        if (g_w233RewIn.empty()) return;
        give.swap(g_w233RewIn);
    }
    for (const std::string& pth : give) {
        const bool pm = t_mirrorTalker, pml = t_mirrorLed;
        t_mirrorTalker = true; t_mirrorLed = true;
        const wo137::Applied a = wo137::pulse_node(pth.c_str(), "AddReward", &accept_reward_node, nullptr);
        t_mirrorTalker = pm; t_mirrorLed = pml;
        const bool ok = a == wo137::Applied::Changed;
        const uint32_t nn = (ok ? c_w233RewGiven : c_w233RewGiveFail).fetch_add(1, std::memory_order_relaxed) + 1;
        if (nn <= 40 || nn % 50 == 0)
            logf("W233-REWARD leader: %s %s here (%s) [n=%u]", pth.c_str(), ok ? "given" : "NOT given", wo137::applied_name(a), nn);
    }
}
int w233_hosted(uint8_t mode, const char* path, size_t pathLen, char* out, int n) {
    if (mode <= 1) {
        std::lock_guard<std::mutex> lk(g_w231Mx);
        if (g_w233Words.size() < 32) g_w233Words.push_back(W233Word{mode, std::string(path ? path : "", path ? pathLen : 0)});
        c_w233Words.fetch_add(1, std::memory_order_relaxed);
    }
    return w233_status(out, n);
}
const bool kW233Reg = wo221::add_status("w233_story", &w233_status);
// ---- WO-233 Phase 4 B (mp_w233_story_memory): the game's memory of a conversation's choices ("this sequence was used") ----
// Each game keeps it in its own dialogue nodes: one bit per sequence (C_Sequence flags bit 1, read by ThisSequenceUsed / SequenceUsed /
// a Public sequence's Out port) and saved with the node. A story conversation the host's world plays marks the host's nodes only, so a
// later talk in the joiner's own game reads "never answered" (Necessary Evil: Ptacek offers only his first line, the stance ports of the
// report are all false). The host reads the bit of each choice its conversation offered; the joiner's game sets the bits the host's
// world used -- the same one-byte write the save loader and the reflected IsUsed setter do (no Out-port push: the joiner's quest States
// come from the host). Every address is found by its bytes on the running build; the flag offset is read out of the setter's own bytes.
struct LedgerApi {
    bool armed = false;
    bool done = false;   // resolved, or refused for good on this build
    const char* why = "not resolved yet";
    const char* build = "-";
    // WO-233: the finder's name is a reference to a string (its predicate reads [arg] for the characters: DialogModule +0x15FF70 /
    // WHGame +0x1E71A19, both builds), so the call passes the address of a char pointer -- passing the characters themselves faulted on
    // every read (bench p2-rr1: 5 of 5 "a fault", the report's choices never reached the joiner's game)
    void* (*find)(void* container, const char* const* name) = nullptr;
    size_t container = 0, flags = 0;
    uint32_t tries = 0;
};
LedgerApi g_led;
struct LedgerJob { uint8_t mode; std::string path, name; };
std::mutex g_ledMx;
std::vector<LedgerJob> g_ledJobs;
std::vector<std::string> g_ledAnswers;
std::atomic<uint32_t> c_ledAsked{0}, c_ledUsed{0}, c_ledUnused{0}, c_ledNoSeq{0}, c_ledNoNode{0}, c_ledMarkAsked{0}, c_ledMarked{0},
    c_ledAlready{0}, c_ledFault{0}, c_ledUnarmed{0};
fault::Site g_ledFindSite{"w233ledger::find", fault::Kind::Call};
fault::Site g_ledWriteSite{"w233ledger::write", fault::Kind::Read};

// "48 8B ?? C3" -> bytes + mask; false on a malformed pattern
bool parse_pattern(const char* s, std::vector<uint8_t>* b, std::vector<uint8_t>* m) {
    b->clear(); m->clear();
    while (*s) {
        while (*s == ' ') ++s;
        if (!*s) break;
        if (s[0] == '?' && s[1] == '?') { b->push_back(0); m->push_back(0); s += 2; continue; }
        auto hex = [](char c) -> int { return c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'F' ? c - 'A' + 10 : c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1; };
        const int hi = hex(s[0]), lo = s[1] ? hex(s[1]) : -1;
        if (hi < 0 || lo < 0) return false;
        b->push_back(static_cast<uint8_t>(hi * 16 + lo)); m->push_back(1);
        s += 2;
    }
    return !b->empty();
}
// The one place in the module's .text holding the pattern; null when none or more than one (`count`: 0, 1 or 2 = "two or more")
const uint8_t* scan_unique(HMODULE mod, const char* pattern, int* count) {
    *count = 0;
    std::vector<uint8_t> pb, pm;
    anchor::Range t{};
    if (!parse_pattern(pattern, &pb, &pm) || !anchor::section(mod, ".text", &t) || t.size() < pb.size()) return nullptr;
    const uint8_t* hit = nullptr;
    const size_t pn = pb.size();
    const uint8_t first = pb[0];
    const uint8_t* last = t.end - pn;
    fault::guarded_silent([&] {
        for (const uint8_t* p = t.begin; p <= last; ++p) {
            if (*p != first) continue;
            size_t k = 1;
            while (k < pn && (!pm[k] || p[k] == pb[k])) ++k;
            if (k != pn) continue;
            if (++*count == 1) hit = p;
            else { hit = nullptr; return; }
        }
    });
    return *count == 1 ? hit : nullptr;
}
// The two builds (the notes' static reading, every pattern checked unique in its image's .text): the Modding Tools DialogModule.dll and
// the retail monolithic WHGame.dll. The setter's pattern holds the flag offset itself (and-not-2 of that byte), so a match proves it.
struct LedgerBuild { const char* module; const char* name; const char* finder; const char* setter; size_t container, flags; };
const LedgerBuild kLedgerBuilds[] = {
    {"DialogModule.dll", "Modding Tools",
     "48 89 5C 24 10 57 48 81 EC B0 00 00 00 48 8B F9 48 8B DA 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 33 C9 48 89 5C 24 38 48 8D 05 ?? ?? ?? ??",
     "48 89 5C 24 08 57 48 83 EC 20 48 8B D9 0F B6 FA 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 80 A3 CE 00 00 00 FD 40 02 FF 40 08 BB CE 00 00 00 "
     "48 8B 5C 24 30 48 83 C4 20 5F C3",
     0x68, 0xCE},
    {"WHGame.dll", "retail",
     "4C 8B DC 48 83 EC 68 48 8D 05 ?? ?? ?? ?? 49 89 53 C8 49 89 43 B8 49 8D 53 B8 49 8D 43 10 49 C7 43 10 00 00 00 00 49 89 43 C0",
     "80 A1 A6 00 00 00 FD 02 D2 08 91 A6 00 00 00 C3 48 8D 05 ?? ?? ?? ?? C3",
     0x48, 0xA6},
};
void ledger_resolve() {
    if (g_led.done || g_led.tries >= 120) return;
    ++g_led.tries;
    for (const LedgerBuild& b : kLedgerBuilds) {
        HMODULE m = GetModuleHandleA(b.module);
        if (!m) continue;
        g_led.done = true;   // the module is there: one answer for this build
        int nf = 0, ns = 0;
        const uint8_t* f = scan_unique(m, b.finder, &nf);
        const uint8_t* s = scan_unique(m, b.setter, &ns);
        g_led.build = b.name;
        if (!f || !s) {
            g_led.why = !f ? "the by-name finder is not found once on this build" : "the IsUsed setter (the flag offset) is not found once on this build";
            logf("W233-LEDGER NOT armed (%s %s): %s (finder matches %d, setter matches %d) -- the choices of a conversation the host's world "
                 "played are not copied to the joiner's game", b.name, b.module, g_led.why, nf, ns);
            return;
        }
        g_led.find = reinterpret_cast<void* (*)(void*, const char* const*)>(const_cast<uint8_t*>(f));
        g_led.container = b.container;
        g_led.flags = b.flags;
        g_led.armed = true;
        g_led.why = "armed";
        char d[96]{};
        anchor::describe(f, d, sizeof d);
        logf("W233-LEDGER armed (%s %s): the sequence finder %s, a sequence's used flag at +0x%zX (proven by the IsUsed setter's own bytes), "
             "a dialogue node's sequences at +0x%zX", b.name, b.module, d, b.flags, b.container);
        return;
    }
    g_led.why = "no dialogue module loaded yet";
}
struct LedgerCtx { const LedgerJob* job; int result; };
// main thread: the sequences this game's memory route marked used (the host's world used them). A line of the same talk the host sends
// after its mark (the talk's last line, carried after the end) is still given: only a mark this game made itself refuses it. Cleared at
// a load, a join or a leave (w231_entry kind 0).
std::unordered_set<const void*> g_ledMarkedHere;
// result: 1 used / 0 not used (mode 0); 2 marked / 3 already used (mode 1); -1 no such sequence; -2 not a dialogue node; -3 a fault
bool ledger_on_node(void* node, void* ctx) {
    auto* c = static_cast<LedgerCtx*>(ctx);
    char cls[160] = "";
    rtti_name(node, cls, sizeof cls);
    if (!std::strstr(cls, "DialogueNode@") || !std::strstr(cls, "dialogmodule")) { c->result = -2; return false; }
    void* cont = static_cast<char*>(node) + g_led.container;
    const char* nm = c->job->name.c_str();
    void* seq = nullptr;
    if (!fault::guarded(g_ledFindSite, [&] { seq = g_led.find(cont, &nm); })) { c->result = -3; return false; }
    if (!seq) { c->result = -1; return false; }
    uint8_t fl = 0;
    if (!rd(seq, g_led.flags, &fl)) { c->result = -3; return false; }
    if (c->job->mode == 0) { c->result = (fl & 2) ? 1 : 0; return true; }
    if (fl & 2) { c->result = 3; return true; }
    auto* at = static_cast<volatile uint8_t*>(seq) + g_led.flags;
    if (!fault::guarded(g_ledWriteSite, [&] { *at = static_cast<uint8_t>(*at | 2); })) { c->result = -3; return false; }
    if (g_ledMarkedHere.size() < 4096) g_ledMarkedHere.insert(seq);
    c->result = 2;
    return true;
}
// a dialogue's head path ("<module>.<dialogue>.<dialogue>"): its node is the path itself or the path less its last part
int ledger_run(const LedgerJob& j) {
    LedgerCtx c{&j, -2};
    if (wo137::visit_node(j.path.c_str(), &ledger_on_node, &c) && c.result != -2) return c.result;
    const size_t dot = j.path.rfind('.');
    if (dot == std::string::npos || dot == 0) return -2;
    c.result = -2;
    const std::string up = j.path.substr(0, dot);
    wo137::visit_node(up.c_str(), &ledger_on_node, &c);
    return c.result;
}
// main thread, every frame
void w233_ledger_tick() {
    std::vector<LedgerJob> jobs;
    {
        std::lock_guard<std::mutex> lk(g_ledMx);
        if (g_ledJobs.empty()) return;
        jobs.swap(g_ledJobs);
    }
    if (!g_led.armed) ledger_resolve();
    for (const LedgerJob& j : jobs) {
        const int r = g_led.armed ? ledger_run(j) : -4;
        (r == 1 ? c_ledUsed : r == 0 ? c_ledUnused : r == 2 ? c_ledMarked : r == 3 ? c_ledAlready : r == -1 ? c_ledNoSeq : r == -2 ? c_ledNoNode
                 : r == -4 ? c_ledUnarmed : c_ledFault).fetch_add(1, std::memory_order_relaxed);
        const char* what = r == 1 ? "used" : r == 0 ? "not used" : r == 2 ? "marked used here" : r == 3 ? "already used here" : r == -1
                               ? "no such sequence in that dialogue" : r == -2 ? "no dialogue node at that path" : r == -4 ? g_led.why : "a fault";
        if (j.mode == 1 || r < 0) logf("W233-LEDGER %s: %s of %s -- %s", j.mode == 1 ? "joiner" : "host", j.name.c_str(), j.path.c_str(), what);
        if (j.mode == 0) {
            char line[600];
            const int k = std::snprintf(line, sizeof line, "%d %s|%s", r, j.path.c_str(), j.name.c_str());
            std::lock_guard<std::mutex> lk(g_ledMx);
            if (k > 0 && g_ledAnswers.size() < 256) g_ledAnswers.emplace_back(line, static_cast<size_t>(k < static_cast<int>(sizeof line) ? k : static_cast<int>(sizeof line) - 1));
        }
    }
}
int w233_ledger_status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "ledger=%s build=%s why=%s asked=%u used=%u not_used=%u mark_asked=%u marked=%u already=%u "
                         "no_sequence=%u no_node=%u faults=%u unarmed=%u", g_led.armed ? "armed" : "off", g_led.build, g_led.why, c_ledAsked.load(),
                         c_ledUsed.load(), c_ledUnused.load(), c_ledMarkAsked.load(), c_ledMarked.load(), c_ledAlready.load(), c_ledNoSeq.load(),
                         c_ledNoNode.load(), c_ledFault.load(), c_ledUnarmed.load());
}
const bool kW233LedgerReg = wo221::add_status("w233_ledger", &w233_ledger_status);
// op 252 sub 11: 0 = read here (the host), 1 = mark used here (the joiner), 2 = take the reads' answers ("<r> <path>|<name>" a line)
int w233_ledger(uint8_t mode, const char* path, size_t pathLen, const char* name, size_t nameLen, char* out, int n) {
    if (mode == 2) {
        std::vector<std::string> take;
        {
            std::lock_guard<std::mutex> lk(g_ledMx);
            take.swap(g_ledAnswers);
        }
        int k = 0;
        size_t used = 0;
        for (; used < take.size(); ++used) {
            const std::string& s = take[used];
            if (k + static_cast<int>(s.size()) + 2 >= n) break;
            std::memcpy(out + k, s.data(), s.size());
            k += static_cast<int>(s.size());
            out[k++] = '\n';
        }
        if (used < take.size()) {
            std::lock_guard<std::mutex> lk(g_ledMx);
            g_ledAnswers.insert(g_ledAnswers.begin(), take.begin() + static_cast<std::ptrdiff_t>(used), take.end());
        }
        return k;
    }
    if (mode <= 1 && path && pathLen && name && nameLen) {
        (mode == 0 ? c_ledAsked : c_ledMarkAsked).fetch_add(1, std::memory_order_relaxed);
        std::lock_guard<std::mutex> lk(g_ledMx);
        if (g_ledJobs.size() < 256) g_ledJobs.push_back(LedgerJob{mode, std::string(path, pathLen), std::string(name, nameLen)});
    }
    return w233_ledger_status(out, n);
}

// ---------------------------------------------------------------------------
// WO-233 item 5, the chosen lines. A dialogue hands each line the player chooses to the RPG module's dialog object: C_RPGDialog's vtable
// slot 0 (the notes H17, read here in the Modding Tools build: DialogModule's sequence handler reads [GameIface+0x138] = the RPG module,
// its slot 0x108 = [rpg+0x90] = the C_RPGDialog object, and calls slot 0 with the talk's participants' soul handles, the target role's
// handles, the sequence, "first use" = the line's used bit clear, a second predicate and "has a skill-check condition"). On a first use
// it gives the player's soul the speech XP and each targeted NPC (every NPC when the line names no role) the line's reputation change
// toward the player -- the "Reputation gained" the host's screen showed in the report the joiner led (p2-rj5, p2-rj7).
// The host: a line of the conversation the joiner leads (its sequence is that dialogue's own, found by its name with the game's own
// finder) is not handed on; "S <dialogue> <sequence> <role>" is queued for the agent, which sends it to the leader. The leader: his game
// finds its own copy of that sequence and hands it to its own C_RPGDialog with his player and the talk's NPCs -- his game computes and
// gives the same XP and reputation, once (his own used bit is checked). Modding Tools build only (RPGModule.dll); elsewhere not armed.
namespace {
using RpgLineFn = void (*)(void* self, void* participants, void* targets, void* seq, bool firstUse, bool counts, bool skillcheck);
struct HandleVec { uint64_t* begin; uint64_t* end; uint64_t* cap; };   // the engine's std::vector of 8-byte soul handles
struct LineApi {
    bool done = false, armed = false;
    int tries = 0;
    const char* why = "not resolved";
    RpgLineFn orig = nullptr;
    void* const* dlgVft = nullptr;   // C_RPGDialog
    void* const* seqVft = nullptr;   // C_Sequence (DialogModule)
};
LineApi g_line;
constexpr size_t kSeqNameOff = 0xD8, kSeqRoleOff = 0x60, kSeqSkillOff = 0x82, kSeqRepId = 0xF8;   // D: slot 0x10 = &seq[+0xD8], slot 0x18 = [+0xF8];
                                                                                                // property "ReputationChangeTarget" at +0x58
constexpr size_t kIfaceRpg = 0x138, kRpgDialogObj = 0x90, kSoulHandle = 0x40, kSoulFlags = 0xD78;
constexpr uint64_t kSoulIsPlayer = 1ull << 3;   // [soul+0xD78] bit 3: the funnel gives XP to these souls, the reputation to the others
const uint8_t kRpgLineHead[] = {0x48, 0x8B, 0xC4, 0x48, 0x89, 0x58, 0x08, 0x55, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57};
std::atomic<uint32_t> c_lineCalls{0}, c_lineLed{0}, c_lineOther{0}, c_lineGiven{0}, c_lineUsedHere{0}, c_lineFail{0}, c_lineNpcMissing{0};
std::atomic<uint32_t> c_lineSkip{0};   // WO-233: a call inside the led conversation's window that was not kept (logged, to see why: p2-rr2 kept 0 of 928)
fault::Site g_lineFindSite{"w233line::find", fault::Kind::Call};

// the identifier a char* field points at (raw, guarded reads); false when unreadable, too long or not an identifier ("" is one)
bool field_ident(const void* obj, size_t off, char* out, size_t n) {
    out[0] = 0;
    const char* p = nullptr;
    if (!rd(obj, off, &p) || !p) return false;
    size_t i = 0;
    for (; i + 1 < n; ++i) {
        char ch = 0;
        if (!rd(p, i, &ch)) return false;
        if (!ch) { out[i] = 0; return true; }
        if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_')) return false;
        out[i] = ch;
    }
    out[0] = 0;
    return false;
}
struct LineFind { const char* name; void* seq; int result; };   // 1 found; -1 no such sequence; -2 not a dialogue node; -3 a fault
void line_on_node(void* node, LineFind* c) {
    char cls[160] = "";
    rtti_name(node, cls, sizeof cls);
    if (!std::strstr(cls, "DialogueNode@") || !std::strstr(cls, "dialogmodule")) { c->result = -2; return; }
    void* cont = static_cast<char*>(node) + g_led.container;
    void* seq = nullptr;
    const char* nm = c->name;
    if (!fault::guarded(g_lineFindSite, [&] { seq = g_led.find(cont, &nm); })) { c->result = -3; return; }
    c->seq = seq;
    c->result = seq ? 1 : -1;
}
bool line_visit(void* node, void* ctx) { line_on_node(node, static_cast<LineFind*>(ctx)); return true; }
// the sequence of that name in the dialogue at the path (its node: the path itself or the path less its last part, as the ledger)
void* line_find(const std::string& path, const char* name, std::string* dlg, int* result) {
    LineFind c{name, nullptr, -2};
    if (wo137::visit_node(path.c_str(), &line_visit, &c) && c.result != -2) { *dlg = path; *result = c.result; return c.seq; }
    const size_t dot = path.rfind('.');
    if (dot != std::string::npos && dot > 0) {
        const std::string up = path.substr(0, dot);
        c = LineFind{name, nullptr, -2};
        if (wo137::visit_node(up.c_str(), &line_visit, &c) && c.result != -2) { *dlg = up; *result = c.result; return c.seq; }
    }
    *result = c.result;
    return nullptr;
}

// WO-233 (bench p2-rr1..rr3: 0 of 928-1,184 calls kept, and no line ever reached the finder): the game hands a dialogue's lines on from
// the quest system's worker threads too -- the quest's own nodes are evaluated there (WO204-NEAR's distance triggers log from five
// threads in the same runs) -- and the detour's main-thread test let every such call through to the host's Henry. The led dialogue's
// sequence container is found here on the main thread (its quest node, the ledger's offset), once a led path is set; on another thread
// the detour asks the game's own by-name finder over that container (DialogModule.dll+0x136450 -> +0x136180, read here: a profiler
// marker, then a walk of the container calling the name predicate -- no lock, no allocation), under the fault guard.
std::string g_lineContPath;   // under g_w231Mx: the led path the container below belongs to
std::string g_lineContDlg;    // under g_w231Mx: the dialogue node's own path
void* g_lineCont = nullptr;   // under g_w231Mx
uint64_t g_lineContAt = 0;    // under g_w231Mx: the led start (g_w233LedAt) it was found for -- a later lead of the same path finds it anew
std::atomic<uint32_t> c_lineOffMain{0}, c_lineOffMainKept{0}, c_lineNoCont{0};
struct ContFind { void* cont; int result; };   // 1 a dialogue node; -2 not one
bool cont_visit(void* node, void* ctx) {
    auto* c = static_cast<ContFind*>(ctx);
    char cls[160] = "";
    rtti_name(node, cls, sizeof cls);
    if (!std::strstr(cls, "DialogueNode@") || !std::strstr(cls, "dialogmodule")) { c->result = -2; return true; }
    c->cont = static_cast<char*>(node) + g_led.container;
    c->result = 1;
    return true;
}
// the host, main thread: the led dialogue's container, found once per led path (the path itself or the path less its last part)
void line_cont_tick() {
    std::string path;
    uint64_t at = 0;
    {
        std::lock_guard<std::mutex> lk(g_w231Mx);
        if (g_w233LedAt == 0 || g_w233LineEndAt >= g_w233LedAt || g_w233LedPath.empty() || (g_lineContPath == g_w233LedPath && g_lineContAt == g_w233LedAt)) return;
        path = g_w233LedPath;
        at = g_w233LedAt;
    }
    ContFind c{nullptr, -2};
    std::string dlg = path;
    if (!(wo137::visit_node(path.c_str(), &cont_visit, &c) && c.result == 1)) {
        c = ContFind{nullptr, -2};
        const size_t dot = path.rfind('.');
        if (dot != std::string::npos && dot > 0) { dlg = path.substr(0, dot); wo137::visit_node(dlg.c_str(), &cont_visit, &c); }
    }
    {
        std::lock_guard<std::mutex> lk(g_w231Mx);
        g_lineContPath = path;
        g_lineContAt = at;
        g_lineCont = c.result == 1 ? c.cont : nullptr;
        g_lineContDlg = c.result == 1 ? dlg : std::string();
    }
    logf("W233-LINE the led conversation's lines: %s %s (a line handed on from any thread is looked up there)",
         c.result == 1 ? "its dialogue node is" : "NO dialogue node at the path or above it:", c.result == 1 ? dlg.c_str() : path.c_str());
}

// the host's detour of C_RPGDialog slot 0 (any thread the dialogue runs on: the engine's main thread, its dialogue update, the quest
// system's workers)
void hooked_rpg_line(void* self, void* participants, void* targets, void* seq, bool firstUse, bool counts, bool skillcheck) {
    c_lineCalls.fetch_add(1, std::memory_order_relaxed);
    // the test below: on the main thread the line's quest node is found (line_find); on another thread the led dialogue's container, found
    // on the main thread (line_cont_tick), is asked by the game's own finder
    if (g_role.load() == kRoleHost && g_led.armed && wo228::on(wo228::kBitW233StoryReward) && wo228::on(wo228::kBitW233StoryHost)) {
        const bool mainT = GetCurrentThreadId() == main_thread::main_thread_id();
        std::string path, cdlg;
        void* cont = nullptr;
        {
            // try only: the engine calls this inside its dialogue update, and a caller of ours may hold the lock around an engine call
            std::unique_lock<std::mutex> lk(g_w231Mx, std::try_to_lock);
            const uint64_t now = now_ms();
            if (lk.owns_lock() && g_w233LedAt != 0 && now - g_w233LedAt <= kW233LedKeepMs && g_w233LineEndAt < g_w233LedAt) {
                path = g_w233LedPath;
                if (g_lineContPath == path && g_lineContAt == g_w233LedAt) { cont = g_lineCont; cdlg = g_lineContDlg; }
            }
        }
        void* vt = nullptr;
        char name[96] = "", role[64];
        const bool isSeq = seq && rd(seq, 0, &vt) && vt == g_line.seqVft;
        const bool named = isSeq && field_ident(seq, kSeqNameOff, name, sizeof name) && name[0];
        if (!path.empty() && !(firstUse && counts && named)) {
            const uint32_t k = c_lineSkip.fetch_add(1, std::memory_order_relaxed) + 1;
            if (k <= 30 || k % 200 == 0)
                logf("W233-LINE a line inside the led conversation goes to the host's Henry as before: first_use=%d counts=%d skillcheck=%d "
                     "sequence=%s (vtable %p, want %p) name=%s thread=%s [n=%u]", firstUse ? 1 : 0, counts ? 1 : 0, skillcheck ? 1 : 0, isSeq ? "yes" : "no", vt,
                     g_line.seqVft, name[0] ? name : "-", mainT ? "main" : "worker", k);
        }
        if (!path.empty() && firstUse && counts && named) {
            std::string dlg;
            int r = 0;
            void* found = nullptr;
            if (mainT) found = line_find(path, name, &dlg, &r);
            else {
                c_lineOffMain.fetch_add(1, std::memory_order_relaxed);
                if (!cont) { r = -4; c_lineNoCont.fetch_add(1, std::memory_order_relaxed); }
                else {
                    const char* nm = name;
                    void* s = nullptr;
                    if (fault::guarded(g_lineFindSite, [&] { s = g_led.find(cont, &nm); })) { found = s; r = s ? 1 : -1; dlg = cdlg; }
                    else r = -3;
                }
            }
            if (found == seq) {
                if (!mainT) c_lineOffMainKept.fetch_add(1, std::memory_order_relaxed);
                int32_t repId = 0;
                rd(seq, kSeqRepId, &repId);
                if (repId == 0) (role[0] = '-', role[1] = 0);   // the line changes no reputation: its role does not matter
                else if (!field_ident(seq, kSeqRoleOff, role, sizeof role)) (role[0] = '?', role[1] = 0);
                else if (!role[0]) (role[0] = '-', role[1] = 0);
                std::unique_lock<std::mutex> lk(g_w233RewMx, std::try_to_lock);
                if (!lk.owns_lock() || g_w233RewOut.size() >= 64) {   // not kept: the host's Henry gets it as before (said, never lost silently)
                    c_lineFail.fetch_add(1, std::memory_order_relaxed);
                    logf("W233-REWARD host: line %s of %s could not be queued for the leader (%s) -- the host's Henry keeps it", name, dlg.c_str(),
                         lk.owns_lock() ? "the queue is full" : "the queue is busy");
                    if (lk.owns_lock()) lk.unlock();
                    g_line.orig(self, participants, targets, seq, firstUse, counts, skillcheck);
                    return;
                }
                g_w233RewOut.emplace_back("S " + dlg + " " + name + " " + role);
                lk.unlock();
                const uint32_t n = c_lineLed.fetch_add(1, std::memory_order_relaxed) + 1;
                if (n <= 60 || n % 50 == 0)
                    logf("W233-REWARD host: line %s of %s (its speech XP; reputation change %d to role %s) is the leader's -- not given to the "
                         "host's Henry [n=%u]", name, dlg.c_str(), repId, role, n);
                return;
            }
            const uint32_t o = c_lineOther.fetch_add(1, std::memory_order_relaxed) + 1;
            if (o <= 30 || o % 200 == 0)
                logf("W233-LINE line %s is not found as a line of the led conversation %s here (finder result %d%s, dialogue %s, thread %s) -- the "
                     "host's Henry keeps it [n=%u]", name, path.c_str(), r, r == -4 ? ": its container is not found yet" : "", dlg.empty() ? "-" : dlg.c_str(),
                     mainT ? "main" : "worker", o);
        }
    }
    g_line.orig(self, participants, targets, seq, firstUse, counts, skillcheck);
}

// main thread: C_RPGDialog's slot 0 is swapped once its module is there (a pass-through unless the host plays a led line)
void line_resolve() {
    if (g_line.done) return;
    if (!g_led.done) ledger_resolve();   // the detour finds a line with the ledger's finder
    HMODULE rm = GetModuleHandleA("RPGModule.dll"), dm = GetModuleHandleA("DialogModule.dll");
    if (!rm || !dm) {
        if (++g_line.tries >= 600) {
            g_line.done = true;
            g_line.why = "the RPG and dialogue modules are not DLLs of their own on this build (retail)";
            logf("W233-LINE NOT armed: %s -- a chosen line's speech XP and reputation stay the host's in a conversation the joiner leads", g_line.why);
        }
        return;
    }
    g_line.done = true;
    void* const* vft = anchor::find_vftable(rm, ".?AVC_RPGDialog@rpgmodule@wh@@", 0);
    void* const* sv = anchor::find_vftable(dm, ".?AVC_Sequence@data@dialogmodule@wh@@", 0);
    void* cur = nullptr;
    anchor::Range text{};
    bool head = vft && sv && rd(vft, 0, &cur) && cur && anchor::section(rm, ".text", &text) && text.contains(cur);
    for (size_t i = 0; head && i < sizeof kRpgLineHead; ++i) {
        uint8_t b = 0;
        head = rd(cur, i, &b) && b == kRpgLineHead[i];
    }
    if (!head) {
        g_line.why = !vft ? "C_RPGDialog's vtable is not found" : !sv ? "C_Sequence's vtable is not found" : "C_RPGDialog's slot 0 is not the function the notes read";
        logf("W233-LINE NOT armed: %s -- a chosen line's speech XP and reputation stay the host's in a conversation the joiner leads", g_line.why);
        return;
    }
    g_line.orig = reinterpret_cast<RpgLineFn>(cur);   // before the swap: a call may come at once
    g_line.dlgVft = vft;
    g_line.seqVft = sv;
    void** at = const_cast<void**>(&vft[0]);
    DWORD oldProt = 0, ignored = 0;
    if (!VirtualProtect(at, sizeof(void*), PAGE_READWRITE, &oldProt)) {
        g_line.why = "VirtualProtect refused the vtable";
        logf("W233-LINE NOT armed: %s", g_line.why);
        return;
    }
    void* prev = InterlockedCompareExchangePointer(at, reinterpret_cast<void*>(&hooked_rpg_line), cur);
    VirtualProtect(at, sizeof(void*), oldProt, &ignored);
    if (prev != cur) {
        g_line.why = "the slot changed under the swap";
        logf("W233-LINE NOT armed: %s", g_line.why);
        return;
    }
    g_line.armed = true;
    g_line.why = "armed";
    char d[96]{};
    anchor::describe(cur, d, sizeof d);
    logf("W233-LINE armed (Modding Tools): C_RPGDialog's slot 0 %s at vtable %p -- in the host's world a line of the conversation the joiner "
         "leads gives its speech XP and reputation in the leader's game", d, static_cast<const void*>(vft));
}

// the leader, main thread: one line's rewards given here. 2 given; 3 already used here; <0 not given (why says what)
int line_give(const LineJob& j, char* why, size_t wn) {
    if (!g_line.armed || !g_led.armed) { std::snprintf(why, wn, "not armed: %s", !g_line.armed ? g_line.why : g_led.why); return -4; }
    std::string dlg;
    int r = 0;
    void* seq = line_find(j.dialogue, j.sequence.c_str(), &dlg, &r);
    if (!seq) {
        std::snprintf(why, wn, "%s", r == -1 ? "no such line in this game's dialogue" : r == -2 ? "no dialogue node at that path here" : "a fault finding it");
        return -1;
    }
    void* vt = nullptr;
    uint8_t fl = 0, sk = 0;
    if (!rd(seq, 0, &vt) || vt != g_line.seqVft || !rd(seq, g_led.flags, &fl) || !rd(seq, kSeqSkillOff, &sk)) {
        std::snprintf(why, wn, "the line found is not readable as a C_Sequence");
        return -3;
    }
    if ((fl & 2) && !g_ledMarkedHere.count(seq)) { std::snprintf(why, wn, "already used in this game: it gave its rewards here before"); return 3; }
    void* gi = engine::game_iface();
    void *rpg = nullptr, *obj = nullptr, *ovt = nullptr;
    if (!gi || !rd(gi, kIfaceRpg, &rpg) || !rpg || !rd(rpg, kRpgDialogObj, &obj) || !obj || !rd(obj, 0, &ovt) || ovt != g_line.dlgVft) {
        std::snprintf(why, wn, "the RPG module's dialog object is not readable");
        return -3;
    }
    void* ps = rttr::read_player_soul();
    uint64_t ph = 0, pf = 0;
    if (!ps || !rd(ps, kSoulHandle, &ph) || (ph >> 56) != 5 || !rd(ps, kSoulFlags, &pf) || !(pf & kSoulIsPlayer)) {
        std::snprintf(why, wn, "this player's soul handle or player flag is not readable (nothing given)");
        return -3;
    }
    uint64_t parts[9]{};
    uint64_t targ[1]{};
    int np = 0, nt = 0, missing = 0;
    parts[np++] = ph;
    for (const std::string& name : j.npcs) {
        const uint32_t eid = hits::eid_of_name(name.c_str());
        void* s = eid ? hits::soul_of_eid(eid) : nullptr;
        uint64_t h = 0, f = 0;
        if (s && rd(s, kSoulHandle, &h) && (h >> 56) == 5 && rd(s, kSoulFlags, &f) && !(f & kSoulIsPlayer) && np < 9) {
            parts[np++] = h;
            if (name == j.target && nt == 0) targ[nt++] = h;
        } else {
            ++missing;
        }
    }
    uint64_t nobody = 0;   // no soul has handle 0: a target list of it gives nobody the reputation (an EMPTY list would give it to every NPC)
    HandleVec pv{parts, parts + np, parts + np};
    HandleVec tv = j.target == "-" ? HandleVec{targ, targ, targ} : nt ? HandleVec{targ, targ + nt, targ + nt} : HandleVec{&nobody, &nobody + 1, &nobody + 1};
    // the engine's own funnel on its main thread, not under our fault guard (it allocates and submits RPG events): every pointer above was
    // read and checked first -- the object by its vtable, the line by its vtable, each soul by its handle's class byte and its player flag
    g_line.orig(obj, &pv, &tv, seq, true, true, sk != 0);
    std::snprintf(why, wn, "given here: the speech XP to this player, the reputation change to %s%s", j.target == "-" ? "every NPC of the talk"
                  : nt ? j.target.c_str() : "nobody (the role is not known here or its NPC is not here)", missing ? " -- some NPCs of the talk are not here" : "");
    if (missing) c_lineNpcMissing.fetch_add(static_cast<uint32_t>(missing), std::memory_order_relaxed);
    return 2;
}
} // namespace

void w233_line_tick() {
    if (!g_line.done) line_resolve();
    if (g_line.armed && g_led.armed && g_role.load() == kRoleHost) line_cont_tick();   // the led dialogue's container (the detour's other threads)
    std::vector<std::string> jobs;
    {
        std::lock_guard<std::mutex> lk(g_w233RewMx);
        if (g_w233LineIn.empty()) return;
        jobs.swap(g_w233LineIn);
    }
    for (const std::string& s : jobs) {
        LineJob j;
        char why[200] = "a malformed job";
        const int r = line_job(s, &j) ? line_give(j, why, sizeof why) : -2;
        const uint32_t n = (r == 2 ? c_lineGiven : r == 3 ? c_lineUsedHere : c_lineFail).fetch_add(1, std::memory_order_relaxed) + 1;
        if (n <= 60 || n % 50 == 0) logf("W233-REWARD leader: line %s -- %s [n=%u]", s.c_str(), why, n);
    }
}
int w233_line_status(char* out, int n) {
    return std::snprintf(out, static_cast<size_t>(n), "line_hook=%s why=%s calls=%u led_skipped=%u led_kept=%u other_dialogue=%u give_asked=%u given=%u "
                         "used_here=%u failed=%u npcs_missing=%u off_main=%u off_main_kept=%u no_container=%u", g_line.armed ? "armed" : "off", g_line.why,
                         c_lineCalls.load(), c_lineSkip.load(), c_lineLed.load(), c_lineOther.load(), c_w233LineGiveAsked.load(), c_lineGiven.load(),
                         c_lineUsedHere.load(), c_lineFail.load(), c_lineNpcMissing.load(), c_lineOffMain.load(), c_lineOffMainKept.load(), c_lineNoCont.load());
}
const bool kW233LineReg = wo221::add_status("w233_line", &w233_line_status);

int w231_entry_status(char* out, int n) {
    size_t parties = 0, inside = 0;
    {
        std::lock_guard<std::mutex> lk(g_w231PartyMx);
        parties = g_w231Party.size();
        for (const auto& kv : g_w231Party) if (kv.second.joinerIn[0] || kv.second.joinerIn[1]) ++inside;
    }
    return std::snprintf(out, static_cast<size_t>(n), "entry_counts=%d sent=%u ran=%u party_already=%u dup=%u no_node=%u not_area=%u host_seen=%u "
                         "host_not_run=%u resets=%u places=%zu joiner_inside=%zu queued=%u", wo228::on(wo228::kBitW231EntryCounts) ? 1 : 0,
                         c_w231EntSent.load(), c_w231EntRan.load(), c_w231EntParty.load(), c_w231EntDup.load(), c_w231EntNoNode.load(),
                         c_w231EntNotArea.load(), c_w231HostSeen.load(), c_w231HostDropped.load(), c_w231EntResets.load(), parties, inside, g_w231EntryN.load());
}
int w231_entry(uint8_t kind, const char* path, size_t pathLen, const char* port, size_t portLen, char* out, int n) {
    if (kind == 0) {   // a reset: a load, a join or a leave -- nobody is inside anything any more
        g_ledMarkedHere.clear();   // WO-233: the memory route's own marks are of the world that is gone
        std::lock_guard<std::mutex> lk(g_w231PartyMx);
        g_w231Party.clear();
        g_w231Entries.clear();
        g_w231EntryN.store(0);
        c_w231EntResets.fetch_add(1);
        logf("W231-ENTRY reset: the party's places are forgotten (a load, a join or a leave)");
    } else if (path && pathLen && port && portLen) {
        std::lock_guard<std::mutex> lk(g_w231PartyMx);
        if (g_w231Entries.size() < kW231EntryMax) {
            g_w231Entries.push_back(W231EntryJob{std::string(path, pathLen), std::string(port, portLen), now_ms()});
            g_w231EntryN.store(static_cast<uint32_t>(g_w231Entries.size()));
        }
    }
    return w231_entry_status(out, n);
}
const bool kW231EntryReg = wo221::add_status("w231_entry", &w231_entry_status);

bool read_value(const char* path, uint8_t* kind, int32_t* value) {
    ValueCtx r{};
    if (!wo137::visit_node(path, &value_on, &r)) return false;
    *kind = r.kind;
    *value = r.value;
    return true;
}
void source_now(const void** node, const void** port) { *node = t_srcNode; *port = t_srcPort; }
void describe_source(const void* node, const void* port, char* cls, size_t ncls, char* path, size_t npath, char* pname, size_t npname) {
    if (ncls) cls[0] = 0;
    if (npath) path[0] = 0;
    if (npname) pname[0] = 0;
    if (!port) return;
    void* owner = node ? const_cast<void*>(node) : port_owner(port);   // the tap-off path keeps only the port: its owner is asked here
    if (owner) {
        rtti_name(owner, cls, ncls);
        wo137::path_of(owner, path, npath);
    }
    port_name(port, pname, npname);
    if (owner && !node) call_release(owner);
}
bool copy_neutral_always() { return g_role.load() == kRoleJoiner && g_joined.load() && (g_valueBits.load() & 1) != 0; }
void set_mirror_talker(bool on) { t_mirrorTalker = on; }
void set_mirror_led(bool on) { t_mirrorLed = on; }

void install() {
    qlog_hook_try();   // WO-230 Phase 2 (its own module; tried again from tick() while GUIModule is not loaded)
    A.cm = GetModuleHandleA("ConceptModule.dll");
    A.cs = GetModuleHandleA("CrySystem.dll");
    if (!A.cm || !A.cs) { logf("WO200-BUILD ConceptModule/CrySystem missing -- the gates are NOT armed"); return; }
    const auto ce = module_exports(A.cm);
    A.execute = find_export(ce, "?Execute@C_Node@conceptmodule@wh@@");
    A.nodeHibernate = find_export(ce, "?Hibernate@C_Node@conceptmodule@wh@@");   // research only (op 75 sub 4/5)
    A.nodeWake = find_export(ce, "?Wake@C_Node@conceptmodule@wh@@");
    A.portGetNode = find_export(ce, "?GetNode@I_Port@conceptmodule@wh@@");
    A.portGetType = find_export(ce, "?GetType@I_Port@conceptmodule@wh@@");
    A.portDirection = find_export(ce, "?GetDirection@I_Port@conceptmodule@wh@@");
    A.release = find_export(ce, "?Release@C_SharedResource@conceptmodule@wh@@");
    A.portRead = find_export(ce, "?Read@I_Port@conceptmodule@wh@@");
    void* getPort = find_export(ce, "?GetPort@C_Node@conceptmodule@wh@@");
    A.outTrigVft = anchor::find_vftable(A.cm, ".?AVC_OutputTriggerPort@conceptmodule@wh@@", 0);
    A.iPortVft = anchor::find_vftable(A.cm, ".?AVI_Port@conceptmodule@wh@@", 0);
    void* const* activeVft = anchor::find_vftable(A.cm, ".?AVC_ActiveTriggerPort@conceptmodule@wh@@", 0);
    void* const* ifaceVft = anchor::find_vftable(A.cm, ".?AVC_InterfaceTriggerPort@conceptmodule@wh@@", 0);
    void* const* staticVft = anchor::find_vftable(A.cm, ".?AVC_StaticTriggerPort@conceptmodule@wh@@", 0);
    const auto se = module_exports(A.cs);
    A.vDtor = find_export(se, "??1variant@rttr@@QEAA@XZ");
    A.vValid = find_export(se, "?is_valid@variant@rttr@@");
    A.vRawPtr = find_export(se, "?get_raw_ptr@variant@rttr@@");
    A.vIsSeq = find_export(se, "?is_sequential_container@variant@rttr@@");
    A.vSeqView = find_export(se, "?create_sequential_view@variant@rttr@@");
    A.seqSize = find_export(se, "?get_size@variant_sequential_view@rttr@@");
    A.seqValue = find_export(se, "?get_value@variant_sequential_view@rttr@@");
    A.seqDtor = find_export(se, "??1variant_sequential_view@rttr@@QEAA@XZ");
    A.tGetName = find_export(se, "?get_name@type@rttr@@");

    // The class table, by RTTI name in each module.
    for (int i = 0; i < kNClasses; ++i) {
        HMODULE m = GetModuleHandleA(kClasses[i].module);
        g_vft[i] = m ? anchor::find_vftable(m, kClasses[i].rtti, 0) : nullptr;
        if (g_vft[i]) { ++g_found; g_isEffect[i] = derives_from(g_vft[i], ".?AVC_Effect@conceptmodule@wh@@"); }
        else logf("WO200-BUILD class %s (%s) not found -- that row of the gate stays off", kClasses[i].rtti, kClasses[i].module);
    }
    // WO-203 I.5: what a scene handler starts, by RTTI in GUIModule -- its configuration, and the two scene classes that are the player's
    if (HMODULE gui = GetModuleHandleA("GUIModule.dll")) {
        g_vftSceneCfg = anchor::find_vftable(gui, kRttiSceneCfg, 0);
        g_vftFader = anchor::find_vftable(gui, kRttiFader, 0);
        g_vftIngame = anchor::find_vftable(gui, kRttiIngame, 0);
    }
    logf("WO200-BUILD scenes: C_CutsceneConfiguration %s, C_FaderCutscene %s, C_IngameCutscene %s -- %s", g_vftSceneCfg ? "found" : "NOT found",
         g_vftFader ? "found" : "NOT found", g_vftIngame ? "found" : "NOT found",
         g_vftSceneCfg && (g_vftFader || g_vftIngame) ? "a scene handler's scene is read inside a host replay closure"
                                                      : "a scene handler's scene is not read: inside a host replay closure every start is refused (fail closed)");
    if (void* effExec = find_export(ce, "?ExecuteNode@C_Effect@conceptmodule@wh@@")) {
        uint8_t code[256]{};
        KCDMP_FAULT_READ(esite, "wo200::effect_code");
        if (fault::guarded(esite, [&] { std::memcpy(code, effExec, sizeof code); })) {
            for (int i = 0; i + 6 <= static_cast<int>(sizeof code) && !g_offEffectActive; ++i) {
                if (code[i] != 0x3A || code[i + 1] != 0x86) continue;   // cmp al, byte ptr [rsi + disp32]
                uint32_t d; std::memcpy(&d, code + i + 2, 4);
                for (int j = i + 6; j + 6 <= static_cast<int>(sizeof code); ++j) {
                    uint32_t d2; std::memcpy(&d2, code + j + 2, 4);
                    if (code[j] == 0x88 && code[j + 1] == 0x9E && d2 == d && d < 0x1000) { g_offEffectActive = d; break; }   // mov byte [rsi+d32], bl
                }
            }
        }
    }
    {
        int effects = 0;
        for (int i = 0; i < kNClasses; ++i) effects += g_isEffect[i];
        logf("WO200-BUILD effects: %d of the gate's classes derive from C_Effect; its active byte +0x%zX (%s) -- an active effect's Execute (a switch-off) is never refused",
             effects, g_offEffectActive, g_offEffectActive ? "read from C_Effect::ExecuteNode" : "NOT found: effects are gated as any node");
    }

    // C_Node's port vector, out of GetPort's own code: mov rsi,[rbx+E] then mov rbx,[rbx+B] (begin/end of the ports it compares by name).
    if (getPort) {
        const uint8_t* p = static_cast<const uint8_t*>(getPort);
        uint8_t code[96]{};
        KCDMP_FAULT_READ(site, "wo200::getport_code");
        if (fault::guarded(site, [&] { std::memcpy(code, p, sizeof code); })) {
            int endOff = -1, beginOff = -1;
            for (int i = 0; i + 4 <= static_cast<int>(sizeof code); ++i) {
                if (code[i] == 0x48 && code[i + 1] == 0x8B && code[i + 2] == 0x73 && endOff < 0) endOff = code[i + 3];
                if (code[i] == 0x48 && code[i + 1] == 0x8B && code[i + 2] == 0x5B && endOff >= 0 && beginOff < 0) beginOff = code[i + 3];
            }
            if (beginOff >= 0 && endOff == beginOff + 8) { A.portsBegin = static_cast<size_t>(beginOff); A.portsEnd = static_cast<size_t>(endOff); }
        }
    }
    void* readSlot = nullptr;
    const bool readOk = A.iPortVft && A.portRead && rd(A.iPortVft, kSlotPortRead * 8, &readSlot) && readSlot == A.portRead;
    A.ports = A.portsEnd != 0 && readOk && A.portGetType && A.portDirection && A.vDtor && A.vValid && A.vRawPtr && A.vIsSeq && A.vSeqView &&
              A.seqSize && A.seqValue && A.seqDtor && A.tGetName;

    // Gate 1: C_OutputTriggerPort's slot 15 must be C_ActiveTriggerPort's own Trigger (the function that names itself so).
    {
        void* s15 = nullptr; void* a15 = nullptr;
        anchor::Range text{};
        anchor::section(A.cm, ".text", &text);
        const char* label = anchor::find_cstring(A.cm, "C_ActiveTriggerPort::Trigger");
        const bool shape = A.outTrigVft && activeVft && rd(A.outTrigVft, kSlotPortTrigger * 8, &s15) && rd(activeVft, kSlotPortTrigger * 8, &a15) &&
                           s15 && s15 == a15 && text.contains(s15) && label && anchor::function_refs(A.cm, s15, label);
        if (shape && A.portGetNode && A.release) {
            g_origOut = reinterpret_cast<TriggerFn>(s15);
            // every trigger-port class whose slot 15 is that same function: the exact C_ActiveTriggerPort, its output ports, and the
            // interface ports (a module's boundary, a dialogue node's own ports: direction 3) with their static form
            void* const* cands[4] = {activeVft, A.outTrigVft, ifaceVft, staticVft};
            for (void* const* vt : cands) {
                void* cur = nullptr;
                if (!vt || !rd(vt, kSlotPortTrigger * 8, &cur) || cur != s15) continue;
                void** at = const_cast<void**>(&vt[kSlotPortTrigger]);
                DWORD oldProt = 0, ignored = 0;
                if (!VirtualProtect(at, sizeof(void*), PAGE_READWRITE, &oldProt)) continue;
                void* prev = InterlockedCompareExchangePointer(at, reinterpret_cast<void*>(&hooked_out_trigger), s15);
                VirtualProtect(at, sizeof(void*), oldProt, &ignored);
                if (prev == s15) A.trigVfts[A.nTrigVfts++] = vt;
            }
            A.tap = A.nTrigVfts > 0;
        }
        char d[96]{};
        anchor::describe(s15, d, sizeof d);
        logf("WO200-BUILD tap %s (slot 15 = %s of %d trigger-port classes -- Active/Output/Interface/Static; shared with C_ActiveTriggerPort: %s, "
             "names itself: %s)", A.tap ? "ARMED (off until a Config)" : "NOT armed", d, A.nTrigVfts, (s15 && s15 == a15) ? "yes" : "no",
             (label && s15 && anchor::function_refs(A.cm, s15, label)) ? "yes" : "no");
    }
    // Gate 2: C_Node::Execute's entry (the prologue in the registry; inline_hook refuses any other bytes).
    if (A.execute && g_found > 0) {
        const char* why = nullptr;
        A.gate = inlinehook::install_gate(A.execute, hookpro::kNodeExecute, sizeof hookpro::kNodeExecute, &gate, &why);
        char d[96]{};
        anchor::describe(A.execute, d, sizeof d);
        logf("WO200-BUILD gate %s (C_Node::Execute=%s, the export every node class calls; %d of %d classes found; soul reads %s, ports +0x%zX..+0x%zX)%s%s",
             A.gate ? "ARMED (off until a Config)" : "NOT armed", d, g_found, kNClasses, A.ports ? "armed" : "OFF", A.portsBegin, A.portsEnd,
             A.gate ? "" : " -- ", A.gate ? "" : (why ? why : "?"));
    } else {
        logf("WO200-BUILD gate NOT armed (C_Node::Execute %s, %d classes found)", A.execute ? "found" : "not exported", g_found);
    }
}

void tick() {
    w231_tick();   // WO-231 Phase 1: every frame
    w231_entry_tick();   // WO-231 Phase 2: the joiner's entries, on the main thread
    w233_reward_tick();   // WO-233 item 5: the leader's rewards, on the main thread
    w233_ledger_tick();   // WO-233 Phase 4 B: a conversation's choices, read (the host) or marked (the joiner), on the main thread
    w233_line_tick();     // WO-233 item 5: the chosen lines' speech XP and reputation (the host's swap; the leader gives them)
    static uint64_t last = 0;
    const uint64_t t = now_ms();
    if (t - last < 1000) return;
    last = t;
    qlog_hook_try();   // WO-230 Phase 2: until GUIModule is there
    void* soul = (g_tapOn.load() || g_gateOn.load()) ? rttr::read_player_soul() : nullptr;
    g_playerFull = soul ? full_object(soul) : nullptr;
    std::lock_guard<std::mutex> lk(g_markMx);
    for (auto it = g_marks.begin(); it != g_marks.end();) it = t > it->second.until ? g_marks.erase(it) : std::next(it);
}

int status_text(char* out, int n) {
    return _snprintf_s(out, static_cast<size_t>(n), _TRUNCATE,
        "wo200 tap=%d gate=%d ports=%d classes=%d/%d role=%u joined=%d tapBits=%u gateBits=%u taps=%u captured=%u quiet=%u continued=%u "
        "scene_continues=%u gates=%u classified=%u reads=%u puppet=%u host_dialogue=%u host_view=%u talker_host=%u talker_joiner=%u joiner_story=%u "
        "host_scene=%u replays=%u replay_refused=%u marks=%zu player=%d npc_triggers=%zu npc_trigger_quiet=%u npc_trigger_resolved=%u npc_trigger_missing=%u keeps_henry=%u",
        A.tap, A.gate, A.ports, g_found, kNClasses, g_role.load(), g_joined.load(), g_tapBits.load(), g_gateBits.load(), c_tapCalls.load(),
        c_captured.load(), c_quiet.load(), c_continued.load(), c_sceneContinued.load(), c_gateCalls.load(), c_gateClassified.load(), c_targetReads.load(),
        c_verdict[static_cast<int>(Verdict::PuppetRefused)].load(), c_verdict[static_cast<int>(Verdict::HostDialogue)].load(),
        c_verdict[static_cast<int>(Verdict::HostView)].load(), c_verdict[static_cast<int>(Verdict::TalkerOnlyHost)].load(),
        c_verdict[static_cast<int>(Verdict::TalkerOnlyJoiner)].load(), c_verdict[static_cast<int>(Verdict::JoinerStoryBark)].load(),
        c_verdict[static_cast<int>(Verdict::HostScene)].load(), c_replays.load(), c_replayRefused.load(), g_marks.size(), g_playerFull.load() != nullptr,
        g_npcTrig.size(), c_npcTrigQuiet.load(), c_npcTrigResolved.load(), c_npcTrigMissing.load(),
        c_verdict[static_cast<int>(Verdict::JoinerKeepsHenry)].load());
}

uint8_t handle(uint8_t op, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    *outLen = 0;
    switch (op) {
        case kOpStatus: {
            char t[800];
            const int n = status_text(t, sizeof t);
            const size_t m = n > 0 ? (static_cast<size_t>(n) < cap ? static_cast<size_t>(n) : cap) : 0;
            std::memcpy(out, t, m);
            *outLen = m;
            return 0;
        }
        case kOpConfig: {
            if (len < 5 || cap < 5) return 1;
            const uint8_t prevRole = g_role.load();
            if (body[0] != 255) g_role = body[0];
            if (body[1] != 255) g_joined = body[1] != 0;
            if (body[2] != 255) g_tapBits = body[2];
            if (body[3] != 255) g_gateBits = body[3];
            if (body[4] != 255) g_logBits = body[4];
            if (len >= 6 && body[5] != 255) g_valueBits = body[5];   // WO-200 Act II: 1 copy_neutral_always
            recompute();
            static int lastKey = -1;
            const int key = (g_role.load() << 24) | (g_joined.load() << 20) | (g_tapBits.load() << 12) | (g_gateBits.load() << 4) | g_logBits.load()
                            | (g_valueBits.load() << 28);
            if (key != lastKey) {
                lastKey = key;
                logf("WO200-CONFIG role=%u joined=%d tap=%u gate=%u log=%u values=%u -> tap %s, gate %s, copies neutral %s", g_role.load(), g_joined.load(),
                     g_tapBits.load(), g_gateBits.load(), g_logBits.load(), g_valueBits.load(), g_tapOn.load() ? "on" : "off", g_gateOn.load() ? "on" : "off",
                     copy_neutral_always() ? "on" : "off");
            }
            if (prevRole != g_role.load()) {   // a new session: nothing of the last one's closures carries over
                std::lock_guard<std::mutex> lk(g_markMx);
                g_marks.clear(); g_quietLast.clear(); g_waiterDropOnce.clear(); g_sceneMeetSeen.clear();
            }
            out[0] = g_role.load(); out[1] = g_joined.load(); out[2] = g_tapBits.load(); out[3] = g_gateBits.load(); out[4] = g_logBits.load();
            *outLen = 5;
            return 0;
        }
        case kOpPoll: {
            if (len < 4 || cap < 10) return 1;
            uint32_t since; std::memcpy(&since, body, 4);
            size_t o = 4 + 1 + 1;
            uint8_t n = 0, more = 0;
            uint32_t last = since;
            std::lock_guard<std::mutex> lk(g_evMx);
            const uint64_t t = now_ms();
            for (const Ev& e : g_ev) {
                if (e.seq <= since) continue;
                const size_t al = e.a.size() < 120 ? e.a.size() : 120, bl = e.b.size() < 400 ? e.b.size() : 400;
                if (o + 4 + 1 + 4 + 4 + 1 + al + 2 + bl > cap || n == 255) { more = 1; break; }
                put_u32(out + o, e.seq); o += 4;
                out[o++] = e.kind;
                put_u32(out + o, e.closure); o += 4;
                put_u32(out + o, static_cast<uint32_t>(t - e.atMs)); o += 4;
                out[o++] = static_cast<uint8_t>(al); std::memcpy(out + o, e.a.data(), al); o += al;
                const uint16_t b16 = static_cast<uint16_t>(bl); std::memcpy(out + o, &b16, 2); o += 2; std::memcpy(out + o, e.b.data(), bl); o += bl;
                last = e.seq; ++n;
            }
            put_u32(out, last); out[4] = more; out[5] = n;
            *outLen = o;
            return 0;
        }
        case kOpReplay: {
            if (len < 4 + 2 || cap < 2) return 1;
            uint32_t cid; std::memcpy(&cid, body, 4);
            const uint16_t pl = get_u16(body + 4);
            if (pl == 0 || pl > 400 || len < 6u + pl + 1u) return 1;
            std::string path(reinterpret_cast<const char*>(body + 6), pl);
            const uint8_t portLen = body[6 + pl];
            if (portLen == 0 || portLen > 100 || len != 7u + pl + portLen) return 1;
            std::string port(reinterpret_cast<const char*>(body + 7 + pl), portLen);
            ReplayCtx r{cid & ~kLocalClosureBit, port.c_str(), 0, 0xFF};
            if (!A.tap || !g_origOut) r.result = 6;
            else if (!wo137::visit_node(path.c_str(), &replay_on, &r)) r.result = 0;
            (r.result == 1 ? c_replays : c_replayRefused).fetch_add(1);
            static const char* kRes[] = {"no such node", "ran", "not a dialogue node", "no such out-port", "hibernated or not loaded", "fault", "not armed"};
            logf("WO200-REPLAY closure %08X %s :: %s -> %s (runtime %u)", r.closure, path.c_str(), port.c_str(), kRes[r.result < 7 ? r.result : 0], r.runtime);
            char a[16]; _snprintf_s(a, sizeof a, _TRUNCATE, "%u", r.result);
            push_event(kEvReplay, r.closure, a, (path + " :: " + port).c_str());
            out[0] = r.result; out[1] = r.runtime;
            *outLen = 2;
            return 0;
        }
        case kOpReadNode: {
            if (len < 2 || cap < 8 + 96) return 1;
            const uint16_t pl = get_u16(body);
            if (pl == 0 || pl > 400 || len != 2u + pl) return 1;
            std::string path(reinterpret_cast<const char*>(body + 2), pl);
            ReadCtx r{0, 0xFF, -1, {}};
            const bool found = wo137::visit_node(path.c_str(), &read_on, &r);
            out[0] = found; out[1] = r.kind; out[2] = r.runtime;
            std::memcpy(out + 3, &r.value, 4);
            const size_t cl = std::strlen(r.cls);
            out[7] = static_cast<uint8_t>(cl); std::memcpy(out + 8, r.cls, cl);
            *outLen = 8 + cl;
            return 0;
        }
        case kOpQuietNodes: {   // WO-207 D.2
            if (len < 1 || cap < 2) return 1;
            if (body[0] == 0) {
                AcquireSRWLockExclusive(&g_npcTrigLock);
                const size_t had = g_npcTrig.size();
                g_npcTrig.clear();
                ReleaseSRWLockExclusive(&g_npcTrigLock);
                g_npcTrigAny = false;
                if (had) logf("WO207-QUIET the joiner's NPC triggers forgotten (%zu)", had);
                out[0] = 0; out[1] = 0; *outLen = 2;
                return 0;
            }
            if (body[0] != 1 || len < 2) return 1;
            const uint8_t n = body[1];
            size_t o = 2;
            std::vector<const void*> found;
            uint8_t resolved = 0, missing = 0;
            for (uint8_t i = 0; i < n; ++i) {
                if (o + 2 > len) return 1;
                const uint16_t pl = get_u16(body + o);
                if (pl == 0 || pl > 400 || o + 2 + pl > len) return 1;
                std::string path(reinterpret_cast<const char*>(body + o + 2), pl);
                o += 2u + pl;
                const size_t before = found.size();
                if (wo137::visit_node(path.c_str(), &npc_trig_on, &found) && found.size() > before) ++resolved; else ++missing;
            }
            AcquireSRWLockExclusive(&g_npcTrigLock);
            for (const void* f : found) g_npcTrig.insert(f);
            const size_t total = g_npcTrig.size();
            ReleaseSRWLockExclusive(&g_npcTrigLock);
            g_npcTrigAny = total > 0;
            c_npcTrigResolved.fetch_add(resolved); c_npcTrigMissing.fetch_add(missing);
            out[0] = resolved; out[1] = missing; *outLen = 2;
            return 0;
        }
        case kOpResearch: {
            if (len < 3 || cap < 1) return 1;
            const uint16_t pl = get_u16(body + 1);
            if (pl == 0 || pl > 400 || len < 3u + pl) return 1;
            std::string path(reinterpret_cast<const char*>(body + 3), pl);
            bool ok = false;
            if (body[0] == 3) {   // fire <path> <port> through the tap
                if (len < 4u + pl) return 1;
                const uint8_t portLen = body[3 + pl];
                if (portLen == 0 || portLen > 100 || len != 4u + pl + portLen) return 1;
                std::string port(reinterpret_cast<const char*>(body + 4 + pl), portLen);
                FireCtx f{port.c_str(), false};
                ok = A.tap && wo137::visit_node(path.c_str(), &fire_on, &f) && f.ok;
                logf("WO200-RESEARCH fire %s :: %s -> %s", path.c_str(), port.c_str(), ok ? "pulsed through the tap" : "not pulsed");
                out[0] = ok;
                *outLen = 1;
                return 0;
            }
            if (body[0] == 6) {   // V.1 O4: a clock's state written directly: [6][pathLen:2][path][value:1]
                if (len != 4u + pl) return 1;
                ClockWriteCtx c{body[3 + pl]};
                const bool found = wo137::visit_node(path.c_str(), &clock_write_on, &c);
                logf("WO200-RESEARCH clockwrite %s clock=%d %d -> %u ok=%d", path.c_str(), c.clock ? 1 : 0, c.before, c.value, c.ok ? 1 : 0);
                out[0] = found && c.clock && c.ok;
                *outLen = 1;
                return 0;
            }
            if (len != 3u + pl) return 1;
            if (body[0] == 4 || body[0] == 5) {   // V.1 O1: hibernate (4, reason RandomEventEnd) / wake (5, reason RandomEventStart) one node
                HibCtx h{body[0] == 5, 0};
                h.reason = body[0] == 5 ? 0 : 2;
                const bool found = wo137::visit_node(path.c_str(), &hib_on, &h);
                logf("WO200-RESEARCH %s %s class=%s allowed=%d ran=%d runtime %d -> %d", h.wake ? "wake" : "hibernate", path.c_str(), h.cls,
                     h.allowed ? 1 : 0, h.ran ? 1 : 0, h.before, h.after);
                if (cap < 4) return 1;
                out[0] = found; out[1] = h.allowed; out[2] = h.ran; out[3] = static_cast<uint8_t>(h.after & 0xFF);
                *outLen = 4;
                return 0;
            }
            if (body[0] == 1) ok = wo137::visit_node(path.c_str(), &arm_drop_on, nullptr);
            else if (body[0] == 2) ok = wo137::visit_node(path.c_str(), &dump_on, nullptr);
            logf("WO200-RESEARCH sub %u %s -> %s", body[0], path.c_str(), ok ? "ok" : "no such node");
            out[0] = ok;
            *outLen = 1;
            return 0;
        }
        default:
            return 1;
    }
}

} // namespace kcdmp::wo200
