// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-232 w232_null_target (docs/WO-232-findings.md 2.4): a fighter's new target with no combat actor.
//
// The joiner's game closed at the battle of Nebakov's start in every run that reached it (CombatModule.dll+0xcedb1, the main thread):
// a defender's copy chose as its target a soldier whose combat actor the engine had not set up on that game, and the game's own code,
// at CombatModule.dll+0xde652, tests the target's actor for null and on null jumps to the branch that uses it (lea rcx,[r14+0x290]).
// The same function already goes on at +0xde6fd when it has no target at all (+0xde5d3, +0xde63a); the guard sends the null case there
// too: one byte of the jump's distance (0x8C -> 0xA2). The bytes around it are checked first; any other build is left alone.
#include <cstddef>
#include <cstring>
namespace kcdmp::w232nt {
// pure: the patch's place, given the bytes at module+0xde652 .. +0xde702 (0xB0 bytes); the offset of the byte to change, or -1
constexpr std::ptrdiff_t kAt = 0xde652;
constexpr std::size_t kSpan = 0xB0;
constexpr unsigned char kOff = 0x8C, kOn = 0xA2;
// the three instructions that make the place (offsets from module+0xde652):
//   +0x00  48 85 C0              test rax, rax            (the target's combat actor)
//   +0x03  0F 84 8C 00 00 00     je   +0xde6e7            (null -> the branch that uses it)
//   +0x95  49 8D 8E 90 02 00 00  lea  rcx, [r14 + 0x290]  (+0xde6e7: r14 = that actor)
//   +0xAB  48 83 7E 28 00        cmp  qword [rsi + 0x28], 0   (+0xde6fd: where the function goes on with no target)
// the byte changed is the jump's distance at +0x05: 0x8C (to +0xde6e7) or 0xA2 (to +0xde6fd)
inline std::ptrdiff_t locate(const unsigned char* b, std::size_t n) {
    if (!b || n < kSpan) return -1;
    static const unsigned char head[] = {0x48, 0x85, 0xC0, 0x0F, 0x84};
    static const unsigned char tail[] = {0x00, 0x00, 0x00};
    static const unsigned char use[] = {0x49, 0x8D, 0x8E, 0x90, 0x02, 0x00, 0x00};
    static const unsigned char next[] = {0x48, 0x83, 0x7E, 0x28, 0x00};
    if (std::memcmp(b, head, sizeof head) != 0 || std::memcmp(b + 6, tail, sizeof tail) != 0) return -1;
    if (b[5] != kOff && b[5] != kOn) return -1;
    if (std::memcmp(b + 0x95, use, sizeof use) != 0 || std::memcmp(b + 0xAB, next, sizeof next) != 0) return -1;
    return 5;
}
void install();          // dllmain, after wo228::install: checks the bytes; puts the guard in (the switch's default is on)
void apply(bool on);     // wo228's config (the agent's word): in or out; one byte, written only when it differs
int status(char* out, int n);
}
