using Godot;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Text.Json;

public partial class PerfBenchmark : Node
{
    private readonly record struct StatSummary(double avg, double min, double max, double p50, double p95, double p99);

    private readonly struct FrameSample
    {
        public readonly double FrameMs;
        public readonly double Fps;
        public readonly double ProcessMs;
        public readonly double PhysicsMs;
        public readonly double RenderCpuMs;
        public readonly double GpuMs;
        public readonly double DrawCalls;
        public readonly double RenderObjects;
        public readonly double Nodes;
        public readonly double StaticMemoryBytes;
        public readonly double VideoMemoryBytes;
        public readonly double ActivePhysicsObjects;
        public readonly double CollisionPairs;

        public FrameSample(double frameMs, Rid viewport, Rid world)
        {
            FrameMs = frameMs;
            Fps = Performance.GetMonitor(Performance.Monitor.TimeFps);
            ProcessMs = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
            PhysicsMs = Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0;
            RenderCpuMs = viewport.IsValid ? RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport) + RenderingServer.GetFrameSetupTimeCpu() : 0;
            GpuMs = viewport.IsValid ? RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport) : 0;
            if (world.IsValid)
            {
                RenderCpuMs += RenderingServer.ViewportGetMeasuredRenderTimeCpu(world);
                GpuMs += RenderingServer.ViewportGetMeasuredRenderTimeGpu(world);
            }
            DrawCalls = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
            RenderObjects = Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame);
            Nodes = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
            StaticMemoryBytes = Performance.GetMonitor(Performance.Monitor.MemoryStatic);
            VideoMemoryBytes = Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed);
            ActivePhysicsObjects = Performance.GetMonitor(Performance.Monitor.Physics3DActiveObjects);
            CollisionPairs = Performance.GetMonitor(Performance.Monitor.Physics3DCollisionPairs);
        }
    }

    private const int MaxSamples = 30000;
    private readonly record struct FrameTrace(double PreMs, double DrawMs, double TailMs, double PhysicsMs,
        double StreamMs, double JitMs, double GcMs, float Z, int Rivals, int Wrecks, float FurthestRival, int Chunk,
        double MusicMs, ulong Draws, ulong ThreadCycles, RoadPhase RoadPhase, double HazardMs, double RivalSpawnMs,
        double PickupMs, double DriverMs, double SettleMs);
    private enum RoadPhase { None, Launch, Driving, Retry, RetryDriving }
    // Unlike wall time this excludes waits and preemption. Compare to nearby
    // intervals on the same machine, never convert it directly to milliseconds.
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern int QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();
    private static ulong ReadCycles() => OperatingSystem.IsWindows() &&
        QueryThreadCycleTime(GetCurrentThread(), out ulong cycles) != 0 ? cycles : 0;
    private ulong _threadCycles;
    private long _musicTicks;
    private long _pickupTicks, _driverTicks, _settleTicks;
    private ulong _draws;
    private FrameTrace[] _trace;
    private long _beforeDraw, _afterDraw, _firstPhysics, _chunkTicks, _hazardTicks, _rivalSpawnTicks;
    private TimeSpan _jit, _pause;
    private EndlessBenchmarkDriver _driver;
    private bool _drive;
    private bool _roadLifecycle;
    private RoadPhase _roadPhase;
    private double _phaseSeconds;
    private bool _gpuTiming = true;
    private int _minRivals = int.MaxValue;
    private int _undrawnIntervals;
    private float _startZ;
    private void BeforeDraw() => _beforeDraw = Stopwatch.GetTimestamp();
    private void AfterDraw() => _afterDraw = Stopwatch.GetTimestamp();
    private FrameSample[] _samples;
    private int _sampleCount;
    private long _lastFrame;
    private int _missed60;
    private float _furthestZ;
    private Kart _roadKart;
    private const int RoadSeed = 1337;
    private string _scenario = string.Empty;
    private string _outputDirectory = string.Empty;
    private double _warmupSeconds = 5.0;
    private double _durationSeconds = 15.0;
    private double _readySeconds;
    private double _measureSeconds;
    private bool _active;
    private bool _drawSignalsConnected;
    private bool _measuring;
    private bool _initialized;
    private long _managedAllocationStart;
    private int _gc0Start;
    private int _gc1Start;
    private int _gc2Start;
    private long _workingSetStart;
    private Rid _viewportRid;
    private Rid _worldRid;
    private int _activityStage;
    private bool _audioStress;
    private double _audioStressAccumulator;
    private Vector3 _lastActivityTarget = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
    private IReadOnlyList<PerfProbeSnapshot> _startupHotspots = Array.Empty<PerfProbeSnapshot>();

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ParseArguments();
        if (string.IsNullOrWhiteSpace(_scenario))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            return;
        }

        // Run before the shell loads settings. Use a dedicated profile so
        // benchmark scores and garage selections stay out of player saves.
        if (!HarnessProfile.IsConfigured)
            HarnessProfile.Configure(Path.Combine(_outputDirectory, "profile"));

        // The benchmark node is present in normal play too. Only reserve the
        // sample buffer when a command-line scenario actually needs it.
        _samples = new FrameSample[MaxSamples];
        _trace = new FrameTrace[MaxSamples];
        RenderingServer.FramePreDraw += BeforeDraw;
        RenderingServer.FramePostDraw += AfterDraw;
        _drawSignalsConnected = true;
        _active = true;
        if (_gpuTiming)
        {
            _viewportRid = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(_viewportRid, true);
        }
        PerfProbe.Enabled = true;
        GD.Print($"PERF benchmark requested: scenario={_scenario}, warmup={_warmupSeconds:F1}s, duration={_durationSeconds:F1}s");
        CallDeferred(nameof(InitializeScenario));
    }

    public override void _ExitTree()
    {
        if (_drawSignalsConnected)
        {
            RenderingServer.FramePreDraw -= BeforeDraw;
            RenderingServer.FramePostDraw -= AfterDraw;
            _drawSignalsConnected = false;
            _driver?.Clear();
        }
        if (_viewportRid.IsValid)
        {
            RenderingServer.ViewportSetMeasureRenderTime(_viewportRid, false);
            _viewportRid = default;
        }
    }

    public void InitializeScenario()
    {
        if (_initialized)
            return;

        _initialized = true;
        if (_gpuTiming && RetroNeonCabShell.Instance?.PixelWorld is { RenderTargetUpdateMode: SubViewport.UpdateMode.Always } world)
        {
            _worldRid = world.GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(_worldRid, true);
        }
        if (_scenario is "solo-default" or "pickup-dropoff" or "solo-max" or "visual-worst")
        {
            GameManager manager = GameManager.Instance;
            RetroNeonCabShell shell = GetParent()?.GetNodeOrNull<RetroNeonCabShell>("RetroNeonCabShell");
            if (manager == null || shell == null)
            {
                GD.PushError("PERF benchmark could not find GameManager or RetroNeonCabShell.");
                GetTree().Quit(2);
                return;
            }

            manager.SoloAiCount = _scenario is "solo-max" or "visual-worst" ? 6 : 2;
            // Keep the automated delivery workload active. A normal quota can
            // pause the scene on the results screen after only three fares.
            if (_scenario == "pickup-dropoff" && TaxiMode.Instance is { } taxi)
            {
                taxi.WinningCashTarget = int.MaxValue;
                taxi.MatchDurationSeconds = Math.Max(taxi.MatchDurationSeconds, _warmupSeconds + _durationSeconds + 10.0);
            }
            GD.Seed(RoadSeed);
            shell.StartRun();
        }
        else if (_scenario is "endless-road" or "endless-six")
        {
            RetroNeonCabShell shell = GetParent()?.GetNodeOrNull<RetroNeonCabShell>("RetroNeonCabShell");
            if (shell == null)
            {
                GD.PushError("PERF benchmark could not find RetroNeonCabShell for endless-road.");
                GetTree().Quit(2);
                return;
            }

            // Use the real spawn ramp and wait for the whole pack before sampling.
            // Only this benchmark process overrides the usual four-rival cap.
            if (_scenario == "endless-six")
            {
                var settings = EndlessRoadMode.Instance.Settings;
                settings.StartingRivals = settings.MaxRivals = 6;
            }
            _roadKart = GetParent().GetNode<Kart>("Kart");
            if (_drive) _driver = new EndlessBenchmarkDriver();
            if (!_roadLifecycle)
                shell.StartEndlessRoadWithSeed(RoadSeed);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_firstPhysics == 0) _firstPhysics = Stopwatch.GetTimestamp();
        if (_active && _driver != null && EndlessRoadMode.Instance.State == EndlessRoadMode.RunState.Running)
            _driver.Tick(_roadKart);
        if (!_active || _scenario != "pickup-dropoff" || TaxiMode.Instance?.MatchActive != true)
            return;

        Kart kart = GameManager.Instance?.GetKart(1);
        if (!IsInstanceValid(kart))
            return;

        Vector3 target = kart.HasPassenger()
            ? TaxiMode.Instance.GetPlayerDestination(1)
            : TaxiMode.Instance.GetNearestPickupPosition(kart.GlobalPosition);
        if (target == Vector3.Zero)
            return;

        if (_lastActivityTarget.DistanceSquaredTo(target) > 0.25f)
        {
            kart.GlobalPosition = target + Vector3.Up * 0.65f;
            kart.Rotation = Vector3.Zero;
            _lastActivityTarget = target;
            _activityStage++;
        }

        kart.LinearVelocity = Vector3.Zero;
        kart.AngularVelocity = Vector3.Zero;
    }

    public override void _Process(double delta)
    {
        if (!_active)
            return;

        if (!_measuring)
        {
            if (!_roadLifecycle && !ScenarioIsReady())
                return;

            // Warm the measurement path too. A first-use JIT on the first
            // measured frame used to be charged to the game.
            if (_readySeconds == 0)
            {
                _lastFrame = Stopwatch.GetTimestamp();
                RecordTrace(_lastFrame);
                _samples[0] = new FrameSample(0, _viewportRid, _worldRid);
            }
            _readySeconds += delta;
            if (_readySeconds >= _warmupSeconds)
            {
                BeginMeasurement();
                if (_roadLifecycle)
                {
                    _roadPhase = RoadPhase.Launch;
                    RetroNeonCabShell.Instance.StartEndlessRoadWithSeed(RoadSeed);
                }
            }
            return;
        }

        if (_audioStress)
        {
            _audioStressAccumulator += delta;
            if (_audioStressAccumulator >= 0.1)
            {
                _audioStressAccumulator -= 0.1;
                Vector3 position = GameManager.Instance?.GetKart(1)?.GlobalPosition ?? Vector3.Zero;
                AudioManager.Instance?.PlayWorld(AudioManager.Cue.CollisionMedium, position, -12.0f);
            }
        }

        // Engine delta can be smoothed or clamped. Count real main-loop
        // intervals including stalls. Let the runtime collect as in normal play.
        long now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(_lastFrame, now).TotalSeconds;
        RecordTrace(now);
        _lastFrame = now;
        _samples[_sampleCount++] = new FrameSample(elapsed * 1000.0, _viewportRid, _worldRid);
        if (elapsed > 1.0 / 60.0) _missed60++;
        if (_roadKart != null) _furthestZ = Mathf.Max(_furthestZ, _roadKart.GlobalPosition.Z);
        _measureSeconds += elapsed;
        if (_sampleCount == MaxSamples ||
            (_roadKart != null && EndlessRoadMode.Instance.State == EndlessRoadMode.RunState.GameOver))
            FinishMeasurement();
        else if (_roadLifecycle)
            AdvanceRoadLifecycle(elapsed);
        else if (_measureSeconds >= _durationSeconds)
            FinishMeasurement();
    }

    private void AdvanceRoadLifecycle(double elapsed)
    {
        _phaseSeconds += elapsed;
        if (_roadPhase is RoadPhase.Launch or RoadPhase.Retry)
        {
            if (EndlessRoadMode.Instance.State == EndlessRoadMode.RunState.Running)
            {
                _roadPhase = _roadPhase == RoadPhase.Launch ? RoadPhase.Driving : RoadPhase.RetryDriving;
                _phaseSeconds = 0;
            }
        }
        else if (_roadPhase == RoadPhase.Driving && _phaseSeconds >= _durationSeconds)
        {
            _roadPhase = RoadPhase.Retry;
            _phaseSeconds = 0;
            RetroNeonCabShell.Instance.RestartRun();
        }
        else if (_roadPhase == RoadPhase.RetryDriving && _phaseSeconds >= 3.0)
        {
            FinishMeasurement();
        }
    }

    private void RecordTrace(long now)
    {
        double ms = 1000.0 / Stopwatch.Frequency;
        long pre = Math.Clamp(_beforeDraw, _lastFrame, now);
        long post = Math.Clamp(_afterDraw, pre, now);
        long physics = Math.Clamp(_firstPhysics == 0 ? now : _firstPhysics, post, now);
        _firstPhysics = 0;
        long stream = PerfProbe.ElapsedTicks(PerfHotspot.EndlessChunkCreate);
        long music = PerfProbe.ElapsedTicks(PerfHotspot.MusicChange);
        long hazard = PerfProbe.ElapsedTicks(PerfHotspot.EndlessHazardSpawn);
        long rivalSpawn = PerfProbe.ElapsedTicks(PerfHotspot.EndlessRivalSpawn);
        long pickups = PerfProbe.ElapsedTicks(PerfHotspot.PickupZonePhysics);
        long drivers = PerfProbe.ElapsedTicks(PerfHotspot.AiControllerPhysics);
        long settles = PerfProbe.ElapsedTicks(PerfHotspot.TaxiDropoffSettles);
        ulong draws = (ulong)Engine.GetFramesDrawn();
        ulong cycles = ReadCycles();
        if (draws == _draws) _undrawnIntervals++;
        TimeSpan jit = JitInfo.GetCompilationTime();
        TimeSpan pause = GC.GetTotalPauseDuration();
        int active = 0, wrecks = 0, chunk = -1;
        float z = 0, distance = 0;
        if (_roadKart != null && EndlessRoadRivalDirector.Instance is { } director)
        {
            z = _roadKart.GlobalPosition.Z;
            var chunks = EndlessRoadStreamer.Instance?.ActiveChunks;
            if (chunks is { Count: > 0 }) chunk = chunks[^1].ChunkIndex;
            var pack = director.Rivals;
            for (int i = 0; i < pack.Count; i++)
            {
                var car = pack[i];
                if (!IsInstanceValid(car) || !car.IsInsideTree() || !car.IsPhysicsProcessing() ||
                    !car.CanProcess() || car.IsQueuedForDeletion()) continue;
                Vector3 p = car.GlobalPosition;
                distance = Mathf.Max(distance, Mathf.Abs(p.Z - z));
                if (p.Y < -2 || chunks == null || chunks.Count == 0 || p.Z < chunks[0].EntryPoint.Z) continue;
                active++;
                if (car.State == EndlessRoadRival.RivalState.Disabled) wrecks++;
            }
            _minRivals = Math.Min(_minRivals, active);
        }
        _trace[_sampleCount] = new((pre - _lastFrame) * ms, (post - pre) * ms,
            (physics - post) * ms, (now - physics) * ms, (stream - _chunkTicks) * ms,
            (jit - _jit).TotalMilliseconds, (pause - _pause).TotalMilliseconds, z, active, wrecks, distance, chunk,
            (music - _musicTicks) * ms, draws - _draws, cycles > _threadCycles ? cycles - _threadCycles : 0,
            _roadPhase, (hazard - _hazardTicks) * ms, (rivalSpawn - _rivalSpawnTicks) * ms,
            (pickups - _pickupTicks) * ms, (drivers - _driverTicks) * ms, (settles - _settleTicks) * ms);
        _pickupTicks = pickups;
        _driverTicks = drivers;
        _settleTicks = settles;
        _threadCycles = cycles;
        _draws = draws;
        _musicTicks = music;
        _jit = jit;
        _pause = pause;
        _chunkTicks = stream;
        _hazardTicks = hazard;
        _rivalSpawnTicks = rivalSpawn;
    }

    private bool ScenarioIsReady()
    {
        // Endless Road never activates a taxi match, so it is answered before that guard.
        if (_roadKart != null)
            return EndlessRoadMode.Instance?.State == EndlessRoadMode.RunState.Running &&
                (_scenario != "endless-six" || EndlessRoadRivalDirector.Instance?.RivalCount == 6);

        if (TaxiMode.Instance?.MatchActive != true || GameManager.Instance == null)
            return false;

        return _scenario switch
        {
            "solo-default" => GameManager.Instance.GetRegisteredPlayerCount() >= 3,
            "pickup-dropoff" => GameManager.Instance.GetRegisteredPlayerCount() >= 3,
            "solo-max" => GameManager.Instance.GetRegisteredPlayerCount() >= 7,
            "visual-worst" => GameManager.Instance.GetRegisteredPlayerCount() >= 7,
            "multiplayer-host" => Multiplayer.IsServer() && Multiplayer.GetPeers().Length >= 1 && GameManager.Instance.GetRegisteredPlayerCount() >= 2,
            "multiplayer-client" => !Multiplayer.IsServer() && Multiplayer.GetUniqueId() > 1 && GameManager.Instance.GetRegisteredPlayerCount() >= 2,
            _ => false
        };
    }

    private void BeginMeasurement()
    {
        _startupHotspots = PerfProbe.Capture();
        _ = CaptureNetworkStatistics();
        PerfProbe.Reset();
        _minRivals = int.MaxValue;
        _undrawnIntervals = 0;
        _chunkTicks = 0;
        _hazardTicks = 0;
        _rivalSpawnTicks = 0;
        _musicTicks = 0;
        _pickupTicks = _driverTicks = _settleTicks = 0;
        _draws = (ulong)Engine.GetFramesDrawn();
        _managedAllocationStart = GC.GetAllocatedBytesForCurrentThread();
        _gc0Start = GC.CollectionCount(0);
        _gc1Start = GC.CollectionCount(1);
        _gc2Start = GC.CollectionCount(2);
        _workingSetStart = Process.GetCurrentProcess().WorkingSet64;
        _measuring = true;
        GD.Print($"PERF measurement started: {_scenario}");
        _startZ = _roadKart?.GlobalPosition.Z ?? 0;
        _jit = JitInfo.GetCompilationTime();
        _pause = GC.GetTotalPauseDuration();
        _firstPhysics = 0;
        _threadCycles = ReadCycles();
        _lastFrame = Stopwatch.GetTimestamp();
    }

    private void FinishMeasurement()
    {
        _active = false;
        _measuring = false;
        if (_worldRid.IsValid)
            RenderingServer.ViewportSetMeasureRenderTime(_worldRid, false);

        long managedAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - _managedAllocationStart;
        int gc0 = GC.CollectionCount(0) - _gc0Start;
        int gc1 = GC.CollectionCount(1) - _gc1Start;
        int gc2 = GC.CollectionCount(2) - _gc2Start;
        long workingSetEnd = Process.GetCurrentProcess().WorkingSet64;
        var network = CaptureNetworkStatistics();
        IReadOnlyList<PerfProbeSnapshot> hotspots = PerfProbe.Capture();

        Directory.CreateDirectory(_outputDirectory);
        string safeScenario = _scenario.Replace(' ', '-');
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string csvPath = Path.Combine(_outputDirectory, $"{safeScenario}-{stamp}-frames.csv");
        string jsonPath = Path.Combine(_outputDirectory, $"{safeScenario}-{stamp}-summary.json");
        WriteCsv(csvPath);

        var summary = new
        {
            scenario = _scenario,
            utc = DateTime.UtcNow,
            build = IsDebugBuild() ? "Debug C# assembly" : "Release C# assembly",
            godot = Engine.GetVersionInfo()["string"].AsString(),
            renderer = RenderingServer.GetCurrentRenderingDriverName(),
            display = DisplayServer.GetName(),
            samples = _sampleCount,
            measured_seconds = _measureSeconds,
            wall_fps = _sampleCount / _measureSeconds,
            frames_over_60hz = _missed60,
            intervals_without_draw = _undrawnIntervals,
            requested_seconds = _durationSeconds,
            steer = _driver != null,
            gpu_timing_enabled = _gpuTiming,
            start_z = _startZ,
            finish_z = _roadKart?.GlobalPosition.Z ?? 0,
            minimum_live_rivals = _minRivals == int.MaxValue ? 0 : _minRivals,
            chunks_advanced = _trace[_sampleCount - 1].Chunk - _trace[0].Chunk,
            resolution = GetWindow().Size.ToString(),
            tick_limit = Engine.MaxFps,
            road_seed = _roadKart == null ? 0 : RoadSeed,
            road_lifecycle = _roadLifecycle,
            highway_rivals_at_finish = EndlessRoadRivalDirector.Instance?.RivalCount ?? 0,
            furthest_z = _furthestZ,
            activity_transitions = _activityStage,
            city_rng_seed = _scenario is "solo-default" or "pickup-dropoff" or "solo-max" or "visual-worst" ? RoadSeed : 0,
            delivery_active_at_finish = _scenario == "pickup-dropoff" && TaxiMode.Instance?.MatchActive == true,
            audio_stress = _audioStress,
            metrics = new
            {
                fps = Stats(s => s.Fps),
                frame_ms = Stats(s => s.FrameMs),
                main_process_ms = Stats(s => s.ProcessMs),
                physics_ms = Stats(s => s.PhysicsMs),
                render_cpu_ms = Stats(s => s.RenderCpuMs),
                gpu_ms = Stats(s => s.GpuMs),
                draw_calls = Stats(s => s.DrawCalls),
                rendered_objects = Stats(s => s.RenderObjects),
                node_count = Stats(s => s.Nodes),
                static_memory_bytes = Stats(s => s.StaticMemoryBytes),
                video_memory_bytes = Stats(s => s.VideoMemoryBytes),
                active_physics_objects = Stats(s => s.ActivePhysicsObjects),
                collision_pairs = Stats(s => s.CollisionPairs)
            },
            managed = new
            {
                allocated_bytes = managedAllocatedBytes,
                allocated_bytes_per_second = managedAllocatedBytes / Math.Max(0.001, _measureSeconds),
                gc_gen0 = gc0,
                gc_gen1 = gc1,
                gc_gen2 = gc2,
                working_set_start_bytes = _workingSetStart,
                working_set_end_bytes = workingSetEnd
            },
            network,
            rpc_events = Enum.GetValues<PerfEvent>().ToDictionary(e => e.ToString(), PerfProbe.GetEventCount),
            startup_hotspots = _startupHotspots,
            hotspots
        };

        File.WriteAllText(jsonPath, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"PERF_RESULT scenario={_scenario} fps_avg={summary.metrics.fps.avg:F2} frame_p95_ms={summary.metrics.frame_ms.p95:F3} process_avg_ms={summary.metrics.main_process_ms.avg:F3} physics_avg_ms={summary.metrics.physics_ms.avg:F3} render_cpu_avg_ms={summary.metrics.render_cpu_ms.avg:F3} gpu_avg_ms={summary.metrics.gpu_ms.avg:F3} draw_calls_avg={summary.metrics.draw_calls.avg:F1} alloc_Bps={summary.managed.allocated_bytes_per_second:F0}");
        GD.Print($"PERF_OUTPUT {jsonPath}");
        FinishBenchmark();
    }

    private async void FinishBenchmark()
    {
        // Let the audio server release active playbacks before Godot tears
        // down the managed runtime. This runs after the results are on disk.
        SceneTree tree = GetTree();
        tree.Paused = true;
        EndlessRoadDirector.Instance?.Deactivate();
        EndlessRoadMode.Instance?.ResetRun();
        AudioManager.Instance?.QueueFree();
        Node game = GetParent();
        if (game != null && game != tree.Root)
        {
            // This runner must outlive the scene it frees.
            Reparent(tree.Root, false);
            if (tree.CurrentScene == game)
                tree.CurrentScene = null;
            game.QueueFree();
        }
        long start = Stopwatch.GetTimestamp();
        for (int frame = 0; frame < 20; frame++)
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 300)
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        for (int pass = 0; pass < 2; pass++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        GC.Collect();
        tree.Quit();
    }

    private object CaptureNetworkStatistics()
    {
        if (Multiplayer.MultiplayerPeer is not ENetMultiplayerPeer enet || enet.Host == null)
            return new { active = false, sent_packets = 0L, received_packets = 0L, sent_bytes = 0L, received_bytes = 0L };

        long sentBytes = (long)enet.Host.PopStatistic(ENetConnection.HostStatistic.SentData);
        long sentPackets = (long)enet.Host.PopStatistic(ENetConnection.HostStatistic.SentPackets);
        long receivedBytes = (long)enet.Host.PopStatistic(ENetConnection.HostStatistic.ReceivedData);
        long receivedPackets = (long)enet.Host.PopStatistic(ENetConnection.HostStatistic.ReceivedPackets);
        return new
        {
            active = true,
            sent_packets = sentPackets,
            received_packets = receivedPackets,
            sent_bytes = sentBytes,
            received_bytes = receivedBytes,
            sent_packets_per_second = sentPackets / Math.Max(0.001, _measureSeconds),
            received_packets_per_second = receivedPackets / Math.Max(0.001, _measureSeconds),
            sent_bytes_per_second = sentBytes / Math.Max(0.001, _measureSeconds),
            received_bytes_per_second = receivedBytes / Math.Max(0.001, _measureSeconds)
        };
    }

    private StatSummary Stats(Func<FrameSample, double> selector)
    {
        if (_sampleCount == 0)
            return new StatSummary(0.0, 0.0, 0.0, 0.0, 0.0, 0.0);

        double[] values = new double[_sampleCount];
        double sum = 0.0;
        for (int i = 0; i < _sampleCount; i++)
        {
            values[i] = selector(_samples[i]);
            sum += values[i];
        }
        Array.Sort(values);
        return new StatSummary(
            sum / _sampleCount,
            values[0],
            values[^1],
            Percentile(values, 0.50),
            Percentile(values, 0.95),
            Percentile(values, 0.99));
    }

    private static double Percentile(double[] sorted, double percentile)
    {
        int index = Mathf.Clamp((int)Math.Ceiling(percentile * sorted.Length) - 1, 0, sorted.Length - 1);
        return sorted[index];
    }

    private void WriteCsv(string path)
    {
        using var writer = new StreamWriter(path);
        writer.WriteLine("frame_ms,fps,main_process_ms,physics_ms,render_cpu_ms,gpu_ms,draw_calls,rendered_objects,node_count,static_memory_bytes,video_memory_bytes,active_physics_objects,collision_pairs,pre_ms,draw_ms,tail_ms,physics_phase_ms,stream_ms,jit_ms,gc_ms,z,live_rivals,wrecks,max_gap,chunk,music_ms,drawn,main_cycles,road_phase,hazard_spawn_ms,rival_spawn_ms,pickup_ms,ai_ms,settle_ms");
        for (int i = 0; i < _sampleCount; i++)
        {
            FrameSample s = _samples[i];
            FrameTrace t = _trace[i];
            writer.WriteLine(FormattableString.Invariant($"{s.FrameMs:F6},{s.Fps:F3},{s.ProcessMs:F6},{s.PhysicsMs:F6},{s.RenderCpuMs:F6},{s.GpuMs:F6},{s.DrawCalls:F0},{s.RenderObjects:F0},{s.Nodes:F0},{s.StaticMemoryBytes:F0},{s.VideoMemoryBytes:F0},{s.ActivePhysicsObjects:F0},{s.CollisionPairs:F0},{t.PreMs:F4},{t.DrawMs:F4},{t.TailMs:F4},{t.PhysicsMs:F4},{t.StreamMs:F4},{t.JitMs:F4},{t.GcMs:F4},{t.Z:F3},{t.Rivals},{t.Wrecks},{t.FurthestRival:F2},{t.Chunk},{t.MusicMs:F4},{t.Draws},{t.ThreadCycles},{t.RoadPhase},{t.HazardMs:F4},{t.RivalSpawnMs:F4},{t.PickupMs:F4},{t.DriverMs:F4},{t.SettleMs:F4}"));
        }
    }

    private void ParseArguments()
    {
        foreach (string arg in OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()).Distinct())
        {
            if (arg.StartsWith("--perf-scenario=", StringComparison.OrdinalIgnoreCase))
                _scenario = arg["--perf-scenario=".Length..].Trim().ToLowerInvariant();
            else if (arg.StartsWith("--perf-output=", StringComparison.OrdinalIgnoreCase))
                _outputDirectory = arg["--perf-output=".Length..].Trim();
            else if (arg.StartsWith("--perf-warmup=", StringComparison.OrdinalIgnoreCase) &&
                double.TryParse(arg["--perf-warmup=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double warmup))
                _warmupSeconds = Math.Max(0.0, warmup);
            else if (arg.StartsWith("--perf-duration=", StringComparison.OrdinalIgnoreCase) &&
                double.TryParse(arg["--perf-duration=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double duration))
                _durationSeconds = Math.Max(1.0, duration);
            else if (arg == "--perf-drive")
                _drive = true;
            else if (arg == "--perf-road-lifecycle")
                _roadLifecycle = true;
            else if (arg == "--perf-no-gpu-timestamps")
                _gpuTiming = false;
            else if (arg.Equals("--perf-audio-stress", StringComparison.OrdinalIgnoreCase))
                _audioStress = true;
        }
        _roadLifecycle &= _scenario == "endless-road";

        if (string.IsNullOrWhiteSpace(_outputDirectory))
            _outputDirectory = ProjectSettings.GlobalizePath("res://artifacts/performance");
    }

    private static bool IsDebugBuild()
    {
#if DEBUG
        return true;
#else
        return false;
#endif
    }
}
