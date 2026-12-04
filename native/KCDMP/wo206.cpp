// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-206 -- the digest sweep and the animation probe (wo206.h). Read-only: nothing here writes to the game.
#include "wo206.h"
#include "wo218.h"
#include "wo208.h"
#include "wo208_rules.h"
#include "wo210_rules.h"
#include "wo206_rules.h"
#include "wo163.h"
#include "wo172.h"
#include "wo187.h"
#include "wo141.h"
#include "wo200.h"
#include "wo203.h"
#include "wo215.h"
#include "engine.h"
#include "fault_guard.h"
#include "hits.h"
#include "log.h"
#include "main_thread.h"
#include "motion.h"
#include "npc_drive.h"
#include "npc_scan.h"
#include <windows.h>
#include <atomic>
#include <chrono>
#include <cmath>
#include <condition_variable>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <deque>
#include <mutex>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>

namespace kcdmp::wo206 {

namespace {

using namespace kcdmp::wo206rules;

double now_s() { LARGE_INTEGER q, f; QueryPerformanceCounter(&q); QueryPerformanceFrequency(&f); return double(q.QuadPart) / double(f.QuadPart); }
uint64_t utc_ms() {
    FILETIME ft{};
    GetSystemTimePreciseAsFileTime(&ft);
    const uint64_t t = (static_cast<uint64_t>(ft.dwHighDateTime) << 32) | ft.dwLowDateTime;
    return t / 10000ULL - 11644473600000ULL;
}
void put_u32(uint8_t* p, uint32_t v) { std::memcpy(p, &v, 4); }
uint16_t get_u16(const uint8_t* p) { uint16_t v; std::memcpy(&v, p, 2); return v; }

constexpr uint32_t kPlayerEntity = 0x7777;

// ---- C: the digest sweep (main thread only: the ops and the tick both run there) -----------------------------------------------
std::vector<std::string> g_paths;
std::vector<Entry> g_entries;
Sweep g_sweep;
bool g_armed = false;
size_t g_dirtyScan = 0;   // where the next DigestRead starts looking for dirty entries
uint64_t c_reads = 0, c_found = 0, c_faults = 0;

uint64_t c_budgetCuts = 0;   // WO-218 B.2: frames the digest stopped at its budget

void digest_tick(double now) {
    if (!g_armed || g_paths.empty()) return;
    size_t first = 0;
    const size_t n = sweep_take(g_sweep, g_paths.size(), kPerFrame, now, kMinPassGapS, &first);
    // WO-218 B.2 (digest_budget): at most kDigestBudgetUs of this frame (at least kDigestMinReads reads); the rest is given back
    const bool budget = wo218::on(wo218::kBitMainBudget);
    LARGE_INTEGER q0{}, qf{};
    if (budget) { QueryPerformanceCounter(&q0); QueryPerformanceFrequency(&qf); }
    for (size_t i = first; i < first + n; ++i) {
        if (budget && i - first >= wo218::kDigestMinReads) {
            LARGE_INTEGER q1;
            QueryPerformanceCounter(&q1);
            if (static_cast<double>(q1.QuadPart - q0.QuadPart) * 1e6 / static_cast<double>(qf.QuadPart) >= wo218::kDigestBudgetUs) {
                const size_t back = first + n - i;   // not read this frame: the cursor goes back to i
                if (!g_sweep.inPass) { g_sweep.inPass = true; if (g_sweep.passes) --g_sweep.passes; }
                g_sweep.cursor -= back;
                ++c_budgetCuts;
                break;
            }
        }
        uint8_t kind = 0; int32_t value = -1; bool found = false;
        KCDMP_FAULT_CALL(site, "wo206::digest_read");
        if (!fault::guarded(site, [&] { found = wo200::read_value(g_paths[i].c_str(), &kind, &value); })) { ++c_faults; continue; }
        ++c_reads;
        if (found) ++c_found;
        entry_apply(g_entries[i], found, kind, value);
    }
}

// ---- D: the probe ---------------------------------------------------------------------------------------------------------------
std::atomic<bool> g_probe{false};
uint8_t g_machine = 0;
double g_hz = kDefaultHz;
float g_radius = kDefaultRadiusM;
int g_scopeReads = kDefaultScopeReads;
double g_lastSample = 0;
uint64_t c_lines = 0, c_bodies = 0, c_scopeReads = 0, c_skipped = 0;
// the probe's own cost on the main thread (the bench: the probe alone took ~6 % of the frame rate), per part, logged every 10 s
double c_tGather = 0, c_tScopes = 0, c_tLine = 0, g_lastCostLog = 0;
uint64_t c_costSamples = 0;
size_t g_rr = 0;   // the round-robin of the scope budget

struct ScopeCache { double at = -1; int n = 0; wo187::ScopeInfo sc[kMaxScopesOut]; };
std::unordered_map<uint32_t, ScopeCache> g_scopes;

struct Body { uint32_t eid; const char* kind; };

// WO-221 F.1: a recorder's file, written off the main thread. The main thread hands over finished lines (push); the writer's own
// thread opens the file (the first start of a game process truncates it, a rotation that had to wait appends), writes, flushes once
// a second and rotates it at its size limit, keeping the one before -- what the main thread did itself until 0.65.0 (a flush or a
// rotation in the frame: the area's 10 ms frames). A reader holding the file makes a rotation wait a second and try again (WO-213).
// Nothing of the engine is touched on that thread: strings and a FILE only.
struct Writer {
    const char* fileName;
    uint64_t maxBytes;
    const char* openedLine;
    std::mutex mu;
    std::condition_variable cv, cvDone;
    std::deque<std::string> q;
    size_t qBytes = 0;
    bool flushAsked = false, started = false;
    uint64_t flushDone = 0;
    std::string dir;
    std::atomic<uint64_t> lines{0}, rotations{0}, rotateRetries{0}, dropped{0}, queueMax{0};

