using Godot;

public partial class EndlessRoadSettings : Resource
{
    [Export] public int RunSeed = -1;
    [Export] public float OpeningSpeed = 24.0f;
    [Export] public float MaxSpeed = 44.0f;
    [Export] public float LaneWidth = 3.2f;
    [Export] public int LaneCount = 5;
    [Export] public float ChunkLength = 80.0f;
    [Export] public int ActiveChunksAhead = 5;
    [Export] public int ActiveChunksBehind = 2;
    [Export] public float StartZ = 8.0f;
    [Export] public float StartHeight = 0.65f;
    [Export] public float VehicleHealth = 100.0f;
    [Export] public float ImpactDamageGlance = 6.0f;
    [Export] public float ImpactDamageBump = 14.0f;
    [Export] public float ImpactDamageCrash = 28.0f;
    [Export] public float InvulnerabilitySeconds = 1.2f;
    [Export] public float OffroadSlowFactor = 0.35f;
    [Export] public float OffroadDamagePerSecond = 8.0f;
    [Export] public float BoostMaxCharge = 1.0f;
    [Export] public float BoostConsumePerSecond = 0.55f;
    /// <summary>
    /// A trickle, not a strategy. Burnout's boost is earned by driving dangerously, so the
    /// passive rate only keeps a stranded player from being permanently locked out.
    /// </summary>
    [Export] public float BoostRechargePerSecond = 0.02f;
    // Boost drains at BoostConsumePerSecond, so the payouts are sized for a driver who keeps
    // chaining danger: near misses, drifts and drafting together should roughly sustain the
    // bar, and a takedown should be worth more than half of it. Payouts below this made boost
    // strictly harder to get than the passive trickle they replaced.
    [Export] public float BoostAwardNearMiss = 0.25f;
    [Export] public float BoostAwardDrift = 0.12f;
    [Export] public float BoostAwardDraft = 0.10f;
    [Export] public float BoostAwardTakedown = 0.60f;
    [Export] public float BoostSpeedFactor = 1.35f;
    [Export] public float BoostAccelerationFactor = 1.6f;
    [Export] public float ChainWindowSeconds = 3.5f;
    [Export] public float ChainDecayPerSecond = 0.25f;
    [Export] public int MaxMultiplier = 8;
    [Export] public int StartingTrafficPerChunk = 3;
    [Export] public int MaxTrafficPerChunk = 5;
    [Export] public int StartingRivals = 1;
    [Export] public int MaxRivals = 4;
    // Chunks of distance over which traffic and rivals reach their maximum.
    [Export] public int EscalationChunks = 40;
    [Export] public float RivalSkillStart = 0.25f;
    [Export] public float RivalSkillMax = 0.85f;
    [Export] public float FirstHazardDelay = 8.0f;
    [Export] public float FirstHazardMinimumDistance = 45.0f;
}
