// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
#include "crash_capture.h"
#include "main_thread.h"
#include "fault_guard.h"
#include "frame_meter.h"
#include "iat_hook.h"
#include "log.h"

#include <windows.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <memory>
#include <mutex>
#include <numeric>
#include <string>
#include <vector>

namespace kcdmp::main_thread {

namespace {

// C_ModulesManager::Update(float) -- a non-static member, so the real
// signature is (this, dt). Declared explicitly rather than as a method pointer
// so the calling convention is unambiguous.
using UpdateFn = void (*)(void* self, float dt);

UpdateFn  g_original = nullptr;
HMODULE   g_importer = nullptr;
bool      g_installed = false;

// WO-151: each repeating task carries its own fault site, so a task that faults every
// frame is switched off alone (after 8, fault_guard.h) and the rest keep running.
struct Repeating {
    std::function<void()> fn;
    std::string           siteName;
    const char*           name;
    fault::Site           site;
    bool                  blocked = false;   // WO-210 H.3 (research only): KCDMP_TEST_TASK_BLOCK names it
    Repeating(const char* n, std::function<void()> f)
        : fn(std::move(f)), siteName(std::string("main::task/") + (n ? n : "?")), name(n ? n : "?"),
          site(siteName.c_str(), fault::Kind::Call) {}
};

std::mutex                              g_mutex;
std::vector<std::function<void()>>      g_queue;
// KUBA 20: posts made ON the main thread (a task deferring work to the next frame) wait here -- the next frame's drain runs them,
// never this frame's linger below, so "post from the main thread = next frame" keeps its meaning.
std::vector<std::function<void()>>      g_mainQueue;
std::atomic<uint32_t>                   g_offPosts{0};   // KUBA 20: bumped by every post from another thread (the pipe's commands)
std::vector<std::shared_ptr<Repeating>> g_repeating;
std::condition_variable                 g_drained;
std::atomic<unsigned long long>         g_frames{0};
std::atomic<float>                      g_lastDt{0.0f};   // WO-138
DWORD                                   g_main_thread_id = 0;

// One-shot work (the pipe's commands, posted fixes): the calls into the game inside it
// have their own sites; this one catches what escapes them. Never switched off -- it
// carries every command, and switching it off would stop the agent's whole channel.
fault::Site g_queuedSite{"main::queued-task", fault::Kind::Read};

double g_usPerTick = 0;
double now_us() {
    LARGE_INTEGER c;
    QueryPerformanceCounter(&c);
    return static_cast<double>(c.QuadPart) * g_usPerTick;
}

// WO-151 Phase 0.4: the FRAME line every 60 s (frame_meter.h), always on.
framemeter::Window g_frame;

void note_frame_rate(double nowUs, double oursUs) {
    if (!framemeter::add(g_frame, nowUs, oursUs)) return;
    char buf[400];
    int n = framemeter::format(g_frame, buf, sizeof buf);
    const fault::Totals t = fault::totals();
    if (n > 0 && n < static_cast<int>(sizeof buf))
        std::snprintf(buf + n, sizeof buf - n, " faults=%u sites=%u off=%u", t.faults, t.sites, t.off);
    logf("%s", buf);
    framemeter::restart(g_frame);
}

// WO-148: the MAIN-COST meter -- what this hook adds to the game's frame, per
// repeating task and for the queued pipe work, over 10 s windows. The game's own
// profiler cannot tell: it books everything this hook runs after the original to
// the caller's self time (CCryAction::PreSystemUpdate). Main thread only.
// WO-151: behind mp_main_cost (off by default; the hunt's tool, kept for the next one).
std::atomic<bool> g_costOn{false};
struct TaskCost { const char* name = "?"; double sumUs = 0, maxUs = 0; };
std::vector<TaskCost> g_cost;
double   g_winStartUs = 0;
uint32_t g_winFrames = 0, g_winItems = 0;
double   g_origSumUs = 0, g_oursSumUs = 0, g_oursMaxUs = 0, g_batchSumUs = 0;
constexpr double kCostWindowUs = 10e6;
// WO-221 F.1: which item made a frame slow -- for every frame in which this DLL's work took kSlowOursUs or more, the largest single
// item of that frame (a repeating task, or the queued work: the pipe's requests). A mean hides it: the 95th percentile of our time
// is made by the one frame in twenty that carries such an item.
constexpr double kSlowOursUs = 1500.0;
struct SlowItem { const char* name = "?"; uint32_t n = 0; double sumUs = 0; };
std::vector<SlowItem> g_slow;
uint32_t g_slowFrames = 0;
void note_slow(const char* name, double us) {
    ++g_slowFrames;
    for (auto& s : g_slow) if (s.name == name || std::strcmp(s.name, name) == 0) { ++s.n; s.sumUs += us; return; }
    g_slow.push_back(SlowItem{name, 1, us});
}

void note_cost(double origUs, double oursUs, double batchUs, uint32_t items, double nowUs) {
    if (g_winStartUs == 0) g_winStartUs = nowUs;
    ++g_winFrames;
    g_winItems += items;
    g_origSumUs += origUs;
    g_oursSumUs += oursUs;
    g_batchSumUs += batchUs;
    if (oursUs > g_oursMaxUs) g_oursMaxUs = oursUs;
    if (nowUs - g_winStartUs < kCostWindowUs) return;
    const double f = g_winFrames ? static_cast<double>(g_winFrames) : 1.0;
    std::vector<size_t> idx(g_cost.size());
    std::iota(idx.begin(), idx.end(), size_t{0});
    std::sort(idx.begin(), idx.end(), [](size_t a, size_t b) { return g_cost[a].sumUs > g_cost[b].sumUs; });
    char buf[1024];
    int n = std::snprintf(buf, sizeof buf,
        "MAIN-COST window_s=%.1f frames=%u ours_us_mean=%.0f ours_us_max=%.0f pipe_work_us_mean=%.0f pipe_items=%u original_us_mean=%.0f | top (mean/max us):",
        (nowUs - g_winStartUs) / 1e6, g_winFrames, g_oursSumUs / f, g_oursMaxUs, g_batchSumUs / f, g_winItems, g_origSumUs / f);
    for (size_t k = 0; k < idx.size() && k < 6 && n > 0 && n < static_cast<int>(sizeof buf) - 48; ++k) {
        const TaskCost& c = g_cost[idx[k]];
        n += std::snprintf(buf + n, sizeof buf - n, " %s=%.0f/%.0f", c.name, c.sumUs / f, c.maxUs);
    }
    if (g_slowFrames && n > 0 && n < static_cast<int>(sizeof buf) - 120) {
        std::sort(g_slow.begin(), g_slow.end(), [](const SlowItem& a, const SlowItem& b) { return a.n > b.n; });
        n += std::snprintf(buf + n, sizeof buf - n, " | frames over %.1f ms: %u; their largest item (frames, its mean us):", kSlowOursUs / 1e3, g_slowFrames);
        for (size_t k = 0; k < g_slow.size() && k < 5 && n > 0 && n < static_cast<int>(sizeof buf) - 48; ++k)
            n += std::snprintf(buf + n, sizeof buf - n, " %s=%u/%.0f", g_slow[k].name, g_slow[k].n, g_slow[k].sumUs / g_slow[k].n);
    }
    g_slow.clear(); g_slowFrames = 0;
    logf("%s", buf);
    for (auto& c : g_cost) { c.sumUs = 0; c.maxUs = 0; }
    g_winStartUs = nowUs;
    g_winFrames = g_winItems = 0;
    g_origSumUs = g_oursSumUs = g_oursMaxUs = g_batchSumUs = 0;
}

constexpr const char* kImporter = "WHGame.dll";
constexpr const char* kProvider = "Framework.dll";
constexpr const char* kSymbol   = "?Update@C_ModulesManager@framework@wh@@QEAAXM@Z";
enum class SyncPhase { pending, running, done, cancelled };

// Returns true when the task FAULTED -- or did not run because its site is switched off
// (WO-110 R12: callers that reply over the pipe must not report a faulted task's
// default-constructed result as OK). The fault itself is logged by the guard.
bool run_guarded(fault::Site& site, std::function<void()>* work) {
    return !fault::guarded(site, [&] { (*work)(); });
}

std::atomic<bool> g_inModSection{false};
// KUBA 20: the pipe linger. The agent asks the DLL one command at a time and each command waited for the NEXT frame's drain -- at
// most ~1 command per frame. On a weak PC (28 fps, 16.11 log: ~20 commands/s served, 577 frames queued, 72 s behind) the host's
// NPC stream piled up until the copies went stale and vanished. Now, in a frame where the agent's work ran, the main thread waits a
// short gap for the agent's next command (its reply goes out at once, the next command is back in well under a millisecond) and runs
// it in the same frame, up to a budget: a share of the frame time, capped. Spin-waits on the QPC clock -- a timed sleep on Windows can
// round up to 15.6 ms. KCDMP_KUBA_PIPE_LINGER=0 off; _PCT (share of dt, 20), _MAX_US (6000), _GAP_US (1000).
struct KubaLinger { bool on = true; double pct = 20, maxUs = 6000, gapUs = 1000; };
int kuba_env_int(const char* name, int def) {
    char b[32] = {0};
    const DWORD n = GetEnvironmentVariableA(name, b, sizeof b);
    if (n == 0 || n >= sizeof b) return def;
    return std::atoi(b);
}
const KubaLinger& kuba_linger() {
    static const KubaLinger c = [] {
        KubaLinger k;
        k.on = kuba_env_int("KCDMP_KUBA_PIPE_LINGER", 1) != 0;
        k.pct = std::clamp(kuba_env_int("KCDMP_KUBA_PIPE_LINGER_PCT", 20), 1, 60);
        k.maxUs = std::clamp(kuba_env_int("KCDMP_KUBA_PIPE_LINGER_MAX_US", 6000), 200, 30000);
        k.gapUs = std::clamp(kuba_env_int("KCDMP_KUBA_PIPE_LINGER_GAP_US", 1000), 50, 5000);
        logf("KUBA-20 pipe linger %s pct=%.0f max_us=%.0f gap_us=%.0f", k.on ? "on" : "off", k.pct, k.maxUs, k.gapUs);
        return k;
    }();
    return c;
}
struct KubaLingerStats { uint32_t frames = 0, tasks = 0, budgetEnds = 0; double sumUs = 0, maxUs = 0, logAtUs = 0; };
KubaLingerStats g_kubaLinger;

// Runs on the main thread after the frame's own drain. Returns the extra tasks it ran.
uint32_t kuba_pipe_linger(float dt) {
    const KubaLinger& cfg = kuba_linger();
    const double budget = std::clamp(static_cast<double>(dt) * 1e6 * cfg.pct / 100.0, 500.0, cfg.maxUs);
    const double l0 = now_us();
    uint32_t extra = 0;
    bool budgetEnd = false;
    for (;;) {
        // wait (spin) for another thread's post, the gap at most and never past the budget
        const uint32_t seen = g_offPosts.load(std::memory_order_acquire);
        bool any;
        {
            std::lock_guard<std::mutex> lock(g_mutex);
            any = !g_queue.empty();
        }
        if (!any) {
            const double w0 = now_us();
            unsigned spins = 0;
            for (;;) {
                if (g_offPosts.load(std::memory_order_acquire) != seen) { any = true; break; }
                const double t = now_us();
                if (t - l0 >= budget) { budgetEnd = true; break; }
                if (t - w0 >= cfg.gapUs) break;
                if ((++spins & 63) == 0) SwitchToThread(); else YieldProcessor();
            }
        }
        if (!any) break;
        std::vector<std::function<void()>> more;
        {
            std::lock_guard<std::mutex> lock(g_mutex);
            more.swap(g_queue);
        }
        for (auto& w : more) run_guarded(g_queuedSite, &w);
        extra += static_cast<uint32_t>(more.size());
        if (now_us() - l0 >= budget) { budgetEnd = true; break; }
    }
    const double us = now_us() - l0;
    KubaLingerStats& s = g_kubaLinger;
    ++s.frames;
    s.tasks += extra;
    s.sumUs += us;
    if (us > s.maxUs) s.maxUs = us;
    if (budgetEnd) ++s.budgetEnds;
    const double now = l0 + us;
    if (s.logAtUs == 0) s.logAtUs = now;
    if (now - s.logAtUs >= 60e6) {
        logf("KUBA-20 pipe linger window_s=%.0f frames=%u extra_tasks=%u tasks_per_frame=%.2f us_mean=%.0f us_max=%.0f budget_ends=%u",
             (now - s.logAtUs) / 1e6, s.frames, s.tasks, s.frames ? static_cast<double>(s.tasks) / s.frames : 0.0,
             s.frames ? s.sumUs / s.frames : 0.0, s.maxUs, s.budgetEnds);
        s = KubaLingerStats{};
        s.logAtUs = now;
    }
    return extra;
}

void hooked_update(void* self, float dt) {
    // Original first: queued work should observe the state the frame produced,
    // and if our work throws the game has still updated.
    const double t0 = now_us();
    if (g_original) g_original(self, dt);
    const double t1 = now_us();

    ++g_frames;
    g_inModSection.store(true, std::memory_order_release);   // WO-224: the audit's mark (cleared at this function's end)
    struct ModSection { ~ModSection() { g_inModSection.store(false, std::memory_order_release); } } modSection;
    g_lastDt.store(dt, std::memory_order_relaxed);   // WO-138: the frame meter
    if (g_main_thread_id == 0) g_main_thread_id = GetCurrentThreadId();
    // WO-202 I.1 (research only, KCDMP_TEST_CRASH): a deliberate main-thread fault outside every guard, so the crash capture is
    // proven on the path a real engine crash takes.
    if (crash::test_main_fault_due()) *reinterpret_cast<volatile int*>(0x10) = 1;

    // Swap under the lock and run outside it: queued work may post more work,
    // and holding the lock across a call into the game invites a deadlock.
    std::vector<std::function<void()>> batch;
    // Copy under the lock, run outside it. Running them while holding g_mutex
    // would block every post() for the duration of a call into the game, which
    // is exactly the deadlock the comment above warns about.
    std::vector<std::shared_ptr<Repeating>> repeating;
    size_t offThread = 0;   // KUBA 20: the tasks other threads (the pipe) posted -- the agent is talking this frame
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        if (!g_mainQueue.empty()) batch.swap(g_mainQueue);
        offThread = g_queue.size();
        if (batch.empty()) batch.swap(g_queue);
        else { for (auto& w : g_queue) batch.push_back(std::move(w)); g_queue.clear(); }
        repeating = g_repeating;
    }
    const bool cost = g_costOn.load(std::memory_order_relaxed);
    if (cost && g_cost.size() < repeating.size()) g_cost.resize(repeating.size());
    const char* topName = "?"; double topUs = 0;   // WO-221 F.1: this frame's largest item
    for (size_t i = 0; i < repeating.size(); ++i) {
        Repeating& r = *repeating[i];
        if (r.blocked) continue;
        if (!cost) { run_guarded(r.site, &r.fn); continue; }
        const double a = now_us();
        run_guarded(r.site, &r.fn);
        const double d = now_us() - a;
        TaskCost& c = g_cost[i];
        c.name = r.name;
        c.sumUs += d;
        if (d > c.maxUs) c.maxUs = d;
        if (d > topUs) { topUs = d; topName = r.name; }
    }

