using Godot;
using System;
using System.Collections.Generic;

public partial class RetroNeonCabShell : CanvasLayer
{
    [Export] public NodePath KartPath { get; set; } = "../Kart";
    [Export] public NodePath PostProcessMeshPath { get; set; } = "../Camera3D/MeshInstance3D";
    [Export] public int DefaultPixelation { get; set; } = 4;

    private const string VersionText = "v1.86 - PAIN TAXI EDITION";
    private const string SettingsPath = "user://pain_taxi_settings.cfg";
    private const int PitRepairCost = 100;
    private static string ResolvedSettingsPath => HarnessProfile.Resolve(SettingsPath);

    private enum ShellScreen
    {
        Main,
        Multiplayer,
        Gameplay,
        Paused,
        Settings,
        Credits,
        Results,
        CrownGarage
    }

    public static RetroNeonCabShell Instance { get; private set; }

    private Control _shellRoot;
    private Control _crtWarp;
    private Control _mainMenuScreen;
    private Control _multiplayerScreen;
    private Control _gameplayScreen;
    private Control _pauseScreen;
    private Control _settingsScreen;
    private Control _creditsScreen;
    private Control _resultsScreen;
    private Control _crownGarageScreen;
    private CrownShowroom _crownShowroom;
    private RetroScanlineOverlay _scanlineOverlay;
    private RetroVignetteOverlay _crtOverlay;

    private Label _scoreLabel;
    private Label _boostLabel;
    private RetroSpeedometer _speedometer;
    private Label _timerLabel;
    private Label _rankLabel;
    private double _playTime;
    private Button _hostButton;
    private Button _joinButton;
    private Label _pauseRivalsLabel;
    private Label _checkpointLabel;
    private Label _objectiveDirectionLabel;
    private Label _statusLabel;
    private ProgressBar _panicBar;
    private Label _stopLabel;
    private Label _countdownLabel;
    private Label _objectiveLabel;
    private Label _resultTitleLabel;
    private Label _resultGradeLabel;
    private Label _vehicleSubtitleLabel;
    
    private bool _wasBoarding = false;
    private float _goLabelAlpha = 0.0f;

    /// <summary>
    /// Centralised kart-control prompt priority. Each frame every subsystem
    /// (pickup zone, repair shop, ...) registers its desired prompt via
    /// <see cref="RequestKartPrompt"/>; the highest-priority one renders on
    /// the shared _stopLabel. Higher enum value = higher priority.
    /// </summary>
    public enum KartPrompt { None = 0, Stop = 1, Wait = 2, Go = 3 }
    private KartPrompt _activePromptKind = KartPrompt.None;
    private Color _activePromptTint = Colors.White;
    private string _activePromptText = string.Empty;
    // Time the current prompt was first requested, used for the GO fade.
    private ulong _activePromptStartedMs;

    // Tracks the previous frame's repair-shop-in-progress state so we can
    // emit a one-shot GO when the repair finishes (without that we'd just
    // flip back to STOP the frame after completion).
    private bool _wasRepairInProgress;

    private enum FareHudState
    {
        Vacant,
        Boarding,
        Hired,
        Settling
    }

    /// <summary>
    /// Request a kart-control prompt for this frame. Higher-priority prompts
    /// replace lower-priority ones (Go > Wait > Stop). Equal-priority prompts
    /// keep the first one (don't flicker between callers).
    /// </summary>
    public void RequestKartPrompt(KartPrompt kind, Color tint, string text)
    {
        if ((int)kind <= (int)KartPrompt.None) return;
        if ((int)kind < (int)_activePromptKind) return;
        if ((int)kind > (int)_activePromptKind)
        {
            _activePromptKind = kind;
            _activePromptTint = tint;
            _activePromptText = text;
            _activePromptStartedMs = Time.GetTicksMsec();
        }
        else if (_activePromptText != text)
        {
            // Same priority but different caller (e.g. WAIT from repair shop
            // vs WAIT from pickup zone); keep existing text to avoid flicker.
        }
    }
    private Label _resultSummaryLabel;
    private Label _resultStandingsLabel;
    private Label _resultRecordLabel;
    private Button _resultPrimaryButton;
    private Button _pitRepairButton;
    private Button _pitArmorButton;
    private Button _pitNitrousButton;
    private Button _pitRadarButton;
    private Label _weaponLabel;
    private Label _connectionStatusLabel;
    private LineEdit _joinAddressField;
    private LineEdit _playerNameField;
    private Label _driftMetersLabel;
    private Label _pauseSpeedLabel;
    private Label _pauseDriftLabel;
    private Label _volumeLabel;
    private HSlider _volumeSlider;
    private Label _pixelLabel;
    private Button _audioButton;
    private Button _scanlineButton;
    private Button _crtButton;
    private Button _reducedMotionButton;
    private Button _dailyRunButton;
    private Label _vehicleLabel;
    private Control _crownCustomization;
    private Button _crownRoofSignButton;
    private Button[] _crownSwatchButtons = Array.Empty<Button>();
    private ColorRect[] _crownSwatchIndicators = Array.Empty<ColorRect>();
    private Button[] _crownViewButtons = Array.Empty<Button>();
    private Label _crownGaragePaintLabel;
    private Label _crownGarageStatusLabel;
    private readonly Dictionary<int, Button> _pixelButtons = new();

    private FontFile _fontBody;
    private FontFile _fontPixel;
    private FontFile _fontOrbitron;
    private FontFile _fontScript;
    private Kart _kart;
    private ShaderMaterial _postProcessMaterial;
    private MeshInstance3D _postProcessMesh;
    private Transform3D _kartInitialTransform;
    private bool _hasKartInitialTransform;
    private bool _pendingStartRun;
    private bool _pendingStartEndless;
    private int? _pendingSeedOverride;
    private bool _modeEventsWired;
    private bool _endlessRoadActive;
    private bool _endlessResultsShown;
    private int _announcedUnlockMask = -1;
    private int _awaitingBindingIndex = -1;
    private readonly List<Button> _bindingButtons = new();
    private Label _bindingStatusLabel;

    private ShellScreen _currentScreen = ShellScreen.Main;
    private ShellScreen _previousScreen = ShellScreen.Main;
    private readonly List<System.Action> _modalViewportSyncs = new();
    private int _pixelationFactor;
    private float _masterVolume = 80.0f;
    private bool _audioEnabled = true;
    private bool _scanlinesEnabled = true;
    private bool _crtEnabled = true;
    private bool _reducedMotion;
    private int _crownPaintIndex;
    private int _crownSelectedView;
    private bool _crownRoofSignVisible = true;
    private int _selectedVehicleOption;
    private double _score;
    private double _driftMeters;
    private ulong _lastFareReceiptSeen;

    // Cached HUD dirty tracking to eliminate per-frame allocations
    private int _cachedScore = int.MinValue;
    private int _cachedMult = int.MinValue;
    private int _cachedHealth = int.MinValue;
    private int _cachedBoostPct = int.MinValue;
    private int _cachedDist = int.MinValue;
    private int _cachedMph = int.MinValue;
    private int _cachedCountdownSec = int.MinValue;
    private int _cachedObjectiveDistance = int.MinValue;
    private bool _cachedObjectiveDropoff;
    private bool _cachedObjectiveSearching;
    private Color _cachedObjectiveColor = new(-1.0f, -1.0f, -1.0f, -1.0f);
    private int _cachedTimerSec = int.MinValue;
    private int _cachedRank = int.MinValue;
    private int _cachedRankTotal = int.MinValue;
    private EndlessRoadMode.RunState _cachedErState = (EndlessRoadMode.RunState)(-1);
    private Label _floatingCashLabel;
    private PanelContainer _passengerSpeechPanel;
    private Label _passengerSpeechLabel;
    private ulong _lastPassengerSpeechMs;
    private string _lastPassengerSpeechText = string.Empty;

    public override void _Ready()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        _pixelationFactor = Mathf.Clamp(DefaultPixelation, 1, 16);

        LoadFonts();
        ResolveSceneReferences();
        LoadSettings();
        InputBindings.LoadAndApply();
        BuildShell();
        WireNetworkEvents();
        SetPixelation(_pixelationFactor);
        SetScanlinesEnabled(_scanlinesEnabled);
        SetCrtEnabled(_crtEnabled);
        SetReducedMotion(_reducedMotion);
        ApplyMasterVolume(_masterVolume);
        ShowScreen(ShellScreen.Main);

        if (_pendingStartRun)
            CallDeferred(_pendingStartEndless ? nameof(StartEndlessRoad) : nameof(StartRun));

        GetViewport().SizeChanged += UpdateCrtTransform;
        GetViewport().SizeChanged += SyncModalViewports;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;

        if (IsInstanceValid(GetViewport()))
        {
            GetViewport().SizeChanged -= UpdateCrtTransform;
            GetViewport().SizeChanged -= SyncModalViewports;
        }

        _modalViewportSyncs.Clear();

        if (GetTree() != null)
            GetTree().Paused = false;

        if (MultiplayerManager.Instance != null)
            MultiplayerManager.Instance.ConnectionStateChanged -= OnConnectionStateChanged;

        if (EndlessRoadMode.Instance != null)
        {
            EndlessRoadMode.Instance.ScoreChanged -= OnEndlessScoreChanged;
            EndlessRoadMode.Instance.StateChanged -= OnEndlessStateChanged;
        }

        if (_modeEventsWired && TaxiMode.Instance != null)
        {
            TaxiMode.Instance.MatchStateChanged -= OnMatchStateChanged;
            TaxiMode.Instance.ScoreboardChanged -= OnScoreboardChanged;
            TaxiMode.Instance.CheckpointChanged -= OnCheckpointChanged;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (_awaitingBindingIndex >= 0)
        {
            CaptureBinding(@event);
            return;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            AudioManager.Instance?.PlayUiBack();
            if (_currentScreen == ShellScreen.Gameplay)
                TogglePause();
            else if (_currentScreen == ShellScreen.Paused)
                ResumeRun();
            else if (_currentScreen == ShellScreen.Settings)
                CloseSettings();
            else if (_currentScreen == ShellScreen.Credits)
                CloseCredits();
            else if (_currentScreen == ShellScreen.Multiplayer)
                ShowScreen(ShellScreen.Main);
            else if (_currentScreen == ShellScreen.Results)
                ExitToMainMenu();
            else if (_currentScreen == ShellScreen.CrownGarage)
                ShowScreen(ShellScreen.Main);

            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        WireModeEvents();

        // Keep the endless road's mode tick and streaming alive even when the shell
        // is not on the gameplay screen (countdown/results live there).
        EndlessRoadDirector.Instance?.Tick((float)delta);

        if (_currentScreen != ShellScreen.Gameplay)
            return;

        // Endless Road owns its own score/distance/health — keep HUD streaming from the mode.
        if (_endlessRoadActive && EndlessRoadMode.Instance != null)
        {
            float erSpeed = EndlessRoadMode.Instance.CurrentSpeedMps;
            if (EndlessRoadMode.Instance.State == EndlessRoadMode.RunState.Running)
                _playTime += delta;
            _driftMeters += erSpeed * delta;
            UpdateGameplayStats(erSpeed);
            // Drive the chunk streamer off the kart's actual Z.
            if (_kart != null && GodotObject.IsInstanceValid(_kart))
                EndlessRoadMode.Instance.UpdateStreamer(_kart.GlobalPosition.Z);
            return;
        }

        float speed = GetKartSpeedMetersPerSecond();
        if (!IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Active)
        {
            _score += delta * (45.0 + speed * 6.0);
            _playTime += delta;
        }
        _driftMeters += speed * delta;

        UpdateGameplayStats(speed);
    }

    public void StartRun()
    {
        if (IsShellReady() == false)
        {
            _pendingStartRun = true;
            _pendingStartEndless = false;
            return;
        }

        _pendingStartRun = false;
        _pendingStartEndless = false;
        _score = 0.0;
        _playTime = 0.0;
        _driftMeters = 0.0;
        _modeEventsWired = false;
        WireModeEvents();
        TrackBuilder.Instance?.SetEndlessPresentation(false);
        _endlessRoadActive = false;
        if (_objectiveLabel != null && TaxiMode.Instance != null)
            _objectiveLabel.Text = $"SHIFT 1  //  QUOTA {TaxiMode.Instance.WinningCashTarget}";
        UpdateGameplayStats(GetKartSpeedMetersPerSecond());
        ShowScreen(ShellScreen.Gameplay);
        AnnounceNewUnlocks();

        if (!IsNetworked())
        {
            GameManager.Instance?.StartSoloSession();
        }
    }

    /// <summary>
    /// Public entry point for the endless mode. The smoke test and the perf benchmark both
    /// need to start a run, and neither should have to reach a private method to do it.
    /// </summary>
    public void StartEndlessRoadRun()
    {
        StartEndlessRoad();
    }

    /// <summary>
    /// The day's shared seed as YYYYMMDD. It follows UTC so players in every timezone get
    /// the same road on the same day, and the value is printed on the results screen so a
    /// run can be compared or replayed.
    /// </summary>
    public static int DailyRunSeed()
    {
        DateTime today = DateTime.UtcNow.Date;
        return today.Year * 10000 + today.Month * 100 + today.Day;
    }

    public void StartDailyRun()
    {
        _pendingSeedOverride = DailyRunSeed();
        StartEndlessRoadRun();
    }

    /// <summary>Starts Endless Road with a caller-supplied reproducible seed.</summary>
    public void StartEndlessRoadWithSeed(int seed)
    {
        _pendingSeedOverride = seed;
        StartEndlessRoadRun();
    }

    /// <summary>
    /// Typed shell state for the scene harness. Values come from mode and kart APIs rather
    /// than rendered labels, so missing or stale text cannot masquerade as telemetry.
    /// </summary>
    public Godot.Collections.Dictionary ObserveHarnessState()
    {
        Kart kart = _kart;
        EndlessRoadMode endless = EndlessRoadMode.Instance;
        TaxiMode taxi = TaxiMode.Instance;
        bool validKart = kart != null && GodotObject.IsInstanceValid(kart);
        bool hasPassenger = validKart && kart.ActivePassenger.HasValue;
        string modeName = _endlessRoadActive ? "endless" : taxi != null ? "taxi" : "unknown";
        int peerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        double score = _endlessRoadActive && endless != null
            ? endless.Score
            : GameManager.Instance?.GetPlayerScore(peerId) ?? _score;
        double timeRemaining = taxi?.TimeRemaining ?? 0.0;
        float settleProgress = taxi?.GetDropoffSettleProgress(peerId) ?? 0.0f;
        bool repairActive = false;
        if (validKart && TrackBuilder.Instance != null)
        {
            RepairShop shop = TrackBuilder.Instance.GetNearestRepairShop(kart.GlobalPosition);
            repairActive = shop != null && shop.IsRepairingPeer(peerId);
        }
        string passengerState = !validKart || (!hasPassenger && kart.BoardingProgress <= 0.0f)
            ? "vacant"
            : kart.BoardingProgress > 0.0f
                ? "boarding"
                : "hired";
        var visibleScreens = new Godot.Collections.Array<string>();
        AddVisibleScreen(visibleScreens, _mainMenuScreen, "main");
        AddVisibleScreen(visibleScreens, _multiplayerScreen, "multiplayer");
        AddVisibleScreen(visibleScreens, _gameplayScreen, "gameplay");
        AddVisibleScreen(visibleScreens, _pauseScreen, "paused");
        AddVisibleScreen(visibleScreens, _settingsScreen, "settings");
        AddVisibleScreen(visibleScreens, _crownGarageScreen, "crown_garage");
        AddVisibleScreen(visibleScreens, _creditsScreen, "credits");
        AddVisibleScreen(visibleScreens, _resultsScreen, "results");

        var result = new Godot.Collections.Dictionary();
        result["screen"] = _currentScreen.ToString().ToLowerInvariant();
        result["actual_screen"] = _currentScreen.ToString().ToLowerInvariant();
        result["visible_screens"] = visibleScreens;
        result["mode"] = modeName;
        result["phase"] = _endlessRoadActive && endless != null
            ? endless.State.ToString().ToLowerInvariant()
            : taxi?.Phase.ToString().ToLowerInvariant() ?? "unknown";
        result["score"] = score;
        result["elapsed_seconds"] = _playTime;
        result["time_remaining_seconds"] = timeRemaining;
        result["distance_meters"] = endless?.DistanceMeters ?? 0.0f;
        result["health"] = _endlessRoadActive && endless != null
            ? endless.Health
            : GameManager.Instance?.GetPlayerHealth(peerId) ?? 100;
        result["boost"] = endless?.Boost ?? 0.0f;
        result["boost_active"] = endless?.IsBoosting ?? false;
        result["repair_active"] = repairActive;
        result["has_passenger"] = hasPassenger;
        result["passenger_state"] = passengerState;
        result["boarding_progress"] = validKart ? kart.BoardingProgress : 0.0f;
        result["dropoff_settle_progress"] = settleProgress;
        result["panic_meter"] = validKart ? kart.PanicMeter : 0.0f;
        result["drift_phase"] = validKart ? kart.CurrentDriftPhase.ToString().ToLowerInvariant() : "none";
        result["drift_amount"] = validKart ? kart.DriftAmount : 0.0f;
        result["drift_meters"] = _driftMeters;
        result["vehicle_option"] = validKart ? kart.VehicleOption : -1;
        result["vehicle_name"] = validKart ? kart.VehicleName : string.Empty;
        result["seed"] = endless?.RunSeed ?? 0;
        result["results_visible"] = _currentScreen == ShellScreen.Results;
        return result;
    }

    private static void AddVisibleScreen(Godot.Collections.Array<string> screens, Control screen, string name)
    {
        if (screen != null && screen.Visible)
            screens.Add(name);
    }

    /// <summary>
    /// Shows today's best on the menu entry, so the daily is meaningful before a run
    /// rather than only afterwards.
    /// </summary>
    private void RefreshDailyRunLabel()
    {
        if (_dailyRunButton == null)
            return;

        int best = RunRecordManager.GetEndlessBest(DailyRunSeed());
        _dailyRunButton.Text = best > 0 ? $"DAILY RUN  •  BEST {best:N0} m" : "DAILY RUN";
    }

    private void StartEndlessRoad()
    {
        if (IsShellReady() == false)
        {
            _pendingStartRun = true;
            _pendingStartEndless = true;
            return;
        }

        _pendingStartRun = false;
        _pendingStartEndless = false;
        // Consumed here so a later unseeded run is not pinned to the daily seed.
        int? seedOverride = _pendingSeedOverride;
        _pendingSeedOverride = null;
        _score = 0.0;
        _playTime = 0.0;
        _driftMeters = 0.0;
        _endlessRoadActive = true;
        _endlessResultsShown = false;
        _modeEventsWired = false;
        WireModeEvents();
        TrackBuilder.Instance?.SetEndlessPresentation(true);
        UpdateGameplayStats(GetKartSpeedMetersPerSecond());
        ShowScreen(ShellScreen.Gameplay);
        AnnounceNewUnlocks();

        if (!IsNetworked())
        {
            EndlessRoadMode.Instance?.StartRun(seedOverride);
            GameManager.Instance?.ResetSoloSession();
            // Bind the rival + score systems to this kart and bring up the road.
            Kart kart = _kart ?? GetNodeOrNull<Kart>(KartPath);
            if (kart != null)
            {
                EndlessRoadSettings settings = EndlessRoadMode.Instance?.Settings;
                float startHeight = settings?.StartHeight ?? 0.65f;
                float startZ = settings?.StartZ ?? 8.0f;
                kart.ResetForRun(new Transform3D(Basis.Identity, new Vector3(0.0f, startHeight, startZ)));
                EndlessRoadDirector.EnsureInTree(this);
                EndlessRoadDirector.Instance?.Activate(kart, true);
            }
        }
    }

    public void HostRush()
    {
        if (MultiplayerManager.Instance == null)
        {
            SetConnectionStatus("MULTIPLAYER MANAGER MISSING", true);
            return;
        }

        Error err = MultiplayerManager.Instance.Host();
        SetConnectionStatus(err == Error.Ok ? "HOSTING RUSH..." : $"HOST ERROR: {err}", err != Error.Ok);
    }

    public void JoinRush()
    {
        if (MultiplayerManager.Instance == null)
        {
            SetConnectionStatus("MULTIPLAYER MANAGER MISSING", true);
            return;
        }

        string address = _joinAddressField?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(address))
            address = "127.0.0.1";

        Error err = MultiplayerManager.Instance.Join(address);
        SetConnectionStatus(err == Error.Ok ? $"CONNECTING TO {address}..." : $"JOIN ERROR: {err}", err != Error.Ok);
    }

