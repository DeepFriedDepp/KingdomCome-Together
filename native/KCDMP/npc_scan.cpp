// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#include "npc_scan.h"
#include "wo217.h"
#include "fault_guard.h"
#include "log.h"

#include <windows.h>
#include <cmath>
#include <cstring>
#include <cctype>
#include <vector>
#include "wo213.h"

namespace kcdmp::npcscan {
namespace {

// ---- CEntity layout (see local_state.cpp WO-102 S1.2; re-derived, not shared) --
constexpr uintptr_t kRvaCEntityVftable = 0x14FA18;   // CryEntitySystem.dll: CEntity::vftable
constexpr size_t kOffWorldTM = 0x58;
constexpr size_t kOffM00 = kOffWorldTM + 0x00, kOffM10 = kOffWorldTM + 0x10;
constexpr size_t kOffM01 = kOffWorldTM + 0x04, kOffM11 = kOffWorldTM + 0x14;
constexpr size_t kOffM20 = kOffWorldTM + 0x20;
constexpr size_t kOffPosX = kOffWorldTM + 0x0C, kOffPosY = kOffWorldTM + 0x1C, kOffPosZ = kOffWorldTM + 0x2C;
constexpr size_t kOffName = 0xE0;   // CScriptBind_Entity::GetName: plVar2[0x1c] = entity + 0xE0

// ---- vtable slots, all decompiled this session (see npc_scan.h header) --------
constexpr size_t kVtblEntityGetClass               = 0x18;   // IEntity
constexpr size_t kVtblEntitySystemGetClassRegistry = 0x58;   // IEntitySystem
constexpr size_t kVtblEntitySystemGetEntityIterator= 0xB0;   // IEntitySystem
constexpr size_t kVtblClassRegistryFindClass       = 0x18;   // IEntityClassRegistry
constexpr size_t kVtblIterAddRef    = 0x08, kVtblIterRelease = 0x10;
constexpr size_t kVtblIterNext      = 0x20, kVtblIterMoveFirst = 0x30;

// CryScriptSystem.dll's own private gEnv pointer, imageBase + this RVA
// (decompiled as DAT_18008e560 with imageBase 0x180000000 this session).
// +0xA0 off that is pEntitySystem -- both read by
// CScriptBind_System::GetEntitiesInSphere / GetEntitiesInSphereByClass.
constexpr uintptr_t kRvaCryScriptSystemGEnvPtr = 0x8E560;
constexpr size_t    kOffGEnvEntitySystem       = 0xA0;

constexpr int kMaxNameLen = 59;

// --- SEH-isolated primitives (no destructible locals; MSVC C2712) -----------
using PtrFn0 = void* (*)(void*);
using PtrFn1 = void* (*)(void*, const void*);
using VecFn  = void* (*)(void*, void*);   // hidden-return getter, e.g. GetWorldPos(this, &out)

bool call0(PtrFn0 fn, void* self, void** out) {
    KCDMP_FAULT_CALL(site, "npc_scan::call0");
    return fault::guarded(site, [&] { *out = fn(self); });
}
bool call1(PtrFn1 fn, void* self, const void* arg, void** out) {
    KCDMP_FAULT_CALL(site, "npc_scan::call1");
    return fault::guarded(site, [&] { *out = fn(self, arg); });
}
bool call_vec(VecFn fn, void* self, void* outBuf) {
    KCDMP_FAULT_CALL(site, "npc_scan::call_vec");
    return fault::guarded(site, [&] { fn(self, outBuf); });
}
bool read_ptr(const void* base, size_t off, void** out) {
    KCDMP_FAULT_READ(site, "npc_scan::read_ptr");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<void* const*>(static_cast<const char*>(base) + off); });
}
bool read_f32(const void* base, size_t off, float* out) {
    KCDMP_FAULT_READ(site, "npc_scan::read_f32");
    return fault::guarded(site, [&] { *out = *reinterpret_cast<const float*>(static_cast<const char*>(base) + off); });
}
bool call_vtbl(size_t slot, void* self, void** out) {
    void* vtbl = nullptr;
    if (!read_ptr(self, 0, &vtbl) || !vtbl) return false;
    void* fnPtr = nullptr;
    if (!read_ptr(vtbl, slot, &fnPtr) || !fnPtr) return false;
    return call0(reinterpret_cast<PtrFn0>(fnPtr), self, out);
}
bool call_vtbl1(size_t slot, void* self, const void* arg, void** out) {
    void* vtbl = nullptr;
    if (!read_ptr(self, 0, &vtbl) || !vtbl) return false;
    void* fnPtr = nullptr;
    if (!read_ptr(vtbl, slot, &fnPtr) || !fnPtr) return false;
    return call1(reinterpret_cast<PtrFn1>(fnPtr), self, arg, out);
}

