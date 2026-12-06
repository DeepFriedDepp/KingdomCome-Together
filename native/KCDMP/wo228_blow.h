// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#pragma once
// WO-228 (mp_w228_blow_guard): the place where the game wears a blow's weapon, found by its own bytes. Engine-free (tested alone).
//
// The crash (two bench runs of the wedding brawl, the joiner's game, the same instruction both times): the game applies a blow of
// one NPC on another; the blow names an item as its weapon; the game looks the item up, asks it for its weapon side and reads that
// side's condition -- without checking that the item has a weapon side. The item in both runs had none (something the NPC carried
// in its hand that is no weapon), the answer was null and the read at +0xC8 took the game down.
//
// The game's own code has the way out one instruction earlier: "no such item -> leave" (the JE after the lookup). The guard takes a
// fault at exactly that read, with a null answer, to that same way out: a blow struck with something that is no weapon wears no
// weapon. Nothing else is touched: no register but the instruction pointer, no memory.
//
// The bytes (1.5.5: RPGModule+0x53100C .. +0x531052), the two displacements masked:
//   4C 8B F0                    mov  r14, rax          ; the item
//   48 85 C0                    test rax, rax
//   0F 84 ?? ?? ?? ??           je   <exit>            ; no such item: leave  <- the way out
//   48 8B 08                    mov  rcx, [rax]
//   0F 29 BC 24 A0 00 00 00     movaps [rsp+0xA0], xmm7
//   44 0F 29 84 24 90 00 00 00  movaps [rsp+0x90], xmm8
//   48 8B 51 70                 mov  rdx, [rcx+0x70]
//   48 8B C8                    mov  rcx, rax
//   FF D2                       call rdx               ; the item's weapon side (null when it has none)
//   41 B8 10 00 00 00           mov  r8d, 0x10
//   48 8D 15 ?? ?? ?? ??        lea  rdx, [rip+..]
//   48 8D 4C 24 40              lea  rcx, [rsp+0x40]
//   48 8B F8                    mov  rdi, rax
//   44 0F 10 80 C8 00 00 00     movups xmm8, [rax+0xC8] <- the read that faults (xmm7 and xmm8 saved above, neither changed yet)
#include <cstddef>
#include <cstdint>
#include <cstring>

namespace kcdmp::wo228::blow {

constexpr uint8_t kPat[] = {0x4C, 0x8B, 0xF0, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0, 0, 0, 0, 0x48, 0x8B, 0x08, 0x0F, 0x29, 0xBC, 0x24, 0xA0, 0x00, 0x00, 0x00,
                            0x44, 0x0F, 0x29, 0x84, 0x24, 0x90, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x51, 0x70, 0x48, 0x8B, 0xC8, 0xFF, 0xD2,
                            0x41, 0xB8, 0x10, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x15, 0, 0, 0, 0, 0x48, 0x8D, 0x4C, 0x24, 0x40, 0x48, 0x8B, 0xF8,
                            0x44, 0x0F, 0x10, 0x80, 0xC8, 0x00, 0x00, 0x00};
constexpr size_t kPatLen = sizeof kPat;
constexpr size_t kJeAt = 6, kJeLen = 6;        // the JE rel32 inside the pattern
constexpr size_t kLeaDispAt = 50;              // the LEA's disp32
constexpr size_t kReadAt = kPatLen - 8;        // the faulting read

constexpr bool wild(size_t i) { return (i >= kJeAt + 2 && i < kJeAt + kJeLen) || (i >= kLeaDispAt && i < kLeaDispAt + 4); }

struct Site { const uint8_t* read = nullptr; const uint8_t* exit = nullptr; int matches = 0; };

// The one place in [begin, end) that holds the bytes; its way out must lie after the read, inside the range. matches != 1 -> not armed.
inline Site find(const uint8_t* begin, const uint8_t* end) {
    Site s;
    const uint8_t* hit = nullptr;
    if (!begin || !end || static_cast<size_t>(end - begin) < kPatLen) return s;
    for (const uint8_t* p = begin; p + kPatLen <= end; ++p) {
        if (p[0] != kPat[0] || p[1] != kPat[1] || p[2] != kPat[2]) continue;
        size_t k = 3;
        while (k < kPatLen && (wild(k) || p[k] == kPat[k])) ++k;
        if (k == kPatLen) { hit = p; if (++s.matches > 1) break; }
    }
    if (s.matches != 1) return s;
    int32_t rel = 0;
    std::memcpy(&rel, hit + kJeAt + 2, 4);
    const uint8_t* exit = hit + kJeAt + kJeLen + rel;
    const uint8_t* read = hit + kReadAt;
    if (exit <= read || exit >= end) { s.matches = 0; return s; }   // not the shape this guard knows: a way out before the read
    s.read = read; s.exit = exit;
    return s;
}

// The guard's whole decision: this fault, at this read, with a null answer, while the switch is on.
constexpr bool takes(bool on, bool accessViolation, const void* faultAt, const void* read, uint64_t rax) {
    return on && accessViolation && read != nullptr && faultAt == read && rax == 0;
}

} // namespace kcdmp::wo228::blow
