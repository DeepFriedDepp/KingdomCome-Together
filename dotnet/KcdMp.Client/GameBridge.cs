// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// Portions from the original project, marczukmichal/kcd2-multiplayer; its author keeps their copyright (AUTHORS).
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace KcdMp.Client;

/// <summary>
/// Bridges a local KCD2 game instance with the central relay server.
///
/// Responsibilities:
///   1. Wait for the game to have a save loaded (GameTime > 0).
///   2. Connect to the relay server via TCP and send Handshake.
///   3. Push local player position every tick (only when changed).
///   4. Receive Ghost packets from the relay server and update the local
///      game's ghost NPCs.
///
/// How it talks to the game is <see cref="IGameTransport"/>'s problem, not this
/// class's. Reading a state sample is one call; whether that costs a round trip
/// (HTTP) or reads a pushed frame (log tail) is the transport's business.
///
/// Outbound Lua is batched. <c>ExecuteAsync</c> buffers and the tick loop
/// flushes once, so N ghost updates arriving between ticks become one call
/// instead of N. Round trips are the only thing the channel charges for --
/// payload is free -- so this is close to pure win.
/// </summary>
public partial class GameBridge(ClientConfig config)
{
    private const int TickMs           = 10;
    private const float PosThreshold  = 0.05f;
    private const float RotThreshold  = 0.02f;

    private IGameTransport _transport = null!;   // set in RunAsync before use
    private readonly SemaphoreSlim _tcpWriteLock = new(1, 1);

    // Last pushed position (for change detection)
    private float _lastX, _lastY, _lastZ, _lastRotZ;
    private bool _lastRiding;
    private bool _hasPushed;
    // WO-99 Phase 1: stale heartbeats sent in the current suspension (0 = mod is live).
    private int _staleRun;

    // Ping: maps sent timestamp (ticks) → Stopwatch timestamp at send time
    private readonly ConcurrentDictionary<long, long> _pingsSent = new();

    // WO-98 Phase 1: clock-offset estimator -- relay wall clock minus ours,
    // NTP-shaped over ClockSyncUp/Down (0x39/0x3A, sent on the ping cadence).
    // Running median of the last ClockSamplesKept samples; a single sample
    // is one round trip's worth of asymmetric-latency error, the median of
    // fifteen is not. MEASUREMENT ONLY (docs/WO-98-findings.md s1): nothing
    // consumes it yet. Logged as MP-CLOCK, pushed to the mod for display,
    // and stamped into every agent.log line by TeeTextWriter.
    private readonly object _clockLock = new();
    private readonly List<(double OffsetMs, double RttMs)> _clockSamples = new();
    private const int ClockSamplesKept = 15;
    private double? _clockOffsetMs;
    private double? _clockRttMedianMs;
    private int _clockSampleCount;
    private long _lastClockLogTimestamp;
    /// <summary>WO-98: relay clock minus this machine's clock, ms; null until the first reply.</summary>
    public double? ClockOffsetMs => _clockOffsetMs;

    // Voice: frames captured by VoiceChat are queued here, drained in main loop
    private readonly ConcurrentQueue<byte[]> _voiceQueue = new();
    private VoiceChat? _voice;

    // Combat (WO-4): the channel to KCDMP.dll. Remote damage can only be
    // applied through native code, so this is the one path for it.
    private readonly CombatPipe _combat = new();

    // --- WO-118: the native per-frame puppet write ----------------------------
    //
    // Every inbound NPC sample goes to the DLL as well as to Lua; the mod's
    // bind/hold/config/trace events cross here to the pipe; a 1 Hz heartbeat
    // tells Lua the native writer is alive (without it Lua writes every puppet
    // itself, as before). docs/WO-118-findings.md.
    private NativeNpcFeed? _nativeFeedObj;
    private NativeNpcFeed _nativeFeed => _nativeFeedObj ??= new NativeNpcFeed(_combat);
    private volatile bool _nativeWriteOn = true;      // mirror of mp_npc_native_write
    // WO-118 follow-up: Lua push coalescing for puppets the DLL writes. The
    // bound set holds the names the DLL acknowledged and has not dropped (bind
    // acks, 0x94 drops, Lua's own unbinds; emptied when the native write goes
    // off) -- touched from the event, pipe and processor threads. The per-NPC
    // push state below it is the processor's alone.
    private readonly ConcurrentDictionary<string, byte> _nativeBound = new(StringComparer.Ordinal);
    // At most one Lua push per bound NPC per 200 ms (flags or health changes go
    // at once). kdcmp.lua renders a native puppet's gait TUNE.NPC_NATIVE_LUA_DELAY_S
    // behind (1.2 x this), so its ring never runs dry at the lower rate.
    private readonly NpcLuaCoalescer _npcLua = new(Stopwatch.Frequency / 5);
    private static readonly TimeSpan NativeLuaFlushTick = TimeSpan.FromMilliseconds(50);
    private const int FlushTickType = -1;   // an InFrame that is not a relay frame: flush due Lua pushes
    private bool NpcNativeBound(string npc) => _nativeWriteOn && _nativeBound.ContainsKey(npc);
    private volatile bool _nativeSenderClock = true;  // mirror of mp_npc_senderclock (native side)
    private int _nativeHeartbeatBusy;
    private long _nativeHeartbeats;
    private long _nativeBindsOk, _nativeBindsRefused, _nativeDrops, _nativeHolds;
    private static readonly TimeSpan NativeHeartbeatInterval = TimeSpan.FromSeconds(1);
    // WO-118 Phase 2b: the ghost stream has no seq/sender stamp on the wire; the
    // feed numbers each ghost's samples here and the DLL stamps arrival time.
    private readonly ConcurrentDictionary<byte, ushort> _ghostNativeSeq = new();

    // --- WO-100.5 Phase 2: the local body-state read ------------------------
    //
    // Read once per position push, not per tick, and switched off for the rest
    // of the session after a run of refusals. A DLL that predates 0x09 never
    // answers, and paying a pipe round trip per push forever to re-learn that
    // is the kind of quiet cost that does not show up until a field log is
    // read. One line when it gives up, and the counters say so in MP-ANIM.
    private bool _bodyStateOff;
    private int  _bodyStateMisses;
    private const int BodyStateGiveUpAfter = 20;

    // --- WO-100.5 Phase 3: the discrete action channel ----------------------
    private readonly ActionOutbox       _actionOut  = new();
    private readonly ActionInbox        _actionIn   = new();
    private readonly AttackEdgeDetector _attackEdge = new();

    // WO-99 Phase 0: local-player exclusion + echo memory for the 0x30/0x31
    // NPC damage path (docs/WO-99-findings.md Phase 0). The player identity
    // is re-read on a TTL and forced after a save load / MOD INIT.
    private readonly NpcDamageGuard _dmgGuard = new();
    private DateTime _dmgGuardIdentityAtUtc = DateTime.MinValue;
    private static readonly TimeSpan DmgGuardIdentityTtl = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Refresh the guard's view of the local player's soul (guid + name) from
    /// SoulList/PlayerSoul when the cache is older than the TTL or a caller
    /// has reason to distrust it (a name matched but the guid did not).
    /// </summary>
    private async Task RefreshPlayerIdentityAsync(bool force, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!force && now - _dmgGuardIdentityAtUtc < DmgGuardIdentityTtl) return;
        _dmgGuardIdentityAtUtc = now;
        try
        {
            var (guid, name) = await _transport.ReadPlayerSoulIdentityAsync(ct);
            var before = _dmgGuard.PlayerGuid;
            _dmgGuard.SetLocalPlayer(guid, name);
            if (guid != before || force)
                Console.WriteLine($"[dmgguard] local player soul guid={(guid?.ToString() ?? "?")} name={name ?? "?"}{(force ? " (forced re-read)" : "")}");
        }
        catch (Exception ex) { Console.WriteLine($"[dmgguard] player identity read failed: {ex.Message}"); }
    }

    /// <summary>
    /// Interaction sessions (WO-2). Dice and duelling hang off this rather than
    /// adding their own protocols. Null until connected.
    /// </summary>
    public InteractionClient? Interactions { get; private set; }

    /// <summary>Dice wire protocol (WO-5), relay-authoritative. Null until connected.</summary>
    public DiceClient? Dice { get; private set; }

    // ghostId → display name, from Name packets. Lets an invite prompt say who
    // is asking instead of showing a bare relay id. WO-144: removed at the
    // relay's Disconnect (it never was -- the phantom partner); who is
    // connected is _livePeers (GameBridge.Wo144.cs), not this.
    private readonly ConcurrentDictionary<byte, string> _ghostNames = new();

    // ghostId → CryEngine entity id, from the mod's spawn-time "ghostid"
    // event (WO-46). This is what the native swing path addresses a ghost by;
    // entries go stale when a ghost despawns and are simply overwritten by
    // the next spawn report — a stale id makes the DLL's resolve fail cleanly
    // (Result=false), it cannot touch the wrong actor because entity ids are
    // never reused within a session.
    private readonly ConcurrentDictionary<string, uint> _ghostEntityIds = new();

    // WO-100 Phase 4 item 1 -- the validity counter for a ghost body.
    //
    // A ghost's CryEngine entity id changes when its body is replaced (a save
    // load -> RECONCILE -> fresh spawn; a reconnect; a despawn/respawn). WO-88
    // already used "the entity id changed" to invalidate the appearance sets;
    // this makes the same fact available to events IN FLIGHT. Bumped on every
    // observed id change and on every ghost removal, so an event that names
    // generation N is discarded rather than replayed onto generation N+1.
    //
    // One counter, not the incarnation/epoch/revision triple the WO describes:
    // all three of that triple's causes (death, respawn, reload) produce a new
    // body here and therefore a new entity id, so a second and third field
    // would carry no information this one does not. Stated so the difference
    // from the WO's text is a decision rather than an omission.
    private readonly ConcurrentDictionary<string, int> _ghostBodyGen = new();

    private int GhostGeneration(string ghostId) =>
        _ghostBodyGen.TryGetValue(ghostId, out int g) ? g : 0;

    private void BumpGhostGeneration(string ghostId, string why)
    {
        int now = _ghostBodyGen.AddOrUpdate(ghostId, 1, (_, g) => g + 1);
        Console.WriteLine($"[combatviz] ghost {ghostId} body generation -> {now} ({why})");
    }

    private SwingInbox? _swingInbox;
    private readonly object _swingInboxGate = new();

    /// <summary>
    /// The inbound-swing queue, created on first use because it needs the
    /// session's cancellation token. One per process: the bound is a bound on
    /// pending native calls, and they all contend on the same pipe gate.
    /// </summary>
    private SwingInbox EnsureSwingInbox(CancellationToken ct)
    {
        lock (_swingInboxGate)
        {
            if (_swingInbox is not null) return _swingInbox;
            var inbox = new SwingInbox(
                resolveEntityId:   g => _ghostEntityIds.TryGetValue(g, out uint id) ? id : null,
                currentGeneration: GhostGeneration,
                apply:             (id, spec, c) => _combat.GhostSwingForResultAsync(id, spec, c),
                log:               Console.WriteLine);
            inbox.OnOutcome = o =>
            {
                if (o.Ok) { _stats.SwingsQueued++; return; }
                _stats.SwingsFailed++;
                // An EXPIRED swing must not fall back: the body it described is
                // gone, and playing a cue on the body that replaced it is the
                // wrong animation on the wrong character. Everything else --
                // the DLL absent, the fragment missing on this build, the
                // engine refusing -- still gets the old Lua cue, late but
                // visible, which is what it has always done.
                if (o.Reason == PipeReason.Expired) return;
                // WO-187 C2: a block or dodge row that failed is not a swing -- the swing clip was the wrong move; nothing is shown instead
                if (!o.Entry.LuaFallback)
                {
                    Console.WriteLine($"[combatviz] native block/dodge row for ghost {o.Entry.GhostId} did not apply (reason={new PipeResult(false, o.Reason).ReasonTag}) -- no swing-clip fallback for a defence");
                    return;
                }
                Console.WriteLine($"[combatviz] native swing for ghost {o.Entry.GhostId} did not apply " +
                                  $"(reason={new PipeResult(false, o.Reason).ReasonTag}) -- falling back to the Lua cue");
                _ = ExecLuaAsync($"if KCD2MP_GhostCombat then KCD2MP_GhostCombat(\"{o.Entry.GhostId}\",{Protocol.CombatEventSwing}) end");
            };
            inbox.Start();
            _swingInbox = inbox;
            return inbox;
        }
    }

    // WO-46: the one fragment row native ghost swings play, verbatim from the
    // shipped combat_action_attack.xml (WO-43 pulled it; WO-45 live-verified
    // it renders a full swing). Longsword-tagged because the armed ghost
    // loadout is the longsword preset; a ghost without a drawn weapon renders
    // nothing on this row (also live-verified), which is the correct visual
    // for a peer whose weapon state says sheathed anyway.
    // WO-47: now the fallback -- used when the shipped-table catalog below
    // failed to load or has nothing for the ghost's synced weapon.
    private const string NativeSwingFragmentSpec =
        "FreeAttack, l_longsword+r_longsword+freeGuard+endFreeGuard+slash+attack_heavy";

    // WO-47: per-weapon-class swing rows read from the installed game's own
    // Tables.pak, so a ghost holding the peer's real synced weapon swings with
    // that weapon's real animations instead of always the longsword row.
    // Loaded off the hot path; null (load failed) keeps the WO-46 constant.
    private readonly Task<WeaponSwingCatalog?> _swingCatalog =
        Task.Run(() => WeaponSwingCatalog.TryLoad(Console.WriteLine));

    // WO-47: per-ghost swing counter -- rotates through the several real rows
    // a weapon class ships (slash/stab), so consecutive swings vary.
    private readonly ConcurrentDictionary<byte, int> _ghostSwingIndex = new();

    // WO-49: npcName → local entity id of this world's copy of a puppeted
    // NPC, from the mod's puppet-start "npcid" event (same tostring-hex idiom
    // as _ghostEntityIds). What the native NPC-swing path addresses the local
    // copy by. Same staleness policy as ghosts: a save reload mints new
    // entity ids, the next puppet start re-reports, and a stale id in the
    // window between fails cleanly in the DLL (falls back to the Lua cue).
    private readonly ConcurrentDictionary<string, uint> _npcEntityIds = new();

    // WO-104 Phase 1: replica body name -> the world NPC it stands in for,
    // from the mod's "npc_replica <npc> <replica|->" event. A contested
    // puppet under mp_npc_replica_on is driven through a brainless
    // soul-bound body named kcd2mp_r_<npc> while the real NPC is hidden in
    // place. The DLL's hit sensor reports the struck body's own soul, which
    // REST resolves to the replica's name -- a name the owner cannot
    // resolve and one this agent would otherwise drop as a ghost body
    // (kcd2mp_ prefix). This map turns it back into the NPC's name before
    // the outbound-damage guard and the send. Inbound damage needs nothing:
    // the NPC keeps its name, so 0x31 still lands on the canonical copy.
    private readonly ConcurrentDictionary<string, string> _npcReplicaOrig = new();

    // WO-49: npcName → the LOCAL copy's own equipped item classes, read over
    // the same SoulsByName REST surface the ghost appearance layer uses
    // (proven for spawned souls in WO-10/47; whether world NPCs resolve by
    // entity name is probed live -- an empty read degrades to the WO-46
    // longsword constant, never blocks the swing). Refreshed on each
    // sheathed→drawn transition in the incoming stream.
    private readonly ConcurrentDictionary<string, Guid[]> _npcEquipped = new();
    private readonly ConcurrentDictionary<string, int> _npcSwingIndex = new();
    private readonly ConcurrentDictionary<string, bool> _npcLastDrawn = new();

    // WO-86: NPC death sync. _npcLastDead is the dead bit of the last 0x27
    // packet seen per NPC name (so a 0->1 transition can be told from a body
    // that was already dead on its first packet -- a late-join corpse, which
    // must only freeze, never kill). _npcDeathAppliedUtc dedupes the two
    // inbound death routes (0x31 FATAL and a witnessed 0x27 dead transition)
    // per name; ApplyDeath is idempotent in the DLL anyway, this only saves
    // the REST lookup and keeps the log to one line per death.
    private readonly ConcurrentDictionary<string, bool> _npcLastDead = new();
    private readonly ConcurrentDictionary<string, DateTime> _npcDeathAppliedUtc = new();
    private static readonly TimeSpan NpcDeathDedupeWindow = TimeSpan.FromSeconds(60);
    // Mirror of the mod's mp_npc_deathsync toggle (default on), kept in step
    // by the npc_deathsync event line -- the agent cannot read Lua state back.
    private volatile bool _npcDeathSyncEnabled = true;

    // WO-102 Phase 0: the toggle set. Both start from ClientConfig and flip at
    // runtime from the console (mp_authority_host_on|off, mp_pos_native_on|off)
    // via the wo102_toggle event; the mod mirrors the same two flags. With
    // both false this agent is byte-for-byte 0.23.2 on the wire.
    private volatile bool _hostAuthority = config.HostAuthorityEnabled;
    private volatile bool _posNative     = config.NativePositionEnabled;

    // WO-102 Phase 1: the native position path's own state. Both cadences are
    // measured every tick whatever the toggle says (the log path is free to
    // measure: a seq change is a fresh line), so a session with the native
    // path on yields both distributions on one machine.
    private readonly CadenceStats _cadLog = new(), _cadNative = new();
    private long _lastLogSeq = -1;
    private ulong _lastNativeFrame;
    private LocalState? _lastNative;
    private long _w213LastNativeReadMs;   // WO-213 D.4: the last native read (the reads' pace)
    private int _posNativeMisses;
    private bool _posNativeGaveUp;                 // 20 consecutive refusals: DLL too old / hop unmapped
    private bool _posNativeRefusedByOracle;        // the known-answer check failed: native disagrees with the log line
    private int _oracleBadRun;
    private long _oracleN; private double _oracleSum, _oracleMax;
    private const int    PosNativeGiveUpAfter = 20;
    private const double OracleMaxM = 3.0;         // log sample may lag the frame by ~60 ms+; a horse covers ~0.7 m in that
    private const int    OracleBadRunToRefuse = 20;
    private static readonly TimeSpan CadenceReportInterval = TimeSpan.FromSeconds(30);

    // WO-102.5 Phase 2: the native NPC scan's own state. Same give-up
    // discipline as pos-native (PosNativeGiveUpAfter above): a run of
    // consecutive refusals means an older DLL or an unmapped gEnv hop, not a
    // transient hiccup, so the path disarms itself for the session rather
    // than retrying forever.
    private volatile bool _npcScanNative = config.NpcScanNativeEnabled;
    private int  _npcScanMisses;
    private bool _npcScanGaveUp;
    private const int PosNpcScanGiveUpAfter = 20;
    private static readonly TimeSpan NpcScanInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan NpcScanGhostStaleAfter = TimeSpan.FromSeconds(5);   // an anchor this old is dropped, not used
    // WO-102.5 Phase 3: the mod's authority radius is runtime-adjustable
    // (#KCD2MP_SetAuthorityRadius) and Lua-owned -- the mod announces a
    // change on the event channel ("authority_radius") because this agent
    // cannot read KCD2MP.wo1025 back, mirrored the same way _hostAuthority
    // etc. mirror the wo102_toggle events. Starts at the mod's own default
    // -- WO-103 Phase 1 raised this to 300 m (the maintainer's original
    // target) and removed the upper clamp; the live runbook at 45/90/150m
    // (WO-102.5 findings S6.3) held zero violations and culling kept 150m's
    // streaming cost to 22-of-78, so the two agree before any change.
    private volatile float _npcScanRadiusM = 300.0f;
    // WO-110 R3 (docs/WO-109-audit.md R3). Until 0.26.4 this was a constant
    // 40, applied in the DLL's iterator order, and the comment here claimed
    // the rest "fall back to the live Lua read". They did not: under host
    // authority mp_npc_rescan tracks ONLY pushed names and untracks
    // everything else, so the owner owned at most the first 40 NPCs the
    // engine happened to walk, not the nearest -- roughly half the NPCs
    // inside the streaming radius were never streamed or paused.
    //
    // Now: entries are sorted by distance to the nearest anchor BEFORE the
    // cap, the push is chunked into several KCD2MP_ApplyNativeScan(csv, gen,
    // idx, total) statements (each under ~3 KB, so the cap is no longer
    // forced by HttpGameTransport.MaxBatchChars), and the cap is a runtime
    // setting: mp_npc_track_max <n> in the mod, mirrored here through the
    // npc_track_max event exactly like authority_radius. Default 200: the
    // largest NPC/NPC_Female/Horse count observed inside 150 m of a dense
    // town spot was 76 (WO-109 s4.3) and the 60 m streaming radius holds
    // 45-48, so with distance ordering the STREAMING RADIUS decides
    // coverage, not this number; 200 is also the lower end of the native
    // reply's own byte ceiling (kMaxReplyBytes=8000, ~200-400 entries), and
    // the owner's per-tick state reads cost ~1.5 ms per 100 ms at 78 tracked
    // (WO-103 s5.1), i.e. ~4 ms at 200 -- affordable. mp_preset_legacy sets
    // 40 (the 0.26.4 value; the ordering fix is unconditional).
    private const int    NpcTrackMaxDefault = 200;
    private const int    NpcTrackMaxFloor = 10, NpcTrackMaxCeiling = 400;
    // WO-110: chunks are cut by ENCODED size against the console's measured
    // ~2,100-character ceiling (LuaCommandBudget); the statement wrapper
    // "if KCD2MP_ApplyNativeScan then KCD2MP_ApplyNativeScan(\"...\",g,i,n) end"
    // costs ~90 encoded characters on top of the CSV.
    private const int    NpcScanChunkEncodedBudget = 1500;
    private const int    NpcScanChunkWrapperEncoded = 120;
    private volatile int _npcTrackMax = NpcTrackMaxDefault;
    private uint _npcScanGen;
    private bool _npcScanSkipLogged;   // WO-110 R13: one line per skip/resume transition
    private long _npcScanPushes, _npcScanTruncatedWire, _npcScanNamesTruncated;
    private long _npcScanEmptyRefused;   // WO-110 R12
    private bool _npcScanWasReplyTruncated;   // WO-103 Phase 1: edge-triggered loud log, mirrors npc_scan.cpp's g_wasTruncated

    // WO-102 Phase 5: the request channel. _npcTarget is the nearest owned
    // puppet the mod reports us facing (npc_target event); a COMMIT edge at it
    // becomes an NpcRequest action. The owner correlates each inbound request
    // with the 0x30 damage that follows from the same sender for the same
    // name; the requester correlates its own outbound request with the hit it
    // then sends. Both sides print MP-REQUEST; nothing else acts on it yet.
    private volatile string? _npcTarget;
    private readonly Dictionary<(byte From, string Npc), DateTime> _requestsIn = new();
    private readonly Dictionary<string, DateTime> _requestsOut = new();
    private readonly Dictionary<string, DateTime> _ownedNpcSeenUtc = new();   // names this authority streamed recently
    private long _reqOut, _reqOutResolved, _reqIn, _reqInResolved, _reqInUnresolved, _reqInRefused, _reqOutUnresolved;
    private static readonly TimeSpan RequestResolveWindow = TimeSpan.FromMilliseconds(1500);

    // WO-102 Phase 6: NPC resync. The owner bursts (ordinary NpcStateUp with
    // the RESYNC bit) on the events that already resync world time; a
    // non-owner asks for one over the action channel. Rate-limited so a
    // sleep that both machines notice costs one burst, not two.
    private DateTime _lastResyncBurstUtc = DateTime.MinValue;
    private volatile Stream? _resyncStream;
    private static readonly TimeSpan ResyncBurstMinGap = TimeSpan.FromSeconds(5);
    private long _resyncOut, _resyncBursts, _resyncEmitted, _resyncInPackets, _resyncDeadApplied, _resyncSkipped, _resyncInRequests, _resyncInRefused;
    private static readonly TimeSpan OwnedNpcRecent = TimeSpan.FromSeconds(10);
    private static double NowMs() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    // ghostId → release version, from ReleaseVersion packets (WO-19). Empty
    // for a peer whose Handshake carried none (an old build). Read by
    // VersionIpcServer so the launcher can compare it against this agent's
    // own ReleaseVersionInfo.Current without the wire protocol itself caring.
    private readonly ConcurrentDictionary<byte, string> _ghostReleaseVersions = new();

    // WO-50: one instance for the whole agent process, surviving reconnects —
    // see RunAsync. Null-safe throughout: Discord not running degrades to no
    // presence shown, never to a crash.
    private DiscordPresence? _discordPresence;

    // Appearance (WO-9 armor, WO-10 weapons). Outbound: the local player's
    // item classes as of the last successful send, so the poll loop only
    // sends on an actual change. Armor and weapon classes share this one set
    // -- EquipItem/UnequipItem do not care which map a class came from, so
    // there was no need for a second wire message. Inbound: per ghost, what
    // is currently applied and which classes have ever been created in that
    // ghost's inventory -- tracked here rather than re-read from the game, so
    // applying a diff never needs an extra round trip to ask "what does this
    // ghost have on already".
    private HashSet<Guid>? _lastSentAppearance;
    private readonly ConcurrentDictionary<byte, HashSet<Guid>> _ghostAppearance = new();
    private readonly ConcurrentDictionary<byte, HashSet<Guid>> _ghostKnownItemClasses = new();
    // WO-58: item classes a ghost has proven it will never equip -- a full
    // verify-and-retry schedule ran and the final read still lacked them.
    // Without this, the failed class is dropped from `applied`, the next
    // appearance heartbeat re-diffs it right back in, and the cycle repeats
    // forever: the 2026-08-25 session shows the same 9 classes 404-ing
    // through equip retries every ~30 s on BOTH machines for the entire
    // session -- constant REST traffic into the game's main thread for
    // items that will never take. One failed schedule is the retry budget.
    //
    // WO-59: entries now carry an expiry (value = UTC time the entry stops
    // suppressing) instead of living for the whole ghost lifetime. A
    // lifetime blacklist turned any transient failure -- game busy at the
    // 800 ms REST timeout, a menu open, a slot exclusivity that resolves
    // when the peer changes outfit again -- into "this player's clothing
    // never updates again until reconnect", which is exactly the shape of
    // the one-way clothing reports. Ten minutes keeps ~95% of WO-58's
    // churn reduction (one 10 s retry cycle per item per 10 min instead of
    // one every 30 s) while letting legitimate changes heal.
    private readonly ConcurrentDictionary<byte, Dictionary<Guid, DateTime>> _ghostNeverEquips = new();

    /// <summary>How long one exhausted verify schedule suppresses an item class for a ghost.</summary>
    private static readonly TimeSpan NeverEquipTtl = TimeSpan.FromMinutes(10);
    // WO-135: the newest outfit per avatar, one apply at a time, and the classes the
    // game refused for the CURRENT outfit (cleared when it changes).
    private readonly ConcurrentDictionary<byte, Guid[]> _ghostWantedAppearance = new();
    private readonly ConcurrentDictionary<byte, SemaphoreSlim> _ghostApplyGate = new();
    private readonly ConcurrentDictionary<byte, Wo135Rules.Unwearable> _ghostUnwearable = new();

    // WO-59: one-shot log latch for the local equipped-set read failing
    // (see AppearanceLoopAsync) -- a busy game times out for minutes and a
    // per-poll line would flood the agent log.
    private bool _appearanceReadDown;
    private int _appearanceReadFails;   // WO-153 3: consecutive failed equipped-set reads

    // Set by the "appearance_sync" game event (mp_sync_appearance console
    // command) to force the next poll to send unconditionally, bypassing the
    // change check -- the honest floor for a tester who does not want to wait
    // for the poll interval or the heartbeat.
    private volatile bool _forceAppearanceResync;

    // WO-17 reactive aggro. Set by the "aggro_toggle" game event
    // (mp_enable_aggro console command) -- the mod's own runtime trigger for
    // rttr::set_ghost_faction_hostile, replacing WO-16's hand-written
    // kcdmp-faction.txt research file. Off by default: every connected ghost
    // keeps today's exact behaviour unless a player explicitly opts in on
    // their own client.
    private bool _aggroEnabled;

    // WO-68: mirrors the mod's KCD2MP.ghostIsolate, which defaults to ON, so
    // this defaults to ON too -- a client that never sees an "isolate" event
    // (mod older than this build, or the toggle simply never touched) still
    // isolates, which is the shipped default on both sides. The Lua half owns
    // the switch; this is only the native half's copy of it.
    private bool _ghostIsolate = true;

    // A ghost's own Soul.Guid, read once via the debug REST API and cached
    // for its lifetime -- it does not change, and re-reading it on every
    // damage event would add a round trip to the hot path. Invalidated on
    // Disconnect alongside the other per-ghost caches.
    private readonly ConcurrentDictionary<byte, Guid> _ghostSoulGuidCache = new();

    // How long a ghost stays attached to the hostile faction after the most
    // recent combat event involving it, before the sweep in the main tick
    // loop detaches it back to normal. Refreshed on every qualifying event,
    // so a sustained fight keeps it attached continuously rather than
    // flapping attach/detach every few seconds.
    private static readonly TimeSpan AggroHoldDuration = TimeSpan.FromSeconds(20);
    private readonly ConcurrentDictionary<byte, DateTime> _ghostHostileUntilUtc = new();

    // The only channel to KCDMP_launcher's dice window -- see DiceIpcServer.
    private DiceIpcServer? _diceIpcServer;

    // WO-19. The launcher's channel to this agent's release-version state --
    // there is no other one (WO-6 deleted the only prior launcher<->agent
    // link; DiceIpcServer above survives strictly as a headless test surface,
    // deliberately unwired on the launcher side, see its own doc comment). A
    // second small HttpListener rather than repurposing DiceIpcServer, so that
    // one keeps meaning exactly what its comment says.
    private VersionIpcServer? _versionIpcServer;

    // Local menu state (WO-11 detection, WO-13 semantics). Two independent
    // sources OR'd into one reported state -- automatic detection (the tail
    // transport's PauseStateChanged, log-marker driven) and the manual
    // mp_slow_time override, so either alone is enough to report "in a menu",
    // and only a transition of the OR'd result sends a packet.
    //
    // There is deliberately no remote-side state here any more. WO-11 tracked
    // which peers were paused so it could slow this client's own t_scale;
    // WO-13 retired that outright -- see ApplyPeerPauseAsync.
    private bool _localAutoPaused;
    private bool _localManualPaused;
    private byte? _lastSentPauseState;   // WO-138: the reasons byte last sent (0 = running)
    private readonly SemaphoreSlim _pauseSendLock = new(1, 1);

    // WO-13 Phase 1. Script.SetTimer is frozen for the whole duration of a
    // local menu (WO-12 s0.3), which stops KCD2MP_InterpTick and leaves every
    // other player's ghost standing still on this player's own screen. While
    // the local menu state is active this pumps the tick in from outside,
    // which keeps working because ExecuteString-driven Lua still executes
    // with a menu open (WO-12 s0.4).
    private CancellationTokenSource? _interpPumpCts;
    private readonly object _interpPumpLock = new();

    // ---- Time-skip sync (WO-38 Phase 1) ----

    // Local skip state, driven by the tail transport's SkipTimeStateChanged
    // (the AfterSkipTime marker edges). Log-tail only, like pause detection:
    // under HttpGameTransport the event never fires and only the clock-jump
    // watcher below still contributes.
    private bool _localSkipActive;

    // WO-39 Phase 8: latest BedTrigger-proximity report from the mod's 1 Hz
    // poll ("bed_near" event line). Read at skip start to pick sleep vs wait.
    private volatile bool _nearBed;

    // Set when our own skip's end marker fires: the next time_now event from
    // the mod carries the resulting clock and becomes our TimeSkipUp(done).
    private bool _awaitSkipDoneTime;
    private byte _localSkipKind = Protocol.TimeSkipKindUnknown;

    // A peer's skip that resolved while our own was still resolving. Applied
    // once our own skip ends (SetWorldTime mid-skip is untested); only the
    // highest target is kept -- applying is forward-only anyway.
    private (byte SourceId, byte Kind, uint WorldTime, bool Quiet, DateTime ReceivedUtc)? _pendingTimeSkip;   // WO-207 C.3: when it arrived
    private readonly object _timeSkipLock = new();

    // Clock-jump watcher: the fallback detector for time advances that emit
    // no AfterSkipTime marker (fast travel's sped-up clock was never
    // confirmed to). The mod reports Calendar.GetWorldTime() on a slow
    // cadence; a jump far beyond what the elapsed real time can explain is a
    // skip in effect. A jump is only reported once its rate settles back to
    // normal, so one fast travel is one packet, not one per poll.
    private uint? _lastPolledWorldTime;
    private DateTime _lastPollUtc;
    private bool _fastAdvanceActive;
    private uint _fastAdvanceStartTime;
    private DateTime _suppressJumpUntilUtc = DateTime.MinValue;

    // WO-40 Phase 4: reload detection. A save load is the fourth clock-change
    // trigger, and the only backward one -- the 2026-08-18 session captured a
    // reload leaving PA ~24.5 game-hours behind PB with nothing ever
    // converging (backward writes are engine-ignored, so PB could never
    // apply PA's post-reload broadcast). Convergence is therefore forward and
    // ours: on a detected backward jump, this client fast-forwards ITSELF to
    // the best-known session clock. Solo reloads are left alone.
    private readonly ConcurrentDictionary<byte, DateTime> _peerLastSeenUtc = new();
    private uint _peerWorldTime;               // last clock any peer reported (TimeSkipDown)
    private DateTime _peerWorldTimeUtc = DateTime.MinValue;

    // WO-90 story progress. The mod had no notion of where either player was
    // in the campaign; these three fields are all of it. _localObjective is
    // the last quest+objective key this client crossed, _peerObjective is the
    // same per peer, and _storyDivergenceTold stops the same "you are at
    // different points" line being repeated for an unchanged pair. Reporting
    // only -- nothing in this class gates on them, deliberately (the marker
    // is a checkpoint-coarse clock; see StoryBeat's class notes).
    //
    // WO-96 amends the last sentence: the divergence signal now DOES gate one
    // thing -- the Shared Quests readiness prompt / WAITING_FOR_PEER status in
    // the mod (SendQuestDivergence). It still gates no NPC, movement or input
    // behaviour, and the mod side is informational plus an opt-in F11.
    private string? _localObjective;
    private readonly ConcurrentDictionary<byte, string> _peerObjective = new();
    private readonly ConcurrentDictionary<byte, string> _storyDivergenceTold = new();
    // WO-96: the last marker this client and each peer were BOTH on. When the
    // pair then differs, whichever side still sits on it is the one behind --
    // the markers themselves carry no order, so this is the only ordering the
    // agent can give without a registry. Reset on convergence to the new
    // shared marker; absent for a peer that has never agreed with us.
    private readonly ConcurrentDictionary<byte, string> _lastSharedObjective = new();
    private Func<byte, string, Task>? _sendStoryBeat;

    // WO-96 Phase 2: story fingerprints. After each own marker the engine has
    // just written an autosave; the agent finds it, reads the ConceptState
    // tree and sends the current quest's objective states (kind 5). A peer's
    // fingerprint is compared against OUR newest save's states for THAT quest
    // -- the save holds every started quest -- and the objective-level gap is
    // told to the mod. Read-only throughout; nothing writes a save or a node.
    private string? _savesRoot;                                        // <user folder>\saves
    private string? _latestSavePath;                                   // newest save this agent has parsed
    private DateTime _latestSaveWriteUtc = DateTime.MinValue;
    private System.Xml.XmlDocument? _latestConcept;                    // its ConceptState tree
    private readonly object _saveLock = new();
    private readonly ConcurrentDictionary<byte, string> _peerFingerprint = new();   // ghostId -> last kind-5 text
    private readonly ConcurrentDictionary<byte, string> _peerGapTold = new();       // ghostId -> last gap key told to the mod
    private readonly ConcurrentDictionary<byte, bool> _peerRegistryMismatchTold = new();
    private int _fingerprintSeq;

    // WO-94 Shared Quests. The agent is a relay between the mod's proximity
    // detector and the peer's prompt; the decisions that matter (is this a
    // registered beat, fire or not) are the mod's and the player's. What the
    // agent adds: "do the two objectives differ" (only it knows both), the
    // level and quest pushes, and the hazard tags on its own log lines.
    private string? _localLevel;                       // lowercase, from "Loading level"
    private string? _localQuest;                       // lowercase quest from our marker (null = side content / unknown)
    private readonly ConcurrentDictionary<byte, string> _peerApproach = new();   // ghostId -> last approach path
    private readonly ConcurrentDictionary<byte, (float X, float Y, float Z, DateTime AtUtc)> _ghostLastPos = new();
    private readonly ConcurrentDictionary<byte, float> _ghostLastYaw = new();   // WO-171 M: the partner's streamed yaw (radians), for the map marker's facing
    private readonly ConcurrentDictionary<byte, (string Beat, DateTime AtUtc)> _peerCatchup = new();
    private (string Beat, DateTime AtUtc)? _localCatchup;

    // WO-98 Phase 5: cutscene state -- ours (from the tail's CutsceneEdge) and
    // each peer's (StoryBeat kind 6). Logged as MP-CUTSCENE on both sides with
    // the other side's state; handed to the mod so the readiness prompt is
    // held while a cutscene plays. Nothing is gated or aligned on it yet.
    private bool _localCutsceneActive;
    private string _localCutsceneName = "";
    private readonly ConcurrentDictionary<byte, (bool Active, string Type, string Name)> _peerCutscene = new();

    // WO-98 Phase 7: standing divergences are re-pushed to the mod when its
    // Lua was reborn (MOD INIT seen by the tail) or on a slow heartbeat --
    // not on every 2.5 s re-arm, which produced ~50 identical
    // QUEST-DIVERGENCE lines per side in the 2026-09-15 logs.
    private volatile bool _questRepushDue;
    private static readonly TimeSpan QuestRepushHeartbeat = TimeSpan.FromSeconds(60);
    // WO-99 Phase 4: MP-SUMMARY only ever printed on a clean disconnect, and
    // 2026-09-16 ended with both agents killed under the launcher (last lines
    // are pings). A periodic snapshot makes the block exist however the
    // session ends; counters are cumulative, so the last one is the summary.
    private static readonly TimeSpan SummaryHeartbeat = TimeSpan.FromSeconds(300);

    // WO-98 Phase 6: per-connection counters behind the MP-SUMMARY block and
    // the MP-GHOSTPKT aggregate. KCDMP_LOG_LEVEL=verbose adds a raw
    // MP-GHOSTPKT line per packet (the smoothing work's tuning data);
    // the default is the 10 s aggregate only.
    private SessionCounters _stats = new();
    private static readonly bool VerboseLog =
        string.Equals(Environment.GetEnvironmentVariable("KCDMP_LOG_LEVEL"), "verbose", StringComparison.OrdinalIgnoreCase);

    private sealed class SessionCounters
    {
        public long Pongs, SwingsSent, SwingsRecv, SwingsQueued, SwingsFailed, SwingsNoEntity,
                    DmgOut, DmgOutFatal, DmgIn, DmgInApplied, DmgInFailed, DmgOutDropped, DmgInRefused,
                    NpcStateOut, NpcClaimOut, NpcDragOut, StoryDivergencesPushed,
                    CutsceneLocalEdges, CutscenePeerEdges, GhostPackets, PosStaleOut, GhostStaleIn;
        public double RttMin = double.PositiveInfinity, RttMax, RttSum;
        public readonly long StartedTs = Stopwatch.GetTimestamp();
        public readonly long StartedLines = TeeTextWriter.LinesWritten;

        private sealed class GhostAgg
        {
            public long N, Snaps, WinN, WinSnaps, LastTs, WinStartTs, Stale, WinStale;
            public double IaSum, IaMax, DSum, DMax, WinIaSum, WinIaMax, WinDSum, WinDMax;
            public float X, Y, Z;
            // WO-100.5 Phase 2: the continuous body-state channel, per peer.
            public long BodyN;
            public BodyState LastBody;
            public bool HaveBody;
            public long PaceChanges, DirChanges, StanceChanges;
        }

        /// <summary>WO-100.5: peers that set the BODYSTATE flag but sent a short packet. Should be 0.</summary>
        public long BodyStateShortPackets;
        private readonly object _g = new();
        private readonly Dictionary<byte, GhostAgg> _ghosts = new();

        public void OnPong(int ms)
        {
            lock (_g) { Pongs++; RttSum += ms; if (ms < RttMin) RttMin = ms; if (ms > RttMax) RttMax = ms; }
        }

        /// <summary>One inbound Ghost packet: inter-arrival and position delta, windowed per 10 s.</summary>
        public string? OnGhostPacket(byte id, float x, float y, float z, bool stale, out string? raw)
        {
            long now = Stopwatch.GetTimestamp();
            raw = null;
            lock (_g)
            {
                GhostPackets++;
                if (stale) GhostStaleIn++;
                if (!_ghosts.TryGetValue(id, out var g))
                {
                    _ghosts[id] = new GhostAgg { LastTs = now, WinStartTs = now, X = x, Y = y, Z = z };
                    return null;
                }
                double ia = (now - g.LastTs) * 1000.0 / Stopwatch.Frequency;
                double d = Math.Sqrt((x - g.X) * (x - g.X) + (y - g.Y) * (y - g.Y) + (z - g.Z) * (z - g.Z));
                g.LastTs = now; g.X = x; g.Y = y; g.Z = z;
                g.N++; g.IaSum += ia; if (ia > g.IaMax) g.IaMax = ia; g.DSum += d; if (d > g.DMax) g.DMax = d; if (d > 5.0) g.Snaps++;
                g.WinN++; g.WinIaSum += ia; if (ia > g.WinIaMax) g.WinIaMax = ia; g.WinDSum += d; if (d > g.WinDMax) g.WinDMax = d; if (d > 5.0) g.WinSnaps++;
                if (stale) { g.Stale++; g.WinStale++; }
                if (VerboseLog)
                    raw = FormattableString.Invariant($"MP-GHOSTPKT-RAW ghost={id} ia_ms={ia:F1} d_m={d:F3} snap={(d > 5.0 ? 1 : 0)} stale={(stale ? 1 : 0)}");
                if (now - g.WinStartTs < Stopwatch.Frequency * 10) return null;
                string line = FormattableString.Invariant(
                    $"MP-GHOSTPKT ghost={id} n={g.WinN} ia_mean_ms={g.WinIaSum / g.WinN:F1} ia_max_ms={g.WinIaMax:F1} d_mean_m={g.WinDSum / g.WinN:F2} d_max_m={g.WinDMax:F2} snaps={g.WinSnaps} stale={g.WinStale}");
                g.WinN = 0; g.WinSnaps = 0; g.WinIaSum = 0; g.WinIaMax = 0; g.WinDSum = 0; g.WinDMax = 0; g.WinStale = 0; g.WinStartTs = now;
                return line;
            }
        }

        /// <summary>
        /// WO-100.5 Phase 2: one inbound body-state reading. Counts transitions
        /// rather than samples, because the tags are stable continuous state
        /// (WO-100 S10.2) -- "how many times did the pace change" is the
        /// interesting number and "how many packets carried a pace" is not.
        /// </summary>
        public void OnBodyState(byte id, BodyState b)
        {
            lock (_g)
            {
                if (!_ghosts.TryGetValue(id, out var g)) { _ghosts[id] = g = new GhostAgg(); }
                g.BodyN++;
                if (g.HaveBody)
                {
                    if (g.LastBody.Pace   != b.Pace)   g.PaceChanges++;
                    if (g.LastBody.Dir    != b.Dir)    g.DirChanges++;
                    if (g.LastBody.Stance != b.Stance) g.StanceChanges++;
                }
                g.LastBody = b; g.HaveBody = true;
            }
        }

        /// <summary>WO-100.5 Phase 2: the MP-ANIM summary lines.</summary>
        public IEnumerable<string> BodyStateSummaryLines()
        {
            lock (_g)
            {
                if (BodyStateShortPackets > 0)
                    yield return FormattableString.Invariant(
                        $"MP-ANIM section=inbound short_packets={BodyStateShortPackets}");
                foreach (var kv in _ghosts)
                {
                    var g = kv.Value;
                    if (g.BodyN == 0) continue;
                    yield return FormattableString.Invariant(
                        $"MP-ANIM section=ghost ghost={kv.Key} samples={g.BodyN} pace_changes={g.PaceChanges} dir_changes={g.DirChanges} stance_changes={g.StanceChanges} last_pace={g.LastBody.Pace} last_dir={g.LastBody.Dir} last_stance={g.LastBody.Stance} last_anim_speed={g.LastBody.AnimSpeed:F2}");
                }
            }
        }

        public IEnumerable<string> GhostSummaryLines()
        {
            lock (_g)
            {
                foreach (var kv in _ghosts)
                {
                    var g = kv.Value;
                    if (g.N == 0) continue;
                    yield return FormattableString.Invariant(
                        $"MP-SUMMARY section=ghost ghost={kv.Key} packets={g.N} ia_mean_ms={g.IaSum / g.N:F1} ia_max_ms={g.IaMax:F1} d_mean_m={g.DSum / g.N:F2} d_max_m={g.DMax:F2} snaps={g.Snaps} stale={g.Stale}");
                }
            }
        }
    }

    /// <summary>
    /// WO-98 Phase 6: the per-connection summary block, one structured line
    /// per channel, printed when the relay connection ends. Most of WO-98's
    /// analysis was counting things by hand; this is the mod counting them.
    /// </summary>
    private void PrintSessionSummary(string reason)
    {
        var s = _stats;
        double secs = Math.Max(0.001, (Stopwatch.GetTimestamp() - s.StartedTs) / (double)Stopwatch.Frequency);
        long lines = TeeTextWriter.LinesWritten - s.StartedLines;
        string off = _clockOffsetMs is double o ? o.ToString("F1", CultureInfo.InvariantCulture) : "?";
        string rttm = _clockRttMedianMs is double r ? r.ToString("F1", CultureInfo.InvariantCulture) : "?";
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=session reason={reason} duration_s={secs:F0} agent_lines={lines} agent_lines_per_s={lines / secs:F2} clock_offset_ms={off} clock_rtt_ms={rttm} clock_samples={_clockSampleCount}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=ping pongs={s.Pongs} rtt_min_ms={(s.Pongs > 0 ? s.RttMin : 0):F0} rtt_avg_ms={(s.Pongs > 0 ? s.RttSum / s.Pongs : 0):F1} rtt_max_ms={s.RttMax:F0}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=position stale_out={s.PosStaleOut} ghost_stale_in={s.GhostStaleIn}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=swings sent={s.SwingsSent} recv={s.SwingsRecv} queued={s.SwingsQueued} failed={s.SwingsFailed} no_entity={s.SwingsNoEntity}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=damage out={s.DmgOut} out_fatal={s.DmgOutFatal} out_dropped={s.DmgOutDropped} in={s.DmgIn} in_applied={s.DmgInApplied} in_failed={s.DmgInFailed} in_refused={s.DmgInRefused} authority={(_isDamageAuthority ? 1 : 0)}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=npc state_out={s.NpcStateOut} claim_out={s.NpcClaimOut} drag_out={s.NpcDragOut}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=wo102 authority_host={(_hostAuthority ? 1 : 0)} pos_native={(_posNative ? 1 : 0)} pos_native_gave_up={(_posNativeGaveUp ? 1 : 0)} pos_native_oracle_refused={(_posNativeRefusedByOracle ? 1 : 0)} native_reads={_combat.LocalStateReads} native_refused={_combat.LocalStateRefused} authority={(_isDamageAuthority ? 1 : 0)}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=wo1025 npc_scan_native={(_npcScanNative ? 1 : 0)} npc_scan_gave_up={(_npcScanGaveUp ? 1 : 0)} npc_scan_reads={_combat.NpcScanReads} npc_scan_refused={_combat.NpcScanRefused} npc_scan_pushes={_npcScanPushes} npc_scan_wire_truncated={_npcScanTruncatedWire} npc_scan_names_truncated={_npcScanNamesTruncated}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-REQUEST section=summary out={_reqOut} out_resolved={_reqOutResolved} out_unresolved={_reqOutUnresolved} in={_reqIn} in_resolved={_reqInResolved} in_unresolved={_reqInUnresolved} in_refused={_reqInRefused}"));
        Console.WriteLine(FormattableString.Invariant(
            $"MP-NPCRESYNC section=summary requests_out={_resyncOut} requests_in={_resyncInRequests} requests_refused={_resyncInRefused} bursts={_resyncBursts} emitted={_resyncEmitted} in_packets={_resyncInPackets} dead_applied={_resyncDeadApplied} skipped={_resyncSkipped}"));
        if (_cadLog.Summary("log") is string cl) Console.WriteLine(cl);
        if (_cadNative.Summary("native") is string cn) Console.WriteLine(cn);
        Console.WriteLine(FormattableString.Invariant(
            $"MP-SUMMARY section=story divergences_pushed={s.StoryDivergencesPushed} cutscene_local_edges={s.CutsceneLocalEdges} cutscene_peer_edges={s.CutscenePeerEdges} ghost_packets={s.GhostPackets}"));
        if (_swingInbox is { } inbox) Console.WriteLine(inbox.SummaryLine());
        foreach (var line in s.GhostSummaryLines()) Console.WriteLine(line);
        // WO-100.5 Phase 2: the MP-ANIM channel. Outbound first (did we read
        // anything at all), then per-peer inbound.
        Console.WriteLine(FormattableString.Invariant(
            $"MP-ANIM section=outbound reads={_combat.BodyStateReads} refused={_combat.BodyStateRefused} unknown_tags={_combat.BodyStateUnknownTags} disabled={(_bodyStateOff ? 1 : 0)}"));
        foreach (var line in s.BodyStateSummaryLines()) Console.WriteLine(line);
        Console.WriteLine(_actionIn.SummaryLine());
        Console.WriteLine(FormattableString.Invariant(
            $"MP-ACTION section=outbound sent={_actionOut.Sent} gen={_actionOut.Gen}"));
        _ = ExecLuaAsync($"if KCD2MP_LogSummary then KCD2MP_LogSummary(\"{reason}\") end");
    }

    private static bool IsPlainToken(string s)
    {
        if (s.Length == 0 || s.Length > 64) return false;
        foreach (char c in s) if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-')) return false;
        return true;
    }

    /// <summary>WO-98 Phase 5: a Rendered/Ingame cutscene edge on this machine.</summary>
    private void OnLocalCutsceneEdge(bool active, string type, string name)
    {
        // WO-151 3.4: the end edge is the engine's release (ReleaseScene / Interrupt, Wo151OnSceneStage), not the
        // content's end: the end positioning runs after it (41-60 s of a black joiner in the field read as free)
        if (!active && _w151SceneGuard) return;
        ApplyLocalCutsceneEdge(active, type, name);
    }

    private void ApplyLocalCutsceneEdge(bool active, string type, string name)
    {
        // WO-99 Phase 4: Fader/Text/SkipTime are logged (acted=0) and nothing
        // else -- no peer beat, no prompt hold. Only Rendered/Ingame act.
        bool acts = type is "Rendered" or "Ingame";
        string peers = string.Join(",", _peerCutscene.Select(kv => $"{kv.Key}:{(kv.Value.Active ? 1 : 0)}"));
        _stats.CutsceneLocalEdges++;
        if (!acts)
        {
            Console.WriteLine($"MP-CUTSCENE side=local state={(active ? "start" : "end")} type={type} name={name} peers={(peers.Length == 0 ? "-" : peers)} acted=0");
            // WO-144 3.2: the dice game's own fader (dice_preMinigameFader): a minigame follows the conversation
            if (active && type == "Fader" && name.Contains("minigame", StringComparison.OrdinalIgnoreCase))
                _ = ExecLuaAsync($"if KCD2MP_W137MinigameAhead then KCD2MP_W137MinigameAhead(\"{EscapeLua(name)}\") end");
            return;
        }
        _localCutsceneActive = active;
        _localCutsceneName = active ? name : "";
        Console.WriteLine($"MP-CUTSCENE side=local state={(active ? "start" : "end")} type={type} name={name} peers={(peers.Length == 0 ? "-" : peers)} acted=1");
        string text = $"{(active ? "start" : "end")} {type} {name}";
        if (text.Length > Protocol.MaxStoryBeatTextLen) text = text[..Protocol.MaxStoryBeatTextLen];
        _ = _sendStoryBeat?.Invoke(Protocol.StoryBeatKindCutscene, text);
        _ = ExecLuaAsync($"if KCD2MP_SetCutscene then KCD2MP_SetCutscene({(active ? "true" : "false")}, \"{EscapeLua(name)}\") end");
    }

    /// <summary>WO-98 Phase 7: the mod's Lua was reborn; re-push standing state on the next re-arm.</summary>
    private void OnModInitDetected()
    {
        _questRepushDue = true;
        _w133PushDue = true;                       // WO-133: the shared-world quest gate, too
        _dmgGuard.InvalidatePlayerGuid();          // WO-99 Phase 0
        _dmgGuardIdentityAtUtc = DateTime.MinValue;
        _ = Wo154PushVoiceStateAsync("mod init");  // WO-154: the mod menu's voice switch shows the state again
        Console.WriteLine("[quest] mod Lua (re)initialised -- standing divergences will be re-pushed on the next re-arm");
    }
    private static readonly TimeSpan CatchupWindow = TimeSpan.FromSeconds(120);   // mirrors KCD2MP.quest.windowS

    /// <summary>
    /// WO-94: "" outside any catch-up window, else the distinct hazard tag
    /// naming the beat, who fired it (here or a peer) and how long ago.
    /// Appended to the agent's own death / clock / cutscene / teleport lines.
    /// </summary>
    private string CatchupTag()
    {
        var now = DateTime.UtcNow;
        if (_localCatchup is { } lc && now - lc.AtUtc < CatchupWindow)
            return StoryBeat.CatchupHazardTag(lc.Beat, "us", "here", now - lc.AtUtc);
        (string Beat, DateTime AtUtc)? best = null; byte bestId = 0;
        foreach (var kv in _peerCatchup)
            if (now - kv.Value.AtUtc < CatchupWindow && (best is null || kv.Value.AtUtc > best.Value.AtUtc)) { best = kv.Value; bestId = kv.Key; }
        if (best is null) return string.Empty;
        string who = _ghostNames.TryGetValue(bestId, out var n) ? n : $"player {bestId}";
        return StoryBeat.CatchupHazardTag(best.Value.Beat, who, "by a peer", now - best.Value.AtUtc);
    }

    // WO-88 finding 4: a reload convergence is no longer one fire-and-forget
    // ExecuteString. The target stays outstanding until a world-clock reading
    // proves the write landed (or the window closes), and every reading in
    // between re-sends it. Field instance: host reload #5 (2026-09-12
    // 17:16:13) logged "converging forward to session clock 584692" and no
    // ApplyTimeSkip ever appeared in kcd.log -- the batch flush met the
    // post-load REST outage and was dropped silently; the host then ran
    // 15,808 game-seconds behind until the joiner waited manually.
    private uint? _reloadConvergeTarget;
    private DateTime _reloadConvergeDeadlineUtc = DateTime.MinValue;
    private static readonly TimeSpan ReloadConvergeWindow = TimeSpan.FromSeconds(120);

    // WO-88 finding 4 (secondary): re-announce our clock to the session on a
    // slow cadence, not only at connect / new peer. Every receiver applies
    // forward-only and ignores a report within natural skew
    // (ReloadReconcile.QuietSyncWorthApplying), so this converges the session
    // onto one clock instead of each reloader chasing a stale private one.
    private static readonly TimeSpan TimeAnnounceInterval = TimeSpan.FromSeconds(60);

    // WO-88 finding 2: the outfit each peer last sent, kept so a respawned
    // ghost body (local save load -> RECONCILE -> fresh entity in its spawn
    // preset) can be dressed again immediately instead of waiting for a
    // heartbeat that diffs to nothing against the stale applied set.
    private readonly ConcurrentDictionary<byte, Guid[]> _ghostLastAppearance = new();
    /// <summary>Game-seconds per real second (WO-38 live: ratio 15, confirmed exactly).</summary>
    private const double WorldTimeRatio = 15.0;

    /// <summary>How often the mod is asked for the world clock.</summary>
    private static readonly TimeSpan TimePollInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How many game-seconds beyond the plausible natural advance between two
    /// polls counts as a jump. KCD2's default world-time ratio is ~15 (one
    /// real second is ~15 game seconds), so ~10 s of real time advances the
    /// clock ~150 s naturally; the allowance below is several times that.
    /// </summary>
    private const uint TimeJumpThresholdSeconds = 900;

    // Reassigned per connection, same idiom as _sendPauseIfChanged.
    private Func<byte, byte, uint, Task>? _sendTimeSkip;

    // WO-59: when true, the next world-time reading is also announced to the
    // session as a TimeSkipPhaseSync -- set at connect and whenever a new
    // peer's ghost first appears, so clocks converge without anyone sleeping.
    // Volatile: set from the receive loop, consumed on the position loop.
    private volatile bool _timeSyncPending;

    // ---- Horse identity (WO-38 Phase 5) ----
    // Carries one horse_info event line from the mod onto the wire as a
    // HorseInfoUp (0x2A). Reassigned per connection like _sendNpcState.
    private Func<string, Task>? _sendHorseInfo;

    // ---- Combat visibility (WO-39 Phase 1) ----
    // Carries one combat event line from the mod onto the wire as a
    // CombatEventUp (0x2C). Reassigned per connection like _sendHorseInfo.
    private Func<byte, ushort, Task>? _sendCombatEvent;   // WO-99 Phase 4: (event, sid)

    // ---- Per-entity NPC authority (WO-39 Phase 2) ----
    // Same wire packet as _sendNpcState but flagged as a claim emission, so
    // the agent's authority gate is skipped (a non-authority claims a body
    // by sending state for it; the relay arbitrates).
    private Func<string, float, float, float, float, float, byte, Task>? _sendNpcDrag;

    // WO-86: the mod's npc_death event line onto the wire as a zero-delta 0x30
    // with the FATAL bit. Reassigned per connection like _sendNpcState.
    private Func<string, Task>? _sendNpcDeath;

    // ---- Dropped-item sync (WO-48) ----
    // Both reassigned per connection like _sendCombatEvent. Drop takes the
    // prebuilt 0x32 payload because the heartbeat resends it verbatim.
    private Func<byte[], Task>? _sendItemDrop;
    private Func<uint, Task>? _sendItemClaim;

    // This agent's own still-unclaimed drops: dropId -> the exact 0x32
    // payload sent, re-broadcast every ItemDropHeartbeatSeconds so a late
    // joiner converges (the relay replays nothing; receivers dedupe by
    // dropId). An entry leaves on the drop's ItemClaimDown echo -- whoever
    // claimed it -- and the whole map clears on disconnect: dropIds are
    // minted per connection and a re-minted broadcast after reconnect would
    // duplicate the item on every peer that kept the old one.
    private readonly ConcurrentDictionary<uint, byte[]> _myOpenDrops = new();
    private static readonly TimeSpan ItemDropHeartbeatInterval = TimeSpan.FromSeconds(30);
    /// <summary>WO-113: SetSession heartbeat to the DLL; graves re-announced every 6th (30 s).</summary>
    private static readonly TimeSpan RespawnHeartbeatInterval = TimeSpan.FromSeconds(Protocol.GraveHeartbeatSeconds / 6.0);

    // Relay-assigned ghost id of THIS client, from the connect Ack. The
    // receive loop needs it to tell the mod whether an ItemClaimDown echo
    // means "you won" (claimer == us) or "you lost, roll back".
    private byte _myGhostId;

    // ---- Shared player combat (WO-28) ----

    // Flow A outbound: the last health/stamina actually put on the wire, plus
    // when. Both are needed because the send rule is "changed materially OR the
    // heartbeat is due" -- a peer who joins mid-session has missed every change
    // and would otherwise render no health at all until this player next gets
    // hit, exactly as for appearance.
    private float? _lastSentHealth, _lastSentStamina;
    private byte _lastSentVitalFlags;
    private DateTime _lastPlayerStateSentUtc = DateTime.MinValue;

    // Flow C: latched on the emitter reporting death, cleared when it reports
    // the player alive again (which is what a completed save reload looks like
    // from here). The latch is what makes PlayerDeathUp idempotent at the
    // source -- the emitter reports "dead" at ~50 Hz for as long as the death
    // screen is up, and every one of those must not be a packet.
    private bool _sentDeathForThisLife;

    // WO-113: death without Game Over. The DLL floors the player at 1 hp and
    // runs its own respawn; while it does, this is true and 0x1F carries flags
    // bit 0 (unconscious) -- never 0x23, whose receiver clears the death tag on
    // the next vitals packet that reads health > 0, and a downed player reads 1.0.
    private volatile bool _localDowned;
    private volatile byte _localDownedKind;
    private int _respawnHeartbeats;   // counts RespawnHeartbeatInterval ticks; graves re-announced every 6th

    // Rule 2. Set from a CombatRole (0x25) packet; false until the relay says
    // otherwise, so a client that was never told cannot assume it holds
    // authority. Mirrored into the mod (KCD2MP_SetHitSensor) so the sampling
    // cost is skipped as well as the send.
    private bool _isDamageAuthority;
    // WO-118: has this connection's first CombatRole been pushed into the mod?
    private bool _combatRoleApplied;

    // WO-28 Phase 0. A save load destroys every ghost ENTITY in the world while
    // leaving KCD2MP.ghosts still holding a stale, non-nil Lua reference to it,
    // so KCD2MP_UpdateGhost's "spawn if missing" check never fires again and
    // the ghost stays permanently bodiless -- observed live: the nameplate kept
    // walking its path with nothing under it. Re-verified on the same slow
    // cadence as the interp re-arm; see the position loop.
    private static readonly TimeSpan ReconcileGhostsInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often the position loop re-arms the mod's Script.SetTimer loops.
    /// </summary>
    private static readonly TimeSpan ReArmInterpInterval = TimeSpan.FromMilliseconds(2500);

    /// <summary>
    /// WO-59: how often the last position is re-sent even when the player has
    /// not moved (every 2 s). Positions were purely
    /// change-gated, which left a standing-still player unspawnable on any
    /// peer whose reload had just cleared the ghost row -- WO-38's
    /// "invisible after reload" candidate (a), now closed: Reconcile clears
    /// the stale row within 5 s and this heartbeat re-delivers the spawn
    /// trigger within 2 s more, moving or not. One 18-byte packet per 2 s
    /// of stillness is the whole cost.
    /// </summary>
    private static readonly TimeSpan PositionHeartbeatInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan AggroSweepInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WeatherTickInterval = TimeSpan.FromSeconds(5);
    // Reassigned per connection, same idiom as _combat.OnLocalHit: closes
    // over that connection's stream, so callers that don't have it
    // themselves (OnGameEvent, the tail transport's own event thread) can
    // still trigger a send.
    private Func<Task>? _sendPauseIfChanged;

    // Same idiom for WO-28 Flow B: the mod reports a ghost health drop on the
    // log-tail event channel, which is read on the tail loop's own thread and
    // has no access to this connection's stream.
    private Func<byte, float, float, Task>? _sendPlayerHit;

    // NPC sync (WO-32): set per connection like _sendPlayerHit; carries one
    // npc_state event line from the mod onto the wire as an NpcStateUp (0x26).
    private Func<string, float, float, float, float, float, byte, Task>? _sendNpcState;
    private readonly Dictionary<string, ushort> _npcSeqOut = new();   // WO-110 R6: per-name outbound sequence

    // The only characters that appear in authored entity names. Enforced both
    // before sending (our own emitter should never produce anything else) and
    // before an inbound name is interpolated into a Lua call -- relay data must
    // not be able to inject Lua.
    private static readonly Regex NpcNamePattern = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);

    // ---- Name-addressed NPC damage (WO-40 Phase 5) ----
    // Per-save Soul.Guids are NOT stable across installs (2026-08-18 bundles:
    // 571/571 guard hits unresolvable on the peer, 176/176 choke hits fine),
    // so outbound hits translate guid -> soul name once (reflection REST,
    // cached) and travel as 0x30; receivers translate name -> THEIR local
    // guid once and apply through the existing pipe. Positive entries are
    // TTL'd (a save reload re-rolls per-save guids) and negatives briefly
    // (so a failing lookup is not hammered per hit).
    private readonly ConcurrentDictionary<Guid, (string? Name, DateTime At)> _soulNameByGuid = new();
    private readonly ConcurrentDictionary<string, (Guid? Guid, DateTime At)> _soulGuidByName = new();
    private static readonly TimeSpan SoulLookupPositiveTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SoulLookupNegativeTtl = TimeSpan.FromMinutes(1);

    // ---- Weather sync (WO-40 Phase 3) ----
    // The engine has a write (EnvironmentModule.BlendTimeOfDay) but no
    // current-profile read, so session weather is mod-arbitrated: the
    // damage-authority holder picks from this pool on a slow cadence,
    // applies locally, broadcasts; receivers apply on change. With no live
    // peers the arbiter stays silent and vanilla weather runs untouched.
    private Func<string, ushort, Task>? _sendWeather;
    private string? _sessionWeatherProfile;       // arbiter: current session pick
    private string? _lastAppliedWeatherProfile;   // receiver: change gate
    private DateTime _weatherNextRepickUtc = DateTime.MinValue;
    private DateTime _weatherNextHeartbeatUtc = DateTime.MinValue;
    private readonly Random _weatherRng = new();
    /// <summary>BlendTimeOfDay's duration argument for synced changes. Units are undocumented; Warhorse's own scripts pass 0/1. Tuned live if needed.</summary>
    private const ushort WeatherBlendSeconds = 30;
    // Weighted by repetition: clear skies common, storms rare. Names from the
    // shipped time_of_day_profile.xml; quest-specific rows deliberately absent.
    private static readonly string[] WeatherProfilePool =
    {
        "cloudless_sunny", "cloudless_sunny", "cloudless_sunny_B",
        "semicloudy_clear", "semicloudy_clear", "semicloudy_clear_B",
        "cloudy_no_rain", "cloudy_no_rain_B", "cloudy_no_rain_C",
        "summer_overcast", "summer_overcast_B",
        "cloudy_frequent_showers", "cloudy_frequent_showers_B",
        "foggy_drizzly_light", "foggy_drizzly",
        "foggy_storm",
    };
    private static readonly Regex WeatherNamePattern = new("^[A-Za-z0-9_]{1,48}$", RegexOptions.Compiled);

    public async Task RunAsync(CancellationToken ct = default)
    {
        var http = new HttpGameTransport(config.GameApiBase) { RetryBatches = config.BatchRetryEnabled };   // WO-153 3
        await http.StartAsync(ct);
        _transport = http;

        // WO-50: created once for the process's whole lifetime (not per relay
        // connection) so a reconnect doesn't tear down and re-open the
        // Discord IPC pipe.
        _discordPresence = new DiscordPresence(config);

        // WO-127: the launcher's IPC (version, join status, and now the plain
        // connection status) lives as long as the agent, not one connection, so
        // a failure BEFORE the first connection can be shown too.
        _versionIpcServer = new VersionIpcServer(() => _ghostReleaseVersions.ToArray(), config.VersionIpcPort, JoinStatusJson, Wo125OnLauncherChoice,
            AgentConnectionStatus.Json);
        _versionIpcServer.Start();
        AgentConnectionStatus.Set("waiting-for-game", string.IsNullOrWhiteSpace(config.SteamCode) ? "direct" : "steam", "Waiting for the game...");
        // WO-202 I.1: the game process watch -- a game that ends without its quit line gets the agent's part of its crash report
        Wo202CrashWatch.Start(() => KcdLogLocator.Find() is string klog ? Path.GetDirectoryName(klog) : null, ct);

        try
        {
            await RunLoopAsync(http, ct);
            // WO-127: a fatal refusal (version, full, Steam code/app) ends the loop;
            // stay up, quiet, so the launcher can still read why. It kills this
            // agent before starting the next one.
            if (!ct.IsCancellationRequested)
            {
                Console.WriteLine("MP-CONN not retrying (see the reason above); waiting for the launcher");
                await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { });
            }
        }
        finally
        {
            _versionIpcServer?.Stop();
            _versionIpcServer = null;
            _discordPresence?.Dispose();
            if (!ReferenceEquals(_transport, http))
                await _transport.DisposeAsync();
            await http.DisposeAsync();
        }
    }

    /// <summary>
    /// Picks the state-read transport once the game is up.
    ///
    /// Log tail is preferred but only works with the mod loaded and emitting,
    /// so it is verified to actually produce a frame before being adopted --
    /// otherwise the agent would sit reading nothing and look like a game that
    /// never becomes ready. HTTP polling is the fallback and always works.
    /// </summary>
    private async Task<IGameTransport> SelectTransportAsync(HttpGameTransport http, CancellationToken ct)
    {
        if (!config.Transport.Equals("logtail", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"[transport] {http.Name} (configured)");
            return http;
        }

        LogTailGameTransport tail;
        try
        {
            tail = LogTailGameTransport.Create(http, config.EmitIntervalMs);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[transport] log tail unavailable ({ex.Message}); falling back to {http.Name}");
            return http;
        }

        await tail.StartAsync(ct);
        if (_startedAtMenu)
        {
            // WO-124: at the main menu no Script.SetTimer fires (observed), so the
            // emitter cannot produce frames yet; the tail is what carries the
            // join's events and the load lines. The emitter is re-armed after a
            // load by the usual chain restart.
            tail.GameEvent += OnGameEvent;
            Console.WriteLine($"[transport] {tail.Name} -- started at the main menu (no emitter frames until a world loads)");
            return tail;
        }
        Console.WriteLine($"[transport] waiting for the mod's state emitter ({Path.GetFileName(tail.LogPath)})...");

        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (tail.FramesReceived == 0 && DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            await Task.Delay(50, ct);

        // One retry before giving up (WO-13). Falling back to HTTP is not a
        // cosmetic downgrade: PauseStateChanged and GameEvent only exist on
        // this transport, so a spurious fallback silently disables the local
        // menu signal, the interp pump and the "[in menu]" ghost tag. Observed
        // live: the emitter-start call did not take effect on one startup
        // (the mod was loaded and healthy, and the identical call issued by
        // hand a moment later worked immediately), so the failure is real,
        // transient, and cheap to paper over. The batched send swallows its
        // own exceptions, so there is nothing to catch upstream -- retrying
        // the call is the only available remedy.
        if (tail.FramesReceived == 0 && !ct.IsCancellationRequested)
        {
            Console.WriteLine("[transport] no frames yet; re-issuing the emitter start");
            tail.ResetEmitterStart();
            try { await tail.StartAsync(ct); } catch { }
            deadline = DateTime.UtcNow.AddSeconds(3);
            while (tail.FramesReceived == 0 && DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
                await Task.Delay(50, ct);
        }

        // The 0.62.7 field fix: the mod is loaded (its init line is in this launch's kcd.log) but its timers have not ticked yet
        // -- a save still settling (the field: the first frame 2.5 s after the agent gave up), a menu open. The tail is kept,
        // as at the main menu, and the emitter start is sent again until frames come; the debug API alone starved the game's
        // queue for the whole session (99 s behind) and the join's world save never ran.
        // WO-206 A.6: the join's mutation twin switches this fix off (a test-only variable; the bench's twin copy, never a player's)
        if (tail.FramesReceived == 0 && !ct.IsCancellationRequested && LogTailGameTransport.ModInitInLog(tail.LogPath)
            && Environment.GetEnvironmentVariable("KCDMP_TEST_W206_NO_TAIL_KEEP") != "1")
        {
            tail.GameEvent += OnGameEvent;
            Console.WriteLine($"[transport] {tail.Name} -- the mod is loaded (its init line is in this launch's {Path.GetFileName(tail.LogPath)}) but its emitter has not ticked yet: kept, the emitter start sent again every {EmitterRetryEveryMs / 1000} s until frames come");
            _ = EmitterRetryAsync(tail, ct);
            return tail;
        }

        if (tail.FramesReceived == 0)
        {
            Console.WriteLine($"[transport] emitter produced no frames; falling back to {http.Name}");
            Console.WriteLine("[transport] (is the mod installed and loaded? look for '=== MOD INIT ===' in kcd.log)");
            // WO-157: the launcher's LAUNCH ANYWAY starts a game whose mod files it could not find: when the
            // mod really is missing (its Lua global is absent), say so on the game's own screen.
            try { await http.ExecuteAsync(Wo157ModMissingLua, ct); await http.FlushAsync(ct); } catch (Exception ex) { Console.WriteLine($"[transport] mod-missing notice not shown ({ex.GetType().Name})"); }
            await tail.DisposeAsync();
            return http;
        }

        // Player decisions (accepting an invite, initiating one) come back out
        // through the same log channel, since nothing else leads out of the game.
        tail.GameEvent += OnGameEvent;

        Console.WriteLine($"[transport] {tail.Name} — 0 round trips per state read");
        return tail;
    }

    private const int EmitterRetryEveryMs = 3000, EmitterRetryForMs = 10 * 60 * 1000;

    /// <summary>The kept tail of a loaded mod whose emitter has not ticked: its start again every 3 s until the first frame
    /// (bounded: 10 minutes, then said once). A load restarts the chains on its own; this covers the settle and a menu.</summary>
    private async Task EmitterRetryAsync(LogTailGameTransport tail, CancellationToken ct)
    {
        long t0 = Environment.TickCount64;
        int sends = 0;
        try
        {
            while (!ct.IsCancellationRequested && tail.FramesReceived == 0)
            {
                if (Environment.TickCount64 - t0 > EmitterRetryForMs)
                {
                    Console.WriteLine($"[transport] the emitter still produced no frame after {EmitterRetryForMs / 60000} min ({sends} start(s) sent) -- the game's state is not read until it does (a load starts it)");
                    return;
                }
                await Task.Delay(EmitterRetryEveryMs, ct);
                if (tail.FramesReceived > 0) break;
                tail.ResetEmitterStart();
                try { await tail.StartAsync(ct); ++sends; } catch (OperationCanceledException) { return; } catch { }
            }
            if (tail.FramesReceived > 0)
                Console.WriteLine($"[transport] {tail.Name} -- the emitter's first frame {(Environment.TickCount64 - t0) / 1000.0:F1} s after the tail was kept ({sends} start(s) sent again)");
        }
        catch (OperationCanceledException) { }
    }

    private async Task RunLoopAsync(HttpGameTransport http, CancellationToken ct)
    {
        _httpForMenu = http;
        http.Decoupled = W207("queue_decouple");   // WO-207 B.3 (a twin's KCDMP_TEST_W207_OFF can turn it off from the start)
        _combat.FramesFirst = W207("queue_decouple");
        while (!ct.IsCancellationRequested)
        {
            await WaitForGameAsync(ct);
            if (ct.IsCancellationRequested) break;

            // Chosen after the game is up, because the log-tail probe needs the
            // mod running to answer.
            if (ReferenceEquals(_transport, http))
                _transport = await SelectTransportAsync(http, ct);

            try
            {
                await ConnectAndRunAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ProtocolVersionMismatchException ex)
            {
                // Fatal: reconnecting to the same relay cannot succeed.
                Console.WriteLine($"[!] {ex.Message}");
                break;
            }
            catch (ServerFullException ex)
            {
                // Fatal for this attempt (WO-76): looping every 3 s against a
                // relay that just said it is full only burns another pooled
                // id for nothing until someone else leaves.
                Console.WriteLine($"[!] {ex.Message}");
                break;
            }
            catch (ReleaseVersionMismatchException ex)
            {
                // WO-110 R9: fatal, same as the protocol byte -- the relay
                // will refuse this build every time.
                Console.WriteLine($"[!] {ex.Message}");
                break;
            }
            catch (FatalConnectException)
            {
                // WO-127: a bad Steam code, a different Steam app id, a Steam that
                // refuses this app. The plain reason is already published.
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[!] Unexpected error: {ex.Message}");
            }

            // WO-127: a session that was up and ended is "lost" for the launcher
            // until the reconnect below succeeds.
            if (AgentConnectionStatus.State == "connected")
                AgentConnectionStatus.Fail(string.IsNullOrWhiteSpace(config.SteamCode) ? "direct" : "steam", ConnectionTrouble.Lost, "the relay connection ended", fatal: false);

            if (ct.IsCancellationRequested) break;
            int reconnectMs = Wo211ReconnectDelayMs();   // WO-211 A.1: growing gaps while a link hold runs, 3 s otherwise
            Console.WriteLine(FormattableString.Invariant($"Reconnecting in {reconnectMs / 1000.0:0.#} s...{(_w211Holding ? " (WO-211 link hold)" : "")}"));
            Console.WriteLine();
            await Task.Delay(reconnectMs, ct).ContinueWith(_ => { });
        }
    }

    // -------------------------------------------------------------------------
    // Phase 1 – wait for a save to be loaded
    // -------------------------------------------------------------------------

    private async Task WaitForGameAsync(CancellationToken ct = default)
    {
        Console.WriteLine("Waiting for game to load a save...");
        bool menuSaid = false;
        while (!ct.IsCancellationRequested)
        {
            if (await _transport.IsGameReadyAsync(ct))
            {
                // WO-124: GameTime > 0 is also what a failed load leaves behind at
                // the main menu (observed). Ask whether the player entity exists.
                if (KcdLogLocator.Find() is string klog && LogTailGameTransport.ScanAtMainMenu(klog) == true)
                {
                    if (!menuSaid) Console.WriteLine("MP-JOIN the game is at the MAIN MENU (the log's last word is the menu, after a failed load; the clock is left from that world) -- connecting now; world pushes into the mod wait for a loaded world");
                    menuSaid = true;
                    _where = GameWhere.Menu;
                    _startedAtMenu = true;
                    return;
                }
                Console.WriteLine("Game ready!");
                return;
            }
            // WO-124: a joiner waits at the MAIN MENU for its host's world, and
            // only a connection tells it the host's session mode. The console
            // answers there (GameTime 0) -- connect. Until a world exists, the
            // agent's pushes into Lua are held (ExecLuaAsync's menu gate).
            var h = _transport as HttpGameTransport ?? _httpForMenu;
            if (h is not null && (await h.ReadGameTimeAsync(ct)) is { Up: true, GameTime: <= 0 })
            {
                if (!menuSaid) Console.WriteLine("MP-JOIN the game is at the MAIN MENU -- connecting now (a shared-world host's joiner joins from here); world pushes into the mod wait for a loaded world");
                menuSaid = true;
                _where = GameWhere.Menu;
                _startedAtMenu = true;
                return;
            }
            await Task.Delay(3000, ct).ContinueWith(_ => { });
        }
    }

    // -------------------------------------------------------------------------
    // Phase 2 – connected to relay server
    // -------------------------------------------------------------------------

    // WO-50: same "seen within 2 minutes" liveness window this file's own
    // hasLivePeers checks already use — reused here rather than invented, so
    // a peer who silently vanished (crash, alt-F4, no Disconnect packet ever
    // arriving) ages out of the presence text on the same schedule it
    // already ages out everywhere else in this class.
    private void RefreshDiscordPeerCount()
    {
        var now = DateTime.UtcNow;
        int count = _peerLastSeenUtc.Count(kv => (now - kv.Value) < TimeSpan.FromMinutes(2));
        _discordPresence?.SetPeerCount(count);
    }

    private async Task ConnectAndRunAsync(CancellationToken appCt = default)
    {
        // WO-127: direct TCP exactly as before, or Steam P2P into the same
        // frames (RelayConnector). Every failure becomes one plain sentence for
        // the launcher (AgentConnectionStatus); the detail goes to this log.
        bool viaSteam = !string.IsNullOrWhiteSpace(config.SteamCode);
        string via = viaSteam ? "steam" : "direct";
        AgentConnectionStatus.Set("connecting", via, viaSteam ? "Connecting to your host through Steam..." : "Connecting to your host...");
        RelayLink link;
        try
        {
            if (viaSteam)
            {
                Console.WriteLine($"Connecting to the relay through Steam (app {config.SteamAppId})...");
                link = await RelayConnector.ConnectSteamAsync(config.SteamCode!, config.SteamAppId, config.SteamGameExe,
                    PlainConnectionError.SteamRouteTimeout, appCt, Console.WriteLine);
            }
            else
            {
                Console.WriteLine($"Connecting to relay server {config.ServerHost}:{config.ServerPort}...");
                link = await RelayConnector.ConnectTcpAsync(config.ServerHost, config.ServerPort, TimeSpan.FromSeconds(15), appCt);
            }
        }
        catch (RelayConnectException ex)
        {
            Console.WriteLine($"[!] Cannot connect: {ex.Kind}");
            // Retrying cannot fix a bad code, a different app id or a Steam that
            // refuses this app; everything else (Steam not up yet, no route, the
            // host not started) is worth the usual 3 s retry.
            bool fatal = ex.Kind is ConnectionTrouble.BadCode or ConnectionTrouble.OwnCode or ConnectionTrouble.AppIdMismatch or ConnectionTrouble.SteamUnavailable;
            AgentConnectionStatus.Fail(via, ex.Kind, ex.Detail, fatal, ex.Theirs, ex.Mine);
            if (fatal) throw new FatalConnectException();
            return;
        }

        using var linkOwner = link;
        var stream = link.Stream;

        // --- Handshake:  [version:1][nameLen:1][name:UTF-8][release] ---
        // WO-19: the trailing release-version field is optional and unlengthed
        // on purpose -- see Protocol.cs's release version layer doc -- so an old
        // relay that only reads [version][nameLen][name] is unaffected.
        await stream.WriteAsync(RelayConnector.BuildHandshake(config.PlayerName ?? Environment.MachineName, ReleaseVersionInfo.Wire), appCt);   // WO-211 0.2: version+build id

        // --- Ack (S→C 0xFF [id:1]) or a rejection: 0x09 [serverVersion:1],
        // 0x36 [maxPlayers:1], or 0x3D [relayRelease:UTF-8] (WO-110 R9). The
        // first three are 4 bytes; 0x3D is variable, so the header is read
        // first and the payload sized from it.
        byte replyType; byte[] replyBody;
        try { (replyType, replyBody) = await RelayConnector.ReadFrameAsync(stream, appCt); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AgentConnectionStatus.Fail(via, ConnectionTrouble.Lost, $"handshake read failed: {ex.GetType().Name}: {ex.Message}", fatal: false);
            return;
        }
        int replyLen = replyBody.Length;

        if (replyType == Protocol.VersionMismatch && replyLen >= 1)
        {
            AgentConnectionStatus.Fail(via, ConnectionTrouble.ProtocolMismatch, $"relay protocol v{replyBody[0]}, agent v{Protocol.Version}", fatal: true,
                $"protocol v{replyBody[0]}", $"protocol v{Protocol.Version}");
            throw new ProtocolVersionMismatchException(replyBody[0]);
        }

        if (replyType == Protocol.ServerFull && replyLen >= 1)
        {
            AgentConnectionStatus.Fail(via, ConnectionTrouble.ServerFull, $"relay full (max {replyBody[0]})", fatal: true);
            throw new ServerFullException(replyBody[0]);
        }

        if (replyType == Protocol.ReleaseVersionMismatch)
        {
            string relayRelease = ConnectionTestReply.Decode(replyBody).Release;
            AgentConnectionStatus.Fail(via, ConnectionTrouble.VersionMismatch, $"relay release {relayRelease}, agent {ReleaseVersionInfo.Wire}", fatal: true,
                relayRelease, ReleaseVersionInfo.Wire);
            // Into the game too: the player sees why nothing connects (WO-211 0.2: the same version from another build says so)
            Console.WriteLine($"MP-BUILD refused by the relay: {KcdMp.Wire.BuildId.MismatchText(ReleaseVersionInfo.Wire, relayRelease)} (this build {ReleaseVersionInfo.Wire}, the relay's {relayRelease})");
            try { await ExecLuaAsync($"if KCD2MP_ShowNativeToast then KCD2MP_ShowNativeToast(\"KCD2-MP: {EscapeLua(KcdMp.Wire.BuildId.MismatchText(ReleaseVersionInfo.Wire, relayRelease))}\") end"); await _transport.FlushAsync(appCt); } catch { }
            throw new ReleaseVersionMismatchException(relayRelease);
        }

        if (replyType != Protocol.Ack || replyLen < 1)
        {
            Console.WriteLine($"[!] Expected Ack, got packet type 0x{replyType:X2}. Dropping connection.");
            AgentConnectionStatus.Fail(via, ConnectionTrouble.Unknown, $"expected Ack, got 0x{replyType:X2}", fatal: false);
            return;
        }
        AgentConnectionStatus.Set("connected", via, viaSteam ? "Connected to your host through Steam." : "Connected to your host.");

        byte myId = replyBody[0];
        _myGhostId = myId;
        Console.WriteLine($"Connected! Assigned id={myId} (protocol v{Protocol.Version})");
        Wo213OnConnect(link);   // WO-213 A: the link's meters; Steam's own config read back
        Wo214OnConnect();       // WO-214: the mod's own switches
        Wo215OnConnect();       // WO-215: the mod's own switches
        Wo213StartWriter(link, stream);   // WO-213 B/C: Steam's limits and lanes, the scheduler, the hello
        Console.WriteLine();

        _discordPresence?.SetConnected(config.IsHosting);

        // WO-48: dropIds are minted per connection; a stale heartbeat after a
        // reconnect would re-broadcast drops the peers may already hold.
        _myOpenDrops.Clear();

        _hasPushed = false;
        _staleRun = 0;                              // WO-99 Phase 1
        // WO-100.5 Phase 3: a new connection is a new epoch, so an action that
        // survived a relay round trip across the drop is discarded by every
        // receiver rather than replayed onto a body that has moved on.
        _actionOut.BumpEpoch();
        _lastSentAppearance = null;
        _ghostAppearance.Clear();
        _ghostKnownItemClasses.Clear();
        _ghostNeverEquips.Clear();
        _ghostUnwearable.Clear(); _ghostWantedAppearance.Clear();
        _ghostLastAppearance.Clear();      // WO-88: per-connection, like the sets above
        _reloadConvergeTarget = null;      // WO-88: a convergence belongs to one connection
        // WO-17: ghost ids are reassigned per relay connection; a cached
        // Guid or hold-timer from a previous session would point at nothing.
        // _aggroEnabled itself is a deliberate local user setting and
        // deliberately survives a reconnect.
        _ghostSoulGuidCache.Clear();
        Wo144ForgetLiveSouls();   // WO-144 2.1
        _ghostHostileUntilUtc.Clear();
        _localAutoPaused = false;
        _localManualPaused = false;
        _lastSentPauseState = null;
        // WO-28: relay ids are per-connection, so nothing about who was hurt,
        // dead, or authoritative survives a reconnect. _isDamageAuthority
        // especially: it is the relay's to grant and it will re-grant it (or
        // not) on this connection's own handshake.
        _lastSentHealth = null;
        _lastSentStamina = null;
        _lastSentVitalFlags = 0;
        _lastPlayerStateSentUtc = DateTime.MinValue;
        _sentDeathForThisLife = false;
        _isDamageAuthority = false;
        _combatRoleApplied = false;   // WO-118: the first role of this connection is always pushed
        // WO-86: per-stream dead-bit memory and the death dedupe are about
        // THIS connection's streams; a reconnect starts them over so the first
        // packet of every body is a "first packet" again (freeze-only rule).
        _npcLastDead.Clear();
        _npcDeathAppliedUtc.Clear();
        // WO-90: a peer's story position and the "we have diverged" latch are
        // both keyed by per-connection ghost id, so neither survives a
        // reconnect. Our OWN objective deliberately does survive -- it is a
        // fact about this playthrough, not about the socket, and re-deriving
        // it would mean waiting for the next checkpoint save.
        _peerObjective.Clear();
        _storyDivergenceTold.Clear();
        // WO-59: announce our clock once this connection's first world-time
        // reading arrives, so saves that sit days apart converge without
        // anyone having to sleep first (Thread B: the day/night split).
        _timeSyncPending = true;
        StopInterpPump();

        // --- Interaction layer ---
        // Framing lives here because this class owns the stream; the interaction
        // and dice clients only decide what to say.
        async Task SendPacketAsync(byte type, byte[] payload, CancellationToken ict)
        {
            var pkt = new byte[3 + payload.Length];
            pkt[0] = type;
            BinaryPrimitives.WriteUInt16LittleEndian(pkt.AsSpan(1), (ushort)payload.Length);
            payload.CopyTo(pkt, 3);
            await WritePacketAsync(stream, pkt, ict);
        }

        var interactions = new InteractionClient(SendPacketAsync);
        var dice = new DiceClient(SendPacketAsync);
        WireInteractionFeedback(interactions);
        WireDiceFeedback(dice, interactions);
        Interactions = interactions;
        Dice = dice;

        // The launcher's dice window has no other way to reach this agent (see
        // DiceIpcServer) -- neither process depends on the other having started
        // first, so this cannot ride the launcher's own process-start plumbing.
        var diceIpc = new DiceIpcState(interactions, dice,
            ghostId => _ghostNames.TryGetValue(ghostId, out var n) ? n : null);
        _diceIpcServer = new DiceIpcServer(diceIpc, config.DiceIpcPort);
        _diceIpcServer.Start();

        // WO-19: lets the launcher poll this agent's own release version plus
        // whatever release versions have arrived for connected peers so far.
        Wo123SweepAtStart();   // WO-123: staging files an earlier agent left behind
        Wo125AtStart();        // WO-125 (replaces WO-124's start sweep): transient files and ledgered saves out of the playlines, the 90-day rule
        // (WO-127: the version IPC server now starts once in RunAsync.)

        // Kick off the Lua interp tick immediately so KCD2MP.isRiding gets updated
        // even before the first ghost is spawned (e.g. player already on horse at connect time).
        try { await ExecLuaAsync("if KCD2MP_StartInterp then KCD2MP_StartInterp() end"); }
        catch { /* ignore if mod not loaded yet */ }

        // WO-58: clear any ghost bodies embedded in the loaded save. A save
        // made with a peer's ghost standing nearby captures that entity like
        // any other NPC; on a later session the relay hands out different
        // ids, so nothing in the normal spawn path ever reclaims the old
        // body -- it just stands there wearing the old session's face
        // (which is what a "player joined as the wrong gender/face on an
        // old save" report looks like). Once per connection, before any
        // ghost of this session spawns.
        try { await ExecLuaAsync("if KCD2MP_SweepStrayGhosts then KCD2MP_SweepStrayGhosts() end"); }
        catch { }

        // Start voice chat — frames captured on background thread, queued, sent in main loop.
        // Left null when disabled, which also suppresses every _voice?. call below.
        // WO-154: off unless the player chose it; the mod menu starts and stops it at runtime.
        Wo154VoiceSessionStart();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(appCt);

        // Start background tasks
        // Outbound combat: the DLL notices a nearby NPC lose health and we put
        // it on the wire. Never fired for damage we applied on a peer's behalf —
        // the DLL credits those out — or two clients would echo a hit forever.
        Func<Guid, float, float, bool, bool, bool, Task> onLocalHitCore = async (soul, stamina, health, died, byPlayer, judge) =>
        {
            // WO-86: a FATAL hit is never noise, whatever its delta -- the
            // DLL's sampler reports the drop that took the soul to zero, which
            // is bounded by the hp it had left (an overkill blow on a 3 hp NPC
            // reports 3.0). That bound is also why death has to travel as its
            // own fact: a peer whose copy sat at 20 hp receives 3.0, survives,
            // and nothing ever tells it otherwise.
            if (died)
            {
                Console.WriteLine($"[npcdeath] out: local kill of {soul} (blow -{health:F1}) -- sending FATAL{CatchupTag()}");
                Wo195OnLocalFatal(soul);   // WO-195 1: this player's own fatal blow on a copy releases it too
            }
            else
            // WO-40 Phase 5: the DLL's hit hook fires per contact frame, and
            // the 2026-08-18 bundles show what that costs -- 1,025 of PB's
            // 1,058 hit events carried 0.0 damage (bursts of ~26/s across 3
            // souls), and the one applied flood (176 events/18 s during the
            // 20:14 choke) coincided with PB's worst engine stall of the
            // session, right before the global animation collapse. A hit that
            // moved no health and no stamina carries no information: drop it
            // here, before the wire.
            //
            // WO-58: the exact-zero filter was not enough in the field. The
            // 2026-08-25 session's joiner sent 1,972 hit messages in under
            // four minutes -- all sub-0.05 hp contact-frame chips from an
            // NPC-vs-NPC siege battle running in the joiner's own world --
            // and every one cost the host a synchronous main-thread damage
            // apply while it was fighting the same battle locally. Real
            // player hits in that same log are 6.5-100 hp; the DLL hardcodes
            // stamina to 0 on this path (pipe_server.cpp send_local_hit).
            // Anything under half a hit point is sensor noise, not combat
            // state worth a wire message and a peer-side game-thread apply.
            // WO-210 E.2: a blow the DLL filtered (judge) carries no numbers by design -- the host's engine judges it.
            if (!judge && Wo147Rules.HitCarriesNothing(health, stamina)) { if (byPlayer) Wo222NoteSend(null, false, "carries-nothing", health, stamina); return; }
            // WO-147: on a joiner only this player's own blows go to the host (the sampler reports any drop
            // near the player: the field's host avatar hit a hidden local copy and the gate took it for the
            // joiner's). And a blow that cost only stamina now goes too (a block, a broken weapon).
            if (Wo147DropNotOwnBlow(byPlayer, health, stamina)) { if (byPlayer) Wo222NoteSend(null, false, "not-own-blow", health, stamina); return; }
            try
            {
                // WO-40 Phase 5: per-save guids are unreliable across
                // installs; send name-addressed (0x30) when the name
                // resolves, guid-addressed (0x12) as the fallback -- one or
                // the other, never both (both resolving would double-apply).
                // Ghost souls (kcd2mp_*) stay on the guid path: their damage
                // has its own authoritative flow (0x21) and a name like
                // "kcd2mp_6" means a different entity on every machine.
                string? npcName = await ResolveSoulNameAsync(soul, cts.Token);
                if (npcName is not null && _npcReplicaOrig.TryGetValue(npcName, out var replicaOf))
                {
                    // WO-104: a hit on a replica body is a hit on the NPC it stands in for.
                    Console.WriteLine($"[combat] hit on replica '{npcName}' attributed to '{replicaOf}'");
                    npcName = replicaOf;
                }

                // WO-99 Phase 0: never put the LOCAL PLAYER's own health drop
                // on the NPC path, and never re-send a value a peer just made
                // us apply. Structural key = the per-save PlayerSoul guid; the
                // soul name is the fallback for the window after a save load
                // (a name match with a guid miss forces the re-read first, so
                // the guid gets its chance to be the reason).
                await RefreshPlayerIdentityAsync(force: false, cts.Token);
                var verdict = _dmgGuard.CheckOutbound(soul, npcName, health, stamina, died, DateTime.UtcNow);
                if (verdict == NpcDamageGuard.Outbound.DropLocalPlayerName)
                {
                    await RefreshPlayerIdentityAsync(force: true, cts.Token);
                    verdict = _dmgGuard.CheckOutbound(soul, npcName, health, stamina, died, DateTime.UtcNow);
                }
                if (NpcDamageGuard.IsDrop(verdict))
                {
                    _stats.DmgOutDropped++;
                    if (byPlayer) Wo222NoteSend(npcName, false, "guard-" + NpcDamageGuard.Reason(verdict), health, stamina);
                    Console.WriteLine(FormattableString.Invariant(
                        $"MP-DMG dir=drop npc={npcName ?? "?"} hp={health:F1} st={stamina:F1} fatal={(died ? 1 : 0)} reason={NpcDamageGuard.Reason(verdict)} authority={(_isDamageAuthority ? 1 : 0)}"));
                    return;
                }

                if (npcName is not null && !npcName.StartsWith("kcd2mp_", StringComparison.Ordinal))
                {
                    // WO-131 1b/1c: on a joiner, only a hit on the host's NPC where
                    // the host has it goes out, and never as a kill.
                    var (w131Send, w131Health, w131Fatal) = await Wo131GateOutboundAsync(soul, npcName, health, died, judge);
                    if (!w131Send) { _stats.DmgOutDropped++; if (byPlayer) Wo222NoteSend(npcName, false, "not-the-hosts-npc-here", health, stamina); return; }
                    health = w131Health; died = w131Fatal;
                    byte pr11Flags = byPlayer ? await Pr11DuelVerdictFlagsAsync(npcName) : (byte)0;   // PR11 30 stage 2
                    await SendNpcDamageAsync(stream, npcName, stamina, health, suppressHitReaction: true, fatal: died,
                                             attributed: byPlayer && _npcAttribution, judgeThere: judge, extraFlags: pr11Flags);   // WO-121 Phase 5; WO-210 E.2
                    if (byPlayer && _npcAttribution) _w121AttribOut++;
                    if (byPlayer) Wo222NoteSend(npcName, true, "sent", health, stamina);
                    Console.WriteLine($"[combat] sent hit {health:F1} on '{npcName}' ({soul}){(died ? " FATAL" : "")}{(judge ? " (not judged here: the host's engine decides)" : "")}");
                    NoteRequestResolvedOut(npcName);   // WO-102 Phase 5
                    _stats.DmgOut++; if (died) _stats.DmgOutFatal++;
                    Console.WriteLine(FormattableString.Invariant($"MP-DMG dir=out npc={npcName} hp={health:F1} st={stamina:F1} fatal={(died ? 1 : 0)} authority={(_isDamageAuthority ? 1 : 0)} judge_there={(judge ? 1 : 0)}"));
                    Wo191NoteFight(npcName, "a-player-hit-it");   // WO-191 2
                    if (died)
                    {
                        // Tell the mod's death observer this death is already
                        // announced, so its own IsDead transition read does not
                        // send a second FATAL for the same body.
                        _ = ExecLuaAsync($"if KCD2MP_NpcDeathAnnounced then KCD2MP_NpcDeathAnnounced(\"{npcName}\", \"dll\") end");
                    }
                }
                else
                {
                    // WO-100.5 Phase 4: the guid-addressed fallback. Already
                    // gated on the name lookup having failed (npcName is null)
                    // or on the target being a ghost body, whose soul guid IS
                    // the shared roster soul and therefore stable. What it
                    // lacked was visibility: WO-40 field-measured 571/571
                    // failures on one machine and 176/176 successes on
                    // another, and nothing in a field log distinguished "this
                    // path fired and did nothing" from "this path never fired".
                    bool ghostTarget = npcName is not null;   // i.e. a kcd2mp_ body
                    if (judge)
                    {
                        // WO-210 E.2: only a named host NPC's copy can be judged by the host's engine; no guid-addressed values instead
                        _stats.DmgOutDropped++;
                        Console.WriteLine($"MP-DMG dir=drop route=guid soul={soul} reason=judge-there-needs-a-name");
                        return;
                    }
                    // WO-132: one path per hit. An avatar's hits already go by 0x21
                    // (an NPC's) and friendly fire (a player's); this second send
                    // was the joiner's "soul not loaded / failed" twin of every hit.
                    if (ghostTarget && Wo132DropGhostGuidRoute(soul, npcName, health)) { _stats.DmgOutDropped++; return; }
                    if (!ghostTarget && Wo131JoinerActive)
                    {
                        // WO-131 1b: a body the joiner cannot even name is never the host's NPC.
                        _stats.DmgOutDropped++;
                        Console.WriteLine(FormattableString.Invariant(
                            $"MP-DMG dir=drop route=guid-fallback soul={soul} hp={health:F1} fatal={(died ? 1 : 0)} reason=wo131-unnamed-on-joiner"));
                        return;
                    }
                    if (!ghostTarget && !config.GuidDamageFallbackEnabled)
                    {
                        _stats.DmgOutDropped++;
                        Console.WriteLine(FormattableString.Invariant(
                            $"MP-DMG dir=drop route=guid-fallback soul={soul} hp={health:F1} st={stamina:F1} fatal={(died ? 1 : 0)} reason=fallback-disabled"));
                        return;
                    }
                    await SendLocalHitAsync(stream, soul, stamina, health, suppressHitReaction: true);
                    Console.WriteLine(FormattableString.Invariant(
                        $"MP-DMG dir=out route={(ghostTarget ? "guid-ghost" : "guid-fallback")} soul={soul} hp={health:F1} st={stamina:F1} fatal={(died ? 1 : 0)} reason={(ghostTarget ? "ghost-body" : "name-lookup-failed")}"));
                    Console.WriteLine($"[combat] sent hit {health:F1} on {soul}"
                        + (npcName is null ? " (name lookup failed -- guid-addressed)" : ""));
                    if (died && npcName is null)
                    {
                        // WO-100.5 Phase 4: gated by the same toggle, implicitly
                        // -- npcName is null means this is not a ghost target,
                        // so the early return above has already fired when the
                        // fallback is off. Said out loud rather than left to be
                        // re-derived.
                        //
                        // WO-86: the guid-addressed death packet (0x14) has had
                        // a sender since WO-4 and no caller until now. It is
                        // the fallback for the fallback: it lands only when the
                        // per-save guids happen to match (WO-40), which is
                        // exactly when 0x12 landed too.
                        await SendLocalDeathAsync(stream, soul);
                        Console.WriteLine($"[npcdeath] out: 0x14 guid-addressed death for {soul} (name lookup failed)");
                    }
                }
            }
            catch (Exception ex) { Console.WriteLine($"[combat] hit not sent: {ex.Message}"); }

            // WO-17: Henry (the local player) just landed a real hit too --
            // per Phase B, that should mark any ghost present in this world
            // hostile the same as if the ghost had thrown the punch itself,
            // so a fight either player starts is one both characters are
            // recognisably part of. Simplification for >2 players: this
            // flags every currently-named ghost rather than only ones
            // actually near Henry, which is exactly equivalent to "the one
            // ghost" in this project's real (2-player) usage. No-op when
            // aggro is disabled.
            if (_aggroEnabled)
            {
                foreach (var ghostId in LivePartners())   // WO-144
                    _ = TriggerReactiveAggroAsync(ghostId, cts.Token);
            }
        };
        // WO-131: the pipe's reader loop AWAITS this handler, so a pipe request
        // made inside it (the joiner's hit gate) waits for a reply only that
        // same loop can deliver -- a deadlock until the 5 s deadline (live, run
        // C: every gated hit dropped as "no-answer"). On a joiner the handler
        // runs off the reader loop.
        _combat.OnLocalHit = (soul, stamina, health, died, byPlayer, judge) =>
        {
            if (!Wo131JoinerActive) return onLocalHitCore(soul, stamina, health, died, byPlayer, judge);
            _ = Task.Run(() => onLocalHitCore(soul, stamina, health, died, byPlayer, judge));
            return Task.CompletedTask;
        };
        // Connect now rather than lazily, so the DLL has somewhere to push hits
        // before the first inbound packet ever arrives.
        _ = _combat.EnsureConnectedAsync(cts.Token);
        // WO-113: the DLL's death guard arms only while a session is live --
        // this connection is one. Downed/respawn/grave frames from the DLL go
        // out on THIS connection's stream, so the handlers are re-bound per
        // connection like OnLocalHit.
        _combat.OnLocalDowned = OnLocalDownedAsync;
        _combat.OnLocalRespawned = (x, y, z, reason) => { Wo139OnLocalRespawned(reason); _ = Wo166OnLocalRespawnedAsync(reason); return SendPlayerRespawnedAsync(stream, x, y, z, reason, cts.Token); };   // WO-166 R1   // WO-139: an execution clears the joiner's record
        _combat.OnLocalGrave = (add, id, x, y, z) => SendGraveAsync(stream, add, id, x, y, z, cts.Token);
        // WO-118: the native writer's own drops and the trace's completion go
        // to Lua (the drop makes Lua write that puppet again at once).
        _combat.OnNpcDropped = OnNativeNpcDroppedAsync;
        _combat.OnNpcTraceDone = OnNativeTraceDoneAsync;
        Wo121OnConnect(stream, cts.Token);   // WO-121: action frames, friendly fire, the toggles
        Wo122OnConnect(stream, cts.Token);   // WO-122: owner death, the host-only save lock, world saves
        Wo123OnConnect(stream, cts.Token);   // WO-123: the join (send the world, pause the host)
        Wo124OnConnect(stream, cts.Token);   // WO-124: the session mode, the joiner's side of the join
        Wo114OnConnect(stream, cts.Token);   // WO-114: the leash (host decides; joiner is brought back)
        Wo131OnConnect(cts.Token);           // WO-131: combat and bodies (the copy guard, the hit gate, perception)
        Wo134OnConnect(cts.Token);           // WO-134: world items (bodies, loose items, chest ledgers)
        Wo132OnConnect(cts.Token);           // WO-132: damage safety, combat engagement
        Wo137OnConnect(cts.Token);           // WO-137: shared quests (the mirror, the requests, talking)
        Wo138OnConnect(cts.Token);           // WO-138: no pausing (the levers, the hold) + the native NPC sender
        Wo139OnConnect(cts.Token);           // WO-139: crime and guards (the joiner's crimes in the host's world, the stop, no robbing)
        Wo140OnConnect(cts.Token);           // WO-140: sleeping together, the own-world trap
        Wo141OnConnect(cts.Token);           // WO-141: activities (NPCs and players, the game's own state)
        Wo143OnConnect(cts.Token);           // WO-143: hands, gaits, one-shots, looks, the players' minigames on the avatars
        Wo216OnConnect(cts.Token);           // WO-216: the switches, the host's route lines (A)
        Wo217OnConnect(cts.Token);           // WO-217: the switches
        Wo218OnConnect(cts.Token);           // WO-218: the switches, the batch's probe
        Wo221OnConnect(cts.Token);           // WO-221: the switches
        Wo222OnConnect(cts.Token);           // WO-222: the switches
        Wo223OnConnect(cts.Token);           // WO-223: the switches
        Wo224OnConnect(cts.Token);           // WO-224: the switches
        Wo225OnConnect(cts.Token);           // WO-225: the switches
        Wo226OnConnect(cts.Token);           // WO-226: the switches
        Wo228OnConnect(cts.Token);           // WO-228: the switches
        Wo229OnConnect(cts.Token);           // WO-229: the switches
        Wo230OnConnect(cts.Token);           // WO-230: the switches
        Wo231OnConnect(cts.Token);           // WO-231: the switches
        Wo232OnConnect(cts.Token);           // WO-232: the switches
        Wo233OnConnect(cts.Token);           // WO-233: the switches
        Wo236OnConnect();                    // WO-236: the switches
        Wo147OnConnect(cts.Token);           // WO-147: the joiner fights hostile copies, destructive quest steps checked, the leash's stats
        Wo148OnConnect(cts.Token);           // WO-148: carrying on the other screen (the carrier owns the body; the host's world decides)
        Wo154MenuOnConnect(cts.Token);       // WO-154 7b: the mod menu (the saved choices, the host's levers, fast travel)
        Wo151OnConnect(cts.Token);           // WO-151: the safeguards' switches (the fault guard's switch-off, the frame-cost meter)
        _ = _combat.NpcConfigAsync(_nativeWriteOn, _nativeSenderClock, cts.Token, _w154BindFar);
        _ = Wo154PushNativeAsync("connect");   // WO-154 3.1: mp_host_target's native half
        _ = RespawnHeartbeatAsync(stream, announceGraves: true, cts.Token);
        // WO-99 Phase 0: learn who the local player is before the first hit.
        _dmgGuard.ResetEchoMemory();
        await RefreshPlayerIdentityAsync(force: true, cts.Token);

        // Pause mitigation (WO-11): only the log-tail transport can see the
        // kcd.log markers this relies on (docs/WO-11-findings.md addendum),
        // so this is a no-op under HttpGameTransport -- the event simply
        // never fires. Re-subscribed per connection like _combat.OnLocalHit
        // above, since the handler closes over this connection's stream.
        _sendPauseIfChanged = () => SendPauseIfChangedAsync(stream, cts.Token);
        _sendPlayerHit = (target, hLoss, sLoss) => SendPlayerHitAsync(stream, target, hLoss, sLoss, cts.Token);
        _sendNpcState = (npc, x, y, z, rot, hp, flags) => SendNpcStateAsync(stream, npc, x, y, z, rot, hp, flags, cts.Token);
        _sendNpcDrag = (npc, x, y, z, rot, hp, flags) => SendNpcStateAsync(stream, npc, x, y, z, rot, hp, flags, cts.Token, asClaim: true);
        _resyncStream = stream;   // WO-102 Phase 6
        _w144ConnectedUtc = DateTime.UtcNow;   // WO-144 5: a non-hosting agent's claim waits for the host's word
        _sendNpcDeath = npc => SendNpcDamageAsync(stream, npc, 0f, 0f, suppressHitReaction: true, fatal: true);
        _sendHorseInfo = horseName => SendHorseInfoAsync(stream, horseName, cts.Token);
        _sendCombatEvent = (evt, sid) => SendCombatEventAsync(stream, evt, sid, cts.Token);
        _sendWeather = (profile, blend) => SendWeatherAsync(stream, profile, blend, cts.Token);
        // Dropped-item sync (WO-48): both fire from the tail transport's event
        // thread (item_drop / item_claim event lines), which has no stream.
        _sendItemDrop = payload => SendItemDropAsync(stream, payload, cts.Token);
        _sendItemClaim = dropId => SendItemClaimAsync(stream, dropId, cts.Token);
        void OnLocalPauseDetected(bool paused)
        {
            _localAutoPaused = paused;
            _ = _sendPauseIfChanged?.Invoke();
            // WO-13: the local tick is frozen for as long as this is true.
            if (paused) StartInterpPump(); else StopInterpPump();
            if (!paused) _ = ExecLuaAsync("if KCD2MP_W229MenuClosed then KCD2MP_W229MenuClosed() end");   // WO-229 Phase 4 (w229_menu_dof)
        }
        // WO-229 Phase 4: the pause menu's own close sound -- the music tag above often never says the menu closed
        void OnLocalMenuCloseSound() => _ = ExecLuaAsync("if KCD2MP_W229MenuClosed then KCD2MP_W229MenuClosed('sound') end");
        // Time-skip sync (WO-38 Phase 1): log-tail only, like pause detection.
        _sendTimeSkip = (phase, kind, worldTime) => SendTimeSkipAsync(stream, phase, kind, worldTime, cts.Token);
        void OnLocalSkipTime(bool active)
        {
            _localSkipActive = active;
            if (active)
            {
                // WO-39 Phase 8: the bed interaction itself is the sleep-vs-
                // wait discriminator (kcd.log was a confirmed dead end). The
                // mod polls BedTrigger proximity at 1 Hz and this flag holds
                // the latest value, so by the time a skip marker arrives we
                // already know whether the player was standing at a bed.
                // A marker-based skip away from any bed is the wait function;
                // fast travel never emits these markers at all (it arrives
                // via the clock-jump watcher as an instant skip).
                // (This event only ever fires on the log-tail transport, so
                // there is no third case to consider here.)
                _localSkipKind = W140SharedSkip ? (_w140SharedKind == "wait" ? Protocol.TimeSkipKindWait : Protocol.TimeSkipKindSleep)   // WO-140: the shared sleep's kind
                    : _nearBed ? Protocol.TimeSkipKindSleep : Protocol.TimeSkipKindWait;
                _ = _sendTimeSkip?.Invoke(Protocol.TimeSkipPhaseStart, _localSkipKind, 0);
            }
            else
            {
                Wo154NoteLocalSkipEnded(_localSkipKind == Protocol.TimeSkipKindSleep ? "sleep" : _localSkipKind == Protocol.TimeSkipKindWait ? "wait" : "skip");   // WO-154 6.3
                // The resulting clock is read from the mod; the reply arrives
                // as a time_now game event and becomes our TimeSkipUp(done).
                _awaitSkipDoneTime = true;
                _ = ExecLuaAsync("if KCD2MP_ReportWorldTime then KCD2MP_ReportWorldTime() end");
            }
        }
        // Story progress (WO-90): log-tail only, like pause and skip-time
        // detection -- the marker is a raw engine log line and there is no
        // other surface that carries it.
        _sendStoryBeat = (kind, text) => SendStoryBeatAsync(stream, kind, text, cts.Token);

        if (_transport is LogTailGameTransport tailForPause)
        {
            tailForPause.PauseStateChanged += OnLocalPauseDetected;
            tailForPause.MenuCloseSound += OnLocalMenuCloseSound;   // WO-229 Phase 4 (w229_menu_dof)
            tailForPause.SkipTimeStateChanged += OnLocalSkipTime;
            tailForPause.StoryBeatDetected += OnLocalStoryBeat;
            tailForPause.SaveInitiated += Wo174OnSaveInitiated;      // WO-174
            tailForPause.LevelDetected += OnLocalLevel;              // WO-94
            tailForPause.CutsceneStateChanged += OnLocalCutscene;    // WO-94
            tailForPause.PlayerTeleported += OnLocalTeleport;        // WO-94
            tailForPause.FastTravelStateChanged += Wo114OnLocalFastTravel;   // WO-114
            tailForPause.FastTravelRefused += Wo114OnFastTravelRefused;       // WO-114
            tailForPause.CutsceneEdge += OnLocalCutsceneEdge;        // WO-98 Phase 5
            tailForPause.SceneStage += Wo151OnSceneStage;            // WO-151 3.4: the scene guard
            tailForPause.SceneStage += Wo167OnSceneStage;            // WO-167 T4: a conversation's scene
            tailForPause.ModInitDetected += OnModInitDetected;       // WO-98 Phase 7
            tailForPause.GameplayStarted += Wo122OnGameplayStarted;  // WO-122
            tailForPause.AutoSaveRefused += Wo122OnAutoSaveRefused;  // WO-122
            tailForPause.GameplayStarted += Wo123OnGameplayStarted;  // WO-123: a host load ends a join
            tailForPause.LoadStarted += Wo123OnLoadStarted;          // WO-123: joins defer through a load
            tailForPause.LoadStarted += Wo206OnLoadStarted;          // WO-206 C: the digest sweep stops through a load
            tailForPause.GameplayStarted += Wo206OnGameplayStarted;  // WO-206 C: a new world epoch, the keyspace again
            tailForPause.GameplayStarted += Wo124OnGameplayStarted;  // WO-124: the joiner's load finished
            tailForPause.QuestLine += Wo137OnQuestLine;              // WO-137: dialogue lines (talking), player switches
            tailForPause.Wo144Line += Wo144OnEngineLine;             // WO-144: the engine's own reasons (refusals, dropped talks, scenes)
            tailForPause.LoadStarted += Wo124OnLoadStarted;          // WO-124
            tailForPause.LoadStarted += Wo189OnLoadStarted;          // WO-189 B1: a profile change while loading is the save's own state
            tailForPause.GameQuit += Wo124OnGameQuit;                // WO-124: quitting from the host's world
            tailForPause.SaveLoadAccepted += Wo124OnSaveLoadAccepted;   // WO-124
            tailForPause.SaveLoadAccepted += Wo175OnSaveLoadAccepted;   // WO-175: the loaded file, for the health check
            tailForPause.LoadFailedToMenu += Wo124OnLoadFailedToMenu;   // WO-124
            tailForPause.MainMenuShown += Wo124OnMainMenuShown;         // WO-124

            // A reconnect keeps the tail (and its last marker) alive, so seed
            // from it rather than waiting for the next checkpoint -- at a
            // handful of markers an hour that wait can be most of a session.
            _localObjective ??= tailForPause.LastStoryMarker;
        }

        var receiveTask     = ReceiveLoopAsync(stream, cts.Token);
        var pingTask        = PingLoopAsync(stream, cts.Token);
        var appearanceTask  = AppearanceLoopAsync(stream, cts.Token);
        var outfitWatchTask = Wo144OutfitWatchAsync(cts.Token);   // WO-144 2.1: an avatar's outfit is checked every 10 s

        // --- Position push loop ---
        try
        {
            int tickCount = 0;
            long totalReadMs = 0;
            long nowTimestamp = Stopwatch.GetTimestamp();
            long lastReArm = nowTimestamp;
            long lastDropHeartbeat = nowTimestamp;
            long lastGhostReconcile = nowTimestamp;
            long lastAggroSweep = nowTimestamp;
            long lastTimePoll = nowTimestamp;
            long lastTimeAnnounce = nowTimestamp;   // WO-88: periodic quiet clock announce
            long lastWeatherTick = nowTimestamp;
            long lastPositionHeartbeat = nowTimestamp;
            long lastCadenceReport = Stopwatch.GetTimestamp();   // WO-102 Phase 1
            long lastDropReport = 0;   // WO-110 R9
            long lastRequestSweep = Stopwatch.GetTimestamp();     // WO-102 Phase 5
            long lastNpcScan = Stopwatch.GetTimestamp();          // WO-102.5 Phase 2
            long lastQuestRepush = nowTimestamp;    // WO-98 Phase 7
            long lastSummary = nowTimestamp;        // WO-99 Phase 4
            long lastRespawnHeartbeat = nowTimestamp;   // WO-113
            long lastNativeHeartbeat = nowTimestamp;    // WO-118

            while (link.IsOpen)   // WO-127: TcpClient.Connected, or the Steam connection's state
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var state = await _transport.ReadPlayerStateAsync(cts.Token);
                sw.Stop();
                totalReadMs += sw.ElapsedMilliseconds;
                tickCount++;
                nowTimestamp = Stopwatch.GetTimestamp();

                // Re-arm the mod's own timer loops periodically (WO-13).
                // Loading a save destroys every pending Script.SetTimer in the
                // game, which kills the interp and label loops outright -- and
                // before the liveness check added in kdcmp.lua, left them
                // permanently unrestartable. Observed live: every remote
                // ghost frozen for the rest of the session after one save
                // load. StartInterp is idempotent and cheap (a stamp
                // comparison) so calling it on a slow cadence costs nothing
                // and makes the recovery automatic rather than a restart.
                if (IntervalElapsed(ref lastReArm, ReArmInterpInterval, nowTimestamp))
                {
                    // WO-28 Phase 0 found this was only half a fix. WO-13
                    // re-armed the interp loop and stopped there, but a save
                    // load kills the *emitter's* Script.SetTimer chain too --
                    // and the emitter is this client's only outbound channel.
                    // Measured live: after one reload the interp loop recovered
                    // in ~17 s while the emitter stayed dead for the rest of
                    // the session (heartbeat age climbing past 120 s), so the
                    // player transmitted no position at all and simply vanished
                    // for every peer, permanently. StartEmitter is idempotent
                    // and liveness-checked exactly like StartInterp, so calling
                    // it on the same cadence costs a stamp comparison.
                    //
                    // The transport's own latch has to be cleared as well or
                    // its StartAsync would never re-issue the command either.
                    try
                    {
                        await ExecLuaAsync("if KCD2MP_StartInterp then KCD2MP_StartInterp() end");
                        await ExecLuaAsync($"if KCD2MP_StartEmitter then KCD2MP_StartEmitter({config.EmitIntervalMs}) end");
                        // WO-32: the NPC-sync emit chain dies on a save load
                        // like every other Script.SetTimer chain (WO-13). Its
                        // own liveness stamp makes this a no-op while healthy.
                        // The puppet chain needs no re-arm: any inbound
                        // NpcStateDown restarts it via KCD2MP_ApplyNpcState.
                        await ExecLuaAsync("if KCD2MP_StartNpcSync and KCD2MP.npcSync and KCD2MP.npcSync.enabled then KCD2MP_StartNpcSync() end");
                        // WO-102 Phase 0: the agent's configured defaults are
                        // the session's starting toggle state; the mod
                        // mirrors them (source "agent" -> no echo back).
                        await ExecLuaAsync(FormattableString.Invariant(
                            $"if KCD2MP_Wo102Set then KCD2MP_Wo102Set(\"authority_host\", {(_hostAuthority ? "true" : "false")}, \"agent\") KCD2MP_Wo102Set(\"pos_native\", {(_posNative ? "true" : "false")}, \"agent\") KCD2MP_Wo102Set(\"npc_scan_native\", {(_npcScanNative ? "true" : "false")}, \"agent\") end"));
                        // WO-48: the item-sync tick is a Script.SetTimer chain
                        // like the others and dies with them on a save load.
                        await ExecLuaAsync("if KCD2MP_StartItemSync then KCD2MP_StartItemSync() end");
                        // WO-58: re-assert every known ghost name. A game
                        // restart mid-connection wipes the mod's Lua state
                        // while this agent's relay session lives on, and the
                        // relay only sends Name packets once -- so every
                        // ghost respawned into the fresh Lua was nameless
                        // and face-picked from the "Player<id>" fallback
                        // (both joiner kcd.logs of the 2026-08-25 session
                        // carry the "no Steam nick yet" spawn; "Player1"
                        // hashes to a female body). SetGhostName is a no-op
                        // in Lua when the name is already applied, so this
                        // costs a stamp comparison on the same cadence as
                        // the other re-arms.
                        foreach (var kv in _ghostNames.Where(kv => IsLivePeer(kv.Key)))   // WO-144: never a gone peer's name
                            await ExecLuaAsync(
                                $"if KCD2MP_SetGhostName then KCD2MP_SetGhostName(\"{kv.Key}\", \"{EscapeLua(kv.Value)}\") end");
                        // WO-94: level and current main quest survive in the
                        // agent but not in a restarted game's Lua; re-push
                        // them on the same cadence (idempotent in Lua).
                        PushQuestContext();
                        // WO-98 Phase 7: WO-96 re-pushed on every 2.5 s
                        // re-arm for as long as the pair differed -- ~50
                        // identical QUEST-DIVERGENCE lines per side in the
                        // 2026-09-15 logs, ten in one 21 s window. The
                        // re-push exists for a RESTARTED game's fresh Lua,
                        // so it now fires when the tail sees MOD INIT, with
                        // a 60 s heartbeat as the safety net.
                        if (_questRepushDue || IntervalElapsed(ref lastQuestRepush, QuestRepushHeartbeat, nowTimestamp))
                        {
                            _questRepushDue = false;
                            RepushQuestDivergences();   // WO-96
                        }
                        // WO-59 Thread C: re-assert stimulus-deafness on every
                        // live ghost. AI.SetIgnorant was applied exactly once
                        // at spawn with its result discarded, so a failed call
                        // or an engine-side reset left a ghost's brain fully
                        // perceptive with nothing ever noticing -- and a
                        // perceptive ghost brain is a real crime witness (the
                        // "caught stealing, killed by the ghost" report). One
                        // flag write per ghost per 2.5 s; failures log once.
                        await ExecLuaAsync("if KCD2MP_ReassertGhostIgnorance then KCD2MP_ReassertGhostIgnorance() end");
                    }
                    catch { }
                }

                // WO-48: re-broadcast my still-unclaimed drops so a peer who
                // joined after the drop still converges. Receivers dedupe by
                // dropId, so a resend costs nothing when everyone has it.
                if (IntervalElapsed(ref lastDropHeartbeat, ItemDropHeartbeatInterval, nowTimestamp)
                    && !_myOpenDrops.IsEmpty)
                {
                    foreach (var payload in _myOpenDrops.Values)
                        try { await SendItemDropAsync(stream, payload, cts.Token); } catch { }
                }

                // WO-28 Phase 0. A save load destroys every ghost entity while
                // KCD2MP.ghosts keeps a stale, non-nil reference to it, so
                // KCD2MP_UpdateGhost's own "spawn if missing" test never fires
                // again. Observed live: the nameplate carried on walking its
                // path with no body under it, indefinitely. The mod cannot
                // notice on its own without paying a world lookup on the hot
                // 20 ms path, so it is asked on a slow cadence from here.
                if (IntervalElapsed(ref lastGhostReconcile, ReconcileGhostsInterval, nowTimestamp))
                {
                    try { await ExecLuaAsync("if KCD2MP_ReconcileGhosts then KCD2MP_ReconcileGhosts() end"); }
                    catch { }
                }

                // WO-113: keep the DLL's session flag fresh -- idempotent, and
                // it is what re-arms the guard after a game restart reconnected
                // the pipe -- and re-announce our graves for late joiners (the
                // relay is stateless, like WO-48's drops).
                if (IntervalElapsed(ref lastRespawnHeartbeat, RespawnHeartbeatInterval, nowTimestamp))
                    _ = RespawnHeartbeatAsync(stream, announceGraves: (++_respawnHeartbeats % 6) == 0, cts.Token);

                // WO-118: the native writer's liveness, to Lua, once a second.
                if (IntervalElapsed(ref lastNativeHeartbeat, NativeHeartbeatInterval, nowTimestamp))
                    _ = NativeHeartbeatAsync(cts.Token);

                // WO-17: cheap when nothing is attached -- see the method doc.
                if (IntervalElapsed(ref lastAggroSweep, AggroSweepInterval, nowTimestamp))
                    _ = SweepAggroCooldownsAsync(cts.Token);

                // WO-88 finding 4: re-announce our clock about once a minute
                // while anyone is here. Consumed by the next world-time poll
                // (below), exactly like the connect-time and new-peer
                // announces; receivers apply forward-only and ignore reports
                // inside natural skew, so this is idle when clocks agree and
                // is what closes the gap when a reloader's own convergence
                // was lost or aimed at a stale private "session clock".
                if (IntervalElapsed(ref lastTimeAnnounce, TimeAnnounceInterval, nowTimestamp)
                    && !_localSkipActive && !_awaitSkipDoneTime
                    && _peerLastSeenUtc.Any(kv => (DateTime.UtcNow - kv.Value) < TimeSpan.FromMinutes(2)))
                {
                    _timeSyncPending = true;
                }

                // WO-38 Phase 1: poll the world clock on a slow cadence. Feeds
                // the clock-jump watcher (fast travel emits no confirmed skip
                // marker) -- the reading itself arrives as a time_now game
                // event, handled in OnGameEvent. One batched Lua call per
                // ~10 s; suppressed while our own marker-skip is resolving,
                // since the skip-end path requests the same reading itself.
                if (IntervalElapsed(ref lastTimePoll, TimePollInterval, nowTimestamp)
                    && !_localSkipActive && !_awaitSkipDoneTime)
                {
                    try { await ExecLuaAsync("if KCD2MP_ReportWorldTime then KCD2MP_ReportWorldTime() end"); }
                    catch { }
                }

                // WO-40 Phase 3: weather arbitration, checked every ~5 s.
                // All the real gates (authority, live peers, cadences) live
                // inside the tick.
                if (IntervalElapsed(ref lastWeatherTick, WeatherTickInterval, nowTimestamp))
                    WeatherArbiterTick();

                // WO-99 Phase 4: periodic MP-SUMMARY / MP-SUMMARY-MOD snapshot.
                if (IntervalElapsed(ref lastSummary, SummaryHeartbeat, nowTimestamp))
                {
                    try { PrintSessionSummary("periodic"); } catch { }
                }

                if (state.HasValue && _staleRun > 0)
                {
                    // WO-99 Phase 1: the mod's emitter is back (menu closed,
                    // load finished, cutscene over). One line per suspension.
                    Console.WriteLine($"[pos] mod emitter resumed after {_staleRun} stale heartbeat(s)");
                    _staleRun = 0;
                }
                if (!state.HasValue && _hasPushed
                    && IntervalElapsed(ref lastPositionHeartbeat, PositionHeartbeatInterval, nowTimestamp))
                {
                    // WO-99 Phase 1: no fresh sample -- the mod's emitter chain
                    // is halted (every Script.SetTimer stops in a menu, a
                    // loading screen, a cutscene, a dialogue: WO-78 "suspended
                    // != dead"). 2026-09-16: 100% of the >2.3 s inbound ghost
                    // gaps on both machines were this (the only packets that
                    // crossed were the 2.5 s re-arm running the emitter once,
                    // hence the observed ~20 s cadence), zero were transport.
                    // Re-send the last sample at the heartbeat cadence, flagged
                    // STALE, so a receiver can tell "paused" from "gone".
                    await SendPositionAsync(stream, _lastX, _lastY, _lastZ, _lastRotZ, _lastRiding, stale: true);
                    _stats.PosStaleOut++;
                    if (++_staleRun == 1)
                        Console.WriteLine("[pos] mod emitter silent -- sending stale heartbeats until it resumes");
                }
                // WO-102 Phase 1: cadence of the log path -- a seq change is one
                // fresh emitter line. Measured whatever the toggle says.
                if (_transport is LogTailGameTransport cadTail)
                {
                    long seqNow = cadTail.LatestSeq;
                    if (seqNow >= 0 && seqNow != _lastLogSeq)
                    {
                        if (_lastLogSeq >= 0 && seqNow < _lastLogSeq) _cadLog.Break();   // emitter restart
                        _lastLogSeq = seqNow;
                        _cadLog.Sample(NowMs());
                    }
                }
                // The native read, when the toggle is on and the mod's emitter is
                // live. The emitter's silence is the pause signal (menu, load,
                // cutscene -- WO-99 Phase 1) and the STALE heartbeat below keys
                // on it; the native read is not consulted while it is silent, so
                // a paused game never streams "live" frames.
                LocalState? nat = null;
                if (_posNative && state.HasValue)
                    nat = await ReadNativeStateAsync(state.Value, cts.Token);
                // WO-164 TR: the state block (gait, combat, the torch bit) is read natively even while the native POSITION is
                // refused -- in 0.47.0 one oracle refusal (the host mounted) stopped every state block for the rest of the session
                LocalState? natState2 = nat;
                if (nat is null && _posNative && state.HasValue && _posNativeRefusedByOracle)
                {
                    try { natState2 = await ReadLocalStateFirstAsync(cts.Token); } catch (OperationCanceledException) { throw; } catch { }
                }
                else if (!_posNative || !state.HasValue)
                    _cadNative.Break();
                if (IntervalElapsed(ref lastCadenceReport, CadenceReportInterval, nowTimestamp))
                    ReportCadence();
                if (IntervalElapsed(ref lastDropReport, DropReportInterval, nowTimestamp))
                    ReportDrops();   // WO-110 R9
                if (IntervalElapsed(ref lastRequestSweep, RequestResolveWindow, nowTimestamp))
                    SweepRequests();   // WO-102 Phase 5

                if (state.HasValue)
                {
                    var st = state.Value;
                    // WO-102 Phase 1: one frame, one read, one packet -- position,
                    // yaw, riding and body state all from the native sample when
                    // there is one; the log line otherwise (0.23.2 behaviour).
                    float x, y, z, rotZ; bool riding; LocalBodyState? local = null;
                    if (nat is LocalState ns)
                    {
                        x = ns.X; y = ns.Y; z = ns.Z; rotZ = ns.RotZ; riding = Wo172Riding(ns.IsRiding); local = ns.Body;   // WO-172 R1
                    }
                    else
                    {
                        x = st.X; y = st.Y; z = st.Z; rotZ = st.RotZ; riding = Wo172Riding(st.IsRiding);   // WO-172 R1
                    }
                    Wo127NoteLocal(x, y, z, riding);   // WO-127: the leash recorder's host/joiner anchor

                    // WO-28 Flows A and C ride the same sample the position
                    // push already reads, so neither adds a read of its own.
                    // Both are no-ops on a v1 emit line, where Health/IsDead
                    // are null -- "unknown, leave it alone".
                    await SendPlayerStateIfChangedAsync(stream, st, cts.Token);
                    await SendDeathIfNewAsync(stream, st, cts.Token);

                    // Update voice local position and recalculate all player volumes.
                    // WO-154: one read -- the mod menu can close it from another thread.
                    if (_voice is { } voiceNow)
                    {
                        voiceNow.LocalPos = (x, y, z);
                        voiceNow.UpdateAllVolumes();
                    }

                    // WO-102.5 Phase 2: its own cadence, independent of the
                    // position tick's -- this feeds a background candidate
                    // list, not a per-frame read.
                    // WO-110 R13: under host authority only the owner's Lua
                    // ever consumes the push (a non-authority's
                    // KCD2MP_NpcSyncTick returns before the rescan runs), so
                    // the joiner used to walk every entity on its main thread
                    // every 2 s and hold the pipe for nothing. Gate on the
                    // relay's CombatRole; the claim model (host authority off)
                    // still needs candidates on every machine.
                    bool scanWanted = _isDamageAuthority || !_hostAuthority;
                    if (_npcScanNative && !scanWanted && !_npcScanSkipLogged)
                    {
                        _npcScanSkipLogged = true;
                        Console.WriteLine("MP-NPCSCAN dir=native verdict=skipped reason=not-authority -- this machine renders puppets, it does not own NPCs (WO-110 R13)");
                    }
                    else if (_npcScanNative && scanWanted && _npcScanSkipLogged)
                    {
                        _npcScanSkipLogged = false;
                        Console.WriteLine("MP-NPCSCAN dir=native verdict=resumed reason=authority-acquired");
                    }
                    if (_npcScanNative && scanWanted && IntervalElapsed(ref lastNpcScan, NpcScanInterval, nowTimestamp))
                        _ = NpcScanTickAsync(x, y, z, cts.Token);

                    bool posHeartbeat = IntervalElapsed(
                        ref lastPositionHeartbeat, PositionHeartbeatInterval, nowTimestamp);
                    // WO-121: the v8 state block is change-gated on its own, and
                    // a change sends a packet even when the body stood still (a
                    // block raised, a crouch, combat mode entered).
                    Wo121State2For(natState2, nowTimestamp, consume: false, out bool st2Due);
                    if (!_hasPushed || HasChanged(x, y, z, rotZ) || posHeartbeat || st2Due)
                    {
                        bool moved = !_hasPushed || HasChanged(x, y, z, rotZ);
                        _hasPushed = true;
                        _lastX = x; _lastY = y; _lastZ = z; _lastRotZ = rotZ; _lastRiding = riding; Volatile.Write(ref _w230LastPosMs, Environment.TickCount64);
                        // WO-100.5 Phase 2: published at the position stream's
                        // own cadence, with no debouncing, smoothing or
                        // hold-and-confirm. WO-100 S10.2 settled that live: the
                        // MoveSpeed/MoveDir tags are stable continuous state
                        // (6.3 s of unbroken run+forward at 50 ms) and the
                        // earlier "flicker" was 300 ms sampling over tapped
                        // keys. Adding smoothing here would be inventing a
                        // problem the engine does not have.
                        if (nat is null) local = await ReadLocalBodyStateAsync(cts.Token);   // log path: the separate 0x09 read, as before
                        _w211LastOwnPos = (x, y, z, rotZ);   // WO-211 A.2.3: where this player stood at a drop
                        await SendPositionAsync(stream, x, y, z, rotZ, riding,
                                                state2: Wo121State2For(natState2, nowTimestamp, consume: true, out _));
                        // WO-100.5 Phase 3: the accepted input rides the same
                        // read -- one pipe round trip serves both channels.
                        if (local is LocalBodyState lb)
                            await SendAttackEdgeAsync(stream, lb, cts.Token);
                        if (moved)
                            Console.WriteLine($"[pos] {x:F1} {y:F1} {z:F1}  rot={rotZ:F2}  riding={riding}  read={sw.ElapsedMilliseconds}ms path={(nat is null ? "log" : "native")}");
                    }
                }

                // Drain captured voice frames and send to server.
                // WO-154: only while voice is on -- a frame left over from before an off is dropped.
                while (_voiceQueue.TryDequeue(out var voiceFrame))
                    if (_voice is not null) await SendVoiceAsync(stream, voiceFrame);

                // Send everything the receive loop buffered this tick as one call. WO-207 B.3: asked for, never waited for (this loop
                // sends this player's position: it must not stand still behind the game's console).
                if (W207("queue_decouple")) _transport.RequestFlush();
                else await _transport.FlushAsync(cts.Token);

                // Print average read time every 100 ticks
                if (tickCount % 100 == 0)
                    Console.WriteLine($"[stat] avg read={totalReadMs / tickCount}ms over {tickCount} ticks");

                await Task.Delay(TickMs);
            }
        }
        finally
        {
            try { PrintSessionSummary("disconnect"); } catch { }   // WO-98 Phase 6
            try { Wo213OnDisconnect(); } catch { }                 // WO-213 A.1: the connection's per-kind totals
            Wo213StopWriter();                                     // WO-213 C
            // WO-211 A.1: a joiner in the host's world whose link dropped (not the agent stopping) holds there while it reconnects --
            // decided before the per-WO teardowns below, which read it (the save lock stays, the leave does not run, the host stays shown)
            if (!appCt.IsCancellationRequested) { try { await Wo211TryHoldAsync("relay-lost"); } catch (Exception ex) { Console.WriteLine($"WO211-LINK hold failed: {ex.Message}"); } }
            _stats = new SessionCounters();
            _peerCutscene.Clear();
            cts.Cancel();
            try { await receiveTask;     } catch { }
            try { await pingTask;        } catch { }
            try { await appearanceTask;  } catch { }
            try { await outfitWatchTask; } catch { }
            Wo154VoiceSessionEnd();   // the microphone closes (WO-154: under the switch's lock)

            if (_transport is LogTailGameTransport tailForPause2)
            {
                tailForPause2.PauseStateChanged -= OnLocalPauseDetected;
                tailForPause2.MenuCloseSound -= OnLocalMenuCloseSound;
                tailForPause2.SkipTimeStateChanged -= OnLocalSkipTime;
                tailForPause2.StoryBeatDetected -= OnLocalStoryBeat;   // WO-90
                tailForPause2.SaveInitiated -= Wo174OnSaveInitiated;    // WO-174
                tailForPause2.LevelDetected -= OnLocalLevel;            // WO-94
                tailForPause2.CutsceneStateChanged -= OnLocalCutscene;  // WO-94
                tailForPause2.PlayerTeleported -= OnLocalTeleport;      // WO-94
                tailForPause2.FastTravelStateChanged -= Wo114OnLocalFastTravel;   // WO-114
                tailForPause2.FastTravelRefused -= Wo114OnFastTravelRefused;       // WO-114
                tailForPause2.CutsceneEdge -= OnLocalCutsceneEdge;      // WO-98 Phase 5
                tailForPause2.ModInitDetected -= OnModInitDetected;     // WO-98 Phase 7
                tailForPause2.GameplayStarted -= Wo122OnGameplayStarted; // WO-122
                tailForPause2.AutoSaveRefused -= Wo122OnAutoSaveRefused; // WO-122
                tailForPause2.GameplayStarted -= Wo123OnGameplayStarted; // WO-123
                tailForPause2.LoadStarted -= Wo123OnLoadStarted;         // WO-123
                tailForPause2.GameplayStarted -= Wo124OnGameplayStarted; // WO-124
                tailForPause2.QuestLine -= Wo137OnQuestLine;              // WO-137
                tailForPause2.Wo144Line -= Wo144OnEngineLine;             // WO-144
                tailForPause2.LoadStarted -= Wo124OnLoadStarted;         // WO-124
                tailForPause2.GameQuit -= Wo124OnGameQuit;               // WO-124
                tailForPause2.SaveLoadAccepted -= Wo124OnSaveLoadAccepted;  // WO-124
                tailForPause2.LoadFailedToMenu -= Wo124OnLoadFailedToMenu;  // WO-124
                tailForPause2.MainMenuShown -= Wo124OnMainMenuShown;        // WO-124
                // WO-228 item 1: six handlers were added at every session start and never taken off -- after one reconnect inside an agent
                // process every scene stage was handled twice (the field: each scene end logged two and three times)
                if (W228On("w228_scene_close"))
                {
                    tailForPause2.SceneStage -= Wo151OnSceneStage;
                    tailForPause2.SceneStage -= Wo167OnSceneStage;
                    tailForPause2.LoadStarted -= Wo206OnLoadStarted;
                    tailForPause2.GameplayStarted -= Wo206OnGameplayStarted;
                    tailForPause2.LoadStarted -= Wo189OnLoadStarted;
                    tailForPause2.SaveLoadAccepted -= Wo175OnSaveLoadAccepted;
                }
            }
            _sendPauseIfChanged = null;
            _sendPlayerHit = null;
            _sendNpcState = null;
            _sendNpcDrag = null;
            _resyncStream = null;   // WO-102 Phase 6
            _sendNpcDeath = null;
            _sendTimeSkip = null;
            _sendHorseInfo = null;
            _sendCombatEvent = null;
            _sendWeather = null;
            _sendItemDrop = null;
            _sendItemClaim = null;
            Wo228Reset("disconnect");   // WO-228: the scene boards, the hold
            Wo226DuelOnDisconnect();   // WO-226 Phase 3: a duel is off, nobody lost (before friendly fire goes back to its default)
            Wo121OnDisconnect();   // WO-121
            await Wo122OnDisconnectAsync();   // WO-122: the joiner may save again
            await Wo123OnDisconnectAsync();   // WO-123: a paused host resumes; a joiner's staging goes
            await Wo124OnDisconnectAsync();   // WO-124: a joiner in the host's world leaves it
            await Wo114OnDisconnectAsync();   // WO-114: the leash, the partner, the fast-travel block
            await Wo131OnDisconnectAsync();   // WO-131: copy guards off, parked bodies given back
            await Wo134OnDisconnectAsync();   // WO-134: the host ledger flushed, the mod told
            Wo135OnDisconnect();              // WO-135
            Wo132OnDisconnect();              // WO-132: engaged copies released
            await Wo137OnDisconnectAsync();   // WO-137: quest sync off, talk holds released
            await Wo138OnDisconnectAsync();   // WO-138: the native sender, the levers and the hold off
            await Wo139OnDisconnectAsync();   // WO-139: holds released, the detector and the punishment gate off
            await Wo140OnDisconnectAsync();   // WO-140: the sleep gate off, no vote kept
            await Wo141OnDisconnectAsync();   // WO-141: no capture, no apply, the writer takes every body back
            await Wo154MenuOnDisconnectAsync();   // WO-154 7b: no session -- fast travel given back
            await Wo143OnDisconnectAsync();   // WO-143: nothing captured or applied, the temporary tools taken back
            await Wo148OnDisconnectAsync();   // WO-148: every partner's carry set down here
            _myOpenDrops.Clear();
            // WO-113: no relay, no session -- the DLL's guard stands down
            // (vanilla death), and every peer's mirror gravestone goes.
            _combat.OnLocalRespawned = null;
            _combat.OnLocalGrave = null;
            try { await _combat.SetSessionAsync(false); } catch { }
            try { await _combat.MirrorGraveAsync(2, 0xFF, 0, 0, 0, 0); } catch { }
            _sessionWeatherProfile = null;
            _lastAppliedWeatherProfile = null;
            _weatherNextRepickUtc = DateTime.MinValue;
            _weatherNextHeartbeatUtc = DateTime.MinValue;
            _soulNameByGuid.Clear();
            _soulGuidByName.Clear();
            lock (_timeSkipLock) { _pendingTimeSkip = null; }
            _localSkipActive = false;
            _awaitSkipDoneTime = false;
            _lastPolledWorldTime = null;
            _fastAdvanceActive = false;

            // Stop pumping the interp tick. Nothing else would: the pump is
            // driven off the local menu signal, and a menu that is still open
            // when the socket drops never delivers its "exited" edge.
            StopInterpPump();

            // The relay drops our sessions when the socket closes, so local
            // state has to go too or a reconnect would think it is still busy.
            Interactions?.Reset();
            Interactions = null;
            Dice = null;
            _diceIpcServer?.Stop();
            _diceIpcServer = null;
            _ghostNames.Clear();
            _ghostReleaseVersions.Clear();
            Wo144OnRelayLost();   // WO-144: no relay, no partners
            _discordPresence?.ResetForReconnect();

            // WO-110 R11 (docs/WO-109-audit.md R11): these two used to go into
            // the BATCH, which is flushed only by the next connected main loop
            // or a clean dispose -- so on a relay drop, a crash that still ran
            // this finally, or the launcher's stop, they were queued and never
            // sent. ExecuteNowAsync sends immediately (one round trip each).
            // A hard process kill still runs nothing here; for that case the
            // peer's ghost removal is the RELAY's Disconnect broadcast, and the
            // local NPCs resume through Lua's own silence path (release +
            // dwell), which needs no agent.
            if (_w211Holding) Console.WriteLine("The host's figure stays through the link hold (WO-211 A.1)...");
            else
            {
                Console.WriteLine("Removing all ghosts (sent now, not batched -- WO-110 R11)...");
                try { await _transport.ExecuteNowAsync("KCD2MP_RemoveAllGhosts()"); }
                catch (Exception ex) { Console.WriteLine($"[disconnect] RemoveAllGhosts did not send: {ex.Message}"); }
            }
            // WO-102.5 Phase 1: guarantee resume when THIS agent goes away --
            // closed, crashed, or the relay dropped it. The game and its Lua
            // state keep running without us, so whatever it still believes is
            // paused must not be left that way.
            try { await _transport.ExecuteNowAsync("if KCD2MP_Wo102ResumeAll then KCD2MP_Wo102ResumeAll(\"agent-disconnect\") end"); }
            catch (Exception ex) { Console.WriteLine($"[disconnect] Wo102ResumeAll did not send: {ex.Message}"); }
            // WO-207 C.2: the session is over -- the player's own background setting back (sent now, like the two above)
            try { await _transport.ExecuteNowAsync(Wo207KeepAwakeLua(false)); }
            catch (Exception ex) { Console.WriteLine($"[disconnect] the keep-awake release did not send: {ex.Message}"); }
        }
    }

    // -------------------------------------------------------------------------
    // Background rotation + riding state loop (every RotStateIntervalMs)
    // -------------------------------------------------------------------------

    /// <summary>
    /// WO-98 Phase 1: fold one ClockSyncDown reply into the running estimate.
    /// offset = ((t1-t0)+(t2-t3))/2 is the relay's clock minus ours; the relay
    /// runs on the host, so on a joiner this IS the host-vs-joiner skew.
    /// Logs MP-CLOCK on the 1st and 5th sample and every 30 s after, and
    /// pushes the median to the mod on the same cadence.
    /// </summary>
    private void OnClockSample(long t0, long t1, long t2, long t3)
    {
        double offsetMs = ((t1 - t0) + (t2 - t3)) / 2.0 / TimeSpan.TicksPerMillisecond;
        double rttMs    = ((t3 - t0) - (t2 - t1)) / (double)TimeSpan.TicksPerMillisecond;
        if (rttMs < 0 || rttMs > 5000) return;   // a wall-clock step landed mid-sample; not a measurement
        double off, rtt; int n; bool logDue;
        lock (_clockLock)
        {
            _clockSamples.Add((offsetMs, rttMs));
            if (_clockSamples.Count > ClockSamplesKept) _clockSamples.RemoveAt(0);
            _clockSampleCount++;
            var offs = _clockSamples.Select(s => s.OffsetMs).OrderBy(v => v).ToArray();
            var rtts = _clockSamples.Select(s => s.RttMs).OrderBy(v => v).ToArray();
            off = offs[offs.Length / 2];
            rtt = rtts[rtts.Length / 2];
            _clockOffsetMs = off;
            _clockRttMedianMs = rtt;
            n = _clockSampleCount;
            long now = Stopwatch.GetTimestamp();
            logDue = n == 1 || n == 5 || (now - _lastClockLogTimestamp) >= Stopwatch.Frequency * 30;
            if (logDue) _lastClockLogTimestamp = now;
        }
        TeeTextWriter.ClockOffsetMs = off;
        if (!logDue) return;
        Console.WriteLine(FormattableString.Invariant(
            $"MP-CLOCK offset_ms={off:F1} rtt_ms={rtt:F1} n={n} sample_offset_ms={offsetMs:F1} sample_rtt_ms={rttMs:F1}"));
        _ = ExecLuaAsync(FormattableString.Invariant(
            $"if KCD2MP_SetClockOffset then KCD2MP_SetClockOffset({off:F1},{rtt:F1},{n}) end"));
    }

    private async Task PingLoopAsync(Stream stream, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(2000, ct);
                long ts = DateTime.UtcNow.Ticks;
                var tsBytes = new byte[8];
                BinaryPrimitives.WriteInt64LittleEndian(tsBytes, ts);
                _pingsSent[ts] = System.Diagnostics.Stopwatch.GetTimestamp();
                var packet = new byte[3 + 8];
                packet[0] = Protocol.Ping;
                BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), 8);
                tsBytes.CopyTo(packet, 3);
                await WritePacketAsync(stream, packet, ct);

                // WO-98 Phase 1: one clock-offset sample per ping. Stamped
                // immediately before the write so t0 is as close to the wire
                // as this code can get it.
                var cs = new byte[3 + Protocol.ClockSyncUpPayloadLen];
                cs[0] = Protocol.ClockSyncUp;
                BinaryPrimitives.WriteUInt16LittleEndian(cs.AsSpan(1), (ushort)Protocol.ClockSyncUpPayloadLen);
                BinaryPrimitives.WriteInt64LittleEndian(cs.AsSpan(3), DateTime.UtcNow.Ticks);
                await WritePacketAsync(stream, cs, ct);
            }
            catch (OperationCanceledException) { break; }
            catch { break; }
        }
    }

    // -------------------------------------------------------------------------
    // Appearance poll loop (WO-9)
    // -------------------------------------------------------------------------

    /// <summary>How often the local player's equipped set is checked for a change.</summary>
    private const int AppearancePollMs = 3000;

    /// <summary>
    /// Polls the local player's equipped item classes on a slow timer and
    /// sends an Appearance packet only when the set actually changed, plus an
    /// unconditional resend every <see cref="Protocol.AppearanceHeartbeatSeconds"/>
    /// so a peer who connects after the last real change still converges --
    /// the relay does not remember or replay it for a late joiner.
    ///
    /// A poll on a multi-second timer is deliberate, not a placeholder: outfit
    /// changes are a player action, not a per-frame concern, and this is the
    /// same reasoning WO-1 applied to the position tick versus a slower yaw
    /// refresh. Reading a preset id off spawn state was tried and rejected in
    /// Phase 0 -- see docs/WO-9-appearance-sync.md -- because a player who
    /// re-equips by hand instead of via a preset leaves BaseClothingPreset all
    /// zero, so only the per-item read is trustworthy.
    /// </summary>
    private async Task AppearanceLoopAsync(Stream stream, CancellationToken ct)
    {
        long lastSentTimestamp = 0; // zero forces the first successful poll to send
        var heartbeatInterval = TimeSpan.FromSeconds(Protocol.AppearanceHeartbeatSeconds);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // WO-144 2.1: no world, no Henry to read -- the menu and a load are not a failed read
                if (_where is GameWhere.Menu or GameWhere.Loading) { await Task.Delay(1000, ct); continue; }
                var current = await _transport.ReadEquippedItemClassesAsync(ct);
                if (_w137HostPlayer != 0)
                {
                    int k = current?.Length ?? -1;
                    if (k != _w228ReadCount)
                    {
                        _w228ReadCount = k;
                        Console.WriteLine($"W228-FIGURE while this game plays player {_w137HostPlayer} the equipped-set read gives {(k < 0 ? "no answer" : k + " item class(es)")}");
                    }
                }
                else _w228ReadCount = -2;
                bool bare = Wo228EmptyOutfitWorn(current?.Length ?? -1);   // WO-228: the other character, stripped by the story
                if (current is null)
                {
                    // WO-59: a failed read (either endpoint timed out) is not
                    // an empty outfit. Acting on it was the host-outbound half
                    // of the one-way clothing asymmetry: the busy host's
                    // partial reads went out as real changes and peers
                    // stripped half the outfit. Skip the poll; the next good
                    // read diffs against _lastSentAppearance and self-heals.
                    // WO-153 3: every field failure sat on a game stall (a level load, a 25 s GPU hang, a 1.5 s hitch) and
                    // healed by itself; the poll still runs every 3 s, it is only the outfit that is not acted on. Said once
                    // the game has not answered three polls in a row, and in words that are true.
                    if (++_appearanceReadFails >= 3 && !_appearanceReadDown)
                    {
                        _appearanceReadDown = true;
                        Console.WriteLine("[appearance] the game has not answered the equipped-set read three times in a row -- the outfit is left as it was; the read goes on every 3 s and is acted on again when it answers");
                    }
                }
                else if (current.Length > 0 || bare)
                {
                    _appearanceReadFails = 0;
                    if (_appearanceReadDown)
                    {
                        _appearanceReadDown = false;
                        Console.WriteLine("[appearance] local equipped-set read recovered");
                    }
                    var currentSet = new HashSet<Guid>(current);
                    bool changed = _lastSentAppearance is null || !currentSet.SetEquals(_lastSentAppearance);
                    bool heartbeatDue = lastSentTimestamp == 0
                        || Stopwatch.GetElapsedTime(lastSentTimestamp) >= heartbeatInterval;
                    bool forced = _forceAppearanceResync;

                    if (changed || heartbeatDue || forced)
                    {
                        var items = currentSet.Count <= Protocol.MaxAppearanceItems
                            ? [.. currentSet]
                            : currentSet.Take(Protocol.MaxAppearanceItems).ToArray();
                        await SendAppearanceAsync(stream, items, ct);
                        _lastSentAppearance = currentSet;
                        lastSentTimestamp = Stopwatch.GetTimestamp();
                        _forceAppearanceResync = false;
                        Console.WriteLine($"[appearance] sent {items.Length} item class(es)" +
                            (forced ? " (forced)" : changed ? "" : " (heartbeat)"));
                    }
                }
            }
            catch (Exception ex) { Console.WriteLine($"[appearance] poll failed: {ex.Message}"); }

            try { await Task.Delay(AppearancePollMs, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>
    /// The ghost's spawn-time outfit AND weapon (kdcmp.lua's
    /// <c>KCD2MP.armorPresets.white_red</c>, applied via
    /// <c>EquipClothingPreset</c> + <c>EquipWeaponPreset</c> in
    /// <c>KCD2MP_SpawnGhost</c>), mirrored here as data -- same rule as the
    /// animation tables: port it, never regenerate it. This exists so the
    /// *first* appearance diff for a ghost has something to unequip. Without
    /// it, the preset's own items are never in <see cref="_ghostAppearance"/>
    /// (they were never applied through this path, only at spawn), so the
    /// diff would only ever add to the preset and never remove from it -- a
    /// real player wearing nothing like full plate would still show a ghost
    /// head-to-toe in the spawn preset with their actual gear invisible
    /// underneath. Observed live, WO-9 Phase 2: the only visible difference
    /// before this fix was a gambeson collar peeking out from under an
    /// otherwise-unchanged suit of plate.
    ///
    /// The weapon entry (WO-10) is the identical trap for
    /// <c>EquipWeaponPreset(p.weapons)</c>, which the WO-9 session never
    /// noticed because it only looked at armor: a spawned ghost carries
    /// <c>sermiry_longSwordMenhart</c> from the <c>kkut_menhart</c> weapon
    /// preset the moment it exists, confirmed live by reading a freshly
    /// spawned ghost's own EquippedWeaponsByClassId (WO-10). Left unseeded,
    /// the first weapon diff would only ever add a player's real weapon
    /// alongside the preset's sword rather than replacing it.
    /// </summary>
    private static readonly Guid[] GhostSpawnPresetItems =
    [
        Guid.Parse("a8b22da0-e42e-4d79-abe7-52e6eebad6eb"), // LegsBrigandine04
        Guid.Parse("cc1adb78-fa5a-45c9-be7b-b7b50e182cb3"), // LegsPadded01
        Guid.Parse("36a701ed-2144-452a-b113-385efba2c0d1"), // knackersGloves
        Guid.Parse("46b051c4-d4e2-4f3a-8b88-e3f64dae4618"), // GambesonLong01
        Guid.Parse("1aadf1e5-c37b-41c3-bc65-354187022c91"), // Brigandine10
        Guid.Parse("a5322fcd-27b4-4f4e-bfbf-49c519c74c74"), // ArmPlate04
        Guid.Parse("cfc1fd72-dbb7-49a4-8713-6acf215a72be"), // CoifMail01
        Guid.Parse("b6fe59ec-c854-402a-848e-a77f55661c19"), // BascinetVisor05
        Guid.Parse("a06cfbf0-3d59-4003-89d4-69a82eb735af"), // BootsKnee03
        Guid.Parse("204c1852-dd30-42ae-9317-bc3123a3e301"), // sermiry_longSwordMenhart (kkut_menhart weapon preset)
    ];

    /// <summary>
    /// WO-40 Phase 10: quest-item ALIAS classes -> their real source item.
    /// The 2026-08-18 session's clothing failures were item-specific, not
    /// directional-by-architecture: PB's outfit contained several
    /// alias_prepadeni_* rows (ItemAlias entries, some IsQuestItem="true"),
    /// and an alias class can fail to create/equip/render on a ghost soul
    /// (observed: alias_prepadeni_collarChain never equipped through four
    /// full 10 s retry cycles). An alias looks identical to its source item,
    /// so receivers substitute the source class before equipping. All 40
    /// ItemAlias rows from the shipped item.xml (this game version).
    /// </summary>
    private static readonly Dictionary<Guid, Guid> ItemAliasToSource = new()
    {
        [Guid.Parse("08c35fd2-9f7d-427e-bbfa-007d51773940")] = Guid.Parse("dea2883f-6bd9-4f6e-bae8-80322d428652"),
        [Guid.Parse("127b31c2-a47a-45d7-927b-94eadd40a61c")] = Guid.Parse("505b8feb-9447-462f-ab3d-68557f89d9f3"),
        [Guid.Parse("205aec51-1cde-4618-95c2-84c4ba8ab83d")] = Guid.Parse("6dc80a04-dad0-4259-a854-e085caa74cc1"),
        [Guid.Parse("25893637-c2a6-45c1-8de3-0371dd49f7bb")] = Guid.Parse("07016792-531f-4ef2-8c3c-ea7566326c04"),
        [Guid.Parse("292a24a8-556e-43ff-ac73-ddef833399fb")] = Guid.Parse("3b97b6ed-09dd-428c-ad6b-b0888ac0ec1b"),
        [Guid.Parse("2ebd6f82-4495-47df-8079-d79ee1470cd2")] = Guid.Parse("0b4e244a-e3de-4502-afd0-fb7fe309629a"),
        [Guid.Parse("2f13a4b9-22c1-40b3-95df-a1436eb07577")] = Guid.Parse("036661e4-4556-4295-82f3-264e48cb2d49"),
        [Guid.Parse("3269615a-4b22-4f39-8f1f-e33bb44ea1a7")] = Guid.Parse("f879ac63-2ce2-4114-83a2-89643c1ed102"),
        [Guid.Parse("33d169b5-b511-4149-ae1b-96d964ddd15a")] = Guid.Parse("ec7148ad-7998-455d-ade8-7bddf358d515"),
        [Guid.Parse("391b0fdc-b7a2-443a-9dc6-3c51cd11e3f1")] = Guid.Parse("81e27f41-709f-47c8-96b3-8f8c9619d2fa"),
        [Guid.Parse("3fc9d5f4-1e24-4d52-b4ea-64d79565d973")] = Guid.Parse("ab25a50a-7836-47a9-acb2-5fd93684b8c5"),
        [Guid.Parse("45a8290d-4491-43bc-8d2e-c5962b94ed50")] = Guid.Parse("6f6bc011-d298-4f69-8877-71f94abe6d9e"),
        [Guid.Parse("469fdbf9-4e6a-4ab6-b52b-b7ffb4241aa8")] = Guid.Parse("40411559-a4bc-44e7-8f2e-8d4d510426e5"),
        [Guid.Parse("4ee86b89-aa4e-49b5-99a6-60617996ac19")] = Guid.Parse("942a42a0-5c46-4c46-983a-71d86adb43c4"),
        [Guid.Parse("556de5e7-350a-4b85-963d-6d6753f0ced9")] = Guid.Parse("272357ec-8722-4b1d-9ee7-03f29ab465ef"),
        [Guid.Parse("5bf2deb5-22b7-4d21-9f37-7892205fd204")] = Guid.Parse("18f3756f-9d76-48a4-afa5-72f4ccc0e16b"),
        [Guid.Parse("5e90d505-f647-4fbb-9a82-a9bfa1633e19")] = Guid.Parse("56271b31-57c1-443a-8d97-9524ee2a8240"),
        [Guid.Parse("6a5aba05-bbb5-45f6-83a8-c45128c586c5")] = Guid.Parse("2529e246-6f1b-4529-8d6b-64245207bae8"),
        [Guid.Parse("73b693a0-8dda-456e-8590-a2f291a1bccc")] = Guid.Parse("29a4f58e-6e00-4f9c-9273-1a76e0eccff0"),
        [Guid.Parse("7857db34-2407-4585-a4a7-d7546be3cf81")] = Guid.Parse("4ea3ec22-970d-4ac7-b802-e801e0340253"),
        [Guid.Parse("7b31ad0f-1443-4421-a43f-f380dde5bdf0")] = Guid.Parse("3a640e5d-d8bd-4e8b-b61d-8cd5180e79e7"),
        [Guid.Parse("7d45902e-57ea-43e7-96bc-71dc79caedae")] = Guid.Parse("942a42a0-5c46-4c46-983a-71d86adb43c4"),
        [Guid.Parse("a4d57e1d-217a-4f02-84a2-4052b4cf150a")] = Guid.Parse("a8723887-ac6e-45a0-a6a4-0cf905716b6d"),
        [Guid.Parse("a8d552a9-3f9b-4e4e-b032-7328bdac5d96")] = Guid.Parse("8662ab7a-6af0-468a-8bce-a1a8768c24b7"),
        [Guid.Parse("ab5b3ad5-5bb5-4fe9-a5bb-8ee1c4f713b5")] = Guid.Parse("0a8b54b4-93f5-4b21-bb1e-4bc94b9724b4"),
        [Guid.Parse("ac508737-02c0-4780-a226-32975ed1b2f4")] = Guid.Parse("f2e16499-8a27-4acc-a4af-f29e00300507"),
        [Guid.Parse("b24cef83-a8d7-4d2a-9ae0-079beccfa9df")] = Guid.Parse("3a640e5d-d8bd-4e8b-b61d-8cd5180e79e7"),
        [Guid.Parse("b5704a7a-2cd7-41c0-9705-4df6ca723d21")] = Guid.Parse("0cb47176-06c5-42a9-8d70-969e917eb999"),
        [Guid.Parse("b7ff26f3-24a4-46c2-97b8-655da1827190")] = Guid.Parse("42e54d97-6e63-4e50-a09d-325ef4dd2286"),
        [Guid.Parse("b862b26e-0ec4-4932-89ca-e99c05c970e1")] = Guid.Parse("a363573e-57dd-4eda-9b44-d9d9ddf47a5d"),
        [Guid.Parse("b867dd0e-1bfe-40e9-b114-4b126a3ff1b0")] = Guid.Parse("c164f346-0463-4116-b790-094b11274e5e"),
        [Guid.Parse("c1dd4160-f2bd-4451-87c0-05ccdcf1be0f")] = Guid.Parse("3c056762-3e14-471a-8f0e-8d57919fb9c4"),
        [Guid.Parse("c86aa334-66e2-43f4-8fbf-1f65bdc09dbe")] = Guid.Parse("059893ea-3aef-48b3-b1ce-7eb3391fa028"),
        [Guid.Parse("cb8ab8cb-949a-4e9f-910a-0a7dfd5b9cac")] = Guid.Parse("4835b390-05a4-42d8-a77d-d4fb30ea03d9"),
        [Guid.Parse("cbac5af5-ce2a-43fc-acf9-e979fda27915")] = Guid.Parse("272357ec-8722-4b1d-9ee7-03f29ab465ef"),
        [Guid.Parse("cd7ac55b-4bda-43d6-a58d-331a30733eda")] = Guid.Parse("1113ab25-a055-478e-b0c9-42b5d0cb2c6d"),
        [Guid.Parse("d192726b-1170-47fb-aa1a-300b9aad7d4a")] = Guid.Parse("ea84be32-b3fc-4dfa-8dab-7169bd9e441d"),
        [Guid.Parse("d6ead753-0660-491a-b093-8654290841cd")] = Guid.Parse("5dd0afa5-3c76-475c-9775-6ed5c69132fd"),
        [Guid.Parse("e485dff2-7673-4b2b-9f5e-770b5bbcd800")] = Guid.Parse("d7b58b33-f452-4408-ba18-e8618eb3f1dd"),
        [Guid.Parse("ef6eb320-91c3-4f8e-a5c5-3640fe19a0da")] = Guid.Parse("4ea3ec22-970d-4ac7-b802-e801e0340253"),
    };

    /// <summary>
    /// WO-47: the swing spec for this ghost's currently-synced weapon, from
    /// the shipped-table catalog; the WO-46 longsword constant when the
    /// catalog is unavailable, still loading, or has no row for the weapon.
    /// The appearance set is seeded with the spawn preset (longsword), so a
    /// ghost that has not yet received an Appearance packet resolves to the
    /// longsword rows -- the same visual WO-46 shipped.
    /// </summary>
    /// <summary>
    /// WO-47: the ghost's equipped Oversized-slot item class (halberd/polearm),
    /// or null when it has none / the catalog is unavailable.
    /// </summary>
    private Guid? OversizedItemFor(byte ghostId)
    {
        var catalog = _swingCatalog.IsCompletedSuccessfully ? _swingCatalog.Result : null;
        if (catalog is null || !_ghostAppearance.TryGetValue(ghostId, out var applied))
            return null;
        Guid[] snapshot;
        lock (applied) snapshot = [.. applied];
        return catalog.OversizedItemOf(snapshot);
    }

    private string ResolveSwingSpec(byte ghostId)
    {
        var catalog = _swingCatalog.IsCompletedSuccessfully ? _swingCatalog.Result : null;
        if (catalog is null || !_ghostAppearance.TryGetValue(ghostId, out var applied))
            return NativeSwingFragmentSpec;

        Guid[] snapshot;
        lock (applied) snapshot = [.. applied];
        int idx = _ghostSwingIndex.AddOrUpdate(ghostId, 0, static (_, v) => v + 1);
        string? spec = catalog.SpecFor(snapshot, idx, out string weaponName);
        if (spec is null)
        {
            Console.WriteLine($"[combatviz] ghost {ghostId}: no table row for its weapon set -- longsword fallback");
            return NativeSwingFragmentSpec;
        }
        Console.WriteLine($"[combatviz] ghost {ghostId} swing as {weaponName}: {spec}");
        return spec;
    }

    /// <summary>
    /// WO-49: reads the LOCAL copy of a puppeted NPC's own equipped item
    /// classes off the hot path. Empty (soul not addressable by entity name,
    /// REST down) leaves no entry -- the swing path then uses the WO-46
    /// longsword constant, the same degradation a pre-appearance ghost gets.
    /// </summary>
    private void RefreshNpcEquipped(string npcName)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var set = await _transport.ReadGhostEquippedItemClassesAsync(npcName);
                if (set is { Length: > 0 })
                {
                    _npcEquipped[npcName] = set;
                    Console.WriteLine($"[npcsync] {npcName}: {set.Length} equipped item class(es) read for swing resolution");
                    // An Oversized main-hand (halberd/polearm) never attaches
                    // through DrawWeapon() (WO-47) -- hand the guid to the
                    // puppet tick so its draw goes through DrawFromInventory
                    // INSTEAD (the WO-47 ordering trap: after is too late).
                    var catalog = _swingCatalog.IsCompletedSuccessfully ? _swingCatalog.Result : null;
                    if (catalog?.OversizedItemOf(set) is Guid npcOversized)
                        await ExecLuaAsync($"if KCD2MP_NpcSetOversized then KCD2MP_NpcSetOversized(\"{npcName}\",\"{npcOversized}\") end");
                }
                else
                {
                    Console.WriteLine($"[npcsync] {npcName}: equipped-set read {(set is null ? "failed" : "came back empty")} -- native swings will use the longsword fallback row");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[npcsync] {npcName}: equipped-set read failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// WO-49: the swing spec for a puppeted NPC, resolved from the LOCAL
    /// copy's own equipment through the same shipped-table catalog as ghosts
    /// -- the observer's copy swings with the weapon visible in the
    /// observer's world. The WO-46 constant when nothing resolves.
    /// </summary>
    private string ResolveNpcSwingSpec(string npcName)
    {
        var catalog = _swingCatalog.IsCompletedSuccessfully ? _swingCatalog.Result : null;
        if (catalog is null || !_npcEquipped.TryGetValue(npcName, out var equipped) || equipped.Length == 0)
            return NativeSwingFragmentSpec;

        int idx = _npcSwingIndex.AddOrUpdate(npcName, 0, static (_, v) => v + 1);

        // Consistency with the draw: when an Oversized item is equipped the
        // puppet tick drew THAT (DrawFromInventory), so the swing must use its
        // class's rows -- SpecFor's min-class-first pick would choose a
        // sidearm's rows over the halberd visibly in hand.
        if (catalog.OversizedItemOf(equipped) is Guid oversized
            && catalog.WeaponClassOfItem(oversized) is int oversizedClass)
        {
            var rows = catalog.RowsFor(oversizedClass, hasShield: false, hasTorch: false);
            if (rows.Count > 0)
            {
                string ospec = rows[((idx % rows.Count) + rows.Count) % rows.Count].Spec;
                Console.WriteLine($"[npcsync] {npcName} swing as {catalog.WeaponClassName(oversizedClass)}: {ospec}");
                return ospec;
            }
        }

        string? spec = catalog.SpecFor(equipped, idx, out string weaponName);
        if (spec is null)
        {
            Console.WriteLine($"[npcsync] {npcName}: no table row for its equipped set -- longsword fallback");
            return NativeSwingFragmentSpec;
        }
        Console.WriteLine($"[npcsync] {npcName} swing as {weaponName}: {spec}");
        return spec;
    }

    /// <summary>
    /// Applies a received Appearance packet to the ghost identified by
    /// <paramref name="ghostId"/>: diffs the target set against what was last
    /// applied to that ghost -- seeded with <see cref="GhostSpawnPresetItems"/>
    /// the first time this ghost is seen, so the preset itself is a proper
    /// part of the diff -- unequips what dropped out, equips what is new.
    /// Never re-touches a slot that did not change.
    /// </summary>
    private async Task ApplyAppearanceAsync(byte ghostId, Guid[] target, CancellationToken ct)
    {
        // WO-40 Phase 10: substitute quest-item aliases with their real
        // source items before any diffing -- the alias class is what fails.
        for (int i = 0; i < target.Length; i++)
        {
            if (ItemAliasToSource.TryGetValue(target[i], out var src))
            {
                Console.WriteLine($"[appearance] ghost {ghostId}: alias {target[i]} -> source {src}");
                target[i] = src;
            }
        }
        target = target.Distinct().ToArray();

        // WO-135: one apply per avatar at a time, and the newest outfit wins. Every
        // packet used to start its own apply, so a heartbeat landing mid-verify ran
        // a second diff and a second 10 s retry loop over the same avatar.
        _ghostWantedAppearance[ghostId] = target;
        var gate = _ghostApplyGate.GetOrAdd(ghostId, static _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, ct)) return;   // the running apply picks the newest target up when it finishes
        try
        {
            for (int round = 0; round < 3; round++)
            {
                if (!_ghostWantedAppearance.TryGetValue(ghostId, out var want)) return;
                await ConvergeAppearanceAsync(ghostId, want, ct);
                if (_ghostWantedAppearance.TryGetValue(ghostId, out var now) && ReferenceEquals(now, want)) return;
            }
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// WO-135: dress avatar <paramref name="ghostId"/> in exactly <paramref name="target"/>.
    /// The diff is against the avatar's REAL equipped set, read back from the game
    /// -- never against what this agent believes it applied. The 0.30.9 field
    /// session: the belief was seeded with the spawn preset, but that avatar never
    /// wore the preset (ten "UnequipItem failed. Item was not found" at the join),
    /// so the joiner's padded gambeson -- a preset class -- counted as worn and was
    /// never equipped, and his plate over it was refused seven times ("Can't equip
    /// armor 'ArmPlate01_m01_C2'. It requires 'body_cloth_padded' slot to be
    /// filled") until the whole piece was suppressed for 10 minutes.
    /// Layers: equipping everything in one pass and re-equipping what is still
    /// missing a second later puts an outer layer on once its under-layer is in.
    /// A class that never shows up is reported once, with the reason, and skipped
    /// only until this avatar's outfit changes (Wo135Rules.Unwearable) -- never a
    /// whole outfit, never on a failed read, never while the avatar is in combat.
    /// </summary>
    private async Task ConvergeAppearanceAsync(byte ghostId, Guid[] target, CancellationToken ct)
    {
        string soulName = $"kcd2mp_{ghostId}";
        // WO-136 Phase 5: the avatar spawns bare (the empty preset) -- nothing is in its inventory until created here.
        var known = _ghostKnownItemClasses.GetOrAdd(ghostId, static _ => []);
        var applied = _ghostAppearance.GetOrAdd(ghostId, static _ => []);
        var unwearable = _ghostUnwearable.GetOrAdd(ghostId, static _ => new Wo135Rules.Unwearable());
        var targetSet = Wo214KeepHeld(ghostId, Wo144WithoutLights(target));   // WO-144 2.4: lights are the torch sync's, never an outfit piece; WO-214 F: the weapon in the partner's hand stays
        lock (unwearable) unwearable.OnTarget(targetSet);
        // What the peer wears (the swing catalog resolves its weapon from this).
        lock (applied) { applied.Clear(); applied.UnionWith(targetSet); }

        await Wo201FigurePropCheckAsync(ghostId, targetSet);   // WO-201 B11: a shown weapon prop goes when the partner no longer has it
        await Wo144EnsureLiveSoulAsync(ghostId);   // WO-144 2.1: reads and writes go to the live avatar's own soul
        var actual = await ReadGhostSetAsync(soulName, ct);
        if (actual is not null) actual = Wo144WithoutLights(actual);
        if (actual is null)
        {
            Console.WriteLine($"[appearance] ghost {ghostId}: its equipped set could not be read -- the next outfit packet or heartbeat tries again");
            Wo144LiveSoulUnread(ghostId);   // WO-144 2.1
            return;
        }
        List<Guid> toRemove, toAdd;
        long nowMs = Environment.TickCount64;
        lock (unwearable)
        {
            toRemove = Wo135Rules.AppearanceRemovals(actual, targetSet);
            toAdd = Wo135Rules.AppearanceAdditions(actual, targetSet).Where(c => !unwearable.Skips(c, nowMs)).ToList();   // WO-144: a refusal backs off, then is tried again
        }
        toAdd = await Wo144InLayerOrderAsync(toAdd);   // WO-144 2.1: under-layers first
        _w202OutfitChangedMs[ghostId] = Environment.TickCount64;   // WO-202 VI: the strip check watches closely for a while
        if (Wo202Rules.OutfitAtomic(W202("outfit_atomic"), _w144Dress, toAdd.Count))
        {
            // WO-202 VI outfit_atomic: the new pieces go on first, all in one call (one frame), and only then does anything come off -- a piece
            // in a taken slot is swapped by the engine itself. 0.61.9 took the old pieces off first and put the new ones on one call each
            // (a frame and a round trip apiece): the partner stood half dressed or bare between them (session B's host's mark).
            lock (known) foreach (var c in toAdd) known.Add(c);
            try { await Wo202EquipAllOnGhostAsync(soulName, toAdd, ct); }
            catch (Exception ex) { Console.WriteLine($"[appearance] equip of {toAdd.Count} piece(s) on {soulName} failed: {ex.Message}"); lock (known) foreach (var c in toAdd) known.Remove(c); }
            foreach (var cls in toRemove)
            {
                try { await _transport.UnequipItemOnGhostAsync(soulName, cls, ct); }
                catch (Exception ex) { Console.WriteLine($"[appearance] unequip {cls} on {soulName} failed: {ex.Message}"); }
            }
        }
        else
        {
            foreach (var cls in toRemove)
            {
                try { await _transport.UnequipItemOnGhostAsync(soulName, cls, ct); }
                catch (Exception ex) { Console.WriteLine($"[appearance] unequip {cls} on {soulName} failed: {ex.Message}"); }
            }
            foreach (var cls in toAdd)
            {
                bool createIfMissing;
                lock (known) createIfMissing = known.Add(cls);
                try { await Wo144EquipOnGhostAsync(soulName, cls, createIfMissing, ct); }
                catch (Exception ex) { Console.WriteLine($"[appearance] equip {cls} on {soulName} failed: {ex.Message}"); lock (known) known.Remove(cls); }
            }
        }
        if (toRemove.Count > 0 || toAdd.Count > 0)
            Console.WriteLine($"[appearance] ghost {ghostId}: +{toAdd.Count} -{toRemove.Count} (against its real equipped set of {actual.Count})");
        if (toAdd.Count == 0 && toRemove.Count == 0) { lock (applied) { applied.Clear(); applied.UnionWith(targetSet); } return; }
        await VerifyAndRetryAsync(soulName, ghostId, targetSet, known, unwearable, applied, ct);
    }

    /// <summary>The avatar's equipped set, retried once on a timed-out read (a busy game answers late).</summary>
    private async Task<HashSet<Guid>?> ReadGhostSetAsync(string soulName, CancellationToken ct)
    {
        for (int i = 0; i < 3; i++)
        {
            var arr = await _transport.ReadGhostEquippedItemClassesAsync(soulName, ct);
            if (arr is not null) return new HashSet<Guid>(arr);
            await Task.Delay(400, ct);
        }
        return null;
    }

    /// <summary>
    /// A fault-free EquipItem invoke is not a successful one. Measured live
    /// (WO-9 Phase 2, two-agent test): under the agent's normal concurrent
    /// load EquipItem returns <c>true</c> immediately but the game-state commit
    /// can lag several seconds on a freshly-spawned ghost; the schedule below
    /// (1, 1, 1, 2, 2, 3 s: 10 s) is sized to the worst case observed.
    /// Each round reads the avatar's own equipped set back and re-equips what is
    /// still missing (never CreateItems again for a class already created).
    /// WO-135: what is still missing after the schedule is reported once and
    /// skipped until the outfit changes -- unless the read failed or the avatar
    /// is in combat, when it is simply tried again by the next packet.
    /// </summary>
    private static readonly int[] AppearanceRetryDelaysMs = [1000, 1000, 1000, 2000, 2000, 3000];

    private async Task VerifyAndRetryAsync(string soulName, byte ghostId, HashSet<Guid> target, HashSet<Guid> known,
        Wo135Rules.Unwearable unwearable, HashSet<Guid> applied, CancellationToken ct)
    {
        List<Guid> pending = [];
        HashSet<Guid>? last = null;
        bool presetCleared = false;   // WO-136
        foreach (int delayMs in AppearanceRetryDelaysMs)
        {
            await Task.Delay(delayMs, ct);
            if (_ghostWantedAppearance.TryGetValue(ghostId, out var newest) && !new HashSet<Guid>(newest).SetEquals(target)) return;   // a newer outfit: that apply takes over
            var actual = await ReadGhostSetAsync(soulName, ct);
            if (actual is null) { Console.WriteLine($"[appearance] ghost {ghostId}: verify read failed -- skipping this round"); continue; }
            actual = Wo144WithoutLights(actual);   // WO-144 2.4
            last = actual;
            long vNow = Environment.TickCount64;
            lock (unwearable) pending = Wo135Rules.AppearanceAdditions(actual, target).Where(c => !unwearable.Skips(c, vNow)).ToList();
            pending = await Wo144InLayerOrderAsync(pending);   // WO-144 2.1
            var extra = Wo135Rules.AppearanceRemovals(actual, target);
            if (pending.Count == 0 && extra.Count == 0) { lock (applied) { applied.Clear(); applied.UnionWith(target); } return; }
            Console.WriteLine($"[appearance] ghost {ghostId}: {pending.Count} item(s) still not worn, {extra.Count} still worn that should not be -- retrying");
            // WO-136 Phase 5: a piece that stays worn after an unequip is a preset's (not an
            // inventory item: "UnequipItem failed. Item was not found"). The engine's own way
            // off is the empty preset -- once per converge -- and then the outfit again.
            if (extra.Count > 0 && !presetCleared)
            {
                presetCleared = true;
                Console.WriteLine($"[appearance] ghost {ghostId}: {extra.Count} piece(s) cannot be unequipped ({string.Join(", ", extra.Take(4))}) -- a preset's; taking the preset off the engine's way (the empty preset), then the outfit again");
                await Wo136ClearPresetAsync(ghostId, "unremovable pieces");
                await Task.Delay(300, ct);
                foreach (var cls in await Wo144InLayerOrderAsync(target))   // WO-144 2.1: under-layers first
                {
                    bool create2;
                    lock (known) create2 = known.Add(cls);
                    try { await Wo144EquipOnGhostAsync(soulName, cls, createIfMissing: create2, ct); }
                    catch (Exception ex) { Console.WriteLine($"[appearance] re-equip {cls} on {soulName} failed: {ex.Message}"); }
                }
                continue;
            }
            foreach (var cls in extra)
            {
                try { await _transport.UnequipItemOnGhostAsync(soulName, cls, ct); }
                catch (Exception ex) { Console.WriteLine($"[appearance] retry unequip {cls} on {soulName} failed: {ex.Message}"); }
            }
            foreach (var cls in pending)
            {
                bool create;
                lock (known) create = known.Add(cls);
                try { await Wo144EquipOnGhostAsync(soulName, cls, createIfMissing: create, ct); }
                catch (Exception ex) { Console.WriteLine($"[appearance] retry equip {cls} on {soulName} failed: {ex.Message}"); }
            }
        }
        if (last is null) { Console.WriteLine($"[appearance] ghost {ghostId}: no verify read answered -- left for the next packet, nothing marked"); return; }
        bool inCombat = _peerLastState2.TryGetValue(ghostId, out var st) && st.CombatMode;
        foreach (var cls in pending)
        {
            if (inCombat)
            {
                Console.WriteLine($"[appearance] ghost {ghostId}: {cls} not worn yet -- the avatar is in combat; tried again by the next packet (nothing marked)");
                continue;
            }
            // WO-144 2.1: a piece the table says an NPC body never wears (a quick-slot belt) is skipped for
            // this outfit; any other refusal backs off and is tried again (20 s, 60 s, 3 min, then every
            // 10 min -- the partner's outfit heartbeat is the timer), with the game's own reason.
            var idx144 = await SoulIndexAsync();
            string desc = await Wo136DescribeRefusalAsync(cls);
            if (idx144?.UnwearableReason(cls) is not null)
            {
                bool first;
                lock (unwearable) first = unwearable.Mark(cls);
                if (first) Console.WriteLine($"[appearance] ghost {ghostId}: {desc} can't be worn by an avatar -- skipped for this outfit; the rest is worn.");
                continue;
            }
            int marks;
            lock (unwearable) { unwearable.MarkTimed(cls, Environment.TickCount64); marks = unwearable.Marks(cls); }
            string? reason = idx144 is not null && idx144.TryGetItem(cls, out var itm) ? Wo144EquipReason(itm.Name) : null;
            if (marks <= 3 || marks % 6 == 0)
                Console.WriteLine($"[appearance] ghost {ghostId}: {desc} was not worn after {AppearanceRetryDelaysMs.Sum()} ms of retries -- the game says: {reason ?? "nothing (no \"Can't equip\" line)"}; tried again in {Wo144Rules.RefusalBackoffMs(marks) / 1000} s (refusal {marks}); the rest of the outfit is worn.");
            await Wo201FigurePropAsync(ghostId, cls);   // WO-201 B11: a weapon the engine will not put on the figure (a quest item) is shown as a prop
        }
    }

    // -------------------------------------------------------------------------
    // Pause mitigation (WO-11)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Sends a PauseUp packet if the OR of the two local sources
    /// (<see cref="_localAutoPaused"/>, <see cref="_localManualPaused"/>)
    /// actually changed since the last send. Both sources call this on every
    /// change rather than computing the OR themselves, so a lock here is the
    /// one place that has to reason about the two racing -- the tail
    /// transport's thread (auto) and the log-tail event thread (manual, via
    /// <see cref="OnGameEvent"/>) can both fire in close succession.
    /// </summary>
    private async Task SendPauseIfChangedAsync(Stream stream, CancellationToken ct)
    {
        await _pauseSendLock.WaitAsync(ct);
        try
        {
            // WO-138: the state byte carries the reasons (0 = running); a change of
            // reason is a new announcement too.
            byte state = Wo138PauseState();
            if (_lastSentPauseState == state) return;
            _lastSentPauseState = state;

            var packet = new byte[3 + Protocol.PauseUpPayloadLen];
            packet[0] = Protocol.PauseUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.PauseUpPayloadLen);
            packet[3] = state;
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine($"[pause] local state -> {(state != 0 ? "paused: " + Wo138Codec.Describe(state) : "running")}");
        }
        catch (Exception ex) { Console.WriteLine($"[pause] send failed: {ex.Message}"); }
        finally { _pauseSendLock.Release(); }
    }

    // -------------------------------------------------------------------------
    // Time-skip sync (WO-38 Phase 1)
    // -------------------------------------------------------------------------

    /// <summary>Puts one TimeSkipUp (0x28) on the wire.</summary>
    private async Task SendTimeSkipAsync(Stream stream, byte phase, byte kind, uint worldTime, CancellationToken ct)
    {
        try
        {
            var packet = new byte[3 + Protocol.TimeSkipUpPayloadLen];
            packet[0] = Protocol.TimeSkipUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.TimeSkipUpPayloadLen);
            packet[3] = phase;
            packet[4] = kind;
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(5), worldTime);
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine($"[timeskip] sent {phase switch { Protocol.TimeSkipPhaseStart => "start", Protocol.TimeSkipPhaseSync => "sync", _ => "done" }} kind={kind} t={worldTime}");
        }
        catch (Exception ex) { Console.WriteLine($"[timeskip] send failed: {ex.Message}"); }
    }

    /// <summary>
    /// Consumes one time_now reading from the mod (Calendar.GetWorldTime()).
    /// Two consumers share the one reading: a just-finished local skip turns it
    /// into our TimeSkipUp(done), and otherwise it feeds the clock-jump
    /// watcher that catches marker-less advances (fast travel).
    /// </summary>
    private void OnWorldTimeReading(uint worldTime)
    {
        var now = DateTime.UtcNow;
        Wo140CheckClock(worldTime);   // WO-140: a joiner's clock ahead of the host's is pulled back at once

        if (_awaitSkipDoneTime)
        {
            _awaitSkipDoneTime = false;
            _ = _sendTimeSkip?.Invoke(Protocol.TimeSkipPhaseDone, _localSkipKind, worldTime);
            // WO-102 Phase 6: a finished sleep/wait is a resync point.
            _ = RequestNpcResyncAsync(NpcResyncReason.Sleep, _resyncStream, CancellationToken.None);
            _localSkipKind = Protocol.TimeSkipKindUnknown;
            // Our own skip may have raced a peer's: apply the queued target
            // now that our skip is over. Forward-only, so a stale one is a no-op.
            ApplyPendingTimeSkipIfAny();
            // The jump watcher must not re-report the advance the skip caused.
            _lastPolledWorldTime = Math.Max(worldTime, _lastPolledWorldTime ?? 0);
            _lastPollUtc = now;
            _fastAdvanceActive = false;
            return;
        }

        // WO-88 finding 4: an outstanding reload convergence is checked
        // against every reading before the jump watcher sees it. Until the
        // clock reads at/past the target the apply is re-sent (forward-only in
        // Lua, so a late duplicate is harmless); once it does, the reading is
        // the new baseline and the forward jump it represents is ours.
        switch (ReloadReconcile.EvaluateConvergence(_reloadConvergeTarget, worldTime,
                    TimeJumpThresholdSeconds, now, _reloadConvergeDeadlineUtc))
        {
            case ReloadReconcile.ConvergeStep.Satisfied:
                Console.WriteLine($"[timeskip] reload: converged (clock {worldTime} >= target {_reloadConvergeTarget} - {TimeJumpThresholdSeconds})");
                _reloadConvergeTarget = null;
                _fastAdvanceActive = false;
                _lastPolledWorldTime = worldTime;
                _lastPollUtc = now;
                return;
            case ReloadReconcile.ConvergeStep.Resend:
                Console.WriteLine($"[timeskip] reload: clock still {worldTime}, target {_reloadConvergeTarget} not applied yet -- re-sending the convergence");
                _ = SendReloadConvergenceAsync(_reloadConvergeTarget!.Value);
                _suppressJumpUntilUtc = now.AddSeconds(30);
                _lastPolledWorldTime = worldTime;
                _lastPollUtc = now;
                return;
            case ReloadReconcile.ConvergeStep.Expired:
                Console.WriteLine($"[timeskip] reload: convergence to {_reloadConvergeTarget} never landed within {ReloadConvergeWindow.TotalSeconds:F0}s -- giving up (clock {worldTime}); the next peer announce will retry");
                _reloadConvergeTarget = null;
                break;
        }

        // WO-59: announce our clock to the session (connect-time sync, or a
        // new peer just appeared). Quiet at the relay, forward-only at every
        // receiver -- a behind player converges, an ahead player no-ops.
        if (_timeSyncPending && !_localSkipActive)
        {
            _timeSyncPending = false;
            Console.WriteLine($"[timeskip] announcing clock t={worldTime} (connect/new-peer sync)");
            _ = _sendTimeSkip?.Invoke(Protocol.TimeSkipPhaseSync, Protocol.TimeSkipKindUnknown, worldTime);
            _ = RequestNpcResyncAsync(NpcResyncReason.NewPeer, _resyncStream, CancellationToken.None);   // WO-102 Phase 6
        }

        if (_lastPolledWorldTime is uint last)
        {
            double elapsedReal = (now - _lastPollUtc).TotalSeconds;
            // Allowance: the largest natural advance the elapsed real time
            // can explain (ratio ~15, doubled for headroom) plus the flat
            // jump threshold.
            uint allowance = TimeJumpThresholdSeconds + (uint)Math.Max(0, elapsedReal * 30);
            bool suppressed = now < _suppressJumpUntilUtc || _localSkipActive;

            if (!suppressed && worldTime > last && worldTime - last > allowance)
            {
                if (!_fastAdvanceActive)
                {
                    _fastAdvanceActive = true;
                    _fastAdvanceStartTime = last;
                    Wo114OnClockJumpStart();   // WO-114: where the host was when its clock started jumping
                    Console.WriteLine($"[timeskip] clock jumping ({last} -> {worldTime}); waiting for it to settle{CatchupTag()}");
                }
            }
            else if (worldTime < last && last - worldTime > TimeJumpThresholdSeconds)
            {
                // WO-40 Phase 4: the clock went BACKWARD -- only a save load
                // does that. Never broadcast it (receivers cannot go back);
                // instead converge this client forward to the session clock.
                _fastAdvanceActive = false;
                Console.WriteLine($"[timeskip] clock went backward ({last} -> {worldTime}) -- save reload detected{CatchupTag()}");
                _ = OnReloadDetectedAsync(last, worldTime);
            }
            else if (_fastAdvanceActive)
            {
                _fastAdvanceActive = false;
                if (suppressed)
                {
                    // WO-40: a jump that settles inside a marker skip or an
                    // inbound-apply window is that event's own advance, and
                    // reporting it here double-reports one skip (observed
                    // 2026-08-18 19:44:23: one bed sleep emitted both kind=2
                    // and kind=0). Swallow it; the marker path reports it.
                    Console.WriteLine($"[timeskip] clock jump settled ({_fastAdvanceStartTime} -> {worldTime}) inside a skip/apply window -- swallowed");
                }
                else
                {
                    // The advance settled: report the whole jump as one skip.
                    Console.WriteLine($"[timeskip] clock jump settled ({_fastAdvanceStartTime} -> {worldTime}); reporting");
                    _ = ReportClockJumpAsync(worldTime);
                }
            }
        }

        _lastPolledWorldTime = worldTime;
        _lastPollUtc = now;
    }

    /// <summary>
    /// Reports a settled marker-less clock jump as a start+done pair. The
    /// relay treats a bare done with no active skip as an instant skip; the
    /// start is sent anyway so that a concurrent sleeper still wins the
    /// active-skip claim deterministically by arrival order.
    /// </summary>
    private async Task ReportClockJumpAsync(uint worldTime)
    {
        var send = _sendTimeSkip;
        if (send is null) return;
        // WO-114: only the host fast-travels. A joiner in the host's world whose
        // clock jumped (a fast travel the block missed, a local quest skip) must
        // not move the host's world clock; the host's own travel reaches it
        // through the host's report instead.
        if (_joinedWorld && _combatRoleApplied && !_isDamageAuthority)
        {
            Console.WriteLine($"[timeskip] clock jump to {worldTime} on a joiner in the host's world -- NOT reported (WO-114: only the host fast-travels)");
            return;
        }
        await send(Protocol.TimeSkipPhaseStart, Protocol.TimeSkipKindFastTravel, 0);
        await send(Protocol.TimeSkipPhaseDone, Protocol.TimeSkipKindFastTravel, worldTime);
        Wo114OnClockJumpSettled();   // WO-114: a fallback fast-travel signal for the leash
        await RequestNpcResyncAsync(NpcResyncReason.FastTravel, _resyncStream, CancellationToken.None);   // WO-102 Phase 6
    }

    /// <summary>
    /// WO-40 Phase 4: a save load moved this client's clock backward. The
    /// engine ignores backward writes on every receiver, so the only way the
    /// session can converge is for the RELOADER to move forward again. The
    /// best-known session clock is the max of (a) our own pre-reload clock
    /// (seconds stale at most) and (b) the newest peer-reported skip time,
    /// extrapolated by the world-time ratio for the real time since. With no
    /// live peers the clock is left alone -- a solo reload means the player
    /// wanted that earlier time.
    /// </summary>
    private async Task OnReloadDetectedAsync(uint preReloadTime, uint currentTime)
    {
        // WO-102 Phase 6: a reload replaced this machine's NPC state wholesale;
        // ask the owner for a burst (or burst, if this is the owner).
        _ = RequestNpcResyncAsync(NpcResyncReason.Reload, _resyncStream, CancellationToken.None);
        // A different save means different per-save Soul.Guids -- both
        // damage-translation caches are stale the moment a reload happens.
        _soulNameByGuid.Clear();
        _soulGuidByName.Clear();
        _dmgGuard.InvalidatePlayerGuid();          // WO-99 Phase 0: new save = new PlayerSoul guid
        _dmgGuardIdentityAtUtc = DateTime.MinValue;

        var now = DateTime.UtcNow;
        // WO-123: a join holds the world at the moment its save was written --
        // the save the joiner loads. Moving this clock forward now would put the
        // host hours past it (observed: 752222 -> 766055 mid-pause). The join
        // itself defers while a convergence is outstanding (Wo123AgentBusy).
        if (Wo123HostJoinActive)
        {
            Console.WriteLine($"[timeskip] reload: a join holds the world -- not converging (the clock stays {currentTime})");
            return;
        }
        bool hasLivePeers = _peerLastSeenUtc.Any(kv => (now - kv.Value) < TimeSpan.FromMinutes(2));
        if (!hasLivePeers)
        {
            Console.WriteLine("[timeskip] reload: no live peers -- leaving the reloaded clock alone");
            return;
        }

        uint candidate = preReloadTime;
        if (_peerWorldTimeUtc != DateTime.MinValue)
        {
            double elapsed = (now - _peerWorldTimeUtc).TotalSeconds;
            if (elapsed >= 0 && elapsed < 3600)
            {
                uint peerNow = _peerWorldTime + (uint)(elapsed * WorldTimeRatio);
                if (peerNow > candidate) candidate = peerNow;
            }
        }

        if (candidate <= currentTime + TimeJumpThresholdSeconds)
        {
            Console.WriteLine($"[timeskip] reload: session clock ({candidate}) is within threshold of the reloaded clock ({currentTime}) -- nothing to converge");
            return;
        }

        Console.WriteLine($"[timeskip] reload: converging forward to session clock {candidate} (reloaded to {currentTime}, was {preReloadTime})");
        // WO-88 finding 4: keep the target outstanding until a reading proves
        // the write landed. OnWorldTimeReading re-sends on every poll until
        // then (see ReloadReconcile.EvaluateConvergence).
        _reloadConvergeTarget = candidate;
        _reloadConvergeDeadlineUtc = now + ReloadConvergeWindow;
        await SendReloadConvergenceAsync(candidate);

        // The convergence write must not read as a fresh local jump.
        _suppressJumpUntilUtc = DateTime.UtcNow.AddSeconds(30);
        // WO-88: the baseline stays at the RELOADED value on purpose. The old
        // code set it to the target here, and OnWorldTimeReading's own tail
        // then overwrote it with the reloaded reading anyway (this method is
        // fire-and-forget from there), so a lost apply was never re-detected.
        // The outstanding target above is what now carries that knowledge.
        _lastPolledWorldTime = currentTime;
        _lastPollUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// One forward-only convergence write. Batched like every other Lua call,
    /// so it rides the next flush -- and a flush that meets the post-load REST
    /// outage is dropped without a word (HttpGameTransport.FlushAsync is
    /// fire-and-forget by design). That is why the caller keeps the target
    /// outstanding and re-sends from each clock reading until it lands.
    /// </summary>
    private async Task SendReloadConvergenceAsync(uint target)
    {
        try
        {
            await ExecLuaAsync(string.Format(CultureInfo.InvariantCulture,
                "if KCD2MP_ApplyTimeSkip then KCD2MP_ApplyTimeSkip(\"session\",{0},{1},true) end " +
                "if KCD2MP_ShowInteractionMsg then KCD2MP_ShowInteractionMsg(\"Clock re-synced to the session's time\") end",
                Protocol.TimeSkipKindUnknown, target));
        }
        catch { /* game might have unloaded */ }
    }

    // -------------------------------------------------------------------------
    // Horse identity (WO-38 Phase 5)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Puts one HorseInfoUp (0x2A) on the wire. An empty name means
    /// dismounted, or a mount whose identity the mod could not read.
    /// </summary>
    // -------------------------------------------------------------------------
    // Story progress (WO-90)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Puts one StoryBeatUp (0x37) on the wire: this client just crossed a
    /// quest objective. Pure telemetry -- the receiver only ever reports it.
    /// </summary>
    private async Task SendStoryBeatAsync(Stream stream, byte kind, string text, CancellationToken ct)
    {
        var body = StoryBeat.BuildUpPayload(kind, text);
        var packet = new byte[3 + body.Length];
        packet[0] = Protocol.StoryBeatUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)body.Length);
        Buffer.BlockCopy(body, 0, packet, 3, body.Length);
        await WritePacketAsync(stream, packet, ct);
    }

    /// <summary>
    /// Our own checkpoint. Records it, tells the session, and re-checks every
    /// known peer for divergence -- crossing a beat can just as easily CLOSE
    /// a gap as open one, and a player who has caught up should stop being
    /// told they are behind.
    /// </summary>
    private void OnLocalStoryBeat(string marker)
    {
        if (string.Equals(marker, _localObjective, StringComparison.Ordinal)) return;
        _localObjective = marker;
        Console.WriteLine($"[story] local objective -> {StoryBeat.Humanize(marker)}");

        if (!Wo133WithholdMarker())   // WO-133: a joiner's marker is its solo world's
            _ = _sendStoryBeat?.Invoke(Protocol.StoryBeatKindObjective, marker);

        foreach (var kv in _peerObjective)
            ReportStoryDivergence(kv.Key, kv.Value);

        // WO-94: tell the mod which main quest we are on (it decides whether
        // that name is in its registry), and withdraw any prompt whose pair
        // no longer differs.
        _localQuest = StoryBeat.TryQuestNameFromMarker(marker);
        PushQuestContext();
        ReevaluateQuestPrompts();

        // WO-96 Phase 2: the marker line IS the engine writing an autosave;
        // read it once it has landed and tell peers our objective states.
        if (!Wo133SkipFingerprint("send"))   // WO-133: not on a joiner in a shared world
            _ = Task.Run(() => FingerprintAfterSaveAsync(marker));
    }

    // -------------------------------------------------------------------------
    // Shared Quests (WO-94)
    // -------------------------------------------------------------------------

    private void OnLocalLevel(string level)
    {
        if (string.Equals(level, _localLevel, StringComparison.Ordinal)) return;
        _localLevel = level;
        Console.WriteLine($"[quest] level loaded: {level}");
        PushQuestContext();
    }

    /// <summary>Level and current quest, to the mod. Idempotent; also re-sent on the 2.5 s re-arm.</summary>
    private void PushQuestContext()
    {
        if (_localLevel is string lvl)
            _ = ExecLuaAsync($"if KCD2MP_QuestSetLevel then KCD2MP_QuestSetLevel(\"{EscapeLua(lvl)}\") end");
        if (_localObjective is not null)
            _ = ExecLuaAsync($"if KCD2MP_QuestSetCurrent then KCD2MP_QuestSetCurrent(\"{EscapeLua(_localQuest ?? string.Empty)}\") end");
    }

    /// <summary>
    /// WO-96: a standing divergence survives in the agent but not in a
    /// restarted game's Lua. Re-pushed on the 2.5 s re-arm only (idempotent
    /// per pair in the mod); the live path is ReportStoryDivergence.
    /// </summary>
    private void RepushQuestDivergences()
    {
        if (_localObjective is not string mine) return;
        if (Wo133SharedWorld) return;   // WO-133: nothing to re-push in a shared world
        foreach (var kv in _peerObjective)
            if (!string.Equals(kv.Value, mine, StringComparison.Ordinal))
                SendQuestDivergence(kv.Key, kv.Value);
    }

    // -------------------------------------------------------------------------
    // Story fingerprints (WO-96 Phase 2)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Where the engine keeps saves: kcd.log's "User folder is '…'" line (read
    /// from the head of the log, since the tail starts at its end) + \saves,
    /// else the engine default under the user's profile.
    /// </summary>
    private string SavesRoot()
    {
        if (_savesRoot is not null) return _savesRoot;
        string? userFolder = null;
        if (_transport is LogTailGameTransport t) userFolder = SaveGameReader.TryReadUserFolderFromLogHead(t.LogPath);
        userFolder ??= SaveGameReader.DefaultUserFolder();
        _savesRoot = Path.Combine(userFolder, "saves");
        Console.WriteLine($"[quest] saves root: {_savesRoot}" + (Directory.Exists(_savesRoot) ? "" : " (not found -- fingerprints disabled until it appears)"));
        return _savesRoot;
    }

    /// <summary>
    /// Parses a save's ConceptState tree once and keeps the newest. Returns
    /// null when no save is readable. The file is read with sharing, never
    /// written.
    /// </summary>
    private System.Xml.XmlDocument? LoadConceptState(string path)
    {
        lock (_saveLock)
        {
            DateTime w = File.GetLastWriteTimeUtc(path);
            if (_latestConcept is not null && string.Equals(path, _latestSavePath, StringComparison.OrdinalIgnoreCase) && w == _latestSaveWriteUtc)
                return _latestConcept;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var doc = SaveGameReader.TryReadConceptState(path);
            if (doc is null) { Console.WriteLine($"[quest] save unreadable (still being written?): {Path.GetFileName(path)}"); return null; }
            _latestConcept = doc; _latestSavePath = path; _latestSaveWriteUtc = w;
            Console.WriteLine($"[quest] parsed save {Path.GetFileName(path)} in {sw.ElapsedMilliseconds} ms");
            return doc;
        }
    }

    /// <summary>
    /// Our newest save's ConceptState tree, or null. Used to answer a peer's
    /// fingerprint for a quest we may not be on: the tree holds every quest
    /// that has ever started.
    /// </summary>
    private System.Xml.XmlDocument? LatestConceptState()
    {
        string? newest = SaveGameReader.FindNewestSave(SavesRoot());
        return newest is null ? null : LoadConceptState(newest);
    }

    /// <summary>
    /// After an own marker: wait (up to 20 s) for the autosave carrying exactly
    /// that marker to land, read our current quest's objective states from it
    /// and send them as kind 5. Silent when the quest is outside the registry.
    /// </summary>
    private async Task FingerprintAfterSaveAsync(string marker)
    {
        try
        {
            var reg = QuestObjectiveRegistry.Embedded;
            if (reg is null) return;
            var quest = reg.ByMarkerKey(StoryBeat.TryQuestNameFromMarker(marker));
            if (quest is null) return;           // side content: no fingerprint
            int seq = Interlocked.Increment(ref _fingerprintSeq);
            DateTime since = DateTime.UtcNow.AddSeconds(-30);
            string? path = null;
            for (int i = 0; i < 40 && path is null; i++)
            {
                path = SaveGameReader.FindNewestSaveForMarker(SavesRoot(), marker, since);
                if (path is null) await Task.Delay(500);
            }
            if (path is null)
            {
                Console.WriteLine($"[quest] no save carrying this marker appeared within 20 s -- fingerprint #{seq} skipped (marker {StoryBeat.Humanize(marker)})");
                return;
            }
            if (seq != _fingerprintSeq) return;   // a newer marker superseded this one
            // the file may still be closing: retry the parse briefly
            System.Xml.XmlDocument? doc = null;
            for (int i = 0; i < 6 && doc is null; i++) { doc = LoadConceptState(path); if (doc is null) await Task.Delay(500); }
            if (doc is null) return;
            var states = StoryFingerprint.Read(doc, quest);
            if (states is null) { Console.WriteLine("[quest] save has no ConceptState roots -- fingerprint skipped"); return; }
            string text = StoryFingerprint.Encode(reg.Id, quest.Key, states);
            int active = states.Count(s => s == StoryFingerprint.Active), done = states.Count(s => s == StoryFingerprint.Done);
            Console.WriteLine($"[quest] fingerprint #{seq} {quest.Code} \"{quest.Label}\" from {Path.GetFileName(path)}: {active} active, {done} done of {states.Length} -- telling peers ({text.Length} chars)");
            _ = _sendStoryBeat?.Invoke(Protocol.StoryBeatKindFingerprint, text);
            // and re-check every peer whose fingerprint we hold against the fresh save
            foreach (var kv in _peerFingerprint) ComparePeerFingerprint(kv.Key, kv.Value);
        }
        catch (Exception ex) { Console.WriteLine($"[quest] fingerprint failed: {ex.Message}"); }
    }

    /// <summary>
    /// A peer's fingerprint against our newest save for the same quest. Refuses
    /// across a registry-id mismatch (told once per peer). Tells the mod the
    /// objective-level gap; the mod toasts on change and shows it on the
    /// waiting row.
    /// </summary>
    private void ComparePeerFingerprint(byte ghostId, string text)
    {
        if (Wo133SkipFingerprint("compare")) return;   // WO-133: the joiner's side would read its solo save
        try
        {
            var reg = QuestObjectiveRegistry.Embedded;
            if (reg is null) return;
            string who = _ghostNames.TryGetValue(ghostId, out var dn) ? dn : $"player {ghostId}";
            if (!StoryFingerprint.TryDecode(text, out var regId, out var questKey, out var packed))
            {
                Console.WriteLine($"[quest] {who} sent a malformed fingerprint; dropped");
                return;
            }
            if (!string.Equals(regId, reg.Id, StringComparison.OrdinalIgnoreCase))
            {
                if (_peerRegistryMismatchTold.TryAdd(ghostId, true))
                {
                    Console.WriteLine($"[quest] {who} runs a different objective registry ({regId} vs ours {reg.Id}) -- objective comparison refused; only the quest marker is compared");
                    _ = ExecLuaAsync($"if KCD2MP_ShowNativeToast then KCD2MP_ShowNativeToast(\"{EscapeLua(who)} runs a different mod build -- objective comparison off\") end");
                }
                return;
            }
            var quest = reg.ByMarkerKey(questKey);
            if (quest is null) { Console.WriteLine($"[quest] {who} fingerprinted unknown quest '{questKey}'; dropped"); return; }
            var theirs = StoryFingerprint.Unpack(packed, quest.Objectives.Length);
            var doc = LatestConceptState();
            if (doc is null) { Console.WriteLine($"[quest] {who} sent a {quest.Code} fingerprint but we have no readable save to compare against"); return; }
            var ours = StoryFingerprint.Read(doc, quest);
            if (ours is null) return;
            var (theyHave, weHave, differ) = StoryFingerprint.Compare(ours, theirs);
            string theyStr = StoryFingerprint.Labels(quest, theyHave);
            string weStr = StoryFingerprint.Labels(quest, weHave);
            string gapKey = $"{quest.Key}|{theyStr}|{weStr}";
            bool changed = !_peerGapTold.TryGetValue(ghostId, out var told) || !string.Equals(told, gapKey, StringComparison.Ordinal);
            _peerGapTold[ghostId] = gapKey;
            if (changed)
            {
                if (differ.Count == 0)
                    Console.WriteLine($"[quest] objectives agree with {who} in {quest.Code} \"{quest.Label}\" ({quest.Objectives.Length} compared, save {Path.GetFileName(_latestSavePath ?? "?")})");
                else
                    Console.WriteLine($"[quest] OBJECTIVE GAP with {who} in {quest.Code} \"{quest.Label}\": they have [{theyStr}] we lack; we have [{weStr}] they lack; {differ.Count} differ in all: {StoryFingerprint.Labels(quest, differ, theirs)} (theirs) vs {StoryFingerprint.Labels(quest, differ, ours)} (ours)");
            }
            string theySpec = StoryFingerprint.Spec(quest, theyHave, theirs);
            _ = ExecLuaAsync($"if KCD2MP_QuestObjectiveGap then KCD2MP_QuestObjectiveGap(\"{ghostId}\", \"{EscapeLua(who)}\", \"{EscapeLua(quest.Key)}\", \"{EscapeLua(quest.Label)}\", \"{EscapeLua(theyStr)}\", \"{EscapeLua(weStr)}\", \"{theySpec}\") end");
        }
        catch (Exception ex) { Console.WriteLine($"[quest] fingerprint compare failed: {ex.Message}"); }
    }

    /// <summary>
    /// A peer said it is nearing a registered main-quest beat. The agent
    /// contributes the one fact only it has -- whether the two objectives are
    /// known to differ -- and hands the rest to the mod, which re-validates the
    /// path against its registry before anything reaches the screen.
    /// </summary>
    private void OnPeerApproach(byte ghostId, string path)
    {
        // WO-96: an approach is a HINT for which beat to offer, not a trigger.
        // WO-95 s5: M03 has one registered beat, so an approach-gated prompt
        // fired three times across five divergence windows. The trigger is
        // now the divergence signal; the hint only refines the destination.
        _peerApproach[ghostId] = path;
        if (Wo133SkipDivergence("approach")) return;   // WO-133
        string who = _ghostNames.TryGetValue(ghostId, out var dn) ? dn : $"player {ghostId}";
        bool diverged = _peerObjective.TryGetValue(ghostId, out var theirs)
                        && _localObjective is not null
                        && !string.Equals(theirs, _localObjective, StringComparison.Ordinal);
        Console.WriteLine($"[quest] {who} is approaching {path}" + (diverged ? " -- objectives differ, re-evaluating the offer with this beat as the hint" : " -- objectives not known to differ, hint recorded only"));
        if (diverged) SendQuestDivergence(ghostId, theirs!);
    }

    /// <summary>On any objective change: a prompt or waiting state whose pair now agrees is withdrawn.</summary>
    private void ReevaluateQuestPrompts()
    {
        foreach (var kv in _peerObjective)
        {
            bool diverged = _localObjective is not null
                            && !string.Equals(kv.Value, _localObjective, StringComparison.Ordinal);
            if (!diverged)
                _ = ExecLuaAsync($"if KCD2MP_QuestConverged then KCD2MP_QuestConverged(\"{kv.Key}\") end");
        }
    }

    /// <summary>
    /// WO-96: the one gate. Both markers known and different -> tell the mod
    /// who is behind, which quest the peer is on, and the peer's last approach
    /// hint; the mod decides between a readiness prompt and WAITING_FOR_PEER
    /// against its registry. "behind"/"ahead" come from the last marker the
    /// pair shared (whoever still sits on it is behind); "unknown" when both
    /// have moved or the pair never agreed, and the mod's production-code
    /// order takes over. Idempotent in the mod, so it is also re-pushed on the
    /// 2.5 s re-arm for a restarted game's fresh Lua.
    /// </summary>
    private void SendQuestDivergence(byte ghostId, string peerMarker)
    {
        if (_localObjective is not string mine) return;
        if (string.Equals(mine, peerMarker, StringComparison.Ordinal)) return;
        if (Wo133SkipDivergence("divergence -> mod")) return;   // WO-133
        string who = _ghostNames.TryGetValue(ghostId, out var dn) ? dn : $"player {ghostId}";
        string rel = "unknown";
        if (_lastSharedObjective.TryGetValue(ghostId, out var shared))
        {
            if (string.Equals(mine, shared, StringComparison.Ordinal)) rel = "behind";
            else if (string.Equals(peerMarker, shared, StringComparison.Ordinal)) rel = "ahead";
        }
        string peerQuest = StoryBeat.TryQuestNameFromMarker(peerMarker) ?? string.Empty;
        string hint = _peerApproach.TryGetValue(ghostId, out var h) && StoryBeat.IsValidBeatPath(h) ? h : string.Empty;
        Console.WriteLine($"[quest] divergence -> mod: {who} rel={rel} peerQuest='{peerQuest}' ours='{_localQuest ?? string.Empty}' hint='{hint}'");
        _stats.StoryDivergencesPushed++;
        _ = ExecLuaAsync(
            $"if KCD2MP_QuestDivergence then KCD2MP_QuestDivergence(\"{ghostId}\", \"{EscapeLua(who)}\", \"{EscapeLua(peerQuest)}\", " +
            $"\"{EscapeLua(StoryBeat.Humanize(peerMarker))}\", \"{EscapeLua(StoryBeat.Humanize(mine))}\", \"{rel}\", \"{hint}\") end");
    }

    private void OnPeerCatchup(byte ghostId, string path, bool begin)
    {
        string who = _ghostNames.TryGetValue(ghostId, out var dn) ? dn : $"player {ghostId}";
        if (begin)
        {
            _peerCatchup[ghostId] = (path, DateTime.UtcNow);
            Console.WriteLine($"[quest] CATCH-UP FIRED BY PEER {who}: {path} -- hazard window open on this machine for {CatchupWindow.TotalSeconds:F0}s");
        }
        else
        {
            _peerCatchup.TryRemove(ghostId, out _);
            Console.WriteLine($"[quest] peer {who} catch-up window closed: {path}");
        }
        _ = ExecLuaAsync($"if KCD2MP_QuestCatchupRemote then KCD2MP_QuestCatchupRemote(\"{ghostId}\", \"{EscapeLua(who)}\", \"{path}\", {(begin ? 1 : 0)}) end");
    }

    private void OnLocalTeleport(string engineLine)
    {
        string tag = CatchupTag();
        if (tag.Length > 0)
            Console.WriteLine($"[quest] engine teleported the local player: {engineLine}{tag}");
    }

    private void OnLocalCutscene(bool active)
    {
        string tag = CatchupTag();
        if (tag.Length > 0)
            Console.WriteLine($"[quest] Rendered cutscene {(active ? "STARTED" : "ended")} on this machine{tag}");
    }

    /// <summary>
    /// Says once, on screen, when this client and a peer are at different
    /// objectives -- and says so again only when the pair changes. The point
    /// is to make an NPC behaving oddly explicable: the receiver-side
    /// divergence release in kdcmp.lua is already handing such NPCs back to
    /// the local world, silently, and this is the sentence that explains why.
    /// </summary>
    private void ReportStoryDivergence(byte ghostId, string peerMarker)
    {
        if (Wo133SkipDivergence("divergence")) return;   // WO-133: no peer comparison, no WAITING_FOR_PEER
        string who = _ghostNames.TryGetValue(ghostId, out var dn) ? dn : $"player {ghostId}";
        string? line = StoryBeat.DescribeDivergence(_localObjective, peerMarker, who);

        if (line is null)
        {
            // Same beat (or one side unknown): clear the latch so a later
            // divergence is reported afresh.
            if (_storyDivergenceTold.TryRemove(ghostId, out _) && _localObjective is not null)
                Console.WriteLine($"[story] {who} is on the same objective as us again");
            // WO-96: remember the marker the pair agrees on -- it decides who
            // is "behind" the next time they differ.
            if (_localObjective is string agreed && string.Equals(agreed, peerMarker, StringComparison.Ordinal))
                _lastSharedObjective[ghostId] = agreed;
            return;
        }

        string key = $"{_localObjective}{peerMarker}";
        if (_storyDivergenceTold.TryGetValue(ghostId, out var told)
            && string.Equals(told, key, StringComparison.Ordinal)) return;
        _storyDivergenceTold[ghostId] = key;

        Console.WriteLine($"[story] divergence: {line}");
        _ = ExecLuaAsync(
            $"if KCD2MP_ShowNativeToast then KCD2MP_ShowNativeToast(\"{EscapeLua(line)}\") end");
        // WO-96: the prompt / WAITING_FOR_PEER decision rides this signal, once
        // per new pair (the latch above); the mod is idempotent per pair.
        SendQuestDivergence(ghostId, peerMarker);
    }

    private async Task SendHorseInfoAsync(Stream stream, string horseName, CancellationToken ct)
    {
        try
        {
            var nameBytes = Encoding.UTF8.GetBytes(horseName);
            var packet = new byte[3 + 1 + nameBytes.Length];
            packet[0] = Protocol.HorseInfoUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)(1 + nameBytes.Length));
            packet[3] = (byte)nameBytes.Length;
            nameBytes.CopyTo(packet, 4);
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine($"[horse] sent mount identity '{(horseName.Length == 0 ? "(none)" : horseName)}'");
        }
        catch (Exception ex) { Console.WriteLine($"[horse] send failed: {ex.Message}"); }
    }

    /// <summary>
    /// Sends one CombatEventUp (0x2C, WO-39 Phase 1): a discrete combat visual
    /// (draw/sheathe/swing/block) from the mod's combat event line. The mod
    /// already rate-limits swings; this just puts the byte on the wire.
    /// </summary>
    private async Task SendCombatEventAsync(Stream stream, byte evt, ushort sid, CancellationToken ct)
    {
        try
        {
            // WO-99 Phase 4: [event:1][sid:2] -- the sender's swing counter,
            // so a `hop=sent sid=N` here matches `hop=recv sid=N` on the peer.
            var packet = new byte[3 + Protocol.CombatEventUpPayloadLenV2];
            packet[0] = Protocol.CombatEventUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.CombatEventUpPayloadLenV2);
            packet[3] = evt;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(4), sid);
            await WritePacketAsync(stream, packet, ct);
        }
        catch (Exception ex) { Console.WriteLine($"[combatviz] send failed: {ex.Message}"); }
    }

    // -------------------------------------------------------------------------
    // Name-addressed NPC damage (WO-40 Phase 5)
    // -------------------------------------------------------------------------

    /// <summary>Guid → soul name, cached (sender side of 0x30).</summary>
    private async Task<string?> ResolveSoulNameAsync(Guid soul, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (_soulNameByGuid.TryGetValue(soul, out var hit)
            && now - hit.At < (hit.Name is null ? SoulLookupNegativeTtl : SoulLookupPositiveTtl))
            return hit.Name;

        string? name = null;
        try { name = await _transport.ReadSoulNameByGuidAsync(soul, ct); } catch { }
        if (name is not null && !NpcNamePattern.IsMatch(name)) name = null;
        _soulNameByGuid[soul] = (name, now);
        return name;
    }

    /// <summary>Soul name → this install's per-save guid, cached (receiver side of 0x31).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (uint Eid, Guid Guid)> _copySoulGuid = new(StringComparer.Ordinal);   // WO-147

    private async Task<Guid?> ResolveLocalSoulGuidAsync(string npcName, CancellationToken ct)
    {
        // WO-147: a puppet copy's soul is the one its body holds. The by-name lookup answers with any soul of
        // that name -- for a stand-in of a host-spawned NPC, the game's own unplaced soul of the same name: the
        // host's death and damage landed there (the live run: that soul killed five times, the copy at 70 hp).
        if (_npcEntityIds.TryGetValue(npcName, out uint copyEid) && copyEid != 0)
        {
            if (_copySoulGuid.TryGetValue(npcName, out var cg) && cg.Eid == copyEid) return cg.Guid;
            Guid? byBody = null;
            try { byBody = await _combat.Wo147SoulGuidOfEidAsync(copyEid, ct); } catch { }
            if (byBody is Guid bg) { _copySoulGuid[npcName] = (copyEid, bg); return bg; }
        }
        var now = DateTime.UtcNow;
        if (_soulGuidByName.TryGetValue(npcName, out var hit)
            && now - hit.At < (hit.Guid is null ? SoulLookupNegativeTtl : SoulLookupPositiveTtl))
            return hit.Guid;

        Guid? guid = null;
        try { guid = await _transport.ReadGhostSoulGuidAsync(npcName, ct); } catch { }
        _soulGuidByName[npcName] = (guid, now);
        return guid;
    }

    // -------------------------------------------------------------------------
    // NPC death sync (WO-86)
    // -------------------------------------------------------------------------

    /// <summary>
    /// A peer's world says the named NPC is dead: kill this world's copy so
    /// the two agree. Two inbound routes land here -- a 0x31 with the FATAL
    /// bit (the killer's DLL or Lua observer saw it die) and a witnessed 0x27
    /// dead transition (the body's stream owner saw it die) -- deduped per
    /// name for <see cref="NpcDeathDedupeWindow"/>. Order matters: the mod is
    /// told FIRST that this death is remote, so its own IsDead transition read
    /// (which fires the moment ApplyDeath lands) does not announce it back;
    /// then ApplyDeath runs through the DLL (Lua writes are inert). The DLL's
    /// own credit-out keeps the lethal TakeDamage from echoing as a LocalHit.
    /// Gated by the mod's mp_npc_deathsync toggle on the Lua side: when it is
    /// off, KCD2MP_NpcRemoteDeath returns false and nothing is applied.
    /// </summary>
    /// WO-122: <paramref name="bypassDedupe"/> is the owner-death route -- the
    /// mod has just READ this world's copy alive while the owner streams it
    /// dead (typically right after a load brought it back), so a death applied
    /// here seconds ago says nothing about now. The mod throttles that route.
    private long _w153StaleAliveDropped;
    private static readonly TimeSpan W153DeathHold = TimeSpan.FromSeconds(10);

    /// <summary>WO-153 4: a death was applied to this NPC's copy from a peer within <see cref="W153DeathHold"/>.</summary>
    private bool Wo153DeathHeld(string npcName) =>
        _npcDeathAppliedUtc.TryGetValue(npcName, out var at) && DateTime.UtcNow - at < W153DeathHold;

    private async Task ApplyRemoteNpcDeathAsync(string npcName, Guid? knownLocalGuid, byte sourceGhostId, string via, CancellationToken ct, bool bypassDedupe = false)
    {
        Wo207Trace.DeathFirst();   // PR11 9: the death's own pipe calls in the first lane (scoped to this call)
        var now = DateTime.UtcNow;
        if (!bypassDedupe && _npcDeathAppliedUtc.TryGetValue(npcName, out var lastUtc) && now - lastUtc < NpcDeathDedupeWindow)
        {
            Console.WriteLine($"[npcdeath] in: '{npcName}' via {via} from ghost {sourceGhostId} -- already applied {(now - lastUtc).TotalSeconds:F0}s ago, ignoring");
            return;
        }
        // WO-110 Phase 6 (WO-109 s2.3): the dedupe used to be stamped HERE,
        // before the apply, so a failed ApplyDeath blocked the second route
        // (0x27 dead bit vs 0x30 FATAL) for 60 s. Stamped after a successful
        // apply now, at the bottom.

        if (!_npcDeathSyncEnabled)
        {
            Console.WriteLine($"[npcdeath] in: '{npcName}' via {via} from ghost {sourceGhostId} -- mp_npc_deathsync is off, local copy left alone");
            return;
        }

        // The mod logs its own copy's state ("local state before", Phase 1),
        // records the remote-death mark and flags its puppet entry dead.
        // ExecuteNow rather than the batched pump so the mark lands before
        // the lethal apply below can trip the observer.
        try
        {
            await _transport.ExecuteNowAsync(
                $"if KCD2MP_NpcRemoteDeath then KCD2MP_NpcRemoteDeath(\"{npcName}\", \"{via.Replace('"', '\'')}\") end", ct);
        }
        catch (Exception ex) { Console.WriteLine($"[npcdeath] Lua remote-death mark failed for '{npcName}': {ex.Message}"); }

        Guid? localGuid = knownLocalGuid ?? await ResolveLocalSoulGuidAsync(npcName, ct);
        if (localGuid is not Guid lg)
        {
            Console.WriteLine($"[npcdeath] in: '{npcName}' via {via} from ghost {sourceGhostId} -- no local soul answers to that name, cannot apply");
            return;
        }
        await Wo195OnCopyDeathAsync(npcName, via);   // WO-195 1: every fight hold goes first (the engagement, the guard hold, the wish and its pin)
        await Wo131BeforeDeathAsync(npcName);   // WO-131 1c: the copy guard comes off for the host's death
        // WO-221 A: the DLL has just ended the body's recorded actions (the release above); its controller drops them at its next
        // update -- the death, which takes the body's combat part apart, comes 200 ms later
        if (W221On("combat_action_end")) await Task.Delay(200, ct);
        bool applied = false;
        try { applied = await _combat.ApplyDeathAsync(lg, ct); }
        catch (Exception ex) { Console.WriteLine($"[npcdeath] ApplyDeath threw for '{npcName}': {ex.Message}"); }
        if (applied) _npcDeathAppliedUtc[npcName] = DateTime.UtcNow;   // WO-110 Phase 6: dedupe only a death that landed
        if (applied) Wo206NoteApplied("dead", npcName, Wo206DeathCause(via), null, "dead");   // WO-206 Part C (ApplyDeath does not say what it was before)
        else _copySoulGuid.TryRemove(npcName, out _);   // WO-147: the next try reads the body's soul anew
        // WO-99 Phase 0: the lethal apply's own drop will surface as a
        // LocalHit(fatal) from the DLL (ApplyDeath books no credit); the
        // guard drops that echo for EchoWindow.
        _dmgGuard.NoteInboundApplied(npcName, 0f, 0f, fatal: true, DateTime.UtcNow);
        Console.WriteLine($"[npcdeath] in: '{npcName}' via {via} from ghost {sourceGhostId} -> ApplyDeath "
                        + (applied ? "applied (or already dead here)" : "FAILED (soul not loaded, or the DLL is absent)"));
    }

    // -------------------------------------------------------------------------
    // Dropped-item sync (WO-48)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Builds the exact ItemDropUp (0x32) payload -- kept verbatim in
    /// <see cref="_myOpenDrops"/> so the late-joiner heartbeat resends the
    /// identical bytes (receivers dedupe by the dropId inside).
    /// </summary>
    private static byte[] BuildItemDropPayload(uint dropId, Guid itemClass, ushort amount, float health, float x, float y, float z)
    {
        var payload = new byte[Protocol.ItemDropUpPayloadLen];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, dropId);
        itemClass.TryWriteBytes(payload.AsSpan(4));
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(20), amount);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(22), health);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(26), x);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(30), y);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(34), z);
        return payload;
    }

    /// <summary>Puts one ItemDropUp (0x32) on the wire (first send and heartbeat both).</summary>
    private async Task SendItemDropAsync(Stream stream, byte[] payload, CancellationToken ct)
    {
        try
        {
            var packet = new byte[3 + payload.Length];
            packet[0] = Protocol.ItemDropUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)payload.Length);
            payload.CopyTo(packet, 3);
            await WritePacketAsync(stream, packet, ct);
        }
        catch (Exception ex) { Console.WriteLine($"[itemsync] drop send failed: {ex.Message}"); }
    }

    /// <summary>Puts one ItemClaimUp (0x34) on the wire.</summary>
    private async Task SendItemClaimAsync(Stream stream, uint dropId, CancellationToken ct)
    {
        try
        {
            var packet = new byte[3 + Protocol.ItemClaimUpPayloadLen];
            packet[0] = Protocol.ItemClaimUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.ItemClaimUpPayloadLen);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(3), dropId);
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine($"[itemsync] sent claim for drop {dropId}");
        }
        catch (Exception ex) { Console.WriteLine($"[itemsync] claim send failed: {ex.Message}"); }
    }

    // -------------------------------------------------------------------------
    // Death without Game Over (WO-113)
    // -------------------------------------------------------------------------

    /// <summary>
    /// The DLL floored the player (on) or finished the respawn/wake-up (off).
    /// Only the flag moves here; the next vitals tick carries it (the change
    /// detection in SendPlayerStateIfChangedAsync keys on the flags byte).
    /// </summary>
    private Task OnLocalDownedAsync(bool on, byte kind)
    {
        _localDowned = on;
        _localDownedKind = kind;
        if (on) Wo166NoteLocalDown(_lastX, _lastY, _lastZ);   // WO-166 R1: where this player went down
        Wo226DuelOnLocalDowned(on);                           // WO-226 Phase 3: in a duel his floor is the knockout that ends it
        if (on) _w132LocalGate.Down(DateTime.UtcNow); else _w132LocalGate.Up(DateTime.UtcNow);   // WO-132
        Console.WriteLine($"[respawn] local player {(on ? "DOWNED" : "back up")} kind={Protocol.RespawnReasonName(kind)} -- 0x1F unconscious bit {(on ? "set" : "cleared")}");
        return Task.CompletedTask;
    }

    /// <summary>Puts one PlayerRespawnedUp (0x3E) on the wire.</summary>
    private async Task SendPlayerRespawnedAsync(Stream stream, float x, float y, float z, byte reason, CancellationToken ct)
    {
        _w132LocalGate.Up(DateTime.UtcNow);   // WO-132: the grace runs from the wake
        try
        {
            var packet = new byte[3 + Protocol.PlayerRespawnedUpPayloadLen];
            packet[0] = Protocol.PlayerRespawnedUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.PlayerRespawnedUpPayloadLen);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(3), x);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(7), y);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(11), z);
            packet[15] = reason;
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine(FormattableString.Invariant(
                $"[respawn] sent 0x3E respawned at ({x:F1}, {y:F1}, {z:F1}) reason={Protocol.RespawnReasonName(reason)}"));
        }
        catch (Exception ex) { Console.WriteLine($"[respawn] 0x3E send failed: {ex.Message}"); }
    }

    /// <summary>Puts one GraveAddUp (0x40) or GraveRemoveUp (0x42) on the wire.</summary>
    private async Task SendGraveAsync(Stream stream, bool add, ulong id, float x, float y, float z, CancellationToken ct)
    {
        try
        {
            int len = add ? Protocol.GraveAddUpPayloadLen : Protocol.GraveRemoveUpPayloadLen;
            var packet = new byte[3 + len];
            packet[0] = add ? Protocol.GraveAddUp : Protocol.GraveRemoveUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)len);
            BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(3), id);
            if (add)
            {
                BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(11), x);
                BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(15), y);
                BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(19), z);
            }
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine(FormattableString.Invariant(
                $"[grave] sent 0x{packet[0]:X2} grave 0x{id:X16}{(add ? $" at ({x:F1}, {y:F1}, {z:F1})" : " removed")}"));
        }
        catch (Exception ex) { Console.WriteLine($"[grave] send failed: {ex.Message}"); }
    }

    /// <summary>
    /// SetSession(on) to the DLL, and optionally re-announce every grave the
    /// DLL says we still own. Both idempotent; cheap enough for a 5 s cadence.
    /// </summary>
    private async Task RespawnHeartbeatAsync(Stream stream, bool announceGraves, CancellationToken ct)
    {
        try
        {
            bool ok = await _combat.SetSessionAsync(true, ct);
            if (!ok && !_respawnSessionWarned)
            {
                _respawnSessionWarned = true;
                Console.WriteLine("[respawn] the DLL did not take SetSession -- the death guard stays vanilla this session (DLL absent or pre-WO-113)");
            }
            else if (ok && _respawnSessionWarned)
            {
                _respawnSessionWarned = false;
                Console.WriteLine("[respawn] the DLL took SetSession -- death guard eligible");
            }
            if (!announceGraves || !ok) return;
            var graves = await _combat.ListGravesAsync(ct);
            if (graves is null) return;
            foreach (var (id, x, y, z) in graves)
                await SendGraveAsync(stream, add: true, id, x, y, z, ct);
        }
        catch (Exception ex) { Console.WriteLine($"[respawn] heartbeat failed: {ex.Message}"); }
    }
    private bool _respawnSessionWarned;

    // -------------------------------------------------------------------------
    // Weather sync (WO-40 Phase 3)
    // -------------------------------------------------------------------------

    /// <summary>Puts one WeatherUp (0x2E) on the wire.</summary>
    private async Task SendWeatherAsync(Stream stream, string profile, ushort blendSec, CancellationToken ct)
    {
        try
        {
            var nameBytes = Encoding.UTF8.GetBytes(profile);
            var packet = new byte[3 + 1 + nameBytes.Length + 2];
            packet[0] = Protocol.WeatherUp;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)(1 + nameBytes.Length + 2));
            packet[3] = (byte)nameBytes.Length;
            nameBytes.CopyTo(packet, 4);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(4 + nameBytes.Length), blendSec);
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine($"[weather] sent profile '{profile}' blend={blendSec}");
        }
        catch (Exception ex) { Console.WriteLine($"[weather] send failed: {ex.Message}"); }
    }

    /// <summary>
    /// The weather arbiter, run from the position loop on a slow check
    /// cadence. Only acts when this client holds damage authority AND at
    /// least one peer is live -- solo, vanilla weather stays untouched.
    /// Re-rolls every <see cref="Protocol.WeatherRepickSeconds"/> (half the
    /// rolls keep the current profile), re-sends every
    /// <see cref="Protocol.WeatherHeartbeatSeconds"/> for late joiners.
    /// </summary>
    private void WeatherArbiterTick()
    {
        if (!config.WeatherSyncEnabled || !_isDamageAuthority) return;
        var now = DateTime.UtcNow;
        if (!_peerLastSeenUtc.Any(kv => (now - kv.Value) < TimeSpan.FromMinutes(2))) return;

        if (now >= _weatherNextRepickUtc && !_w151WeatherNative)   // WO-151: the host's own weather once it is read
        {
            _weatherNextRepickUtc = now.AddSeconds(Protocol.WeatherRepickSeconds);
            bool keep = _sessionWeatherProfile is not null && _weatherRng.Next(2) == 0;
            if (!keep)
            {
                string pick = WeatherProfilePool[_weatherRng.Next(WeatherProfilePool.Length)];
                if (pick != _sessionWeatherProfile)
                {
                    _sessionWeatherProfile = pick;
                    Console.WriteLine($"[weather] arbiter picked '{pick}'");
                    _weatherNextHeartbeatUtc = DateTime.MinValue; // send now
                }
            }
        }

        if (_sessionWeatherProfile is string profile && now >= _weatherNextHeartbeatUtc)
        {
            _weatherNextHeartbeatUtc = now.AddSeconds(Protocol.WeatherHeartbeatSeconds);
            _ = _sendWeather?.Invoke(profile, WeatherBlendSeconds);
            _ = ApplyWeatherAsync(profile, WeatherBlendSeconds);
        }
    }

    /// <summary>
    /// Applies a weather profile in the mod (idempotent: change-gated here so
    /// arbiter heartbeats do not restart the blend every two minutes).
    /// </summary>
    private async Task ApplyWeatherAsync(string profile, ushort blendSec)
    {
        if (profile == _lastAppliedWeatherProfile) return;
        // WO-151: at the main menu the call never reaches a world (ExecLuaAsync's menu gate): not applied yet
        if (_where == GameWhere.Menu) return;
        _lastAppliedWeatherProfile = profile;
        Console.WriteLine($"[weather] applying profile '{profile}' blend={blendSec}");
        try
        {
            await ExecLuaAsync(string.Format(CultureInfo.InvariantCulture,
                "if KCD2MP_ApplyWeather then KCD2MP_ApplyWeather(\"{0}\",{1}) end", profile, blendSec));
        }
        catch { /* game might have unloaded */ }
    }

    /// <summary>
    /// Applies a peer's resolved skip to this world: forward-only
    /// Calendar.SetWorldTime plus the toast, both in the mod. Queued instead
    /// when our own skip is still resolving -- SetWorldTime mid-skip is
    /// untested, and our own skip's result may supersede it anyway.
    /// </summary>
    private async Task ApplyTimeSkipAsync(byte sourceId, byte kind, uint worldTime, bool quiet, CancellationToken ct, DateTime? receivedUtc = null)
    {
        // WO-140: this game's own C_SkipTime runs (the DLL's edges -- the log's AfterSkipTime marker only
        // comes at the end): a clock write now reaches the skip's target and ends it (observed: the host's
        // result written 1 s into the joiner's shared sleep ended it, with almost no rest). Held for the end.
        if (_localSkipActive || _awaitSkipDoneTime || _w140LocalSkipping)
        {
            lock (_timeSkipLock)
            {
                if (_pendingTimeSkip is null || worldTime > _pendingTimeSkip.Value.WorldTime)
                    _pendingTimeSkip = (sourceId, kind, worldTime, quiet, DateTime.UtcNow);
            }
            return;
        }

        string who = _ghostNames.TryGetValue(sourceId, out var dn) ? dn : $"player {sourceId}";

        // WO-88 finding 4: quiet reports now arrive about once a minute from
        // every peer (periodic announce). One that sits within natural skew of
        // our own extrapolated clock is not a gap to close -- writing it would
        // nudge the sky forward for nothing, and two clients doing that to
        // each other would ratchet. Announced skips (quiet=false) are never
        // gated: a real sleep/wait is applied as it always was.
        if (quiet && !ReloadReconcile.QuietSyncWorthApplying(worldTime, _lastPolledWorldTime, _lastPollUtc,
                DateTime.UtcNow, WorldTimeRatio, TimeJumpThresholdSeconds))
        {
            Console.WriteLine($"[timeskip] {who} -> worldTime={worldTime} (quiet) within skew of our clock ({_lastPolledWorldTime}) -- not applied");
            return;
        }

        // WO-207 C.3 (mp_skip_end_exact): an announced skip's end is the host's clock at that moment; held through this game's own skip, it
        // is that moment plus the real time since, at the world's ratio -- this clock meets the host's now, not after the slow pull-in.
        uint rawEnd = worldTime;
        bool exact = !quiet && W207("skip_end_exact");
        if (exact) worldTime = Wo207Rules.SkipEndTarget(worldTime, receivedUtc ?? DateTime.UtcNow, DateTime.UtcNow, WorldTimeRatio);
        Console.WriteLine($"[timeskip] {who} -> worldTime={worldTime} kind={kind}{(quiet ? " (quiet)" : "")}{(exact && worldTime != rawEnd ? $" (the host's end {rawEnd} + the real time since)" : "")}");
        try
        {
            await ExecLuaAsync(string.Format(CultureInfo.InvariantCulture,
                "if KCD2MP_ApplyTimeSkip then KCD2MP_ApplyTimeSkip(\"{0}\",{1},{2},{3}) end",
                EscapeLua(who), kind, worldTime, quiet || W140SharedSkip ? "true" : "false"));   // WO-140: both slept -- no "slept till" toast
            if (exact && W140SharedSkip)   // WO-207 C.3: this game's own count ran past the host's end -- back to it now (the forward write above covers behind)
            {
                var pulled = await _combat.Wo140PullAsync(worldTime, worldTime, ct);
                Console.WriteLine(pulled is { Result: 1 } pr ? $"MP-W207 skip end: this clock had run {pr.Before - worldTime} s past the host's -- set to it ({pr.Before} -> {pr.After})"
                                                            : $"MP-W207 skip end: this clock meets the host's end {worldTime} (forward written{(pulled is { Result: 3 } ? "; a skip still runs, the pull waits" : "")})");
                // WO-210 H.5 (the bench's wait-night: the joiner 9.8 game-hours ahead of the host for 30 s after a shared wait): this pull set
                // the clock back, and the next poll read the backward step as a save reload and converged forward to the old reading again.
                // It is this machine's own write -- the poll starts from it, as WO-140's pull does (the twin skip_end_sticks off: the old order)
                if (pulled is { Result: 1 } own && W210("skip_end_sticks"))
                {
                    _lastPolledWorldTime = own.After;
                    _lastPollUtc = DateTime.UtcNow;
                    _suppressJumpUntilUtc = DateTime.UtcNow.AddSeconds(30);
                }
            }
            // WO-102 Phase 6: a peer's announced sleep/wait/fast travel is a
            // resync point here too (quiet clock reports are not).
            if (!quiet)
            {
                await RequestNpcResyncAsync(kind == Protocol.TimeSkipKindFastTravel ? NpcResyncReason.FastTravel : NpcResyncReason.Sleep, _resyncStream, ct);
            }
        }
        catch { /* game might have unloaded */ }

        // The applied advance must not read as a fresh local jump on the next
        // poll, or two clients would bounce the same skip back and forth.
        _suppressJumpUntilUtc = DateTime.UtcNow.AddSeconds(30);
        _lastPolledWorldTime = Math.Max(worldTime, _lastPolledWorldTime ?? 0);
        _lastPollUtc = DateTime.UtcNow;
    }

    private void ApplyPendingTimeSkipIfAny()
    {
        (byte SourceId, byte Kind, uint WorldTime, bool Quiet, DateTime ReceivedUtc)? pending;
        lock (_timeSkipLock)
        {
            pending = _pendingTimeSkip;
            _pendingTimeSkip = null;
        }
        if (pending is not null)
            _ = ApplyTimeSkipAsync(pending.Value.SourceId, pending.Value.Kind,
                pending.Value.WorldTime, pending.Value.Quiet, CancellationToken.None, pending.Value.ReceivedUtc);
    }

    /// <summary>
    /// Applies a received PauseDown (0x1D): a peer entered or left a menu.
    ///
    /// WO-11 originally had every receiver drop its own <c>t_scale</c> for as
    /// long as any peer was paused. **That is retired (WO-13 Phase 0) and must
    /// not come back**: it is correct for two players and wrong at any real
    /// size, because in a 20-person session one player opening their inventory
    /// would visibly slow the other nineteen. Nothing here touches the local
    /// simulation any more -- a player's own game never slows because someone
    /// else paused.
    ///
    /// The packet survives as a pure presence signal. The peer's ghost gets an
    /// "[in menu]" tag on its nameplate so a motionless, unresponsive figure
    /// reads as "stepped away" rather than as a broken ghost.
    /// </summary>
    /// <summary>
    /// Starts pumping <c>KCD2MP_InterpPump()</c> into the game (WO-13 Phase 1).
    ///
    /// Idempotent: the local menu state can be re-asserted (two overlapping
    /// markers, or the manual override arriving on top of automatic
    /// detection) without stacking a second pump.
    ///
    /// Sent unbatched. The batch buffer is flushed by the agent's own position
    /// loop, which would add a whole tick of latency to every pumped frame for
    /// no reason -- and unlike most Lua this agent sends, the *timing* is the
    /// entire point.
    /// </summary>
    private void StartInterpPump()
    {
        lock (_interpPumpLock)
        {
            if (_interpPumpCts is not null) return;
            var cts = new CancellationTokenSource();
            _interpPumpCts = cts;
            _ = Task.Run(async () =>
            {
                Console.WriteLine("[menu] local menu open -- pumping interp tick");
                int frames = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    while (!cts.IsCancellationRequested)
                    {
                        try { await _transport.ExecuteNowAsync("KCD2MP_InterpPump()", cts.Token); }
                        // WO-147: only the pump's own cancel stops it -- an ExecuteString timeout is an
                        // OperationCanceledException too, and one stopped the field host's pump mid-menu for good.
                        catch (OperationCanceledException) when (cts.IsCancellationRequested) { break; }
                        catch (OperationCanceledException) { await Task.Delay(50); }
                        catch { /* a dropped frame is not worth stopping the pump for */ }
                        frames++;
                    }
                }
                finally
                {
                    sw.Stop();
                    double hz = sw.Elapsed.TotalSeconds > 0.05 ? frames / sw.Elapsed.TotalSeconds : 0;
                    Console.WriteLine($"[menu] local menu closed -- pumped {frames} frames in "
                                    + $"{sw.Elapsed.TotalSeconds:F1}s ({hz:F1} Hz)");
                }
            }, cts.Token);
        }
    }

    /// <summary>Stops the pump if running. Safe to call when it is not.</summary>
    private void StopInterpPump()
    {
        CancellationTokenSource? cts;
        lock (_interpPumpLock)
        {
            cts = _interpPumpCts;
            _interpPumpCts = null;
        }
        if (cts is null) return;
        try { cts.Cancel(); } catch { }
        cts.Dispose();
    }

    private async Task ApplyPeerPauseAsync(byte sourceGhostId, bool paused, CancellationToken ct, bool? badge = null)
    {
        try
        {
            Wo127NotePeerMenu(sourceGhostId, paused);   // WO-127
            bool inMenu = badge ?? paused;   // WO-229 Phase 4: the nameplate's "[in menu]" says a menu, not any pause reason
            await ExecLuaAsync(
                $"KCD2MP_SetGhostMenuState(\"{sourceGhostId}\", {(inMenu ? "true" : "false")})");
            Console.WriteLine($"[menu] ghost {sourceGhostId} {(paused ? "paused" : "running")}, {(inMenu ? "in" : "not in")} a menu");
        }
        catch (Exception ex) { Console.WriteLine($"[menu] ghost {sourceGhostId} tag failed: {ex.Message}"); }
    }

    // -------------------------------------------------------------------------
    // Shared player combat (WO-28)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Flow A: puts this player's own health on the wire (0x1F) when it has
    /// moved materially, rate-limited, plus a slow unconditional heartbeat.
    ///
    /// Silently does nothing when the sample carries no health -- a v1 emit
    /// line from an older kdcmp.pak, or the HTTP transport, which never reads
    /// it. That is the whole of this layer's mixed-version story: an old pak
    /// means peers see no health for this player, not a broken session.
    ///
    /// The heartbeat exists for the same reason appearance has one: the relay
    /// is stateless and replays nothing, so a peer who joins after this
    /// player's last real health change would otherwise render no health at
    /// all until the next time they got hit.
    /// </summary>
    private async Task SendPlayerStateIfChangedAsync(Stream stream, PlayerState st, CancellationToken ct)
    {
        if (st.Health is not { } health) return;
        float stamina = st.Stamina ?? Protocol.UnknownStat;

        byte flags = 0;
        if (st.IsUnconscious == true || _localDowned) flags |= Protocol.PlayerStateFlagUnconscious;   // WO-113: downed = a body
        // WO-154 2: a knockout or the death guard's knockdown kind -- he wakes where he lies (shown lying, not hidden)
        if ((st.IsUnconscious == true && !_localDowned) || (_localDowned && _localDownedKind == Protocol.RespawnReasonKnockdown))
            flags |= Protocol.PlayerStateFlagKnockedDown;
        flags |= Wo197KnockoutFlag(st.IsUnconscious);   // WO-197 B4: the game's own knockout, apart from the death guard's knockdown
        // Bleeding has no confirmed read on this build -- it is a buff, and the
        // mod's emitter does not sample the buff list. The bit stays clear
        // rather than being faked from low health, which would be a guess a
        // receiver could not tell from a measurement.

        var now = DateTime.UtcNow;
        bool changed = _lastSentHealth is null
            || Math.Abs(_lastSentHealth.Value - health) >= Protocol.PlayerStateHealthThreshold
            || (stamina >= 0 && _lastSentStamina is not null
                && Math.Abs(_lastSentStamina.Value - stamina) >= Protocol.PlayerStateHealthThreshold)
            || flags != _lastSentVitalFlags;
        bool heartbeatDue = (now - _lastPlayerStateSentUtc).TotalSeconds >= Protocol.PlayerStateHeartbeatSeconds;

        if (!changed && !heartbeatDue) return;
        // The rate limit applies to change-driven sends only. A heartbeat is
        // already slower than it by two orders of magnitude, and letting the
        // limiter swallow one would defeat the point of having it.
        if (changed && !heartbeatDue
            && (now - _lastPlayerStateSentUtc).TotalMilliseconds < Protocol.PlayerStateMinIntervalMs) return;

        var packet = new byte[3 + Protocol.PlayerStateUpPayloadLen];
        packet[0] = Protocol.PlayerStateUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.PlayerStateUpPayloadLen);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(3), health);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(7), stamina);
        packet[11] = flags;
        try
        {
            await WritePacketAsync(stream, packet, ct);
            if (changed)
                Console.WriteLine($"[vitals] sent health={health:F1} stamina={stamina:F1} flags={flags}");
            _lastSentHealth = health;
            _lastSentStamina = stamina;
            _lastSentVitalFlags = flags;
            _lastPlayerStateSentUtc = now;
        }
        catch (Exception ex) { Console.WriteLine($"[vitals] send failed: {ex.Message}"); }
    }

    /// <summary>
    /// Flow C: declares this player's own death (0x23) exactly once per life.
    ///
    /// Sent by the dying player's own client and never inferred by a peer from
    /// health reaching zero -- see Protocol's 0x23 documentation. The emitter
    /// reports "dead" on every frame for as long as the death screen is up, so
    /// the latch here is what makes that one packet rather than fifty a second;
    /// the receiver treats a repeat as idempotent anyway, but flooding the relay
    /// to rely on that would be rude.
    ///
    /// The latch clears when the emitter reports the player alive again, which
    /// is what a completed save reload looks like from here. That is also why
    /// this reads IsDead rather than tracking a one-way "has died" bit: a player
    /// reloads and lives again in the same session, repeatedly.
    /// </summary>
    private async Task SendDeathIfNewAsync(Stream stream, PlayerState st, CancellationToken ct)
    {
        if (st.IsDead is not { } dead) return;   // v1 line: no opinion either way

        if (!dead)
        {
            if (_sentDeathForThisLife)
                Console.WriteLine("[death] local player is alive again -- ready to report a future death");
            _sentDeathForThisLife = false;
            return;
        }

        if (_sentDeathForThisLife) return;
        _sentDeathForThisLife = true;
        // WO-100.5 Phase 3: our body is about to be replaced. Everything in
        // flight for the old one is now invalid, and the receiver cannot see
        // that discontinuity -- so name it.
        _actionOut.BumpIncarnation();

        var packet = new byte[3];
        packet[0] = Protocol.PlayerDeathUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.PlayerDeathUpPayloadLen);
        try
        {
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine("[death] local player died -- told the relay");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[death] send failed: {ex.Message}");
            _sentDeathForThisLife = false;   // unsent: let the next tick try again
        }
    }

    /// <summary>
    /// Flow B outbound: an NPC in THIS world hurt the ghost standing in for
    /// player <paramref name="targetGhostId"/>, so tell that player (0x21).
    ///
    /// Only reached when this client holds Rule 2's damage authority -- gated
    /// both here and in the mod, which does not even sample ghost health
    /// otherwise, and again at the relay, which drops a PlayerHitUp from a
    /// non-holder. Three gates for one rule because getting it wrong does not
    /// look like a bug: it looks like players taking N times the damage they
    /// should in an N-peer session.
    ///
    /// <paramref name="healthLoss"/> is a positive loss amount, matching
    /// CombatSoul::TakeDamage's own argument semantics on the receiving end.
    /// </summary>
    /// <summary>
    /// NPC sync (WO-32): puts one tracked NPC's state on the wire (0x26).
    /// Rate limiting and change detection live in the mod's emitter, not here
    /// -- by the time an npc_state event reaches this method it is already
    /// worth sending. The mod also gates ambient emission on
    /// KCD2MP.hitSensorOn (only the Rule 2 authority samples the 30 m set)
    /// and the relay routes per entity anyway, the same two-layer defence
    /// PlayerHitUp has.
    ///
    /// <paramref name="asClaim"/> (WO-39 Phase 2) marks a manipulated-body
    /// emission from the mod's drag sensor: a non-authority IS allowed to
    /// send those -- sending is how an entity is claimed -- so the authority
    /// gate is skipped and the relay's per-entity table arbitrates.
    /// </summary>
    private async Task SendNpcStateAsync(Stream stream, string npcName,
                                         float x, float y, float z, float rotZ,
                                         float health, byte flags, CancellationToken ct,
                                         bool asClaim = false)
    {
        if (!asClaim && !_isDamageAuthority)
        {
            Console.WriteLine($"[npcsync] not the world authority -- discarding state for '{npcName}'");
            return;
        }
        if (!NpcNamePattern.IsMatch(npcName) || npcName.Length > Protocol.MaxNpcNameLen)
        {
            Console.WriteLine($"[npcsync] refusing to send malformed NPC name '{npcName}'");
            return;
        }

        // WO-102 Phase 6: bytes from NpcStateCodec so the relay round-trip gate
        // sends exactly what this method sends (the WO-101 rule).
        // WO-110 R6: per-name sequence and this agent's ms clock ride along
        // (protocol v7) so the receiver renders on sender time.
        ushort seq;
        lock (_npcSeqOut) { _npcSeqOut.TryGetValue(npcName, out ushort s0); seq = unchecked((ushort)(s0 + 1)); _npcSeqOut[npcName] = seq; }
        // WO-118: milliseconds since boot from the QPC (Stopwatch), not
        // Environment.TickCount64 -- that one advances in ~15.6 ms system ticks,
        // and the receiver's sender clock reproduced the quantization as
        // segment-length noise (walker speed sd 0.23 m/s vs 0.04 m/s with 1 ms
        // stamps, solo, docs/WO-118-findings.md). Same epoch semantics (boot),
        // so a reconnecting agent keeps a continuous clock.
        var packet = NpcStateCodec.BuildUp(npcName, x, y, z, rotZ, health, flags, seq, SenderMsNow());
        _w209NpcIn.AddOrUpdate(npcName, 1, (_, n) => n + 1);   // WO-209: the host's side of the minute line (samples sent per NPC)
        if ((flags & Protocol.NpcStateFlagResync) != 0) _resyncEmitted++;
        if (!asClaim) Wo132NoteNpcState(npcName, flags);   // WO-132: a drawn NPC's combat state is watched
        try { await WritePacketAsync(stream, packet, ct); if (!asClaim) { _stats.NpcStateOut++; Wo127NoteSent(npcName); } }   // WO-110 Phase 6: a SENT packet, not a hand-off
        catch (Exception ex) { Console.WriteLine($"[npcsync] send failed: {ex.Message}"); }
    }

    private async Task SendPlayerHitAsync(Stream stream, byte targetGhostId,
                                          float healthLoss, float staminaLoss, CancellationToken ct)
    {
        if (!_isDamageAuthority)
        {
            Console.WriteLine($"[playerhit] not the damage authority -- discarding a {healthLoss:F1} delta on ghost {targetGhostId}");
            return;
        }
        // guard 3, again: regeneration is not a hit. WO-157 3b.1: a blow that cost only stamina IS one -- 14 of the field's
        // 16 blows on the joiner's figure measured hp -0.0 st -30..-38 and none of them reached him ("attacked around 20
        // times, no damage"); now his own game takes the stamina, and the figure's stamina falls with his (the DLL no
        // longer refills it), so the blows that follow cost health as they would him.
        if (healthLoss <= 0 && staminaLoss <= 0) return;
        if (healthLoss < 0) healthLoss = 0;

        var packet = new byte[3 + Protocol.PlayerHitUpPayloadLen];
        packet[0] = Protocol.PlayerHitUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.PlayerHitUpPayloadLen);
        packet[3] = targetGhostId;
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(4), healthLoss);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(8), staminaLoss);
        packet[12] = 0;
        try
        {
            await WritePacketAsync(stream, packet, ct);
            Console.WriteLine($"[playerhit] ghost {targetGhostId} lost {healthLoss:F1} here -- told its owner");
        }
        catch (Exception ex) { Console.WriteLine($"[playerhit] send failed: {ex.Message}"); }
    }

    /// <summary>
    /// Flow B inbound: the damage authority says an NPC in its world hurt this
    /// player, so apply it to the real local Henry (0x22).
    ///
    /// Applied through the DLL, not Lua, for the same reason all damage is:
    /// Lua health writes are inert (docs/PROJECT-STATE.md s2). The soul is
    /// addressed by <see cref="PlayerHenrySharedSoulGuid"/> -- the same value on
    /// every installation, which is precisely why it is useless as a
    /// cross-client *identifier* (WO-26 Phase 1) and exactly right as a local
    /// "the player, here" lookup.
    ///
    /// No echo is possible from this: the damage lands on the local player, and
    /// the outbound sampler that could re-report it (the DLL's) deliberately
    /// excludes the player from its tracked set, while the mod's ghost sampler
    /// only ever looks at ghosts.
    ///
    /// The recipient does not reply. Their next Flow A broadcast carries the
    /// new authoritative health, which is what corrects everyone -- including
    /// the sender, whose own locally-damaged ghost health is deliberately not
    /// treated as the truth.
    /// </summary>
    private async Task<bool> ApplyPlayerHitAsync(float healthLoss, float staminaLoss, CancellationToken ct)
    {
        if (healthLoss <= 0 && staminaLoss <= 0) return false;
        if (Wo132RefuseLocal(healthLoss)) return false;   // WO-132: never while I am down or waking

        // A stamina reading the sender could not obtain arrives as
        // Protocol.UnknownStat; passing that straight into TakeDamage would
        // *restore* stamina, so it is floored rather than forwarded.
        float st = staminaLoss > 0 ? staminaLoss : 0f;
        // WO-155: an NPC's or an animal's blow never knocks a player down (the game's scripted two-argument hit does,
        // whenever he is not in a combat stance: 10 knockdowns in 13 minutes in the field); the four-argument call with
        // SuppressHitReaction takes exactly the health and stamina. A death still kills him as before.
        bool noFall = Wo155SuppressNpcHit();
        bool applied = await _combat.ApplyDamageAsync(PlayerHenrySharedSoulGuid, st, healthLoss,
                                                     suppressHitReaction: noFall, ct);
        if (applied)
            Console.WriteLine($"[playerhit] took {healthLoss:F1} damage{(st > 0 ? $" and {st:F1} stamina" : "")} from an NPC in the authority's world{(noFall ? " (no knockdown: WO-155)" : "")}");
        else
            Console.WriteLine($"[playerhit] {healthLoss:F1} damage NOT applied -- KCDMP.dll is not injected, so " +
                              "NPC hits from other players' worlds cannot reach this player");
        return applied;   // WO-161: the verdict's line says whether it landed
    }

    /// <summary>
    /// The local player's soul id. Identical on every installation
    /// (4c2dcffb-dea1-6263-72d7-b39f4db2d8b5 = player_henry, read live in
    /// WO-26 Phase 1), which makes it useless for telling one player from
    /// another on the wire -- and exactly right for "the player, in this
    /// process", which is all Flow B's receiver needs.
    /// </summary>
    private static readonly Guid PlayerHenrySharedSoulGuid =
        new("4c2dcffb-dea1-6263-72d7-b39f4db2d8b5");

    /// <summary>
    /// Applies a CombatRole (0x25): the relay saying whether this client now
    /// holds NPC→player damage authority. Pushed into the mod so the ghost
    /// health sampling is not merely ignored but never runs.
    /// </summary>
    private async Task ApplyCombatRoleAsync(bool isAuthority, CancellationToken ct)
    {
        // WO-118: the FIRST role of a connection is always pushed. A fresh agent
        // starts at _isDamageAuthority == false, so a first "not the authority"
        // used to be a no-op here -- and the game's Lua kept whatever an earlier
        // agent (or an earlier relay where this machine WAS the authority) had
        // set: no pause, no detach, and this joiner streaming NPCs as a second
        // authority (observed solo, WO-118: hit_sensor_was=on after a restart).
        bool first = !_combatRoleApplied;
        _combatRoleApplied = true;
        if (!first && _isDamageAuthority == isAuthority) return;
        _isDamageAuthority = isAuthority;
        Console.WriteLine(isAuthority
            ? "[role] this client now holds NPC->player damage authority"
            : "[role] this client no longer holds NPC->player damage authority");
        try { await ExecLuaAsync($"if KCD2MP_SetHitSensor then KCD2MP_SetHitSensor({(isAuthority ? "true" : "false")}) end"); }
        catch (Exception ex) { Console.WriteLine($"[role] could not tell the mod: {ex.Message}"); }
        await Wo133TickAsync();   // WO-133: the role decides the shared-world quest gate; tell the mod now, not on the next tick
        await Wo176PushConfigAsync();   // WO-176: the figure check runs in the host's world only
    }

    private async Task SendAppearanceAsync(Stream stream, Guid[] itemClasses, CancellationToken ct)
    {
        int payloadLen = 1 + itemClasses.Length * Protocol.ItemClassLen;
        var packet = new byte[3 + payloadLen];
        packet[0] = Protocol.AppearanceUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)payloadLen);
        packet[3] = (byte)itemClasses.Length;
        int o = 4;
        foreach (var cls in itemClasses)
        {
            cls.TryWriteBytes(packet.AsSpan(o, Protocol.ItemClassLen));
            o += Protocol.ItemClassLen;
        }
        await WritePacketAsync(stream, packet, ct);
    }

    // -------------------------------------------------------------------------
    // Receive loop – server pushes Ghost and Name packets to us
    // -------------------------------------------------------------------------

    /// <summary>One relay frame, stamped the moment its last byte was read. WO-206 E: <paramref name="Stamp"/> is the world epoch known
    /// at that moment (Wo206StampAtRead); 0 = none.</summary>
    private readonly record struct InFrame(int Type, byte[] Payload, long Arrival, uint Stamp);

    /// <summary>
    /// WO-118 follow-up: the relay reader. It only reads, stamps and feeds:
    /// every frame is stamped the moment its bytes are in, NpcState and Ghost
    /// samples go to KCDMP.dll's writer right there (<see cref="FeedNativeAtRead"/>),
    /// and the frame is handed to <see cref="ProcessFramesAsync"/>, which owns
    /// everything else -- the Lua pushes included. Before, one serial loop did
    /// both, so a Lua batch waiting on the game stalled the socket: past ~680
    /// samples/s at 75 fps (~233/s with the game in the background) the TCP
    /// backlog grew, every arrival stamp included it, and every puppet was
    /// written once per late sample (docs/WO-118-findings.md s3.10).
    /// A processor that dies ends the reader too, as the single loop did.
    /// </summary>
    private async Task ReceiveLoopAsync(Stream stream, CancellationToken ct)
    {
        var frames = Channel.CreateUnbounded<InFrame>(new UnboundedChannelOptions { SingleReader = true });
        _frameWriter = frames.Writer;   // WO-136: the load hold replays held frames through here
        var processor = ProcessFramesAsync(frames.Reader, ct);
        // WO-147: the leash's own lane. In the field every leash message waited behind a minute of NPC
        // frames in the one processor (the joiner's "[ping]" read 40-63 s): countdowns came in bursts,
        // a pull's answer came after its timeout. Leash frames never wait for NPC traffic now.
        var leashLane = Channel.CreateUnbounded<InFrame>(new UnboundedChannelOptions { SingleReader = true });
        _ = Wo147LeashLaneAsync(leashLane.Reader, ct);
        // WO-207 A.1: the conversation's own lane. On the bench the listener's camera samples waited 3-5 s behind NPC traffic and the
        // listener's DLL ended the view for silence; a line or a vote is a moment too (lines, options, votes, the camera, the end).
        var convLane = Channel.CreateUnbounded<InFrame>(new UnboundedChannelOptions { SingleReader = true });
        _ = Wo207ConvLaneAsync(convLane.Reader, ct);
        // WO-207 B.3: the activity frames' own lane (each row a native write through the pipe; in order, never in the frame processor's way)
        var actLane = Channel.CreateUnbounded<InFrame>(new UnboundedChannelOptions { SingleReader = true });
        _ = Wo207ActivityLaneAsync(actLane.Reader, ct);
        var sceneLane = Channel.CreateUnbounded<InFrame>(new UnboundedChannelOptions { SingleReader = true });   // WO-230
        _ = Wo230SceneLaneAsync(sceneLane.Reader, ct);
        // The coalescer's clock: a pending Lua push must go out once it is due
        // even when no further frame for that NPC arrives (a puppet that just
        // stopped). Through the channel, so the push state stays single-threaded.
        _ = Task.Run(async () =>
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(NativeLuaFlushTick, ct);
                    if (!frames.Writer.TryWrite(new InFrame(FlushTickType, Array.Empty<byte>(), 0, 0))) break;
                }
            }
            catch (OperationCanceledException) { }
        });
        var header = new byte[3];
        try
        {
            while (!ct.IsCancellationRequested && !processor.IsCompleted)
            {
                await ReadExactAsync(stream, header, ct);
                int type       = header[0];
                int payloadLen = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(1));
                var payload    = new byte[payloadLen];
                await ReadExactAsync(stream, payload, ct);
                long arrival   = Stopwatch.GetTimestamp();
                int wireBytes  = payloadLen + 3;
                if (type == Protocol.NpcStateQDown)   // WO-213 D.3: the relay's compact NPC state, back to the 0x27 payload everything below reads
                {
                    if (Wo213Expand(payload) is not { } full) { Wo213NoteIn(type, payload, arrival, wireBytes); continue; }
                    type = Protocol.NpcStateDown; payload = full;
                }
                Wo213NoteIn(type, payload, arrival, wireBytes);   // WO-213 A.1/A.5: at the socket, before any queue of this agent
                Wo138NoteArrival(type, payload);   // WO-138: the source's link is alive (the joiner's hold)
                Wo147NotePositionAtRead(type, payload, arrival);   // WO-147: the leash's positions, stamped as they arrive
                Wo147NoteNpcAtRead(type, payload, arrival);        // the backlog fix: the newest sample of each NPC/avatar, as read
                Wo218NoteAtRead(type, payload, arrival);           // WO-218 A.2: each body's newest NPC state, as read (the shed's "superseded")
                Volatile.Write(ref _w202LastReadMs, W147StampMs(arrival));   // WO-202 III.2: the queue's lag is measured against this
                if (Wo213TakeAtRead(type, payload)) continue;   // WO-213: the relay's answer to the hello
                if (_w213Repeats is { } rf)   // WO-213 C.2: a relay repeat of a posture / opponent already applied here goes no further
                {
                    if (rf.Filter(type, payload, Environment.TickCount64) is not { } kept) continue;
                    payload = kept;
                }
                if (W202("ping_network") && Wo202TakeAtRead(type, payload)) continue;   // WO-202 III.2: the network's answers, never behind the queue
                if (Wo206TakeAtRead(type, payload)) continue;   // WO-206 E: an epoch is known from the frame it arrives in, never behind the queue
                bool sceneBus = Wo230SceneBusAtRead(type, payload);   // WO-230: "the host's copy runs" releases this joiner's held copy as it is read
                uint stamp = Wo206StampAtRead(payload);         // WO-206 E: the world epoch this frame was sent under
                if (Wo147IsLeashFrame(type)) { leashLane.Writer.TryWrite(new InFrame(type, payload, arrival, stamp)); continue; }
                if (type == Protocol.ConvDown && W207("conv_lane")) { convLane.Writer.TryWrite(new InFrame(type, payload, arrival, stamp)); continue; }   // WO-207 A.1
                if ((type == Protocol.ActivityHostDown || type == Protocol.ActivityExtraDown) && W207("queue_decouple"))   // WO-207 B.3
                { actLane.Writer.TryWrite(new InFrame(type, payload, arrival, stamp)); continue; }
                if (sceneBus) { sceneLane.Writer.TryWrite(new InFrame(type, payload, arrival, stamp)); continue; }   // WO-230: a scene's messages never wait behind the world's
                FeedNativeAtRead(type, payload, arrival);
                if (W202("net_game_queue") && Wo202Coalesce(frames.Writer, type, payload, arrival, stamp)) continue;   // WO-202 III.1: a waiting state is replaced
                Wo207Queue(frames.Writer, new InFrame(type, payload, arrival, stamp), type);   // WO-207 B.1
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or SocketException or EndOfStreamException) { }
        finally { frames.Writer.TryComplete(); leashLane.Writer.TryComplete(); convLane.Writer.TryComplete(); actLane.Writer.TryComplete(); sceneLane.Writer.TryComplete(); }
        await processor;
    }

    /// <summary>
    /// WO-118 follow-up: the per-frame native feed, on the reader. The same
    /// decode and name rules as the processor's handlers (which drop what this
    /// drops, and count it); anything malformed is simply not fed.
    /// </summary>
    private void FeedNativeAtRead(int type, byte[] payload, long arrival, bool replay = false)
    {
        // WO-136: while a world loads nothing is bound or written natively either (the replay feeds it later).
        if (!replay && Wo136HeldType(type) && Wo136Holding) return;
        if (W140Away && Wo140Rules.DroppedWhenSeparate(type)) return;   // WO-140: a joiner in its own world (counted by the processor); WO-229: or loading it
        if (type == Protocol.NpcStateDown
            && payload.Length >= 1 + 1 + 1 + Protocol.NpcStateFixedTail
            && payload.Length <= 1 + 1 + Protocol.MaxNpcNameLen + Protocol.NpcStateFixedTail)
        {
            int nameLen = payload[1];
            if (payload.Length != 2 + nameLen + Protocol.NpcStateFixedTail) return;
            string npcName = Encoding.UTF8.GetString(payload, 2, nameLen);
            if (!NpcNamePattern.IsMatch(npcName)) return;
            if (!_w136Ridden.IsEmpty && Wo136Rules.DropRidden(_w136Ridden, npcName, DateTime.UtcNow)) return;   // WO-136: the rider's horse
            if (!_w148Held.IsEmpty && Wo148DropCarried(npcName)) return;   // WO-148: a carried body is the carrier's
            int o = 2 + nameLen;
            _w164NpcPos[npcName] = (ReadFloat(payload, o), ReadFloat(payload, o + 4), Environment.TickCount64);   // WO-164 D2
            _nativeFeed.Enqueue(new NativeNpcSample(payload[0], npcName,
                ReadFloat(payload, o), ReadFloat(payload, o + 4), ReadFloat(payload, o + 8), ReadFloat(payload, o + 12),
                // WO-121: 0x80 is the pipe's own "state block follows" bit, never a wire flag.
                (byte)(payload[o + Protocol.NpcStateFlagsOffset] & ~NativeNpcCodec.FlagState2),
                BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(o + Protocol.NpcStateSeqOffset)),
                BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(o + Protocol.NpcStateSenderMsOffset)),
                arrival));
        }
        else if (type == Protocol.Ghost && PositionCodec.TryDecodeGhost(payload, out var gs))
        {
            // The ghost body is "kcd2mp_<id>" (KCD2MP_SpawnGhost); riding is
            // passed as the carried bit so the DLL leaves a rider to the horse
            // (the mod unbinds a riding ghost as well).
            ushort gSeq = _ghostNativeSeq.AddOrUpdate(gs.GhostId, 1, (_, v) => unchecked((ushort)(v + 1)));
            // gs.SenderMs (0 from a sender without the stamp) puts the sample on
            // the peer's clock: the DLL's sender_stamp and need tracker then treat
            // the ghost exactly like a sender-stamped NPC stream.
            // WO-121: the v8 state block rides the same sample, so the DLL's
            // per-frame gait / crouch / combat hold for this avatar sees it in
            // the frame the position does.
            _nativeFeed.Enqueue(new NativeNpcSample(gs.GhostId, "kcd2mp_" + gs.GhostId, gs.X, gs.Y, gs.Z, gs.RotZ,
                gs.IsRiding ? (byte)0x10 : (byte)0, gSeq, gs.SenderMs, arrival, gs.State2));
            Wo154FeedRiddenHorse(gs, gSeq, arrival);   // WO-154 5: the ridden horse rides the rider's stream
            // WO-121: the newest sender stamp per peer -- the clock an event's
            // own stamp is judged against (Protocol.EventStaleMs).
            if (gs.SenderMs != 0) _ghostLastSenderMs[gs.GhostId] = gs.SenderMs;
        }
    }

    /// <summary>
    /// WO-118 follow-up: the coalescer's flush tick (<see cref="NpcLuaCoalescer.TakeDue"/>).
    /// Lua keeps gait, weapons and policy for a native puppet, none of which
    /// needs 10 Hz positions, and every push it no longer gets is a slot in the
    /// ExecuteString budget the socket used to wait on.
    /// </summary>
    private async Task FlushDueNpcLuaPushesAsync()
    {
        if (_npcLua.Tracked == 0) return;
        var due = _npcLua.TakeDue(NpcNativeBound, Stopwatch.GetTimestamp());
        if (due is not null) foreach (var lua in due) await ExecLuaAsync(lua);
    }

    /// <summary>
    /// Every relay frame, in arrival order: the single receive loop's handlers,
    /// unchanged except that the native feed has already happened on the reader.
    /// </summary>
    private async Task ProcessFramesAsync(ChannelReader<InFrame> frames, CancellationToken ct)
    {
        _npcLua.Clear();   // nothing pending from a previous connection
        try
        {
            await foreach (var frameRaw in frames.ReadAllAsync(ct))
            {
                if (Wo202Resolve(frameRaw) is not { } frame) continue;   // WO-202 III.1: a coalesced slot is its body's newest state
                Wo206NoteProcessorOn(frame.Type);   // WO-206: a frame (or a flush) that holds the processor is named (the bench's stall watch)
                if (frame.Type == FlushTickType) { Wo136ReplayIfReleased(); await FlushDueNpcLuaPushesAsync(); continue; }
                var w207 = Wo207Begin(frame);   // WO-207 B.1: the kind, its wait in the queue and its handler's time
                try
                {
                    Wo147NoteProcessing(frame.Arrival);   // the backlog fix: how far behind the reader this processor is
                    Wo136ReplayIfReleased();          // WO-136: the moment the hold ends, what it kept goes first
                    if (Wo136Defer(frame)) continue;   // WO-136: the host's NPCs and avatars wait for the world to load
                    if (Wo140DropSeparate(frame.Type)) continue;   // WO-140: nothing of the host's world reaches a joiner in its own
                    if (Wo206DropStale(frame)) continue;   // WO-206 E: a world write from an older world epoch (a load since it was sent)
                    if (Wo207DropStale(frame)) continue;   // WO-207 B.2: a combat moment already older than its use, dropped before any handler
                    int type       = frame.Type;
                    var payload    = frame.Payload;
                    int payloadLen = payload.Length;

                    if (type == Protocol.Pong && payloadLen == 8)
                    {
                        long ts = BinaryPrimitives.ReadInt64LittleEndian(payload);
                        if (_pingsSent.TryRemove(ts, out long sentAt))
                        {
                            int ms = (int)((System.Diagnostics.Stopwatch.GetTimestamp() - sentAt)
                                           * 1000L / System.Diagnostics.Stopwatch.Frequency);
                            Console.WriteLine($"[ping] {ms} ms");
                            _stats.OnPong(ms);
                            try { await ExecLuaAsync($"KCD2MP_ShowPing({ms})"); } catch { }
                        }
                    }
                    else if (type == Protocol.ClockSyncDown && payloadLen == Protocol.ClockSyncDownPayloadLen)
                    {
                        // WO-98 Phase 1: [t0 client send][t1 relay recv][t2 relay send]; t3 = now.
                        long t3 = DateTime.UtcNow.Ticks;
                        long t0 = BinaryPrimitives.ReadInt64LittleEndian(payload);
                        long t1 = BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(8));
                        long t2 = BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(16));
                        OnClockSample(t0, t1, t2, t3);
                    }
                    else if (type == Protocol.Ghost && Protocol.IsGhostPayloadLen(payloadLen))
                    {
                        // Ghost: [ghostId:1][x:4f][y:4f][z:4f][rotZ:4f][flags:1]
                        // WO-100.5 Phase 2 appends [pace:1][dir:1][stance:1][animSpeedCenti:2].
                        // WO-101: decoded by PositionCodec, shared with the relay
                        // round-trip gate; the length was already gated above.
                        PositionCodec.TryDecodeGhost(payload.AsSpan(0, payloadLen), out var gs);
                        byte ghostId   = gs.GhostId;
                        float x        = gs.X;
                        float y        = gs.Y;
                        float z        = gs.Z;
                        float rotZ     = gs.RotZ;
                        bool  isRiding = gs.IsRiding;
                        bool  isStale  = gs.IsStale;   // WO-99 Phase 1
                        if (Wo144DropFromRemoved(ghostId)) continue;   // WO-144: a removed ghost stays removed
                        Wo127NoteGhost(ghostId, x, y, z, isRiding, isStale);   // WO-127: the joiner's avatar for the leash recorder

                        // WO-118 Phase 2b: the native writer already has this sample --
                        // fed at the socket read (FeedNativeAtRead, WO-118 follow-up).

                        // Both conditions, not just the flag: a sender that sets
                        // the bit but sends a short packet is a bug we must not
                        // read past the end of. The codec applies that rule.
                        BodyState? body = gs.Body;
                        // WO-121: the v8 state block is change-gated, so most packets
                        // carry none; the legacy Lua gait path (KCD2MP_UpdateGhost
                        // clears its body state on a call without one) gets the
                        // newest block's derivation, held while the sender's 1 s
                        // heartbeat keeps it fresh.
                        if (gs.State2 is BodyState2 st2n) { _peerState2At[ghostId] = DateTime.UtcNow; _peerLastState2[ghostId] = st2n; Wo136OnPeerState2(ghostId, st2n); Wo154OnPeerState2(ghostId, st2n); }
                        else if (_peerLastState2.TryGetValue(ghostId, out var st2h) && _peerState2At.TryGetValue(ghostId, out var st2t)
                                 && (DateTime.UtcNow - st2t).TotalSeconds < 3.0)
                            body = st2h.ToLegacy(gs.IsRiding);
                        if (body is BodyState bs) _stats.OnBodyState(ghostId, bs);
                        else if (gs.BodyStateShort) _stats.BodyStateShortPackets++;
                        // WO-59: a ghost id we have never seen this connection is
                        // a newly-arrived peer -- re-announce our clock so THEY
                        // converge too (our connect-time sync went out before
                        // they were ready to hear it). Consumed by the next
                        // world-time poll (<=10 s), which is also a natural
                        // debounce against their position stream.
                        if (!_peerLastSeenUtc.ContainsKey(ghostId))
                        {
                            _timeSyncPending = true;
                            // WO-90: and tell the new arrival where we are in the
                            // story. Checkpoints are rare enough that waiting for
                            // our next one could mean they never hear it.
                            if (_localObjective is string mine && !Wo133WithholdMarker())   // WO-133
                                _ = _sendStoryBeat?.Invoke(Protocol.StoryBeatKindObjective, mine);
                        }
                        _peerLastSeenUtc[ghostId] = DateTime.UtcNow;   // WO-40 Phase 4: live-peer gate for reload convergence
                        RefreshDiscordPeerCount();
                        if (_stats.OnGhostPacket(ghostId, x, y, z, isStale, out string? rawPkt) is string pktAgg) Console.WriteLine(pktAgg);   // WO-98 Phase 6
                        if (rawPkt is not null) Console.WriteLine(rawPkt);
                        // WO-94: a peer position that jumps further than any horse
                        // between two samples, inside a catch-up window, is the
                        // "untracked teleport" hazard (WO-92 s6.4 hazard 1).
                        if (_ghostLastPos.TryGetValue(ghostId, out var lastP))
                        {
                            float ddx = x - lastP.X, ddy = y - lastP.Y, ddz = z - lastP.Z;
                            double jump = Math.Sqrt(ddx * ddx + ddy * ddy + ddz * ddz);
                            double dtS = Math.Max(0.05, (DateTime.UtcNow - lastP.AtUtc).TotalSeconds);
                            if (jump > 50 && jump / dtS > 60)
                            {
                                string tag = CatchupTag();
                                if (tag.Length > 0)
                                    Console.WriteLine($"[quest] ghost {ghostId} teleported {jump:F0} m in {dtS:F1}s{tag}");
                            }
                        }
                        _ghostLastPos[ghostId] = (x, y, z, DateTime.UtcNow);
                        _ghostLastYaw[ghostId] = rotZ;
                        _voice?.UpdateGhostPos(ghostId, x, y, z);
                        // The backlog fix: behind, a sample a newer one supersedes (no state block of its own) is not pushed.
                        // WO-213 D.4: the DLL drives the figure from every sample (30-45 a second while it moves); the game's Lua update at the
                        // old pace -- one Lua call a sample crowded the joiner's console (a joined talk's join request waited 67 s)
                        if (!Wo147GhostSkip(ghostId, frame.Arrival, gs.State2 is not null) && Wo213GhostLuaDue(ghostId, isRiding, gs.State2 is not null))
                            await UpdateGhostAsync(ghostId.ToString(), x, y, z, rotZ, isRiding, body);
                    }
                    else if (type == Protocol.ActionDown)
                    {
                        // WO-100.5 Phase 3. The inbox does the ordering, the
                        // generation check and the counting; dispatch is separate
                        // so the wire half stands on its own.
                        var action = _actionIn.Accept(payload.AsSpan(0, payloadLen), out var reject);
                        if (action is InboundAction a)
                        {
                            Wo207Trace.Kind.Value = Wo207Trace.ActionKindBase + (int)a.Kind;   // WO-207 B.1: charged to its action kind
                            string detail = a.Kind == ActionKind.Attack && a.Payload.Length >= AttackPayload.Len
                                ? AttackPayload.FromBytes(a.Payload).ToString()
                                : $"payload_len={a.Payload.Length}";
                            if (a.Kind == ActionKind.NpcRequest)
                            {
                                OnNpcRequestIn(a);
                            }
                            else if (await DispatchWo121ActionAsync(a, ct))
                            {
                                // WO-121: attack / jump / block / dodge rows, NPC rows, the host lever.
                            }
                            else if (a.Kind == ActionKind.NpcResync && Wo191OnResyncIn(a))
                            {
                                // WO-191 3b: a joiner with no body for its attacker asked for that one NPC (pinned, no burst)
                            }
                            else if (a.Kind == ActionKind.NpcResync)
                            {
                                // WO-102 Phase 6: a non-owner asks for a burst.
                                byte rr = a.Payload.Length >= 1 ? a.Payload[0] : (byte)0;
                                _resyncInRequests++;
                                if (!_hostAuthority || !_isDamageAuthority)
                                {
                                    _resyncInRefused++;
                                    Console.WriteLine($"MP-NPCRESYNC dir=in from={a.SourceGhostId} reason={NpcResyncReason.Name(rr)} result=refused cause={(!_hostAuthority ? "host-authority-off" : "not-owner")}");
                                }
                                else await BurstNpcResyncAsync(rr, $"ghost-{a.SourceGhostId}", ct);
                            }
                            else
                            // No receiver acts on this yet: Phase 1's block write
                            // was refused by the engine (docs/WO-100.5-findings.md
                            // S2.3), so an accepted action is logged and dropped.
                            // Named as a drop rather than left looking applied.
                            Console.WriteLine(FormattableString.Invariant(
                                $"MP-ACTION section=inbound ghost={a.SourceGhostId} kind={a.Kind} phase={a.Phase} seq={a.Seq} gen={a.Gen} {detail} dispatch=dropped-no-receiver"));
                        }
                        else
                        {
                            Console.WriteLine(FormattableString.Invariant(
                                $"MP-ACTION section=inbound reject={reject}"));
                            Wo191OnActionReject(reject);   // WO-191 1c: per kind, once a minute
                        }
                    }
                    else if (Protocol.IsJoinDown(type, payloadLen))
                    {
                        // WO-123: the join channel (request, offer, chunks, acks, done, abort, ready, status).
                        await Wo123OnFrameAsync(type, payload, ct);
                    }
                    else if (type == Protocol.WorldSavedDown && payloadLen == Protocol.WorldSavedDownPayloadLen)
                    {
                        // WO-122 Phase 3: the host wrote a world save. Logged here; the
                        // Henry-snapshot WO pairs the joiner's snapshot with it.
                        await OnWorldSavedInAsync(payload.AsSpan(0, payloadLen).ToArray());
                    }
                    else if (type == Protocol.PlayerHitV8Down)
                    {
                        // WO-121: friendly fire -- a partner's hit on our Henry.
                        await OnPlayerHitV8InAsync(payload.AsSpan(0, payloadLen).ToArray(), ct);
                    }
                    else if (type == Protocol.Name && payloadLen >= 2)
                    {
                        // Name packet: [ghostId:1][name:UTF-8...]
                        byte ghostId = payload[0];
                        string gname = Encoding.UTF8.GetString(payload, 1, payloadLen - 1);
                        _ghostNames[ghostId] = gname;
                        Wo144OnPeerConnected(ghostId, gname);   // WO-144: the relay's connection set, the only source of partners
                        Wo211OnPeerBack(ghostId);               // WO-211 A.1.5: a held figure of this ghost carries on
                        Wo206OnPeerConnected(ghostId);          // WO-206 E: it hears the host's epochs at once
                        await SetGhostNameAsync(ghostId.ToString(), gname);
                    }
                    else if (type == Protocol.ReleaseVersion && payloadLen >= 2)
                    {
                        // ReleaseVersion (0x1E, WO-19): [ghostId:1][releaseVersion:UTF-8...]
                        byte ghostId = payload[0];
                        string releaseVersion = Encoding.UTF8.GetString(payload, 1, payloadLen - 1);
                        _ghostReleaseVersions[ghostId] = releaseVersion;
                        Console.WriteLine($"[version] ghost {ghostId} is on release {releaseVersion}");
                    }
                    else if (type == Protocol.Disconnect && payloadLen == 1)
                    {
                        // Disconnect packet: [ghostId:1]
                        byte ghostId = payload[0];
                        Console.WriteLine($"[disconnect] ghost {ghostId} removed");
                        // WO-211 A.1.5: was it a partner in this world (its leash state fresh and "in world")? Read before anything forgets it.
                        bool w211InWorld = _leashJoinerState.TryGetValue(ghostId, out var w211Ls) && (w211Ls.S.Flags & Protocol.LeashFlagInWorld) != 0
                                           && (DateTime.UtcNow - w211Ls.AtUtc).TotalSeconds < LeashFreshS * 3;
                        Wo144OnPeerDisconnected(ghostId);   // WO-144: out of every partner loop at once
                        Wo148OnPeerGone(ghostId);           // WO-148: its avatar sets down what it carried
                        Wo226DuelOnPeerGone(ghostId);       // WO-226 Phase 3: a duel with it is off, nobody lost
                        Wo154ForgetPeer(ghostId);           // WO-154 2: a rejoin starts from up
                        _w206.ForgetPeer(ghostId); _w206.ForgetJoiner(ghostId);   // WO-206 E: its acknowledged epoch and the host's view of it go
                        _peerLastSeenUtc.TryRemove(ghostId, out _);
                        _peerCutscene.TryRemove(ghostId, out _);   // WO-98 Phase 5
                        RefreshDiscordPeerCount();
                        _voice?.RemovePlayer(ghostId);
                        _ghostAppearance.TryRemove(ghostId, out _);
                        _ghostKnownItemClasses.TryRemove(ghostId, out _);
                        _ghostNeverEquips.TryRemove(ghostId, out _);
                        _ghostUnwearable.TryRemove(ghostId, out _); _ghostWantedAppearance.TryRemove(ghostId, out _);
                        _ghostLastAppearance.TryRemove(ghostId, out _);   // WO-88
                        // WO-17: a respawned ghost gets a fresh Soul.Guid, and a
                        // gone ghost has nothing left to detach.
                        _ghostSoulGuidCache.TryRemove(ghostId, out _);
                        Wo144ForgetLiveSoul(ghostId);   // WO-144 2.1
                        _ghostHostileUntilUtc.TryRemove(ghostId, out _);
                        // WO-94: a gone peer's prompt is moot and its catch-up
                        // window on our side is closed.
                        _peerObjective.TryRemove(ghostId, out _);
                        _storyDivergenceTold.TryRemove(ghostId, out _);
                        _lastSharedObjective.TryRemove(ghostId, out _);      // WO-96
                        _peerFingerprint.TryRemove(ghostId, out _);          // WO-96
                        _peerGapTold.TryRemove(ghostId, out _);
                        _peerRegistryMismatchTold.TryRemove(ghostId, out _);
                        _ghostLastPos.TryRemove(ghostId, out _);
                        // WO-100 Phase 4 item 1: the body is gone, so every event
                        // still queued for it is invalid. Forgetting the entity id
                        // alone is not enough -- a reconnecting peer reuses the
                        // ghost id, and a queued swing would then wait for the NEW
                        // body's id and play on it.
                        // WO-174: the host takes the figure out of every skirmish BEFORE its body goes (the engine's own RemoveSoul: no
                        // vanished party stays in a fight, a scripted brawl's included); the entity id is still known here
                        if (_isDamageAuthority) { try { await Wo174LeaveBeforeRemoveAsync(ghostId); } catch (Exception ex) { Console.WriteLine($"MP-W174 leave-fight failed: {ex.Message}"); } }
                        _ghostEntityIds.TryRemove(ghostId.ToString(), out _);
                        BumpGhostGeneration(ghostId.ToString(), "peer disconnected");
                        if (_peerApproach.TryRemove(ghostId, out _))
                            try { await ExecLuaAsync($"if KCD2MP_QuestPromptMoot then KCD2MP_QuestPromptMoot(\"peer left\", \"{ghostId}\") end"); } catch { }
                        if (_peerCatchup.TryRemove(ghostId, out _))
                            try { await ExecLuaAsync($"if KCD2MP_QuestCatchupRemote then KCD2MP_QuestCatchupRemote(\"{ghostId}\", \"\", \"\", 0) end"); } catch { }
                        // A peer who disconnects mid-pause must not leave us
                        // slowed forever with no PauseDown(exit) ever coming.
                        await ApplyPeerPauseAsync(ghostId, paused: false, ct);
                        // WO-113: a gone peer's mirror gravestones go with them;
                        // the owner re-announces on its next connect.
                        try { await _combat.MirrorGraveAsync(2, ghostId, 0, 0, 0, 0, ct); } catch { }
                        // WO-211 A.1.5: a partner in this world keeps its figure, marked reconnecting, for the hold's window (Wo211HostFigureTick)
                        if (!Wo211HoldFigure(ghostId, w211InWorld)) { try { await ExecLuaAsync($"KCD2MP_RemoveGhost(\"{ghostId}\")"); } catch { } }
                        await Wo123OnPeerGoneAsync(ghostId);   // WO-123: a joiner gone mid-join resumes the host
                        await Wo124OnPeerGoneAsync(ghostId);   // WO-124: the host gone -> the joiner leaves its world
                        Wo144AfterPeerGone(ghostId);           // WO-144: its name and per-partner rows go last (the handlers above read them)
                    }
                    else if (type == Protocol.VoiceDown && payloadLen == 1 + Protocol.VoiceFrameLen)
                    {
                        // Voice packet: [sourceId:1][pcm: 640 bytes]
                        byte sourceId = payload[0];
                        var pcm = new byte[Protocol.VoiceFrameLen];
                        Buffer.BlockCopy(payload, 1, pcm, 0, Protocol.VoiceFrameLen);
                        _voice?.OnVoiceReceived(sourceId, pcm);
                    }
                    else if (type == Protocol.DamageDown && payloadLen == Protocol.DamageDownPayloadLen)
                    {
                        // Damage: [sourceGhostId:1][guid:16][stamina:4f][health:4f][flags:1]
                        // Applied through the DLL, not Lua: Lua writes are inert.
                        byte  sourceId = payload[0];
                        var   soul     = new Guid(payload.AsSpan(1, 16));
                        float stamina  = ReadFloat(payload, 17);
                        float health   = ReadFloat(payload, 21);
                        bool  suppress = (payload[25] & Protocol.DamageFlagSuppressHitReaction) != 0;

                        bool applied = config.GuidDamageFallbackEnabled
                                    && await _combat.ApplyDamageAsync(soul, stamina, health, suppress, ct, nonLethal: Wo131JoinerActive);   // WO-147
                        // WO-100.5 Phase 4: the receiving half of the same
                        // visibility. A guid that does not resolve here is the
                        // per-save-identity hazard WO-39/WO-40 measured, and it now
                        // says so on the MP-DMG channel instead of only in prose.
                        Console.WriteLine(FormattableString.Invariant(
                            $"MP-DMG dir=in route=guid-fallback ghost={sourceId} soul={soul} hp={health:F1} st={stamina:F1} result={(!config.GuidDamageFallbackEnabled ? "disabled" : applied ? "applied" : "unresolved")}"));
                        if (!applied)
                            Console.WriteLine($"[combat] damage from ghost {sourceId} not applied " +
                                              $"(soul {soul} not loaded here, the fallback is off, or the DLL is absent)");
                        else
                            // WO-17: the ghost representing sourceId just landed a
                            // real hit in this world -- the "Henry is attacking an
                            // innocent NPC" moment. No-op when aggro is disabled.
                            _ = TriggerReactiveAggroAsync(sourceId, ct);
                    }
                    else if (type == Protocol.NpcDamageDown
                             && payloadLen >= 1 + 1 + 1 + Protocol.NpcDamageFixedTail
                             && payloadLen <= 1 + 1 + Protocol.MaxNpcNameLen + Protocol.NpcDamageFixedTail)
                    {
                        // Name-addressed NPC damage (WO-40 Phase 5):
                        // [sourceGhostId:1][nameLen:1][name][stamina:4f][health:4f][flags:1].
                        // The name resolves to THIS install's per-save guid via the
                        // reflection REST (cached), then applies through the same
                        // DLL pipe as 0x22 -- so the DLL's credit-out still stops
                        // echoes.
                        byte ndSource = payload[0];
                        int ndNameLen = payload[1];
                        if (payloadLen == 2 + ndNameLen + Protocol.NpcDamageFixedTail)
                        {
                            string ndName = Encoding.UTF8.GetString(payload, 2, ndNameLen);
                            if (NpcNamePattern.IsMatch(ndName))
                            {
                                int no = 2 + ndNameLen;
                                float ndStamina = ReadFloat(payload, no);
                                float ndHealth  = ReadFloat(payload, no + 4);
                                bool  ndSupp    = (payload[no + 8] & Protocol.DamageFlagSuppressHitReaction) != 0;
                                bool  ndFatal   = (payload[no + 8] & Protocol.NpcDamageFlagFatal) != 0;   // WO-86
                                NoteRequestResolvedIn(ndSource, ndName);   // WO-102 Phase 5
                                Guid? localGuid = await ResolveLocalSoulGuidAsync(ndName, ct);
                                // WO-99 Phase 0: a name that resolves to OUR player
                                // soul is the peer's player, not a shared NPC --
                                // refuse it before anything touches the local body.
                                await RefreshPlayerIdentityAsync(force: false, ct);
                                var ndVerdict = _dmgGuard.CheckInbound(ndName, localGuid);
                                if (ndVerdict != NpcDamageGuard.Inbound.Apply)
                                {
                                    _stats.DmgIn++; _stats.DmgInRefused++;
                                    Console.WriteLine(FormattableString.Invariant(
                                        $"MP-DMG dir=in ghost={ndSource} npc={ndName} hp={ndHealth:F1} st={ndStamina:F1} fatal={(ndFatal ? 1 : 0)} result=refused reason={NpcDamageGuard.Reason(ndVerdict)} authority={(_isDamageAuthority ? 1 : 0)}"));
                                    continue;
                                }
                                // WO-200 II.1: on the joiner a copy's health and stamina are the host's values, never a blow applied here
                                if (localGuid is not null && Wo200SkipLocalHit(ndName, ndHealth, ndStamina, ndFatal)) { _stats.DmgIn++; continue; }
                                // WO-86: a FATAL packet may carry no delta at all
                                // (the Lua observer saw the death, not the blow);
                                // there is nothing to apply then, only the death.
                                // WO-210 E.2: a joiner's blow not judged on his screen carries no numbers -- it is still a blow for the engine here
                                bool ndJudge = (payload[no + 8] & Protocol.NpcDamageFlagJudgeThere) != 0;
                                bool ndHasDelta = ndHealth > 0f || ndStamina > 0f || ndJudge;
                                // WO-121 Phase 5: an attributed hit on the NPC's
                                // authority carries the peer's avatar as the attacker.
                                bool? ndAttrib = ndHasDelta && localGuid is Guid alg
                                    ? await TryApplyAttributedAsync(ndSource, ndName, alg, ndStamina, ndHealth, payload[no + 8], ct)
                                    : null;
                                // WO-147: on a joiner a non-fatal host hit never kills its copy (the host decides deaths).
                                // WO-210 C.4/E.2: such a blow goes through the engine (the attributed path) or nowhere -- never a raw value apply
                                if (ndJudge && ndAttrib is null)
                                    Console.WriteLine($"MP-DMG dir=in ghost={ndSource} npc={ndName} judge_there=1 result=not-applied reason=no-engine-path (attribution off, not the authority, or no figure)");
                                bool ndApplied = ndAttrib ?? (!ndJudge && ndHasDelta && localGuid is Guid lg
                                    && await _combat.ApplyDamageAsync(lg, ndStamina, ndHealth, ndSupp, ct, nonLethal: Wo131JoinerActive && !ndFatal));
                                if (ndApplied || (ndFatal && localGuid is not null))
                                    _dmgGuard.NoteInboundApplied(ndName, ndApplied ? ndHealth : 0f, ndApplied ? ndStamina : 0f, ndFatal, DateTime.UtcNow);
                                // WO-86 Phase 1: every inbound NPC damage event, with
                                // what this client did about it.
                                Console.WriteLine($"[npcdmg] in: ghost {ndSource} hit '{ndName}' hp -{ndHealth:F1} st -{ndStamina:F1}"
                                                + (ndFatal ? " FATAL" : "")
                                                + (localGuid is null ? " -> no local soul answers to that name"
                                                   : !ndHasDelta ? " -> no delta to apply"
                                                   : ndApplied ? " -> applied" : " -> pipe apply FAILED")
                                                + (ndFatal ? CatchupTag() : string.Empty));
                                _stats.DmgIn++; if (ndApplied) _stats.DmgInApplied++; else _stats.DmgInFailed++;
                                Console.WriteLine(FormattableString.Invariant(
                                    $"MP-DMG dir=in ghost={ndSource} npc={ndName} hp={ndHealth:F1} st={ndStamina:F1} fatal={(ndFatal ? 1 : 0)} result={(localGuid is null ? "nosoul" : !ndHasDelta ? "nodelta" : ndApplied ? "applied" : "failed")} authority={(_isDamageAuthority ? 1 : 0)}"));
                                if (ndApplied)
                                    _ = TriggerReactiveAggroAsync(ndSource, ct);
                                if (ndApplied && !ndFatal && localGuid is not null)
                                    _ = Pr11AggroToPartnerAsync(ndSource, ndName);   // PR11 33c: his blow landed -- the NPC fights him now
                                if (ndFatal && _isDamageAuthority && Wo176IsArranged(ndName))
                                    Wo176NoteFatalKept(ndName, ndSource);   // WO-176 A1: a quest's arranged fight decides its own deaths
                                else if (ndFatal)
                                    await ApplyRemoteNpcDeathAsync(ndName, localGuid, ndSource, "0x31 FATAL", ct);
                            }
                        }
                    }
                    else if (type == Protocol.DeathDown && payloadLen == Protocol.DeathDownPayloadLen)
                    {
                        // Death is its own packet rather than inferred from health
                        // reaching zero, and the DLL treats it as idempotent.
                        byte sourceId = payload[0];
                        var  soul     = new Guid(payload.AsSpan(1, 16));
                        // WO-100.5 Phase 4: 0x14 carries the same per-save guid as
                        // 0x12 and is gated by the same toggle, for the same
                        // reason. Reported on the MP-DMG channel so "the death
                        // never arrived" and "the death arrived and the guid did
                        // not resolve" stop looking identical in a field log.
                        bool applied  = config.GuidDamageFallbackEnabled
                                     && await _combat.ApplyDeathAsync(soul, ct);
                        Console.WriteLine(FormattableString.Invariant(
                            $"MP-DMG dir=in route=guid-fallback-death ghost={sourceId} soul={soul} result={(!config.GuidDamageFallbackEnabled ? "disabled" : applied ? "applied" : "unresolved")}"));
                        if (!applied)
                            Console.WriteLine($"[combat] death from ghost {sourceId} not applied " +
                                              $"(soul {soul} not loaded here, the fallback is off, or the DLL is absent)");
                    }
                    else if (type == Protocol.PauseDown && payloadLen == Protocol.PauseDownPayloadLen)
                    {
                        // PauseDown: [sourceGhostId:1][state:1]
                        // WO-138: the state byte is 0 (running) or the sender's reasons.
                        byte sourceId = payload[0];
                        bool paused = payload[1] != Protocol.PauseStateExited;
                        Wo138OnPeerPause(sourceId, payload[1]);
                        await ApplyPeerPauseAsync(sourceId, paused, ct, Wo229BadgeMenu(payload[1]));   // WO-229 Phase 4: the badge only for a menu
                    }
                    else if (type == Protocol.PlayerStateDown && payloadLen == Protocol.PlayerStateDownPayloadLen)
                    {
                        // WO-28 Flow A: [ghostId:1][health:4f][stamina:4f][flags:1]
                        // Rendered, not reconciled -- a player's health is
                        // authoritative on their own machine, so this is simply
                        // what that ghost's health IS.
                        byte  sourceId = payload[0];
                        float health   = ReadFloat(payload, 1);
                        float stamina  = ReadFloat(payload, 5);
                        byte  vflags   = payload[9];
                        await ApplyGhostVitalsAsync(sourceId, health, stamina, vflags, ct);
                    }
                    else if (type == Protocol.PlayerHitDown && payloadLen == Protocol.PlayerHitDownPayloadLen)
                    {
                        // WO-28 Flow B: [health:4f][stamina:4f][flags:1] -- loss
                        // amounts. No ghost id: the relay routed this to us
                        // precisely because it is about us.
                        float healthLoss  = ReadFloat(payload, 0);
                        float staminaLoss = ReadFloat(payload, 4);
                        await Wo161OnLegacyHitInAsync(healthLoss, staminaLoss, ct);   // WO-161: counted and logged; applied as before
                    }
                    else if (type == Protocol.PlayerRespawnedDown && payloadLen == Protocol.PlayerRespawnedDownPayloadLen)
                    {
                        // WO-113: [ghostId:1][x:4f][y:4f][z:4f][reason:1]. The
                        // ghost's own position stream follows and its interpolator
                        // snaps any jump over 5 m; this names the event.
                        byte sourceId = payload[0];
                        float rx = ReadFloat(payload, 1), ry = ReadFloat(payload, 5), rz = ReadFloat(payload, 9);
                        string who = _ghostNames.TryGetValue(sourceId, out var rn) ? rn : $"player {sourceId}";
                        Console.WriteLine(FormattableString.Invariant(
                            $"[respawn] {who} respawned at ({rx:F1}, {ry:F1}, {rz:F1}) reason={Protocol.RespawnReasonName(payload[13])}"));
                        _ = Wo132OnPeerUpAsync(sourceId, "respawned");   // WO-132 (was WO-131 1g's StopFight)
                        _ = Wo166OnPeerRespawnedAsync(sourceId, payload[13]);   // WO-166 R1: the respawn amnesty (host)
                    }
                    else if (type == Protocol.GraveAddDown && payloadLen == Protocol.GraveAddDownPayloadLen)
                    {
                        // WO-113: [ghostId:1][graveId:8][x:4f][y:4f][z:4f] -> a mirror
                        // gravestone + marker in our world (never lootable, never saved).
                        byte sourceId = payload[0];
                        ulong gid = BinaryPrimitives.ReadUInt64LittleEndian(payload.AsSpan(1));
                        float gx = ReadFloat(payload, 9), gy = ReadFloat(payload, 13), gz = ReadFloat(payload, 17);
                        bool ok = await _combat.MirrorGraveAsync(1, sourceId, gid, gx, gy, gz, ct);
                        Console.WriteLine(FormattableString.Invariant(
                            $"[grave] peer {sourceId} grave 0x{gid:X16} at ({gx:F1}, {gy:F1}, {gz:F1}) -> mirror {(ok ? "shown" : "not shown (DLL refused/absent)")}"));
                    }
                    else if (type == Protocol.GraveRemoveDown && payloadLen == Protocol.GraveRemoveDownPayloadLen)
                    {
                        byte sourceId = payload[0];
                        ulong gid = BinaryPrimitives.ReadUInt64LittleEndian(payload.AsSpan(1));
                        bool ok = await _combat.MirrorGraveAsync(0, sourceId, gid, 0, 0, 0, ct);
                        Console.WriteLine($"[grave] peer {sourceId} grave 0x{gid:X16} removed -> mirror {(ok ? "removed" : "not present")}");
                    }
                    else if (type == Protocol.PlayerDeathDown && payloadLen == Protocol.PlayerDeathDownPayloadLen)
                    {
                        // WO-28 Flow C: [ghostId:1]. Idempotent -- the mod's own
                        // setter only logs on an actual transition.
                        byte sourceId = payload[0];
                        string who = _ghostNames.TryGetValue(sourceId, out var dn) ? dn : $"player {sourceId}";
                        Console.WriteLine($"[death] {who} died and is reloading their own save");
                        _ = Wo132OnPeerDownAsync(sourceId, "died", hide: !_w154AvatarFalls);   // WO-132 (was WO-131 1g's StopFight); WO-155: his figure lies instead of vanishing
                        Wo166NotePeerDeath(sourceId);   // WO-166 R1: where he died
                        Wo155CollapseFigure(sourceId, "his death packet");
                        try
                        {
                            await ExecLuaAsync($"KCD2MP_SetGhostDead(\"{sourceId}\", true)");
                            await ExecLuaAsync($"if KCD2MP_ShowInteractionMsg then KCD2MP_ShowInteractionMsg(\"{EscapeLua(who)} died\") end");
                        }
                        catch { }
                    }
                    else if (type == Protocol.CombatRole && payloadLen == Protocol.CombatRolePayloadLen)
                    {
                        // WO-110 R4: every authority decision the relay sends, on
                        // this machine's console AND in kcd.log (the runbook reads
                        // kcd.log), whether or not it changes anything.
                        bool amAuthority = payload[0] != 0;
                        Console.WriteLine(FormattableString.Invariant(
                            $"MP-AUTHORITY-OWNER self_id={_myGhostId} authority={(amAuthority ? "self" : "peer")} reason=relay-combatrole"));
                        try { await ExecLuaAsync(FormattableString.Invariant($"if KCD2MP_AuthorityOwnerLog then KCD2MP_AuthorityOwnerLog({_myGhostId},{(amAuthority ? "true" : "false")}) end")); } catch { }
                        await ApplyCombatRoleAsync(amAuthority, ct);
                    }
                    else if (type == Protocol.TimeSkipDown && payloadLen == Protocol.TimeSkipDownPayloadLen)
                    {
                        // Time-skip sync (WO-38): [sourceGhostId:1][phase:1][kind:1][worldTime:4].
                        // A start carries no time and needs nothing done here --
                        // the join rule is enforced relay-side. Both done phases
                        // apply the clock; only the announced one shows a toast.
                        byte  tsSource = payload[0];
                        byte  tsPhase  = payload[1];
                        byte  tsKind   = payload[2];
                        uint  tsTime   = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(3));
                        Wo140NoteHostClock(tsSource, tsPhase, tsTime);   // WO-140: the host's clock, for the joiner's pin
                        if (Wo133DropTimeSkip(tsSource, tsPhase, tsKind, tsTime))
                        {
                            // WO-133 (H2): the host of a shared world ignores a joiner's skip --
                            // not applied, and not remembered for reload convergence either.
                        }
                        else if (tsPhase == Protocol.TimeSkipPhaseStart)
                        {
                            string tsWho = _ghostNames.TryGetValue(tsSource, out var tsName) ? tsName : $"player {tsSource}";
                            Console.WriteLine($"[timeskip] {tsWho} began a skip (kind={tsKind})");
                        }
                        else if (tsPhase is Protocol.TimeSkipPhaseDone or Protocol.TimeSkipPhaseDoneQuiet)
                        {
                            // WO-40 Phase 4: remember the newest peer-reported
                            // clock (latest report wins, whatever its direction --
                            // it is only consulted if WE reload) for reload
                            // convergence.
                            _peerWorldTime = tsTime;
                            _peerWorldTimeUtc = DateTime.UtcNow;
                            await ApplyTimeSkipAsync(tsSource, tsKind, tsTime,
                                quiet: tsPhase == Protocol.TimeSkipPhaseDoneQuiet, ct);
                        }
                    }
                    else if (type == Protocol.NpcStateDown
                             && payloadLen >= 1 + 1 + 1 + Protocol.NpcStateFixedTail
                             && payloadLen <= 1 + 1 + Protocol.MaxNpcNameLen + Protocol.NpcStateFixedTail)
                    {
                        // NPC sync (WO-32): [sourceGhostId:1][nameLen:1][name][x][y][z][rotZ][health][flags]
                        // The name is validated before interpolation -- it crosses
                        // into a Lua string literal and relay data must not be able
                        // to inject code. A name for an entity not loaded in this
                        // world is handled (ignored) on the Lua side.
                        int nameLen = payload[1];
                        if (payloadLen != 2 + nameLen + Protocol.NpcStateFixedTail) CountDrop(type, "namelen-mismatch");   // WO-110 R9
                        if (payloadLen == 2 + nameLen + Protocol.NpcStateFixedTail)
                        {
                            string npcName = Encoding.UTF8.GetString(payload, 2, nameLen);
                            if (!NpcNamePattern.IsMatch(npcName)) CountDrop(type, "name-rejected");   // WO-110 R9
                            if (NpcNamePattern.IsMatch(npcName) && !Wo136DropRidden(npcName) && !Wo139DropStopped(npcName) && !Wo148DropCarried(npcName))   // WO-136 Phase 3: the rider owns the horse; WO-139: a guard stopping this player; WO-148: the carrier owns the body
                            {
                                Wo127NoteRecv(npcName);   // WO-127: age of the host's last update, for the leash recorder
                                int o = 2 + nameLen;
                                float nx    = ReadFloat(payload, o);
                                float ny    = ReadFloat(payload, o + 4);
                                float nz    = ReadFloat(payload, o + 8);
                                float nrot  = ReadFloat(payload, o + 12);
                                float nhp   = ReadFloat(payload, o + 16);
                                byte nflags = payload[o + Protocol.NpcStateFlagsOffset];
                                if (!_isDamageAuthority) Wo136NoteNpcFlags(npcName, nflags);   // WO-136 Phase 4: a knockout or a death ends the engagement first
                                ushort nseq = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(o + Protocol.NpcStateSeqOffset));      // WO-110 R6
                                uint nSenderMs = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(o + Protocol.NpcStateSenderMsOffset));
                                // The backlog fix (mp_npc_catchup): behind, a sample a newer one of this NPC with the same
                                // flags supersedes says nothing the newer will not -- skipped whole (never a death, a
                                // knockout, a weapon drawn, a swing cue or a resync row: those differ or are events).
                                if (Wo147NpcSkip(npcName, nseq, payload[o + Protocol.NpcStateFlagsOffset], frame.Arrival)) continue;
                                Wo147NpcProcessed(npcName, frame.Arrival);

                                // WO-49: a sheathed→drawn transition in the stream
                                // is the moment the local copy's hands change --
                                // re-read its equipped set for swing resolution.
                                bool npcDrawn = (nflags & 0x04) != 0;
                                bool wasDrawn = _npcLastDrawn.TryGetValue(npcName, out bool d0) && d0;
                                _npcLastDrawn[npcName] = npcDrawn;
                                if (npcDrawn && !wasDrawn && _npcEntityIds.ContainsKey(npcName))
                                    RefreshNpcEquipped(npcName);

                                // WO-49: the swing cue (bit 3) rides the same
                                // native path ghost swings use (WO-46) when this
                                // world's copy is known by entity id: strip the
                                // bit so the Lua does not also play its WO-40
                                // guard-flick cue; native failure re-arms that
                                // cue explicitly, late but visible. Dead/KO bits
                                // veto, matching the Lua cue's own guard.
                                bool npcKnown = _npcEntityIds.TryGetValue(npcName, out uint npcEntityId);
                                bool npcSwingNative = (nflags & 0x08) != 0
                                    && (nflags & 0x03) == 0
                                    && npcKnown;
                                if (npcSwingNative) nflags &= 0xF7;
                                // WO-121: the owner streams this NPC's committed rows
                                // (NpcAttack) -- the heuristic cue flag would add a
                                // second swing. Stripped; the row plays instead.
                                if ((nflags & 0x08) != 0 || npcSwingNative)
                                    if (Wo121SupersedesNpcCue(npcName)) { npcSwingNative = false; nflags &= 0xF7; }

                                // WO-86: the stream's dead bit. Logged on every
                                // transition (Phase 1), and a WITNESSED 0->1 -- a
                                // body this client saw alive on this stream and now
                                // sees dead -- kills the local copy too, so both
                                // worlds agree. A body dead on its FIRST packet is
                                // a late-join corpse or a save-state difference and
                                // only freezes, exactly as before: nothing kills a
                                // living NPC on the strength of a stranger's save.
                                byte  nsrc    = payload[0];
                                bool  nDead   = (nflags & Protocol.NpcStateFlagDead) != 0;
                                bool  nResync = (nflags & Protocol.NpcStateFlagResync) != 0;   // WO-102 Phase 6
                                if (nResync) _resyncInPackets++;
                                bool  nSeen   = _npcLastDead.TryGetValue(npcName, out bool nWasDead);
                                _npcLastDead[npcName] = nDead;
                                if (nDead && (!nSeen || !nWasDead))
                                {
                                    Console.WriteLine($"[npcdeath] in: 0x27 from ghost {nsrc} says '{npcName}' is dead (hp={nhp:F1})"
                                                    + (nSeen ? " -- witnessed transition, killing the local copy"
                                                             : " -- dead on its first packet here (late join / save state): freeze only"));
                                }
                                else if (!nDead && nSeen && nWasDead)
                                {
                                    Console.WriteLine($"[npcdeath] in: 0x27 from ghost {nsrc} says '{npcName}' is ALIVE again (hp={nhp:F1}) -- was dead on this stream; a reload on their side?");
                                    Wo195NoteAlive(npcName);   // WO-195: its dead mark goes
                                }

                                // WO-118 Phase 1: the native writer already has this sample --
                                // fed at the socket read (FeedNativeAtRead, WO-118 follow-up).
                                if (npcSwingNative)
                                {
                                    // The Lua hold below (KCD2MP_NpcNativeSwingHold, 0.9 s) has a native twin:
                                    // a per-frame write would stomp the swing exactly like the Lua one (WO-39).
                                    Interlocked.Increment(ref _nativeHolds);
                                    _ = _combat.NpcHoldAsync(npcName, 900, ct);
                                }

                                // WO-153 4: a sample the host sent BEFORE its NPC died can reach this agent after the death was
                                // applied here (the field: stream hp=1.8, 12 ms after ApplyDeath), and it would have put the copy
                                // "alive" again in the mod's bookkeeping and skipped the owner-death landing. For 10 s after a death
                                // was applied from a peer, an ALIVE sample of that NPC is not passed on.
                                if (!nDead && Wo153DeathHeld(npcName))
                                {
                                    Interlocked.Increment(ref _w153StaleAliveDropped);
                                }
                                else
                                {
                                Wo131OnNpcSample(npcName, nhp, nDead);   // WO-131 1c: the copy's health follows the host's

                                string npcLua = string.Format(CultureInfo.InvariantCulture,
                                    "if KCD2MP_ApplyNpcState then KCD2MP_ApplyNpcState(\"{0}\",{1:F3},{2:F3},{3:F3},{4:F4},{5:F1},{6},{7},{8},{9}) end",
                                    npcName, nx, ny, nz, nrot, nhp, nflags, nsrc, nseq, nSenderMs);   // WO-102 Phase 2: source id = the stream's owner (MP-AUTHORITY); WO-110 R6: seq + sender ms
                                if (_npcLua.Offer(npcName, NpcNativeBound(npcName), nflags, nhp, frame.Arrival, npcLua))   // WO-118 follow-up
                                    await ExecLuaAsync(npcLua);
                                }

                                if (nDead && nSeen && !nWasDead)
                                    await ApplyRemoteNpcDeathAsync(npcName, null, nsrc, "0x27 dead transition", ct);
                                else if (nDead && nResync && _hostAuthority && !nWasDead)
                                {
                                    // WO-102 Phase 6: under host authority the owner's
                                    // life state IS the truth, including on a first
                                    // packet -- the WO-86 "freeze only on a first dead
                                    // packet" rule is the claim model's caution about a
                                    // stranger's save, and here the stranger is the owner.
                                    _resyncDeadApplied++;
                                    await ApplyRemoteNpcDeathAsync(npcName, null, nsrc, "0x27 resync dead", ct);
                                }

                                if (npcSwingNative)
                                {
                                    string npcFragSpec = ResolveNpcSwingSpec(npcName);
                                    _ = _combat.GhostSwingAsync(npcEntityId, npcFragSpec, ct)
                                        .ContinueWith(t =>
                                        {
                                            if (t.IsFaulted || !t.Result)
                                            {
                                                Console.WriteLine($"[npcsync] native swing for {npcName} did not apply — falling back to the Lua cue");
                                                _ = ExecLuaAsync($"if KCD2MP_NpcSwingCueFallback then KCD2MP_NpcSwingCueFallback(\"{npcName}\") end");
                                            }
                                        }, TaskScheduler.Default);
                                    await ExecLuaAsync($"if KCD2MP_NpcNativeSwingHold then KCD2MP_NpcNativeSwingHold(\"{npcName}\") end");
                                }
                            }
                        }
                    }
                    else if (type == Protocol.HorseInfoDown
                             && payloadLen >= 2
                             && payloadLen <= 2 + Protocol.MaxHorseNameLen)
                    {
                        // Horse identity (WO-38 Phase 5): [sourceGhostId:1][nameLen:1][name].
                        // Same validate-before-Lua-interpolation discipline as NpcStateDown.
                        byte hiSource = payload[0];
                        int hiNameLen = payload[1];
                        if (payloadLen == 2 + hiNameLen)
                        {
                            string horseName = hiNameLen == 0 ? "" : Encoding.UTF8.GetString(payload, 2, hiNameLen);
                            if (hiNameLen == 0 || NpcNamePattern.IsMatch(horseName))
                                await ExecLuaAsync($"if KCD2MP_SetGhostHorse then KCD2MP_SetGhostHorse(\"{hiSource}\",\"{horseName}\") end");
                        }
                    }
                    else if (type == Protocol.WeatherDown
                             && payloadLen >= 1 + 1 + 2
                             && payloadLen <= 1 + 1 + Protocol.MaxWeatherNameLen + 2)
                    {
                        // Weather sync (WO-40 Phase 3):
                        // [sourceGhostId:1][nameLen:1][profileName][blendSec:2].
                        // Same validate-before-Lua-interpolation discipline as
                        // NpcStateDown; the apply is change-gated.
                        int wNameLen = payload[1];
                        if (config.WeatherSyncEnabled && payloadLen == 2 + wNameLen + 2)
                        {
                            string wProfile = Encoding.UTF8.GetString(payload, 2, wNameLen);
                            ushort wBlend = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(2 + wNameLen));
                            if (WeatherNamePattern.IsMatch(wProfile))
                            {
                                await Wo151OnHostWeatherAsync(wProfile);   // WO-151 3.7: the gate first -- only the host's profile blends here
                                await ApplyWeatherAsync(wProfile, wBlend);
                            }
                        }
                    }
                    else if (type == Protocol.StoryBeatDown
                             && payloadLen >= 1 + 2
                             && payloadLen <= 1 + 2 + Protocol.MaxStoryBeatTextLen)
                    {
                        // Story progress (WO-90):
                        // [sourceGhostId:1][kind:1][len:1][text utf8].
                        //
                        // The text is a peer-supplied string that ends up inside a
                        // Lua literal, so it is length-checked here and escaped at
                        // the call site (ReportStoryDivergence -> EscapeLua). It
                        // drives a toast and a console line and nothing else --
                        // deliberately: this layer reports divergence, it never
                        // gates behaviour on it.
                        byte sbSource = payload[0];
                        byte sbKind   = payload[1];
                        int  sbLen    = payload[2];
                        if (sbKind == Protocol.StoryBeatKindObjective && payloadLen == 3 + sbLen && sbLen > 0)
                        {
                            string sbText = Encoding.UTF8.GetString(payload, 3, sbLen);
                            _peerObjective[sbSource] = sbText;
                            Console.WriteLine($"[story] ghost {sbSource} objective -> {StoryBeat.Humanize(sbText)}");
                            ReportStoryDivergence(sbSource, sbText);
                            ReevaluateQuestPrompts();   // WO-94
                        }
                        else if ((sbKind == Protocol.StoryBeatKindApproach
                                  || sbKind == Protocol.StoryBeatKindCatchupBegin
                                  || sbKind == Protocol.StoryBeatKindCatchupEnd)
                                 && payloadLen == 3 + sbLen && sbLen > 0)
                        {
                            // WO-94 Shared Quests. The text is peer-supplied and
                            // ends up in a Lua literal: shape-checked here (path
                            // characters only), registry-checked in the mod.
                            string qText = Encoding.UTF8.GetString(payload, 3, sbLen);
                            if (!StoryBeat.IsValidBeatPath(qText))
                                Console.WriteLine($"[quest] ghost {sbSource} sent a malformed beat path (kind {sbKind}); dropped");
                            else if (sbKind == Protocol.StoryBeatKindApproach)
                                OnPeerApproach(sbSource, qText);
                            else
                                OnPeerCatchup(sbSource, qText, begin: sbKind == Protocol.StoryBeatKindCatchupBegin);
                        }
                        else if (sbKind == Protocol.StoryBeatKindCutscene && payloadLen == 3 + sbLen && sbLen > 0)
                        {
                            // WO-98 Phase 5: "start|end <type> <name>" -- shape-checked
                            // (plain tokens only) before it reaches a log line or Lua.
                            string csText = Encoding.UTF8.GetString(payload, 3, sbLen);
                            var csParts = csText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (csParts.Length == 3 && (csParts[0] == "start" || csParts[0] == "end")
                                && IsPlainToken(csParts[1]) && IsPlainToken(csParts[2]))
                            {
                                bool csActive = csParts[0] == "start";
                                _peerCutscene[sbSource] = (csActive, csParts[1], csParts[2]);
                                _stats.CutscenePeerEdges++;
                                string csWho = _ghostNames.TryGetValue(sbSource, out var csDn) ? csDn : $"player {sbSource}";
                                Console.WriteLine($"MP-CUTSCENE side=peer ghost={sbSource} who=\"{csWho}\" state={csParts[0]} type={csParts[1]} name={csParts[2]} local={(_localCutsceneActive ? 1 : 0)}");
                                _ = ExecLuaAsync($"if KCD2MP_SetPeerCutscene then KCD2MP_SetPeerCutscene(\"{sbSource}\", {(csActive ? "true" : "false")}, \"{EscapeLua(csParts[2])}\") end");
                            }
                            else Console.WriteLine($"[quest] ghost {sbSource} sent a malformed cutscene edge; dropped");
                        }
                        else if (sbKind == Protocol.StoryBeatKindFingerprint && payloadLen == 3 + sbLen && sbLen > 0)
                        {
                            // WO-96 Phase 2: a peer's per-quest objective fingerprint.
                            // Shape-checked by TryDecode before anything else looks
                            // at it; compared off the receive thread.
                            string fpText = Encoding.UTF8.GetString(payload, 3, sbLen);
                            _peerFingerprint[sbSource] = fpText;
                            _ = Task.Run(() => ComparePeerFingerprint(sbSource, fpText));
                        }
                    }
                    else if (type == Protocol.ItemDropDown && payloadLen == Protocol.ItemDropDownPayloadLen)
                    {
                        // Dropped-item sync (WO-48):
                        // [sourceGhostId:1][dropId:4][itemClass:16][amount:2][health:4f][x:4f][y:4f][z:4f].
                        // Handed to the mod as a pending drop; it materializes the
                        // pickup entity only once the local player is near enough
                        // for the ground to be streamed (placing far away was
                        // observed to drop the item through the world). Dedupe by
                        // dropId is the mod's job -- heartbeats repeat this packet.
                        byte idSource   = payload[0];
                        uint idDropId   = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(1));
                        var  idClass    = new Guid(payload.AsSpan(5, Protocol.ItemClassLen));
                        ushort idAmount = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(21));
                        float idHealth  = ReadFloat(payload, 23);
                        float idX       = ReadFloat(payload, 27);
                        float idY       = ReadFloat(payload, 31);
                        float idZ       = ReadFloat(payload, 35);
                        if (idDropId != 0 && idAmount > 0)
                            await ExecLuaAsync(string.Format(CultureInfo.InvariantCulture,
                                "if KCD2MP_ItemDropAdd then KCD2MP_ItemDropAdd(\"{0}\",\"{1}\",{2},{3:F4},{4:F3},{5:F3},{6:F3},\"{7}\") end",
                                idDropId, idClass, idAmount, idHealth, idX, idY, idZ, idSource));
                    }
                    else if (type == Protocol.ItemClaimDown && payloadLen == Protocol.ItemClaimDownPayloadLen)
                    {
                        // [claimerGhostId:1][dropId:4]. The relay echoes claims to
                        // everyone INCLUDING the claimant, in arrival order -- the
                        // first echo a client sees for a dropId settles that drop
                        // everywhere (the mod ignores repeats). Also retires the
                        // drop from our own heartbeat set, whoever won it.
                        byte icClaimer = payload[0];
                        uint icDropId  = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(1));
                        _myOpenDrops.TryRemove(icDropId, out _);
                        bool claimIsMine = icClaimer == _myGhostId;
                        Console.WriteLine($"[itemsync] drop {icDropId} claimed by {(claimIsMine ? "us" : $"ghost {icClaimer}")}");
                        await ExecLuaAsync($"if KCD2MP_ItemDropClaimed then KCD2MP_ItemDropClaimed(\"{icDropId}\",\"{icClaimer}\",{(claimIsMine ? "true" : "false")}) end");
                    }
                    else if (type == Protocol.CombatEventDown
                             && (payloadLen == Protocol.CombatEventDownPayloadLen || payloadLen == Protocol.CombatEventDownPayloadLenV2))
                    {
                        // Combat visibility (WO-39 Phase 1): [sourceGhostId:1][event:1].
                        // WO-99 Phase 4: v2 appends [sid:2], the sender's swing counter.
                        ushort ceSid = payloadLen == Protocol.CombatEventDownPayloadLenV2
                            ? BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(2)) : (ushort)0;
                        // Purely cosmetic on this side -- the Lua applies a
                        // draw/holster call or a one-shot animation to the ghost.
                        // An event byte this build does not know is passed through
                        // anyway; the Lua ignores unknown values, so a newer peer
                        // can emit new events without breaking us.
                        byte ceSource = payload[0];
                        byte ceEvent  = payload[1];
                        // WO-121: a peer on v8 rows swings through the Attack event and
                        // holds its block natively -- the old cue would play on top.
                        if (Wo121SupersedesCombatCue(ceSource, ceEvent))
                        {
                            Console.WriteLine($"[combatviz] ghost {ceSource} event {ceEvent} superseded by the v8 rows/state -- not played");
                            continue;
                        }
                        // WO-46: swings go native when the ghost's entity id is
                        // known and the DLL pipe is up — the WO-45 rung-2 route
                        // renders a real, complete Mannequin swing where the Lua
                        // clip path could only manage a guard-transition cue. The
                        // Lua side still gets a call for the one-shot locomotion
                        // hold; everything else (draw/sheathe/block, or a swing
                        // with no native path available) stays on the old call.
                        if (ceEvent == Protocol.CombatEventWeaponDrawn)
                        {
                            await Wo214TestStripAsync(ceSource);   // WO-214 F: the bench's fault only
                            await Wo214PreDrawAsync(ceSource, ct);   // WO-214 F: the weapon he last held is on his figure before its draw
                        }
                        if (ceEvent == Protocol.CombatEventSwing
                            && _ghostEntityIds.TryGetValue(ceSource.ToString(), out uint ceEntityId))
                        {
                            // No IsConnected pre-check: GhostSwingAsync connects the
                            // pipe on demand (the agent's one startup connect can
                            // race the injection and give up), and on failure —
                            // DLL absent, stale entity id after a respawn — the old
                            // Lua cue runs as the fallback, late but visible.
                            string fragSpec = ResolveSwingSpec(ceSource);
                            // WO-98 Phase 6: the receive-side hops, correlated by a
                            // per-machine rsid. (A cross-machine id would need a
                            // wire field on CombatEventUp; docs/WO-98-findings.md s6.)
                            long rsid = ++_stats.SwingsRecv;
                            Console.WriteLine($"MP-SWING hop=recv rsid={rsid} sid={ceSid} ghost={ceSource} entity=0x{ceEntityId:X} spec=\"{fragSpec}\"");
                            // WO-100 Phase 4: the inbox owns validity, the bounded
                            // precondition wait, the reason vocabulary and the
                            // queue bound. The fire-and-forget task this replaced
                            // had none of the four.
                            // WO-118: the native writer holds the ghost for the swing,
                            // before the swing is queued (the Lua hold below is late).
                            _ = _combat.NpcHoldAsync("kcd2mp_" + ceSource, 900, ct);
                            EnsureSwingInbox(ct).TryEnqueue(new SwingInbox.Entry(
                                ceSource.ToString(), ceSid, rsid,
                                GhostGeneration(ceSource.ToString()), fragSpec, DateTime.UtcNow));
                            await ExecLuaAsync($"if KCD2MP_GhostNativeSwingHold then KCD2MP_GhostNativeSwingHold(\"{ceSource}\") end");
                        }
                        else if (ceEvent == Protocol.CombatEventWeaponDrawn
                                 && OversizedItemFor(ceSource) is Guid oversized)
                        {
                            // WO-47: a ghost whose synced main-hand weapon lives in
                            // the Oversized slot (halberd/polearm) never gets it
                            // attached by DrawWeapon() -- route the draw through
                            // DrawFromInventory instead (live-verified; see
                            // KCD2MP_GhostDrawItem for the ordering trap).
                            await ExecLuaAsync($"if KCD2MP_GhostDrawItem then KCD2MP_GhostDrawItem(\"{ceSource}\",\"{oversized}\") end");
                        }
                        else
                        {
                            await ExecLuaAsync($"if KCD2MP_GhostCombat then KCD2MP_GhostCombat(\"{ceSource}\",{ceEvent}) end");
                        }
                    }
                    else if (type == Protocol.AppearanceDown && payloadLen >= 2)
                    {
                        // Appearance: [sourceGhostId:1][itemCount:1][itemClass:16]*itemCount
                        byte sourceId = payload[0];
                        int itemCount = payload[1];
                        if (payloadLen == 2 + itemCount * Protocol.ItemClassLen)
                        {
                            var items = new Guid[itemCount];
                            for (int i = 0; i < itemCount; i++)
                                items[i] = new Guid(payload.AsSpan(2 + i * Protocol.ItemClassLen, Protocol.ItemClassLen));
                            // WO-88 finding 2: remember the raw set (ApplyAppearanceAsync
                            // rewrites aliases in place) so a respawned body can be
                            // re-dressed from it without waiting for the next heartbeat.
                            _ghostLastAppearance[sourceId] = (Guid[])items.Clone();
                            _ = ApplyAppearanceAsync(sourceId, items, ct);
                        }
                    }
                    else if (Interactions?.HandlePacket(type, payload) == true)
                    {
                        // Session packet consumed by the interaction layer.
                    }
                    else if (Dice?.HandlePacket(type, payload) == true)
                    {
                        // Dice packet consumed by the dice layer.
                    }
                    else
                    {
                        // WO-110 R9: a known type that failed its exact-length gate
                        // above, or a type this build does not know. Counted, not
                        // silent -- MP-RELAY-DROPS side=client every 60 s. WO-203
                        // II.5: the two apart (the relay's own catch-all said
                        // "unknown-or-wrong-length" for both and hid session C's
                        // too-long W164 frames), a wrong length with its length.
                        CountDrop(type, Protocol.IsKnownDown(type) ? $"wrong-length:{payloadLen}" : "unknown-type");
                    }
                }
                finally { Wo207End(w207); }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or SocketException or EndOfStreamException) { }
    }

    // -------------------------------------------------------------------------
    // Game REST API helpers
    // -------------------------------------------------------------------------

    private async Task UpdateGhostAsync(string ghostId, float x, float y, float z, float rotZ,
                                        bool isRiding, BodyState? body = null)
    {
        string gx   = x.ToString("F2",  CultureInfo.InvariantCulture);
        string gy   = y.ToString("F2",  CultureInfo.InvariantCulture);
        string gz   = z.ToString("F2",  CultureInfo.InvariantCulture);
        string rot  = rotZ.ToString("F4", CultureInfo.InvariantCulture);
        string ride = isRiding ? "true" : "false";

        // WO-100.5 Phase 2: four extra arguments, appended. A pre-WO-100.5 pak
        // has a 6-parameter KCD2MP_UpdateGhost and ignores the extras, so a
        // mod/agent mismatch degrades to the old call rather than erroring --
        // the same additive discipline the wire uses.
        string tail = body is BodyState b
            ? $",{(byte)b.Pace},{(byte)b.Dir},{(byte)b.Stance},{b.AnimSpeedCenti}"
            : string.Empty;

        try
        {
            await ExecLuaAsync($@"KCD2MP_UpdateGhost(""{ghostId}"",{gx},{gy},{gz},{rot},{ride}{tail})");
            Console.WriteLine($"[ghost {ghostId}] {gx} {gy} {gz} riding={isRiding}");
        }
        catch { /* game might have unloaded */ }
    }

    /// <summary>
    /// Pushes a peer's authoritative health onto their ghost's nameplate
    /// (WO-28 Flow A), and clears the death tag when they report themselves
    /// alive -- a completed save reload is exactly "their vitals started
    /// arriving again", so nothing else has to detect the end of a death.
    /// </summary>
    private async Task ApplyGhostVitalsAsync(byte ghostId, float health, float stamina, byte flags, CancellationToken ct)
    {
        Wo132OnPeerVitals(ghostId, health, flags);   // WO-132: the downed bit's edges
        string h = health.ToString("F1", CultureInfo.InvariantCulture);
        string s = stamina.ToString("F1", CultureInfo.InvariantCulture);
        try
        {
            await ExecLuaAsync($"KCD2MP_SetGhostHealth(\"{ghostId}\",{h},{s},{flags})");
            // Health arriving means that player's game is running and they are
            // in a world -- so any death tag from before their reload is stale.
            // Cheap: batched with the call above into the same flush.
            //
            // WO-88 finding 1: only when the vitals say ALIVE. The dying
            // player's emitter sends health=0 in the same tick as its 0x23;
            // whichever the relay delivered second used to win, and when it
            // was the vitals the tag was cleared within milliseconds of being
            // set (host kcd.log 141413->141416, 164600->164632 on 2026-09-12)
            // -- a dead player's stand-in then kept walking its stale stream.
            if (ReloadReconcile.VitalsClearDeathTag(health))
                await ExecLuaAsync($"KCD2MP_SetGhostDead(\"{ghostId}\", false)");
        }
        catch { /* game might have unloaded */ }
    }

    /// <summary>Escapes a string for embedding in a Lua double-quoted literal.</summary>
    /// <summary>
    /// Escapes a string for interpolation inside a double-quoted Lua literal.
    /// WO-110 R15: also newlines and every other control character (as Lua
    /// 5.1 decimal escapes) -- a peer name with a newline used to end the
    /// literal early and fail the WHOLE ExecuteString batch it was in.
    /// </summary>
    private static string EscapeLua(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"':  sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20 || c == 0x7F) sb.Append('\\').Append(((int)c).ToString("D3", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    private async Task SetGhostNameAsync(string ghostId, string ghostName)
    {
        // Escape any quotes in name to avoid Lua injection (WO-110 R15: the shared helper, control characters too)
        var safeName = EscapeLua(ghostName);
        try
        {
            await ExecLuaAsync($@"KCD2MP_SetGhostName(""{ghostId}"",""{safeName}"")");
            Console.WriteLine($"[name] ghost {ghostId} = {ghostName}");
        }
        catch { }
    }

    /// <summary>
    /// The time_now parse. Deliberately STRICT: plain decimal digits only.
    /// WO-104: the 2026-09-18 session lost time sync when the world clock
    /// crossed 1e6 and the mod's tostring() switched to scientific notation
    /// ('1.00255e+06'). The fix is at the sender (kdcmp.lua formats with
    /// "%.0f" now), not here -- a parser that accepted the exponent form
    /// would also silently accept a reading that had already lost digits
    /// (six significant figures at 1e6 is a ~5 s granularity), and the
    /// clock-jump watcher would then see phantom jumps.
    /// </summary>
    public static bool TryParseWorldTime(string arg, out uint worldTime)
        => uint.TryParse(arg, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out worldTime);

    /// <summary>
    /// Handles a discrete event the player triggered in game, delivered via the
    /// log tail. Fire-and-forget because this runs on the tail loop's thread and
    /// must not block it.
    /// </summary>
    private void OnGameEvent(string name, string arg)
    {
        // WO-38: the world-clock reading is consumed regardless of the
        // interaction layer's state -- it feeds the time-skip sync, which has
        // no dependency on sessions being up.
        if (name == "time_now")
        {
            if (TryParseWorldTime(arg, out uint worldTime))
                OnWorldTimeReading(worldTime);
            else
                Console.WriteLine($"[timeskip] malformed time_now '{arg}'");
            return;
        }

        // WO-94 Shared Quests: the mod's proximity detector and its own fire.
        // Consumed regardless of interaction-session state, like time_now.
        if (name == "quest_approach")
        {
            if (Wo133SharedWorld)
                Console.WriteLine($"[quest] approach {arg} not sent: the old quest layer is off in a shared world (WO-133)");
            else if (StoryBeat.IsValidBeatPath(arg))
            {
                Console.WriteLine($"[quest] approaching {arg} -- telling peers");
                _ = _sendStoryBeat?.Invoke(Protocol.StoryBeatKindApproach, arg);
            }
            else Console.WriteLine($"[quest] malformed quest_approach '{arg}'");
            return;
        }
        if (name == "quest_catchup")
        {
            // "begin <path>" | "end <path>" | "decline <path>"
            var qp = arg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            string qpath = qp.Length == 2 ? qp[1] : string.Empty;
            if (qp.Length != 2 || !StoryBeat.IsValidBeatPath(qpath)) { Console.WriteLine($"[quest] malformed quest_catchup '{arg}'"); return; }
            switch (qp[0])
            {
                case "begin":
                    _localCatchup = (qpath, DateTime.UtcNow);
                    Console.WriteLine($"[quest] CATCH-UP FIRED HERE: wh_concept_HasteTrigger {qpath} -- hazard window open for {CatchupWindow.TotalSeconds:F0}s; peers told");
                    _ = _sendStoryBeat?.Invoke(Protocol.StoryBeatKindCatchupBegin, qpath);
                    break;
                case "end":
                    _localCatchup = null;
                    Console.WriteLine($"[quest] catch-up window closed here: {qpath}");
                    _ = _sendStoryBeat?.Invoke(Protocol.StoryBeatKindCatchupEnd, qpath);
                    break;
                case "decline":
                    Console.WriteLine($"[quest] player declined to catch up to {qpath} (staying on own story; WO-90 divergence release remains the safety net)");
                    break;
                default:
                    Console.WriteLine($"[quest] unknown quest_catchup verb '{qp[0]}'");
                    break;
            }
            return;
        }

        if (name == "ghostid")
        {
            // WO-46: "<ghostId> <entityIdHex>" from KCD2MP_SpawnGhost. The hex
            // is the tail of Lua's tostring(entity.id) userdata print — the
            // only numeric form the stripped sandbox can produce (its floats
            // lose integer precision above 2^24, so a decimal path would
            // corrupt large ids). Cached for the native swing path; consumed
            // regardless of interaction-session state, like time_now above.
            var giParts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (giParts.Length == 2
                && ulong.TryParse(giParts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong rawId)
                && rawId is > 0 and <= uint.MaxValue)
            {
                uint? previousEntityId = _ghostEntityIds.TryGetValue(giParts[0], out uint prevId) ? prevId : null;
                _ghostEntityIds[giParts[0]] = (uint)rawId;
                // WO-100 Phase 4 item 1: a different id is a different body, so
                // every event still in flight for the old one is now invalid.
                if (previousEntityId is uint had && had != (uint)rawId)
                    BumpGhostGeneration(giParts[0], $"entity 0x{had:X} -> 0x{rawId:X}");
                Console.WriteLine($"[combatviz] ghost {giParts[0]} entity id 0x{rawId:X} cached for native swings");

                // WO-88 finding 2: a NEW entity id for a ghost we already
                // dressed is a respawned body (local save load -> RECONCILE ->
                // fresh spawn in its preset). The per-ghost applied/known/
                // blacklist sets describe the destroyed body; drop them and
                // re-apply the outfit the peer last sent. Without this the
                // heartbeat diffed to nothing against the stale applied set
                // and the ghost stayed in default armour for the rest of the
                // session (both machines, 2026-09-12, after each side's first
                // reload). Same edge WO-68 uses for civic isolation below.
                if (ReloadReconcile.RespawnInvalidatesAppearance(previousEntityId, (uint)rawId)
                    && byte.TryParse(giParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte respawnedId))
                {
                    _ghostAppearance.TryRemove(respawnedId, out _);
                    _ghostKnownItemClasses.TryRemove(respawnedId, out _);
                    _ghostNeverEquips.TryRemove(respawnedId, out _);
                    _ghostUnwearable.TryRemove(respawnedId, out _);
                    // WO-144: the new body has its own soul -- the cached guid and WO-131's
                    // "already joined the player's faction" were the old body's (after a
                    // host reload the avatar was never joined again).
                    _ghostSoulGuidCache.TryRemove(respawnedId, out _);
                    Wo144ForgetLiveSoul(respawnedId);   // WO-144 2.1: a new body, a new soul
                    _w131FactionDone.TryRemove(giParts[0], out _);
                    _w131FactionTriedMs.TryRemove(giParts[0], out _);
                    if (_ghostLastAppearance.TryGetValue(respawnedId, out var lastOutfit))
                    {
                        Console.WriteLine($"[appearance] ghost {respawnedId}: body respawned (entity 0x{prevId:X} -> 0x{rawId:X}) -- re-applying its last {lastOutfit.Length} item class(es)");
                        _ = ApplyAppearanceAsync(respawnedId, (Guid[])lastOutfit.Clone(), CancellationToken.None);
                    }
                    else
                    {
                        Console.WriteLine($"[appearance] ghost {respawnedId}: body respawned (entity 0x{prevId:X} -> 0x{rawId:X}) -- no outfit received yet, next packet dresses it");
                    }
                }

                // WO-68: this event is the ghost-ready edge -- it fires from
                // KCD2MP_SpawnGhost, so it also fires on every respawn and
                // after a save load rebuilds the bodies, which is exactly when
                // the native contexts need (re-)applying. Fire-and-forget: a
                // ghost is never blocked on its civic isolation.
                if (_ghostIsolate)
                    _ = IsolateGhostAsync(giParts[0], on: true, CancellationToken.None);
            }
            else
            {
                Console.WriteLine($"[combatviz] malformed ghostid '{arg}'");
            }
            return;
        }

        if (name == "isolate")
        {
            // WO-68: "on"|"off" from KCD2MP_SetGhostIsolate. mp_ghost_isolate is
            // one switch for the whole feature, and its Lua half cannot reach
            // the contexts on this build -- so the toggle has to cross over to
            // the native half, and this event is that crossing. Consumed
            // regardless of interaction-session state, like ghostid above.
            var want = arg.Equals("on", StringComparison.OrdinalIgnoreCase);
            if (want == _ghostIsolate)
            {
                Console.WriteLine($"[isolate] already {(want ? "on" : "off")}; nothing to do");
                return;
            }
            _ghostIsolate = want;
            Console.WriteLine($"[isolate] native context isolation {(want ? "enabled" : "disabled")}");
            // Both directions act on the ghosts standing right now: on -> apply,
            // off -> remove. The engine's store is refcounted and the DLL only
            // writes a context that is not already in the wanted state, so
            // repeated toggling cannot strand a context set with count > 1.
            foreach (var ghostId in _ghostEntityIds.Keys.ToArray())
                _ = IsolateGhostAsync(ghostId, on: want, CancellationToken.None);
            return;
        }

        if (name == "npcid")
        {
            // WO-49: "<npcName> <entityIdHex>" from KCD2MP_ApplyNpcState's
            // puppet-start path -- the ghostid idiom applied to this world's
            // copy of a puppeted NPC. The name is re-validated here because it
            // is later interpolated into Lua on the swing-fallback path.
            var niParts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (niParts.Length == 2
                && NpcNamePattern.IsMatch(niParts[0])
                && ulong.TryParse(niParts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong npcRawId)
                && npcRawId is > 0 and <= uint.MaxValue)
            {
                _npcEntityIds[niParts[0]] = (uint)npcRawId;
                _copySoulGuid.TryRemove(niParts[0], out _);   // WO-147: a reported body is read anew (a load reuses entity ids)
                Console.WriteLine($"[npcsync] puppet {niParts[0]} entity id 0x{npcRawId:X} cached for native swings");
                _ = Wo131OnPuppetAsync(niParts[0], (uint)npcRawId);   // WO-131 1c: the copy cannot die here
                RefreshNpcEquipped(niParts[0]);
            }
            else
            {
                Console.WriteLine($"[npcsync] malformed npcid '{arg}'");
            }
            return;
        }

        if (name == "w132_check")
        {
            // WO-132 live checks (mp_w132_check in the console): block on|off, read <name|me>.
            _ = Wo132CheckAsync(arg);
            return;
        }

        if (name is "npc_native" or "npc_native_hold" or "npc_native_cfg" or "npc_trace")
        {
            // WO-118: consumed regardless of interaction-session state, like npcid.
            HandleNativeNpcEvent(name, arg);
            return;
        }

        if (name == "npc_replica")
        {
            // WO-104 Phase 1: "<npc> <replicaName|->" from KCD2MP_NpcReplicaPromote/Demote.
            var rp = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (rp.Length == 2 && NpcNamePattern.IsMatch(rp[0]))
            {
                if (rp[1] == "-")
                {
                    foreach (var kv in _npcReplicaOrig)
                        if (kv.Value == rp[0]) _npcReplicaOrig.TryRemove(kv.Key, out _);
                    Console.WriteLine($"[npcsync] replica for {rp[0]} released");
                }
                else if (NpcNamePattern.IsMatch(rp[1]))
                {
                    _npcReplicaOrig[rp[1]] = rp[0];
                    Console.WriteLine($"[npcsync] replica {rp[1]} now stands in for {rp[0]} (hits on it are attributed to {rp[0]})");
                }
                else Console.WriteLine($"[npcsync] malformed npc_replica '{arg}'");
            }
            else Console.WriteLine($"[npcsync] malformed npc_replica '{arg}'");
            return;
        }

        if (name == "npc_replica_toggle")
        {
            // WO-104: console flip of mp_npc_replica_on|off. Log only -- the
            // mechanism is entirely mod-side; the agent has no gate to mirror.
            Console.WriteLine($"[npcsync] mp_npc_replica {arg} (mod-side toggle; ships OFF since 0.26.4 -- WO-106 s5 dead end)");
            return;
        }

        // WO-110 Phase 6 (WO-109 s2.8): the console-state mirrors below used to
        // sit BEHIND this gate, so while disconnected every aggro_toggle,
        // npc_deathsync, authority_radius, npc_track_max and wo102_toggle the
        // player typed was dropped -- and the 2.5 s re-arm then pushed this
        // agent's stale mirrors back into Lua, overwriting the console. The
        // mirrors are updated whether or not a session is up; only the
        // interaction-session cases below need `interactions`.
        switch (name)
        {
            case "aggro_toggle":
            case "respawn_toggle":   // WO-113
            case "npc_deathsync":
            case "authority_radius":
            case "npc_track_max":
            case "wo102_toggle":
            case "wo121_cfg":        // WO-121
            case "wo122_cfg":        // WO-122
            case "wo123_cfg":        // WO-123
                HandleStateMirrorEvent(name, arg);
                return;
            case "npc_owner_dead":   // WO-122 Phase 1: needs no interaction session
            case "world_save_request":
                Wo122OnEvent(name, arg);
                return;
            case "join_try":         // WO-123
            case "join_resumed":
            case "join_cancel":
            case "join_request":
            case "join_ready":
                Wo123OnEvent(name, arg);
                return;
            case "wo124_reply":      // WO-124
            case "wo124_where":
            case "wo124_henry_cfg":
                Wo124OnEvent(name, arg);
                return;
            case "wo125_choice":     // WO-125
            case "wo125_reset":
            case "wo125_files":
                Wo125OnEvent(name, arg);
                return;
            case "leash_trace":      // WO-127: mp_leash_trace on|off
            case "leash_ctx":
                Wo127LeashOnEvent(name, arg);
                return;
            case "w147_cfg":         // WO-147: mp_hostile_engage, mp_quest_safety, mp_leash_cap_s
                Wo147OnCfg(arg);
                return;
            case "w148_cfg":         // WO-148: mp_carry_sync
                Wo148OnCfg(arg);
                return;
            case "w151_cfg":         // WO-151: mp_fault_switchoff, mp_main_cost
                Wo151OnCfg(arg);
                return;
            case "w151":             // WO-151: mp_fault_status, mp_fault_test
                _ = Wo151OnEventAsync(arg);
                return;
            case "w151_crime":       // WO-151 Phase 5: joint responsibility (the host's own crime, its resolution)
                _ = Wo151OnCrimeAsync(arg);
                return;
            case "w151_door":        // WO-151 3.9: a door of the host's world changed / this joiner used one
                _ = Wo151OnDoorLocalAsync(arg);
                return;
            case "w151_emote":       // WO-151 3.5: this player whistled
                _ = Wo151OnEmoteLocalAsync(arg);
                return;
            case "w148_carry":       // WO-148: this player picked something up / set it down
                _ = Wo148OnLocalAsync(arg);
                return;
            case "w148_result":      // WO-148: a partner's carry as shown here
                Wo148OnResult(arg);
                return;
            case "w147_testhit":     // WO-147: mp_test_hit, the console stand-in for this player's blow
                Wo147OnTestHit(arg);
                return;
            case "wo114_cfg":        // WO-114: the leash settings (mp_leash, mp_leash_warn_m, mp_leash_pull_m)
            case "wo114_busy":
            case "wo114_ft_try":
                Wo114OnEvent(name, arg);
                return;
            case "w131_cfg":         // WO-131: mp_avatar_perceive
                Wo131OnCfg(arg);
                return;
            case "w135_cfg":         // WO-135: mp_avatar_quiet
            case "w135_check":
            case "w135_ko":
            case "w135_takedown":
            case "w135_tdres":
                Wo135OnEvent(name, arg);
                return;
            case "w134_open":        // WO-134: world items
            case "w134_take":
            case "w134_put":
            case "w134_item":
            case "w134_bstate":
            case "w134_tres":
            case "w134_ires":
            case "w134_igone":
            case "w134_chest":
            case "w134_applied":
                Wo134OnEvent(name, arg);
                return;
            case "w136_soul":        // WO-136: world presence
            case "w136_ride":
            case "w136_torch":
            case "w136_check":
                Wo136OnEvent(name, arg);
                return;
            case "pr11_armed":       // PR11 37: this player holds a weapon (1) or not (0)
                Pr11OnArmed(arg);
                return;
            case "w137_sync":        // WO-137: shared quests
            case "w137_talk":
            case "w157_talkfree":    // WO-157 3b.4: a talked-to copy's placement waits
            case "w160_conv":        // WO-160 3: the host's conversation: the joiner's copy of the NPC stands
            case "w160_loopstop":    // WO-160 5: a loop on an avatar was stopped: the T-pose pulse again
            case "w160_ownhorse":    // WO-160 6: a joiner's own horse is told to the host
            case "w137_status":
                Wo137OnEvent(name, arg);
                return;
            case "w139_cfg":         // WO-139: crime and guards
            case "w139_crime":
            case "w139_judged":
            case "w139_guards":
            case "w139_horses":
            case "w139_outcome":
            case "w139_stop":
            case "w139_horse":
            case "w139_shops":
            case "w139_shop":
            case "w139_punish":
            case "w139_status":
                Wo139OnEvent(name, arg);
                return;
            case "w154_menu_set":    // WO-154 7b: a mod-menu choice to remember (mod-settings.json; MenuKey: settings.json)
            case "w154_menu_cfg":    // WO-154 7b: mp_fast_travel (the host's lever)
                Wo154MenuOnEvent(name, arg);
                return;
            case "w175_coop":        // WO-175 S1: mp_coop_playline on|off|status (mod-settings.json)
                Wo175CoopOnEvent(arg);
                return;
            case "mp_mark":          // WO-140: the checklist's markers (mark_<word>)
                Console.WriteLine($"MP-MARK {(arg ?? "").Trim()} -- the tester's marker (typed on this machine)");
                Wo210TimeAtMark("local");   // WO-210 H.5
                // WO-164 M: "Something's wrong here" (mark_odd) -- a state snapshot here and on the partner's machine, joined by mark=
                if ((arg ?? "").Trim().StartsWith("odd", StringComparison.Ordinal)) _ = W164MarkAsync(Wo164Rules.NewMarkId(_w164Rnd), "local", Wo204Rules.MarkNoteOf(arg));
                return;
            case "w164_talk":        // WO-164: the talk line (T0), the sweep (T1), unstuck step 2 (S3), the agent half's switch
            case "w164_sweep":
            case "w164_unstuck2":
            case "w164_cfg":
            case "w164_pin":         // WO-164 C2: mp_partner_marker
            case "w164_escort":      // WO-164 ESC: a quest NPC follows this joiner
                Wo164OnEvent(name, arg);
                return;
            case "w171_cfg":         // WO-171 M: the partner marker's style / direction offset / flip
                Wo171OnCfg(arg);
                return;
            case "w141":             // WO-141: mp_activities on|off / kinds <n> / status
                Wo141OnModLine(arg);
                return;
            case "w143":             // WO-143: hands|gaits|oneshots|minigames|idles on|off / status / the temporary tools' answers
                Wo143OnModLine(arg);
                return;
            case "w144":             // WO-144 2.1 / 2.4: mp_avatar_dress / mp_avatar_lights on|off
                Wo144OnModLine(arg);
                return;
            case "w140_ask":         // WO-140: sleeping together
            case "w140_answer":
            case "w140_cfg":
            case "w140_status":
                Wo140OnEvent(name, arg);
                return;
            case "w155_cfg":         // WO-155: mp_hit_knockdown / mp_ff_knockdown
                Wo155OnEvent(name, arg);
                return;
            case "w157_cfg":         // WO-157: mp_trespass_hud and the patch's other agent switches
                Wo157OnEvent(name, arg);
                return;
            case "w154_falls":       // WO-154 2: mp_avatar_falls on|off
            case "w154_coalesce":    // WO-154 1: mp_quest_coalesce on|off
            case "w154_cfg":         // WO-154 3: mp_host_target / mp_guard_respite / mp_fair_crime / mp_scene_resume
            case "w154_endfights":   // WO-154 3.4: mp_unstuck's end-combat step
            case "w154_check":       // WO-154 3.5: mp_w154_check (live checks)
            case "w154_ride":        // WO-154 5: a ridden horse bound to the native writer (or let go)
            case "w154_status":
                Wo154OnEvent(name, arg);
                return;
            case "w174_endfig":      // WO-174: a friendly-fire knockdown -> the figure leaves the punch's skirmish
                Wo174OnEvent(arg);
                return;
            case "w175_check":       // WO-175 S4: check the loaded (or just written) save for a stuck quest fight
            case "w175_cfg":         // WO-175: mp_save_health / mp_save_guard
                Wo175OnEvent(name, arg);
                return;
            case "w154_voice":       // WO-154 6.7: the mod menu's voice switch (on|off), connected or not
                Wo154OnVoiceEvent(arg);
                return;
            case "w165_cfg":         // WO-165: mp_host_lock, mp_victim_decides, mp_block_recoil
                Wo165OnEvent(name, arg);
                return;
            case "w176_cfg":         // WO-176: mp_arranged_guard (A1), mp_copy_blocks (B3a)
                Wo176OnEvent(name, arg);
                return;
            case "w179_cfg":         // WO-179: mp_scene_bus, mp_scene_video_shared, mp_scene_bring_along, mp_scene_partner_ignored, mp_scene_fight_clear
            case "w179":             // WO-179: the skip key, the partner's video copy ending, the joiner's clock jump, the ignore window's end
                Wo179OnEvent(name, arg);
                return;
            case "w195_cfg":         // WO-195: mp_dead_release, mp_stealth_witness, mp_body_loot_host
            case "w195_stealth":     // WO-195 2b: the joiner's stealth snapshot
            case "w195_status":
            case "w195_check":       // WO-195: the DLL's read of a copy (WO195-CHECK)
                Wo195OnEvent(name, arg);
                return;
            case "w191_cfg":         // WO-191: mp_action_forget, mp_sweep_fight_guard, mp_attacker_bind, mp_fader_bound
            case "w191_test":        // WO-191: harness-only (KCDMP_TEST_W191=1)
                Wo191OnEvent(name, arg);
                return;
            case "w194_test":        // WO-194: harness-only (KCDMP_TEST_W194=1)
            case "w194_cfg":         // WO-194: mp_scene_ingame_shared, _hold, _ffstop, _time_host, _nudge, _figure_hide, _skip_both
                Wo194OnEvent(name, arg);
                return;
            case "w192_cfg":         // WO-192: mp_host_autosave, mp_host_autosave_min, mp_wake_hold, mp_station_release
            case "w192_test":        // WO-192: harness-only (KCDMP_TEST_W192=1)
                Wo192OnEvent(name, arg);
                return;
            case "w189_cfg":         // WO-189: mp_profile_mirror, mp_cutscene_release, mp_positioning_bound
            case "w189_test":        // WO-189: harness-only (KCDMP_TEST_W189=1)
                Wo189OnEvent(name, arg);
                return;
            case "w184_cfg":         // WO-184: mp_save_on_leave, mp_save_recover, mp_partner_saved
            case "w184_status":      // WO-184: mp_save_status
            case "w184_test":        // WO-184: harness-only (KCDMP_TEST_W184=1)
                Wo184OnEvent(name, arg);
                return;
            case "w177_load_quiet":  // WO-177 A5: the Lua's answer to "may a load start" (ok | fight | hit)
            case "w177_status":      // WO-177: mp_w177_status
            case "w177_calm_cfg":    // WO-177 B3: mp_tool_swing
            case "w177_calm":        // WO-177 B3 (host): the NPCs near a figure that are not in a fight
            case "w177_corpse_ask":  // WO-177 B2 (joiner): dead copies near him, asked of the host
            case "w177_corpse_ans":  // WO-177 B2 (host): "<peer> <npc=v ...>" -- the answer to a joiner
            case "w177_corpse_gone": // WO-177 B2 (host): "<npc=2 ...>" -- a corpse of the host's world went
                Wo177OnEvent(name, arg);
                return;
            case "w178_save":        // WO-178 Part 0: a save the mod asks for -- the schnapps way (the DLL's ManualSave, no item used)
            case "w178_cfg":         // WO-178: mp_world_autosave, mp_quicksave, mp_joiner_lock, mp_host_lock_answer, mp_fallback_*
            case "w178_qs_ask":      // WO-178 0.d (joiner): the quicksave key -> the host's game saves
            case "w178_qs_answer":   // WO-178 0.d (host): the answer to the asking joiner
            case "w178_stuck":       // WO-178 0.c: the draw probe could not free the weapons
            case "w178_status":      // WO-178: mp_w178_status
            case "w178_trace":       // WO-178 research: mp_w178_trace <secs>
                Wo178OnEvent(name, arg);
                return;
            case "w187_cfg":         // WO-187: mp_opp_logical, mp_opp_pin, mp_engage_intent, mp_anim_*, mp_fight_pos
            case "w187_status":      // WO-187: mp_w187_status
                Wo187OnEvent(name, arg);
                return;
            case "w190_cfg":         // WO-190: mp_anim_trace, mp_anim_idle_watch, mp_anim_standin_weapon, mp_copy_weapon_hold, mp_anim_requeue_gate, ...
            case "w190_status":      // WO-190: mp_w190_status
                Wo190OnEvent(name, arg);
                return;
            case string w201 when w201.StartsWith("w201_", StringComparison.Ordinal):   // WO-201: every event of its parts (Wo201OnEvent)
                Wo201OnEvent(name, arg);
                return;
            case string w202 when w202.StartsWith("w202_", StringComparison.Ordinal):   // WO-202: every event of its parts (Wo202OnEvent)
                Wo202OnEvent(name, arg);
                return;
            case string w204 when w204.StartsWith("w204_", StringComparison.Ordinal):   // WO-204: the switches and the status (Wo204OnEvent)
                Wo204OnEvent(name, arg);
                return;
            case string w207 when w207.StartsWith("w207_", StringComparison.Ordinal):   // WO-207: the vote icon's moment, the switches (Wo207OnEvent)
                Wo207OnEvent(name, arg);
                return;
            case string w208 when w208.StartsWith("w208_", StringComparison.Ordinal):   // WO-208: the switches and the status (Wo208OnEvent)
                Wo208OnEvent(name, arg);
                return;
            case string w209 when w209.StartsWith("w209_", StringComparison.Ordinal):   // WO-209: the switches and the status (Wo209OnEvent)
                Wo209OnEvent(name, arg);
                return;
            case string w210 when w210.StartsWith("w210_", StringComparison.Ordinal):   // WO-210: the switches and the status (Wo210OnEvent)
                Wo210OnEvent(name, arg);
                return;
            case string w211 when w211.StartsWith("w211_", StringComparison.Ordinal):   // WO-211: the switches, the hold's Leave, the flight, the status
                Wo211OnEvent(name, arg);
                return;
            case string w213 when w213.StartsWith("w213_", StringComparison.Ordinal):   // WO-213: the switches and the status
                Wo213OnEvent(name, arg);
                return;
            case string w214 when w214.StartsWith("w214_", StringComparison.Ordinal):   // WO-214: the switches, the status, F's hands
                Wo214OnEvent(name, arg);
                return;
            case string w215 when w215.StartsWith("w215_", StringComparison.Ordinal):   // WO-215: the switches, the status, A.0's probe and tuning
                Wo215OnEvent(name, arg);
                return;
            case string w216 when w216.StartsWith("w216_", StringComparison.Ordinal):   // WO-216: the switches and the status
                Wo216OnEvent(name, arg);
                return;
            case string w218 when w218.StartsWith("w218_", StringComparison.Ordinal):   // WO-218: the switches, the status, its parts' events
                Wo218OnEvent(name, arg);
                return;
            case string w222 when w222.StartsWith("w222_", StringComparison.Ordinal):   // WO-222: the switches, the status
                Wo222OnEvent(name, arg);
                return;
            case string w223 when w223.StartsWith("w223_", StringComparison.Ordinal):   // WO-223: the switches, the status, the attend sets
                Wo223OnEvent(name, arg);
                return;
            case string w224 when w224.StartsWith("w224_", StringComparison.Ordinal):   // WO-224: the switches, the status
                Wo224OnEvent(name, arg);
                return;
            case string w225 when w225.StartsWith("w225_", StringComparison.Ordinal):   // WO-225: the switches, the status
                Wo225OnEvent(name, arg);
                return;
            case string w228 when w228.StartsWith("w228_", StringComparison.Ordinal):   // WO-228: the switches, the status, the bench's verbs
                Wo228OnEvent(name, arg);
                return;
            case string w229 when w229.StartsWith("w229_", StringComparison.Ordinal):   // WO-229: the switches, the status, a body inside something
                Wo229OnEvent(name, arg);
                return;
            case string w230 when w230.StartsWith("w230_", StringComparison.Ordinal):   // WO-230: the switches, the status
                Wo230OnEvent(name, arg);
                return;
            case string w231 when w231.StartsWith("w231_", StringComparison.Ordinal):   // WO-231: the switches, the status
                Wo231OnEvent(name, arg);
                return;
            case string w232 when w232.StartsWith("w232_", StringComparison.Ordinal):   // WO-232: the switches, the status
                Wo232OnEvent(name, arg);
                return;
            case string w236 when w236.StartsWith("w236_", StringComparison.Ordinal):   // WO-236: the switches, the status
                Wo236OnEvent(name, arg);
                return;
            case string w233 when w233.StartsWith("w233_", StringComparison.Ordinal):   // WO-233: the switches, the status
                Wo233OnEvent(name, arg);
                return;
            case string w226 when w226.StartsWith("w226_", StringComparison.Ordinal):   // WO-226: the switches, the status
                Wo226OnEvent(name, arg);
                return;
            case string w221 when w221.StartsWith("w221_", StringComparison.Ordinal):   // WO-221: the switches, the status, its parts' events
                Wo221OnEvent(name, arg);
                return;
            case string w217 when w217.StartsWith("w217_", StringComparison.Ordinal):   // WO-217: the switches, the status, its parts' events
                Wo217OnEvent(name, arg);
                return;
            case "w206_cfg":         // WO-206 E: mp_epoch_check, mp_research_death_from_health
            case "w206_status":      // WO-206 E: mp_w206_status
                Wo206OnEvent(name, arg);
                return;
            case "w206_dead":        // WO-206 C/D: the digest's dead scan, mp_digest, mp_anim_probe (GameBridge.Wo206Digest.cs)
            case "w206_digest":
            case "w206_probe":
            case "w206_test":
                Wo206DigestOnEvent(name, arg);
                return;
            case string w203 when w203.StartsWith("w203", StringComparison.Ordinal):   // WO-203: every area's events (Wo203OnEvent)
                Wo203OnEvent(name, arg);
                return;
            case "w200_hostvals":    // WO-200 II.1/II.2 (host): its streamed NPCs' mount and stamina, what changed
            case "w200_cfg":         // WO-200: mp_s1_replay, mp_s1_route, mp_joiner_quiet_clocks, mp_joiner_no_puppet_quests, ... (Wo200Rules.SwitchNames)
            case "w200_status":      // WO-200: mp_w200_status
            case "w200_test":        // WO-200: the harness's reads and research verbs (read is always allowed)
            case "w200_qitems":      // WO-201 B16 (host): its Henry's quest-item counts -- never routed in 0.61.5 ("unknown game event": qitems_sent=0)
            case "w200_noise":       // WO-201 B17 (joiner): his noise the host's world must hear -- never routed in 0.61.5 either
                Wo200OnEvent(name, arg);
                return;
            case "w197_cfg":         // WO-197: mp_anim_recoil, mp_anim_paired, mp_anim_clinch, mp_anim_knockout, mp_copy_guard_engine, Part C's mp_anim_<category>
            case "w197_status":      // WO-197: mp_w197_status
            case "w197_check":       // WO-197: mp_w197_check (live checks)
                Wo197OnEvent(name, arg);
                return;
            case "w166_talkstate":   // WO-166 T3: a talk that never started -- the copy's facts
            case "w166_talk":        // WO-166 T4: a talk refused, the host's NPC busy
            case "w166_cfg":         // WO-166: mp_copy_strikes / mp_snap_fix / the C1 lever
            case "w166_wx":          // WO-166 W1: the host's rain
                Wo166OnEvent(name, arg);
                return;
            case "w167_cfg":         // WO-167: mp_scene_release / mp_talk_fallback
            case "w167_clear":       // WO-167 T2: a copy the host used that showed a combat state: the WO-132 engagement lets go
            case "w167_standin":     // WO-167 C1: a stand-in body was spawned (its walk pulse once bound)
            case "w167_ftpick":      // WO-167 FT2: a pick on this player's travel map
            case "w167_fault":       // WO-167: the mod's half of a feature faulted (the standing rule)
                Wo167OnEvent(name, arg);
                return;
            case "w172_dead":        // WO-172 C1: the mod applied the host's death to this copy
            case "w172_alive":       // WO-172 C1: it reads alive again (a reload)
            case "w172_mount":       // WO-172 R1: this player's own IsMounted
            case "w173_cfg":         // WO-173: mp_real_hits
            case "w173_status":
                Wo173OnEvent(name, arg);
                return;
            case "w172_cfg":         // WO-172: mp_dead_wins / mp_ride_repair
                Wo172OnEvent(name, arg);
                return;
            case "w163_hostile":     // WO-163 A7: the host's 5 s judge asks the engine whether the victim is in a skirmish fight with the host
            case "w163_probe":       // WO-163 Stage B: mp_w163_probe (the maintainer present; reads and the P6 / P8 levers)
                Wo163OnEvent(name, arg);
                return;
        }

        var interactions = Interactions;
        if (interactions is null) return;

        switch (name)
        {
            case "invite_accept":
                Console.WriteLine("[interaction] player accepted");
                _ = interactions.RespondAsync(true);
                break;

            case "invite_decline":
                Console.WriteLine("[interaction] player declined");
                _ = interactions.RespondAsync(false);
                break;

            case "ghost_hit":
            {
                // WO-28 Flow B: "<ghostId> <healthLoss>". The mod samples each
                // ghost's local health in KCD2MP_InterpTick and reports drops
                // -- it only samples at all while this client holds damage
                // authority, so reaching here already implies the host-only
                // gate, which SendPlayerHitAsync then checks again anyway.
                //
                // Stamina is deliberately absent: there is no confirmed Lua
                // stamina binding on this build, and inventing a number here
                // would drain a real player's stamina on a guess.
                var bits = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (bits.Length < 2
                    || !byte.TryParse(bits[0], out byte hitGhostId)
                    || !float.TryParse(bits[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float loss))
                {
                    Console.WriteLine($"[playerhit] malformed ghost_hit '{arg}'");
                    break;
                }
                var send = _sendPlayerHit;
                if (send is null) break;
                // WO-132: the sampler sees every drop, a bleed tick too. With the
                // DLL's hit watch armed the real hits come from the hit chokepoint
                // (0x9A); otherwise only a drop of 1 hp or more outside a down.
                if (!Wo132AllowGhostHit(hitGhostId, loss)) break;
                _ = Wo161SendHitAsync(hitGhostId, loss, 0f, "", false)   // WO-161: the sampler names no attacker: a verdict with the NoAttacker flag
                    .ContinueWith(_ => Wo131RestoreAvatarAsync(hitGhostId), TaskScheduler.Default);   // WO-131 1e
                break;
            }

            case "npc_resync_request":
                // WO-102 Phase 6: mp_resync_npcs from the console.
                _ = RequestNpcResyncAsync(NpcResyncReason.Manual, _resyncStream, CancellationToken.None);
                break;

            case "npc_target":
            {
                // WO-102 Phase 5: "<name>" or "-" from the puppet tick -- the
                // owned NPC this player is facing, for the request channel.
                string tgt = arg.Trim();
                if (tgt == "-" || tgt.Length == 0) { _npcTarget = null; break; }
                if (!NpcNamePattern.IsMatch(tgt) || tgt.Length > NpcRequestPayload.MaxNameLen)
                {
                    Console.WriteLine($"[request] rejected npc_target '{arg}' (not an authored entity name)");
                    break;
                }
                _npcTarget = tgt;
                break;
            }

            case "npc_death":
            {
                // WO-86: "<npcName> <hp> <source>" from the mod's death
                // observer -- a world NPC this client saw ALIVE and now reads
                // as actor:IsDead() in this world, not announced yet by the
                // DLL's FATAL hit (which is frame-accurate but only fires for
                // hits the DLL's sampler attributed to this client). Any
                // client may report a death it observed, like damage: no
                // authority gate. Travels as a zero-delta 0x30 with the FATAL
                // bit; the receiver's ApplyDeath is idempotent.
                var dp = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (dp.Length < 1 || !NpcNamePattern.IsMatch(dp[0]) || dp[0].Length > Protocol.MaxNpcNameLen)
                {
                    Console.WriteLine($"[npcdeath] malformed npc_death '{arg}'");
                    break;
                }
                string deadName = dp[0];
                string deadHp   = dp.Length > 1 ? dp[1] : "?";
                string deadSrc  = dp.Length > 2 ? dp[2] : "lua";
                if (Wo131BlockLocalDeath(deadName)) break;   // WO-131 1c: the host decides deaths
                var sendDeath = _sendNpcDeath;
                if (sendDeath is null) break;
                if (W206ResearchDeathFromHealth)
                {
                    // WO-206 (the C3 twin, KCDMP_TEST_W206=1 only): the pre-WO-202 path -- the observer's health reading decides, no soul read
                    if (!Wo206Rules.DeathAnnounced(true, null, deadHp)) { Console.WriteLine($"WO206-RESEARCH npc={deadName} NOT announced: hp={deadHp} is not a death by health"); break; }
                    Console.WriteLine($"WO206-RESEARCH npc={deadName} announced from health (hp={deadHp}, seen by {deadSrc}) -- the soul is not asked (research switch)");
                    _ = sendDeath(deadName);
                    break;
                }
                if (W202("death_engine_only")) { _ = Wo202AnnounceDeathAsync(deadName, deadHp, deadSrc, sendDeath); break; }   // WO-202 II.3
                Console.WriteLine($"[npcdeath] out: mod observed '{deadName}' die locally (hp={deadHp}, seen by {deadSrc}) -- sending FATAL{CatchupTag()}");
                _ = sendDeath(deadName)
                    .ContinueWith(t =>
                    {
                        if (t.IsFaulted)
                            Console.WriteLine($"[npcdeath] FATAL for '{deadName}' not sent: {t.Exception?.GetBaseException().Message}");
                    }, TaskScheduler.Default);
                break;
            }

            case "npc_track": Wo138OnTrackLine(arg); break;    // WO-138: the rescan set for the DLL's sender
            case "w138_cfg": Wo138OnCfgLine(arg); break;       // WO-138: the sender's settings
            case "w138_dialog": Wo138OnDialogLine(arg); break; // WO-138: the host's dialogue edge (a pause reason)
            case "w144_clock": Wo144OnClockLine(arg); break;   // WO-144 3.3: this world's clock stands / runs
            case "w144_avatar": _ = Wo144OnAvatarKeyAsync(arg); break;   // WO-144 2.1: which soul is the live avatar's
            case "w138": Wo138OnModLine(arg); break;           // WO-138: mp_w138_native / mp_w138_levers / mp_w138_status

            case "npc_state":
            case "npc_drag":
            case "npc_claim":
            {
                // NPC sync (WO-32): "<name> <x> <y> <z> <rotZ> <health> [flags]"
                // from KCD2MP_NpcSyncTick. npc_state is the world authority's
                // ambient 30 m stream; npc_drag (WO-39 Phase 2) is the drag
                // sensor's manipulated-body stream, allowed from ANY client --
                // sending it is how a body is claimed; the relay arbitrates.
                // npc_claim (WO-60) is a non-authority's proximity stream for
                // NPCs near ITS player: same payload, same claim-by-sending
                // rule, so it rides the same asClaim send path as npc_drag.
                var f = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (f.Length < 6
                    || !float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float nsx)
                    || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float nsy)
                    || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float nsz)
                    || !float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float nsrot)
                    || !float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float nshp))
                {
                    Console.WriteLine($"[npcsync] malformed {name} '{arg}'");
                    break;
                }
                byte nsflags = f.Length > 6 && byte.TryParse(f[6], out byte nf) ? nf : (byte)0;
                if (name == "npc_state" && Wo138DropLuaLine(nsflags)) break;   // WO-138: the DLL streams (a resync passes)
                var sendNpc = name == "npc_state" ? _sendNpcState : _sendNpcDrag;
                if (sendNpc is null) break;
                if (name == "npc_state") lock (_requestsIn) _ownedNpcSeenUtc[f[0]] = DateTime.UtcNow;   // WO-102 Phase 5
                _ = sendNpc(f[0], nsx, nsy, nsz, nsrot, nshp, nsflags);
                if (name == "npc_claim") _stats.NpcClaimOut++; else if (name == "npc_drag") _stats.NpcDragOut++;   // WO-98; WO-110 Phase 6: NpcStateOut is counted in SendNpcStateAsync after the write, not here at the hand-off
                break;
            }

            case "horse_info":
            {
                // Horse identity (WO-38 Phase 5): "<entityName>" from the
                // riding check, "-" for dismounted or an unreadable mount.
                // Validated exactly like NPC names -- it is the same kind of
                // authored entity name and crosses the same trust boundary.
                string horseName = arg.Trim();
                if (horseName == "-") horseName = "";
                if (horseName.Length > 0 && (!NpcNamePattern.IsMatch(horseName) || horseName.Length > Protocol.MaxHorseNameLen))
                {
                    Console.WriteLine($"[horse] rejected mount name '{arg}' (not an authored entity name)");
                    break;
                }
                var sendHorse = _sendHorseInfo;
                if (sendHorse is null) break;
                _ = sendHorse(horseName);
                break;
            }

            case "bed_near":
                // WO-39 Phase 8: BedTrigger proximity transitions from the
                // mod's 1 Hz poll. Held, not acted on -- OnLocalSkipTime reads
                // it when a skip marker arrives.
                _nearBed = arg.Trim() == "1";
                Console.WriteLine($"[timeskip] player is {(_nearBed ? "at a bed" : "away from beds")}");
                break;

            case "combat":
            {
                // Combat visibility (WO-39 Phase 1): "draw", "sheathe",
                // "swing", "block" from the mod's drawn-state poll and
                // OnAction hook. Unknown words are dropped here so a future
                // pak can emit new ones without crashing an old agent.
                byte? evt = arg.Trim() switch
                {
                    "draw"    => Protocol.CombatEventWeaponDrawn,
                    "sheathe" => Protocol.CombatEventWeaponSheathed,
                    "swing"   => Protocol.CombatEventSwing,
                    "block"   => Protocol.CombatEventBlock,
                    _         => null,
                };
                if (evt is null)
                {
                    Console.WriteLine($"[combatviz] unknown combat event '{arg}' ignored");
                    break;
                }
                var sendCombat = _sendCombatEvent;
                if (sendCombat is null) break;
                // WO-121: the DLL captures the committed attack row (v8 Attack);
                // the press-time Lua cue would make the peer swing twice.
                if (evt.Value == Protocol.CombatEventSwing && _dllAttackCapture && _avatarCombat) break;
                ushort swingSid = evt.Value == Protocol.CombatEventSwing ? (ushort)(++_stats.SwingsSent) : (ushort)0;
                _ = sendCombat(evt.Value, swingSid);
                if (evt.Value == Protocol.CombatEventSwing)
                    Console.WriteLine($"MP-SWING hop=sent sid={swingSid}");   // WO-98 Phase 6 / WO-99 Phase 4: sid is on the wire
                break;
            }

            case "item_drop":
            {
                // Dropped-item sync (WO-48):
                // "<classGuid> <amount> <health> <x> <y> <z> <entityName>"
                // from the mod's drop detector. The agent mints the dropId
                // here (random nonzero -- a player-dropped item has no
                // authored identity) and hands it straight back to the mod so
                // both sides key the same drop the same way. entityName is
                // engine-generated; validated like every name that crosses
                // back into a Lua string literal.
                var df = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (df.Length < 7
                    || !Guid.TryParse(df[0], out Guid dropClass)
                    || !ushort.TryParse(df[1], out ushort dropAmount)
                    || !float.TryParse(df[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float dropHealth)
                    || !float.TryParse(df[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float dropX)
                    || !float.TryParse(df[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float dropY)
                    || !float.TryParse(df[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float dropZ)
                    || !NpcNamePattern.IsMatch(df[6]))
                {
                    Console.WriteLine($"[itemsync] malformed item_drop '{arg}'");
                    break;
                }
                var sendDrop = _sendItemDrop;
                if (sendDrop is null) break;
                uint dropId;
                var dropPayload = BuildItemDropPayload(0, dropClass, dropAmount, dropHealth, dropX, dropY, dropZ);
                do { dropId = (uint)Random.Shared.Next(1, int.MaxValue); }
                while (!_myOpenDrops.TryAdd(dropId, dropPayload));
                BinaryPrimitives.WriteUInt32LittleEndian(dropPayload, dropId);
                Console.WriteLine($"[itemsync] local drop {dropId}: {dropClass} x{dropAmount} at {dropX:F1},{dropY:F1},{dropZ:F1}");
                _ = sendDrop(dropPayload);
                // The dropId travels to Lua as a STRING: the stripped Lua 5.1
                // floats lose integer precision above 2^24 (the WO-46 ghostid
                // lesson) and a random 31-bit id usually exceeds that.
                _ = ExecLuaAsync($"if KCD2MP_ItemDropRegistered then KCD2MP_ItemDropRegistered(\"{dropId}\",\"{df[6]}\") end");
                break;
            }

            case "item_claim":
            {
                // "<dropId>" -- the mod's watcher saw a tracked drop's entity
                // vanish without the mod itself removing it: something in this
                // world (normally the local player) took it. The relay's echo
                // (ItemClaimDown) is what settles who actually won.
                if (!uint.TryParse(arg.Trim(), out uint claimDropId) || claimDropId == 0)
                {
                    Console.WriteLine($"[itemsync] malformed item_claim '{arg}'");
                    break;
                }
                var sendClaim = _sendItemClaim;
                if (sendClaim is null) break;
                _ = sendClaim(claimDropId);
                break;
            }

            case "appearance_sync":
                // mp_sync_appearance (WO-9): the honest floor. Forces the next
                // poll tick to send regardless of whether the equipped set
                // actually changed, so a tester never has to wait out the poll
                // interval or the heartbeat to demo or fix a desync.
                Console.WriteLine("[appearance] manual resync requested");
                _forceAppearanceResync = true;
                break;

            case "slow_time_toggle":
                // mp_slow_time (WO-11): the honest floor for pause detection,
                // same idea as mp_sync_appearance above. Automatic detection
                // only covers the four states confirmed live (menu,
                // inventory, skip-time, Rendered cutscenes -- WO-80) --
                // dialogs, a tutorial popup or photo mode were never
                // confirmed to emit a usable log marker, so this lets a player
                // manually declare "I'm effectively unavailable" regardless
                // of why. Toggles rather than a one-shot, since Lua has no
                // way to know the current state; OR'd with automatic
                // detection in SendPauseIfChangedAsync, so this never turns
                // OFF a pause that automatic detection still considers active.
                _localManualPaused = !_localManualPaused;
                Console.WriteLine($"[pause] manual override -> {(_localManualPaused ? "paused" : "cleared")}");
                _ = ExecLuaAsync($"if KCD2MP_ShowInteractionMsg then KCD2MP_ShowInteractionMsg(\"{(_localManualPaused ? "Slow-time: broadcasting paused" : "Slow-time: override cleared")}\") end");
                _ = _sendPauseIfChanged?.Invoke();
                break;

            case "invite_send":
            {
                // "<ghostId> <kind> [wagerAmount]" — Lua picks the target
                // because it has the ghost positions; we only know relay ids.
                // wagerAmount (WO-33) is dice-only and optional, groschen, from
                // KCD2MP.dice.wagerAmount; Lua already checked its own balance
                // before emitting this, so no re-check happens here.
                var parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 1 || !byte.TryParse(parts[0], out byte targetId))
                {
                    Console.WriteLine($"[interaction] malformed invite_send '{arg}'");
                    break;
                }
                var kind = parts.Length > 1 && parts[1].Equals("duel", StringComparison.OrdinalIgnoreCase)
                    ? InteractionKind.Duel
                    : InteractionKind.Dice;

                byte[]? config = null;
                if (kind == InteractionKind.Dice)
                {
                    int wager = parts.Length > 2 && int.TryParse(parts[2], out int w) ? w : 0;
                    config = new byte[10];
                    BinaryPrimitives.WriteUInt16LittleEndian(config, (ushort)Protocol.DefaultDiceTargetScore);
                    BinaryPrimitives.WriteInt32LittleEndian(config.AsSpan(6), wager);
                }

                Console.WriteLine($"[interaction] inviting ghost {targetId} to {kind}"
                    + (config is not null ? $" (wager {BinaryPrimitives.ReadInt32LittleEndian(config.AsSpan(6))})" : ""));
                _ = interactions.InviteAsync(targetId, kind, config);
                break;
            }

            case "dice_intent":
            {
                // The in-game board asked for something (WO-6). Before this the
                // only way to send an intent was the launcher window over IPC;
                // now the game itself is the input surface, so intents ride the
                // same log-tail event channel invite_accept already uses.
                //
                // Nothing here validates the request: the relay owns the
                // FarkleGame and answers with a snapshot or a DiceError. Sending
                // an illegal intent is safe by design.
                var dice = Dice;
                var session = interactions.Current;
                if (dice is null || session is null || session.Kind != InteractionKind.Dice)
                {
                    Console.WriteLine("[dice] ignoring intent with no dice session in play");
                    break;
                }

                var bits = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var verb = bits.Length > 0 ? bits[0].ToLowerInvariant() : "";
                switch (verb)
                {
                    case "roll":    _ = dice.RollAsync(session.SessionId); break;
                    case "bank":    _ = dice.BankAsync(session.SessionId); break;
                    case "forfeit": _ = dice.ForfeitAsync(session.SessionId); break;
                    case "keep":
                        // "keep <mask>" -- a 6-bit selection over the snapshot's
                        // FreeFaces, built by the board from the player's marks.
                        if (bits.Length > 1 && byte.TryParse(bits[1], out byte mask))
                            _ = dice.KeepAsync(session.SessionId, mask);
                        else
                            Console.WriteLine($"[dice] malformed keep mask '{arg}'");
                        break;
                    default:
                        Console.WriteLine($"[dice] unknown intent '{arg}'");
                        break;
                }
                break;
            }

            default:
                Console.WriteLine($"[event] ignoring unknown game event '{name}'");
                break;
        }
    }

    // -------------------------------------------------------------------------
    // WO-17 reactive aggro
    //
    // The toggle (mp_enable_aggro, above) only gates whether this machinery
    // runs at all. What actually attaches/detaches a ghost's faction is
    // combat itself: a ghost keeps the mod's original invisible-to-NPCs
    // behaviour right up until it lands a hit, or a hit lands on it, exactly
    // like Henry -- not a standing "this player is a bandit" flag. This is
    // deliberately a coarser proxy than the game's own crime/witness system
    // (out of scope, ties into private per-player reputation), but it is
    // driven by real combat events already flowing through this class, not a
    // guess.
    // -------------------------------------------------------------------------

    /// <summary>
    /// Resolves and caches a ghost's own Soul.Guid. Returns null (and caches
    /// nothing) while the ghost is not yet a real soul the game will answer
    /// for -- a normal, transient state right after spawn.
    /// </summary>
    private async Task<Guid?> ResolveGhostSoulGuidAsync(byte ghostId, CancellationToken ct)
    {
        if (_ghostSoulGuidCache.TryGetValue(ghostId, out var cached)) return cached;

        var guid = await _transport.ReadGhostSoulGuidAsync($"kcd2mp_{ghostId}", ct);
        if (guid is { } g) _ghostSoulGuidCache[ghostId] = g;
        return guid;
    }

    /// <summary>
    /// Marks a ghost as currently "in a fight" -- attaches it to the hostile
    /// faction if it was not already attached, and always refreshes the hold
    /// timer so a sustained fight does not flap attach/detach every sweep.
    /// No-op, silently, when aggro is disabled: every caller of this can stay
    /// unconditional, keeping the toggle-off path simple to audit.
    /// </summary>
    private async Task TriggerReactiveAggroAsync(byte ghostId, CancellationToken ct)
    {
        if (!_aggroEnabled) return;

        bool wasHeld = _ghostHostileUntilUtc.ContainsKey(ghostId);
        _ghostHostileUntilUtc[ghostId] = DateTime.UtcNow + AggroHoldDuration;
        if (wasHeld) return; // already attached; just refreshed the hold

        var guid = await ResolveGhostSoulGuidAsync(ghostId, ct);
        if (guid is null)
        {
            Console.WriteLine($"[aggro] ghost {ghostId} has no resolvable soul yet; not attaching");
            _ghostHostileUntilUtc.TryRemove(ghostId, out _);
            return;
        }

        bool ok = await _combat.SetFactionHostileAsync(guid.Value, hostile: true, ct);
        Console.WriteLine($"[aggro] ghost {ghostId} attached to hostile faction: {ok}");
        if (!ok) _ghostHostileUntilUtc.TryRemove(ghostId, out _); // failed -- nothing to detach later
    }

    /// <summary>
    /// WO-68: apply or remove the seven civic-isolation script contexts on one
    /// ghost, through the DLL (pipe 0x07). The soul Guid is read fresh every
    /// time rather than cached: a ghost's own Soul.Guid is minted per spawn
    /// (WO-39/WO-40 -- per-save Guids are field-confirmed unstable), and this
    /// runs once per spawn or per toggle, not on any hot path.
    ///
    /// Ghost ids are strings here, not the byte ids <see cref="_ghostSoulGuidCache"/>
    /// uses, so the locally-spawned test ghost ("test_ghost") is covered too.
    ///
    /// Never throws into its caller: every failure is a log line. A ghost that
    /// cannot be isolated is still a ghost.
    /// </summary>
    private async Task IsolateGhostAsync(string ghostId, bool on, CancellationToken ct)
    {
        try
        {
            Guid? guid = null;
            try { guid = await _transport.ReadGhostSoulGuidAsync($"kcd2mp_{ghostId}", ct); }
            catch (Exception ex) { Console.WriteLine($"[isolate] ghost {ghostId} guid read failed: {ex.Message}"); }

            if (guid is null)
            {
                Console.WriteLine($"[isolate] ghost {ghostId}: no soul guid yet -- contexts not "
                                + (on ? "applied" : "removed") + " (next spawn retries)");
                if (on) await ExecLuaAsync($"if KCD2MP_W154AvatarIdentity then KCD2MP_W154AvatarIdentity(\"{ghostId}\", false) end");   // WO-154 2: fail closed
                return;
            }

            bool ok = await _combat.GhostIsolateAsync(guid.Value, on, ct);
            Console.WriteLine($"[isolate] ghost {ghostId} contexts {(on ? "applied" : "removed")}: {ok}"
                            + (ok ? "" : " -- see the SCTX lines in kcdmp-native.log"));
            // WO-154 2: an avatar without its native protections has its brain paused until it has them (fail closed)
            if (on) await ExecLuaAsync($"if KCD2MP_W154AvatarIdentity then KCD2MP_W154AvatarIdentity(\"{ghostId}\", {B(ok)}) end");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[isolate] ghost {ghostId} failed: {ex.Message}");
        }
    }

    /// <summary>Detaches one ghost back to its pre-attach orphan state.</summary>
    private async Task DetachGhostAggroAsync(byte ghostId, CancellationToken ct)
    {
        _ghostHostileUntilUtc.TryRemove(ghostId, out _);
        if (!_ghostSoulGuidCache.TryGetValue(ghostId, out var guid)) return;
        try
        {
            bool ok = await _combat.SetFactionHostileAsync(guid, hostile: false, ct);
            Console.WriteLine($"[aggro] ghost {ghostId} detached from hostile faction: {ok}");
        }
        catch (Exception ex) { Console.WriteLine($"[aggro] detach failed: {ex.Message}"); }
    }

    /// <summary>
    /// Called on a slow cadence from the main tick loop. Cheap when nothing
    /// is attached (one dictionary scan, no I/O) -- only a ghost whose hold
    /// timer has actually expired triggers a pipe round trip.
    /// </summary>
    private async Task SweepAggroCooldownsAsync(CancellationToken ct)
    {
        if (_ghostHostileUntilUtc.IsEmpty) return;
        var now = DateTime.UtcNow;
        foreach (var (ghostId, until) in _ghostHostileUntilUtc)
        {
            if (until > now) continue;
            await DetachGhostAggroAsync(ghostId, ct);
        }
    }

    /// <summary>
    /// Reports session lifecycle to the console and to the game.
    ///
    /// Kept separate from <see cref="InteractionClient"/> so that class stays a
    /// pure protocol layer: presentation is queued as Lua and rides the batch
    /// like any other outbound call.
    /// </summary>
    private void WireInteractionFeedback(InteractionClient interactions)
    {
        interactions.InviteReceived += invite =>
        {
            string who = _ghostNames.TryGetValue(invite.FromGhostId, out var n) ? n : $"player {invite.FromGhostId}";
            Console.WriteLine($"[interaction] {who} invites you to {invite.Kind} (session {invite.SessionId})");

            // Every kind now prompts in game. Dice used to be excluded here
            // because its UI lived in the launcher window; that window is
            // retired (WO-6), so there is no longer anywhere else for a dice
            // invite to appear.
            //
            // invite.WagerAmount (WO-33) rides along so the prompt can show
            // the stake before the player decides -- KCD2MP_AcceptInvite
            // checks it against Inventory.GetMoney() before responding.
            _ = ExecLuaAsync($"if KCD2MP_ShowInvite then KCD2MP_ShowInvite({invite.SessionId},\"{Escape(who)}\",\"{invite.Kind}\",{invite.WagerAmount}) end");
        };

        interactions.SessionStarted += session =>
        {
            Console.WriteLine($"[interaction] {session.Kind} session {session.SessionId} started as {session.Role}");
            _ = ExecLuaAsync($"if KCD2MP_HideInvite then KCD2MP_HideInvite() end");

            if (session.Kind == InteractionKind.Dice)
            {
                // Open the board now so the panel is already on screen when the
                // first snapshot lands, rather than popping in with it. Role and
                // peer name are session facts and are not carried on DiceState;
                // the target score arrives with the first snapshot and corrects
                // the placeholder.
                string peer = _ghostNames.TryGetValue(session.PeerGhostId, out var pn) ? pn : "opponent";
                _ = ExecLuaAsync($"if KCD2MP_DiceOpen then KCD2MP_DiceOpen({(byte)session.Role},\"{Escape(peer)}\",0) end");
            }
        };

        interactions.SessionEnded += (sid, reason) =>
        {
            Console.WriteLine($"[interaction] session {sid} ended: {reason}");
            _ = ExecLuaAsync($"if KCD2MP_HideInvite then KCD2MP_HideInvite() end");
            _ = ExecLuaAsync($"if KCD2MP_ShowInteractionMsg then KCD2MP_ShowInteractionMsg(\"{reason}\") end");

            // Harmless no-ops if this wasn't a dice session. DiceEnd already
            // ran for a match that finished normally, so this is what closes the
            // board after a decline, a timeout or a peer disconnect.
            _ = ExecLuaAsync("if KCD2MP_ShowDiceTurn then KCD2MP_ShowDiceTurn(nil) end");
            _ = ExecLuaAsync("if KCD2MP_DiceClose then KCD2MP_DiceClose() end");
        };
    }

    /// <summary>
    /// Feeds the in-game dice board (WO-6).
    ///
    /// This replaced a one-line "whose turn" hint: the launcher's DiceWindow was
    /// the dice UI until WO-6 retired it, and the board drawn by kdcmp.lua is
    /// now the whole presentation. What changed is only how much of the snapshot
    /// gets forwarded -- this class still holds no dice state of its own and
    /// still never decides anything, exactly as before.
    ///
    /// Cost per update: one queued Lua statement of roughly 90 bytes, batched
    /// onto the same ExecuteString flush ghost positions already ride. A Farkle
    /// turn produces a handful of snapshots, so at 2-4 players this is far below
    /// the noise floor of the position stream (50 Hz per ghost).
    /// </summary>
    private void WireDiceFeedback(DiceClient dice, InteractionClient interactions)
    {
        dice.StateChanged += snapshot =>
        {
            var session = interactions.Current;
            if (session is null || session.Kind != InteractionKind.Dice) return;

            // Faces go over as CSV rather than a Lua table literal: it keeps the
            // statement short for the batcher and the Lua side parses it with one
            // gmatch. Empty string means no dice in that row.
            string free   = string.Join(",", snapshot.FreeFaces);
            string kept   = string.Join(",", snapshot.KeptFaces);
            string busted = string.Join(",", snapshot.BustedFaces);

            _ = ExecLuaAsync(
                $"if KCD2MP_DiceState then KCD2MP_DiceState({snapshot.CurrentPlayerRole}," +
                $"{snapshot.ScoreInitiator},{snapshot.ScoreAcceptor},{snapshot.TurnTotal}," +
                $"{snapshot.TargetScore},{(byte)snapshot.Phase},\"{free}\",\"{kept}\",\"{busted}\") end");
        };

        dice.IntentRejected += rejection =>
        {
            // The relay refused something this player asked for. The board says
            // why and shakes; state is unchanged, so nothing else to do.
            Console.WriteLine($"[dice] intent rejected: {rejection.Reason}");
            _ = ExecLuaAsync($"if KCD2MP_DiceError then KCD2MP_DiceError(\"{Escape(Humanise(rejection.Reason))}\") end");
        };

        dice.MatchEnded += result =>
        {
            _ = ExecLuaAsync("if KCD2MP_ShowDiceTurn then KCD2MP_ShowDiceTurn(nil) end");

            var session = interactions.Current;
            bool won = session is not null
                && ((session.Role == SessionRole.Initiator && result.Outcome == DiceOutcome.InitiatorWon)
                 || (session.Role == SessionRole.Acceptor  && result.Outcome == DiceOutcome.AcceptorWon));

            // result.WagerAmount (WO-33) is echoed by the relay on the DiceEnd
            // packet itself -- see Protocol.cs's note on why that, not a
            // remembered value, is what a client applies. KCD2MP_DiceEnd is
            // reached only for a match that ran to a clean conclusion: a
            // mid-match disconnect fires SessionEnded instead (below), which
            // never calls this, so a dropped connection can never debit or
            // credit either side.
            _ = ExecLuaAsync(
                $"if KCD2MP_DiceEnd then KCD2MP_DiceEnd(\"{(won ? "win" : "lose")}\"," +
                $"{result.ScoreInitiator},{result.ScoreAcceptor},{result.WagerAmount}) end");
        };
    }

    /// <summary>
    /// A reject reason in words the board can show. Kept here rather than in
    /// <see cref="DiceClient"/> so that class stays presentation-free.
    /// </summary>
    private static string Humanise(DiceRejectReason reason) => reason switch
    {
        DiceRejectReason.NotYourTurn          => "not thy turn",
        DiceRejectReason.WrongPhase           => "not now",
        DiceRejectReason.EmptyKeep            => "set aside at least one die",
        DiceRejectReason.KeepIndexOutOfRange  => "no such die",
        DiceRejectReason.InvalidKeepSelection => "those dice score nothing",
        DiceRejectReason.NothingToBank        => "nothing to bank",
        DiceRejectReason.GameAlreadyOver      => "the match is done",
        _                                     => "not allowed",
    };

    /// <summary>Escapes a string for embedding in a double-quoted Lua literal.</summary>
    private static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    /// <summary>
    /// Queues a Lua statement. The transport batches it; the tick loop flushes.
    /// Returning without a round trip is the point -- the receive loop can take
    /// a burst of ghost updates without blocking on HTTP for each one.
    /// </summary>
    /// <summary>
    /// WO-110 Phase 6: the mod's console-state mirrors (agent-side gates that
    /// follow a console flip in Lua). Handled whether or not an interaction
    /// session exists -- see OnGameEvent.
    /// </summary>
    private void HandleStateMirrorEvent(string name, string arg)
    {
        switch (name)
        {
            case "wo121_cfg":
                Wo121OnCfgEvent(arg);
                break;
            case "wo122_cfg":
                Wo122OnCfgEvent(arg);
                break;
            case "wo123_cfg":
                Wo123OnCfgEvent(arg);
                break;
            case "respawn_toggle":
                // WO-113: mp_respawn on|off. The policy is native; the DLL
                // keeps its own copy (it outlives an agent restart), so this
                // only forwards the flip -- nothing is sent at agent startup.
                {
                    bool on = arg.Equals("on", StringComparison.OrdinalIgnoreCase);
                    Console.WriteLine($"[respawn] mp_respawn {(on ? "on" : "off")} -> DLL");
                    _ = Task.Run(async () =>
                    {
                        bool ok = false;
                        try { ok = await _combat.SetRespawnAsync(on); } catch { }
                        Console.WriteLine($"[respawn] DLL {(ok ? "took" : "did NOT take")} mp_respawn {(on ? "on" : "off")}");
                    });
                }
                break;
            case "aggro_toggle":
                // mp_enable_aggro on|off (WO-17): the real, always-available
                // toggle Phase B agreed on. Decided locally, per player -- it
                // only changes how THIS client's world treats an incoming
                // ghost, so it needs no session invite/agreement the way dice
                // does. Off means every damage event below is a no-op, which
                // is what keeps the default (never-toggled) path byte-for-
                // byte identical to pre-WO-17 behaviour.
                _aggroEnabled = arg.Equals("on", StringComparison.OrdinalIgnoreCase);
                Console.WriteLine($"[aggro] {(_aggroEnabled ? "enabled" : "disabled")}");
                if (!_aggroEnabled)
                {
                    // Turning it off mid-fight must not leave a ghost stuck
                    // hostile forever with nothing left to detach it.
                    foreach (var id in _ghostHostileUntilUtc.Keys.ToArray())
                        _ = DetachGhostAggroAsync(id, CancellationToken.None);
                }
                break;
            case "npc_deathsync":
                // WO-86: mp_npc_deathsync on|off, mirrored here because the
                // inbound death apply runs in the agent (Lua writes are inert)
                // and the agent cannot read the mod's toggle back.
                _npcDeathSyncEnabled = !arg.Equals("off", StringComparison.OrdinalIgnoreCase);
                Console.WriteLine($"[npcdeath] mp_npc_deathsync {(_npcDeathSyncEnabled ? "on" : "off")} -- inbound NPC deaths will {(_npcDeathSyncEnabled ? "" : "NOT ")}be applied here");
                break;
            case "authority_radius":
            {
                // WO-102.5 Phase 3: #KCD2MP_SetAuthorityRadius announces its
                // new value here so the native scan's own radius (agent-side,
                // NpcScanTickAsync) does not silently stay capped at the old
                // number -- Lua's fallback path (System.GetEntitiesInSphere)
                // already reads the mod's own config directly and needs no
                // mirror.
                if (float.TryParse(arg, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var radiusM) && radiusM > 0)
                {
                    _npcScanRadiusM = radiusM;
                    Console.WriteLine(FormattableString.Invariant($"[npcscan] authority radius set to {radiusM:F1}m"));
                }
                else
                {
                    Console.WriteLine($"[npcscan] ignored malformed authority_radius '{arg}'");
                }
                break;
            }
            case "npc_track_max":
            {
                // WO-110 R3: mp_npc_track_max <n> in the mod -- the push cap
                // is Lua-owned like authority_radius and announced the same way.
                if (int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cap))
                {
                    _npcTrackMax = Math.Clamp(cap, NpcTrackMaxFloor, NpcTrackMaxCeiling);
                    Console.WriteLine(FormattableString.Invariant($"[npcscan] track cap set to {_npcTrackMax} (asked {cap})"));
                }
                else Console.WriteLine($"[npcscan] ignored malformed npc_track_max '{arg}'");
                break;
            }
            case "wo102_toggle":
            {
                // WO-102 Phase 0: "<name> on|off" from KCD2MP_Wo102Set (console).
                var tp = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (tp.Length != 2) { Console.WriteLine($"[wo102] malformed wo102_toggle '{arg}'"); break; }
                bool on = tp[1].Equals("on", StringComparison.OrdinalIgnoreCase);
                switch (tp[0])
                {
                    case "authority_host": _hostAuthority = on; break;
                    case "pos_native":
                        _posNative = on;
                        // A fresh start each time it is switched on: the give-up
                        // and oracle verdicts belong to the previous run.
                        _posNativeMisses = 0; _posNativeGaveUp = false; _posNativeRefusedByOracle = false;
                        _oracleBadRun = 0; _oracleN = 0; _oracleSum = 0; _oracleMax = 0;
                        _cadNative.Reset(); _lastNativeFrame = 0; _lastNative = null;
                        break;
                    case "npc_scan_native":
                        _npcScanNative = on;
                        _npcScanMisses = 0; _npcScanGaveUp = false;
                        break;
                    // WO-108: the brain-pause lever is Lua-only (System.ExecuteCommand
                    // from the mod); nothing agent-side mirrors it. Acknowledged so
                    // a preset or mp_authority_pause_on/off does not log "unknown".
                    case "authority_pause": break;
                    default: Console.WriteLine($"[wo102] unknown toggle '{tp[0]}'"); break;
                }
                Console.WriteLine($"WO102-TOGGLE name={tp[0]} state={(on ? "on" : "off")} source=console authority={(_isDamageAuthority ? 1 : 0)}");
                break;
            }
        }
    }

    // ===== WO-118: the native per-frame puppet write ========================

    /// <summary>
    /// The mod's native-write events (docs/WO-118-findings.md):
    ///   npc_native &lt;name&gt; on &lt;eidHex&gt; &lt;wuidHex|?&gt; &lt;ax&gt; &lt;ay&gt; &lt;az&gt; &lt;delayMs&gt;
    ///   npc_native &lt;name&gt; off [why]
    ///   npc_native_hold &lt;name&gt; &lt;ms&gt;
    ///   npc_native_cfg &lt;on|off&gt; &lt;senderclock on|off&gt;
    ///   npc_trace &lt;name&gt; &lt;seconds&gt;
    /// </summary>
    private void HandleNativeNpcEvent(string name, string arg)
    {
        var p = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (name)
        {
            case "npc_native_cfg":
            {
                if (p.Length < 1) { Console.WriteLine($"[npcwrite] malformed npc_native_cfg '{arg}'"); return; }
                _nativeWriteOn = p[0].Equals("on", StringComparison.OrdinalIgnoreCase);
                if (p.Length > 1) _nativeSenderClock = p[1].Equals("on", StringComparison.OrdinalIgnoreCase);
                _nativeFeed.Enabled = _nativeWriteOn;
                if (!_nativeWriteOn) _nativeBound.Clear();   // WO-118 follow-up: every puppet back to full-rate Lua
                Console.WriteLine($"[npcwrite] mp_npc_native_write {(_nativeWriteOn ? "on" : "off")} senderclock={(_nativeSenderClock ? "on" : "off")} -> DLL");
                bool on = _nativeWriteOn, sc = _nativeSenderClock;
                _ = Task.Run(async () =>
                {
                    var r = await _combat.NpcConfigAsync(on, sc, default, _w154BindFar);
                    if (!r.Ok) Console.WriteLine($"[npcwrite] DLL did not take the config ({r.ReasonTag})");
                });
                return;
            }
            case "npc_native_hold":
            {
                bool talk = p.Length == 3 && p[2] == "talk";   // WO-236: a speaker of a conversation
                if ((p.Length != 2 && !talk) || !NpcNamePattern.IsMatch(p[0]) || p[0].Length > NativeNpcCodec.MaxNameLen
                    || !ushort.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort ms)) return;
                ms = Wo236Rules.HoldWord(ms, talk);
                Interlocked.Increment(ref _nativeHolds);
                string holdName = p[0];
                // PR11: a swing's hold is due now -- at the pipe's gate it goes before the background polls
                _ = Task.Run(() => { Wo207Trace.CopyFirst(); return _combat.NpcHoldAsync(holdName, ms); });
                return;
            }
            case "npc_trace":
            {
                if (p.Length != 2 || !NpcNamePattern.IsMatch(p[0]) || p[0].Length > NativeNpcCodec.MaxNameLen
                    || !ushort.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort secs))
                {
                    Console.WriteLine($"[npctrace] malformed npc_trace '{arg}'");
                    return;
                }
                string who = p[0];
                _ = Task.Run(async () =>
                {
                    var r = await _combat.NpcTraceAsync(who, secs);
                    Console.WriteLine($"[npctrace] {who} {secs}s -> {(r.Ok ? "queued (CSV in the game folder when done)" : "refused " + r.ReasonTag)}");
                    if (!r.Ok)
                        await ExecLuaAsync($"if KCD2MP_NpcTraceDone then KCD2MP_NpcTraceDone(0, \"{EscapeLua("refused: " + r.ReasonTag)}\") end");
                });
                return;
            }
            case "npc_native":
            {
                if (p.Length < 2 || !NpcNamePattern.IsMatch(p[0]) || p[0].Length > NativeNpcCodec.MaxNameLen)
                {
                    Console.WriteLine($"[npcwrite] malformed npc_native '{arg}'");
                    return;
                }
                string npc = p[0];
                if (p[1] == "off")
                {
                    if (Wo230KeepBindAtSceneStart(npc, p.Length > 2 ? p[2] : "")) return;   // WO-230: a scene's start is not a load
                    _nativeBound.TryRemove(npc, out _);   // WO-118 follow-up: Lua writes it: full rate again
                    NativeBindInOrder(() => { Wo207Trace.CopyFirst(); return _combat.NpcBindAsync(false, 0, 0, 0, 0, 0, 0, npc); });   // PR11: before the polls
                    return;
                }
                if (p.Length != 8
                    || !uint.TryParse(p[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint eid) || eid == 0
                    || !float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float ax)
                    || !float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float ay)
                    || !float.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float az)
                    || !ushort.TryParse(p[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort delayMs))
                {
                    Console.WriteLine($"[npcwrite] malformed npc_native '{arg}'");
                    return;
                }
                ulong wuid = ulong.TryParse(p[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var w) ? w : 0;
                // WO-121: a ghost's bind carries its entity id too. An agent
                // that started under an already-spawned avatar never saw the
                // spawn-time "ghostid" event; without an id, every v8 attack,
                // block, dodge and jump for that avatar had nowhere to go.
                if (npc.StartsWith("kcd2mp_", StringComparison.Ordinal) && byte.TryParse(npc.AsSpan(7), out byte bindGhost)
                    && _ghostEntityIds.TryAdd(bindGhost.ToString(), eid))
                    Console.WriteLine($"[wo121] ghost {bindGhost} entity id 0x{eid:X} learned from its native bind");
                NativeBindInOrder(async () =>
                {
                    Wo207Trace.CopyFirst();   // PR11: the bind goes before the background polls at the pipe's gate
                    var (ok, reason) = await _combat.NpcBindAsync(true, eid, wuid, ax, ay, az, delayMs, npc);
                    if (ok) Interlocked.Increment(ref _nativeBindsOk); else Interlocked.Increment(ref _nativeBindsRefused);
                    if (ok) _nativeBound[npc] = 1; else _nativeBound.TryRemove(npc, out _);   // WO-118 follow-up
                    string tag = NativeNpcCodec.ReasonTag(reason);
                    if (!ok) Console.WriteLine($"[npcwrite] bind {npc} eid=0x{eid:X} refused: {tag}");
                    // the ack is not waited for: the next bind or unbind in the order goes out at once
                    _ = ExecLuaAsync($"if KCD2MP_NpcNativeAck then KCD2MP_NpcNativeAck(\"{npc}\", {(ok ? 1 : 0)}, \"{tag}\") end");
                });
                return;
            }
        }
    }

    private readonly object _nativeBindLock = new();
    private Task _nativeBindChain = Task.CompletedTask;
    private long _nativeBindChained;

    /// <summary>
    /// WO-209: the Lua side's native binds and unbinds reach the DLL in the order it emitted them (d8-defence: an unbind sent at once and
    /// the bind after it sent from its own task crossed -- the bind landed first, the unbind 115 ms later, and the camp bandit's copy
    /// stayed unbound, never written again, 16 m from its fight, while Lua held it bound). Twin: KCDMP_TEST_W209_OFF=native_bind_order
    /// (the old way: the unbind at once, the bind from its own task).
    /// </summary>
    private void NativeBindInOrder(Func<Task> op)
    {
        if (!W209("native_bind_order")) { _ = Task.Run(op); return; }
        Interlocked.Increment(ref _nativeBindChained);
        lock (_nativeBindLock)
            _nativeBindChain = _nativeBindChain.ContinueWith(_ => op(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
    }

    private async Task OnNativeNpcDroppedAsync(byte reason, string npc)
    {
        Interlocked.Increment(ref _nativeDrops);
        _nativeBound.TryRemove(npc, out _);   // WO-118 follow-up: Lua writes it again: full rate
        if (!NpcNamePattern.IsMatch(npc)) return;
        string tag = NativeNpcCodec.ReasonTag(reason);
        Console.WriteLine($"[npcwrite] DLL stopped writing {npc}: {tag} -- Lua writes it again");
        await ExecLuaAsync($"if KCD2MP_NpcNativeAck then KCD2MP_NpcNativeAck(\"{npc}\", 0, \"{tag}\") end");
    }

    private async Task OnNativeTraceDoneAsync(uint rows, string path)
    {
        Console.WriteLine($"[npctrace] trace done: {rows} frames -> {path}");
        await ExecLuaAsync($"if KCD2MP_NpcTraceDone then KCD2MP_NpcTraceDone({rows}, \"{EscapeLua(path)}\") end");
    }

    /// <summary>
    /// WO-118: once a second, the writer's counters -> Lua. Lua only binds
    /// puppets while these keep arriving; three seconds without one and it
    /// writes every puppet itself again (fail closed). Every 10th beat also
    /// prints one MP-NPCWRITE-STATUS line to the agent console.
    /// </summary>
    private async Task NativeHeartbeatAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _nativeHeartbeatBusy, 1) == 1) return;
        try
        {
            Wo207Trace.CopyFirst();   // PR11: the writer's heartbeat goes before the background polls (scoped to this async method)
            if (!_combat.IsConnected && !await _combat.EnsureConnectedAsync(ct)) return;
            var st = await _combat.NpcStatusAsync(ct);
            if (st is not { } s) return;
            await Wo236CheckBindsAsync(s.Bound);   // WO-236: the DLL's word on what it moves against this agent's
            await ExecLuaAsync(FormattableString.Invariant(
                $"if KCD2MP_NpcNativeAlive then KCD2MP_NpcNativeAlive({(s.Armed ? 1 : 0)}, {(s.NativeOn ? 1 : 0)}, {s.Bound}, {s.Writing}) end"));
            if ((++_nativeHeartbeats % 10) == 0)
                Console.WriteLine(FormattableString.Invariant(
                    $"MP-NPCWRITE-STATUS armed={(s.Armed ? 1 : 0)} on={(s.NativeOn ? 1 : 0)} bound={s.Bound} writing={s.Writing} frames={s.FramesWritten} writes={s.Writes} drops={s.Drops} samples={s.Samples} feed_enqueued={Interlocked.Read(ref _nativeFeed.Enqueued)} feed_sent={Interlocked.Read(ref _nativeFeed.Sent)} feed_batches={Interlocked.Read(ref _nativeFeed.Batches)} feed_failed={Interlocked.Read(ref _nativeFeed.FailedBatches)} feed_coalesced={Interlocked.Read(ref _nativeFeed.Coalesced)} binds_ok={Interlocked.Read(ref _nativeBindsOk)} binds_refused={Interlocked.Read(ref _nativeBindsRefused)} dll_drops_seen={Interlocked.Read(ref _nativeDrops)} holds={Interlocked.Read(ref _nativeHolds)} lua_bound={_nativeBound.Count} lua_pushed={_npcLua.Pushed} lua_coalesced={_npcLua.Coalesced}"));
        }
        catch { }
        finally { Interlocked.Exchange(ref _nativeHeartbeatBusy, 0); }
    }

    private Task ExecLuaAsync(string lua)
    {
        // WO-124: at the main menu (before any world) only the join's own calls
        // go through; a ghost or NPC push would try to spawn into no level.
        if (_where == GameWhere.Menu && !IsMenuSafeLua(lua))
        {
            if (Interlocked.Increment(ref _menuHeldLua) % 50 == 1)
                Console.WriteLine($"MP-JOIN menu gate: holding world pushes into the mod until a world loads ({_menuHeldLua} so far)");
            return Task.CompletedTask;
        }
        var flow = Wo207Trace.Flow.Value;   // WO-226 field fix 7: a lane row's own waits on the game, summed
        return flow is null ? _transport.ExecuteAsync(lua) : Wo207Trace.FlowLuaAsync(_transport.ExecuteAsync(lua), flow);
    }

    private bool _startedAtMenu;
    private HttpGameTransport? _httpForMenu;   // WO-124: the REST probe for "at the main menu", set by RunLoopAsync
    private int _menuHeldLua;
    /// <summary>WO-124: the calls that may reach the mod at the main menu (the join's own, the WO-122/123 state setters).</summary>
    public static bool IsMenuSafeLua(string lua) => MenuSafeLua.IsMatch(lua);

    private static readonly System.Text.RegularExpressions.Regex MenuSafeLua = new(
        @"^(if )?KCD2MP_(Wo12[1-5]|Join|HostOnlyLock|EmitEvent|SetHitSensor|WorldSavedIn|SaveRefused|SaveLeak|W154VoiceState|W207KeepAwake)|^if KCD2MP_Wo12[45]|^System\.LogAlways",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // WO-110 R9: the client side of the framing-drop counters (the relay has
    // ClientHandler.CountDrop). Drained into one MP-RELAY-DROPS line every
    // 60 s from the main loop, only when something was dropped.
    private readonly Dictionary<string, long> _drops = new();
    private long _dropsTotal;
    private void CountDrop(int type, string reason)
    {
        lock (_drops)
        {
            string key = $"0x{type:X2}:{reason}";
            _drops[key] = _drops.TryGetValue(key, out var n) ? n + 1 : 1;
            _dropsTotal++;
        }
    }
    private void ReportDrops()
    {
        string? line = null;
        lock (_drops)
        {
            if (_drops.Count > 0)
            {
                long interval = _drops.Values.Sum();
                string by = string.Join(",", _drops.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}={kv.Value}"));
                _drops.Clear();
                line = $"MP-RELAY-DROPS side=client interval_s=60 dropped={interval} total={_dropsTotal} by={by}";
            }
        }
        if (line is not null) Console.WriteLine(line);
    }
    private static readonly TimeSpan DropReportInterval = TimeSpan.FromSeconds(60);

    // -------------------------------------------------------------------------
    // TCP helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Report a hit our player landed, so peers apply it to the same NPC.
    ///
    /// NOTHING CALLS THIS YET. Detecting a local hit needs a hook on the game's
    /// own combat path, and TakeDamage is not exported, so that hook does not
    /// exist. The send side is written now so the outbound work is only the
    /// detection, not the plumbing.
    ///
    /// Must never be called for damage that arrived from a peer, or two clients
    /// will bounce the same hit back and forth forever. That is why applying
    /// remote damage goes straight to the pipe and never through here.
    /// </summary>
    public async Task SendLocalHitAsync(Stream stream, Guid soul,
                                               float stamina, float health,
                                               bool suppressHitReaction)
    {
        var packet = new byte[3 + Protocol.DamageUpPayloadLen];
        packet[0] = Protocol.DamageUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.DamageUpPayloadLen);
        soul.TryWriteBytes(packet.AsSpan(3, 16));
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(19), stamina);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(23), health);
        packet[27] = suppressHitReaction ? Protocol.DamageFlagSuppressHitReaction : (byte)0;
        await WritePacketAsync(stream, packet);
    }

    /// <summary>
    /// Sends one name-addressed NPC damage event (0x30, WO-40 Phase 5) -- the
    /// cross-install-reliable alternative to guid-addressed 0x12. The caller
    /// has already translated the local per-save guid to the soul's name.
    /// </summary>
    public async Task SendNpcDamageAsync(Stream stream, string npcName,
                                                float stamina, float health,
                                                bool suppressHitReaction,
                                                bool fatal = false, bool attributed = false, bool judgeThere = false, byte extraFlags = 0)
    {
        var nb = Encoding.UTF8.GetBytes(npcName);
        var packet = new byte[3 + 1 + nb.Length + Protocol.NpcDamageFixedTail];
        packet[0] = Protocol.NpcDamageUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), (ushort)(1 + nb.Length + Protocol.NpcDamageFixedTail));
        packet[3] = (byte)nb.Length;
        nb.CopyTo(packet, 4);
        int o = 4 + nb.Length;
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(o), stamina);
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(o + 4), health);
        byte ndFlags = suppressHitReaction ? Protocol.DamageFlagSuppressHitReaction : (byte)0;
        if (fatal) ndFlags |= Protocol.NpcDamageFlagFatal;   // WO-86
        if (attributed) ndFlags |= Protocol.NpcDamageFlagAttributed;   // WO-121
        if (judgeThere) ndFlags |= Protocol.NpcDamageFlagJudgeThere;   // WO-210 E.2
        ndFlags |= extraFlags;   // PR11 30 stage 2: the local duel's verdict (0x10 | 0x20 blocked)
        packet[o + 8] = ndFlags;
        await WritePacketAsync(stream, packet);
    }

    /// <summary>Report an NPC our client killed. Idempotent at every receiver.</summary>
    public async Task SendLocalDeathAsync(Stream stream, Guid soul)
    {
        var packet = new byte[3 + Protocol.DeathUpPayloadLen];
        packet[0] = Protocol.DeathUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.DeathUpPayloadLen);
        soul.TryWriteBytes(packet.AsSpan(3, 16));
        await WritePacketAsync(stream, packet);
    }

    private async Task SendVoiceAsync(Stream stream, byte[] pcm)
    {
        // 3 header + 640 payload = 643 bytes
        var packet = new byte[3 + Protocol.VoiceFrameLen];
        packet[0] = Protocol.VoiceUp;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(1), Protocol.VoiceFrameLen);
        Buffer.BlockCopy(pcm, 0, packet, 3, Protocol.VoiceFrameLen);
        await WritePacketAsync(stream, packet);
    }

    private async Task SendPositionAsync(Stream stream, float x, float y, float z, float rotZ,
                                         bool isRiding, bool stale = false, BodyState2? state2 = null)
    {
        // WO-121 (v8): the WO-100.5 five-byte body state is superseded by the
        // twelve-byte BodyState2 (flag 0x10), change-gated by the caller.
        // WO-100.5 Phase 2: body state rides along when we have one, as five
        // extra bytes behind a flag bit. Additive in the WO-99 STALE-bit shape:
        // the packet is the old 17-byte one whenever body is null, so a peer
        // that never gets a reading is byte-for-byte what every previous
        // release sent. WO-101: the bytes come from PositionCodec so the relay
        // round-trip gate sends exactly what this method sends.
        // WO-118 follow-up: every packet carries the sender's clock, so the
        // peer's native writer renders this ghost on our timeline, not on its
        // arrival (flag 0x08; STALE heartbeats too -- same place, later time).
        await WritePacketAsync(stream, PositionCodec.BuildPosition(x, y, z, rotZ, isRiding, stale, state2, SenderMsNow(), Wo127ClaimsHost()));
    }

    /// <summary>
    /// The sender stamp on every stream a peer renders natively (NpcState since
    /// bd26225, Position since the WO-118 follow-up): 1 ms QPC time, not the
    /// 15.6 ms Environment.TickCount64 steps that showed up as pace noise.
    /// </summary>
    private static uint SenderMsNow() => unchecked((uint)(Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency));

    /// <summary>
    /// WO-102 Phase 1: the native sample for this tick, or null when the log
    /// path must be used. Three ways to null, each counted and each logged
    /// once: the DLL refuses/does not answer (gives up after
    /// <see cref="PosNativeGiveUpAfter"/> in a row -- an older DLL, or a build
    /// whose actor-to-entity hop is unmapped); the known-answer check fails
    /// (<see cref="OracleBadRunToRefuse"/> consecutive samples more than
    /// <see cref="OracleMaxM"/> from the log line's position -- a plausible
    /// number is not a read, WO-100 S10.5); or the same frame was already
    /// sampled (returned as the cached sample so the coordinates stay native,
    /// but not counted as a fresh one).
    /// </summary>
    private long _posNativeRefusedAtMs;   // WO-164 TR: when the oracle refused (re-armed after PosNativeRearmMs)
    private const long PosNativeRearmMs = 60_000;

    /// <summary>PR11 8: the local player's native read, ahead of the background polls at the pipe's gate (the kind is scoped to this call).</summary>
    private async Task<LocalState?> ReadLocalStateFirstAsync(CancellationToken ct)
    {
        Wo207Trace.PosFirst();
        return await _combat.ReadLocalStateAsync(ct);
    }

    private async Task<LocalState?> ReadNativeStateAsync(PlayerState oracle, CancellationToken ct)
    {
        // WO-164 TR: a refusal is one stretch (a mount, a cutscene, a teleport), not the session: tried again after a minute
        if (_posNativeRefusedByOracle && !_posNativeGaveUp && Environment.TickCount64 - _posNativeRefusedAtMs >= PosNativeRearmMs)
        {
            _posNativeRefusedByOracle = false; _oracleBadRun = 0;
            Console.WriteLine("MP-POSNATIVE re-armed after 60 s -- the native read is checked against the log line again");
        }
        if (_posNativeGaveUp || _posNativeRefusedByOracle) return null;
        // WO-213 D.4: the top band is 30 Hz -- the read at most every 25 ms (the loop goes round every ~16 ms; each read is a pipe call)
        bool band = W213On("figure_band");
        long nowMs = Environment.TickCount64;
        if (band && _lastNative is LocalState recent && nowMs - _w213LastNativeReadMs < W213Rules.FigureReadEveryMs) return recent;
        _w213LastNativeReadMs = nowMs;
        LocalState? r = null;
        CombatPipe.Priority.Value = band;   // WO-213 D.4: first at the pipe's gate (this method's own flow only)
        try { r = await _combat.ReadLocalStateAsync(ct); }
        catch (OperationCanceledException) { throw; }
        catch { }
        finally { CombatPipe.Priority.Value = false; }
        if (r is not LocalState ls)
        {
            if (++_posNativeMisses == PosNativeGiveUpAfter)
            {
                _posNativeGaveUp = true;
                var by = _combat.LocalStateRefuseByCode;
                Console.WriteLine(FormattableString.Invariant(
                    $"MP-POSNATIVE verdict=gave-up after={PosNativeGiveUpAfter} refused={_combat.LocalStateRefused} module_missing={by[1]} no_player={by[2]} hop_unmapped={by[3]} faulted={by[4]} nonfinite={by[5]} vtable={by[6]} no_answer={by[7]} -- position stays on the log tail this session (mp_pos_native_off then _on to retry)"));
            }
            _cadNative.Break();
            return null;
        }
        _posNativeMisses = 0;
        if (ls.Frame == _lastNativeFrame && _lastNative is LocalState same) return same;   // same frame: not a new sample
        _lastNativeFrame = ls.Frame;
        _lastNative = ls;
        _cadNative.Sample(NowMs());

        // Known-answer check against the log line's own reading of the same
        // player. The log sample can be a few frames old, so the tolerance is
        // generous and the refusal needs a sustained run -- but it is a hard
        // refusal: a native path that reads a plausible wrong position is worse
        // than the log path it replaces.
        double dx = ls.X - oracle.X, dy = ls.Y - oracle.Y, dz = ls.Z - oracle.Z;
        double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        _oracleN++; _oracleSum += d; if (d > _oracleMax) _oracleMax = d;
        if (d > OracleMaxM)
        {
            if (++_oracleBadRun >= OracleBadRunToRefuse)
            {
                _posNativeRefusedByOracle = true;
                _posNativeRefusedAtMs = Environment.TickCount64;
                Console.WriteLine(FormattableString.Invariant(
                    $"MP-POSNATIVE verdict=refused reason=oracle-mismatch run={_oracleBadRun} last_delta_m={d:F2} native=({ls.X:F2},{ls.Y:F2},{ls.Z:F2}) log=({oracle.X:F2},{oracle.Y:F2},{oracle.Z:F2}) -- the native read is not this player's position; position stays on the log tail for a minute (the state block is still read natively)"));
                _cadNative.Break();
                return null;
            }
        }
        else _oracleBadRun = 0;
        return ls;
    }

    /// <summary>
    /// WO-102.5 Phase 2: the native NPC scan's own tick, on <see cref="NpcScanInterval"/>
    /// rather than the position tick's cadence -- this is a background
    /// population step, not a per-frame read. Anchors are this player's own
    /// current position plus every peer ghost whose last-known position is
    /// fresher than <see cref="NpcScanGhostStaleAfter"/> (a stale anchor would
    /// scan around a body that has since moved, which is worse than not
    /// scanning around it).
    ///
    /// WO-103 Phase 2: position and yaw now ride along with each name (the
    /// native scan has always read them, per-entity, in npc_scan.cpp -- only
    /// the agent-to-Lua push used to drop them). Health/dead/KO/drawn/engaged
    /// stay read fresh per name in the mod's existing KCD2MP_NpcSyncTick
    /// (unmapped offsets, WO-103.5's job), so the push still stays small
    /// regardless of how many NPCs are in radius: a handful of floats per
    /// name, not a script-table construction.
    /// </summary>
    private async Task NpcScanTickAsync(float px, float py, float pz, CancellationToken ct)
    {
        if (!_npcScanNative || _npcScanGaveUp) return;
        Interlocked.Exchange(ref _w166LastScanMs, Environment.TickCount64);   // WO-166 S1: the fallback scan watches this

        var anchors = new List<(float X, float Y, float Z)> { (px, py, pz) };
        var cutoff = DateTime.UtcNow - NpcScanGhostStaleAfter;
        foreach (var kv in _ghostLastPos)
        {
            if (anchors.Count >= 8) break;
            if (kv.Value.AtUtc >= cutoff) anchors.Add((kv.Value.X, kv.Value.Y, kv.Value.Z));
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        NpcScanResult? r = null;
        try { r = await _combat.ScanNpcsAsync(anchors, _npcScanRadiusM, ct); }
        catch (OperationCanceledException) { throw; }
        catch { }
        sw.Stop();

        if (r is not NpcScanResult res)
        {
            if (++_npcScanMisses == PosNpcScanGiveUpAfter)
            {
                _npcScanGaveUp = true;
                var by = _combat.NpcScanRefuseByCode;
                Console.WriteLine(FormattableString.Invariant(
                    $"MP-NPCSCAN verdict=gave-up after={PosNpcScanGiveUpAfter} refused={_combat.NpcScanRefused} module_missing={by[1]} genv_unmapped={by[2]} class_unmapped={by[3]} faulted={by[4]} no_answer={by[7]} -- native NPC scan stays off this session (mp_npc_scan_native_off then _on to retry)"));
            }
            return;
        }
        _npcScanMisses = 0;

        // WO-110 R12: an EMPTY scan that walked NOTHING is not "no NPCs near
        // you", it is a scan that did not run (a faulted or pre-empted task
        // replying a default result). Pushing it would make the owner's rescan
        // untrack every NPC. Refused here; the DLL now also reports such a
        // task as kReadFaulted, which the codec turns into a refusal above.
        if (res.Entries.Count == 0 && res.TotalWalked == 0)
        {
            _npcScanEmptyRefused++;
            if (_npcScanEmptyRefused <= 3 || _npcScanEmptyRefused % 50 == 0)
                Console.WriteLine(FormattableString.Invariant($"MP-NPCSCAN dir=native verdict=refused reason=empty-walk n={_npcScanEmptyRefused} -- not pushed (would untrack everything)"));
            return;
        }

        // Same name gate the mod itself applies (kdcmp.lua's "^[%w_]+$"):
        // dropped here too, both so a stray non-conforming read (WO-97's
        // CryString caution -- npc_scan.cpp's own printable-ASCII gate is
        // looser than this) cannot reach the Lua string literal below, and so
        // the pushed list only ever contains names Lua would have kept anyway.
        // Each entry now carries name:x:y:z:yaw:isHorse -- colon-separated,
        // comma-joined; safe with no escaping since the name gate already
        // forbids ':' and ',' and the floats never produce either.
        // WO-110 R3: nearest-first, THEN the cap. Distance is to the nearest
        // anchor (the owner's player and each co-located peer ghost), XY only
        // like the mod's own cull test. Without this the cap truncated in the
        // DLL iterator's order, which has nothing to do with proximity.
        int filtered = 0;
        var ranked = new List<(float D2, NpcScanEntry E)>(res.Entries.Count);
        foreach (var e in res.Entries)
        {
            if (!NpcNamePattern.IsMatch(e.Name)) { filtered++; continue; }
            float best = float.MaxValue;
            foreach (var a in anchors)
            {
                float dx = e.X - a.X, dy = e.Y - a.Y;
                float d2 = dx * dx + dy * dy;
                if (d2 < best) best = d2;
            }
            ranked.Add((best, e));
        }
        ranked.Sort((p, q) => p.D2.CompareTo(q.D2));
        int cap = _npcTrackMax;
        var entries = new List<string>(Math.Min(cap, ranked.Count));
        foreach (var (_, e) in ranked)
        {
            if (entries.Count >= cap) { _npcScanNamesTruncated++; break; }
            entries.Add(FormattableString.Invariant(
                $"{e.Name}:{e.X:F3}:{e.Y:F3}:{e.Z:F3}:{e.Yaw:F4}:{(e.IsHorse ? 1 : 0)}"));
        }
        // Chunk so no single ExecuteString statement outgrows the console's
        // ENCODED ceiling (LuaCommandBudget: ':' and ',' encode to three
        // characters each, so a 55-character entry is ~70 encoded); the mod
        // reassembles by (gen, idx, total) and commits when every chunk of a
        // generation has arrived, in any order. The transport's own encoded
        // batch budget then keeps each chunk in a batch of its own.
        var chunks = LuaCommandBudget.ChunkCsv(entries, NpcScanChunkEncodedBudget, NpcScanChunkWrapperEncoded);
        float farthestM = entries.Count > 0 ? MathF.Sqrt(ranked[entries.Count - 1].D2) : 0f;

        Console.WriteLine(FormattableString.Invariant(
            $"MP-NPCSCAN dir=native anchors={anchors.Count} radius_m={_npcScanRadiusM:F0} total_walked={res.TotalWalked} matched={res.Entries.Count} pushed={entries.Count} cap={cap} farthest_pushed_m={farthestM:F1} chunks={chunks.Count} name_filtered={filtered} name_rejects={res.NameRejects} wire_truncated={(res.Truncated ? 1 : 0)} dur_ms={sw.Elapsed.TotalMilliseconds:F1}"));
        if (res.Truncated) _npcScanTruncatedWire++;

        // WO-103 Phase 1: this used to be silent past the wire_truncated=
        // flag folded into the routine line above. Edge-triggered so a
        // persistently-truncated radius doesn't spam every ~2s scan.
        if (res.Truncated != _npcScanWasReplyTruncated)
        {
            _npcScanWasReplyTruncated = res.Truncated;
            if (res.Truncated)
                Console.WriteLine(FormattableString.Invariant(
                    $"MP-NPCSCAN-TRUNCATED dropped={res.DroppedCount} returned={res.Entries.Count} radius_m={_npcScanRadiusM:F0} -- the native reply hit its byte budget; raise the ceiling is not an option here (WO-103), shrink the radius or accept the drop"));
            else
                Console.WriteLine("MP-NPCSCAN-TRUNCATED cleared -- reply fits the budget again");
        }

        _npcScanPushes++;
        uint gen = unchecked(++_npcScanGen);
        for (int i = 0; i < chunks.Count; i++)
        {
            string payload = EscapeLua(chunks[i]);
            _ = ExecLuaAsync(FormattableString.Invariant(
                $"if KCD2MP_ApplyNativeScan then KCD2MP_ApplyNativeScan(\"{payload}\",{gen},{i + 1},{chunks.Count}) end"));
        }
    }

    /// <summary>
    /// WO-102 Phase 5: an inbound NpcRequest. Refusals are specific: a request
    /// at a machine that is not the owner, or with the model off, or for a
    /// name this authority has not streamed in the last 10 s, is named as
    /// such. An accepted one is logged with dispatch=logged-awaiting-damage and
    /// resolved by the 0x30 that follows (NoteRequestResolvedIn) or reported
    /// unresolved after RequestResolveWindow (SweepRequests) -- a miss, or a
    /// blow the requester's world never landed.
    /// </summary>
    private void OnNpcRequestIn(InboundAction a)
    {
        if (!NpcRequestPayload.TryFromBytes(a.Payload, out var req))
        {
            lock (_requestsIn) _reqInRefused++;
            Console.WriteLine(FormattableString.Invariant(
                $"MP-REQUEST dir=in from={a.SourceGhostId} result=refused reason=malformed-name payload_len={a.Payload.Length}"));
            return;
        }
        string why = !_hostAuthority ? "host-authority-off"
                   : !_isDamageAuthority ? "not-owner"
                   : "";
        if (why.Length == 0)
        {
            lock (_requestsIn)
            {
                if (!_ownedNpcSeenUtc.TryGetValue(req.TargetName, out var seen) || DateTime.UtcNow - seen > OwnedNpcRecent)
                    why = "target-not-owned";
            }
        }
        lock (_requestsIn)
        {
            _reqIn++;
            if (why.Length > 0) _reqInRefused++;
            else _requestsIn[(a.SourceGhostId, req.TargetName)] = DateTime.UtcNow;
        }
        if (why.Length > 0)
            Console.WriteLine(FormattableString.Invariant(
                $"MP-REQUEST dir=in from={a.SourceGhostId} kind=attack {req} result=refused reason={why}"));
        else
            Console.WriteLine(FormattableString.Invariant(
                $"MP-REQUEST dir=in from={a.SourceGhostId} kind=attack {req} seq={a.Seq} gen={a.Gen} dispatch=logged-awaiting-damage resolve=damage-path"));
    }

    private void NoteRequestResolvedIn(byte from, string npc)
    {
        double dtMs;
        lock (_requestsIn)
        {
            if (!_requestsIn.Remove((from, npc), out var at)) return;
            dtMs = (DateTime.UtcNow - at).TotalMilliseconds;
            _reqInResolved++;
        }
        Console.WriteLine(FormattableString.Invariant(
            $"MP-REQUEST dir=in from={from} target={npc} result=resolved via=damage-path dt_ms={dtMs:F0}"));
    }

    private void NoteRequestResolvedOut(string npc)
    {
        double dtMs;
        lock (_requestsIn)
        {
            if (!_requestsOut.Remove(npc, out var at)) return;
            dtMs = (DateTime.UtcNow - at).TotalMilliseconds;
            _reqOutResolved++;
        }
        Console.WriteLine(FormattableString.Invariant(
            $"MP-REQUEST dir=out target={npc} result=resolved via=damage-sent dt_ms={dtMs:F0}"));
    }

    private void SweepRequests()
    {
        var now = DateTime.UtcNow;
        var lines = new List<string>();
        lock (_requestsIn)
        {
            foreach (var kv in _requestsIn.Where(kv => now - kv.Value > RequestResolveWindow).ToList())
            {
                _requestsIn.Remove(kv.Key); _reqInUnresolved++;
                lines.Add(FormattableString.Invariant($"MP-REQUEST dir=in from={kv.Key.From} target={kv.Key.Npc} result=unresolved after_ms={RequestResolveWindow.TotalMilliseconds:F0}"));
            }
            foreach (var kv in _requestsOut.Where(kv => now - kv.Value > RequestResolveWindow).ToList())
            {
                _requestsOut.Remove(kv.Key); _reqOutUnresolved++;
                lines.Add(FormattableString.Invariant($"MP-REQUEST dir=out target={kv.Key} result=unresolved after_ms={RequestResolveWindow.TotalMilliseconds:F0} (no blow landed here)"));
            }
        }
        foreach (var l in lines) Console.WriteLine(l);
    }

    /// <summary>
    /// WO-102 Phase 6: ask for (or perform) an NPC state resync. Under the
    /// claim model there is no single owner to resync from, so it is skipped
    /// and said so. The owner runs the mod's burst; a non-owner sends an
    /// NpcResync action to the owner.
    /// </summary>
    private async Task RequestNpcResyncAsync(byte reason, Stream? stream, CancellationToken ct)
    {
        string why = NpcResyncReason.Name(reason);
        if (!_hostAuthority)
        {
            _resyncSkipped++;
            Console.WriteLine($"MP-NPCRESYNC dir=skip reason={why} cause=host-authority-off");
            return;
        }
        if (_isDamageAuthority)
        {
            await BurstNpcResyncAsync(reason, "self", ct);
            return;
        }
        if (stream is null) { _resyncSkipped++; Console.WriteLine($"MP-NPCRESYNC dir=skip reason={why} cause=not-connected"); return; }
        var pkt = _actionOut.Build(ActionKind.NpcResync, ActionPhase.Commit, new[] { reason });
        await WritePacketAsync(stream, pkt, ct);
        _resyncOut++;
        Console.WriteLine($"MP-NPCRESYNC dir=out reason={why} gen={_actionOut.Gen}");
    }

    /// <summary>The owner's burst: the mod scans around every player and emits one flagged sample per NPC.</summary>
    private async Task BurstNpcResyncAsync(byte reason, string from, CancellationToken ct)
    {
        string why = NpcResyncReason.Name(reason);
        var now = DateTime.UtcNow;
        if (now - _lastResyncBurstUtc < ResyncBurstMinGap)
        {
            Console.WriteLine($"MP-NPCRESYNC dir=burst reason={why} from={from} result=collapsed (within {ResyncBurstMinGap.TotalSeconds:F0} s of the last burst)");
            return;
        }
        _lastResyncBurstUtc = now;
        _resyncBursts++;
        Console.WriteLine($"MP-NPCRESYNC dir=burst reason={why} from={from}");
        try { await ExecLuaAsync($"if KCD2MP_NpcResyncBurst then KCD2MP_NpcResyncBurst(\"{why}\") end"); }
        catch (Exception ex) { Console.WriteLine($"MP-NPCRESYNC dir=burst reason={why} result=failed err=\"{ex.Message}\""); }
    }

    /// <summary>WO-102 Phase 1: the 30 s cadence window for both paths, plus the oracle window.</summary>
    private void ReportCadence()
    {
        double now = NowMs();
        if (_cadLog.Report("log", now) is string l) Console.WriteLine(l);
        if (_cadNative.Report("native", now) is string n) Console.WriteLine(n);
        if (_oracleN > 0)
        {
            Console.WriteLine(FormattableString.Invariant(
                $"MP-POSNATIVE oracle n={_oracleN} delta_mean_m={_oracleSum / _oracleN:F2} delta_max_m={_oracleMax:F2} bad_run={_oracleBadRun} active={(_posNative && !_posNativeGaveUp && !_posNativeRefusedByOracle ? 1 : 0)}"));
            _oracleN = 0; _oracleSum = 0; _oracleMax = 0;
        }
    }

    /// <summary>
    /// WO-100.5 Phase 2: the local player's Mannequin body state, or null.
    /// Null is an ordinary outcome, not an error: no DLL, an older DLL, or a
    /// refusal gate. The packet then goes out in its pre-WO-100.5 shape.
    /// </summary>
    private async Task<LocalBodyState?> ReadLocalBodyStateAsync(CancellationToken ct)
    {
        if (_bodyStateOff) return null;
        LocalBodyState? b = null;
        try { b = await _combat.ReadBodyStateAsync(0, ct); }
        catch (OperationCanceledException) { throw; }
        catch { /* the pipe reports its own faults; treat as a miss */ }

        if (b is not null) { _bodyStateMisses = 0; return b; }
        if (++_bodyStateMisses == BodyStateGiveUpAfter)
        {
            _bodyStateOff = true;
            Console.WriteLine(
                $"[anim] body state unavailable after {BodyStateGiveUpAfter} consecutive refusals -- " +
                "not asking again this session. Peers will see this player's ghost on the legacy " +
                "animation path. Usual cause: KCDMP.dll is older than this agent and has no 0x09 command.");
        }
        return null;
    }

    /// <summary>
    /// WO-100.5 Phase 3: publish an attack edge if this sample produced one.
    ///
    /// Sent whether or not the RECEIVING side can act on it. Phase 1's block
    /// write was refused by the engine, so today a peer logs this and drops it
    /// -- and that is the point: it proves the wire half on its own, so that
    /// when the native write lands the only new thing is the dispatch.
    /// </summary>
    private async Task SendAttackEdgeAsync(Stream stream, LocalBodyState lb, CancellationToken ct)
    {
        var edge = _attackEdge.Feed(lb.HaveCombat, lb.InputClass, lb.Zone, lb.AttackType, lb.Prepared);
        if (edge is not (ActionPhase phase, AttackPayload payload)) return;
        // WO-121 (v8): ActionKind.Attack now carries the committed ROW (the
        // DLL's commit capture, OnLocalActionAsync); this polled edge only
        // feeds the owner's attack request below.

        // WO-102 Phase 5: under host authority a non-owner's committed attack
        // at an owned NPC is a REQUEST to the owner. Same accepted input, plus
        // the target's name. The owner resolves it through the existing
        // damage path (our 0x30 follows when the blow lands here); this packet
        // is the intent, sent first, so both sides can measure the gap.
        if (phase == ActionPhase.Commit && _hostAuthority && !_isDamageAuthority && _npcTarget is string target)
        {
            var req = new NpcRequestPayload(payload, target);
            var rpkt = _actionOut.Build(ActionKind.NpcRequest, ActionPhase.Commit, req.ToBytes());
            await WritePacketAsync(stream, rpkt, ct);
            lock (_requestsIn) { _requestsOut[target] = DateTime.UtcNow; _reqOut++; }
            Console.WriteLine(FormattableString.Invariant(
                $"MP-REQUEST dir=out kind=attack target={target} {payload} gen={_actionOut.Gen} resolve=damage-path"));
        }
    }

    private async Task WritePacketAsync(Stream stream, byte[] packet, CancellationToken ct = default)
    {
        if (Wo213TryQueue(stream, packet)) return;   // WO-213 C: the scheduler is this link's writer (it counts what it sends)
        long t0 = Stopwatch.GetTimestamp();
        await _tcpWriteLock.WaitAsync(ct);
        long t1 = Stopwatch.GetTimestamp();
        try { await stream.WriteAsync(packet, ct); }
        finally
        {
            _tcpWriteLock.Release();
            Wo213NoteOut(packet, Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds, Stopwatch.GetElapsedTime(t1).TotalMilliseconds);   // WO-213 A.1/A.2
        }
    }

    private static bool IntervalElapsed(ref long lastTimestamp, TimeSpan interval, long nowTimestamp)
    {
        if (Stopwatch.GetElapsedTime(lastTimestamp, nowTimestamp) < interval) return false;
        lastTimestamp = nowTimestamp;
        return true;
    }

    private static float ReadFloat(byte[] buf, int offset) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(offset)));

    private static void WriteFloat(byte[] buf, int offset, float value) =>
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(offset), BitConverter.SingleToInt32Bits(value));

    private static async Task ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct = default)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer, offset, buffer.Length - offset, ct);
            if (n == 0) throw new EndOfStreamException();
            offset += n;
        }
    }

    // WO-213 D.4 (mp_figure_band): the figure in the top band -- the NPC sender's own 1.5 cm gate, so a walking player goes out every round
    // of the loop; off (the twin): 5 cm, which a walk crossed every second round (the bench's walk: one send per 52 ms, 10 cm apart)
    // WO-214 A.4 (figure_turn): a turn of the figure counts as a change (WO-213 D.4 made it 0.01 rad); the twin ignores the turn
    private bool HasChanged(float x, float y, float z, float rotZ) =>
        W213Rules.FigureChanged(x - _lastX, y - _lastY, z - _lastZ, W214On("figure_turn") ? rotZ - _lastRotZ : 0f, W213On("figure_band"), PosThreshold, RotThreshold);

    // -------------------------------------------------------------------------
    // Source-generated regexes
    // -------------------------------------------------------------------------

    // XML scraping moved to HttpGameTransport along with the calls that needed it.
}

/// <summary>WO-127: a connect failure retrying cannot fix (bad Steam code, different app id, Steam refuses the app).</summary>
internal sealed class FatalConnectException : Exception { }