// Copies a candidate name pointer defensively: bounded length, must be
// printable ASCII, must NUL-terminate inside the bound. Anything else is a
// failed read, not a guess (WO-97's negative-refCount CryString trap).
bool read_name_safe(const void* entity, char* outBuf, size_t outBufLen) {
    void* strPtr = nullptr;
    if (!read_ptr(entity, kOffName, &strPtr) || !strPtr) return false;
    KCDMP_FAULT_READ(site, "npc_scan::read_name_safe");
    return fault::guarded_or<bool>(site, false, [&]() -> bool {
        const char* s = static_cast<const char*>(strPtr);
        size_t i = 0;
        for (; i < outBufLen - 1 && i < static_cast<size_t>(kMaxNameLen); ++i) {
            char c = s[i];
            if (c == '\0') break;
            if (static_cast<unsigned char>(c) < 0x20 || static_cast<unsigned char>(c) > 0x7E) return false;
            outBuf[i] = c;
        }
        if (s[i] != '\0' && i >= static_cast<size_t>(kMaxNameLen)) {
            // WO-217 B.3: a longer name (printable, ending within 255) goes out as its alias, never cut
            if (!wo217::on(wo217rules::kBitLongNames) || outBufLen < 11) return false;
            size_t j = i;
            for (; j < 255 && s[j] != '\0'; ++j) if (static_cast<unsigned char>(s[j]) < 0x20 || static_cast<unsigned char>(s[j]) > 0x7E) return false;
            if (s[j] != '\0') return false;
            char a[16];
            wo217rules::long_alias(s, a);
            std::memcpy(outBuf, a, 11);
            return true;
        }
        outBuf[i] = '\0';
        return i > 0;
    });
}

bool read_pos_yaw(const void* entity, float* x, float* y, float* z, float* yaw) {
    float m00, m10, m01, m11, m20;
    if (!read_f32(entity, kOffM00, &m00) || !read_f32(entity, kOffM10, &m10) ||
        !read_f32(entity, kOffM01, &m01) || !read_f32(entity, kOffM11, &m11) ||
        !read_f32(entity, kOffM20, &m20) ||
        !read_f32(entity, kOffPosX, x) || !read_f32(entity, kOffPosY, y) || !read_f32(entity, kOffPosZ, z))
        return false;
    if (!std::isfinite(*x) || !std::isfinite(*y) || !std::isfinite(*z) ||
        !std::isfinite(m00) || !std::isfinite(m10) || !std::isfinite(m20))
        return false;
    float sy = -m20; if (sy < -1.f) sy = -1.f; if (sy > 1.f) sy = 1.f;
    const float pitch = std::asin(sy);
    if (std::fabs(std::fabs(pitch) - 1.5707964f) >= 0.01f) *yaw = std::atan2(m10, m00);
    else *yaw = std::atan2(-m01, m11);
    return std::isfinite(*yaw);
}

// Process-lifetime cache: IEntityClass instances are load-time singletons,
// not per-world state (WO-99.5 S1.3's "do not cache engine pointers" is
// about actor/entity instances, which this file does NOT cache).
void* g_classNpc = nullptr;
void* g_classNpcFemale = nullptr;
void* g_classHorse = nullptr;
// WO-136 Phase 2: the encounter creatures (wolves, wild dogs, boars) travel too,
// as not-human bodies. Optional: a class this build lacks is simply not scanned.
// The WO-191 follow-up: and the village dogs (class Dog). Reported as candidates
// always; the mod's mp_dog_sync decides whether they are streamed.
void* g_classAnimal[4] = {};
bool  g_classesResolved = false;
bool  g_announced = false;
uint8_t g_lastRefuse = 0xFF;
bool  g_wasTruncated = false;   // WO-103 Phase 1: edge-triggered truncation log