    double batchUs = 0;
    uint32_t items = static_cast<uint32_t>(batch.size());
    if (!batch.empty()) {
        const double b0 = now_us();
        for (auto& work : batch) {
            run_guarded(g_queuedSite, &work);
        }
        if (offThread > 0 && kuba_linger().on) items += kuba_pipe_linger(dt);   // KUBA 20
        batchUs = now_us() - b0;
        g_drained.notify_all();
    }
    const double t2 = now_us();
    fault::tick(t2 / 1e6);                 // WO-151: the 60 s FAULT-SUM line
    note_frame_rate(t1, t2 - t1);          // WO-151: the 60 s FRAME line
    if (cost && t2 - t1 >= kSlowOursUs) { if (batchUs > topUs) note_slow("queued-work", batchUs); else note_slow(topName, topUs); }   // WO-221 F.1
    if (cost) note_cost(t1 - t0, t2 - t1, batchUs, items, t2);
}

} // namespace

bool install() {
    if (g_installed) return true;

    LARGE_INTEGER freq;
    QueryPerformanceFrequency(&freq);
    g_usPerTick = 1e6 / static_cast<double>(freq.QuadPart);

    g_importer = GetModuleHandleA(kImporter);
    if (!g_importer) {
        logf("MAIN: %s not loaded", kImporter);
        return false;
    }

    void* previous = hook_iat(g_importer, kProvider, kSymbol,
                              reinterpret_cast<void*>(&hooked_update));
    if (!previous) {
        logf("MAIN: IAT entry for %s not found in %s", kSymbol, kImporter);
        return false;
    }

    g_original  = reinterpret_cast<UpdateFn>(previous);
    g_installed = true;
    logf("MAIN: hooked %s!IAT[%s] original=%p", kImporter, "C_ModulesManager::Update", previous);
    return true;
}

