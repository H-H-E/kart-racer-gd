using Godot;
using System;
using System.Collections.Generic;

public partial class RetroNeonCabShell : CanvasLayer
{
    [Export] public NodePath KartPath { get; set; } = "../Kart";
    [Export] public NodePath PostProcessMeshPath { get; set; } = "../Camera3D/MeshInstance3D";
    [Export] public int DefaultPixelation { get; set; } = 4;

    private const string SettingsPath = "user://pain_taxi_settings.cfg";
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
        CrownGarage,
        Permits,
        ChopShop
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
    private Control _permitsScreen;
    private Control _chopShopScreen;
    private Label _chopShopResourceLabel;
    private readonly Dictionary<string, Label> _chopShopStatusLabels = new();
    private readonly Dictionary<string, Button> _chopShopButtons = new();
    private readonly Dictionary<string, Button> _chopShopEquipButtons = new();
    private Label _permitsScrapLabel;
    private readonly Dictionary<string, Label> _permitStatusLabels = new();
    private readonly Dictionary<string, Button> _permitButtons = new();
    private Label _districtHudLabel;
    private string _districtHudText = string.Empty;
    private CrownShowroom _crownShowroom;
    private RetroScanlineOverlay _scanlineOverlay;
    private RetroVignetteOverlay _crtOverlay;

    private Label _scoreLabel;
    private Label _healthLabel;
    private RetroSpeedometer _speedometer;
    private Slipstream _slipstream;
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
    private Label _shiftTag;
    private int _cachedShift, _cachedQuota, _cachedEarnings, _cachedRivals;
    private string _roadStatus;
    private bool _cachedBoostReady;
    private Tween _speechTween;
    private Label _resultTitleLabel;
    private Label _resultGradeLabel;
    private Label _resultHint;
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
    private readonly Button[] _pitSkillButtons = new Button[3];
    private readonly string[] _pitDraftIds = { "", "", "" };
    private Button _pitRerollButton;
    private Control _pitStopSection;
    private Label _skillStripLabel;
    private int _cachedCabMasteryLevel = 1;
    private Label _weaponLabel;
    private Label _connectionStatusLabel;
    private LineEdit _joinAddressField;
    private LineEdit _playerNameField;
    private Label _pauseSpeedLabel;
    private Label _pauseDistanceLabel;
    private Label _volumeLabel;
    private HSlider _volumeSlider;
    private Label _pixelLabel;
    private Button _audioButton;
    private Button _scanlineButton;
    private Button _crtButton;
    private Button _reducedMotionButton;
    private Button _dailyRunButton;
    private Label _vehicleLabel;
    private Label _vehicleMasteryLabel;
    private Control _crownCustomization;
    private Button _crownRoofSignButton;
    private Button[] _crownSwatchButtons = Array.Empty<Button>();
    private ColorRect[] _crownSwatchIndicators = Array.Empty<ColorRect>();
    private Button[] _crownViewButtons = Array.Empty<Button>();
    private Label _crownGaragePaintLabel;
    private Label _crownGarageStatusLabel;
    private readonly Dictionary<int, Button> _pixelButtons = new();
    private readonly List<Button> _lookButtons = new();
    private static readonly string[] Looks = { "CLASSIC", "NEON", "ARCADE", "CLEAR" };
    private int _look = 1;

    private FontFile _fontBody;
    private FontFile _fontPixel;
    private FontFile _fontOrbitron;
    private FontFile _fontScript;
    private Kart _kart;
    private ShaderMaterial _postProcessMaterial;
    private MeshInstance3D _postProcessMesh;
    private SubViewport _pixelWorld;
    private TextureRect _worldImage;
    public SubViewport PixelWorld => _pixelWorld;
    private Transform3D _kartInitialTransform;
    private bool _hasKartInitialTransform;
    private bool _pendingStartRun;
    private bool _pendingStartEndless;
    private int? _pendingSeedOverride;
    private bool _modeEventsWired;
    private static bool OnHighway => EndlessRoadMode.Instance is { State: not EndlessRoadMode.RunState.Idle };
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
    private bool _scanlinesEnabled;
    private bool _crtEnabled;
    private bool _reducedMotion;
    private int _crownPaintIndex;
    private int _crownSelectedView;
    private bool _crownRoofSignVisible = true;
    private int _selectedVehicleOption;
    private double _cityDistance;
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
    private TaxiMode.ObjectiveKind _cachedObjectiveKind;
    private bool _cachedObjectiveSearching;
    private Color _cachedObjectiveColor = new(-1.0f, -1.0f, -1.0f, -1.0f);
    private int _cachedTimerSec = int.MinValue;
    private int _cachedRank = int.MinValue;
    private int _cachedRankTotal = int.MinValue;
    private EndlessRoadMode.RunState _cachedErState = (EndlessRoadMode.RunState)(-1);
    private Label _floatingCashLabel;
    private float _rewardTime = 1.6f;
    private bool _rewardFontReady;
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
        if (TaxiMode.Instance != null)
        {
            TaxiMode.Instance.DistrictChanged += OnDistrictChanged;
            TaxiMode.Instance.AlertBannerRequested += OnAlertBannerRequested;
        }
        if (EndlessRoadMode.Instance != null)
            EndlessRoadMode.Instance.SectorChanged += OnSectorChanged;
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
        GetViewport().SizeChanged += UpdatePixelWorld;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;

        if (IsInstanceValid(GetViewport()))
        {
            GetViewport().SizeChanged -= UpdateCrtTransform;
            GetViewport().SizeChanged -= SyncModalViewports;
            GetViewport().SizeChanged -= UpdatePixelWorld;
            if (_pixelWorld != null)
                GetViewport().Disable3D = false;
        }

        _modalViewportSyncs.Clear();

        if (GetTree() != null)
            GetTree().Paused = false;

        if (MultiplayerManager.Instance != null)
            MultiplayerManager.Instance.ConnectionStateChanged -= OnConnectionStateChanged;

        if (EndlessRoadMode.Instance != null)
        {
            EndlessRoadMode.Instance.StateChanged -= OnEndlessStateChanged;
            EndlessRoadMode.Instance.SectorChanged -= OnSectorChanged;
        }

        if (TaxiMode.Instance != null)
        {
            TaxiMode.Instance.DistrictChanged -= OnDistrictChanged;
            TaxiMode.Instance.AlertBannerRequested -= OnAlertBannerRequested;
        }

        if (_modeEventsWired && TaxiMode.Instance != null)
        {
            TaxiMode.Instance.MatchStateChanged -= OnMatchStateChanged;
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

        if (_currentScreen == ShellScreen.Gameplay && _rewardTime < 1.6f)
            AnimateReward((float)delta);

        if (_currentScreen != ShellScreen.Gameplay)
            return;

        float speed = GetKartSpeedMetersPerSecond();
        if (OnHighway)
        {
            if (EndlessRoadMode.Instance.State == EndlessRoadMode.RunState.Running)
                _playTime += delta;
        }
        else if (!IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Active)
        {
            _playTime += delta;
            _cityDistance += speed * delta;
        }
        if (_kart?.CurrentDriftPhase == Kart.DriftPhase.Holding)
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
        _cityDistance = 0.0;
        _playTime = 0.0;
        _driftMeters = 0.0;
        if (OnHighway) EndlessRoadDirector.Instance?.Deactivate();
        ResetRunHud();
        WireModeEvents();
        TrackBuilder.Instance?.SetEndlessPresentation(false);
        ShowScreen(ShellScreen.Gameplay);
        AnnounceNewUnlocks();

        if (!IsNetworked())
        {
            GameManager.Instance?.StartSoloSession();
        }
        UpdateGameplayStats(GetKartSpeedMetersPerSecond());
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
        StartEndlessRoadWithSeed(DailyRunSeed());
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
        EndlessRoadMode endless = OnHighway ? EndlessRoadMode.Instance : null;
        TaxiMode taxi = TaxiMode.Instance;
        bool validKart = kart != null && GodotObject.IsInstanceValid(kart);
        bool hasPassenger = validKart && kart.ActivePassenger.HasValue;
        string modeName = OnHighway ? "endless" : taxi != null ? "taxi" : "unknown";
        int peerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        double score = endless != null
            ? endless.Score
            : GameManager.Instance?.GetPlayerScore(peerId) ?? 0;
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
        AddVisibleScreen(visibleScreens, _permitsScreen, "permits");
        AddVisibleScreen(visibleScreens, _chopShopScreen, "chop_shop");
        AddVisibleScreen(visibleScreens, _creditsScreen, "credits");
        AddVisibleScreen(visibleScreens, _resultsScreen, "results");

        var result = new Godot.Collections.Dictionary();
        result["screen"] = _currentScreen.ToString().ToLowerInvariant();
        result["actual_screen"] = _currentScreen.ToString().ToLowerInvariant();
        result["visible_screens"] = visibleScreens;
        result["mode"] = modeName;
        result["phase"] = endless != null
            ? endless.State.ToString().ToLowerInvariant()
            : taxi?.Phase.ToString().ToLowerInvariant() ?? "unknown";
        result["score"] = score;
        result["elapsed_seconds"] = _playTime;
        result["time_remaining_seconds"] = timeRemaining;
        result["distance_meters"] = endless?.DistanceMeters ?? 0.0f;
        result["health"] = endless != null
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
        var records = RunRecordManager.Load();
        result["dispatch_rank"] = records.DispatchRank;
        result["dispatch_xp"] = records.DispatchXp;
        result["scrap"] = records.Scrap;
        result["rivals_wrecked_run"] = taxi?.RivalsWreckedRun ?? 0;
        result["active_skills"] = new Godot.Collections.Array<string>(GameManager.Instance?.GetActiveSkills(peerId) ?? Array.Empty<string>());
        int masteryOpt = validKart ? Mathf.Clamp(kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1) : 0;
        result["cab_mastery_level"] = CabPerkRules.ComputeMasteryLevel(records.CabMasteryXp[masteryOpt]);
        result["surge_multiplier"] = GameManager.Instance?.GetSurgeMultiplier(peerId) ?? 1.0f;
        result["current_district"] = taxi?.CurrentPlayerDistrict ?? 0;
        result["highway_sector"] = endless?.CurrentSector ?? 0;
        result["city_heat"] = taxi?.CityHeat ?? 0.0f;
        result["unlocked_permits"] = new Godot.Collections.Array<string>(records.UnlockedPermits ?? new List<string>());
        result["neon_cells"] = records.NeonCells;
        result["contraband_tech"] = records.ContrabandTech;
        result["equipped_starting_weapon"] = records.EquippedStartingWeaponId ?? string.Empty;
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
        _dailyRunButton.Text = best > 0 ? $"DAILY ROAD    {best:N0} m" : "DAILY ROAD";
        _dailyRunButton.AddThemeFontSizeOverride("font_size", best > 0 ? 24 : 31);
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
        if (IsNetworked() || !IsInstanceValid(_kart)) return;
        // Consumed here so a later unseeded run is not pinned to the daily seed.
        int seedOverride = _pendingSeedOverride ?? (int)GD.RandRange(1, 2147483646);
        _pendingSeedOverride = null;
        _cityDistance = 0.0;
        _playTime = 0.0;
        _driftMeters = 0.0;
        _objectiveDirectionLabel.Visible = false;
        if (!_rewardFontReady && _fontOrbitron != null)
        {
            // Cache the score font and its outline before the first impact.
            foreach (char ch in "TAKEDOWN! +BOOST RIVAL WRECKED! +95 NEAR MISS!")
            {
                int glyph = _fontOrbitron.GetGlyphIndex(36, ch, 0);
                _fontOrbitron.RenderGlyph(0, new Vector2I(36, 0), glyph);
                _fontOrbitron.RenderGlyph(0, new Vector2I(36, 8), glyph);
            }
            _rewardFontReady = true;
        }
        WireModeEvents();
        TrackBuilder.Instance?.SetEndlessPresentation(true);
        GameManager.Instance?.ResetSoloSession();
        EndlessRoadDirector.EnsureInTree(this);
        EndlessRoadDirector.Instance.Activate(_kart, seedOverride);
        ResetRunHud();
        ShowScreen(ShellScreen.Gameplay);
        AnnounceNewUnlocks();
        UpdateGameplayStats(0);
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
        _cachedErState = (EndlessRoadMode.RunState)(-1);
        ShowScreen(ShellScreen.Gameplay);
    }