    public void SetKart(Kart kart)
    {
        if (kart == null || !GodotObject.IsInstanceValid(kart))
        {
            _kart = null;
            _hasKartInitialTransform = false;
            return;
        }

        _kart = kart;
        _hasKartInitialTransform = true;
        _kartInitialTransform = _kart.GlobalTransform;

        if (_kart.IsLocalPlayer)
        {
            RunRecordManager.RunRecordData records = RunRecordManager.Load();
            _selectedVehicleOption = GetUnlockedVehicleOption(_selectedVehicleOption, _kart.VehicleOptionCount, records);
            _kart.SetCrownPaint(_crownPaintIndex);
            _kart.SetCrownRoofSign(_crownRoofSignVisible);
            _kart.SetVehicleOption(_selectedVehicleOption);
            RefreshGarageLabel(records);
        }
    }

    public void TogglePause()
    {
        if (_currentScreen == ShellScreen.Gameplay)
        {
            UpdatePauseStats();
            ShowScreen(ShellScreen.Paused);
        }
        else if (_currentScreen == ShellScreen.Paused)
        {
            ResumeRun();
        }
    }

    public void ResumeRun()
    {
        ShowScreen(ShellScreen.Gameplay);
    }

    public void RestartRun()
    {
        ResetKart();
        StartRun();
    }

    public void AdvanceOrRestartRun()
    {
        if (!IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission)
        {
            ShowScreen(ShellScreen.Gameplay);
            GameManager.Instance?.ContinueSoloSession();
            return;
        }

        RestartRun();
    }

    public void BuyPitRepair()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryPurchaseRepair(1, PitRepairCost) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyArmorUpgrade()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryPurchaseArmor(1, 200) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyNitrousUpgrade()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryPurchaseNitrous(1, 150) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyRadarUpgrade()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryPurchaseRadar(1, 150) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void ExitToMainMenu()
    {
        if (_endlessRoadActive)
        {
            EndlessRoadDirector.Instance?.Deactivate();
            _endlessRoadActive = false;
        }
        TrackBuilder.Instance?.SetEndlessPresentation(false);
        if (IsNetworked())
            MultiplayerManager.Instance?.Disconnect();
        else
            GameManager.Instance?.ResetSoloSession();
        ResetKart();
        ShowScreen(ShellScreen.Main);
    }

    public void OpenSettings(string fromScreen)
    {
        _previousScreen = fromScreen.Equals("pause", StringComparison.OrdinalIgnoreCase) || _currentScreen == ShellScreen.Paused
            ? ShellScreen.Paused
            : ShellScreen.Main;
        ShowScreen(ShellScreen.Settings);
    }

    public void CloseSettings()
    {
        // Leaving the screen must end any key capture, or gameplay would keep eating input.
        _awaitingBindingIndex = -1;
        ShowScreen(_previousScreen == ShellScreen.Paused ? ShellScreen.Paused : ShellScreen.Main);
    }

    public void OpenCredits()
    {
        ShowScreen(ShellScreen.Credits);
    }

    public void CloseCredits()
    {
        ShowScreen(ShellScreen.Main);
    }

    public void SetPixelation(int factor)
    {
        _pixelationFactor = Mathf.Clamp(factor, 1, 16);
        _postProcessMaterial?.SetShaderParameter("pixel_size", _pixelationFactor);
        // The grade, quantisation, and dither run in one full-screen pass even at 1x, so OFF
        // hides the overlay instead of paying for a pass with neutral settings.
        if (_postProcessMesh != null)
            _postProcessMesh.Visible = _pixelationFactor > 1;

        if (_pixelLabel != null)
            _pixelLabel.Text = PixelationLabel(_pixelationFactor);

        foreach (KeyValuePair<int, Button> entry in _pixelButtons)
        {
            bool active = entry.Key == _pixelationFactor;
            ApplyPixelButtonStyle(entry.Value, active);
        }
    }

    public void SetScanlinesEnabled(bool enabled)
    {
        _scanlinesEnabled = enabled;
        if (_scanlineOverlay != null)
            _scanlineOverlay.Visible = enabled && _currentScreen != ShellScreen.CrownGarage;
        if (_scanlineButton != null)
        {
            _scanlineButton.Text = enabled ? "ON" : "OFF";
            ApplyPixelButtonStyle(_scanlineButton, enabled);
        }
    }

    /// <summary>
    /// Accessibility option: stops camera shake and the prompts that pulse at roughly
    /// 2-3 Hz. Nothing else about the run changes.
    /// </summary>
    public void SetReducedMotion(bool enabled)
    {
        _reducedMotion = enabled;
        AccessibilitySettings.ReducedMotion = enabled;
        if (_reducedMotionButton != null)
        {
            _reducedMotionButton.Text = enabled ? "REDUCED" : "FULL";
            ApplyPixelButtonStyle(_reducedMotionButton, enabled);
        }
    }

    public void SetCrtEnabled(bool enabled)
    {
        _crtEnabled = enabled;
        if (_crtOverlay != null)
            _crtOverlay.Visible = enabled;
        if (_crtButton != null)
        {
            _crtButton.Text = enabled ? "ON" : "OFF";
            ApplyPixelButtonStyle(_crtButton, enabled);
        }
        UpdateCrtTransform();
    }

    private void LoadFonts()
    {
        _fontBody = LoadDynamicFont("res://assets/fonts/VT323-Regular.ttf");
        _fontPixel = LoadDynamicFont("res://assets/fonts/PressStart2P-Regular.ttf");
        _fontOrbitron = LoadDynamicFont("res://assets/fonts/Orbitron-wght.ttf");
        _fontScript = LoadDynamicFont("res://assets/fonts/MrDafoe-Regular.ttf");
    }

    private FontFile LoadDynamicFont(string path)
    {
        FontFile font = new();
        Error err = font.LoadDynamicFont(path);
        if (err != Error.Ok)
        {
            GD.PushWarning($"Unable to load UI font {path}: {err}");
            return null;
        }

        return font;
    }

    private void ResolveSceneReferences()
    {
        _kart = GetNodeOrNull<Kart>(KartPath);
        if (_kart != null)
        {
            _kartInitialTransform = _kart.GlobalTransform;
            _hasKartInitialTransform = true;
        }

        _postProcessMesh = GetNodeOrNull<MeshInstance3D>(PostProcessMeshPath);
        _postProcessMaterial = _postProcessMesh?.MaterialOverride as ShaderMaterial;
    }

    private void BuildShell()
    {
        _shellRoot = FullRectControl("ShellRoot");
        AddChild(_shellRoot);

        _crtWarp = FullRectControl("CrtScreenWarp");
        _shellRoot.AddChild(_crtWarp);

        _mainMenuScreen = BuildMainMenuScreen();
        _multiplayerScreen = BuildMultiplayerScreen();
        _gameplayScreen = BuildGameplayScreen();
        _pauseScreen = BuildPauseScreen();
        _settingsScreen = BuildSettingsScreen();
        _creditsScreen = BuildCreditsScreen();
        _resultsScreen = BuildResultsScreen();
        _crownGarageScreen = BuildCrownGarageScreen();

        _crtWarp.AddChild(_mainMenuScreen);
        _crtWarp.AddChild(_multiplayerScreen);
        _crtWarp.AddChild(_gameplayScreen);
        _crtWarp.AddChild(_pauseScreen);
        _crtWarp.AddChild(_settingsScreen);
        _crtWarp.AddChild(_creditsScreen);
        _crtWarp.AddChild(_resultsScreen);
        _crtWarp.AddChild(_crownGarageScreen);

        ConfigureScreenFocus(_mainMenuScreen);
        ConfigureScreenFocus(_multiplayerScreen);
        ConfigureScreenFocus(_pauseScreen);
        ConfigureScreenFocus(_settingsScreen);
        ConfigureScreenFocus(_creditsScreen);
        ConfigureScreenFocus(_resultsScreen);
        ConfigureScreenFocus(_crownGarageScreen);

        _audioButton = MakePixelButton("FX: ON", true, 112.0f, 34.0f);
        _audioButton.Name = "AudioToggleButton";
        AnchorTopRight(_audioButton, 16.0f, 16.0f, 116.0f, 36.0f);
        _audioButton.Pressed += ToggleAudio;
        _shellRoot.AddChild(_audioButton);

        _scanlineOverlay = new RetroScanlineOverlay { Name = "ScanlinesLayer" };
        ConfigureFullRect(_scanlineOverlay);
        _shellRoot.AddChild(_scanlineOverlay);

        _crtOverlay = new RetroVignetteOverlay { Name = "CrtVignetteOverlay" };
        ConfigureFullRect(_crtOverlay);
        _shellRoot.AddChild(_crtOverlay);
    }

