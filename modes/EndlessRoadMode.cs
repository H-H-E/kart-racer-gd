using Godot;
using System;

/// <summary>
/// Endless Road — an offline endless-forward survival run. This mode is
/// intentionally isolated from TaxiMode so its rules, tuning, and failure
/// states can iterate independently.
/// </summary>
public partial class EndlessRoadMode : Node
{
    public enum RunState
    {
        Idle,
        Countdown,
        Running,
        ImpactRecovery,
        GameOver
    }

    public static EndlessRoadMode Instance { get; private set; }

    public event Action<RunState, RunState> StateChanged;
    public event Action<int> SectorChanged;

    [Export] public EndlessRoadSettings Settings = new();

    [ExportGroup("Runtime")]
    [Export] public float CountdownSeconds = 3.0f;

    public RunState State { get; private set; } = RunState.Idle;
    public float CountdownRemaining => State == RunState.Countdown ? _stateTimer : 0.0f;
    public float DistanceMeters { get; private set; }
    public int Score { get; private set; }
    public int Multiplier { get; private set; } = 1;
    public float Health { get; set; }
    public float Boost { get; set; }
    public bool IsBoosting { get; private set; }
    internal bool IsBoostingFor(Kart kart) => IsBoosting && State == RunState.Running && _kart == kart;
    public int BoostPercent => Mathf.RoundToInt(Boost / Settings.BoostMaxCharge * 100);
    public bool BoostReady => BoostPercent > 5;
    public float CurrentSpeedMps => (State is RunState.Running or RunState.ImpactRecovery)
        && IsInstanceValid(_kart) ? _kart.LinearVelocity.Length() : 0f;
    /// <summary>
    /// Identity of the current run. Kept as an integer because a float silently rounds
    /// above 2^24, which would make distinct eight-digit seeds collide.
    /// </summary>
    public int RunSeed { get; private set; }
    public int TakedownCount { get; private set; }
    public int NearMissCount { get; private set; }
    public int CurrentSector { get; private set; }
    public ProgressionRules.RunProgressionSummary LastProgressionSummary { get; private set; }

    private float _stateTimer;
    private Kart _kart;
    private float _chainTimer;
    private float _invulnerabilityTimer;
    private float _sectorBonusScrap;
    private int _sectorBonusXp;