    public void RestartRun()
    {
        if (OnHighway)
        {
            StartEndlessRoadWithSeed(EndlessRoadMode.Instance.RunSeed);
            return;
        }
        ResetKart();
        StartRun();
    }

    public void AdvanceOrRestartRun()
    {
        if (!IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission)
        {
            ShowScreen(ShellScreen.Gameplay);
            ResetRunHud();
            GameManager.Instance?.ContinueSoloSession();
            return;
        }

        RestartRun();
    }

    public void BuyPitRepair()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        int cost = CabPerkRules.ComputePitRepairCost(_kart?.VehicleOption ?? 0);
        if (GameManager.Instance?.TryPurchaseRepair(1, cost) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyPitSkillSlot(int slot)
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (slot < 0 || slot >= _pitDraftIds.Length)
            return;

        string skillId = _pitDraftIds[slot];
        if (string.IsNullOrEmpty(skillId))
            return;

        if (GameManager.Instance?.TryPurchaseSkill(1, skillId) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void RerollPitSkills()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryRerollPitStop(1) == true)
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
        if (OnHighway) EndlessRoadDirector.Instance?.Deactivate();
        else if (!IsNetworked()) TaxiMode.Instance?.FlushRunProgressionOnExit();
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

    public void SetVisualPreset(int index)
    {
        _look = Mathf.Clamp(index, 0, Looks.Length - 1);
        SetPixelation(_look switch { 2 => 3, 3 => 1, _ => 2 });
        SetScanlinesEnabled(_look is 0 or 2);
        SetCrtEnabled(_look is 0 or 2);
    }

    public void SetPixelation(int factor)
    {
        _pixelationFactor = Mathf.Clamp(factor, 1, 16);
        _postProcessMaterial?.SetShaderParameter("pixel_size", _pixelationFactor);
        _postProcessMaterial?.SetShaderParameter("treatment", _look);
        for (int i = 0; i < _lookButtons.Count; i++)
            ApplyPixelButtonStyle(_lookButtons[i], i == _look);
        // The grade, quantisation, and dither run in one full-screen pass even at 1x, so OFF
        // hides the overlay instead of paying for a pass with neutral settings.
        if (_postProcessMesh != null)
            _postProcessMesh.Visible = _pixelationFactor > 1;
        UpdatePixelWorld();

        if (_pixelLabel != null)
            _pixelLabel.Text = PixelationLabel(_pixelationFactor);

        foreach (KeyValuePair<int, Button> entry in _pixelButtons)
        {
            bool active = entry.Key == _pixelationFactor;
            ApplyPixelButtonStyle(entry.Value, active);
        }
    }

    // The retro pass takes one sample per pixel block. Render directly on
    // that grid, then nearest-expand only the world. HUD and menus stay native.
    private void UpdatePixelWorld()
    {
        if (_postProcessMaterial == null || DisplayServer.GetName() == "headless" ||
            _postProcessMesh.GetParent() is not Camera3D camera) return;
        Viewport main = GetViewport();
        Vector2I size = GetWindow().Size;
        int scale = _pixelationFactor == 3 ? 3 : _pixelationFactor % 2 == 0 ? 2 : 1;
        bool useGrid = scale > 1 && size.X >= scale && size.Y >= scale;
        if (useGrid && _pixelWorld == null)
        {
            var layer = new CanvasLayer { Layer = -1, Name = "PixelWorldLayer" };
            AddChild(layer);
            _pixelWorld = new SubViewport
            {
                Name = "PixelWorld", World3D = main.World3D, HandleInputLocally = false,
                GuiDisableInput = true, MeshLodThreshold = main.MeshLodThreshold * 0.5f,
                Msaa3D = Viewport.Msaa.Msaa2X
            };
            layer.AddChild(_pixelWorld);
            RenderingServer.ViewportAttachCamera(_pixelWorld.GetViewportRid(), camera.GetCameraRid());
            _worldImage = new TextureRect
            {
                Texture = _pixelWorld.GetTexture(), TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore
            };
            layer.AddChild(_worldImage);
            _worldImage.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        _postProcessMaterial.SetShaderParameter("grid_scale", useGrid ? scale : 1);
        bool showRoad = _currentScreen != ShellScreen.Main;
        main.Disable3D = useGrid || !showRoad;
        if (_pixelWorld == null) return;
        if (useGrid)
        {
            _pixelWorld.Size = (size + Vector2I.One * (scale - 1)) / scale;
            _pixelWorld.MeshLodThreshold = main.MeshLodThreshold / scale;
        }
        _worldImage.Visible = useGrid && showRoad;
        _pixelWorld.RenderTargetUpdateMode = useGrid && showRoad ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
    }

    public void SetScanlinesEnabled(bool enabled)
    {
        _scanlinesEnabled = enabled;
        if (_scanlineOverlay != null)
            _scanlineOverlay.Visible = enabled && _currentScreen == ShellScreen.Gameplay;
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
            _crtOverlay.Visible = enabled && _currentScreen == ShellScreen.Gameplay;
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
        _permitsScreen = BuildPermitsScreen();
        _chopShopScreen = BuildChopShopScreen();

        _crtWarp.AddChild(_mainMenuScreen);
        _crtWarp.AddChild(_multiplayerScreen);
        _crtWarp.AddChild(_gameplayScreen);
        _crtWarp.AddChild(_pauseScreen);
        _crtWarp.AddChild(_settingsScreen);
        _crtWarp.AddChild(_creditsScreen);
        _crtWarp.AddChild(_resultsScreen);
        _crtWarp.AddChild(_crownGarageScreen);
        _crtWarp.AddChild(_permitsScreen);
        _crtWarp.AddChild(_chopShopScreen);

        ConfigureScreenFocus(_mainMenuScreen);
        ConfigureScreenFocus(_multiplayerScreen);
        ConfigureScreenFocus(_pauseScreen);
        ConfigureScreenFocus(_settingsScreen);
        ConfigureScreenFocus(_creditsScreen);
        ConfigureScreenFocus(_resultsScreen);
        ConfigureScreenFocus(_crownGarageScreen);
        ConfigureScreenFocus(_permitsScreen);
        ConfigureScreenFocus(_chopShopScreen);

        _audioButton = MakePixelButton("AUDIO ON", true, 112.0f, 34.0f);
        _audioButton.Name = "AudioToggleButton";
        AnchorTopRight(_audioButton, 16.0f, 16.0f, 158.0f, 36.0f);
        _audioButton.Pressed += ToggleAudio;
        _shellRoot.AddChild(_audioButton);

        _scanlineOverlay = new RetroScanlineOverlay { Name = "ScanlinesLayer" };
        ConfigureFullRect(_scanlineOverlay);
        _shellRoot.AddChild(_scanlineOverlay);

        _crtOverlay = new RetroVignetteOverlay { Name = "CrtVignetteOverlay" };
        ConfigureFullRect(_crtOverlay);
        _shellRoot.AddChild(_crtOverlay);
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

        int opt = Mathf.Clamp(_kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1);
        int masteryXp = records.CabMasteryXp[opt];
        int masteryLv = CabPerkRules.ComputeMasteryLevel(masteryXp);
        _cachedCabMasteryLevel = masteryLv;
        CabPerkRules.CabPerkDef perk = CabPerkRules.GetPerk(opt);

        if (_vehicleLabel != null)
            _vehicleLabel.Text = masteryLv >= 3 ? $"★ {_kart.VehicleName}" : _kart.VehicleName;

        if (_vehicleSubtitleLabel != null)
            _vehicleSubtitleLabel.Text = $"{_kart.GetVehicleSubtitle()}  •  {perk.PerkName}";

        if (_vehicleMasteryLabel != null)
        {
            _vehicleMasteryLabel.Text = masteryLv >= CabPerkRules.MaxMasteryLevel
                ? $"MASTERY LV {masteryLv} MAX ({masteryXp} XP)  •  {perk.Summary}"
                : $"MASTERY LV {masteryLv} ({masteryXp}/{CabPerkRules.NextMasteryThreshold(masteryLv)} XP)  •  {perk.Summary}";
        }

        if (_crownCustomization != null)
            _crownCustomization.Visible = _kart.VehicleOption == 5;
        _menuCab?.ShowCar(_kart);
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

        _slipstream = new Slipstream { Name = "Slipstream", MouseFilter = Control.MouseFilterEnum.Ignore };
        ConfigureFullRect(_slipstream);
        screen.AddChild(_slipstream);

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

        _scoreLabel = MakeLabel("$0", _fontOrbitron, 26, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("ScorePill", _scoreLabel, Hex("f5c451"), 170.0f, 60.0f));

        _healthLabel = MakeLabel("HP 100%", _fontBody, 34, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("BoostPill", _healthLabel, Hex("ff77a2"), 150.0f, 60.0f));

        _timerLabel = MakeLabel("03:00", _fontOrbitron, 26, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("TimerPill", _timerLabel, Hex("79f5fa"), 156.0f, 60.0f));

        _districtHudLabel = MakeLabel("DOWNTOWN CORE", _fontOrbitron, 18, Hex("79f5fa"), HorizontalAlignment.Left);
        _districtHudLabel.Name = "DistrictHudLabel";
        _districtHudLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _districtHudLabel.AnchorLeft = 0.0f;
        _districtHudLabel.AnchorTop = 0.0f;
        _districtHudLabel.OffsetLeft = 36.0f;
        _districtHudLabel.OffsetTop = 98.0f;
        _districtHudLabel.OffsetRight = 560.0f;
        _districtHudLabel.OffsetBottom = 132.0f;
        _districtHudLabel.AddThemeColorOverride("font_outline_color", Hex("080c20"));
        _districtHudLabel.AddThemeConstantOverride("outline_size", 5);
        screen.AddChild(_districtHudLabel);

        HBoxContainer hudRowRight = new()
        {
            Name = "HudTopRight",
            Alignment = BoxContainer.AlignmentMode.End,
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

        _rankLabel = MakeLabel("RANK", _fontBody, 34, Colors.White, HorizontalAlignment.Center);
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
        _objectiveDirectionLabel.Name = "HeadingArrow";
        _objectiveDirectionLabel.CustomMinimumSize = new Vector2(52, 52);
        _objectiveDirectionLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _objectiveDirectionLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _objectiveDirectionLabel.Resized += () => _objectiveDirectionLabel.PivotOffset = _objectiveDirectionLabel.Size * 0.5f;
        _checkpointLabel = MakeLabel("", _fontOrbitron, 25, Colors.White, HorizontalAlignment.Center);
        _checkpointLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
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

        _skillStripLabel = MakeLabel("", _fontBody, 18, Hex("fcd34d"), HorizontalAlignment.Center);
        _skillStripLabel.Name = "SkillStripLabel";
        _skillStripLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _skillStripLabel.AddThemeColorOverride("font_outline_color", Hex("090717"));
        _skillStripLabel.AddThemeConstantOverride("outline_size", 5);
        _skillStripLabel.Visible = false;
        statusContainer.AddChild(_skillStripLabel);

        _statusLabel = MakeLabel("STATUS: VACANT", _fontBody, 30, Hex("00ff00"), HorizontalAlignment.Center);
        statusContainer.AddChild(WrapPill("StatusPill", _statusLabel, Hex("79f5fa"), 360.0f, 50.0f));

        statusContainer.AnchorLeft = 0.5f;
        statusContainer.AnchorRight = 0.5f;
        statusContainer.AnchorTop = 1.0f;
        statusContainer.AnchorBottom = 1.0f;
        statusContainer.OffsetLeft = -180.0f;
        statusContainer.OffsetRight = 180.0f;
        statusContainer.OffsetTop = -134.0f;
        statusContainer.OffsetBottom = -32.0f;
        screen.AddChild(statusContainer);

        _stopLabel = MakeLabel(">> STOP <<", _fontOrbitron, 48, Hex("ff0055"), HorizontalAlignment.Center);
        _stopLabel.Name = "DrivingPrompt";
        _stopLabel.AddThemeColorOverride("font_color", Colors.White);
        _stopLabel.AddThemeColorOverride("font_outline_color", Hex("090717"));
        _stopLabel.AddThemeConstantOverride("outline_size", 7);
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

        _floatingCashLabel = MakeLabel("", _fontOrbitron, 36, Colors.White, HorizontalAlignment.Center);
        _floatingCashLabel.Name = "FloatingCashLabel";
        _floatingCashLabel.AnchorLeft = 0.5f;
        _floatingCashLabel.AnchorRight = 0.5f;
        _floatingCashLabel.AnchorTop = 0.5f;
        _floatingCashLabel.AnchorBottom = 0.5f;
        _floatingCashLabel.PivotOffset = new Vector2(340, 25);
        _floatingCashLabel.OffsetLeft = -340;
        _floatingCashLabel.OffsetRight = 340;
        _floatingCashLabel.OffsetTop = -150.0f;
        _floatingCashLabel.OffsetBottom = -100.0f;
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
        _passengerSpeechPanel.AnchorLeft = 0;
        _passengerSpeechPanel.AnchorRight = 0;
        _passengerSpeechPanel.AnchorTop = 1.0f;
        _passengerSpeechPanel.AnchorBottom = 1.0f;
        _passengerSpeechPanel.OffsetLeft = 32;
        _passengerSpeechPanel.OffsetRight = 482;
        _passengerSpeechPanel.OffsetTop = -88;
        _passengerSpeechPanel.OffsetBottom = -32;
        _passengerSpeechLabel = MakeLabel("STEP ON IT!", _fontBody, 24, Colors.White, HorizontalAlignment.Center);
        _passengerSpeechPanel.AddChild(_passengerSpeechLabel);
        screen.AddChild(_passengerSpeechPanel);

        Label shiftTag = _shiftTag = MakeLabel("", _fontBody, 30, Hex("fcd34d"), HorizontalAlignment.Left);
        shiftTag.Name = "ShiftTag";
        shiftTag.AnchorLeft = 0.0f;
        shiftTag.AnchorTop = 0.0f;
        shiftTag.OffsetLeft = 32.0f;
        shiftTag.OffsetTop = 101.0f;
        shiftTag.OffsetRight = 735.0f;
        shiftTag.OffsetBottom = 134.0f;
        shiftTag.AddThemeColorOverride("font_outline_color", Hex("090717"));
        shiftTag.AddThemeConstantOverride("outline_size", 8);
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
        _countdownLabel.OffsetTop = -250.0f;
        _countdownLabel.OffsetBottom = -70.0f;
        _countdownLabel.AddThemeColorOverride("font_outline_color", Hex("0b0214"));
        _countdownLabel.AddThemeConstantOverride("outline_size", 10);
        _countdownLabel.Visible = false;
        screen.AddChild(_countdownLabel);

        _speedometer = new RetroSpeedometer(_fontOrbitron, _fontPixel) { Name = "SpeedometerGauge" };
        _speedometer.AnchorLeft = 1.0f;
        _speedometer.AnchorRight = 1.0f;
        _speedometer.AnchorTop = 1.0f;
        _speedometer.AnchorBottom = 1.0f;
        _speedometer.OffsetLeft = -245.0f;
        _speedometer.OffsetRight = -24.0f;
        _speedometer.OffsetTop = -245.0f;
        _speedometer.OffsetBottom = -24.0f;
        screen.AddChild(_speedometer);

        return screen;
    }

    private Control BuildPauseScreen()
    {
        Control screen = FullRectControl("PauseScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;

        screen.AddChild(FullRectColor("PauseBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.72f)));

        PanelContainer panel = AddScrollablePanel(screen, "PausePanel", 480.0f, 410.0f);

        VBoxContainer stack = new()
        {
            Name = "PauseStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 12);
        panel.AddChild(stack);

        Label title = MakeLabel("PAUSED", _fontOrbitron, 38, Hex("35e7f2"), HorizontalAlignment.Center);
        title.AddThemeColorOverride("font_shadow_color", Colors.Black);
        title.AddThemeConstantOverride("shadow_offset_x", 2);
        title.AddThemeConstantOverride("shadow_offset_y", 2);
        stack.AddChild(title);

        ColorRect divider = new() { Name = "PauseDivider", Color = Hex("ff2d7a"), CustomMinimumSize = new Vector2(0, 2) };
        stack.AddChild(divider);

        HBoxContainer stats = new()
        {
            Name = "PauseStats",
            CustomMinimumSize = new Vector2(0, 68),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stats.AddThemeConstantOverride("separation", 18);
        stack.AddChild(WrapDarkBox("PauseStatsBox", stats));

        _pauseDistanceLabel = AddStat(stats, "DIST", "0m", Hex("35e7f2"));
        _pauseSpeedLabel = AddStat(stats, "SPEED", "000 MPH", Hex("f5c451"));
        _pauseRivalsLabel = AddStat(stats, "RIVALS", "00", Hex("ff2d7a"));

        Control pauseSpacer = new() { CustomMinimumSize = new Vector2(0, 2) };
        stack.AddChild(pauseSpacer);

        Button resume = MakePixelButton("RESUME", true, 412.0f, 52.0f);
        resume.Name = "ResumeButton";
        resume.Pressed += ResumeRun;
        stack.AddChild(resume);

        Button settings = MakePixelButton("SETTINGS", false, 412.0f, 44.0f);
        settings.Name = "PauseSettingsButton";
        settings.Pressed += () => OpenSettings("pause");
        stack.AddChild(settings);

        Button restart = MakePixelButton("RESTART", false, 412.0f, 44.0f);
        restart.Name = "RestartButton";
        restart.Pressed += RestartRun;
        stack.AddChild(restart);

        Button quit = MakePixelButton("QUIT TO MAIN", false, 412.0f, 44.0f);
        quit.Name = "QuitToMainButton";
        quit.AddThemeColorOverride("font_color", new Color(1.0f, 0.62f, 0.62f));
        quit.Pressed += ExitToMainMenu;
        stack.AddChild(quit);

        Label hint = MakeLabel("ESC RESUME", _fontPixel, 10, Hex("8c89a0"), HorizontalAlignment.Center);
        stack.AddChild(hint);

        return screen;
    }

    private Control BuildResultsScreen()
    {
        Control screen = FullRectControl("ResultsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("ResultsBackdrop", new Color(0.01f, 0.025f, 0.11f, 0.68f)));

        RetroGridBackground grid = new() { Name = "ResultsNeonGrid", Modulate = new Color(1, 1, 1, 0.3f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "ResultsPanel", 780.0f, 420.0f);

        VBoxContainer stack = new()
        {
            Name = "ResultsStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 14);
        panel.AddChild(stack);

        _resultTitleLabel = MakeLabel("SHIFT COMPLETE", _fontOrbitron, 40, Hex("f5c451"), HorizontalAlignment.Center);
        _resultTitleLabel.Name = "ResultTitleLabel";
        stack.AddChild(_resultTitleLabel);

        ColorRect resultsDivider = new() { Name = "ResultsDivider", Color = Hex("ff2d7a"), CustomMinimumSize = new Vector2(0, 2) };
        stack.AddChild(resultsDivider);

        HBoxContainer columns = new()
        {
            Name = "ResultsColumns",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        columns.AddThemeConstantOverride("separation", 18);
        stack.AddChild(columns);

        VBoxContainer summaryColumn = new()
        {
            Name = "ResultsSummaryColumn",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        summaryColumn.AddThemeConstantOverride("separation", 10);
        columns.AddChild(summaryColumn);

        _resultGradeLabel = MakeLabel("GRADE: S", _fontOrbitron, 52, Hex("f5c451"), HorizontalAlignment.Center);
        _resultGradeLabel.Name = "ResultGradeLabel";
        summaryColumn.AddChild(_resultGradeLabel);

        _resultSummaryLabel = MakeLabel("DOWNTOWN SHIFT COMPLETE", _fontBody, 26, Hex("f2efff"), HorizontalAlignment.Center);
        _resultSummaryLabel.Name = "ResultSummaryLabel";
        summaryColumn.AddChild(_resultSummaryLabel);

        _resultStandingsLabel = MakeLabel("CASH: $0  •  RANK: 1/3", _fontBody, 28, Hex("35e7f2"), HorizontalAlignment.Center);
        _resultStandingsLabel.Name = "ResultStandingsLabel";
        summaryColumn.AddChild(WrapDarkBox("ResultStandingsBox", _resultStandingsLabel));

        _resultRecordLabel = MakeLabel("PERSONAL BESTS: SHIFT 1  •  CASH $0", _fontBody, 20, Hex("f5c451"), HorizontalAlignment.Center);
        _resultRecordLabel.Name = "ResultRecordLabel";
        summaryColumn.AddChild(_resultRecordLabel);

        VBoxContainer pitColumn = new()
        {
            Name = "ResultsPitColumn",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        pitColumn.AddThemeConstantOverride("separation", 10);
        _pitStopSection = pitColumn;
        columns.AddChild(pitColumn);

        _resultHint = MakeLabel("", _fontBody, 26, Hex("ff7599"), HorizontalAlignment.Center);
        pitColumn.AddChild(_resultHint);

        GridContainer pitGrid = new()
        {
            Name = "PitStopGrid",
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        pitGrid.AddThemeConstantOverride("h_separation", 10);
        pitGrid.AddThemeConstantOverride("v_separation", 10);
        pitColumn.AddChild(pitGrid);

        _pitRepairButton = MakePixelButton("REPAIR TAXI - $100", false, 200.0f, 52.0f);
        _pitRepairButton.Name = "PitRepairButton";
        _pitRepairButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _pitRepairButton.Pressed += BuyPitRepair;
        pitGrid.AddChild(_pitRepairButton);

        for (int i = 0; i < _pitSkillButtons.Length; i++)
        {
            int slot = i;
            Button card = MakePixelButton("SKILL CARD", false, 200.0f, 52.0f);
            card.Name = i == 0 ? "PitArmorButton" : $"PitSkillCard{i}";
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.Pressed += () => BuyPitSkillSlot(slot);
            _pitSkillButtons[i] = card;
            pitGrid.AddChild(card);
        }

        _pitRerollButton = MakePixelButton($"REROLL SKILLS - ${SkillCatalog.RerollCost}", false, 200.0f, 44.0f);
        _pitRerollButton.Name = "PitRerollButton";
        _pitRerollButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _pitRerollButton.Pressed += RerollPitSkills;
        pitColumn.AddChild(_pitRerollButton);

        HBoxContainer actionRow = new()
        {
            Name = "ResultsActionRow",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        actionRow.AddThemeConstantOverride("separation", 12);
        stack.AddChild(actionRow);

        _resultPrimaryButton = MakePixelButton("RUN IT AGAIN", true, 310.0f, 54.0f);
        _resultPrimaryButton.Name = "ResultRestartButton";
        _resultPrimaryButton.Pressed += AdvanceOrRestartRun;
        actionRow.AddChild(_resultPrimaryButton);

        Button main = MakePixelButton("BACK TO MAIN", false, 230.0f, 54.0f);
        main.Name = "ResultMainButton";
        main.Pressed += ExitToMainMenu;
        actionRow.AddChild(main);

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

        Label title = MakeLabel("SETTINGS", _fontOrbitron, 36, Hex("00f0ff"), HorizontalAlignment.Center);
        stack.AddChild(title);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 18);
        stack.AddChild(columns);
        var display = new VBoxContainer();
        display.AddThemeConstantOverride("separation", 14);
        columns.AddChild(display);

        HBoxContainer volumeHeader = new();
        volumeHeader.AddChild(MakeLabel("MASTER AUDIO VOLUME", _fontBody, 27, Hex("efeff5"), HorizontalAlignment.Left));
        _volumeLabel = MakeLabel("80%", _fontBody, 27, Hex("79f5fa"), HorizontalAlignment.Right);
        _volumeLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        volumeHeader.AddChild(_volumeLabel);
        display.AddChild(WrapDarkBox("VolumeBox", MakeSettingStack(volumeHeader, MakeVolumeSlider())));

        var looks = new GridContainer { Name = "VisualPresets", Columns = 4 };
        looks.AddThemeConstantOverride("h_separation", 8);
        for (int i = 0; i < Looks.Length; i++)
        {
            int preset = i;
            var button = MakePixelButton(Looks[i], _look == i, 129f, 48f);
            button.AddThemeFontSizeOverride("font_size", 23);
            button.Name = "Look" + Looks[i];
            button.Pressed += () => SetVisualPreset(preset);
            _lookButtons.Add(button);
            looks.AddChild(button);
        }
        display.AddChild(WrapDarkBox("LookBox", MakeSettingStack(
            MakeLabel("DISPLAY PRESETS", _fontBody, 27, Hex("efeff5"), HorizontalAlignment.Left), looks)));
        HBoxContainer pixelHeader = new();
        pixelHeader.AddChild(MakeLabel("PIXEL SIZE", _fontBody, 27, Hex("efeff5"), HorizontalAlignment.Left));
        _pixelLabel = MakeLabel(PixelationLabel(_pixelationFactor), _fontBody, 27, Hex("ff2d7a"), HorizontalAlignment.Right);
        _pixelLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        pixelHeader.AddChild(_pixelLabel);

        GridContainer pixelGrid = new()
        {
            Name = "PixelationGrid",
            Columns = 5
        };
        pixelGrid.AddThemeConstantOverride("h_separation", 8);
        pixelGrid.AddThemeConstantOverride("v_separation", 8);
        AddPixelButton(pixelGrid, "OFF", 1);
        AddPixelButton(pixelGrid, "LOW", 2);
        AddPixelButton(pixelGrid, "3X", 3);
        AddPixelButton(pixelGrid, "MID", 4);
        AddPixelButton(pixelGrid, "MAX", 8);
        display.AddChild(WrapDarkBox("PixelationBox", MakeSettingStack(pixelHeader, pixelGrid)));

        GridContainer toggles = new()
        {
            Name = "MonitorToggles",
            Columns = 3
        };
        toggles.AddThemeConstantOverride("h_separation", 12);
        toggles.AddThemeConstantOverride("v_separation", 12);
        _crtButton = AddToggleBox(toggles, "CRT ZOOM", () => SetCrtEnabled(!_crtEnabled));
        _scanlineButton = AddToggleBox(toggles, "SCANLINE GRID", () => SetScanlinesEnabled(!_scanlinesEnabled));
        _reducedMotionButton = AddToggleBox(toggles, "MOTION", () => SetReducedMotion(!_reducedMotion));
        display.AddChild(toggles);

        HBoxContainer controlsHeader = new();
        controlsHeader.AddChild(MakeLabel("CONTROLS", _fontBody, 24, Hex("efeff5"), HorizontalAlignment.Left));
        columns.AddChild(WrapDarkBox("ControlsBox", MakeSettingStack(controlsHeader, BuildControlsSection())));

        Button save = MakePixelButton("SAVE AND APPLY", true, 430.0f, 52.0f);
        save.Name = "SaveApplyButton";
        save.Pressed += SaveAndApplySettings;
        display.AddChild(save);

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

        Label title = MakeLabel("CAB CREW", _fontOrbitron, 36, Hex("ff007f"), HorizontalAlignment.Center);
        stack.AddChild(title);

        VBoxContainer crew = new()
        {
            Name = "CreditsList",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        crew.AddThemeConstantOverride("separation", 12);
        AddCredit(crew, "MUSIC & SYNTH", "Original PAIN TAXI soundtrack");
        AddCredit(crew, "SOUND EFFECTS", "Kenney • rubberduck • OpenGameArt contributors");
        AddCredit(crew, "TIRE SKID", "audible-edge (Tom Haigh), CC BY 3.0");
        AddCredit(crew, "CROWN VICTORIA TAXI", "Crown Victoria Taxi 2.0 by MAC2001, CC BY 3.0");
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
        UpdatePixelWorld();
        SetCrtEnabled(_crtEnabled);

        if (_mainMenuScreen.Visible && screen != ShellScreen.Main)
            _menuCab.ReleasePreview();
        _mainMenuScreen.Visible = screen == ShellScreen.Main;
        _multiplayerScreen.Visible = screen == ShellScreen.Multiplayer;
        _gameplayScreen.Visible = screen == ShellScreen.Gameplay || screen == ShellScreen.Paused || (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        _pauseScreen.Visible = screen == ShellScreen.Paused || (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        _settingsScreen.Visible = screen == ShellScreen.Settings;
        _creditsScreen.Visible = screen == ShellScreen.Credits;
        _resultsScreen.Visible = screen == ShellScreen.Results;
        _crownGarageScreen.Visible = screen == ShellScreen.CrownGarage;
        if (_permitsScreen != null)
            _permitsScreen.Visible = screen == ShellScreen.Permits;
        if (_chopShopScreen != null)
            _chopShopScreen.Visible = screen == ShellScreen.ChopShop;
        if (_scanlineOverlay != null)
            _scanlineOverlay.Visible = _scanlinesEnabled && screen == ShellScreen.Gameplay;
        _audioButton.Visible = screen == ShellScreen.Main || screen == ShellScreen.Multiplayer || screen == ShellScreen.Settings || screen == ShellScreen.Credits || screen == ShellScreen.Permits || screen == ShellScreen.ChopShop;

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
                        ? TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission
                            ? AudioManager.MusicContext.Results
                            : AudioManager.MusicContext.RadioDontCloseYet
                        : AudioManager.MusicContext.Menu;
            AudioManager.Instance.SetMusicContext(musicContext);
        }

        bool gameplayActive = screen == ShellScreen.Gameplay;
        if (GetTree() != null)
            GetTree().Paused = !gameplayActive;

        if (screen == ShellScreen.Main)
        {
            RefreshDailyRunLabel();
            RefreshDispatchRankLabel();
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
            _resultPrimaryButton.GrabFocus();
        else if (screen == ShellScreen.CrownGarage)
        {
            RefreshCrownGarage();
            _crownSwatchButtons[_crownPaintIndex].GrabFocus();
        }
        else if (screen == ShellScreen.Permits && _permitsScreen != null)
        {
            RefreshPermitsScreen();
            FocusFirstButton(_permitsScreen);
        }
        else if (screen == ShellScreen.ChopShop && _chopShopScreen != null)
        {
            RefreshChopShopScreen();
            FocusFirstButton(_chopShopScreen);
        }
    }

    private Control BuildChopShopScreen()
    {
        Control screen = FullRectControl("ChopShopScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("ChopShopBackdrop", new Color(0.03f, 0.02f, 0.12f, 0.96f)));

        var vbox = new VBoxContainer
        {
            Name = "ChopShopColumn",
            AnchorLeft = 0.08f,
            AnchorRight = 0.92f,
            AnchorTop = 0.08f,
            AnchorBottom = 0.92f
        };
        vbox.AddThemeConstantOverride("separation", 12);
        screen.AddChild(vbox);

        vbox.AddChild(MakeLabel("GARAGE CHOP-SHOP", _fontOrbitron, 38, Hex("ff6187"), HorizontalAlignment.Center));
        _chopShopResourceLabel = MakeLabel("SCRAP: 0  •  NEON: 0  •  TECH: 0", _fontBody, 24, Hex("f5c451"), HorizontalAlignment.Center);
        _chopShopResourceLabel.Name = "ChopShopResourceLabel";
        vbox.AddChild(_chopShopResourceLabel);

        var scroll = new ScrollContainer { Name = "ChopShopScroll", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        vbox.AddChild(scroll);
        var list = new VBoxContainer { Name = "ChopShopList", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(list);

        foreach (WeaponCatalog.WeaponDef def in WeaponCatalog.Craftables)
        {
            var card = new PanelContainer { Name = $"ChopCard_{def.Id}" };
            card.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("ff6187")));
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 12);
            card.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            info.AddChild(MakeLabel(def.Name, _fontOrbitron, 21, Colors.White, HorizontalAlignment.Left));
            info.AddChild(MakeLabel(def.DropHint, _fontBody, 17, Hex("9ad9ff"), HorizontalAlignment.Left));
            Label status = MakeLabel("", _fontBody, 18, Hex("fcd34d"), HorizontalAlignment.Left);
            _chopShopStatusLabels[def.Id] = status;
            info.AddChild(status);
            row.AddChild(info);

            string id = def.Id;
            Button craftBtn = MakePixelButton("CRAFT", false, 170.0f, 52.0f);
            craftBtn.Name = $"CraftButton_{id}";
            craftBtn.Pressed += () => TryCraftWeapon(id);
            _chopShopButtons[id] = craftBtn;
            row.AddChild(craftBtn);

            Button equipBtn = MakePixelButton("EQUIP", false, 140.0f, 52.0f);
            equipBtn.Name = $"EquipStartButton_{id}";
            equipBtn.Pressed += () => TryEquipStartingWeapon(id);
            _chopShopEquipButtons[id] = equipBtn;
            row.AddChild(equipBtn);

            list.AddChild(card);
        }

        Button back = MakePixelButton("BACK", false, 200.0f, 56.0f);
        back.Name = "ChopShopBackButton";
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        vbox.AddChild(back);
        return screen;
    }

    private void RefreshChopShopScreen()
    {
        var records = RunRecordManager.Load();
        if (_chopShopResourceLabel != null)
            _chopShopResourceLabel.Text = $"SCRAP: {records.Scrap}  •  NEON: {records.NeonCells}  •  TECH: {records.ContrabandTech}";

        foreach (WeaponCatalog.WeaponDef def in WeaponCatalog.Craftables)
        {
            int tier = RunRecordManager.GetWeaponTier(records, def.Id);
            bool canAct = WeaponCatalog.CanCraftOrUpgrade(def.Id, tier, records.Scrap, records.NeonCells, records.ContrabandTech);
            if (_chopShopStatusLabels.TryGetValue(def.Id, out Label status))
            {
                status.Text = tier >= 2
                    ? $"MK.II MAX  •  AMMO {def.AmmoMk2}  •  DMG {def.DamageMk2}"
                    : tier == 1
                        ? $"MK.I OWNED  •  UPGRADE: {def.UpgradeScrap}S / {def.UpgradeNeon}N / {def.UpgradeTech}T"
                        : $"CRAFT MK.I: {def.CraftScrap}S / {def.CraftNeon}N / {def.CraftTech}T";
            }
            if (_chopShopButtons.TryGetValue(def.Id, out Button btn))
            {
                btn.Text = tier >= 2 ? "MAXED" : tier == 1 ? "UPGRADE MK.II" : "CRAFT MK.I";
                btn.Disabled = !canAct;
            }
            if (_chopShopEquipButtons.TryGetValue(def.Id, out Button eq))
            {
                bool equipped = string.Equals(records.EquippedStartingWeaponId, def.Id, StringComparison.Ordinal);
                eq.Text = equipped ? "EQUIPPED" : "EQUIP START";
                eq.Disabled = tier < 1 || equipped;
            }
        }
    }

    public bool TryCraftWeapon(string weaponId)
    {
        bool ok = RunRecordManager.TryCraftOrUpgradeWeapon(weaponId);
        RefreshDispatchRankLabel();
        RefreshChopShopScreen();
        return ok;
    }

    public bool TryEquipStartingWeapon(string weaponId)
    {
        bool ok = RunRecordManager.TryEquipStartingWeapon(weaponId);
        RefreshChopShopScreen();
        return ok;
    }

    private void OnDistrictChanged(int districtIndex)
    {
        if (OnHighway)
            return;
        string name = DistrictRules.GetDistrictName(districtIndex);
        TriggerFloatingCash($"ENTERING {name.ToUpperInvariant()}", Hex("79f5fa"));
    }

    private void OnAlertBannerRequested(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            TriggerFloatingCash(text, Hex("ff4276"));
    }

    private void OnSectorChanged(int sectorIndex)
    {
        string name = DistrictRules.GetSectorName(sectorIndex);
        TriggerFloatingCash($"SECTOR: {name.ToUpperInvariant()}", Hex("fcd34d"));
    }

    private Control BuildPermitsScreen()
    {
        Control screen = FullRectControl("PermitsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("PermitsBackdrop", new Color(0.02f, 0.04f, 0.14f, 0.96f)));

        var vbox = new VBoxContainer
        {
            Name = "PermitsColumn",
            AnchorLeft = 0.1f,
            AnchorRight = 0.9f,
            AnchorTop = 0.08f,
            AnchorBottom = 0.92f
        };
        vbox.AddThemeConstantOverride("separation", 14);
        screen.AddChild(vbox);

        Label title = MakeLabel("DISPATCHER PERMITS", _fontOrbitron, 38, Hex("79f5fa"), HorizontalAlignment.Center);
        vbox.AddChild(title);

        _permitsScrapLabel = MakeLabel("SCRAP: 0   •   RANK: 1", _fontBody, 24, Hex("f5c451"), HorizontalAlignment.Center);
        _permitsScrapLabel.Name = "PermitsScrapLabel";
        vbox.AddChild(_permitsScrapLabel);

        var scroll = new ScrollContainer { Name = "PermitsScroll", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        vbox.AddChild(scroll);

        var list = new VBoxContainer { Name = "PermitsList", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(list);

        foreach (PermitCatalog.PermitDef permit in PermitCatalog.All)
        {
            var card = new PanelContainer { Name = $"PermitCard_{permit.Id}" };
            card.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("35e7f2")));
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 16);
            card.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            info.AddChild(MakeLabel(permit.Name.ToUpperInvariant(), _fontOrbitron, 22, Colors.White, HorizontalAlignment.Left));
            info.AddChild(MakeLabel(permit.Description, _fontBody, 18, Hex("9ad9ff"), HorizontalAlignment.Left));
            Label status = MakeLabel($"RANK {permit.RequiredRank}  •  {permit.ScrapCost} SCRAP", _fontBody, 18, Hex("fcd34d"), HorizontalAlignment.Left);
            _permitStatusLabels[permit.Id] = status;
            info.AddChild(status);
            row.AddChild(info);

            string id = permit.Id;
            Button btn = MakePixelButton("UNLOCK", false, 180.0f, 54.0f);
            btn.Name = $"PermitButton_{id}";
            btn.Pressed += () => TryPurchasePermit(id);
            _permitButtons[id] = btn;
            row.AddChild(btn);

            list.AddChild(card);
        }

        Button back = MakePixelButton("BACK", false, 200.0f, 56.0f);
        back.Name = "PermitsBackButton";
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        vbox.AddChild(back);

        return screen;
    }

    private void RefreshPermitsScreen()
    {
        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        if (_permitsScrapLabel != null)
            _permitsScrapLabel.Text = $"SCRAP: {records.Scrap}   •   RANK: {records.DispatchRank}";

        foreach (PermitCatalog.PermitDef permit in PermitCatalog.All)
        {
            bool owned = RunRecordManager.HasPermit(records, permit.Id);
            bool canBuy = PermitCatalog.CanUnlock(permit.Id, records.DispatchRank, records.Scrap, records.UnlockedPermits);
            if (_permitStatusLabels.TryGetValue(permit.Id, out Label status))
            {
                status.Text = owned
                    ? "PERMIT ACTIVE"
                    : $"REQ RANK {permit.RequiredRank}  •  {permit.ScrapCost} SCRAP";
                status.AddThemeColorOverride("font_color", owned ? Hex("66ff99") : canBuy ? Hex("fcd34d") : Hex("ff77a2"));
            }
            if (_permitButtons.TryGetValue(permit.Id, out Button btn))
            {
                btn.Text = owned ? "OWNED" : $"BUY ({permit.ScrapCost})";
                btn.Disabled = !canBuy;
            }
        }
    }

    public bool TryPurchasePermit(string permitId)
    {
        bool ok = RunRecordManager.TryUnlockPermit(permitId);
        if (ok)
        {
            TaxiMode.Instance?.RefreshPermitCache();
            RefreshDispatchRankLabel();
        }
        RefreshPermitsScreen();
        return ok;
    }

    private void ResetRunHud()
    {
        _cachedScore = _cachedMult = _cachedHealth = _cachedBoostPct = _cachedDist = _cachedMph = int.MinValue;
        _cachedCountdownSec = _cachedTimerSec = _cachedRank = _cachedRankTotal = int.MinValue;
        _cachedObjectiveDistance = int.MinValue;
        _cachedObjectiveSearching = false;
        _cachedErState = (EndlessRoadMode.RunState)(-1);
        _roadStatus = null;
        _cachedShift = _cachedQuota = _cachedEarnings = _cachedRivals = -1;
        _slipstream.SetActive(false);
        _panicBar.Visible = OnHighway;
        if (OnHighway)
            ((StyleBoxFlat)_panicBar.GetThemeStylebox("fill")).BgColor = Hex("00f0ff");
        _timerLabel.GetParent<Control>().Visible = !OnHighway;
        _weaponLabel.GetParent<Control>().Visible = !OnHighway;
        _rankLabel.GetParent<Control>().Visible = !OnHighway;
        int masteryOpt = _kart != null ? Mathf.Clamp(_kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1) : Mathf.Clamp(_selectedVehicleOption, 0, CabPerkRules.VehicleCount - 1);
        _cachedCabMasteryLevel = CabPerkRules.ComputeMasteryLevel(RunRecordManager.Load().CabMasteryXp[masteryOpt]);
        if (_skillStripLabel != null)
            _skillStripLabel.Visible = false;
        _timerLabel.AddThemeColorOverride("font_color", Colors.White);
        _checkpointLabel.AddThemeColorOverride("font_color", Colors.White);
        _cachedObjectiveColor = new Color(-1, -1, -1);
        _activePromptKind = KartPrompt.None;
        _wasBoarding = _wasRepairInProgress = false;
        _goLabelAlpha = 0;
        _lastFareReceiptSeen = _kart?.LastFarePayoutMs ?? 0;
        _lastPassengerSpeechMs = 0;
        _lastPassengerSpeechText = string.Empty;
        _speechTween?.Kill();
        _speechTween = null;
        _rewardTime = 1.6f;
        _floatingCashLabel.Visible = _passengerSpeechPanel.Visible = _stopLabel.Visible = _countdownLabel.Visible = false;
    }

    private void UpdateGameplayStats(float speedMetersPerSecond)
    {
        int mph = Mathf.RoundToInt(speedMetersPerSecond * 2.23694f);
        if (mph != _cachedMph)
        {
            _cachedMph = mph;
            _speedometer.CurrentSpeed = mph;
            _speedometer.QueueRedraw();
        }

        if (OnHighway)
        {
            var erMode = EndlessRoadMode.Instance;
            _slipstream.SetActive(erMode.IsBoosting && !_reducedMotion);
            int scoreER = erMode.Score;
            int multER = erMode.Multiplier;
            int healthER = Mathf.RoundToInt(erMode.Health);
            int boostPctER = erMode.BoostPercent;
            int distER = Mathf.RoundToInt(erMode.DistanceMeters);
            var erState = erMode.State;

            if (_scoreLabel != null && (scoreER != _cachedScore || multER != _cachedMult))
            {
                _cachedScore = scoreER;
                _cachedMult = multER;
                _scoreLabel.Text = multER > 1 ? $"{scoreER:N0}  ×{multER}" : $"{scoreER:N0} PTS";
            }
            if (healthER != _cachedHealth)
            {
                _cachedHealth = healthER;
                _healthLabel.Text = $"HP {healthER}%";
            }
            if (boostPctER != _cachedBoostPct)
            {
                _cachedBoostPct = boostPctER;
                _panicBar.Value = boostPctER;
            }
            if (erState != _cachedErState)
                _countdownLabel.Visible = erState == EndlessRoadMode.RunState.Countdown;
            if (erState == EndlessRoadMode.RunState.Countdown)
            {
                int cd = Mathf.Max(1, Mathf.CeilToInt(erMode.CountdownRemaining));
                if (cd != _cachedCountdownSec)
                {
                    _cachedCountdownSec = cd;
                    _countdownLabel.Text = cd.ToString();
                    _checkpointLabel.Text = erMode.RunSeed == DailyRunSeed() ? "DAILY ROAD" : "ENDLESS ROAD";
                }
            }
            else if (distER != _cachedDist || erState != _cachedErState)
            {
                _cachedDist = distER;
                _checkpointLabel.Text = $"{distER:N0} m";
            }

            int rivals = EndlessRoadRivalDirector.Instance?.RivalCount ?? 0;
            if (rivals != _cachedRivals)
            {
                _cachedRivals = rivals;
                _rankLabel.GetParent<Control>().Visible = rivals > 0;
                _rankLabel.Text = rivals == 1 ? "1 RIVAL" : $"{rivals} RIVALS";
            }
            if (erMode.BoostReady != _cachedBoostReady || erState != _cachedErState)
            {
                _cachedBoostReady = erMode.BoostReady;
                _shiftTag.Text = !_cachedBoostReady ? "DRAFT OR NEAR MISS TO REFILL"
                    : $"[{InputBindings.DescribeAction("boost")}] BOOST    [{InputBindings.DescribeAction("drift")}] DRIFT";
            }
            string status = erState switch
            {
                EndlessRoadMode.RunState.Countdown => "HOLD YOUR LANE",
                EndlessRoadMode.RunState.GameOver => "WRECKED",
                EndlessRoadMode.RunState.ImpactRecovery => "IMPACT",
                _ when healthER <= 30 => "HP CRITICAL",
                _ when erMode.IsBoosting => "BOOSTING",
                _ when EndlessRoadScoreSystem.Instance?.IsDrafting == true => "DRAFTING",
                _ when _kart?.CurrentDriftPhase == Kart.DriftPhase.Holding => "DRIFTING",
                _ when boostPctER >= 100 => "BOOST READY",
                _ => "DRAFT FOR BOOST"
            };
            if (status != _roadStatus)
            {
                _roadStatus = status;
                _statusLabel.Text = status;
                _statusLabel.AddThemeColorOverride("font_color", healthER <= 30 ? Hex("f5c451") : Hex("00f0ff"));
            }
            _cachedErState = erState;
            if (_districtHudLabel != null)
            {
                string sectorText = DistrictRules.GetSectorName(erMode.CurrentSector).ToUpperInvariant();
                if (sectorText != _districtHudText)
                {
                    _districtHudText = sectorText;
                    _districtHudLabel.Text = sectorText;
                    _districtHudLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
                }
            }

            return;
        }

        int peerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        int cash = GameManager.Instance != null ? GameManager.Instance.GetPlayerMoney(peerId) : 0;
        int health = GameManager.Instance != null ? GameManager.Instance.GetPlayerHealth(peerId) : 100;
        TaxiMode mode = TaxiMode.Instance;

        if (mode != null)
        {
            int earned = mode.GetScore(peerId);
            if (mode.ShiftNumber != _cachedShift || mode.CurrentCashQuota != _cachedQuota || earned != _cachedEarnings)
            {
                _cachedShift = mode.ShiftNumber;
                _cachedQuota = mode.CurrentCashQuota;
                _cachedEarnings = earned;
                _shiftTag.Text = mode.EndlessRunActive
                    ? $"SHIFT {_cachedShift}  //  QUOTA  ${earned} / ${_cachedQuota}"
                    : $"TARGET  ${_cachedQuota}";
            }
            if (_districtHudLabel != null)
            {
                string districtName = DistrictRules.GetDistrictName(mode.CurrentPlayerDistrict).ToUpperInvariant();
                int heatPct = Mathf.RoundToInt(mode.CityHeat);
                string districtText = heatPct > 0 ? $"{districtName}  •  HEAT {heatPct}%" : districtName;
                if (districtText != _districtHudText)
                {
                    _districtHudText = districtText;
                    _districtHudLabel.Text = districtText;
                    _districtHudLabel.AddThemeColorOverride("font_color", heatPct >= 75 ? Hex("ff4276") : Hex("79f5fa"));
                }
            }
        }
        if (_scoreLabel != null && cash != _cachedScore)
        {
            _cachedScore = cash;
            _scoreLabel.Text = $"${cash:N0}";
        }
        if (_healthLabel != null && health != _cachedHealth)
        {
            _cachedHealth = health;
            _healthLabel.Text = $"HP {health}%";
        }
        if (_timerLabel != null && mode != null)
        {
            if (mode.Phase == TaxiMode.MatchPhase.Countdown)
            {
                int cd = Mathf.Max(1, Mathf.CeilToInt((float)mode.CountdownRemaining));
                if (cd != _cachedCountdownSec)
                {
                    _cachedCountdownSec = cd;
                    _timerLabel.Text = $"START {cd}";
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
                    _timerLabel.Text = $"{minutes:00}:{seconds:00}";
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
                _rankLabel.Text = $"RANK {rank}/{total}";
            }
        }

        if (_weaponLabel != null)
        {
            var currentWeapon = GameManager.Instance?.GetPlayerWeapon(peerId);
            bool hasGear = true;
            if (currentWeapon != null && !currentWeapon.IsDepleted)
            {
                _weaponLabel.Text = $"{currentWeapon.DisplayName} [{currentWeapon.Ammo}]";
                Color wColor = currentWeapon.Class == GameManager.WeaponClass.Rocket
                    ? Hex("ff007f")
                    : currentWeapon.Class == GameManager.WeaponClass.Special
                        ? Hex("35e7f2")
                        : Hex("00f0ff");
                _weaponLabel.AddThemeColorOverride("font_color", wColor);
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
                    hasGear = false;
                }
            }
            _weaponLabel.GetParent<Control>().Visible = hasGear;
        }

        if (_skillStripLabel != null)
        {
            int vOpt = _kart != null ? Mathf.Clamp(_kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1) : 0;
            int mLv = _cachedCabMasteryLevel;
            if (OnHighway)
            {
                _skillStripLabel.Visible = mLv >= 2;
                if (mLv >= 2)
                {
                    string star = mLv >= 3 ? "★ " : "";
                    _skillStripLabel.Text = $"{star}MASTERY LV {mLv}  •  {CabPerkRules.GetPerk(vOpt).PerkName}";
                }
            }
            else
            {
                string[] skills = GameManager.Instance?.GetActiveSkills(peerId) ?? Array.Empty<string>();
                int trunkCount = GameManager.Instance?.GetTrunkFareCount(peerId) ?? 0;
                float surgeMult = GameManager.Instance?.GetSurgeMultiplier(peerId) ?? 1.0f;
                if (skills.Length == 0 && trunkCount == 0 && mLv < 2)
                {
                    _skillStripLabel.Visible = false;
                }
                else
                {
                    var parts = new List<string>(skills.Length + 2);
                    foreach (string sId in skills)
                    {
                        string tag = SkillCatalog.Find(sId)?.ShortTag ?? sId.ToUpperInvariant();
                        if (sId == "surge_meter" && surgeMult > 1.0f)
                            tag = $"{tag} {surgeMult:0.##}x";
                        else if (sId == "double_fare_rig" && trunkCount > 0)
                            tag = $"{tag}:TRUNK";
                        parts.Add(tag);
                    }
                    if (mLv >= 2)
                        parts.Add(mLv >= 3 ? $"★ LV{mLv}" : $"LV{mLv}");
                    _skillStripLabel.Text = string.Join("  •  ", parts);
                    _skillStripLabel.Visible = true;
                }
            }
        }

        if (_kart != null && GodotObject.IsInstanceValid(_kart))
        {
            _activePromptKind = KartPrompt.None;
            bool boarding = _kart.BoardingProgress > 0;
            if (_wasBoarding && !boarding && _kart.ActivePassenger.HasValue)
                _goLabelAlpha = 1.0f;
            _wasBoarding = boarding;

            UpdateObjectiveIndicator(mode);
            ApplyFarePresentation(mode, peerId);
            UpdateRepairKartPrompt();
            if (_goLabelAlpha > 0 && _activePromptKind == KartPrompt.None)
            {
                RequestKartPrompt(KartPrompt.Go, new Color(0.2f, 1f, 0.55f, _goLabelAlpha), ">> GO <<");
                _goLabelAlpha -= (float)GetProcessDeltaTime() * 1.2f;
            }
            else
                _goLabelAlpha = 0;

            if (_kart.LastFarePayoutMs > _lastFareReceiptSeen)
            {
                _lastFareReceiptSeen = _kart.LastFarePayoutMs;
                var payout = _kart.LastFarePayout;
                ShowReward($"+${payout.FinalPayout} FARE PAID!", Hex("00ff88"));
                string receipt = $"BASE ${payout.BaseFare}";
                if (payout.CleanDrivingBonus > 0) receipt += $"   CLEAN +${payout.CleanDrivingBonus}";
                if (payout.StyleTip > 0) receipt += $"   STYLE +${payout.StyleTip}";
                if (payout.PanicDeduction > 0) receipt += $"   PANIC -${payout.PanicDeduction}";
                ShowSpeech(receipt, Hex("f5c451"), true);
            }
            RenderActiveKartPrompt();
        }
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

        int distanceInt = Mathf.RoundToInt(target.Distance);
        if (_cachedObjectiveSearching || target.Kind != _cachedObjectiveKind || distanceInt != _cachedObjectiveDistance)
        {
            _cachedObjectiveSearching = false;
            _cachedObjectiveKind = target.Kind;
            _cachedObjectiveDistance = distanceInt;
            string prefix = target.Kind switch
            {
                TaxiMode.ObjectiveKind.Dropoff => "DROPOFF",
                TaxiMode.ObjectiveKind.Repair => "REPAIR",
                _ => "PICKUP"
            };
            _checkpointLabel.Text = $"{prefix}: {distanceInt}m";
        }

        if (target.Kind == TaxiMode.ObjectiveKind.Pickup && target.Distance <= 5f &&
            _kart.BoardingProgress <= 0 && _kart.LinearVelocity.LengthSquared() >= 0.64f)
            RequestKartPrompt(KartPrompt.Stop, Hex("ff4567"), ">> STOP <<");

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
            _objectiveDirectionLabel.Rotation = -forward.SignedAngleTo(toTarget, Vector3.Up);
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
                RequestKartPrompt(KartPrompt.Wait, Hex("f5c451"), ">> WAIT <<");
                _cachedObjectiveDistance = int.MinValue;
                _objectiveDirectionLabel.Visible = false;
                _checkpointLabel.Text = "HOLD POSITION";
                if (_panicBar != null) _panicBar.Visible = false;
                break;
            case FareHudState.Settling:
                _statusLabel.Text = $"STATUS: SETTLING {Mathf.RoundToInt(settle * 100.0f)}%";
                _statusLabel.AddThemeColorOverride("font_color", Hex("f5c451"));
                _cachedObjectiveDistance = int.MinValue;
                _objectiveDirectionLabel.Visible = false;
                _checkpointLabel.Text = "DROPOFF: HOLD";
                if (_panicBar != null) _panicBar.Visible = true;
                break;
            case FareHudState.Hired:
                int panic = Mathf.RoundToInt(_kart.PanicMeter);
                _statusLabel.Text = panic >= 75 ? "PANIC: CRITICAL" : panic >= 50 ? "PANIC: HIGH"
                    : _kart.ActivePassenger.Value.Archetype switch
                    {
                        GameManager.CustomerArchetype.VIP => "VIP  //  KEEP IT SMOOTH",
                        GameManager.CustomerArchetype.ThrillSeeker => "THRILL SEEKER  //  2X TIPS",
                        _ => "PASSENGER PANIC"
                    };
                _statusLabel.AddThemeColorOverride("font_color", panic >= 75 ? Hex("ff0055") : panic >= 50 ? Hex("f5c451") : Hex("00f0ff"));
                if (_panicBar != null) _panicBar.Visible = true;
                break;
            default:
                _statusLabel.Text = !_cachedObjectiveSearching && _cachedObjectiveKind == TaxiMode.ObjectiveKind.Repair
                    ? "REPAIR TO GET FARES" : "STOP IN PICKUP ZONE";
                _statusLabel.AddThemeColorOverride("font_color", Hex("00ff00"));
                if (_panicBar != null) _panicBar.Visible = false;
                break;
        }

        if (_kart.ActivePassenger.HasValue)
        {
            int panic = Mathf.RoundToInt(_kart.PanicMeter);
            _panicBar.Value = panic;
            var fill = (StyleBoxFlat)_panicBar.GetThemeStylebox("fill");
            fill.BgColor = panic >= 75 ? Hex("ff0055") : panic >= 50 ? Hex("f5c451") : Hex("00ff88");
            if (panic >= 82)
                TriggerPassengerSpeech("WATCH THE CURB!", Hex("ff0055"));
            else if (_kart.DriftAmount >= 0.65f && _kart.LinearVelocity.Length() > 10.0f)
                TriggerPassengerSpeech("NICE DRIFT!", Hex("35e7f2"));
            else if (_kart.LinearVelocity.Length() >= 28.0f)
                TriggerPassengerSpeech("STEP ON IT!", Hex("fcd34d"));
        }
    }

    public void TriggerFloatingCash(string text, Color color)
    {
        ShowReward(text, color);
        AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, -2.0f, 1.05f);
    }

    // Fare completion already plays the cash cue on the kart.
    private void ShowReward(string text, Color color)
    {
        if (_floatingCashLabel == null) return;
        _floatingCashLabel.Text = text;
        _floatingCashLabel.Modulate = color;
        _floatingCashLabel.Visible = true;
        _rewardTime = 0;
        AnimateReward(0);
    }

    // The label has one animation clock. A second reward restarts it, so an
    // older tween can no longer hide a newer reward in a chain of takedowns.
    private void AnimateReward(float delta)
    {
        _rewardTime += delta;
        if (_rewardTime >= 1.6f)
        {
            _floatingCashLabel.Visible = false;
            return;
        }
        float t = Mathf.Min(_rewardTime / .18f, 1f) - 1f;
        _floatingCashLabel.Scale = AccessibilitySettings.ReducedMotion ? Vector2.One : Vector2.One * (1f + .5f * t * t * (2.70158f * t + 1.70158f));
        float rise = AccessibilitySettings.ReducedMotion ? 0f : 1f - _rewardTime / 1.6f;
        _floatingCashLabel.Position = GetViewport().GetVisibleRect().Size * .5f +
            new Vector2(-340f, -215f + 65f * rise * rise);
        if (_rewardTime > 1.1f)
        {
            Color tint = _floatingCashLabel.Modulate;
            tint.A = (1.6f - _rewardTime) * 2f;
            _floatingCashLabel.Modulate = tint;
        }
    }

    public void TriggerPassengerSpeech(string text, Color color) => ShowSpeech(text, color, false);

    private void ShowSpeech(string text, Color color, bool receipt)
    {
        if (_passengerSpeechPanel == null || _passengerSpeechLabel == null) return;
        ulong now = Time.GetTicksMsec();
        if (!receipt && _lastPassengerSpeechMs != 0 && now - _lastPassengerSpeechMs < (text == _lastPassengerSpeechText ? 8000UL : 2500UL))
            return;
        _speechTween?.Kill();
        _passengerSpeechPanel.Modulate = Colors.White;
        _lastPassengerSpeechMs = now;
        _lastPassengerSpeechText = text;

        _passengerSpeechLabel.Text = text;
        _passengerSpeechLabel.Modulate = color;
        _passengerSpeechPanel.Visible = true;
        _passengerSpeechPanel.PivotOffset = new Vector2(225, 22);
        _passengerSpeechPanel.Scale = Vector2.One;
        if (!receipt)
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.UiConfirm, -9.0f, 1.35f);

        var tween = _speechTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Stop);
        if (!AccessibilitySettings.ReducedMotion)
        {
            _passengerSpeechPanel.Scale = Vector2.One * 0.85f;
            tween.TweenProperty(_passengerSpeechPanel, "scale", Vector2.One, 0.16f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        tween.TweenInterval(receipt ? 2.2f : 1.6f);
        tween.TweenProperty(_passengerSpeechPanel, "modulate:a", 0.0f, 0.35f);
        tween.TweenCallback(Callable.From(() => {
            _speechTween = null;
            _passengerSpeechPanel.Visible = false;
            _passengerSpeechPanel.Modulate = Colors.White;
        }));
    }

    private void UpdateRepairKartPrompt()
    {
        if (_currentScreen != ShellScreen.Gameplay || IsNetworked()) return;
        if (_kart == null || !GodotObject.IsInstanceValid(_kart)) return;

        RepairShop shop = TrackBuilder.Instance?.GetNearestRepairShop(_kart.GlobalPosition);
        if (shop == null || !GodotObject.IsInstanceValid(shop))
        {
            _wasRepairInProgress = false;
            return;
        }

        if (!shop.TryGetPromptForLocalKart(out string service, out bool inProgress, out _))
        {
            _wasRepairInProgress = false;
            return;
        }

        if (_wasRepairInProgress && !inProgress && GameManager.Instance?.GetPlayerHealth(1) == 100)
            _goLabelAlpha = 1f;
        _wasRepairInProgress = inProgress;

        if (inProgress)
        {
            _cachedObjectiveDistance = int.MinValue;
            _objectiveDirectionLabel.Visible = false;
            _checkpointLabel.Text = "REPAIR BAY";
            _statusLabel.Text = service;
            _statusLabel.AddThemeColorOverride("font_color", Hex("f5c451"));
            RequestKartPrompt(KartPrompt.Wait, Hex("f5c451"), ">> WAIT <<");
        }
        else if (!_kart.ActivePassenger.HasValue && GameManager.Instance?.GetPlayerHealth(1) < 100)
        {
            _statusLabel.Text = service;
            _statusLabel.AddThemeColorOverride("font_color", Hex("f5c451"));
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
        var road = OnHighway ? EndlessRoadMode.Instance : null;
        int mph = Mathf.RoundToInt(GetKartSpeedMetersPerSecond() * 2.23694f);
        int rivals = road != null ? EndlessRoadRivalDirector.Instance?.RivalCount ?? 0
            : IsNetworked() ? Multiplayer.GetPeers().Length
            : Mathf.Max(0, (GameManager.Instance?.GetRegisteredPlayerCount() ?? 1) - 1);
        _pauseDistanceLabel.Text = $"{Mathf.RoundToInt(road?.DistanceMeters ?? (float)_cityDistance):N0}m";
        _pauseSpeedLabel.Text = $"{mph:000} MPH";
        _pauseRivalsLabel.Text = $"{rivals:00}";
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

        return OnHighway ? EndlessRoadMode.Instance.CurrentSpeedMps : _kart.LinearVelocity.Length();
    }

    private void ResetKart()
    {
        if (_kart == null || !_hasKartInitialTransform || GodotObject.IsInstanceValid(_kart) == false)
            return;

        _kart.GlobalTransform = _kartInitialTransform;
        _kart.LinearVelocity = Vector3.Zero;
        _kart.AngularVelocity = Vector3.Zero;
        _cityDistance = 0.0;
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

        _audioButton.Text = _audioEnabled ? "AUDIO ON" : "AUDIO OFF";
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
        if (EndlessRoadMode.Instance != null)
        {
            EndlessRoadMode.Instance.StateChanged += OnEndlessStateChanged;
        }
        _modeEventsWired = true;
    }

    private void OnEndlessStateChanged(EndlessRoadMode.RunState prev, EndlessRoadMode.RunState next)
    {
        if (next == EndlessRoadMode.RunState.GameOver && OnHighway)
            ShowEndlessResults();
    }

    private void ShowEndlessResults()
    {
        var road = EndlessRoadMode.Instance;
        int metres = Mathf.RoundToInt(road.DistanceMeters);
        int best = RunRecordManager.RecordEndlessRun(road.RunSeed, metres);
        string grade = metres switch
        {
            >= 5000 => "S",
            >= 3000 => "A",
            >= 1500 => "B",
            >= 600 => "C",
            _ => "D"
        };

        _resultTitleLabel.Text = "WRECKED";
        _resultTitleLabel.AddThemeColorOverride("font_color", Hex("ff007f"));
        _resultGradeLabel.Text = $"{metres:N0} m";
        _resultGradeLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
        _resultSummaryLabel.Text = $"GRADE {grade}    •    {road.Score:N0} POINTS";
        _resultStandingsLabel.Text = best == 0 ? "FIRST RUN"
            : metres > best ? $"NEW BEST    +{metres - best:N0} m"
            : metres == best ? "MATCHED YOUR BEST"
            : $"{best - metres:N0} m SHORT OF YOUR BEST";
        _resultHint.Visible = false;
        string route = road.RunSeed == DailyRunSeed() ? $"DAILY ROAD   {road.RunSeed}" : $"ROAD {road.RunSeed}";
        string baseRecord = best > 0 ? $"{route}    /    PREVIOUS BEST {best:N0} m" : route;
        var summary = road.LastProgressionSummary;
        string progressionText = $"    •    +{summary.EarnedXp} XP  •  +{summary.EarnedScrap} SCRAP"
            + (summary.RankedUp ? $"  •  ★ RANK UP → RANK {summary.NewRank}!" : "");
        _resultRecordLabel.Text = baseRecord + progressionText;
        _resultPrimaryButton.Text = "RETRY THIS ROAD";

        _pitStopSection.Visible = false;
        if (_pitRepairButton != null) _pitRepairButton.Visible = false;
        foreach (Button card in _pitSkillButtons)
        {
            if (card != null) card.Visible = false;
        }
        if (_pitRerollButton != null) _pitRerollButton.Visible = false;

        ShowScreen(ShellScreen.Results);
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
        if (OnHighway) return;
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
            _timerLabel.Text = $"{minutes:00}:{seconds:00}";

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
        _resultHint.Visible = true;
        _resultHint.Text = shiftCleared ? "PIT STOP  //  UPGRADES LAST THIS RUN"
            : $"SHIFT {mode?.ShiftNumber ?? 1}  //  ${Math.Max(0, quota - score)} SHORT";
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
            var summary = mode?.LastProgressionSummary ?? default;
            string progressionText = $"  •  +{summary.EarnedXp} XP  •  +{summary.EarnedScrap} SCRAP"
                + (summary.RankedUp ? $"  •  ★ RANK UP → RANK {summary.NewRank}!" : "");
            _resultRecordLabel.Text = $"PERSONAL BESTS: SHIFT {records.BestShiftNumber}  •  CASH ${records.HighestTotalCash:N0}  •  FARE ${records.HighestSingleFare:N0}{progressionText}";
        }

        RefreshPitStoreButtons();

        if (shiftCleared)
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, 0.0f, 1.1f);
        else
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionHeavy, -4.0f, 0.85f);

        ShowScreen(ShellScreen.Results);
    }

    private void RefreshPitStoreButtons()
    {
        RefreshPitRepairButton();
        if (_pitSkillButtons == null || _pitSkillButtons.Length < 3) return;

        bool availableAtPit = !IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission;
        _pitStopSection.Visible = availableAtPit || _resultHint.Visible;
        foreach (Button card in _pitSkillButtons)
        {
            if (card != null)
                card.Visible = availableAtPit;
        }
        if (_pitRerollButton != null)
            _pitRerollButton.Visible = availableAtPit;
        if (!availableAtPit) return;

        int bank = GameManager.Instance?.GetPlayerMoney(1) ?? 0;
        var taxi = TaxiMode.Instance;
        _resultStandingsLabel.Text = $"SHIFT: ${taxi.GetScore(1)}  •  BANK: ${bank}  •  NEXT: ${taxi.CurrentCashQuota + taxi.EndlessQuotaStep}";

        var records = RunRecordManager.Load();
        int runSeed = TrackBuilder.Instance?.Seed ?? 1337;
        int rerolls = GameManager.Instance?.GetPitRerollCount(1) ?? 0;
        string[] owned = GameManager.Instance?.GetActiveSkills(1) ?? Array.Empty<string>();
        string[] rolled = SkillCatalog.RollDraft(runSeed, taxi.ShiftNumber, rerolls, records.DispatchRank, owned);

        // Assign temporary names first so renaming PitArmorButton never collides across cards.
        for (int i = 0; i < _pitSkillButtons.Length; i++)
        {
            _pitDraftIds[i] = i < rolled.Length ? rolled[i] : string.Empty;
            if (_pitSkillButtons[i] != null)
                _pitSkillButtons[i].Name = $"_TempPitCard_{i}";
        }

        int passiveCount = GameManager.Instance?.GetPassiveSkillCount(1) ?? 0;
        int nitrous = GameManager.Instance?.GetNitrousCharges(1) ?? 0;

        for (int i = 0; i < _pitSkillButtons.Length; i++)
        {
            Button btn = _pitSkillButtons[i];
            if (btn == null) continue;
            string skillId = _pitDraftIds[i];
            btn.Name = skillId == "armor_plating" ? "PitArmorButton" : $"PitSkillCard{i}";

            var def = SkillCatalog.Find(skillId);
            if (def == null)
            {
                btn.Disabled = true;
                btn.Text = "SLOT SOLD OUT";
                btn.TooltipText = "";
                continue;
            }

            var s = def.Value;
            bool isOwned = s.Id != "nitrous_pack" && (GameManager.Instance?.HasSkill(1, s.Id) ?? false);
            bool atCap = s.Id != "nitrous_pack" && !isOwned && passiveCount >= SkillCatalog.MaxPassiveSkillsPerRun;
            bool nitrousFull = s.Id == "nitrous_pack" && nitrous >= 3;

            btn.Disabled = isOwned || atCap || nitrousFull || bank < s.Cost;
            btn.TooltipText = s.Description;
            if (isOwned)
                btn.Text = $"{s.Name}: INSTALLED";
            else if (atCap)
                btn.Text = $"MAX {SkillCatalog.MaxPassiveSkillsPerRun} SKILLS";
            else if (nitrousFull)
                btn.Text = "NITROUS TANK: FULL (3)";
            else
                btn.Text = $"{s.Name} - ${s.Cost}\n{s.Description}";
        }

        if (_pitRerollButton != null)
        {
            _pitRerollButton.Disabled = bank < SkillCatalog.RerollCost;
            _pitRerollButton.Text = $"REROLL SKILLS - ${SkillCatalog.RerollCost}";
        }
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
        int repairCost = CabPerkRules.ComputePitRepairCost(_kart?.VehicleOption ?? 0);
        _pitRepairButton.Disabled = health >= 100 || bank < repairCost;
        _pitRepairButton.Text = health >= 100
            ? "TAXI AT FULL HP"
            : bank < repairCost
                ? $"REPAIR NEEDS ${repairCost}"
                : $"REPAIR TAXI - ${repairCost}";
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
            _look = Mathf.Clamp(config.GetValue("video", "look", 0).AsInt32(), 0, Looks.Length - 1);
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
            Label label = MakeLabel(InputBindings.Get(captured).Label, _fontBody, 25, Hex("efeff5"), HorizontalAlignment.Left);
            label.CustomMinimumSize = new Vector2(205.0f, 30.0f);
            grid.AddChild(label);

            Button button = MakePixelButton(InputBindings.Describe(captured), false, 204.0f, 40.0f);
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
        config.SetValue("video", "look", _look);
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
        Button button = MakePixelButton(text, factor == _pixelationFactor, 78.0f, 36.0f);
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
            CustomMinimumSize = new Vector2(157, 84)
        };
        box.AddThemeConstantOverride("separation", 8);
        box.AddChild(MakeLabel(label, _fontBody, 22, Hex("efeff5"), HorizontalAlignment.Center));

        Button button = MakePixelButton("ON", true, 152.0f, 36.0f);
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
        stack.AddChild(MakeLabel(label, _fontPixel, 10, Hex("8c89a0"), HorizontalAlignment.Center));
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
            FocusMode = Control.FocusModeEnum.None,
            FollowFocus = true,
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
        button.AddThemeFontOverride("font", _fontBody);
        button.AddThemeFontSizeOverride("font_size", 27);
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

        Color ink = Hex("091129");
        button.AddThemeStyleboxOverride("normal", MakeButtonStyle(green ? Hex("18425c") : Hex("172744"), green ? Hex("63edf8") : Hex("354e72"), ink));
        button.AddThemeStyleboxOverride("hover", MakeButtonStyle(Hex("79f5fa"), Hex("c5faff"), ink));
        button.AddThemeStyleboxOverride("pressed", MakeButtonStyle(Hex("ff6187"), Hex("ff98a9"), ink));
        button.AddThemeStyleboxOverride("focus", MakeButtonStyle(Hex("ffcb42"), Hex("ffdc65"), ink));
        button.AddThemeColorOverride("font_color", green ? Hex("92faff") : Hex("fff8ed"));
        button.AddThemeColorOverride("font_hover_color", ink);
        button.AddThemeColorOverride("font_pressed_color", ink);
        button.AddThemeColorOverride("font_focus_color", ink);
        button.AddThemeConstantOverride("outline_size", 0);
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

        if (_crtEnabled && _currentScreen == ShellScreen.Gameplay)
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

    private static StyleBoxFlat MakePillStyle(Color accentColor) => new()
    {
        BgColor = new Color(0.017f, 0.040f, 0.117f, 0.91f),
        Skew = new Vector2(-0.10f, 0),
        BorderColor = accentColor,
        BorderWidthLeft = 5,
        ContentMarginLeft = 16, ContentMarginRight = 14,
        ContentMarginTop = 4, ContentMarginBottom = 4
    };

    private StyleBoxFlat MakePanelStyle()
    {
        StyleBoxFlat style = new()
        {
            BgColor = Hex("0b1530"),
            BorderColor = Hex("293d66"),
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
            3 => "3x (ARCADE)",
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

internal partial class RetroSpeedometer : Control
{
    private const float StartAngleDeg = 135.0f;
    private const float SweepAngleDeg = 270.0f;
    private const int ArcSegments = 48;
    private readonly Vector2[] _band = new Vector2[ArcSegments * 2];
    private readonly Color[] _zones = new Color[ArcSegments];
    private readonly Vector2[] _ticks = new Vector2[42];
    private readonly Color[] _tickColors = new Color[21];
    private const int MajorStep = 20;
    private const int MinorStep = 5;

    private static readonly Color HousingBgColor = new(0.025f, 0.02f, 0.08f, 0.90f);
    private static readonly Color InnerFaceColor = new(0.043f, 0.028f, 0.11f, 0.94f);
    private static readonly Color BezelOuterColor = Color.FromHtml("#00f0ff");
    private static readonly Color BezelInnerColor = new(0.431f, 0.365f, 0.537f, 0.72f);
    private static readonly Color TrackColor = new(0.11f, 0.09f, 0.22f, 0.92f);
    private static readonly Color CyanZoneColor = Color.FromHtml("#35e7f2");
    private static readonly Color AmberZoneColor = Color.FromHtml("#f5c451");
    private static readonly Color MagentaZoneColor = Color.FromHtml("#ff2d7a");
    private static readonly Color MajorTickColor = Color.FromHtml("#f2efff");
    private static readonly Color MinorTickColor = new(0.62f, 0.60f, 0.76f, 0.78f);
    private static readonly Color DialLabelColor = Color.FromHtml("#fcd34d");
    private static readonly Color ReadoutBgColor = new(0.015f, 0.012f, 0.045f, 0.88f);
    private static readonly Color ReadoutBorderColor = new(0.0f, 0.94f, 1.0f, 0.72f);
    private static readonly Color ReadoutTextColor = Color.FromHtml("#f2efff");
    private static readonly Color UnitColor = Color.FromHtml("#f5c451");
    private static readonly Color NeedleColor = Color.FromHtml("#ff2d7a");
    private static readonly Color NeedleCoreColor = Color.FromHtml("#fff0a8");
    private static readonly Color HubShadowColor = new(0.0f, 0.0f, 0.0f, 0.65f);

    private static readonly string[] MajorTickLabels = { "0", "20", "40", "60", "80", "100" };

    private readonly FontFile _fontOrbitron;
    private readonly FontFile _fontPixel;
    private readonly Vector2[] _needlePoints = new Vector2[4];
    private readonly Color[] _needleColors = new Color[4];
    private readonly Vector2[] _needleCorePoints = new Vector2[3];
    private readonly Color[] _needleCoreColors = new Color[3];
    private readonly Vector2[] _tickDirs = new Vector2[21];
    private int _lastRoundedSpeed = int.MinValue;
    private string _speedText = "0";

    public float CurrentSpeed { get; set; } = 0.0f;
    public float MaxSpeed { get; set; } = 100.0f;

    public RetroSpeedometer(FontFile fontOrbitron, FontFile fontPixel)
    {
        _fontOrbitron = fontOrbitron;
        _fontPixel = fontPixel;
        MouseFilter = MouseFilterEnum.Ignore;
        for (int i = 0; i < _needleColors.Length; i++)
            _needleColors[i] = NeedleColor;
        for (int i = 0; i < _needleCoreColors.Length; i++)
            _needleCoreColors[i] = NeedleCoreColor;
        for (int i = 0; i < _tickDirs.Length; i++)
        {
            float angleRad = Mathf.DegToRad(StartAngleDeg + (i / 20.0f) * SweepAngleDeg);
            _tickDirs[i] = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));
        }
    }

    private static Color ZoneColorAt(float t)
    {
        if (t >= 0.78f)
            return MagentaZoneColor;
        if (t >= 0.50f)
            return AmberZoneColor;
        return CyanZoneColor;
    }

    public override void _Draw()
    {
        using var perf = PerfProbe.Measure(PerfHotspot.RetroSpeedometerDraw);
        Vector2 size = Size;
        Vector2 center = size * 0.5f;
        float radius = Mathf.Min(size.X, size.Y) * 0.465f;
        if (radius <= 8.0f)
            return;

        float safeMax = Mathf.Max(1.0f, MaxSpeed);
        float clampedSpeed = Mathf.Clamp(CurrentSpeed, 0.0f, safeMax);
        float speedNorm = clampedSpeed / safeMax;

        // Outer offset shadow and dark dial housing matching HUD pill depth
        DrawCircle(center + new Vector2(2.0f, 3.0f), radius, HubShadowColor);
        DrawCircle(center, radius, HousingBgColor);
        DrawCircle(center, radius - 6.0f, InnerFaceColor);
        DrawArc(center, radius - 1.5f, 0.0f, Mathf.Tau, 64, new Color(BezelOuterColor.R, BezelOuterColor.G, BezelOuterColor.B, 0.85f), 2.5f, true);
        DrawArc(center, radius - 6.5f, 0.0f, Mathf.Tau, 64, BezelInnerColor, 1.0f, true);

        // Segmented speed arc track and active band
        float arcRadius = radius - 11.5f;
        float startRad = Mathf.DegToRad(StartAngleDeg);
        float endRad = Mathf.DegToRad(StartAngleDeg + SweepAngleDeg);
        // Submit all 48 segments together, including the unlit remainder.
        int activeSegments = Mathf.RoundToInt(speedNorm * ArcSegments);
        float span = (endRad - startRad) / ArcSegments;
        for (int i = 0; i < ArcSegments; i++)
        {
            float angle = startRad + i * span;
            _band[i * 2] = center + Vector2.FromAngle(angle) * arcRadius;
            _band[i * 2 + 1] = center + Vector2.FromAngle(angle + span * .78f) * arcRadius;
            _zones[i] = i < activeSegments ? ZoneColorAt((i + .5f) / ArcSegments) : TrackColor;
        }
        DrawMultilineColors(_band, _zones, 6f);

        // Major and minor ticks plus radial speed labels
        for (int i = 0; i <= 20; i++)
        {
            int speedTick = i * MinorStep;
            Vector2 dir = _tickDirs[i];
            bool isMajor = speedTick % MajorStep == 0;
            bool isMid = !isMajor && speedTick % 10 == 0;
            float tickOuter = radius - 16.0f;
            float tickInner = radius - (isMajor ? 25.0f : isMid ? 22.0f : 19.5f);
            float t = i / 20.0f;
            Color tickColor = isMajor
                ? (t <= speedNorm ? ZoneColorAt(t) : MajorTickColor)
                : (t <= speedNorm ? ZoneColorAt(t) * new Color(1.0f, 1.0f, 1.0f, 0.90f) : MinorTickColor);

            _ticks[i * 2] = center + dir * tickInner;
            _ticks[i * 2 + 1] = center + dir * tickOuter;
            _tickColors[i] = tickColor;

            if (isMajor)
            {
                float textDist = radius - 35.5f;
                Vector2 textPos = center + dir * textDist;
                string valStr = MajorTickLabels[speedTick / MajorStep];
                Color labelColor = speedTick >= 80 ? MagentaZoneColor : DialLabelColor;
                DrawString(_fontPixel, textPos + new Vector2(-16.0f, 4.0f), valStr, HorizontalAlignment.Center, 32.0f, 10, labelColor);
            }
        }

        DrawMultilineColors(_ticks, _tickColors, 2f);

        // Digital speed readout well in the lower dial sector
        Vector2 boxPos = center + new Vector2(-44.0f, 20.0f);
        Vector2 boxSize = new Vector2(88.0f, 37.0f);
        DrawRect(new Rect2(boxPos, boxSize), ReadoutBgColor, true);
        DrawRect(new Rect2(boxPos, boxSize), speedNorm >= 0.78f ? MagentaZoneColor : ReadoutBorderColor, false, 1.5f);

        int roundedSpeed = Mathf.RoundToInt(CurrentSpeed);
        if (roundedSpeed != _lastRoundedSpeed)
        {
            _lastRoundedSpeed = roundedSpeed;
            _speedText = roundedSpeed.ToString();
        }
        DrawString(_fontOrbitron, center + new Vector2(-44.0f, 49f), _speedText, HorizontalAlignment.Center, 88.0f, 28, ReadoutTextColor);
        DrawString(_fontPixel, center + new Vector2(-34.0f, 74.0f), "MPH", HorizontalAlignment.Center, 68.0f, 11, UnitColor);

        // Counterbalanced tapered needle drawn over the dial and readout frame, capped by the hub
        float needleAngleDeg = StartAngleDeg + speedNorm * SweepAngleDeg;
        float needleAngleRad = Mathf.DegToRad(needleAngleDeg);
        Vector2 needleDir = new Vector2(Mathf.Cos(needleAngleRad), Mathf.Sin(needleAngleRad));
        Vector2 perp = new Vector2(-needleDir.Y, needleDir.X);
        float tipLength = radius - 14.5f;
        float tailLength = 13.0f;

        _needlePoints[0] = center - needleDir * tailLength + perp * 2.6f;
        _needlePoints[1] = center + needleDir * tipLength + perp * 0.7f;
        _needlePoints[2] = center + needleDir * tipLength - perp * 0.7f;
        _needlePoints[3] = center - needleDir * tailLength - perp * 2.6f;
        DrawPolygon(_needlePoints, _needleColors);

        _needleCorePoints[0] = center + perp * 1.1f;
        _needleCorePoints[1] = center + needleDir * (tipLength - 3.0f);
        _needleCorePoints[2] = center - perp * 1.1f;
        DrawPolygon(_needleCorePoints, _needleCoreColors);

        // Center hub cap
        DrawCircle(center + new Vector2(1.0f, 1.5f), 8.5f, HubShadowColor);
        DrawCircle(center, 8.0f, HousingBgColor);
        DrawArc(center, 7.5f, 0.0f, Mathf.Tau, 24, NeedleColor, 2.0f, true);
        DrawCircle(center, 3.2f, AmberZoneColor);
    }
}

// A few edge strokes follow the road vanishing point. No extra scene texture or blur.
internal partial class Slipstream : Control
{
    private float _phase;
    private bool _active;
    private readonly Vector2[] _rays = new Vector2[72];
    private readonly Color[] _colors = new Color[36];
    private static readonly Color Pink = Color.FromHtml("ff5798"), Cyan = Color.FromHtml("69eeff");
    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Pausable;
        SetProcess(false);
    }

    public void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        _phase = 0;
        SetProcess(active);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _phase = (_phase + (float)delta * 2.7f) % 1;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_active) return;
        var origin = Size * new Vector2(0.5f, 0.44f);
        for (int i = 0; i < 36; i++)
        {
            float t = (_phase + i * 0.618f) % 1;
            var edge = new Vector2(i % 2, (i * 0.387f + 0.17f) % 1);
            Vector2 ray = Size * edge - origin;
            Color tint = i % 3 == 0 ? Colors.White : i % 2 == 0 ? Pink : Cyan;
            tint.A = 0.52f * t;
            Vector2 start = origin + ray * (0.64f + 0.37f * t);
            Vector2 end = start + ray * (0.055f + 0.14f * t);
            _rays[i * 2] = start;
            _rays[i * 2 + 1] = end;
            _colors[i] = tint;
        }
        DrawMultilineColors(_rays, _colors, 2f);
    }
}