    Writer(const char* name, uint64_t max, const char* opened) : fileName(name), maxBytes(max), openedLine(opened) {}

    void push(std::string&& s) {   // main thread
        std::unique_lock<std::mutex> l(mu);
        if (!started) {
            char cwd[MAX_PATH]{};
            if (!GetCurrentDirectoryA(MAX_PATH, cwd) || !cwd[0]) return;
            dir = cwd;
            if (dir.back() != '\\') dir += '\\';
            started = true;
            std::thread([this] { run(); }).detach();
        }
        if (qBytes > (16u << 20)) { dropped.fetch_add(1, std::memory_order_relaxed); return; }   // a stuck disk never grows the queue without bound
        qBytes += s.size();
        if (qBytes > queueMax.load(std::memory_order_relaxed)) queueMax.store(qBytes, std::memory_order_relaxed);
        q.push_back(std::move(s));
        l.unlock();
        cv.notify_one();
    }
    // main thread: what was handed over is on disk when this returns (at most 250 ms: the probe was switched off, the session ended)
    void flush_now() {
        std::unique_lock<std::mutex> l(mu);
        if (!started) return;
        const uint64_t want = flushDone + 1;
        flushAsked = true;
        cv.notify_one();
        cvDone.wait_for(l, std::chrono::milliseconds(250), [&] { return flushDone >= want; });
    }
    void run() {
        const std::string path = dir + fileName;
        FILE* f = nullptr;
        bool truncated = false;
        uint64_t bytes = 0;
        ULONGLONG lastFlush = GetTickCount64(), retryAt = 0;
        for (;;) {
            std::deque<std::string> batch;
            bool flush = false;
            {
                std::unique_lock<std::mutex> l(mu);
                cv.wait_for(l, std::chrono::milliseconds(500), [&] { return !q.empty() || flushAsked; });
                batch.swap(q);
                qBytes = 0;
                flush = flushAsked;
                flushAsked = false;
            }
            for (std::string& s : batch) {
                if (!f) {
                    f = _fsopen(path.c_str(), truncated ? "ab" : "wb", _SH_DENYWR);
                    if (!truncated) bytes = 0;
                    truncated = true;
                    if (f) logf(openedLine, path.c_str());
                }
                if (!f) { dropped.fetch_add(1, std::memory_order_relaxed); continue; }
                std::fwrite(s.data(), 1, s.size(), f);
                bytes += s.size();
                lines.fetch_add(1, std::memory_order_relaxed);
                if (bytes > maxBytes && GetTickCount64() >= retryAt) {
                    std::fclose(f); f = nullptr;
                    const std::string prev = path.substr(0, path.size() - 6) + ".1.jsonl";
                    if (MoveFileExA(path.c_str(), prev.c_str(), MOVEFILE_REPLACE_EXISTING)) { truncated = false; rotations.fetch_add(1, std::memory_order_relaxed); }
                    else { rotateRetries.fetch_add(1, std::memory_order_relaxed); retryAt = GetTickCount64() + 1000; }
                }
            }
            const ULONGLONG nowMs = GetTickCount64();
            if (f && (flush || nowMs - lastFlush > 1000)) { std::fflush(f); lastFlush = nowMs; }
            if (flush) {
                { std::lock_guard<std::mutex> l(mu); ++flushDone; }
                cvDone.notify_all();
            }
        }
    }
};
Writer g_writer("kcdmp-anim.jsonl", kMaxFileBytes, "WO206-PROBE writing %s (a writer thread: the main thread only hands lines over)");
Writer g_sWriter("kcdmp-anim-session.jsonl", 96ull << 20, "WO215-PROBE session file %s (one body a line, 20 lines a second; a writer thread)");

void gather(std::vector<Body>& out, double now) {
    out.clear();
    void* pe = engine::entity_by_id(kPlayerEntity);
    float pp[3]{};
    if (!pe || !engine::entity_world_pos(pe, pp)) return;
    const uint32_t me = engine::entity_id(pe);
    if (me) out.push_back({me, "player"});
    npcdrive::BoundBody bb[160];
    const int nb = npcdrive::bound_bodies(bb, 160);
    for (int i = 0; i < nb && static_cast<int>(out.size()) < kMaxBodies; ++i) {
        void* e = engine::entity_by_id(bb[i].eid);
        float p[3]{};
        if (!e || !engine::entity_world_pos(e, p)) continue;
        const float d = std::sqrt((p[0] - pp[0]) * (p[0] - pp[0]) + (p[1] - pp[1]) * (p[1] - pp[1]) + (p[2] - pp[2]) * (p[2] - pp[2]));
        if (d > g_radius) continue;
        out.push_back({bb[i].eid, motion::is_avatar_eid(bb[i].eid) ? "figure" : "copy"});
    }
    // the NPCs around the player and (WO-208: the host's NPCs that fight or walk with a partner far from the host's own player) around
    // the partners' figures: the entity walk once a second (kWalkEveryS); between walks its list is re-checked by position
    static std::vector<uint32_t> s_walked;
    static double s_lastWalk = -1e9;
    npcscan::Anchor an[9];
    int na = 0;
    an[na++] = {pp[0], pp[1], pp[2]};
    {
        uint32_t av[8]{}; void* souls[8]{};
        const int nav = hits::avatar_list(av, souls, 8);
        for (int i = 0; i < nav && na < 9; ++i) {
            void* ae = engine::entity_by_id(av[i]);
            float ap[3]{};
            if (ae && engine::entity_world_pos(ae, ap)) an[na++] = {ap[0], ap[1], ap[2]};
        }
    }
    if (now - s_lastWalk >= kWalkEveryS) {
        s_lastWalk = now;
        s_walked.clear();
        uint32_t walked = 0; uint8_t refuse = 0;
        npcscan::for_each_in_radius(an, na, g_radius, [](void* e, const char*, float, float, float, bool isHorse, void* c) {
            auto* w = static_cast<std::vector<uint32_t>*>(c);
            if (isHorse || static_cast<int>(w->size()) >= kMaxBodies) return;
            w->push_back(engine::entity_id(e));
        }, &s_walked, &walked, &refuse);
    }
    for (const uint32_t eid : s_walked) {
        if (static_cast<int>(out.size()) >= kMaxBodies) break;
        bool dup = false;
        for (const Body& b : out) if (b.eid == eid) { dup = true; break; }
        if (dup) continue;
        void* e = engine::entity_by_id(eid);   // gone since the walk: left out (an id is never dereferenced, only looked up)
        float p[3]{};
        if (!e || !engine::entity_world_pos(e, p)) continue;
        bool inRange = false;   // ("near" is a Windows header macro)
        for (int i = 0; i < na && !inRange; ++i)
            inRange = (p[0] - an[i].x) * (p[0] - an[i].x) + (p[1] - an[i].y) * (p[1] - an[i].y) + (p[2] - an[i].z) * (p[2] - an[i].z) <= g_radius * g_radius;
        if (!inRange) continue;
        out.push_back({eid, "npc"});
    }
}

// WO-207 G.1: when the probe first saw each queued action of a body (the action object compared, never dereferenced); the oldest wait in
// ms among the actions the engine's own queue trim does not keep (flag 4: the bench's fights hold movement actions requeued behind a
// combat action for minutes), -1 = the queue unreadable; ages[] = every queued action's wait (the "qd" field, with its flags). A body
// not seen for 10 s is forgotten.
struct QueueAge { const void* act; double first; };
std::unordered_map<uint32_t, std::vector<QueueAge>> g_qages;
std::unordered_map<uint32_t, double> g_qagesSeen;

int queue_age_ms(uint32_t eid, const wo187::QueueInfo& q, double now, int* ages = nullptr) {
    if (q.n < 0) return -1;
    std::vector<QueueAge>& v = g_qages[eid];
    g_qagesSeen[eid] = now;
    std::vector<QueueAge> next;
    next.reserve(static_cast<size_t>(q.nacts));
    double oldest = now;
    for (int i = 0; i < q.nacts; ++i) {
        double first = now;
        for (const QueueAge& a : v) if (a.act == q.acts[i]) { first = a.first; break; }
        next.push_back({q.acts[i], first});
        if (ages) ages[i] = static_cast<int>((now - first) * 1000.0);
        if (first < oldest && (q.flags[i] == 0xFFFFFFFFu || !(q.flags[i] & 4u))) oldest = first;
    }
    v.swap(next);
    if (g_qagesSeen.size() > 256) {
        for (auto it = g_qagesSeen.begin(); it != g_qagesSeen.end();) {
            if (now - it->second > 10.0) { g_qages.erase(it->first); it = g_qagesSeen.erase(it); } else ++it;
        }
    }
    return static_cast<int>((now - oldest) * 1000.0);
}

// WO-215 G: one body's JSON object (the detail sample's and the session line's), appended to line; false when the body is skipped
bool body_json(const Body& b, double now, bool firstBody, std::string& line) {
    char buf[768];
    auto it = g_scopes.find(b.eid);
    if (it == g_scopes.end() || it->second.at < 0 || now - it->second.at > kScopeMaxAgeS) { ++c_skipped; return false; }   // never "empty" by default
    void* e = engine::entity_by_id(b.eid);
    float p[3]{};
    if (!e || !engine::entity_world_pos(e, p)) return false;
    const char* nm = engine::entity_name(e);
    char name[128];
    json_escape(nm ? nm : "?", name, sizeof name);
    const ScopeCache& c = it->second;
    const char* fb = nullptr;
    for (int i = 0; i < c.n; ++i) if (c.sc[i].ok && !c.sc[i].empty && std::strcmp(c.sc[i].name, "FullBody") == 0) fb = c.sc[i].action;
    const wo187::QueueInfo q = wo187::queue_info(b.eid);
    // WO-207 G.1: how long the oldest queued action has waited without starting (the same action object still in the queue); G.2: the
    // body's Mannequin tags (the fragment family a comparison needs)
    int ages[16]{};
    const int qa = queue_age_ms(b.eid, q, now, ages);
    char qd[240] = "";   // [[flags,age_ms,priority],...] the first 6 queued actions
    for (int i = 0, o = 0; i < q.nacts && i < 6 && o < static_cast<int>(sizeof qd) - 40; ++i)
        o += std::snprintf(qd + o, sizeof qd - static_cast<size_t>(o), "%s[%u,%d,%d]", i ? "," : "", q.flags[i], ages[i], q.prio[i]);
    // WO-207 G.1: a body whose physics is no living entity lies (a corpse, a knockdown's ragdoll), whatever its FullBody still holds
    npcdrive::PhysicsStatus ps{};
    const bool lying = npcdrive::physics_status(e, &ps) && ps.present && !ps.living;
    uint8_t tg[20]{};
    char tgh[41] = "";
    if (wo187::tag_state(b.eid, tg, sizeof tg)) for (int i = 0; i < 20; ++i) std::snprintf(tgh + 2 * i, 3, "%02x", tg[i]);
    std::snprintf(buf, sizeof buf, "%s{\"n\":\"%s\",\"k\":\"%s\",\"p\":[%.3f,%.3f,%.3f],\"r\":[0,0,%.4f],\"dead\":%d,\"rag\":%d,\"q\":%d,\"qa\":%d,\"qd\":[%s],\"tg\":\"%s\",\"sa\":%.0f,",
                  firstBody ? "" : ",", name, b.kind, p[0], p[1], p[2], npcdrive::entity_yaw(e), wo172::copy_dead(b.eid) ? 1 : 0,
                  (ragdoll_class(fb) || lying) ? 1 : 0, q.n < 0 ? 0 : q.n, qa, qd, tgh, (now - c.at) * 1000.0);
    line += buf;
    // WO-210 0.3: the combat state (combat mode, the model's state, the opponent), the FullBody's family by the game's fragment name,
    // and on a copy the host NPC's FullBody family as the owner last applied it (the stale-posture and combat-idle instruments)
    {
        motion::ModelRead m{};
        const bool mr = motion::read_model(b.eid, &m);
        char opn[96] = "";
        if (mr && m.opponentEid) { void* oe = engine::entity_by_id(m.opponentEid); const char* on = oe ? engine::entity_name(oe) : nullptr; json_escape(on ? on : "?", opn, sizeof opn); }
        const char* fam = "empty";
        const wo187::ScopeInfo* fbs = nullptr;
        for (int i = 0; i < c.n; ++i) if (c.sc[i].ok && !c.sc[i].empty && std::strcmp(c.sc[i].name, "FullBody") == 0) fbs = &c.sc[i];
        if (fbs) { char fn[96] = ""; wo187::fragment_name(b.eid, fbs->frag, fn, sizeof fn); fam = wo210rules::pfam_name(wo210rules::family(wo208rules::class_id(fbs->action), fn, fbs->frag)); }
        const char* hf = "-";
        uint8_t hcls = 0; uint32_t hfr = 0;
        if (std::strcmp(b.kind, "copy") == 0 && wo208::host_fullbody(b.eid, &hcls, &hfr)) {
            char fn[96] = "";
            wo187::fragment_name(b.eid, hfr, fn, sizeof fn);
            hf = wo210rules::pfam_name(wo210rules::family(hcls, fn, hfr));
        }
        // WO-225 0: the seat or bed object the body's own NPC state holds (the "same seat or bed" measure; WUIDs match across the machines)
        int st = 0;
        const uint64_t so = wo141::object_stance_obj(b.eid, &st);
        std::snprintf(buf, sizeof buf, "\"cm\":%d,\"cs\":%d,\"op\":\"%s\",\"fam\":\"%s\",\"hf\":\"%s\",\"so\":\"%016llX\",\"st\":%d,", mr && m.combatMode ? 1 : 0,
                      mr && (m.valid & motion::kMvState) ? m.state : -1, opn, fam, hf, static_cast<unsigned long long>(so), st);
        line += buf;
        // WO-226 Phase 2: the work at an object the body's own NPC state holds (the game's name of it, its object) -- the same guarded
        // memory reads as "so". NOT its hands: that read asks the game's item manager (a virtual call), and build p1d, which made it
        // here for every body every sample, hung the joiner's main thread at the first sample after the join's load (run c2-probe).
        char un[64] = "", une[96] = "";
        uint64_t uo = 0;
        if (!wo141::own_work(b.eid, un, sizeof un, &uo)) { un[0] = '-'; un[1] = 0; }
        json_escape(un, une, sizeof une);
        std::snprintf(buf, sizeof buf, "\"un\":\"%s\",\"uo\":\"%016llX\",\"sc\":[", une, static_cast<unsigned long long>(uo));
        line += buf;
    }
    bool firstScope = true;
    for (int i = 0; i < c.n; ++i) {
        const wo187::ScopeInfo& s = c.sc[i];
        if (!s.ok || s.empty) continue;   // an empty scope is not listed (the format's rule)
        char sn[48], an[96];
        json_escape(s.name, sn, sizeof sn);
        json_escape(s.action, an, sizeof an);
        char fnm[96] = "", fne[112] = "";
        if (wo187::fragment_name(b.eid, s.frag, fnm, sizeof fnm)) json_escape(fnm, fne, sizeof fne);   // WO-210 0.3: the game's own name
        std::snprintf(buf, sizeof buf, "%s{\"s\":\"%s\",\"c\":\"%s\",\"fr\":%u,\"fn\":\"%s\",\"pr\":%d}", firstScope ? "" : ",", sn, an, s.frag, fne, s.prio);
        line += buf;
        firstScope = false;
    }
    line += "]}";
    ++c_bodies;
    return true;
}

void probe_tick(double now) {
    if (!g_probe.load(std::memory_order_relaxed)) return;
    if (now - g_lastSample < 1.0 / g_hz) return;
    g_lastSample = now;
    static std::vector<Body> bodies;
    const double t0 = now_s();
    gather(bodies, now);
    const double t1 = now_s();
    c_tGather += t1 - t0;
    if (bodies.empty()) return;
    // the scope budget: g_scopeReads bodies a sample, round-robin, so every body is read at least every n/budget samples
    for (int k = 0; k < g_scopeReads && k < static_cast<int>(bodies.size()); ++k) {
        const Body& b = bodies[(g_rr + static_cast<size_t>(k)) % bodies.size()];
        ScopeCache& c = g_scopes[b.eid];
        const int n = wo187::read_all_scopes(b.eid, c.sc, kMaxScopesOut);
        ++c_scopeReads;
        if (n > 0) { c.n = n; c.at = now; }
    }
    g_rr = (g_rr + static_cast<size_t>(g_scopeReads)) % bodies.size();
    // WO-207 E.1: a body the probe has not read for a minute leaves the cache (every body ever seen used to stay for the session)
    static double s_lastPrune = 0;
    if (now - s_lastPrune > 30.0) {
        s_lastPrune = now;
        for (auto it = g_scopes.begin(); it != g_scopes.end();) it = (it->second.at >= 0 && now - it->second.at > 60.0) ? g_scopes.erase(it) : std::next(it);
    }
    const double t2 = now_s();
    c_tScopes += t2 - t1;

    std::string line;
    line.reserve(4096);
    char buf[768];   // WO-207: a body's line with its tags and queue detail (qd) runs past 512
    std::snprintf(buf, sizeof buf, "{\"t\":%llu,\"m\":\"%s\",\"f\":%llu,\"L\":\"%06x\",\"a\":[", static_cast<unsigned long long>(utc_ms()), machine_name(g_machine),
                  main_thread::frame_count(), launch_id());   // WO-221 F: the row's launch
    line += buf;
    bool firstBody = true;
    for (const Body& b : bodies) if (body_json(b, now, firstBody, line)) firstBody = false;
    line += "]}\n";
    g_writer.push(std::move(line));   // WO-221 F.1: written, flushed and rotated on the writer's thread
    ++c_lines;
    c_tLine += now_s() - t2;
    if (++c_costSamples, now - g_lastCostLog > 10.0) {
        const double n = static_cast<double>(c_costSamples);
        logf("WO206-PROBE cost per sample (avg of %llu): gather %.0f us, scopes %.0f us, line+write %.0f us; %zu bodies",
             static_cast<unsigned long long>(c_costSamples), c_tGather / n * 1e6, c_tScopes / n * 1e6, c_tLine / n * 1e6, bodies.size());
        c_tGather = c_tScopes = c_tLine = 0; c_costSamples = 0; g_lastCostLog = now;
    }
    if (g_scopes.size() > 512) g_scopes.clear();
}

// ---- WO-215 G (probe_all): the session probe -- the whole session at a low cost. One body a line, 20 lines a second, round-robin over
// the bodies within the radius (with 30 bodies each one every 1.5 s), into kcdmp-anim-session.jsonl beside the detail file (which keeps
// its last minutes at 10 Hz for every body, as before). It rotates at 96 MB keeping the one before (hours of a village's rate).
double g_sLast = 0, g_sListAt = -1e9;
size_t g_srr = 0;
std::vector<Body> g_sBodies;
uint64_t c_sLines = 0;
constexpr double kSessionEveryS = 0.05;

void session_tick(double now) {
    if (!g_probe.load(std::memory_order_relaxed) || !wo215::on(wo215rules::kBitProbeAll)) return;
    if (now - g_sLast < kSessionEveryS) return;
    g_sLast = now;
    if (now - g_sListAt >= 1.0) { g_sListAt = now; gather(g_sBodies, now); }
    if (g_sBodies.empty()) return;
    const Body b = g_sBodies[g_srr++ % g_sBodies.size()];
    ScopeCache& c = g_scopes[b.eid];
    const int n = wo187::read_all_scopes(b.eid, c.sc, kMaxScopesOut);
    ++c_scopeReads;
    if (n > 0) { c.n = n; c.at = now; }
    std::string line;
    line.reserve(1024);
    char head[160];
    std::snprintf(head, sizeof head, "{\"t\":%llu,\"m\":\"%s\",\"f\":%llu,\"s\":1,\"L\":\"%06x\",\"a\":[", static_cast<unsigned long long>(utc_ms()),
                  machine_name(g_machine), main_thread::frame_count(), launch_id());   // WO-221 F: the row's launch
    line += head;
    if (!body_json(b, now, true, line)) return;
    line += "]}\n";
    g_sWriter.push(std::move(line));   // WO-221 F.1
    ++c_sLines;
}

} // namespace

void tick() {
    const double now = now_s();
    digest_tick(now);
    probe_tick(now);
    session_tick(now);   // WO-215 G
}

void on_pipe_closed() {
    g_armed = false;
    g_probe = false;
    g_writer.flush_now();
    g_sWriter.flush_now();   // WO-215 G
}

uint8_t handle(uint8_t op, const uint8_t* body, size_t len, uint8_t* out, size_t cap, size_t* outLen) {
    using namespace kcdmp::wo163;
    *outLen = 0;
    switch (op) {
        case kOpStatus: {
            const int n = status_text(reinterpret_cast<char*>(out), static_cast<int>(cap));
            *outLen = n > 0 ? static_cast<size_t>(n) : 0;
            return kROk;
        }
        case kOpDigestPaths: {
            if (len < 3 || cap < 4) return kRBadRequest;
            if (body[1]) { g_paths.clear(); g_entries.clear(); g_sweep = Sweep{}; g_dirtyScan = 0; }
            size_t o = 3;
            for (int k = 0; k < body[2]; ++k) {
                if (o + 2 > len) return kRBadRequest;
                const uint16_t pl = get_u16(body + o);
                if (pl == 0 || pl > kMaxPathLen || o + 2 + pl > len || g_paths.size() >= kMaxPaths) return kRBadRequest;
                g_paths.emplace_back(reinterpret_cast<const char*>(body + o + 2), pl);
                g_entries.emplace_back();
                o += 2 + pl;
            }
            put_u32(out, static_cast<uint32_t>(g_paths.size()));
            *outLen = 4;
            return kROk;
        }
        case kOpDigestArm: {
            if (len < 2 || cap < 8) return kRBadRequest;
            const bool on = body[1] != 0;
            if (on != g_armed) logf("WO206-DIGEST sweep %s (%zu paths, %u passes so far)", on ? "armed" : "disarmed", g_paths.size(), g_sweep.passes);
            g_armed = on;
            if (!on) g_sweep.inPass = false;   // a pass cut by a load starts again from the top
            put_u32(out, g_sweep.passes); put_u32(out + 4, static_cast<uint32_t>(g_paths.size()));
            *outLen = 8;
            return kROk;
        }
        case kOpDigestRead: {
            if (len < 2 || cap < 13) return kRBadRequest;
            const size_t want = body[1] ? body[1] : 1;
            const size_t room = (cap - 13) / 10;
            const size_t max = want < room ? want : room;
            uint8_t* rows = out + 13;
            size_t n = 0;
            const size_t total = g_entries.size();
            for (size_t step = 0; step < total && n < max; ++step) {
                const size_t i = (g_dirtyScan + step) % total;
                Entry& e = g_entries[i];
                if (!e.dirty) continue;
                put_u32(rows, static_cast<uint32_t>(i));
                rows[4] = e.found ? 1 : 0; rows[5] = e.kind;
                std::memcpy(rows + 6, &e.value, 4);
                rows += 10; ++n;
                e.dirty = false;
                g_dirtyScan = i + 1;
            }
            uint32_t left = 0;
            for (const Entry& e : g_entries) left += e.dirty ? 1u : 0u;
            put_u32(out, g_sweep.passes); put_u32(out + 4, static_cast<uint32_t>(total)); put_u32(out + 8, left);
            out[12] = static_cast<uint8_t>(n);
            *outLen = 13 + n * 10;
            return kROk;
        }
        case kOpProbe: {
            if (len < 2 || cap < 5) return kRBadRequest;
            const bool on = body[1] != 0;
            if (len > 2 && body[2] != 255) g_machine = body[2];
            if (len > 3 && body[3] != 255 && body[3] > 0) g_hz = body[3];
            if (len > 4 && body[4] != 255 && body[4] > 0) g_radius = body[4];
            if (len > 5 && body[5] != 255 && body[5] > 0) g_scopeReads = body[5];
            if (on != g_probe.load()) logf("WO206-PROBE %s (machine=%s)", on ? "on" : "off", machine_name(g_machine));
            g_probe = on;
            if (!on) g_writer.flush_now();
            out[0] = on ? 1 : 0; put_u32(out + 1, static_cast<uint32_t>(c_lines));
            *outLen = 5;
            return kROk;
        }
        default: return kRBadRequest;
    }
}

int status_text(char* out, int n) {
    if (!out || n <= 0) return 0;
    const int k = std::snprintf(out, static_cast<size_t>(n),
        "wo206 digest armed=%d paths=%zu passes=%u reads=%llu found=%llu faults=%llu | probe on=%d machine=%s lines=%llu bodies=%llu scope_reads=%llu skipped=%llu"
        " rotations=%llu rotate_retries=%llu | memory scope_cache=%zu queue_ages=%zu",   // WO-207 E.1: the probe's own long-lived containers (entries)
        g_armed ? 1 : 0, g_paths.size(), g_sweep.passes, static_cast<unsigned long long>(c_reads), static_cast<unsigned long long>(c_found),
        static_cast<unsigned long long>(c_faults), g_probe.load() ? 1 : 0, machine_name(g_machine), static_cast<unsigned long long>(c_lines),
        static_cast<unsigned long long>(c_bodies), static_cast<unsigned long long>(c_scopeReads), static_cast<unsigned long long>(c_skipped),
        static_cast<unsigned long long>(g_writer.rotations.load() + g_sWriter.rotations.load()),
        static_cast<unsigned long long>(g_writer.rotateRetries.load() + g_sWriter.rotateRetries.load()), g_scopes.size(), g_qages.size());
    return k < 0 ? 0 : (k >= n ? n - 1 : k);
}

namespace {
const bool kReg = wo203::reg_op(kOpStatus, &handle) && wo203::reg_op(kOpDigestPaths, &handle) && wo203::reg_op(kOpDigestArm, &handle)
               && wo203::reg_op(kOpDigestRead, &handle) && wo203::reg_op(kOpProbe, &handle) && wo203::reg_tick("w206", &tick)
               && wo203::reg_status("w206", &status_text);
} // namespace

} // namespace kcdmp::wo206