bool resolve_classes(void* entitySystem) {
    if (g_classesResolved) return true;
    void* registry = nullptr;
    if (!call_vtbl(kVtblEntitySystemGetClassRegistry, entitySystem, &registry) || !registry) return false;
    const char* npc = "NPC", *npcF = "NPC_Female", *horse = "Horse";
    void* cNpc = nullptr, *cNpcF = nullptr, *cHorse = nullptr;
    if (!call_vtbl1(kVtblClassRegistryFindClass, registry, npc, &cNpc) || !cNpc) return false;
    if (!call_vtbl1(kVtblClassRegistryFindClass, registry, npcF, &cNpcF) || !cNpcF) return false;
    if (!call_vtbl1(kVtblClassRegistryFindClass, registry, horse, &cHorse) || !cHorse) return false;
    g_classNpc = cNpc; g_classNpcFemale = cNpcF; g_classHorse = cHorse;
    static const char* const kAnimals[4] = { "Wolf", "WildDog", "Boar", "Dog" };
    for (int i = 0; i < 4; ++i) {
        void* c = nullptr;
        if (call_vtbl1(kVtblClassRegistryFindClass, registry, kAnimals[i], &c) && c) g_classAnimal[i] = c;
    }
    g_classesResolved = true;
    logf("NPCSCAN: class registry resolved NPC=%p NPC_Female=%p Horse=%p Wolf=%p WildDog=%p Boar=%p Dog=%p (WO-136: animals travel as not-human)",
         cNpc, cNpcF, cHorse, g_classAnimal[0], g_classAnimal[1], g_classAnimal[2], g_classAnimal[3]);
    return true;
}

bool is_animal_class(void* cls) {
    for (void* a : g_classAnimal) if (a && cls == a) return true;
    return false;
}

} // namespace