void uninstall() {
    if (!g_installed) return;
    hook_iat(g_importer, kProvider, kSymbol, reinterpret_cast<void*>(g_original));
    g_installed = false;
    logf("MAIN: unhooked");
}

void post_repeating(std::function<void()> work) {
    post_repeating("?", std::move(work));
}

// WO-210 H.3 (research only): KCDMP_TEST_TASK_BLOCK in the game's environment, names separated by ',' or '|' ("all" = every one): those
// per-frame tasks never run in this game (a lone host's memory bisect). Read once; every block logged at registration.
bool test_task_blocked(const char* name) {
    static char list[512] = {0};
    static int state = 0;   // 0 unread, 1 none, 2 a list
    if (state == 0) {
        const DWORD n = GetEnvironmentVariableA("KCDMP_TEST_TASK_BLOCK", list, sizeof list);
        state = (n > 0 && n < sizeof list) ? 2 : 1;
    }
    if (state != 2 || !name) return false;
    const size_t nl = std::strlen(name);
    for (const char* p = list; *p;) {
        const char* e = p;
        while (*e && *e != ',' && *e != '|') ++e;
        const size_t l = static_cast<size_t>(e - p);
        if ((l == 3 && std::strncmp(p, "all", 3) == 0) || (l > 0 && l <= nl && std::strncmp(name, p, l) == 0 && (l == nl || name[l] == ':')))
            return true;
        p = *e ? e + 1 : e;
    }
    return false;
}