    public override void _EnterTree()
    {
        if (Instance != null && Instance != this)
        {
            QueueFree();
            return;
        }

        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public void StartRun(Kart kart, int seed)
    {
        ResetRun();
        _kart = kart;
        RunSeed = seed;
        _stateTimer = CountdownSeconds;
        var records = RunRecordManager.Load();
        int masteryLv = CabPerkRules.ComputeMasteryLevel(
            records.CabMasteryXp[Mathf.Clamp(kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1)]);
        if (CabPerkRules.GrantsStartingNitrous(masteryLv))
            Boost = Mathf.Min(Settings.BoostMaxCharge, Boost + 0.35f);
        kart.ResetForRun(new Transform3D(Basis.Identity, new Vector3(0, Settings.StartHeight, Settings.StartZ)));
        GameManager.Instance?.SetAllKartControlsEnabled(false);
        EndlessRoadChunk.ApplySectorPalette(0);
        SetState(RunState.Countdown);
    }

    public void ResetRun()
    {
        _kart = null;
        DistanceMeters = 0;
        Score = 0;
        Multiplier = 1;
        Health = Settings.VehicleHealth;
        Boost = Settings.BoostMaxCharge;
        TakedownCount = 0;
        NearMissCount = 0;
        CurrentSector = 0;
        _sectorBonusScrap = 0.0f;
        _sectorBonusXp = 0;
        LastProgressionSummary = default;
        _chainTimer = _invulnerabilityTimer = 0;
        IsBoosting = false;
        SetState(RunState.Idle);
    }

    private void SetState(RunState next)
    {
        if (State == next) return;
        RunState previous = State;
        if (next == RunState.GameOver && previous != RunState.GameOver)
        {
            int meters = Mathf.RoundToInt(DistanceMeters);
            int xp = ProgressionRules.ComputeEndlessRunXp(meters, TakedownCount, NearMissCount) + _sectorBonusXp;
            int scrap = ProgressionRules.ComputeEndlessRunScrap(meters, TakedownCount) + Mathf.RoundToInt(_sectorBonusScrap);
            int vehicleOpt = IsInstanceValid(_kart) ? _kart.VehicleOption : -1;
            RunRecordManager.AwardProgression(xp, scrap, 0, TakedownCount, vehicleOpt, out var summary);
            LastProgressionSummary = summary;
        }
        State = next;
        StateChanged?.Invoke(previous, next);
    }

    public void RecordTakedown()
    {
        if (State != RunState.Running)
            return;

        TakedownCount++;
        float scrapMult = DistrictRules.SectorTakedownScrapMultiplier(CurrentSector);
        if (scrapMult > 1.0f)
            _sectorBonusScrap += 15.0f * (scrapMult - 1.0f);
        if (CurrentSector == 3)
            _sectorBonusXp += 45;
    }

    public void RecordNearMiss()
    {
        if (State != RunState.Running)
            return;

        NearMissCount++;
        if (CurrentSector == 3)
            _sectorBonusXp += 8;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsInstanceValid(_kart)) return;
        float dt = (float)delta;
        if (State == RunState.Countdown)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0)
            {
                GameManager.Instance?.SetAllKartControlsEnabled(true);
                SetState(RunState.Running);
            }
            return;
        }

        if (State is not (RunState.Running or RunState.ImpactRecovery)) return;

        // The road runs along +Z. Count each metre once, even after a spin or a rebound.
        float z = _kart.GlobalPosition.Z;
        if (Health > 0) DistanceMeters = Mathf.Max(DistanceMeters, z - Settings.StartZ);
        int sector = DistrictRules.SelectHighwaySector(DistanceMeters);
        if (sector != CurrentSector)
        {
            CurrentSector = sector;
            EndlessRoadChunk.ApplySectorPalette(sector);
            SectorChanged?.Invoke(sector);
        }
        EndlessRoadStreamer.Instance?.UpdateStream(z);

        if (State == RunState.ImpactRecovery)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0)
            {
                _invulnerabilityTimer = Settings.InvulnerabilitySeconds;
                SetState(Health > 0 ? RunState.Running : RunState.GameOver);
            }
            return;
        }

        UpdateRunning(dt);
    }

    private void UpdateRunning(float dt)
    {
        if (IsBoosting)
        {
            Boost = Mathf.Max(0, Boost - Settings.BoostConsumePerSecond * dt);
            if (Boost <= 0) IsBoosting = false;
        }
        else
            AddBoost(Settings.BoostRechargePerSecond * dt);

        _chainTimer = Mathf.Max(0.0f, _chainTimer - Settings.ChainDecayPerSecond * dt);
        if (_chainTimer <= 0) Multiplier = 1;
        _invulnerabilityTimer = Mathf.Max(0, _invulnerabilityTimer - dt);
    }

    public void ApplyImpact(Kart.ImpactSeverity severity)
    {
        if (State != RunState.Running || _invulnerabilityTimer > 0.0f)
            return;

        if (IsInstanceValid(_kart))
        {
            if (_kart.VehicleOption == 1 && severity == Kart.ImpactSeverity.Glance)
                return;
            if (_kart.SlipstreamGraceTimer > 0.0f)
                return;
        }

        float damage = severity switch
        {
            Kart.ImpactSeverity.Glance => Settings.ImpactDamageGlance,
            Kart.ImpactSeverity.Bump => Settings.ImpactDamageBump,
            Kart.ImpactSeverity.Crash => Settings.ImpactDamageCrash,
            _ => Settings.ImpactDamageBump
        };

        // The cab can coast during the wreck animation. Finish at the impact point.
        DistanceMeters = Mathf.Max(DistanceMeters, _kart.GlobalPosition.Z - Settings.StartZ);
        Health = Mathf.Max(0.0f, Health - damage);
        IsBoosting = false;
        _stateTimer = Mathf.Max(0.45f, severity == Kart.ImpactSeverity.Crash ? 1.2f : 0.7f);
        Multiplier = Mathf.Max(1, Multiplier - 2);
        _chainTimer = 0;
        SetState(RunState.ImpactRecovery);
    }

    public void AddScore(int basePoints)
    {
        if (Health <= 0) return;
        float multScale = DistrictRules.SectorScoreMultiplier(CurrentSector);
        int awarded = Mathf.RoundToInt(basePoints * Multiplier * multScale);
        Score += awarded;
        Multiplier = Mathf.Min(Settings.MaxMultiplier, Multiplier + 1);
        _chainTimer = Settings.ChainWindowSeconds;
    }

    public void AddBoost(float amount)
    {
        if (amount <= 0.0f)
            return;

        float sectorBoost = amount * DistrictRules.SectorDriftBoostMultiplier(CurrentSector);
        Boost = Mathf.Min(Settings.BoostMaxCharge, Boost + sectorBoost);
    }

    public void ActivateBoost()
    {
        if (State == RunState.Running && BoostReady)
            IsBoosting = true;
    }
}