bool scan(const Anchor* anchors, int anchorCount, float radius, ScanResult* out) {
    if (!out || !anchors || anchorCount < 1) return false;
    *out = ScanResult{};

    auto fail = [&](uint8_t why) {
        out->refuse = why;
        if (why != g_lastRefuse) {
            logf("NPCSCAN: refusing (reason %u)", why);
            g_lastRefuse = why;
        }
        return false;
    };

    HMODULE entSysMod = GetModuleHandleA("CryEntitySystem.dll");
    HMODULE scriptSysMod = GetModuleHandleA("CryScriptSystem.dll");
    if (!entSysMod || !scriptSysMod) return fail(kModuleMissing);

    const void* cEntityVftable = reinterpret_cast<const char*>(entSysMod) + kRvaCEntityVftable;
    void* slot0 = nullptr;
    if (!read_ptr(cEntityVftable, 0, &slot0)) return fail(kGEnvUnmapped);
    {
        auto base = reinterpret_cast<uintptr_t>(entSysMod);
        auto p = reinterpret_cast<uintptr_t>(slot0);
        if (p < base || p >= base + 0x1C8000) return fail(kGEnvUnmapped);   // same image-bound gate as local_state.cpp
    }

    void* gEnvPtr = nullptr;
    if (!read_ptr(reinterpret_cast<const char*>(scriptSysMod) + kRvaCryScriptSystemGEnvPtr, 0, &gEnvPtr) || !gEnvPtr)
        return fail(kGEnvUnmapped);
    void* entitySystem = nullptr;
    if (!read_ptr(gEnvPtr, kOffGEnvEntitySystem, &entitySystem) || !entitySystem)
        return fail(kGEnvUnmapped);

    if (!resolve_classes(entitySystem)) return fail(kClassRegistryUnmapped);

    void* iter = nullptr;
    if (!call_vtbl(kVtblEntitySystemGetEntityIterator, entitySystem, &iter) || !iter)
        return fail(kGEnvUnmapped);
    { void* dummy = nullptr; call_vtbl(kVtblIterAddRef, iter, &dummy); }   // matches the decompiled AddRef-after-factory pattern

    auto release_iter = [&] { void* dummy = nullptr; call_vtbl(kVtblIterRelease, iter, &dummy); };

    { void* dummy = nullptr;
      if (!call_vtbl(kVtblIterMoveFirst, iter, &dummy)) { release_iter(); return fail(kReadFaulted); } }

    uint32_t total = 0, vptrOk = 0, vptrBad = 0, nameRejects = 0, droppedCount = 0;
    size_t budget = kMaxReplyBytes;
    std::vector<NpcEntry> matches;
    std::vector<wo213rules::ScanCand> cands;
    matches.reserve(256); cands.reserve(256);
    bool truncated = false;
    bool trustDecided = false;

    for (;;) {
        void* entity = nullptr;
        if (!call_vtbl(kVtblIterNext, iter, &entity) || !entity) break;
        ++total;

        void* vptr = nullptr;
        if (!read_ptr(entity, 0, &vptr) || vptr != cEntityVftable) {
            ++vptrBad;
            if (!trustDecided && total >= 5 && vptrOk == 0) { release_iter(); return fail(kGEnvUnmapped); }
            continue;
        }
        ++vptrOk;
        trustDecided = true;

        void* cls = nullptr;
        if (!call_vtbl(kVtblEntityGetClass, entity, &cls) || !cls) continue;
        // WO-136: an encounter animal is reported like a horse (not human); the mod reads the class.
        const bool isHorse = (cls == g_classHorse) || is_animal_class(cls);
        const bool isHuman = (cls == g_classNpc || cls == g_classNpcFemale);
        if (!isHorse && !isHuman) continue;

        float x, y, z, yaw;
        if (!read_pos_yaw(entity, &x, &y, &z, &yaw)) continue;

        float nearest = -1.0f;   // squared XY distance to the nearest anchor (scan_nearest's order)
        for (int i = 0; i < anchorCount; ++i) {
            const float dx = x - anchors[i].x, dy = y - anchors[i].y;
            const float d2 = dx * dx + dy * dy;
            if (d2 <= radius * radius && (nearest < 0.0f || d2 < nearest)) nearest = d2;
        }
        if (nearest < 0.0f) continue;

        char name[60]{};
        if (!read_name_safe(entity, name, sizeof(name))) { ++nameRejects; continue; }

        // WO-103 Phase 1: every match is collected and counted; scan_nearest decides below which fit the byte budget.
        NpcEntry e{};
        std::strncpy(e.name, name, sizeof(e.name) - 1);
        e.x = x; e.y = y; e.z = z; e.yaw = yaw;
        e.isHorse = isHorse ? 1 : 0;
        matches.push_back(e);
        cands.push_back({ nearest, 1 /*nameLen*/ + std::strlen(name) + 16 /*x,y,z,yaw*/ + 1 /*isHorse*/ });
    }

    release_iter();

    // scan_nearest (WO-213 word, default on): the budget holds the bodies nearest the players; off = the engine's walk order
    if (!matches.empty()) {
        std::vector<char> keep(matches.size());
        std::vector<size_t> order(matches.size());
        static_assert(sizeof(bool) == sizeof(char), "keep is read as bool");
        droppedCount += static_cast<uint32_t>(wo213rules::scan_fill(cands.data(), cands.size(), budget, wo213::on(wo213rules::kBitScanNearest),
                                                                    reinterpret_cast<bool*>(keep.data()), order.data()));
        truncated = droppedCount > 0;
        for (size_t k = 0; k < matches.size(); ++k) if (keep[k]) out->entries.push_back(matches[k]);
    }

    if (!trustDecided) return fail(kGEnvUnmapped);   // iterator produced nothing at all -- cannot validate, refuse rather than report an empty world as truth

    out->refuse = kOk;
    out->truncated = truncated;
    out->totalWalked = total;
    out->nameRejects = nameRejects;
    out->droppedCount = droppedCount;
    g_lastRefuse = kOk;

    if (!g_announced) {
        g_announced = true;
        logf("NPCSCAN: first scan OK total=%u vptrOk=%u vptrBad=%u matched=%zu nameRejects=%u truncated=%d",
             total, vptrOk, vptrBad, out->entries.size(), nameRejects, truncated ? 1 : 0);
    }
    // WO-103 Phase 1: loud, edge-triggered -- this used to be a struct field
    // nobody logged. Only fires on the 0->1 and 1->0 transitions so a
    // persistently truncated radius doesn't spam every ~2s scan.
    if (truncated != g_wasTruncated) {
        g_wasTruncated = truncated;
        if (truncated) {
            logf("NPCSCAN: reply truncated -- budget=%zu bytes, matched=%zu returned, dropped=%u more within radius",
                 kMaxReplyBytes, out->entries.size(), droppedCount);
        } else {
            logf("NPCSCAN: reply no longer truncated");
        }
    }
    return true;
}