void post_repeating(const char* name, std::function<void()> work) {
    auto r = std::make_shared<Repeating>(name, std::move(work));
    if (test_task_blocked(name)) { r->blocked = true; logf("MAIN: task %s blocked for this game (KCDMP_TEST_TASK_BLOCK, research)", r->name); }
    std::lock_guard<std::mutex> lock(g_mutex);
    g_repeating.push_back(std::move(r));
}

void post(std::function<void()> work) {
    // KUBA 20: from the main thread itself -> the next frame (g_mainQueue), never the linger running right now
    const bool onMain = g_main_thread_id != 0 && GetCurrentThreadId() == g_main_thread_id;
    std::lock_guard<std::mutex> lock(g_mutex);
    if (onMain) { g_mainQueue.push_back(std::move(work)); return; }
    g_queue.push_back(std::move(work));
    g_offPosts.fetch_add(1, std::memory_order_release);
}

bool run_sync(std::function<void()> work, unsigned timeout_ms) {
    return run_sync(std::move(work), timeout_ms, nullptr);
}

bool run_sync(std::function<void()> work, unsigned timeout_ms, bool* faulted) {
    if (faulted) *faulted = false;
    // Already on the main thread: run inline. Queueing here would deadlock,
    // because the drain that would run it is the frame we are inside.
    if (g_main_thread_id != 0 && GetCurrentThreadId() == g_main_thread_id) {
        const bool f = run_guarded(g_queuedSite, &work);
        if (faulted) *faulted = f;
        return true;
    }

    struct State {
        std::mutex mutex;
        std::condition_variable cv;
        std::function<void()> work;
        SyncPhase phase = SyncPhase::pending;
        bool faulted = false;   // WO-110 R12
    };

    auto state = std::make_shared<State>();
    state->work = std::move(work);

    post([state] {
        {
            std::lock_guard<std::mutex> lock(state->mutex);
            if (state->phase != SyncPhase::pending) return;
            state->phase = SyncPhase::running;
        }

        // Guard here as well as in hooked_update so an SEH fault cannot skip
        // the completion signal and leave the waiting pipe thread blocked.
        bool f = false;
        try {
            f = run_guarded(g_queuedSite, &state->work);
        } catch (...) {
            logf("MAIN: task raised a C++ exception -- swallowed");
            f = true;
        }
        state->faulted = f;

        {
            std::lock_guard<std::mutex> lock(state->mutex);
            state->work = {};
            state->phase = SyncPhase::done;
        }
        state->cv.notify_all();
    });

    std::unique_lock<std::mutex> lock(state->mutex);
    if (state->cv.wait_for(lock, std::chrono::milliseconds(timeout_ms), [&] {
            return state->phase == SyncPhase::done;
        })) {
        if (faulted) *faulted = state->faulted;
        return true;
    }

    if (state->phase == SyncPhase::pending) {
        // The frame never picked the task up. Cancel it while its captured
        // caller state is still alive; the queued wrapper becomes a no-op.
        state->phase = SyncPhase::cancelled;
        state->work = {};
        return false;
    }

    // Once execution has started, returning would invalidate references held
    // by the caller's lambda. Finish safely even if that crosses the timeout.
    state->cv.wait(lock, [&] { return state->phase == SyncPhase::done; });
    return true;
}

unsigned long long frame_count() { return g_frames.load(std::memory_order_relaxed); }
float last_dt() { return g_lastDt.load(std::memory_order_relaxed); }
unsigned long main_thread_id() { return static_cast<unsigned long>(g_main_thread_id); }
bool in_mod_section() { return g_inModSection.load(std::memory_order_acquire); }

void set_cost_meter(bool on) {
    const bool was = g_costOn.exchange(on);
    if (was != on) logf("MAIN-COST mp_main_cost=%s (the per-task frame-cost meter, 10 s windows)", on ? "on" : "off");
}
bool cost_meter() { return g_costOn.load(); }

} // namespace kcdmp::main_thread
