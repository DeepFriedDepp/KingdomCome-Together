// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#include "w232nt.h"
#include "log.h"
#include <windows.h>
#include <atomic>
#include <cstdio>
#include <cstring>

namespace kcdmp::w232nt {

namespace {
std::atomic<unsigned char*> g_byte{nullptr};
std::atomic<bool> g_want{true};
std::atomic<unsigned> c_writes{0};
const char* g_why = "not installed";

bool write_byte(unsigned char* p, unsigned char v) {
    DWORD old = 0, ignored = 0;
    if (!VirtualProtect(p, 1, PAGE_EXECUTE_READWRITE, &old)) return false;
    *reinterpret_cast<volatile unsigned char*>(p) = v;   // one byte: a thread running past it reads the old jump or the new, never half
    VirtualProtect(p, 1, old, &ignored);
    FlushInstructionCache(GetCurrentProcess(), p, 1);
    return true;
}
} // namespace

void install() {
    HMODULE m = GetModuleHandleA("CombatModule.dll");
    if (!m) { g_why = "CombatModule.dll not loaded"; logf("W232-NT not installed: %s", g_why); return; }
    unsigned char* at = reinterpret_cast<unsigned char*>(m) + kAt;
    MEMORY_BASIC_INFORMATION mbi{};
    if (!VirtualQuery(at, &mbi, sizeof mbi) || mbi.State != MEM_COMMIT ||
        reinterpret_cast<unsigned char*>(mbi.BaseAddress) + mbi.RegionSize < at + kSpan) {
        g_why = "the place is not mapped"; logf("W232-NT not installed: %s", g_why); return;
    }
    const std::ptrdiff_t k = locate(at, kSpan);
    if (k < 0) { g_why = "the bytes differ (another build): left alone"; logf("W232-NT not installed: %s", g_why); return; }
    g_byte.store(at + k);
    g_why = "installed";
    apply(g_want.load());
    logf("W232-NT installed at CombatModule.dll+0x%llX: a fighter's target with no combat actor goes on as no target (%s)",
         static_cast<unsigned long long>(kAt + k), g_want.load() ? "on" : "off");
}

void apply(bool on) {
    g_want.store(on);
    unsigned char* p = g_byte.load();
    if (!p) return;
    const unsigned char v = on ? kOn : kOff;
    if (*p == v) return;
    if (write_byte(p, v)) { c_writes.fetch_add(1); logf("W232-NT %s", on ? "on: the null target goes on as no target" : "off: the game's own jump"); }
    else logf("W232-NT the write failed (%lu)", GetLastError());
}

int status(char* out, int n) {
    unsigned char* p = g_byte.load();
    return std::snprintf(out, static_cast<size_t>(n), "w232_null_target=%s state=%s byte=0x%02X writes=%u", g_want.load() ? "on" : "off", g_why,
                         p ? *p : 0, c_writes.load());
}

} // namespace kcdmp::w232nt