    private Control BuildMainMenuScreen()
    {
        Control screen = FullRectControl("MainMenuScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;

        ColorRect bg = FullRectColor("MainBackground", Hex("0b0214"));
        screen.AddChild(bg);

        ColorRect headerGradient = new()
        {
            Name = "HeaderGradient",
            Color = Hex("10031f"),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        headerGradient.AnchorRight = 1.0f;
        headerGradient.AnchorBottom = 0.52f;
        screen.AddChild(headerGradient);

        RetroSunControl sun = new() { Name = "NeonSun" };
        AnchorCenter(sun, 320.0f, 320.0f, 0.0f, -22.0f);
        screen.AddChild(sun);

        RetroGridBackground grid = new() { Name = "NeonGrid" };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        VBoxContainer titleStack = new()
        {
            Name = "TitleStack",
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleStack.AnchorLeft = 0.5f;
        titleStack.AnchorRight = 0.5f;
        titleStack.AnchorTop = 0.08f;
        titleStack.AnchorBottom = 0.44f;
        titleStack.OffsetLeft = -440.0f;
        titleStack.OffsetRight = 440.0f;
        titleStack.AddThemeConstantOverride("separation", -8);
        screen.AddChild(titleStack);

        Label scriptLabel = MakeLabel("PAIN", _fontScript, 88, Hex("ff2d7a"), HorizontalAlignment.Center);
        scriptLabel.Name = "EightiesLabel";
        scriptLabel.RotationDegrees = -10.0f;
        scriptLabel.AddThemeColorOverride("font_shadow_color", Hex("ff0055"));
        scriptLabel.AddThemeConstantOverride("shadow_offset_x", 4);
        scriptLabel.AddThemeConstantOverride("shadow_offset_y", 4);
        titleStack.AddChild(scriptLabel);

        Label title = MakeLabel("TAXI", _fontOrbitron, 82, Hex("00f0ff"), HorizontalAlignment.Center);
        title.Name = "ChromeOverdriveTitle";
        title.AddThemeColorOverride("font_outline_color", Hex("003366"));
        title.AddThemeConstantOverride("outline_size", 4);
        title.AddThemeColorOverride("font_shadow_color", Hex("04020a"));
        title.AddThemeConstantOverride("shadow_offset_x", 5);
        title.AddThemeConstantOverride("shadow_offset_y", 5);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        titleStack.AddChild(title);

        Label subtitle = MakeLabel("DOWNTOWN NEVER SLEEPS", _fontBody, 30, Hex("f5c451"), HorizontalAlignment.Center);
        subtitle.Name = "Subtitle";
        subtitle.AddThemeColorOverride("font_outline_color", Hex("10031f"));
        subtitle.AddThemeConstantOverride("outline_size", 6);
        titleStack.AddChild(subtitle);

        ScrollContainer menuScroll = new()
        {
            Name = "MainMenuScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        menuScroll.AnchorLeft = 0.5f;
        menuScroll.AnchorRight = 0.5f;
        menuScroll.AnchorTop = 0.39f;
        menuScroll.AnchorBottom = 0.97f;
        menuScroll.OffsetLeft = -316.0f;
        menuScroll.OffsetRight = 316.0f;
        menuScroll.OffsetTop = 0.0f;
        menuScroll.OffsetBottom = 0.0f;
        screen.AddChild(menuScroll);

        VBoxContainer menuButtons = new()
        {
            Name = "MainMenuButtons",
            Alignment = BoxContainer.AlignmentMode.Center,
            CustomMinimumSize = new Vector2(600.0f, 0.0f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
        };
        // Menu content fits the scroll viewport (about 626 px at 1080p); the garage
        // customization row only expands when the Crown Victoria is selected.
        menuButtons.AddThemeConstantOverride("separation", 10);
        menuScroll.AddChild(menuButtons);

        Button start = MakePixelButton("START DOWNTOWN SHIFT", true, 600.0f, 64.0f);
        start.Name = "StartRunButton";
        start.Pressed += StartRun;
        menuButtons.AddChild(start);

        Button endless = MakePixelButton("ENDLESS ROAD", false, 600.0f, 64.0f);
        endless.Name = "EndlessRoadButton";
        endless.Pressed += StartEndlessRoad;
        menuButtons.AddChild(endless);

        _dailyRunButton = MakePixelButton("DAILY RUN", false, 600.0f, 64.0f);
        _dailyRunButton.Name = "DailyRunButton";
        _dailyRunButton.Pressed += StartDailyRun;
        menuButtons.AddChild(_dailyRunButton);
        RefreshDailyRunLabel();

        VBoxContainer garageColumn = new() { Name = "GarageColumn", Alignment = BoxContainer.AlignmentMode.Center };
        garageColumn.AddThemeConstantOverride("separation", 2);

        HBoxContainer garageRow = new() { Name = "GarageSelector", Alignment = BoxContainer.AlignmentMode.Center };
        garageRow.AddThemeConstantOverride("separation", 8);
        Button previousCar = MakePixelButton("<", false, 48.0f, 42.0f);
        previousCar.Name = "PreviousCarButton";
        previousCar.Pressed += () => CycleVehicle(-1);
        garageRow.AddChild(previousCar);
        _vehicleLabel = MakeLabel("CAR: NEON CAB", _fontBody, 24, Hex("f5c451"), HorizontalAlignment.Center);
        _vehicleLabel.CustomMinimumSize = new Vector2(248.0f, 42.0f);
        garageRow.AddChild(WrapDarkBox("VehicleNameBox", _vehicleLabel));
        Button nextCar = MakePixelButton(">", false, 48.0f, 42.0f);
        nextCar.Name = "NextCarButton";
        nextCar.Pressed += () => CycleVehicle(1);
        garageRow.AddChild(nextCar);
        garageColumn.AddChild(garageRow);

        _vehicleSubtitleLabel = MakeLabel("[BALANCED ALL-ROUNDER]", _fontPixel, 12, Hex("35e7f2"), HorizontalAlignment.Center);
        _vehicleSubtitleLabel.Name = "VehicleSubtitleLabel";
        garageColumn.AddChild(_vehicleSubtitleLabel);

        VBoxContainer crownCustomization = new() { Name = "CrownVictoriaCustomization", Alignment = BoxContainer.AlignmentMode.Center };
        Button customize = MakePixelButton("CUSTOMIZE CROWN  ›", true, 440.0f, 44.0f);
        customize.Name = "OpenCrownGarageButton";
        customize.Pressed += OpenCrownGarage;
        crownCustomization.AddChild(customize);
        _crownCustomization = crownCustomization;
        garageColumn.AddChild(crownCustomization);
        crownCustomization.Visible = false;

        menuButtons.AddChild(garageColumn);

        Button multiplayer = MakePixelButton("MULTIPLAYER", true, 600.0f, 64.0f);
        multiplayer.Name = "MultiplayerButton";
        multiplayer.Pressed += () => ShowScreen(ShellScreen.Multiplayer);
        menuButtons.AddChild(multiplayer);

        Button settings = MakePixelButton("SETTINGS", false, 600.0f, 64.0f);
        settings.Name = "MainSettingsButton";
        settings.Pressed += () => OpenSettings("main");
        menuButtons.AddChild(settings);

        Button credits = MakePixelButton("CREDITS", false, 600.0f, 64.0f);
        credits.Name = "CreditsButton";
        credits.Pressed += OpenCredits;
        menuButtons.AddChild(credits);

        Label version = MakeLabel(VersionText, _fontBody, 18, Hex("8c89a0"), HorizontalAlignment.Center);
        version.Name = "VersionLabel";
        menuButtons.AddChild(version);

        return screen;
    }

    private void CycleVehicle(int direction)
    {
        if (_kart == null)
            return;

        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        int count = _kart.VehicleOptionCount;

        // Step past locked cars instead of selecting them, so the arrows always land on
        // something the player can actually drive.
        for (int step = 1; step <= count; step++)
        {
            int candidate = Mathf.PosMod(_kart.VehicleOption + direction * step, count);
            if (!VehicleUnlocks.IsUnlocked(candidate, records))
                continue;

            _kart.SetVehicleOption(candidate);
            _selectedVehicleOption = candidate;
            RefreshGarageLabel(records);
            SaveSettings();
            AudioManager.Instance?.PlayUiHover();
            return;
        }

        // Everything that way is locked: say what the garage is waiting for.
        RefreshGarageLabel(records);
        int next = VehicleUnlocks.NextLocked(records);
        if (next >= 0 && _vehicleSubtitleLabel != null)
            _vehicleSubtitleLabel.Text = $"NEXT: {VehicleUnlocks.Get(next).Description}";
    }

    private void RefreshGarageLabel(RunRecordManager.RunRecordData records)
    {
        if (_kart == null)
            return;

        if (_vehicleLabel != null)
            _vehicleLabel.Text = $"CAR: {_kart.VehicleName}";

        if (_vehicleSubtitleLabel != null)
            _vehicleSubtitleLabel.Text = $"[{_kart.GetVehicleSubtitle()}]";

        if (_crownCustomization != null)
            _crownCustomization.Visible = _kart.VehicleOption == 5;
        RefreshCrownCustomizationLabels();
    }

    /// <summary>Opens the dedicated Crown Victoria customization view (also used by capture tooling).</summary>
    public void OpenCrownGarage()
    {
        if (_kart == null || _kart.VehicleOption != 5)
            return;
        ShowScreen(ShellScreen.CrownGarage);
    }

    private Control BuildCrownGarageScreen()
    {
        Control screen = FullRectControl("CrownGarageScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("GarageBackdrop", Hex("090714")));
        ColorRect topBand = new() { Name = "GarageHeaderBand", Color = Hex("120923"), MouseFilter = Control.MouseFilterEnum.Ignore };
        topBand.AnchorRight = 1; topBand.AnchorBottom = 0.16f;
        screen.AddChild(topBand);

        VBoxContainer heading = new() { Name = "GarageHeading", Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        heading.AnchorLeft = 0.04f; heading.AnchorRight = 0.72f; heading.AnchorTop = 0.008f; heading.AnchorBottom = 0.15f;
        heading.AddThemeConstantOverride("separation", 0);
        heading.AddChild(MakeLabel("NIGHT SHIFT MOTOR POOL", _fontPixel, 13, Hex("ff2d7a"), HorizontalAlignment.Left));
        heading.AddChild(MakeLabel("CROWN VICTORIA", _fontOrbitron, 40, Hex("35e7f2"), HorizontalAlignment.Left));
        screen.AddChild(heading);

        HBoxContainer body = new() { Name = "GarageBody", AnchorLeft = 0.035f, AnchorRight = 0.965f, AnchorTop = 0.19f, AnchorBottom = 0.89f, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 18);
        PanelContainer previewFrame = new() { Name = "CrownPreviewFrame", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Stop };
        previewFrame.SizeFlagsStretchRatio = 2.35f;
        previewFrame.AddThemeStyleboxOverride("panel", MakePanelStyle());
        _crownShowroom = new CrownShowroom { Name = "CrownShowroom", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        previewFrame.AddChild(_crownShowroom);
        body.AddChild(previewFrame);

        PanelContainer rail = new() { Name = "CrownControlRail", CustomMinimumSize = new Vector2(370, 0), SizeFlagsHorizontal = Control.SizeFlags.Fill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Stop };
        rail.AddThemeStyleboxOverride("panel", MakePanelStyle());
        VBoxContainer controls = new() { Name = "CrownGarageControls", Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        controls.AddThemeConstantOverride("separation", 16);
        rail.AddChild(controls);
        controls.AddChild(MakeLabel("BODY COLOUR", _fontPixel, 14, Hex("f5c451"), HorizontalAlignment.Left));
        _crownGaragePaintLabel = MakeLabel("TAXI YELLOW", _fontOrbitron, 22, Hex("f2efff"), HorizontalAlignment.Left);
        _crownGaragePaintLabel.Name = "CrownPaintName";
        controls.AddChild(_crownGaragePaintLabel);

        _crownSwatchButtons = new Button[Kart.CrownPaintNames.Length];
        _crownSwatchIndicators = new ColorRect[_crownSwatchButtons.Length];
        for (int i = 0; i < _crownSwatchButtons.Length; i++)
        {
            int paint = i;
            HBoxContainer swatchRow = new() { Name = $"CrownSwatchRow{i}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            swatchRow.AddThemeConstantOverride("separation", 6);
            ColorRect activeMark = new() { Name = $"CrownSwatchActive{i}", CustomMinimumSize = new Vector2(5, 50), Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
            _crownSwatchIndicators[i] = activeMark;
            swatchRow.AddChild(activeMark);
            Button swatch = MakePixelButton(Kart.CrownPaintNames[i], false, 0, 50);
            swatch.Name = $"CrownPaintSwatch{i}";
            swatch.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            swatch.Pressed += () => SelectCrownPaint(paint);
            _crownSwatchButtons[i] = swatch;
            swatchRow.AddChild(swatch);
            controls.AddChild(swatchRow);
        }
        HSeparator separator = new() { CustomMinimumSize = new Vector2(0, 3) };
        controls.AddChild(separator);
        controls.AddChild(MakeLabel("ROOF DISPLAY", _fontPixel, 14, Hex("f5c451"), HorizontalAlignment.Left));
        _crownRoofSignButton = MakePixelButton("ROOF SIGN  /  ON", true, 0, 48);
        _crownRoofSignButton.Name = "CrownRoofSignToggle";
        _crownRoofSignButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _crownRoofSignButton.Pressed += ToggleCrownRoofSign;
        controls.AddChild(_crownRoofSignButton);
        controls.AddChild(MakeLabel("INSPECT", _fontPixel, 14, Hex("f5c451"), HorizontalAlignment.Left));
        HBoxContainer views = new() { Name = "CrownViewChoices", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        views.AddThemeConstantOverride("separation", 6);
        string[] viewLabels = { "FRONT", "SIDE", "REAR" };
        _crownViewButtons = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            int view = i;
            Button viewButton = MakePixelButton(viewLabels[i], i == 0, 94, 42);
            viewButton.Name = $"CrownView{i}";
            viewButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            viewButton.Pressed += () => SelectCrownView(view);
            viewButton.FocusEntered += RefreshCrownViewStyles;
            viewButton.FocusExited += RefreshCrownViewStyles;
            _crownViewButtons[i] = viewButton;
            views.AddChild(viewButton);
        }
        controls.AddChild(views);
        _crownGarageStatusLabel = MakeLabel("CHANGES SAVE AUTOMATICALLY", _fontBody, 22, Hex("8c89a0"), HorizontalAlignment.Center);
        _crownGarageStatusLabel.Name = "CrownGarageSaveStatus";
        controls.AddChild(_crownGarageStatusLabel);
        Control spacer = new() { CustomMinimumSize = new Vector2(0, 8) };
        controls.AddChild(spacer);
        Button back = MakePixelButton("‹  BACK TO GARAGE", false, 0, 52);
        back.Name = "BackToGarageButton";
        back.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        controls.AddChild(back);
        body.AddChild(rail);
        screen.AddChild(body);

        Label hint = MakeLabel("ARROWS / D-PAD  MOVE     ENTER / A  SELECT     ESC  BACK", _fontPixel, 11, Hex("8c89a0"), HorizontalAlignment.Center);
        hint.Name = "GarageNavigationHint";
        hint.AnchorLeft = 0.03f; hint.AnchorRight = 0.97f; hint.AnchorTop = 0.92f; hint.AnchorBottom = 0.98f;
        screen.AddChild(hint);
        return screen;
    }

    private void RefreshCrownGarage()
    {
        if (_crownShowroom == null || _kart == null) return;
        _crownShowroom.SetAppearance(_crownPaintIndex, _crownRoofSignVisible);
        if (_crownGaragePaintLabel != null && Kart.CrownPaintNames?.Length > 0)
            _crownGaragePaintLabel.Text = Kart.CrownPaintNames[Mathf.PosMod(_crownPaintIndex, Kart.CrownPaintNames.Length)];
        RefreshCrownViewStyles();
        if (_crownRoofSignButton != null)
        {
            _crownRoofSignButton.Text = $"ROOF SIGN  /  {(_crownRoofSignVisible ? "ON" : "OFF")}";
            ApplyPixelButtonStyle(_crownRoofSignButton, _crownRoofSignVisible);
        }
        for (int i = 0; i < _crownSwatchButtons.Length; i++)
        {
            bool selected = i == _crownPaintIndex;
            Button button = _crownSwatchButtons[i];
            Color[] paints = { Hex("f2b705"), Hex("19263d"), Hex("e9e5d6") };
            Color[] ink = { Hex("090717"), Hex("f2efff"), Hex("090717") };
            Color paint = paints[i];
            button.Text = Kart.CrownPaintNames[i];
            StyleBoxFlat normal = MakeButtonStyle(paint, selected ? Hex("35e7f2") : Hex("8c89a0"), Hex("080612"));
            normal.SetBorderWidthAll(selected ? 4 : 2);
            button.AddThemeStyleboxOverride("normal", normal);
            button.AddThemeStyleboxOverride("hover", MakeButtonStyle(paint.Lightened(0.16f), Hex("fff0a8"), Hex("080612")));
            button.AddThemeStyleboxOverride("pressed", MakeButtonStyle(paint.Darkened(0.12f), Hex("ff7eb6"), Hex("080612")));
            StyleBoxFlat focus = MakeButtonStyle(paint, Hex("ff2d7a"), Hex("080612"));
            focus.SetBorderWidthAll(3);
            button.AddThemeStyleboxOverride("focus", focus);
            _crownSwatchIndicators[i].Color = selected ? Hex("35e7f2") : Colors.Transparent;
            button.AddThemeColorOverride("font_color", ink[i]);
            button.AddThemeColorOverride("font_hover_color", ink[i]);
            button.AddThemeColorOverride("font_pressed_color", ink[i]);
            button.AddThemeColorOverride("font_focus_color", ink[i]);
        }
    }

    private void SelectCrownPaint(int paint)
    {
        if (_kart == null) return;
        _crownPaintIndex = Mathf.PosMod(paint, Kart.CrownPaintNames.Length);
        _kart.SetCrownPaint(_crownPaintIndex);
        RefreshCrownCustomizationLabels();
        SetGarageSaveFeedback(SaveSettings());
        AudioManager.Instance?.PlayUiHover();
    }

    private void SelectCrownView(int view)
    {
        _crownSelectedView = Mathf.Clamp(view, 0, 2);
        _crownShowroom?.SetView(view);
        RefreshCrownViewStyles();
    }

    private void RefreshCrownViewStyles()
    {
        for (int i = 0; i < _crownViewButtons.Length; i++)
        {
            Button button = _crownViewButtons[i];
            bool selected = i == _crownSelectedView;
            bool focused = button.HasFocus();
            Color bg = selected ? Hex("0a4454") : Hex("21152f");
            Color border = focused ? Hex("ff2d7a") : selected ? Hex("35e7f2") : Hex("6e5d89");
            StyleBoxFlat style = MakeButtonStyle(bg, border, Hex("080612"));
            style.SetBorderWidthAll(focused ? 3 : selected ? 4 : 2);
            button.AddThemeStyleboxOverride("normal", style);
            button.AddThemeStyleboxOverride("focus", style);
            button.AddThemeStyleboxOverride("hover", MakeButtonStyle(selected ? Hex("116275") : Hex("342044"), focused ? Hex("ff2d7a") : Hex("fff0a8"), Hex("080612")));
            Color text = selected ? Hex("dffcff") : Hex("f2efff");
            button.AddThemeColorOverride("font_color", text);
            button.AddThemeColorOverride("font_focus_color", text);
        }
    }

    private void SetGarageSaveFeedback(bool saved)
    {
        if (_crownGarageStatusLabel == null) return;
        _crownGarageStatusLabel.Text = saved ? "SAVED" : "SAVE FAILED";
        _crownGarageStatusLabel.AddThemeColorOverride("font_color", saved ? Hex("35e7f2") : Hex("ff2d7a"));
    }

    private void ToggleCrownRoofSign()
    {
        if (_kart == null)
            return;

        _crownRoofSignVisible = !_crownRoofSignVisible;
        _kart.SetCrownRoofSign(_crownRoofSignVisible);
        RefreshCrownCustomizationLabels();
        SetGarageSaveFeedback(SaveSettings());
        AudioManager.Instance?.PlayUiHover();
    }

    private void RefreshCrownCustomizationLabels()
    {
        if (Kart.CrownPaintNames?.Length > 0)
            _crownPaintIndex = Mathf.PosMod(_crownPaintIndex, Kart.CrownPaintNames.Length);
        RefreshCrownGarage();
    }

    /// <summary>
    /// Tells the player about cars that became available since the last check. The first
    /// check only records the baseline, so a returning player is not read old news.
    /// </summary>
    private void AnnounceNewUnlocks()
    {
        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        int mask = 0;
        for (int option = 0; option < VehicleUnlocks.Count; option++)
        {
            if (VehicleUnlocks.IsUnlocked(option, records))
                mask |= 1 << option;
        }

        if (_announcedUnlockMask < 0)
        {
            _announcedUnlockMask = mask;
            return;
        }

        for (int option = 1; option < VehicleUnlocks.Count; option++)
        {
            int bit = 1 << option;
            if ((mask & bit) != 0 && (_announcedUnlockMask & bit) == 0)
                TriggerFloatingCash($"NEW CAR: {Kart.GetVehicleName(option)}", Hex("fcd34d"));
        }

        _announcedUnlockMask = mask;
    }

    private Control BuildMultiplayerScreen()
    {
        Control screen = FullRectControl("MultiplayerScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("MultiplayerBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.94f)));

        RetroGridBackground grid = new() { Name = "MultiplayerNeonGrid", Modulate = new Color(1, 1, 1, 0.18f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "MultiplayerPanel", 590.0f, 520.0f);

        VBoxContainer stack = new()
        {
            Name = "MultiplayerStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 14);
        panel.AddChild(stack);

        stack.AddChild(MakeLabel("PAIN TAXI MULTIPLAYER", _fontBody, 42, Hex("00f0ff"), HorizontalAlignment.Center));
        stack.AddChild(MakeLabel("HOST OR JOIN A UDP 7000 ENET MATCH", _fontBody, 20, Hex("ff007f"), HorizontalAlignment.Center));

        _playerNameField = MakeLineEdit("Driver name", "PLAYER");
        stack.AddChild(WrapDarkBox("PlayerNameBox", _playerNameField));

        _joinAddressField = MakeLineEdit("Server address", "127.0.0.1");
        stack.AddChild(WrapDarkBox("JoinAddressBox", _joinAddressField));

        HBoxContainer row = new()
        {
            Name = "MultiplayerButtonRow",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        row.AddThemeConstantOverride("separation", 12);

        _hostButton = MakePixelButton("HOST RUSH", true, 250.0f, 52.0f);
        _hostButton.Name = "HostRushButton";
        _hostButton.Pressed += HostRush;
        row.AddChild(_hostButton);

        _joinButton = MakePixelButton("JOIN RUSH", true, 250.0f, 52.0f);
        _joinButton.Name = "JoinRushButton";
        _joinButton.Pressed += JoinRush;
        row.AddChild(_joinButton);
        stack.AddChild(row);

        Button back = MakePixelButton("BACK", false, 520.0f, 48.0f);
        back.Name = "BackToMainButton";
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        stack.AddChild(back);

        _connectionStatusLabel = MakeLabel("OFFLINE", _fontBody, 23, Hex("fcd34d"), HorizontalAlignment.Center);
        stack.AddChild(WrapDarkBox("ConnectionStatusBox", _connectionStatusLabel));

        return screen;
    }

    private Control BuildGameplayScreen()
    {
        Control screen = FullRectControl("GameplayScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Ignore;

        HBoxContainer hudRow = new()
        {
            Name = "HudTopLeft",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hudRow.AnchorLeft = 0.0f;
        hudRow.AnchorTop = 0.0f;
        hudRow.OffsetLeft = 32.0f;
        hudRow.OffsetTop = 32.0f;
        hudRow.OffsetRight = 550.0f;
        hudRow.OffsetBottom = 92.0f;
        hudRow.AddThemeConstantOverride("separation", 6);
        screen.AddChild(hudRow);

        _scoreLabel = MakeLabel("CASH: $0", _fontBody, 30, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("ScorePill", _scoreLabel, Hex("f5c451"), 170.0f, 60.0f));

        _boostLabel = MakeLabel("HP: 100%", _fontBody, 30, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("BoostPill", _boostLabel, Hex("ed3b8b"), 150.0f, 60.0f));

        _timerLabel = MakeLabel("TIME: SOLO", _fontBody, 30, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("TimerPill", _timerLabel, Hex("f5c451"), 180.0f, 60.0f));

        HBoxContainer hudRowRight = new()
        {
            Name = "HudTopRight",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hudRowRight.AnchorLeft = 1.0f;
        hudRowRight.AnchorRight = 1.0f;
        hudRowRight.AnchorTop = 0.0f;
        hudRowRight.AnchorBottom = 0.0f;
        hudRowRight.OffsetLeft = -570.0f;
        hudRowRight.OffsetRight = -230.0f;
        hudRowRight.OffsetTop = 32.0f;
        hudRowRight.OffsetBottom = 92.0f;
        hudRowRight.AddThemeConstantOverride("separation", 6);
        screen.AddChild(hudRowRight);

        _rankLabel = MakeLabel("RANK: SOLO", _fontBody, 30, Colors.White, HorizontalAlignment.Center);
        hudRowRight.AddChild(WrapPill("RankPill", _rankLabel, Hex("35e7f2"), 150.0f, 60.0f));

        _weaponLabel = MakeLabel("LOADOUT: READY", _fontBody, 24, Colors.White, HorizontalAlignment.Center);
        hudRowRight.AddChild(WrapPill("WeaponPill", _weaponLabel, Hex("00f0ff"), 176.0f, 60.0f));

        PanelContainer objectivePanel = new()
        {
            Name = "ObjectiveIndicator",
            CustomMinimumSize = new Vector2(360.0f, 60.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        objectivePanel.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("35e7f2")));
        objectivePanel.AnchorLeft = 0.5f;
        objectivePanel.AnchorRight = 0.5f;
        objectivePanel.AnchorTop = 0.0f;
        objectivePanel.AnchorBottom = 0.0f;
        objectivePanel.OffsetLeft = -180.0f;
        objectivePanel.OffsetRight = 180.0f;
        objectivePanel.OffsetTop = 32.0f;
        objectivePanel.OffsetBottom = 92.0f;
        HBoxContainer objectiveRow = new() { Alignment = BoxContainer.AlignmentMode.Center };
        _objectiveDirectionLabel = MakeLabel("▲", _fontOrbitron, 40, Hex("35e7f2"), HorizontalAlignment.Center);
        _objectiveDirectionLabel.CustomMinimumSize = new Vector2(52.0f, 0.0f);
        _checkpointLabel = MakeLabel("PICKUP: SEARCHING", _fontBody, 30, Colors.White, HorizontalAlignment.Center);
        objectiveRow.AddChild(_objectiveDirectionLabel);
        objectiveRow.AddChild(_checkpointLabel);
        objectivePanel.AddChild(objectiveRow);
        screen.AddChild(objectivePanel);

        VBoxContainer statusContainer = new VBoxContainer();
        statusContainer.AddThemeConstantOverride("separation", 2);
        
        _panicBar = new ProgressBar
        {
            Name = "PanicBar",
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 0.0,
            CustomMinimumSize = new Vector2(360.0f, 12.0f),
            ShowPercentage = false
        };
        var bgStyle = new StyleBoxFlat { BgColor = Hex("111122"), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        var fgStyle = new StyleBoxFlat { BgColor = Hex("00ff00"), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        _panicBar.AddThemeStyleboxOverride("background", bgStyle);
        _panicBar.AddThemeStyleboxOverride("fill", fgStyle);
        _panicBar.Visible = false; // Hide by default until hired
        statusContainer.AddChild(_panicBar);

        _statusLabel = MakeLabel("STATUS: VACANT", _fontBody, 30, Hex("00ff00"), HorizontalAlignment.Center);
        statusContainer.AddChild(WrapPill("StatusPill", _statusLabel, Hex("111122"), 360.0f, 50.0f));

        statusContainer.AnchorLeft = 0.5f;
        statusContainer.AnchorRight = 0.5f;
        statusContainer.AnchorTop = 1.0f;
        statusContainer.AnchorBottom = 1.0f;
        statusContainer.OffsetLeft = -180.0f;
        statusContainer.OffsetRight = 180.0f;
        statusContainer.OffsetTop = -110.0f;
        statusContainer.OffsetBottom = -32.0f;
        screen.AddChild(statusContainer);

        _stopLabel = MakeLabel(">> STOP <<", _fontOrbitron, 48, Hex("ff0055"), HorizontalAlignment.Center);
        _stopLabel.AnchorLeft = 0.5f;
        _stopLabel.AnchorRight = 0.5f;
        _stopLabel.AnchorTop = 1.0f;
        _stopLabel.AnchorBottom = 1.0f;
        _stopLabel.OffsetLeft = -200.0f;
        _stopLabel.OffsetRight = 200.0f;
        _stopLabel.OffsetTop = -180.0f;
        _stopLabel.OffsetBottom = -120.0f;
        _stopLabel.Visible = false;
        screen.AddChild(_stopLabel);

        _floatingCashLabel = MakeLabel("", _fontOrbitron, 36, Hex("00ff88"), HorizontalAlignment.Center);
        _floatingCashLabel.Name = "FloatingCashLabel";
        _floatingCashLabel.AnchorLeft = 0.5f;
        _floatingCashLabel.AnchorRight = 0.5f;
        _floatingCashLabel.AnchorTop = 0.5f;
        _floatingCashLabel.AnchorBottom = 0.5f;
        _floatingCashLabel.OffsetLeft = -250.0f;
        _floatingCashLabel.OffsetRight = 250.0f;
        _floatingCashLabel.OffsetTop = 60.0f;
        _floatingCashLabel.OffsetBottom = 110.0f;
        _floatingCashLabel.AddThemeColorOverride("font_outline_color", Hex("090717"));
        _floatingCashLabel.AddThemeConstantOverride("outline_size", 8);
        _floatingCashLabel.Visible = false;
        screen.AddChild(_floatingCashLabel);

        _passengerSpeechPanel = new PanelContainer
        {
            Name = "PassengerSpeechPanel",
            CustomMinimumSize = new Vector2(300.0f, 44.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _passengerSpeechPanel.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("f5c451")));
        _passengerSpeechPanel.AnchorLeft = 0.5f;
        _passengerSpeechPanel.AnchorRight = 0.5f;
        _passengerSpeechPanel.AnchorTop = 1.0f;
        _passengerSpeechPanel.AnchorBottom = 1.0f;
        _passengerSpeechPanel.OffsetLeft = -150.0f;
        _passengerSpeechPanel.OffsetRight = 150.0f;
        _passengerSpeechPanel.OffsetTop = -170.0f;
        _passengerSpeechPanel.OffsetBottom = -124.0f;
        _passengerSpeechLabel = MakeLabel("STEP ON IT!", _fontBody, 24, Hex("090717"), HorizontalAlignment.Center);
        _passengerSpeechPanel.AddChild(_passengerSpeechLabel);
        screen.AddChild(_passengerSpeechPanel);

        Label shiftTag = MakeLabel("DOWNTOWN SHIFT // CH 86", _fontPixel, 10, Hex("9ba8d8"), HorizontalAlignment.Left);
        shiftTag.Name = "ShiftTag";
        shiftTag.AnchorLeft = 0.0f;
        shiftTag.AnchorTop = 0.0f;
        shiftTag.OffsetLeft = 32.0f;
        shiftTag.OffsetTop = 96.0f;
        shiftTag.OffsetRight = 310.0f;
        shiftTag.OffsetBottom = 118.0f;
        shiftTag.AddThemeColorOverride("font_outline_color", Hex("090717"));
        shiftTag.AddThemeConstantOverride("outline_size", 4);
        screen.AddChild(shiftTag);

        Button pause = MakePixelButton("PAUSE [ESC]", false, 148.0f, 40.0f);
        pause.Name = "PauseButton";
        AnchorTopRight(pause, 32.0f, 32.0f, 180.0f, 60.0f);
        pause.Pressed += TogglePause;
        screen.AddChild(pause);

        _countdownLabel = MakeLabel("", _fontOrbitron, 112, Hex("fcd34d"), HorizontalAlignment.Center);
        _countdownLabel.Name = "CountdownLabel";
        _countdownLabel.AnchorLeft = 0.5f;
        _countdownLabel.AnchorRight = 0.5f;
        _countdownLabel.AnchorTop = 0.5f;
        _countdownLabel.AnchorBottom = 0.5f;
        _countdownLabel.OffsetLeft = -180.0f;
        _countdownLabel.OffsetRight = 180.0f;
        _countdownLabel.OffsetTop = -90.0f;
        _countdownLabel.OffsetBottom = 90.0f;
        _countdownLabel.AddThemeColorOverride("font_outline_color", Hex("0b0214"));
        _countdownLabel.AddThemeConstantOverride("outline_size", 10);
        _countdownLabel.Visible = false;
        screen.AddChild(_countdownLabel);

        // objectivePanel and _objectiveLabel removed by request

        _speedometer = new RetroSpeedometer(_fontBody, _fontPixel) { Name = "SpeedometerGauge" };
        _speedometer.AnchorLeft = 1.0f;
        _speedometer.AnchorRight = 1.0f;
        _speedometer.AnchorTop = 1.0f;
        _speedometer.AnchorBottom = 1.0f;
        _speedometer.OffsetLeft = -202.0f;
        _speedometer.OffsetRight = -18.0f;
        _speedometer.OffsetTop = -202.0f;
        _speedometer.OffsetBottom = -18.0f;
        screen.AddChild(_speedometer);

        return screen;
    }

    private Control BuildPauseScreen()
    {
        Control screen = FullRectControl("PauseScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;

        RetroCheckerboardOverlay checkerboard = new() { Name = "CheckerboardDeadspace" };
        ConfigureFullRect(checkerboard);
        screen.AddChild(checkerboard);

        PanelContainer panel = AddScrollablePanel(screen, "PausePanel", 454.0f, 420.0f);

        VBoxContainer stack = new()
        {
            Name = "PauseStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 14);
        panel.AddChild(stack);

        Label title = MakeLabel("- GAME PAUSED -", _fontBody, 45, Hex("ff007f"), HorizontalAlignment.Center);
        title.AddThemeColorOverride("font_shadow_color", Colors.Black);
        title.AddThemeConstantOverride("shadow_offset_x", 2);
        title.AddThemeConstantOverride("shadow_offset_y", 2);
        stack.AddChild(title);

        ColorRect divider = new() { Name = "PauseDivider", Color = Hex("00f0ff"), CustomMinimumSize = new Vector2(0, 3) };
        stack.AddChild(divider);

        HBoxContainer stats = new()
        {
            Name = "PauseStats",
            CustomMinimumSize = new Vector2(0, 78),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stats.AddThemeConstantOverride("separation", 18);
        stack.AddChild(WrapDarkBox("PauseStatsBox", stats));

        _pauseDriftLabel = AddStat(stats, "DRIFT METERS", "0m", Hex("7bb374"));
        _pauseSpeedLabel = AddStat(stats, "CURRENT SPEED", "000 MPH", Hex("fcd34d"));
        _pauseRivalsLabel = AddStat(stats, "RIVALS OUT", "00 / 01", Hex("ff007f"));

        Button resume = MakePixelButton("RESUME RUN", true, 360.0f, 48.0f);
        resume.Name = "ResumeButton";
        resume.Pressed += ResumeRun;
        stack.AddChild(resume);

        Button settings = MakePixelButton("SETTINGS", false, 360.0f, 48.0f);
        settings.Name = "PauseSettingsButton";
        settings.Pressed += () => OpenSettings("pause");
        stack.AddChild(settings);

        Button restart = MakePixelButton("RESTART", false, 360.0f, 48.0f);
        restart.Name = "RestartButton";
        restart.Pressed += RestartRun;
        stack.AddChild(restart);

        Button quit = MakePixelButton("QUIT TO MAIN", false, 360.0f, 48.0f);
        quit.Name = "QuitToMainButton";
        quit.AddThemeColorOverride("font_color", new Color(1.0f, 0.62f, 0.62f));
        quit.Pressed += ExitToMainMenu;
        stack.AddChild(quit);

        Label hint = MakeLabel("PRESS [ESC] AGAIN TO RESUME DIRECTLY", _fontBody, 17, Hex("5a576a"), HorizontalAlignment.Center);
        stack.AddChild(hint);

        return screen;
    }

    private Control BuildResultsScreen()
    {
        Control screen = FullRectControl("ResultsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("ResultsBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.97f)));

        RetroGridBackground grid = new() { Name = "ResultsNeonGrid", Modulate = new Color(1, 1, 1, 0.3f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "ResultsPanel", 600.0f, 470.0f);

        VBoxContainer stack = new()
        {
            Name = "ResultsStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 18);
        panel.AddChild(stack);

        _resultTitleLabel = MakeLabel("SHIFT COMPLETE", _fontOrbitron, 48, Hex("fcd34d"), HorizontalAlignment.Center);
        _resultTitleLabel.Name = "ResultTitleLabel";
        stack.AddChild(_resultTitleLabel);

        _resultGradeLabel = MakeLabel("GRADE: S", _fontOrbitron, 34, Hex("fcd34d"), HorizontalAlignment.Center);
        _resultGradeLabel.Name = "ResultGradeLabel";
        stack.AddChild(WrapDarkBox("ResultGradeBox", _resultGradeLabel));

        _resultSummaryLabel = MakeLabel("DOWNTOWN SHIFT COMPLETE", _fontBody, 28, Colors.White, HorizontalAlignment.Center);
        _resultSummaryLabel.Name = "ResultSummaryLabel";
        stack.AddChild(_resultSummaryLabel);

        _resultStandingsLabel = MakeLabel("CASH: $0  •  RANK: 1/3", _fontBody, 30, Hex("00f0ff"), HorizontalAlignment.Center);
        _resultStandingsLabel.Name = "ResultStandingsLabel";
        stack.AddChild(WrapDarkBox("ResultStandingsBox", _resultStandingsLabel));

        Label hint = MakeLabel("THE CITY IS READY FOR ANOTHER SHIFT", _fontPixel, 13, Hex("ff007f"), HorizontalAlignment.Center);
        stack.AddChild(hint);

        _pitRepairButton = MakePixelButton("REPAIR TAXI - $100", false, 380.0f, 44.0f);
        _pitRepairButton.Name = "PitRepairButton";
        _pitRepairButton.Pressed += BuyPitRepair;
        stack.AddChild(_pitRepairButton);

        _pitArmorButton = MakePixelButton("BUY ARMOR PLATING - $200", false, 380.0f, 44.0f);
        _pitArmorButton.Name = "PitArmorButton";
        _pitArmorButton.Pressed += BuyArmorUpgrade;
        stack.AddChild(_pitArmorButton);

        _pitNitrousButton = MakePixelButton("BUY NITROUS (3x) - $150", false, 380.0f, 44.0f);
        _pitNitrousButton.Name = "PitNitrousButton";
        _pitNitrousButton.Pressed += BuyNitrousUpgrade;
        stack.AddChild(_pitNitrousButton);

        _pitRadarButton = MakePixelButton("BUY FARE RADAR - $150", false, 380.0f, 44.0f);
        _pitRadarButton.Name = "PitRadarButton";
        _pitRadarButton.Pressed += BuyRadarUpgrade;
        stack.AddChild(_pitRadarButton);

        _resultRecordLabel = MakeLabel("PERSONAL BESTS: SHIFT 1  •  CASH $0", _fontBody, 20, Hex("fcd34d"), HorizontalAlignment.Center);
        _resultRecordLabel.Name = "ResultRecordLabel";
        stack.AddChild(WrapDarkBox("ResultRecordBox", _resultRecordLabel));

        _resultPrimaryButton = MakePixelButton("RUN IT AGAIN", true, 380.0f, 54.0f);
        _resultPrimaryButton.Name = "ResultRestartButton";
        _resultPrimaryButton.Pressed += AdvanceOrRestartRun;
        stack.AddChild(_resultPrimaryButton);

        Button main = MakePixelButton("BACK TO MAIN", false, 380.0f, 48.0f);
        main.Name = "ResultMainButton";
        main.Pressed += ExitToMainMenu;
        stack.AddChild(main);

        return screen;
    }

    private Control BuildSettingsScreen()
    {
        Control screen = FullRectControl("SettingsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("SettingsBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.96f)));

        RetroGridBackground grid = new() { Name = "SettingsNeonGrid", Modulate = new Color(1, 1, 1, 0.20f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "SettingsPanel", 560.0f, 470.0f);

        VBoxContainer stack = new()
        {
            Name = "SettingsStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 13);
        panel.AddChild(stack);

        Label title = MakeLabel("SYSTEM CONFIG", _fontBody, 40, Hex("00f0ff"), HorizontalAlignment.Center);
        stack.AddChild(title);

        Label subtitle = MakeLabel("RETRO SIMULATION ADJUSTMENTS", _fontBody, 20, Hex("ff007f"), HorizontalAlignment.Center);
        stack.AddChild(subtitle);

        HBoxContainer volumeHeader = new();
        volumeHeader.AddChild(MakeLabel("MASTER AUDIO VOLUME", _fontBody, 24, Hex("efeff5"), HorizontalAlignment.Left));
        _volumeLabel = MakeLabel("80%", _fontBody, 24, Hex("7bb374"), HorizontalAlignment.Right);
        _volumeLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        volumeHeader.AddChild(_volumeLabel);
        stack.AddChild(WrapDarkBox("VolumeBox", MakeSettingStack(volumeHeader, MakeVolumeSlider())));

        HBoxContainer pixelHeader = new();
        pixelHeader.AddChild(MakeLabel("GAME PIXELATION FACTOR", _fontBody, 24, Hex("efeff5"), HorizontalAlignment.Left));
        _pixelLabel = MakeLabel(PixelationLabel(_pixelationFactor), _fontBody, 24, Hex("ff2d7a"), HorizontalAlignment.Right);
        _pixelLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        pixelHeader.AddChild(_pixelLabel);

        GridContainer pixelGrid = new()
        {
            Name = "PixelationGrid",
            Columns = 4
        };
        pixelGrid.AddThemeConstantOverride("h_separation", 8);
        pixelGrid.AddThemeConstantOverride("v_separation", 8);
        AddPixelButton(pixelGrid, "OFF", 1);
        AddPixelButton(pixelGrid, "LOW", 2);
        AddPixelButton(pixelGrid, "MID", 4);
        AddPixelButton(pixelGrid, "MAX", 8);
        stack.AddChild(WrapDarkBox("PixelationBox", MakeSettingStack(pixelHeader, pixelGrid)));

        GridContainer toggles = new()
        {
            Name = "MonitorToggles",
            Columns = 2
        };
        toggles.AddThemeConstantOverride("h_separation", 12);
        toggles.AddThemeConstantOverride("v_separation", 12);
        _crtButton = AddToggleBox(toggles, "CRT BULGE FILTER", () => SetCrtEnabled(!_crtEnabled));
        _scanlineButton = AddToggleBox(toggles, "SCANLINE GRID", () => SetScanlinesEnabled(!_scanlinesEnabled));
        _reducedMotionButton = AddToggleBox(toggles, "REDUCED MOTION", () => SetReducedMotion(!_reducedMotion));
        stack.AddChild(toggles);

        HBoxContainer controlsHeader = new();
        controlsHeader.AddChild(MakeLabel("CONTROLS", _fontBody, 24, Hex("efeff5"), HorizontalAlignment.Left));
        stack.AddChild(WrapDarkBox("ControlsBox", MakeSettingStack(controlsHeader, BuildControlsSection())));

        Button save = MakePixelButton("SAVE AND APPLY", true, 430.0f, 52.0f);
        save.Name = "SaveApplyButton";
        save.Pressed += SaveAndApplySettings;
        stack.AddChild(save);

        return screen;
    }

    private Control BuildCreditsScreen()
    {
        Control screen = FullRectControl("CreditsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("CreditsBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.96f)));

        RetroGridBackground grid = new() { Name = "CreditsNeonGrid", Modulate = new Color(1, 1, 1, 0.20f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "CreditsPanel", 454.0f, 430.0f);

        VBoxContainer stack = new()
        {
            Name = "CreditsStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 14);
        panel.AddChild(stack);

        Label title = MakeLabel("CAB CREW", _fontBody, 42, Hex("ff007f"), HorizontalAlignment.Center);
        stack.AddChild(title);

        VBoxContainer crew = new()
        {
            Name = "CreditsList",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        crew.AddThemeConstantOverride("separation", 12);
        AddCredit(crew, "GAME DIRECTOR", "Pixel Taxi Driver");
        AddCredit(crew, "UI DESIGNER", "Synthwave Artist");
        AddCredit(crew, "MUSIC & SYNTH", "Original PAIN TAXI soundtrack");
        AddCredit(crew, "SOUND EFFECTS", "Kenney • rubberduck • OpenGameArt contributors");
        AddCredit(crew, "TIRE SKID", "audible-edge (Tom Haigh), CC BY 3.0");
        AddCredit(crew, "CROWN VICTORIA TAXI", "Crown Victoria Taxi 2.0 by MAC2001, CC BY 3.0");
        AddCredit(crew, "SPECIAL THANKS", "Based on Retro 80's Mood Board Assets");
        // The crew list sits directly in the panel: the panel is already the scroll viewport,
        // and a nested scroller clipped the list and added a stray horizontal bar.
        stack.AddChild(WrapDarkBox("CreditsListBox", crew));

        Button back = MakePixelButton("BACK TO RUNS", false, 360.0f, 52.0f);
        back.Name = "BackToRunsButton";
        back.Pressed += CloseCredits;
        stack.AddChild(back);

        return screen;
    }

    private void ShowScreen(ShellScreen screen)
    {
        if (IsShellReady() == false)
            return;

        _currentScreen = screen;

        _mainMenuScreen.Visible = screen == ShellScreen.Main;
        _multiplayerScreen.Visible = screen == ShellScreen.Multiplayer;
        _gameplayScreen.Visible = screen == ShellScreen.Gameplay || screen == ShellScreen.Paused || (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        _pauseScreen.Visible = screen == ShellScreen.Paused || (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        _settingsScreen.Visible = screen == ShellScreen.Settings;
        _creditsScreen.Visible = screen == ShellScreen.Credits;
        _resultsScreen.Visible = screen == ShellScreen.Results;
        _crownGarageScreen.Visible = screen == ShellScreen.CrownGarage;
        if (_scanlineOverlay != null)
            _scanlineOverlay.Visible = _scanlinesEnabled && screen != ShellScreen.CrownGarage;
        _audioButton.Visible = screen == ShellScreen.Main || screen == ShellScreen.Multiplayer || screen == ShellScreen.Settings || screen == ShellScreen.Credits;

        bool gameplayAudio = screen == ShellScreen.Gameplay ||
            screen == ShellScreen.Paused ||
            (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        AudioManager.Instance?.SetGameplayMix(gameplayAudio);
        if (AudioManager.Instance != null)
        {
            AudioManager.MusicContext musicContext = screen == ShellScreen.Multiplayer
                ? AudioManager.MusicContext.Lobby
                : gameplayAudio
                    ? AudioManager.MusicContext.Gameplay
                    : screen == ShellScreen.Results
                        ? AudioManager.MusicContext.Results
                        : AudioManager.MusicContext.Menu;
            AudioManager.Instance.SetMusicContext(musicContext);
        }

        bool gameplayActive = screen == ShellScreen.Gameplay;
        if (GetTree() != null)
            GetTree().Paused = !gameplayActive;

        if (screen == ShellScreen.Main)
        {
            RefreshDailyRunLabel();
            RefreshGarageLabel(RunRecordManager.Load());
            FocusFirstButton(_mainMenuScreen);
        }
        else if (screen == ShellScreen.Multiplayer)
            FocusFirstButton(_multiplayerScreen);
        else if (screen == ShellScreen.Paused)
            FocusFirstButton(_pauseScreen);
        else if (screen == ShellScreen.Settings)
            FocusFirstButton(_settingsScreen);
        else if (screen == ShellScreen.Credits)
            FocusFirstButton(_creditsScreen);
        else if (screen == ShellScreen.Results)
            FocusFirstButton(_resultsScreen);
        else if (screen == ShellScreen.CrownGarage)
        {
            RefreshCrownGarage();
            _crownSwatchButtons[_crownPaintIndex].GrabFocus();
        }
    }

    private void UpdateGameplayStats(float speedMetersPerSecond)
    {
        // Endless Road HUD — takes precedence when active.
        var erMode = EndlessRoadMode.Instance;
        if (_endlessRoadActive && erMode != null)
        {
            int mphER = Mathf.RoundToInt(erMode.CurrentSpeedMps * 2.23694f);
            int scoreER = erMode.Score;
            int multER = erMode.Multiplier;
            int healthER = Mathf.RoundToInt(erMode.Health);
            int boostPctER = Mathf.RoundToInt(erMode.Boost * 100);
            int distER = Mathf.RoundToInt(erMode.DistanceMeters);
            var erState = erMode.State;

            // The labels below refresh the caches, so keep the prior values to compare against.
            int prevMph = _cachedMph;
            int prevMult = _cachedMult;
            int prevHealth = _cachedHealth;
            int prevBoostPct = _cachedBoostPct;

            if (_scoreLabel != null && (scoreER != _cachedScore || multER != _cachedMult))
            {
                _cachedScore = scoreER;
                _cachedMult = multER;
                _scoreLabel.Text = multER > 1 ? $"SCORE: {scoreER}  x{multER}" : $"SCORE: {scoreER}";
            }
            if (_boostLabel != null && (healthER != _cachedHealth || boostPctER != _cachedBoostPct))
            {
                _cachedHealth = healthER;
                _cachedBoostPct = boostPctER;
                _boostLabel.Text = $"HP: {healthER}%  BOOST: {boostPctER}%";
            }
            if (_speedometer != null && mphER != _cachedMph)
            {
                _cachedMph = mphER;
                _speedometer.CurrentSpeed = mphER;
                _speedometer.QueueRedraw();
            }
            if (_timerLabel != null)
            {
                if (erState == EndlessRoadMode.RunState.Countdown)
                {
                    int cd = Mathf.Max(1, Mathf.CeilToInt(erMode.CountdownSeconds - 0.0f));
                    if (cd != _cachedCountdownSec || erState != _cachedErState)
                    {
                        _cachedCountdownSec = cd;
                        _timerLabel.Text = $"START: {cd}";
                    }
                }
                else if (erState == EndlessRoadMode.RunState.Running)
                {
                    if (distER != _cachedDist || erState != _cachedErState)
                    {
                        _cachedDist = distER;
                        _timerLabel.Text = $"DIST: {distER:N0} m";
                    }
                }
                else if (erState == EndlessRoadMode.RunState.ImpactRecovery)
                {
                    if (erState != _cachedErState)
                        _timerLabel.Text = "HIT!";
                }
                else if (erState == EndlessRoadMode.RunState.GameOver)
                {
                    if (erState != _cachedErState)
                        _timerLabel.Text = "WRECKED";
                }
                else
                {
                    if (distER != _cachedDist || erState != _cachedErState)
                    {
                        _cachedDist = distER;
                        _timerLabel.Text = $"DIST: {distER:N0} m";
                    }
                }
            }
            if (_rankLabel != null && (mphER != prevMph || distER != _cachedDist || erState != _cachedErState))
            {
                _rankLabel.Text = erState == EndlessRoadMode.RunState.Running ? $"SPEED: {mphER} MPH" : $"BEST: {distER:N0} m";
            }
            if (_checkpointLabel != null && erState != _cachedErState)
            {
                _checkpointLabel.Text = erState == EndlessRoadMode.RunState.Running ? "ENDLESS ROAD" : erState.ToString().ToUpperInvariant();
            }
            if (_objectiveLabel != null && ((boostPctER > 5) != (prevBoostPct > 5)))
            {
                _objectiveLabel.Text = boostPctER > 5
                    ? $"{InputBindings.DescribeAction("boost")}: BOOST  •  {InputBindings.DescribeAction("move_backward")}: BRAKE  •  {InputBindings.DescribeAction("drift")}: DRIFT"
                    : "BOOST EMPTY — DRAFT & NEAR-MISS TO RECHARGE";
            }
            if (_driftMetersLabel != null && multER != prevMult)
            {
                _driftMetersLabel.Text = $"MULTI x{multER}";
            }
            if (_statusLabel != null && (healthER != prevHealth || erState != _cachedErState))
            {
                bool critical = healthER <= 30;
                _statusLabel.Text = erState == EndlessRoadMode.RunState.GameOver ? "STATUS: WRECKED" : critical ? "STATUS: CRITICAL" : "STATUS: RUNNING";
                _statusLabel.AddThemeColorOverride("font_color", erState == EndlessRoadMode.RunState.GameOver ? Hex("ff0055") : critical ? Hex("f5c451") : Hex("00f0ff"));
            }
            if (_panicBar != null && healthER != prevHealth)
            {
                _panicBar.Visible = true;
                _panicBar.Value = healthER;
                Color c = new Color(1, 0, 0).Lerp(new Color(0, 1, 0), healthER / 100.0f);
                if (_panicBar.HasThemeStyleboxOverride("fill"))
                {
                    var fill = _panicBar.GetThemeStylebox("fill") as StyleBoxFlat;
                    if (fill != null) fill.BgColor = c;
                }
            }
            _cachedErState = erState;

            // The endless HUD owns the checkpoint and objective copy for this run. The taxi
            // indicator would overwrite it with fare text, so only its arrow is cleared here.
            if (_objectiveDirectionLabel != null)
                _objectiveDirectionLabel.Visible = false;
            // Show the stop/go prompt only via our own health/impact path; suppress fare STOP spam.
            if (erMode.State == EndlessRoadMode.RunState.GameOver && _currentScreen != ShellScreen.Results)
            {
                ShowEndlessResults();
            }
            RenderActiveKartPrompt();
            return;
        }

        int mph = Mathf.RoundToInt(speedMetersPerSecond * 2.23694f);

        int peerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        int cash = GameManager.Instance != null ? GameManager.Instance.GetPlayerMoney(peerId) : 0;
        int health = GameManager.Instance != null ? GameManager.Instance.GetPlayerHealth(peerId) : 100;
        TaxiMode mode = TaxiMode.Instance;

        if (_scoreLabel != null && cash != _cachedScore)
        {
            _cachedScore = cash;
            _scoreLabel.Text = $"CASH: ${cash}";
        }
        if (_boostLabel != null && health != _cachedHealth)
        {
            _cachedHealth = health;
            _boostLabel.Text = $"HP: {health}%";
        }
        if (_speedometer != null && mph != _cachedMph)
        {
            _cachedMph = mph;
            _speedometer.CurrentSpeed = mph;
            _speedometer.QueueRedraw();
        }
        if (_timerLabel != null && mode != null)
        {
            if (mode.Phase == TaxiMode.MatchPhase.Countdown)
            {
                int cd = Mathf.Max(1, Mathf.CeilToInt((float)mode.CountdownRemaining));
                if (cd != _cachedCountdownSec)
                {
                    _cachedCountdownSec = cd;
                    _timerLabel.Text = $"START: {cd}";
                }
            }
            else if (mode.Phase == TaxiMode.MatchPhase.Active)
            {
                int totalSeconds = Mathf.Max(0, Mathf.CeilToInt((float)mode.TimeRemaining));
                if (totalSeconds != _cachedTimerSec)
                {
                    _cachedTimerSec = totalSeconds;
                    int minutes = totalSeconds / 60;
                    int seconds = totalSeconds % 60;
                    _timerLabel.Text = $"TIME: {minutes:00}:{seconds:00}";
                }

                if (totalSeconds <= 30 && totalSeconds > 0)
                {
                    Color pulseColor = AccessibilitySettings.ReducedMotion ? Hex("ff0055") : (Time.GetTicksMsec() % 400 < 200) ? Hex("ff0055") : Colors.White;
                    _timerLabel.AddThemeColorOverride("font_color", pulseColor);
                }
                else
                {
                    _timerLabel.AddThemeColorOverride("font_color", Colors.White);
                }
            }
            else if (mode.Phase == TaxiMode.MatchPhase.Finished || mode.Phase == TaxiMode.MatchPhase.Intermission)
            {
                if (_cachedTimerSec != -10)
                {
                    _cachedTimerSec = -10;
                    _timerLabel.Text = "TIME: DONE";
                }
            }
            else
            {
                if (_cachedTimerSec != -20)
                {
                    _cachedTimerSec = -20;
                    _timerLabel.Text = "TIME: --:--";
                }
            }
        }
        if (_rankLabel != null && mode != null)
        {
            int rank = mode.GetRank(peerId);
            int total = Mathf.Max(1, mode.Scores.Count);
            if (rank != _cachedRank || total != _cachedRankTotal)
            {
                _cachedRank = rank;
                _cachedRankTotal = total;
                _rankLabel.Text = $"RANK: {rank}/{total}";
            }
        }

        if (_weaponLabel != null)
        {
            var currentWeapon = GameManager.Instance?.GetPlayerWeapon(peerId);
            if (currentWeapon != null && !currentWeapon.IsDepleted)
            {
                string wName = currentWeapon.Class == GameManager.WeaponClass.Rocket ? "ROCKET" : "ASSAULT";
                _weaponLabel.Text = $"{wName} [{currentWeapon.Ammo}]";
                _weaponLabel.AddThemeColorOverride("font_color", currentWeapon.Class == GameManager.WeaponClass.Rocket ? Hex("ff007f") : Hex("00f0ff"));
            }
            else
            {
                int nitrous = GameManager.Instance?.GetNitrousCharges(peerId) ?? 0;
                bool armor = GameManager.Instance?.HasArmorPlating(peerId) ?? false;
                bool radar = GameManager.Instance?.HasFareRadar(peerId) ?? false;

                if (nitrous > 0 || armor || radar)
                {
                    string badges = "";
                    if (armor) badges += "ARMOR ";
                    if (nitrous > 0) badges += $"NITRO({nitrous}) ";
                    if (radar) badges += "RADAR";
                    _weaponLabel.Text = badges.Trim();
                    _weaponLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
                }
                else
                {
                    _weaponLabel.Text = "WEAPON: NONE";
                    _weaponLabel.AddThemeColorOverride("font_color", Colors.White);
                }
            }
        }

        if (_kart != null && GodotObject.IsInstanceValid(_kart))
        {
            bool isBoarding = _kart.BoardingProgress > 0.0f;
            if (_wasBoarding && !isBoarding && _kart.ActivePassenger.HasValue)
            {
                // Boarding just completed — kick the GO fade.
                RequestKartPrompt(KartPrompt.Go, new Color(0.0f, 1.0f, 0.0f), ">> GO <<");
            }
            _wasBoarding = isBoarding;

            // Clear any stale prompt state from the previous frame so each
            // subsystem can re-register its own. Subsystems below call
            // RequestKartPrompt with their desired priority.
            _activePromptKind = KartPrompt.None;

            if (_kart.ActivePassenger.HasValue)
            {
                if (_goLabelAlpha > 0.0f)
                {
                    RequestKartPrompt(KartPrompt.Go, new Color(0.0f, 1.0f, 0.0f, _goLabelAlpha), ">> GO <<");
                    if (_kart.LinearVelocity.Length() > 2.0f)
                        _goLabelAlpha -= (float)GetProcessDeltaTime() * 1.5f;
                }

                var passenger = _kart.ActivePassenger.Value;
                int panic = Mathf.RoundToInt(_kart.PanicMeter);
                Vector3 destination = mode?.GetPlayerDestination(peerId) ?? Vector3.Zero;
                if (destination == Vector3.Zero && mode != null)
                    destination = mode.ActiveDestination;
                int distance = destination == Vector3.Zero ? 0 : Mathf.RoundToInt(_kart.GlobalPosition.DistanceTo(destination));

                if (_checkpointLabel != null)
                {
                    float settle = mode?.GetDropoffSettleProgress(peerId) ?? 0.0f;
                    _checkpointLabel.Text = settle > 0.0f
                        ? $"BRAKE / ALIGN  {Mathf.RoundToInt(settle * 100.0f)}%"
                        : $"DROPOFF: {distance}m";
                }
                if (_objectiveLabel != null)
                    _objectiveLabel.Text = _kart.CurrentDriftPhase == Kart.DriftPhase.Holding
                        ? $"STYLE CHARGE  {Mathf.RoundToInt(_kart.DriftCharge / _kart.DriftMaxChargeTime * 100.0f)}%"
                        : "DELIVER THE FARE  //  KEEP PANIC BELOW 100%";

                if (_driftMetersLabel != null)
                {
                    string distStr = passenger.Distance.ToString().ToUpperInvariant();
                    string wealthStr = new string('$', (int)passenger.Wealth + 1);
                    _driftMetersLabel.Text = $"FARE: {distStr} ({wealthStr})";
                }

                if (_statusLabel != null)
                {
                    _statusLabel.Text = panic >= 75 ? "STATUS: CRITICAL" : panic >= 50 ? "STATUS: UNEASY" : "STATUS: HIRED";
                    _statusLabel.AddThemeColorOverride("font_color", panic >= 75 ? Hex("ff0055") : panic >= 50 ? Hex("f5c451") : Hex("00f0ff"));
                }

                if (_panicBar != null)
                {
                    _panicBar.Visible = true;
                    _panicBar.Value = _kart.PanicMeter;
                    Color panicColor = new Color(0, 1, 0).Lerp(new Color(1, 0, 0), _kart.PanicMeter / 100.0f);
                    if (_panicBar.HasThemeStyleboxOverride("fill"))
                    {
                        var fillStyle = _panicBar.GetThemeStylebox("fill") as StyleBoxFlat;
                        if (fillStyle != null)
                        {
                            fillStyle.BgColor = panicColor;
                        }
                    }
                }
            }

            if (_kart.LastFarePayoutMs > _lastFareReceiptSeen)
            {
                _lastFareReceiptSeen = _kart.LastFarePayoutMs;
                var payout = _kart.LastFarePayout;
                TriggerFloatingCash($"+${payout.FinalPayout} FARE PAID!", Hex("00ff88"));

                string comment = payout.PanicDeduction > 0
                    ? "PHEW! GLAD TO SURVIVE!"
                    : payout.StyleTip > 0
                        ? "5 STARS! KEEP THE CHANGE!"
                        : "5 STARS! OUTSTANDING!";
                TriggerPassengerSpeech(comment, Hex("f5c451"));

                if (_stopLabel != null)
                {
                    _stopLabel.Visible = true;
                    _stopLabel.Text = $"PAID ${payout.FinalPayout}  //  BASE ${payout.BaseFare}  +STYLE ${payout.StyleTip}  -PANIC ${payout.PanicDeduction}";
                    _stopLabel.Modulate = Hex("f5c451");
                    var receiptTween = CreateTween();
                    receiptTween.TweenInterval(2.2f);
                    receiptTween.TweenProperty(_stopLabel, "modulate:a", 0.0f, 0.35f);
                    receiptTween.TweenCallback(Callable.From(() => _stopLabel.Visible = false));
                }
            }
            else
            {
                if (_checkpointLabel != null)
                {
                    Vector3 pickup = mode?.GetNearestPickupPosition(_kart.GlobalPosition) ?? Vector3.Zero;
                    int distance = pickup == Vector3.Zero ? 0 : Mathf.RoundToInt(_kart.GlobalPosition.DistanceTo(pickup));
                    _checkpointLabel.Text = pickup == Vector3.Zero ? "FARE: SEARCHING..." : $"PICKUP: {distance}m";

                    if (distance > 0 && distance <= 5 && _kart.LinearVelocity.Length() >= 0.8f && _kart.BoardingProgress == 0.0f)
                    {
                        Color flashTint = AccessibilitySettings.ReducedMotion ? Hex("ff0055") : (Time.GetTicksMsec() % 500 < 250) ? Colors.White : Hex("ff0055");
                        RequestKartPrompt(KartPrompt.Stop, flashTint, ">> STOP <<");
                    }
                }

                if (_objectiveLabel != null && mode != null)
                    _objectiveLabel.Text = mode.EndlessRunActive
                        ? $"SHIFT {mode.ShiftNumber}  //  QUOTA ${mode.CurrentCashQuota}"
                        : $"EARN ${mode.WinningCashTarget}  //  STOP IN A GLOWING PICKUP ZONE";

                if (_driftMetersLabel != null)
                    _driftMetersLabel.Text = "NO PASSENGER";

                if (_statusLabel != null)
                {
                    if (_kart.BoardingProgress > 0.0f)
                    {
                        int boardingPercent = Mathf.RoundToInt(_kart.BoardingProgress * 100.0f);
                        _statusLabel.Text = $"LOADING: {boardingPercent}%";
                        _statusLabel.AddThemeColorOverride("font_color", Hex("f5c451"));

                        Color waitTint = AccessibilitySettings.ReducedMotion ? Hex("f5c451") : (Time.GetTicksMsec() % 500 < 250) ? Colors.White : Hex("f5c451");
                        RequestKartPrompt(KartPrompt.Wait, waitTint, ">> WAIT <<");
                    }
                    else
                    {
                        _statusLabel.Text = "STATUS: VACANT";
                        _statusLabel.AddThemeColorOverride("font_color", Hex("00ff00"));
                    }
                }
                
                if (_panicBar != null)
                {
                    _panicBar.Visible = false;
                }
            }
        }
        else
        {
            if (_checkpointLabel != null && !IsNetworked())
                _checkpointLabel.Text = "CHECKPOINT: --";
            if (_driftMetersLabel != null)
                _driftMetersLabel.Text = $"{Mathf.RoundToInt((float)_driftMeters):N0}m";
        }

        UpdateObjectiveIndicator(mode);
        ApplyFarePresentation(mode, peerId);
        UpdateRepairKartPrompt();
        RenderActiveKartPrompt();
    }

    private void UpdateObjectiveIndicator(TaxiMode mode)
    {
        if (_checkpointLabel == null || _objectiveDirectionLabel == null || _kart == null || mode == null)
            return;

        if (!mode.TryGetObjectiveForKart(_kart, out TaxiMode.ObjectiveTarget target))
        {
            if (_cachedObjectiveSearching == false)
            {
                _cachedObjectiveSearching = true;
                _cachedObjectiveDistance = int.MinValue;
                _checkpointLabel.Text = "FARE: SEARCHING";
            }
            _objectiveDirectionLabel.Visible = false;
            return;
        }

        bool dropoff = target.Kind == TaxiMode.ObjectiveKind.Dropoff;
        int distanceInt = Mathf.RoundToInt(target.Distance);
        if (_cachedObjectiveSearching || dropoff != _cachedObjectiveDropoff || distanceInt != _cachedObjectiveDistance)
        {
            _cachedObjectiveSearching = false;
            _cachedObjectiveDropoff = dropoff;
            _cachedObjectiveDistance = distanceInt;
            _checkpointLabel.Text = $"{(dropoff ? "DROPOFF" : "PICKUP")}: {distanceInt}m";
        }

        Color targetColor = target.Color;
        if (target.Distance <= 45.0f && target.Distance > 0.0f)
        {
            // Close proximity beacon flash
            targetColor = AccessibilitySettings.ReducedMotion ? Hex("fcd34d") : (Time.GetTicksMsec() % 300 < 150) ? Hex("fcd34d") : target.Color;
        }
        if (targetColor != _cachedObjectiveColor)
        {
            _cachedObjectiveColor = targetColor;
            _checkpointLabel.AddThemeColorOverride("font_color", targetColor);
            _objectiveDirectionLabel.AddThemeColorOverride("font_color", targetColor);
        }
        _objectiveDirectionLabel.Visible = true;

        Camera3D camera = GetViewport().GetCamera3D();
        if (camera == null)
            return;

        Vector3 toTarget = target.WorldPosition - _kart.GlobalPosition;
        toTarget.Y = 0.0f;
        Vector3 forward = -camera.GlobalTransform.Basis.Z;
        forward.Y = 0.0f;
        if (toTarget.LengthSquared() > 0.001f && forward.LengthSquared() > 0.001f)
            _objectiveDirectionLabel.Rotation = forward.Normalized().SignedAngleTo(toTarget.Normalized(), Vector3.Up);
    }

    private void ApplyFarePresentation(TaxiMode mode, int peerId)
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart) || _statusLabel == null)
            return;

        float settle = mode?.GetDropoffSettleProgress(peerId) ?? 0.0f;
        FareHudState state = settle > 0.0f && _kart.ActivePassenger.HasValue
            ? FareHudState.Settling
            : _kart.BoardingProgress > 0.0f
                ? FareHudState.Boarding
                : _kart.ActivePassenger.HasValue
                    ? FareHudState.Hired
                    : FareHudState.Vacant;

        switch (state)
        {
            case FareHudState.Boarding:
                _statusLabel.Text = $"STATUS: BOARDING {Mathf.RoundToInt(_kart.BoardingProgress * 100.0f)}%";
                _statusLabel.AddThemeColorOverride("font_color", Hex("f5c451"));
                _checkpointLabel.Text = "PICKUP: HOLD POSITION";
                if (_panicBar != null) _panicBar.Visible = false;
                break;
            case FareHudState.Settling:
                _statusLabel.Text = $"STATUS: SETTLING {Mathf.RoundToInt(settle * 100.0f)}%";
                _statusLabel.AddThemeColorOverride("font_color", Hex("f5c451"));
                _checkpointLabel.Text = $"DROPOFF: SETTLE {Mathf.RoundToInt(settle * 100.0f)}%";
                if (_panicBar != null) _panicBar.Visible = true;
                break;
            case FareHudState.Hired:
                int panic = Mathf.RoundToInt(_kart.PanicMeter);
                _statusLabel.Text = panic >= 75 ? "STATUS: CRITICAL" : panic >= 50 ? "STATUS: UNEASY" : "STATUS: HIRED";
                _statusLabel.AddThemeColorOverride("font_color", panic >= 75 ? Hex("ff0055") : panic >= 50 ? Hex("f5c451") : Hex("00f0ff"));
                if (_panicBar != null) _panicBar.Visible = true;
                break;
            default:
                _statusLabel.Text = "STATUS: VACANT";
                _statusLabel.AddThemeColorOverride("font_color", Hex("00ff00"));
                if (_panicBar != null) _panicBar.Visible = false;
                break;
        }

        if (_kart.ActivePassenger.HasValue)
        {
            int panic = Mathf.RoundToInt(_kart.PanicMeter);
            if (panic >= 82)
                TriggerPassengerSpeech("WATCH THE CURB!", Hex("ff0055"));
            else if (_kart.DriftAmount >= 0.65f && _kart.LinearVelocity.Length() > 10.0f)
                TriggerPassengerSpeech("NICE DRIFT!", Hex("35e7f2"));
            else if (_kart.LinearVelocity.Length() >= 28.0f)
                TriggerPassengerSpeech("STEP ON IT!", Hex("fcd34d"));
        }
        else if (_kart.BoardingProgress >= 0.95f)
        {
            TriggerPassengerSpeech("DOWNTOWN ASAP!", Hex("00ff88"));
        }
    }

    public void TriggerFloatingCash(string text, Color color)
    {
        if (_floatingCashLabel == null) return;
        _floatingCashLabel.Text = text;
        _floatingCashLabel.Modulate = color;
        _floatingCashLabel.Visible = true;
        _floatingCashLabel.Scale = new Vector2(0.5f, 0.5f);
        _floatingCashLabel.Position = new Vector2(960.0f - 250.0f, 620.0f);

        AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, -2.0f, 1.05f);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(_floatingCashLabel, "scale", Vector2.One, 0.18f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(_floatingCashLabel, "position:y", 520.0f, 1.6f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(_floatingCashLabel, "modulate:a", 0.0f, 0.5f).SetDelay(1.1f);
        tween.Chain().TweenCallback(Callable.From(() => { _floatingCashLabel.Visible = false; }));
    }

    public void TriggerPassengerSpeech(string text, Color color)
    {
        if (_passengerSpeechPanel == null || _passengerSpeechLabel == null) return;
        ulong now = Time.GetTicksMsec();
        if (now - _lastPassengerSpeechMs < 2500) return;
        _lastPassengerSpeechMs = now;
        _lastPassengerSpeechText = text;

        _passengerSpeechLabel.Text = text;
        _passengerSpeechLabel.Modulate = color;
        _passengerSpeechPanel.Visible = true;
        _passengerSpeechPanel.Scale = new Vector2(0.4f, 0.4f);
        _passengerSpeechPanel.PivotOffset = new Vector2(150.0f, 22.0f);

        AudioManager.Instance?.PlayLocal(AudioManager.Cue.UiConfirm, -9.0f, 1.35f);

        var tween = CreateTween();
        tween.TweenProperty(_passengerSpeechPanel, "scale", Vector2.One, 0.16f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenInterval(1.6f);
        tween.TweenProperty(_passengerSpeechPanel, "modulate:a", 0.0f, 0.35f);
        tween.TweenCallback(Callable.From(() => {
            _passengerSpeechPanel.Visible = false;
            _passengerSpeechPanel.Modulate = Colors.White;
        }));
    }

    private void UpdateRepairKartPrompt()
    {
        if (_currentScreen != ShellScreen.Gameplay) return;
        if (_kart == null || !GodotObject.IsInstanceValid(_kart)) return;

        RepairShop shop = TrackBuilder.Instance?.GetNearestRepairShop(_kart.GlobalPosition);
        if (shop == null || !GodotObject.IsInstanceValid(shop))
        {
            _wasRepairInProgress = false;
            return;
        }

        if (!shop.TryGetPromptForLocalKart(out _, out bool inProgress, out _))
        {
            _wasRepairInProgress = false;
            return;
        }

        // Detect the transition from in-progress -> done and emit a one-shot
        // GO prompt. Higher priority than STOP so it wins on the frame of
        // completion; the standard GO fade animation takes it from there.
        if (_wasRepairInProgress && !inProgress)
        {
            RequestKartPrompt(KartPrompt.Go, new Color(0.0f, 1.0f, 0.0f), ">> GO <<");
            _goLabelAlpha = 1.0f;
        }
        _wasRepairInProgress = inProgress;

        // Only emit prompts when the shop is actively doing something:
        //   WAIT while the repair timer ticks, GO on the frame of completion.
        // No STOP prompt — the shop stays silent until it's actually working,
        // so the prompt isn't noisy while the player is just driving in.
        if (inProgress)
        {
            Color waitTint = AccessibilitySettings.ReducedMotion ? Hex("f5c451") : (Time.GetTicksMsec() % 500 < 250) ? Colors.White : Hex("f5c451");
            RequestKartPrompt(KartPrompt.Wait, waitTint, ">> WAIT <<");
        }
    }

    /// <summary>
    /// Single point that writes to _stopLabel. Reads the highest-priority
    /// prompt registered this frame and applies it. Subsystems call
    /// <see cref="RequestKartPrompt"/> during UpdateGameplayStats; this is the
    /// final step.
    /// </summary>
    private void RenderActiveKartPrompt()
    {
        if (_stopLabel == null) return;

        if (_activePromptKind == KartPrompt.None)
        {
            _stopLabel.Visible = false;
            return;
        }

        _stopLabel.Visible = true;
        _stopLabel.Text = _activePromptText;
        _stopLabel.Modulate = _activePromptTint;
    }

    private void UpdatePauseStats()
    {
        int mph = Mathf.RoundToInt(GetKartSpeedMetersPerSecond() * 2.23694f);
        if (_pauseDriftLabel != null)
            _pauseDriftLabel.Text = $"{Mathf.RoundToInt((float)_driftMeters):N0}m";
        if (_pauseSpeedLabel != null)
            _pauseSpeedLabel.Text = $"{mph:000} MPH";
        if (_pauseRivalsLabel != null)
        {
            if (IsNetworked())
            {
                int rivals = Multiplayer.GetPeers().Length;
                _pauseRivalsLabel.Text = $"{rivals:02} / {rivals + 1:02}";
            }
            else
            {
                int drivers = Mathf.Max(1, GameManager.Instance?.GetRegisteredPlayerCount() ?? 1);
                _pauseRivalsLabel.Text = $"{drivers - 1:00} / {drivers:00}";
            }
        }
    }

    private float GetKartSpeedMetersPerSecond()
    {
        if (_kart == null)
            return 0.0f;

        if (GodotObject.IsInstanceValid(_kart) == false)
        {
            _kart = null;
            _hasKartInitialTransform = false;
            return 0.0f;
        }

        return _kart.LinearVelocity.Length();
    }

    private void ResetKart()
    {
        if (_kart == null || !_hasKartInitialTransform || GodotObject.IsInstanceValid(_kart) == false)
            return;

        _kart.GlobalTransform = _kartInitialTransform;
        _kart.LinearVelocity = Vector3.Zero;
        _kart.AngularVelocity = Vector3.Zero;
        _score = 0.0;
        _driftMeters = 0.0;
    }

    private bool IsShellReady()
    {
        return _mainMenuScreen != null &&
            _multiplayerScreen != null &&
            _gameplayScreen != null &&
            _pauseScreen != null &&
            _settingsScreen != null &&
            _creditsScreen != null &&
            _resultsScreen != null;
    }

    private void ToggleAudio()
    {
        _audioEnabled = !_audioEnabled;
        int busIndex = AudioServer.GetBusIndex("Master");
        if (busIndex >= 0)
            AudioServer.SetBusMute(busIndex, !_audioEnabled);

        if (_audioEnabled)
            AudioManager.Instance?.PlayUiToggle();

        _audioButton.Text = _audioEnabled ? "FX: ON" : "FX: OFF";
        ApplyPixelButtonStyle(_audioButton, _audioEnabled);
    }

    private void WireNetworkEvents()
    {
        if (MultiplayerManager.Instance == null)
            return;

        MultiplayerManager.Instance.ConnectionStateChanged += OnConnectionStateChanged;
    }

    private void WireModeEvents()
    {
        if (_modeEventsWired || TaxiMode.Instance == null)
            return;

        TaxiMode.Instance.MatchStateChanged += OnMatchStateChanged;
        TaxiMode.Instance.ScoreboardChanged += OnScoreboardChanged;
        TaxiMode.Instance.CheckpointChanged += OnCheckpointChanged;
        if (EndlessRoadMode.Instance != null)
        {
            EndlessRoadMode.Instance.ScoreChanged += OnEndlessScoreChanged;
            EndlessRoadMode.Instance.StateChanged += OnEndlessStateChanged;
        }
        _modeEventsWired = true;
    }

    private void OnEndlessScoreChanged(int score) { }

    private void OnEndlessStateChanged(EndlessRoadMode.RunState prev, EndlessRoadMode.RunState next)
    {
        if (next == EndlessRoadMode.RunState.GameOver && _endlessRoadActive)
            ShowEndlessResults();
        if (next == EndlessRoadMode.RunState.Running)
            _endlessRoadActive = true;
    }

    private void ShowEndlessResults()
    {
        if (EndlessRoadMode.Instance == null) return;
        if (_endlessResultsShown) return;
        _endlessResultsShown = true;
        ShowScreen(ShellScreen.Results);
        float dist = EndlessRoadMode.Instance.DistanceMeters;
        int score = EndlessRoadMode.Instance.Score;
        int seed = EndlessRoadMode.Instance.RunSeed;
        int distanceMetres = Mathf.RoundToInt(dist);
        // Recorded once per run, guarded above, so the previous best stays meaningful.
        int previousBest = RunRecordManager.RecordEndlessRun(seed, distanceMetres);

        if (_resultTitleLabel != null)
        {
            _resultTitleLabel.Text = "WRECKED";
            _resultTitleLabel.AddThemeColorOverride("font_color", Hex("ff007f"));
        }
        if (_resultSummaryLabel != null)
            _resultSummaryLabel.Text = $"DISTANCE: {distanceMetres:N0} m  •  SEED {seed}";

        if (_resultRecordLabel != null)
        {
            if (previousBest > 0)
                _resultRecordLabel.Text = $"SEED {seed} BEST: {Mathf.Max(previousBest, distanceMetres):N0} m  •  PREVIOUS {previousBest:N0} m";
            else
                _resultRecordLabel.Text = $"FIRST RUN ON SEED {seed}  •  BEST {distanceMetres:N0} m";
        }
        if (_resultStandingsLabel != null)
            _resultStandingsLabel.Text = $"FINAL SCORE: {score:N0}  (x{EndlessRoadMode.Instance.Multiplier})";

        string grade;
        Color gradeColor;
        if (dist >= 5000) { grade = "GRADE: S  //  HIGHWAY LEGEND"; gradeColor = Hex("fcd34d"); }
        else if (dist >= 3000) { grade = "GRADE: A  //  ROAD WARRIOR"; gradeColor = Hex("00f0ff"); }
        else if (dist >= 1500) { grade = "GRADE: B  //  SPEED DEMON"; gradeColor = Hex("00ff88"); }
        else if (dist >= 600) { grade = "GRADE: C  //  CRUISER"; gradeColor = Colors.White; }
        else { grade = "GRADE: D  //  FENDER BENDER"; gradeColor = Hex("ff007f"); }

        if (_resultGradeLabel != null)
        {
            _resultGradeLabel.Text = grade;
            _resultGradeLabel.AddThemeColorOverride("font_color", gradeColor);
        }

        if (_resultPrimaryButton != null)
            _resultPrimaryButton.Text = "RUN IT AGAIN";

        if (_pitRepairButton != null) _pitRepairButton.Visible = false;
        if (_pitArmorButton != null) _pitArmorButton.Visible = false;
        if (_pitNitrousButton != null) _pitNitrousButton.Visible = false;
        if (_pitRadarButton != null) _pitRadarButton.Visible = false;

        AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionHeavy, -2.0f, 0.9f);
        _endlessRoadActive = false;
    }

    private void OnConnectionStateChanged(MultiplayerManager.ConnectionState state, string message)
    {
        SetConnectionStatus(message?.ToUpperInvariant() ?? state.ToString().ToUpperInvariant(), state == MultiplayerManager.ConnectionState.Failed);

        if (state == MultiplayerManager.ConnectionState.InMatch || state == MultiplayerManager.ConnectionState.Hosting)
        {
            StartRun();
            SetMultiplayerButtonsDisabled(false);
        }
        else if (state == MultiplayerManager.ConnectionState.Disconnected || state == MultiplayerManager.ConnectionState.Failed)
        {
            ShowScreen(ShellScreen.Multiplayer);
            SetMultiplayerButtonsDisabled(false);
        }
        else if (state == MultiplayerManager.ConnectionState.Connecting)
        {
            SetMultiplayerButtonsDisabled(true);
        }
    }

    private void SetMultiplayerButtonsDisabled(bool disabled)
    {
        if (_hostButton != null)
            _hostButton.Disabled = disabled;
        if (_joinButton != null)
            _joinButton.Disabled = disabled;
    }

    private void OnMatchStateChanged(double timeRemaining, bool matchActive, int winnerPeerId)
    {
        TaxiMode mode = TaxiMode.Instance;
        int totalSeconds = Mathf.Max(0, Mathf.CeilToInt((float)timeRemaining));
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;

        if (_countdownLabel != null)
        {
            bool countingDown = mode?.Phase == TaxiMode.MatchPhase.Countdown;
            _countdownLabel.Visible = countingDown;
            _countdownLabel.Text = countingDown
                ? Mathf.Max(1, Mathf.CeilToInt((float)mode.CountdownRemaining)).ToString()
                : "";
        }

        if (_timerLabel != null && mode?.Phase == TaxiMode.MatchPhase.Active)
            _timerLabel.Text = $"TIME: {minutes:00}:{seconds:00}";

        if ((mode?.Phase == TaxiMode.MatchPhase.Finished || mode?.Phase == TaxiMode.MatchPhase.Intermission) && _currentScreen != ShellScreen.Results)
            ShowResults(winnerPeerId);
    }

    public void ShowResults(int winnerPeerId)
    {
        TaxiMode mode = TaxiMode.Instance;
        int localPeerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        int score = mode?.GetScore(localPeerId) ?? 0;
        bool shiftCleared = mode?.Phase == TaxiMode.MatchPhase.Intermission;

        if (_resultTitleLabel != null)
        {
            _resultTitleLabel.Text = shiftCleared ? "SHIFT CLEARED!" : "RUN OVER";
            _resultTitleLabel.AddThemeColorOverride("font_color", shiftCleared ? Hex("fcd34d") : Hex("ff007f"));
        }

        string grade;
        Color gradeColor;
        int quota = mode?.CurrentCashQuota ?? 500;
        float scoreRatio = quota > 0 ? (float)score / quota : 1.0f;

        if (scoreRatio >= 1.5f) { grade = "GRADE: S  //  OUTSTANDING"; gradeColor = Hex("fcd34d"); }
        else if (scoreRatio >= 1.2f) { grade = "GRADE: A  //  EXCELLENT"; gradeColor = Hex("00f0ff"); }
        else if (scoreRatio >= 1.0f) { grade = "GRADE: B  //  PROFITABLE"; gradeColor = Hex("00ff88"); }
        else if (scoreRatio >= 0.7f) { grade = "GRADE: C  //  SCRAPING BY"; gradeColor = Colors.White; }
        else { grade = "GRADE: D  //  BUST"; gradeColor = Hex("ff007f"); }

        if (_resultGradeLabel != null)
        {
            _resultGradeLabel.Text = grade;
            _resultGradeLabel.AddThemeColorOverride("font_color", gradeColor);
        }

        if (_resultSummaryLabel != null)
            _resultSummaryLabel.Text = shiftCleared
                ? $"SHIFT {mode.ShiftNumber} QUOTA CRUSHED"
                : $"MISSED THE ${mode?.CurrentCashQuota ?? 0} QUOTA";
        if (_resultStandingsLabel != null)
            _resultStandingsLabel.Text = shiftCleared
                ? $"SHIFT: ${score}  •  BANK: ${GameManager.Instance?.GetPlayerMoney(localPeerId) ?? 0}  •  NEXT: ${mode.CurrentCashQuota + mode.EndlessQuotaStep}"
                : $"TOTAL: ${mode?.TotalRunCash ?? 0}  •  SHIFTS: {Mathf.Max(0, (mode?.ShiftNumber ?? 1) - 1)}";
        if (_resultPrimaryButton != null)
            _resultPrimaryButton.Text = shiftCleared ? "NEXT SHIFT" : "RUN IT AGAIN";

        if (_resultRecordLabel != null)
        {
            var records = RunRecordManager.Load();
            _resultRecordLabel.Text = $"PERSONAL BESTS: SHIFT {records.BestShiftNumber}  •  CASH ${records.HighestTotalCash:N0}  •  FARE ${records.HighestSingleFare:N0}";
        }

        RefreshPitStoreButtons();

        if (shiftCleared)
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, 0.0f, 1.1f);
        else
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionHeavy, -4.0f, 0.85f);

        ShowScreen(ShellScreen.Results);
        // Results music follows the outcome: victory track on a cleared shift,
        // defeat bed otherwise. Reset the context first so the Results select
        // in ShowScreen is not skipped as a same-context no-op.
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetMusicContext(AudioManager.MusicContext.Menu);
            AudioManager.Instance.SetMusicContext(shiftCleared
                ? AudioManager.MusicContext.Results
                : AudioManager.MusicContext.RadioDontCloseYet);
        }
    }

    private void RefreshPitStoreButtons()
    {
        RefreshPitRepairButton();
        if (_pitArmorButton == null) return;

        bool availableAtPit = !IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission;
        _pitArmorButton.Visible = availableAtPit;
        _pitNitrousButton.Visible = availableAtPit;
        _pitRadarButton.Visible = availableAtPit;
        if (!availableAtPit) return;

        int bank = GameManager.Instance?.GetPlayerMoney(1) ?? 0;
        bool hasArmor = GameManager.Instance?.HasArmorPlating(1) ?? false;
        int nitrous = GameManager.Instance?.GetNitrousCharges(1) ?? 0;
        bool hasRadar = GameManager.Instance?.HasFareRadar(1) ?? false;

        _pitArmorButton.Disabled = hasArmor || bank < 200;
        _pitArmorButton.Text = hasArmor ? "ARMOR PLATING: INSTALLED" : bank < 200 ? "ARMOR PLATING: $200" : "BUY ARMOR PLATING - $200";

        _pitNitrousButton.Disabled = nitrous >= 3 || bank < 150;
        _pitNitrousButton.Text = nitrous >= 3 ? "NITROUS TANK: FULL (3)" : bank < 150 ? "NITROUS TANK: $150" : "BUY NITROUS (3x) - $150";

        _pitRadarButton.Disabled = hasRadar || bank < 150;
        _pitRadarButton.Text = hasRadar ? "FARE RADAR: ONLINE" : bank < 150 ? "FARE RADAR: $150" : "BUY FARE RADAR - $150";
    }

    private void RefreshPitRepairButton()
    {
        if (_pitRepairButton == null)
            return;

        bool availableAtPit = !IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission;
        _pitRepairButton.Visible = availableAtPit;
        if (!availableAtPit)
            return;

        int health = GameManager.Instance?.GetPlayerHealth(1) ?? 100;
        int bank = GameManager.Instance?.GetPlayerMoney(1) ?? 0;
        _pitRepairButton.Disabled = health >= 100 || bank < PitRepairCost;
        _pitRepairButton.Text = health >= 100
            ? "TAXI AT FULL HP"
            : bank < PitRepairCost
                ? $"REPAIR NEEDS ${PitRepairCost}"
                : $"REPAIR TAXI - ${PitRepairCost}";
    }

    private void OnScoreboardChanged(int peerId, int score, int rank)
    {
        int uniqueId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        if (peerId != uniqueId)
            return;

        if (_scoreLabel != null)
            _scoreLabel.Text = $"CASH: ${score}";
        if (_rankLabel != null)
            _rankLabel.Text = $"RANK: {rank}";
    }

    private void OnCheckpointChanged(int index, Vector3 position)
    {
        // Handled dynamically in UpdateGameplayStats every frame
    }

    private void SetConnectionStatus(string text, bool isError)
    {
        if (_connectionStatusLabel == null)
            return;

        _connectionStatusLabel.Text = text;
        _connectionStatusLabel.AddThemeColorOverride("font_color", isError ? new Color(1.0f, 0.62f, 0.62f) : Hex("fcd34d"));
    }

    private bool IsNetworked()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;
    }

    private void OnVolumeValueChanged(double value)
    {
        ApplyMasterVolume((float)value);
    }

    private void ApplyMasterVolume(float value)
    {
        _masterVolume = Mathf.Clamp(value, 0.0f, 100.0f);

        float normalized = _masterVolume / 100.0f;
        int busIndex = AudioServer.GetBusIndex("Master");
        if (busIndex >= 0)
            AudioServer.SetBusVolumeDb(busIndex, normalized <= 0.001f ? -80.0f : Mathf.LinearToDb(normalized));

        if (_volumeLabel != null)
            _volumeLabel.Text = $"{Mathf.RoundToInt(_masterVolume)}%";

        if (_volumeSlider != null && !Mathf.IsEqualApprox((float)_volumeSlider.Value, _masterVolume))
            _volumeSlider.SetValueNoSignal(_masterVolume);
    }

    /// <summary>
    /// Reads the persisted options before the shell is built, so the menus open on the
    /// saved values instead of the defaults.
    /// </summary>
    private void LoadSettings()
    {
        var config = new ConfigFile();
        bool hasSavedSettings = config.Load(ResolvedSettingsPath) == Error.Ok;
        if (hasSavedSettings)
        {
            _pixelationFactor = Mathf.Clamp(config.GetValue("video", "pixelation", DefaultPixelation).AsInt32(), 1, 16);
            _scanlinesEnabled = config.GetValue("video", "scanlines", true).AsBool();
            _crtEnabled = config.GetValue("video", "crt", true).AsBool();
            _reducedMotion = config.GetValue("accessibility", "reduced_motion", false).AsBool();
            _masterVolume = Mathf.Clamp(config.GetValue("audio", "master_volume", 80.0f).AsSingle(), 0.0f, 100.0f);
        }

        int defaultPaint = _kart?.CrownPaintIndex ?? 0;
        bool defaultRoofSign = _kart?.CrownRoofSignVisible ?? true;
        _crownPaintIndex = config.GetValue("garage", "crown_paint", defaultPaint).AsInt32();
        _crownRoofSignVisible = config.GetValue("garage", "crown_roof_sign", defaultRoofSign).AsBool();
        _selectedVehicleOption = config.GetValue("garage", "vehicle_option", _kart?.VehicleOption ?? _selectedVehicleOption).AsInt32();
        if (_kart != null)
        {
            _kart.SetCrownPaint(_crownPaintIndex);
            _kart.SetCrownRoofSign(_crownRoofSignVisible);
            _selectedVehicleOption = GetUnlockedVehicleOption(_selectedVehicleOption, _kart.VehicleOptionCount, RunRecordManager.Load());
            _kart.SetVehicleOption(_selectedVehicleOption);
        }
    }

    private static int GetUnlockedVehicleOption(int option, int optionCount, RunRecordManager.RunRecordData records)
    {
        if (optionCount <= 0)
            return 0;

        int clampedOption = Mathf.Clamp(option, 0, optionCount - 1);
        if (VehicleUnlocks.IsUnlocked(clampedOption, records))
            return clampedOption;

        // A saved car may become unavailable if progression data is reset. Fall back to
        // the first currently unlocked option so loading always leaves a drivable choice.
        for (int candidate = 0; candidate < optionCount; candidate++)
        {
            if (VehicleUnlocks.IsUnlocked(candidate, records))
                return candidate;
        }

        return 0;
    }

    /// <summary>
    /// Keyboard rebinding. The settings screen only opens while the tree is paused, so
    /// capturing a key here cannot also drive the kart.
    /// </summary>
    private Control BuildControlsSection()
    {
        VBoxContainer section = new() { Name = "ControlsSection" };
        section.AddThemeConstantOverride("separation", 8);

        GridContainer grid = new() { Name = "ControlsGrid", Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 8);

        for (int index = 0; index < InputBindings.Count; index++)
        {
            int captured = index;
            Label label = MakeLabel(InputBindings.Get(captured).Label, _fontBody, 20, Hex("efeff5"), HorizontalAlignment.Left);
            label.CustomMinimumSize = new Vector2(240.0f, 30.0f);
            grid.AddChild(label);

            Button button = MakePixelButton(InputBindings.Describe(captured), false, 180.0f, 34.0f);
            button.Name = $"Bind{InputBindings.Get(captured).Action}Button";
            button.Pressed += () => BeginBindingCapture(captured);
            _bindingButtons.Add(button);
            grid.AddChild(button);
        }

        section.AddChild(grid);

        _bindingStatusLabel = MakeLabel("", _fontBody, 18, Hex("7bb374"), HorizontalAlignment.Center);
        section.AddChild(_bindingStatusLabel);

        Button reset = MakePixelButton("RESET CONTROLS", false, 240.0f, 38.0f);
        reset.Name = "ResetControlsButton";
        reset.Pressed += ResetControls;
        section.AddChild(reset);

        return section;
    }

    private void BeginBindingCapture(int index)
    {
        _awaitingBindingIndex = index;
        RefreshBindingButtons();

        if (index < _bindingButtons.Count)
            _bindingButtons[index].Text = "...";

        SetBindingStatus($"PRESS A KEY FOR {InputBindings.Get(index).Label}  (ESC CANCELS)", Hex("fcd34d"));
    }

    private void CaptureBinding(InputEvent @event)
    {
        // Mouse events keep flowing so the panel stays usable while a key is expected.
        if (@event is not InputEventKey keyEvent)
            return;

        GetViewport().SetInputAsHandled();
        if (!keyEvent.Pressed || keyEvent.Echo)
            return;

        int index = _awaitingBindingIndex;
        _awaitingBindingIndex = -1;

        if (keyEvent.Keycode == Key.Escape)
        {
            SetBindingStatus("BINDING CANCELLED", Hex("fcd34d"));
            RefreshBindingButtons();
            return;
        }

        if (InputBindings.TryRebind(index, keyEvent.PhysicalKeycode, out string conflict))
        {
            SetBindingStatus($"{InputBindings.Get(index).Label} BOUND TO {InputBindings.Describe(index)}", Hex("7bb374"));
        }
        else if (!string.IsNullOrEmpty(conflict))
        {
            string keyName = OS.GetKeycodeString(keyEvent.PhysicalKeycode).ToUpperInvariant();
            SetBindingStatus($"{keyName} IS ALREADY {conflict}", Hex("ff007f"));
        }

        RefreshBindingButtons();
    }

    private void ResetControls()
    {
        InputBindings.ResetToDefaults();
        _awaitingBindingIndex = -1;
        RefreshBindingButtons();
        SetBindingStatus("CONTROLS RESET TO DEFAULTS", Hex("7bb374"));
    }

    private void RefreshBindingButtons()
    {
        for (int index = 0; index < _bindingButtons.Count; index++)
            _bindingButtons[index].Text = InputBindings.Describe(index);
    }

    private void SetBindingStatus(string text, Color color)
    {
        if (_bindingStatusLabel == null)
            return;

        _bindingStatusLabel.Text = text;
        _bindingStatusLabel.AddThemeColorOverride("font_color", color);
    }

    private bool SaveSettings()
    {
        var config = new ConfigFile();
        // Merge rather than overwrite so the input bindings section survives a settings save.
        config.Load(ResolvedSettingsPath);
        config.SetValue("video", "pixelation", _pixelationFactor);
        config.SetValue("video", "scanlines", _scanlinesEnabled);
        config.SetValue("video", "crt", _crtEnabled);
        config.SetValue("accessibility", "reduced_motion", _reducedMotion);
        config.SetValue("audio", "master_volume", _masterVolume);
        config.SetValue("garage", "crown_paint", _crownPaintIndex);
        config.SetValue("garage", "crown_roof_sign", _crownRoofSignVisible);
        int vehicleOption = _kart != null && GodotObject.IsInstanceValid(_kart)
            ? _kart.VehicleOption
            : _selectedVehicleOption;
        config.SetValue("garage", "vehicle_option", vehicleOption);

        Error error = config.Save(ResolvedSettingsPath);
        if (error != Error.Ok)
            GD.PushWarning($"RetroNeonCabShell: could not save settings to {SettingsPath} ({error}).");
        return error == Error.Ok;
    }

    public void SaveAndApplySettings()
    {
        SaveSettings();
        CloseSettings();
    }

    private HSlider MakeVolumeSlider()
    {
        HSlider slider = new()
        {
            Name = "VolumeSlider",
            MinValue = 0.0,
            MaxValue = 100.0,
            Step = 1.0,
            Value = _masterVolume,
            CustomMinimumSize = new Vector2(0, 28)
        };
        slider.ValueChanged += OnVolumeValueChanged;
        _volumeSlider = slider;
        return slider;
    }

    private void AddPixelButton(GridContainer grid, string text, int factor)
    {
        Button button = MakePixelButton(text, factor == _pixelationFactor, 92.0f, 36.0f);
        button.Name = $"Pixelation{text}Button";
        button.Pressed += () => SetPixelation(factor);
        _pixelButtons[factor] = button;
        grid.AddChild(button);
    }

    private Button AddToggleBox(GridContainer grid, string label, Action pressed)
    {
        VBoxContainer box = new()
        {
            Name = label.Replace(" ", string.Empty) + "Box",
            CustomMinimumSize = new Vector2(210, 92)
        };
        box.AddThemeConstantOverride("separation", 8);
        box.AddChild(MakeLabel(label, _fontBody, 22, Hex("efeff5"), HorizontalAlignment.Center));

        Button button = MakePixelButton("ON", true, 160.0f, 36.0f);
        button.Pressed += pressed;
        box.AddChild(button);
        grid.AddChild(WrapDarkBox(box.Name + "Panel", box));
        return button;
    }

    private VBoxContainer MakeSettingStack(Control first, Control second)
    {
        VBoxContainer stack = new()
        {
            CustomMinimumSize = new Vector2(430, 86)
        };
        stack.AddThemeConstantOverride("separation", 8);
        stack.AddChild(first);
        stack.AddChild(second);
        return stack;
    }

    private Label AddStat(HBoxContainer parent, string label, string value, Color valueColor)
    {
        VBoxContainer stack = new()
        {
            CustomMinimumSize = new Vector2(110, 62),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddChild(MakeLabel(label, _fontBody, 17, Hex("8c89a0"), HorizontalAlignment.Center));
        Label valueLabel = MakeLabel(value, _fontBody, 26, valueColor, HorizontalAlignment.Center);
        stack.AddChild(valueLabel);
        parent.AddChild(stack);
        return valueLabel;
    }

    private void AddCredit(VBoxContainer parent, string role, string person)
    {
        VBoxContainer item = new()
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        item.AddChild(MakeLabel(role, _fontBody, 24, Hex("00f0ff"), HorizontalAlignment.Center));
        item.AddChild(MakeLabel(person, _fontBody, 24, Colors.White, HorizontalAlignment.Center));
        parent.AddChild(item);
    }

    private PanelContainer WrapPill(string name, Label label, Color accentColor, float minimumWidth = 126.0f, float minimumHeight = 42.0f)
    {
        PanelContainer panel = new()
        {
            Name = name,
            CustomMinimumSize = new Vector2(minimumWidth, minimumHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        panel.AddThemeStyleboxOverride("panel", MakePillStyle(accentColor));
        label.AddThemeColorOverride("font_color", accentColor);
        panel.AddChild(label);
        return panel;
    }

    private PanelContainer WrapDarkBox(string name, Control child)
    {
        PanelContainer panel = new()
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", MakeDarkBoxStyle());
        panel.AddChild(child);
        return panel;
    }

    private PanelContainer MakePanel(string name, float width, float height)
    {
        PanelContainer panel = new()
        {
            Name = name,
            CustomMinimumSize = new Vector2(width, height)
        };
        panel.AddThemeStyleboxOverride("panel", MakePanelStyle());
        return panel;
    }

    private PanelContainer AddScrollablePanel(Control screen, string name, float width, float height)
    {
        MarginContainer safeArea = new()
        {
            Name = $"{name}SafeArea",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ConfigureFullRect(safeArea);
        safeArea.AddThemeConstantOverride("margin_left", 32);
        safeArea.AddThemeConstantOverride("margin_top", 32);
        safeArea.AddThemeConstantOverride("margin_right", 32);
        safeArea.AddThemeConstantOverride("margin_bottom", 32);
        screen.AddChild(safeArea);

        CenterContainer viewportCenter = new()
        {
            Name = $"{name}ViewportCenter",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        safeArea.AddChild(viewportCenter);

        // A ScrollContainer reports no content size, and containers skip hidden children, so a
        // parent-driven viewport can stay degenerate. Size it explicitly instead: the design
        // height is a floor, the panel's own content raises it, and the visible canvas caps it
        // so a long form scrolls rather than running off the screen.
        ScrollContainer scroll = new()
        {
            Name = $"{name}Scroll",
            CustomMinimumSize = new Vector2(width, height),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        viewportCenter.AddChild(scroll);
        StyleModalScrollbar(scroll);

        CenterContainer panelCenter = new()
        {
            Name = $"{name}Center",
            CustomMinimumSize = new Vector2(width, height),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        scroll.AddChild(panelCenter);

        PanelContainer panel = MakePanel(name, width, height);
        panelCenter.AddChild(panel);

        void SyncViewport()
        {
            Vector2 content = panel.GetCombinedMinimumSize();
            float canvasHeight = GetViewport()?.GetVisibleRect().Size.Y ?? height + 64.0f;
            float available = Mathf.Max(canvasHeight - 64.0f, height);
            Vector2 target = new(Mathf.Max(width, content.X), Mathf.Clamp(content.Y, height, available));
            if (scroll.CustomMinimumSize != target)
                scroll.CustomMinimumSize = target;
            if (panelCenter.CustomMinimumSize != target)
                panelCenter.CustomMinimumSize = target;
        }

        // The panel is populated after this returns, and its pit-stop rows toggle at runtime,
        // so track the content minimum instead of trusting a one-shot design height.
        panel.MinimumSizeChanged += SyncViewport;
        _modalViewportSyncs.Add(SyncViewport);
        Callable.From(SyncViewport).CallDeferred();
        return panel;
    }

    private Button MakePixelButton(string text, bool green, float width, float height)
    {
        Button button = new()
        {
            Text = text,
            CustomMinimumSize = new Vector2(width, height),
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        button.AddThemeFontOverride("font", _fontPixel);
        button.AddThemeFontSizeOverride("font_size", 13);
        button.AddThemeColorOverride("font_focus_color", Hex("100a20"));
        button.MouseEntered += () => AudioManager.Instance?.PlayUiHover();
        button.FocusEntered += () => AudioManager.Instance?.PlayUiHover();
        button.Pressed += () => AudioManager.Instance?.PlayUiConfirm();
        ApplyPixelButtonStyle(button, green);
        return button;
    }

    private LineEdit MakeLineEdit(string placeholder, string text)
    {
        LineEdit field = new()
        {
            PlaceholderText = placeholder,
            Text = text,
            CustomMinimumSize = new Vector2(520.0f, 44.0f),
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = Control.CursorShape.Ibeam
        };
        field.AddThemeFontOverride("font", _fontBody);
        field.AddThemeFontSizeOverride("font_size", 26);
        field.AddThemeColorOverride("font_color", Colors.White);
        field.AddThemeColorOverride("font_placeholder_color", Hex("8c89a0"));
        return field;
    }

    private void ApplyPixelButtonStyle(Button button, bool green)
    {
        if (button == null)
            return;

        Color bg = green ? Hex("10142a") : Hex("21152f");
        Color border = green ? Hex("35e7f2") : Hex("6e5d89");
        Color hover = green ? Hex("35e7f2") : Hex("342044");
        Color text = green ? Hex("35e7f2") : Hex("f2efff");

        button.AddThemeStyleboxOverride("normal", MakeButtonStyle(bg, border, Hex("080612")));
        button.AddThemeStyleboxOverride("hover", MakeButtonStyle(hover, green ? Hex("a9fbff") : Hex("a18abd"), Hex("080612")));
        button.AddThemeStyleboxOverride("pressed", MakeButtonStyle(Hex("d72676"), Hex("ff7eb6"), Hex("080612")));
        button.AddThemeStyleboxOverride("focus", MakeButtonStyle(Hex("f5c451"), Hex("fff0a8"), Hex("d72676")));
        button.AddThemeColorOverride("font_color", text);
        button.AddThemeColorOverride("font_hover_color", green ? Hex("090717") : Hex("f7f4ff"));
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_focus_color", Hex("090717"));
        button.AddThemeColorOverride("font_outline_color", Hex("090717"));
        button.AddThemeConstantOverride("outline_size", 1);
    }

    private Label MakeLabel(string text, FontFile font, int size, Color color, HorizontalAlignment alignment)
    {
        Label label = new()
        {
            Text = text,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        if (font != null)
            label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private Control FullRectControl(string name)
    {
        Control control = new()
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ProcessMode = ProcessModeEnum.Always
        };
        ConfigureFullRect(control);
        return control;
    }

    private ColorRect FullRectColor(string name, Color color)
    {
        ColorRect rect = new()
        {
            Name = name,
            Color = color,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ConfigureFullRect(rect);
        return rect;
    }

    private void ConfigureFullRect(Control control)
    {
        control.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        control.OffsetLeft = 0.0f;
        control.OffsetTop = 0.0f;
        control.OffsetRight = 0.0f;
        control.OffsetBottom = 0.0f;
    }

    private void AnchorCenter(Control control, float width, float height, float xOffset = 0.0f, float yOffset = 0.0f)
    {
        control.AnchorLeft = 0.5f;
        control.AnchorRight = 0.5f;
        control.AnchorTop = 0.5f;
        control.AnchorBottom = 0.5f;
        control.OffsetLeft = -width * 0.5f + xOffset;
        control.OffsetRight = width * 0.5f + xOffset;
        control.OffsetTop = -height * 0.5f + yOffset;
        control.OffsetBottom = height * 0.5f + yOffset;
    }

    private void AnchorTopRight(Control control, float right, float top, float width, float height)
    {
        control.AnchorLeft = 1.0f;
        control.AnchorRight = 1.0f;
        control.AnchorTop = 0.0f;
        control.AnchorBottom = 0.0f;
        control.OffsetLeft = -right - width;
        control.OffsetRight = -right;
        control.OffsetTop = top;
        control.OffsetBottom = top + height;
    }

    private void FocusFirstButton(Node parent)
    {
        Control control = FindFirstFocusable(parent);
        control?.GrabFocus();
    }

    /// <summary>
    /// Re-fits every modal viewport after a canvas resize. Subscribed as an instance method so
    /// the shell can unsubscribe in <see cref="_ExitTree"/>; a capturing lambda on the viewport
    /// signal would outlive the shell and keep freed panels alive.
    /// </summary>
    private void SyncModalViewports()
    {
        foreach (System.Action sync in _modalViewportSyncs)
            sync();
    }

    private void ConfigureScreenFocus(Control screen)
    {
        List<Control> focusable = new();
        CollectFocusableControls(screen, focusable);
        for (int index = 0; index < focusable.Count; index++)
        {
            Control control = focusable[index];
            Control previous = focusable[(index - 1 + focusable.Count) % focusable.Count];
            Control next = focusable[(index + 1) % focusable.Count];
            control.FocusNeighborTop = previous.GetPath();
            control.FocusNeighborBottom = next.GetPath();
            control.FocusNeighborLeft = previous.GetPath();
            control.FocusNeighborRight = next.GetPath();
            control.FocusEntered += () => EnsureFocusedControlVisible(control);
        }
    }

    private static void CollectFocusableControls(Node parent, List<Control> output)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is Control control && control.FocusMode == Control.FocusModeEnum.All)
                output.Add(control);
            CollectFocusableControls(child, output);
        }
    }

    private static void EnsureFocusedControlVisible(Control control)
    {
        Node current = control.GetParent();
        while (current != null)
        {
            if (current is ScrollContainer scroll)
            {
                scroll.EnsureControlVisible(control);
                return;
            }
            current = current.GetParent();
        }
    }

    private Control FindFirstFocusable(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is Control control && control.FocusMode == Control.FocusModeEnum.All)
                return control;
            Control nested = FindFirstFocusable(child);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private Button FindFirstButton(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is Button button)
                return button;

            Button nested = FindFirstButton(child);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private void UpdateCrtTransform()
    {
        if (_crtWarp == null)
            return;

        if (_crtEnabled)
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            _crtWarp.Scale = new Vector2(1.01f, 1.01f);
            _crtWarp.Position = size * -0.005f;
        }
        else
        {
            _crtWarp.Scale = Vector2.One;
            _crtWarp.Position = Vector2.Zero;
        }
    }

    private StyleBoxFlat MakeButtonStyle(Color bg, Color border, Color shadow)
    {
        StyleBoxFlat style = new()
        {
            BgColor = bg,
            BorderColor = border,
            ShadowColor = shadow,
            ShadowSize = 3,
            ShadowOffset = new Vector2(3, 3)
        };
        style.SetBorderWidthAll(3);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(8);
        return style;
    }

    private StyleBoxFlat MakePillStyle(Color accentColor)
    {
        StyleBoxFlat style = new()
        {
            BgColor = new Color(0.025f, 0.02f, 0.08f, 0.88f),
            BorderColor = new Color(accentColor.R, accentColor.G, accentColor.B, 0.82f),
            ShadowColor = new Color(0, 0, 0, 0.70f),
            ShadowSize = 2,
            ShadowOffset = new Vector2(2, 2)
        };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(8);
        return style;
    }

    private StyleBoxFlat MakePanelStyle()
    {
        StyleBoxFlat style = new()
        {
            BgColor = Hex("171126"),
            BorderColor = Hex("6e5d89"),
            ShadowColor = Colors.Black,
            ShadowSize = 8,
            ShadowOffset = new Vector2(8, 8)
        };
        style.SetBorderWidthAll(4);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(22);
        return style;
    }

    private StyleBoxFlat MakeDarkBoxStyle()
    {
        StyleBoxFlat style = new()
        {
            BgColor = new Color(0, 0, 0, 0.48f),
            BorderColor = Hex("15141d")
        };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(12);
        return style;
    }

    private string PixelationLabel(int factor)
    {
        return factor switch
        {
            1 => "OFF (NO POST-FX)",
            2 => "2x (SMOOTH)",
            4 => "4x (RETRO)",
            8 => "8x (CHUNKY)",
            _ => $"{factor}x"
        };
    }

    /// <summary>
    /// A long modal (the settings form) legitimately scrolls, and the stock scrollbar is a
    /// plain grey bar that reads as a layout bug next to the pixel/neon chrome. Theme it.
    /// </summary>
    private void StyleModalScrollbar(ScrollContainer scroll)
    {
        VScrollBar bar = scroll.GetVScrollBar();
        if (bar == null)
            return;

        bar.CustomMinimumSize = new Vector2(6.0f, 0.0f);
        bar.AddThemeStyleboxOverride("scroll", MakeScrollTrackStyle());
        bar.AddThemeStyleboxOverride("scroll_focus", MakeScrollTrackStyle());
        bar.AddThemeStyleboxOverride("grabber", MakeScrollGrabberStyle(Hex("6e5d89")));
        bar.AddThemeStyleboxOverride("grabber_highlight", MakeScrollGrabberStyle(Hex("35e7f2")));
        bar.AddThemeStyleboxOverride("grabber_pressed", MakeScrollGrabberStyle(Hex("ff007f")));
    }

    private static StyleBoxFlat MakeScrollTrackStyle()
    {
        StyleBoxFlat style = new() { BgColor = new Color(0, 0, 0, 0.42f) };
        style.SetBorderWidthAll(0);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(0);
        return style;
    }

    private static StyleBoxFlat MakeScrollGrabberStyle(Color color)
    {
        StyleBoxFlat style = new() { BgColor = color };
        style.SetBorderWidthAll(0);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(0);
        return style;
    }

    private static Color Hex(string hex)
    {
        return Color.FromHtml("#" + hex.TrimStart('#'));
    }
}

internal partial class RetroScanlineOverlay : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        for (float y = 0.0f; y < size.Y; y += 4.0f)
            DrawRect(new Rect2(0.0f, y + 3.0f, size.X, 1.0f), new Color(0, 0, 0, 0.12f));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}

internal partial class RetroVignetteOverlay : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        DrawRect(new Rect2(0, 0, size.X, 58), new Color(0, 0, 0, 0.12f));
        DrawRect(new Rect2(0, size.Y - 90, size.X, 90), new Color(0, 0, 0, 0.20f));
        DrawRect(new Rect2(0, 0, 58, size.Y), new Color(0, 0, 0, 0.16f));
        DrawRect(new Rect2(size.X - 58, 0, 58, size.Y), new Color(0, 0, 0, 0.16f));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}

internal partial class RetroGridBackground : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        float horizon = size.Y * 0.50f;
        Color lineColor = new(1.0f, 0.0f, 0.50f, 0.24f);

        for (int i = -12; i <= 12; i++)
        {
            float topX = size.X * 0.5f + i * 23.0f;
            float bottomX = size.X * 0.5f + i * 96.0f;
            DrawLine(new Vector2(topX, horizon), new Vector2(bottomX, size.Y), lineColor, 1.0f);
        }

        for (int i = 0; i < 14; i++)
        {
            float t = i / 13.0f;
            float y = Mathf.Lerp(horizon, size.Y, t * t);
            DrawLine(new Vector2(0, y), new Vector2(size.X, y), lineColor, 1.0f);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}

internal partial class RetroSunControl : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        float radius = Mathf.Min(Size.X, Size.Y) * 0.48f;
        DrawCircle(center, radius, Color.FromHtml("#f12711"));
        DrawCircle(center + new Vector2(0, -14), radius * 0.78f, Color.FromHtml("#f5af19"));

        Color cutColor = Color.FromHtml("#10031f");
        for (int i = 0; i < 7; i++)
        {
            float y = center.Y + i * 18.0f;
            DrawRect(new Rect2(center.X - radius, y, radius * 2.0f, 7.0f), cutColor);
        }
    }
}

internal partial class RetroCheckerboardOverlay : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        const float cell = 32.0f;
        Vector2 size = Size;
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, 0.70f));

        for (float y = 0.0f; y < size.Y; y += cell)
        {
            for (float x = 0.0f; x < size.X; x += cell)
            {
                bool dark = ((int)(x / cell) + (int)(y / cell)) % 2 == 0;
                Color color = dark ? Color.FromHtml("#18181b") : Color.FromHtml("#0c0c0e");
                color.A = 0.85f;
                DrawRect(new Rect2(x, y, cell, cell), color);
            }
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}

internal partial class RetroSpeedometer : Control
{
    private static readonly Color RingColor = Color.FromHtml("#00f0ff");
    private static readonly Color MajorTickColor = Color.FromHtml("#fcd34d");
    private static readonly Color MinorTickColor = Color.FromHtml("#efeff5");
    private static readonly Color UnitColor = Color.FromHtml("#f5c451");
    private static readonly Color NeedleColor = Color.FromHtml("#ff007f");
    private static readonly string[] MajorTickLabels = { "0", "20", "40", "60", "80", "100" };
    private readonly FontFile _fontBody;
    private readonly FontFile _fontPixel;
    private readonly Vector2[] _needlePoints = new Vector2[3];
    private readonly Color[] _needleColors = new Color[3];
    private int _lastRoundedSpeed = int.MinValue;
    private string _speedText = "000";

    public float CurrentSpeed { get; set; } = 0.0f;
    public float MaxSpeed { get; set; } = 100.0f;

    public RetroSpeedometer(FontFile fontBody, FontFile fontPixel)
    {
        _fontBody = fontBody;
        _fontPixel = fontPixel;
        MouseFilter = MouseFilterEnum.Ignore;
        _needleColors[0] = NeedleColor;
        _needleColors[1] = NeedleColor;
        _needleColors[2] = NeedleColor;
    }

    public override void _Draw()
    {
        using var perf = PerfProbe.Measure(PerfHotspot.RetroSpeedometerDraw);
        Vector2 size = Size;
        Vector2 center = size * 0.5f;
        float radius = Mathf.Min(size.X, size.Y) * 0.45f;

        // 1. Draw dark background circle with a neon-tinted background color
        DrawCircle(center, radius, new Color(0.025f, 0.02f, 0.08f, 0.88f));

        // 2. Draw circular border ring (glow style using neon cyan)
        float startAngleRad = Mathf.DegToRad(135.0f);
        float endAngleRad = Mathf.DegToRad(405.0f);
        DrawArc(center, radius - 4.0f, startAngleRad, endAngleRad, 64, RingColor, 4.0f);

        // 3. Draw tick marks and values
        for (int s = 0; s <= 100; s += 10)
        {
            float t = s / 100.0f;
            float angleDeg = 135.0f + t * 270.0f;
            float angleRad = Mathf.DegToRad(angleDeg);
            Vector2 dir = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));

            bool isMajor = s % 20 == 0;
            float tickStart = radius - (isMajor ? 16.0f : 10.0f);
            float tickEnd = radius - 6.0f;

            Color tickColor = isMajor ? MajorTickColor : MinorTickColor;
            DrawLine(center + dir * tickStart, center + dir * tickEnd, tickColor, isMajor ? 2.5f : 1.5f);

            // Draw numbers for major ticks
            if (isMajor)
            {
                float textDist = radius - 30.0f;
                Vector2 textPos = center + dir * textDist;
                string valStr = MajorTickLabels[s / 20];
                Vector2 stringSize = _fontPixel.GetStringSize(valStr, HorizontalAlignment.Center, -1, 10);
                DrawString(_fontPixel, textPos + new Vector2(0, stringSize.Y * 0.35f), valStr, HorizontalAlignment.Center, -1, 10, MajorTickColor);
            }
        }

        // 4. Draw digital display box framing the speed numbers (centered slightly above pivot)
        Vector2 boxPos = center + new Vector2(-40.0f, -42.0f);
        Vector2 boxSize = new Vector2(80.0f, 32.0f);
        DrawRect(new Rect2(boxPos, boxSize), new Color(0.0f, 0.0f, 0.0f, 0.5f), true);
        DrawRect(new Rect2(boxPos, boxSize), RingColor, false, 1.5f);

        // 5. Draw digital speed value inside the frame
        int roundedSpeed = Mathf.RoundToInt(CurrentSpeed);
        if (roundedSpeed != _lastRoundedSpeed)
        {
            _lastRoundedSpeed = roundedSpeed;
            _speedText = roundedSpeed.ToString("000");
        }
        DrawString(_fontBody, center + new Vector2(0, -18.0f), _speedText, HorizontalAlignment.Center, -1, 26, Colors.White);

        // 6. Draw speed unit text ("MPH") below the center pin
        string unitStr = "MPH";
        DrawString(_fontPixel, center + new Vector2(0, 36.0f), unitStr, HorizontalAlignment.Center, -1, 11, UnitColor);

        // 7. Draw tapered neon needle pointing to current speed
        float clampedSpeed = Mathf.Clamp(CurrentSpeed, 0.0f, MaxSpeed);
        float needleAngleDeg = 135.0f + (clampedSpeed / MaxSpeed) * 270.0f;
        float needleAngleRad = Mathf.DegToRad(needleAngleDeg);
        Vector2 needleDir = new Vector2(Mathf.Cos(needleAngleRad), Mathf.Sin(needleAngleRad));
        float needleLength = radius - 14.0f;

        Vector2 perp = new Vector2(-needleDir.Y, needleDir.X);
        Vector2 p1 = center + perp * 3.5f;
        Vector2 p2 = center - perp * 3.5f;
        Vector2 p3 = center + needleDir * needleLength;
        _needlePoints[0] = p1;
        _needlePoints[1] = p2;
        _needlePoints[2] = p3;
        DrawPolygon(_needlePoints, _needleColors);

        // 8. Center Pin (layered circles)
        DrawCircle(center, 9.0f, NeedleColor);
        DrawCircle(center, 4.0f, MajorTickColor);
    }
}