int body_kind(void* entity) {
    if (!entity) return -1;
    if (!g_classesResolved) {
        HMODULE scriptSysMod = GetModuleHandleA("CryScriptSystem.dll");
        void* gEnvPtr = nullptr; void* entitySystem = nullptr;
        if (!scriptSysMod || !read_ptr(reinterpret_cast<const char*>(scriptSysMod) + kRvaCryScriptSystemGEnvPtr, 0, &gEnvPtr) || !gEnvPtr ||
            !read_ptr(gEnvPtr, kOffGEnvEntitySystem, &entitySystem) || !entitySystem || !resolve_classes(entitySystem))
            return -1;
    }
    void* cls = nullptr;
    if (!call_vtbl(kVtblEntityGetClass, entity, &cls) || !cls) return -1;
    if (cls == g_classNpc || cls == g_classNpcFemale) return 0;
    if (cls == g_classHorse) return 1;
    if (is_animal_class(cls)) return 2;
    return -1;
}

bool for_each_in_radius(const Anchor* anchors, int anchorCount, float radius, Visit visit, void* ctx,
                        uint32_t* walked, uint8_t* refuse) {
    *walked = 0; *refuse = kOk;
    if (!anchors || anchorCount < 1 || !visit) { *refuse = kModuleMissing; return false; }
    HMODULE entSysMod = GetModuleHandleA("CryEntitySystem.dll");
    HMODULE scriptSysMod = GetModuleHandleA("CryScriptSystem.dll");
    if (!entSysMod || !scriptSysMod) { *refuse = kModuleMissing; return false; }
    const void* cEntityVftable = reinterpret_cast<const char*>(entSysMod) + kRvaCEntityVftable;
    void* gEnvPtr = nullptr; void* entitySystem = nullptr;
    if (!read_ptr(reinterpret_cast<const char*>(scriptSysMod) + kRvaCryScriptSystemGEnvPtr, 0, &gEnvPtr) || !gEnvPtr ||
        !read_ptr(gEnvPtr, kOffGEnvEntitySystem, &entitySystem) || !entitySystem) { *refuse = kGEnvUnmapped; return false; }
    if (!resolve_classes(entitySystem)) { *refuse = kClassRegistryUnmapped; return false; }
    void* iter = nullptr;
    if (!call_vtbl(kVtblEntitySystemGetEntityIterator, entitySystem, &iter) || !iter) { *refuse = kGEnvUnmapped; return false; }
    { void* dummy = nullptr; call_vtbl(kVtblIterAddRef, iter, &dummy); }
    auto release_iter = [&] { void* dummy = nullptr; call_vtbl(kVtblIterRelease, iter, &dummy); };
    { void* dummy = nullptr; if (!call_vtbl(kVtblIterMoveFirst, iter, &dummy)) { release_iter(); *refuse = kReadFaulted; return false; } }

    uint32_t total = 0, vptrOk = 0;
    for (;;) {
        void* entity = nullptr;
        if (!call_vtbl(kVtblIterNext, iter, &entity) || !entity) break;
        ++total;
        void* vptr = nullptr;
        if (!read_ptr(entity, 0, &vptr) || vptr != cEntityVftable) {
            if (total >= 5 && vptrOk == 0) { release_iter(); *refuse = kGEnvUnmapped; *walked = total; return false; }
            continue;
        }
        ++vptrOk;
        void* cls = nullptr;
        if (!call_vtbl(kVtblEntityGetClass, entity, &cls) || !cls) continue;
        const bool isHorse = (cls == g_classHorse);
        if (!isHorse && cls != g_classNpc && cls != g_classNpcFemale) continue;
        float x, y, z, yaw;
        if (!read_pos_yaw(entity, &x, &y, &z, &yaw)) continue;
        bool inRange = false;
        for (int i = 0; i < anchorCount && !inRange; ++i) {
            const float dx = x - anchors[i].x, dy = y - anchors[i].y;
            inRange = dx * dx + dy * dy <= radius * radius;
        }
        if (!inRange) continue;
        char name[60]{};
        if (!read_name_safe(entity, name, sizeof(name))) continue;
        visit(entity, name, x, y, z, isHorse, ctx);
    }
    release_iter();
    *walked = total;
    if (vptrOk == 0) { *refuse = kGEnvUnmapped; return false; }
    return true;
}

bool read_entity(const void* entity, float* x, float* y, float* z, float* yaw) {
    return entity && x && y && z && yaw && read_pos_yaw(entity, x, y, z, yaw);
}

} // namespace kcdmp::npcscan
